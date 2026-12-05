using LabelForge.Core;

namespace LabelForge.Persistence;

/// <summary>
/// A LabelMe JSON next to the image (&lt;name&gt;.labelforge.json) holding the whole document when the
/// workspace format cannot store all of it. It wins on load; the original format keeps writing its own part.
/// </summary>
public static class FallbackSidecar
{
    private static readonly LabelMeAnnotationStore Store = new();

    public static string PathFor(string imagePath) =>
        Path.Combine(Path.GetDirectoryName(imagePath) ?? string.Empty, Path.GetFileNameWithoutExtension(imagePath) + ".labelforge.json");

    public static bool Exists(string imagePath) => File.Exists(PathFor(imagePath));

    public static async Task<ImageDocument?> TryLoadAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        var path = PathFor(imagePath);
        if (!File.Exists(path)) return null;
        var document = await Store.LoadAsync(path, cancellationToken);
        document.Image = new ImageInfo(imagePath, document.Image?.Width ?? 0, document.Image?.Height ?? 0);
        document.AnnotationFilePath = null;
        return document;
    }

    /// <summary>
    /// The document to edit: the sidecar when it is current, else <paramref name="formatDocument"/>.
    /// The sidecar takes over the format's file path (so saves keep going to the format) and HAWKwood's mask state.
    /// </summary>
    public static async Task<ImageDocument> LoadOverAsync(string imagePath, ImageDocument formatDocument, IAnnotationStorePlugin? store,
        CancellationToken cancellationToken = default)
    {
        if (store is null || store.Id == "labelme") return formatDocument; // LabelMe holds everything; a leftover sidecar must not override it
        var path = PathFor(imagePath);
        if (!File.Exists(path)) return formatDocument;
        // A per-image format file written after the sidecar was edited elsewhere: it wins. COCO is exempt,
        // its shared JSON is flushed later than every sidecar by design.
        if (store is not CocoDatasetStore && formatDocument.AnnotationFilePath is { } formatFile && File.Exists(formatFile)
            && File.GetLastWriteTimeUtc(formatFile) > File.GetLastWriteTimeUtc(path))
            return formatDocument;

        var sidecar = await TryLoadAsync(imagePath, cancellationToken) ?? formatDocument;
        sidecar.AnnotationFilePath = formatDocument.AnnotationFilePath;
        if (store is HawkwoodAnnotationStore) HawkwoodAnnotationStore.AdoptMaskState(formatDocument, sidecar);
        return sidecar;
    }

    /// <summary>Writes the fallback when <paramref name="store"/> cannot hold the document, deletes a stale one otherwise.</summary>
    public static async Task<bool> SyncAsync(ImageDocument document, IAnnotationStorePlugin? store, CancellationToken cancellationToken = default)
    {
        if (document.Image is null) return false;
        var path = PathFor(document.Image.FilePath);
        if (store is null || store.CanStore(document))
        {
            if (File.Exists(path)) File.Delete(path); // otherwise it would bring removed items back on the next load
            return false;
        }

        var (filePath, dirty) = (document.AnnotationFilePath, document.IsDirty);
        try
        {
            await Store.SaveAsync(document, path, cancellationToken);
        }
        finally
        {
            (document.AnnotationFilePath, document.IsDirty) = (filePath, dirty);
        }
        return true;
    }
}
