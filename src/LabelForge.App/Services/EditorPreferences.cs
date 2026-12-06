using System.IO;
using System.Text.Json;

namespace LabelForge.App.Services;

/// <summary>Per-user editor behaviour, stored next to language.json.</summary>
public sealed class EditorPreferences
{
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LabelForge", "editor.json");

    public bool ResetToolAfterDraw { get; set; }
    public bool AskClassAfterDraw { get; set; }
    public bool ShowDatasetPanel { get; set; } = true;
    public bool ShowInspector { get; set; } = true;

    /// <summary>Missing or unreadable file means defaults.</summary>
    public static EditorPreferences Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<EditorPreferences>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this));
    }
}
