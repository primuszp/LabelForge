using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LabelForge.App.Tests;

internal static class TestImages
{
    public static string WritePng(int width, int height)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lf-{Guid.NewGuid():N}.png");
        WritePngTo(path, width, height);
        return path;
    }

    public static void WritePngTo(string path, int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
