using System.IO;
using LabelForge.App.Services;

namespace LabelForge.App.Tests;

public class EditorPreferencesTests
{
    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        new EditorPreferences { ResetToolAfterDraw = true, AskClassAfterDraw = true }.Save(path);
        var loaded = EditorPreferences.Load(path);
        Assert.True(loaded.ResetToolAfterDraw);
        Assert.True(loaded.AskClassAfterDraw);
    }

    [Fact]
    public void Load_MissingOrCorrupt_ReturnsDefaults()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "{nope");
        Assert.False(EditorPreferences.Load(path).ResetToolAfterDraw);
        Assert.False(EditorPreferences.Load(path + ".missing").AskClassAfterDraw);
    }
    [Fact]
    public void Panels_RoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        new EditorPreferences { ShowDatasetPanel = false, ShowInspector = false }.Save(path);
        var loaded = EditorPreferences.Load(path);
        Assert.False(loaded.ShowDatasetPanel);
        Assert.False(loaded.ShowInspector);
    }

    [Fact]
    public void Panels_OldFileWithoutFields_DefaultVisible()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        File.WriteAllText(path, "{\"ResetToolAfterDraw\":true}");
        var loaded = EditorPreferences.Load(path);
        Assert.True(loaded.ShowDatasetPanel);
        Assert.True(loaded.ShowInspector);
    }
}
