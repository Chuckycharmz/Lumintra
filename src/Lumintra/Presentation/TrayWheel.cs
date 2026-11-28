using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Lumintra.Services;
using Forms = System.Windows.Forms;

namespace Lumintra.Presentation;

// Shell notification icons never receive WM_MOUSEWHEEL. While the cursor is over the icon, a low-level
// mouse hook captures the wheel; it is removed as soon as the cursor leaves the icon rectangle.
internal sealed class TrayWheel : IDisposable
{
    private const int WhMouseLowLevel = 14;
    private const int WmMouseWheel = 0x020A;
    private readonly Forms.NotifyIcon _icon;
    private readonly Dispatcher _dispatcher;
    private readonly Action<int> _onWheel;
    private readonly HookProc _callback;
    private readonly DispatcherTimer _leaveTimer;
    private nint _hook;
    private Rect _bounds;
    private bool _unsupported;
    private bool _disposed;

    public TrayWheel(Forms.NotifyIcon icon, Dispatcher dispatcher, Action<int> onWheel)
    {
        _icon = icon;
        _dispatcher = dispatcher;
        _onWheel = onWheel;
        _callback = OnHook;
        _leaveTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
        _leaveTimer.Tick += (_, _) => { if (!GetCursorPos(out var point) || !_bounds.Contains(point)) Release(); };
        _icon.MouseMove += OnMouseMove;
    }

    public event Action? Left;

    public bool IsHovering => _hook != 0;

    internal static bool TryGetIdentity(Forms.NotifyIcon icon, out nint window, out uint id)
    {
        window = 0;
        id = 0;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if (typeof(Forms.NotifyIcon).GetField("_window", flags)?.GetValue(icon) is not Forms.NativeWindow native
            || typeof(Forms.NotifyIcon).GetField("_id", flags)?.GetValue(icon) is not { } value)
            return false;
        window = native.Handle;
        id = Convert.ToUInt32(value);
        return window != 0;
    }

    internal static int GetBounds(Forms.NotifyIcon icon, out Rect bounds)
    {
        bounds = default;
        if (!TryGetIdentity(icon, out var window, out var id)) return unchecked((int)0x80004005);
        var identifier = new NotifyIconIdentifier { Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(), Window = window, Id = id };
        return Shell_NotifyIconGetRect(ref identifier, out bounds);
    }

    private void OnMouseMove(object? sender, Forms.MouseEventArgs args)
    {
        if (_disposed || _unsupported) return;
        try
        {
            if (!TryGetIdentity(_icon, out _, out _))
                throw new InvalidOperationException("NotifyIcon identity is unavailable.");
            if (GetBounds(_icon, out var bounds) != 0) return;
            _bounds = bounds;
            if (_hook == 0)
            {
                _hook = SetWindowsHookEx(WhMouseLowLevel, _callback, GetModuleHandle(null), 0);
                if (_hook == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            _leaveTimer.Start();
        }
        catch (Exception exception)
        {
            _unsupported = true;
            AppLog.Write("Tray mouse wheel", exception);
        }
    }

    private nint OnHook(int code, nint message, nint data)
    {
        if (code >= 0 && message == WmMouseWheel)
        {
            var info = Marshal.PtrToStructure<MouseHookData>(data);
            if (_bounds.Contains(info.Point))
            {
                int delta = (short)((info.MouseData >> 16) & 0xFFFF);
                _dispatcher.BeginInvoke(() => _onWheel(delta));
                return 1;
            }
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    private void Release()
    {
        _leaveTimer.Stop();
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
            Left?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.MouseMove -= OnMouseMove;
        Release();
    }

    private delegate nint HookProc(int code, nint message, nint data);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly bool Contains(Point point) => point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public Guid Item;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookData
    {
        public Point Point;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rect location);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int hook, HookProc callback, nint module, uint thread);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);
}
