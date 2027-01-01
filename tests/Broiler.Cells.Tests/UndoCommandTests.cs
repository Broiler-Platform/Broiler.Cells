using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

/// <summary>Undo and Redo as a user meets them: keys, menu and toolbar, with the selection and the unsaved mark.</summary>
public sealed class UndoCommandTests
{
    private static string Item(CellsStage stage, int index) => stage.View.Menu.Items[1].Children[index].Text;

    [Fact]
    public void TheRoadmapScenario()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = new CellsStage(TwoSheets().Sheets[0].Sheet);

        // Edit and save.
        stage.Select("A2");
        stage.Type("b");
        stage.Press("Enter");
        stage.Select("A3");
        stage.Type("a");
        stage.Press("Enter");
        Assert.Equal(SaveOutcome.Saved, stage.View.Save(file.Path));
        Assert.False(stage.View.IsModified);

        // Paste a range, sort, and switch to the other worksheet.
        stage.Clipboard = "x\t1\ny\t2";
        stage.Select("C2");
        stage.Press("Ctrl+V");
        stage.Select("A1:A3");
        stage.Run("data.sort-az");
        Assert.Equal(["a", "b"], [stage.Sheet[1, 0], stage.Sheet[2, 0]]);
        stage.Press("Ctrl+PageDown");
        Assert.Equal("Sheet2", stage.View.Workbook.SelectedSheet.Name);
        stage.Select("E5");
        Assert.True(stage.View.IsModified);

        // Undo twice, from the other worksheet. Each step shows where it happened.
        stage.Press("Ctrl+Z");
        Assert.Equal("Sheet1", stage.View.Workbook.SelectedSheet.Name);
        Assert.Equal(["b", "a"], [stage.Sheet[1, 0], stage.Sheet[2, 0]]);
        Assert.Equal("A1:A3 · 3 cells", stage.View.SelectionSummary);
        stage.Press("Ctrl+Z");
        Assert.Equal(string.Empty, stage.Sheet[1, 2]);
        Assert.Equal("C2 · 1 cell", stage.View.SelectionSummary);
        Assert.False(stage.View.IsModified);
        Assert.Equal("Broiler Cells - book.xlsx", stage.Title);

        // Redo both, undo one, and then do something else.
        stage.Press("Ctrl+Y", "Ctrl+Shift+Z");
        Assert.Equal("x", stage.Sheet[1, 2]);
        Assert.Equal(["a", "b"], [stage.Sheet[1, 0], stage.Sheet[2, 0]]);
        Assert.False(stage.History.CanRedo);
        stage.Press("Ctrl+Z");
        Assert.True(stage.History.CanRedo);
        stage.Select("B5");
        stage.Type("z");
        stage.Press("Enter");
        Assert.False(stage.History.CanRedo);
        stage.Press("Ctrl+Y");
        Assert.Equal(["b", "a"], [stage.Sheet[1, 0], stage.Sheet[2, 0]]);
        Assert.Equal("There is nothing to redo.", stage.View.StatusText);
    }

    [Fact]
    public void RemovingAWorksheetCanBeUndone()
    {
        using var stage = new CellsStage(TwoSheets().Sheets[0].Sheet);
        stage.Press("Ctrl+PageDown");
        stage.Select("C4");
        string id = stage.View.Workbook.SelectedSheet.Id;
        stage.Click(stage.Button("Remove worksheet"));
        Assert.Contains("Undo brings it back", stage.View.StatusText);
        stage.Click(stage.Button("Confirm: remove worksheet Sheet2"));
        Assert.Single(stage.View.Workbook.Sheets);

        stage.Press("Ctrl+Z");
        Assert.Equal(["Sheet1", "Sheet2"], stage.View.Workbook.Sheets.Select(s => s.Name));
        Assert.Equal(id, stage.View.Workbook.SelectedSheet.Id);
        Assert.Equal(SecondSentinel, stage.Sheet[0, 0]);
        Assert.Equal("C4", stage.View.AddressText);
        Assert.Equal(["Sheet1", "Sheet2"], stage.View.WorksheetTabs.Tabs.Select(t => t.Header));
    }

    [Fact]
    public void AReplacementInAllWorksheetsIsOneStep()
    {
        using var stage = new CellsStage(TwoSheets().Sheets[0].Sheet);
        stage.Select("C5");
        stage.Press("Ctrl+H");
        stage.Type("sheet only");
        stage.Pick(Assert.Single(CellsStage.Descendants(stage.View.FindReplace).OfType<Broiler.UI.ComboBox.Standard.StandardComboBox>(),
            l => l.AccessibleName!.StartsWith("Search", StringComparison.Ordinal)), "Workbook");
        Assert.Equal("2 matches", stage.View.FindReplace.MatchCountText);
        stage.View.FindReplace.ReplaceText = "done";
        stage.Click(stage.Button("Replace all matches"));
        Assert.Equal("Replaced 2 occurrences in workbook.", stage.View.FindReplace.StatusText);
        Assert.Equal(["first done", "second done"], stage.View.Workbook.Sheets.Select(s => s.Sheet[0, 0]));

        stage.Press("Escape", "Ctrl+Z");
        Assert.Equal([FirstSentinel, SecondSentinel], stage.View.Workbook.Sheets.Select(s => s.Sheet[0, 0]));
        Assert.False(stage.History.CanUndo);
    }

    [Fact]
    public void TheMenuAndTheToolbarNameTheOperation()
    {
        using var stage = new CellsStage();
        var undo = stage.Button("Undo");
        var redo = stage.Button("Redo");
        Assert.Equal(("Undo", false, false), (Item(stage, 0), undo.IsEnabled, stage.View.Menu.Items[1].Children[0].IsEnabled));

        stage.Select("B2:B3");
        stage.Press("Ctrl+B");
        Assert.Equal("Undo Bold", Item(stage, 0));
        Assert.Equal("Undo Bold", undo.AccessibleName);
        Assert.Equal("Undo Bold (Ctrl+Z)", undo.ToolTipText);
        Assert.True(undo.IsEnabled);
        Assert.False(redo.IsEnabled);

        stage.Click(undo);
        Assert.False(stage.Sheet.GetContent(1, 1).Font.Bold);
        Assert.Equal("Undone: Bold.", stage.View.StatusText);
        Assert.Equal("Redo Bold", redo.AccessibleName);
        Assert.False(undo.IsEnabled);
        stage.Choose("Enter", "Edit", "Redo Bold");
        Assert.True(stage.Sheet.GetContent(2, 1).Font.Bold);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Theory]
    [InlineData("cell")]
    [InlineData("formula bar")]
    public void WhileTypingUndoBelongsToTheText(string editor)
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Press("Ctrl+B");
        if (editor == "cell")
            stage.Press("F2");
        else
            stage.Click(stage.View.CellEditLine.EditBox);
        var edit = Assert.IsType<Broiler.UI.Edit.Standard.StandardEdit>(stage.Session.FocusedElement);
        edit.SelectAll();
        stage.Type("99");
        Assert.Equal("99", stage.View.CellControl.Grid.Draft);

        // However often it is pressed, it takes back typing and leaves the workbook alone.
        for (int i = 0; i < 6; i++)
            stage.Press("Ctrl+Z");
        Assert.True(stage.Sheet.GetContent(1, 1).Font.Bold);
        Assert.Equal("12", edit.Text);

        stage.Press("Escape", "Ctrl+Z");
        Assert.False(stage.Sheet.GetContent(1, 1).Font.Bold);
    }

    [Fact]
    public void TheUndoButtonFirstGivesUpWhatIsBeingTyped()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Press("Ctrl+B");
        stage.Type("77");
        stage.Click(stage.Button("Undo Bold"));
        Assert.Null(stage.View.CellControl.Grid.Draft);
        Assert.Equal("12", stage.Sheet[1, 1]);
        Assert.True(stage.Sheet.GetContent(1, 1).Font.Bold);
        stage.Click(stage.Button("Undo Bold"));
        Assert.False(stage.Sheet.GetContent(1, 1).Font.Bold);
    }

    [Theory]
    [InlineData("find")]
    [InlineData("number format")]
    [InlineData("validation")]
    public void KeysInOtherTextFieldsDoNotReachTheCells(string field)
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Press("Ctrl+B");
        stage.Clipboard = null;
        switch (field)
        {
            case "find": stage.Press("Ctrl+F"); break;
            case "number format": stage.Click(stage.Edit("Number format code")); break;
            case "validation": stage.Run("data.validation"); break;
        }

        // Without a selection in the field, the field has nothing to cut or to copy.
        var edit = Assert.IsType<Broiler.UI.Edit.Standard.StandardEdit>(stage.Session.FocusedElement);
        edit.SetSelection(0, 0);
        stage.Press("Ctrl+X", "Ctrl+C", "Ctrl+Z", "Ctrl+Y", "Ctrl+D", "Ctrl+I", "Ctrl+M", "Delete", "Backspace");
        Assert.Equal("Item", stage.Sheet[0, 0]);
        Assert.Null(stage.Clipboard);
        Assert.True(stage.Sheet.GetContent(0, 0).Font.Bold);
        Assert.False(stage.Sheet.GetContent(0, 0).Font.Italic);
        Assert.Empty(stage.Sheet.Merges);
        Assert.Equal("Bold", stage.History.UndoLabel);
    }

    [Fact]
    public void AnotherWorkbookStartsWithoutHistory()
    {
        using var file = new TemporaryFile("other.csv", "one,two\r\n");
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Press("Ctrl+B");
        stage.Press("Ctrl+O");
        stage.Answer("Discard");
        stage.ChooseFile(file.Path);
        Assert.False(stage.Button("Undo").IsEnabled);
        stage.Press("Ctrl+Z");
        Assert.Equal("one", stage.Sheet[0, 0]);
        Assert.Equal("There is nothing to undo.", stage.View.StatusText);
        Assert.False(stage.View.IsModified);
    }

    public static TheoryData<string, string, string> Commands => new()
    {
        { "A1:B3", "edit.clear", "Clear" },
        { "A1:B3", "edit.cut", "Cut" },
        { "A1:A3", "edit.fill-down", "Fill" },
        { "A1:B3", "format.italic", "Italic" },
        { "A1:B3", "format.align-right", "Alignment" },
        { "A1:B3", "format.fill", "Fill color" },
        { "A1:B3", "format.merge", "Merge cells" },
        { "A1:B3", "format.wrap-text", "Wrap text" },
        { "B2:B3", "format.number.currency", "Number format" },
        { "B2:B3", "format.number.increase-decimal", "Decimal places" },
        { "A1:B3", "data.filter", "Filter" },
        { "A1:B3", "data.sort-az", "Sort" },
        { "A2:B3", "data.group", "Group" },
        { "B2", "view.freeze-panes", "Freeze panes" },
        { "B2", "view.split", "Split panes" },
        { "B2", "view.toggle-gridlines", "Gridlines" },
    };

    [Theory, MemberData(nameof(Commands))]
    public void EveryCommandIsOneNamedStep(string range, string command, string label)
    {
        using var stage = new CellsStage();
        stage.Select(range);
        string selection = stage.View.SelectionSummary;
        Assert.True(stage.Run(command));
        Assert.Contains(label, stage.History.UndoLabel!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, stage.History.RetainedOperations);
        stage.Press("Ctrl+Z");
        Assert.False(stage.History.CanUndo);
        Assert.False(stage.View.IsModified);
        Assert.Equal(selection, stage.View.SelectionSummary);
        Assert.Equal("Paper", stage.Sheet[1, 0]);
        Assert.Equal("12", stage.Sheet[1, 1]);
        stage.Press("Ctrl+Y");
        Assert.True(stage.History.CanUndo);
    }
}
