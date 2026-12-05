using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LabelForge.App.Services;

/// <summary>A folder the user worked in: its annotation format and labelling progress.</summary>
public sealed record WorkspaceEntry(string Folder, string FormatId, string? DatasetFile, DateTime LastOpened, int Total, int Labeled)
{
    [JsonIgnore] public string Name => Path.GetFileName(Folder.TrimEnd('\\', '/'));
    [JsonIgnore] public bool Exists => Directory.Exists(Folder);
    [JsonIgnore] public DateTime LastOpenedLocal => LastOpened.ToLocalTime();
    [JsonIgnore] public double Progress => Total == 0 ? 0 : (double)Labeled / Total;
}

/// <summary>Recent workspaces, kept in %APPDATA% so nothing is written into the user's dataset.</summary>
public sealed class WorkspaceStore
{
    private const int MaxRecent = 10;
    private readonly string path;
    private List<WorkspaceEntry> entries;

    public WorkspaceStore(string path)
    {
        this.path = path;
        entries = Load(path);
    }

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LabelForge", "workspaces.json");

    public IReadOnlyList<WorkspaceEntry> Recent => entries.OrderByDescending(e => e.LastOpened).Take(MaxRecent).ToList();

    public WorkspaceEntry? Find(string folder) => entries.FirstOrDefault(e => SameFolder(e.Folder, folder));

    public void Upsert(WorkspaceEntry entry)
    {
        entries.RemoveAll(e => SameFolder(e.Folder, entry.Folder));
        entries.Add(entry with { Folder = entry.Folder.TrimEnd('\\', '/') });
        entries = entries.OrderByDescending(e => e.LastOpened).Take(MaxRecent).ToList();
        Save();
    }

    public void Remove(string folder)
    {
        entries.RemoveAll(e => SameFolder(e.Folder, folder));
        Save();
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Best effort: the recent list is a convenience and must never block a switch or the close.</summary>
    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(entries));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static List<WorkspaceEntry> Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<WorkspaceEntry>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
