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
    public async Task WheelMovesDiscretePanelsToTheNextLevelAndContinuousMonitorsByFive()
    {
        var panel = Panel(
            new MonitorSnapshot("laptop", "laptop", "test", 20, null, Levels: [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100]),
            Display("ddc", 40));
        panel.StepAll(120);
        Assert.Equal([30d, 45d], panel.Monitors.Select(monitor => monitor.Brightness));
        panel.StepAll(-120);
        Assert.Equal([20d, 40d], panel.Monitors.Select(monitor => monitor.Brightness));
        await Task.Delay(400);
        lock (_writes) Assert.Contains(("laptop", 20), _writes);
    }

    [Fact]
    public void WheelWithoutAdjustableDisplayDoesNothing()
    {
        var panel = Panel(Display("c", null, "DDC/CI off"));
        Assert.Null(panel.StepAll(-120));
        Assert.Empty(_writes);
    }

    [Fact]
    public void AllSliderHiddenWithOneDisplay()
    {
        Assert.False(Panel(Display("a", 40)).ShowAll);
        Assert.False(Panel(Display("a", 40), Display("c", null, "DDC/CI off")).ShowAll);
        Assert.False(Panel().ShowAll);
        var panel = Panel(Display("a", 40), Display("b", 60));
        Assert.True(panel.ShowAll);
        var changes = new List<string?>();
        panel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        panel.Monitors[0].Retire();
        Assert.False(panel.ShowAll);
        Assert.Contains(nameof(PanelViewModel.ShowAll), changes);
    }

    [Fact]
    public async Task AllSliderSetsEveryDisplay()
    {
        var panel = Panel(Display("a", 40), Display("b", 90), Display("c", null, "DDC/CI off"));
        panel.AllBrightness = 30;
        Assert.Equal([30d, 30d], panel.Monitors.Where(monitor => monitor.CanControl).Select(monitor => monitor.Brightness));
        Assert.Equal(30, panel.AllBrightness);
        await Task.Delay(400);
        lock (_writes) Assert.Equal([("a", 30), ("b", 30)], _writes.OrderBy(write => write.Id));
    }

    [Fact]
    public async Task ApplyPresetSetsAllDisplays()
    {
        var panel = Panel(Display("a", 40), Display("b", 90), Display("c", null, "DDC/CI off"));
        Assert.True(panel.SetAll(25));
        Assert.Equal([25d, 25d], panel.Monitors.Where(monitor => monitor.CanControl).Select(monitor => monitor.Brightness));
        await Task.Delay(400);
        lock (_writes) Assert.Equal([("a", 25), ("b", 25)], _writes.OrderBy(write => write.Id));
        Assert.False(Panel(Display("c", null, "DDC/CI off")).SetAll(100));
        var single = Panel(Display("solo", 70));
        Assert.True(single.SetAll(60));
        Assert.Equal(60, single.Monitors[0].Brightness);
    }

    [Fact]
    public void AllSliderShowsAverage()
    {
        var panel = Panel(Display("a", 40), Display("b", 81), Display("c", null, "DDC/CI off"));
        Assert.Equal(61, panel.AllBrightness);
        var changes = new List<string?>();
        panel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        panel.Monitors[0].Brightness = 20;
        Assert.Equal(51, panel.AllBrightness);
        Assert.Contains(nameof(PanelViewModel.AllBrightness), changes);
    }
}
