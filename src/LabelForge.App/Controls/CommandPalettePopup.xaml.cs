using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LabelForge.App.Services;

namespace LabelForge.App.Controls;

/// <summary>Search box and list for the command palette; raises <see cref="Chosen"/> or <see cref="Cancelled"/>.</summary>
public partial class CommandPalettePopup : UserControl
{
    private IReadOnlyList<PaletteEntry> entries = [];

    public CommandPalettePopup() => InitializeComponent();

    public event EventHandler<PaletteEntry>? Chosen;
    public event EventHandler? Cancelled;

    /// <summary>Fills the list (fresh from the menu each time) and focuses the search box.</summary>
    public void Load(IReadOnlyList<PaletteEntry> items)
    {
        entries = items;
        FilterBox.Text = string.Empty;
        Refilter();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(FilterBox));
    }

    private void OnFilterChanged(object sender, TextChangedEventArgs e) => Refilter();

    private void Refilter()
    {
        var shown = CommandPalette.Filter(entries, FilterBox.Text);
        List.ItemsSource = shown;
        List.SelectedIndex = shown.Count > 0 ? 0 : -1;
        Placeholder.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMouseDoubleClick(object sender, MouseButtonEventArgs e) => Choose();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter: Choose(); break;
            case Key.Escape: Cancelled?.Invoke(this, EventArgs.Empty); break;
            case Key.Down: Move(1); break;
            case Key.Up: Move(-1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Move(int step)
    {
        if (List.Items.Count == 0) return;
        List.SelectedIndex = Math.Clamp(List.SelectedIndex + step, 0, List.Items.Count - 1);
        List.ScrollIntoView(List.SelectedItem);
    }

    private void Choose()
    {
        if (List.SelectedItem is PaletteEntry entry && entry.CanExecute()) Chosen?.Invoke(this, entry);
    }
}
