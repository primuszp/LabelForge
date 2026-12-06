using LabelForge.Core;

namespace LabelForge.Core.Tests;

public class KeypointsTests
{
    private static KeypointsShape Shape(params Keypoint[] points)
    {
        var shape = KeypointsShape.Create(KeypointSchema.Parse(string.Join(",", points.Select((_, i) => $"p{i}")), "1-2")!);
        for (var i = 0; i < points.Length; i++) shape.Keypoints[i] = points[i];
        return shape;
    }

    [Fact]
    public void Parse_NamesAndOneBasedEdges()
    {
        var schema = KeypointSchema.Parse("nose, l_eye ,r_eye", "1-2, 1-3")!;
        Assert.Equal(["nose", "l_eye", "r_eye"], schema.Names);
        Assert.Equal([(0, 1), (0, 2)], schema.Edges);
    }

    [Fact]
    public void Parse_DropsBadEdges() => Assert.Equal([(0, 1)], KeypointSchema.Parse("a,b", "1-2, 2-5, x-1, 2-2")!.Edges);

    [Fact]
    public void Parse_EmptyNames_IsNull() => Assert.Null(KeypointSchema.Parse(" , ", "1-2"));

    [Fact]
    public void Create_AllUnlabeled_PointsEmpty()
    {
        var shape = KeypointsShape.Create(KeypointSchema.Parse("a,b,c", null)!);
        Assert.Equal(3, shape.Keypoints.Count);
        Assert.Empty(shape.Points);
        Assert.Equal(0, shape.NextUnlabeled);
        Assert.Equal(AnnotationShapeKind.Keypoints, shape.Kind);
    }

    [Fact]
    public void Move_ShiftsOnlyLabeled()
    {
        var shape = Shape(new(new(10, 10), KeypointVisibility.Visible), new(new(0, 0), KeypointVisibility.Unlabeled));
        AnnotationGeometry.Move(new Annotation { Shape = shape }, 5, 5);
        Assert.Equal(new Point2D(15, 15), shape.Keypoints[0].Point);
        Assert.Equal(new Point2D(0, 0), shape.Keypoints[1].Point);
    }

    [Fact]
    public void Contains_NearEdgeBetweenLabeledPoints()
    {
        var annotation = new Annotation { Shape = Shape(new(new(0, 0), KeypointVisibility.Visible), new(new(100, 0), KeypointVisibility.Visible)) };
        Assert.True(AnnotationGeometry.Contains(annotation, new(50, 1)));
        Assert.False(AnnotationGeometry.Contains(annotation, new(50, 40)));
    }

    [Fact]
    public void Clone_IsDeep()
    {
        var shape = Shape(new(new(1, 1), KeypointVisibility.Visible), new(new(2, 2), KeypointVisibility.Visible));
        var clone = shape.Clone();
        clone.Keypoints[0] = new(new(9, 9), KeypointVisibility.Occluded);
        clone.Names[0] = "x";
        Assert.Equal(new Point2D(1, 1), shape.Keypoints[0].Point);
        Assert.Equal("p0", shape.Names[0]);
        Assert.Equal(shape.Edges, clone.Edges);
    }
}
