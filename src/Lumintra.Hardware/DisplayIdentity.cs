namespace Lumintra.Hardware;

internal static class DisplayIdentity
{
    internal static string? FromInterfacePath(string? path)
    {
        if (path is null || !path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return null;
        var parts = path[4..].Split('#');
        if (parts.Length != 4 || !parts[0].Equals("DISPLAY", StringComparison.OrdinalIgnoreCase)
            || parts[1].Length == 0 || parts[2].Length == 0 || !Guid.TryParse(parts[3], out _))
            return null;
        return string.Join('\\', parts.Take(3)).ToUpperInvariant();
    }

    internal static bool MatchesWmi(string? deviceInstance, string wmiInstance)
    {
        if (deviceInstance is null)
            return false;
        if (wmiInstance.Equals(deviceInstance, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!wmiInstance.StartsWith(deviceInstance + "_", StringComparison.OrdinalIgnoreCase))
            return false;
        var suffix = wmiInstance.AsSpan(deviceInstance.Length + 1);
        return !suffix.IsEmpty && suffix.IndexOfAnyExceptInRange('0', '9') < 0;
    }
}

internal sealed record DisplayTarget(string Id, string? DeviceInstance, string Name, string Connection);
internal sealed record LogicalDisplay(nint Handle, string DeviceName, IReadOnlyList<DisplayTarget> Targets);
internal sealed record DisplayDiscovery(IReadOnlyList<LogicalDisplay> Displays, string? Warning = null);

internal interface IDisplaySource
{
    DisplayDiscovery Read();
}