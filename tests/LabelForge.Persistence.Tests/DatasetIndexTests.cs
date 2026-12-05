using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.Persistence.Tests;

public sealed class DatasetIndexTests
{
    [Fact]
    public async Task CountAsync_ReturnsTotalLabeledReviewed()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lf-idx-{Guid.NewGuid():N}.db");
        await using var index = await DatasetIndex.OpenAsync(path);
        CocoDatasetImage Image(long id, bool labeled, AnnotationWorkflowStatus status) =>
            new(id, $"{id}.png", labeled, "", null, status, default, default);
        await index.RebuildAsync([
            Image(1, true, AnnotationWorkflowStatus.Reviewed), Image(2, true, AnnotationWorkflowStatus.Pending),
            Image(3, false, AnnotationWorkflowStatus.Approved), Image(4, false, AnnotationWorkflowStatus.Pending)]);
        Assert.Equal((4, 2, 2), await index.CountAsync());
    }
}
