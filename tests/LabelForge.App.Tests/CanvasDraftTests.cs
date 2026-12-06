using System.Reflection;
using System.Threading;
using LabelForge.Core;
using LabelForge.Tools;

namespace LabelForge.App.Tests;

/// <summary>Canvas draft state, driven through its private entry points on an STA thread (no mouse needed).</summary>
public class CanvasDraftTests
{
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static AnnotationCanvas KeypointCanvas(ImageDocument document) => new()
    {
        Document = document,
        CurrentLabel = "person",
        ActiveTool = AnnotationTool.Keypoints,
        LabelStyleProvider = _ => new LabelVisualStyle { Keypoints = KeypointSchema.Parse("a,b,c", "1-2") }
    };

    private static void Place(AnnotationCanvas canvas, double x, double y) =>
        typeof(AnnotationCanvas).GetMethod("PlaceKeypoint", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(canvas, [new Point2D(x, y), KeypointVisibility.Visible]);

    private static ImageDocument Doc() => new() { Image = new ImageInfo("x.png", 100, 100) };

    [Fact]
    public void Undo_MidKeypointDraft_NextClickStartsNewDraft() => OnSta(() =>
    {
        var document = Doc();
        var canvas = KeypointCanvas(document);
        Place(canvas, 10, 10);
        canvas.Undo();
        Assert.Empty(document.Annotations);
        Place(canvas, 20, 20);
        var shape = Assert.IsType<KeypointsShape>(Assert.Single(document.Annotations).Shape);
        Assert.Equal(new Point2D(20, 20), shape.Keypoints[0].Point);
    });

    [Fact]
    public void Delete_MidKeypointDraft_NextClickStartsNewDraft() => OnSta(() =>
    {
        var document = Doc();
        var canvas = KeypointCanvas(document);
        Place(canvas, 10, 10);
        canvas.DeleteSelected();
        Place(canvas, 20, 20);
        Assert.Single(document.Annotations);
    });

    [Fact]
    public void DocumentChange_DropsPendingBrushStroke() => OnSta(() =>
    {
        var canvas = new AnnotationCanvas { Document = Doc(), ActiveTool = AnnotationTool.Brush };
        var field = typeof(AnnotationCanvas).GetField("brushStroke", BindingFlags.NonPublic | BindingFlags.Instance)!;
        field.SetValue(canvas, new List<Point2D> { new(1, 1) });
        canvas.Document = Doc();
        Assert.Null(field.GetValue(canvas));
    });
}
