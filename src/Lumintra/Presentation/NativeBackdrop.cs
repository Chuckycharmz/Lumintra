using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Lumintra.Presentation;

internal static class NativeBackdrop
{
    internal static bool TransparencyAllowed
    {
        get
        {
            if (SystemParameters.HighContrast || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)) return false;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("EnableTransparency") is not int enabled || enabled != 0;
            }
            catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return false;
            }
        }
    }

    internal static bool Apply(Window window, bool enabled)
    {
        var handle = new WindowInteropHelper(window).Handle;
        return Apply(handle, enabled);
    }

    internal static bool Apply(nint handle, bool enabled)
    {
        if (handle == 0 || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)) return false;
        var dark = Theme.IsLight ? 0 : 1;
        var corners = 2;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(handle, 33, ref corners, sizeof(int));
        var backdrop = 1;
        DwmSetWindowAttribute(handle, 38, ref backdrop, sizeof(int));
        var accent = new AccentPolicy
        {
            State = enabled ? 3 : 0,
            Flags = 0,
            GradientColor = 0
        };
        var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<AccentPolicy>());
        try
        {
            Marshal.StructureToPtr(accent, buffer, false);
            var data = new CompositionData { Attribute = 19, Data = buffer, Size = (nuint)Marshal.SizeOf<AccentPolicy>() };
            return SetWindowCompositionAttribute(handle, ref data) && enabled;
        }
        catch (EntryPointNotFoundException) { return false; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy { public int State; public int Flags; public uint GradientColor; public int AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositionData { public int Attribute; public nint Data; public nuint Size; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowCompositionAttribute(nint window, ref CompositionData data);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}