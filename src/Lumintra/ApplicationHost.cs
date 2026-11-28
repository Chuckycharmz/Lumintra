using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Lumintra.Presentation;
using Lumintra.Services;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Lumintra;

internal sealed class ApplicationHost
{
    private readonly Application _application;
    private readonly SettingsStore _store;
    private readonly StartupService _startup = new(AppBuild.IsPortable);
    private readonly HardwareClient _hardware = new();
    private readonly PanelViewModel _model = new();
    private readonly PanelWindow _window;
    private readonly Forms.NotifyIcon _tray;
    private readonly System.Drawing.Icon _icon;
    private readonly ContextMenu _menu;
    private MenuItem _startupItem = null!;
    private MenuItem _detectItem = null!;
    private readonly DispatcherTimer _displayDebounce;
    private readonly DispatcherTimer _availabilityTimer;
    private readonly DispatcherTimer _wheelTimer;
    private readonly TrayWheel _trayWheel;
    private int _wheelDelta;
    private readonly DetectionRecovery _recovery;
    private readonly DisplayPowerNotifications _displayPower;
    private readonly HwndSource _powerSource;
    private AppSettings _settings;
    private bool _closing;
    private bool _detectAgain;
    private string? _settingsWarning;
    private Task _languageRefresh = Task.CompletedTask;

    public ApplicationHost(Application application, SettingsStore? settingsStore = null)
    {
        _application = application;
        _store = settingsStore ?? new SettingsStore();
        _settings = _store.Load();
        UiText.Apply(_settings.Language);
        _hardware.Language = _settings.Language;
        _settingsWarning = _store.Warning;
        Theme.Apply(_settings.Theme == "Light");
        _window = new(_model);
        _window.SizeChanged += (_, _) => DesktopPlacement.Constrain(_window);
        _application.MainWindow = _window;
        new WindowInteropHelper(_window).EnsureHandle();
        _icon = TrayIconFactory.Create();
        _tray = new Forms.NotifyIcon { Icon = _icon, Text = AppIdentity.DisplayName, Visible = true };
        _menu = new GlassContextMenu();
        BuildMenu();
        _menu.Closed += (_, _) => _window.KeepOpen = false;
        _tray.MouseUp += (_, args) =>
        {
            if (_closing) return;
            if (args.Button == Forms.MouseButtons.Left)
            {
                _menu.IsOpen = false;
                if (_window.IsVisible) _window.Hide(); else ShowPanel();
            }
            if (args.Button == Forms.MouseButtons.Right)
            {
                _window.Hide();
                BuildMenu();
                RefreshOptions();
                _window.KeepOpen = true;
                DesktopPlacement.SetForegroundWindow(new WindowInteropHelper(_window).Handle);
                _menu.Placement = PlacementMode.MousePoint;
                _menu.IsOpen = true;
            }
        };
        _displayDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _displayDebounce.Tick += (_, _) => { _displayDebounce.Stop(); _ = DetectAsync(automatic: true); };
        _wheelTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _wheelTimer.Tick += (_, _) => ApplyWheel();
        _trayWheel = new TrayWheel(_tray, _application.Dispatcher, OnTrayWheel);
        _trayWheel.Left += () => { if (!_closing) _tray.Text = AppIdentity.DisplayName; };
        _availabilityTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _availabilityTimer.Tick += OnAvailabilityTick;
        _recovery = new DetectionRecovery(TryRecoverAsync);
        _model.RecoveryRequested = monitorId => _ = RecoverAsync();
        var handle = new WindowInteropHelper(_window).Handle;
        _displayPower = new DisplayPowerNotifications(handle);
        _powerSource = HwndSource.FromHwnd(handle) ?? throw new InvalidOperationException("Missing window source.");
        _powerSource.AddHook(OnPowerMessage);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.PowerModeChanged += OnPowerChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _application.SessionEnding += OnSessionEnding;
    }

    public async Task StartAsync(bool startup, bool initializeStartup = true)
    {
        if (initializeStartup && !_settings.StartupInitialized && _store.Warning is null)
        {
            try
            {
                _startup.SetEnabled(true);
                _settings = _settings with { StartupInitialized = true };
                SaveSettings();
            }
            catch (Exception exception) { _settingsWarning = StartupError(exception); }
        }
        else if (initializeStartup && _settings.StartupInitialized)
        {
            try { _startup.UpdatePathIfMoved(); }
            catch (Exception exception) { _settingsWarning = StartupError(exception); }
        }
        RefreshOptions();
        if (!startup) ShowPanel();
        await DetectAsync();
    }

    public async Task SmokeTestAsync(string directory)
    {
        async Task CloseMenuAsync()
        {
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            RoutedEventHandler onClosed = (_, _) => closed.TrySetResult();
            _menu.Closed += onClosed;
            _menu.IsOpen = false;
            try { await closed.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
            finally { _menu.Closed -= onClosed; }
        }

        Directory.CreateDirectory(directory);
        await StartAsync(true, initializeStartup: false);
        foreach (var language in new[] { "fr", "en" })
        {
            var header = language == "fr" ? "Fran\u00e7ais" : "English";
            var item = _menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, header));
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await _languageRefresh;
            if (_store.Load().Language != language || !Equals(((MenuItem)_menu.Items[0]).Header, UiText.Open)
                || !_menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, header)).IsChecked)
                throw new InvalidOperationException("Language selection, check state or persistence failed.");
            var menuOpened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            RoutedEventHandler onMenuOpened = (_, _) => menuOpened.TrySetResult();
            _menu.Opened += onMenuOpened;
            _menu.IsOpen = true;
            try { await menuOpened.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
            finally { _menu.Opened -= onMenuOpened; }
            _menu.UpdateLayout();
            if (!_menu.IsOpen || _window.IsVisible) throw new InvalidOperationException($"Menu and slider panel must remain separate: menu={_menu.IsOpen}, panel={_window.IsVisible}.");
            VisualCheck.Capture(_menu, directory, $"actual-menu-{language}");
            await CloseMenuAsync();
            foreach (var light in new[] { false, true, false })
            {
                var themeItem = _menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, light ? UiText.Light : UiText.Dark));
                themeItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                BuildMenu();
                _menu.IsOpen = true;
                _menu.UpdateLayout();
                await Task.Delay(250);
                var expectedText = ((SolidColorBrush)_application.Resources["TextBrush"]).Color;
                if (_store.Load().Theme != (light ? "Light" : "Dark") || Theme.IsLight != light
                    || !_menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, light ? UiText.Light : UiText.Dark)).IsChecked
                    || _menu.Items.OfType<MenuItem>().Any(item => ((SolidColorBrush)item.Foreground).Color != expectedText))
                    throw new InvalidOperationException("Theme selection, menu colors or temporary persistence failed.");
                VisualCheck.CaptureDesktop(_menu, directory, $"actual-menu-{language}-{(light ? "light" : "dark")}");
                await CloseMenuAsync();
            }
        }
        ShowPanel();
        await _application.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (!_window.IsVisible) throw new InvalidOperationException("Le panneau ne s'est pas ouvert.");
        _window.Close();
        if (_window.IsVisible) throw new InvalidOperationException("Fermer doit masquer le panneau.");
        if (!_tray.Visible) throw new InvalidOperationException("L'icone a disparu apres masquage.");
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        info.ArgumentList.Add("--startup");
        using var duplicate = Process.Start(info) ?? throw new InvalidOperationException("Test instance impossible.");
        await duplicate.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        if (duplicate.ExitCode != 0) throw new InvalidOperationException("Echec de la seconde instance.");
        await VerifyWakeSchedulingAsync();
        File.WriteAllText(Path.Combine(directory, "smoke-result.txt"),
            $"PASS: read-only detection; compact panel; separate glass context menu; EN/FR and dark/light/dark switch, checks and temporary persistence; hide, tray and single instance; simulated display wake, unlock, coalescing and unavailable-display timer.\n{_model.Status}\nNo user preferences or startup entry modified.\n");
        await ExitAsync(false);
    }

    private async Task VerifyWakeSchedulingAsync()
    {
        if (_displayPower.Warning is not null) throw new InvalidOperationException(_displayPower.Warning);
        var data = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.StructureToPtr(new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5"), data, false);
            Marshal.WriteInt32(data, 16, 4);
            var handled = false;
            _displayDebounce.Stop();
            Marshal.WriteInt32(data, 20, 0);
            OnPowerMessage(_powerSource.Handle, 0x0218, 0x8013, data, ref handled);
            await _application.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (_displayDebounce.IsEnabled) throw new InvalidOperationException("Display off must not trigger wake detection.");
            Marshal.WriteInt32(data, 20, 1);
            OnPowerMessage(_powerSource.Handle, 0x0218, 0x8013, data, ref handled);
            await _application.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (!_displayDebounce.IsEnabled) throw new InvalidOperationException("Display on did not schedule detection.");
            _displayDebounce.Stop();
            OnPowerMessage(_powerSource.Handle, 0x0218, 0x8013, data, ref handled);
            await _application.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (_displayDebounce.IsEnabled) throw new InvalidOperationException("Duplicate display-on notification was not ignored.");
            OnSessionSwitch(this, new SessionSwitchEventArgs(SessionSwitchReason.SessionUnlock));
            await _application.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (!_displayDebounce.IsEnabled) throw new InvalidOperationException("Unlock did not schedule detection.");
            _displayDebounce.Stop();

            _recovery.Observe(new(Monitors: [new("wake-test", "27GN7", "test", null, "Not ready")]));
            UpdateRecoverySchedule(quickRetry: false);
            if (!_availabilityTimer.IsEnabled || _availabilityTimer.Interval != TimeSpan.FromSeconds(30))
                throw new InvalidOperationException("Unavailable displays must retain a slow detection timer.");
            _recovery.Observe(new(Monitors: [new("wake-test", "27GN7", "test", 40, null)]));
            UpdateRecoverySchedule(quickRetry: false);
            if (_availabilityTimer.IsEnabled) throw new InvalidOperationException("Recovery must stop the slow detection timer.");
            _model.Busy = true;
            await DetectAsync(automatic: true);
            await DetectAsync(automatic: true);
            if (!_detectAgain) throw new InvalidOperationException("Busy detection did not retain a coalesced request.");
        }
        finally
        {
            _model.Busy = false;
            _detectAgain = false;
            _displayDebounce.Stop();
            _availabilityTimer.Stop();
            Marshal.FreeHGlobal(data);
        }
    }

    internal static MenuItem Item(string title, string? icon, Action action)
    {
        var item = new MenuItem { Header = title };
        if (icon is not null)
        {
            var glyph = new LucideIcon { IconName = icon, Width = 20, Height = 20 };
            glyph.SetResourceReference(LucideIcon.StrokeProperty, "TextBrush");
            item.Icon = glyph;
        }
        item.Click += (_, args) =>
        {
            if (args.OriginalSource != item) return;
            UiText.Apply(UiText.Language);
            action();
        };
        return item;
    }

    private void ShowPanel()
    {
        if (_closing) return;
        RefreshOptions();
        DesktopPlacement.Show(_window);
    }

    private void BuildMenu()
    {
        UiText.Apply(_settings.Language);
        _menu.Items.Clear();
        _menu.Items.Add(Item(UiText.Open, "monitor", ShowPanel));
        _detectItem = Item(UiText.Detect, "refresh-cw", () => _ = DetectAsync(notify: true));
        _detectItem.IsEnabled = !_model.Busy;
        _detectItem.ToolTip = _model.Status;
        _menu.Items.Add(_detectItem);
        _menu.Items.Add(BuildPresetsMenu());
        _menu.Items.Add(new Separator());
        _startupItem = Item(UiText.Startup, "power", () => SetStartup(_startupItem.IsChecked));
        _startupItem.IsCheckable = true;
        _startupItem.IsChecked = _startup.Read().Enabled;
        _menu.Items.Add(_startupItem);
        AddChoice(UiText.Dark, "moon", _settings.Theme != "Light", () => SetTheme(false));
        AddChoice(UiText.Light, "sun", _settings.Theme == "Light", () => SetTheme(true));
        _menu.Items.Add(new Separator());
        AddChoice("English", "settings-2", _settings.Language == "en", () => SetLanguage("en"));
        AddChoice("Fran\u00e7ais", "settings-2", _settings.Language == "fr", () => SetLanguage("fr"));
        _menu.Items.Add(new Separator());
        _menu.Items.Add(Item(UiText.Restart, "rotate-cw", () => _ = ExitAsync(true)));
        _menu.Items.Add(Item(UiText.Quit, "power", () => _ = ExitAsync(false)));
    }

    private void AddChoice(string text, string icon, bool selected, Action action)
    {
        var item = Item(text, icon, action);
        item.IsCheckable = true;
        item.IsChecked = selected;
        _menu.Items.Add(item);
    }

    private static readonly BrightnessPreset[] Presets = [BrightnessPreset.Day, BrightnessPreset.Evening, BrightnessPreset.Night];

    internal static MenuItem PresetsMenu(BrightnessPresets presets, bool enabled, Action<BrightnessPreset> apply, Action<BrightnessPreset> save)
    {
        var root = Item(UiText.Presets, "sun", () => { });
        foreach (var preset in Presets)
        {
            var item = Item(UiText.PresetItem(preset, presets.Get(preset)), null, () => apply(preset));
            item.IsEnabled = enabled;
            root.Items.Add(item);
        }
        root.Items.Add(new Separator());
        var saveRoot = Item(UiText.SavePresetAs, null, () => { });
        saveRoot.IsEnabled = enabled;
        foreach (var preset in Presets)
            saveRoot.Items.Add(Item(UiText.PresetName(preset), null, () => save(preset)));
        root.Items.Add(saveRoot);
        return root;
    }

    private MenuItem BuildPresetsMenu() => PresetsMenu(_settings.Presets, _model.Monitors.Any(monitor => monitor.CanControl),
        preset =>
        {
            _menu.IsOpen = false;
            _model.SetAll(_settings.Presets.Get(preset));
        },
        preset =>
        {
            _menu.IsOpen = false;
            if (!_model.Monitors.Any(monitor => monitor.CanControl)) return;
            _settings = _settings with { Presets = _settings.Presets.With(preset, _model.AllBrightness) };
            SaveSettings();
        });

    private void Notify(string message, bool error = false) => _tray.ShowBalloonTip(5000,
        AppIdentity.DisplayName, message, error ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    private void SetLanguage(string language)
    {
        if (_settings.Language == language) return;
        _menu.IsOpen = false;
        _settings = _settings with { Language = language };
        UiText.Apply(language);
        _hardware.Language = language;
        SaveSettings();
        BuildMenu();
        _model.Replace([], _hardware);
        _model.Status = UiText.Detecting;
        _languageRefresh = DetectAsync(automatic: true);
    }

    private void RefreshOptions()
    {
        UiText.Apply(_settings.Language);
        var state = _startup.Read();
        _startupItem.IsChecked = state.Enabled;
        if (state.Warning is not null) _model.Status = state.Warning;
    }

    private void SetStartup(bool enabled)
    {
        try
        {
            _startup.SetEnabled(enabled);
            _settings = _settings with { StartupInitialized = true };
            SaveSettings();
            _model.Status = UiText.StartupResult(enabled);
        }
        catch (Exception exception) { _model.Status = StartupError(exception); Notify(_model.Status, true); }
        RefreshOptions();
    }

    private static string StartupError(Exception exception)
    {
        AppLog.Write("Start with Windows", exception);
        // StartupService only throws InvalidOperationException with an already localized, actionable message.
        return exception is InvalidOperationException ? exception.Message : UiText.StartupFailed;
    }

    private void SetTheme(bool light)
    {
        _menu.IsOpen = false;
        _settings = _settings with { Theme = light ? "Light" : "Dark" };
        Theme.Apply(light);
        SaveSettings();
        RefreshOptions();
    }

    private void SaveSettings()
    {
        try { _store.Save(_settings); _settingsWarning = null; }
        catch (Exception exception)
        {
            AppLog.Write("Saving settings", exception);
            _settingsWarning = UiText.SaveFailed;
            _model.Status = _settingsWarning;
            Notify(_settingsWarning, true);
        }
    }

    private void OnTrayWheel(int delta)
    {
        if (_closing) return;
        _wheelDelta += delta;
        if (!_wheelTimer.IsEnabled) _wheelTimer.Start();
    }

    private void ApplyWheel()
    {
        _wheelTimer.Stop();
        var delta = _wheelDelta;
        _wheelDelta = 0;
        if (_closing || delta == 0) return;
        var percent = _model.StepAll(delta);
        // The tooltip is restored when the cursor leaves the icon; do not leave a stale value behind.
        if (_trayWheel.IsHovering)
            _tray.Text = percent is { } value ? UiText.TrayBrightness(value) : UiText.TrayNoAdjustable;
    }

    private void OnAvailabilityTick(object? sender, EventArgs args)
    {
        if (_closing || !_recovery.NeedsDetection) { _availabilityTimer.Stop(); return; }
        if (!_model.Busy && !_displayDebounce.IsEnabled) _ = DetectAsync(automatic: true, recovery: true);
    }

    private async Task<bool> TryRecoverAsync(CancellationToken cancellation)
    {
        if (_closing || !_recovery.NeedsDetection) return true;
        if (_model.Busy || _displayDebounce.IsEnabled) return false;
        await DetectAsync(automatic: true, recovery: true, cancellationToken: cancellation);
        return !_recovery.NeedsDetection;
    }

    private async Task RecoverAsync()
    {
        if (_closing) return;
        _recovery.Invalidate();
        _availabilityTimer.Start();
        try { await _recovery.RequestAsync(); }
        catch (Exception exception)
        {
            AppLog.Write("Display recovery", exception);
            if (!_closing) _model.Status = UiText.DetectionFailed;
        }
    }

    private async Task DetectAsync(bool automatic = false, bool notify = false, bool recovery = false,
        CancellationToken cancellationToken = default)
    {
        UiText.Apply(_settings.Language);
        if (_closing) return;
        if (_model.Busy) { if (automatic) _detectAgain = true; return; }
        _model.Busy = true;
        _availabilityTimer.Stop();
        _detectItem.IsEnabled = false;
        foreach (var monitor in _model.Monitors) monitor.Retire();
        _model.Status = UiText.Detecting;
        var language = _settings.Language;
        try
        {
            var response = await _hardware.DetectAsync(cancellationToken);
            if (_closing) return;
            if (language != _settings.Language) { _detectAgain = true; return; }
            _model.Replace(response.Monitors ?? [], _hardware);
            _recovery.Observe(response);
            var controlled = _model.Monitors.Count(monitor => monitor.CanControl);
            _model.Status = response.Error ?? (_model.Monitors.Count == 0
                ? UiText.Empty
                : UiText.Detected(_model.Monitors.Count, controlled));
            if (response.Warning is not null) _model.Status += " " + response.Warning;
            if (_displayPower.Warning is not null) _model.Status += " " + _displayPower.Warning;
            if (_settingsWarning is not null) _model.Status += " " + _settingsWarning;
            var startup = _startup.Read();
            if (startup.Warning is not null) _model.Status += " " + startup.Warning;
            _detectItem.ToolTip = _model.Status;
            if (notify || (!automatic && !recovery && (response.Error is not null || _settingsWarning is not null))) Notify(_model.Status, response.Error is not null);
        }
        catch (Exception exception)
        {
            if (!_closing)
            {
                _recovery.Invalidate();
                _model.Replace([], _hardware);
                AppLog.Write("Display detection", exception);
                _model.Status = UiText.DetectionFailed;
                if (!automatic && !recovery) Notify(_model.Status, true);
            }
        }
        finally
        {
            _model.Busy = false;
            _detectItem.IsEnabled = true;
            UpdateRecoverySchedule(quickRetry: !recovery);
            if (_detectAgain && !_closing) { _detectAgain = false; ScheduleDetection(); }
        }
    }

    private void UpdateRecoverySchedule(bool quickRetry)
    {
        _availabilityTimer.Stop();
        if (_closing || !_recovery.NeedsDetection) return;
        _availabilityTimer.Start();
        if (quickRetry) _ = RecoverAsync();
    }

    private void OnDisplayChanged(object? sender, EventArgs args) => _application.Dispatcher.BeginInvoke(ScheduleDetection);
    private nint OnPowerMessage(nint window, int message, nint parameter, nint data, ref bool handled)
    {
        if (!_closing && _displayPower.IsDisplayOnMessage(message, parameter, data))
            _application.Dispatcher.BeginInvoke(ScheduleDetection);
        return 0;
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs args)
    {
        if (args.Reason == SessionSwitchReason.SessionUnlock)
            _application.Dispatcher.BeginInvoke(ScheduleDetection);
    }

    private void OnPowerChanged(object sender, PowerModeChangedEventArgs args)
    {
        if (args.Mode == PowerModes.Resume) _application.Dispatcher.BeginInvoke(ScheduleDetection);
    }
    private void ScheduleDetection()
    {
        if (_closing) return;
        foreach (var monitor in _model.Monitors) monitor.Retire();
        _displayDebounce.Stop();
        _displayDebounce.Start();
    }

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs args)
    {
        _closing = true;
        StopDetectionMonitoring();
        _tray.Visible = false;
        _tray.Dispose();
        _hardware.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public async Task ExitAsync(bool restart, string? smokeContinuation = null)
    {
        if (_closing) return;
        _closing = true;
        StopDetectionMonitoring();
        _application.SessionEnding -= OnSessionEnding;
        foreach (var monitor in _model.Monitors) monitor.Retire();
        _menu.IsOpen = false;
        _window.Hide();
        _tray.Visible = false;
        _tray.Dispose();
        _icon.Dispose();
        try
        {
            await _hardware.DisposeAsync();
            if (restart)
            {
                var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
                info.ArgumentList.Add("--wait-for-exit");
                info.ArgumentList.Add(Environment.ProcessId.ToString());
                if (smokeContinuation is not null)
                {
                    info.ArgumentList.Add("--smoke-test");
                    info.ArgumentList.Add(smokeContinuation);
                }
                using var next = Process.Start(info) ?? throw new InvalidOperationException(Lumintra.Core.LocalizedText.Choose("The new instance could not start.", "La nouvelle instance n'a pas démarré."));
            }
        }
        catch (Exception exception)
        {
            AppLog.Write(restart ? "Restart" : "Exit", exception);
            MessageBox.Show(UiText.RestartFailed, AppIdentity.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _window.AllowClose = true;
            _window.Close();
            _application.Shutdown();
        }
    }

    private void StopDetectionMonitoring()
    {
        _wheelTimer.Stop();
        _trayWheel.Dispose();
        _displayDebounce.Stop();
        _availabilityTimer.Stop();
        _recovery.Dispose();
        _powerSource.RemoveHook(OnPowerMessage);
        _displayPower.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
    }
}