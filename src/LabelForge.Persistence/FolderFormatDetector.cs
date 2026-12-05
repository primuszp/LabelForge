namespace LabelForge.Persistence;

/// <summary>An annotation format found in a folder; <see cref="DatasetFile"/> is set for COCO (the JSON path).</summary>
public sealed record DetectedFormat(string Id, string DisplayName, string? DatasetFile = null);

/// <summary>Finds which annotation formats a folder holds, most specific first: COCO, YOLO, HAWKwood, LabelMe.</summary>
public static class FolderFormatDetector
{
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".webp"];
    private const int SniffBytes = 64 * 1024;
    private const int LabelMeSampleSize = 200;

    public static IReadOnlyList<DetectedFormat> Detect(string folder, AnnotationStorePluginRegistry registry)
    {
        var found = new List<DetectedFormat>();
        if (FindCocoFile(folder) is { } coco) found.Add(new DetectedFormat("coco", "COCO", coco));
        foreach (var id in new[] { "yolo", "hawkwood" })
        {
            if (registry.FindById(id) is { } plugin && plugin.CanHandleDataset(folder)) found.Add(new DetectedFormat(id, plugin.DisplayName));
        }
        if (HasLabelMeSidecars(folder) && registry.FindById("labelme") is { } labelMe) found.Add(new DetectedFormat("labelme", labelMe.DisplayName));
        return found;
    }

    private static string? FindCocoFile(string folder)
    {
        foreach (var directory in new[] { folder, Path.Combine(folder, "annotations") })
        {
            if (!Directory.Exists(directory)) continue;
            var candidates = Directory.EnumerateFiles(directory, "*.json")
                .Where(f => Path.GetFileName(f) is var name
                    && (name.Equals("annotations.json", StringComparison.OrdinalIgnoreCase) || name.StartsWith("instances_", StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.OrdinalIgnoreCase);
            foreach (var file in candidates)
            {
                var head = ReadHead(file);
                if (head.Contains("\"images\"") && head.Contains("\"annotations\"")) return file;
            }
        }
        return null;
    }

    private static bool HasLabelMeSidecars(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Take(LabelMeSampleSize)
            .Select(image => Path.ChangeExtension(image, ".json"))
            .Any(json => File.Exists(json) && ReadHead(json).Contains("\"shapes\""));

    private static string ReadHead(string path)
    {
        try
        {
            using var reader = new StreamReader(path);
            var buffer = new char[SniffBytes];
            return new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }
}
