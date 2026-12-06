using System.IO;
using LabelForge.App.Models;
using LabelForge.App.Services;

namespace LabelForge.App.Tests;

public class LabelClassSchemaTests
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"lf-proj-{Guid.NewGuid():N}.json");

    [Fact]
    public void KeypointSchema_FollowsTextFields()
    {
        var label = new LabelClass { Keypoints = "a,b", Skeleton = "1-2" };
        Assert.Equal([(0, 1)], label.KeypointSchema!.Edges);
        label.Keypoints = "";
        Assert.Null(label.KeypointSchema);
    }

    [Fact]
    public async Task ProjectService_RoundTripsSchema()
    {
        try
        {
            var service = new LabelClassService();
            var label = service.AddRaw("person", "#ffffff", 1);
            label.Keypoints = "nose,eye";
            label.Skeleton = "1-2";
            var project = new ProjectService();
            project.New();
            await project.SaveAsync(path, service, null);

            var reopened = new ProjectService();
            Assert.True(await reopened.OpenAsync(path));
            var target = new LabelClassService();
            reopened.ApplyToLabelService(target);
            Assert.Equal(("nose,eye", "1-2"), (target.Classes[0].Keypoints, target.Classes[0].Skeleton));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ProjectService_OldFileWithoutSchema_Loads()
    {
        await File.WriteAllTextAsync(path, """{"version":"1.0","name":"x","labelClasses":[{"name":"car","colorHex":"#000000","hotKey":1}]}""");
        try
        {
            var project = new ProjectService();
            Assert.True(await project.OpenAsync(path));
            var target = new LabelClassService();
            project.ApplyToLabelService(target);
            Assert.Equal("", target.Classes[0].Keypoints);
            Assert.Null(target.Classes[0].KeypointSchema);
        }
        finally { File.Delete(path); }
    }
}
