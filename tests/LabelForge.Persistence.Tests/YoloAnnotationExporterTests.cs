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

    private static async Task<System.Text.Json.JsonElement> ExportCoco(params AnnotationShape[] shapes)
    {
        var folder = Directory.CreateTempSubdirectory("lf-coco-").FullName;
        try
        {
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 100) };
            foreach (var shape in shapes) document.Annotations.Add(new Annotation { Label = "person", Shape = shape });
            var path = await new CocoAnnotationExporter().ExportAsync(document, folder, ["person"]);
            return System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path)).RootElement.Clone();
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Coco_Keypoints_CategoryAndAnnotation()
    {
        var root = await ExportCoco(YoloPoseAnnotationExporterTests.Keypoints("a,b", "1-2", new Keypoint(new(10, 20), KeypointVisibility.Visible)));
        var category = root.GetProperty("categories")[0];
        Assert.Equal(["a", "b"], category.GetProperty("keypoints").EnumerateArray().Select(v => v.GetString()));
        Assert.Equal([1, 2], category.GetProperty("skeleton")[0].EnumerateArray().Select(v => v.GetInt32()));
        var annotation = root.GetProperty("annotations")[0];
        Assert.Equal(1, annotation.GetProperty("num_keypoints").GetInt32());
        Assert.Equal([10d, 20d, 2d, 0d, 0d, 0d], annotation.GetProperty("keypoints").EnumerateArray().Select(v => v.GetDouble()));
    }

    [Fact]
    public async Task Coco_UsesShapeOwnNames_NotLaterSchema()
    {
        var first = YoloPoseAnnotationExporterTests.Keypoints("a,b", "", new Keypoint(new(1, 1), KeypointVisibility.Visible));
        var second = YoloPoseAnnotationExporterTests.Keypoints("x,y,z", "", new Keypoint(new(2, 2), KeypointVisibility.Visible));
        var root = await ExportCoco(first, second);
        Assert.Equal(["a", "b"], root.GetProperty("categories")[0].GetProperty("keypoints").EnumerateArray().Select(v => v.GetString()));
        Assert.Equal(9, root.GetProperty("annotations")[1].GetProperty("keypoints").GetArrayLength());
    }

    [Fact]
    public async Task Coco_NoKeypoints_NoCategoryFields() =>
        Assert.False((await ExportCoco(new RectangleShape { X = 1, Y = 1, Width = 2, Height = 2 })).GetProperty("categories")[0].TryGetProperty("keypoints", out _));

    [Fact]
    public async Task YoloDetect_SkipsKeypoints()
    {
        var folder = Directory.CreateTempSubdirectory("lf-yolo-").FullName;
        try
        {
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 100) };
            document.Annotations.Add(new Annotation { Label = "person", Shape = YoloPoseAnnotationExporterTests.Keypoints("a", "", new Keypoint(new(5, 5), KeypointVisibility.Visible)) });
            Assert.Empty(await File.ReadAllLinesAsync(await new YoloAnnotationExporter().ExportAsync(document, folder, ["person"])));
        }
        finally { Directory.Delete(folder, true); }
    }
}
