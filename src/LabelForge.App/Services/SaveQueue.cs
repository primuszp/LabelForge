namespace LabelForge.App.Services;

/// <summary>
/// Runs saves one after another without blocking the caller. A failed save is kept for retry and reported, never swallowed.
/// Called from the UI thread, continuations stay on it (no Task.Run).
/// </summary>
public sealed class SaveQueue
{
    private readonly object gate = new();
    private readonly Dictionary<string, int> pendingCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task> lastSaveByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<Task>> failedSaves = new(StringComparer.OrdinalIgnoreCase);
    private Task tail = Task.CompletedTask;

    public event EventHandler<(string Key, Exception Error)>? SaveFailed;
    public event EventHandler<string>? SaveSucceeded;

    public bool HasFailures { get { lock (gate) return failedSaves.Count > 0; } }
    public IReadOnlyCollection<string> FailedKeys { get { lock (gate) return failedSaves.Keys.ToList(); } }

    public bool IsPending(string key) { lock (gate) return pendingCounts.ContainsKey(key); }

    public void Enqueue(string key, Func<Task> save)
    {
        lock (gate)
        {
            pendingCounts[key] = pendingCounts.GetValueOrDefault(key) + 1;
            var task = RunAfterAsync(tail, key, save);
            tail = task;
            lastSaveByKey[key] = task;
        }
    }

    /// <summary>Waits for every pending save of this key; does not throw when one failed.</summary>
    public Task WaitForAsync(string key)
    {
        lock (gate) return lastSaveByKey.GetValueOrDefault(key) ?? Task.CompletedTask;
    }

    /// <summary>Waits for everything queued; false when a failed save is left.</summary>
    public async Task<bool> FlushAsync()
    {
        Task current;
        lock (gate) current = tail;
        await current;
        return !HasFailures;
    }

    public async Task RetryFailedAsync()
    {
        List<KeyValuePair<string, Func<Task>>> retries;
        lock (gate) retries = failedSaves.ToList();
        foreach (var (key, save) in retries) Enqueue(key, save);
        await FlushAsync();
    }

    private async Task RunAfterAsync(Task previous, string key, Func<Task> save)
    {
        await Task.Yield(); // leave Enqueue's lock before running caller code
        await previous; // never faults: failures are caught below
        Exception? error = null;
        try
        {
            await save();
            lock (gate) failedSaves.Remove(key);
        }
        catch (Exception ex)
        {
            error = ex;
            lock (gate) failedSaves[key] = save;
        }
        finally
        {
            lock (gate)
            {
                if (--pendingCounts[key] == 0)
                {
                    pendingCounts.Remove(key);
                    lastSaveByKey.Remove(key);
                }
            }
        }

        // A throwing handler must not fault the chain: every later save awaits this task.
        try
        {
            if (error is null) SaveSucceeded?.Invoke(this, key);
            else SaveFailed?.Invoke(this, (key, error));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SaveQueue handler failed: {ex}");
        }
    }
}
