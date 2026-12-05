using System.IO;
using LabelForge.App.ViewModels;
using LabelForge.Core;
using static LabelForge.App.Tests.TestImages;

namespace LabelForge.App.Tests;

public class DatasetViewModelTests
{
    private readonly string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-ds-{Guid.NewGuid():N}")).FullName;

    private string P(int i) => Path.Combine(folder, $"{i}.png");

    private DatasetViewModel LoadedVm(int count)
    {
        for (var i = 0; i < count; i++) WritePngTo(P(i), 4, 4);
        var vm = new DatasetViewModel();
        vm.LoadFolder(folder);
        return vm;
    }

    [Fact]
    public void GetNeighbourPaths_ReturnsClosestFirst_WithoutCurrent()
    {
        var vm = LoadedVm(5);
        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null); // index 2
        Assert.Equal(new[] { P(3), P(1), P(4), P(0) }, vm.GetNeighbourPaths(2));
    }

    [Fact]
    public void GetNeighbourPaths_ClampsAtEdges()
    {
        var vm = LoadedVm(3);
        Assert.Equal(new[] { P(1), P(2) }, vm.GetNeighbourPaths(2));
    }
}

public class DatasetNextUnlabeledTests
{
    private readonly string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-nu-{Guid.NewGuid():N}")).FullName;

    private DatasetViewModel LoadedVm(int count)
    {
        for (var i = 0; i < count; i++) WritePngTo(Path.Combine(folder, $"{i}.png"), 4, 4);
        var vm = new DatasetViewModel();
        vm.LoadFolder(folder);
        return vm;
    }

    [Fact]
    public void NextUnlabeled_SkipsLabelledImages()
    {
        var vm = LoadedVm(4);
        vm.Images[1].HasAnnotations = true;
        vm.Images[2].HasAnnotations = false;
        vm.NextUnlabeledCommand.Execute(null);
        Assert.Same(vm.Images[2], vm.SelectedImage);
    }

    [Fact]
    public void NextUnlabeled_NoneLeft_StaysPut()
    {
        var vm = LoadedVm(2);
        vm.Images[1].HasAnnotations = true;
        vm.NextUnlabeledCommand.Execute(null);
        Assert.Same(vm.Images[0], vm.SelectedImage);
    }
}

public class DatasetProgressTests
{
    private readonly string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"lf-pr-{Guid.NewGuid():N}")).FullName;

    private DatasetViewModel LoadedVm(params string[] relativeImages)
    {
        foreach (var relative in relativeImages)
        {
            var path = Path.Combine(folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            WritePngTo(path, 4, 4);
        }
        var vm = new DatasetViewModel();
        vm.LoadFolder(folder);
        return vm;
    }

    [Fact]
    public void SetUnsaved_EntryFilteredOut_StillUpdates()
    {
        var vm = LoadedVm("0.png", "1.png");
        var hidden = vm.Images[1];
        hidden.HasAnnotations = true;
        vm.ProgressFilter = ProgressFilter.Unlabeled;
        vm.SetUnsaved(hidden.FilePath, true);
        Assert.True(hidden.IsUnsaved);
    }

    [Fact]
    public void ProgressFilter_LeavingLabeledImage_RemovesWithoutReset()
    {
        var vm = LoadedVm("0.png", "1.png", "2.png");
        vm.ProgressFilter = ProgressFilter.Unlabeled;
        vm.Images[0].HasAnnotations = true;
        var actions = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
        vm.Images.CollectionChanged += (_, e) => actions.Add(e.Action);
        vm.NextCommand.Execute(null);
        Assert.Equal([System.Collections.Specialized.NotifyCollectionChangedAction.Remove], actions);
    }

    [Fact]
    public void LoadFolder_FallbackOnlyImage_CountsAsLabeled()
    {
        File.WriteAllText(Path.Combine(folder, "0.labelforge.json"), "{}");
        var vm = LoadedVm("0.png");
        Assert.True(vm.Images[0].HasAnnotations);
    }

    [Fact]
    public void Counts_ReflectEntries()
    {
        var vm = LoadedVm("0.png", "1.png", "2.png");
        vm.Images[0].HasAnnotations = true;
        vm.Images[1].WorkflowStatus = AnnotationWorkflowStatus.Reviewed;
        Assert.Equal((3, 1, 1), (vm.TotalCount, vm.LabeledCount, vm.ReviewedCount));
    }

    [Fact]
    public void ProgressFilter_Unlabeled_ShowsOnlyUnlabeled()
    {
        var vm = LoadedVm("0.png", "1.png", "2.png");
        vm.Images[1].HasAnnotations = true;
        vm.ProgressFilter = ProgressFilter.Unlabeled;
        Assert.Equal(2, vm.Images.Count);
        Assert.All(vm.Images, e => Assert.False(e.HasAnnotations));
        Assert.Equal(3, vm.TotalCount);
    }

    [Fact]
    public void ProgressFilter_CurrentImageBecomesLabeled_StaysUntilNavigation()
    {
        var vm = LoadedVm("0.png", "1.png", "2.png");
        vm.ProgressFilter = ProgressFilter.Unlabeled;
        var first = vm.SelectedImage!;
        first.HasAnnotations = true;
        Assert.Contains(first, vm.Images);
        vm.NextCommand.Execute(null);
        Assert.DoesNotContain(first, vm.Images);
        Assert.Equal("1.png", vm.SelectedImage!.FileName);
        Assert.Equal("1 / 2", vm.PositionText);
    }

    [Fact]
    public void LoadFolder_GroupsBySubfolder()
    {
        var vm = LoadedVm(Path.Combine("a", "x.png"), Path.Combine("b", "c", "y.png"), "z.png");
        Assert.Equal(["a", Path.Combine("b", "c"), "(root)"], vm.Images.Select(e => e.TaskName));
    }
}
