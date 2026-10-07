using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lumintra.Presentation;

public partial class PanelWindow : Window
{
    public bool AllowClose { get; set; }
    public bool KeepOpen { get; set; }
    internal bool IsBackdropActive { get; private set; }
    private HwndSource? _source;

    public PanelWindow(PanelViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        SourceInitialized += (_, _) =>
        {
            _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            _source?.AddHook(OnWindowMessage);
            ApplyBackdrop();
        };
        IsVisibleChanged += (_, _) => { if (IsVisible) ApplyBackdrop(); };
        Theme.Changed += OnThemeChanged;
        Closed += (_, _) => { Theme.Changed -= OnThemeChanged; _source?.RemoveHook(OnWindowMessage); };
    }

    internal void ApplyBackdrop(bool? allowTransparency = null)
    {
        IsBackdropActive = NativeBackdrop.Apply(this, (allowTransparency ?? true) && NativeBackdrop.TransparencyAllowed);
        if (_source?.CompositionTarget is { } composition) composition.BackgroundColor = Colors.Transparent;
        Background = IsBackdropActive ? Brushes.Transparent : (Brush)FindResource("BackgroundBrush");
        Shell.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, IsBackdropActive ? "GlassTintBrush" : "BackgroundBrush");
    }

    private void OnThemeChanged() => ApplyBackdrop();

    private nint OnWindowMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message is 0x031E or 0x0320 or 0x001A)
            Dispatcher.BeginInvoke(() => { if (!AllowClose) Theme.Apply(Theme.IsLight); });
        return 0;
    }

    public void AnimateOpen()
    {
        if (SystemParameters.ClientAreaAnimation)
            Shell.BeginAnimation(OpacityProperty, new DoubleAnimation(0.65, 1, TimeSpan.FromMilliseconds(130)));
    }

    private void OnDeactivated(object? sender, EventArgs args) { if (!KeepOpen) Hide(); }
    private void OnClosing(object? sender, CancelEventArgs args) { if (!AllowClose) { args.Cancel = true; Hide(); } }
    private void OnKeyDown(object sender, KeyEventArgs args) { if (args.Key == Key.Escape) Hide(); }
}