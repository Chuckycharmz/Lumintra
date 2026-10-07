using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Lumintra.Core;

namespace Lumintra.Services;

public sealed class HardwareClient : IAsyncDisposable
{
    internal static readonly TimeSpan DefaultDetectTimeout = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan DefaultSetTimeout = TimeSpan.FromSeconds(4);
    internal static readonly TimeSpan DefaultShutdownTimeout = TimeSpan.FromMilliseconds(1500);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly string? executablePath;
    private readonly Func<ProcessStartInfo, Process> startProcess;
    private readonly Func<Process, CancellationToken, Task> waitForExit;
    private readonly Action<Process> killProcess;
    private readonly TimeSpan detectTimeout;
    private readonly TimeSpan setTimeout;
    private readonly TimeSpan shutdownTimeout;
    private readonly SemaphoreSlim requests = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly object disposalLock = new();
    private Process? worker;
    private CancellationTokenSource? stderrCancellation;
    private Task? stderrDrain;
    private Task? disposal;
    private TaskCompletionSource? requestsDrained;
    private int activeRequests;
    private bool detected;
    private string? shutdownError;
    private int disposed;

    public string Language { get; set; } = "en";

    public HardwareClient(string? executablePath = null) : this(executablePath,
        DefaultDetectTimeout, DefaultSetTimeout, DefaultShutdownTimeout,
        startInfo => Process.Start(startInfo) ?? throw new InvalidOperationException(
            LocalizedText.Choose("The worker did not start.", "Le worker n'a pas demarre."))) { }

    internal HardwareClient(string? executablePath, TimeSpan detectTimeout, TimeSpan setTimeout,
        TimeSpan shutdownTimeout, Func<ProcessStartInfo, Process> startProcess,
        Func<Process, CancellationToken, Task>? waitForExit = null, Action<Process>? killProcess = null)
    {
        this.executablePath = executablePath;
        this.detectTimeout = detectTimeout;
        this.setTimeout = setTimeout;
        this.shutdownTimeout = shutdownTimeout;
        this.startProcess = startProcess;
        this.waitForExit = waitForExit ?? ((process, token) => process.WaitForExitAsync(token));
        this.killProcess = killProcess ?? (process => process.Kill(entireProcessTree: true));
    }

    public Task<HardwareResponse> DetectAsync(CancellationToken cancellationToken = default) =>
        SendAsync(new HardwareRequest("detect", Language: Language), cancellationToken);

    public Task<HardwareResponse> SetAsync(string id, int percent, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfLessThan(percent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100);
        return SendAsync(new HardwareRequest("set", id, percent, Language), cancellationToken);
    }

    private async Task<HardwareResponse> SendAsync(HardwareRequest request, CancellationToken cancellationToken)
    {
        lock (disposalLock)
        {
            ObjectDisposedException.ThrowIf(disposed != 0, this);
            activeRequests++;
        }
        try
        {
            return await SendCoreAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (disposalLock)
            {
                activeRequests--;
                if (activeRequests == 0)
                    requestsDrained?.TrySetResult();
            }
        }
    }

    private async Task<HardwareResponse> SendCoreAsync(HardwareRequest request, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        using var queuedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        await requests.WaitAsync(queuedCancellation.Token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (shutdownError is not null)
                return new(Error: shutdownError);
            var isDetect = request.Command == "detect";
            var timeout = isDetect ? detectTimeout : setTimeout;
            using var deadline = new CancellationTokenSource(timeout);
            using var inFlight = CancellationTokenSource.CreateLinkedTokenSource(queuedCancellation.Token, deadline.Token);
            try
            {
                if (worker is null || worker.HasExited)
                {
                    var stopError = await StopWorkerAsync(graceful: false).ConfigureAwait(false);
                    if (stopError is not null)
                        return new(Error: stopError);
                    if (!isDetect)
                        return DetectionRequired();
                    StartWorker();
                }
                if (!isDetect && !detected)
                    return DetectionRequired();
                if (isDetect)
                    detected = false;
                var process = worker!;
                var json = JsonSerializer.Serialize(request);
                await process.StandardInput.WriteLineAsync(json.AsMemory(), inFlight.Token).ConfigureAwait(false);
                await process.StandardInput.FlushAsync(inFlight.Token).ConfigureAwait(false);
                var line = await process.StandardOutput.ReadLineAsync(inFlight.Token).ConfigureAwait(false);
                if (line is null)
                    throw new IOException(LocalizedText.Choose(
                        "The worker closed its output without a response.", "Le worker a ferme sa sortie sans reponse."));
                var response = JsonSerializer.Deserialize<HardwareResponse>(line, JsonOptions)
                    ?? throw new JsonException(LocalizedText.Choose("Null JSON response.", "Reponse JSON nulle."));
                if (response.Error is null && (isDetect ? response.Monitors is null : response.Brightness is null))
                    throw new JsonException(LocalizedText.Choose("Incomplete JSON response.", "Reponse JSON incomplete."));
                inFlight.Token.ThrowIfCancellationRequested();
                if (isDetect)
                    detected = response.Error is null;
                return response;
            }
            catch (OperationCanceledException)
            {
                var stopError = await StopWorkerAsync(graceful: false).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
                return new(Error: LocalizedText.Choose(
                    $"Timeout for {request.Command} ({timeout.TotalSeconds:g} s). ",
                    $"Delai depasse pour {request.Command} ({timeout.TotalSeconds:g} s). ") +
                    (stopError ?? LocalizedText.Choose(
                        "Worker stopped; detect displays again before making adjustments.",
                        "Worker arrete; relancez la detection avant tout reglage.")));
            }
            catch (Exception exception) when (exception is IOException or JsonException or Win32Exception or InvalidOperationException or UnauthorizedAccessException)
            {
                var stopError = await StopWorkerAsync(graceful: false).ConfigureAwait(false);
                return new(Error: LocalizedText.Choose(
                    $"Unable to communicate with the worker: {exception.Message} ",
                    $"Communication avec le worker impossible : {exception.Message} ") +
                    (stopError ?? LocalizedText.Choose(
                        "Detect displays again before making adjustments.",
                        "Relancez la detection avant tout reglage.")));
            }
        }
        finally
        {
            requests.Release();
        }
    }

    private void StartWorker()
    {
        var startInfo = new ProcessStartInfo(AppHostPath.Validate(executablePath ?? Environment.ProcessPath))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("--hardware-worker");
        worker = startProcess(startInfo);
        stderrCancellation = new CancellationTokenSource();
        stderrDrain = DrainStderrAsync(worker.StandardError, stderrCancellation.Token);
    }

    private static async Task DrainStderrAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        try
        {
            while (await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false) != 0) { }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    private async Task<string?> StopWorkerAsync(bool graceful)
    {
        detected = false;
        if (worker is not { } process)
            return shutdownError;
        var processId = process.Id;
        var cancellation = stderrCancellation;
        var drain = stderrDrain;
        worker = null;
        stderrCancellation = null;
        stderrDrain = null;
        var stopped = false;
        if (graceful)
        {
            stopped = await TryShutdownStepAsync(async token =>
            {
                if (!process.HasExited)
                    process.StandardInput.Close();
                await waitForExit(process, token).ConfigureAwait(false);
            }).ConfigureAwait(false) is null;
        }
        if (!stopped)
        {
            string? killError = null;
            var stopError = await TryShutdownStepAsync(async token =>
            {
                try
                {
                    if (!process.HasExited)
                        killProcess(process);
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                {
                    killError = exception.Message;
                }
                await waitForExit(process, token).ConfigureAwait(false);
            }).ConfigureAwait(false);
            if (stopError is not null)
                shutdownError = LocalizedText.Choose(
                    $"Shutdown of worker PID {processId} not confirmed: {killError} {stopError} " +
                    "No new worker will be started. Check this PID in Task Manager and end it before restarting Lumintra; if that is not possible, restart Windows.",
                    $"Arret du worker PID {processId} non confirme : {killError} {stopError} " +
                    "Aucun nouveau worker ne sera lance. Verifiez ce PID dans le Gestionnaire des taches et terminez-le avant de redemarrer Lumintra; si impossible, redemarrez Windows.");
        }
        var cleanupError = await TryShutdownStepAsync(async token =>
        {
            try
            {
                if (cancellation is not null)
                    await cancellation.CancelAsync().WaitAsync(token).ConfigureAwait(false);
                if (drain is not null)
                    await drain.WaitAsync(token).ConfigureAwait(false);
            }
            finally
            {
                try { process.Dispose(); }
                finally { cancellation?.Dispose(); }
            }
        }).ConfigureAwait(false);
        if (cleanupError is not null)
            shutdownError = (shutdownError ?? "") + LocalizedText.Choose(
                $" Cleanup of worker PID {processId} incomplete: {cleanupError} Restart Lumintra after checking that this PID has stopped.",
                $" Nettoyage du worker PID {processId} incomplet : {cleanupError} Redemarrez Lumintra apres avoir verifie l'arret de ce PID.");
        return shutdownError;
    }

    private async Task<string?> TryShutdownStepAsync(Func<CancellationToken, Task> action, TimeSpan? timeout = null)
    {
        var limit = timeout ?? shutdownTimeout;
        var step = Task.Run(async () =>
        {
            using var deadline = new CancellationTokenSource(limit);
            try
            {
                await action(deadline.Token).ConfigureAwait(false);
                return (string?)null;
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
                return LocalizedText.Choose($"Shutdown timed out ({limit.TotalSeconds:g} s).",
                    $"Delai d'arret depasse ({limit.TotalSeconds:g} s).");
            }
            catch (Exception exception)
            {
                return exception.Message;
            }
        });
        try { return await step.WaitAsync(limit).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            return LocalizedText.Choose($"Shutdown timed out ({limit.TotalSeconds:g} s).",
                $"Delai d'arret depasse ({limit.TotalSeconds:g} s).");
        }
    }

    private static HardwareResponse DetectionRequired() =>
        new(Error: LocalizedText.Choose(
            "A successful detection is required before making adjustments. Detect displays again.",
            "Une detection reussie est requise avant tout reglage. Relancez la detection des ecrans."));

    public ValueTask DisposeAsync()
    {
        lock (disposalLock)
            return new ValueTask(disposal ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        Interlocked.Exchange(ref disposed, 1);
        var error = await TryShutdownStepAsync(async _ =>
        {
            await lifetime.CancelAsync().ConfigureAwait(false);
            Task pendingRequests;
            lock (disposalLock)
            {
                pendingRequests = activeRequests == 0 ? Task.CompletedTask :
                    (requestsDrained ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
            await pendingRequests.ConfigureAwait(false);
            try
            {
                var stopError = await StopWorkerAsync(graceful: true).ConfigureAwait(false);
                if (stopError is not null)
                    throw new InvalidOperationException(stopError);
            }
            finally
            {
                requests.Dispose();
                lifetime.Dispose();
            }
        }, shutdownTimeout * 4).ConfigureAwait(false);
        if (error is not null)
            throw new InvalidOperationException(LocalizedText.Choose(
                $"Incomplete shutdown: {error} Check that Lumintra workers have stopped in Task Manager before relaunching the application; if that is not possible, restart Windows.",
                $"Fermeture incomplete : {error} Verifiez l'arret des workers Lumintra dans le Gestionnaire des taches avant de relancer l'application; si impossible, redemarrez Windows."));
    }
}