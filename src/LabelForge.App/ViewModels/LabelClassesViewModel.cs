using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelForge.App.Models;
using LabelForge.App.Services;
using LabelForge.Core;

namespace LabelForge.App.ViewModels;

public sealed partial class LabelClassesViewModel : ObservableObject
{
    private readonly LabelClassService service;
    private readonly IDialogService dialogs;

    public LabelClassesViewModel(LabelClassService service, IDialogService dialogs)
    {
        this.service = service;
        this.dialogs = dialogs;
        service.Classes.CollectionChanged += OnClassesChanged;
        foreach (var label in service.Classes) label.PropertyChanged += OnLabelChanged;
    }

    public ObservableCollection<LabelClass> Classes => service.Classes;

    [ObservableProperty] private LabelClass? selectedClass;
    [ObservableProperty] private bool isAdding;
    [ObservableProperty] private string newLabelName = string.Empty;

    /// <summary>Colour, visibility, opacity or stroke of a class changed: the canvas must redraw.</summary>
    public event EventHandler? VisualsChanged;

    partial void OnSelectedClassChanged(LabelClass? value)
    {
        if (value is not null) service.SetActive(value);
    }

    /// <summary>Re-selects the service's active class (after load, project open or dataset switch).</summary>
    public void SyncFromService() => SelectedClass = service.ActiveClass;

    public void RefreshCounts(IEnumerable<Annotation> annotations) => service.UpdateAnnotationCounts(annotations);

    public void SelectByHotKey(int hotKey)
    {
        if (service.FindByHotKey(hotKey) is { } label) SelectedClass = label;
    }

    public bool HasHotKey(int hotKey) => service.FindByHotKey(hotKey) is not null;

    public string ColorFor(string label) => Classes
        .FirstOrDefault(c => string.Equals(c.Name, label, StringComparison.OrdinalIgnoreCase))?.ColorHex
        ?? SelectedClass?.ColorHex ?? "#22c55e";

    [RelayCommand]
    private void BeginAdd()
    {
        NewLabelName = string.Empty;
        IsAdding = true;
    }

    [RelayCommand]
    private void CancelAdd()
    {
        IsAdding = false;
        NewLabelName = string.Empty;
    }

    [RelayCommand]
    private void ConfirmAdd()
    {
        var name = NewLabelName.Trim();
        if (string.IsNullOrEmpty(name)) return;
        SelectedClass = service.Add(name);
        CancelAdd();
    }

    private static string Localize(string key, string fallback) =>
        System.Windows.Application.Current?.TryFindResource(key)?.ToString() ?? fallback;

    [RelayCommand]
    private void Remove(LabelClass label)
    {
        if (Classes.Count <= 1)
        {
            dialogs.ShowMessage(Localize("Message.LastLabelClass", "At least one label class is required."));
            return;
        }
        service.Remove(label);
        SyncFromService();
    }

    [RelayCommand]
    private void ToggleVisibility(LabelClass label) => label.IsVisible = !label.IsVisible;

    private void OnClassesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var label in e.OldItems?.OfType<LabelClass>() ?? []) label.PropertyChanged -= OnLabelChanged;
        foreach (var label in e.NewItems?.OfType<LabelClass>() ?? []) label.PropertyChanged += OnLabelChanged;
        // Reset (Clear) gives no OldItems: re-subscribe everything still present.
        if (e.Action == NotifyCollectionChangedAction.Reset)
            foreach (var label in Classes) { label.PropertyChanged -= OnLabelChanged; label.PropertyChanged += OnLabelChanged; }
    }

    private void OnLabelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LabelClass.AnnotationCount) or nameof(LabelClass.HotKey)) return;
        VisualsChanged?.Invoke(this, EventArgs.Empty);
    }
}
