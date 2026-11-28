using Lumintra.Presentation;
using Xunit;
using Forms = System.Windows.Forms;

namespace Lumintra.App.Tests;

public sealed class TrayWheelTests
{
    [Fact]
    public void BuildOutputIsNotThePortableApp() => Assert.False(AppBuild.IsPortable);

    [Fact]
    public void TrayIconIdentityIsReadable()
    {
        using var icon = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application };
        Assert.False(TrayWheel.TryGetIdentity(icon, out _, out _));
        icon.Visible = true;
        try
        {
            Assert.True(TrayWheel.TryGetIdentity(icon, out var window, out var id));
            Assert.NotEqual(0, window);
            Assert.NotEqual(0u, id);
            // E_INVALIDARG would reveal a wrong NOTIFYICONIDENTIFIER layout; E_FAIL is allowed for an icon hidden in the overflow.
            var result = TrayWheel.GetBounds(icon, out var bounds);
            Assert.NotEqual(unchecked((int)0x80070057), result);
            if (result == 0) Assert.True(bounds.Right > bounds.Left && bounds.Bottom > bounds.Top);
        }
        finally { icon.Visible = false; }
    }
}
