using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Lumintra.Presentation;

internal static class DesktopPlacement
{
    public static void Constrain(PanelWindow window)
    {
        if (!window.IsVisible) return;
        var handle = new WindowInteropHelper(window).Handle;
        var work = Forms.Screen.FromHandle(handle).WorkingArea;
        var scale = GetDpiForWindow(handle) / 96d;
        var width = (int)Math.Ceiling(window.ActualWidth * scale);
        var height = (int)Math.Ceiling(window.ActualHeight * scale);
        GetWindowRect(handle, out var current);
        var gap = (int)(10 * scale);
        var left = Math.Clamp(current.Left, work.Left + gap, Math.Max(work.Left + gap, work.Right - width - gap));
        var top = Math.Clamp(current.Top, work.Top + gap, Math.Max(work.Top + gap, work.Bottom - height - gap));
        SetWindowPos(handle, 0, left, top, 0, 0, 0x0015);
    }

    public static void Show(PanelWindow window)
    {
        var cursor = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursor);
        var work = screen.WorkingArea;
        var handle = new WindowInteropHelper(window).EnsureHandle();
        SetWindowPos(handle, 0, work.Left + 8, work.Top + 8, 0, 0, 0x0015);
        var scale = GetDpiForWindow(handle) / 96d;
        window.MaxHeight = Math.Max(240, work.Height / scale - 24);
        window.Width = Math.Min(360, work.Width / scale - 24);
        window.MonitorScroll.MaxHeight = Math.Max(80, window.MaxHeight - 20);
        window.Show();
        window.UpdateLayout();
        scale = GetDpiForWindow(handle) / 96d;
        var width = (int)Math.Ceiling(window.ActualWidth * scale);
        var height = (int)Math.Ceiling(window.ActualHeight * scale);
        var gap = (int)(10 * scale);
        var left = Math.Clamp(cursor.X - width + 24, work.Left + gap, Math.Max(work.Left + gap, work.Right - width - gap));
        var top = screen.Bounds.Top < work.Top ? work.Top + gap : work.Bottom - height - gap;
        if (screen.Bounds.Left < work.Left) left = work.Left + gap;
        if (screen.Bounds.Right > work.Right) left = work.Right - width - gap;
        SetWindowPos(handle, new nint(-1), left, Math.Max(work.Top + gap, top), width, height, 0x0040);
        SetForegroundWindow(handle);
        window.Activate();
        window.AnimateOpen();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect rectangle);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int left, int top, int width, int height, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(nint window);
}