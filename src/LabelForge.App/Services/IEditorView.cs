using LabelForge.Core;

namespace LabelForge.App.Services;

/// <summary>Operations that live in view controls (the canvas keeps its own undo stack, the viewport its zoom).</summary>
public interface IEditorView
{
    void Undo();
    void Redo();
    void SelectAll();
    void DeleteSelected();
    void DeleteAll();
    void PasteAnnotations(IEnumerable<Annotation> annotations);
    void FitImageToWindow();
    void ResetZoom();
    bool HasSelection { get; }
    void RelabelSelected(string label, string colorHex);
}
