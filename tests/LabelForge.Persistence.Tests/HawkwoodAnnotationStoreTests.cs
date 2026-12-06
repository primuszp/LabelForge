using LabelForge.Core;
using LabelForge.Persistence;
using StbImageSharp;
using StbImageWriteSharp;

namespace LabelForge.Persistence.Tests;

public sealed class HawkwoodAnnotationStoreTests : IDisposable
{
    private readonly string tempDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public HawkwoodAnnotationStoreTests()
    {
        Directory.CreateDirectory(tempDirectory);
    }

    [Fact]
    public async Task LoadAsync_ReadsWoodlogAndAntiWoodlogSidecars()
    {
        var imagePath = Path.Combine(tempDirectory, "Polter001.png");
        File.WriteAllText(imagePath, string.Empty);
        await File.WriteAllLinesAsync(Path.Combine(tempDirectory, "woodlogs_Polter001.png.txt"),
        [
            "504;128;66;66",
            "440;130;63;63"
        ]);
        await File.WriteAllLinesAsync(Path.Combine(tempDirectory, "antiwoodlogs_Polter001.png.txt"),
        [
            "749;74;52;52"
        ]);

        var store = new HawkwoodAnnotationStore();
        var document = await store.LoadAsync(imagePath);

        Assert.NotNull(document);
        Assert.Equal(3, document.Annotations.Count);
        Assert.Equal("HAWKwood", document.Attributes["source_format"]);
        Assert.Equal(["woodlog", "woodlog", "antiwoodlog"], document.Annotations.Select(a => a.Label));
        var first = Assert.IsType<RectangleShape>(document.Annotations[0].Shape);
        Assert.Equal(504, first.X);
        Assert.Equal(128, first.Y);
        Assert.Equal(66, first.Width);
        Assert.Equal(66, first.Height);
    }

    [Fact]
    public async Task SaveAsync_WritesOriginalSidecarFormat()
    {
        var imagePath = Path.Combine(tempDirectory, "Polter001.png");
        File.WriteAllText(imagePath, string.Empty);
        var document = new ImageDocument
        {
            Image = new LabelForge.Core.ImageInfo(imagePath, 800, 600)
        };
        document.Annotations.Add(new Annotation
        {
            Label = "woodlog",
            Shape = new RectangleShape { X = 10, Y = 20, Width = 30, Height = 40 }
        });
        document.Annotations.Add(new Annotation
        {
            Label = "antiwoodlog",
            Shape = new RectangleShape { X = 50, Y = 60, Width = 70, Height = 80 }
        });

        var store = new HawkwoodAnnotationStore();
        await store.SaveAsync(document);

        Assert.Equal(["10;20;30;40"], await File.ReadAllLinesAsync(Path.Combine(tempDirectory, "woodlogs_Polter001.png.txt")));
        Assert.Equal(["50;60;70;80"], await File.ReadAllLinesAsync(Path.Combine(tempDirectory, "antiwoodlogs_Polter001.png.txt")));
        Assert.False(document.IsDirty);
        Assert.Equal(imagePath, document.AnnotationFilePath);
    }

    [Fact]
    public async Task Mask_RoundTripKeepsSeparateComponents()
    {
        var imagePath = Path.Combine(tempDirectory, "sample.JPG");
        File.WriteAllText(imagePath, string.Empty);
        var maskPath = Path.Combine(tempDirectory, "sample_mask2.png");
        WriteMask(maskPath, 32, 24, (x, y) => (x is >= 2 and < 9 && y is >= 3 and < 10) || (x is >= 19 and < 29 && y is >= 12 and < 21));

        var store = new HawkwoodAnnotationStore();
        var document = await store.LoadAsync(imagePath);

        Assert.NotNull(document);
        Assert.Equal(2, document.Annotations.Count(a => a.Label == "woodlog-mask"));
        Assert.All(document.Annotations, annotation => Assert.IsType<PolygonShape>(annotation.Shape));

        await store.SaveAsync(document);
        var saved = ImageResult.FromMemory(await File.ReadAllBytesAsync(maskPath), StbImageSharp.ColorComponents.Grey);
        Assert.Equal(255, saved.Data[5 * 32 + 4]);
        Assert.Equal(255, saved.Data[16 * 32 + 24]);
        Assert.Equal(0, saved.Data[11 * 32 + 14]);

        // An edited mask is re-rasterized from the polygons.
        document.Annotations.Remove(document.Annotations.First(a => a.Label == "woodlog-mask"));
        await store.SaveAsync(document);
        saved = ImageResult.FromMemory(await File.ReadAllBytesAsync(maskPath), StbImageSharp.ColorComponents.Grey);
        Assert.Equal(1, new[] { saved.Data[5 * 32 + 4], saved.Data[16 * 32 + 24] }.Count(v => v == 255));
    }

    [Fact]
    public async Task Save_KeepsUnchangedMaskAndExtraLabels()
    {
        var imagePath = Path.Combine(tempDirectory, "ring.JPG");
        File.WriteAllText(imagePath, string.Empty);
        var maskPath = Path.Combine(tempDirectory, "ring_mask2.png");
        WriteMask(maskPath, 20, 20, (x, y) => x is >= 2 and < 18 && y is >= 2 and < 18 && !(x is >= 8 and < 12 && y is >= 8 and < 12)); // with hole
        var original = await File.ReadAllBytesAsync(maskPath);

        var store = new HawkwoodAnnotationStore();
        var document = await store.LoadAsync(imagePath);
        document!.Annotations.Add(new Annotation { Label = "bark", Shape = new RectangleShape { X = 1, Y = 2, Width = 3, Height = 4 } });
        await store.SaveAsync(document);

        Assert.Equal(original, await File.ReadAllBytesAsync(maskPath));
        var reloaded = await new HawkwoodAnnotationStore().LoadAsync(imagePath);
        Assert.Contains(reloaded!.Annotations, a => a.Label == "bark");
    }

    [Fact]
    public void DatasetGroups_FollowHawkwoodBenchmarkTasks()
    {
        var s2Directory = Path.Combine(tempDirectory, "Single Image Benchmark", "S.1 and S.2 real");
        Directory.CreateDirectory(s2Directory);
        var s2Image = Path.Combine(s2Directory, "sample.JPG");
        File.WriteAllText(s2Image, string.Empty);
        WriteMask(Path.Combine(s2Directory, "sample_mask2.png"), 4, 4, (_, _) => false);

        var multiDirectory = Path.Combine(tempDirectory, "Multi Image Benchmark", "real", "pile", "small_overlap", "Test 1");
        Directory.CreateDirectory(multiDirectory);
        File.WriteAllText(Path.Combine(tempDirectory, "Multi Image Benchmark", "real", "pile", "Info.txt"),
            "Number of logs:\t12\nContour volume:\t8.5m^3");
        var multiImage = Path.Combine(multiDirectory, "IMG_0001.JPG");
        File.WriteAllText(multiImage, string.Empty);

        var store = new HawkwoodAnnotationStore();
        var s2 = store.GetDatasetGroup(tempDirectory, s2Image);
        var multi = store.GetDatasetGroup(tempDirectory, multiImage);

        Assert.Contains("S.1 detektálás", s2!.Task);
        Assert.Contains("S.2 rönkvég-szegmentálás", s2.Task);
        Assert.Equal("M.1 + M.3 - Többképes felmérés", multi!.Task);
        Assert.Contains("kis átfedés - panoráma", multi.Scene);
    }

    private static void WriteMask(string path, int width, int height, Func<int, int, bool> foreground)
    {
        var data = new byte[width * height];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) data[y * width + x] = foreground(x, y) ? (byte)255 : (byte)0;
        using var stream = File.Create(path);
        new ImageWriter().WritePng(data, width, height, StbImageWriteSharp.ColorComponents.Grey, stream);
    }

    public void Dispose()
    {
        if (Directory.Exists(tempDirectory))
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task Save_SidecarDocumentOfUnchangedMask_KeepsOriginalPng()
    {
        var imagePath = Path.Combine(tempDirectory, "ring.JPG");
        File.WriteAllText(imagePath, string.Empty);
        var maskPath = Path.Combine(tempDirectory, "ring_mask2.png");
        WriteMask(maskPath, 20, 20, (x, y) => x is >= 2 and < 18 && y is >= 2 and < 18 && !(x is >= 8 and < 12 && y is >= 8 and < 12));
        var original = await File.ReadAllBytesAsync(maskPath);

        var store = new HawkwoodAnnotationStore();
        var document = (await store.LoadAsync(imagePath))!;
        document.Tags.Add("night");
        await store.SaveAsync(document);
        await FallbackSidecar.SyncAsync(document, store);

        var format = (await store.LoadAsync(imagePath))!;
        var fromSidecar = await FallbackSidecar.LoadOverAsync(imagePath, format, store);
        fromSidecar.Tags.Clear();
        await store.SaveAsync(fromSidecar);

        Assert.Equal(original, await File.ReadAllBytesAsync(maskPath));
    }

    [Fact]
    public void CanStore_RotatedWoodlog_IsFalse()
    {
        var document = new ImageDocument();
        document.Annotations.Add(new Annotation { Label = "woodlog", Shape = new RotatedRectangleShape { Width = 4, Height = 2 } });
        Assert.False(new HawkwoodAnnotationStore().CanStore(document));
        document.Annotations[0].Label = "bark";
        Assert.True(new HawkwoodAnnotationStore().CanStore(document));
    }

    [Fact]
    public void CanStore_KeypointsWithHawkwoodLabel_IsFalse()
    {
        var document = new ImageDocument();
        document.Annotations.Add(new Annotation { Label = "woodlog", Shape = KeypointsShape.Create(KeypointSchema.Parse("a,b", null)!) });
        Assert.False(new HawkwoodAnnotationStore().CanStore(document));
    }

    [Fact]
    public void CanStore_KeypointsWithMaskLabel_IsFalse()
    {
        var shape = KeypointsShape.Create(KeypointSchema.Parse("a,b,c", null)!);
        for (var i = 0; i < 3; i++) shape.Keypoints[i] = new(new(i * 10, i), KeypointVisibility.Visible);
        var document = new ImageDocument();
        document.Annotations.Add(new Annotation { Label = "woodlog-mask", Shape = shape });
        Assert.False(new HawkwoodAnnotationStore().CanStore(document));
    }
}
