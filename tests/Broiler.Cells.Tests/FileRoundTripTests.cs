using System.Collections.Concurrent;
using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

/// <summary>
/// Saves and reopens everything that the interface can create, one thing at a time. It checks the promise that people rely
/// on: what does not come back was named before saving, and nothing is named that does come back.
/// </summary>
public sealed class FileRoundTripTests
{
    private static readonly Dictionary<string, Action<SheetModel>> Contents = CreateContents();

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    [InlineData(".xls")]
    [InlineData(".csv")]
    public void WhatAFileLeavesOutIsNamedBefore(string extension)
    {
        var problems = new ConcurrentBag<string>();
        Parallel.ForEach(Contents, content =>
        {
            if (FindProblem(Create(content.Value), extension) is { } problem)
                problems.Add($"{content.Key}: {problem}");
        });
        Assert.True(problems.IsEmpty, string.Join('\n', problems.Order()));
    }

    [Fact]
    public void AnXlsxFileHoldsEverything() =>
        Assert.Empty(Contents.Where(c => FormatOmissions.Find(Create(c.Value).Sheets[0].Sheet, "book.xlsx").Count > 0).Select(c => c.Key));

    /// <summary>An opened file names a font and an alignment for every cell. That is not formatting that could get lost.</summary>
    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    [InlineData(".xls")]
    public void PlainCellsFromAnOpenedFileLoseNothing(string extension)
    {
        var sheet = Reopen(Create(s =>
        {
            s.SetInput(0, 0, "Item");
            s.SetInput(3, 1, "TRUE");
        }), extension).Sheets[0].Sheet;

        foreach (string other in new[] { ".csv", ".ods", ".xls", ".xlsx" })
            Assert.DoesNotContain(FormatOmissions.Find(sheet, "copy" + other), o => o.Worksheet == "Sheet1" && !o.IsLayout);
        sheet.SetCellFont(0, 0, sheet.GetContent(0, 0).Font with { Bold = true });
        sheet.SetCellFont(1, 0, sheet.GetContent(1, 0).Font with { FontSize = 20 });
        Assert.Contains(FormatOmissions.Find(sheet, "copy.csv"), o => o.Content == "2 styled cells");
    }

    /// <summary>Saves and reopens a workbook, and says what was lost without being named or named without being lost.</summary>
    internal static string? FindProblem(WorkbookModel workbook, string extension)
    {
        bool isText = extension == ".csv";
        var before = Read(workbook, isText);
        var omissions = FormatOmissions.Find(workbook.Sheets[0].Sheet, "book" + extension)
            .Where(o => !isText || o.Worksheet == workbook.Sheets[0].Name).ToArray();
        string named = FormatOmissions.Describe(omissions);
        bool isRefused = Array.Exists(omissions, o => o.StopsExport);

        WorkbookModel reopened;
        try
        {
            reopened = Reopen(workbook, extension);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            // The XLS writer knows more reasons to refuse a workbook, and its message names them.
            return isRefused || extension == ".xls" ? null : "refused without warning: " + error.Message;
        }

        if (isRefused)
            return "written although it was said to be refused: " + named;
        var after = Read(reopened, isText);
        string[] changes = [.. before.Except(after).Select(l => "- " + l), .. after.Except(before).Select(l => "+ " + l),
            .. workbook.Sheets.Zip(reopened.Sheets, (a, b) => FindSizeChanges(a.Name, a.Sheet, b.Sheet)).SelectMany(c => c)];
        if (changes.Length > 0)
            return named.Length > 0 ? null : string.Join("  ", changes.Take(4));

        // The text of a number in a CSV file can look the same without being the same number.
        return named.Length == 0 || (isText && named.Contains("formatted number")) ? null : "named although it came back: " + named;
    }

    /// <summary>Sizes may change a little, because each format has its own unit for them.</summary>
    private static IEnumerable<string> FindSizeChanges(string name, SheetModel before, SheetModel after)
    {
        static bool Differ(double? a, double? b, double usual) => Math.Abs((a ?? usual) - (b ?? usual)) > 1;
        return Enumerable.Range(0, before.RowCount).Where(r => Differ(before.GetRowHeight(r), after.GetRowHeight(r), SheetModel.DefaultRowHeight))
                .Select(r => $"{name} row {r + 1} {before.GetRowHeight(r)} -> {after.GetRowHeight(r)}")
            .Concat(Enumerable.Range(0, before.ColumnCount).Where(c => Differ(before.GetColumnWidth(c), after.GetColumnWidth(c), SheetModel.DefaultColumnWidth))
                .Select(c => $"{name} column {c + 1} {before.GetColumnWidth(c)} -> {after.GetColumnWidth(c)}"));
    }

    private static WorkbookModel Create(Action<SheetModel> create)
    {
        var sheet = new SheetModel(12, 10);
        var workbook = new WorkbookModel(sheet, "Sheet1");
        workbook.Add("Sheet2", new SheetModel(6, 6)).Sheet.SetInput(0, 0, "7");
        workbook.Add("My sheet", new SheetModel(6, 6)).Sheet.SetInput(0, 0, "5");
        sheet.SetInput(0, 0, "1");
        sheet.SetInput(1, 0, "2");
        sheet.SetInput(2, 0, "3.5");
        sheet.SetInput(0, 1, "head");
        create(sheet);
        return workbook;
    }

    private static WorkbookModel Reopen(WorkbookModel workbook, string extension)
    {
        using var stream = new MemoryStream();
        SheetDocumentSerializer.Save(workbook.Sheets[0].Sheet, stream, "book" + extension);
        stream.Position = 0;
        var sheet = SheetDocumentSerializer.Load(stream, "book" + extension);
        return sheet.Workbook ?? new WorkbookModel(sheet, workbook.Sheets[0].Name);
    }

    /// <summary>What a workbook shows, one property per line. Spellings that mean the same are written alike.</summary>
    private static HashSet<string> Read(WorkbookModel workbook, bool isText)
    {
        var lines = new HashSet<string>();
        foreach (var worksheet in isText ? workbook.Sheets.Take(1) : workbook.Sheets)
        {
            var sheet = worksheet.Sheet;
            Add(worksheet.Name, "exists", "");
            foreach (var position in sheet.PopulatedPositions.Where(p => !sheet.IsCoveredCell(p.Row, p.Column)))
                AddCell($"{worksheet.Name}!{position.ToAddress()}", sheet, position);

            for (int row = 0; row < sheet.RowCount; row++)
                Add(worksheet.Name, $"row {row + 1}", (sheet.IsRowHidden(row), sheet.GetRowOutlineLevel(row)), "(False, 0)");
            for (int column = 0; column < sheet.ColumnCount; column++)
                Add(worksheet.Name, $"column {column + 1}", (sheet.IsColumnHidden(column), sheet.GetColumnOutlineLevel(column)), "(False, 0)");

            // A group is as good as closed when something else hides all of it, such as the group around it.
            foreach (var (start, end, level) in sheet.GetRowGroups())
                Add(worksheet.Name, "row group", (start, end, level, Enumerable.Range(start, end - start + 1).All(sheet.IsRowHidden)));
            foreach (var (start, end, level) in sheet.GetColumnGroups())
                Add(worksheet.Name, "column group", (start, end, level, Enumerable.Range(start, end - start + 1).All(sheet.IsColumnHidden)));
            foreach (var merge in sheet.Merges)
                Add(worksheet.Name, "merge", merge);
            Add(worksheet.Name, "panes", (sheet.FrozenRows, sheet.FrozenColumns, sheet.SplitRows, sheet.SplitColumns), "(0, 0, 0, 0)");
            Add(worksheet.Name, "gridlines", sheet.ShowGridlines, "True");
            Add(worksheet.Name, "filter", sheet.AutoFilter?.Range);
            foreach (var column in sheet.AutoFilter?.Columns ?? [])
                Add(worksheet.Name, $"filter {column.ColumnIndex}", string.Join('|', column.Values) + column.IncludeBlanks);

            // Cells applies every validation, whatever these two flags say.
            foreach (var rule in sheet.DataValidations)
                Add(worksheet.Name, "validation", CellRanges.Describe(rule.Ranges) + (rule with { Ranges = [], ShowInputMessage = false, ShowErrorMessage = false }));
            foreach (var format in sheet.ConditionalFormats)
                Add(worksheet.Name, "format", CellRanges.Describe(format.Ranges) + string.Join('+', format.Rules.Select(r => r with { Priority = 0 })));
        }

        return lines;

        void AddCell(string where, SheetModel sheet, CellPosition position)
        {
            var content = sheet.GetContent(position.Row, position.Column);
            var value = content.Value;
            if (!string.IsNullOrWhiteSpace(sheet[position]))
                Add(where, "text", string.Concat(sheet[position].Where(c => c == '\n' || !char.IsControl(c))));
            if (!isText)
            {
                Add(where, "kind", string.IsNullOrWhiteSpace(sheet[position]) ? CellValueType.Empty : value.Type, "Empty");
                Add(where, "number format", content.NumberFormat, "General");
            }

            // Writers add brackets, and some write TRUE as a function.
            Add(where, "formula", content.Formula?.Replace("TRUE()", "TRUE").Replace("(", "").Replace(")", ""));
            if (content.Shading.A > 0)
                Add(where, "fill", content.Shading);
            var font = content.Font;
            Add(where, "font", $"{font.Bold} {font.Italic} {font.Underline} {(font.Foreground is { A: > 0 } color ? color : "")}", "False False False ");
            foreach (var (side, border) in new[] { ("left", content.Borders.Left), ("top", content.Borders.Top), ("right", content.Borders.Right), ("bottom", content.Borders.Bottom) })
            {
                if (border.IsVisible)
                    Add(where, side, $"{border.Style} {border.Color}"); // XLSX files only know three widths
            }

            if (content.Alignment != (value.IsEmpty || value.IsText ? TextAlignment.Left : value.IsNumber ? TextAlignment.Right : TextAlignment.Center))
                Add(where, "alignment", content.Alignment, "Left");
            if (!isText || !sheet[position].Contains('\n'))
                Add(where, "wrap", content.WrapText, "False");
            if (content.Note is { } note)
                Add(where, "note", note.Author + note.Text);
            if (content.Hyperlink is { } link)
            {
                bool isPlace = CellLinks.TryFindPlace(link.Target, sheet, out var target, out var cell);
                Add(where, "link", (isPlace ? sheet.Workbook!.Sheets.First(s => s.Sheet == target).Name + cell : link.Target) + link.Tooltip);
            }
        }

        void Add(string where, string what, object? value, string usual = "-")
        {
            if (value?.ToString() is { } text && text != usual && (text.Length > 0 || what == "exists"))
                lines.Add($"{where} {what} {text}");
        }
    }

    private static Dictionary<string, Action<SheetModel>> CreateContents()
    {
        var all = new Dictionary<string, Action<SheetModel>>();
        foreach (string text in new[] { "plain", " spaces  inside ", "two\nlines", "copied\vfrom Word", "windows\r\nlines", "a\u0001b", "'0042", "'=A1", "é עברית 😀", "_x0041_", "&amp; <b> ]]> \"q\" 'q'",
            "0.1", "-7", "1E-10", "50%", "$5", "1,234", "12.50", "TRUE", "2026-02-03", "2/3/2026", "14:30", "#N/A" })
            all["typed " + text] = s => s.SetInput(1, 1, text);
        foreach (string text in new[] { "0042", "=A1", "TRUE", "12" })
            all["as text " + text] = s => s.SetInput(1, 1, text, CellEntryMode.Text);
        foreach (string text in new[] { "=A1+1", "=\"a\"&\"b\"", "=IF(A1<2,\"<\",\">\")", "=IF(A1=1,TRUE,FALSE)", "=Sheet2!A1", "='My sheet'!A1*2", "=SUM(A1:A3)", "=1/0", "=UNKNOWN(1)" })
            all["formula " + text] = s => s.SetInput(5, 1, text, CellEntryMode.Formula);
        foreach (var (name, format) in CellFormatUtility.Presets)
            all["format " + name] = s => s.SetNumberFormat(1, 0, format);
        foreach (string format in new[] { "0.000", "#,##0.00 \"EUR\"", "[Red]0;[Blue]-0", "dd.mm.yyyy", "0.0%", "@" })
            all["format code " + format] = s => s.SetNumberFormat(1, 0, format);

        var (red, black) = (new BColor(200, 2, 3), new BColor(0, 0, 0));
        foreach (var (row, column, where) in new[] { (1, 0, "a number"), (0, 1, "text"), (8, 4, "an empty cell") })
        {
            all["bold on " + where] = s => s.SetCellFont(row, column, new InlineStyle { Bold = true });
            all["italic and underline on " + where] = s => s.SetCellFont(row, column, new InlineStyle { Italic = true, Underline = true });
            all["text color on " + where] = s => s.SetCellFont(row, column, new InlineStyle { Foreground = red });
            all["fill on " + where] = s => s.SetCellShading(row, column, red);
            all["borders on " + where] = s => s.SetCellBorders(row, column, CellBorders.All(new TableBorder(black, 1)));
            all["centered on " + where] = s => s.SetCellAlignment(row, column, TextAlignment.Center);
            all["note on " + where] = s => s.SetCellNote(row, column, "first\nsecond <&> 😀", "A & B");
            all["web link on " + where] = s => s.SetCellHyperlink(row, column, "https://example.com/?a=1&b=2", "a tip <&>");
        }

        all["bold before an entry"] = s => { s.SetCellFont(5, 0, new InlineStyle { Bold = true }); s.SetInput(5, 2, "entry"); };
        all["number format on an empty cell"] = s => s.SetNumberFormat(8, 4, "0.00");
        all["note without an author"] = s => s.SetCellNote(1, 0, "a note");
        all["transparent fill"] = s => s.SetCellShading(1, 0, new BColor(200, 2, 3, 128));
        all["transparent text"] = s => s.SetCellFont(1, 0, new InlineStyle { Foreground = new BColor(200, 2, 3, 128) });
        foreach (var style in new[] { TableBorderStyle.Solid, TableBorderStyle.Dotted, TableBorderStyle.Dashed })
            all[$"{style} border"] = s => s.SetCellBorders(1, 0, new CellBorders(default, default, default, new TableBorder(red, 2, style)));
        all["wrapped"] = s => s.SetCellWrapText(0, 1, true);
        foreach (string target in new[] { "mailto:someone@example.com", "#B3", "#Sheet2", "Sheet2!C2", "#'My sheet'!B3" })
            all["link " + target] = s => s.SetCellHyperlink(0, 1, target);

        all["merged and centered"] = s => s.MergeCells(0, 0, 0, 1);
        all["merged rows"] = s => s.MergeCells(0, 0, 2, 1, center: false);
        foreach (var (at, where) in new[] { (1, "within the entries"), (8, "after the last entry") })
        {
            all["column width " + where] = s => s.SetColumnWidth(at, 150);
            all["row height " + where] = s => s.SetRowHeight(at, 50);
            all["hidden column " + where] = s => s.SetColumnHidden(at, true);
            all["hidden row " + where] = s => s.SetRowHidden(at, true);
        }

        all["row groups"] = s => { s.GroupRows(0, 2); s.GroupRows(1, 2); };
        all["collapsed rows"] = s => { s.GroupRows(0, 1); s.SetRowGroupCollapsed(0, 1, collapsed: true); };
        all["a hidden row in a group"] = s => { s.GroupRows(0, 3); s.SetRowHidden(1, true); };
        all["a closed group in an open one"] = s => { s.GroupRows(0, 3); s.GroupRows(1, 2); s.SetRowGroupCollapsed(1, 2, collapsed: true); };
        all["a hidden column in a group"] = s => { s.GroupColumns(0, 3); s.SetColumnHidden(1, true); };
        all["column groups"] = s => s.GroupColumns(0, 1);
        all["collapsed columns"] = s => { s.GroupColumns(0, 1); s.SetColumnGroupCollapsed(0, 1, collapsed: true); };
        all["row group after the last entry"] = s => s.GroupRows(8, 9);
        all["column group after the last entry"] = s => s.GroupColumns(8, 9);
        all["collapsed rows after the last entry"] = s => { s.GroupRows(8, 9); s.SetRowGroupCollapsed(8, 9, collapsed: true); };
        all["merged cells after the last entry"] = s => s.MergeCells(7, 2, 8, 4, center: false);
        all["no gridlines"] = s => s.ShowGridlines = false;
        all["frozen"] = s => s.FreezePanes(1, 2);
        all["split"] = s => s.SetSplit(2, 1);
        all["filter"] = s => s.SetAutoFilter(Range("A1:B3"));
        all["filter with a choice"] = s => { s.SetAutoFilter(Range("A1:B3")); s.ApplyFilter(0, ["2"], includeBlanks: false); };
        all["filter with blanks"] = s => { s.SetAutoFilter(Range("A1:B5")); s.ApplyFilter(0, ["2"], includeBlanks: true); };

        foreach (string list in new[] { "Yes,No", "a b, c", "=A1:A3", "='My sheet'!$A$1:$A$3" })
            all["list " + list] = s => s.AddDataValidation(ListRule(list, "B2:B3", "D5:E6"));
        foreach (var type in new[] { DataValidationType.WholeNumber, DataValidationType.Decimal, DataValidationType.Date, DataValidationType.TextLength })
        {
            var (low, high) = type == DataValidationType.Date ? ("2026-01-01", "2026-12-31") : ("1", "10");
            foreach (var comparison in Enum.GetValues<DataValidationOperator>())
            {
                bool hasTwo = comparison is DataValidationOperator.Between or DataValidationOperator.NotBetween;
                all[$"{type} {comparison}"] = s => s.AddDataValidation(new DataValidation([Range("B2:B3")], type, comparison, low, hasTwo ? high : null));
            }
        }

        all["custom validation"] = s => s.AddDataValidation(new DataValidation([Range("B2:B3")], DataValidationType.Custom, Formula1: "=A1>5"));

        var style1 = new ConditionalFormatStyle(Shading: new BColor(255, 199, 206), Foreground: new BColor(156, 0, 6));
        foreach (var comparison in new[] { ConditionalFormatOperator.GreaterThan, ConditionalFormatOperator.LessThan, ConditionalFormatOperator.Between, ConditionalFormatOperator.Equal })
            all[$"highlight {comparison}"] = s => s.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.CellIs, comparison, "1", comparison == ConditionalFormatOperator.Between ? "3" : null, style1), "A1:B3"));
        foreach (string text in new[] { "abc", "a \"b\" <&>", "12" })
        {
            all["highlight the value " + text] = s => s.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Equal, text, Style: style1), "A1:B3"));
            all["highlight text with " + text] = s => s.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.ContainsText, Formula1: text, Style: style1), "A1:B3"));
        }

        all["duplicates"] = s => s.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.DuplicateValues, Style: style1), "A1:A3", "D5:E6"));
        all["color scale"] = s => s.AddConditionalFormat(Highlight(new(ConditionalFormatRuleType.ColorScale, ColorScale: new ColorScaleConfiguration(red, black, new BColor(7, 8, 9))), "A1:B3"));
        foreach (string name in new[] { "R&D <x>", "It's", "Übersicht", "2026", "A1", "x!y", "v1.2" })
            all["worksheet " + name] = s => { s.Workbook!.Rename(0, name); s.Workbook.Sheets[1].Sheet.SetCellHyperlink(0, 0, CellLinks.ToPlace(name)); };
        return all;
    }
}
