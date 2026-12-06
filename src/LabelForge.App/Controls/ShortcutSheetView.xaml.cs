using System.Windows.Controls;
using LabelForge.App.Services;

namespace LabelForge.App.Controls;

/// <summary>The F1 / ? overlay listing every keyboard shortcut.</summary>
public partial class ShortcutSheetView : UserControl
{
    public ShortcutSheetView() => InitializeComponent();

    public void Load(IReadOnlyList<ShortcutGroup> groups) => Groups.ItemsSource = groups;
}
