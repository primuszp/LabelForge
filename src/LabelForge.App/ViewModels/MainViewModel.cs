using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using LabelForge.App.Models;
using CommunityToolkit.Mvvm.Input;
using LabelForge.App.AI;
using LabelForge.App.Localization;
using LabelForge.App.Services;
using LabelForge.Core;
using LabelForge.Persistence;
using LabelForge.Tools;

namespace LabelForge.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDialogService dialogs;
    private readonly LabelMeAnnotationStore annotationStore = new();
    private readonly HawkwoodAnnotationStore hawkwoodAnnotationStore = new();
    private readonly AnnotationStorePluginRegistry storePluginRegistry = AnnotationStorePluginRegistry.CreateDefault();
    private readonly LabelClassService labelService = new();
    private readonly ProjectService projectService = new();
    private readonly LabelMappingService labelMappingService;
    private readonly AiJobService aiJobService = new();
    private readonly ImageCache imageCache = new();
    private readonly SaveQueue saveQueue = new();
    // Documents whose background save failed: shown from memory, never re-read from the stale file.
    private readonly Dictionary<string, (ImageDocument Doc, IAnnotationStorePlugin? Plugin)> unsavedDocuments = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? navigationCts;
    private CocoDatasetStore? activeCocoDataset;
    private Sam3OnnxSegmentor? sam3Segmentor;
    private string? sam3ModelDirectory;
    private IAnnotationStorePlugin? activeImportPlugin;
    private IAnnotationStorePlugin? currentDocumentPlugin;
    private List<Annotation> annotationClipboard = [];

    public MainViewModel(IDialogService dialogs)
    {
        this.dialogs = dialogs;
        labelMappingService = new LabelMappingService(projectService, labelService);
        Labels = new LabelClassesViewModel(labelService, dialogs);
        Labels.VisualsChanged += (_, _) => Redraw();
        Inspector.VisualsChanged += (_, _) => { Redraw(); UpdateTitle(); };
        Inspector.DeleteSelectedRequested += (_, _) => Editor?.DeleteSelected();
        Metadata.Changed += (_, _) => UpdateTitle();
        Review.Changed += (_, _) =>
        {
            UpdateTitle();
            if (Document.Image is { } image) Dataset.UpdateWorkflowStatus(image.FilePath, Review.Status);
        };
        Dataset.ImageNavigated += async (_, entry) => await NavigateToImageAsync(entry);
        saveQueue.SaveSucceeded += (_, key) => OnBackgroundSaveSucceeded(key);
        saveQueue.SaveFailed += (_, e) => Status.SaveErrorText = string.Format(
            Localize("Status.SaveFailed", "Save failed: {0}"), $"{Path.GetFileName(e.Key)} – {e.Error.Message}");
        projectService.ProjectChanged += (_, _) => OnProjectChanged();
        Status.SetTool(AnnotationTool.Select);
        RefreshRecent();
        OnDocumentChanged(null, document);
        var preferences = EditorPreferences.Load(EditorPreferences.DefaultPath);
        resetToolAfterDraw = preferences.ResetToolAfterDraw;
        askClassAfterDraw = preferences.AskClassAfterDraw;
        isDatasetPanelVisible = preferences.ShowDatasetPanel;
        isInspectorVisible = preferences.ShowInspector;
    }

    /// <summary>Set by the window: canvas and viewport operations.</summary>
    public IEditorView? Editor { get; set; }
    public ToastsViewModel Toasts { get; init; } = new();

    /// <summary>The window closes itself when this is raised.</summary>
    public event EventHandler? CloseRequested;

    public DatasetViewModel Dataset { get; } = new();
    public WorkspaceStore Workspaces { get; } = new(WorkspaceStore.DefaultPath);
    public ObservableCollection<WorkspaceEntry> RecentWorkspaces { get; } = [];
    private WorkspaceEntry? currentWorkspace;

    private void RefreshRecent()
    {
        RecentWorkspaces.Clear();
        foreach (var entry in Workspaces.Recent) RecentWorkspaces.Add(entry);
    }

    /// <summary>Stores the open folder's progress so the start screen shows it next time.</summary>
    private void SaveWorkspaceProgress()
    {
        if (currentWorkspace is null) return;
        Workspaces.Upsert(currentWorkspace with { Total = Dataset.TotalCount, Labeled = Dataset.LabeledCount });
        RefreshRecent();
    }

    [RelayCommand]
    private Task OpenRecentAsync(WorkspaceEntry entry) => OpenWorkspaceAsync(entry.Folder);

    [RelayCommand]
    private void ForgetRecent(WorkspaceEntry entry)
    {
        Workspaces.Remove(entry.Folder);
        RefreshRecent();
    }
    public LabelClassesViewModel Labels { get; }
    public AnnotationInspectorViewModel Inspector { get; } = new();
    public ImageMetadataViewModel Metadata { get; } = new();
    public ReviewViewModel Review { get; } = new();
    public StatusBarViewModel Status { get; } = new();
    public ObservableCollection<AiJob> AiJobs => aiJobService.Jobs;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasImage))] private ImageDocument document = new();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasImage), nameof(IsMiniMapVisible))] private BitmapSource? image;
    [ObservableProperty] private string title = "LabelForge";
    [ObservableProperty] private AnnotationTool activeTool = AnnotationTool.Select;
    [ObservableProperty] private double draftPointSpacing = 12;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BrightnessOpacity), nameof(BrightnessIsLight))] private double brightness;
    [ObservableProperty] private bool isDatasetPanelVisible = true;
    [ObservableProperty] private bool isInspectorVisible = true;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsMiniMapVisible))] private bool showMiniMap = true;
    /// <summary>Bumped whenever the canvas must redraw for a change it cannot see itself.</summary>
    [ObservableProperty] private int renderRevision;
    [ObservableProperty] private bool isProjectOpen;
    [ObservableProperty] private string languagePreference = LocalizationService.Preference;
    [ObservableProperty] private bool resetToolAfterDraw;
    [ObservableProperty] private bool askClassAfterDraw;
    [ObservableProperty] private bool isClassPickerOpen;
    [ObservableProperty] private string classPickerFilter = string.Empty;
    private Annotation? classPickerTarget;
    private ListCollectionView? classPickerItems;

    /// <summary>The label classes filtered by <see cref="ClassPickerFilter"/>; its own view so the label panel stays unfiltered.</summary>
    public ListCollectionView ClassPickerItems => classPickerItems ??= new ListCollectionView(Labels.Classes)
    {
        Filter = item => item is LabelClass c && c.Name.Contains(ClassPickerFilter, StringComparison.OrdinalIgnoreCase)
    };

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(QuickDetectCommand), nameof(QuickSegmentCommand))]
    private bool isAiRunning;

    public bool HasImage => Image is not null;
    public bool IsMiniMapVisible => HasImage && ShowMiniMap;
    public double BrightnessOpacity => Math.Abs(Brightness) / 100.0;
    public bool BrightnessIsLight => Brightness > 0;

    public async Task InitializeAsync()
    {
        await AutoLabelSettings.LoadAsync();
        RefreshAiCommands();
        await labelService.LoadAsync();
        Labels.SyncFromService();
    }

    public LabelVisualStyle? GetLabelStyle(string labelName)
    {
        var label = labelService.Classes.FirstOrDefault(c => string.Equals(c.Name, labelName, StringComparison.OrdinalIgnoreCase));
        return label is null ? null : new LabelVisualStyle
        {
            FillOpacity = label.FillOpacity,
            StrokeThickness = label.StrokeThickness,
            CategoryVisible = label.IsVisible,
            Keypoints = label.KeypointSchema
        };
    }

    /// <summary>The canvas edits geometry directly; the window calls this after each edit gesture.</summary>
    public void RefreshTitle() => UpdateTitle();

    // ── Document wiring ──

    partial void OnDocumentChanged(ImageDocument? oldValue, ImageDocument newValue)
    {
        if (oldValue is not null) oldValue.Annotations.CollectionChanged -= OnAnnotationsChanged;
        newValue.Annotations.CollectionChanged += OnAnnotationsChanged;
        Inspector.SetDocument(newValue);
        Metadata.SetDocument(newValue);
        Review.Load(newValue);
        OnAnnotationsChanged(null, null);
        RefreshAiCommands();
    }

    private void OnAnnotationsChanged(object? sender, NotifyCollectionChangedEventArgs? e)
    {
        Labels.RefreshCounts(Document.Annotations);
        Status.SetAnnotationCount(Document.Annotations.Count);
        UpdateTitle();
    }

    partial void OnActiveToolChanged(AnnotationTool value) => Status.SetTool(value);

    private void Redraw() => RenderRevision++;

    // ── Project ──

    [RelayCommand]
    private async Task NewProjectAsync()
    {
        var path = dialogs.SaveFile("LabelForge projekt|*.lfproj", "projekt.lfproj", title: "Új projekt létrehozása");
        if (path is null) return;
        projectService.New(Path.GetFileNameWithoutExtension(path));
        await projectService.SaveAsync(path, labelService, Dataset.FolderPath);
        UpdateTitle();
    }

    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        var path = dialogs.OpenFile("LabelForge projekt|*.lfproj|Minden fájl|*.*");
        if (path is null) return;
        if (!await projectService.OpenAsync(path))
        {
            dialogs.ShowMessage(Localize("Message.ProjectOpenFailed", "Could not open the project file."), kind: MessageKind.Warning);
            return;
        }

        projectService.ApplyToLabelService(labelService);
        Labels.SyncFromService();
        if (projectService.Current?.DatasetFolder is { } folder && Directory.Exists(folder))
        {
            SaveWorkspaceProgress(); // the project's folder replaces the tracked one without leaving it
            currentWorkspace = null;
            Dataset.LoadFolder(folder);
        }
        UpdateTitle();
    }

    [RelayCommand(CanExecute = nameof(IsProjectOpen))]
    private async Task SaveProjectAsync()
    {
        if (projectService.FilePath is null) { await SaveProjectAsAsync(); return; }
        await projectService.SaveAsync(projectService.FilePath, labelService, Dataset.FolderPath);
        UpdateTitle();
    }

    [RelayCommand(CanExecute = nameof(IsProjectOpen))]
    private async Task SaveProjectAsAsync()
    {
        if (!projectService.IsOpen) return;
        var path = dialogs.SaveFile("LabelForge projekt|*.lfproj", projectService.Current!.Name + ".lfproj");
        if (path is null) return;
        await projectService.SaveAsync(path, labelService, Dataset.FolderPath);
        UpdateTitle();
    }

    [RelayCommand(CanExecute = nameof(IsProjectOpen))]
    private void CloseProject()
    {
        projectService.Close();
        UpdateTitle();
    }

    private void OnProjectChanged()
    {
        IsProjectOpen = projectService.IsOpen;
        SaveProjectCommand.NotifyCanExecuteChanged();
        SaveProjectAsCommand.NotifyCanExecuteChanged();
        CloseProjectCommand.NotifyCanExecuteChanged();
    }

    // ── Open / import ──

    [RelayCommand]
    private async Task OpenImageAsync()
    {
        var path = dialogs.OpenFile("Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|All files|*.*");
        if (path is null || !await LeaveCurrentSourceAsync()) return;
        activeImportPlugin = null;
        await LoadImageAsync(path);
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        var folder = dialogs.OpenFolder(Localize("Message.SelectDatasetFolder", "Select dataset folder"));
        if (folder is not null) await OpenWorkspaceAsync(folder);
    }

    /// <summary>Opens a folder in the format it holds: remembered, detected, or picked by the user when several are found.</summary>
    public async Task OpenWorkspaceAsync(string folderPath)
    {
        if (!Directory.Exists(folderPath))
        {
            dialogs.ShowMessage(string.Format(Localize("Workspace.Missing", "Folder not found: {0}"), folderPath), kind: MessageKind.Warning);
            return;
        }

        var format = await ResolveFormatAsync(folderPath);
        if (format is null || !await LeaveCurrentSourceAsync()) return;

        if (format.Id == "coco" && format.DatasetFile is { } cocoFile)
        {
            if (!await OpenCocoAsync(cocoFile)) return; // a failed open must not record another folder's progress
        }
        else
        {
            activeImportPlugin = format.Id == "labelme" ? null : storePluginRegistry.FindById(format.Id);
            if (activeImportPlugin is YoloAnnotationStore yolo)
            {
                yolo.ClearCache(); // class files may have been edited outside the app
                AddMissingLabels(yolo.GetClassNames(Path.Combine(folderPath, "_"))); // "_": class files are searched from the root up
            }
            if (activeImportPlugin is null)
            {
                Dataset.LoadFolder(folderPath);
            }
            else
            {
                using var progress = dialogs.ShowProgress();
                await Dataset.LoadFolderAsync(folderPath, activeImportPlugin, progress);
            }
        }

        currentWorkspace = new WorkspaceEntry(folderPath, format.Id, format.DatasetFile, DateTime.UtcNow, 0, 0);
        SaveWorkspaceProgress();
    }

    private async Task<DetectedFormat?> ResolveFormatAsync(string folderPath)
    {
        var detected = await Task.Run(() => FolderFormatDetector.Detect(folderPath, storePluginRegistry));
        if (Workspaces.Find(folderPath) is { } known && detected.FirstOrDefault(f => f.Id == known.FormatId) is { } remembered)
            return remembered;
        return detected.Count switch
        {
            0 => new DetectedFormat("labelme", "LabelMe JSON"), // fresh folder: today's default, JSON next to each image
            1 => detected[0],
            _ => dialogs.ChooseFormat(detected)
        };
    }

    /// <summary>Adds label classes the panel does not know yet (from a dataset or a loaded document).</summary>
    private void AddMissingLabels(IEnumerable<string> names)
    {
        foreach (var name in names.Distinct())
        {
            if (!labelService.Classes.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
                labelService.Add(name);
        }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (dialogs.ShowImport(storePluginRegistry.Plugins) is not { } choice) return;
        if (!await LeaveCurrentSourceAsync()) return;
        activeImportPlugin = choice.Plugin;
        using var progress = dialogs.ShowProgress();
        await Dataset.LoadFolderAsync(choice.Folder, choice.Plugin, progress);
    }

    [RelayCommand]
    private async Task OpenDatasetAsync()
    {
        var path = dialogs.OpenFile("COCO dataset|*.json|Minden fájl|*.*", "COCO dataset megnyitása");
        // Flush first: reopening the same file must read the saved state.
        if (path is null || !await LeaveCurrentSourceAsync()) return;
        await OpenCocoAsync(path);
    }

    /// <summary>Opens a COCO dataset file; the caller has already left the previous source.</summary>
    private async Task<bool> OpenCocoAsync(string path)
    {
        using var progress = dialogs.ShowProgress();
        try
        {
            var store = new CocoDatasetStore();
            await store.OpenAsync(path, progress);
            activeCocoDataset = store;
            activeImportPlugin = store;
            labelService.ReplaceWith(store.CategoryNames);
            Labels.RefreshCounts([]);
            Labels.SyncFromService();
            if (store.Index is null) throw new InvalidOperationException(Localize("Message.DatasetIndexMissing", "The dataset index was not created."));
            await Dataset.LoadIndexedDatasetAsync(path, store.Index);
            return true;
        }
        catch (Exception exception)
        {
            dialogs.ShowMessage(exception.Message, kind: MessageKind.Error);
            return false;
        }
    }

    [RelayCommand]
    private async Task OpenJsonAsync()
    {
        var path = dialogs.OpenFile("LabelMe JSON|*.json|All files|*.*");
        if (path is null || !await LeaveCurrentSourceAsync()) return;

        var loaded = await annotationStore.LoadAsync(path);
        var imagePath = ResolveImagePath(path, loaded.Image?.FilePath);
        if (imagePath is null)
        {
            dialogs.ShowMessage(Localize("Message.JsonImageMissing", "JSON loaded, but the referenced image was not found."), kind: MessageKind.Warning);
            Image = null;
            Document = loaded;
            return;
        }

        ShowDocument(imagePath, await imageCache.GetAsync(imagePath), loaded, storePluginRegistry.FindById("labelme"));
    }

    // ── Save ──

    [RelayCommand]
    private Task SaveAsync() => SaveCurrentAsync();

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        if (Document.Image is null)
        {
            dialogs.ShowMessage(Localize("Message.OpenImageBeforeSave", "Open an image before saving."));
            return;
        }

        var defaultPath = Path.ChangeExtension(Document.Image.FilePath, ".json");
        var path = dialogs.SaveFile("LabelMe JSON|*.json", Path.GetFileName(defaultPath), Path.GetDirectoryName(defaultPath));
        if (path is null) return;
        await annotationStore.SaveAsync(Document, path);
        currentDocumentPlugin = storePluginRegistry.FindById("labelme");
        AfterSave();
    }

    private async Task SaveCurrentAsync()
    {
        if (Document.AnnotationFilePath is null)
        {
            await SaveAsAsync();
            return;
        }

        // Through the queue, so an explicit save never overlaps a background save or COCO flush.
        var doc = Document;
        var plugin = currentDocumentPlugin;
        var coco = activeCocoDataset;
        saveQueue.Enqueue(doc.Image?.FilePath ?? doc.AnnotationFilePath, async () =>
        {
            await SaveDocumentAsync(doc, plugin);
            if (coco is not null) await coco.FlushAsync();
        });
        if (!await saveQueue.FlushAsync()) return; // stays dirty; the status bar shows the error and offers retry
        AfterSave();
    }

    /// <summary>Queues the current document for a background save; the caller does not wait for it.</summary>
    private void QueueSaveIfDirty()
    {
        if (!Document.IsDirty || Document.Image is null) return;
        // A fresh image has no sidecar yet: save it with the active plugin, or as LabelMe JSON next to the image.
        if (Document.AnnotationFilePath is null && currentDocumentPlugin is null)
            currentDocumentPlugin = activeImportPlugin ?? storePluginRegistry.FindById("labelme");
        var doc = Document;
        var plugin = currentDocumentPlugin;
        var key = doc.Image.FilePath;
        doc.IsDirty = false; // the queue owns it now; a later edit sets it again and queues another save
        unsavedDocuments[key] = (doc, plugin);
        SetUnsaved(key, true);
        saveQueue.Enqueue(key, async () =>
        {
            await SaveDocumentAsync(doc, plugin);
            if (unsavedDocuments.TryGetValue(key, out var kept) && ReferenceEquals(kept.Doc, doc)) unsavedDocuments.Remove(key);
        });
    }

    private void OnBackgroundSaveSucceeded(string key)
    {
        SetUnsaved(key, false);
        Dataset.RefreshAnnotationState(key);
        if (!saveQueue.HasFailures) Status.SaveErrorText = null;
    }

    private void SetUnsaved(string key, bool value) => Dataset.SetUnsaved(key, value);

    [RelayCommand]
    private Task RetrySavesAsync() => saveQueue.RetryFailedAsync();

    /// <summary>Queues the current document and waits for every background save. False (after a warning) when one failed.</summary>
    private async Task<bool> FlushSavesAsync(string failureMessage)
    {
        QueueSaveIfDirty();
        if (await saveQueue.FlushAsync()) return true;
        var files = string.Join("\n", saveQueue.FailedKeys.Select(Path.GetFileName));
        dialogs.ShowMessage(failureMessage + "\n" + files, kind: MessageKind.Warning);
        return false;
    }

    private async Task SaveDocumentAsync(ImageDocument doc, IAnnotationStorePlugin? plugin)
    {
        if (plugin is not null) await plugin.SaveAsync(doc);
        else if (IsHawkwoodDocument(doc)) await hawkwoodAnnotationStore.SaveAsync(doc);
        else await annotationStore.SaveAsync(doc, doc.AnnotationFilePath!); // no plugin => path was set
        var hasFallback = await FallbackSidecar.SyncAsync(doc, plugin);
        if (ReferenceEquals(doc, Document)) Status.HasFallbackFile = hasFallback;
    }

    private void AfterSave()
    {
        Document.IsDirty = false;
        Dataset.RefreshAnnotationState(Document.Image?.FilePath ?? string.Empty);
        UpdateTitle();
    }

    /// <summary>Saves the current image and flushes/closes the open COCO dataset before switching to another source.</summary>
    private async Task<bool> LeaveCurrentSourceAsync()
    {
        navigationCts?.Cancel(); // an image still loading from the old source must not appear after the switch
        if (!await FlushSavesAsync(Localize("Message.SaveFailedSwitch", "Save failed, switch cancelled:"))) return false;
        try
        {
            if (activeCocoDataset is not null)
            {
                await activeCocoDataset.FlushAsync();
                activeCocoDataset.Dispose();
                activeCocoDataset = null;
            }
            SaveWorkspaceProgress();
            currentWorkspace = null;
            return true;
        }
        catch (Exception ex)
        {
            dialogs.ShowMessage(Localize("Message.SaveFailedSwitch", "Save failed, switch cancelled:") + "\n" + ex.Message, kind: MessageKind.Warning);
            return false;
        }
    }

    /// <summary>Asks about unsaved work, saves, and releases resources. False keeps the window open.</summary>
    public async Task<bool> PrepareCloseAsync()
    {
        if (!await FlushSavesAsync(Localize("Message.SaveFailedKeepOpen", "Save failed, the window stays open:"))) return false;
        try
        {
            if (Document.IsDirty || activeCocoDataset?.IsDirty == true)
            {
                var answer = dialogs.AskYesNoCancel(Localize("Message.UnsavedChanges", "There are unsaved changes. Save before closing?"));
                if (answer is null) return false;
                if (answer == true)
                {
                    await SaveCurrentAsync();
                    if (Document.IsDirty) return false; // Save As dialog was cancelled
                }
            }
            await labelService.SaveAsync();
        }
        catch (Exception ex)
        {
            dialogs.ShowMessage(Localize("Message.SaveFailedKeepOpen", "Save failed, the window stays open:") + "\n" + ex.Message, kind: MessageKind.Warning);
            return false;
        }

        SaveWorkspaceProgress();
        activeCocoDataset?.Dispose();
        await aiJobService.DisposeAsync();
        sam3Segmentor?.Dispose();
        return true;
    }

    [RelayCommand]
    private void Exit() => CloseRequested?.Invoke(this, EventArgs.Empty);

    // ── Navigation / loading ──

    private async Task NavigateToImageAsync(DatasetImageEntry entry)
    {
        // Latest request wins: a newer navigation cancels this one before it shows anything.
        navigationCts?.Cancel();
        var cts = navigationCts = new CancellationTokenSource();
        try
        {
            // The outgoing document is queued in ShowDocument, once it is off screen and can no longer be edited.
            await LoadImageAsync(entry.FilePath, cts.Token);
            imageCache.Prefetch(Dataset.GetNeighbourPaths(2));
        }
        catch (Exception ex) when (!cts.IsCancellationRequested)
        {
            dialogs.ShowMessage(Localize("Message.ImageOpenFailed", "The image cannot be opened:") + "\n" + ex.Message, kind: MessageKind.Warning);
        }
        catch (Exception)
        {
            // superseded by a newer navigation: its outcome no longer matters
        }
    }

    private async Task LoadImageAsync(string imagePath, CancellationToken ct = default)
    {
        await saveQueue.WaitForAsync(imagePath); // never read a file whose save is still running
        ct.ThrowIfCancellationRequested();
        var bitmapLoad = imageCache.GetAsync(imagePath, ct);
        var (document, plugin) = unsavedDocuments.TryGetValue(imagePath, out var kept) ? kept : await LoadDocumentAsync(imagePath);
        var bitmap = await bitmapLoad;
        ct.ThrowIfCancellationRequested();
        ShowDocument(imagePath, bitmap, document, plugin);
    }

    /// <summary>The image's document: its fallback sidecar when there is one, else the format's own; the plugin stays the format's.</summary>
    private async Task<(ImageDocument Document, IAnnotationStorePlugin? Plugin)> LoadDocumentAsync(string imagePath)
    {
        var (document, plugin) = await LoadFormatDocumentAsync(imagePath);
        return (await FallbackSidecar.LoadOverAsync(imagePath, document, plugin), plugin);
    }

    private async Task<(ImageDocument Document, IAnnotationStorePlugin? Plugin)> LoadFormatDocumentAsync(string imagePath)
    {
        if (activeImportPlugin is not null)
            return (await activeImportPlugin.LoadAsync(imagePath) ?? new ImageDocument(), activeImportPlugin);

        var jsonPath = Path.ChangeExtension(imagePath, ".json");
        if (File.Exists(jsonPath))
        {
            var loaded = await annotationStore.LoadAsync(jsonPath);
            loaded.AnnotationFilePath = jsonPath;
            return (loaded, storePluginRegistry.FindById("labelme"));
        }

        if (hawkwoodAnnotationStore.HasSidecars(imagePath) && await hawkwoodAnnotationStore.LoadAsync(imagePath) is { } hawkwood)
            return (hawkwood, storePluginRegistry.FindById("hawkwood"));

        return (new ImageDocument(), null);
    }

    private void ShowDocument(string imagePath, BitmapSource bitmap, ImageDocument loaded, IAnnotationStorePlugin? plugin)
    {
        // Edits made on the outgoing image while this one was loading.
        if (!ReferenceEquals(Document, loaded)) QueueSaveIfDirty();
        loaded.Image = new ImageInfo(imagePath, bitmap.PixelWidth, bitmap.PixelHeight);
        AddMissingLabels(loaded.Annotations.Select(a => a.Label));
        loaded.IsDirty = unsavedDocuments.ContainsKey(imagePath); // a failed save stays visibly unsaved
        Image = bitmap;
        Document = loaded;
        currentDocumentPlugin = plugin;
        Dataset.UpdateWorkflowStatus(imagePath, loaded.WorkflowStatus);
        Status.HasFallbackFile = FallbackSidecar.Exists(imagePath);
        UpdateTitle();
        Editor?.FitImageToWindow();
    }

    // ── Edit ──

    [RelayCommand] private void Undo() => Editor?.Undo();
    [RelayCommand] private void Redo() => Editor?.Redo();
    [RelayCommand] private void SelectAll() => Editor?.SelectAll();
    [RelayCommand] private void DeleteSelected() => Editor?.DeleteSelected();
    [RelayCommand] private void DeleteAll() => Editor?.DeleteAll();

    [RelayCommand]
    private void CopyAnnotations() =>
        annotationClipboard = Document.Annotations.Where(a => a.IsSelected).Select(a => CloneAnnotation(a, a.Id)).ToList();

    [RelayCommand]
    private void PasteAnnotations()
    {
        if (Document.Image is null || annotationClipboard.Count == 0) return;
        Editor?.PasteAnnotations(annotationClipboard.Select(a => CloneAnnotation(a, a.Id, createNewIdentity: true)));
        UpdateTitle();
    }

    [RelayCommand]
    private void ToggleSelectedVisibility()
    {
        if (Document.Annotations.FirstOrDefault(a => a.IsSelected) is { } selected)
            selected.IsVisible = !selected.IsVisible;
    }

    internal static Annotation CloneAnnotation(Annotation source, Guid parentId, bool createNewIdentity = false)
    {
        var clone = new Annotation
        {
            Label = source.Label, Color = source.Color, IsVisible = source.IsVisible,
            Occluded = source.Occluded, Truncated = source.Truncated, Crowd = source.Crowd,
            Confidence = source.Confidence, Shape = CloneShape(source.Shape),
            IsSuggestion = false, Source = createNewIdentity ? AnnotationSourceKind.Manual : source.Source,
            WorkflowStatus = createNewIdentity ? AnnotationWorkflowStatus.Pending : source.WorkflowStatus,
            ParentAnnotationId = createNewIdentity ? parentId : source.ParentAnnotationId,
            Revision = 1, ModelName = source.ModelName, ModelVersion = source.ModelVersion
        };
        foreach (var (key, value) in source.Attributes)
            if (!key.StartsWith("coco", StringComparison.OrdinalIgnoreCase)) clone.Attributes[key] = value;
        return clone;
    }

    private static AnnotationShape CloneShape(AnnotationShape shape)
    {
        switch (shape)
        {
            case RectangleShape r: return new RectangleShape { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height };
            case EllipseShape e: return new EllipseShape { X = e.X, Y = e.Y, Width = e.Width, Height = e.Height, RadiusPoint = e.RadiusPoint };
            case PointShape p: return new PointShape { Point = p.Point };
            case KeypointsShape k: return k.Clone();
            case PolygonShape polygon:
                var polygonCopy = new PolygonShape();
                foreach (var point in polygon.Vertices) polygonCopy.Vertices.Add(point);
                return polygonCopy;
            case LineShape line:
                var lineCopy = new LineShape();
                foreach (var point in line.Vertices) lineCopy.Vertices.Add(point);
                return lineCopy;
            case RotatedRectangleShape box:
                return new RotatedRectangleShape { CenterX = box.CenterX, CenterY = box.CenterY, Width = box.Width, Height = box.Height, Angle = box.Angle };
            default: throw new NotSupportedException($"Nem tamogatott alakzat: {shape.GetType().Name}");
        }
    }

    // ── View ──

    [RelayCommand] private void Fit() => Editor?.FitImageToWindow();
    [RelayCommand] private void ResetZoom() => Editor?.ResetZoom();
    [RelayCommand] private void ToggleDatasetPanel() => IsDatasetPanelVisible = !IsDatasetPanelVisible;
    [RelayCommand] private void ToggleInspector() => IsInspectorVisible = !IsInspectorVisible;
    [RelayCommand] private void ToggleMiniMap() => ShowMiniMap = !ShowMiniMap;

    [ObservableProperty] private bool isCommandPaletteOpen;
    [RelayCommand] private void OpenCommandPalette() => IsCommandPaletteOpen = true;

    [ObservableProperty] private bool isShortcutSheetOpen;
    [RelayCommand] private void ToggleShortcutSheet() => IsShortcutSheetOpen = !IsShortcutSheetOpen;
    [RelayCommand] private void ResetBrightness() => Brightness = 0;
    [RelayCommand] private void SetTool(AnnotationTool tool) => ActiveTool = tool;

    [RelayCommand]
    private void SetLanguage(string preference)
    {
        LocalizationService.Apply(preference);
        LanguagePreference = LocalizationService.Preference;
        Status.SetTool(ActiveTool);
        Status.SetAnnotationCount(Document.Annotations.Count);
    }

    [RelayCommand]
    private void SetReviewStatus(AnnotationWorkflowStatus status) => Review.Status = status;

    /// <summary>Shift+1–9: toggles the class with that hotkey as a whole-image tag. False when no class has it.</summary>
    public bool ToggleImageTag(int hotKey)
    {
        if (Document.Image is null || Labels.Classes.FirstOrDefault(c => c.HotKey == hotKey) is not { } cls) return false;
        Document.ToggleTag(cls.Name);
        Document.IsDirty = true;
        UpdateTitle();
        return true;
    }

    /// <summary>Single-key shortcuts; the window calls this only when no text box has focus.</summary>
    public bool HandleShortcut(System.Windows.Input.Key key)
    {
        switch (key)
        {
            case System.Windows.Input.Key.A: Dataset.PreviousCommand.Execute(null); return true;
            case System.Windows.Input.Key.D: Dataset.NextCommand.Execute(null); return true;
            // Arrows move a selection (the canvas handles that); without one they page through images.
            case System.Windows.Input.Key.Left when Editor?.HasSelection != true: Dataset.PreviousCommand.Execute(null); return true;
            case System.Windows.Input.Key.Right when Editor?.HasSelection != true: Dataset.NextCommand.Execute(null); return true;
            case System.Windows.Input.Key.V: ActiveTool = AnnotationTool.Select; return true;
            case System.Windows.Input.Key.R: ActiveTool = AnnotationTool.Rectangle; return true;
            case System.Windows.Input.Key.E: ActiveTool = AnnotationTool.Circle; return true;
            case System.Windows.Input.Key.P: ActiveTool = AnnotationTool.Polygon; return true;
            case System.Windows.Input.Key.B: ActiveTool = AnnotationTool.FreehandPolygon; return true;
            case System.Windows.Input.Key.L: ActiveTool = AnnotationTool.Polyline; return true;
            case System.Windows.Input.Key.O: ActiveTool = AnnotationTool.Point; return true;
            case System.Windows.Input.Key.T: ActiveTool = AnnotationTool.RotatedRectangle; return true;
            case System.Windows.Input.Key.K: ActiveTool = AnnotationTool.Keypoints; return true;
            case System.Windows.Input.Key.M: ActiveTool = AnnotationTool.Brush; return true;
            case System.Windows.Input.Key.F: Editor?.FitImageToWindow(); return true;
            case System.Windows.Input.Key.D0: Editor?.ResetZoom(); return true;
            case System.Windows.Input.Key.H: ToggleSelectedVisibility(); return true;
            case >= System.Windows.Input.Key.D1 and <= System.Windows.Input.Key.D9:
                var hotKey = key - System.Windows.Input.Key.D0;
                if (!Labels.HasHotKey(hotKey)) return false;
                if (Editor?.HasSelection == true && Labels.Classes.FirstOrDefault(c => c.HotKey == hotKey) is { } cls)
                {
                    Editor.RelabelSelected(cls.Name, cls.ColorHex);
                    Labels.RefreshCounts(Document.Annotations);
                    UpdateTitle();
                    return true;
                }
                Labels.SelectByHotKey(hotKey);
                return true;
            default: return false;
        }
    }

    // ── Export ──

    [RelayCommand]
    private void Export()
    {
        if (Document.Image is null)
        {
            dialogs.ShowMessage(Localize("Message.OpenImageBeforeExport", "Open an image before exporting."));
            return;
        }
        dialogs.ShowExport(Document, labelService.Classes.Select(c => c.Name).ToList());
    }

    // ── AI ──

    [RelayCommand] private void AutoLabel() => OpenAutoLabelDialog(preselect: null);

    [RelayCommand]
    private void LabelMapping()
    {
        var profiles = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(AutoLabelSettings.DetectionModelPath))
            profiles[MappingProfile(AutoLabelSettings.DetectionModelPath)] = AutoLabelSettings.ClassNameList;
        if (!string.IsNullOrWhiteSpace(AutoLabelSettings.SegmentationModelPath))
            profiles[MappingProfile(AutoLabelSettings.SegmentationModelPath)] = AutoLabelSettings.ClassNameList;
        profiles["sam3"] = SplitPrompts();
        dialogs.ShowLabelMapping(labelMappingService, profiles);
    }

    private bool CanRunAi() => HasImage && !IsAiRunning;

    [RelayCommand(CanExecute = nameof(CanRunAi))]
    private async Task QuickDetectAsync()
    {
        if (AutoLabelSettings.DetectionReady) await RunQuickAiAsync(isDetection: true);
        else OpenAutoLabelDialog(preselect: true);
    }

    [RelayCommand(CanExecute = nameof(CanRunAi))]
    private async Task QuickSegmentAsync()
    {
        if (AutoLabelSettings.SegmentationReady) await RunQuickAiAsync(isDetection: false);
        else OpenAutoLabelDialog(preselect: false);
    }

    private void RefreshAiCommands()
    {
        QuickDetectCommand.NotifyCanExecuteChanged();
        QuickSegmentCommand.NotifyCanExecuteChanged();
    }

    partial void OnImageChanged(BitmapSource? value) => RefreshAiCommands();

    private void OpenAutoLabelDialog(bool? preselect)
    {
        var imagePaths = Dataset.Images.Select(i => i.FilePath).ToList();
        if (dialogs.ShowAutoLabel(Document.Image is not null ? Document : null, imagePaths, preselect))
            foreach (var imagePath in imagePaths) Dataset.RefreshAnnotationState(imagePath);
        RefreshAiCommands();
        Redraw();
    }

    private static string MappingProfile(string modelPath) => "yolo:" + Path.GetFileName(modelPath).ToLowerInvariant();

    private static string[] SplitPrompts() =>
        AutoLabelSettings.Sam3Prompts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private async Task RunQuickAiAsync(bool isDetection)
    {
        if (Document.Image is not { } imageInfo || Image is not { } bitmap) return;
        var target = Document;
        var useSam3 = !isDetection && AutoLabelSettings.SegmentationProvider == "SAM3";
        var model = isDetection ? AutoLabelSettings.DetectionModelPath : AutoLabelSettings.SegmentationModelPath;
        IsAiRunning = true;
        try
        {
            IReadOnlyList<string> sourceClasses;
            List<(int ClassId, double Confidence, AnnotationShape Shape)> results;
            if (isDetection)
            {
                sourceClasses = AutoLabelSettings.ClassNameList;
                var detections = await Task.Run(() =>
                {
                    using var detector = new YoloV8Detector(model);
                    return detector.Detect(bitmap, AutoLabelSettings.Confidence, AutoLabelSettings.Nms, AutoLabelSettings.MaxDet);
                });
                results = detections.Select(r => (r.ClassId, (double)r.Confidence,
                    (AnnotationShape)new RectangleShape { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height })).ToList();
            }
            else
            {
                sourceClasses = useSam3 ? SplitPrompts() : AutoLabelSettings.ClassNameList.ToArray();
                var prompts = sourceClasses.ToArray();
                var segments = await Task.Run(() =>
                {
                    if (useSam3)
                        return GetSam3Segmentor().Detect(bitmap, prompts, AutoLabelSettings.Confidence,
                            Math.Min(0.20, AutoLabelSettings.SegmentationPolygonEpsilon)).ToList();
                    using var segmentor = new YoloV8Segmentor(model);
                    return segmentor.Detect(bitmap, AutoLabelSettings.Confidence, AutoLabelSettings.Nms, AutoLabelSettings.MaxDet,
                        AutoLabelSettings.SegmentationMaskThreshold, AutoLabelSettings.SegmentationPolygonEpsilon);
                });
                results = segments.Select(r => (r.ClassId, (double)r.Confidence, ToShape(r))).ToList();
            }

            var profile = useSam3 ? "sam3" : MappingProfile(model);
            var source = isDetection || !useSam3 ? AnnotationSourceKind.Yolo : AnnotationSourceKind.Sam3;
            var modelName = useSam3 ? $"SAM3 ONNX ({(sam3Segmentor?.UsesGpu == true ? "CUDA" : "CPU")})" : Path.GetFileName(model);
            var unmapped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int AddAll() => results.Count(r => AddSuggestion(target, r.ClassId, r.Confidence, r.Shape, sourceClasses, profile, source, modelName, unmapped));
            var added = AddAll();
            if (added == 0 && unmapped.Count > 0 && EditMappings(profile, unmapped))
                added = AddAll();
            ShowAiResultIfEmpty(results.Count, added, unmapped.Count);

            target.WorkflowStatus = AnnotationWorkflowStatus.AiGenerated;
            target.IsDirty = true;
            if (ReferenceEquals(target, Document)) Review.Load(target);
            Redraw();
            UpdateTitle();
        }
        catch (Exception ex)
        {
            dialogs.ShowMessage(Localize("Message.AiError", "AI error:") + " " + ex.Message, kind: MessageKind.Warning);
        }
        finally
        {
            IsAiRunning = false;
        }
    }

    private static AnnotationShape ToShape(SegmentationResult result)
    {
        if (result.Polygon.Count < 3)
            return new RectangleShape { X = result.X, Y = result.Y, Width = result.Width, Height = result.Height };
        var polygon = new PolygonShape();
        foreach (var point in result.Polygon) polygon.Vertices.Add(point);
        return polygon;
    }

    private bool AddSuggestion(ImageDocument target, int classId, double confidence, AnnotationShape shape,
        IReadOnlyList<string> sourceClasses, string profile, AnnotationSourceKind source, string modelName, HashSet<string> unmapped)
    {
        var sourceLabel = classId < sourceClasses.Count ? sourceClasses[classId] : $"class_{classId}";
        var projectLabel = labelMappingService.Resolve(profile, sourceLabel);
        if (projectLabel is null)
        {
            unmapped.Add(sourceLabel);
            return false;
        }
        var annotation = new Annotation
        {
            Label = projectLabel,
            Color = Labels.ColorFor(projectLabel),
            Confidence = confidence,
            IsSuggestion = true,
            WorkflowStatus = AnnotationWorkflowStatus.AiGenerated,
            Source = source,
            ModelName = modelName,
            Shape = shape
        };
        annotation.Attributes["ai.source_label"] = sourceLabel;
        annotation.Attributes["ai.mapping_profile"] = profile;
        target.Annotations.Add(annotation);
        return true;
    }

    private Sam3OnnxSegmentor GetSam3Segmentor()
    {
        var directory = AutoLabelSettings.Sam3ModelDirectory;
        if (sam3Segmentor is not null && string.Equals(sam3ModelDirectory, directory, StringComparison.OrdinalIgnoreCase))
            return sam3Segmentor;
        sam3Segmentor?.Dispose();
        sam3Segmentor = new Sam3OnnxSegmentor(directory);
        sam3ModelDirectory = directory;
        return sam3Segmentor;
    }

    private bool EditMappings(string profile, IEnumerable<string> sourceLabels) =>
        dialogs.ShowLabelMapping(labelMappingService, new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [profile] = sourceLabels.OrderBy(label => label).ToArray()
        });

    private void ShowAiResultIfEmpty(int resultCount, int addedCount, int unmappedCount)
    {
        if (addedCount > 0) return;
        dialogs.ShowMessage(resultCount == 0
            ? Localize("Message.AiNoResult", "The model ran but found no objects at the current thresholds.")
            : string.Format(Localize("Message.AiUnmapped", "The model found {0} objects, but {1} labels are not mapped to project labels."), resultCount, unmappedCount));
    }

    [RelayCommand]
    private void AcceptAllSuggestions()
    {
        foreach (var annotation in Document.Annotations.Where(a => a.IsSuggestion)) annotation.IsSuggestion = false;
        Document.IsDirty = true;
        Redraw();
        UpdateTitle();
    }

    [RelayCommand]
    private void RejectAllSuggestions()
    {
        foreach (var suggestion in Document.Annotations.Where(a => a.IsSuggestion).ToList())
            Document.Annotations.Remove(suggestion);
        Document.IsDirty = true;
        Redraw();
    }

    // ── Helpers ──

    private static bool IsHawkwoodDocument(ImageDocument document) =>
        document.Attributes.TryGetValue("source_format", out var sourceFormat)
        && string.Equals(sourceFormat, "HAWKwood", StringComparison.OrdinalIgnoreCase);

    private void UpdateTitle()
    {
        var filename = Document.Image is not null ? Path.GetFileName(Document.Image.FilePath) : string.Empty;
        var dirty = Document.IsDirty ? " *" : string.Empty;
        var project = projectService.IsOpen ? $" – [{projectService.Current!.Name}]" : string.Empty;
        Title = string.IsNullOrEmpty(filename) ? $"LabelForge{project}" : $"LabelForge{project} – {filename}{dirty}";
    }

    private static string? ResolveImagePath(string jsonPath, string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return null;
        if (Path.IsPathRooted(imagePath) && File.Exists(imagePath)) return imagePath;
        var local = Path.Combine(Path.GetDirectoryName(jsonPath) ?? string.Empty, imagePath);
        return File.Exists(local) ? local : null;
    }

    private static string Localize(string key, string fallback) =>
        System.Windows.Application.Current?.TryFindResource(key)?.ToString() ?? fallback;

    partial void OnResetToolAfterDrawChanged(bool value) => SavePreferences();
    partial void OnAskClassAfterDrawChanged(bool value) => SavePreferences();
    partial void OnIsDatasetPanelVisibleChanged(bool value) => SavePreferences();
    partial void OnIsInspectorVisibleChanged(bool value) => SavePreferences();

    private void SavePreferences()
    {
        try
        {
            new EditorPreferences
            {
                ResetToolAfterDraw = ResetToolAfterDraw, AskClassAfterDraw = AskClassAfterDraw,
                ShowDatasetPanel = IsDatasetPanelVisible, ShowInspector = IsInspectorVisible
            }.Save(EditorPreferences.DefaultPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowMessage(Localize("Message.PreferencesSaveFailed", "The setting cannot be saved:") + "\n" + ex.Message, kind: MessageKind.Warning);
        }
    }

    // ── Quick class picker ──

    /// <summary>Called by the view when the canvas finished a shape; opens the picker if the user asked for it.</summary>
    public void OnAnnotationCreated(Annotation annotation)
    {
        if (!AskClassAfterDraw) return;
        classPickerTarget = annotation;
        ClassPickerFilter = string.Empty;
        IsClassPickerOpen = true;
    }

    partial void OnClassPickerFilterChanged(string value) => ClassPickerItems.Refresh();

    partial void OnIsClassPickerOpenChanged(bool value)
    {
        if (!value) classPickerTarget = null; // closed without a pick: the shape keeps the class it was drawn with
    }

    [RelayCommand]
    private void AssignPickedClass(LabelClass? picked)
    {
        if (picked is not null && classPickerTarget is { } target && Document.Annotations.Contains(target))
        {
            target.Label = picked.Name;
            target.Color = picked.ColorHex;
            Document.IsDirty = true;
            Redraw();
            Labels.RefreshCounts(Document.Annotations);
            UpdateTitle();
        }
        IsClassPickerOpen = false;
    }
}
