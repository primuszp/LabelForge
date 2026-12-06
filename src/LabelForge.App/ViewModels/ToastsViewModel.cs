using System.Collections.ObjectModel;
using LabelForge.App.Services;

namespace LabelForge.App.ViewModels;

public sealed record Toast(string Text, MessageKind Kind, DateTime? ExpiresAt);

/// <summary>Non-blocking notifications: info 4 s, warning 8 s, errors until dismissed; at most four at once.</summary>
public sealed class ToastsViewModel
{
    private const int MaxVisible = 4;

    public ObservableCollection<Toast> Items { get; } = [];

    public void Show(string text, MessageKind kind, DateTime now)
    {
        DateTime? expires = kind switch
        {
            MessageKind.Information => now.AddSeconds(4),
            MessageKind.Warning => now.AddSeconds(8),
            _ => null
        };
        Items.Add(new Toast(text, kind, expires));
        while (Items.Count > MaxVisible) Items.RemoveAt(0);
    }

    public void Dismiss(Toast toast) => Items.Remove(toast);

    public void Expire(DateTime now)
    {
        foreach (var toast in Items.Where(t => t.ExpiresAt <= now).ToList()) Items.Remove(toast);
    }
}
