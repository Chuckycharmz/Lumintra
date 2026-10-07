using Lumintra.Core;
using Lumintra.Services;
using Xunit;

namespace Lumintra.Services.Tests;

public sealed class DetectionRecoveryTests
{
    [Fact]
    public void IncompleteDetectionKeepsRecoveryNeededUntilEveryDisplayIsReady()
    {
        using var recovery = new DetectionRecovery(_ => Task.FromResult(true));
        recovery.Observe(new(Monitors: [new("one", "Monitor", "DDC", 50, null)]));
        Assert.False(recovery.NeedsDetection);

        recovery.Observe(new(Monitors: [new("one", "Monitor", "DDC", 50, null),
            new("two", "27GN7", "DDC", null, "Still waking up")]));
        Assert.True(recovery.NeedsDetection);

        recovery.Observe(new(Monitors: []));
        Assert.True(recovery.NeedsDetection);
        recovery.Observe(new(Error: "Detection failed"));
        Assert.True(recovery.NeedsDetection);

        recovery.Observe(new(Monitors: [new("one", "Monitor", "DDC", 50, null),
            new("two", "27GN7", "DDC", 40, null)]));
        Assert.False(recovery.NeedsDetection);
        recovery.Invalidate();
        Assert.True(recovery.NeedsDetection);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(9, 3)]
    public async Task RecoveryStopsOnSuccessOrAfterThreeAttempts(int successAttempt, int expectedAttempts)
    {
        var attempts = 0;
        var delays = new List<double>();
        using var recovery = new DetectionRecovery(_ => Task.FromResult(++attempts == successAttempt),
            (delay, _) => { delays.Add(delay.TotalSeconds); return Task.CompletedTask; });

        await recovery.RequestAsync();

        Assert.Equal(expectedAttempts, attempts);
        Assert.Equal(new double[] { 2, 5, 15 }.Take(expectedAttempts), delays);
    }

    [Fact]
    public async Task ConcurrentRequestsShareTheSameRecovery()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        using var recovery = new DetectionRecovery(_ => Task.FromResult(++attempts > 0),
            (_, token) => release.Task.WaitAsync(token));

        var first = recovery.RequestAsync();
        var second = recovery.RequestAsync();
        Assert.Same(first, second);
        release.SetResult();
        await first;
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task ShutdownCancelsPendingDelayAndRejectsFurtherRequests()
    {
        var attempts = 0;
        using var recovery = new DetectionRecovery(_ => Task.FromResult(++attempts > 0),
            (_, token) => Task.Delay(Timeout.InfiniteTimeSpan, token));
        var pending = recovery.RequestAsync();

        recovery.Dispose();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        await recovery.RequestAsync();

        Assert.Equal(0, attempts);
    }

    [Fact]
    public async Task ShutdownDuringDetectionPreventsAnotherAttempt()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        using var recovery = new DetectionRecovery(async token =>
        {
            attempts++;
            entered.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return false;
        }, (_, _) => Task.CompletedTask);
        var pending = recovery.RequestAsync();
        await entered.Task;

        recovery.Dispose();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, attempts);
    }
}