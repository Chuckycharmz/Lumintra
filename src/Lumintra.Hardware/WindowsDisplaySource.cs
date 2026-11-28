using System.ComponentModel;
using System.Runtime.InteropServices;
using Lumintra.Core;

namespace Lumintra.Hardware;

internal sealed class WindowsDisplaySource : IDisplaySource
{
    public DisplayDiscovery Read()
    {
        var monitors = new List<nint>();
        Exception? callbackError = null;
        bool CollectMonitor(nint monitor, nint deviceContext, ref NativeRect rectangle, nint data)
        {
            try
            {
                monitors.Add(monitor);
                return true;
            }
            catch (Exception exception)
            {
                callbackError = exception;
                return false;
            }
        }

        if (!EnumDisplayMonitors(0, 0, CollectMonitor, 0))
            throw callbackError ?? new Win32Exception(Marshal.GetLastPInvokeError());

        Dictionary<string, List<DisplayTarget>>? configured = null;
        var warnings = new List<string>();
        try
        {
            configured = ReadConfiguredTargets();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            warnings.Add(LocalizedText.Choose(
                $"QueryDisplayConfig unavailable: {exception.Message} Falling back to EnumDisplayDevices.",
                $"QueryDisplayConfig indisponible : {exception.Message} Repli EnumDisplayDevices."));
        }

        var result = new List<LogicalDisplay>();
        foreach (var monitor in monitors)
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info))
            {
                var error = Marshal.GetLastPInvokeError();
                var name = $"HMONITOR:{monitor:X}";
                result.Add(new(monitor, name, [new(name, null, name, "Windows")]));
                warnings.Add($"GetMonitorInfo : {new Win32Exception(error).Message}");
                continue;
            }

            var targets = configured is not null && configured.TryGetValue(info.DeviceName, out var found)
                ? found : ReadDeviceTargets(info.DeviceName);
            if (targets.Count == 0)
                targets.Add(new($"unresolved:{info.DeviceName}", null, info.DeviceName, "Windows"));
            result.Add(new(monitor, info.DeviceName, targets));
        }

        if (configured is not null)
            IncludeUnmappedTargets(result, configured);
        return new(result, warnings.Count == 0 ? null : string.Join(" ", warnings));
    }

    internal static void IncludeUnmappedTargets(List<LogicalDisplay> displays,
        IReadOnlyDictionary<string, List<DisplayTarget>> configured)
    {
        var mappedSources = displays.Select(display => display.DeviceName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var source in configured)
        {
            if (!mappedSources.Contains(source.Key))
                displays.Add(new(0, source.Key, source.Value));
        }
    }

    private static List<DisplayTarget> ReadDeviceTargets(string deviceName)
    {
        var result = new List<DisplayTarget>();
        for (uint index = 0; ; index++)
        {
            var device = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(deviceName, index, ref device, 1))
                break;
            if ((device.StateFlags & 1) == 0)
                continue;
            var instance = DisplayIdentity.FromInterfacePath(device.DeviceId);
            var name = string.IsNullOrWhiteSpace(device.DeviceString) ? device.DeviceName : device.DeviceString;
            result.Add(new(instance ?? $"unresolved:{deviceName}:{index}", instance,
                name, "Windows"));
        }
        return result;
    }

    private static Dictionary<string, List<DisplayTarget>> ReadConfiguredTargets()
    {
        const uint onlyActivePaths = 2;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var status = GetDisplayConfigBufferSizes(onlyActivePaths, out var pathCount, out var modeCount);
            if (status != 0)
                throw new Win32Exception(status);
            if (pathCount > 16384 || modeCount > 16384)
                throw new InvalidOperationException(LocalizedText.Choose(
                    "Invalid Windows topology size.", "Taille de topologie Windows invalide."));
            var paths = new DisplayPath[pathCount];
            var modes = new DisplayMode[modeCount];
            status = QueryDisplayConfig(onlyActivePaths, ref pathCount, paths, ref modeCount, modes, 0);
            if (status == 122)
                continue;
            if (status != 0)
                throw new Win32Exception(status);

            var result = new Dictionary<string, List<DisplayTarget>>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths.Take((int)pathCount))
            {
                var source = new SourceDeviceName
                {
                    Header = new() { Type = 1, Size = (uint)Marshal.SizeOf<SourceDeviceName>(),
                        AdapterId = path.Source.AdapterId, Id = path.Source.Id }
                };
                status = GetSourceDeviceName(ref source);
                if (status != 0)
                    throw new Win32Exception(status);

                var target = new TargetDeviceName
                {
                    Header = new() { Type = 2, Size = (uint)Marshal.SizeOf<TargetDeviceName>(),
                        AdapterId = path.Target.AdapterId, Id = path.Target.Id }
                };
                status = GetTargetDeviceName(ref target);
                var instance = status == 0 && path.Target.Available != 0
                    ? DisplayIdentity.FromInterfacePath(target.DevicePath) : null;
                var id = instance ?? $"unresolved:{path.Target.AdapterId.HighPart:X8}:{path.Target.AdapterId.LowPart:X8}:{path.Target.Id}";
                var name = status == 0 && !string.IsNullOrWhiteSpace(target.FriendlyName)
                    ? target.FriendlyName : instance?.Split('\\')[1] ?? LocalizedText.Choose("Windows monitor", "Moniteur Windows");
                if (!result.TryGetValue(source.DeviceName, out var targets))
                    result.Add(source.DeviceName, targets = []);
                targets.Add(new(id, instance, name, Connection(path.Target.OutputTechnology)));
            }
            return result;
        }
        throw new InvalidOperationException(LocalizedText.Choose(
            "The Windows topology is changing during detection. Run detect again.",
            "La topologie Windows change pendant la détection. Relancer detect."));
    }

    private static string Connection(uint technology) => technology switch
    {
        0 => "VGA",
        4 => "DVI",
        5 => "HDMI",
        6 or 11 or 13 or 0x80000000 => LocalizedText.Choose("Internal", "Interne"),
        10 => "DisplayPort",
        15 => "Miracast",
        16 => LocalizedText.Choose("Wired indirect", "Indirect filaire"),
        _ => "Windows"
    };

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        internal int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MonitorInfo
    {
        internal uint Size;
        internal NativeRect Monitor, Work;
        internal uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DisplayDevice
    {
        internal uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DeviceString;
        internal uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AdapterLuid
    {
        internal uint LowPart;
        internal int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PathSource
    {
        internal AdapterLuid AdapterId;
        internal uint Id, ModeIndex, StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PathTarget
    {
        internal AdapterLuid AdapterId;
        internal uint Id, ModeIndex, OutputTechnology, Rotation, Scaling;
        internal uint RefreshNumerator, RefreshDenominator, ScanLineOrdering;
        internal int Available;
        internal uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayPath
    {
        internal PathSource Source;
        internal PathTarget Target;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct DisplayMode
    {
        [FieldOffset(0)] internal uint InfoType;
        [FieldOffset(16)] internal ulong ModeData;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DeviceInfoHeader
    {
        internal uint Type, Size;
        internal AdapterLuid AdapterId;
        internal uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct SourceDeviceName
    {
        internal DeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct TargetDeviceName
    {
        internal DeviceInfoHeader Header;
        internal uint Flags, OutputTechnology;
        internal ushort Manufacturer, Product;
        internal uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        internal string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DevicePath;
    }

    private delegate bool MonitorCallback(nint monitor, nint deviceContext, ref NativeRect rectangle, nint data);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(nint deviceContext, nint clip,
        MonitorCallback callback, nint data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice info, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
        ref uint modeCount, [Out] DisplayMode[] modes, nint topologyId);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetSourceDeviceName(ref SourceDeviceName name);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetTargetDeviceName(ref TargetDeviceName name);
}