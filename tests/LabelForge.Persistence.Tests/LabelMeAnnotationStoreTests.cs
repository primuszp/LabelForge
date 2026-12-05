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
}
