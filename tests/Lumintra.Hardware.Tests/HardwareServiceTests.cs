using System.ComponentModel;
using System.Globalization;
using Lumintra.Core;
using Xunit;

namespace Lumintra.Hardware.Tests;

public class HardwareServiceTests
{
    private const string PanelId = @"DISPLAY\ABC123\INSTANCE_A";
    private const string OtherId = @"DISPLAY\ABC123\INSTANCE_B";

    [Theory]
    [InlineData("en", "WMI unavailable: provider missing", "Enable DDC/CI", "invalid brightness", "No unique active WMI")]
    [InlineData("fr", "WMI indisponible : provider missing", "Activer DDC/CI", "luminosité invalide", "Aucune instance WMI")]
    public void DetectionDiagnosticsUseCurrentCulture(string language, string warning, string help, string range, string wmi)
    {
        using var culture = new UiCultureScope(language);
        using var fixture = new Fixture();
        fixture.Wmi.Fail = true;
        fixture.Api.Reading = new(20, 20, 20);
        var response = fixture.Service.Detect();
        var monitor = Assert.Single(response.Monitors!);
        Assert.Equal(warning, response.Warning);
        Assert.Contains(help, monitor.UnavailableReason);
        Assert.Contains(range, monitor.UnavailableReason);
        Assert.Contains(wmi, monitor.UnavailableReason);
        Assert.Equal(PanelId, monitor.Id);
        Assert.Equal("Test monitor", monitor.Name);
        Assert.Equal("DisplayPort", monitor.Connection);
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData("en", "Percent must be between 0 and 100.", "Unknown monitor.", "The monitor reports 20%", "Applied brightness is unknown.")]
    [InlineData("fr", "Percent doit être entre 0 et 100.", "Moniteur inconnu.", "Le moniteur rapporte 20%", "Luminosité appliquée inconnue.")]
    public void SetDiagnosticsUseCurrentCulture(string language, string percent, string unknown, string warning, string readback)
    {
        using var culture = new UiCultureScope(language);
        using var fixture = new Fixture();
        Assert.Equal(percent, fixture.Service.Set(PanelId, -1).Error);
        Assert.StartsWith(unknown, fixture.Service.Set(PanelId, 50).Error);
        fixture.Service.Detect();
        fixture.Api.AppliedValue = 60;
        Assert.StartsWith(warning, fixture.Service.Set(PanelId, 90).Warning);
        fixture.Api.Writes.Clear();
        fixture.Api.FailReadback = true;
        Assert.Contains(readback, fixture.Service.Set(PanelId, 90).Error);
    }

    [Theory]
    [InlineData("en", "Invalid physical monitor handle.", "A valid WMI reading is required before writing.")]
    [InlineData("fr", "Handle de moniteur physique invalide.", "Une lecture WMI valide est requise avant l'écriture.")]
    public void NativeGuardsUseCurrentCultureWithoutCallingWindows(string language, string handle, string wmi)
    {
        using var culture = new UiCultureScope(language);
        var api = new FakeApi();
        api.Physical[1] = [0];
        Assert.Equal(handle, Assert.Throws<InvalidOperationException>(() => PhysicalMonitorSet.Acquire(api, 1)).Message);
        var control = new WmiBrightnessControl("test", "test", "test");
        Assert.Equal(wmi, Assert.Throws<InvalidOperationException>(() => control.Write(50)).Message);
        Assert.Empty(api.Writes);
    }

    [Fact]
    public void DetectReadsBoundsWithoutWritingOrProbingVcpWhenHighLevelWorks()
    {
        using var fixture = new Fixture();
        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);
        Assert.Equal(PanelId, monitor.Id);
        Assert.True(monitor.CanControl);
        Assert.Equal(50, monitor.Brightness);
        Assert.Equal(20u, monitor.Minimum);
        Assert.Equal(220u, monitor.Maximum);
        Assert.False(Assert.Single(fixture.Api.Reads).Vcp);
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData(0, 20u)]
    [InlineData(25, 70u)]
    [InlineData(100, 220u)]
    public void SetNormalizesAndReadsBack(int percent, uint expected)
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        var result = fixture.Service.Set(PanelId, percent);
        Assert.Null(result.Error);
        Assert.Null(result.Warning);
        Assert.Equal(percent, result.Brightness);
        Assert.Equal(expected, Assert.Single(fixture.Api.Writes).Value);
        Assert.Equal(new[] { false, false, false }, fixture.Api.Reads.Select(read => read.Vcp));
    }

    [Fact]
    public void SetRefreshesTheNativeRangeBeforeWriting()
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Api.Reading = new(50, 150, 250);
        fixture.Service.Set(PanelId, 25);
        Assert.Equal(100u, Assert.Single(fixture.Api.Writes).Value);
    }

    [Fact]
    public void SetReturnsTheReadbackNotTheRequestedValue()
    {
        using var fixture = new Fixture();
        fixture.Api.AppliedValue = 60;
        fixture.Service.Detect();
        var result = fixture.Service.Set(PanelId, 90);
        Assert.Equal(20, result.Brightness);
        Assert.NotNull(result.Warning);
    }

    [Fact]
    public void VcpIsSelectedOnlyAfterHighLevelReadFailure()
    {
        using var fixture = new Fixture();
        fixture.Api.HighUnavailable = true;
        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);
        Assert.Contains("VCP 0x10", monitor.Connection);
        Assert.Equal(0u, monitor.Minimum);
        Assert.Equal(200u, monitor.Maximum);
        var result = fixture.Service.Set(PanelId, 75);
        Assert.Equal(75, result.Brightness);
        Assert.Equal((101, true, 150u), Assert.Single(fixture.Api.Writes));
        Assert.Equal(new[] { false, true, true, true }, fixture.Api.Reads.Select(read => read.Vcp));
    }

    [Theory]
    [InlineData(20u, 20u, 20u)]
    [InlineData(30u, 20u, 10u)]
    [InlineData(20u, 250u, 220u)]
    public void InvalidHighLevelValuesDoNotTriggerVcp(uint minimum, uint current, uint maximum)
    {
        using var culture = new UiCultureScope("fr");
        using var fixture = new Fixture();
        fixture.Api.Reading = new(minimum, current, maximum);
        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);
        Assert.False(monitor.CanControl);
        Assert.Contains("invalide", monitor.UnavailableReason!);
        Assert.False(Assert.Single(fixture.Api.Reads).Vcp);
        Assert.NotNull(fixture.Service.Set(PanelId, 50).Error);
        Assert.Empty(fixture.Api.Writes);
        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
    }

    [Fact]
    public void FailedSetDoesNotTryAnotherTransport()
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Api.FailWrite = true;
        Assert.NotNull(fixture.Service.Set(PanelId, 60).Error);
        Assert.False(Assert.Single(fixture.Api.Writes).Vcp);
        Assert.All(fixture.Api.Reads, read => Assert.False(read.Vcp));
        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
    }

    [Fact]
    public void FailedPreReadPreventsWritingAndDoesNotTriggerVcp()
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Api.HighUnavailable = true;
        Assert.NotNull(fixture.Service.Set(PanelId, 60).Error);
        Assert.Empty(fixture.Api.Writes);
        Assert.All(fixture.Api.Reads, read => Assert.False(read.Vcp));
    }

    [Fact]
    public void FailedReadbackNeverClaimsThatTheRequestWasApplied()
    {
        using var culture = new UiCultureScope("fr");
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Api.FailReadback = true;
        var result = fixture.Service.Set(PanelId, 60);
        Assert.Null(result.Brightness);
        Assert.Contains("Luminosité appliquée inconnue", result.Error!);
        Assert.NotNull(fixture.Service.Set(PanelId, 70).Error);
        Assert.Single(fixture.Api.Writes);
    }

    [Fact]
    public void SetOnlyWritesTheSelectedMonitor()
    {
        using var fixture = new Fixture();
        fixture.Displays.Items.Add(new(2, "DISPLAY2", [Target(OtherId)]));
        fixture.Api.Physical[2] = [202];
        fixture.Service.Detect();
        fixture.Service.Set(OtherId, 60);
        Assert.Equal((202, false, 140u), Assert.Single(fixture.Api.Writes));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(false, 9)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 9)]
    public void DdcReadbackWaitsAndRetriesWithoutReplayingTheWrite(bool useVcp, int failures)
    {
        using var fixture = new Fixture();
        fixture.Api.HighUnavailable = useVcp;
        fixture.Api.AppliedValue = useVcp ? 40u : 60u;
        fixture.Service.Detect();
        fixture.Api.Reads.Clear();
        fixture.Api.ReadbackFailures = failures;

        var result = fixture.Service.Set(PanelId, 60);

        var attempts = Math.Min(failures + 1, 3);
        Assert.Equal(new[] { 100, 150, 300 }.Take(attempts), fixture.ReadbackPauses);
        Assert.Equal(1 + attempts, fixture.Api.Reads.Count);
        Assert.All(fixture.Api.Reads, read => Assert.Equal(useVcp, read.Vcp));
        Assert.Equal(useVcp, Assert.Single(fixture.Api.Writes).Vcp);
        if (failures < 3)
        {
            Assert.Null(result.Error);
            Assert.Equal(20, result.Brightness);
            Assert.NotNull(result.Warning);
        }
        else
        {
            Assert.Null(result.Brightness);
            Assert.Contains("DDC/CI invalid command field", result.Error);
            Assert.NotNull(fixture.Service.Set(PanelId, 70).Error);
            Assert.Single(fixture.Api.Writes);
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 3)]
    [InlineData(false, 9)]
    [InlineData(true, 2)]
    [InlineData(true, 9)]
    public void DdcPreReadRetriesTransientFailuresBeforeWritingOnce(bool useVcp, int failures)
    {
        using var fixture = new Fixture();
        fixture.Api.HighUnavailable = useVcp;
        fixture.Service.Detect();
        fixture.Api.Reads.Clear();
        fixture.Api.PreReadFailures = failures;

        var result = fixture.Service.Set(PanelId, 60);

        var attempts = Math.Min(failures + 1, 4);
        Assert.Equal(new[] { 100, 250, 500 }.Take(attempts - 1), fixture.PreReadPauses);
        Assert.All(fixture.Api.Reads, read => Assert.Equal(useVcp, read.Vcp));
        if (failures < 4)
        {
            Assert.Null(result.Error);
            Assert.Equal(60, result.Brightness);
            Assert.Equal(useVcp, Assert.Single(fixture.Api.Writes).Vcp);
        }
        else
        {
            Assert.Contains("DDC/CI invalid command field", result.Error);
            Assert.Equal(4, fixture.Api.Reads.Count);
            Assert.Empty(fixture.Api.Writes);
        }
    }

    [Fact]
    public void InvalidReadbackValueIsNotRetriedOrAccepted()
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Api.AppliedValue = 999;

        var result = fixture.Service.Set(PanelId, 60);

        Assert.NotNull(result.Error);
        Assert.Null(result.Brightness);
        Assert.Equal(new[] { 100 }, fixture.ReadbackPauses);
        Assert.Single(fixture.Api.Writes);
    }

    [Fact]
    public void RedetectReleasesOldHandlesBeforeAcquiringNewOnes()
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Service.Detect();
        Assert.Equal(new[] { "acquire", "destroy:101", "acquire" }, fixture.Api.Lifetime);
        fixture.Service.Dispose();
        fixture.Service.Dispose();
        Assert.Equal(new[] { 101, 101 }, fixture.Api.Destroyed);
    }

    [Fact]
    public void AcquisitionExceptionDisposesEveryReturnedHandle()
    {
        var api = new FakeApi { FailAcquire = true };
        api.Physical[1] = [101, 102, 103];
        Assert.Throws<InvalidOperationException>(() => PhysicalMonitorSet.Acquire(api, 1));
        Assert.Equal(new[] { 101, 102, 103 }, api.Destroyed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DetectionReacquiresAfterTransientInvalidHandle(int invalidHandle)
    {
        using var fixture = new Fixture();
        fixture.Api.Acquisitions.Enqueue([invalidHandle]);
        fixture.Api.Acquisitions.Enqueue([101]);

        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);

        Assert.True(monitor.CanControl);
        Assert.Equal(50, monitor.Brightness);
        Assert.Equal(new nint[] { 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(500, Assert.Single(fixture.Pauses));
        Assert.Equal((101, false), Assert.Single(fixture.Api.Reads));
        Assert.Empty(fixture.Api.Writes);
        fixture.Service.Dispose();
        Assert.Equal(101, Assert.Single(fixture.Api.Destroyed));
    }

    [Theory]
    [InlineData("en", 0, "No usable DDC handle. Invalid physical monitor handle.", "Enable DDC/CI")]
    [InlineData("en", -1, "No usable DDC handle. Invalid physical monitor handle.", "Enable DDC/CI")]
    [InlineData("fr", 0, "Aucun handle DDC utilisable. Handle de moniteur physique invalide.", "Activer DDC/CI")]
    [InlineData("fr", -1, "Aucun handle DDC utilisable. Handle de moniteur physique invalide.", "Activer DDC/CI")]
    public void PersistentInvalidHandlesStopAfterThreeAttempts(string language, int invalidHandle, string error, string help)
    {
        using var culture = new UiCultureScope(language);
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [invalidHandle];

        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);

        Assert.False(monitor.CanControl);
        Assert.Contains(error, monitor.UnavailableReason);
        Assert.Contains(help, monitor.UnavailableReason);
        Assert.Equal(new nint[] { 1, 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(new[] { "acquire", "acquire", "acquire" }, fixture.Api.Lifetime);
        Assert.Equal(new[] { 500, 1500 }, fixture.Pauses);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
        Assert.Empty(fixture.Api.Destroyed);
    }

    [Fact]
    public void EveryPartialAcquisitionIsCleanedBeforeWaitingAndReacquiring()
    {
        using var fixture = new Fixture();
        fixture.Api.Acquisitions.Enqueue([101, 0, 103]);
        fixture.Api.Acquisitions.Enqueue([201, -1, 203]);
        fixture.Api.Acquisitions.Enqueue([301]);
        fixture.OnPause = milliseconds => Assert.Equal(milliseconds == 500
            ? new[] { 101, 103 } : new[] { 101, 103, 201, 203 }, fixture.Api.Destroyed);

        Assert.True(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);

        Assert.Equal(new nint[] { 1, 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(new[] { 500, 1500 }, fixture.Pauses);
        Assert.Equal(new[] { "acquire", "destroy:101", "destroy:103", "acquire", "destroy:201", "destroy:203", "acquire" },
            fixture.Api.Lifetime);
        Assert.Equal((301, false), Assert.Single(fixture.Api.Reads));
        Assert.Empty(fixture.Api.Writes);
        fixture.Service.Dispose();
        Assert.Equal(new[] { 101, 103, 201, 203, 301 }, fixture.Api.Destroyed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Win32InvalidHandleDuringAcquisitionCanRecover(bool failCount)
    {
        using var fixture = new Fixture();
        var failures = failCount ? fixture.Api.CountErrors : fixture.Api.AcquisitionErrors;
        failures.Enqueue(new Win32Exception(6, "driver not ready"));
        fixture.OnPause = _ => Assert.Equal(failCount ? Array.Empty<int>() : new[] { 101 }, fixture.Api.Destroyed);

        Assert.True(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);

        Assert.Equal(new nint[] { 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(500, Assert.Single(fixture.Pauses));
        Assert.Equal((101, false), Assert.Single(fixture.Api.Reads));
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData("en", true, "No usable DDC handle.", "Enable DDC/CI")]
    [InlineData("fr", true, "Aucun handle DDC utilisable.", "Activer DDC/CI")]
    [InlineData("en", false, "No usable DDC handle.", "Enable DDC/CI")]
    [InlineData("fr", false, "Aucun handle DDC utilisable.", "Activer DDC/CI")]
    public void PersistentWin32InvalidHandleKeepsLastErrorAndCleansAllAttempts(string language, bool failCount, string prefix, string help)
    {
        using var culture = new UiCultureScope(language);
        using var fixture = new Fixture();
        var failures = failCount ? fixture.Api.CountErrors : fixture.Api.AcquisitionErrors;
        failures.Enqueue(new Win32Exception(6, "first driver failure"));
        failures.Enqueue(new Win32Exception(6, "second driver failure"));
        failures.Enqueue(new Win32Exception(6, "last driver failure (6)"));

        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);

        Assert.False(monitor.CanControl);
        Assert.Contains(prefix, monitor.UnavailableReason);
        Assert.Contains("last driver failure (6)", monitor.UnavailableReason);
        Assert.DoesNotContain("first driver failure", monitor.UnavailableReason);
        Assert.Contains(help, monitor.UnavailableReason);
        Assert.Equal(new nint[] { 1, 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(new[] { 500, 1500 }, fixture.Pauses);
        Assert.Equal(failCount ? Array.Empty<int>() : new[] { 101, 101, 101 }, fixture.Api.Destroyed);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(5, false)]
    [InlineData(50, true)]
    [InlineData(50, false)]
    [InlineData(87, true)]
    [InlineData(87, false)]
    public void OtherWin32AcquisitionErrorsAreNotRetried(int code, bool failCount)
    {
        using var fixture = new Fixture();
        var failures = failCount ? fixture.Api.CountErrors : fixture.Api.AcquisitionErrors;
        failures.Enqueue(new Win32Exception(code, "non-retryable driver failure"));

        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);

        Assert.False(monitor.CanControl);
        Assert.Contains("non-retryable driver failure", monitor.UnavailableReason);
        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void InvalidHandleTextAloneDoesNotMakeAnAcquisitionRetryable()
    {
        using var fixture = new Fixture();
        fixture.Api.AcquisitionErrors.Enqueue(new InvalidOperationException("Invalid physical monitor handle."));

        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);

        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
        Assert.Equal(101, Assert.Single(fixture.Api.Destroyed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidHandleIsNotRetriedForClonesOrMissingIdentity(bool missingIdentity)
    {
        using var fixture = new Fixture();
        fixture.Displays.Items[0] = new(1, "DISPLAY1", missingIdentity
            ? [new(PanelId, null, "Unknown", "Windows")] : [Target(PanelId), Target(OtherId)]);
        fixture.Api.Physical[1] = [0];

        Assert.All(fixture.Service.Detect().Monitors!, monitor => Assert.False(monitor.CanControl));

        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedOrInvalidVcpReadingDoesNotReacquire(bool unavailable)
    {
        using var fixture = new Fixture();
        fixture.Api.HighUnavailable = true;
        fixture.Api.VcpUnavailable = unavailable;
        fixture.Api.VcpReading = new(0, 250, 200);

        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);

        Assert.Single(fixture.Api.CountRequests);
        Assert.Equal(new[] { false, true }, fixture.Api.Reads.Select(read => read.Vcp));
        Assert.Empty(fixture.Pauses);
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData("en", "The monitor topology or identity has changed.")]
    [InlineData("fr", "La topologie ou l'identité du moniteur a changé.")]
    public void ChangedIdentityDuringPauseStopsBeforeReacquisitionOrWmiFallback(string language, string error)
    {
        using var culture = new UiCultureScope(language);
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [101, 0, 103];
        var wmi = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", wmi)], []);
        fixture.OnPause = _ => fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(OtherId)]);

        Assert.StartsWith(error, Assert.Throws<InvalidOperationException>(() => fixture.Service.Detect()).Message);

        Assert.Single(fixture.Api.CountRequests);
        Assert.Equal(new[] { 101, 103 }, fixture.Api.Destroyed);
        Assert.Empty(wmi.Events);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
        Assert.NotNull(fixture.Service.Set(PanelId, 50).Error);
    }

    [Theory]
    [InlineData("handle")]
    [InlineData("device")]
    [InlineData("instance")]
    [InlineData("clone")]
    [InlineData("duplicate")]
    [InlineData("missing")]
    [InlineData("unavailable")]
    public void RetryRejectsChangedOrUnverifiableMapping(string change)
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [0];
        fixture.OnPause = _ =>
        {
            switch (change)
            {
                case "handle": fixture.Displays.Items[0] = new(2, "DISPLAY1", [Target(PanelId)]); break;
                case "device": fixture.Displays.Items[0] = new(1, "DISPLAY2", [Target(PanelId)]); break;
                case "instance": fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(PanelId) with { DeviceInstance = OtherId }]); break;
                case "clone": fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(PanelId), Target(OtherId)]); break;
                case "duplicate": fixture.Displays.Items.Add(new(2, "DISPLAY2", [Target(PanelId)])); break;
                case "missing": fixture.Displays.Items.Clear(); break;
                case "unavailable": fixture.Displays.Fail = true; break;
            }
        };

        Assert.Throws<InvalidOperationException>(() => fixture.Service.Detect());

        Assert.Single(fixture.Api.CountRequests);
        Assert.Equal(500, Assert.Single(fixture.Pauses));
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedIdentityDuringFinalReacquisitionStopsBeforeAnyRead(bool invalidHandle)
    {
        using var fixture = new Fixture();
        fixture.Api.Acquisitions.Enqueue([0]);
        fixture.Api.Acquisitions.Enqueue([-1]);
        fixture.Api.Acquisitions.Enqueue([invalidHandle ? 0 : 101]);
        var wmi = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", wmi)], []);
        fixture.Api.AfterAcquire = () =>
        {
            if (fixture.Api.CountRequests.Count == 3)
                fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(OtherId)]);
        };

        Assert.Throws<InvalidOperationException>(() => fixture.Service.Detect());

        Assert.Equal(new nint[] { 1, 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(invalidHandle ? Array.Empty<int>() : new[] { 101 }, fixture.Api.Destroyed);
        Assert.Empty(wmi.Events);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void PersistentPartialInvalidHandlesAreCleanedIncludingTheFinalAttempt()
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [101, 0, 103];

        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);

        Assert.Equal(new nint[] { 1, 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(new[] { 500, 1500 }, fixture.Pauses);
        Assert.Equal(new[] { 101, 103, 101, 103, 101, 103 }, fixture.Api.Destroyed);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void NonRetryableFailureAfterInvalidHandleStopsImmediately()
    {
        using var fixture = new Fixture();
        fixture.Api.Acquisitions.Enqueue([0]);
        fixture.Api.Acquisitions.Enqueue([101]);
        fixture.Api.AcquisitionErrors.Enqueue(null);
        fixture.Api.AcquisitionErrors.Enqueue(new Win32Exception(50, "DDC unsupported"));

        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);

        Assert.False(monitor.CanControl);
        Assert.Contains("DDC unsupported", monitor.UnavailableReason);
        Assert.Equal(new nint[] { 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal(500, Assert.Single(fixture.Pauses));
        Assert.Equal(101, Assert.Single(fixture.Api.Destroyed));
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void DuplicateTargetsDoNotRetryInvalidHandles()
    {
        using var fixture = new Fixture();
        fixture.Displays.Items.Add(new(2, "DISPLAY2", [Target(PanelId)]));
        fixture.Api.Physical[1] = [0];
        fixture.Api.Physical[2] = [-1];

        Assert.All(fixture.Service.Detect().Monitors!, monitor => Assert.False(monitor.CanControl));

        Assert.Equal(new nint[] { 1, 2 }, fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void RecoveredHandleStillUsesTheSetTopologyGuard()
    {
        using var fixture = new Fixture();
        fixture.Api.Acquisitions.Enqueue([0]);
        fixture.Api.Acquisitions.Enqueue([101]);
        Assert.True(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(OtherId)]);

        Assert.NotNull(fixture.Service.Set(PanelId, 60).Error);

        Assert.Equal(new nint[] { 1, 1 }, fixture.Api.CountRequests);
        Assert.Equal((101, false), Assert.Single(fixture.Api.Reads));
        Assert.Equal(500, Assert.Single(fixture.Pauses));
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void AdoptionExceptionDisposesWrappedAndUnwrappedHandles()
    {
        var api = new FakeApi();
        api.Physical[1] = [101, 0, 103];
        Assert.Throws<InvalidOperationException>(() => PhysicalMonitorSet.Acquire(api, 1));
        Assert.Equal(new[] { 101, 103 }, api.Destroyed);
    }

    [Fact]
    public void CleanupContinuesWhenDestroyReportsFailure()
    {
        var api = new FakeApi { FailDestroy = true };
        api.Physical[1] = [101, 102];
        var physical = PhysicalMonitorSet.Acquire(api, 1);
        physical.Dispose();
        physical.Dispose();
        Assert.Equal(new[] { 101, 102 }, api.Destroyed);
    }

    [Fact]
    public void DetectionFailureReleasesPreviousHandlesAndInvalidatesOldIds()
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Displays.Fail = true;
        Assert.Throws<InvalidOperationException>(() => fixture.Service.Detect());
        Assert.Equal(101, Assert.Single(fixture.Api.Destroyed));
        Assert.NotNull(fixture.Service.Set(PanelId, 50).Error);
    }

    [Fact]
    public void ProbeExceptionKeepsTheMonitorVisibleAndDisposesItsHandleAtShutdown()
    {
        using var fixture = new Fixture();
        fixture.Api.ThrowRead = true;
        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);
        Assert.False(monitor.CanControl);
        Assert.Contains("DDC/CI", monitor.UnavailableReason!);
        fixture.Service.Dispose();
        Assert.Equal(101, Assert.Single(fixture.Api.Destroyed));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void OutOfRangeRequestsNeverWrite(int percent)
    {
        using var fixture = new Fixture();
        fixture.Service.Detect();
        Assert.NotNull(fixture.Service.Set(PanelId, percent).Error);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void UnknownIdNeverWrites()
    {
        using var fixture = new Fixture();
        Assert.NotNull(fixture.Service.Set(PanelId, 50).Error);
        fixture.Service.Detect();
        Assert.NotNull(fixture.Service.Set(OtherId, 50).Error);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void ClonesStayVisibleWithoutAssigningPhysicalHandlesByIndex()
    {
        using var culture = new UiCultureScope("fr");
        using var fixture = new Fixture();
        fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(PanelId), Target(OtherId)]);
        fixture.Api.Physical[1] = [101, 102];
        var monitors = fixture.Service.Detect().Monitors!;
        Assert.Equal(2, monitors.Count);
        Assert.All(monitors, monitor => Assert.False(monitor.CanControl));
        Assert.All(monitors, monitor => Assert.Contains("clonés", monitor.UnavailableReason!));
        Assert.Empty(fixture.Api.Reads);
        Assert.NotNull(fixture.Service.Set(PanelId, 50).Error);
        Assert.Empty(fixture.Api.Writes);
        fixture.Service.Dispose();
        Assert.Equal(new[] { 101, 102 }, fixture.Api.Destroyed);
        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
    }

    [Fact]
    public void MultiplePhysicalHandlesForOneTargetAreNotAssignedArbitrarily()
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [101, 102];
        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        Assert.Empty(fixture.Api.Reads);
        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
    }

    [Fact]
    public void DuplicateWindowsIdentitiesAreNeverControllable()
    {
        using var fixture = new Fixture();
        fixture.Displays.Items.Add(new(2, "DISPLAY2", [Target(PanelId)]));
        fixture.Api.Physical[2] = [202];
        var monitors = fixture.Service.Detect().Monitors!;
        Assert.Equal(2, monitors.Select(monitor => monitor.Id).Distinct().Count());
        Assert.All(monitors, monitor => Assert.False(monitor.CanControl));
        Assert.Empty(fixture.Api.Reads);
    }

    [Fact]
    public void WmiFailureDoesNotRemoveWorkingDdcMonitors()
    {
        using var culture = new UiCultureScope("fr");
        using var fixture = new Fixture();
        fixture.Wmi.Fail = true;
        var response = fixture.Service.Detect();
        Assert.True(Assert.Single(response.Monitors!).CanControl);
        Assert.Contains("WMI indisponible", response.Warning!);
    }

    [Fact]
    public void WmiOnlyUsesTheExactInstanceAndReturnsDiscreteReadback()
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [];
        var panel = new FakeWmiControl { Levels = [20, 60, 100] };
        var other = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(OtherId + "_0", other), new(PanelId + "_0", panel)],
            [new(OtherId + "_0", "Other panel"), new(PanelId + "_0", "Exact panel")]);
        var monitor = Assert.Single(fixture.Service.Detect().Monitors!);
        Assert.Equal("Exact panel", monitor.Name);
        Assert.Equal(PanelId, monitor.Id);
        Assert.Equal(20u, monitor.Minimum);
        Assert.Equal(100u, monitor.Maximum);
        Assert.Equal([0, 50, 100], monitor.Levels!);
        var response = fixture.Service.Set(PanelId, 75);
        Assert.Equal(50, response.Brightness);
        Assert.NotNull(response.Warning);
        Assert.Equal(new[] { "read", "read", "write:80", "read" }, panel.Events);
        Assert.Empty(other.Events);
        Assert.Empty(fixture.Api.Writes);
        Assert.Single(fixture.Api.CountRequests);
        Assert.Empty(fixture.Pauses);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrNonMatchingIdentityCannotUseAnArbitraryWmiPanel(bool missingIdentity)
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [];
        if (missingIdentity)
            fixture.Displays.Items[0] = new(1, "DISPLAY1", [new(PanelId, null, "Unknown", "Windows")]);
        var control = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(OtherId + "_0", control)], []);
        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        Assert.Empty(control.Events);
    }

    [Fact]
    public void AmbiguousWmiInstancesAreRejected()
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [];
        var control = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", control), new(PanelId + "_1", control)], []);
        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        Assert.Empty(control.Events);
    }

    [Fact]
    public void ExactWmiPanelCanBeControlledInACloneGroupWithoutDdc()
    {
        using var fixture = new Fixture();
        fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(PanelId), Target(OtherId)]);
        fixture.Api.Physical[1] = [101, 102];
        var control = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", control)], []);
        var response = fixture.Service.Detect();
        Assert.True(response.Monitors!.Single(monitor => monitor.Id == PanelId).CanControl);
        Assert.False(response.Monitors!.Single(monitor => monitor.Id == OtherId).CanControl);
        Assert.Null(fixture.Service.Set(PanelId, 50).Error);
        Assert.Empty(fixture.Api.Reads);
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void OneWmiInstanceCannotBeAssignedToTwoWindowsIdentities()
    {
        using var fixture = new Fixture();
        fixture.Displays.Items.Add(new(2, "DISPLAY2", [Target(PanelId + "_0")]));
        fixture.Api.Physical[1] = [];
        fixture.Api.Physical[2] = [];
        var control = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", control)], []);
        Assert.All(fixture.Service.Detect().Monitors!, monitor => Assert.False(monitor.CanControl));
        Assert.Empty(control.Events);
    }

    [Fact]
    public void NewWmiIdentityAmbiguityPreventsWritingAfterDetection()
    {
        using var fixture = new Fixture();
        fixture.Api.Physical[1] = [];
        var control = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", control)], []);
        Assert.True(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        fixture.Displays.Items.Add(new(2, "DISPLAY2", [Target(PanelId + "_0")]));
        Assert.NotNull(fixture.Service.Set(PanelId, 50).Error);
        Assert.Equal("read", Assert.Single(control.Events));
    }

    [Fact]
    public void TargetWithoutHmonitorStaysVisibleAndCanUseExactWmi()
    {
        using var fixture = new Fixture();
        fixture.Displays.Items[0] = new(0, "DISPLAY1", [Target(PanelId)]);
        Assert.False(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        var control = new FakeWmiControl();
        fixture.Wmi.Discovery = new([new(PanelId + "_0", control)], []);
        Assert.True(Assert.Single(fixture.Service.Detect().Monitors!).CanControl);
        Assert.Null(fixture.Service.Set(PanelId, 50).Error);
        Assert.Empty(fixture.Api.Lifetime);
    }

    [Fact]
    public void ChangedTopologyPreventsAnyWrite()
    {
        using var culture = new UiCultureScope("fr");
        using var fixture = new Fixture();
        fixture.Service.Detect();
        fixture.Displays.Items[0] = new(1, "DISPLAY1", [Target(OtherId)]);
        Assert.Contains("identité", fixture.Service.Set(PanelId, 60).Error!);
        Assert.Empty(fixture.Api.Writes);
    }

    internal static DisplayTarget Target(string id) => new(id, id, "Test monitor", "DisplayPort");

    internal sealed class Fixture : IDisposable
    {
        internal FakeApi Api { get; } = new();
        internal FakeDisplays Displays { get; } = new();
        internal FakeWmi Wmi { get; } = new();
        internal HardwareService Service { get; }
        internal List<int> Pauses { get; } = [];
        internal List<int> ReadbackPauses { get; } = [];
        internal List<int> PreReadPauses { get; } = [];
        internal Action<int>? OnPause { get; set; }

        internal Fixture() => Service = new(Api, Displays, Wmi, milliseconds =>
        {
            Pauses.Add(milliseconds);
            OnPause?.Invoke(milliseconds);
        }, milliseconds => (Api.Writes.Count > 0 ? ReadbackPauses : PreReadPauses).Add(milliseconds));
        public void Dispose() => Service.Dispose();
    }

    internal sealed class FakeDisplays : IDisplaySource
    {
        internal List<LogicalDisplay> Items { get; } = [new(1, "DISPLAY1", [Target(PanelId)])];
        internal bool Fail { get; set; }
        public DisplayDiscovery Read() => Fail ? throw new InvalidOperationException("topology unavailable") : new(Items.ToArray());
    }

    internal sealed class FakeWmi : IWmiSource
    {
        internal bool Fail { get; set; }
        internal WmiDiscovery Discovery { get; set; } = new([], []);
        public WmiDiscovery Read() => Fail ? throw new InvalidOperationException("provider missing") : Discovery;
    }

    internal sealed class FakeWmiControl : IBrightnessControl
    {
        internal List<string> Events { get; } = [];
        internal byte[] Levels { get; set; } = [0, 100];
        public IReadOnlyList<byte>? DiscreteLevels => Levels;
        private uint current = 60;

        public BrightnessReading Read()
        {
            Events.Add("read");
            return new(Levels.Min(), current, Levels.Max());
        }

        public void Write(uint value)
        {
            Events.Add($"write:{value}");
            current = BrightnessRange.NearestLevel(Levels, value);
        }
    }

    internal sealed class FakeApi : IMonitorApi
    {
        internal Dictionary<nint, int[]> Physical { get; } = new() { [1] = [101] };
        internal Queue<int[]> Acquisitions { get; } = new();
        internal Queue<Exception?> CountErrors { get; } = new();
        internal Queue<Exception?> AcquisitionErrors { get; } = new();
        internal Action? AfterAcquire { get; set; }
        internal List<nint> CountRequests { get; } = [];
        internal List<(int Handle, bool Vcp)> Reads { get; } = [];
        internal List<(int Handle, bool Vcp, uint Value)> Writes { get; } = [];
        internal List<int> Destroyed { get; } = [];
        internal List<string> Lifetime { get; } = [];
        internal BrightnessReading Reading { get; set; } = new(20, 120, 220);
        internal BrightnessReading VcpReading { get; set; } = new(0, 100, 200);
        internal bool HighUnavailable { get; set; }
        internal bool VcpUnavailable { get; set; }
        internal bool FailAcquire { get; set; }
        internal bool FailDestroy { get; set; }
        internal bool ThrowRead { get; set; }
        internal bool FailWrite { get; set; }
        internal bool FailReadback { get; set; }
        internal int ReadbackFailures { get; set; }
        internal int PreReadFailures { get; set; }
        internal uint? AppliedValue { get; set; }

        public uint GetPhysicalCount(nint monitor)
        {
            CountRequests.Add(monitor);
            if (CountErrors.TryDequeue(out var error) && error is not null)
                throw error;
            if (Acquisitions.TryDequeue(out var physical))
                Physical[monitor] = physical;
            return (uint)Physical[monitor].Length;
        }

        public void GetPhysicalMonitors(nint monitor, NativePhysicalMonitor[] monitors)
        {
            Lifetime.Add("acquire");
            for (var index = 0; index < monitors.Length; index++)
                monitors[index] = new() { Handle = Physical[monitor][index], Description = "Simulated physical monitor" };
            AfterAcquire?.Invoke();
            if (AcquisitionErrors.TryDequeue(out var error) && error is not null)
                throw error;
            if (FailAcquire)
                throw new InvalidOperationException("partial acquisition");
        }

        public bool DestroyPhysicalMonitor(nint handle)
        {
            Destroyed.Add((int)handle);
            Lifetime.Add($"destroy:{handle}");
            return !FailDestroy;
        }

        public bool TryRead(SafePhysicalMonitorHandle handle, bool useVcp,
            out BrightnessReading reading, out string? error)
        {
            Reads.Add(((int)handle.DangerousGetHandle(), useVcp));
            if (ThrowRead || (FailReadback && Writes.Count > 0))
                throw new InvalidOperationException("read failed");
            reading = useVcp ? VcpReading : Reading;
            if (Writes.Count == 0 && PreReadFailures > 0)
            {
                PreReadFailures--;
                error = "DDC/CI invalid command field (-1071241847)";
                return false;
            }
            if (Writes.Count > 0 && ReadbackFailures > 0)
            {
                ReadbackFailures--;
                error = "DDC/CI invalid command field (-1071241847)";
                return false;
            }
            error = HighUnavailable && !useVcp ? "high level unavailable"
                : VcpUnavailable && useVcp ? "VCP unavailable" : null;
            return error is null;
        }

        public void Write(SafePhysicalMonitorHandle handle, bool useVcp, uint value)
        {
            Writes.Add(((int)handle.DangerousGetHandle(), useVcp, value));
            if (FailWrite)
                throw new InvalidOperationException("write failed");
            if (useVcp)
                VcpReading = VcpReading with { Current = AppliedValue ?? value };
            else
                Reading = Reading with { Current = AppliedValue ?? value };
        }
    }
}

internal sealed class UiCultureScope : IDisposable
{
    private readonly CultureInfo previousCulture = CultureInfo.CurrentUICulture;

    internal UiCultureScope(string language) =>
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

    public void Dispose() => CultureInfo.CurrentUICulture = previousCulture;
}