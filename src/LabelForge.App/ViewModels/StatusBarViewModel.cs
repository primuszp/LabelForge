using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using LabelForge.Tools;

namespace LabelForge.App.ViewModels;

public sealed partial class StatusBarViewModel : ObservableObject
{
    [ObservableProperty] private string toolText = string.Empty;
    [ObservableProperty] private string cursorText = string.Empty;
    [ObservableProperty] private string countText = string.Empty;
    /// <summary>Set while a background save has failed; null hides the error and its retry button.</summary>
    [ObservableProperty] private string? saveErrorText;
    [ObservableProperty] private bool hasFallbackFile;
    /// <summary>The canvas's live tool hint (next keypoint, brush size, why a click did nothing).</summary>
    [ObservableProperty] private string hintText = string.Empty;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ZoomText))] private double zoom = 1;

    public string ZoomText => $"{Zoom * 100:F0}%";

    public void SetTool(AnnotationTool tool)
    {
        var (icon, key) = tool switch
        {
            AnnotationTool.Select => ("●", "Tool.Select"),
            AnnotationTool.Rectangle => ("▭", "Tool.Rectangle"),
            AnnotationTool.Circle => ("○", "Tool.Ellipse"),
            AnnotationTool.Polygon => ("⬡", "Tool.Polygon"),
            AnnotationTool.FreehandPolygon => ("✎", "Tool.FreehandPolygon"),
            AnnotationTool.Polyline => ("⌇", "Tool.Polyline"),
            AnnotationTool.Point => ("·", "Tool.Point"),
            AnnotationTool.RotatedRectangle => ("◇", "Tool.RotatedRectangle"),
            AnnotationTool.Keypoints => ("✣", "Tool.Keypoints"),
            AnnotationTool.Brush => ("🖌", "Tool.Brush"),
            AnnotationTool.Eraser => ("⌫", "Tool.Eraser"),
            _ => (string.Empty, string.Empty)
        };
        ToolText = $"{icon} {Localize(key, tool.ToString())}".Trim();
    }

    public void SetCursor(double x, double y) => CursorText = $"X: {x:F0}  Y: {y:F0}";

    public void SetAnnotationCount(int count) =>
        CountText = count == 0 ? string.Empty : $"{count} {Localize("Status.AnnotationCount", "annotations")}";

    private static string Localize(string key, string fallback) =>
        Application.Current?.TryFindResource(key)?.ToString() ?? fallback;
}
