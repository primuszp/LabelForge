using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class YoloPoseAnnotationExporterTests
{
    internal static KeypointsShape Keypoints(string names, string edges, params Keypoint[] points)
    {
        var shape = KeypointsShape.Create(KeypointSchema.Parse(names, edges)!);
        for (var i = 0; i < points.Length; i++) shape.Keypoints[i] = points[i];
        return shape;
    }

    private static async Task<string[]> Export(params AnnotationShape[] shapes)
    {
        var folder = Directory.CreateTempSubdirectory("lf-pose-").FullName;
        try
        {
            var document = new ImageDocument { Image = new ImageInfo(Path.Combine(folder, "img.jpg"), 100, 50) };
            foreach (var shape in shapes) document.Annotations.Add(new Annotation { Label = "person", Shape = shape });
            return await File.ReadAllLinesAsync(await new YoloPoseAnnotationExporter().ExportAsync(document, folder, ["person"]));
        }
        finally { Directory.Delete(folder, true); }
    }

    private static KeypointsShape Sample() => Keypoints("a,b,c", "1-2",
        new(new(10, 10), KeypointVisibility.Visible), new(new(30, 20), KeypointVisibility.Occluded));

    [Fact]
    public async Task Export_WritesBoxAndTriplets() =>
        Assert.Equal("0 0.200000 0.300000 0.200000 0.200000 0.100000 0.200000 2 0.300000 0.400000 1 0 0 0", Assert.Single(await Export(Sample())));

    [Fact]
    public async Task Export_SkipsOtherShapes() =>
        Assert.Single(await Export(Sample(), new RectangleShape { X = 1, Y = 1, Width = 5, Height = 5 }));
}
