using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using LabelForge.App.Services;
using LabelForge.App.ViewModels;
using LabelForge.Core;

namespace LabelForge.App;

/// <summary>View only: binds to <see cref="MainViewModel"/> and adapts the canvas/viewport controls to <see cref="IEditorView"/>.</summary>
public partial class MainWindow : Window, IEditorView
{
    private readonly MainViewModel viewModel;
    private bool closeReady;

    public MainWindow()
    {
        InitializeComponent();
        var toasts = new ToastsViewModel();
        viewModel = new MainViewModel(new DialogService(this, toasts)) { Editor = this, Toasts = toasts };
        var toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        toastTimer.Tick += (_, _) => toasts.Expire(DateTime.UtcNow);
        toastTimer.Start();
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Close();

        AnnotationCanvas.LabelStyleProvider = viewModel.GetLabelStyle;
        AnnotationCanvas.AnnotationCreated += (_, annotation) => viewModel.OnAnnotationCreated(annotation);
        AnnotationCanvas.InteractionHintChanged += (_, text) => viewModel.Status.HintText = text;
        MiniMap.SetViewport(Viewport);

        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsShortcutSheetOpen) && viewModel.IsShortcutSheetOpen) LoadShortcutSheet();
            if (e.PropertyName is nameof(MainViewModel.IsDatasetPanelVisible) or nameof(MainViewModel.IsInspectorVisible)) ApplyPanelColumns();
        };
        CommandPaletteView.Cancelled += (_, _) => viewModel.IsCommandPaletteOpen = false;
        CommandPaletteView.Chosen += (_, entry) =>
        {
            viewModel.IsCommandPaletteOpen = false;
            // after the popup is gone, so a command that opens a dialog does not start under it
            Dispatcher.BeginInvoke(DispatcherPriority.Input, entry.Execute);
        };

        ApplyPanelColumns();
        _ = viewModel.InitializeAsync();
    }

    private void OnToastClose(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Toast toast }) viewModel.Toasts.Dismiss(toast);
    }

    // ── Pure view input ──

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.F1 || (e.Key == Key.Escape && viewModel.IsShortcutSheetOpen))
        {
            viewModel.IsShortcutSheetOpen = e.Key == Key.F1 && !viewModel.IsShortcutSheetOpen;
            e.Handled = true;
            return;
        }
        // Single-key shortcuts must not steal typing from text boxes, so they live here and not in Window.InputBindings.
        // The class picker popup handles its own keys.
        if (e.OriginalSource is TextBoxBase || viewModel.IsClassPickerOpen || viewModel.IsCommandPaletteOpen) return;
        if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key is >= Key.D1 and <= Key.D9)
        {
            if (viewModel.ToggleImageTag(e.Key - Key.D0)) e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key == Key.M)
        {
            viewModel.ActiveTool = LabelForge.Tools.AnnotationTool.Eraser;
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key == Key.D)
        {
            viewModel.Dataset.NextUnlabeledCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (viewModel.HandleShortcut(e.Key)) e.Handled = true;
    }

    private void AnnotationCanvasOnMouseMove(object sender, MouseEventArgs e)
    {
        var position = e.GetPosition(AnnotationCanvas);
        viewModel.Status.SetCursor(position.X, position.Y);
    }

    private void AnnotationCanvasOnMouseUp(object sender, MouseButtonEventArgs e) => viewModel.RefreshTitle();

    private async void WindowOnClosing(object? sender, CancelEventArgs e)
    {
        if (closeReady) return;
        // Closing cannot await: cancel, let the view model save, then close for real.
        e.Cancel = true;
        if (!await viewModel.PrepareCloseAsync()) return;
        closeReady = true;
        _ = Dispatcher.BeginInvoke(Close);
    }

    // "?" arrives as text, so it works whatever key the keyboard layout puts it on.
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (e.Text != "?" || e.OriginalSource is TextBoxBase || viewModel.IsClassPickerOpen || viewModel.IsCommandPaletteOpen) return;
        viewModel.ToggleShortcutSheetCommand.Execute(null);
        e.Handled = true;
    }

    private GridLength datasetWidth = new(220), inspectorWidth = new(280);

    /// <summary>A hidden panel gives its column (and its minimum width) to the canvas; showing it restores the last width.</summary>
    private void ApplyPanelColumns()
    {
        Collapse(DatasetColumn, viewModel.IsDatasetPanelVisible, ref datasetWidth, 160);
        Collapse(InspectorColumn, viewModel.IsInspectorVisible, ref inspectorWidth, 200);
    }

    private static void Collapse(ColumnDefinition column, bool visible, ref GridLength remembered, double minWidth)
    {
        if (visible)
        {
            column.MinWidth = minWidth;
            column.Width = remembered;
        }
        else if (column.Width.Value > 0)
        {
            remembered = column.Width;
            column.MinWidth = 0;
            column.Width = new GridLength(0);
        }
    }

    private void ShortcutSheetOnMouseDown(object sender, MouseButtonEventArgs e) => viewModel.IsShortcutSheetOpen = false;

    private void LoadShortcutSheet() =>
        ShortcutSheetView.Load(ShortcutSheet.Build(CommandPalette.FromMenu(MainMenu), key => TryFindResource(key) as string ?? key));

    private void CommandPaletteOnOpened(object? sender, EventArgs e) => CommandPaletteView.Load(CommandPalette.FromMenu(MainMenu));

    // ── Quick class picker: focus and keys only, the choice is the view model's ──

    private void ClassPickerOnOpened(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(ClassPickerFilterBox));

    private void ClassPickerOnMouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        viewModel.AssignPickedClassCommand.Execute(ClassPickerList.SelectedItem);

    private void ClassPickerOnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                viewModel.AssignPickedClassCommand.Execute(ClassPickerList.SelectedItem ?? viewModel.ClassPickerItems.Cast<object>().FirstOrDefault());
                break;
            case Key.Escape:
                viewModel.IsClassPickerOpen = false;
                break;
            case Key.Down when e.OriginalSource is TextBoxBase && ClassPickerList.Items.Count > 0:
                ClassPickerList.SelectedIndex = 0;
                ((ListBoxItem?)ClassPickerList.ItemContainerGenerator.ContainerFromIndex(0))?.Focus();
                break;
            case >= Key.D1 and <= Key.D9:
                var hotKey = e.Key - Key.D0;
                viewModel.AssignPickedClassCommand.Execute(viewModel.Labels.Classes.FirstOrDefault(c => c.HotKey == hotKey));
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // ── IEditorView ──

    public void Undo() => AnnotationCanvas.Undo();
    public void Redo() => AnnotationCanvas.Redo();
    public void SelectAll() => AnnotationCanvas.SelectAll();
    public void DeleteSelected() => AnnotationCanvas.DeleteSelected();
    public void DeleteAll() => AnnotationCanvas.DeleteAll();
    public void PasteAnnotations(IEnumerable<Annotation> annotations) => AnnotationCanvas.PasteAnnotations(annotations);
    public void ResetZoom() => Viewport.ResetView();
    public bool HasSelection => AnnotationCanvas.HasSelection;
    public void RelabelSelected(string label, string colorHex) => AnnotationCanvas.RelabelSelected(label, colorHex);

    public void FitImageToWindow() =>
        // Wait for layout: a freshly bound image has no size yet.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (viewModel.Image is not { } image) return;
            var panelWidth = (viewModel.IsDatasetPanelVisible ? 224 : 0) + (viewModel.IsInspectorVisible ? 284 : 0);
            Viewport.FitTo(new Size(image.PixelWidth, image.PixelHeight),
                new Size(ActualWidth - panelWidth - 30, ActualHeight - 100));
        });
}
