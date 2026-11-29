using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lumintra.Presentation;

internal static class TrayIconFactory
{
    /// <summary>The golden sun from the icon kit, at the size Windows uses for notification-area icons.</summary>
    public static System.Drawing.Icon Create()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Lumintra;component/Brand/Lumintra_Tray.ico"))
            ?? throw new InvalidOperationException("Missing tray icon resource.");
        using var stream = resource.Stream;
        return new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
    }

    public static void Export(string path)
    {
        int[] sizes = [16, 24, 32, 48, 64, 128, 256];
        var frames = new List<byte[]>();
        foreach (var size in sizes)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Render(size)));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            frames.Add(stream.ToArray());
        }
        using var file = File.Create(path);
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
        var offset = 6 + 16 * sizes.Length;
        for (var index = 0; index < sizes.Length; index++)
        {
            writer.Write((byte)(sizes[index] == 256 ? 0 : sizes[index]));
            writer.Write((byte)(sizes[index] == 256 ? 0 : sizes[index]));
            writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((ushort)1); writer.Write((ushort)32);
            writer.Write(frames[index].Length); writer.Write(offset);
            offset += frames[index].Length;
        }
        foreach (var frame in frames) writer.Write(frame);
    }

    private static RenderTargetBitmap Render(int size)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var image = new BitmapImage(new Uri("pack://application:,,,/Lumintra;component/Brand/lumintra_systray.png"));
            var scale = Math.Min(size / image.Width, size / image.Height);
            var width = image.Width * scale;
            var height = image.Height * scale;
            context.DrawImage(image, new Rect((size - width) / 2, (size - height) / 2, width, height));
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }
}