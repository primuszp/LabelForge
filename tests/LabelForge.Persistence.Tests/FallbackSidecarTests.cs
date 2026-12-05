using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class FallbackSidecarTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-fb-{Guid.NewGuid():N}")).FullName;
    private readonly YoloAnnotationStore yolo = new();

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
    }

    private ImageDocument Doc(AnnotationShape shape)
    {
        var doc = new ImageDocument { Image = new ImageInfo(Path.Combine(root, "a.png"), 100, 50) };
        doc.Annotations.Add(new Annotation { Label = "car", Shape = shape });
        return doc;
    }

    private static EllipseShape Ellipse() => new() { X = 10, Y = 10, Width = 20, Height = 10 };

    [Fact]
    public async Task Sync_StoreCannotHold_WritesFullDocument()
    {
        var doc = Doc(Ellipse());
        Assert.True(await FallbackSidecar.SyncAsync(doc, yolo));
        var loaded = await FallbackSidecar.TryLoadAsync(doc.Image!.FilePath);
        var annotation = Assert.Single(loaded!.Annotations);
        Assert.Equal("car", annotation.Label);
        Assert.IsType<PolygonShape>(annotation.Shape);
        Assert.Equal(doc.Image.FilePath, loaded.Image!.FilePath);
    }

    [Fact]
    public async Task Sync_StoreCanHoldAgain_DeletesStaleFile()
    {
        var doc = Doc(Ellipse());
        await FallbackSidecar.SyncAsync(doc, yolo);
        doc.Annotations[0].Shape = new RectangleShape { X = 1, Y = 1, Width = 5, Height = 5 };
        Assert.False(await FallbackSidecar.SyncAsync(doc, yolo));
        Assert.False(FallbackSidecar.Exists(doc.Image!.FilePath));
    }

    [Fact]
    public async Task Sync_KeepsAnnotationFilePathAndDirtyFlag()
    {
        var doc = Doc(Ellipse());
        doc.AnnotationFilePath = "x.txt";
        doc.IsDirty = true;
        await FallbackSidecar.SyncAsync(doc, yolo);
        Assert.Equal(("x.txt", true), (doc.AnnotationFilePath, doc.IsDirty));
    }

    [Fact]
    public async Task Sync_NullStore_NeverWrites()
    {
        var doc = Doc(Ellipse());
        Assert.False(await FallbackSidecar.SyncAsync(doc, null));
        Assert.False(FallbackSidecar.Exists(doc.Image!.FilePath));
    }

    private async Task<(ImageDocument Format, string LabelPath)> YoloImageWithSidecar()
    {
        var image = Path.Combine(root, "a.png");
        File.WriteAllText(image, "");
        var labelPath = Path.Combine(root, "a.txt");
        File.WriteAllText(labelPath, "");
        File.SetLastWriteTimeUtc(labelPath, DateTime.UtcNow.AddMinutes(-5));
        await FallbackSidecar.SyncAsync(Doc(Ellipse()), yolo);
        return (new ImageDocument { Image = new ImageInfo(image, 100, 50), AnnotationFilePath = labelPath }, labelPath);
    }

    [Fact]
    public async Task LoadOver_KeepsTheFormatFilePath()
    {
        var (format, labelPath) = await YoloImageWithSidecar();
        var loaded = await FallbackSidecar.LoadOverAsync(format.Image!.FilePath, format, yolo);
        Assert.NotSame(format, loaded);
        Assert.Equal(labelPath, loaded.AnnotationFilePath);
    }

    [Fact]
    public async Task LoadOver_FormatFileNewer_IgnoresSidecar()
    {
        var (format, labelPath) = await YoloImageWithSidecar();
        File.SetLastWriteTimeUtc(labelPath, DateTime.UtcNow.AddMinutes(5)); // edited by another tool after our save
        Assert.Same(format, await FallbackSidecar.LoadOverAsync(format.Image!.FilePath, format, yolo));
    }

    [Fact]
    public async Task LoadOver_LabelMeFormat_IgnoresSidecar()
    {
        var (format, _) = await YoloImageWithSidecar();
        Assert.Same(format, await FallbackSidecar.LoadOverAsync(format.Image!.FilePath, format, new LabelMeAnnotationStorePlugin()));
    }
}
