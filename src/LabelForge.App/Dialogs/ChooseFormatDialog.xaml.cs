using System.Windows;
using LabelForge.Persistence;

namespace LabelForge.App.Dialogs;

/// <summary>Lets the user pick one of several annotation formats found in a folder.</summary>
public partial class ChooseFormatDialog : Window
{
    public ChooseFormatDialog(IReadOnlyList<DetectedFormat> formats, Window owner)
    {
        InitializeComponent();
        Owner = owner;
        FormatList.ItemsSource = formats;
        FormatList.SelectedIndex = 0;
    }

    public DetectedFormat? SelectedFormat => FormatList.SelectedItem as DetectedFormat;

    private void OkOnClick(object sender, RoutedEventArgs e)
    {
        if (SelectedFormat is not null) DialogResult = true;
    }
}
