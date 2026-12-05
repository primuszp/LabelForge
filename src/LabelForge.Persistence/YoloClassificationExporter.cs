using LabelForge.Core;

namespace LabelForge.Persistence;

/// <summary>YOLO classification layout: one folder per image-level tag, holding a copy of each image with that tag.</summary>
public sealed class YoloClassificationExporter
{
    public async Task<int> ExportAsync(IEnumerable<ImageDocument> documents, string outputFolder, CancellationToken cancellationToken = default)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var copies = 0;
        foreach (var document in documents)
        {
            if (document.Image is not { } image) continue;
            foreach (var tag in document.Tags)
            {
                var folder = Path.Combine(outputFolder, new string(tag.Select(c => invalid.Contains(c) ? '_' : c).ToArray()));
                Directory.CreateDirectory(folder);
                await using var source = File.OpenRead(image.FilePath);
                await using var target = File.Create(Path.Combine(folder, Path.GetFileName(image.FilePath)));
                await source.CopyToAsync(target, cancellationToken);
                copies++;
            }
        }
        return copies;
    }
}
