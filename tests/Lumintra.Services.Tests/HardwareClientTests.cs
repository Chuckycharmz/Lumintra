using Xunit;

namespace Lumintra.Services.Tests;

public sealed class HardwareClientTests
{
    [Fact]
    public async Task LanguageIsCapturedWhenEachRequestIsCalled()
    {
        await using var fixture = new WorkerFixture { Mode = "echo-language" };
        Assert.Equal("en", fixture.Client.Language);
        Assert.Equal("en", (await fixture.Client.DetectAsync()).Warning);
        fixture.Client.Language = "fr";
        var first = fixture.Client.SetAsync("panel", 10);
        var queuedDetection = fixture.Client.DetectAsync();
        fixture.Client.Language = "en";
        var queuedSetting = fixture.Client.SetAsync("panel", 20);
        fixture.Client.Language = "fr";
        Assert.Equal("fr", (await first).Warning);
        Assert.Equal("fr", (await queuedDetection).Warning);
        Assert.Equal("en", (await queuedSetting).Warning);
        Assert.Single(fixture.Processes);
    }

    [Theory]
    [InlineData("en", "A successful detection is required before making adjustments. Detect displays again.")]
    [InlineData("fr", "Une détection réussie est requise avant tout réglage. Relancez la détection des écrans.")]
    public async Task DetectionRequiredUsesCallerCulture(string language, string expected)
    {
        using var culture = new UiCultureScope(language);
        await using var fixture = new WorkerFixture();
        Assert.Equal(expected, (await fixture.Client.SetAsync("panel", 10)).Error);
        Assert.Empty(fixture.Processes);
    }

    [Fact]
    public void ProductionDeadlinesMatchTheContract()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), HardwareClient.DefaultDetectTimeout);
        Assert.Equal(TimeSpan.FromSeconds(4), HardwareClient.DefaultSetTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), HardwareClient.DefaultShutdownTimeout);
    }

    [Fact]
    public async Task DetectAndSetUseOneRedirectedApphostWithJsonLines()
    {
        await using var fixture = new WorkerFixture();
        Assert.NotNull((await fixture.Client.SetAsync("panel", 1)).Error);
        Assert.Empty(fixture.Processes);
        var detection = await fixture.Client.DetectAsync();
        Assert.Null(detection.Error);
        Assert.Equal("panel", Assert.Single(detection.Monitors!).Id);
        Assert.Equal("simulated warning", detection.Warning);
        var id = "panel\\quoted\"\n\u00e9";
        var setting = await fixture.Client.SetAsync(id, 42);
        Assert.Equal(42, setting.Brightness);
        Assert.Equal(id, setting.Warning);
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        var start = Assert.Single(fixture.Starts);
        Assert.Equal(new[] { "--hardware-worker" }, start.ArgumentList);
        Assert.False(start.UseShellExecute);
        Assert.True(start.CreateNoWindow);
        Assert.True(start.RedirectStandardInput && start.RedirectStandardOutput && start.RedirectStandardError);
        Assert.Single(fixture.Processes);
    }

    [Fact]
    public async Task ConcurrentRequestsRemainPairedAndShareOneWorker()
    {
        await using var fixture = new WorkerFixture { Mode = "slow-set" };
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => fixture.Client.DetectAsync()));
        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(index => fixture.Client.SetAsync($"panel{index}", index)));
        for (var index = 0; index < responses.Length; index++)
        {
            Assert.Equal(index, responses[index].Brightness);
            Assert.Equal($"panel{index}", responses[index].Warning);
        }
        Assert.Single(fixture.Processes);
    }

    [Fact]
    public async Task StderrIsDrainedWithoutBlockingTheProtocol()
    {
        await using var fixture = new WorkerFixture { Mode = "stderr" };
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        Assert.Equal(13, (await fixture.Client.SetAsync("panel", 13)).Brightness);
    }

    [Theory]
    [InlineData("hang-detect", "en", "Timeout for")]
    [InlineData("hang-set", "en", "Timeout for")]
    [InlineData("hang-detect", "fr", "Délai dépassé")]
    [InlineData("hang-set", "fr", "Délai dépassé")]
    public async Task TimeoutKillsWorkerAndOnlyDetectCanRecreateIt(string mode, string language, string expected)
    {
        using var culture = new UiCultureScope(language);
        await using var fixture = new WorkerFixture { Mode = mode };
        var detection = await fixture.Client.DetectAsync();
        var response = mode == "hang-set" ? await fixture.Client.SetAsync("panel", 32) : detection;
        Assert.Contains(expected, response.Error);
        Assert.True(Assert.Single(fixture.Processes).HasExited);
        Assert.NotNull((await fixture.Client.SetAsync("panel", 33)).Error);
        Assert.Single(fixture.Processes);
        fixture.Mode = "echo";
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        Assert.Equal(2, fixture.Processes.Count);
        Assert.Equal(34, (await fixture.Client.SetAsync("panel", 34)).Brightness);
    }

    [Theory]
    [InlineData("exit-detect")]
    [InlineData("malformed")]
    [InlineData("null")]
    [InlineData("incomplete")]
    public async Task BrokenProtocolInvalidatesWorker(string mode)
    {
        await using var fixture = new WorkerFixture { Mode = mode };
        Assert.NotNull((await fixture.Client.DetectAsync()).Error);
        Assert.True(Assert.Single(fixture.Processes).HasExited);
        Assert.NotNull((await fixture.Client.SetAsync("panel", 45)).Error);
        Assert.Single(fixture.Processes);
        fixture.Mode = "echo";
        Assert.Null((await fixture.Client.DetectAsync()).Error);
    }

    [Fact]
    public async Task FailedWriteIsNotRetried()
    {
        await using var fixture = new WorkerFixture { Mode = "exit-set" };
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        Assert.NotNull((await fixture.Client.SetAsync("panel", 50)).Error);
        Assert.NotNull((await fixture.Client.SetAsync("panel", 51)).Error);
        Assert.Single(fixture.Processes);
    }

    [Fact]
    public async Task LostIdleWorkerCannotBeRestartedBySet()
    {
        await using var fixture = new WorkerFixture { Mode = "exit-after-detect" };
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        await Assert.Single(fixture.Processes).WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull((await fixture.Client.SetAsync("panel", 50)).Error);
        Assert.Single(fixture.Processes);
    }

    [Fact]
    public async Task WorkerErrorsAreReturnedWithoutAutomaticRetry()
    {
        await using var fixture = new WorkerFixture { Mode = "error-set" };
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        Assert.Equal("simulated error", (await fixture.Client.SetAsync("panel", 50)).Error);
        Assert.False(Assert.Single(fixture.Processes).HasExited);
        Assert.Single(fixture.Processes);
    }

    [Fact]
    public async Task FailedDetectionDoesNotAuthorizeSet()
    {
        await using var fixture = new WorkerFixture { Mode = "error-detect" };
        Assert.Equal("simulated error", (await fixture.Client.DetectAsync()).Error);
        Assert.Contains("detection", (await fixture.Client.SetAsync("panel", 50)).Error);
        Assert.Single(fixture.Processes);
    }

    [Fact]
    public async Task InFlightCancellationKillsWorkerAndRequiresDetection()
    {
        await using var fixture = new WorkerFixture { Mode = "hang-set" };
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        using var cancellation = new CancellationTokenSource();
        var request = fixture.Client.SetAsync("panel", 50, cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.True(Assert.Single(fixture.Processes).HasExited);
        Assert.NotNull((await fixture.Client.SetAsync("panel", 51)).Error);
        fixture.Mode = "echo";
        Assert.Null((await fixture.Client.DetectAsync()).Error);
    }

    [Fact]
    public async Task QueuedCancellationDoesNotInvalidateActiveWorker()
    {
        await using var fixture = new WorkerFixture { Mode = "slow-set" };
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        var first = fixture.Client.SetAsync("panel", 40);
        using var cancellation = new CancellationTokenSource();
        var queued = fixture.Client.SetAsync("panel", 41, cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.Equal(40, (await first).Brightness);
        Assert.Equal(42, (await fixture.Client.SetAsync("panel", 42)).Brightness);
        Assert.False(Assert.Single(fixture.Processes).HasExited);
    }

    [Fact]
    public async Task DisposeClosesInputAndWaitsForGracefulExit()
    {
        await using var fixture = new WorkerFixture();
        await fixture.Client.DetectAsync();
        await fixture.Client.DisposeAsync();
        Assert.True(Assert.Single(fixture.Processes).HasExited);
        Assert.Equal(23, fixture.Processes[0].ExitCode);
        await fixture.Client.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => fixture.Client.DetectAsync());
    }

    [Fact]
    public async Task DisposeKillsWorkerThatIgnoresEof()
    {
        await using var fixture = new WorkerFixture { Mode = "ignore-eof" };
        await fixture.Client.DetectAsync();
        await fixture.Client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(Assert.Single(fixture.Processes).HasExited);
    }

    [Fact]
    public async Task DisposeInterruptsInFlightRequestAndQueuedRequests()
    {
        await using var fixture = new WorkerFixture { Mode = "hang-set" };
        await fixture.Client.DetectAsync();
        var active = fixture.Client.SetAsync("panel", 1);
        var queued = fixture.Client.SetAsync("panel", 2);
        await fixture.Client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => active);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.True(Assert.Single(fixture.Processes).HasExited);
    }

    [Theory]
    [InlineData(@"C:\dotnet\dotnet.exe")]
    [InlineData(@"C:\missing\Lumintra.exe")]
    public async Task InvalidOrMissingExecutableReturnsAnError(string path)
    {
        await using var client = new HardwareClient(path);
        Assert.NotNull((await client.DetectAsync()).Error);
        Assert.NotNull((await client.SetAsync("panel", 1)).Error);
    }

    [Fact]
    public async Task KillingTimedOutWorkerDoesNotAffectAnotherParentsWorker()
    {
        using var culture = new UiCultureScope("fr");
        await using var healthy = new WorkerFixture();
        await using var blocked = new WorkerFixture { Mode = "hang-set" };
        Assert.Null((await healthy.Client.DetectAsync()).Error);
        Assert.Null((await blocked.Client.DetectAsync()).Error);
        Assert.Contains("Délai dépassé", (await blocked.Client.SetAsync("panel", 1)).Error);
        Assert.True(Assert.Single(blocked.Processes).HasExited);
        Assert.False(Assert.Single(healthy.Processes).HasExited);
        Assert.Equal(2, (await healthy.Client.SetAsync("panel", 2)).Brightness);
    }

    [Fact]
    public async Task AlreadyCancelledRequestDoesNotStartOrInvalidateWorker()
    {
        await using var fixture = new WorkerFixture();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Client.DetectAsync(cancellation.Token));
        Assert.Empty(fixture.Processes);
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Client.SetAsync("panel", 1, cancellation.Token));
        Assert.False(Assert.Single(fixture.Processes).HasExited);
        Assert.Equal(2, (await fixture.Client.SetAsync("panel", 2)).Brightness);
    }

    [Fact]
    public async Task ConcurrentDisposalsShareTheSameShutdown()
    {
        await using var fixture = new WorkerFixture();
        Assert.Null((await fixture.Client.DetectAsync()).Error);
        var first = fixture.Client.DisposeAsync().AsTask();
        var second = fixture.Client.DisposeAsync().AsTask();
        Assert.Same(first, second);
        await Task.WhenAll(first, second);
        Assert.True(Assert.Single(fixture.Processes).HasExited);
    }

    [Fact]
    public async Task InvalidSettingsDoNotStartWorker()
    {
        await using var fixture = new WorkerFixture();
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Client.SetAsync(" ", 1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => fixture.Client.SetAsync("panel", -1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => fixture.Client.SetAsync("panel", 101));
        Assert.Empty(fixture.Processes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnconfirmedTerminationIsBoundedAndBlocksAllNewWorkersAndWrites(bool killFails)
    {
        using var culture = new UiCultureScope("fr");
        var neverExits = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        System.Diagnostics.Process? ownedProcess = null;
        var kills = 0;
        var fixture = new WorkerFixture((_, _) => neverExits.Task, process =>
        {
            ownedProcess = process;
            kills++;
            if (killFails)
                throw new System.ComponentModel.Win32Exception(5, "simulated kill denied");
        }) { Mode = "hang-set" };
        try
        {
            Assert.Null((await fixture.Client.DetectAsync()).Error);
            var response = await fixture.Client.SetAsync("panel", 50).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Contains("Délai dépassé", response.Error);
            Assert.Contains("non confirmé", response.Error);
            Assert.Contains($"PID {Assert.Single(fixture.Processes).Id}", response.Error);
            Assert.Contains("Gestionnaire des tâches", response.Error);
            Assert.DoesNotContain("Worker arrêté;", response.Error);
            if (killFails)
                Assert.Contains("simulated kill denied", response.Error);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                Assert.Contains("non confirmé", (await fixture.Client.DetectAsync()).Error);
                Assert.Contains("non confirmé", (await fixture.Client.SetAsync("panel", 51)).Error);
            }
            Assert.Single(fixture.Starts);
            Assert.Equal(1, kills);
            Assert.False(fixture.Processes[0].HasExited);
            Assert.NotNull(ownedProcess);
            Assert.ThrowsAny<InvalidOperationException>(() => ownedProcess.Handle);
            var disposal = fixture.Client.DisposeAsync().AsTask();
            Assert.Same(disposal, fixture.Client.DisposeAsync().AsTask());
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => disposal.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Contains("non confirmé", error.Message);
        }
        finally
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            neverExits.TrySetResult();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposeIsBoundedWhenTerminationCannotBeConfirmed(bool inFlight)
    {
        using var culture = new UiCultureScope("fr");
        var neverExits = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fixture = new WorkerFixture((_, _) => neverExits.Task, _ => { })
        {
            Mode = inFlight ? "hang-set" : "ignore-eof"
        };
        try
        {
            Assert.Null((await fixture.Client.DetectAsync()).Error);
            var active = inFlight ? fixture.Client.SetAsync("panel", 1) : null;
            var queued = inFlight ? fixture.Client.SetAsync("panel", 2) : null;
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                fixture.Client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Contains("non confirmé", error.Message);
            Assert.Contains("Gestionnaire des tâches", error.Message);
            if (inFlight)
            {
                await Assert.ThrowsAsync<ObjectDisposedException>(() => active!);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued!);
            }
            Assert.Single(fixture.Starts);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => fixture.Client.DetectAsync());
        }
        finally
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            neverExits.TrySetResult();
        }
    }

    [Fact]
    public async Task DisposeIsBoundedWhenKillItselfBlocks()
    {
        using var culture = new UiCultureScope("fr");
        using var releaseKill = new ManualResetEventSlim();
        var killFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fixture = new WorkerFixture(killProcess: _ =>
        {
            releaseKill.Wait();
            killFinished.TrySetResult();
        }) { Mode = "ignore-eof" };
        try
        {
            Assert.Null((await fixture.Client.DetectAsync()).Error);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                fixture.Client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Contains("non confirmé", error.Message);
            Assert.False(Assert.Single(fixture.Processes).HasExited);
            Assert.False(killFinished.Task.IsCompleted);
        }
        finally
        {
            releaseKill.Set();
            await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            await killFinished.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task DisposeIsBoundedWhileAnActiveRequestCannotDrain()
    {
        using var culture = new UiCultureScope("fr");
        using var releaseStart = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fixture = new WorkerFixture(beforeStart: () =>
        {
            started.TrySetResult();
            releaseStart.Wait();
        });
        var active = Task.Run(() => fixture.Client.DetectAsync());
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var disposal = fixture.Client.DisposeAsync().AsTask();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => disposal.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Contains("Fermeture incomplète", error.Message);
            Assert.Contains("Gestionnaire des tâches", error.Message);
            Assert.Same(disposal, fixture.Client.DisposeAsync().AsTask());
            await Assert.ThrowsAsync<ObjectDisposedException>(() => fixture.Client.DetectAsync());
        }
        finally
        {
            releaseStart.Set();
            await Assert.ThrowsAsync<ObjectDisposedException>(() => active.WaitAsync(TimeSpan.FromSeconds(5)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        }
    }
}