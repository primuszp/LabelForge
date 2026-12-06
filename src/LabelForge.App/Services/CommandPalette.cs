using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Controls;

namespace LabelForge.App.Services;

public sealed record PaletteEntry(string Title, string Group, string Gesture, Action Execute, Func<bool> CanExecute);

/// <summary>The command palette's data: entries read from the main menu, ranked by a forgiving search.</summary>
public static class CommandPalette
{
    /// <summary>Prefix matches first, then word starts, then substrings; ties keep menu order. Case and accents are ignored.</summary>
    public static IReadOnlyList<PaletteEntry> Filter(IReadOnlyList<PaletteEntry> entries, string query)
    {
        var q = Normalize(query);
        if (q.Length == 0) return entries;
        return entries
            .Select(e => (Entry: e, Rank: Rank(Normalize(e.Title), q)))
            .Where(r => r.Rank >= 0)
            .OrderBy(r => r.Rank) // stable: equal ranks keep menu order
            .Select(r => r.Entry)
            .ToList();
    }

    /// <summary>Every leaf item of the menu, grouped by its top-level menu, read fresh so titles follow the current language.</summary>
    public static IReadOnlyList<PaletteEntry> FromMenu(ItemsControl menu)
    {
        var entries = new List<PaletteEntry>();
        foreach (var top in menu.Items.OfType<MenuItem>()) Collect(top, HeaderText(top), entries);
        return entries;
    }

    private static void Collect(MenuItem parent, string group, List<PaletteEntry> entries)
    {
        foreach (var item in parent.Items.OfType<MenuItem>())
        {
            if (item.Items.Count > 0) { Collect(item, group, entries); continue; }
            entries.Add(new PaletteEntry(HeaderText(item), group, item.InputGestureText ?? string.Empty, Run(item), Can(item)));
        }
    }

    private static Action Run(MenuItem item) => () =>
    {
        if (item.Command is { } command)
        {
            if (command.CanExecute(item.CommandParameter)) command.Execute(item.CommandParameter);
        }
        else if (item.IsCheckable && item.IsEnabled) item.IsChecked = !item.IsChecked;
    };

    private static Func<bool> Can(MenuItem item) => () =>
        item.Command is { } command ? command.CanExecute(item.CommandParameter) : item.IsEnabled;

    private static string HeaderText(MenuItem item) => item.Header as string ?? item.Header?.ToString() ?? string.Empty;

    private static int Rank(string title, string q) =>
        title.StartsWith(q, StringComparison.Ordinal) ? 0
        : (" " + Regex.Replace(title, @"[^\p{L}\p{N}]+", " ")).Contains(" " + q, StringComparison.Ordinal) ? 1
        : title.Contains(q, StringComparison.Ordinal) ? 2
        : -1;

    private static string Normalize(string text)
    {
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString();
    }
}

public sealed record ShortcutGroup(string Title, IReadOnlyList<(string Gesture, string Text)> Items);

/// <summary>The F1 sheet: every menu entry that has a gesture, by menu, then the canvas gestures no menu item carries.</summary>
public static class ShortcutSheet
{
    // Gestures that contain words are keys too, so they follow the language.
    private static readonly (string Gesture, string Key)[] Canvas =
    [
        ("A / D", "Help.PrevNext"), ("← / →", "Help.PrevNext"), ("Shift+D", "Help.NextUnlabeled"),
        ("1–9", "Help.ClassHotKey"), ("Shift+1–9", "Help.ImageTag"), ("H", "Help.ToggleVisibility"),
        ("Esc", "Help.Escape"), ("Enter", "Help.Finish"), ("Backspace", "Help.RemoveVertex"),
        ("Del", "Help.Delete"), ("Ctrl+D", "Help.Duplicate"), ("↑ ↓ ← →", "Help.Nudge"), ("Shift+↑ ↓ ← →", "Help.NudgeFar"),
        ("N", "Help.KeypointSkip"), ("Help.CtrlClick", "Help.KeypointOccluded"),
        ("Help.ShiftWheel", "Help.BrushSize"), ("Help.SpaceDrag", "Help.Pan"),
    ];

    public static IReadOnlyList<ShortcutGroup> Build(IReadOnlyList<PaletteEntry> entries, Func<string, string> localize)
    {
        var groups = entries
            .Where(e => e.Gesture.Length > 0)
            .GroupBy(e => e.Group) // GroupBy keeps first-appearance order, which is menu order
            .Select(g => new ShortcutGroup(g.Key, g.Select(e => (e.Gesture, e.Title)).ToList()))
            .ToList();
        groups.Add(new ShortcutGroup(localize("Help.CanvasGroup"), Canvas.Select(c => (c.Gesture.StartsWith("Help.") ? localize(c.Gesture) : c.Gesture, localize(c.Key))).ToList()));
        return groups;
    }
}
