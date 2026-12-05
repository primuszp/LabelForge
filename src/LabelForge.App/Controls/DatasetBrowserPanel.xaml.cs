using System.Windows.Controls;

namespace LabelForge.App.Controls;

/// <summary>View for <see cref="ViewModels.DatasetViewModel"/>.</summary>
public partial class DatasetBrowserPanel : UserControl
{
    public DatasetBrowserPanel() => InitializeComponent();

    // Keyboard/prev-next navigation should keep the current image in view.
    private void ImageListOnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ImageList.SelectedItem is { } item) ImageList.ScrollIntoView(item);
    }
}
