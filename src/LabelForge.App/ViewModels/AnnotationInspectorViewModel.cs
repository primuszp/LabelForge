using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelForge.Core;

namespace LabelForge.App.ViewModels;

public sealed record AttributeEntry(string Key, string Value);

public sealed partial class AnnotationInspectorViewModel : ObservableObject
{
    private ImageDocument? document;

    [ObservableProperty] private ObservableCollection<Annotation> annotations = [];
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDetail), nameof(ConfidenceValue), nameof(ConfidenceText))]
    private Annotation? detail;
    [ObservableProperty] private string newAttributeKey = string.Empty;
    [ObservableProperty] private string newAttributeValue = string.Empty;
    [ObservableProperty] private string countText = string.Empty;

    public ObservableCollection<AttributeEntry> DetailAttributes { get; } = [];
    public bool HasDetail => Detail is not null;

    /// <summary>Selection, visibility or an annotation's look changed: the canvas must redraw.</summary>
    public event EventHandler? VisualsChanged;
    /// <summary>The header trash button: the canvas deletes (it keeps the undo stack).</summary>
    public event EventHandler? DeleteSelectedRequested;

    public double ConfidenceValue
    {
        get => Detail?.Confidence ?? 0;
        set
        {
            if (Detail is null) return;
            Detail.Confidence = value > 0 ? value : null;
            MarkDirty();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ConfidenceText));
        }
    }

    public string ConfidenceText => Detail?.Confidence is double c ? $"{c:P0}" : "–";

    public void SetDocument(ImageDocument doc)
    {
        if (document is not null)
        {
            document.Annotations.CollectionChanged -= OnAnnotationsChanged;
            foreach (var annotation in document.Annotations) annotation.PropertyChanged -= OnAnnotationChanged;
        }
        document = doc;
        doc.Annotations.CollectionChanged += OnAnnotationsChanged;
        foreach (var annotation in doc.Annotations) annotation.PropertyChanged += OnAnnotationChanged;
        Annotations = doc.Annotations;
        UpdateDetail();
        UpdateCount();
    }

    [RelayCommand]
    private void ToggleVisibility(Annotation annotation)
    {
        annotation.IsVisible = !annotation.IsVisible; // view state, not saved: no dirty flag
    }

    [RelayCommand]
    private void Delete(Annotation annotation)
    {
        document?.Annotations.Remove(annotation);
        MarkDirty();
    }

    [RelayCommand]
    private void DeleteSelected() => DeleteSelectedRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void AddAttribute()
    {
        var key = NewAttributeKey.Trim();
        if (Detail is null || string.IsNullOrEmpty(key)) return;
        Detail.Attributes[key] = NewAttributeValue.Trim();
        NewAttributeKey = string.Empty;
        NewAttributeValue = string.Empty;
        RefreshDetailAttributes();
        MarkDirty();
    }

    [RelayCommand]
    private void RemoveAttribute(string key)
    {
        if (Detail is null) return;
        Detail.Attributes.Remove(key);
        RefreshDetailAttributes();
        MarkDirty();
    }

    partial void OnDetailChanged(Annotation? value) => RefreshDetailAttributes();

    private void OnAnnotationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var annotation in e.OldItems?.OfType<Annotation>() ?? []) annotation.PropertyChanged -= OnAnnotationChanged;
        foreach (var annotation in e.NewItems?.OfType<Annotation>() ?? []) annotation.PropertyChanged += OnAnnotationChanged;
        if (e.Action == NotifyCollectionChangedAction.Reset && document is not null)
            foreach (var annotation in document.Annotations)
            {
                annotation.PropertyChanged -= OnAnnotationChanged;
                annotation.PropertyChanged += OnAnnotationChanged;
            }
        UpdateDetail();
        UpdateCount();
    }

    private void OnAnnotationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Annotation.IsSelected)) UpdateDetail();
        else if (e.PropertyName is nameof(Annotation.Occluded) or nameof(Annotation.Truncated) or nameof(Annotation.Crowd)
                 or nameof(Annotation.Color))
            MarkDirty();
        VisualsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDetail()
    {
        var selected = Annotations.Where(a => a.IsSelected).Take(2).ToList();
        Detail = selected.Count == 1 ? selected[0] : null;
    }

    private void UpdateCount() => CountText = Annotations.Count > 0 ? $"{Annotations.Count}" : string.Empty;

    private void RefreshDetailAttributes()
    {
        DetailAttributes.Clear();
        if (Detail is null) return;
        foreach (var (key, value) in Detail.Attributes) DetailAttributes.Add(new AttributeEntry(key, value));
    }

    private void MarkDirty()
    {
        if (document is not null) document.IsDirty = true;
        VisualsChanged?.Invoke(this, EventArgs.Empty);
    }
}
