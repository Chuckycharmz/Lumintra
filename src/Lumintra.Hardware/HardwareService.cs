using System.ComponentModel;
using Lumintra.Core;

namespace Lumintra.Hardware;

internal sealed class HardwareService(IMonitorApi api, IDisplaySource displaySource,
    IWmiSource wmiSource, Action<int>? acquisitionDelay = null, Action<int>? readbackDelay = null) : IHardwareService
{
    private const int ErrorInvalidHandle = 6;
    private readonly Action<int> waitBeforeAcquisition = acquisitionDelay ?? Thread.Sleep;
    private static string DdcHelp => LocalizedText.Choose(
        "Enable DDC/CI in the monitor menu; try a direct HDMI/DisplayPort cable without a dock, adapter or KVM; check the graphics driver. Some displays or modes block brightness control.",
        "Activer DDC/CI dans le menu du moniteur; essayer un câble HDMI/DisplayPort direct sans dock, adaptateur ou KVM; vérifier le pilote graphique. Certains écrans ou modes bloquent la luminosité.");
    private readonly List<PhysicalMonitorSet> physicalSets = [];
    private readonly Dictionary<string, MonitorEntry> entries = new(StringComparer.OrdinalIgnoreCase);
    private bool disposed;

    public HardwareResponse Detect()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Clear();
        try
        {
            var topology = displaySource.Read();
            WmiDiscovery wmi;
            try
            {
                wmi = wmiSource.Read();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                wmi = new([], [], LocalizedText.Choose(
                    $"WMI unavailable: {exception.Message}", $"WMI indisponible : {exception.Message}"));
            }

            var targets = topology.Displays.SelectMany(display => display.Targets).ToArray();
            wmi = wmi with
            {
                Endpoints = wmi.Endpoints.Select(endpoint => targets.Count(target =>
                    DisplayIdentity.MatchesWmi(target.DeviceInstance, endpoint.InstanceName)) == 1 ? endpoint
                    : endpoint with { Control = null, UnavailableReason = LocalizedText.Choose(
                        "The WMI instance does not match a unique Windows target.",
                        "L'instance WMI ne correspond pas à une cible Windows unique.") }).ToArray(),
                Names = wmi.Names.Where(name => targets.Count(target =>
                    DisplayIdentity.MatchesWmi(target.DeviceInstance, name.InstanceName)) == 1).ToArray()
            };
            var duplicates = targets.GroupBy(target => target.Id, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).Select(group => group.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var display in topology.Displays)
                DetectDisplay(display, wmi, duplicates);

            var warnings = new[] { topology.Warning, wmi.Warning }.Where(warning => !string.IsNullOrEmpty(warning));
            var warningText = string.Join(" ", warnings);
            return new(Monitors: entries.Values.Select(entry => entry.Snapshot).ToList(),
                Warning: warningText.Length == 0 ? null : warningText);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    private void DetectDisplay(LogicalDisplay display, WmiDiscovery wmi, HashSet<string> duplicates)
    {
        PhysicalMonitorSet? physical = null;
        string? physicalError = null;
        var allowRetry = display.Targets.Count == 1 && display.Targets[0].DeviceInstance is not null
            && !duplicates.Contains(display.Targets[0].Id);
        var attempt = 0;
        for (;; attempt++)
        {
            if (attempt > 0)
                VerifyAcquisitionIdentity(display);
            var invalidHandle = false;
            try
            {
                if (display.Handle == 0)
                    throw new InvalidOperationException(LocalizedText.Choose(
                        "Active Windows target without an associated HMONITOR.", "Cible Windows active sans HMONITOR associe."));
                physical = PhysicalMonitorSet.Acquire(api, display.Handle, out invalidHandle);
                try
                {
                    physicalSets.Add(physical);
                }
                catch
                {
                    physical.Dispose();
                    throw;
                }
                break;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                physicalError = exception.Message;
                if (attempt == 2 || !allowRetry
                    || !(invalidHandle || exception is Win32Exception { NativeErrorCode: ErrorInvalidHandle }))
                    break;
            }
            waitBeforeAcquisition(attempt == 0 ? 500 : 1500);
        }
        if (attempt > 0)
            VerifyAcquisitionIdentity(display);

        for (var index = 0; index < display.Targets.Count; index++)
        {
            var target = display.Targets[index];
            var duplicate = duplicates.Contains(target.Id);
            var id = duplicate ? $"ambiguous:{target.Id}:{display.Handle:X}:{index}" : target.Id;
            var names = wmi.Names.Where(name => DisplayIdentity.MatchesWmi(target.DeviceInstance, name.InstanceName)).ToArray();
            var name = names.Length == 1 ? names[0].Name : target.Name;
            var snapshot = new MonitorSnapshot(id, name, target.Connection, null, null);
            IBrightnessControl? control = null;
            BrightnessReading reading = default;
            var isDdc = false;
            string? wmiInstance = null;
            var errors = new List<string>();

            if (target.DeviceInstance is null || duplicate)
            {
                errors.Add(LocalizedText.Choose(
                    "Missing or ambiguous Windows identity; arbitrary hardware mapping is not allowed.",
                    "Identite Windows absente ou ambigue; aucune association materielle arbitraire n'est permise."));
            }
            else
            {
                if (display.Targets.Count == 1 && physical?.Monitors.Count == 1)
                {
                    try
                    {
                        var handle = physical.Monitors[0].Handle;
                        var useVcp = false;
                        if (!api.TryRead(handle, false, out reading, out var highLevelError))
                        {
                            useVcp = true;
                            if (!api.TryRead(handle, true, out reading, out var vcpError))
                                throw new InvalidOperationException($"{highLevelError} {vcpError}");
                        }
                        reading.Validate();
                        control = new DdcBrightnessControl(api, handle, useVcp, readbackDelay);
                        isDdc = true;
                        snapshot = snapshot with { Connection = $"{target.Connection} / {(useVcp ? "VCP 0x10" : "DDC/CI")}" };
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        errors.Add(exception.Message);
                    }
                }
                else
                {
                    errors.Add(display.Targets.Count > 1 || physical?.Monitors.Count > 1
                        ? LocalizedText.Choose(
                            "Cloned displays or multiple physical handles: individual DDC mapping cannot be verified. Try Windows Extend mode.",
                            "Écrans clonés ou plusieurs handles physiques : correspondance DDC individuelle non prouvable. Essayer le mode Étendre de Windows.")
                        : LocalizedText.Choose($"No usable DDC handle. {physicalError}", $"Aucun handle DDC utilisable. {physicalError}"));
                }

                if (control is null)
                {
                    var matches = wmi.Endpoints.Where(endpoint => DisplayIdentity.MatchesWmi(target.DeviceInstance, endpoint.InstanceName)).ToArray();
                    if (matches.Length == 1 && matches[0].Control is { } wmiControl)
                    {
                        try
                        {
                            reading = wmiControl.Read().Validate();
                            control = wmiControl;
                            wmiInstance = matches[0].InstanceName;
                            snapshot = snapshot with { Connection = $"{target.Connection} / WMI" };
                        }
                        catch (Exception exception) when (exception is not OutOfMemoryException)
                        {
                            errors.Add($"WMI : {exception.Message}");
                        }
                    }
                    else
                    {
                        errors.Add(matches.Length == 1 ? matches[0].UnavailableReason ?? LocalizedText.Choose(
                            "WMI control unavailable.", "WMI non controlable.")
                            : LocalizedText.Choose("No unique active WMI instance exactly matches this display.",
                                "Aucune instance WMI active et unique correspondant exactement à cet écran."));
                    }
                }
            }

            snapshot = control is null
                ? snapshot with { UnavailableReason = $"{string.Join(" ", errors)} {DdcHelp}" }
                : snapshot with
                {
                    Brightness = reading.Range.ToPercent(reading.Current), Minimum = reading.Minimum, Maximum = reading.Maximum,
                    Levels = control.DiscreteLevels?.Select(level => reading.Range.ToPercent(level)).Distinct().Order().ToArray()
                };
            entries.Add(snapshot.Id, new(snapshot, control, display.Handle, target.Id, isDdc, wmiInstance));
        }
    }

    private void VerifyAcquisitionIdentity(LogicalDisplay expected)
    {
        var target = expected.Targets[0];
        var current = displaySource.Read().Displays;
        var matches = current.Where(display => display.Targets.Any(candidate =>
            candidate.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (matches.Length != 1 || matches[0].Handle != expected.Handle
            || !matches[0].DeviceName.Equals(expected.DeviceName, StringComparison.OrdinalIgnoreCase)
            || matches[0].Targets.Count != 1
            || !string.Equals(matches[0].Targets[0].DeviceInstance, target.DeviceInstance, StringComparison.OrdinalIgnoreCase)
            || current.Count(display => display.Handle == expected.Handle) != 1)
            throw new InvalidOperationException(LocalizedText.Choose(
                "The monitor topology or identity has changed. Run detect again.",
                "La topologie ou l'identité du moniteur a changé. Relancer detect."));
    }

    public HardwareResponse Set(string monitorId, int percent)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (percent is < 0 or > 100)
            return new(Error: LocalizedText.Choose("Percent must be between 0 and 100.", "Percent doit être entre 0 et 100."));
        if (!entries.TryGetValue(monitorId, out var entry))
            return new(Error: LocalizedText.Choose(
                "Unknown monitor. Run detect before set, and reuse the returned Id.",
                "Moniteur inconnu. Exécuter detect avant set, et réutiliser l'Id retourné."));
        if (entry.Control is null)
            return new(Error: entry.Snapshot.UnavailableReason);

        var written = false;
        try
        {
            var currentDisplays = displaySource.Read().Displays;
            var matches = currentDisplays.Where(display => display.Targets.Any(target =>
                target.Id.Equals(entry.TargetId, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matches.Length != 1 || matches[0].Handle != entry.MonitorHandle
                || matches[0].Targets.Count(target => target.Id.Equals(entry.TargetId, StringComparison.OrdinalIgnoreCase)) != 1
                || (entry.IsDdc && matches[0].Targets.Count != 1)
                || (entry.WmiInstance is { } instance && currentDisplays.SelectMany(display => display.Targets)
                    .Count(target => DisplayIdentity.MatchesWmi(target.DeviceInstance, instance)) != 1))
                throw new InvalidOperationException(LocalizedText.Choose(
                    "The monitor topology or identity has changed. Run detect again.",
                    "La topologie ou l'identité du moniteur a changé. Relancer detect."));

            var before = entry.Control.Read().Validate();
            entry.Control.Write(before.Range.FromPercent(percent));
            written = true;
            var after = entry.Control.ReadAfterWrite().Validate();
            var actual = after.Range.ToPercent(after.Current);
            entries[monitorId] = entry with
            {
                Snapshot = entry.Snapshot with { Brightness = actual, Minimum = after.Minimum, Maximum = after.Maximum }
            };
            return new(Brightness: actual, Warning: actual == percent ? null
                : LocalizedText.Choose(
                    $"The monitor reports {actual}% after a request for {percent}%. A discrete level, limit or delayed update may apply.",
                    $"Le moniteur rapporte {actual}% après une demande de {percent}%. Niveau discret, limite ou application différée possible."));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var error = written
                ? LocalizedText.Choose(
                    $"Write sent, but readback failed: {exception.Message} Applied brightness is unknown. Run detect again.",
                    $"Écriture envoyée, mais lecture de retour impossible : {exception.Message} Luminosité appliquée inconnue. Relancer detect.")
                : LocalizedText.Choose(
                    $"Adjustment failed: {exception.Message} {DdcHelp} Run detect again.",
                    $"Réglage impossible : {exception.Message} {DdcHelp} Relancer detect.");
            entries[monitorId] = entry with { Control = null,
                Snapshot = entry.Snapshot with { Brightness = null, UnavailableReason = error } };
            return new(Error: error);
        }
    }

    private void Clear()
    {
        entries.Clear();
        foreach (var physical in physicalSets)
            physical.Dispose();
        physicalSets.Clear();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        Clear();
        disposed = true;
    }

    private sealed record MonitorEntry(MonitorSnapshot Snapshot, IBrightnessControl? Control,
        nint MonitorHandle, string TargetId, bool IsDdc, string? WmiInstance);
}