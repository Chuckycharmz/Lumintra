using System.Buffers.Binary;
using Xunit;

namespace Lumintra.Services.Tests;

public sealed class StartupServiceTests
{
    private const string Executable = @"C:\Apps With Spaces\Lumintra.exe";
    private const string Command = "\"" + Executable + "\" --startup";

    [Theory]
    [InlineData("en", "Windows has disabled Lumintra startup.", "The Windows approval state is unknown.")]
    [InlineData("fr", "Windows a désactivé le démarrage de Lumintra.", "L'état d'autorisation Windows est inconnu.")]
    public void ApprovalWarningsUseCurrentCultureWithoutMutations(string language, string veto, string unknown)
    {
        using var culture = new UiCultureScope(language);
        var vetoRegistry = new FakeRegistry { Run = Command, RunApproval = ApprovalBytes(3) };
        var vetoService = new StartupService(vetoRegistry, () => Executable);
        Assert.StartsWith(veto, vetoService.Read().Warning);
        Assert.StartsWith(veto, Assert.Throws<InvalidOperationException>(() => vetoService.SetEnabled(true)).Message);
        Assert.Equal(0, vetoRegistry.Mutations);
        var unknownRegistry = new FakeRegistry { Run = Command, RunApproval = ApprovalBytes(99) };
        var unknownService = new StartupService(unknownRegistry, () => Executable);
        Assert.StartsWith(unknown, unknownService.Read().Warning);
        Assert.StartsWith(unknown, Assert.Throws<InvalidOperationException>(() => unknownService.SetEnabled(true)).Message);
        Assert.Equal(0, unknownRegistry.Mutations);
    }

    [Theory]
    [InlineData("en", "The Lumintra startup entry does not match", "Unable to check startup:", "Launch Lumintra using its apphost .exe")]
    [InlineData("fr", "L'entrée de démarrage Lumintra ne correspond pas", "Impossible de vérifier le démarrage :", "Lancez Lumintra avec son exécutable apphost .exe")]
    public void StartupErrorsUseCurrentCultureWithoutMutations(string language, string stale, string denied, string apphost)
    {
        using var culture = new UiCultureScope(language);
        var staleRegistry = new FakeRegistry { Run = @"C:\Old\Lumintra.exe" };
        Assert.StartsWith(stale, new StartupService(staleRegistry, () => Executable).Read().Warning);
        var deniedRegistry = new FakeRegistry { Denied = true };
        Assert.StartsWith(denied, new StartupService(deniedRegistry, () => Executable).Read().Warning);
        Assert.StartsWith(apphost, Assert.Throws<InvalidOperationException>(() => AppHostPath.Validate(null)).Message);
        Assert.Equal(0, staleRegistry.Mutations);
        Assert.Equal(0, deniedRegistry.Mutations);
    }

    [Fact]
    public void EnableUsesQuotedApphostAndDisableRemovesOnlyRunEntry()
    {
        var registry = new FakeRegistry();
        var service = new StartupService(registry, () => Executable);
        Assert.Equal(new StartupState(false, null), service.Read());
        service.SetEnabled(true);
        Assert.Equal(Command, registry.Run);
        Assert.Equal(new StartupState(true, null), service.Read());
        service.SetEnabled(false);
        Assert.Null(registry.Run);
        Assert.Equal(2, registry.Mutations);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(7, false)]
    [InlineData(7, true)]
    public void WindowsVetoIsActionableAndNeverOverwritten(int state, bool run32)
    {
        var bytes = ApprovalBytes(state);
        var registry = new FakeRegistry { Run = Command, RunApproval = run32 ? null : bytes, Run32Approval = run32 ? bytes : null };
        var service = new StartupService(registry, () => Executable);
        var before = bytes.ToArray();
        Assert.Equal(new StartupState(false, StartupService.WindowsVetoWarning), service.Read());
        Assert.Equal(StartupService.WindowsVetoWarning, Assert.Throws<InvalidOperationException>(() => service.SetEnabled(true)).Message);
        Assert.Equal(0, registry.Mutations);
        Assert.Equal(before, bytes);
        service.SetEnabled(false);
        Assert.Null(registry.Run);
        Assert.Equal(before, bytes);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    public void ApprovedStartupIsEnabledWithoutTouchingApprovalBytes(int state)
    {
        var bytes = ApprovalBytes(state);
        var before = bytes.ToArray();
        var registry = new FakeRegistry { RunApproval = bytes, Run32Approval = bytes };
        var service = new StartupService(registry, () => Executable);
        service.SetEnabled(true);
        Assert.True(service.Read().Enabled);
        Assert.Equal(before, bytes);
    }

    [Fact]
    public void UnknownOrMalformedApprovalFailsClosed()
    {
        foreach (var value in new object[] { ApprovalBytes(99), new byte[] { 2 }, "invalid" })
        {
            var registry = new FakeRegistry { Run = Command, RunApproval = value };
            var service = new StartupService(registry, () => Executable);
            Assert.Equal(new StartupState(false, StartupService.UnknownApprovalWarning), service.Read());
            Assert.Throws<InvalidOperationException>(() => service.SetEnabled(true));
            Assert.Equal(0, registry.Mutations);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\dotnet\dotnet.exe")]
    [InlineData(@"C:\dotnet\DOTNET.EXE")]
    [InlineData(@"C:\Apps\Lumintra.dll")]
    [InlineData("Lumintra.exe")]
    [InlineData("C:\\Apps\\bad\"name.exe")]
    public void InvalidApphostIsRejectedBeforeRegistryMutation(string? path)
    {
        var registry = new FakeRegistry { Run = Command };
        var service = new StartupService(registry, () => path);
        Assert.False(service.Read().Enabled);
        Assert.NotNull(service.Read().Warning);
        Assert.Throws<InvalidOperationException>(() => service.SetEnabled(true));
        Assert.Equal(0, registry.Mutations);
    }

    [Fact]
    public void StaleRunCommandIsNotReportedAsEnabled()
    {
        var registry = new FakeRegistry { Run = @"C:\Old\Lumintra.exe" };
        var service = new StartupService(registry, () => Executable);
        Assert.False(service.Read().Enabled);
        Assert.NotNull(service.Read().Warning);
        service.SetEnabled(true);
        Assert.True(service.Read().Enabled);
    }

    [Fact]
    public void StartupPathUpdatedWhenMoved()
    {
        var registry = new FakeRegistry { Run = "\"C:\\Old Place\\Lumintra.exe\" --startup" };
        var service = new StartupService(registry, () => Executable, isSingleFile: () => true);
        Assert.True(service.UpdatePathIfMoved());
        Assert.Equal(Command, registry.Run);
        Assert.Equal(new StartupState(true, null), service.Read());
        Assert.False(service.UpdatePathIfMoved());
        Assert.Equal(1, registry.Mutations);
    }

    [Fact]
    public void StartupPathIsNotCreatedOrForcedWhenDisabledOrVetoed()
    {
        var missing = new FakeRegistry();
        Assert.False(new StartupService(missing, () => Executable, isSingleFile: () => true).UpdatePathIfMoved());
        var vetoed = new FakeRegistry { Run = @"""C:\Old\Lumintra.exe"" --startup", RunApproval = ApprovalBytes(3) };
        Assert.False(new StartupService(vetoed, () => Executable, isSingleFile: () => true).UpdatePathIfMoved());
        Assert.Equal(0, missing.Mutations + vetoed.Mutations);
    }

    [Fact]
    public void StartupPathRepairSkippedWhenNotSingleFile()
    {
        const string original = "\"C:\\Users\\me\\Programs\\Lumintra.exe\" --startup";
        var registry = new FakeRegistry { Run = original };
        var service = new StartupService(registry, () => @"C:\repo\src\Lumintra\bin\Release\net10.0-windows\Lumintra.exe",
            isSingleFile: () => false);
        Assert.False(service.UpdatePathIfMoved());
        Assert.Equal(original, registry.Run);
        Assert.Equal(0, registry.Mutations);
        Assert.False(service.Read().Enabled);
        Assert.NotNull(service.Read().Warning);
    }

    [Fact]
    public void ReadAccessFailureIsAWarningAndWriteFailureIsPropagated()
    {
        var registry = new FakeRegistry { Denied = true };
        var service = new StartupService(registry, () => Executable);
        Assert.False(service.Read().Enabled);
        Assert.NotNull(service.Read().Warning);
        Assert.Throws<UnauthorizedAccessException>(() => service.SetEnabled(true));
    }

    private static byte[] ApprovalBytes(int state)
    {
        var bytes = Enumerable.Repeat((byte)123, 12).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes, state);
        return bytes;
    }

    private sealed class FakeRegistry : IStartupRegistry
    {
        public object? Run { get; set; }
        public object? RunApproval { get; init; }
        public object? Run32Approval { get; init; }
        public bool Denied { get; init; }
        public int Mutations { get; private set; }
        public object? ReadRun() => Denied ? throw new UnauthorizedAccessException() : Run;
        public object? ReadApproval(bool run32) => Denied ? throw new UnauthorizedAccessException() : run32 ? Run32Approval : RunApproval;
        public void WriteRun(string command) { Run = command; Mutations++; }
        public void DeleteRun() { Run = null; Mutations++; }
    }
}