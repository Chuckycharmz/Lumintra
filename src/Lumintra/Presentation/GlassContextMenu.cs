using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lumintra.Presentation;

internal sealed class GlassContextMenu : ContextMenu
{
    internal bool IsBackdropActive { get; private set; }

    public GlassContextMenu()
    {
        SetResourceReference(StyleProperty, typeof(ContextMenu));
        Opened += (_, _) => { Theme.Changed += OnThemeChanged; ApplyBackdrop(); };
        Closed += (_, _) =>
        {
            Theme.Changed -= OnThemeChanged;
            if (PresentationSource.FromVisual(this) is HwndSource source) NativeBackdrop.Apply(source.Handle, false);
        };
    }

    private void OnThemeChanged() => ApplyBackdrop();

    internal void ApplyBackdrop(bool? allowTransparency = null)
    {
        var source = PresentationSource.FromVisual(this) as HwndSource;
        if (source?.CompositionTarget is { } composition) composition.BackgroundColor = Colors.Transparent;
        IsBackdropActive = NativeBackdrop.Apply(source?.Handle ?? 0,
            (allowTransparency ?? true) && NativeBackdrop.TransparencyAllowed);
        SetResourceReference(BackgroundProperty, IsBackdropActive ? "GlassTintBrush" : "PanelBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(BorderBrushProperty, "BorderBrush");
    }
}