using System.Buffers.Binary;
using System.Security;
using Lumintra.Core;
using Microsoft.Win32;

namespace Lumintra.Services;

public record StartupState(bool Enabled, string? Warning);

public sealed class StartupService
{
    internal static string WindowsVetoWarning => LocalizedText.Choose(
        "Windows has disabled Lumintra startup. Open Windows Settings > Apps > Startup manually and enable Lumintra.",
        "Windows a désactivé le démarrage de Lumintra. Ouvrez manuellement Paramètres Windows > Applications > Démarrage et activez Lumintra.");
    internal static string UnknownApprovalWarning => LocalizedText.Choose(
        "The Windows approval state is unknown. Check Windows Settings > Apps > Startup manually before trying again.",
        "L'état d'autorisation Windows est inconnu. Vérifiez manuellement Paramètres Windows > Applications > Démarrage avant de réessayer.");
    private readonly IStartupRegistry registry;
    private readonly Func<string?> processPath;
    private readonly Func<bool> isSingleFile;

    public StartupService() : this(new StartupRegistry(), () => Environment.ProcessPath) { }

    internal StartupService(IStartupRegistry registry, Func<string?> processPath, Func<bool>? isSingleFile = null)
    {
        this.registry = registry;
        this.processPath = processPath;
        // Bundled assemblies have no file location: only the published single-file Lumintra.exe repairs the entry,
        // so launching a build output (bin\Debug, bin\Release) never moves the user's startup entry.
        this.isSingleFile = isSingleFile ?? (() => string.IsNullOrEmpty(typeof(StartupService).Assembly.Location));
    }

    public StartupState Read()
    {
        try
        {
            var warning = ReadApprovalWarning();
            if (warning is not null)
                return new(false, warning);
            var value = registry.ReadRun();
            if (value is null)
                return new(false, null);
            var expected = StartupCommand();
            return value is string command && string.Equals(command, expected, StringComparison.OrdinalIgnoreCase)
                ? new(true, null)
                : new(false, LocalizedText.Choose(
                    "The Lumintra startup entry does not match this executable. Re-enable startup in Lumintra to update it.",
                    "L'entrée de démarrage Lumintra ne correspond pas à cet exécutable. Réactivez le démarrage dans Lumintra pour la mettre à jour."));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            return new(false, LocalizedText.Choose(
                $"Unable to check startup: {exception.Message}", $"Impossible de vérifier le démarrage : {exception.Message}"));
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            registry.DeleteRun();
            return;
        }
        var command = StartupCommand();
        var warning = ReadApprovalWarning();
        if (warning is not null)
            throw new InvalidOperationException(warning);
        registry.WriteRun(command);
    }

    public bool UpdatePathIfMoved()
    {
        if (!isSingleFile() || registry.ReadRun() is not string current)
            return false;
        var command = StartupCommand();
        if (string.Equals(current, command, StringComparison.OrdinalIgnoreCase) || ReadApprovalWarning() is not null)
            return false;
        registry.WriteRun(command);
        return true;
    }

    private string StartupCommand() => $"\"{AppHostPath.Validate(processPath())}\" --startup";

    private string? ReadApprovalWarning()
    {
        var run = ApprovalState(registry.ReadApproval(run32: false));
        var run32 = ApprovalState(registry.ReadApproval(run32: true));
        if (run == Approval.Disabled || run32 == Approval.Disabled)
            return WindowsVetoWarning;
        return run == Approval.Unknown || run32 == Approval.Unknown ? UnknownApprovalWarning : null;
    }

    private static Approval ApprovalState(object? value) => value switch
    {
        null => Approval.Enabled,
        byte[] { Length: >= 12 } bytes => BinaryPrimitives.ReadUInt32LittleEndian(bytes) switch
        {
            2 or 6 => Approval.Enabled,
            3 or 7 => Approval.Disabled,
            _ => Approval.Unknown
        },
        _ => Approval.Unknown
    };

    private enum Approval { Enabled, Disabled, Unknown }
}

internal interface IStartupRegistry
{
    object? ReadRun();
    object? ReadApproval(bool run32);
    void WriteRun(string command);
    void DeleteRun();
}

internal sealed class StartupRegistry : IStartupRegistry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    public object? ReadRun()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppIdentity.StableId, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public object? ReadApproval(bool run32)
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovalKey + (run32 ? @"\Run32" : @"\Run"));
        return key?.GetValue(AppIdentity.StableId);
    }

    public void WriteRun(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(AppIdentity.StableId, command, RegistryValueKind.String);
    }

    public void DeleteRun()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(AppIdentity.StableId, throwOnMissingValue: false);
    }
}

internal static class AppHostPath
{
    internal static string Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.IndexOfAny(['"', '\r', '\n']) >= 0 ||
            !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFileName(path), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(LocalizedText.Choose(
                "Launch Lumintra using its apphost .exe executable, not the dotnet host.",
                "Lancez Lumintra avec son exécutable apphost .exe, pas avec l'hôte dotnet."));
        return path;
    }
}