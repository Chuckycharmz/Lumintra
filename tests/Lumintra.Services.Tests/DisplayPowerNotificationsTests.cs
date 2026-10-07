using System.Runtime.InteropServices;
using Xunit;

namespace Lumintra.Services.Tests;

public sealed class DisplayPowerNotificationsTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(-1, false)]
    public void ReadsOnlyValidDisplayStates(int value, bool expected)
    {
        var data = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.StructureToPtr(DisplayPowerNotifications.SessionDisplayStatus, data, false);
            Marshal.WriteInt32(data, 16, 4);
            Marshal.WriteInt32(data, 20, value);
            Assert.Equal(expected, DisplayPowerNotifications.TryReadState(0x0218, 0x8013, data, out var state));
            Assert.Equal(value, state);
            Assert.False(DisplayPowerNotifications.TryReadState(0x001A, 0x8013, data, out _));
            Assert.False(DisplayPowerNotifications.TryReadState(0x0218, 7, data, out _));
            Marshal.WriteInt32(data, 16, 0);
            Assert.False(DisplayPowerNotifications.TryReadState(0x0218, 0x8013, data, out _));
            Marshal.WriteInt32(data, 16, 4);
            Marshal.StructureToPtr(Guid.Empty, data, false);
            Assert.False(DisplayPowerNotifications.TryReadState(0x0218, 0x8013, data, out _));
        }
        finally { Marshal.FreeHGlobal(data); }
    }

    [Fact]
    public void RejectsMissingPayload() => Assert.False(
        DisplayPowerNotifications.TryReadState(0x0218, 0x8013, 0, out _));
}