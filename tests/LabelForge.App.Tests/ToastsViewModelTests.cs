using LabelForge.App.Services;
using LabelForge.App.ViewModels;

namespace LabelForge.App.Tests;

public class ToastsViewModelTests
{
    private static readonly DateTime T0 = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Show_Info_ExpiresAfterFourSeconds()
    {
        var toasts = new ToastsViewModel();
        toasts.Show("saved", MessageKind.Information, T0);
        toasts.Expire(T0.AddSeconds(3));
        Assert.Single(toasts.Items);
        toasts.Expire(T0.AddSeconds(4));
        Assert.Empty(toasts.Items);
    }

    [Fact]
    public void Show_Warning_ExpiresAfterEightSeconds()
    {
        var toasts = new ToastsViewModel();
        toasts.Show("careful", MessageKind.Warning, T0);
        toasts.Expire(T0.AddSeconds(7));
        Assert.Single(toasts.Items);
        toasts.Expire(T0.AddSeconds(8));
        Assert.Empty(toasts.Items);
    }

    [Fact]
    public void Show_Error_NeverExpires()
    {
        var toasts = new ToastsViewModel();
        toasts.Show("broken", MessageKind.Error, T0);
        toasts.Expire(T0.AddHours(1));
        var toast = Assert.Single(toasts.Items);
        Assert.Null(toast.ExpiresAt);
        toasts.Dismiss(toast);
        Assert.Empty(toasts.Items);
    }

    [Fact]
    public void Show_Fifth_DropsOldest()
    {
        var toasts = new ToastsViewModel();
        for (var i = 1; i <= 5; i++) toasts.Show($"m{i}", MessageKind.Error, T0);
        Assert.Equal(4, toasts.Items.Count);
        Assert.DoesNotContain(toasts.Items, t => t.Text == "m1");
    }
}
