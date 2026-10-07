using System.Runtime.InteropServices;
using Lumintra.Core;
using Microsoft.Win32.SafeHandles;

namespace Lumintra.Hardware;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct NativePhysicalMonitor
{
    internal nint Handle;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
    internal string Description;
}

internal interface IMonitorApi
{
    uint GetPhysicalCount(nint monitor);
    void GetPhysicalMonitors(nint monitor, NativePhysicalMonitor[] monitors);
    bool DestroyPhysicalMonitor(nint handle);
    bool TryRead(SafePhysicalMonitorHandle handle, bool useVcp,
        out BrightnessReading reading, out string? error);
    void Write(SafePhysicalMonitorHandle handle, bool useVcp, uint value);
}

internal sealed class SafePhysicalMonitorHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    private readonly IMonitorApi api;

    internal SafePhysicalMonitorHandle(nint handle, IMonitorApi api) : base(true)
    {
        this.api = api;
        SetHandle(handle);
    }

    protected override bool ReleaseHandle()
    {
        try
        {
            return api.DestroyPhysicalMonitor(handle);
        }
        catch
        {
            return false;
        }
    }
}

internal sealed record PhysicalMonitor(SafePhysicalMonitorHandle Handle, string Description);

internal sealed class PhysicalMonitorSet : IDisposable
{
    private readonly List<PhysicalMonitor> monitors = [];
    internal IReadOnlyList<PhysicalMonitor> Monitors => monitors;

    internal static PhysicalMonitorSet Acquire(IMonitorApi api, nint monitor) => Acquire(api, monitor, out _);

    internal static PhysicalMonitorSet Acquire(IMonitorApi api, nint monitor, out bool invalidHandle)
    {
        invalidHandle = false;
        var count = api.GetPhysicalCount(monitor);
        if (count > 1024)
            throw new InvalidOperationException(LocalizedText.Choose(
                "Invalid physical monitor count.", "Nombre de moniteurs physiques invalide."));
        var raw = new NativePhysicalMonitor[count];
        var result = new PhysicalMonitorSet();
        try
        {
            if (count == 0)
                return result;

            api.GetPhysicalMonitors(monitor, raw);
            foreach (ref var item in raw.AsSpan())
            {
                if (item.Handle == 0 || item.Handle == -1)
                {
                    invalidHandle = true;
                    throw new InvalidOperationException(LocalizedText.Choose(
                        "Invalid physical monitor handle.", "Handle de moniteur physique invalide."));
                }

                var handle = new SafePhysicalMonitorHandle(item.Handle, api);
                item.Handle = 0;
                try
                {
                    result.monitors.Add(new(handle, item.Description));
                }
                catch
                {
                    handle.Dispose();
                    throw;
                }
            }
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
        finally
        {
            foreach (var item in raw)
            {
                if (item.Handle != 0 && item.Handle != -1)
                {
                    try
                    {
                        api.DestroyPhysicalMonitor(item.Handle);
                    }
                    catch
                    {
                    }
                }
            }
        }
    }

    public void Dispose()
    {
        foreach (var monitor in monitors)
            monitor.Handle.Dispose();
        monitors.Clear();
    }
}