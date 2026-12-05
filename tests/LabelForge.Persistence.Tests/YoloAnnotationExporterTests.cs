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

    [Fact]
    public async Task Obb_ExportsAsBoundingBoxOfCorners()
    {
        var folder = Directory.CreateTempSubdirectory("lf-yolo-").FullName;
        try
        {
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 100) };
            document.Annotations.Add(new Annotation { Label = "box", Shape = new RotatedRectangleShape { CenterX = 50, CenterY = 50, Width = 20, Height = 10, Angle = 90 } });
            var path = await new YoloAnnotationExporter().ExportAsync(document, folder, ["box"]);
            Assert.Equal("0 0.500000 0.500000 0.100000 0.200000", Assert.Single(await File.ReadAllLinesAsync(path)));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Coco_Obb_SegmentationIsCorners()
    {
        var folder = Directory.CreateTempSubdirectory("lf-coco-").FullName;
        try
        {
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 100) };
            document.Annotations.Add(new Annotation { Label = "box", Shape = new RotatedRectangleShape { CenterX = 50, CenterY = 50, Width = 20, Height = 10, Angle = 90 } });
            var path = await new CocoAnnotationExporter().ExportAsync(document, folder, ["box"]);
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var annotation = json.RootElement.GetProperty("annotations")[0];
            Assert.Equal(8, annotation.GetProperty("segmentation")[0].GetArrayLength());
            Assert.Equal([45d, 40d, 10d, 20d], annotation.GetProperty("bbox").EnumerateArray().Select(v => v.GetDouble()));
        }
        finally { Directory.Delete(folder, true); }
    }
}
