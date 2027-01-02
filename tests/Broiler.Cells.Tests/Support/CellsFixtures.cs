using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Cells.Tests;

/// <summary>The disposable data that the UI/UX roadmap checks are written against.</summary>
internal static class CellsFixtures
{
    public const string FirstSentinel = "first sheet only";
    public const string SecondSentinel = "second sheet only";

    /// <summary>A workbook whose two worksheets hold different text at the same address, A1.</summary>
    public static WorkbookModel TwoSheets()
    {
        var first = new SheetModel(20, 20);
        first.SetInput(0, 0, FirstSentinel);
        var second = new SheetModel(20, 20);
        second.SetInput(0, 0, SecondSentinel);

        var workbook = new WorkbookModel(first);
        workbook.Add("Sheet2", second);
        workbook.Select(0);
        workbook.History.Reset();
        return workbook;
    }

    public static CellRangeAddress Range(string address) =>
        CellAddress.TryParse(address, out var cell) ? new CellRangeAddress(cell, cell)
        : CellRangeAddress.TryParse(address, out var range) ? range
        : throw new ArgumentException($"'{address}' is not a range.", nameof(address));

    public static DataValidation ListRule(string items, params string[] ranges) =>
        new([.. ranges.Select(Range)], DataValidationType.List, Formula1: items, ErrorMessage: "Choose from the list.",
            ErrorStyle: DataValidationErrorStyle.Warning, AllowBlank: false);

    public static ConditionalFormat Highlight(ConditionalFormatRule rule, params string[] ranges) =>
        new([.. ranges.Select(Range)], [rule]);

    /// <summary>A sheet with a list rule on A1:B3 and a second rule that does not touch it, on D5:D6.</summary>
    public static SheetModel WithListRules()
    {
        var sheet = new SheetModel(20, 20);
        sheet.AddDataValidation(ListRule("Yes,No", "A1:B3"));
        sheet.AddDataValidation(ListRule("Red,Green", "D5:D6"));
        return sheet;
    }

    /// <summary>The addresses in <paramref name="range"/> for which the predicate holds, in reading order.</summary>
    public static string[] Where(this SheetModel sheet, string range, Func<int, int, bool> predicate) =>
        [.. Range(range).EnumerateCells(sheet.RowCount, sheet.ColumnCount)
            .Where(cell => predicate(cell.Row, cell.Column)).Select(cell => cell.Format())];
}

/// <summary>A file in a directory of its own, so that leftovers of a failed write are visible too.</summary>
internal sealed class TemporaryFile : IDisposable
{
    public TemporaryFile(string name, string? contents = null)
    {
        Directory = System.IO.Directory.CreateTempSubdirectory("broiler-cells-test-").FullName;
        Path = System.IO.Path.Combine(Directory, name);
        if (contents is not null)
            File.WriteAllText(Path, contents);
    }

    public string Directory { get; }
    public string Path { get; }
    public string Sibling(string name) => System.IO.Path.Combine(Directory, name);
    public string[] FileNames => [.. System.IO.Directory.GetFiles(Directory).Select(f => System.IO.Path.GetFileName(f)).Order(StringComparer.Ordinal)];
    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
}
