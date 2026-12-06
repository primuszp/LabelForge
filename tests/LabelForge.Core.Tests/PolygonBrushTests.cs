using LabelForge.Core;

namespace LabelForge.Core.Tests;

public class PolygonBrushTests
{
    private static PolygonShape Square(double x, double y, double size)
    {
        var polygon = new PolygonShape();
        foreach (var p in new Point2D[] { new(x, y), new(x + size, y), new(x + size, y + size), new(x, y + size) }) polygon.Vertices.Add(p);
        return polygon;
    }

    private static double Area(PolygonShape polygon)
    {
        var v = polygon.Vertices;
        var sum = 0.0;
        for (var i = 0; i < v.Count; i++) sum += v[i].X * v[(i + 1) % v.Count].Y - v[(i + 1) % v.Count].X * v[i].Y;
        return Math.Abs(sum / 2);
    }

    [Fact]
    public void Paint_NoTarget_DotIsCircle()
    {
        var circle = Assert.Single(PolygonBrush.Paint(null, [new(50, 50)], 10));
        Assert.InRange(Area(circle), Math.PI * 100 * 0.95, Math.PI * 100 * 1.05);
        Assert.All(circle.Vertices, v => Assert.InRange(AnnotationGeometry.Distance(v, new(50, 50)), 9.4, 10.6));
    }

    [Fact]
    public void Paint_OverlappingStroke_GrowsTarget()
    {
        var grown = Assert.Single(PolygonBrush.Paint(Square(0, 0, 100), [new(100, 50), new(130, 50)], 10));
        Assert.InRange(grown.Vertices.Max(v => v.X), 139, 141);
    }

    [Fact]
    public void Paint_DisjointStroke_ReturnsTwo()
    {
        var pieces = PolygonBrush.Paint(Square(0, 0, 10), [new(100, 100)], 20);
        Assert.Equal(2, pieces.Count);
        Assert.True(Area(pieces[0]) > Area(pieces[1]));
    }

    [Fact]
    public void Paint_Ring_DropsHole()
    {
        var ring = Enumerable.Range(0, 37).Select(i => new Point2D(50 + 30 * Math.Cos(i * Math.PI / 18), 50 + 30 * Math.Sin(i * Math.PI / 18))).ToList();
        var outer = Assert.Single(PolygonBrush.Paint(null, ring, 5));
        Assert.InRange(Area(outer), Math.PI * 35 * 35 * 0.95, Math.PI * 35 * 35 * 1.05);
    }

    [Fact]
    public void Erase_StripeThroughMiddle_Splits()
    {
        var pieces = PolygonBrush.Erase(Square(0, 0, 100), [new(50, -10), new(50, 110)], 5);
        Assert.Equal(2, pieces.Count);
        Assert.All(pieces, p => Assert.InRange(Area(p), 4400, 4600));
    }

    [Fact]
    public void Erase_CoversAll_Empty() => Assert.Empty(PolygonBrush.Erase(Square(0, 0, 10), [new(5, 5)], 50));

    [Fact]
    public void Erase_ClockwiseTarget_StillSplits()
    {
        var square = Square(0, 0, 100);
        var reversed = new PolygonShape();
        foreach (var v in square.Vertices.Reverse()) reversed.Vertices.Add(v);
        Assert.Equal(2, PolygonBrush.Erase(reversed, [new(50, -10), new(50, 110)], 5).Count);
    }
}
