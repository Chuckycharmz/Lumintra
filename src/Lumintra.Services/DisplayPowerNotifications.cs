using System.ComponentModel;
using System.Runtime.InteropServices;
using Lumintra.Core;

namespace Lumintra.Services;

public sealed class DisplayPowerNotifications : IDisposable
{
    internal static readonly Guid SessionDisplayStatus = new("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
    private nint _registration;
    private int? _lastState;

    public string? Warning { get; }

    public DisplayPowerNotifications(nint window)
    {
        var setting = SessionDisplayStatus;
        _registration = RegisterPowerSettingNotification(window, ref setting, 0);
        if (_registration == 0)
        {
            var error = new Win32Exception(Marshal.GetLastPInvokeError()).Message;
            Warning = LocalizedText.Choose(
                $"Display wake notifications unavailable: {error}. Unavailable displays will still be checked periodically.",
                $"Notifications de reveil des ecrans indisponibles : {error}. Les ecrans indisponibles seront tout de meme verifies periodiquement.");
        }
    }

    public bool IsDisplayOnMessage(int message, nint parameter, nint data)
    {
        if (!TryReadState(message, parameter, data, out var state)) return false;
        var changed = _lastState != state;
        _lastState = state;
        return changed && state == 1;
    }

    internal static bool TryReadState(int message, nint parameter, nint data, out int state)
    {
        state = -1;
        if (message != 0x0218 || parameter != 0x8013 || data == 0) return false;
        if (Marshal.PtrToStructure<Guid>(data) != SessionDisplayStatus || Marshal.ReadInt32(data, 16) != 4)
            return false;
        state = Marshal.ReadInt32(data, 20);
        return state is >= 0 and <= 2;
    }

    public void Dispose()
    {
        if (_registration == 0) return;
        UnregisterPowerSettingNotification(_registration);
        _registration = 0;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint RegisterPowerSettingNotification(nint recipient, ref Guid setting, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterPowerSettingNotification(nint handle);
}