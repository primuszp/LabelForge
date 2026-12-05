using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelForge.Core;

namespace LabelForge.App.ViewModels;

public sealed partial class AttributeOptionViewModel(string key, string value, string displayName) : ObservableObject
{
    public string Key { get; } = key;
    public string Value { get; } = value;
    public string DisplayName { get; } = displayName;
    [ObservableProperty] private bool isActive;
}

public sealed record AttributeRowViewModel(string Title, IReadOnlyList<AttributeOptionViewModel> Options);

public sealed partial class ImageMetadataViewModel : ObservableObject
{
    private static readonly HashSet<string> PredefinedKeys = DefaultAttributeSchema.Definitions.Select(d => d.Key).ToHashSet();
    private ImageDocument? document;

    public IReadOnlyList<AttributeRowViewModel> Rows { get; } = DefaultAttributeSchema.Definitions
        .Select(d => new AttributeRowViewModel(d.DisplayName.ToUpperInvariant(),
            d.Options.Select(o => new AttributeOptionViewModel(d.Key, o.Value, o.DisplayName)).ToArray()))
        .ToArray();

    public ObservableCollection<AttributeEntry> CustomTags { get; } = [];
    [ObservableProperty] private string newKey = string.Empty;
    [ObservableProperty] private string newValue = string.Empty;

    public event EventHandler? Changed;

    public void SetDocument(ImageDocument doc)
    {
        document = doc;
        Refresh();
    }

    [RelayCommand]
    private void ToggleOption(AttributeOptionViewModel option)
    {
        if (document is null) return;
        if (document.Attributes.TryGetValue(option.Key, out var current) && current == option.Value)
            document.Attributes.Remove(option.Key);
        else
            document.Attributes[option.Key] = option.Value;
        MarkChanged();
    }

    [RelayCommand]
    private void AddCustomTag()
    {
        var key = NewKey.Trim();
        if (document is null || string.IsNullOrEmpty(key)) return;
        document.Attributes[key] = NewValue.Trim();
        NewKey = string.Empty;
        NewValue = string.Empty;
        MarkChanged();
    }

    [RelayCommand]
    private void RemoveCustomTag(string key)
    {
        if (document?.Attributes.Remove(key) == true) MarkChanged();
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (document is null) return;
        document.Attributes.Clear();
        MarkChanged();
    }

    private void MarkChanged()
    {
        document!.IsDirty = true;
        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        foreach (var option in Rows.SelectMany(r => r.Options))
            option.IsActive = document?.Attributes.GetValueOrDefault(option.Key) == option.Value;
        CustomTags.Clear();
        if (document is null) return;
        foreach (var (key, value) in document.Attributes.Where(a => !PredefinedKeys.Contains(a.Key)))
            CustomTags.Add(new AttributeEntry(key, value));
    }
}
