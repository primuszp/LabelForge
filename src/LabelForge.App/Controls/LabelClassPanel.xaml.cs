using System.Windows;
using System.Windows.Controls;

namespace LabelForge.App.Controls;

/// <summary>View for <see cref="ViewModels.LabelClassesViewModel"/>.</summary>
public partial class LabelClassPanel : UserControl
{
    public LabelClassPanel() => InitializeComponent();

    private void AddLabelRowOnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true) NewLabelTextBox.Focus();
    }
}
