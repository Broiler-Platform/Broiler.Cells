using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Broiler.Documents.Model;

namespace Broiler.Cells.Core;

/// <summary>
/// A column key used to order rows during a table sort operation.
/// </summary>
public sealed record SortKey(int ColumnIndex, bool Ascending = true, bool MatchCase = false);

/// <summary>
/// High-performance engine for sorting tabular cell ranges and entire tables.
/// </summary>
public static class TableSortEngine
{
    /// <summary>
    /// Performs a quick single-column sort on the specified range (or detected region).
    /// </summary>
    public static void QuickSort(SheetModel sheet, CellRangeAddress? range, int columnIndex, bool ascending, bool hasHeaders = true)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        CellRangeAddress target = range ?? sheet.GetDataRegion(new CellPosition(0, columnIndex));
        SortRange(sheet, target, [new SortKey(columnIndex, ascending)], hasHeaders);
    }

    /// <summary>
    /// Sorts a range of rows according to one or more sort keys.
    /// </summary>
    public static void SortRange(SheetModel sheet, CellRangeAddress range, IReadOnlyList<SortKey> keys, bool hasHeaders = true)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
            return;

        int startRow = hasHeaders ? range.Start.Row + 1 : range.Start.Row;
        int endRow = range.End.Row;
        int startCol = range.Start.Column;
        int endCol = range.End.Column;

        if (startRow >= endRow)
            return;

        // A merged cell hides what moves underneath it, and hidden text is lost on save.
        foreach (var merge in sheet.Merges)
        {
            if (merge.StartRow <= endRow && merge.EndRow >= startRow && merge.StartColumn <= endCol && merge.EndColumn >= startCol)
                throw new InvalidOperationException(
                    $"The range contains merged cells at {CellPosition.FormatAddress(merge.StartRow, merge.StartColumn)}. Unmerge them before sorting.");
        }

        int rowCount = endRow - startRow + 1;
        var rowIndices = new List<int>(rowCount);
        for (int r = startRow; r <= endRow; r++)
            rowIndices.Add(r);

        // Read the key columns once, so comparisons are cheap.
        var columnCache = new Dictionary<int, SortValue[]>();
        foreach (var key in keys)
        {
            if (!columnCache.ContainsKey(key.ColumnIndex))
            {
                var values = new SortValue[rowCount];
                for (int i = 0; i < rowCount; i++)
                    values[i] = SortValue.Read(sheet, startRow + i, key.ColumnIndex);
                columnCache[key.ColumnIndex] = values;
            }
        }

        // Stable multi-key sort
        rowIndices.Sort((rA, rB) =>
        {
            foreach (var key in keys)
            {
                var a = columnCache[key.ColumnIndex][rA - startRow];
                var b = columnCache[key.ColumnIndex][rB - startRow];

                // Blanks always sort to the bottom, in either direction.
                if (a.Kind == SortKind.Blank || b.Kind == SortKind.Blank)
                {
                    if (a.Kind != b.Kind)
                        return a.Kind == SortKind.Blank ? 1 : -1;
                    continue;
                }

                int cmp = a.CompareTo(b, key.MatchCase);
                if (cmp != 0)
                    return key.Ascending ? cmp : -cmp;
            }

            return rA.CompareTo(rB);
        });

        // Check if order actually changed
        bool orderChanged = false;
        for (int i = 0; i < rowCount; i++)
        {
            if (rowIndices[i] != startRow + i)
            {
                orderChanged = true;
                break;
            }
        }

        if (!orderChanged)
            return;

        // Read every row before writing any, then move complete cells. Nothing is parsed again, so numbers stay
        // numbers and a note or link travels with its text.
        var rows = new RowSnapshot[rowCount];
        for (int i = 0; i < rowCount; i++)
        {
            int row = startRow + i;
            var cells = new CellContent[endCol - startCol + 1];
            for (int c = startCol; c <= endCol; c++)
                cells[c - startCol] = sheet.GetContent(row, c);
            rows[i] = new RowSnapshot(cells, sheet.GetRowHeight(row), sheet.IsRowHidden(row));
        }

        using var change = sheet.BeginChange("Sort");
        for (int i = 0; i < rowCount; i++)
        {
            int targetRow = startRow + i;
            int rowDelta = targetRow - rowIndices[i];
            if (rowDelta == 0)
                continue;

            var source = rows[rowIndices[i] - startRow];
            for (int c = startCol; c <= endCol; c++)
            {
                var content = source.Cells[c - startCol];
                if (content.Formula is { } formula)
                {
                    string shifted = AutoFillEngine.ShiftFormulaReferences(formula, rowDelta, 0);
                    content = content with { Formula = shifted, Input = shifted };
                }

                sheet.PutCell(targetRow, c, content);
            }

            if (source.Height is { } height)
                sheet.SetRowHeight(targetRow, height);
            else
                sheet.ClearRowHeight(targetRow);
            sheet.SetRowHidden(targetRow, source.IsHidden);
        }

        // Reapply filters if AutoFilter is active
        sheet.ReapplyFilters();
    }

    private sealed record RowSnapshot(CellContent[] Cells, double? Height, bool IsHidden);

    /// <summary>The order of kinds in an ascending sort.</summary>
    private enum SortKind { Number, Text, Boolean, Error, Blank }

    /// <summary>
    /// What a cell sorts by. Numbers and dates come before text, whatever the number format makes them look like, so
    /// that mixed columns always have one definite order.
    /// </summary>
    private readonly record struct SortValue(SortKind Kind, double Number, string Text)
    {
        public static SortValue Read(SheetModel sheet, int row, int column)
        {
            string text = sheet[row, column];
            if (string.IsNullOrWhiteSpace(text))
                return new SortValue(SortKind.Blank, 0, string.Empty);

            var value = sheet.GetContent(row, column).Value;
            if (value.IsNumber)
                return new SortValue(SortKind.Number, value.Number, text);
            if (value.IsError)
                return new SortValue(SortKind.Error, 0, text);
            if (value.Type == CellValueType.Boolean)
                return new SortValue(SortKind.Boolean, value.Boolean ? 1 : 0, text);

            // Text from a CSV file or the clipboard can still be a column of numbers or dates.
            if (double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double number) && !double.IsNaN(number))
                return new SortValue(SortKind.Number, number, text);
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return new SortValue(SortKind.Number, CellDateSerial.ToSerial(date), text);
            return new SortValue(SortKind.Text, 0, text);
        }

        public int CompareTo(SortValue other, bool matchCase)
        {
            if (Kind != other.Kind)
                return Kind.CompareTo(other.Kind);
            return Kind is SortKind.Number or SortKind.Boolean
                ? Number.CompareTo(other.Number)
                : string.Compare(Text, other.Text, matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }
    }
}
