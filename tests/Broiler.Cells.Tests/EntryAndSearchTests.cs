using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.UI.ComboBox.Standard;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

/// <summary>The first things someone tries on the example: a total, a search, and a highlighted value.</summary>
public sealed class EntryAndSearchTests
{
    private static string ListName(CellsStage stage, string start) =>
        Assert.Single(CellsStage.Descendants(stage.View).OfType<StandardComboBox>(), l => l.AccessibleName!.StartsWith(start, StringComparison.Ordinal)).AccessibleName!;

    [Fact]
    public void TheExampleAddsUpAndRecalculates()
    {
        using var stage = new CellsStage();
        Assert.Equal("Example", stage.View.Workbook.SelectedSheet.Name);
        Assert.Contains("Example", stage.View.StatusText);
        Assert.Equal([12d, 4d], [stage.Sheet.GetContent(1, 1).Value.Number, stage.Sheet.GetContent(2, 1).Value.Number]);
        Assert.False(stage.View.IsModified);
        Assert.False(stage.History.CanUndo);

        stage.Pick(stage.View.EntryModeList.Element, "Formula");
        stage.Select("C2");
        stage.Type("=SUM(B2:B3)");
        stage.Press("Enter");
        stage.Select("C3");
        stage.Type("=SUM(12,4)");
        stage.Press("Enter");
        Assert.Equal(["16", "16"], [stage.Sheet[1, 2], stage.Sheet[2, 2]]);
        Assert.Equal("=SUM(12,4)", stage.View.CellEditLine.Text); // The expression stays visible above the result.

        stage.Pick(stage.View.EntryModeList.Element, "Number");
        stage.Select("B3");
        stage.Type("5");
        stage.Press("Enter");
        Assert.Equal(["17", "16"], [stage.Sheet[1, 2], stage.Sheet[2, 2]]);
    }

    [Fact]
    public void ANewWorkbookIsBlank()
    {
        using var stage = new CellsStage();
        stage.Run("file.new");
        Assert.Equal("Sheet1", stage.View.Workbook.SelectedSheet.Name);
        Assert.Empty(stage.Sheet.Where("A1:J10", (r, c) => stage.Sheet[r, c].Length > 0));
        Assert.DoesNotContain("Example", stage.View.StatusText);
    }

    [Fact]
    public void TheEntryModeIsChosenFromAListThatShowsIt()
    {
        using var stage = new CellsStage();
        var list = stage.View.EntryModeList;
        Assert.Equal("Auto", list.SelectedText);
        Assert.Equal(["Auto", "Formula", "Text", "Number", "Date", "Boolean", "Error"], list.Choices.Select(c => c.Text));

        // With the keyboard: F6 goes to the bars above the sheet.
        stage.TabFromAreaTo("Cell entry mode");
        stage.PickWithKeys("Formula");
        Assert.Equal(CellEntryMode.Formula, stage.View.EntryMode);
        Assert.Equal("Cell entry mode: Formula", ListName(stage, "Cell entry mode"));
        stage.Press("Escape");
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void TheFormatListFollowsTheActiveCell()
    {
        using var stage = new CellsStage();
        stage.Select("B2:B3");
        var list = stage.View.NumberFormatList;
        Assert.Equal("General", list.SelectedText);
        stage.Pick(list.Element, "Currency");
        Assert.Equal("$12.00", stage.Sheet[1, 1]);
        Assert.Equal("Undo Number format", stage.Button("Undo Number format").AccessibleName);
        stage.Select("A1");
        Assert.Equal("General", list.SelectedText);
        stage.Select("B3");
        Assert.Equal("Currency", list.SelectedText);

        // A format that is none of the presets says so, and its code can be changed.
        stage.Edit("Number format code").SelectAll();
        stage.Click(stage.Edit("Number format code"));
        stage.Edit("Number format code").SelectAll();
        stage.Type("0.0 \"kg\"");
        stage.Press("Enter");
        Assert.Equal("4.0 kg", stage.Sheet[2, 1]);
        Assert.Equal("Custom", list.SelectedText);
    }

    [Fact]
    public void AnExpressionThatWasKeptAsTextCanBeCalculated()
    {
        using var stage = new CellsStage();
        stage.Select("C2");
        Assert.False(CellsStage.IsShown(stage.View.CalculateButton));
        stage.Type("=SUM(B2:B3)");
        stage.Press("Enter");
        Assert.Equal("=SUM(B2:B3)", stage.Sheet[1, 2]);
        Assert.Null(stage.Sheet.GetContent(1, 2).Formula);

        Assert.True(CellsStage.IsShown(stage.View.CalculateButton));
        Assert.Equal("Calculate C2 as formula", stage.View.CalculateButton.AccessibleName);
        Assert.Contains("Calculate as formula", stage.View.StatusText);
        stage.Click(stage.View.CalculateButton);
        Assert.Equal("16", stage.Sheet[1, 2]);
        Assert.Equal("C2 = 16", stage.View.StatusText);
        Assert.False(CellsStage.IsShown(stage.View.CalculateButton));
        Assert.Equal(CellEntryMode.Auto, stage.View.EntryMode); // Only this cell calculates. Typing works as before.
        stage.Press("Ctrl+Z");
        Assert.Equal("=SUM(B2:B3)", stage.Sheet[1, 2]);
    }

    [Fact]
    public void ApplyValueEntersWhatIsBeingTypedOnce()
    {
        using var stage = new CellsStage();
        stage.Pick(stage.View.EntryModeList.Element, "Text");
        stage.Select("B2");
        stage.Click(stage.View.CellEditLine.EditBox);
        stage.Edit("Cell content editor").SelectAll();
        stage.Type("0042");
        ApplyValue();
        Assert.Equal("0042", stage.Sheet[1, 1]);
        Assert.Null(stage.View.CellControl.Grid.Draft);
        Assert.Equal(1, stage.History.RetainedOperations);
        stage.Press("Escape", "Ctrl+Z");
        Assert.Equal(12, stage.Sheet.GetContent(1, 1).Value.Number);

        // Without a change, it reads the same content in another mode.
        stage.Pick(stage.View.EntryModeList.Element, "Text");
        ApplyValue();
        Assert.Equal("12", stage.Sheet.GetContent(1, 1).Value.Text);

        // What the cell refuses stays in the editor, like with Enter.
        stage.Pick(stage.View.EntryModeList.Element, "Number");
        stage.Click(stage.View.CellEditLine.EditBox);
        stage.Edit("Cell content editor").SelectAll();
        stage.Type("twelve");
        ApplyValue();
        Assert.Equal("twelve", stage.View.CellControl.Grid.Draft);
        Assert.Equal("12", stage.Sheet[1, 1]);
        stage.Press("Escape", "Escape");
        stage.Pick(stage.View.EntryModeList.Element, "Auto");
        stage.Sheet.AddDataValidation(new DataValidation([Range("B2")], DataValidationType.List, Formula1: "Yes,No"));
        ApplyValue();
        Assert.True(stage.View.IsValidationAlertVisible);

        void ApplyValue() =>
            stage.Click(Assert.Single(CellsStage.Descendants(stage.View).OfType<Broiler.UI.Button.Standard.StandardButton>(), b => b.Text == "Apply value"));
    }

    [Fact]
    public void TheOfferIsOnlyForTheCellThatWasJustTyped()
    {
        using var stage = new CellsStage();
        stage.Select("C2");
        stage.Type("=1+1");
        stage.Press("Enter", "Down");
        Assert.False(CellsStage.IsShown(stage.View.CalculateButton));
        Assert.DoesNotContain("Choose", stage.View.StatusText);

        // Pasted text stays text, and is not offered either. Nobody typed it here as an expression.
        stage.Clipboard = "=1+2";
        stage.Select("C4");
        stage.Press("Ctrl+V");
        Assert.Equal("=1+2", stage.Sheet[3, 2]);
        Assert.Null(stage.Sheet.GetContent(3, 2).Formula);
        Assert.False(CellsStage.IsShown(stage.View.CalculateButton));

        // An apostrophe says that text is meant, and so does the Text mode.
        stage.Select("C5");
        stage.Type("'=1+1");
        stage.Press("Enter");
        Assert.Equal("=1+1", stage.Sheet[4, 2]);
        Assert.False(CellsStage.IsShown(stage.View.CalculateButton));
        stage.View.SetEntryMode(CellEntryMode.Text);
        stage.Select("C6");
        stage.Type("=1+1");
        stage.Press("Enter");
        Assert.Equal("=1+1", stage.Sheet[5, 2]);
        Assert.False(CellsStage.IsShown(stage.View.CalculateButton));
    }

    [Theory]
    [InlineData("Escape")]
    [InlineData("Enter")]
    public void TheCellAndTheFormulaBarShowTheSameDraft(string end)
    {
        using var stage = new CellsStage();
        stage.View.SetEntryMode(CellEntryMode.Formula);
        stage.Select("C2");
        stage.Type("=SUM(B2");
        Assert.Equal("=SUM(B2", stage.View.CellEditLine.Text);

        // Go on in the formula bar. The cell follows.
        stage.Click(stage.View.CellEditLine.EditBox);
        stage.Press("End");
        stage.Type(":B3)");
        Assert.Equal("=SUM(B2:B3)", stage.View.CellControl.Grid.Draft);
        Assert.False(stage.History.CanUndo);

        stage.Press(end);
        Assert.Null(stage.View.CellControl.Grid.Draft);
        Assert.True(stage.IsFocusOnSheet);
        if (end == "Enter")
        {
            Assert.Equal("16", stage.Sheet[1, 2]);
            Assert.Equal("=SUM(B2:B3)", stage.View.CellEditLine.Text);
            Assert.Equal(1, stage.History.RetainedOperations);
        }
        else
        {
            Assert.Equal(string.Empty, stage.Sheet[1, 2]);
            Assert.Equal(string.Empty, stage.View.CellEditLine.Text);
            Assert.False(stage.History.CanUndo);
        }
    }

    [Fact]
    public void FindSelectsTheOnlyMatchAndCountsIt()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Press("Ctrl+F");
        stage.Type("Pens");
        Assert.Equal("1 match", stage.View.FindReplace.MatchCountText);
        Assert.Equal("B2", stage.View.AddressText);
        stage.Press("Enter");
        Assert.Equal("A3", stage.View.AddressText);
        Assert.Equal("1 of 1", stage.View.FindReplace.MatchCountText);
        Assert.Equal(("Find text", "Pens"), stage.Focus);

        stage.Press("Ctrl+F");
        stage.Type("Scissors");
        Assert.Equal("No matches", stage.View.FindReplace.MatchCountText);
        stage.Press("Enter");
        Assert.Equal("No matches", stage.View.FindReplace.MatchCountText);
        Assert.Equal("A3", stage.View.AddressText);
    }

    [Fact]
    public void FindGoesThroughAllWorksheetsInBothDirections()
    {
        // The same address on each worksheet, so only the worksheet tells the matches apart.
        using var stage = new CellsStage(TwoSheets().Sheets[0].Sheet);
        stage.Select("C3");
        stage.Press("Ctrl+F");
        stage.Type("sheet only");
        var find = stage.View.FindReplace;
        Assert.Equal("1 match", find.MatchCountText);
        stage.Pick(Assert.Single(CellsStage.Descendants(find).OfType<StandardComboBox>(), l => l.AccessibleName!.StartsWith("Search", StringComparison.Ordinal)), "Workbook");
        Assert.Equal("2 matches", find.MatchCountText);

        string Where() => $"{stage.View.Workbook.SelectedSheet.Name} {stage.View.AddressText} {find.MatchCountText}";
        stage.Press("F3");
        Assert.Equal("Sheet2 A1 2 of 2", Where());
        stage.Press("F3");
        Assert.Equal("Sheet1 A1 1 of 2", Where());
        stage.Press("F3");
        Assert.Equal("Sheet2 A1 2 of 2", Where());
        stage.Press("Shift+F3", "Shift+F3");
        Assert.Equal("Sheet2 A1 2 of 2", Where());
        stage.Edit("Find text").Focus();
        stage.Press("Shift+Enter");
        Assert.Equal("Sheet1 A1 1 of 2", Where());

        // Choosing another cell by hand goes back to the total.
        stage.Select("D4");
        Assert.Equal("2 matches", find.MatchCountText);
    }

    [Fact]
    public void TheCountFollowsReplacementsAndEdits()
    {
        using var stage = new CellsStage();
        stage.Sheet.SetInput(5, 0, "Pens");
        stage.Select("B1");
        stage.Press("Ctrl+H");
        stage.Type("Pens");
        Assert.Equal("2 matches", stage.View.FindReplace.MatchCountText);
        stage.View.FindReplace.ReplaceText = "Pencils";
        stage.Click(stage.Button("Replace match"));
        Assert.Equal("Pencils", stage.Sheet[2, 0]);
        Assert.Equal("1 of 1", stage.View.FindReplace.MatchCountText);
        Assert.Equal("A6", stage.View.AddressText);
        stage.Click(stage.Button("Replace match"));
        Assert.Equal("No matches", stage.View.FindReplace.MatchCountText);
        stage.Press("Escape", "Ctrl+Z", "Ctrl+Z");
        Assert.Equal(["Pens", "Pens"], [stage.Sheet[2, 0], stage.Sheet[5, 0]]);
    }

    [Fact]
    public void EqualToCanBeChosenLeftAndChosenAgain()
    {
        using var stage = new CellsStage();
        stage.Select("B2:B3");
        stage.Choose("Enter", "Format", "Conditional Formatting", "Highlight Cells Equal To...");
        var panel = stage.View.ConditionalFormatDialog;
        var rule = Assert.Single(CellsStage.Descendants(panel).OfType<StandardComboBox>(), l => l.AccessibleName!.StartsWith("Rule", StringComparison.Ordinal));
        Assert.Equal("Rule: Equal to", rule.AccessibleName);
        Assert.Equal("Equal to", panel.SelectedRuleText);

        stage.Pick(rule, "Less than");
        Assert.Equal("Rule: Less than", rule.AccessibleName);
        stage.Pick(rule, "Equal to");
        stage.Click(panel.Val1Edit);
        stage.Type("12");
        Assert.Equal("B2:B3: equal to 12", panel.PreviewText);
        stage.Press("Enter");
        Assert.Equal(["B2"], stage.Sheet.Where("A1:C5", (r, c) => ConditionalFormatEngine.Evaluate(stage.Sheet, r, c)?.Shading is not null));
        Assert.Equal("Formatting added to B2:B3.", stage.View.StatusText);
    }

    [Fact]
    public void TheMenuAndThePanelOfferTheSameRules()
    {
        using var stage = new CellsStage();
        stage.Select("B2:B3");
        foreach (var choice in RuleChoices.ConditionalFormats)
        {
            stage.Choose("Enter", "Format", "Conditional Formatting", choice.MenuText);
            Assert.Equal(choice.Text, stage.View.ConditionalFormatDialog.SelectedRuleText);
            stage.Press("Escape");
        }
    }

    [Theory]
    [InlineData(ConditionalFormatOperator.Equal, "12", "B2")]
    [InlineData(ConditionalFormatOperator.GreaterThan, "4", "B2")]
    [InlineData(ConditionalFormatOperator.LessThan, "12", "B3")]
    public void EachComparisonMatchesTheRightCell(ConditionalFormatOperator op, string value, string expected)
    {
        using var stage = new CellsStage();
        stage.Select("B2:B3");
        stage.View.OpenConditionalFormatting(ConditionalFormatRuleType.CellIs, op);
        stage.Type(value);
        stage.Press("Enter");
        Assert.Equal([expected], stage.Sheet.Where("B1:B4", (r, c) => ConditionalFormatEngine.Evaluate(stage.Sheet, r, c)?.Shading is not null));
    }
}
