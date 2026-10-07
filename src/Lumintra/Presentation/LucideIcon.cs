using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace Lumintra.Presentation;

public sealed class LucideIcon : FrameworkElement
{
    private static readonly Dictionary<string, Geometry> Cache = new();
    public static readonly DependencyProperty IconNameProperty = DependencyProperty.Register(
        nameof(IconName), typeof(string), typeof(LucideIcon),
        new FrameworkPropertyMetadata("sun", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(LucideIcon),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public string IconName { get => (string)GetValue(IconNameProperty); set => SetValue(IconNameProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(20, 20);

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        var scale = Math.Min(ActualWidth, ActualHeight) / 24;
        context.PushTransform(new TranslateTransform((ActualWidth - 24 * scale) / 2,
            (ActualHeight - 24 * scale) / 2));
        context.PushTransform(new ScaleTransform(scale, scale));
        var pen = new Pen(Stroke, 2)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
        };
        foreach (var shape in ((GeometryGroup)LoadGeometry(IconName)).Children)
            context.DrawGeometry(null, pen, shape);
        context.Pop();
        context.Pop();
    }

    public static Geometry LoadGeometry(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        var resource = Application.GetResourceStream(new Uri($"/Lumintra;component/Icons/{name}.svg", UriKind.Relative))
            ?? throw new InvalidOperationException($"Icone absente : {name}");
        using var stream = resource.Stream;
        var document = XDocument.Load(stream);
        var geometry = new GeometryGroup();
        foreach (var element in document.Root!.Elements())
        {
            double Number(string attribute) => double.Parse(element.Attribute(attribute)?.Value ?? "0", CultureInfo.InvariantCulture);
            Geometry shape = element.Name.LocalName switch
            {
                "path" => Geometry.Parse(element.Attribute("d")!.Value),
                "circle" => new EllipseGeometry(new Point(Number("cx"), Number("cy")), Number("r"), Number("r")),
                "line" => new LineGeometry(new Point(Number("x1"), Number("y1")), new Point(Number("x2"), Number("y2"))),
                "rect" => new RectangleGeometry(new Rect(Number("x"), Number("y"), Number("width"), Number("height")),
                    Number("rx"), element.Attribute("ry") is null ? Number("rx") : Number("ry")),
                _ => throw new NotSupportedException($"Primitive SVG non prise en charge : {element.Name.LocalName}")
            };
            geometry.Children.Add(shape);
        }
        geometry.Freeze();
        Cache.Add(name, geometry);
        return geometry;
    }
}