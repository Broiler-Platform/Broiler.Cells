using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

/// <summary>
/// Sort, filter and validation from start to finish at the launch size, once with the mouse and once with the keyboard
/// alone.
/// </summary>
public sealed class DataToolWorkflowTests
{
    private static string[] Column(CellsStage stage, int column, int rows = 3) => [.. Enumerable.Range(0, rows).Select(r => stage.Sheet[r, column])];
    private static string[] ShownRows(CellsStage stage) => stage.Sheet.Where("A1:A3", (r, _) => !stage.Sheet.IsRowHidden(r));

    private static void SelectTableWithMouse(CellsStage stage)
    {
        stage.Down(stage.CellPoint("A1"));
        stage.Move(stage.CellPoint("B3"));
        stage.Up(stage.CellPoint("B3"));
        Assert.Equal("A1:B3 · 6 cells", stage.View.SelectionSummary);
    }

    private static void SelectTableWithKeyboard(CellsStage stage)
    {
        stage.Press("Shift+Right", "Shift+Down", "Shift+Down");
        Assert.Equal("A1:B3 · 6 cells", stage.View.SelectionSummary);
    }

    [Fact]
    public void SortByQuantityWithTheMouse()
    {
        using var stage = new CellsStage();
        SelectTableWithMouse(stage);
        stage.Click(CellsStage.Center(stage.View.Menu.TopLevelBounds[5]));
        stage.Press("Escape");
        stage.Choose("Enter", "Data", "Sort...");
        var dialog = stage.View.SortDialog;
        Assert.True(dialog.IsPanelVisible);
        Assert.True(dialog.HasHeaders);

        // Add a second key and take it away again.
        stage.Click(dialog.AddLevelButton);
        Assert.Equal(2, dialog.Levels.Count);
        Assert.Equal("Quantity", dialog.ColumnList(1).SelectedText);
        Assert.False(dialog.AddLevelButton.IsEnabled); // There are only two columns.
        stage.Click(dialog.DeleteLevelButton);
        Assert.Single(dialog.Levels);

        stage.Pick(dialog.ColumnList(0).Element, "Quantity");
        stage.Pick(dialog.OrderList(0).Element, "A to Z, 0 to 9");
        stage.Click(dialog.SortButton);
        Assert.False(dialog.IsPanelVisible);
        Assert.Equal(["Item", "Pens", "Paper"], Column(stage, 0));
        Assert.Equal(["Quantity", "4", "12"], Column(stage, 1));
        Assert.Equal(4, stage.Sheet.GetContent(1, 1).Value.Number); // Still a number, not its text.
        Assert.Equal("Sorted A1:B3.", stage.View.StatusText);
        Assert.True(stage.IsFocusOnSheet);

        stage.Press("Ctrl+Z");
        Assert.Equal(["Item", "Paper", "Pens"], Column(stage, 0));
    }

    [Fact]
    public void SortByQuantityWithTheKeyboard()
    {
        using var stage = new CellsStage();
        SelectTableWithKeyboard(stage);
        stage.Press("F6", "F6", "F6");
        stage.Choose("Enter", "Data", "Sort...");

        // The first column list has the focus. Tab goes on to the order, the actions and back to the top.
        stage.PickWithKeys("Quantity");
        stage.Press("Tab");
        Assert.StartsWith("Order of level 1", stage.Focus.Name);
        stage.PickWithKeys("A to Z, 0 to 9");
        stage.TabTo("Add sort level", backwards: true);
        stage.Press("Space");
        Assert.Equal(2, stage.View.SortDialog.Levels.Count);
        stage.TabTo("Delete last sort level", backwards: true);
        stage.Press("Enter");
        Assert.Single(stage.View.SortDialog.Levels);
        stage.TabTo("Sort");
        stage.Press("Enter");
        Assert.Equal(["Item", "Pens", "Paper"], Column(stage, 0));
        Assert.True(stage.IsFocusOnSheet);
        stage.Press("Down");
        Assert.Equal("B4", stage.View.AddressText); // The keyboard goes on from the active cell.
    }

    [Theory]
    [InlineData("Escape")]
    [InlineData("Cancel")]
    [InlineData("Close Sort")]
    public void CancellingASortChangesNothing(string way)
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Run("data.sort");
        stage.Pick(stage.View.SortDialog.ColumnList(0).Element, "Quantity");
        if (way == "Escape")
            stage.Press("Escape");
        else
            stage.Click(stage.Button(way, stage.View.SortDialog));
        Assert.False(stage.View.IsSortDialogVisible);
        Assert.Equal(["Item", "Paper", "Pens"], Column(stage, 0));
        Assert.False(stage.History.CanUndo);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void TheColumnNamesFollowTheHeaderBox()
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Run("data.sort");
        var dialog = stage.View.SortDialog;
        Assert.Equal(["Item", "Quantity"], dialog.ColumnList(0).Choices.Select(c => c.Text));
        stage.Click(dialog.HeadersBox);
        Assert.False(dialog.HasHeaders);
        Assert.Equal(["Column A", "Column B"], dialog.ColumnList(0).Choices.Select(c => c.Text));
        stage.Pick(dialog.ColumnList(0).Element, "Column A");
        stage.Pick(dialog.OrderList(0).Element, "Z to A, 9 to 0");
        stage.Press("Tab");
        stage.Click(dialog.SortButton);
        Assert.Equal(["Pens", "Paper", "Item"], Column(stage, 0)); // Without headers, the first row moves too.
    }

    [Fact]
    public void FilterOneValueWithTheMouseAndClearIt()
    {
        using var stage = new CellsStage();
        SelectTableWithMouse(stage);
        stage.Choose("Enter", "Data", "Filter");
        Assert.True(stage.View.CellControl.Grid.TryGetFilterButtonBounds(0, 0, out var button));
        stage.Click(CellsStage.Center(button));
        var popup = stage.View.FilterDropdownPopup;
        Assert.True(popup.IsPopupVisible);
        Assert.Equal([("Paper", true), ("Pens", true)], popup.ListedValues);
        Assert.False(popup.ClearButton.IsEnabled);

        stage.Click(popup.SearchEdit);
        stage.Type("Pens");
        Assert.Equal([("Pens", true)], popup.ListedValues);
        stage.Click(popup.OkButton);
        Assert.Equal(["A1", "A3"], ShownRows(stage));
        Assert.Equal("Filtered by column A: 1 row shown.", stage.View.StatusText);

        stage.Click(CellsStage.Center(button));
        Assert.True(popup.ClearButton.IsEnabled);
        Assert.Equal([("Paper", false), ("Pens", true)], popup.ListedValues);
        stage.Click(popup.ClearButton);
        Assert.Equal(["A1", "A2", "A3"], ShownRows(stage));
        Assert.True(stage.IsFocusOnSheet);

        stage.Press("Ctrl+Z");
        Assert.Equal(["A1", "A3"], ShownRows(stage));
    }

    [Fact]
    public void FilterOneValueWithTheKeyboardAndClearIt()
    {
        using var stage = new CellsStage();
        SelectTableWithKeyboard(stage);
        stage.Press("Ctrl+Shift+L");
        stage.Press("Up", "Up", "Left", "Alt+Down");
        Assert.Equal("Search values", stage.Focus.Name);
        stage.Type("Pens");
        stage.Press("Enter");
        Assert.Equal(["A1", "A3"], ShownRows(stage));
        Assert.Equal("A1", stage.View.AddressText);

        stage.Press("Alt+Down");
        stage.TabTo("Clear filter");
        stage.Press("Enter");
        Assert.Equal(["A1", "A2", "A3"], ShownRows(stage));

        // One box at a time works too.
        stage.Press("Alt+Down");
        stage.TabTo("Values to show");
        stage.Press("Space", "Enter");
        Assert.Equal(["A1", "A3"], ShownRows(stage));
    }

    [Theory]
    [InlineData("Escape")]
    [InlineData("Cancel filter")]
    public void CancellingAFilterKeepsWhatWasFiltered(string way)
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Run("data.filter");
        stage.Sheet.ApplyFilter(0, ["Pens"], includeBlanks: false);
        stage.History.Reset();
        stage.Select("A1");
        stage.Press("Alt+Down");
        stage.Press("Tab", "Space");
        if (way == "Escape")
            stage.Press("Escape");
        else
            stage.Click(stage.Button(way));
        Assert.Equal(["A1", "A3"], ShownRows(stage));
        Assert.False(stage.History.CanUndo);
    }

    [Fact]
    public void AFilterThatWouldHideEverythingIsExplained()
    {
        using var stage = new CellsStage();
        stage.Select("A1:B3");
        stage.Run("data.filter");
        stage.Select("A1");
        stage.Press("Alt+Down");
        stage.Type("Scissors");
        stage.Press("Enter");
        Assert.True(stage.View.IsFilterDropdownVisible);
        Assert.Equal("No value contains this text.", stage.View.FilterDropdownPopup.ErrorText);
        Assert.Equal(["A1", "A2", "A3"], ShownRows(stage));
    }

    [Fact]
    public void AListRuleIsAppliedWithTheMouseAndRefusesOtherValues()
    {
        using var stage = new CellsStage();
        SelectTableWithMouse(stage);
        stage.Choose("Enter", "Data", "Data Validation...");
        var panel = stage.View.DataValidationDialog;
        Assert.Equal("A1:B3", panel.RangeEdit.Text);
        stage.Click(panel.Val1Edit);
        stage.Type("Yes,No");
        stage.Click(panel.ApplyButton);
        Assert.False(panel.IsPanelVisible);
        Assert.Equal(6, stage.Sheet.Where("A1:B3", (r, c) => stage.Sheet.GetDataValidation(r, c)?.Type == DataValidationType.List).Length);

        // The button on the cell offers the items.
        stage.Click(stage.CellPoint("A2"));
        stage.Press("Alt+Down");
        Assert.True(stage.View.IsValidationPicklistVisible);
        stage.Press("Down", "Enter");
        Assert.Equal("No", stage.Sheet[1, 0]);

        // Anything else is refused. The text stays where it was typed until it is right or given up.
        stage.Type("Maybe");
        stage.Press("Enter");
        Assert.Equal("No", stage.Sheet[1, 0]);
        Assert.True(stage.View.IsValidationAlertVisible);
        stage.Press("Enter");
        Assert.False(stage.View.IsValidationAlertVisible);
        Assert.Equal("Maybe", stage.View.CellControl.Grid.Draft);
        Assert.True(stage.IsFocusOnSheet);
        stage.Press("Escape");
        Assert.Null(stage.View.CellControl.Grid.Draft);
        Assert.Equal("No", stage.Sheet[1, 0]);
    }

    [Fact]
    public void AListRuleIsAppliedWithTheKeyboardAndASecondOneIsCancelled()
    {
        using var stage = new CellsStage();
        SelectTableWithKeyboard(stage);
        stage.Choose("Enter", "Data", "Data Validation...");
        Assert.Equal(("Source", ""), (stage.Focus.Name, stage.Focus.Value ?? ""));
        stage.Type("Yes,No");
        stage.Press("Enter");
        Assert.Single(stage.Sheet.DataValidations);

        stage.Choose("Enter", "Data", "Data Validation...");
        stage.TabTo("Allow", backwards: true);
        stage.PickWithKeys("Whole number");
        stage.TabTo("Minimum");
        stage.Type("1");
        stage.Press("Escape");
        Assert.False(stage.View.IsDataValidationDialogVisible);
        Assert.Equal("Yes,No", Assert.Single(stage.Sheet.DataValidations).Formula1);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Space")]
    public void AMenuCommandLeavesTheFocusInItsPanelAndTypesNothing(string key)
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Choose(key, "Data", "Data Validation...");
        Assert.Equal(("Source", ""), (stage.Focus.Name, stage.Focus.Value ?? ""));
        stage.Press("Escape");
        stage.Choose(key, "Edit", "Find...");
        Assert.Equal(("Find text", ""), (stage.Focus.Name, stage.Focus.Value ?? ""));
        stage.Press("Escape");
        Assert.Equal("12", stage.Sheet[1, 1]);
        Assert.False(stage.History.CanUndo);
    }
}
