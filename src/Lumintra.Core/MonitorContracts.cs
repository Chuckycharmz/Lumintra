namespace Lumintra.Core;

public sealed record MonitorSnapshot(string Id, string Name, string Connection,
    int? Brightness, string? UnavailableReason, uint Minimum = 0, uint Maximum = 100,
    IReadOnlyList<int>? Levels = null)
{
    public bool CanControl => Brightness.HasValue && UnavailableReason is null;
}

public sealed record HardwareRequest(string Command, string? MonitorId = null, int? Percent = null,
    string Language = "en");
public sealed record HardwareResponse(List<MonitorSnapshot>? Monitors = null,
    int? Brightness = null, string? Error = null, string? Warning = null);