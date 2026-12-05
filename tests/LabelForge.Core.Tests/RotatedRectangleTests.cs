using LabelForge.Core;

namespace LabelForge.Core.Tests;

public class RotatedRectangleTests
{
    private const int Precision = 6;

    private static void Near(Point2D expected, Point2D actual)
    {
        Assert.Equal(expected.X, actual.X, Precision);
        Assert.Equal(expected.Y, actual.Y, Precision);
    }

    private static RotatedRectangleShape Box(double cx, double cy, double w, double h, double angle) =>
        new() { CenterX = cx, CenterY = cy, Width = w, Height = h, Angle = angle };

    [Fact]
    public void Points_ZeroAngle_MatchAxisAlignedBox()
    {
        var points = Box(10, 10, 4, 2, 0).Points;
        Near(new(8, 9), points[0]);
        Near(new(12, 9), points[1]);
        Near(new(12, 11), points[2]);
        Near(new(8, 11), points[3]);
    }

    [Fact]
    public void Points_Ninety_RotatesClockwise() => Near(new(1, -2), Box(0, 0, 4, 2, 90).Points[0]);

    [Fact]
    public void FromCorners_RoundTripsPoints()
    {
        var box = Box(5, 7, 6, 3, 30);
        var copy = RotatedRectangleShape.FromCorners(box.Points);
        Assert.Equal(box.CenterX, copy.CenterX, Precision);
        Assert.Equal(box.CenterY, copy.CenterY, Precision);
        Assert.Equal(box.Width, copy.Width, Precision);
        Assert.Equal(box.Height, copy.Height, Precision);
        Assert.Equal(box.Angle, copy.Angle, Precision);
    }

    [Fact]
    public void ResizeFromCorner_KeepsOppositeCornerAndAngle()
    {
        var box = Box(0, 0, 10, 4, 30);
        var opposite = box.Points[0];
        box.ResizeFromCorner(2, new Point2D(box.Points[2].X + 3, box.Points[2].Y + 1));
        Near(opposite, box.Points[0]);
        Assert.Equal(30, box.Angle, Precision);
    }

    [Fact]
    public void ResizeFromCorner_PastOpposite_NoNegativeSize()
    {
        var box = Box(0, 0, 10, 4, 30);
        var beyond = new Point2D(box.Points[0].X - 5, box.Points[0].Y - 5);
        box.ResizeFromCorner(2, beyond);
        Assert.True(box.Width > 0);
        Assert.True(box.Height > 0);
    }

    [Theory]
    [InlineData(10, 0, 90)]
    [InlineData(0, -10, 0)]
    [InlineData(-10, 0, -90)]
    public void RotateTowards_PointsTheTopEdgeAtThePoint(double x, double y, double angle)
    {
        var box = Box(0, 0, 4, 2, 45);
        box.RotateTowards(new Point2D(x, y));
        Assert.Equal(angle, box.Angle, Precision);
    }

    [Fact]
    public void Contains_InsideRotated_True_OutsideCorner_False()
    {
        var annotation = new Annotation { Shape = Box(0, 0, 10, 10, 45) };
        Assert.True(AnnotationGeometry.Contains(annotation, new Point2D(0, 0), tolerance: 1));
        Assert.False(AnnotationGeometry.Contains(annotation, new Point2D(-5, -5), tolerance: 1));
    }

    [Fact]
    public void Move_ShiftsCenter()
    {
        var box = Box(1, 2, 4, 2, 10);
        AnnotationGeometry.Move(new Annotation { Shape = box }, 3, -1);
        Assert.Equal((4d, 1d), (box.CenterX, box.CenterY));
    }

    [Fact]
    public void RotateHandle_ZeroAngle_IsAboveTopEdge() => Near(new(0, -11), Box(0, 0, 4, 2, 0).RotateHandle(10));

    [Fact]
    public void ResizeBetween_RepeatedDragsPastAnchor_KeepAnchor()
    {
        var box = Box(0, 0, 10, 4, 30);
        var anchor = box.Points[0];
        var far = box.Points[2];
        box.ResizeBetween(anchor, new Point2D(anchor.X - 3, anchor.Y - 2)); // flipped past the anchor
        box.ResizeBetween(anchor, far);                                      // and back
        Assert.Equal(10, box.Width, Precision);
        Assert.Equal(4, box.Height, Precision);
        Assert.Equal(0, box.CenterX, Precision);
        Assert.Equal(0, box.CenterY, Precision);
    }
}
