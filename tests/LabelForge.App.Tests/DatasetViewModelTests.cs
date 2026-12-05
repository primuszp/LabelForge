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
