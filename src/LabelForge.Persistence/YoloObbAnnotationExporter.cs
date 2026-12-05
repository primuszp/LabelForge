using LabelForge.Core;

namespace LabelForge.Persistence;

/// <summary>
/// YOLO-OBB: one .txt per image, "class x1 y1 x2 y2 x3 y3 x4 y4" with normalised corners.
/// Rotated boxes and axis-aligned rectangles are written; other shapes have no OBB meaning and are skipped.
/// </summary>
public sealed class YoloObbAnnotationExporter : IAnnotationExporter
{
    public async Task<string> ExportAsync(ImageDocument document, string outputFolder,
        IReadOnlyList<string> orderedLabels, CancellationToken cancellationToken = default)
    {
        var image = document.Image ?? throw new InvalidOperationException("No image loaded.");
        var lines = new List<string>();
        foreach (var annotation in document.Annotations.Where(a => a.IsVisible && a.Shape is RotatedRectangleShape or RectangleShape))
        {
            var classId = orderedLabels.ToList().IndexOf(annotation.Label);
            if (classId < 0) continue;
            var coords = annotation.Shape.Points.Select(p => FormattableString.Invariant($"{p.X / image.Width:F6} {p.Y / image.Height:F6}"));
            lines.Add($"{classId} {string.Join(' ', coords)}");
        }

        var outputPath = Path.Combine(outputFolder, Path.GetFileNameWithoutExtension(image.FilePath) + ".txt");
        await File.WriteAllLinesAsync(outputPath, lines, cancellationToken);
        return outputPath;
    }
}
