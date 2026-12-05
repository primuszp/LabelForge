using System.IO;
using LabelForge.App.Services;
using static LabelForge.App.Tests.TestImages;

namespace LabelForge.App.Tests;

public class ImageCacheTests
{
    [Fact]
    public async Task GetAsync_ReturnsFrozenBitmapWithPixelSize()
    {
        var bmp = await new ImageCache().GetAsync(WritePng(40, 30));
        Assert.True(bmp.IsFrozen);
        Assert.Equal(40, bmp.PixelWidth);
        Assert.Equal(30, bmp.PixelHeight);
    }

    [Fact]
    public async Task GetAsync_SecondCallReturnsCachedInstance()
    {
        var cache = new ImageCache();
        var path = WritePng(8, 8);
        Assert.Same(await cache.GetAsync(path), await cache.GetAsync(path));
    }

    [Fact]
    public async Task Capacity_EvictsLeastRecentlyUsed()
    {
        var cache = new ImageCache(capacity: 2);
        string a = WritePng(8, 8), b = WritePng(8, 8), d = WritePng(8, 8);
        var first = await cache.GetAsync(a);
        await cache.GetAsync(b);
        await cache.GetAsync(d);
        Assert.NotSame(first, await cache.GetAsync(a));
    }

    [Fact]
    public async Task Prefetch_LoadsInBackground()
    {
        var cache = new ImageCache();
        var path = WritePng(8, 8);
        cache.Prefetch([path]);
        var prefetched = cache.GetAsync(path);
        Assert.Same(await prefetched, await cache.GetAsync(path));
    }

    [Fact]
    public async Task GetAsync_CorruptFile_Throws_AndIsNotCached()
    {
        var cache = new ImageCache();
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "not an image");
        await Assert.ThrowsAnyAsync<Exception>(() => cache.GetAsync(path));
        WritePngTo(path, 8, 8);
        Assert.Equal(8, (await cache.GetAsync(path)).PixelWidth);
    }

    [Fact]
    public async Task GetAsync_Cancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ImageCache().GetAsync(WritePng(8, 8), cts.Token));
    }
}
