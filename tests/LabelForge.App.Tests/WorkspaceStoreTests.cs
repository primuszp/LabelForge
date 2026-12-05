using System.IO;
using LabelForge.App.Services;

namespace LabelForge.App.Tests;

public class WorkspaceStoreTests
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"lf-ws-{Guid.NewGuid():N}.json");

    private static WorkspaceEntry Entry(string folder, int minutesAgo = 0) =>
        new(folder, "yolo", null, DateTime.UtcNow.AddMinutes(-minutesAgo), 40, 12);

    [Fact]
    public void Upsert_ThenReload_RoundTrips()
    {
        new WorkspaceStore(path).Upsert(Entry(@"C:\data\cars"));
        var entry = Assert.Single(new WorkspaceStore(path).Recent);
        Assert.Equal(@"C:\data\cars", entry.Folder);
        Assert.Equal("yolo", entry.FormatId);
        Assert.Equal((40, 12), (entry.Total, entry.Labeled));
        Assert.Equal("cars", entry.Name);
    }

    [Fact]
    public void Upsert_SameFolderDifferentCase_Replaces()
    {
        var store = new WorkspaceStore(path);
        store.Upsert(Entry(@"C:\data\cars"));
        store.Upsert(Entry(@"c:\DATA\cars\") with { Labeled = 30 });
        Assert.Equal(30, Assert.Single(store.Recent).Labeled);
        Assert.NotNull(store.Find(@"C:\Data\Cars"));
    }

    [Fact]
    public void Recent_NewestFirst_MaxTen()
    {
        var store = new WorkspaceStore(path);
        for (var i = 0; i < 12; i++) store.Upsert(Entry($@"C:\data\{i}", minutesAgo: i));
        Assert.Equal(10, store.Recent.Count);
        Assert.Equal(@"C:\data\0", store.Recent[0].Folder);
    }

    [Fact]
    public void Load_CorruptFile_Empty()
    {
        File.WriteAllText(path, "{nope");
        Assert.Empty(new WorkspaceStore(path).Recent);
    }

    [Fact]
    public void Remove_DropsEntry()
    {
        var store = new WorkspaceStore(path);
        store.Upsert(Entry(@"C:\data\cars"));
        store.Remove(@"C:\data\cars");
        Assert.Empty(new WorkspaceStore(path).Recent);
    }

    [Fact]
    public void Upsert_UnwritableLocation_DoesNotThrow()
    {
        var blocker = Path.GetTempFileName(); // a file where the directory should be
        var store = new WorkspaceStore(Path.Combine(blocker, "workspaces.json"));
        store.Upsert(Entry(@"C:\data\cars"));
        Assert.Single(store.Recent);
    }
}
