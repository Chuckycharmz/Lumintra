using Lumintra.Core;

namespace Lumintra.Services;

public sealed class DetectionRecovery : IDisposable
{
    private readonly Func<CancellationToken, Task<bool>> _detect;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private CancellationTokenSource? _pending;
    private Task _running = Task.CompletedTask;
    private bool _disposed;

    public bool NeedsDetection { get; private set; }

    public void Invalidate() => NeedsDetection = true;

    public void Observe(HardwareResponse response) => NeedsDetection = response.Error is not null
        || response.Monitors is not { Count: > 0 }
        || response.Monitors.Any(monitor => !monitor.CanControl);

    public DetectionRecovery(Func<CancellationToken, Task<bool>> detect,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _detect = detect;
        _delay = delay ?? Task.Delay;
    }

    public Task RequestAsync()
    {
        if (_disposed) return Task.CompletedTask;
        if (_pending is not null) return _running;
        var cancellation = new CancellationTokenSource();
        _pending = cancellation;
        _running = RunAsync(cancellation);
        return _running;
    }

    private async Task RunAsync(CancellationTokenSource cancellation)
    {
        try
        {
            foreach (var seconds in new[] { 2, 5, 15 })
            {
                await _delay(TimeSpan.FromSeconds(seconds), cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (await _detect(cancellation.Token)) return;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            _pending = null;
            cancellation.Dispose();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _pending?.Cancel();
    }
}