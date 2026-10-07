using System.Windows;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Media;

namespace Lumintra.Presentation;

public static class Theme
{
    private static readonly Dictionary<string, PaletteColor> Palette = [];
    public static bool IsLight { get; private set; }
    public static event Action? Changed;

    public static void Apply(bool light)
    {
        IsLight = light;
        string[] keys = ["BackgroundBrush", "PanelBrush", "SurfaceBrush", "BorderBrush", "ActiveBrush", "AccentBrush", "TextBrush", "SecondaryBrush", "GlassTintBrush", "TrackBrush", "ThumbBorderBrush"];
        string[] colors = light
            ? ["#F5F5F7", "#F7F7F9", "#10000000", "#24000000", "#555861", "#FFFFFF", "#222328", "#3F4149", "#B8FAFAFC", "#33000000", "#60555861"]
            : ["#252529", "#28282D", "#18FFFFFF", "#30FFFFFF", "#DDDEE3", "#F8F8FA", "#F5F5F7", "#E4E4EA", "#B0202024", "#48FFFFFF", "#70FFFFFF"];
        for (var index = 0; index < keys.Length; index++)
        {
            var color = SystemParameters.HighContrast ? keys[index] switch
            {
                "BackgroundBrush" or "PanelBrush" or "GlassTintBrush" or "SurfaceBrush" => SystemColors.WindowColor,
                "ActiveBrush" or "AccentBrush" => SystemColors.HighlightColor,
                _ => SystemColors.WindowTextColor
            } : (Color)ColorConverter.ConvertFromString(colors[index]);
            if (Palette.TryGetValue(keys[index], out var entry))
                entry.Color = color;
            else
            {
                entry = new PaletteColor { Color = color };
                Palette.Add(keys[index], entry);
                var brush = new SolidColorBrush();
                BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty,
                    new Binding(nameof(PaletteColor.Color)) { Source = entry, Mode = BindingMode.OneWay });
                Application.Current.Resources[keys[index]] = brush;
            }
        }
        Changed?.Invoke();
    }

    private sealed class PaletteColor : INotifyPropertyChanged
    {
        private Color _color;
        public Color Color
        {
            get => _color;
            set { _color = value; PropertyChanged?.Invoke(this, new(nameof(Color))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}