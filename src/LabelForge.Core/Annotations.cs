using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace LabelForge.Core;

public enum AnnotationShapeKind
{
    Rectangle,
    Ellipse,
    Polygon,
    Point,
    Line,
    RotatedRectangle
}

public enum AnnotationWorkflowStatus { Pending, AiGenerated, Reviewed, Approved, Rejected }
public enum AnnotationSourceKind { Original, Yolo, Sam3, Manual }
public enum DatasetSplit { Unassigned, Train, Validation, Test }
public enum ImageQualityStatus { Usable, Empty, Unreadable, NeedsReview, Excluded }

public abstract class AnnotationShape
{
    public abstract AnnotationShapeKind Kind { get; }

    public abstract IReadOnlyList<Point2D> Points { get; }
}

public sealed class RectangleShape : AnnotationShape
{
    public RectangleShape()
    {
    }

    public RectangleShape(Point2D start, Point2D end)
    {
        X = Math.Min(start.X, end.X);
        Y = Math.Min(start.Y, end.Y);
        Width = Math.Abs(end.X - start.X);
        Height = Math.Abs(end.Y - start.Y);
    }

    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public override AnnotationShapeKind Kind => AnnotationShapeKind.Rectangle;

    public override IReadOnlyList<Point2D> Points =>
    [
        new(X, Y),
        new(X + Width, Y),
        new(X + Width, Y + Height),
        new(X, Y + Height)
    ];
}

public sealed class PolygonShape : AnnotationShape
{
    public ObservableCollection<Point2D> Vertices { get; } = [];

    public override AnnotationShapeKind Kind => AnnotationShapeKind.Polygon;

    public override IReadOnlyList<Point2D> Points => Vertices;
}

public sealed class EllipseShape : AnnotationShape
{
    public EllipseShape()
    {
    }

    public EllipseShape(Point2D start, Point2D end)
    {
        X = Math.Min(start.X, end.X);
        Y = Math.Min(start.Y, end.Y);
        Width = Math.Abs(end.X - start.X);
        Height = Math.Abs(end.Y - start.Y);
    }

    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public Point2D? RadiusPoint { get; set; }

    public override AnnotationShapeKind Kind => AnnotationShapeKind.Ellipse;

    public override IReadOnlyList<Point2D> Points =>
    [
        new(X, Y),
        new(X + Width, Y),
        new(X + Width, Y + Height),
        new(X, Y + Height)
    ];

    public IReadOnlyList<Point2D> ToPolygon(int segments = 32)
    {
        var points = new List<Point2D>(segments);
        var cx = X + Width / 2;
        var cy = Y + Height / 2;
        var rx = Width / 2;
        var ry = Height / 2;

        for (var i = 0; i < segments; i++)
        {
            var angle = Math.PI * 2 * i / segments;
            points.Add(new Point2D(cx + Math.Cos(angle) * rx, cy + Math.Sin(angle) * ry));
        }

        return points;
    }
}

/// <summary>
/// Oriented box: centre, size and angle in degrees, clockwise on screen (image y points down), normalised to (−180, 180].
/// Corners run clockwise from the top-left of the unrotated box.
/// </summary>
public sealed class RotatedRectangleShape : AnnotationShape
{
    private const double MinSize = 1;

    public double CenterX { get; set; }
    public double CenterY { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double Angle { get; set; }

    public override AnnotationShapeKind Kind => AnnotationShapeKind.RotatedRectangle;

    public override IReadOnlyList<Point2D> Points =>
    [
        ToWorld(-Width / 2, -Height / 2),
        ToWorld(Width / 2, -Height / 2),
        ToWorld(Width / 2, Height / 2),
        ToWorld(-Width / 2, Height / 2)
    ];

    /// <summary>Angle from the 0→1 edge, width from its length, height from the 1→2 edge.</summary>
    public static RotatedRectangleShape FromCorners(IReadOnlyList<Point2D> corners)
    {
        if (corners.Count < 4) throw new ArgumentException("A rotated box needs four corners.", nameof(corners));
        return new RotatedRectangleShape
        {
            CenterX = corners.Take(4).Average(p => p.X),
            CenterY = corners.Take(4).Average(p => p.Y),
            Width = AnnotationGeometry.Distance(corners[0], corners[1]),
            Height = AnnotationGeometry.Distance(corners[1], corners[2]),
            Angle = Normalize(Math.Atan2(corners[1].Y - corners[0].Y, corners[1].X - corners[0].X) * 180 / Math.PI)
        };
    }

    /// <summary>Drags corner <paramref name="corner"/> to <paramref name="point"/>; the opposite corner and the angle stay.</summary>
    public void ResizeFromCorner(int corner, Point2D point) => ResizeBetween(Points[(corner + 2) % 4], point);

    /// <summary>
    /// Spans the box between a fixed <paramref name="anchor"/> (the opposite corner, taken once when the drag starts)
    /// and <paramref name="point"/>, keeping the angle. Dragging past the anchor flips the box, never to a negative size.
    /// </summary>
    public void ResizeBetween(Point2D anchor, Point2D point)
    {
        var opposite = ToLocal(anchor);
        var dragged = ToLocal(point);
        var center = ToWorld((opposite.X + dragged.X) / 2, (opposite.Y + dragged.Y) / 2);
        Width = Math.Max(MinSize, Math.Abs(dragged.X - opposite.X)); // dragging past the opposite corner flips, never negative
        Height = Math.Max(MinSize, Math.Abs(dragged.Y - opposite.Y));
        (CenterX, CenterY) = (center.X, center.Y);
    }


    /// <summary>Turns the box so its top edge faces <paramref name="point"/> (the rotate handle sits above the top edge).</summary>
    public void RotateTowards(Point2D point) =>
        Angle = Normalize(Math.Atan2(point.Y - CenterY, point.X - CenterX) * 180 / Math.PI + 90);

    public Point2D RotateHandle(double distance) => ToWorld(0, -Height / 2 - distance);

    private Point2D ToWorld(double x, double y)
    {
        var (sin, cos) = Math.SinCos(Angle * Math.PI / 180);
        return new Point2D(CenterX + x * cos - y * sin, CenterY + x * sin + y * cos);
    }

    private Point2D ToLocal(Point2D point)
    {
        var (sin, cos) = Math.SinCos(Angle * Math.PI / 180);
        var (dx, dy) = (point.X - CenterX, point.Y - CenterY);
        return new Point2D(dx * cos + dy * sin, -dx * sin + dy * cos);
    }

    private static double Normalize(double degrees)
    {
        degrees %= 360;
        if (degrees <= -180) degrees += 360;
        else if (degrees > 180) degrees -= 360;
        return degrees;
    }
}

public sealed class PointShape : AnnotationShape
{
    public Point2D Point { get; set; }

    public override AnnotationShapeKind Kind => AnnotationShapeKind.Point;

    public override IReadOnlyList<Point2D> Points => [Point];
}

public sealed class LineShape : AnnotationShape
{
    public ObservableCollection<Point2D> Vertices { get; } = [];

    public override AnnotationShapeKind Kind => AnnotationShapeKind.Line;

    public override IReadOnlyList<Point2D> Points => Vertices;
}

public sealed class Annotation : INotifyPropertyChanged
{
    private bool isVisible = true;
    private bool isSelected;
    private string color = "#22c55e";
    private string label = "object";
    private bool occluded;
    private bool truncated;
    private bool crowd;
    private double? confidence;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Label
    {
        get => label;
        set { label = value; OnPropertyChanged(); }
    }

    public string Color
    {
        get => color;
        set { color = value; OnPropertyChanged(); }
    }

    public AnnotationShape Shape { get; set; } = new PolygonShape();

    public bool IsSelected
    {
        get => isSelected;
        set { isSelected = value; OnPropertyChanged(); }
    }

    public bool IsVisible
    {
        get => isVisible;
        set { isVisible = value; OnPropertyChanged(); }
    }

    /// <summary>Az annotált terület részben takart.</summary>
    public bool Occluded
    {
        get => occluded;
        set { occluded = value; OnPropertyChanged(); }
    }

    /// <summary>Az annotált terület kép szélén vágott.</summary>
    public bool Truncated
    {
        get => truncated;
        set { truncated = value; OnPropertyChanged(); }
    }

    /// <summary>Csoport / tömeg (COCO crowd flag).</summary>
    public bool Crowd
    {
        get => crowd;
        set { crowd = value; OnPropertyChanged(); }
    }

    /// <summary>Bizonyossági szint 0–1 (null = nincs megadva).</summary>
    public double? Confidence
    {
        get => confidence;
        set { confidence = value; OnPropertyChanged(); }
    }

    /// <summary>Egyéni kulcs-érték attribútumok per annotáció.</summary>
    public Dictionary<string, string> Attributes { get; } = new();

    /// <summary>AI által javasolt annotáció – még nem fogadta el a felhasználó.</summary>
    public bool IsSuggestion { get; set; }
    public AnnotationWorkflowStatus WorkflowStatus { get; set; } = AnnotationWorkflowStatus.Pending;
    public AnnotationSourceKind Source { get; set; } = AnnotationSourceKind.Original;
    public Guid? ParentAnnotationId { get; set; }
    public int Revision { get; set; } = 1;
    public string? Reviewer { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ModelName { get; set; }
    public string? ModelVersion { get; set; }

    public override string ToString() => $"{Label} ({Shape.Kind})";

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ImageDocument
{
    public ImageInfo? Image { get; set; }
    public ObservableCollection<Annotation> Annotations { get; } = [];

    /// <summary>Image-level classes (whole-image classification), unique ignoring case, in the order they were added.</summary>
    public ObservableCollection<string> Tags { get; } = [];

    public void ToggleTag(string tag)
    {
        var existing = Tags.FirstOrDefault(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) Tags.Remove(existing);
        else Tags.Add(tag);
    }

    /// <summary>Key-value image-level attributes (e.g. season=winter, quality=good).</summary>
    public Dictionary<string, string> Attributes { get; } = new();

    public string? AnnotationFilePath { get; set; }
    public bool IsDirty { get; set; }
    public AnnotationWorkflowStatus WorkflowStatus { get; set; } = AnnotationWorkflowStatus.Pending;
    public DatasetSplit Split { get; set; } = DatasetSplit.Unassigned;
    public ImageQualityStatus QualityStatus { get; set; } = ImageQualityStatus.Usable;
    public DateTimeOffset? CaptureDate { get; set; }
    public string? Reviewer { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}
