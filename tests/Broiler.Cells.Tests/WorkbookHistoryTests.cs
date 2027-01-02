using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

public sealed class WorkbookHistoryTests
{
    /// <summary>Everything a worksheet shows and saves, as text, so that two states can be compared completely.</summary>
    internal static string Describe(WorkbookModel workbook)
    {
        var text = new System.Text.StringBuilder();
        foreach (var worksheet in workbook.Sheets)
        {
            var sheet = worksheet.Sheet;
            text.AppendLine($"[{worksheet.Id} {worksheet.Name}]");
            foreach (var position in sheet.PopulatedPositions.OrderBy(p => p.Row).ThenBy(p => p.Column))
            {
                var content = sheet.GetContent(position.Row, position.Column);
                if (content != new CellContent(CellValue.Empty, string.Empty))
                    text.AppendLine($"{position.ToAddress()} '{sheet[position]}' {content}");
            }

            text.AppendLine("merges " + string.Join(' ', sheet.Merges));
            text.AppendLine("formats " + string.Join(' ', sheet.ConditionalFormats.Select(f => CellRanges.Describe(f.Ranges) + string.Join('+', f.Rules))));
            text.AppendLine("validations " + string.Join(' ', sheet.DataValidations.Select(v => CellRanges.Describe(v.Ranges) + v.Type + v.Formula1 + v.ErrorStyle)));
            text.AppendLine("hidden " + string.Join(',', sheet.HiddenRows.Order()) + " | " + string.Join(',', sheet.HiddenColumns.Order()));
            text.AppendLine("outline " + string.Join(',', sheet.GetRowGroups()) + " | " + string.Join(',', sheet.GetColumnGroups())
                + " collapsed " + string.Join(',', sheet.GetRowGroups().Where(g => sheet.IsRowGroupCollapsed(g.Start, g.End, g.Level))));
            text.AppendLine("filter " + sheet.AutoFilter?.Range + string.Join(',', sheet.AutoFilter?.Columns.SelectMany(c => c.Values) ?? []));
            text.AppendLine($"view {sheet.ShowGridlines} {sheet.FrozenRows} {sheet.FrozenColumns} {sheet.SplitRows} {sheet.SplitColumns}");
            text.AppendLine("sizes " + string.Join(',', sheet.GetExplicitColumnWidths() ?? []) + " | "
                + string.Join(',', Enumerable.Range(0, sheet.RowCount).Select(r => sheet.GetRowHeight(r))));
        }

        return text.ToString();
    }

    public static TheoryData<string> Operations => [.. All.Keys];

    private static readonly Dictionary<string, Action<WorkbookModel>> All = new()
    {
        ["typed value"] = w => w.Sheets[0].Sheet.SetInput(5, 5, "12"),
        ["literal text"] = w => w.Sheets[0].Sheet[5, 5] = "=not a formula",
        ["formula"] = w => w.Sheets[0].Sheet.SetInput(5, 5, "=B2*2", CellEntryMode.Formula),
        ["clear a formula"] = w => w.Sheets[0].Sheet.SetInput(3, 1, ""),
        ["number format"] = w => w.Sheets[0].Sheet.SetNumberFormat(1, 1, "0.00"),
        ["font"] = w => w.Sheets[0].Sheet.SetCellFont(1, 1, new InlineStyle { Bold = true }),
        ["fill on an empty cell"] = w => w.Sheets[0].Sheet.SetCellShading(8, 8, BColor.Red),
        ["borders"] = w => CellAppearance.ApplyBorders(w.Sheets[0].Sheet, new HashSet<CellPosition> { new(1, 1), new(1, 2) }, CellBorderPreset.All, BColor.Green),
        ["alignment"] = w => w.Sheets[0].Sheet.SetCellAlignment(1, 1, TextAlignment.Center),
        ["vertical alignment"] = w => w.Sheets[0].Sheet.SetCellVerticalAlignment(1, 1, CellVerticalAlignment.Bottom),
        ["wrap"] = w => w.Sheets[0].Sheet.SetCellWrapText(1, 1, true),
        ["note"] = w => w.Sheets[0].Sheet.SetCellNote(1, 1, "a note", "me"),
        ["delete note"] = w => w.Sheets[0].Sheet.ClearCellNote(2, 0),
        ["link"] = w => w.Sheets[0].Sheet.SetCellHyperlink(1, 1, "https://example.com"),
        ["remove link"] = w => w.Sheets[0].Sheet.ClearCellHyperlink(2, 0),
        ["merge over content"] = w => w.Sheets[0].Sheet.MergeCells(1, 0, 2, 1),
        ["merge across a merge"] = w => w.Sheets[0].Sheet.MergeCells(12, 1, 13, 2),
        ["unmerge"] = w => w.Sheets[0].Sheet.Unmerge(12, 0),
        ["fill"] = w => AutoFillEngine.Fill(w.Sheets[0].Sheet, Range("B2:B4"), Range("B2:B9")),
        ["sort"] = w => TableSortEngine.SortRange(w.Sheets[0].Sheet, Range("A1:B4"), [new SortKey(1)]),
        ["replace in the workbook"] = w => CellSearchEngine.ReplaceAllInWorkbook(w, new CellSearchOptions { SearchText = "sheet", ReplaceText = "tab" }),
        ["column width"] = w => w.Sheets[0].Sheet.SetColumnWidth(2, 133),
        ["row height"] = w => w.Sheets[0].Sheet.SetRowHeight(2, 44),
        ["conditional format"] = w => w.Sheets[0].Sheet.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.Blanks), "A1")),
        ["clear part of a conditional format"] = w => w.Sheets[0].Sheet.ClearConditionalFormats(Range("B3")),
        ["clear all conditional formats"] = w => w.Sheets[0].Sheet.ClearConditionalFormats(),
        ["data validation"] = w => w.Sheets[0].Sheet.SetDataValidation(Range("A2"), ListRule("Maybe", "A2")),
        ["clear data validation"] = w => w.Sheets[0].Sheet.ClearDataValidations(Range("B2")),
        ["filter"] = w => w.Sheets[0].Sheet.ApplyFilter(0, ["Pens"], includeBlanks: false),
        ["clear filter"] = w => w.Sheets[0].Sheet.ClearFilter(1),
        ["remove filter"] = w => w.Sheets[0].Sheet.RemoveAutoFilter(),
        ["hide rows"] = w => w.Sheets[0].Sheet.SetRowsHidden(14, 2, true),
        ["hide columns"] = w => w.Sheets[0].Sheet.SetColumnsHidden(4, 2, true),
        ["group rows"] = w => w.Sheets[0].Sheet.GroupRows(15, 17),
        ["collapse a group"] = w => w.Sheets[0].Sheet.SetRowGroupCollapsed(8, 10, collapsed: true),
        ["ungroup rows"] = w => w.Sheets[0].Sheet.UngroupRows(8, 10),
        ["clear outline"] = w => w.Sheets[0].Sheet.ClearOutlines(),
        ["freeze"] = w => w.Sheets[0].Sheet.FreezePanes(1, 2),
        ["split"] = w => w.Sheets[0].Sheet.SetSplit(3, 2),
        ["gridlines"] = w => w.Sheets[0].Sheet.ToggleGridlines(),
        ["add worksheet"] = w => w.Add(),
        ["rename worksheet"] = w => w.Rename(0, "Renamed"),
        ["remove worksheet"] = w => w.Remove(1),
    };

    private static WorkbookModel Busy()
    {
        var workbook = TwoSheets();
        var sheet = workbook.Sheets[0].Sheet;
        sheet.SetInput(0, 1, "Quantity");
        sheet.SetInput(1, 0, "Paper");
        sheet.SetInput(1, 1, "12");
        sheet.SetInput(2, 0, "Pens");
        sheet.SetInput(2, 1, "4");
        sheet.SetInput(3, 1, "=B2+B3", CellEntryMode.Formula);
        sheet.SetCellNote(2, 0, "old note");
        sheet.SetCellHyperlink(2, 0, "https://example.org", "tip");
        sheet.SetInput(12, 0, "merged");
        sheet.MergeCells(12, 0, 12, 1);
        sheet.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.DuplicateValues, Style: new(Shading: BColor.Red)), "A1:C4"));
        sheet.AddDataValidation(ListRule("Yes,No", "A1:B3"));
        sheet.SetAutoFilter(Range("A1:B3"));
        sheet.ApplyFilter(1, ["12"], includeBlanks: false);
        sheet.GroupRows(8, 10);
        sheet.SetColumnWidth(0, 100);
        workbook.Sheets[1].Sheet.SetInput(1, 0, "=Sheet1!B4", CellEntryMode.Formula);
        workbook.History.Reset();
        return workbook;
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public void UndoAndRedoRestoreTheCompleteState(string operation) => CheckRoundTrip(operation, Busy());

    /// <summary>
    /// An opened file keeps its cells in the imported worksheet until they are edited, which is a second way to store
    /// them. All operations run on one copy: each leaves it as it found it, so the last save has to equal the first.
    /// </summary>
    [Fact]
    public void AnOpenedFileIsRestoredCompletelyAndSavesAsIfNothingHappened()
    {
        var workbook = Load(Save(Busy()));
        string saved = Contents(Load(Save(workbook)));
        foreach (string operation in All.Keys)
        {
            CheckRoundTrip(operation, workbook);
            workbook.History.Reset();
        }

        Assert.Equal(saved, Contents(Load(Save(workbook))));

        static byte[] Save(WorkbookModel workbook)
        {
            using var stream = new MemoryStream();
            SheetDocumentSerializer.Save(workbook.Sheets[0].Sheet, stream, "busy.xlsx");
            return stream.ToArray();
        }

        static WorkbookModel Load(byte[] bytes) => SheetDocumentSerializer.Load(new MemoryStream(bytes), "busy.xlsx").Workbook!;

        // Worksheet identities are made up again on every load.
        static string Contents(WorkbookModel workbook) => string.Join('\n', Describe(workbook).Split('\n').Where(l => !l.StartsWith('[')));
    }

    private static void CheckRoundTrip(string operation, WorkbookModel workbook)
    {
        Assert.False(workbook.IsModified);
        Assert.False(workbook.History.CanUndo);
        string before = Describe(workbook);
        int changes = 0;
        void Count(object? sender, EventArgs args) => changes++;
        workbook.Changed += Count;

        All[operation](workbook);

        string after = Describe(workbook);
        Assert.True(before != after, operation + " changed nothing");
        Assert.True(workbook.IsModified, operation);
        Assert.Equal((operation, 1), (operation, changes));
        Assert.Equal((operation, 1), (operation, workbook.History.RetainedOperations));

        Assert.NotNull(workbook.History.Undo());
        Assert.Equal(before, Describe(workbook));
        Assert.False(workbook.IsModified);
        Assert.False(workbook.History.CanUndo);

        Assert.NotNull(workbook.History.Redo());
        Assert.Equal(after, Describe(workbook));
        Assert.True(workbook.IsModified);
        Assert.False(workbook.History.CanRedo);

        // And once more, because replaying must not add entries of its own.
        workbook.History.Undo();
        Assert.Equal(before, Describe(workbook));
        Assert.Equal(1, workbook.History.RetainedOperations);
        workbook.Changed -= Count;
    }

    [Fact]
    public void EditsThatChangeNothingLeaveNoTrace()
    {
        var workbook = Busy();
        var sheet = workbook.Sheets[0].Sheet;

        sheet.SetInput(1, 1, "12");
        sheet.SetInput(1, 1, "12", force: true);
        sheet[1, 0] = "Paper";
        sheet.SetInput(3, 1, "=B2+B3", CellEntryMode.Formula, force: true);
        sheet.SetCellFont(1, 1, sheet.GetContent(1, 1).Font);
        sheet.SetColumnWidth(0, 100);
        sheet.SetDataValidation(Range("A1:B3"), ListRule("Yes,No", "A1:B3"));
        sheet.ApplyFilter(1, ["12"], includeBlanks: false);
        sheet.ReapplyFilters();
        sheet.Recalculate();
        workbook.Select(1);
        workbook.Select(0);
        using (workbook.BeginChange("Nothing in the end"))
        {
            sheet.SetInput(5, 5, "temporary");
            sheet.SetInput(5, 5, "");
        }

        Assert.Throws<FormatException>(() => sheet.SetInput(1, 1, "not a number", CellEntryMode.Number));
        Assert.Throws<ArgumentException>(() => workbook.Rename(0, "Sheet2"));
        Assert.Throws<ArgumentException>(() => workbook.Rename(0, "a/b"));

        Assert.False(workbook.History.CanUndo);
        Assert.False(workbook.IsModified);
    }

    [Fact]
    public void OneChangeIsOneStepAndOneEventPerSheet()
    {
        var workbook = TwoSheets();
        int first = 0, second = 0, all = 0;
        workbook.Sheets[0].Sheet.Changed += (_, _) => first++;
        workbook.Sheets[1].Sheet.Changed += (_, _) => second++;
        workbook.Changed += (_, _) => all++;

        using (workbook.BeginChange("Paste"))
        {
            for (int row = 0; row < 10; row++)
            {
                workbook.Sheets[0].Sheet.SetInput(row, 1, row.ToString());
                workbook.Sheets[1].Sheet.SetInput(row, 1, row.ToString());
            }

            Assert.Equal(0, all);
        }

        Assert.Equal((1, 1, 1), (first, second, all));
        Assert.Equal("Paste", workbook.History.UndoLabel);
        Assert.Equal("Paste", workbook.History.Undo()?.Label);
        Assert.Equal(string.Empty, workbook.Sheets[0].Sheet[9, 1]);
        Assert.Equal(string.Empty, workbook.Sheets[1].Sheet[9, 1]);
        Assert.Equal("Paste", workbook.History.RedoLabel);
    }

    [Fact]
    public void ADiscardedChangePutsEverythingBack()
    {
        var workbook = Busy();
        string before = Describe(workbook);
        using (var change = workbook.BeginChange("Given up"))
        {
            workbook.Sheets[0].Sheet.SetInput(1, 1, "99");
            workbook.Sheets[0].Sheet.ClearDataValidations();
            workbook.Remove(1);
            change.Discard();
        }

        Assert.Equal(before, Describe(workbook));
        Assert.False(workbook.History.CanUndo);
        Assert.False(workbook.IsModified);
    }

    [Fact]
    public void ANewEditDropsWhatCouldBeRedone()
    {
        var sheet = new SheetModel();
        var history = new WorkbookModel(sheet).History;
        sheet.SetInput(0, 0, "one");
        sheet.SetInput(0, 0, "two");
        history.Undo();
        Assert.True(history.CanRedo);

        sheet.SetInput(0, 1, "other");

        Assert.False(history.CanRedo);
        Assert.Null(history.Redo());
        history.Undo();
        history.Undo();
        Assert.Equal(string.Empty, sheet[0, 0]);
        Assert.Null(history.Undo());
    }

    [Fact]
    public void TheSavedPointFollowsTheContentsAndNotTheNumberOfSteps()
    {
        var sheet = new SheetModel();
        var workbook = new WorkbookModel(sheet);
        var flips = new List<bool>();
        workbook.ModifiedChanged += (_, _) => flips.Add(workbook.IsModified);

        sheet.SetInput(0, 0, "saved");
        workbook.History.MarkSaved();
        Assert.False(workbook.IsModified);

        sheet.SetInput(0, 0, "later");
        workbook.History.Undo();
        Assert.False(workbook.IsModified);

        // Undo past the save, then edit: no number of undos leads back to what is in the file.
        workbook.History.Undo();
        Assert.True(workbook.IsModified);
        sheet.SetInput(0, 0, "elsewhere");
        workbook.History.Undo();
        Assert.True(workbook.IsModified);
        Assert.Equal([true, false, true, false, true], flips);
    }

    [Fact]
    public void AnEditDuringASlowWriteStaysModified()
    {
        var sheet = new SheetModel();
        var workbook = new WorkbookModel(sheet);
        sheet.SetInput(0, 0, "written");
        long written = workbook.History.Revision;
        sheet.SetInput(0, 0, "typed while writing");

        workbook.History.MarkSaved(written);

        Assert.True(workbook.IsModified);
        workbook.History.Undo();
        Assert.False(workbook.IsModified);
    }

    [Fact]
    public void TheHistoryIsBoundedAndTheSavedPointStaysCorrectBeyondIt()
    {
        var sheet = new SheetModel();
        var workbook = new WorkbookModel(sheet);
        workbook.History.MaximumOperations = 3;
        for (int i = 1; i <= 5; i++)
            sheet.SetInput(0, 0, i.ToString());

        Assert.Equal(3, workbook.History.RetainedOperations);
        while (workbook.History.Undo() is not null) { }
        Assert.Equal("2", sheet[0, 0]);

        // The saved state was empty and can no longer be reached.
        Assert.True(workbook.IsModified);
    }

    [Fact]
    public void LargeOperationsAreLimitedByCellsButTheLastOneCanAlwaysBeUndone()
    {
        var sheet = new SheetModel(50, 50);
        var workbook = new WorkbookModel(sheet);
        workbook.History.MaximumCells = 250;
        for (int pass = 1; pass <= 4; pass++)
            FillBlock(10, pass);
        Assert.Equal(2, workbook.History.RetainedOperations);
        Assert.True(workbook.History.RetainedCells <= 250);

        FillBlock(50, 9);
        Assert.Equal(1, workbook.History.RetainedOperations);
        workbook.History.Undo();
        Assert.Equal("4", sheet[9, 9]);
        Assert.Equal(string.Empty, sheet[49, 49]);

        void FillBlock(int size, int value)
        {
            using var change = sheet.BeginChange("Paste");
            for (int row = 0; row < size; row++)
                for (int column = 0; column < size; column++)
                    sheet.SetInput(row, column, value.ToString());
        }
    }

    [Fact]
    public void StepsOfOneGestureAreUndoneTogether()
    {
        var sheet = new SheetModel();
        var workbook = new WorkbookModel(sheet);
        sheet.SetColumnWidth(0, 80);
        object drag = new();
        foreach (double width in new[] { 90.0, 120, 150 })
        {
            using var change = sheet.BeginChange("Resize column", drag);
            sheet.SetColumnWidth(0, width);
        }

        Assert.Equal(2, workbook.History.RetainedOperations);
        workbook.History.Undo();
        Assert.Equal(80, sheet.GetColumnWidth(0));
        workbook.History.Redo();
        Assert.Equal(150, sheet.GetColumnWidth(0));

        // A gesture that returns to its start is no change at all.
        object back = new();
        foreach (double width in new[] { 170.0, 150 })
        {
            using var change = sheet.BeginChange("Resize column", back);
            sheet.SetColumnWidth(0, width);
        }

        Assert.Equal(2, workbook.History.RetainedOperations);
        workbook.History.Undo();
        Assert.Equal(80, sheet.GetColumnWidth(0));
    }

    [Fact]
    public void ARemovedWorksheetComesBackWithItsIdentityPlaceAndContents()
    {
        var workbook = TwoSheets();
        workbook.Add("Sheet3");
        workbook.Select(1);
        var removed = workbook.SelectedSheet;
        removed.Sheet.SetInput(2, 2, "=A1", CellEntryMode.Formula);
        workbook.Sheets[0].Sheet.SetInput(3, 0, "=Sheet2!A1", CellEntryMode.Formula);
        Assert.Equal(SecondSentinel, workbook.Sheets[0].Sheet[3, 0]);
        int structure = 0;
        workbook.StructureChanged += (_, _) => structure++;

        workbook.Remove(1);
        Assert.Equal(1, structure);
        Assert.Equal("#REF!", workbook.Sheets[0].Sheet[3, 0]);

        workbook.History.Undo();

        Assert.Equal(["Sheet1", "Sheet2", "Sheet3"], workbook.Sheets.Select(s => s.Name));
        Assert.Same(removed, workbook.Sheets[1]);
        Assert.Same(removed, workbook.SelectedSheet);
        Assert.Same(workbook, removed.Sheet.Workbook);
        Assert.Equal(SecondSentinel, removed.Sheet[2, 2]);
        Assert.Equal(SecondSentinel, workbook.Sheets[0].Sheet[3, 0]);

        // Its own earlier edits can still be undone.
        workbook.History.Undo();
        workbook.History.Undo();
        Assert.Equal(string.Empty, removed.Sheet[2, 2]);
    }

    [Fact]
    public void ReplayShowsTheWorksheetAndSelectionItBelongsTo()
    {
        var workbook = TwoSheets();
        string first = workbook.Sheets[0].Id;
        using (var change = workbook.Sheets[0].Sheet.BeginChange("Paste"))
        {
            change.SelectionBefore = new WorksheetSelection(first, new CellPosition(1, 1));
            workbook.Sheets[0].Sheet.SetInput(1, 1, "x");
            change.SelectionAfter = new WorksheetSelection(first, new CellPosition(3, 3), new CellPosition(1, 1));
        }

        workbook.Select(1);
        var undone = workbook.History.Undo();
        Assert.Equal(0, workbook.SelectedIndex);
        Assert.Equal(new CellPosition(1, 1), undone?.Selection?.Active);

        workbook.Select(1);
        var redone = workbook.History.Redo();
        Assert.Equal(0, workbook.SelectedIndex);
        Assert.Equal(new CellPosition(3, 3), redone?.Selection?.Active);

        // Without a recorded selection, the touched area is shown.
        workbook.Sheets[1].Sheet.SetInput(4, 2, "y");
        var touched = workbook.History.Undo();
        Assert.Equal((workbook.Sheets[1].Id, new CellPosition(4, 2)), (touched?.Selection?.WorksheetId, touched?.Selection?.Active));
        Assert.Equal(1, workbook.SelectedIndex);
    }

    [Fact]
    public void AnOpenedFileStartsCleanWithNothingToUndo()
    {
        using var stream = new MemoryStream();
        SheetDocumentSerializer.Save(TwoSheets().Sheets[0].Sheet, stream, "two.xlsx");
        stream.Position = 0;
        var workbook = SheetDocumentSerializer.Load(stream, "two.xlsx").Workbook!;

        Assert.Equal(2, workbook.Sheets.Count);
        Assert.False(workbook.IsModified);
        Assert.False(workbook.History.CanUndo);
        Assert.Equal(FirstSentinel, workbook.Sheets[0].Sheet[0, 0]);
        Assert.False(workbook.IsModified);
    }
}
