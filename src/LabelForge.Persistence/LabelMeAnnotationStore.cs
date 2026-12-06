using System.Text.Json;
using System.Text.Json.Serialization;
using LabelForge.Core;

namespace LabelForge.Persistence;

public sealed class LabelMeAnnotationStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task SaveAsync(ImageDocument document, string filePath, CancellationToken cancellationToken = default)
    {
        if (document.Image is null)
        {
            throw new InvalidOperationException("No image is loaded.");
        }

        var dto = ToDto(document);
        await using var stream = File.Create(filePath);
        await JsonSerializer.SerializeAsync(stream, dto, JsonOptions, cancellationToken);
        document.AnnotationFilePath = filePath;
        document.IsDirty = false;
    }

    public async Task<ImageDocument> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(filePath);
        var dto = await JsonSerializer.DeserializeAsync<LabelMeDocumentDto>(stream, JsonOptions, cancellationToken)
                  ?? throw new InvalidDataException("Invalid LabelMe JSON.");

        var document = new ImageDocument
        {
            Image = new ImageInfo(dto.ImagePath ?? string.Empty, dto.ImageWidth, dto.ImageHeight),
            AnnotationFilePath = filePath,
            WorkflowStatus = dto.WorkflowStatus ?? AnnotationWorkflowStatus.Pending,
            Split = dto.Split ?? DatasetSplit.Unassigned,
            QualityStatus = dto.QualityStatus ?? ImageQualityStatus.Usable,
            CaptureDate = dto.CaptureDate,
            Reviewer = dto.Reviewer,
            ReviewedAt = dto.ReviewedAt
        };

        if (dto.Attributes is not null)
        {
            foreach (var (key, value) in dto.Attributes)
                document.Attributes[key] = value;
        }

        foreach (var (key, value) in dto.Flags ?? [])
            if (value is JsonElement { ValueKind: JsonValueKind.True }) document.Tags.Add(key);

        foreach (var shape in dto.Shapes ?? [])
        {
            document.Annotations.Add(FromDto(shape));
        }

        return document;
    }

    private static LabelMeDocumentDto ToDto(ImageDocument document)
    {
        var image = document.Image!;
        return new LabelMeDocumentDto
        {
            Version = "LabelForge",
            Flags = document.Tags.ToDictionary(tag => tag, object (_) => true), // LabelMe flags: image-level classes
            ImagePath = Path.GetFileName(image.FilePath),
            ImageWidth = image.Width,
            ImageHeight = image.Height,
            ImageData = null,
            Attributes = document.Attributes.Count > 0
                ? new Dictionary<string, string>(document.Attributes)
                : null,
            Shapes = document.Annotations.Select(ToDto).ToList(),
            WorkflowStatus = document.WorkflowStatus,
            Split = document.Split,
            QualityStatus = document.QualityStatus,
            CaptureDate = document.CaptureDate,
            Reviewer = document.Reviewer,
            ReviewedAt = document.ReviewedAt
        };
    }

    private static LabelMeShapeDto ToDto(Annotation annotation)
    {
        var shapeType = annotation.Shape.Kind switch
        {
            AnnotationShapeKind.Rectangle => "rectangle",
            AnnotationShapeKind.Ellipse => "polygon",
            AnnotationShapeKind.Polygon => "polygon",
            AnnotationShapeKind.Point => "point",
            AnnotationShapeKind.Line => "line",
            AnnotationShapeKind.RotatedRectangle => "rotation", // X-AnyLabeling: the 4 corners
            AnnotationShapeKind.Keypoints => "keypoints",
            _ => "polygon"
        };

        var points = annotation.Shape switch
        {
            RectangleShape r => new List<List<double>>
            {
                new() { r.X, r.Y },
                new() { r.X + r.Width, r.Y + r.Height }
            },
            EllipseShape e => e.ToPolygon().Select(p => new List<double> { p.X, p.Y }).ToList(),
            KeypointsShape k => k.Keypoints.Select(p => new List<double> { p.Point.X, p.Point.Y }).ToList(),
            _ => annotation.Shape.Points.Select(p => new List<double> { p.X, p.Y }).ToList()
        };

        var flags = new Dictionary<string, object>();
        if (annotation.Occluded) flags["occluded"] = true;
        if (annotation.Truncated) flags["truncated"] = true;
        if (annotation.Crowd) flags["crowd"] = true;

        var attrs = annotation.Attributes.Count > 0
            ? new Dictionary<string, string>(annotation.Attributes)
            : null;

        var keypoints = annotation.Shape as KeypointsShape;
        return new LabelMeShapeDto
        {
            Visibility = keypoints?.Keypoints.Select(k => (int)k.Visibility).ToList(),
            KeypointNames = keypoints?.Names,
            Skeleton = keypoints?.Edges.Select(e => new List<int> { e.From, e.To }).ToList(),
            Label = annotation.Label,
            ShapeType = shapeType,
            Points = points,
            LineColor = annotation.Color,
            FillColor = annotation.Color,
            Flags = flags,
            Confidence = annotation.Confidence,
            Attributes = attrs,
            Id = annotation.Id,
            IsSuggestion = annotation.IsSuggestion ? true : null,
            WorkflowStatus = annotation.WorkflowStatus,
            Source = annotation.Source,
            ParentAnnotationId = annotation.ParentAnnotationId,
            Revision = annotation.Revision,
            Reviewer = annotation.Reviewer,
            ReviewedAt = annotation.ReviewedAt,
            ModelName = annotation.ModelName,
            ModelVersion = annotation.ModelVersion
        };
    }

    private static Annotation FromDto(LabelMeShapeDto dto)
    {
        var points = (dto.Points ?? []).Where(p => p.Count >= 2).Select(p => new Point2D(p[0], p[1])).ToList();
        AnnotationShape shape = (dto.SnakeShapeType ?? dto.ShapeType) switch
        {
            "rotation" when points.Count >= 4 => RotatedRectangleShape.FromCorners(points),
            "rectangle" when points.Count >= 2 => RectangleAround(points), // LabelMe writes 2 corners, X-AnyLabeling 4
            "keypoints" => CreateKeypoints(points, dto),
            "point" when points.Count >= 1 => new PointShape { Point = points[0] },
            "line" => CreateLine(points),
            _ => CreatePolygon(points)
        };

        var annotation = new Annotation
        {
            Label = string.IsNullOrWhiteSpace(dto.Label) ? "object" : dto.Label!,
            Color = string.IsNullOrWhiteSpace(dto.LineColor) ? "#22c55e" : dto.LineColor!,
            Shape = shape,
            Confidence = dto.Confidence,
            Id = dto.Id ?? Guid.NewGuid(),
            IsSuggestion = dto.IsSuggestion == true,
            WorkflowStatus = dto.WorkflowStatus ?? AnnotationWorkflowStatus.Pending,
            Source = dto.Source ?? AnnotationSourceKind.Original,
            ParentAnnotationId = dto.ParentAnnotationId,
            Revision = dto.Revision ?? 1,
            Reviewer = dto.Reviewer,
            ReviewedAt = dto.ReviewedAt,
            ModelName = dto.ModelName,
            ModelVersion = dto.ModelVersion
        };

        if (dto.Flags is not null)
        {
            annotation.Occluded  = dto.Flags.ContainsKey("occluded")  && dto.Flags["occluded"] is JsonElement { ValueKind: JsonValueKind.True };
            annotation.Truncated = dto.Flags.ContainsKey("truncated") && dto.Flags["truncated"] is JsonElement { ValueKind: JsonValueKind.True };
            annotation.Crowd     = dto.Flags.ContainsKey("crowd")     && dto.Flags["crowd"]     is JsonElement { ValueKind: JsonValueKind.True };
        }

        if (dto.Attributes is not null)
        {
            foreach (var (k, v) in dto.Attributes)
                annotation.Attributes[k] = v;
        }

        return annotation;
    }

    private static RectangleShape RectangleAround(IReadOnlyList<Point2D> points) =>
        new(new Point2D(points.Min(p => p.X), points.Min(p => p.Y)), new Point2D(points.Max(p => p.X), points.Max(p => p.Y)));

    private static KeypointsShape CreateKeypoints(List<Point2D> points, LabelMeShapeDto dto) => new()
    {
        Names = points.Select((_, i) => dto.KeypointNames?.ElementAtOrDefault(i) ?? (i + 1).ToString()).ToList(),
        Edges = (dto.Skeleton ?? []).Where(e => e.Count == 2 && e[0] != e[1] && e.All(i => i >= 0 && i < points.Count))
            .Select(e => (e[0], e[1])).ToList(),
        Keypoints = new(points.Select((p, i) =>
        {
            var v = (KeypointVisibility)(dto.Visibility is { } list && i < list.Count ? list[i] : 2);
            return Enum.IsDefined(v) ? new Keypoint(p, v) : new Keypoint(p, KeypointVisibility.Visible);
        }))
    };

    private static PolygonShape CreatePolygon(IEnumerable<Point2D> points)
    {
        var polygon = new PolygonShape();
        foreach (var point in points)
        {
            polygon.Vertices.Add(point);
        }

        return polygon;
    }

    private static LineShape CreateLine(IEnumerable<Point2D> points)
    {
        var line = new LineShape();
        foreach (var point in points)
        {
            line.Vertices.Add(point);
        }

        return line;
    }

    private sealed class LabelMeDocumentDto
    {
        public string? Version { get; set; }
        public Dictionary<string, object>? Flags { get; set; }
        public List<LabelMeShapeDto>? Shapes { get; set; }
        public string? ImagePath { get; set; }
        public string? ImageData { get; set; }
        public int ImageHeight { get; set; }
        public int ImageWidth { get; set; }
        public Dictionary<string, string>? Attributes { get; set; }
        public AnnotationWorkflowStatus? WorkflowStatus { get; set; }
        public DatasetSplit? Split { get; set; }
        public ImageQualityStatus? QualityStatus { get; set; }
        public DateTimeOffset? CaptureDate { get; set; }
        public string? Reviewer { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
    }

    private sealed class LabelMeShapeDto
    {
        public string? Label { get; set; }
        public List<List<double>>? Points { get; set; }
        public string? GroupId { get; set; }
        public string? Description { get; set; }
        public string ShapeType { get; set; } = "polygon";
        /// <summary>Real LabelMe / X-AnyLabeling files spell it shape_type; read only, never written.</summary>
        [JsonPropertyName("shape_type")] public string? SnakeShapeType { get; set; }
        public string? LineColor { get; set; }
        public string? FillColor { get; set; }
        public Dictionary<string, object>? Flags { get; set; }
        public string? Mask { get; set; }
        public List<int>? Visibility { get; set; }
        public List<string>? KeypointNames { get; set; }
        public List<List<int>>? Skeleton { get; set; }
        public double? Confidence { get; set; }
        public Dictionary<string, string>? Attributes { get; set; }
        public Guid? Id { get; set; }
        public bool? IsSuggestion { get; set; }
        public AnnotationWorkflowStatus? WorkflowStatus { get; set; }
        public AnnotationSourceKind? Source { get; set; }
        public Guid? ParentAnnotationId { get; set; }
        public int? Revision { get; set; }
        public string? Reviewer { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        public string? ModelName { get; set; }
        public string? ModelVersion { get; set; }
    }
}
