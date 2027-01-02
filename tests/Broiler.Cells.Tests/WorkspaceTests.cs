using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Windowing;
using Broiler.Input.Keyboard;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.ColorDialog.Standard;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.TabView.Standard;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>Where the focus is, what a screen reader hears, what the footer says, and how much room the sheet gets.</summary>
public sealed class WorkspaceTests
{
    public static TheoryData<string, string, string> FirstFields => new()
    {
        { "data.validation", "Source", "" },
        { "format.conditional.equal-to", "Value", "" },
        { "data.sort", "Column of level 1: Item", "" },
        { "edit.find", "Find text", "" },
        { "edit.insert-note", "Note text", "" },
        { "insert.hyperlink", "Link address", "" },
    };

    [Theory, MemberData(nameof(FirstFields))]
    public void TheFocusThatWindowsReportsIsTheFieldWithTheCaret(string command, string name, string value)
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Run(command);
        Assert.Equal(name, stage.Focus.Name);
        Assert.Equal(value, stage.Focus.Value ?? "");
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
        Assert.Equal("Sheet", stage.Focus.Name);
    }

    [Fact]
    public void WhatIsTypedIsReportedAsTheValue()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Press("Ctrl+F");
        stage.Type("Pens");
        Assert.Equal(("Find text", "Pens"), stage.Focus);
        stage.Press("Escape", "F2");
        Assert.Equal(("Cell B2", "12"), stage.Focus);
        stage.Press("Escape");
        stage.Click(stage.View.CellEditLine.EditBox);
        Assert.Equal(("Cell content editor", "12"), stage.Focus);
    }

    [Fact]
    public void ScreenReadersDoNotSeeClosedPanels()
    {
        using var stage = new CellsStage();
        string[] names = ["Source", "Find text", "Note text", "Link address", "Search values", "Apply validation", "Close message"];
        Assert.Empty(SemanticNames(stage).Intersect(names));
        stage.Press("Ctrl+F");
        Assert.Contains("Find text", SemanticNames(stage));
        stage.Press("Escape");
        Assert.DoesNotContain("Find text", SemanticNames(stage));
    }

    private static List<string> SemanticNames(CellsStage stage)
    {
        List<string> names = [];
        Collect(stage.App.RootWindow.GetSemanticNode());
        return names;

        void Collect(UiSemanticNode node)
        {
            names.Add(node.Name ?? string.Empty);
            foreach (var child in node.Children)
                Collect(child);
        }
    }

    public static TheoryData<string> Panels => [.. OpenPanels.PanelNames];

    /// <summary>
    /// Everything that does not say it is enabled is read as "unavailable", also a whole panel. The labels of the toolkit
    /// never say it, but the keyboard does not stop at them.
    /// </summary>
    [Theory, MemberData(nameof(Panels))]
    public void NoPartOfAPanelIsCalledUnavailable(string name)
    {
        using var stage = OpenPanels.Open(name, 1000, 400, out var panel);
        Assert.All(CellsStage.Descendants(panel).Prepend(panel).Where(CellsStage.IsShown), part =>
        {
            var node = part.GetSemanticNode();
            bool isDisabled = part is StandardButton { IsEnabled: false } or StandardComboBox { IsEnabled: false };
            Assert.True(isDisabled || node.Role is UiSemanticRole.Generic or UiSemanticRole.Label || node.State.HasFlag(UiSemanticState.Enabled),
                $"{node.Role} {node.Name} is unavailable.");
        });
    }

    /// <summary>On a phone, the keyboard takes the lower part of the window as soon as a cell is being edited.</summary>
    [Theory]
    [InlineData("A18")]
    [InlineData("C3")]
    public void TheEditedCellStaysInSightWhenTheKeyboardAppears(string cell)
    {
        using var stage = new CellsStage(new SheetModel(100, 20), 411, 840, compactMode: true);
        stage.DoubleClick(stage.CellPoint(cell));
        Assert.True(stage.View.CellControl.IsEditing);
        stage.Resize(411, 520);
        var editor = stage.Session.FocusedElement!.GetVisibleBounds();
        Assert.True(editor.Height >= 20 && editor.Bottom <= 520, $"The editor is at {editor}.");
        stage.Type("x");
        stage.Press("Enter");
        Assert.Equal("x", stage.Sheet[CellsFixtures.Range(cell).StartRow, CellsFixtures.Range(cell).StartCol]);
    }

    /// <summary>A phone in landscape has about this height left above its keyboard.</summary>
    [Theory]
    [InlineData(860, 126)]
    [InlineData(1000, 150)]
    [InlineData(360, 300)]
    public void InALowWindowTheCellsKeepTheirRoom(double width, double height)
    {
        using var stage = new CellsStage(new SheetModel(100, 20), 411, 840, compactMode: true);
        stage.DoubleClick(stage.CellPoint("B18"));
        stage.Resize(width, height);
        Assert.True(stage.Session.FocusedElement!.GetVisibleBounds().Height >= 20, "The edited cell is hidden.");
        Assert.True(stage.View.CellEditLine.EditBox.GetVisibleBounds().Height >= 20, "The formula bar is hidden.");

        UiElement[] shown = [.. stage.View.Children.Where(CellsStage.IsShown)];
        Assert.All(shown, a => Assert.All(shown.Where(b => b != a), b => Assert.True(a.Bounds.Intersect(b.Bounds).IsEmpty, $"{a.GetType().Name} at {a.Bounds} covers {b.GetType().Name} at {b.Bounds}.")));
        Assert.All(shown, a => Assert.True(a.Bounds.Bottom <= height + 0.5, $"{a.GetType().Name} ends at {a.Bounds.Bottom}."));

        // The worksheet tabs draw their captions even without a size.
        var tabs = stage.Find<StandardTabView>("Worksheets");
        Assert.True(CellsStage.IsShown(tabs) || tabs.Bounds.Top >= height, $"A tab is drawn at {tabs.Bounds}.");

        // What gave way comes back with the focus, and goes again.
        stage.Press("Enter");
        for (int i = 0; i < 6 && stage.Session.FocusedElement != stage.View.Menu; i++)
            stage.Press("F6");
        Assert.True(CellsStage.IsShown(stage.View.Menu));
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void AFieldStaysWhileTheKeyboardIsOpenForIt()
    {
        using var stage = new CellsStage(width: 360, height: 640, compactMode: true);
        var code = stage.Edit("Number format code");
        stage.Click(code);
        stage.Resize(360, 300);
        Assert.Same(code, stage.Session.FocusedElement);
        Assert.True(code.GetVisibleBounds().Height >= 20);
    }

    /// <summary>A phone has no Enter key. Its on-screen keyboard sends a line break as text.</summary>
    [Fact]
    public void EnterOnAnOnScreenKeyboardWorksLikeTheKey()
    {
        using var stage = new CellsStage(width: 411, height: 840, compactMode: true);
        stage.Select("C3");
        stage.Type("hello\n");
        Assert.False(stage.View.CellControl.IsEditing);
        Assert.Equal("hello", stage.Sheet[2, 2]);

        stage.Press("Ctrl+F");
        stage.Type("Pens\n");
        Assert.Equal("A3", stage.View.AddressText);
        stage.Press("Escape");

        // With a hardware keyboard the same text follows the key, and must not count twice.
        stage.Select("D4");
        stage.Type("x");
        stage.PressNamed("Enter", 66, text: "\n");
        Assert.Equal("x", stage.Sheet[3, 3]);

        stage.Press("Ctrl+Z");
        Assert.Equal(("", "hello"), (stage.Sheet[3, 3], stage.Sheet[2, 2]));
    }

    [Fact]
    public void TheSheetSaysWhichCellIsActive()
    {
        using var stage = new CellsStage();
        string? Description() => stage.View.CellControl.Grid.GetSemanticNode().Description;
        stage.Select("A3");
        Assert.Equal("A3 Pens", Description());
        stage.Press("Right", "Right");
        Assert.Equal("C3 empty", Description());
        stage.Type("new");
        stage.Press("Enter");
        Assert.Equal("C3 new", Description());
    }

    [Fact]
    public void EveryButtonSaysInWordsWhatItDoes()
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        foreach (string command in new[] { "", "data.sort", "data.validation", "format.conditional.manage", "edit.replace", "edit.insert-note", "insert.hyperlink" })
        {
            if (command.Length > 0)
                stage.Run(command);
            string?[] names = [.. CellsStage.Descendants(stage.View).OfType<StandardButton>()
                .Where(b => b.Visibility == UiVisibility.Visible && (CellsStage.IsShown(b) || b.Parent == stage.View.Toolbar)).Select(b => b.GetSemanticNode().Name)];
            Assert.All(names, name => Assert.True(name?.Count(char.IsLetter) >= 2, $"A button is called '{name}'"));

            // Two buttons with the same name could not be told apart.
            Assert.Empty(names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key));
        }
    }

    [Fact]
    public void F6WalksThroughTheAreasAndBack()
    {
        using var stage = new CellsStage();
        string[] forward = ["Worksheets", "Main menu", "New spreadsheet", "Cell content editor", "Cell entry mode: Auto", "Sheet"];
        string?[] Walk(string key) => [.. Enumerable.Range(0, forward.Length).Select(_ =>
        {
            stage.Press(key);
            return stage.Session.FocusedElement!.AccessibleName;
        })];

        Assert.Equal(forward, Walk("F6"));
        Assert.Equal(forward.Reverse().Skip(1).Append("Sheet"), Walk("Shift+F6"));

        // An open panel is an area too, so there is a way back into it from the sheet.
        stage.Press("Ctrl+F");
        stage.View.CellControl.Grid.Focus();
        stage.Press("F6", "F6");
        Assert.Equal("Find text", stage.Focus.Name);
    }

    [Fact]
    public void EscapeLeadsBackToTheSheetFromEveryArea()
    {
        using var stage = new CellsStage();
        for (int area = 1; area <= 5; area++)
        {
            stage.Press([.. Enumerable.Repeat("F6", area)]);
            string? name = stage.Session.FocusedElement?.AccessibleName;
            stage.Press("Escape");
            Assert.True(stage.IsFocusOnSheet, $"Escape stays in {name}.");
        }

        stage.Press("F6", "F6", "Enter", "Down", "Escape"); // Closes the menu first.
        Assert.False(stage.View.Menu.IsOpen);
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void TheMenuWorksWithoutAMouse()
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        using var before = stage.Render();
        stage.Press("F6", "F6");
        Assert.Equal("Main menu", stage.Focus.Name);
        using var focused = stage.Render();
        var file = stage.View.Menu.TopLevelBounds[0];
        Assert.Contains(Enumerable.Range((int)file.Left, (int)file.Width), x => before.GetPixel(x, (int)file.Top + 2) != focused.GetPixel(x, (int)file.Top + 2));

        // File, Edit, Insert, View, Format, Data.
        stage.Press("Enter", "Right", "Right", "Right", "Right", "Right");
        for (int i = 0; i < 20 && stage.View.Menu.Items[5].Children[stage.View.Menu.SelectedPath.ElementAtOrDefault(1)].Text != "Sort..."; i++)
            stage.Press("Down");
        stage.Press("Enter");
        Assert.True(stage.View.IsSortDialogVisible);
        Assert.Equal("Column of level 1: Item", stage.Focus.Name);
    }

    [Fact]
    public void TheToolbarIsOneStopForTabAndTheArrowsMoveAlongIt()
    {
        using var stage = new CellsStage();
        stage.Press("F6", "F6", "F6");
        Assert.Equal("New spreadsheet", stage.Focus.Name);
        stage.Press("Right", "Right");
        Assert.Equal("Save / export", stage.Focus.Name);
        stage.Press("Tab");
        Assert.Equal("Cell content editor", stage.Focus.Name);
        stage.Press("Shift+Tab");
        Assert.Equal("Save / export", stage.Focus.Name);
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void AToolbarButtonKeepsTheFocusForTheKeyboardAndReturnsItAfterAClick()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Click(stage.Button("Bold"));
        Assert.True(stage.Sheet.GetContent(1, 1).Font.Bold);
        Assert.True(stage.IsFocusOnSheet);
        stage.Type("7"); // So typing goes on in the cell.
        stage.Press("Enter");
        Assert.Equal("7", stage.Sheet[1, 1]);

        stage.Press("F6", "F6", "F6");
        for (int i = 0; i < 40 && stage.Focus.Name?.StartsWith("Italic", StringComparison.Ordinal) != true; i++)
            stage.Press("Right");
        stage.Press("Enter");
        Assert.True(stage.Sheet.GetContent(1, 1).Font.Italic);
        Assert.Equal("Italic, on", stage.Focus.Name);
    }

    /// <summary>A menu gives the focus back to where it was, which may be closed by then.</summary>
    [Fact]
    public void TheFocusNeverStaysOnSomethingHidden()
    {
        using var stage = new CellsStage();

        // The editor of a cell, after a command from the menu finished it.
        stage.Select("C3");
        stage.Type("new");
        stage.Choose("Enter", "Format", "Bold");
        Assert.Equal(stage.View.CellControl.Grid, stage.Session.FocusedElement);
        stage.Press("Down");
        Assert.Equal(("new", "C4"), (stage.Sheet[2, 2], stage.View.CellControl.SelectedCell?.ToAddress()));

        // A button that no longer fits.
        stage.Press("F6", "F6", "F6");
        var button = Assert.IsType<Broiler.UI.Button.Standard.StandardButton>(stage.Session.FocusedElement);
        stage.Press("End");
        stage.Resize(390, 400);
        Assert.True(CellsStage.IsShown(stage.Session.FocusedElement!), $"{stage.Session.FocusedElement!.AccessibleName} after {button.AccessibleName}");

        // A dialog from the menu. Escape closes the rest of the toolbar that End has opened.
        stage.Resize(1000, 400);
        stage.Press("Escape");
        stage.Choose("Enter", "Help", "About");
        Assert.Contains(stage.Session.FocusedElement, CellsStage.Descendants(stage.Session.ModalElement!));
    }

    [Fact]
    public void TheFocusStaysInsideAQuestion()
    {
        using var stage = new CellsStage();
        stage.Sheet.SetInput(5, 5, "x");
        stage.Run("file.exit");
        Assert.Equal("Save", stage.Focus.Name);
        List<string?> visited = [];
        for (int i = 0; i < 4; i++)
        {
            stage.Press("Tab");
            visited.Add(stage.Focus.Name);
        }

        Assert.Equal(["Discard", "Cancel", "Save", "Discard"], visited);
        stage.Press("Left", "Left");
        Assert.Equal("Cancel", stage.Focus.Name);
        stage.Press("F6", "Ctrl+B", "Ctrl+N"); // Nothing behind it listens.
        Assert.NotNull(stage.Question);
        Assert.False(stage.Sheet.GetContent(0, 0).Font.Bold);
        stage.Press("Enter");
        Assert.Null(stage.Question);
        Assert.Equal(0, stage.Exits);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Theory]
    [InlineData("menu")]
    [InlineData("key")]
    public void EachDialogStartsWithTheFocusOnItsFirstControl(string way)
    {
        using var file = new TemporaryFile("other.csv", "keep me");
        using var stage = new CellsStage();
        stage.Sheet.SetInput(5, 5, "x");
        if (way == "menu")
            stage.Choose("Enter", "File", stage.View.Menu.Items[0].Children.Single(i => i.Id == "file.save-as").Text);
        else
            stage.Press("Ctrl+Shift+S");
        Assert.Same(stage.FileDialog!.FileNameEdit, stage.Session.FocusedElement);
        stage.ChooseFile(file.Path);
        Assert.Equal("Cancel", stage.Focus.Name); // It would replace a file, so the harmless answer comes first.
        stage.Press("Tab", "Tab", "Enter"); // Choose another name.
        Assert.Same(stage.FileDialog!.FileNameEdit, stage.Session.FocusedElement);
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
    }

    [Theory]
    [InlineData("Help", "About", "OK")]
    [InlineData("Format", "Cell Appearance...", "Text color…")]
    public void EveryDialogCanBeUsedWithoutAClickIntoIt(string menu, string item, string first)
    {
        using var stage = new CellsStage();
        stage.Choose("Enter", menu, item);
        Assert.Equal(first, stage.Focus.Name);
        stage.Press("Escape");
        Assert.Null(stage.Session.ModalElement);
        Assert.True(stage.IsFocusOnSheet);

        stage.Press("F6"); // The same from a key or a button, where no menu is involved.
        stage.Run(menu == "Help" ? "help.about" : "format.appearance");
        Assert.Equal(first, stage.Focus.Name);
        if (menu == "Format")
        {
            stage.Press("Enter");
            var colors = Assert.IsType<StandardColorDialog>(stage.Session.ModalElement);
            Assert.Contains(stage.Session.FocusedElement, CellsStage.Descendants(colors));
            stage.Press("Escape");
            Assert.Equal(first, stage.Focus.Name);
        }

        stage.Press("Escape");
        Assert.Null(stage.Session.ModalElement);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Theory]
    [InlineData("file.open")]
    [InlineData("file.save-as")]
    [InlineData("help.about")]
    [InlineData("format.appearance")]
    [InlineData("format.appearance", "Enter")] // The color selection.
    public void EveryControlOfADialogSaysInWordsWhatItIs(string command, string? key = null)
    {
        using var stage = new CellsStage();
        stage.Run(command);
        if (key is not null)
            stage.Press(key);
        var controls = CellsStage.Descendants(stage.Session.ModalElement!).Where(c => c.CanFocus && CellsStage.IsShown(c)).ToArray();
        Assert.NotEmpty(controls);
        Assert.All(controls, c => Assert.True(c.GetSemanticNode().Name?.Count(char.IsLetter) >= 2, $"A {c.GetType().Name} is called '{c.GetSemanticNode().Name}'"));
    }

    [Fact]
    public void TheNameOfTheFileTypeFollowsTheChoice()
    {
        using var stage = new CellsStage();
        stage.Run("file.save-as");
        var types = stage.FileDialog!.FileTypeComboBox;
        Assert.Equal("File type: CSV Files (*.csv)", types.AccessibleName);
        types.SelectedIndex = types.Items.ToList().FindIndex(i => i.Text.Contains(".xlsx", StringComparison.Ordinal));
        Assert.Equal("File type: " + types.SelectedItem!.Text, types.AccessibleName);
    }

    [Fact]
    public void EnterClosesTheAboutDialog()
    {
        using var stage = new CellsStage();
        var opened = new List<Uri>();
        stage.View.OpenUrl = opened.Add;
        stage.Run("help.about");
        stage.Press("Enter");
        Assert.Null(stage.Session.ModalElement);
        Assert.Empty(opened);
    }

    [Fact]
    public void TypingWorksFromTheStart()
    {
        using var stage = new CellsStage();
        var cell = Assert.NotNull(stage.View.CellControl.SelectedCell);
        stage.Type("first");
        stage.Press("Enter");
        Assert.Equal("first", stage.Sheet.GetEditText(cell.Row, cell.Column));
    }

    [Fact]
    public void PrintingNamesWhatItDoes()
    {
        using var stage = new CellsStage();
        stage.Press("Ctrl+P");
        Assert.Equal("Export as PDF", stage.FileDialog!.Title);
    }

    [Theory]
    [InlineData("Ctrl+Shift+S", "report.csv")]
    [InlineData("Ctrl+P", "report.pdf")]
    public void TypingReplacesTheSuggestedFileName(string key, string name)
    {
        using var stage = new CellsStage();
        stage.Press(key);
        stage.Type("report");
        Assert.Equal(name, stage.FileDialog!.FileNameEdit.Text);
    }

    [Fact]
    public void TabWorksInTheFileDialog()
    {
        using var stage = new CellsStage();
        stage.Press("Ctrl+O");
        var first = stage.Session.FocusedElement;
        Assert.IsType<StandardEdit>(first);
        stage.Press("Tab");
        Assert.NotSame(first, stage.Session.FocusedElement);
        Assert.Contains(stage.Session.FocusedElement, CellsStage.Descendants(stage.FileDialog!));
        stage.Press("Shift+Tab");
        Assert.Same(first, stage.Session.FocusedElement);
    }

    [Theory]
    [InlineData("A1", "A1 · 1 cell")]
    [InlineData("A1:B3", "A1:B3 · 6 cells")]
    [InlineData("B3:A1", "A1:B3 · 6 cells")]
    public void TheFooterSaysWhatIsSelected(string range, string expected)
    {
        using var stage = new CellsStage();
        stage.Select(range);
        Assert.Equal(expected, stage.View.SelectionSummary);
        Assert.Contains(stage.View.AddressText, new[] { "A1", "B3" }); // The formula bar keeps the active cell.
        Assert.Equal(stage.View.AddressText, stage.View.CellEditLine.AddressText);
    }

    [Fact]
    public void WholeRowsAndColumnsAreCountedToo()
    {
        using var stage = new CellsStage();
        var grid = stage.View.CellControl.Grid;
        grid.SelectRow(2);
        Assert.Equal("Row 3 · 100 cells", stage.View.SelectionSummary);
        grid.SelectRow(4, extend: true);
        Assert.Equal("3:5 · 300 cells", stage.View.SelectionSummary);
        grid.SelectColumn(1);
        Assert.Equal("Column B · 100 cells", stage.View.SelectionSummary);
        grid.SelectColumn(3, toggle: true);
        Assert.Equal("2 columns · 200 cells", stage.View.SelectionSummary);
        stage.View.CellControl.SelectAll();
        Assert.Equal("A1:CV100 · 10,000 cells", stage.View.SelectionSummary);
    }

    [Fact]
    public void ASelectionChangeIsAnnounced()
    {
        using var stage = new CellsStage();
        var heard = Listen(stage);
        stage.Press("Down");
        Assert.Contains("A2 Paper", heard);
        stage.Press("Shift+Right");
        Assert.Contains("A2:B2 · 2 cells", heard);
        stage.Press("Ctrl+F");
        stage.Type("Pens");
        Assert.Contains("1 match", heard);
        stage.Press("Enter");
        Assert.Contains("1 of 1", heard);
        stage.Press("Escape");
        stage.Run("data.validation");
        stage.Press("Enter");
        Assert.Contains(heard, h => h.Contains("Enter the allowed items", StringComparison.Ordinal));
    }

    /// <summary>Collects what a screen reader would say on its own.</summary>
    private static List<string> Listen(CellsStage stage)
    {
        List<string> heard = [];
        stage.Session.SemanticChanged += (_, e) =>
        {
            if (e.Change == UiSemanticChangeKind.StatusAnnounced)
                heard.Add(e.Message!);
        };
        return heard;
    }

    [Fact]
    public void AnOpenMenuSaysWhatIsHighlighted()
    {
        using var stage = new CellsStage();
        var heard = Listen(stage);
        string[] After(params string[] keys)
        {
            heard.Clear();
            stage.Press(keys);
            return [.. heard];
        }

        Assert.Equal(["File menu"], After("F6", "F6"));
        Assert.Equal(["New, Ctrl+N"], After("Enter", "Down"));
        Assert.Equal(["Open, Ctrl+O"], After("Down"));
        Assert.Equal(["Edit menu"], After("Right"));
        Assert.Equal(["Cut, Ctrl+X"], After("Down")); // Undo and Redo come first, but there is nothing to undo.
        Assert.Equal(["Insert menu", "View menu", "Format menu", "Data menu"], After("Right", "Right", "Right", "Right"));
        Assert.Equal("Group & Outline, submenu", After("Up")[^1]);
        Assert.NotEqual("Group & Outline, submenu", Assert.Single(After("Enter")));
    }

    [Fact]
    public void AnOpenListSaysWhatIsHighlighted()
    {
        using var stage = new CellsStage();
        stage.TabFromAreaTo("Cell entry mode");
        string[] modes = [.. Assert.IsType<StandardComboBox>(stage.Session.FocusedElement).Items.Select(i => i.Text)];
        var heard = Listen(stage);
        stage.Press("Down", "Down", "Down", "Up");
        Assert.Equal([modes[0], modes[1], modes[2], modes[1]], heard);
    }

    [Theory]
    [InlineData(1000, 400)]
    [InlineData(1920, 1000)]
    [InlineData(700, 400)]
    [InlineData(390, 640)]
    public void AMessageUsesTheRoomAndCanBeReadInFull(double width, double height)
    {
        using var stage = new CellsStage(width: width, height: height, compactMode: width < 400);
        string long1 = "There is not enough space on the disk. " + string.Join(' ', Enumerable.Repeat("/a/long/folder/name", 20));
        stage.View.DocumentWriter = (_, _) => throw new IOException(long1);
        stage.Sheet.SetInput(5, 5, "x");
        stage.Press("Ctrl+S");
        stage.ChooseFile(Path.Combine(Path.GetTempPath(), "never-written.xlsx"));

        // The failure is shown completely at once, and it does not go away by itself.
        var message = stage.View.MessageDialog;
        Assert.Contains(long1, message.MessageText);
        stage.View.RecalculateWorkbook();
        stage.Select("B2");
        Assert.True(message.IsPanelVisible);
        stage.Click(message.CloseButton);

        // Afterwards the footer still has it, as wide as it gets, with a way to read the rest.
        var status = stage.View.StatusLabel;
        var summary = stage.View.AddressLabel;
        Assert.Contains(long1, stage.View.StatusText);
        var more = stage.Button("Read the whole message");
        Assert.True(CellsStage.IsShown(more));
        Assert.True(status.Bounds.Left >= summary.Bounds.Right);
        Assert.True(status.Bounds.Right <= more.Bounds.Left);
        Assert.True(status.Bounds.Width > width - summary.Bounds.Width - 260, $"{status.Bounds.Width} of {width}");

        // With the keyboard.
        for (int i = 0; i < 12 && stage.Session.FocusedElement != more; i++)
            stage.Press("Shift+F6");
        stage.Press("Enter");
        Assert.True(message.IsPanelVisible);
        Assert.Contains(long1, message.MessageText);
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void AShortMessageNeedsNoButton()
    {
        using var stage = new CellsStage();
        Assert.False(CellsStage.IsShown(stage.Button("Read the whole message")));
    }

    [Fact]
    public void AConfirmationStaysUntilItIsAnswered()
    {
        using var stage = new CellsStage();
        stage.View.AddWorksheet();
        stage.Click(stage.Button("Remove worksheet"));
        string question = stage.View.StatusText;
        Assert.StartsWith("Remove worksheet “Sheet1”", question);

        // Other messages do not push it aside.
        stage.Select("B2");
        stage.Press("Ctrl+U", "F9");
        Assert.Equal(question, stage.View.StatusText);
        stage.Press("Ctrl+PageUp");
        Assert.NotEqual(question, stage.View.StatusText);
        Assert.Equal("Remove", stage.Button("Remove worksheet").Text);
        Assert.Equal(2, stage.View.Workbook.Sheets.Count);
    }

    [Fact]
    public void FormattingButtonsShowTheStateOfTheActiveCell()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        var bold = stage.Button("Bold");
        var plain = bold.Background;
        stage.Press("Ctrl+B");
        Assert.Equal("Bold, on", bold.AccessibleName);
        Assert.NotEqual(plain, bold.Background);
        stage.Press("Down");
        Assert.Equal("Bold", bold.AccessibleName);
        Assert.Equal(plain, bold.Background);
        stage.Run("format.align-center");
        Assert.NotNull(stage.Button("Align center, on"));
        Assert.NotNull(stage.Button("Align left"));
        stage.Press("Ctrl+Z", "Up");
        Assert.NotNull(stage.Button("Align left, on"));
        Assert.Equal("Bold, on", bold.AccessibleName);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(700)]
    [InlineData(390)]
    public void HiddenToolbarButtonsAreLabelled(double width)
    {
        using var stage = new CellsStage(width: width, height: 700, compactMode: width < 400);
        var toolbar = stage.View.Toolbar;
        stage.Click(CellsStage.Center(toolbar.OverflowButtonBounds));
        Assert.True(toolbar.IsOverflowOpen);
        var hidden = toolbar.OverflowItems.OfType<StandardButton>().ToArray();
        Assert.NotEmpty(hidden);
        using var image = stage.Render();
        foreach (var button in hidden)
        {
            Assert.True(button.Bounds.Right <= width && button.Bounds.Bottom <= 700, $"{button.AccessibleName} at {button.Bounds}");

            // Something is written to the right of the icon.
            int ink = 0;
            for (int y = (int)button.Bounds.Top + 4; y < button.Bounds.Bottom - 4; y++)
                for (int x = (int)button.Bounds.Left + 42; x < button.Bounds.Right - 4; x++)
                    ink += image.GetPixel(x, y) is { R: < 130, G: < 130 } ? 1 : 0;
            Assert.True(ink > 20, $"{button.AccessibleName} has no label");
        }

        // Choosing one runs it, closes the list, and the sheet has the focus again.
        stage.Select("B2");
        stage.Click(CellsStage.Center(toolbar.OverflowButtonBounds));
        stage.Click(hidden.Single(b => b.ToolTipText.StartsWith("Recalculate", StringComparison.Ordinal)));
        Assert.False(toolbar.IsOverflowOpen);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void AButtonThatFitsAgainIsAnIconAgain()
    {
        using var stage = new CellsStage(width: 700, height: 500);
        var wrap = stage.Button("Wrap text");
        Assert.Contains(wrap, stage.View.Toolbar.OverflowItems);
        stage.Resize(1920, 1000);
        Assert.Empty(stage.View.Toolbar.OverflowItems);
        Assert.Equal(30, wrap.Bounds.Width);
        stage.Resize(700, 500);
        Assert.Contains(wrap, stage.View.Toolbar.OverflowItems);
    }

    /// <summary>The rows that were completely visible before, measured at 12735e5.</summary>
    public static TheoryData<double, double, double> RowsBefore => new()
    {
        { 1000, 400, 5.9 }, { 1000, 700, 16.6 }, { 1920, 1000, 27.4 }, { 900, 400, 5.9 }, { 761, 400, 5.9 },
        { 759, 400, 4.8 }, { 701, 400, 4.8 }, { 699, 400, 3.6 }, { 640, 400, 3.6 }, { 390, 640, 11.9 },
    };

    [Theory, MemberData(nameof(RowsBefore))]
    public void TheSheetShowsAtLeastAsManyRowsAsBefore(double width, double height, double before)
    {
        using var stage = new CellsStage(width: width, height: height, compactMode: width < 400);
        double rows = (stage.View.CellControl.Bounds.Height - 28 - 12) / 28;
        Assert.True(rows >= before - 0.05, $"{rows:0.0} rows instead of {before}");

        // And none of the bars around it is cut off or covers another one.
        var bars = CellsStage.Descendants(stage.View).Where(e => e.Parent == stage.View && CellsStage.IsShown(e)).ToArray();
        foreach (var bar in bars)
            Assert.True(bar.Bounds.Right <= width + 0.5 && bar.Bounds.Bottom <= height + 0.5 && bar.Bounds.Left >= 0, $"{bar.AccessibleName} at {bar.Bounds}");
        for (int i = 0; i < bars.Length; i++)
            for (int j = i + 1; j < bars.Length; j++)
                Assert.True(bars[i].Bounds.Right <= bars[j].Bounds.Left + 0.5 || bars[j].Bounds.Right <= bars[i].Bounds.Left + 0.5
                    || bars[i].Bounds.Bottom <= bars[j].Bounds.Top + 0.5 || bars[j].Bounds.Bottom <= bars[i].Bounds.Top + 0.5,
                    $"{bars[i].AccessibleName} {bars[i].Bounds} overlaps {bars[j].AccessibleName} {bars[j].Bounds}");
    }

    [Theory]
    [InlineData("double click")]
    [InlineData("F2")]
    [InlineData("button")]
    [InlineData("menu")]
    public void AWorksheetIsRenamedInItsTab(string way)
    {
        using var stage = new CellsStage(width: way == "menu" ? 700 : 1000);
        var tab = stage.View.WorksheetTabs.GetTabHeaderBounds(0);
        switch (way)
        {
            case "double click": stage.DoubleClick(CellsStage.Center(tab)); break;
            case "button": stage.Click(stage.Button("Rename worksheet")); break;
            case "F2":
                stage.Press("F6", "F2");
                break;
            case "menu":
                Assert.False(CellsStage.IsShown(stage.Button("Rename worksheet")));
                stage.Click(stage.Button("Worksheet actions"));
                stage.Press("Enter");
                break;
        }

        Assert.True(stage.View.IsRenamingWorksheet);
        Assert.Equal(("Worksheet name", "Example"), stage.Focus);
        Assert.True(stage.View.WorksheetNameEdit.Bounds.Left <= tab.Left && stage.View.WorksheetNameEdit.Bounds.Right >= tab.Right);
        Assert.Empty(stage.FindUnpainted([stage.View.WorksheetNameEdit]));
        stage.Type("Stock");
        stage.Press("Enter");
        Assert.False(stage.View.IsRenamingWorksheet);
        Assert.Equal("Stock", stage.View.Workbook.SelectedSheet.Name);
        Assert.Equal("Stock", stage.View.WorksheetTabs.SelectedTab!.Header);
        Assert.Equal(stage.View.WorksheetTabs, stage.Session.FocusedElement);
        stage.Press("Escape", "Ctrl+Z");
        Assert.Equal("Example", stage.View.Workbook.SelectedSheet.Name);
    }

    [Fact]
    public void ABadWorksheetNameIsExplainedAndCanBeCorrected()
    {
        using var stage = new CellsStage();
        stage.View.AddWorksheet();
        stage.View.BeginRenameWorksheet();
        stage.Frame();
        stage.Type("example"); // Taken, apart from the capital letter.
        stage.Press("Enter");
        Assert.True(stage.View.IsRenamingWorksheet);
        Assert.Equal(("Worksheet name", "example"), stage.Focus);
        Assert.Equal("Sheet1", stage.View.Workbook.SelectedSheet.Name);
        Assert.NotEqual(string.Empty, stage.View.StatusText);
        stage.Press("Escape");
        Assert.False(stage.View.IsRenamingWorksheet);

        // Going elsewhere keeps a good name.
        stage.View.BeginRenameWorksheet();
        stage.Frame();
        stage.Type("Stock");
        stage.Click(stage.CellPoint("B2"));
        Assert.False(stage.View.IsRenamingWorksheet);
        Assert.Equal("Stock", stage.View.Workbook.SelectedSheet.Name);
        Assert.Equal("B2", stage.View.AddressText);
    }

    [Theory]
    [InlineData("right click")]
    [InlineData("keyboard")]
    [InlineData("button")]
    public void TheWorksheetMenuAsksBeforeItRemoves(string way)
    {
        using var stage = new CellsStage(width: 700);
        stage.View.AddWorksheet();
        stage.Frame();
        switch (way)
        {
            case "right click":
                var tab = CellsStage.Center(stage.View.WorksheetTabs.GetTabHeaderBounds(1));
                stage.Down(tab, BMouseButtons.Right);
                stage.Up(tab, BMouseButtons.Right);
                break;
            case "keyboard": stage.Press("F6", "Enter"); break;
            case "button": stage.Click(stage.Button("Worksheet actions")); break;
        }

        stage.Press("Down", "Enter");
        Assert.Equal(["Remove worksheet", "Keep worksheet"], stage.Answers);
        stage.Press("Enter"); // The harmless answer has the focus.
        Assert.Equal(2, stage.View.Workbook.Sheets.Count);
        stage.Run("worksheet.remove");
        stage.Answer("Remove worksheet");
        Assert.Single(stage.View.Workbook.Sheets);
        stage.Press("Ctrl+Z");
        Assert.Equal(2, stage.View.Workbook.Sheets.Count);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(700)]
    [InlineData(390)]
    [InlineData(300)]
    public void LongWorksheetNamesStayInTheirBar(double width)
    {
        using var stage = new CellsStage(width: width, height: 500, compactMode: width < 400);
        string[] names = [.. Enumerable.Range(1, 7).Select(i => $"{i} a rather long worksheet name")];
        stage.View.RenameWorksheet(names[0]);
        foreach (string name in names.Skip(1))
        {
            stage.View.AddWorksheet();
            stage.View.RenameWorksheet(name);
        }

        // Going through all of them, the current tab is always completely visible, and each worksheet has its turn.
        var strip = stage.View.WorksheetTabs;
        for (int i = 0; i < names.Length; i++)
        {
            stage.Press("Ctrl+PageDown");
            Assert.Equal(names[i], stage.View.Workbook.SelectedSheet.Name);
            Assert.Equal(stage.View.Workbook.SelectedSheet.Id, strip.SelectedTab!.Id);
            foreach (int tab in Enumerable.Range(0, strip.Tabs.Count))
                Assert.True(strip.GetTabHeaderBounds(tab).Right <= strip.Bounds.Right + 0.5, $"{strip.Tabs[tab].Header} leaves the bar");
            Assert.StartsWith(strip.SelectedTab.Header.TrimEnd('…'), names[i]);
        }

        Assert.True(strip.Bounds.Right <= stage.Button("Add worksheet").Bounds.Left);
        stage.View.BeginRenameWorksheet();
        stage.Frame();
        Assert.Equal(names[^1], stage.View.WorksheetNameEdit.Text);
        Assert.True(stage.View.WorksheetNameEdit.Bounds.Right <= strip.Bounds.Right + 0.5);
        Assert.True(stage.View.WorksheetNameEdit.Bounds.Left >= strip.Bounds.Left - 0.5);
    }

    [Fact]
    public void ShortcutsWorkWithTheKeysThatWindowsReports()
    {
        // Windows reports keys by number only. Comparing names made these do nothing there.
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Press("Ctrl+B", "Ctrl+I", "Ctrl+U");
        var font = stage.Sheet.GetContent(0, 0).Font;
        Assert.True(font is { Bold: true, Italic: true, Underline: true });
        stage.Press("Ctrl+C");
        Assert.Equal("Item\tQuantity\nPaper\t12\nPens\t4", stage.Clipboard!.ReplaceLineEndings("\n"));
        stage.Select("D1");
        stage.Press("Ctrl+V");
        Assert.Equal("Pens", stage.Sheet[2, 3]);
        stage.Select("D1:E3");
        stage.Press("Ctrl+X");
        Assert.Equal(string.Empty, stage.Sheet[2, 3]);
        stage.Select("A1:B1");
        stage.Press("Ctrl+M");
        Assert.Single(stage.Sheet.Merges);
        stage.Select("A2:A3");
        stage.Press("Shift+Alt+Right");
        Assert.Equal(1, stage.Sheet.GetRowOutlineLevel(1));
    }

    /// <summary>Keys whose number on Linux or Android means something else on Windows.</summary>
    public static TheoryData<string, int> ForeignNumbers => new()
    {
        { "Equal", 13 },        // Linux: Enter
        { "BracketRight", 27 }, // Linux: Escape
        { "Semicolon", 39 },    // Linux: Right
        { "Quote", 40 },        // Linux: Down
        { "Digit6", 13 },       // Android: Enter
        { "KeyR", 46 },         // Android: Delete
        { "KeyJ", 38 },         // Android: Up
    };

    [Theory, MemberData(nameof(ForeignNumbers))]
    public void AKeyOfAnotherSystemIsNotTakenForAWindowsKey(string name, int number)
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.PressNamed(name, number);
        Assert.Equal("A1:B3 · 6 cells", stage.View.SelectionSummary);
        Assert.Equal("Pens", stage.Sheet[2, 0]);
        Assert.False(stage.History.CanUndo);

        // While a formula is being typed, it stays open and the caret stays at the end.
        stage.View.SetEntryMode(CellEntryMode.Formula);
        stage.Select("C2");
        stage.Type("=IF(B2");
        stage.PressNamed(name, number);
        stage.Type("=12,1,2)");
        Assert.Equal("=IF(B2=12,1,2)", stage.View.CellControl.Grid.Draft);
        stage.PressNamed("Enter", 28);
        Assert.Equal("1", stage.Sheet[1, 2]);
    }

    [Fact]
    public void ShortcutsWorkWithTheNumbersOfOtherSystems()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.PressNamed("F12", 88, KeyboardModifierState.Control); // Linux: the number of X
        stage.PressNamed("Numpad6", 77, KeyboardModifierState.Control); // Linux: the number of M
        Assert.Equal("12", stage.Sheet[1, 1]);
        Assert.False(stage.History.CanUndo);
        stage.PressNamed("KeyB", 30, KeyboardModifierState.Control); // Android
        Assert.True(stage.Sheet.GetContent(1, 1).Font.Bold);
        stage.PressNamed("z", 90, KeyboardModifierState.Control); // A browser
        Assert.False(stage.Sheet.GetContent(1, 1).Font.Bold);
        stage.PressNamed("я", 90, KeyboardModifierState.Control | KeyboardModifierState.Shift); // A browser with a Russian layout
        Assert.True(stage.Sheet.GetContent(1, 1).Font.Bold);
        stage.PressNamed("ArrowDown", 20);
        Assert.Equal("B3", stage.View.AddressText);
        stage.PressNamed("ArrowRight", 22, KeyboardModifierState.Shift);
        Assert.Equal("B3:C3 · 2 cells", stage.View.SelectionSummary);
    }

    [Fact]
    public void AltF4DoesNotOpenAListOnItsWay()
    {
        using var stage = new CellsStage();
        stage.Sheet.AddDataValidation(CellsFixtures.ListRule("Red,Green", "B2"));
        stage.Select("B2");
        stage.Press("Alt+F4");
        Assert.False(stage.View.IsValidationPicklistVisible);
        stage.Press("F4");
        Assert.True(stage.View.IsValidationPicklistVisible);
    }

    [Fact]
    public void BackClosesWhatIsInFrontBeforeTheApplication()
    {
        // What the back button of an Android device does.
        using var stage = new CellsStage(width: 390, height: 640, compactMode: true);
        stage.Run("data.validation");
        stage.App.GoBack();
        Assert.False(stage.View.IsDataValidationDialogVisible);
        Assert.Equal(0, stage.Exits);
        stage.Sheet.SetInput(5, 5, "x");
        stage.App.GoBack();
        Assert.NotNull(stage.Question);
        stage.App.GoBack();
        Assert.Null(stage.Question);
        Assert.Equal(0, stage.Exits);
        stage.App.GoBack();
        stage.Answer("Discard");
        Assert.Equal(1, stage.Exits);
    }
}
