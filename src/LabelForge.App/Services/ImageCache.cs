using System.IO;
using System.Windows.Media.Imaging;

namespace LabelForge.App.Services;

/// <summary>Decodes images off the UI thread and keeps the most recently used ones (LRU) for instant navigation.</summary>
// shortcut: capacity counts images, not bytes; very large (100+ MP) images can use a lot of memory — switch to a byte budget if that bites.
public sealed class ImageCache(int capacity = 5)
{
    private readonly object gate = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, Task<BitmapSource> Load)>> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<(string Key, Task<BitmapSource> Load)> recency = new();

    /// <summary>Returns the frozen bitmap; cancellation only stops waiting, the decode still finishes and is cached.</summary>
    public async Task<BitmapSource> GetAsync(string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return await GetOrStart(path).WaitAsync(ct);
    }

    /// <summary>Starts background decoding for paths not cached yet; errors surface on the later <see cref="GetAsync"/>.</summary>
    public void Prefetch(IEnumerable<string> paths)
    {
        foreach (var path in paths) GetOrStart(path);
    }

    public void Invalidate(string path)
    {
        lock (gate)
        {
            if (entries.Remove(Path.GetFullPath(path), out var node)) recency.Remove(node);
        }
    }

    private Task<BitmapSource> GetOrStart(string path)
    {
        var key = Path.GetFullPath(path);
        lock (gate)
        {
            if (entries.TryGetValue(key, out var node))
            {
                recency.Remove(node);
                // A failed decode is never served from the cache: retry it.
                if (!node.Value.Load.IsFaulted && !node.Value.Load.IsCanceled)
                {
                    recency.AddFirst(node);
                    return node.Value.Load;
                }
                entries.Remove(key);
            }

            var load = Task.Run(() => Decode(key));
            entries[key] = recency.AddFirst((key, load));
            while (recency.Count > capacity)
            {
                entries.Remove(recency.Last!.Value.Key);
                recency.RemoveLast();
            }
            return load;
        }
    }

    private static BitmapSource Decode(string path)
    {
        using var stream = File.OpenRead(path);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
