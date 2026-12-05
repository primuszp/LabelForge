using System.Globalization;
using System.Text.RegularExpressions;
using LabelForge.Core;

namespace LabelForge.Persistence;

/// <summary>
/// YOLO detect/seg labels read and saved in place: one .txt per image (images/… ↔ labels/…, or next to the image).
/// Class indices are stable: the class list (classes.txt or data.yaml names) only ever grows at the end.
/// </summary>
// Other shapes are written as their bounding box; CanStore says so and the app keeps the full document in a FallbackSidecar.
public sealed partial class YoloAnnotationStore : IAnnotationStorePlugin
{
    private static readonly string[] ClassFileNames = ["classes.txt", "data.yaml", "dataset.yaml"];
    private const int MaxParentLevels = 4;

    private readonly object gate = new();
    private readonly Dictionary<string, ClassSource> sourceByDirectory = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ClassSource> sourceByFile = new(StringComparer.OrdinalIgnoreCase);

    public string Id => "yolo";
    public string DisplayName => "YOLO (detect/seg)";
    public string Description => "Képenkénti .txt címkék (labels/ mappa vagy a kép mellett), classes.txt vagy data.yaml osztálylistával.";

    public bool CanHandleDataset(string folderPath) =>
        Directory.Exists(Path.Combine(folderPath, "labels"))
        || ClassFileNames.Any(name => File.Exists(Path.Combine(folderPath, name)));

    public bool HasAnnotations(string imagePath) => FindLabelPath(imagePath) is not null;

    public bool CanStore(ImageDocument document) =>
        document.Tags.Count == 0 && document.Annotations.All(a => a.Shape is RectangleShape or PolygonShape { Vertices.Count: >= 3 });

    /// <summary>The existing label file of an image, or null.</summary>
    public string? FindLabelPath(string imagePath)
    {
        var path = LabelPathFor(imagePath);
        return File.Exists(path) ? path : null;
    }

    private const int MaxPlaceholderClassId = 9999;

    /// <summary>Forgets cached class lists so edits made outside the app are picked up on the next open.</summary>
    public void ClearCache()
    {
        lock (gate)
        {
            sourceByDirectory.Clear();
            sourceByFile.Clear();
        }
    }

    public IReadOnlyList<string> GetClassNames(string imagePath)
    {
        var source = GetSource(imagePath);
        lock (gate) return source.Names.ToList();
    }

    public async Task<ImageDocument?> LoadAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        var labelPath = FindLabelPath(imagePath);
        if (labelPath is null) return null;

        var (width, height) = ReadImageSize(imagePath);
        var lines = await File.ReadAllLinesAsync(labelPath, cancellationToken);
        var names = NamesCovering(GetSource(imagePath), lines);
        var document = new ImageDocument { Image = new ImageInfo(imagePath, width, height), AnnotationFilePath = labelPath };
        foreach (var line in lines)
        {
            if (ParseLine(line, names, width, height) is { } annotation) document.Annotations.Add(annotation);
        }
        return document;
    }

    /// <summary>
    /// The class list, padded with "class_N" placeholders for ids the class file does not name,
    /// so such lines load and save back with their original index instead of being dropped.
    /// </summary>
    private List<string> NamesCovering(ClassSource source, IEnumerable<string> lines)
    {
        var maxId = -1;
        foreach (var line in lines)
        {
            var first = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id <= MaxPlaceholderClassId)
                maxId = Math.Max(maxId, id);
        }
        lock (gate)
        {
            for (var i = source.Names.Count; i <= maxId; i++) source.Names.Add($"class_{i}");
            return source.Names.ToList();
        }
    }

    public async Task SaveAsync(ImageDocument document, CancellationToken cancellationToken = default)
    {
        var image = document.Image ?? throw new InvalidOperationException("No image is loaded.");
        var source = GetSource(image.FilePath);
        var lines = new List<string>();
        bool classesChanged;
        lock (gate)
        {
            var before = source.Names.Count;
            foreach (var annotation in document.Annotations)
            {
                var label = annotation.Label.Trim();
                var index = source.Names.FindIndex(n => string.Equals(n, label, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    source.Names.Add(label); // appended only: existing indices never move
                    index = source.Names.Count - 1;
                }
                lines.Add(FormatLine(index, annotation.Shape, image.Width, image.Height));
            }
            classesChanged = source.Names.Count != before;
        }

        if (classesChanged) WriteClassSource(source, image.FilePath);

        var labelPath = LabelPathFor(image.FilePath);
        Directory.CreateDirectory(Path.GetDirectoryName(labelPath)!);
        await File.WriteAllLinesAsync(labelPath, lines, cancellationToken);
        document.AnnotationFilePath = labelPath;
        document.IsDirty = false;
    }

    // ── Paths ──

    /// <summary>Replaces the last "images" folder with "labels"; without one, the .txt sits next to the image.</summary>
    private static string LabelPathFor(string imagePath)
    {
        var full = Path.GetFullPath(imagePath);
        var segments = full.Split(Path.DirectorySeparatorChar);
        for (var i = segments.Length - 2; i >= 0; i--)
        {
            if (!string.Equals(segments[i], "images", StringComparison.OrdinalIgnoreCase)) continue;
            segments[i] = "labels";
            return Path.ChangeExtension(string.Join(Path.DirectorySeparatorChar, segments), ".txt");
        }
        var labelsDir = Path.Combine(Path.GetDirectoryName(full)!, "labels");
        return Directory.Exists(labelsDir)
            ? Path.Combine(labelsDir, Path.GetFileNameWithoutExtension(full) + ".txt")
            : Path.ChangeExtension(full, ".txt");
    }

    /// <summary>Where a new classes.txt goes: the dataset root above "images", or the image's folder.</summary>
    private static string DefaultClassesPath(string imagePath)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(imagePath))!);
        for (var d = directory; d is not null; d = d.Parent)
        {
            if (string.Equals(d.Name, "images", StringComparison.OrdinalIgnoreCase) && d.Parent is not null)
                return Path.Combine(d.Parent.FullName, "classes.txt");
        }
        return Path.Combine(directory.FullName, "classes.txt");
    }

    // ── Class list ──

    private sealed class ClassSource
    {
        public string? FilePath { get; set; }
        public List<string> Names { get; } = [];
    }

    private ClassSource GetSource(string imagePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(imagePath))!;
        lock (gate)
        {
            if (sourceByDirectory.TryGetValue(directory, out var cached)) return cached;

            var file = FindClassFile(directory);
            // Without a class file, every folder that would create the same classes.txt shares one list.
            var key = file ?? DefaultClassesPath(imagePath);
            if (!sourceByFile.TryGetValue(key, out var source))
            {
                source = new ClassSource { FilePath = key };
                if (file is not null) source.Names.AddRange(ReadClassFile(file));
                sourceByFile[key] = source;
            }
            sourceByDirectory[directory] = source;
            return source;
        }
    }

    private static string? FindClassFile(string directory)
    {
        var current = new DirectoryInfo(directory);
        for (var level = 0; current is not null && level <= MaxParentLevels; level++, current = current.Parent)
        {
            foreach (var name in ClassFileNames)
            {
                var candidate = Path.Combine(current.FullName, name);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static List<string> ReadClassFile(string path) =>
        path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
            ? File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToList()
            : ParseYamlNames(File.ReadAllLines(path));

    private void WriteClassSource(ClassSource source, string imagePath)
    {
        List<string> names;
        lock (gate)
        {
            source.FilePath ??= DefaultClassesPath(imagePath);
            sourceByFile[source.FilePath] = source;
            names = source.Names.ToList();
        }

        if (source.FilePath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            File.WriteAllLines(source.FilePath, names);
        else
            File.WriteAllLines(source.FilePath, ReplaceYamlNames(File.ReadAllLines(source.FilePath), names));
    }

    /// <summary>Reads data.yaml "names" as a block list (- a), a map (0: a) or inline ([a, b] / {0: a}).</summary>
    internal static List<string> ParseYamlNames(IReadOnlyList<string> lines)
    {
        var start = FindNamesLine(lines);
        if (start < 0) return [];

        var inline = lines[start][(lines[start].IndexOf(':') + 1)..].Trim();
        if (inline.Length > 0)
        {
            return inline.Trim('[', ']', '{', '}')
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(item => Unquote(item.Contains(':') ? item[(item.IndexOf(':') + 1)..] : item))
                .Where(name => name.Length > 0)
                .ToList();
        }

        var listItems = new List<string>();
        var mapItems = new SortedDictionary<int, string>();
        for (var i = start + 1; i < lines.Count && IsBlockLine(lines[i]); i++)
        {
            var item = lines[i].Trim();
            if (item.Length == 0 || item.StartsWith('#')) continue;
            if (item.StartsWith('-')) listItems.Add(Unquote(item[1..]));
            else if (MapItem().Match(item) is { Success: true } m)
                mapItems[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)] = Unquote(m.Groups[2].Value);
        }
        return listItems.Count > 0 ? listItems : mapItems.Values.ToList();
    }

    /// <summary>Rewrites only the names block (as a map), leaving every other key untouched.</summary>
    internal static List<string> ReplaceYamlNames(IReadOnlyList<string> lines, IReadOnlyList<string> names)
    {
        var block = names.Select((name, i) => $"  {i}: {name}").Prepend("names:").ToList();
        var start = FindNamesLine(lines);
        if (start < 0) return [.. lines, .. block];

        var end = start + 1;
        while (end < lines.Count && IsBlockLine(lines[end])) end++;
        return [.. lines.Take(start), .. block, .. lines.Skip(end)];
    }

    private static int FindNamesLine(IReadOnlyList<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].StartsWith("names:", StringComparison.Ordinal)) return i;
        return -1;
    }

    private static bool IsBlockLine(string line) => line.Length == 0 || char.IsWhiteSpace(line[0]) || line.StartsWith('-');

    private static string Unquote(string value) => value.Trim().Trim('\'', '"').Trim();

    [GeneratedRegex(@"^(\d+)\s*:\s*(.+)$")]
    private static partial Regex MapItem();

    // ── Lines ──

    private static Annotation? ParseLine(string line, IReadOnlyList<string> names, int width, int height)
    {
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5) return null;
        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var classId)
            || classId < 0 || classId >= names.Count) return null;

        var values = new double[parts.Length - 1];
        for (var i = 0; i < values.Length; i++)
            if (!double.TryParse(parts[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;

        AnnotationShape shape;
        if (values.Length == 4)
        {
            var (w, h) = (values[2] * width, values[3] * height);
            shape = new RectangleShape { X = values[0] * width - w / 2, Y = values[1] * height - h / 2, Width = w, Height = h };
        }
        else if (values.Length >= 6 && values.Length % 2 == 0)
        {
            var polygon = new PolygonShape();
            for (var i = 0; i < values.Length; i += 2) polygon.Vertices.Add(new Point2D(values[i] * width, values[i + 1] * height));
            shape = polygon;
        }
        else return null;

        return new Annotation { Label = names[classId], Shape = shape };
    }

    private static string FormatLine(int classId, AnnotationShape shape, int width, int height)
    {
        // A rotated box goes out as its 4 corners: the same 8 numbers as a YOLO-OBB line.
        if (shape is PolygonShape { Vertices.Count: >= 3 } or RotatedRectangleShape)
            return string.Join(' ', shape.Points.SelectMany(v => new[] { v.X / width, v.Y / height }).Select(F).Prepend(classId.ToString(CultureInfo.InvariantCulture)));

        var (x, y, w, h) = shape switch
        {
            RectangleShape r => (r.X, r.Y, r.Width, r.Height),
            EllipseShape e => (e.X, e.Y, e.Width, e.Height),
            _ => BoundingBox(shape.Points)
        };
        return $"{classId} {F((x + w / 2) / width)} {F((y + h / 2) / height)} {F(w / width)} {F(h / height)}";
    }

    private static (double X, double Y, double W, double H) BoundingBox(IReadOnlyList<Point2D> points)
    {
        if (points.Count == 0) return (0, 0, 0, 0);
        var minX = points.Min(p => p.X); var minY = points.Min(p => p.Y);
        return (minX, minY, points.Max(p => p.X) - minX, points.Max(p => p.Y) - minY);
    }

    private static string F(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private static (int Width, int Height) ReadImageSize(string imagePath)
    {
        using var stream = File.OpenRead(imagePath);
        var info = StbImageSharp.ImageInfo.FromStream(stream)
            ?? throw new InvalidDataException($"Nem olvasható kép: {imagePath}");
        return (info.Width, info.Height);
    }
}
