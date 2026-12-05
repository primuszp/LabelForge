using System.Windows;
using LabelForge.App.Dialogs;
using LabelForge.Core;
using LabelForge.Persistence;
using Microsoft.Win32;

namespace LabelForge.App.Services;

public sealed class DialogService(Window owner) : IDialogService
{
    public void ShowMessage(string text, string title = "LabelForge", MessageKind kind = MessageKind.Information) =>
        MessageBox.Show(owner, text, title, MessageBoxButton.OK, kind switch
        {
            MessageKind.Warning => MessageBoxImage.Warning,
            MessageKind.Error => MessageBoxImage.Error,
            _ => MessageBoxImage.Information
        });

    public bool? AskYesNoCancel(string text, string title = "LabelForge") =>
        MessageBox.Show(owner, text, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => null
        };

    public string? OpenFile(string filter, string? title = null)
    {
        var dialog = new OpenFileDialog { Filter = filter };
        if (title is not null) dialog.Title = title;
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? SaveFile(string filter, string fileName, string? initialDirectory = null, string? title = null)
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = fileName };
        if (initialDirectory is not null) dialog.InitialDirectory = initialDirectory;
        if (title is not null) dialog.Title = title;
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? OpenFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    public IProgressWindow ShowProgress()
    {
        var dialog = new ImportProgressDialog(owner);
        dialog.Show();
        return new ProgressWindow(dialog);
    }

    public DetectedFormat? ChooseFormat(IReadOnlyList<DetectedFormat> formats)
    {
        var dialog = new ChooseFormatDialog(formats, owner);
        return dialog.ShowDialog() == true ? dialog.SelectedFormat : null;
    }

    public (IAnnotationStorePlugin Plugin, string Folder)? ShowImport(IReadOnlyList<IAnnotationStorePlugin> plugins)
    {
        var dialog = new ImportDialog(plugins, owner);
        return dialog.ShowDialog() == true && dialog.SelectedPlugin is { } plugin ? (plugin, dialog.SelectedFolder) : null;
    }

    public bool ShowAutoLabel(ImageDocument? current, IReadOnlyList<string> imagePaths, bool? preselect) =>
        new AutoLabelDialog(current, imagePaths, owner, preselect).ShowDialog() == true;

    public void ShowExport(ImageDocument document, IReadOnlyList<string> labels) =>
        new ExportDialog(document, null, labels, owner).ShowDialog();

    public bool ShowLabelMapping(LabelMappingService service, Dictionary<string, IReadOnlyList<string>> sources) =>
        new LabelMappingDialog(service, sources, owner).ShowDialog() == true;

    private sealed class ProgressWindow(ImportProgressDialog dialog) : IProgressWindow
    {
        public void Report(int value) => dialog.Report(value);
        public void Dispose() => dialog.Close();
    }
}
