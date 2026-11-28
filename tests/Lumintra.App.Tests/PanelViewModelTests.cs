using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Lumintra.Core;
using Lumintra.Presentation;
using Xunit;

namespace Lumintra.App.Tests;

public sealed class PanelViewModelTests
{
    private readonly List<(string Id, int Value)> _writes = [];

    private Task<HardwareResponse> Send(string id, int value)
    {
        lock (_writes) _writes.Add((id, value));
        return Task.FromResult(new HardwareResponse(Brightness: value));
    }

    private PanelViewModel Panel(params MonitorSnapshot[] monitors)
    {
        var panel = new PanelViewModel();
        panel.Replace(monitors, Send);
        return panel;
    }

    private static MonitorSnapshot Display(string id, int? brightness, string? unavailable = null) =>
        new(id, id, "test", brightness, unavailable);

    [Fact]
    public async Task WheelStepsEveryAdjustableDisplay()
    {
        var panel = Panel(Display("a", 40), Display("b", 98), Display("c", null, "DDC/CI off"));
        Assert.Equal(73, panel.StepAll(120));
        Assert.Equal([45d, 100d], panel.Monitors.Where(monitor => monitor.CanControl).Select(monitor => monitor.Brightness));
        await Task.Delay(400);
        lock (_writes) Assert.Equal([("a", 45), ("b", 100)], _writes.OrderBy(write => write.Id));
    }

    [Fact]
    public void WheelWithoutAdjustableDisplayDoesNothing()
    {
        var panel = Panel(Display("c", null, "DDC/CI off"));
        Assert.Null(panel.StepAll(-120));
        Assert.Empty(_writes);
    }
}
