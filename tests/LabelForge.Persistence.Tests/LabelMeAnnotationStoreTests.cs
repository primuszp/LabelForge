using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class LabelMeAnnotationStoreTests
{
    [Fact]
    public async Task SaveAndLoadPreservesPolygonAnnotation()
    {
        var document = new ImageDocument
        {
            Image = new ImageInfo("sample.jpg", 640, 480)
        };
        var polygon = new PolygonShape();
        polygon.Vertices.Add(new Point2D(10, 20));
        polygon.Vertices.Add(new Point2D(30, 40));
        polygon.Vertices.Add(new Point2D(50, 20));
        document.Annotations.Add(new Annotation
        {
            Label = "crack", Shape = polygon, IsSuggestion = true,
            WorkflowStatus = AnnotationWorkflowStatus.AiGenerated, Source = AnnotationSourceKind.Yolo, ModelName = "yolo11n"
        });
        document.Split = DatasetSplit.Validation;

        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        var store = new LabelMeAnnotationStore();

        try
        {
            await store.SaveAsync(document, path);
            var loaded = await store.LoadAsync(path);

            var annotation = Assert.Single(loaded.Annotations);
            Assert.Equal("crack", annotation.Label);
            var loadedPolygon = Assert.IsType<PolygonShape>(annotation.Shape);
            Assert.Equal(3, loadedPolygon.Vertices.Count);
            Assert.Equal(new Point2D(30, 40), loadedPolygon.Vertices[1]);
            Assert.True(annotation.IsSuggestion);
            Assert.Equal(AnnotationWorkflowStatus.AiGenerated, annotation.WorkflowStatus);
            Assert.Equal(AnnotationSourceKind.Yolo, annotation.Source);
            Assert.Equal("yolo11n", annotation.ModelName);
            Assert.Equal(document.Annotations[0].Id, annotation.Id);
            Assert.Equal(DatasetSplit.Validation, loaded.Split);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Tags_RoundTripAsTrueFlags()
    {
        var document = new ImageDocument { Image = new ImageInfo("sample.jpg", 10, 10) };
        document.Tags.Add("night");
        document.Tags.Add("rain");
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            await new LabelMeAnnotationStore().SaveAsync(document, path);
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var flags = json.RootElement.GetProperty("flags");
            Assert.True(flags.GetProperty("night").GetBoolean());
            Assert.True(flags.GetProperty("rain").GetBoolean());
            Assert.Equal(["night", "rain"], (await new LabelMeAnnotationStore().LoadAsync(path)).Tags);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Flags_FalseOrNonBool_AreNotTags()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"version":"5.0","flags":{"a":true,"b":false,"c":"x"},"shapes":[],"imagePath":"s.jpg","imageWidth":1,"imageHeight":1}""");
        try
        {
            Assert.Equal(["a"], (await new LabelMeAnnotationStore().LoadAsync(path)).Tags);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Rotation_RoundTrips()
    {
        var document = new ImageDocument { Image = new ImageInfo("sample.jpg", 100, 50) };
        var box = new RotatedRectangleShape { CenterX = 40, CenterY = 25, Width = 20, Height = 10, Angle = 30 };
        document.Annotations.Add(new Annotation { Label = "ship", Shape = box });
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            await new LabelMeAnnotationStore().SaveAsync(document, path);
            Assert.Contains("\"rotation\"", await File.ReadAllTextAsync(path));
            var loaded = Assert.IsType<RotatedRectangleShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal((40d, 25d, 20d, 10d, 30d),
                (Math.Round(loaded.CenterX, 6), Math.Round(loaded.CenterY, 6), Math.Round(loaded.Width, 6), Math.Round(loaded.Height, 6), Math.Round(loaded.Angle, 6)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Rotation_WithoutDirection_UsesCorners()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"shapes":[{"label":"ship","shape_type":"rotation","points":[[0,0],[0,10],[-4,10],[-4,0]]}],"imagePath":"s.jpg","imageWidth":1,"imageHeight":1}""");
        try
        {
            var box = Assert.IsType<RotatedRectangleShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal((90d, 10d, 4d), (Math.Round(box.Angle, 6), Math.Round(box.Width, 6), Math.Round(box.Height, 6)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Load_SnakeCaseShapeType_RealLabelMeRectangle()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"shapes":[{"label":"car","shape_type":"rectangle","points":[[1,2],[11,22]]}],"imagePath":"s.jpg","imageWidth":1,"imageHeight":1}""");
        try
        {
            var rect = Assert.IsType<RectangleShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal((1d, 2d, 10d, 20d), (rect.X, rect.Y, rect.Width, rect.Height));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Load_FourPointRectangle_UsesAllCorners()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"shapes":[{"label":"car","shape_type":"rectangle","points":[[1,2],[11,2],[11,22],[1,22]]}],"imagePath":"s.jpg","imageWidth":1,"imageHeight":1}""");
        try
        {
            var rect = Assert.IsType<RectangleShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal((1d, 2d, 10d, 20d), (rect.X, rect.Y, rect.Width, rect.Height));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Keypoints_RoundTrip()
    {
        var shape = KeypointsShape.Create(KeypointSchema.Parse("a,b,c", "1-2")!);
        shape.Keypoints[0] = new(new(1, 2), KeypointVisibility.Visible);
        shape.Keypoints[1] = new(new(3, 4), KeypointVisibility.Occluded);
        var document = new ImageDocument { Image = new ImageInfo("sample.jpg", 10, 10) };
        document.Annotations.Add(new Annotation { Label = "person", Shape = shape });
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            await new LabelMeAnnotationStore().SaveAsync(document, path);
            var loaded = Assert.IsType<KeypointsShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal(["a", "b", "c"], loaded.Names);
            Assert.Equal([(0, 1)], loaded.Edges);
            Assert.Equal([KeypointVisibility.Visible, KeypointVisibility.Occluded, KeypointVisibility.Unlabeled], loaded.Keypoints.Select(k => k.Visibility));
            Assert.Equal([new Point2D(1, 2), new Point2D(3, 4)], loaded.Points);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Keypoints_MissingOptionalFields_Defaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"shapes":[{"label":"p","shape_type":"keypoints","points":[[1,1],[2,2]]}],"imagePath":"s.jpg","imageWidth":1,"imageHeight":1}""");
        try
        {
            var shape = Assert.IsType<KeypointsShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal(["1", "2"], shape.Names);
            Assert.All(shape.Keypoints, k => Assert.Equal(KeypointVisibility.Visible, k.Visibility));
            Assert.Empty(shape.Edges);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Keypoints_ShortVisibilityList_RestAreVisible()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, """{"shapes":[{"label":"p","shape_type":"keypoints","points":[[1,1],[2,2]],"visibility":[1]}],"imagePath":"s.jpg","imageWidth":1,"imageHeight":1}""");
        try
        {
            var shape = Assert.IsType<KeypointsShape>(Assert.Single((await new LabelMeAnnotationStore().LoadAsync(path)).Annotations).Shape);
            Assert.Equal([KeypointVisibility.Occluded, KeypointVisibility.Visible], shape.Keypoints.Select(k => k.Visibility));
        }
        finally { File.Delete(path); }
    }
}
