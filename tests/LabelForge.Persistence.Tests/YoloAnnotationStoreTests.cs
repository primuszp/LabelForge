using LabelForge.Core;
using LabelForge.Persistence;
using StbImageWriteSharp;

namespace LabelForge.Persistence.Tests;

public sealed class YoloAnnotationStoreTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-yolo-{Guid.NewGuid():N}")).FullName;
    private readonly YoloAnnotationStore store = new();

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
    }

    private static void WritePng(string path, int width, int height)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        new ImageWriter().WritePng(new byte[width * height], width, height, StbImageWriteSharp.ColorComponents.Grey, stream);
    }

    /// <summary>images/train/a.png (100×50) + labels/train/a.txt + classes.txt (car, person).</summary>
    private (string Image, string Label) StandardLayout(params string[] labelLines)
    {
        var image = Path.Combine(root, "images", "train", "a.png");
        WritePng(image, 100, 50);
        var label = Path.Combine(root, "labels", "train", "a.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(label)!);
        File.WriteAllLines(label, labelLines);
        File.WriteAllLines(Path.Combine(root, "classes.txt"), ["car", "person"]);
        return (image, label);
    }

    [Fact]
    public async Task Load_BoxLine_BecomesPixelRectangle()
    {
        var (image, _) = StandardLayout("0 0.5 0.5 0.2 0.4");
        var doc = await store.LoadAsync(image);
        var annotation = Assert.Single(doc!.Annotations);
        var rect = Assert.IsType<RectangleShape>(annotation.Shape);
        Assert.Equal("car", annotation.Label);
        Assert.Equal((40d, 15d, 20d, 20d), (rect.X, rect.Y, rect.Width, rect.Height));
    }

    [Fact]
    public async Task Load_SegLine_BecomesPolygon()
    {
        var (image, _) = StandardLayout("1 0.1 0.1 0.5 0.1 0.5 0.5");
        var annotation = Assert.Single((await store.LoadAsync(image))!.Annotations);
        var polygon = Assert.IsType<PolygonShape>(annotation.Shape);
        Assert.Equal("person", annotation.Label);
        Assert.Equal(new[] { (10d, 5d), (50d, 5d), (50d, 25d) }, polygon.Vertices.Select(v => (v.X, v.Y)));
    }

    [Fact]
    public async Task Load_SkipsMalformedLines()
    {
        var (image, _) = StandardLayout("", "0 0.5", "x 0.1 0.1 0.1 0.1", "0 0.5 0.5 0.2 0.4");
        Assert.Single((await store.LoadAsync(image))!.Annotations);
    }

    [Fact]
    public async Task Load_NoLabelFile_ReturnsNull()
    {
        var image = Path.Combine(root, "images", "train", "b.png");
        WritePng(image, 10, 10);
        Assert.False(store.HasAnnotations(image));
        Assert.Null(await store.LoadAsync(image));
    }

    [Fact]
    public async Task Save_UnknownLabel_AppendsClass_KeepsExistingIndices()
    {
        var (image, label) = StandardLayout();
        var doc = new ImageDocument { Image = new ImageInfo(image, 100, 50) };
        doc.Annotations.Add(new Annotation { Label = "person", Shape = new RectangleShape { X = 10, Y = 10, Width = 20, Height = 10 } });
        doc.Annotations.Add(new Annotation { Label = "bike", Shape = new RectangleShape { X = 50, Y = 20, Width = 10, Height = 10 } });

        await store.SaveAsync(doc);

        Assert.Equal(["car", "person", "bike"], File.ReadAllLines(Path.Combine(root, "classes.txt")));
        var lines = File.ReadAllLines(label);
        Assert.StartsWith("1 ", lines[0]);
        Assert.StartsWith("2 ", lines[1]);
    }

    [Fact]
    public async Task Save_ThenLoad_RoundTripsBoxAndPolygon()
    {
        var (image, _) = StandardLayout();
        var doc = new ImageDocument { Image = new ImageInfo(image, 100, 50) };
        doc.Annotations.Add(new Annotation { Label = "car", Shape = new RectangleShape { X = 12.5, Y = 7, Width = 30, Height = 20 } });
        var polygon = new PolygonShape();
        foreach (var p in new[] { new Point2D(1, 2), new Point2D(60, 2), new Point2D(60, 40) }) polygon.Vertices.Add(p);
        doc.Annotations.Add(new Annotation { Label = "person", Shape = polygon });

        await store.SaveAsync(doc);
        var loaded = (await store.LoadAsync(image))!;

        var rect = Assert.IsType<RectangleShape>(loaded.Annotations[0].Shape);
        Assert.Equal(12.5, rect.X, 2);
        Assert.Equal(20, rect.Height, 2);
        var loadedPolygon = Assert.IsType<PolygonShape>(loaded.Annotations[1].Shape);
        Assert.Equal(60, loadedPolygon.Vertices[2].X, 2);
        Assert.Equal(40, loadedPolygon.Vertices[2].Y, 2);
    }

    [Theory]
    [InlineData("names:\n  0: a\n  1: b\n")]
    [InlineData("names:\n  - a\n  - b\n")]
    [InlineData("names: [a, 'b']\n")]
    public void GetClassNames_ReadsDataYamlForms(string yaml)
    {
        var image = Path.Combine(root, "images", "x.png");
        WritePng(image, 4, 4);
        File.WriteAllText(Path.Combine(root, "data.yaml"), "path: .\n" + yaml);
        Assert.Equal(["a", "b"], store.GetClassNames(image));
    }

    [Fact]
    public async Task Save_DataYamlSource_NewClassRewritesNamesBlockOnly()
    {
        var image = Path.Combine(root, "images", "train", "a.png");
        WritePng(image, 100, 50);
        var yamlPath = Path.Combine(root, "data.yaml");
        File.WriteAllText(yamlPath, "path: .\nnames:\n  - a\ntrain: images/train\n");
        var doc = new ImageDocument { Image = new ImageInfo(image, 100, 50) };
        doc.Annotations.Add(new Annotation { Label = "b", Shape = new RectangleShape { X = 1, Y = 1, Width = 5, Height = 5 } });

        await store.SaveAsync(doc);

        var yaml = File.ReadAllText(yamlPath);
        Assert.Contains("path: .", yaml);
        Assert.Contains("train: images/train", yaml);
        Assert.Equal(["a", "b"], new YoloAnnotationStore().GetClassNames(image));
    }

    [Fact]
    public void FindLabelPath_FlatLayout_UsesSiblingTxt()
    {
        var image = Path.Combine(root, "x.png");
        WritePng(image, 4, 4);
        File.WriteAllText(Path.Combine(root, "x.txt"), "");
        Assert.Equal(Path.Combine(root, "x.txt"), store.FindLabelPath(image));
    }

    [Fact]
    public async Task Load_UnknownClassId_KeepsLineUnderPlaceholder_AndSaveKeepsIndex()
    {
        var (image, label) = StandardLayout("3 0.5 0.5 0.2 0.4");
        var doc = (await store.LoadAsync(image))!;
        Assert.Equal("class_3", Assert.Single(doc.Annotations).Label);
        await store.SaveAsync(doc);
        Assert.StartsWith("3 ", Assert.Single(File.ReadAllLines(label)));
    }

    [Fact]
    public async Task Save_NoClassFile_SplitsShareOneClassList()
    {
        var train = Path.Combine(root, "images", "train", "a.png");
        var val = Path.Combine(root, "images", "val", "b.png");
        WritePng(train, 10, 10);
        WritePng(val, 10, 10);
        _ = store.GetClassNames(val); // val's source is cached before any class file exists

        foreach (var (image, name) in new[] { (train, "car"), (val, "person") })
        {
            var doc = new ImageDocument { Image = new ImageInfo(image, 10, 10) };
            doc.Annotations.Add(new Annotation { Label = name, Shape = new RectangleShape { X = 1, Y = 1, Width = 2, Height = 2 } });
            await store.SaveAsync(doc);
        }

        Assert.Equal(["car", "person"], File.ReadAllLines(Path.Combine(root, "classes.txt")));
    }

    [Fact]
    public async Task Save_LabelDiffersOnlyInCase_UsesExistingIndex()
    {
        var (image, label) = StandardLayout();
        File.WriteAllLines(Path.Combine(root, "classes.txt"), ["Car", "person"]);
        var doc = new ImageDocument { Image = new ImageInfo(image, 100, 50) };
        doc.Annotations.Add(new Annotation { Label = "car ", Shape = new RectangleShape { X = 1, Y = 1, Width = 5, Height = 5 } });
        await store.SaveAsync(doc);
        Assert.StartsWith("0 ", Assert.Single(File.ReadAllLines(label)));
        Assert.Equal(["Car", "person"], File.ReadAllLines(Path.Combine(root, "classes.txt")));
    }

    [Fact]
    public void ClearCache_RereadsEditedClassFile()
    {
        var (image, _) = StandardLayout();
        Assert.Equal(["car", "person"], store.GetClassNames(image));
        File.WriteAllLines(Path.Combine(root, "classes.txt"), ["truck"]);
        store.ClearCache();
        Assert.Equal(["truck"], store.GetClassNames(image));
    }

    [Fact]
    public void FindLabelPath_LabelsFolderNextToImages()
    {
        var image = Path.Combine(root, "a.png");
        WritePng(image, 4, 4);
        var label = Path.Combine(root, "labels", "a.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(label)!);
        File.WriteAllText(label, "");
        Assert.Equal(label, store.FindLabelPath(image));
    }

    [Fact]
    public void CanStore_DocumentWithTags_IsFalse()
    {
        var document = new ImageDocument();
        Assert.True(store.CanStore(document));
        document.Tags.Add("night");
        Assert.False(store.CanStore(document));
    }

    [Fact]
    public async Task Save_Obb_WritesCornersAsPolygonLine()
    {
        var (image, label) = StandardLayout();
        var doc = new ImageDocument { Image = new ImageInfo(image, 100, 50) };
        doc.Annotations.Add(new Annotation { Label = "car", Shape = new RotatedRectangleShape { CenterX = 40, CenterY = 25, Width = 20, Height = 10, Angle = 30 } });
        Assert.False(store.CanStore(doc));
        await store.SaveAsync(doc);
        var parts = Assert.Single(File.ReadAllLines(label)).Split(' ');
        Assert.Equal(9, parts.Length);
        Assert.Equal("0", parts[0]);
    }

    [Fact]
    public void CanStore_Keypoints_IsFalse()
    {
        var document = new ImageDocument();
        document.Annotations.Add(new Annotation { Label = "car", Shape = KeypointsShape.Create(KeypointSchema.Parse("a,b", null)!) });
        Assert.False(store.CanStore(document));
    }
}
