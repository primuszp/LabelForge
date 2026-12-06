using Clipper2Lib;

namespace LabelForge.Core;

/// <summary>Brush and eraser strokes turned into polygon edits: the stroke is thickened, then unioned or subtracted.</summary>
public static class PolygonBrush
{
    private const int Precision = 2;
    private const double SimplifyTolerance = 0.5;

    /// <summary>Union of the target (if any) and the stroke; outer outlines only, largest first.</summary>
    public static IReadOnlyList<PolygonShape> Paint(PolygonShape? target, IReadOnlyList<Point2D> stroke, double radius)
    {
        var painted = Thicken(stroke, radius);
        var result = target is null
            ? Clipper.Union(painted, new PathsD(), FillRule.NonZero, Precision)
            : Clipper.Union(ToPaths(target), painted, FillRule.NonZero, Precision);
        return ToShapes(result);
    }

    /// <summary>The target minus the stroke; empty when nothing is left. Outer outlines only, largest first.</summary>
    public static IReadOnlyList<PolygonShape> Erase(PolygonShape target, IReadOnlyList<Point2D> stroke, double radius) =>
        ToShapes(Clipper.Difference(ToPaths(target), Thicken(stroke, radius), FillRule.NonZero, Precision));

    private static PathsD Thicken(IReadOnlyList<Point2D> stroke, double radius)
    {
        var path = new PathD(stroke.Select(p => new PointD(p.X, p.Y)));
        if (path.Count == 1) path.Add(path[0]); // a click: a zero-length segment inflates to a circle
        return Clipper.InflatePaths(new PathsD { path }, radius, JoinType.Round, EndType.Round, 2.0, Precision);
    }

    private static PathsD ToPaths(PolygonShape polygon) => new() { new PathD(polygon.Vertices.Select(p => new PointD(p.X, p.Y))) };

    // shortcut: holes are dropped because PolygonShape has no holes; the spec accepts losing fine detail.
    private static IReadOnlyList<PolygonShape> ToShapes(PathsD paths) =>
        Clipper.SimplifyPaths(paths, SimplifyTolerance)
            .Where(p => p.Count >= 3 && Clipper.IsPositive(p))
            .OrderByDescending(p => Math.Abs(Clipper.Area(p)))
            .Select(p =>
            {
                var shape = new PolygonShape();
                foreach (var point in p) shape.Vertices.Add(new Point2D(point.x, point.y));
                return shape;
            })
            .ToList();
}
