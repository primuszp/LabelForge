using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class YoloClassificationExporterTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-cls-{Guid.NewGuid():N}")).FullName;

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
    }

    private ImageDocument Doc(params string[] tags)
    {
        var image = Path.Combine(root, "src", "a.png");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        File.WriteAllText(image, "png");
        var document = new ImageDocument { Image = new ImageInfo(image, 4, 4) };
        foreach (var tag in tags) document.Tags.Add(tag);
        return document;
    }

    private string Out => Path.Combine(root, "out");

    [Fact]
    public async Task Export_CopiesImageIntoEachTagFolder()
    {
        Assert.Equal(2, await new YoloClassificationExporter().ExportAsync([Doc("cat", "indoor")], Out));
        Assert.True(File.Exists(Path.Combine(Out, "cat", "a.png")));
        Assert.True(File.Exists(Path.Combine(Out, "indoor", "a.png")));
    }

    [Fact]
    public async Task Export_UntaggedImage_IsSkipped()
    {
        Assert.Equal(0, await new YoloClassificationExporter().ExportAsync([Doc()], Out));
        Assert.False(Directory.Exists(Out) && Directory.EnumerateDirectories(Out).Any());
    }

    [Fact]
    public async Task Export_InvalidCharsInTag_AreReplaced()
    {
        await new YoloClassificationExporter().ExportAsync([Doc("a/b")], Out);
        Assert.True(File.Exists(Path.Combine(Out, "a_b", "a.png")));
    }
}
