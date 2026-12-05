using System.IO;
using LabelForge.App.ViewModels;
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
