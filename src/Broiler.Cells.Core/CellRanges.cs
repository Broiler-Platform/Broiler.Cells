using System.Globalization;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Cells.Core;

/// <summary>
/// Range arithmetic and strict address parsing shared by the rule editors, the menu commands and the sheet model,
/// so that an edit to part of a rule means the same thing wherever it starts.
/// </summary>
public static class CellRanges
{
    /// <summary>Whether the two ranges share at least one cell.</summary>
    public static bool Intersects(CellRangeAddress first, CellRangeAddress second) =>
        first.StartRow <= second.EndRow && first.EndRow >= second.StartRow &&
        first.StartCol <= second.EndCol && first.EndCol >= second.StartCol;

    /// <summary>Whether any range in the list shares a cell with <paramref name="range"/>.</summary>
    public static bool Intersects(IReadOnlyList<CellRangeAddress> ranges, CellRangeAddress range)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        for (int i = 0; i < ranges.Count; i++)
        {
            if (Intersects(ranges[i], range))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Takes <paramref name="removed"/> out of every range in the list. Ranges that do not touch it are kept as they
    /// are and in order; a range it cuts into is replaced, in place, by the up to four rectangles around the cut.
    /// </summary>
    /// <returns>The same list instance when nothing was removed.</returns>
    public static IReadOnlyList<CellRangeAddress> Subtract(IReadOnlyList<CellRangeAddress> ranges, CellRangeAddress removed)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        if (!Intersects(ranges, removed))
            return ranges;

        var remaining = new List<CellRangeAddress>(ranges.Count + 3);
        foreach (var range in ranges)
        {
            if (Intersects(range, removed))
                AddRemainder(remaining, range, removed);
            else
                remaining.Add(range);
        }

        return remaining;
    }

    /// <summary>Whether every cell of <paramref name="range"/> lies in at least one of the ranges.</summary>
    public static bool Covers(IReadOnlyList<CellRangeAddress> ranges, CellRangeAddress range)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        IReadOnlyList<CellRangeAddress> uncovered = [range];
        foreach (var candidate in ranges)
        {
            uncovered = Subtract(uncovered, candidate);
            if (uncovered.Count == 0)
                return true;
        }

        return false;
    }

    /// <summary>The number of cells in the range.</summary>
    public static long CountCells(CellRangeAddress range) =>
        ((long)range.EndRow - range.StartRow + 1) * ((long)range.EndCol - range.StartCol + 1);

    /// <summary>Formats a range for reading: a single cell as <c>B2</c>, anything larger as <c>A1:B3</c>.</summary>
    public static string Describe(CellRangeAddress range) =>
        !range.IsWholeColumn && !range.IsWholeRow && range.Start == range.End ? range.Start.Format() : range.Format();

    /// <summary>Formats a list of ranges for reading, such as <c>A1:B1, B2, A3:B3</c>.</summary>
    public static string Describe(IEnumerable<CellRangeAddress> ranges) => string.Join(", ", ranges.Select(Describe));

    /// <summary>
    /// Reads one A1 range that has to lie inside the sheet. Nothing is guessed: text that is not a range, or that
    /// reaches beyond the last row or column, is refused with a message that can be shown next to the field.
    /// </summary>
    public static bool TryParse(string? text, SheetModel sheet, out CellRangeAddress range, out string error)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        range = default;
        error = string.Empty;

        string trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            error = "Enter a cell range, such as A1:B3.";
            return false;
        }

        CellRangeAddress parsed;
        if (CellAddress.TryParse(trimmed, out var single))
        {
            parsed = new CellRangeAddress(single, single);
        }
        else if (!CellRangeAddress.TryParse(trimmed, out parsed))
        {
            error = $"“{trimmed}” is not a cell range. Use an address such as A1 or A1:B3.";
            return false;
        }

        int lastRow = sheet.RowCount - 1;
        int lastColumn = sheet.ColumnCount - 1;
        bool rowsFit = parsed.IsWholeColumn || parsed.EndRow <= lastRow;
        bool columnsFit = parsed.IsWholeRow || parsed.EndCol <= lastColumn;
        if (!rowsFit || !columnsFit)
        {
            error = $"“{trimmed}” reaches outside this worksheet, which ends at {new CellAddress(lastRow, lastColumn).Format()}.";
            return false;
        }

        range = new CellRangeAddress(
            new CellAddress(parsed.StartRow, parsed.StartCol),
            new CellAddress(Math.Min(parsed.EndRow, lastRow), Math.Min(parsed.EndCol, lastColumn)));
        return true;
    }

    /// <summary>Formats a cell count, such as <c>1 cell</c> or <c>10,000 cells</c>.</summary>
    public static string DescribeCount(long cells) =>
        cells == 1 ? "1 cell" : cells.ToString("N0", CultureInfo.InvariantCulture) + " cells";

    private static void AddRemainder(List<CellRangeAddress> remaining, CellRangeAddress source, CellRangeAddress removed)
    {
        // A whole-column or whole-row rule is unbounded in the model. Once part of it is cut out it becomes ordinary
        // rectangles, which have to stop at the last row and column a worksheet can hold.
        int startRow = source.StartRow;
        int startCol = source.StartCol;
        int endRow = Math.Min(source.EndRow, SheetModel.MaximumRows - 1);
        int endCol = Math.Min(source.EndCol, SheetModel.MaximumColumns - 1);

        int cutTop = Math.Max(startRow, removed.StartRow);
        int cutBottom = Math.Min(endRow, removed.EndRow);
        int cutLeft = Math.Max(startCol, removed.StartCol);
        int cutRight = Math.Min(endCol, removed.EndCol);

        Add(startRow, startCol, cutTop - 1, endCol);
        Add(cutTop, startCol, cutBottom, cutLeft - 1);
        Add(cutTop, cutRight + 1, cutBottom, endCol);
        Add(cutBottom + 1, startCol, endRow, endCol);

        void Add(int top, int left, int bottom, int right)
        {
            if (top <= bottom && left <= right)
                remaining.Add(new CellRangeAddress(new CellAddress(top, left), new CellAddress(bottom, right)));
        }
    }
}
