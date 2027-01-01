using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.UI.Edit.Standard;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

/// <summary>A floating editor changes the worksheet and the range it shows, or nothing.</summary>
public sealed class PanelScopeTests
{
    private static readonly string[] EditorNames = ["validation", "conditional format", "sort", "filter", "note", "link"];
    private static readonly string[] Moves = ["add", "switch", "switch from outside", "add from outside", "remove", "new", "open"];

    public static TheoryData<string> Editors => [.. EditorNames];
    public static TheoryData<string, string> EditorsAndMoves => new(from editor in EditorNames from move in Moves select (editor, move));

    private static CellsStage WithTable()
    {
        var workbook = TwoSheets();
        var sheet = workbook.Sheets[0].Sheet;
        sheet.SetInput(0, 0, "Item");
        sheet.SetInput(0, 1, "Quantity");
        sheet.SetInput(1, 0, "Paper");
        sheet.SetInput(1, 1, "12");
        sheet.SetInput(2, 0, "Pens");
        sheet.SetInput(2, 1, "4");
        sheet.SetAutoFilter(Range("A1:B3"));
        workbook.History.Reset();
        return new CellsStage(sheet);
    }

    private static CellsPanel Open(CellsStage stage, string editor)
    {
        stage.Select(editor is "note" or "link" ? "B2" : "A1:B3");
        switch (editor)
        {
            case "validation": stage.Run("data.validation"); return stage.View.DataValidationDialog;
            case "conditional format": stage.Run("format.conditional.greater-than"); return stage.View.ConditionalFormatDialog;
            case "sort": stage.Run("data.sort"); return stage.View.SortDialog;
            case "note": stage.Press("Shift+F2"); return stage.View.NoteEditor;
            case "link": stage.Press("Ctrl+K"); return stage.View.HyperlinkDialog;
            default:
                stage.Select("A1");
                stage.Press("Alt+Down");
                return stage.View.FilterDropdownPopup;
        }
    }

    /// <summary>Changes something in the panel without applying it.</summary>
    private static void Edit(CellsStage stage, CellsPanel panel)
    {
        switch (panel)
        {
            case SortDialog sort: sort.HeadersBox.IsChecked = false; break;
            case FilterDropdownPopup:
                stage.Press("Tab", "Space"); // (Select all)
                break;
            default: stage.Type("draft"); break;
        }

        Assert.True(panel.HasEdits);
    }

    private static void Move(CellsStage stage, string move)
    {
        switch (move)
        {
            case "add": stage.Click(stage.Button("Add worksheet")); break;
            case "switch": stage.Press("Ctrl+PageDown"); break;
            case "switch from outside": stage.View.Workbook.Select(1); break;
            case "add from outside": stage.View.Workbook.Add(); break;
            case "remove": stage.View.Workbook.Remove(0); break;
            case "new": stage.Run("file.new"); break;
            case "open": stage.Run("file.open"); break;
        }

        stage.Frame();
    }

    [Theory, MemberData(nameof(EditorsAndMoves))]
    public void AnEditorClosesWithItsWorksheetAndCannotBeSubmittedAfterwards(string editor, string move)
    {
        using var stage = WithTable();
        var panel = Open(stage, editor);
        Assert.True(panel.IsPanelVisible);
        var sheets = stage.View.Workbook.Sheets.Select(s => s.Sheet).ToArray();
        string[] before = [.. sheets.Select(Describe)];

        Move(stage, move);
        if (move == "open")
            stage.CancelFileDialog(); // Nothing was opened, so the editor may stay or not. Its worksheet is still there.
        else
            Assert.False(panel.IsPanelVisible);

        if (!panel.IsPanelVisible)
        {
            // Whatever still holds on to the old editor does not reach any worksheet.
            Submit(panel);
            Assert.Equal(before, sheets.Select(Describe));
            if (stage.View.Workbook.Sheets.Count > 1 && !sheets.Contains(stage.Sheet))
                Assert.Empty(stage.Sheet.DataValidations);
        }
    }

    [Theory, MemberData(nameof(Editors))]
    public void EntriesAreOnlyDroppedWhenTheUserSaysSo(string editor)
    {
        using var stage = WithTable();
        var panel = Open(stage, editor);
        Edit(stage, panel);

        stage.Click(stage.Button("Add worksheet"));
        Assert.Equal(["Discard entries", "Keep editing"], stage.Answers);
        Assert.Contains("on Sheet1", stage.QuestionText);
        stage.Press("Escape");
        Assert.True(panel.IsPanelVisible);
        Assert.True(panel.HasEdits);
        Assert.Equal(2, stage.View.Workbook.Sheets.Count);
        Assert.Equal("Sheet1", stage.View.WorksheetTabs.SelectedTab!.Header);
        Assert.Contains(stage.Session.FocusedElement, CellsStage.Descendants(panel));

        // The same for a click on another tab, which already looks selected while the question is open.
        ChooseSecondWorksheet();
        stage.Answer("Keep editing");
        Assert.Equal("Sheet1", stage.View.WorksheetTabs.SelectedTab!.Header);
        Assert.Equal("Sheet1", stage.View.Workbook.SelectedSheet.Name);

        ChooseSecondWorksheet();
        stage.Answer("Discard entries");
        Assert.False(panel.IsPanelVisible);
        Assert.Equal("Sheet2", stage.View.Workbook.SelectedSheet.Name);
        Assert.False(stage.History.CanUndo);

        void ChooseSecondWorksheet()
        {
            // The filter hangs over the tabs at this window height, and what is under it cannot be clicked.
            var tab = CellsStage.Center(stage.View.WorksheetTabs.GetTabHeaderBounds(1));
            if (panel.Bounds.Contains(tab))
                stage.Press("Ctrl+PageDown");
            else
                stage.Click(tab);
        }
    }

    [Theory, MemberData(nameof(Editors))]
    public void TheHeadingNamesTheWorksheetAndFollowsARename(string editor)
    {
        using var stage = WithTable();
        var panel = Open(stage, editor);
        Assert.EndsWith(" on Sheet1", panel.AccessibleName);
        stage.View.Workbook.Rename(0, "Stock");
        Assert.EndsWith(" on Stock", panel.AccessibleName);
        Assert.True(panel.IsPanelVisible);
        Submit(panel);
        Assert.Equal(string.Empty, panel.ErrorText.Contains("no longer shown", StringComparison.Ordinal) ? panel.ErrorText : string.Empty);
    }

    [Fact]
    public void OpeningAnEditorAgainDoesNotDropEntriesEither()
    {
        using var stage = WithTable();
        var validation = Open(stage, "validation");
        Edit(stage, validation);
        stage.Select("C3");
        stage.Run("data.validation");
        stage.Answer("Keep editing");
        Assert.Equal("A1:B3", stage.View.DataValidationDialog.RangeEdit.Text);
        stage.Run("data.sort");
        stage.Answer("Keep editing");
        Assert.True(validation.HasEdits);
        stage.Run("data.validation");
        stage.Answer("Discard entries");
        Assert.Equal("C3", stage.View.DataValidationDialog.RangeEdit.Text);
        stage.Press("Escape");

        // The note key closes an open note, but not one with a text that was not saved.
        var note = Open(stage, "note");
        stage.View.CellControl.Grid.Focus();
        stage.Press("Shift+F2");
        Assert.False(note.IsPanelVisible);
        Open(stage, "note");
        stage.Type("draft");
        stage.View.CellControl.Grid.Focus();
        stage.Press("Shift+F2");
        stage.Answer("Keep editing");
        Assert.Equal("draft", stage.View.NoteEditor.NoteText);
    }

    [Fact]
    public void AListGoesAwayWithWhatItBelongsTo()
    {
        using var stage = WithTable();
        Open(stage, "filter");
        stage.View.CellControl.Grid.Focus();
        stage.Press("Ctrl+Shift+L");
        Assert.Null(stage.Sheet.AutoFilter);
        Assert.False(stage.View.IsFilterDropdownVisible);
        stage.Press("Ctrl+Z");
        Assert.NotNull(stage.Button("Filter, on"));
        Open(stage, "filter");
        stage.View.Workbook.History.Redo();
        Assert.False(stage.View.IsFilterDropdownVisible);
        Assert.NotNull(stage.Button("Filter"));

        stage.Sheet.AddDataValidation(ListRule("Yes,No", "B2"));
        stage.Select("B2");
        stage.Press("Alt+Down");
        Assert.True(stage.View.IsValidationPicklistVisible);
        stage.Click(stage.CellPoint("D5"));
        Assert.False(stage.View.IsValidationPicklistVisible);
        Assert.Equal("D5", stage.View.AddressText);
        Assert.Equal("12", stage.Sheet[1, 1]);
    }

    [Fact]
    public void OnlyOneEditorIsOpenAndFindStaysNextToIt()
    {
        using var stage = WithTable();
        stage.Press("Ctrl+F");
        var validation = Open(stage, "validation");
        var sort = Open(stage, "sort");
        Assert.False(validation.IsPanelVisible);
        Assert.True(sort.IsPanelVisible);
        Assert.True(stage.View.IsFindReplaceVisible);

        // Find is for moving around, so it stays open on the next worksheet and searches there.
        stage.Press("Ctrl+F");
        stage.Type("sheet only");
        stage.Press("Ctrl+PageDown");
        Assert.False(sort.IsPanelVisible);
        Assert.True(stage.View.IsFindReplaceVisible);
        stage.Press("F3");
        Assert.Equal("1 of 1", stage.View.FindReplace.MatchCountText);
        Assert.Equal("Sheet2", stage.View.Workbook.SelectedSheet.Name);
    }

    public static TheoryData<string, string> BadRanges => new(
        from address in new[] { "A?", "CW101", "", "  ", "A1:B", "B3:CW101", "1A", "A0", "Sheet2!A1" }
        from editor in new[] { "validation", "conditional format" }
        select (address, editor));

    [Theory, MemberData(nameof(BadRanges))]
    public void ABadRangeIsExplainedNextToTheFieldAndChangesNothing(string address, string editor)
    {
        using var stage = new CellsStage();
        stage.Sheet.AddDataValidation(ListRule("Yes,No", "A1:B3"));
        stage.Sheet.AddConditionalFormat(Highlight(new ConditionalFormatRule(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Equal, "1"), "A1:B3"));
        stage.History.Reset();
        string before = Describe(stage.Sheet);
        var panel = Open(stage, editor);
        var range = stage.Edit(editor == "validation" ? "Validation range" : "Format range", panel);
        stage.Type("7");

        foreach (string action in new[] { "Apply", "Clear", "Enter" })
        {
            range.Text = address;
            stage.View.CellControl.Grid.Focus();
            if (action == "Enter")
            {
                range.Focus();
                stage.Press("Enter");
            }
            else
            {
                stage.Click(CellsStage.Descendants(panel).OfType<Broiler.UI.Button.Standard.StandardButton>().Single(b => b.Text == action));
            }

            Assert.NotEqual(string.Empty, panel.ErrorText);
            Assert.Same(range, stage.Session.FocusedElement);
            Assert.Equal(address, range.Text);
            Assert.Equal("7", CellsStage.Descendants(panel).OfType<StandardEdit>().ElementAt(1).Text);
            Assert.True(panel.IsPanelVisible);
            Assert.Equal(before, Describe(stage.Sheet));
            Assert.False(stage.History.CanUndo);
        }

        // Correcting the range in place is enough to go on.
        range.Text = "D4";
        stage.Press("Enter");
        Assert.False(panel.IsPanelVisible);
        Assert.True(stage.History.CanUndo);
    }

    [Fact]
    public void ReplacingTheRuleOfOneCellKeepsTheOtherFive()
    {
        using var stage = new CellsStage(WithListRules());
        stage.Select("A2");
        stage.Run("data.validation");
        Assert.Equal("A2", stage.View.DataValidationDialog.RangeEdit.Text);
        Assert.Equal("Yes,No", stage.View.DataValidationDialog.Val1Edit.Text);
        stage.Edit("Source").SelectAll();
        stage.Type("New");
        stage.Press("Enter");

        Assert.Equal(["A2"], stage.Sheet.Where("A1:D6", (r, c) => stage.Sheet.GetDataValidation(r, c)?.Formula1 == "New"));
        Assert.Equal(["A1", "B1", "B2", "A3", "B3"], stage.Sheet.Where("A1:D6", (r, c) => stage.Sheet.GetDataValidation(r, c)?.Formula1 == "Yes,No"));
        Assert.Equal(["D5", "D6"], stage.Sheet.Where("A1:D6", (r, c) => stage.Sheet.GetDataValidation(r, c)?.Formula1 == "Red,Green"));
        Assert.Equal(DataValidationErrorStyle.Warning, stage.Sheet.GetDataValidation(0, 0)!.ErrorStyle);

        // One operation, so one step back.
        stage.Press("Ctrl+Z");
        Assert.Equal(6, stage.Sheet.Where("A1:B3", (r, c) => stage.Sheet.GetDataValidation(r, c)?.Formula1 == "Yes,No").Length);
        Assert.False(stage.History.CanUndo);
    }

    [Theory]
    [InlineData("panel")]
    [InlineData("menu")]
    public void ClearingTheMiddleOfARuleKeepsTheEightCellsAround(string way)
    {
        using var stage = new CellsStage(new SheetModel(20, 20));
        var rule = new ConditionalFormatRule(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Equal, "1",
            Style: new ConditionalFormatStyle(Shading: RuleChoices.Styles[0].Fill));
        stage.Sheet.AddConditionalFormat(Highlight(rule, "A1:C3"));
        stage.Sheet.AddConditionalFormat(Highlight(rule, "F6:F7"));
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
                stage.Sheet.SetInput(r, c, "1");
        stage.Select("B2");
        if (way == "menu")
        {
            stage.Run("format.conditional.clear-selected");
        }
        else
        {
            stage.Run("format.conditional.manage");
            stage.Click(stage.Button("Clear rules from the range"));
        }

        bool Formatted(int r, int c) => ConditionalFormatEngine.Evaluate(stage.Sheet, r, c)?.Shading is not null;
        Assert.Equal(["A1", "B1", "C1", "A2", "C2", "A3", "B3", "C3"], stage.Sheet.Where("A1:C3", Formatted));
        Assert.Equal(2, stage.Sheet.ConditionalFormats.Count);
        stage.Press("Ctrl+Z");
        Assert.Equal(9, stage.Sheet.Where("A1:C3", Formatted).Length);
    }

    [Theory]
    [InlineData("panel")]
    [InlineData("menu")]
    public void ClearingPartOfAComparisonIsExplainedFirst(string way)
    {
        using var stage = new CellsStage(new SheetModel(20, 20));
        stage.Sheet.AddConditionalFormat(Highlight(new ConditionalFormatRule(ConditionalFormatRuleType.DuplicateValues), "A1:A5"));
        stage.History.Reset();
        stage.Select("A3");
        var panel = stage.View.ConditionalFormatDialog;
        if (way == "menu")
        {
            stage.Run("format.conditional.clear-selected");
        }
        else
        {
            stage.Run("format.conditional.manage");
            stage.Click(panel.ClearButton);
        }

        Assert.Contains("duplicate values", panel.ErrorText);
        Assert.Contains("A3", panel.ErrorText);
        Assert.False(stage.History.CanUndo);
        Assert.Equal("Clear anyway", panel.ClearButton.Text);

        // The explanation is for this range. Another range starts over.
        panel.RangeEdit.Text = "A4";
        Assert.Equal("Clear", panel.ClearButton.Text);
        panel.RangeEdit.Text = "A3";
        stage.Click(panel.ClearButton);
        stage.Click(panel.ClearButton);
        Assert.False(panel.IsPanelVisible);
        Assert.Equal(["A1:A2", "A4:A5"], stage.Sheet.ConditionalFormats.Single().Ranges.Select(r => CellRanges.Describe(r)));
    }

    [Fact]
    public void ClearingAWholeWorksheetIsACommandOfItsOwn()
    {
        using var stage = new CellsStage(new SheetModel(20, 20));
        stage.Sheet.AddConditionalFormat(Highlight(new ConditionalFormatRule(ConditionalFormatRuleType.DuplicateValues), "A1:A5"));
        stage.Sheet.AddConditionalFormat(Highlight(new ConditionalFormatRule(ConditionalFormatRuleType.DuplicateValues), "D1:D5"));
        stage.Select("B2");
        stage.Run("format.conditional.clear-all");
        Assert.Empty(stage.Sheet.ConditionalFormats);
        stage.Press("Ctrl+Z");
        Assert.Equal(2, stage.Sheet.ConditionalFormats.Count);
    }

    [Fact]
    public void ALinkToAnotherWorksheetFollowsTheSameRules()
    {
        using var stage = WithTable();
        var link = new CellHyperlink("#Sheet2!C3");
        stage.Select("B2");

        // What is being typed is finished first, and the selection is there again on the way back.
        stage.Type("13");
        Assert.True(stage.View.CellControl.NavigateHyperlink(link));
        Assert.Equal(("Sheet2", "C3"), (stage.View.Workbook.SelectedSheet.Name, stage.View.AddressText));
        Assert.Equal("Sheet2", stage.View.WorksheetTabs.SelectedTab!.Header);
        stage.Press("Ctrl+PageUp");
        Assert.Equal(("Sheet1", "B2", "13"), (stage.View.Workbook.SelectedSheet.Name, stage.View.AddressText, stage.Sheet[1, 1]));

        var panel = Open(stage, "validation");
        Edit(stage, panel);
        stage.View.CellControl.NavigateHyperlink(link);
        stage.Frame();
        stage.Answer("Keep editing");
        Assert.Equal("Sheet1", stage.View.Workbook.SelectedSheet.Name);
        Assert.True(panel.IsPanelVisible);

        // Within the worksheet nothing closes, so nothing is asked.
        stage.View.CellControl.NavigateHyperlink(new CellHyperlink("#D5"));
        Assert.Null(stage.Question);
        Assert.Equal("D5", stage.View.AddressText);

        stage.View.CellControl.NavigateHyperlink(link);
        stage.Frame();
        stage.Answer("Discard entries");
        Assert.Equal(("Sheet2", "C3"), (stage.View.Workbook.SelectedSheet.Name, stage.View.AddressText));

        // Text that is refused keeps the cell.
        stage.View.SetEntryMode(CellEntryMode.Number);
        stage.Type("x");
        Assert.False(stage.View.CellControl.NavigateHyperlink(new CellHyperlink("#Sheet1!A1")));
        Assert.Equal("Sheet2", stage.View.Workbook.SelectedSheet.Name);
        Assert.Equal("x", stage.View.CellControl.Grid.Draft);
    }

    private static void Submit(CellsPanel panel)
    {
        switch (panel)
        {
            case DataValidationPanel validation:
                validation.Apply();
                validation.Clear();
                break;
            case ConditionalFormatPanel format:
                format.Apply();
                format.Clear();
                break;
            case SortDialog sort: sort.ApplySort(); break;
            case FilterDropdownPopup filter: filter.Apply(); break;
            case NoteEditPanel note:
                note.Save();
                note.Delete();
                break;
            case HyperlinkPanel link:
                link.Apply();
                link.Remove();
                break;
        }
    }

    /// <summary>Everything the editors can change, as text.</summary>
    private static string Describe(SheetModel sheet) => string.Join('\n',
        string.Join('|', sheet.DataValidations.Select(v => v.Formula1 + CellRanges.Describe(v.Ranges))),
        string.Join('|', sheet.ConditionalFormats.Select(f => f.Rules.Count + CellRanges.Describe(f.Ranges))),
        string.Join('|', Range("A1:D6").EnumerateCells(sheet.RowCount, sheet.ColumnCount)
            .Select(c => sheet[c.Row, c.Column] + sheet.GetCellNote(c.Row, c.Column)?.Text + sheet.GetCellHyperlink(c.Row, c.Column)?.Target)),
        string.Join('|', Enumerable.Range(0, sheet.RowCount).Where(sheet.IsRowHidden)),
        sheet.AutoFilter?.Columns.Count.ToString());

    [Theory]
    [InlineData(DataValidationType.WholeNumber, "1.5", "10", "Value", "whole number")]
    [InlineData(DataValidationType.WholeNumber, "1", "=B2", "Maximum", "whole number")]
    [InlineData(DataValidationType.Decimal, "1,5", "10", "Value", "number such as 10 or 2.5")]
    [InlineData(DataValidationType.Date, "soon", "2026-12-31", "Value", "date such as")]
    [InlineData(DataValidationType.Date, "2026-12-31", "2026-01-01", "Maximum", "smaller than the minimum")]
    [InlineData(DataValidationType.TextLength, "10", "2", "Maximum", "smaller than the minimum")]
    public void AValidationOnlyTakesLimitsItCanCompareWith(DataValidationType type, string low, string high, string field, string reason)
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Run("data.validation");
        var panel = stage.View.DataValidationDialog;
        panel.SelectType(type);
        (panel.Val1Edit.Text, panel.Val2Edit.Text) = (low, high);
        stage.Press("Enter");
        Assert.Contains(reason, panel.ErrorText);
        Assert.Equal(field == "Maximum" ? panel.Val2Edit : panel.Val1Edit, stage.Session.FocusedElement);
        Assert.Empty(stage.Sheet.DataValidations);

        // A rule from a file may refer to cells. Its other settings can still be changed.
        stage.Press("Escape");
        stage.Sheet.AddDataValidation(new DataValidation([Range("B2")], type, DataValidationOperator.Between, "=C1", "=C2"));
        stage.Run("data.validation");
        panel.ErrorMsgEdit.Text = "Ask the office.";
        stage.Press("Enter");
        Assert.Equal(("=C1", "Ask the office."), (Assert.Single(stage.Sheet.DataValidations).Formula1, stage.Sheet.DataValidations[0].ErrorMessage));
    }

    [Theory]
    [InlineData("greater-than", "=B2", "", true)]
    [InlineData("less-than", "ten", "", true)]
    [InlineData("between", "1", "B2", true)]
    [InlineData("between", "10", "1", false)]
    [InlineData("equal-to", "ten", "", false)]
    public void AComparisonOnlyTakesNumbers(string rule, string first, string second, bool isRefused)
    {
        using var stage = new CellsStage();
        stage.Select("B2:B3");
        stage.Run("format.conditional." + rule);
        var panel = stage.View.ConditionalFormatDialog;
        (panel.Val1Edit.Text, panel.Val2Edit.Text) = (first, second);
        stage.Press("Enter");
        Assert.Equal(isRefused, panel.ErrorText.Contains("Enter a number"));
        Assert.Equal(isRefused ? 0 : 1, stage.Sheet.ConditionalFormats.Count);
    }

    [Fact]
    public void RemovingTheOnlyWorksheetIsRefusedAtOnce()
    {
        using var stage = new CellsStage();
        stage.Select("B2");
        stage.Run("data.validation");
        stage.Type("Yes,No");
        stage.Click(stage.Button("Remove worksheet"));
        Assert.Null(stage.Question);
        Assert.Contains("at least one worksheet", stage.View.StatusText);
        Assert.Single(stage.View.Workbook.Sheets);
    }
}
