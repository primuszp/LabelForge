using System.Globalization;
using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class YoloAnnotationExporterTests
{
    [Fact]
    public async Task ExportUsesInvariantDecimalsUnderHungarianCulture()
    {
        var folder = Directory.CreateTempSubdirectory("lf-yolo-").FullName;
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("hu-HU");
            var polygon = new PolygonShape();
            polygon.Vertices.Add(new Point2D(10, 10));
            polygon.Vertices.Add(new Point2D(50, 10));
            polygon.Vertices.Add(new Point2D(30, 40));
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 100) };
            document.Annotations.Add(new Annotation { Label = "box", Shape = new RectangleShape { X = 10, Y = 20, Width = 30, Height = 40 } });
            document.Annotations.Add(new Annotation { Label = "box", Shape = polygon });

            var path = await new YoloAnnotationExporter().ExportAsync(document, folder, ["box"]);

            var lines = await File.ReadAllLinesAsync(path);
            Assert.Equal("0 0.250000 0.400000 0.300000 0.400000", lines[0]);
            Assert.Equal("0 0.100000 0.100000 0.500000 0.100000 0.300000 0.400000", lines[1]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            Directory.Delete(folder, true);
        }
    }
}
