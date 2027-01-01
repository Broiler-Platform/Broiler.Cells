using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Cells.Core;

/// <summary>How a sheet reports and restores the state that the workbook history keeps.</summary>
public sealed partial class SheetModel
{
    private WorkbookHistory? _standaloneHistory;
    private WorkbookHistory History => Workbook?.History ?? (_standaloneHistory ??= new WorkbookHistory(null));

    /// <summary>The identity of the worksheet that holds this sheet, or null outside a workbook.</summary>
    public string? WorksheetId => Workbook?.FindId(this);

    /// <summary>
    /// Starts one undoable operation on the workbook this sheet belongs to. Dispose the result to end it. Consecutive
    /// operations with the same <paramref name="mergeKey"/> are undone together.
    /// </summary>
    public WorkbookChange BeginChange(string label, object? mergeKey = null) => History.Begin(label, mergeKey);

    private Edit BeginEdit(string label, SheetAspects touched = SheetAspects.None)
    {
        var history = History;
        history.Enter(label);
        for (int rest = (int)touched; rest != 0; rest &= rest - 1)
            history.RecordAspect(this, (SheetAspects)(rest & -rest));
        return new Edit(history, this);
    }

    /// <summary>One model method's part of a change. Its events are raised when the outermost change ends.</summary>
    private readonly ref struct Edit(WorkbookHistory history, SheetModel sheet)
    {
        public void Raise(SheetEvents events) => history.Raise(sheet, events);
        public void Dispose() => history.Exit();
    }

    internal void RaiseEvents(SheetEvents events)
    {
        if (events.HasFlag(SheetEvents.ConditionalFormats)) ConditionalFormatsChanged?.Invoke();
        if (events.HasFlag(SheetEvents.DataValidations)) DataValidationsChanged?.Invoke();
        if (events.HasFlag(SheetEvents.Sizes)) SizesChanged?.Invoke();
        if (events.HasFlag(SheetEvents.RowVisibility)) RowVisibilityChanged?.Invoke();
        if (events.HasFlag(SheetEvents.ColumnVisibility)) ColumnVisibilityChanged?.Invoke();
        if (events.HasFlag(SheetEvents.Outlines)) OutlinesChanged?.Invoke();
        if (events.HasFlag(SheetEvents.AutoFilter)) AutoFilterChanged?.Invoke();
        if (events.HasFlag(SheetEvents.Split)) SplitChanged?.Invoke(this, EventArgs.Empty);
        if (events.HasFlag(SheetEvents.Cells)) Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Goes up with every stored cell, including calculated results, so that derived data can be cached.</summary>
    internal long ContentVersion { get; private set; }

    /// <summary>Writes one cell. Every change to a cell that is not a calculation result goes through here.</summary>
    private void StoreCell(CellPosition position, CellContent content, string text)
    {
        History.RecordCell(this, position);
        RestoreCell(position, new CellSnapshot(content, text.Length == 0 ? null : text), calculationChanged: false);
    }

    internal CellSnapshot CaptureCell(CellPosition position) =>
        new(_content.GetValueOrDefault(position), _values.GetValueOrDefault(position));

    internal void RestoreCell(CellPosition position, CellSnapshot state) =>
        RestoreCell(position, state, calculationChanged: true);

    private void RestoreCell(CellPosition position, CellSnapshot state, bool calculationChanged)
    {
        if (state.Content is null)
            _content.Remove(position);
        else
            _content[position] = state.Content;

        if (state.Text is null)
            _values.Remove(position);
        else
            _values[position] = state.Text;

        if (state.Content?.Formula is null)
            _formulaCells.Remove(position);
        else
            _formulaCells.Add(position);

        ContentVersion++;
        _calculationDirty |= calculationChanged;
    }

    /// <summary>
    /// Whether two stored states show and save the same cell. Results that formulas calculated are ignored, because
    /// they follow from the cells they refer to.
    /// </summary>
    internal bool IsSameCell(CellPosition position, CellSnapshot first, CellSnapshot second)
    {
        if (ReferenceEquals(first.Content, second.Content) && string.Equals(first.Text, second.Text, StringComparison.Ordinal))
            return true;

        var firstContent = Resolve(position, first);
        var secondContent = Resolve(position, second);
        if (firstContent.Formula is not null && secondContent.Formula is not null)
            return WithoutResult(firstContent) == WithoutResult(secondContent);
        return firstContent == secondContent
            && string.Equals(ResolveText(position, first), ResolveText(position, second), StringComparison.Ordinal);

        static CellContent WithoutResult(CellContent content) => content with { Value = CellValue.Empty, CachedText = null };
    }

    private CellContent Resolve(CellPosition position, CellSnapshot state) =>
        state.Content ?? GetImportedContent(position) ?? CreateTextContent(state.Text ?? string.Empty);

    private string ResolveText(CellPosition position, CellSnapshot state) =>
        state.Text ?? (state.Content is null ? GetImportedText(position) : string.Empty);

    internal void RestoreColumnWidth(int column, double? width)
    {
        if (width is { } value)
            _customColumnWidths[column] = value;
        else
            _customColumnWidths.Remove(column);
    }

    internal void RestoreRowHeight(int row, double? height)
    {
        if (height is { } value)
            _customRowHeights[row] = value;
        else
            _customRowHeights.Remove(row);
    }

    internal object? CaptureAspect(SheetAspects aspect) => aspect switch
    {
        SheetAspects.Merges => _merges.ToArray(),
        SheetAspects.ConditionalFormats => _conditionalFormats.ToArray(),
        SheetAspects.DataValidations => _dataValidations.ToArray(),
        SheetAspects.RowVisibility => _hiddenRows.ToArray(),
        SheetAspects.ColumnVisibility => _hiddenColumns.ToArray(),
        SheetAspects.Outlines => new OutlineState(
            [.. _rowOutlineLevels.OrderBy(l => l.Key)], [.. _columnOutlineLevels.OrderBy(l => l.Key)],
            [.. _collapsedRowGroups.Order()], [.. _collapsedColumnGroups.Order()],
            _summaryRowsBelow, _summaryColumnsRight),
        SheetAspects.AutoFilter => _autoFilter,
        SheetAspects.View => new ViewState(_showGridlines, _frozenRows, _frozenColumns, _splitRows, _splitColumns),
        _ => throw new ArgumentOutOfRangeException(nameof(aspect)),
    };

    internal SheetEvents RestoreAspect(SheetAspects aspect, object? state)
    {
        switch (aspect)
        {
            case SheetAspects.Merges:
                Replace(_merges, (CellMergeRange[])state!);
                return SheetEvents.Cells;

            case SheetAspects.ConditionalFormats:
                Replace(_conditionalFormats, (ConditionalFormat[])state!);
                return SheetEvents.ConditionalFormats;

            case SheetAspects.DataValidations:
                Replace(_dataValidations, (DataValidation[])state!);
                return SheetEvents.DataValidations;

            case SheetAspects.RowVisibility:
                Replace(_hiddenRows, (int[])state!);
                return SheetEvents.RowVisibility;

            case SheetAspects.ColumnVisibility:
                Replace(_hiddenColumns, (int[])state!);
                return SheetEvents.ColumnVisibility;

            case SheetAspects.Outlines:
                var outlines = (OutlineState)state!;
                Replace(_rowOutlineLevels, outlines.RowLevels);
                Replace(_columnOutlineLevels, outlines.ColumnLevels);
                Replace(_collapsedRowGroups, outlines.CollapsedRows);
                Replace(_collapsedColumnGroups, outlines.CollapsedColumns);
                _rowsHiddenByGroups = ExpandGroups(_collapsedRowGroups);
                _columnsHiddenByGroups = ExpandGroups(_collapsedColumnGroups);
                _summaryRowsBelow = outlines.SummaryRowsBelow;
                _summaryColumnsRight = outlines.SummaryColumnsRight;
                return SheetEvents.Outlines;

            case SheetAspects.AutoFilter:
                _autoFilter = (SpreadsheetAutoFilter?)state;
                return SheetEvents.AutoFilter;

            case SheetAspects.View:
                (_showGridlines, _frozenRows, _frozenColumns, _splitRows, _splitColumns) = (ViewState)state!;
                return SheetEvents.Split | SheetEvents.Cells;

            default:
                throw new ArgumentOutOfRangeException(nameof(aspect));
        }

        static void Replace<T>(ICollection<T> target, IEnumerable<T> items)
        {
            target.Clear();
            foreach (var item in items)
                target.Add(item);
        }
    }

    internal static bool IsSameAspect(SheetAspects aspect, object? first, object? second) => aspect switch
    {
        SheetAspects.Merges => ((CellMergeRange[])first!).SequenceEqual((CellMergeRange[])second!),
        SheetAspects.ConditionalFormats => IsSameList((ConditionalFormat[])first!, (ConditionalFormat[])second!, IsSameRule),
        SheetAspects.DataValidations => IsSameList((DataValidation[])first!, (DataValidation[])second!, IsSameRule),
        SheetAspects.RowVisibility or SheetAspects.ColumnVisibility =>
            ((int[])first!).Length == ((int[])second!).Length && new HashSet<int>((int[])first!).SetEquals((int[])second!),
        SheetAspects.Outlines => ((OutlineState)first!).IsSame((OutlineState)second!),
        SheetAspects.AutoFilter => IsSameFilter((SpreadsheetAutoFilter?)first, (SpreadsheetAutoFilter?)second),
        _ => Equals(first, second),
    };

    private static bool IsSameList<T>(T[] first, T[] second, Func<T, T, bool> same)
    {
        if (first.Length != second.Length)
            return false;
        for (int i = 0; i < first.Length; i++)
        {
            if (!same(first[i], second[i]))
                return false;
        }

        return true;
    }

    // The document records compare their lists by reference, so ranges and rules are compared here item by item.
    private static bool IsSameRule(DataValidation first, DataValidation second) =>
        ReferenceEquals(first, second)
        || (first.Ranges.SequenceEqual(second.Ranges) && HasSameSettings(first, second));

    private static bool IsSameRule(ConditionalFormat first, ConditionalFormat second) =>
        ReferenceEquals(first, second)
        || (first.Ranges.SequenceEqual(second.Ranges) && first.Rules.SequenceEqual(second.Rules));

    private static bool HasSameSettings(DataValidation first, DataValidation second) =>
        first with { Ranges = second.Ranges } == second;

    private static bool IsSameFilter(SpreadsheetAutoFilter? first, SpreadsheetAutoFilter? second)
    {
        if (first is null || second is null)
            return ReferenceEquals(first, second);
        return first.Range == second.Range && first.Columns.Count == second.Columns.Count
            && first.Columns.Zip(second.Columns).All(pair => pair.First.ColumnIndex == pair.Second.ColumnIndex
                && pair.First.IncludeBlanks == pair.Second.IncludeBlanks
                && pair.First.Values.SequenceEqual(pair.Second.Values, StringComparer.Ordinal));
    }

    private sealed record ViewState(bool ShowGridlines, int FrozenRows, int FrozenColumns, int SplitRows, int SplitColumns);

    private sealed record OutlineState(
        KeyValuePair<int, int>[] RowLevels, KeyValuePair<int, int>[] ColumnLevels,
        (int Start, int End, int Level)[] CollapsedRows, (int Start, int End, int Level)[] CollapsedColumns,
        bool SummaryRowsBelow, bool SummaryColumnsRight)
    {
        public bool IsSame(OutlineState other) =>
            SummaryRowsBelow == other.SummaryRowsBelow && SummaryColumnsRight == other.SummaryColumnsRight
            && RowLevels.SequenceEqual(other.RowLevels) && ColumnLevels.SequenceEqual(other.ColumnLevels)
            && CollapsedRows.SequenceEqual(other.CollapsedRows) && CollapsedColumns.SequenceEqual(other.CollapsedColumns);
    }
}
