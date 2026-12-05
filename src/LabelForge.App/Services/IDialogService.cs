using LabelForge.Core;
using LabelForge.Persistence;

namespace LabelForge.App.Services;

public enum MessageKind { Information, Warning, Error }

/// <summary>Everything a ViewModel needs from windows and dialogs, so ViewModels never touch WPF types.</summary>
public interface IDialogService
{
    void ShowMessage(string text, string title = "LabelForge", MessageKind kind = MessageKind.Information);
    /// <summary>true = Yes, false = No, null = Cancel.</summary>
    bool? AskYesNoCancel(string text, string title = "LabelForge");
    string? OpenFile(string filter, string? title = null);
    string? SaveFile(string filter, string fileName, string? initialDirectory = null, string? title = null);
    string? OpenFolder(string title);
    /// <summary>Shows a progress window; dispose the result to close it.</summary>
    IProgressWindow ShowProgress();
    /// <summary>Picks one of several formats found in a folder; null = cancelled.</summary>
    DetectedFormat? ChooseFormat(IReadOnlyList<DetectedFormat> formats);
    (IAnnotationStorePlugin Plugin, string Folder)? ShowImport(IReadOnlyList<IAnnotationStorePlugin> plugins);
    bool ShowAutoLabel(ImageDocument? current, IReadOnlyList<string> imagePaths, bool? preselect);
    void ShowExport(ImageDocument document, IReadOnlyList<string> labels);
    bool ShowLabelMapping(LabelMappingService service, Dictionary<string, IReadOnlyList<string>> sources);
}

public interface IProgressWindow : IProgress<int>, IDisposable;
