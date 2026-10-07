using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Lumintra.Core;

namespace Lumintra.Services.Tests;

internal sealed class UiCultureScope : IDisposable
{
    private readonly CultureInfo previousCulture = CultureInfo.CurrentUICulture;

    internal UiCultureScope(string language) =>
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

    public void Dispose() => CultureInfo.CurrentUICulture = previousCulture;
}

internal sealed class WorkerFixture : IAsyncDisposable
{
    internal string Mode { get; set; } = "echo";
    internal List<Process> Processes { get; } = [];
    internal List<ProcessStartInfo> Starts { get; } = [];
    internal HardwareClient Client { get; }

    internal WorkerFixture(Func<Process, CancellationToken, Task>? waitForExit = null,
        Action<Process>? killProcess = null, Action? beforeStart = null)
    {
        var path = Path.ChangeExtension(typeof(WorkerFixture).Assembly.Location, ".exe");
        Client = new HardwareClient(path, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(500),
            TimeSpan.FromMilliseconds(150), startInfo =>
            {
                beforeStart?.Invoke();
                startInfo.Environment["LUMINTRA_TEST_WORKER_MODE"] = Mode;
                Starts.Add(startInfo);
                var process = Process.Start(startInfo)!;
                var observer = Process.GetProcessById(process.Id);
                _ = observer.Handle;
                Processes.Add(observer);
                return process;
            }, waitForExit, killProcess);
    }

    public async ValueTask DisposeAsync()
    {
        try { await Client.DisposeAsync(); }
        finally
        {
            foreach (var process in Processes)
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
                process.Dispose();
            }
        }
    }
}

internal static class WorkerProgram
{
    private static async Task<int> Main(string[] args)
    {
        if (args is not ["--hardware-worker"])
            return 64;
        var mode = Environment.GetEnvironmentVariable("LUMINTRA_TEST_WORKER_MODE");
        while (await Console.In.ReadLineAsync() is { } line)
        {
            var request = JsonSerializer.Deserialize<HardwareRequest>(line)!;
            if (mode == "hang-detect" || (request.Command == "set" && mode == "hang-set"))
                await Task.Delay(Timeout.Infinite);
            if (mode == "exit-detect" || (request.Command == "set" && mode == "exit-set"))
                return 17;
            if (mode == "stderr")
            {
                await Console.Error.WriteAsync(new string('x', 256 * 1024));
                await Console.Error.FlushAsync();
            }
            if (mode is "malformed" or "null" or "incomplete")
            {
                Console.WriteLine(mode == "malformed" ? "{" : mode == "null" ? "null" : "{}");
                continue;
            }
            if (mode is "slow-set" or "echo-language" && request.Command == "set")
                await Task.Delay(30);
            var response = mode == "error-detect" || (request.Command == "set" && mode == "error-set")
                ? new HardwareResponse(Error: "simulated error")
                : request.Command == "detect"
                    ? new HardwareResponse(Monitors: [new("panel", "Fake panel", "Test", 10, null)], Warning: "simulated warning")
                    : new HardwareResponse(Brightness: request.Percent, Warning: request.MonitorId);
            if (mode == "echo-language")
                response = response with { Warning = request.Language };
            Console.WriteLine(JsonSerializer.Serialize(response));
            if (mode == "exit-after-detect")
                return 0;
        }
        if (mode == "ignore-eof")
            await Task.Delay(Timeout.Infinite);
        return 23;
    }
}