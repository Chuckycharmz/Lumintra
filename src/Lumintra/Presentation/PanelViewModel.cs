using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Lumintra.Core;
using Lumintra.Services;

namespace Lumintra.Presentation;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

public sealed class PanelViewModel : Observable
{
    private string _status = "";
    private bool _busy;
    public string DisplayName => AppIdentity.DisplayName;
    public ObservableCollection<MonitorViewModel> Monitors { get; } = [];
    public Action<string>? RecoveryRequested { get; set; }
    public string Status { get => _status; set { _status = value; Changed(); } }
    public bool Busy { get => _busy; set { _busy = value; Changed(); Changed(nameof(CanDetect)); } }
    public bool CanDetect => !Busy;
    public bool ShowStatus => Monitors.Count == 0;
    public string Count => UiText.DisplayCount(Monitors.Count);
    public bool ShowAll => Monitors.Count(monitor => monitor.CanControl) >= 2;
    public string AllDisplaysLabel => UiText.AllDisplays;
    public string AllValueText => $"{AllBrightness} %";

    public int AllBrightness
    {
        get
        {
            var adjustable = Monitors.Where(monitor => monitor.CanControl).ToList();
            return adjustable.Count == 0 ? 0 : Average(adjustable);
        }
        set => SetAll(value);
    }

    public bool SetAll(int percent)
    {
        var adjustable = Monitors.Where(monitor => monitor.CanControl).ToList();
        foreach (var monitor in adjustable) monitor.Brightness = Math.Clamp(percent, 0, 100);
        return adjustable.Count > 0;
    }

    public int? StepAll(int wheelDelta)
    {
        var adjustable = Monitors.Where(monitor => monitor.CanControl).ToList();
        if (adjustable.Count == 0) return null;
        foreach (var monitor in adjustable)
            monitor.Brightness = BrightnessRange.Step((int)Math.Round(monitor.Brightness), wheelDelta, monitor.Levels);
        return Average(adjustable);
    }

    private static int Average(IReadOnlyCollection<MonitorViewModel> monitors) =>
        (int)Math.Round(monitors.Average(monitor => monitor.Brightness), MidpointRounding.AwayFromZero);

    public void Replace(IEnumerable<MonitorSnapshot> monitors, HardwareClient client)
        => Replace(monitors, (id, percent) => client.SetAsync(id, percent));

    internal void Replace(IEnumerable<MonitorSnapshot> monitors, Func<string, int, Task<HardwareResponse>> send)
    {
        foreach (var monitor in Monitors) { monitor.PropertyChanged -= OnMonitorChanged; monitor.Retire(); }
        Monitors.Clear();
        var index = 1;
        foreach (var monitor in monitors)
        {
            var model = new MonitorViewModel(monitor, index++, send, RecoveryRequested);
            model.PropertyChanged += OnMonitorChanged;
            Monitors.Add(model);
        }
        Changed(nameof(Count));
        Changed(nameof(ShowStatus));
        Changed(nameof(AllDisplaysLabel));
        AllChanged();
    }

    private void OnMonitorChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MonitorViewModel.Brightness) or nameof(MonitorViewModel.CanControl)) AllChanged();
    }

    private void AllChanged()
    {
        Changed(nameof(ShowAll));
        Changed(nameof(AllBrightness));
        Changed(nameof(AllValueText));
    }
}

public sealed class MonitorViewModel : Observable
{
    private readonly Func<string, int, Task<HardwareResponse>> _send;
    private readonly Action<string>? _requestRecovery;
    private readonly string _id;
    private int _revision;
    private bool _sending;
    private bool _retired;
    private bool _canControl;
    private double _brightness;
    private string _status;
    private bool _hasReading;
    private bool _hasIssue;

    public MonitorViewModel(MonitorSnapshot snapshot, int number, HardwareClient client)
        : this(snapshot, number, (id, percent) => client.SetAsync(id, percent)) { }

    internal MonitorViewModel(MonitorSnapshot snapshot, int number, Func<string, int, Task<HardwareResponse>> send,
        Action<string>? requestRecovery = null)
    {
        _send = send;
        _requestRecovery = requestRecovery;
        _id = snapshot.Id;
        Name = snapshot.Name;
        Number = number.ToString("00");
        Connection = snapshot.Connection;
        Levels = snapshot.Levels;
        _brightness = snapshot.Brightness ?? 0;
        _hasReading = snapshot.Brightness.HasValue;
        _canControl = snapshot.CanControl;
        _hasIssue = snapshot.UnavailableReason is not null;
        _status = snapshot.UnavailableReason ?? "";
    }

    public string Name { get; }
    public string Number { get; }
    public string Connection { get; }
    internal IReadOnlyList<int>? Levels { get; }
    public string Status => _status;
    public bool HasIssue => _hasIssue && !_retired;
    public bool CanControl => _canControl && !_retired;
    public string ValueText => _hasReading ? $"{Math.Round(_brightness)} %" : UiText.Unavailable;
    public double Brightness
    {
        get => _brightness;
        set
        {
            if (!CanControl || Math.Abs(_brightness - value) < 0.1) return;
            _brightness = Math.Clamp(Math.Round(value), 0, 100);
            _revision++;
            Changed();
            Changed(nameof(ValueText));
            if (!_sending) _ = SendLatestAsync();
        }
    }

    public void Retire() { _retired = true; Changed(nameof(CanControl)); Changed(nameof(HasIssue)); }

    private async Task SendLatestAsync()
    {
        _sending = true;
        try
        {
            while (!_retired)
            {
                await Task.Delay(140);
                if (_retired) break;
                var revision = _revision;
                var response = await _send(_id, (int)_brightness);
                if (_retired) break;
                if (response.Error is not null)
                {
                    _canControl = false;
                    _hasReading = false;
                    _status = response.Error + " " + (_requestRecovery is null ? UiText.Retry : UiText.RecoveryScheduled);
                    _hasIssue = true;
                    Changed(nameof(HasIssue));
                    Changed(nameof(CanControl));
                    Changed(nameof(ValueText));
                    Changed(nameof(Status));
                    _requestRecovery?.Invoke(_id);
                    break;
                }
                if (revision != _revision) continue;
                if (response.Brightness is { } actual) _brightness = actual;
                _status = response.Warning ?? "";
                _hasIssue = response.Warning is not null;
                Changed(nameof(HasIssue));
                Changed(nameof(Brightness));
                Changed(nameof(ValueText));
                Changed(nameof(Status));
                break;
            }
        }
        catch (Exception exception)
        {
            if (_retired) return;
            AppLog.Write("Brightness adjustment", exception);
            _canControl = false;
            _hasReading = false;
            _status = UiText.AdjustFailed + " " + (_requestRecovery is null ? UiText.Retry : UiText.RecoveryScheduled);
            _hasIssue = true;
            Changed(nameof(HasIssue));
            Changed(nameof(Status));
            Changed(nameof(CanControl));
            Changed(nameof(ValueText));
            _requestRecovery?.Invoke(_id);
        }
        finally { _sending = false; }
    }
}