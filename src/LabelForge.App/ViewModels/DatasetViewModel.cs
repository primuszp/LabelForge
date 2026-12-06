using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.Input;
using LabelForge.Persistence;
using LabelForge.Core;

namespace LabelForge.App.ViewModels;

public sealed class ResettableObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        Items.Clear();
        foreach (var item in items) Items.Add(item);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

public sealed class DatasetImageEntry : INotifyPropertyChanged
{
    private bool hasAnnotations;
    private bool isUnsaved;

    public string FilePath { get; init; } = string.Empty;
    public long ImageId { get; init; }
    public AnnotationWorkflowStatus WorkflowStatus { get; set; }
    public DatasetSplit Split { get; set; }
    public ImageQualityStatus QualityStatus { get; set; } = ImageQualityStatus.Usable;
    public string TaskName { get; init; } = "Képek";
    public string FileName => Path.GetFileName(FilePath);

    public bool HasAnnotations
    {
        get => hasAnnotations;
        set { hasAnnotations = value; OnPropertyChanged(); }
    }

    /// <summary>Edited, but its background save has not succeeded yet.</summary>
    public bool IsUnsaved
    {
        get => isUnsaved;
        set { isUnsaved = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed record StatusFilterOption(string DisplayName, AnnotationWorkflowStatus? Status);

public enum ProgressFilter { All, Unlabeled, Labeled, Reviewed, Unsaved }

public sealed record ProgressFilterOption(string DisplayName, ProgressFilter Value);

public sealed class DatasetViewModel : INotifyPropertyChanged
{
    private readonly string AllMonths = Localize("Filter.AllMonths", "All months");
    private string searchText = string.Empty;
    private string? selectedMonth;
    private StatusFilterOption selectedStatusFilter;
    private CancellationTokenSource? filterDelay;

    public DatasetViewModel()
    {
        StatusFilters =
        [
            new(Localize("Filter.AllStatuses", "All statuses"), null), new(Localize("Filter.Pending", "Pending"), AnnotationWorkflowStatus.Pending),
            new(Localize("Filter.AiGenerated", "AI suggestion"), AnnotationWorkflowStatus.AiGenerated), new(Localize("Filter.Reviewed", "Reviewed"), AnnotationWorkflowStatus.Reviewed),
            new(Localize("Filter.Approved", "Approved"), AnnotationWorkflowStatus.Approved), new(Localize("Filter.Rejected", "Rejected"), AnnotationWorkflowStatus.Rejected)
        ];
        selectedStatusFilter = StatusFilters[0];
        ProgressFilters =
        [
            new(Localize("Progress.All", "All"), ProgressFilter.All),
            new(Localize("Progress.Unlabeled", "Unlabeled"), ProgressFilter.Unlabeled),
            new(Localize("Progress.Labeled", "Labeled"), ProgressFilter.Labeled),
            new(Localize("Progress.Reviewed", "Reviewed"), ProgressFilter.Reviewed),
            new(Localize("Progress.Unsaved", "Unsaved"), ProgressFilter.Unsaved)
        ];
        PreviousCommand = new RelayCommand(NavigatePrev, () => HasPrevious);
        NextCommand = new RelayCommand(NavigateNext, () => HasNext);
        NextUnlabeledCommand = new RelayCommand(NavigateNextUnlabeled);
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync, () => CanLoadMore && !IsLoading);
        Images.CollectionChanged += (_, _) =>
        {
            currentIndex = selectedImage is null ? -1 : Images.IndexOf(selectedImage); // a refilter keeps the selection
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(PositionText));
            RefreshNavigation();
        };
    }

    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }
    public IRelayCommand NextUnlabeledCommand { get; }
    public IAsyncRelayCommand LoadMoreCommand { get; }
    public IReadOnlyList<StatusFilterOption> StatusFilters { get; }
    public bool IsEmpty => Images.Count == 0;
    public IReadOnlyList<ProgressFilterOption> ProgressFilters { get; }

    // ── Progress (whole folder, independent of the filter) ──

    /// <summary>Every image of a folder or full dataset; empty for paged (indexed) datasets, where Images is all we have.</summary>
    private readonly List<DatasetImageEntry> allEntries = [];
    private ProgressFilter progressFilter;

    private (int Total, int Labeled, int Reviewed)? indexCounts; // paged dataset: counted by the index, not the loaded pages

    private IReadOnlyList<DatasetImageEntry> CountSource => allEntries.Count > 0 ? allEntries : Images;
    public int TotalCount => indexCounts?.Total ?? CountSource.Count;
    public int LabeledCount => indexCounts?.Labeled ?? CountSource.Count(e => e.HasAnnotations);
    public int ReviewedCount => indexCounts?.Reviewed ?? CountSource.Count(IsReviewed);
    public string SummaryText => string.Format(Localize("Progress.Summary", "{0} / {1} labeled · {2} reviewed"),
        LabeledCount, TotalCount, ReviewedCount);

    /// <summary>Shows only matching images; the current image stays until the user navigates away from it.</summary>
    public ProgressFilter ProgressFilter
    {
        get => progressFilter;
        set
        {
            if (progressFilter == value) return;
            progressFilter = value;
            OnPropertyChanged();
            ApplyProgressFilter();
        }
    }

    public void RefreshProgress()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(LabeledCount));
        OnPropertyChanged(nameof(ReviewedCount));
        OnPropertyChanged(nameof(SummaryText));
    }

    public void SetUnsaved(string imagePath, bool value)
    {
        if (FindEntry(imagePath) is { } entry) entry.IsUnsaved = value;
    }

    public void UpdateWorkflowStatus(string imagePath, AnnotationWorkflowStatus status)
    {
        if (FindEntry(imagePath) is not { } entry) return;
        entry.WorkflowStatus = status;
        RefreshProgress();
    }

    private static bool IsReviewed(DatasetImageEntry e) => e.WorkflowStatus is AnnotationWorkflowStatus.Reviewed or AnnotationWorkflowStatus.Approved;

    private bool Matches(DatasetImageEntry e) => progressFilter switch
    {
        ProgressFilter.Unlabeled => !e.HasAnnotations,
        ProgressFilter.Labeled => e.HasAnnotations,
        ProgressFilter.Reviewed => IsReviewed(e),
        ProgressFilter.Unsaved => e.IsUnsaved,
        _ => true
    };

    /// <summary>The filtered list, always including <paramref name="keep"/> so the image being worked on never vanishes.</summary>
    private List<DatasetImageEntry> Filtered(DatasetImageEntry? keep) =>
        allEntries.Where(e => ReferenceEquals(e, keep) || Matches(e)).ToList();

    private void ApplyProgressFilter()
    {
        if (allEntries.Count == 0) return;
        var current = SelectedImage;
        Images.ReplaceAll(allEntries.Where(Matches));
        if (current is not null && Images.Contains(current)) OnPropertyChanged(nameof(PositionText));
        else if (Images.Count > 0) NavigateTo(0);
        else SelectedImage = null;
    }

    /// <summary>Replaces the whole entry list (folder or full dataset) and shows it through the current filter.</summary>
    private void SetEntries(IEnumerable<DatasetImageEntry> entries)
    {
        allEntries.Clear();
        allEntries.AddRange(entries);
        Images.ReplaceAll(allEntries.Where(Matches));
        RefreshProgress();
    }

    private DatasetImageEntry? FindEntry(string imagePath) =>
        CountSource.FirstOrDefault(e => string.Equals(e.FilePath, imagePath, StringComparison.OrdinalIgnoreCase));

    /// <summary>Subfolder relative to the dataset root; images in the root share one group.</summary>
    private static string GroupFor(string root, string file, string rootGroup)
    {
        var relative = Path.GetRelativePath(root, Path.GetDirectoryName(file)!);
        return relative == "." ? rootGroup : relative;
    }

    private static string Localize(string key, string fallback) =>
        System.Windows.Application.Current?.TryFindResource(key)?.ToString() ?? fallback;

    public string SearchText
    {
        get => searchText;
        set { searchText = value; OnPropertyChanged(); ScheduleFilter(); }
    }

    public string? SelectedMonth
    {
        get => selectedMonth;
        set { selectedMonth = value; OnPropertyChanged(); ScheduleFilter(); }
    }

    public StatusFilterOption SelectedStatusFilter
    {
        get => selectedStatusFilter;
        set { selectedStatusFilter = value; OnPropertyChanged(); ScheduleFilter(); }
    }

    private async void ScheduleFilter()
    {
        if (!IsIndexed) return;
        filterDelay?.Cancel();
        filterDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(250, filterDelay.Token);
            var month = SelectedMonth == AllMonths ? null : SelectedMonth;
            await ApplyFilterAsync(new DatasetIndexFilter(SearchText, month, SelectedStatusFilter.Status));
        }
        catch (OperationCanceledException) { }
    }

    private void RefreshNavigation()
    {
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private DatasetImageEntry? selectedImage;
    private int currentIndex = -1;
    private string? folderPath;
    private Func<string, bool>? hasAnnotations;
    private DatasetIndex? index;
    private DatasetIndexFilter filter = new();
    private int loadedCount;
    private const int PageSize = 500;
    private bool canLoadMore;
    private bool isLoading;

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Raised when the selection moves to another image (list click, prev/next, first load).</summary>
    public event EventHandler<DatasetImageEntry>? ImageNavigated;

    public ResettableObservableCollection<DatasetImageEntry> Images { get; } = [];
    public ObservableCollection<string> Months { get; } = [];
    public bool IsIndexed => index is not null;
    public bool CanLoadMore { get => canLoadMore; private set { canLoadMore = value; OnPropertyChanged(); LoadMoreCommand.NotifyCanExecuteChanged(); } }
    public bool IsLoading { get => isLoading; private set { isLoading = value; OnPropertyChanged(); LoadMoreCommand.NotifyCanExecuteChanged(); } }

    public DatasetImageEntry? SelectedImage
    {
        get => selectedImage;
        set
        {
            if (ReferenceEquals(selectedImage, value)) return;
            selectedImage = value;
            currentIndex = value is null ? -1 : Images.IndexOf(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(PositionText));
            OnPropertyChanged(nameof(HasPrevious));
            OnPropertyChanged(nameof(HasNext));
            RefreshNavigation();
            if (value is not null) ImageNavigated?.Invoke(this, value);
        }
    }

    public string? FolderPath
    {
        get => folderPath;
        private set { folderPath = value; OnPropertyChanged(); }
    }

    public string PositionText => Images.Count == 0 ? "—"
        : currentIndex < 0 ? $"? / {Images.Count}"
        : $"{currentIndex + 1} / {Images.Count}";

    public bool HasPrevious => currentIndex > 0;
    public bool HasNext => currentIndex >= 0 && currentIndex < Images.Count - 1;

    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".webp"];

    public void LoadFolder(string path, Func<string, bool>? annotationProbe = null)
    {
        FolderPath = path;
        hasAnnotations = annotationProbe;
        SelectedImage = null;
        DetachIndex();

        var rootGroup = Localize("Dataset.RootGroup", "(root)");
        SetEntries(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
            .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(file => new DatasetImageEntry
            {
                FilePath = file,
                TaskName = GroupFor(path, file, rootGroup),
                HasAnnotations = HasAnnotationSidecar(file)
            }));

        if (Images.Count > 0)
        {
            NavigateTo(0);
        }

        OnPropertyChanged(nameof(PositionText));
    }

    public void NavigatePrev()
    {
        if (HasPrevious)
        {
            NavigateTo(currentIndex - 1);
        }
    }

    public void NavigateNext()
    {
        if (HasNext)
        {
            NavigateTo(currentIndex + 1);
        }
    }

    /// <summary>Paths around the current image in browser order, closest first, the current one excluded.</summary>
    public IReadOnlyList<string> GetNeighbourPaths(int radius)
    {
        var result = new List<string>();
        if (currentIndex < 0) return result;
        for (var distance = 1; distance <= radius; distance++)
        {
            if (currentIndex + distance < Images.Count) result.Add(Images[currentIndex + distance].FilePath);
            if (currentIndex - distance >= 0) result.Add(Images[currentIndex - distance].FilePath);
        }
        return result;
    }

    /// <summary>Jumps to the first loaded image after the current one that has no annotations; stays put if none.</summary>
    public void NavigateNextUnlabeled()
    {
        for (var i = currentIndex + 1; i < Images.Count; i++)
        {
            if (Images[i].HasAnnotations) continue;
            NavigateTo(i);
            return;
        }
    }

    public void RefreshAnnotationState(string imagePath)
    {
        if (FindEntry(imagePath) is { } entry)
        {
            entry.HasAnnotations = HasAnnotationSidecar(imagePath);
            RefreshProgress();
        }
    }

    public async Task LoadFolderAsync(string path, IAnnotationStorePlugin plugin, IProgress<int>? progress = null)
    {
        FolderPath = path;
        hasAnnotations = p => plugin.HasAnnotations(p) || FallbackSidecar.Exists(p);
        SelectedImage = null;
        DetachIndex();
        var rootGroup = Localize("Dataset.RootGroup", "(root)"); // resources are UI-thread only
        var entries = await Task.Run(() =>
        {
            var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Where(plugin.IsDatasetImage)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var result = new DatasetImageEntry[files.Length];
            for (var i = 0; i < files.Length; i++)
            {
                var group = plugin.GetDatasetGroup(path, files[i]);
                result[i] = new DatasetImageEntry
                {
                    FilePath = files[i],
                    TaskName = group?.Task ?? GroupFor(path, files[i], rootGroup),
                    HasAnnotations = plugin.HasAnnotations(files[i]) || FallbackSidecar.Exists(files[i])
                };
                if (i % 50 == 0 || i == files.Length - 1)
                    progress?.Report((i + 1) * 100 / Math.Max(1, files.Length));
            }
            return result;
        });
        SetEntries(entries);
        if (Images.Count > 0) NavigateTo(0);
        OnPropertyChanged(nameof(PositionText));
    }

    public void LoadDataset(string datasetPath, IEnumerable<DatasetImageEntry> entries)
    {
        FolderPath = Path.GetDirectoryName(datasetPath);
        hasAnnotations = null;
        SelectedImage = null;
        DetachIndex();
        SetEntries(entries);
        if (Images.Count > 0) NavigateTo(0);
        OnPropertyChanged(nameof(PositionText));
    }

    public async Task LoadIndexedDatasetAsync(string datasetPath, DatasetIndex datasetIndex)
    {
        FolderPath = Path.GetDirectoryName(datasetPath);
        index = datasetIndex;
        hasAnnotations = null;
        allEntries.Clear(); // paged: the progress filter is hidden, counts come from the index
        indexCounts = await datasetIndex.CountAsync();
        Months.Clear();
        Months.Add(AllMonths);
        foreach (var month in await index.GetMonthsAsync()) Months.Add(month);
        await ApplyFilterAsync(new DatasetIndexFilter());
        OnPropertyChanged(nameof(IsIndexed));
    }

    public async Task ApplyFilterAsync(DatasetIndexFilter newFilter)
    {
        if (index is null) return;
        filter = newFilter;
        loadedCount = 0;
        Images.ReplaceAll([]);
        SelectedImage = null;
        await LoadMoreAsync();
    }

    public async Task LoadMoreAsync()
    {
        if (index is null || IsLoading) return;
        IsLoading = true;
        try
        {
            var page = await index.QueryAsync(filter, loadedCount, PageSize);
            foreach (var image in page)
                Images.Add(new DatasetImageEntry
                {
                    ImageId = image.ImageId,
                    FilePath = image.FilePath,
                    TaskName = image.Month,
                    HasAnnotations = image.HasAnnotations,
                    WorkflowStatus = image.Status,
                    Split = image.Split,
                    QualityStatus = image.Quality
                });
            loadedCount += page.Count;
            CanLoadMore = page.Count == PageSize;
            if (SelectedImage is null && Images.Count > 0) NavigateTo(0);
            OnPropertyChanged(nameof(PositionText));
            RefreshProgress();
        }
        finally { IsLoading = false; }
    }

    // A plain folder replaces an indexed dataset: its (disposed) index must not serve filters any more.
    private void DetachIndex()
    {
        index = null;
        indexCounts = null;
        CanLoadMore = false;
        OnPropertyChanged(nameof(IsIndexed));
    }

    private bool HasAnnotationSidecar(string imagePath)
    {
        if (FallbackSidecar.Exists(imagePath)) return true;
        if (hasAnnotations is not null)
        {
            return hasAnnotations(imagePath);
        }

        if (File.Exists(Path.ChangeExtension(imagePath, ".json")))
        {
            return true;
        }

        var directory = Path.GetDirectoryName(imagePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return false;
        }

        var fileName = Path.GetFileName(imagePath);
        return File.Exists(Path.Combine(directory, $"woodlogs_{fileName}.txt"))
            || File.Exists(Path.Combine(directory, $"antiwoodlogs_{fileName}.txt"));
    }

    private void NavigateTo(int index)
    {
        if (index < 0 || index >= Images.Count)
        {
            return;
        }

        var target = Images[index];
        // Leaving an image is when it may drop out of the filter (e.g. it just got labelled under "Unlabeled").
        if (progressFilter != ProgressFilter.All && allEntries.Count > 0)
        {
            var filtered = Filtered(target);
            var keep = filtered.ToHashSet();
            var leaving = Images.Where(e => !keep.Contains(e)).ToList();
            // Usually only the image just left drops out: remove it alone, so the grouped list keeps its expanded groups.
            if (Images.Count - leaving.Count == filtered.Count) foreach (var entry in leaving) Images.Remove(entry);
            else Images.ReplaceAll(filtered);
        }
        SelectedImage = target;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
