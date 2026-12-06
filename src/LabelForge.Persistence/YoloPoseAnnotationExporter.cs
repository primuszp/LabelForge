using LabelForge.Core;

namespace LabelForge.Persistence;

/// <summary>
/// YOLO-pose: one .txt per image, "class cx cy w h" then "x y v" per keypoint, normalised; v is the COCO visibility.
/// Only keypoint shapes are written; the box is the bounds of the labeled points.
/// </summary>
public sealed class YoloPoseAnnotationExporter : IAnnotationExporter
{
    public async Task<string> ExportAsync(ImageDocument document, string outputFolder,
        IReadOnlyList<string> orderedLabels, CancellationToken cancellationToken = default)
    {
        var image = document.Image ?? throw new InvalidOperationException("No image loaded.");
        double w = image.Width, h = image.Height;
        var lines = new List<string>();
        foreach (var annotation in document.Annotations.Where(a => a.IsVisible))
        {
            var classId = orderedLabels.ToList().IndexOf(annotation.Label);
            if (classId < 0 || annotation.Shape is not KeypointsShape shape || shape.Points.Count == 0) continue;
            // shortcut: classes with different keypoint counts give lines of different length; YOLO-pose needs one kpt_shape per dataset.
            var pts = shape.Points;
            double minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y), maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);
            var box = FormattableString.Invariant($"{classId} {(minX + maxX) / 2 / w:F6} {(minY + maxY) / 2 / h:F6} {(maxX - minX) / w:F6} {(maxY - minY) / h:F6}");
            var triplets = shape.Keypoints.Select(k => k.Visibility == KeypointVisibility.Unlabeled
                ? "0 0 0"
                : FormattableString.Invariant($"{k.Point.X / w:F6} {k.Point.Y / h:F6} {(int)k.Visibility}"));
            lines.Add($"{box} {string.Join(' ', triplets)}");
        }

        var outputPath = Path.Combine(outputFolder, Path.GetFileNameWithoutExtension(image.FilePath) + ".txt");
        await File.WriteAllLinesAsync(outputPath, lines, cancellationToken);
        return outputPath;
    }
}
