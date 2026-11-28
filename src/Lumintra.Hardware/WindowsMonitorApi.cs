using System.ComponentModel;
using System.Runtime.InteropServices;
using Lumintra.Core;

namespace Lumintra.Hardware;

internal sealed class WindowsMonitorApi : IMonitorApi
{
    private const byte BrightnessVcpCode = 0x10;
    private const uint SetParameterVcpType = 1;

    public uint GetPhysicalCount(nint monitor)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return count;
    }

    public void GetPhysicalMonitors(nint monitor, NativePhysicalMonitor[] monitors)
    {
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, (uint)monitors.Length, monitors))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public bool DestroyPhysicalMonitor(nint handle) => DestroyPhysicalMonitorNative(handle);

    public bool TryRead(SafePhysicalMonitorHandle handle, bool useVcp,
        out BrightnessReading reading, out string? error)
    {
        uint minimum = 0;
        uint current;
        uint maximum;
        uint codeType = 0;
        var success = useVcp
            ? GetVCPFeatureAndVCPFeatureReply(handle, BrightnessVcpCode, out codeType, out current, out maximum)
            : GetMonitorBrightness(handle, out minimum, out current, out maximum);
        if (!success)
        {
            var code = Marshal.GetLastPInvokeError();
            reading = default;
            error = $"{(useVcp ? "VCP 0x10" : "GetMonitorBrightness")} : {new Win32Exception(code).Message} ({code}).";
            return false;
        }
        if (useVcp && (codeType != SetParameterVcpType || maximum > ushort.MaxValue))
        {
            reading = default;
            error = LocalizedText.Choose("VCP 0x10 does not report valid continuous brightness.",
                "VCP 0x10 ne rapporte pas une luminosité continue valide.");
            return false;
        }
        reading = new(minimum, current, maximum);
        error = null;
        return true;
    }

    public void Write(SafePhysicalMonitorHandle handle, bool useVcp, uint value)
    {
        var success = useVcp
            ? SetVCPFeature(handle, BrightnessVcpCode, value)
            : SetMonitorBrightness(handle, value);
        if (!success)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);

    [DllImport("dxva2.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count,
        [In, Out] NativePhysicalMonitor[] monitors);

    [DllImport("dxva2.dll", EntryPoint = "DestroyPhysicalMonitor", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitorNative(nint monitor);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(SafePhysicalMonitorHandle monitor,
        out uint minimum, out uint current, out uint maximum);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(SafePhysicalMonitorHandle monitor, uint brightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(SafePhysicalMonitorHandle monitor,
        byte code, out uint codeType, out uint current, out uint maximum);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetVCPFeature(SafePhysicalMonitorHandle monitor, byte code, uint value);
}