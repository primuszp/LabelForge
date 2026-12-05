using System.IO;
using LabelForge.App.Services;

namespace LabelForge.App.Tests;

public class SaveQueueTests
{
    [Fact]
    public async Task RunsSavesInOrder()
    {
        var queue = new SaveQueue();
        var log = new List<int>();
        queue.Enqueue("a", async () => { await Task.Delay(30); log.Add(1); });
        queue.Enqueue("b", () => { log.Add(2); return Task.CompletedTask; });
        Assert.True(await queue.FlushAsync());
        Assert.Equal([1, 2], log);
    }

    [Fact]
    public async Task WaitForAsync_WaitsForPendingSaveOfThatKey()
    {
        var queue = new SaveQueue();
        var done = false;
        queue.Enqueue("a", async () => { await Task.Delay(50); done = true; });
        Assert.True(queue.IsPending("a"));
        await queue.WaitForAsync("a");
        Assert.True(done);
        Assert.False(queue.IsPending("a"));
    }

    [Fact]
    public async Task Failure_IsKept_ReportedAndRetryable()
    {
        var queue = new SaveQueue();
        var attempts = 0;
        string? failedKey = null;
        queue.SaveFailed += (_, e) => failedKey = e.Key;
        queue.Enqueue("a", () => ++attempts == 1 ? throw new IOException("locked") : Task.CompletedTask);
        Assert.False(await queue.FlushAsync());
        Assert.Equal("a", failedKey);
        Assert.True(queue.HasFailures);
        await queue.RetryFailedAsync();
        Assert.False(queue.HasFailures);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Failure_DoesNotBlockLaterSaves()
    {
        var queue = new SaveQueue();
        var ran = false;
        queue.Enqueue("a", () => throw new IOException());
        queue.Enqueue("b", () => { ran = true; return Task.CompletedTask; });
        await queue.FlushAsync();
        Assert.True(ran);
    }
}

public class SaveQueueHandlerTests
{
    [Fact]
    public async Task ThrowingHandler_DoesNotBreakLaterSaves()
    {
        var queue = new SaveQueue();
        queue.SaveSucceeded += (_, _) => throw new FormatException("bad translation");
        var ran = false;
        queue.Enqueue("a", () => Task.CompletedTask);
        queue.Enqueue("b", () => { ran = true; return Task.CompletedTask; });
        Assert.True(await queue.FlushAsync());
        Assert.True(ran);
        Assert.False(queue.IsPending("b"));
    }
}
