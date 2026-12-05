using CommunityToolkit.Mvvm.ComponentModel;
using LabelForge.Core;

namespace LabelForge.App.ViewModels;

public sealed partial class ReviewViewModel : ObservableObject
{
    private ImageDocument? document;
    private bool loading;

    public AnnotationWorkflowStatus[] Statuses { get; } = Enum.GetValues<AnnotationWorkflowStatus>();
    public DatasetSplit[] Splits { get; } = Enum.GetValues<DatasetSplit>();
    public ImageQualityStatus[] Qualities { get; } = Enum.GetValues<ImageQualityStatus>();

    [ObservableProperty] private AnnotationWorkflowStatus status;
    [ObservableProperty] private DatasetSplit split;
    [ObservableProperty] private ImageQualityStatus quality;
    [ObservableProperty] private string reviewer = Environment.UserName;

    /// <summary>Raised after a user edit was written into the document.</summary>
    public event EventHandler? Changed;

    public void Load(ImageDocument doc)
    {
        document = doc;
        loading = true;
        Status = doc.WorkflowStatus;
        Split = doc.Split;
        Quality = doc.QualityStatus;
        Reviewer = doc.Reviewer ?? Environment.UserName;
        loading = false;
    }

    partial void OnStatusChanged(AnnotationWorkflowStatus value) => Apply();
    partial void OnSplitChanged(DatasetSplit value) => Apply();
    partial void OnQualityChanged(ImageQualityStatus value) => Apply();
    partial void OnReviewerChanged(string value) => Apply();

    private void Apply()
    {
        if (loading || document is null) return;
        document.WorkflowStatus = Status;
        document.Split = Split;
        document.QualityStatus = Quality;
        document.Reviewer = Reviewer.Trim();
        document.ReviewedAt = DateTimeOffset.UtcNow;
        foreach (var annotation in document.Annotations)
        {
            annotation.WorkflowStatus = document.WorkflowStatus;
            annotation.Reviewer = document.Reviewer;
            annotation.ReviewedAt = document.ReviewedAt;
        }
        document.IsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
