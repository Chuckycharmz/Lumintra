using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lumintra.Core;
using Lumintra.Services;

namespace Lumintra.Presentation;

internal static class VisualCheck
{
    public static async Task RunAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var name in new[] { "sun", "moon", "monitor", "refresh-cw", "rotate-cw", "power", "x", "check", "settings-2" })
            LucideIcon.LoadGeometry(name);
        var hardware = new HardwareClient();
        var backdropResults = new List<string>();
        foreach (var language in new[] { "en", "fr" })
        {
        UiText.Apply(language);
        var model = new PanelViewModel();
        model.Replace([
            new MonitorSnapshot("test-1", "DELL U2723QE", "DisplayPort · DDC/CI", 72, null, 0, 100),
            new MonitorSnapshot("test-2", language == "en" ? "Built-in display" : "Écran intégré", "WMI", 46, null, 0, 100),
            new MonitorSnapshot("test-3", "Moniteur au nom exceptionnellement long pour vérifier la mise en page", "HDMI", null,
                LocalizedText.Choose("Brightness unavailable. Enable DDC/CI in the display menu and run detection again.", "Luminosité indisponible. Activez DDC/CI dans le menu de l'écran, puis relancez la détection."))
        ], hardware);
        model.Status = "Détection terminée : 3 écrans, 2 réglables.";
        foreach (var light in new[] { false, true })
        {
            Theme.Apply(light);
            var window = new PanelWindow(model) { KeepOpen = true, AllowClose = true, Left = -2000, Top = -2000 };
            window.Show();
            window.UpdateLayout();
            var descendants = Descendants(window).ToList();
            var selectedSlider = descendants.OfType<Slider>().First(slider => slider.IsVisible);
            if (!selectedSlider.Focus() || !selectedSlider.IsKeyboardFocused
                || selectedSlider.Background is not SolidColorBrush { Color.A: 0 })
                throw new InvalidOperationException("A focused slider must retain a transparent background.");
            if (descendants.OfType<Button>().Any() || descendants.OfType<CheckBox>().Any()
                || descendants.OfType<TextBlock>().Any(text => text.IsVisible && (text.Text.Contains("DDC/CI") && !text.Text.Contains("unavailable") && !text.Text.Contains("indisponible"))))
                throw new InvalidOperationException("The compact panel contains an action or a technical subtitle.");
            if (language == "en")
            {
                DesktopPlacement.Show(window);
                await Task.Delay(250);
                if (window.AllowsTransparency)
                    throw new InvalidOperationException("The glass panel must not use a layered WPF window.");
                backdropResults.Add($"{(light ? "Light" : "Dark")}: native blur accepted={window.IsBackdropActive}; transparency allowed={NativeBackdrop.TransparencyAllowed}");
                CaptureDesktop(window, directory, $"desktop-{(light ? "light" : "dark")}");
            }
            window.ApplyBackdrop(false);
            if (window.IsBackdropActive || window.Background is not SolidColorBrush { Color.A: 255 }
                || window.Shell.Background is not SolidColorBrush { Color.A: 255 })
                throw new InvalidOperationException("The no-transparency fallback must be opaque.");
            if (language == "en")
            {
                await Task.Delay(200);
                CaptureDesktop(window, directory, $"desktop-{(light ? "light" : "dark")}-opaque");
            }
            foreach (var dpi in new[] { 96d, 144d, 192d })
            {
                var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi / 96),
                    (int)Math.Ceiling(window.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
                image.Render(window);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var stream = File.Create(Path.Combine(directory, $"{language}-{(light ? "light" : "dark")}-{dpi}.png"));
                encoder.Save(stream);
            }
            window.Close();
            var menu = new GlassContextMenu { Placement = PlacementMode.Absolute, HorizontalOffset = 20, VerticalOffset = 20 };
            menu.Items.Add(ApplicationHost.Item(UiText.Open, "monitor", () => { }));
            menu.Items.Add(ApplicationHost.Item(UiText.Detect, "refresh-cw", () => { }));
            var presets = ApplicationHost.PresetsMenu(new BrightnessPresets(), true, _ => { }, _ => { });
            menu.Items.Add(presets);
            menu.Items.Add(new Separator());
            var startup = ApplicationHost.Item(UiText.Startup, "power", () => { });
            startup.IsCheckable = true;
            startup.IsChecked = true;
            menu.Items.Add(startup);
            menu.Items.Add(ApplicationHost.Item(UiText.Dark, "moon", () => { }));
            menu.Items.Add(ApplicationHost.Item(UiText.Light, "sun", () => { }));
            menu.Items.Add(new Separator());
            foreach (var option in new[] { ("English", "en"), ("Fran\u00e7ais", "fr") })
            {
                var choice = ApplicationHost.Item(option.Item1, "settings-2", () => { });
                choice.IsCheckable = true;
                choice.IsChecked = language == option.Item2;
                menu.Items.Add(choice);
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(ApplicationHost.Item(UiText.Restart, "rotate-cw", () => { }));
            menu.Items.Add(ApplicationHost.Item(UiText.Quit, "power", () => { }));
            menu.IsOpen = true;
            menu.UpdateLayout();
            menu.ApplyBackdrop(false);
            foreach (var dpi in new[] { 96d, 144d, 192d })
            {
                var image = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth * dpi / 96),
                    (int)Math.Ceiling(menu.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
                image.Render(menu);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var stream = File.Create(Path.Combine(directory, $"menu-{language}-{(light ? "light" : "dark")}-{dpi}.png"));
                encoder.Save(stream);
            }
            presets.IsSubmenuOpen = true;
            menu.UpdateLayout();
            if (presets.Template.FindName("PART_Popup", presets) is not Popup { IsOpen: true, Child: FrameworkElement submenu })
                throw new InvalidOperationException("The presets submenu did not open.");
            submenu.UpdateLayout();
            if (presets.Items.OfType<MenuItem>().Count() != 4 || submenu.ActualWidth < 200 || submenu.ActualHeight < 100
                || !Equals(presets.Items.OfType<MenuItem>().First().Header, language == "fr" ? "Jour — 100 %" : "Day — 100 %"))
                throw new InvalidOperationException("The presets submenu content or layout is incorrect.");
            Capture(submenu, directory, $"presets-{language}-{(light ? "light" : "dark")}");
            presets.IsSubmenuOpen = false;
            menu.IsOpen = false;
            foreach (var nextLight in new[] { !light, light })
            {
                Theme.Apply(nextLight);
                menu.IsOpen = true;
                menu.UpdateLayout();
                menu.ApplyBackdrop(false);
                var expectedBackground = ((SolidColorBrush)Application.Current.Resources["PanelBrush"]).Color;
                var expectedText = ((SolidColorBrush)Application.Current.Resources["TextBrush"]).Color;
                if (((SolidColorBrush)menu.Background).Color != expectedBackground
                    || menu.Items.OfType<MenuItem>().Any(item => ((SolidColorBrush)item.Foreground).Color != expectedText)
                    || Descendants(menu).OfType<LucideIcon>().Any(icon => ((SolidColorBrush)icon.Stroke).Color != expectedText
                        && ((SolidColorBrush)icon.Stroke).Color != ((SolidColorBrush)Application.Current.Resources["ActiveBrush"]).Color))
                    throw new InvalidOperationException($"A reused menu retained colors: background={menu.Background}, expected={expectedBackground}; text={string.Join(',', menu.Items.OfType<MenuItem>().Select(item => item.Foreground))}, expected={expectedText}; icons={string.Join(',', Descendants(menu).OfType<LucideIcon>().Select(icon => icon.Stroke))}.");
                Capture(menu, directory, $"menu-switch-{language}-{(nextLight ? "light" : "dark")}");
                menu.IsOpen = false;
            }
        }
        await VerifySliderAsync();
        await VerifyRecoveryAsync();
        VerifyAllDisplaysSlider();
        }
        TrayIconFactory.Export(Path.Combine(directory, "Lumintra.ico"));
        await VerifyGlassAsync(directory, hardware, backdropResults);
        await hardware.DisposeAsync();
        UiText.Apply("en");
        File.WriteAllText(Path.Combine(directory, "result.txt"), "PASS: 9 SVG loaded; EN/FR compact panel and menus in dark/light at 96/144/192 DPI; reused-menu theme changes, measured desktop translucency and opaque fallback verified; no panel actions or technical subtitles; slider coalescing, identities, readback, failure, automatic recovery without write replay and retirement verified; all-displays slider average, write-through and single-display hiding verified; presets submenu rendered in EN/FR; no hardware calls or user settings changes.\n" + string.Join("\n", backdropResults));
    }

    private static async Task VerifyGlassAsync(string directory, HardwareClient hardware, List<string> results)
    {
        var model = new PanelViewModel();
        model.Replace([new("sample-one", "AW2725DF", "test", 65, null), new("sample-two", "27GN7", "test", 80, null)], hardware);
        var backing = new Window
        {
            Left = 60, Top = 60, Width = 660, Height = 720, WindowStyle = WindowStyle.None,
            ShowInTaskbar = false, Topmost = true, Background = Brushes.Teal
        };
        var panel = new PanelWindow(model) { Left = 100, Top = 90, KeepOpen = true, AllowClose = true };
        var menu = new GlassContextMenu { Placement = PlacementMode.Absolute, HorizontalOffset = 100, VerticalOffset = 340 };
        menu.Items.Add(ApplicationHost.Item("Open Lumintra", "monitor", () => { }));
        menu.Items.Add(ApplicationHost.Item("Detect displays", "refresh-cw", () => { }));
        menu.Items.Add(new Separator());
        menu.Items.Add(ApplicationHost.Item("Light theme", "sun", () => { }));
        menu.Items.Add(ApplicationHost.Item("Quit", "power", () => { }));
        try
        {
            backing.Show();
            panel.Show();
            foreach (var light in new[] { false, true, false })
            {
                menu.IsOpen = false;
                Theme.Apply(light);
                panel.Activate();
                menu.IsOpen = true;
                menu.UpdateLayout();
                if (!NativeBackdrop.TransparencyAllowed)
                {
                    if (panel.IsBackdropActive || menu.IsBackdropActive) throw new InvalidOperationException("Transparency preferences were ignored.");
                    results.Add("Pixel transparency comparison skipped: Windows transparency disabled or unsupported.");
                    continue;
                }
                if (!panel.IsBackdropActive || !menu.IsBackdropActive) throw new InvalidOperationException("The native glass effect was rejected.");
                backing.Background = new SolidColorBrush(Color.FromRgb(20, 105, 130));
                await Task.Delay(350);
                using var panelBefore = ReadDesktop(panel);
                using var menuBefore = ReadDesktop(menu);
                CaptureDesktop(panel, directory, $"glass-panel-{(light ? "light" : "dark")}-blue");
                CaptureDesktop(menu, directory, $"glass-menu-{(light ? "light" : "dark")}-blue");
                backing.Background = new SolidColorBrush(Color.FromRgb(185, 75, 40));
                await Task.Delay(350);
                using var panelAfter = ReadDesktop(panel);
                using var menuAfter = ReadDesktop(menu);
                var panelDifference = PixelDifference(panelBefore, panelAfter);
                var menuDifference = PixelDifference(menuBefore, menuAfter);
                results.Add($"{(light ? "Light" : "Dark")} translucency pixel difference: panel={panelDifference:F1}, menu={menuDifference:F1} (minimum 8).");
                CaptureDesktop(panel, directory, $"glass-panel-{(light ? "light" : "dark")}-orange");
                CaptureDesktop(menu, directory, $"glass-menu-{(light ? "light" : "dark")}-orange");
                if (panelDifference < 8 || menuDifference < 8)
                    throw new InvalidOperationException($"Glass is effectively opaque: panel difference={panelDifference:F1}, menu difference={menuDifference:F1}.");
            }
            panel.ApplyBackdrop(false);
            menu.ApplyBackdrop(false);
            if (panel.IsBackdropActive || menu.IsBackdropActive
                || panel.Shell.Background is not SolidColorBrush { Color.A: 255 }
                || menu.Background is not SolidColorBrush { Color.A: 255 })
                throw new InvalidOperationException("The glass surfaces did not restore their opaque fallback.");
        }
        finally { menu.IsOpen = false; panel.Close(); backing.Close(); }
    }

    private static double PixelDifference(System.Drawing.Bitmap before, System.Drawing.Bitmap after)
    {
        double difference = 0;
        var count = 0;
        for (var row = 12; row < before.Height - 12; row += 5)
            for (var column = 12; column < before.Width - 12; column += 5)
            {
                var first = before.GetPixel(column, row);
                var second = after.GetPixel(column, row);
                difference += Math.Max(Math.Abs(first.R - second.R), Math.Max(Math.Abs(first.G - second.G), Math.Abs(first.B - second.B)));
                count++;
            }
        return difference / Math.Max(1, count);
    }

    private static System.Drawing.Bitmap ReadDesktop(FrameworkElement window)
    {
        var origin = window.PointToScreen(new Point(0, 0));
        var dpi = VisualTreeHelper.GetDpi(window);
        var bitmap = new System.Drawing.Bitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY));
        try
        {
            using var graphics = System.Drawing.Graphics.FromImage(bitmap);
            graphics.CopyFromScreen((int)origin.X, (int)origin.Y, 0, 0, bitmap.Size);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    internal static void CaptureDesktop(FrameworkElement window, string directory, string name)
    {
        using var bitmap = ReadDesktop(window);
        var colors = new HashSet<int>();
        for (var row = 8; row < bitmap.Height - 8; row += 3)
            for (var column = 8; column < bitmap.Width - 8; column += 3)
                colors.Add(bitmap.GetPixel(column, row).ToArgb());
        if (colors.Count < 8) throw new InvalidOperationException("The desktop capture is blank or the desktop is unavailable.");
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    internal static void Capture(FrameworkElement element, string directory, string name)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(stream);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static async Task VerifySliderAsync()
    {
        var calls = new List<(string Id, int Value)>();
        var firstReply = new TaskCompletionSource<HardwareResponse>();
        var firstSent = new TaskCompletionSource();
        var secondSent = new TaskCompletionSource();
        var monitor = new MonitorViewModel(new("one", "Monitor one", "test", 20, null), 1, (id, value) =>
        {
            calls.Add((id, value));
            if (calls.Count == 1) { firstSent.SetResult(); return firstReply.Task; }
            secondSent.SetResult();
            return Task.FromResult(new HardwareResponse(Brightness: value - 1));
        });
        for (var value = 21; value <= 70; value++) monitor.Brightness = value;
        await firstSent.Task.WaitAsync(TimeSpan.FromSeconds(3));
        if (calls.Count != 1 || calls[0] != ("one", 70)) throw new InvalidOperationException("Regroupement des commandes incorrect.");
        monitor.Brightness = 85;
        firstReply.SetResult(new(Brightness: 70));
        await secondSent.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Task.Yield();
        if (calls.Count != 2 || calls[1] != ("one", 85) || monitor.Brightness != 84)
            throw new InvalidOperationException("Derniere consigne ou lecture de retour incorrecte.");
        var otherSent = new TaskCompletionSource();
        var other = new MonitorViewModel(new("two", "Monitor two", "test", 30, null), 2, (id, _) =>
        {
            if (id != "two") throw new InvalidOperationException("Identite incorrecte.");
            otherSent.SetResult();
            return Task.FromResult(new HardwareResponse(Error: "Ecran debranche"));
        });
        other.Brightness = 42;
        await otherSent.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Task.Yield();
        if (other.CanControl || other.ValueText != UiText.Unavailable || monitor.Brightness != 84)
            throw new InvalidOperationException("Isolation des ecrans ou erreur incorrecte.");
        monitor.Brightness = 55;
        monitor.Retire();
        await Task.Delay(200);
        if (calls.Count != 2) throw new InvalidOperationException("Commande envoyee apres retrait du moniteur.");
    }

    private static void VerifyAllDisplaysSlider()
    {
        var model = new PanelViewModel();
        Task<HardwareResponse> Send(string id, int percent) => Task.FromResult(new HardwareResponse(Brightness: percent));
        model.Replace([new("all-1", "Monitor one", "test", 40, null), new("all-2", "Monitor two", "test", 80, null)], Send);
        var window = new PanelWindow(model) { KeepOpen = true, AllowClose = true, Left = -2000, Top = -2000 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var slider = Descendants(window.AllDisplays).OfType<Slider>().Single();
            if (!window.AllDisplays.IsVisible || slider.Value != 60)
                throw new InvalidOperationException("The all-displays slider must be visible and show the average.");
            slider.Value = 33;
            if (model.Monitors.Any(monitor => monitor.Brightness != 33))
                throw new InvalidOperationException("The all-displays slider did not set every display.");
            model.Replace([new("all-1", "Monitor one", "test", 40, null)], Send);
            window.UpdateLayout();
            if (window.AllDisplays.IsVisible) throw new InvalidOperationException("The all-displays slider must be hidden with one display.");
        }
        finally { model.Replace([], Send); window.Close(); }
    }

    private static async Task VerifyRecoveryAsync()
    {
        foreach (var throws in new[] { false, true })
        {
            var panel = new PanelViewModel();
            var requested = new TaskCompletionSource<Task>();
            var resume = new TaskCompletionSource();
            var writes = 0;
            var detections = 0;
            Task<HardwareResponse> Send(string id, int percent)
            {
                writes++;
                if (throws) throw new IOException("Readback failed");
                return Task.FromResult(new HardwareResponse(Error: "Write sent, but readback failed"));
            }
            using var recovery = new DetectionRecovery(_ =>
            {
                detections++;
                panel.Replace([new("recover", "27GN7", "test", 42, null)], Send);
                return Task.FromResult(true);
            }, (_, token) => resume.Task.WaitAsync(token));
            panel.RecoveryRequested = id =>
            {
                if (id != "recover") throw new InvalidOperationException("Incorrect recovery identity.");
                requested.SetResult(recovery.RequestAsync());
            };
            panel.Replace([new("recover", "27GN7", "test", 20, null)], Send);
            var oldMonitor = panel.Monitors.Single();
            oldMonitor.Brightness = 42;
            var pending = await requested.Task.WaitAsync(TimeSpan.FromSeconds(3));
            if (oldMonitor.CanControl || oldMonitor.ValueText != UiText.Unavailable
                || !oldMonitor.Status.Contains(UiText.RecoveryScheduled))
                throw new InvalidOperationException("The unknown write result was not invalidated before recovery.");
            oldMonitor.Brightness = 90;
            resume.SetResult();
            await pending.WaitAsync(TimeSpan.FromSeconds(3));
            await Task.Delay(200);
            if (writes != 1 || detections != 1 || oldMonitor.CanControl
                || !panel.Monitors.Single().CanControl || panel.Monitors.Single().Brightness != 42)
                throw new InvalidOperationException("Recovery failed or replayed an old brightness command.");
        }

        foreach (var throws in new[] { false, true })
        {
            var sent = new TaskCompletionSource();
            var reply = new TaskCompletionSource<HardwareResponse>();
            var requests = 0;
            var monitor = new MonitorViewModel(new("retired", "Monitor", "test", 20, null), 1,
                (_, _) => { sent.SetResult(); return reply.Task; }, _ => requests++);
            monitor.Brightness = 50;
            await sent.Task.WaitAsync(TimeSpan.FromSeconds(3));
            monitor.Retire();
            if (throws) reply.SetException(new IOException("Disconnected"));
            else reply.SetResult(new(Error: "Disconnected"));
            await Task.Delay(200);
            if (requests != 0) throw new InvalidOperationException("A retired display requested recovery.");
        }
    }
}