using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumintra.Core;
using Xunit;

namespace Lumintra.Hardware.Tests;

public class HardwareServerTests
{
    [Theory]
    [InlineData("en", "Invalid JSON request.")]
    [InlineData("fr", "Requete JSON invalide.")]
    public void MalformedFieldsUseValidatedLanguageBeforeRequestDeserialization(string language, string expected)
    {
        using var culture = new UiCultureScope(language == "en" ? "fr" : "en");
        var service = new FakeService();
        using var input = new StringReader(JsonSerializer.Serialize(new
        {
            Command = "set", MonitorId = "panel", Percent = 1.5, language
        }));
        using var output = new StringWriter();
        HardwareServer.Run(service, input, output);
        Assert.Equal(expected, Assert.Single(Responses(output)).Error);
        Assert.Equal(0, service.SetCount);
    }

    [Theory]
    [InlineData("en", "set", "set requires MonitorId and Percent between 0 and 100.")]
    [InlineData("fr", "set", "set exige MonitorId et Percent entre 0 et 100.")]
    [InlineData("en", "unknown", "Unknown command. Allowed commands: detect, set.")]
    [InlineData("fr", "unknown", "Commande inconnue. Commandes permises : detect, set.")]
    public void ProtocolErrorsUseRequestLanguage(string language, string command, string expected)
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language == "en" ? "fr" : "en");
            var ambientCulture = CultureInfo.CurrentUICulture;
            using var input = new StringReader(JsonSerializer.Serialize(new HardwareRequest(command, Language: language)));
            using var output = new StringWriter();
            HardwareServer.Run(new FakeService(), input, output);
            Assert.Equal(expected, Assert.Single(Responses(output)).Error);
            Assert.Same(ambientCulture, CultureInfo.CurrentUICulture);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("de")]
    [InlineData("fr-CA")]
    [InlineData("FR")]
    [InlineData("")]
    [InlineData(null)]
    public void InvalidLanguageDoesNotInvokeHardware(string? language)
    {
        var service = new FakeService();
        using var input = new StringReader(JsonSerializer.Serialize(new { Command = "detect", Language = language }));
        using var output = new StringWriter();
        HardwareServer.Run(service, input, output);
        Assert.Equal("Language must be en or fr.", Assert.Single(Responses(output)).Error);
        Assert.Equal(0, service.DetectCount);
    }

    [Fact]
    public void RequestCultureDoesNotLeakToFollowingRequestsOrCaller()
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");
            var service = new FakeService();
            using var input = new StringReader("""
                {"Command":"detect","Language":"fr"}
                {"Command":"set","MonitorId":"panel","Percent":42,"Language":"en"}
                {"Command":"detect"}
                {
                """);
            using var output = new StringWriter();
            HardwareServer.Run(service, input, output);
            Assert.Equal(new[] { "fr", "en", "en" }, service.Languages);
            Assert.Equal("Invalid JSON request.", Responses(output)[3].Error);
            Assert.Equal("fr-CA", CultureInfo.CurrentUICulture.Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    [Fact]
    public void PublicEntryPointHasTheRequestedSignature()
    {
        var entry = typeof(HardwareServer).GetMethod("Run", Type.EmptyTypes);
        Assert.NotNull(entry);
        Assert.True(entry.IsStatic);
        Assert.Equal(typeof(void), entry.ReturnType);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("")]
    [InlineData("{\"Command\":\"unknown\"}")]
    [InlineData("{\"Command\":\"set\"}")]
    [InlineData("{\"Command\":\"set\",\"MonitorId\":\"panel\",\"Percent\":101}")]
    [InlineData("{\"Command\":\"set\",\"MonitorId\":\"panel\",\"Percent\":-1}")]
    [InlineData("{\"Command\":\"set\",\"MonitorId\":\"panel\",\"Percent\":1.5}")]
    public void InvalidRequestReturnsOneJsonErrorAndContinues(string request)
    {
        var service = new FakeService();
        using var input = new StringReader(request + "\n{\"command\":\"detect\"}\n");
        using var output = new StringWriter();
        HardwareServer.Run(service, input, output);
        var responses = Responses(output);
        Assert.Equal(2, responses.Length);
        Assert.NotNull(responses[0].Error);
        Assert.Null(responses[1].Error);
        Assert.Single(responses[1].Monitors!);
        Assert.Equal(1, service.DetectCount);
        Assert.Equal(0, service.SetCount);
        Assert.True(service.Disposed);
    }

    [Fact]
    public void SetReturnsJsonSerializedResponse()
    {
        var service = new FakeService();
        using var input = new StringReader(JsonSerializer.Serialize(new HardwareRequest("set", "panel", 42)) + "\n");
        using var output = new StringWriter();
        HardwareServer.Run(service, input, output);
        Assert.Equal(42, Assert.Single(Responses(output)).Brightness);
        Assert.Equal(1, service.SetCount);
        Assert.True(service.Disposed);
    }

    [Fact]
    public void ServiceExceptionIsJsonAndDoesNotStopTheLoop()
    {
        var service = new FakeService { ThrowDetect = true };
        using var input = new StringReader("{\"Command\":\"detect\"}\n{\"Command\":\"set\",\"MonitorId\":\"panel\",\"Percent\":42}\n");
        using var output = new StringWriter();
        HardwareServer.Run(service, input, output);
        var responses = Responses(output);
        Assert.Equal("simulated failure", responses[0].Error);
        Assert.Equal(42, responses[1].Brightness);
        Assert.True(service.Disposed);
    }

    [Fact]
    public void EofDisposesPhysicalHandlesOwnedByTheService()
    {
        using var fixture = new HardwareServiceTests.Fixture();
        using var input = new StringReader("{\"Command\":\"detect\"}\n");
        using var output = new StringWriter();
        HardwareServer.Run(fixture.Service, input, output);
        Assert.Equal(101, Assert.Single(fixture.Api.Destroyed));
        Assert.Empty(fixture.Api.Writes);
    }

    [Fact]
    public void BrokenOutputStillDisposesService()
    {
        var service = new FakeService();
        using var input = new StringReader("{\"Command\":\"detect\"}\n");
        using var output = new BrokenWriter();
        Assert.Throws<IOException>(() => HardwareServer.Run(service, input, output));
        Assert.True(service.Disposed);
    }

    [Fact]
    public void BrokenInputStillDisposesService()
    {
        var service = new FakeService();
        using var input = new BrokenReader();
        using var output = new StringWriter();
        Assert.Throws<IOException>(() => HardwareServer.Run(service, input, output));
        Assert.True(service.Disposed);
    }

    [Fact]
    public void InterfacePathPreservesTheEntireDeviceInstance()
    {
        Assert.Equal(@"DISPLAY\ABC123\4&123&0&UID456", DisplayIdentity.FromInterfacePath(
            @"\\?\display#abc123#4&123&0&UID456#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}"));
        Assert.Null(DisplayIdentity.FromInterfacePath(@"DISPLAY\ABC123\4&123&0&UID456"));
        Assert.Null(DisplayIdentity.FromInterfacePath(@"\\?\DISPLAY#ABC123#INSTANCE#not-a-guid"));
    }

    [Theory]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_A", true)]
    [InlineData(@"display\abc123\instance_a_0", true)]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_A_12", true)]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_B_0", false)]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_A_0_extra", false)]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_A_suffix", false)]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_A_", false)]
    [InlineData(@"DISPLAY\ABC123\INSTANCE_AB_0", false)]
    public void WmiMatchIsExactApartFromTheDocumentedInstanceSuffix(string instance, bool expected) =>
        Assert.Equal(expected, DisplayIdentity.MatchesWmi(@"DISPLAY\ABC123\INSTANCE_A", instance));

    [Fact]
    public void WmiNamesStopAtTheFirstNullCharacter() =>
        Assert.Equal("Panel", WmiSource.DecodeName([80, 97, 110, 101, 108, 0, 88]));

    [Fact]
    public void ActiveTargetsWithoutHmonitorAreRetainedWithoutDuplicatingMappedSources()
    {
        var first = HardwareServiceTests.Target(@"DISPLAY\TEST\FIRST");
        var second = HardwareServiceTests.Target(@"DISPLAY\TEST\SECOND");
        var displays = new List<LogicalDisplay> { new(1, "display1", [first]) };
        var configured = new Dictionary<string, List<DisplayTarget>>
        {
            ["DISPLAY1"] = [first],
            ["DISPLAY2"] = [second]
        };
        WindowsDisplaySource.IncludeUnmappedTargets(displays, configured);
        Assert.Equal(2, displays.Count);
        Assert.Equal((nint)0, displays[1].Handle);
        Assert.Equal(second, Assert.Single(displays[1].Targets));
    }

    [Fact]
    public void NativeExportsResolveWithoutCallingMonitorFunctions()
    {
        var nativeTypes = new[] { typeof(WindowsMonitorApi), typeof(WindowsDisplaySource) };
        foreach (var type in nativeTypes)
        {
            foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
            {
                var import = method.GetCustomAttribute<DllImportAttribute>();
                if (import is null)
                    continue;
                var library = NativeLibrary.Load(import.Value);
                try
                {
                    var export = import.EntryPoint ?? method.Name;
                    if (!import.ExactSpelling && import.CharSet == CharSet.Unicode)
                        export += "W";
                    Assert.True(NativeLibrary.TryGetExport(library, export, out _), export);
                }
                finally
                {
                    NativeLibrary.Free(library);
                }
            }
        }
    }

    [Fact]
    public void InteropStructuresHaveTheWindowsSdkLayout()
    {
        Assert.Equal(20, Marshal.SizeOf<WindowsDisplaySource.PathSource>());
        Assert.Equal(48, Marshal.SizeOf<WindowsDisplaySource.PathTarget>());
        Assert.Equal(72, Marshal.SizeOf<WindowsDisplaySource.DisplayPath>());
        Assert.Equal(64, Marshal.SizeOf<WindowsDisplaySource.DisplayMode>());
        Assert.Equal(84, Marshal.SizeOf<WindowsDisplaySource.SourceDeviceName>());
        Assert.Equal(420, Marshal.SizeOf<WindowsDisplaySource.TargetDeviceName>());
        Assert.Equal(104, Marshal.SizeOf<WindowsDisplaySource.MonitorInfo>());
        Assert.Equal(840, Marshal.SizeOf<WindowsDisplaySource.DisplayDevice>());
        Assert.Equal(256 + IntPtr.Size, Marshal.SizeOf<NativePhysicalMonitor>());
        Assert.Equal((nint)20, Marshal.OffsetOf<WindowsDisplaySource.DisplayPath>("Target"));
        Assert.Equal((nint)36, Marshal.OffsetOf<WindowsDisplaySource.TargetDeviceName>("FriendlyName"));
    }

    private static HardwareResponse[] Responses(StringWriter output) => output.ToString()
        .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
        .Select(line => JsonSerializer.Deserialize<HardwareResponse>(line)!).ToArray();

    private sealed class FakeService : IHardwareService
    {
        internal bool Disposed { get; private set; }
        internal bool ThrowDetect { get; init; }
        internal int DetectCount { get; private set; }
        internal int SetCount { get; private set; }
        internal List<string> Languages { get; } = [];

        public HardwareResponse Detect()
        {
            Languages.Add(CultureInfo.CurrentUICulture.Name);
            DetectCount++;
            if (ThrowDetect)
                throw new InvalidOperationException("simulated failure");
            return new(Monitors: [new("panel", "Test \"panel\"", "Simulated", 50, null)]);
        }

        public HardwareResponse Set(string monitorId, int percent)
        {
            Languages.Add(CultureInfo.CurrentUICulture.Name);
            Assert.Equal("panel", monitorId);
            SetCount++;
            return new(Brightness: percent);
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class BrokenWriter : StringWriter
    {
        public override void WriteLine(string? value) => throw new IOException("broken pipe");
    }

    private sealed class BrokenReader : StringReader
    {
        internal BrokenReader() : base("") { }
        public override string? ReadLine() => throw new IOException("broken input");
    }
}