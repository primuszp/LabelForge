using System.Windows.Controls;

namespace LabelForge.App.Controls;

/// <summary>View for <see cref="ViewModels.AnnotationInspectorViewModel"/>.</summary>
public partial class AnnotationInspectorPanel : UserControl
{
    public AnnotationInspectorPanel() => InitializeComponent();

    // Canvas selections should be visible in the list.
    private void AnnotationListOnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0) AnnotationList.ScrollIntoView(e.AddedItems[e.AddedItems.Count - 1]!);
    }
}
