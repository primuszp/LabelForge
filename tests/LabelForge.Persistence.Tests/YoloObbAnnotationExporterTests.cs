using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class YoloObbAnnotationExporterTests
{
    private static async Task<string[]> Export(params AnnotationShape[] shapes)
    {
        var folder = Directory.CreateTempSubdirectory("lf-obb-").FullName;
        try
        {
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 50) };
            foreach (var shape in shapes) document.Annotations.Add(new Annotation { Label = "box", Shape = shape });
            return await File.ReadAllLinesAsync(await new YoloObbAnnotationExporter().ExportAsync(document, folder, ["box"]));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Export_RectangleAndObb_WritesEightCoords()
    {
        var lines = await Export(new RectangleShape { X = 10, Y = 5, Width = 20, Height = 10 }, new RotatedRectangleShape { CenterX = 40, CenterY = 25, Width = 20, Height = 10, Angle = 30 });
        Assert.Equal("0 0.100000 0.100000 0.300000 0.100000 0.300000 0.300000 0.100000 0.300000", lines[0]);
        Assert.Equal(9, lines[1].Split(' ').Length);
    }

    [Fact]
    public async Task Export_Polygon_IsSkipped()
    {
        var polygon = new PolygonShape();
        foreach (var p in new[] { new Point2D(1, 1), new Point2D(5, 1), new Point2D(3, 4) }) polygon.Vertices.Add(p);
        Assert.Empty(await Export(polygon));
    }
}
