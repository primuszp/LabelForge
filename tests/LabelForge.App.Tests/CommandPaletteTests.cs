using System.Threading;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using LabelForge.App.Services;

namespace LabelForge.App.Tests;

public class CommandPaletteTests
{
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static PaletteEntry Entry(string title) => new(title, "File", "", () => { }, () => true);

    private static string[] Titles(IEnumerable<PaletteEntry> entries) => entries.Select(e => e.Title).ToArray();

    [Fact]
    public void Filter_Empty_ReturnsAllInOrder()
    {
        PaletteEntry[] entries = [Entry("Save"), Entry("Open"), Entry("Exit")];
        Assert.Equal(["Save", "Open", "Exit"], Titles(CommandPalette.Filter(entries, "  ")));
    }

    [Fact]
    public void Filter_PrefixBeforeWordStartBeforeSubstring()
    {
        PaletteEntry[] entries = [Entry("Automentés"), Entry("Projekt mentése"), Entry("Mentés másként"), Entry("Kilépés")];
        Assert.Equal(["Mentés másként", "Projekt mentése", "Automentés"], Titles(CommandPalette.Filter(entries, "ment")));
    }

    [Fact]
    public void Filter_IgnoresCaseAndAccents() =>
        Assert.Equal(["Mentés"], Titles(CommandPalette.Filter([Entry("Mentés"), Entry("Kilépés")], "MENTES")));

    [Fact]
    public void Filter_NoMatch_Empty() => Assert.Empty(CommandPalette.Filter([Entry("Mentés")], "xyz"));

    [Fact]
    public void FromMenu_ReadsLeavesWithGroupAndGesture() => OnSta(() =>
    {
        var recent = new MenuItem { Header = "Recent" };
        recent.Items.Add(new MenuItem { Header = "a.png" });
        var file = new MenuItem { Header = "File" };
        file.Items.Add(new MenuItem { Header = "Open", InputGestureText = "Ctrl+O", Command = new RelayCommand(() => { }) });
        file.Items.Add(new Separator());
        file.Items.Add(recent);
        var menu = new Menu();
        menu.Items.Add(file);

        var entries = CommandPalette.FromMenu(menu);

        Assert.Equal([("Open", "File", "Ctrl+O"), ("a.png", "File", "")], entries.Select(e => (e.Title, e.Group, e.Gesture)).ToArray());
    });

    [Fact]
    public void FromMenu_DisabledCommand_CanExecuteFalse() => OnSta(() =>
    {
        var ran = false;
        var file = new MenuItem { Header = "File" };
        file.Items.Add(new MenuItem { Header = "Save", Command = new RelayCommand(() => ran = true, () => false) });
        var menu = new Menu();
        menu.Items.Add(file);

        var entry = Assert.Single(CommandPalette.FromMenu(menu));

        Assert.False(entry.CanExecute());
        Assert.False(ran);
    });

    [Fact]
    public void FromMenu_CommandWithParameter_ExecutesWithIt() => OnSta(() =>
    {
        string? got = null;
        var view = new MenuItem { Header = "View" };
        view.Items.Add(new MenuItem { Header = "English", Command = new RelayCommand<string>(p => got = p), CommandParameter = "en" });
        var menu = new Menu();
        menu.Items.Add(view);

        CommandPalette.FromMenu(menu)[0].Execute();

        Assert.Equal("en", got);
    });

    [Fact]
    public void FromMenu_Checkable_TogglesIsChecked() => OnSta(() =>
    {
        var toggle = new MenuItem { Header = "Reset tool", IsCheckable = true, IsChecked = false };
        var view = new MenuItem { Header = "View" };
        view.Items.Add(toggle);
        var menu = new Menu();
        menu.Items.Add(view);

        CommandPalette.FromMenu(menu)[0].Execute();

        Assert.True(toggle.IsChecked);
    });
}

public class ShortcutSheetTests
{
    private static PaletteEntry Entry(string group, string title, string gesture) => new(title, group, gesture, () => { }, () => true);

    [Fact]
    public void Build_KeepsOnlyEntriesWithGesture_GroupedInMenuOrder()
    {
        PaletteEntry[] entries = [Entry("File", "Open", "Ctrl+O"), Entry("File", "Recent", ""), Entry("Edit", "Undo", "Ctrl+Z")];

        var groups = ShortcutSheet.Build(entries, key => key);

        Assert.Equal("File", groups[0].Title);
        Assert.Equal([("Ctrl+O", "Open")], groups[0].Items);
        Assert.Equal("Edit", groups[1].Title);
        Assert.Equal([("Ctrl+Z", "Undo")], groups[1].Items);
        Assert.Equal(3, groups.Count);
    }

    [Fact]
    public void Build_EndsWithCanvasGroup()
    {
        var groups = ShortcutSheet.Build([], key => "<" + key + ">");

        var canvas = Assert.Single(groups);
        Assert.Equal("<Help.CanvasGroup>", canvas.Title);
        Assert.Contains(canvas.Items, i => i.Gesture == "Shift+D" && i.Text.StartsWith("<Help."));
        Assert.Contains(canvas.Items, i => i.Gesture == "N" && i.Text.StartsWith("<Help."));
    }
}
