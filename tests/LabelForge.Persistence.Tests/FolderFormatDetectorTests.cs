using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class FolderFormatDetectorTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-det-{Guid.NewGuid():N}")).FullName;
    private readonly AnnotationStorePluginRegistry registry = AnnotationStorePluginRegistry.CreateDefault();

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
    }

    private string Write(string relative, string content = "")
    {
        var path = Path.GetFullPath(Path.Combine(root, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private IEnumerable<string> Ids() => FolderFormatDetector.Detect(root, registry).Select(f => f.Id);

    [Fact]
    public void Detect_EmptyFolder_ReturnsEmpty()
    {
        Write("a.jpg");
        Assert.Empty(Ids());
    }

    [Fact]
    public void Detect_LabelMe()
    {
        Write("a.jpg");
        Write("a.json", """{"version":"5","shapes":[]}""");
        Assert.Equal(["labelme"], Ids());
    }

    [Fact]
    public void Detect_JsonWithoutShapes_IsNotLabelMe()
    {
        Write("a.jpg");
        Write("a.json", """{"something":1}""");
        Assert.Empty(Ids());
    }

    [Fact]
    public void Detect_Yolo_LabelsDir()
    {
        Write("images/a.jpg");
        Write("labels/a.txt", "0 0.5 0.5 0.1 0.1");
        Assert.Equal(["yolo"], Ids());
    }

    [Fact]
    public void Detect_Coco_InAnnotationsDir()
    {
        Write("images/a.jpg");
        var json = Write("annotations/instances_train.json", """{"images":[],"annotations":[],"categories":[]}""");
        var format = Assert.Single(FolderFormatDetector.Detect(root, registry));
        Assert.Equal("coco", format.Id);
        Assert.Equal(json, format.DatasetFile);
    }

    [Fact]
    public void Detect_Mixed_LabelMeAndYolo_ReturnsBoth_YoloFirst()
    {
        Write("a.jpg");
        Write("a.json", """{"shapes":[]}""");
        Write("classes.txt", "car");
        Assert.Equal(["yolo", "labelme"], Ids());
    }

    [Fact]
    public void Detect_YoloWithFallbackFiles_IsOnlyYolo()
    {
        Write("images/a.jpg");
        Write("labels/a.txt", "0 0.5 0.5 0.1 0.1");
        Write("images/a.labelforge.json", """{"shapes":[]}""");
        Assert.Equal(["yolo"], Ids());
    }
}
