using LabelForge.Core;

namespace LabelForge.Core.Tests;

public class AnnotationTests
{
    [Fact]
    public void Label_RaisesPropertyChanged()
    {
        var annotation = new Annotation();
        string? changed = null;
        annotation.PropertyChanged += (_, e) => changed = e.PropertyName;
        annotation.Label = "car";
        Assert.Equal(nameof(Annotation.Label), changed);
    }

    [Fact]
    public void ToggleTag_AddsThenRemoves_CaseInsensitive()
    {
        var document = new ImageDocument();
        document.ToggleTag("Night");
        Assert.Equal(["Night"], document.Tags);
        document.ToggleTag("night");
        Assert.Empty(document.Tags);
    }
}
