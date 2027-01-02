using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
namespace Broiler.Cells.Core;

/// <summary>An in-memory sheet supporting display and editing.</summary>
public sealed partial class SheetModel
{
    public const int DefaultRows = 100;
    public const int DefaultColumns = 100;
    public const int MaximumRows = 1_048_576;
    public const int MaximumColumns = 16_384;
    public const int Version1MaximumRows = 10;
    public const int Version1MaximumColumns = 10;

    /// <summary>The width, in points, of a column that has none of its own.</summary>
    public const double DefaultColumnWidth = 72;

    /// <summary>The height, in points, of a row that has none of its own.</summary>
    public const double DefaultRowHeight = 21;
    private readonly Dictionary<CellPosition, string> _values = [];
    private readonly Dictionary<CellPosition, CellContent> _content = [];

    // Which cells hold formulas, so that a sheet without any never pays for calculation.
    private readonly HashSet<CellPosition> _formulaCells = [];
    private readonly HashSet<CellPosition> _importedFormulaCells = [];
    private readonly Dictionary<int, double> _customColumnWidths = [];
    private readonly Dictionary<int, double> _customRowHeights = [];
    private readonly List<CellMergeRange> _merges = [];
    public IReadOnlyList<CellMergeRange> Merges => _merges;
    private readonly List<ConditionalFormat> _conditionalFormats = [];
    public IReadOnlyList<ConditionalFormat> ConditionalFormats => _conditionalFormats;
    public event Action? ConditionalFormatsChanged;
    public void AddConditionalFormat(ConditionalFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        using var edit = BeginEdit("Conditional formatting", SheetAspects.ConditionalFormats);
        _conditionalFormats.Add(format);
        edit.Raise(SheetEvents.ConditionalFormats);
    }

    public bool RemoveConditionalFormat(ConditionalFormat format)
    {
        using var edit = BeginEdit("Clear conditional formatting", SheetAspects.ConditionalFormats);
        bool removed = _conditionalFormats.Remove(format);
        if (removed)
            edit.Raise(SheetEvents.ConditionalFormats);
        return removed;
    }

    /// <summary>Removes every conditional format from the sheet.</summary>
    public void ClearConditionalFormats()
    {
        if (_conditionalFormats.Count == 0)
            return;

        using var edit = BeginEdit("Clear conditional formatting", SheetAspects.ConditionalFormats);
        _conditionalFormats.Clear();
        edit.Raise(SheetEvents.ConditionalFormats);
    }

    /// <summary>
    /// Takes one range out of every conditional format. Cells outside it keep their formats, with the same rules, in
    /// the same order.
    /// </summary>
    /// <returns>Whether any format covered part of the range.</returns>
    public bool ClearConditionalFormats(CellRangeAddress range)
    {
        if (!_conditionalFormats.Exists(f => CellRanges.Intersects(f.Ranges, range)))
            return false;

        using var edit = BeginEdit("Clear conditional formatting", SheetAspects.ConditionalFormats);
        Exclude(_conditionalFormats, range, f => f.Ranges, (f, ranges) => f with { Ranges = ranges });
        edit.Raise(SheetEvents.ConditionalFormats);
        return true;
    }

    /// <summary>
    /// The formats that judge a cell by the other cells in their ranges (duplicate and unique values, color scales
    /// without fixed limits), and that lose some but not all of their cells when <paramref name="range"/> is cleared.
    /// Their remaining cells can look different afterwards.
    /// </summary>
    public IReadOnlyList<ConditionalFormat> GetFormatsRescopedByClearing(CellRangeAddress range) =>
        [.. _conditionalFormats.Where(f => CellRanges.Intersects(f.Ranges, range)
            && f.Rules.Any(ConditionalFormatEngine.DependsOnRange)
            && CellRanges.Subtract(f.Ranges, range).Count > 0)];

    /// <summary>Cuts a range out of a list of rules. Rules that lose all their cells are dropped.</summary>
    private static void Exclude<T>(List<T> rules, CellRangeAddress range,
        Func<T, IReadOnlyList<CellRangeAddress>> getRanges, Func<T, IReadOnlyList<CellRangeAddress>, T> withRanges)
    {
        for (int i = rules.Count - 1; i >= 0; i--)
        {
            var ranges = getRanges(rules[i]);
            var remaining = CellRanges.Subtract(ranges, range);
            if (remaining.Count == 0)
                rules.RemoveAt(i);
            else if (!ReferenceEquals(remaining, ranges))
                rules[i] = withRanges(rules[i], remaining);
        }
    }

    private readonly List<DataValidation> _dataValidations = [];
    public IReadOnlyList<DataValidation> DataValidations => _dataValidations;
    public event Action? DataValidationsChanged;
    public void AddDataValidation(DataValidation validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        using var edit = BeginEdit("Data validation", SheetAspects.DataValidations);
        _dataValidations.Add(validation);
        edit.Raise(SheetEvents.DataValidations);
    }

    public bool RemoveDataValidation(DataValidation validation)
    {
        using var edit = BeginEdit("Clear data validation", SheetAspects.DataValidations);
        bool removed = _dataValidations.Remove(validation);
        if (removed)
            edit.Raise(SheetEvents.DataValidations);
        return removed;
    }

    /// <summary>Removes every data validation from the sheet.</summary>
    public void ClearDataValidations()
    {
        if (_dataValidations.Count == 0)
            return;

        using var edit = BeginEdit("Clear data validation", SheetAspects.DataValidations);
        _dataValidations.Clear();
        edit.Raise(SheetEvents.DataValidations);
    }

    /// <summary>
    /// Takes one range out of every data validation. Cells outside it stay validated, with the same settings.
    /// </summary>
    /// <returns>Whether any validation covered part of the range.</returns>
    public bool ClearDataValidations(CellRangeAddress range)
    {
        if (!_dataValidations.Exists(v => CellRanges.Intersects(v.Ranges, range)))
            return false;

        using var edit = BeginEdit("Clear data validation", SheetAspects.DataValidations);
        Exclude(_dataValidations, range, v => v.Ranges, (v, ranges) => v with { Ranges = ranges });
        edit.Raise(SheetEvents.DataValidations);
        return true;
    }

    /// <summary>
    /// Makes one validation apply to exactly the given range, in place of whatever applied there. Cells outside the
    /// range keep their validation.
    /// </summary>
    /// <returns>False when the range was already validated that way, so nothing changed.</returns>
    public bool SetDataValidation(CellRangeAddress range, DataValidation validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var overlapping = _dataValidations.Where(v => CellRanges.Intersects(v.Ranges, range)).ToArray();
        if (overlapping.Length == 1 && HasSameSettings(overlapping[0], validation) && CellRanges.Covers(overlapping[0].Ranges, range))
            return false;

        using var edit = BeginEdit("Data validation", SheetAspects.DataValidations);
        Exclude(_dataValidations, range, v => v.Ranges, (v, ranges) => v with { Ranges = ranges });
        _dataValidations.Add(validation with { Ranges = [range] });
        edit.Raise(SheetEvents.DataValidations);
        return true;
    }

    /// <summary>
    /// Validates more cells the way one cell already is, for filling. Does nothing when that cell has no validation.
    /// </summary>
    internal void ExtendDataValidation(int sourceRow, int sourceColumn, CellRangeAddress target)
    {
        if (GetDataValidation(sourceRow, sourceColumn) is not { } rule || CellRanges.Covers(rule.Ranges, target))
            return;

        using var edit = BeginEdit("Data validation", SheetAspects.DataValidations);
        Exclude(_dataValidations, target, v => v.Ranges, (v, ranges) => v with { Ranges = ranges });
        int index = _dataValidations.FindLastIndex(v => v.Ranges.Any(r => r.Contains(sourceRow, sourceColumn)));
        _dataValidations[index] = _dataValidations[index] with { Ranges = [.. _dataValidations[index].Ranges, target] };
        edit.Raise(SheetEvents.DataValidations);
    }

    public DataValidation? GetDataValidation(int row, int column)
    {
        for (int i = _dataValidations.Count - 1; i >= 0; i--)
        {
            var dv = _dataValidations[i];
            foreach (var r in dv.Ranges)
            {
                if (r.Contains(row, column))
                    return dv;
            }
        }
        return null;
    }

    private readonly HashSet<int> _hiddenRows = [];
    public IReadOnlySet<int> HiddenRows => _hiddenRows;
    public event Action? RowVisibilityChanged;
    public bool IsRowHidden(int row) => _hiddenRows.Contains(row);
    public bool SetRowHidden(int row, bool hidden) => SetRowsHidden(row, 1, hidden);

    public bool SetRowsHidden(int startRow, int count, bool hidden)
    {
        using var edit = BeginEdit(hidden ? "Hide rows" : "Show rows", SheetAspects.RowVisibility);
        bool anyChanged = false;
        for (int i = 0; i < count; i++)
        {
            int r = startRow + i;
            if (hidden ? _hiddenRows.Add(r) : _hiddenRows.Remove(r))
                anyChanged = true;
        }
        if (anyChanged)
            edit.Raise(SheetEvents.RowVisibility);
        return anyChanged;
    }

    private readonly HashSet<int> _hiddenColumns = [];
    public IReadOnlySet<int> HiddenColumns => _hiddenColumns;
    public event Action? ColumnVisibilityChanged;
    public bool IsColumnHidden(int column) => _hiddenColumns.Contains(column);
    public bool SetColumnHidden(int column, bool hidden) => SetColumnsHidden(column, 1, hidden);

    public bool SetColumnsHidden(int startColumn, int count, bool hidden)
    {
        using var edit = BeginEdit(hidden ? "Hide columns" : "Show columns", SheetAspects.ColumnVisibility);
        bool anyChanged = false;
        for (int i = 0; i < count; i++)
        {
            int c = startColumn + i;
            if (hidden ? _hiddenColumns.Add(c) : _hiddenColumns.Remove(c))
                anyChanged = true;
        }
        if (anyChanged)
            edit.Raise(SheetEvents.ColumnVisibility);
        return anyChanged;
    }

    private readonly Dictionary<int, int> _rowOutlineLevels = [];
    private readonly Dictionary<int, int> _columnOutlineLevels = [];
    private readonly HashSet<(int Start, int End, int Level)> _collapsedRowGroups = [];
    private readonly HashSet<(int Start, int End, int Level)> _collapsedColumnGroups = [];
    private bool _summaryRowsBelow = true;
    private bool _summaryColumnsRight = true;

    public bool SummaryRowsBelow
    {
        get => _summaryRowsBelow;
        set
        {
            if (_summaryRowsBelow != value)
            {
                using var edit = BeginEdit("Outline settings", SheetAspects.Outlines);
                _summaryRowsBelow = value;
                edit.Raise(SheetEvents.Outlines);
            }
        }
    }

    public bool SummaryColumnsRight
    {
        get => _summaryColumnsRight;
        set
        {
            if (_summaryColumnsRight != value)
            {
                using var edit = BeginEdit("Outline settings", SheetAspects.Outlines);
                _summaryColumnsRight = value;
                edit.Raise(SheetEvents.Outlines);
            }
        }
    }

    public event Action? OutlinesChanged;

    public int MaxRowOutlineLevel => _rowOutlineLevels.Count > 0 ? _rowOutlineLevels.Values.Max() : 0;
    public int MaxColumnOutlineLevel => _columnOutlineLevels.Count > 0 ? _columnOutlineLevels.Values.Max() : 0;

    public int GetRowOutlineLevel(int row) => _rowOutlineLevels.TryGetValue(row, out int lvl) ? lvl : 0;

    public void SetRowOutlineLevel(int row, int level)
    {
        using var edit = BeginEdit("Group rows", SheetAspects.Outlines);
        level = Math.Clamp(level, 0, 8);
        if (level == 0)
            _rowOutlineLevels.Remove(row);
        else
            _rowOutlineLevels[row] = level;
    }

    public int GetColumnOutlineLevel(int column) => _columnOutlineLevels.TryGetValue(column, out int lvl) ? lvl : 0;

    public void SetColumnOutlineLevel(int column, int level)
    {
        using var edit = BeginEdit("Group columns", SheetAspects.Outlines);
        level = Math.Clamp(level, 0, 8);
        if (level == 0)
            _columnOutlineLevels.Remove(column);
        else
            _columnOutlineLevels[column] = level;
    }

    public void GroupRows(int startRow, int endRow)
    {
        using var edit = BeginEdit("Group rows", SheetAspects.Outlines);
        int min = Math.Min(startRow, endRow);
        int max = Math.Max(startRow, endRow);
        for (int r = min; r <= max; r++)
        {
            SetRowOutlineLevel(r, Math.Min(8, GetRowOutlineLevel(r) + 1));
        }
        edit.Raise(SheetEvents.Outlines);
    }

    public void UngroupRows(int startRow, int endRow)
    {
        using var edit = BeginEdit("Ungroup rows", SheetAspects.Outlines | SheetAspects.RowVisibility);
        int min = Math.Min(startRow, endRow);
        int max = Math.Max(startRow, endRow);
        for (int r = min; r <= max; r++)
        {
            SetRowOutlineLevel(r, Math.Max(0, GetRowOutlineLevel(r) - 1));
        }
        var validGroups = GetRowGroups().ToHashSet();
        _collapsedRowGroups.IntersectWith(validGroups);
        UpdateRowVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public void GroupColumns(int startCol, int endCol)
    {
        using var edit = BeginEdit("Group columns", SheetAspects.Outlines);
        int min = Math.Min(startCol, endCol);
        int max = Math.Max(startCol, endCol);
        for (int c = min; c <= max; c++)
        {
            SetColumnOutlineLevel(c, Math.Min(8, GetColumnOutlineLevel(c) + 1));
        }
        edit.Raise(SheetEvents.Outlines);
    }

    public void UngroupColumns(int startCol, int endCol)
    {
        using var edit = BeginEdit("Ungroup columns", SheetAspects.Outlines | SheetAspects.ColumnVisibility);
        int min = Math.Min(startCol, endCol);
        int max = Math.Max(startCol, endCol);
        for (int c = min; c <= max; c++)
        {
            SetColumnOutlineLevel(c, Math.Max(0, GetColumnOutlineLevel(c) - 1));
        }
        var validGroups = GetColumnGroups().ToHashSet();
        _collapsedColumnGroups.IntersectWith(validGroups);
        UpdateColumnVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public IReadOnlyList<(int Start, int End, int Level)> GetRowGroups()
    {
        var groups = new List<(int Start, int End, int Level)>();
        int max = MaxRowOutlineLevel;
        if (max == 0) return groups;

        int maxRow = _rowOutlineLevels.Count > 0 ? _rowOutlineLevels.Keys.Max() : 0;
        maxRow = Math.Max(maxRow, RowCount - 1);

        for (int level = 1; level <= max; level++)
        {
            int? start = null;
            for (int r = 0; r <= maxRow + 1; r++)
            {
                int lvl = GetRowOutlineLevel(r);
                if (lvl >= level)
                {
                    start ??= r;
                }
                else
                {
                    if (start.HasValue)
                    {
                        groups.Add((start.Value, r - 1, level));
                        start = null;
                    }
                }
            }
        }
        return groups;
    }

    public IReadOnlyList<(int Start, int End, int Level)> GetColumnGroups()
    {
        var groups = new List<(int Start, int End, int Level)>();
        int max = MaxColumnOutlineLevel;
        if (max == 0) return groups;

        int maxCol = _columnOutlineLevels.Count > 0 ? _columnOutlineLevels.Keys.Max() : 0;
        maxCol = Math.Max(maxCol, ColumnCount - 1);

        for (int level = 1; level <= max; level++)
        {
            int? start = null;
            for (int c = 0; c <= maxCol + 1; c++)
            {
                int lvl = GetColumnOutlineLevel(c);
                if (lvl >= level)
                {
                    start ??= c;
                }
                else
                {
                    if (start.HasValue)
                    {
                        groups.Add((start.Value, c - 1, level));
                        start = null;
                    }
                }
            }
        }
        return groups;
    }

    public bool IsRowGroupCollapsed(int startRow, int endRow, int level) =>
        _collapsedRowGroups.Contains((startRow, endRow, level));

    public bool IsRowGroupCollapsed(int startRow, int endRow) =>
        _collapsedRowGroups.Any(g => g.Start == startRow && g.End == endRow);

    public void SetRowGroupCollapsed(int startRow, int endRow, int level, bool collapsed)
    {
        using var edit = BeginEdit(collapsed ? "Hide detail" : "Show detail", SheetAspects.Outlines | SheetAspects.RowVisibility);
        var key = (startRow, endRow, level);
        if (collapsed)
            _collapsedRowGroups.Add(key);
        else
            _collapsedRowGroups.Remove(key);

        UpdateRowVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public void SetRowGroupCollapsed(int startRow, int endRow, bool collapsed)
    {
        using var edit = BeginEdit(collapsed ? "Hide detail" : "Show detail", SheetAspects.Outlines | SheetAspects.RowVisibility);
        var groups = GetRowGroups().Where(g => g.Start == startRow && g.End == endRow).ToList();
        foreach (var g in groups)
        {
            if (collapsed)
                _collapsedRowGroups.Add(g);
            else
                _collapsedRowGroups.Remove(g);
        }
        UpdateRowVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public bool IsColumnGroupCollapsed(int startCol, int endCol, int level) =>
        _collapsedColumnGroups.Contains((startCol, endCol, level));

    public bool IsColumnGroupCollapsed(int startCol, int endCol) =>
        _collapsedColumnGroups.Any(g => g.Start == startCol && g.End == endCol);

    public void SetColumnGroupCollapsed(int startCol, int endCol, int level, bool collapsed)
    {
        using var edit = BeginEdit(collapsed ? "Hide detail" : "Show detail", SheetAspects.Outlines | SheetAspects.ColumnVisibility);
        var key = (startCol, endCol, level);
        if (collapsed)
            _collapsedColumnGroups.Add(key);
        else
            _collapsedColumnGroups.Remove(key);

        UpdateColumnVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public void SetColumnGroupCollapsed(int startCol, int endCol, bool collapsed)
    {
        using var edit = BeginEdit(collapsed ? "Hide detail" : "Show detail", SheetAspects.Outlines | SheetAspects.ColumnVisibility);
        var groups = GetColumnGroups().Where(g => g.Start == startCol && g.End == endCol).ToList();
        foreach (var g in groups)
        {
            if (collapsed)
                _collapsedColumnGroups.Add(g);
            else
                _collapsedColumnGroups.Remove(g);
        }
        UpdateColumnVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public bool IsRowInCollapsedGroup(int row)
    {
        foreach (var g in _collapsedRowGroups)
        {
            if (row >= g.Start && row <= g.End)
                return true;
        }
        return false;
    }

    public bool IsColumnInCollapsedGroup(int col)
    {
        foreach (var g in _collapsedColumnGroups)
        {
            if (col >= g.Start && col <= g.End)
                return true;
        }
        return false;
    }

    /// <summary>The row that has the button of a row group.</summary>
    public int GetSummaryRow(int start, int end) => FindSummary(_summaryRowsBelow, start, end, RowCount);

    /// <summary>The column that has the button of a column group.</summary>
    public int GetSummaryColumn(int start, int end) => FindSummary(_summaryColumnsRight, start, end, ColumnCount);

    // At the edge of the sheet there is nothing on the usual side, so the button moves to the other one. Only a group of
    // everything has it inside.
    private static int FindSummary(bool isAfter, int start, int end, int count)
    {
        int previous = start - 1, next = end + 1 < count ? end + 1 : -1;
        var (usual, other) = isAfter ? (next, previous) : (previous, next);
        return usual >= 0 ? usual : other >= 0 ? other : end;
    }

    public void ToggleRowGroup(int row, int? level = null)
    {
        var groups = GetRowGroups();
        (int Start, int End, int Level)? target = null;
        foreach (var g in groups)
        {
            if (level.HasValue && g.Level != level.Value) continue;
            if (GetSummaryRow(g.Start, g.End) == row)
            {
                if (target == null || g.Level > target.Value.Level)
                    target = g;
            }
        }
        if (target == null)
        {
            foreach (var g in groups)
            {
                if (level.HasValue && g.Level != level.Value) continue;
                if (row >= g.Start && row <= g.End)
                {
                    if (target == null || g.Level > target.Value.Level)
                        target = g;
                }
            }
        }

        if (target != null)
        {
            bool isCollapsed = IsRowGroupCollapsed(target.Value.Start, target.Value.End, target.Value.Level);
            SetRowGroupCollapsed(target.Value.Start, target.Value.End, target.Value.Level, !isCollapsed);
        }
    }

    public void ToggleColumnGroup(int column, int? level = null)
    {
        var groups = GetColumnGroups();
        (int Start, int End, int Level)? target = null;
        foreach (var g in groups)
        {
            if (level.HasValue && g.Level != level.Value) continue;
            if (GetSummaryColumn(g.Start, g.End) == column)
            {
                if (target == null || g.Level > target.Value.Level)
                    target = g;
            }
        }
        if (target == null)
        {
            foreach (var g in groups)
            {
                if (level.HasValue && g.Level != level.Value) continue;
                if (column >= g.Start && column <= g.End)
                {
                    if (target == null || g.Level > target.Value.Level)
                        target = g;
                }
            }
        }

        if (target != null)
        {
            bool isCollapsed = IsColumnGroupCollapsed(target.Value.Start, target.Value.End, target.Value.Level);
            SetColumnGroupCollapsed(target.Value.Start, target.Value.End, target.Value.Level, !isCollapsed);
        }
    }

    public void CollapseRowOutlineLevel(int maxVisibleLevel)
    {
        using var edit = BeginEdit("Show outline level", SheetAspects.Outlines | SheetAspects.RowVisibility);
        var groups = GetRowGroups();
        _collapsedRowGroups.Clear();
        foreach (var g in groups)
        {
            if (g.Level >= maxVisibleLevel)
                _collapsedRowGroups.Add(g);
        }
        UpdateRowVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    public void CollapseColumnOutlineLevel(int maxVisibleLevel)
    {
        using var edit = BeginEdit("Show outline level", SheetAspects.Outlines | SheetAspects.ColumnVisibility);
        var groups = GetColumnGroups();
        _collapsedColumnGroups.Clear();
        foreach (var g in groups)
        {
            if (g.Level >= maxVisibleLevel)
                _collapsedColumnGroups.Add(g);
        }
        UpdateColumnVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    // The rows and columns that collapsed groups hide right now, as opposed to those a filter or the file hid.
    private HashSet<int> _rowsHiddenByGroups = [];
    private HashSet<int> _columnsHiddenByGroups = [];

    private static HashSet<int> ExpandGroups(IEnumerable<(int Start, int End, int Level)> groups)
    {
        var members = new HashSet<int>();
        foreach (var group in groups)
        {
            for (int i = group.Start; i <= group.End; i++)
                members.Add(i);
        }

        return members;
    }

    private void UpdateRowVisibilitiesAfterGrouping()
    {
        using var edit = BeginEdit("Outline", SheetAspects.RowVisibility);
        var hidden = ExpandGroups(_collapsedRowGroups);
        bool anyChanged = false;
        foreach (int row in _rowsHiddenByGroups)
        {
            if (!hidden.Contains(row) && !IsRowFilteredOut(row))
                anyChanged |= _hiddenRows.Remove(row);
        }

        foreach (int row in hidden)
            anyChanged |= _hiddenRows.Add(row);

        _rowsHiddenByGroups = hidden;
        if (anyChanged)
            edit.Raise(SheetEvents.RowVisibility);
    }

    private bool IsRowFilteredOut(int row)
    {
        if (_autoFilter is null) return false;
        int startRow = _autoFilter.Range.Start.Row + 1;
        int endRow = _autoFilter.Range.End.Row;
        if (row < startRow || row > endRow) return false;

        foreach (var col in _autoFilter.Columns)
        {
            string text = this[row, col.ColumnIndex];
            bool isBlank = string.IsNullOrWhiteSpace(text);
            if (isBlank)
            {
                if (!col.IncludeBlanks) return true;
            }
            else
            {
                if (col.Values.Count > 0 && !col.Values.Contains(text, StringComparer.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private void UpdateColumnVisibilitiesAfterGrouping()
    {
        using var edit = BeginEdit("Outline", SheetAspects.ColumnVisibility);
        var hidden = ExpandGroups(_collapsedColumnGroups);
        bool anyChanged = false;
        foreach (int column in _columnsHiddenByGroups)
        {
            if (!hidden.Contains(column))
                anyChanged |= _hiddenColumns.Remove(column);
        }

        foreach (int column in hidden)
            anyChanged |= _hiddenColumns.Add(column);

        _columnsHiddenByGroups = hidden;
        if (anyChanged)
            edit.Raise(SheetEvents.ColumnVisibility);
    }

    public void ClearOutlines()
    {
        using var edit = BeginEdit("Clear outline",
            SheetAspects.Outlines | SheetAspects.RowVisibility | SheetAspects.ColumnVisibility);
        _rowOutlineLevels.Clear();
        _columnOutlineLevels.Clear();
        _collapsedRowGroups.Clear();
        _collapsedColumnGroups.Clear();
        UpdateRowVisibilitiesAfterGrouping();
        UpdateColumnVisibilitiesAfterGrouping();
        edit.Raise(SheetEvents.Outlines);
    }

    private SpreadsheetAutoFilter? _autoFilter;
    public SpreadsheetAutoFilter? AutoFilter => _autoFilter;
    public event Action? AutoFilterChanged;
    public void SetAutoFilter(CellRangeAddress? range, IReadOnlyList<SpreadsheetFilterColumn>? columns = null)
    {
        if (range is null)
        {
            RemoveAutoFilter();
            return;
        }

        using var edit = BeginEdit("Filter", SheetAspects.AutoFilter | SheetAspects.RowVisibility);
        _autoFilter = new SpreadsheetAutoFilter(range.Value, columns);
        ReapplyFilters();
        edit.Raise(SheetEvents.AutoFilter);
    }

    public void ToggleAutoFilter(CellRangeAddress? range = null)
    {
        if (_autoFilter is not null)
        {
            RemoveAutoFilter();
        }
        else
        {
            CellRangeAddress target = range ?? GetDataRegion(new CellPosition(0, 0));
            SetAutoFilter(target);
        }
    }

    public void RemoveAutoFilter()
    {
        if (_autoFilter is null)
            return;

        using var edit = BeginEdit("Remove filter", SheetAspects.AutoFilter | SheetAspects.RowVisibility);
        int startRow = _autoFilter.Range.Start.Row + 1;
        int endRow = _autoFilter.Range.End.Row;
        bool anyUnhidden = false;
        for (int r = startRow; r <= endRow; r++)
        {
            if (!IsRowInCollapsedGroup(r) && _hiddenRows.Remove(r))
                anyUnhidden = true;
        }

        _autoFilter = null;
        if (anyUnhidden)
            edit.Raise(SheetEvents.RowVisibility);
        edit.Raise(SheetEvents.AutoFilter);
    }

    public void ApplyFilter(int columnIndex, IEnumerable<string> selectedValues, bool includeBlanks)
    {
        if (_autoFilter is null)
            return;

        using var edit = BeginEdit("Filter", SheetAspects.AutoFilter | SheetAspects.RowVisibility);
        var col = new SpreadsheetFilterColumn(columnIndex, selectedValues.ToList(), includeBlanks);
        _autoFilter = _autoFilter.WithColumn(col);
        ReapplyFilters();
        edit.Raise(SheetEvents.AutoFilter);
    }

    public void ClearFilter(int columnIndex)
    {
        if (_autoFilter is null)
            return;

        using var edit = BeginEdit("Clear filter", SheetAspects.AutoFilter | SheetAspects.RowVisibility);
        _autoFilter = _autoFilter.WithoutColumn(columnIndex);
        ReapplyFilters();
        edit.Raise(SheetEvents.AutoFilter);
    }

    public void ClearAllFilters()
    {
        if (_autoFilter is null)
            return;

        using var edit = BeginEdit("Clear filter", SheetAspects.AutoFilter | SheetAspects.RowVisibility);
        _autoFilter = new SpreadsheetAutoFilter(_autoFilter.Range);
        int startRow = _autoFilter.Range.Start.Row + 1;
        int endRow = _autoFilter.Range.End.Row;
        bool anyUnhidden = false;
        for (int r = startRow; r <= endRow; r++)
        {
            if (!IsRowInCollapsedGroup(r) && _hiddenRows.Remove(r))
                anyUnhidden = true;
        }

        if (anyUnhidden)
            edit.Raise(SheetEvents.RowVisibility);
        edit.Raise(SheetEvents.AutoFilter);
    }

    public void ReapplyFilters()
    {
        if (_autoFilter is null)
            return;

        int startRow = _autoFilter.Range.Start.Row + 1;
        int endRow = _autoFilter.Range.End.Row;
        if (startRow > endRow)
            return;

        using var edit = BeginEdit("Reapply filter", SheetAspects.RowVisibility);
        bool anyChanged = false;
        for (int r = startRow; r <= endRow; r++)
        {
            bool matches = true;
            foreach (var col in _autoFilter.Columns)
            {
                string text = this[r, col.ColumnIndex];
                bool isBlank = string.IsNullOrWhiteSpace(text);

                if (isBlank)
                {
                    if (!col.IncludeBlanks)
                    {
                        matches = false;
                        break;
                    }
                }
                else
                {
                    if (col.Values.Count > 0 && !col.Values.Contains(text, StringComparer.OrdinalIgnoreCase))
                    {
                        matches = false;
                        break;
                    }
                }
            }

            bool shouldHide = !matches || IsRowInCollapsedGroup(r);
            bool changed = shouldHide ? _hiddenRows.Add(r) : _hiddenRows.Remove(r);
            if (changed)
                anyChanged = true;
        }

        if (anyChanged)
            edit.Raise(SheetEvents.RowVisibility);
    }

    public IReadOnlyList<string> GetDistinctColumnValues(int columnIndex, out bool hasBlanks)
    {
        hasBlanks = false;
        if (_autoFilter is null)
            return [];

        int startRow = _autoFilter.Range.Start.Row + 1;
        int endRow = _autoFilter.Range.End.Row;
        var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int r = startRow; r <= endRow; r++)
        {
            string text = this[r, columnIndex];
            if (string.IsNullOrWhiteSpace(text))
            {
                hasBlanks = true;
            }
            else
            {
                set.Add(text);
            }
        }

        return set.ToList();
    }

    public CellRangeAddress GetDataRegion(CellPosition position)
    {
        int minRow = position.Row;
        int maxRow = position.Row;
        int minCol = position.Column;
        int maxCol = position.Column;

        bool CellHasData(int r, int c)
        {
            if (r < 0 || r >= RowCount || c < 0 || c >= ColumnCount)
                return false;
            return !string.IsNullOrWhiteSpace(this[r, c]) || HasEditedContent(r, c) || HasCellNote(r, c) || HasCellHyperlink(r, c);
        }

        if (!CellHasData(position.Row, position.Column))
        {
            bool foundNeighbor = false;
            for (int dr = -1; dr <= 1 && !foundNeighbor; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;
                    int nr = position.Row + dr;
                    int nc = position.Column + dc;
                    if (CellHasData(nr, nc))
                    {
                        minRow = Math.Min(minRow, nr);
                        maxRow = Math.Max(maxRow, nr);
                        minCol = Math.Min(minCol, nc);
                        maxCol = Math.Max(maxCol, nc);
                        foundNeighbor = true;
                    }
                }
            }
            if (!foundNeighbor)
                return new CellRangeAddress(new CellAddress(position.Row, position.Column), new CellAddress(position.Row, position.Column));
        }

        bool expanded;
        do
        {
            expanded = false;

            if (minRow > 0)
            {
                for (int c = Math.Max(0, minCol - 1); c <= Math.Min(ColumnCount - 1, maxCol + 1); c++)
                {
                    if (CellHasData(minRow - 1, c))
                    {
                        minRow--;
                        minCol = Math.Min(minCol, c);
                        maxCol = Math.Max(maxCol, c);
                        expanded = true;
                        break;
                    }
                }
            }

            if (maxRow < RowCount - 1)
            {
                for (int c = Math.Max(0, minCol - 1); c <= Math.Min(ColumnCount - 1, maxCol + 1); c++)
                {
                    if (CellHasData(maxRow + 1, c))
                    {
                        maxRow++;
                        minCol = Math.Min(minCol, c);
                        maxCol = Math.Max(maxCol, c);
                        expanded = true;
                        break;
                    }
                }
            }

            if (minCol > 0)
            {
                for (int r = Math.Max(0, minRow - 1); r <= Math.Min(RowCount - 1, maxRow + 1); r++)
                {
                    if (CellHasData(r, minCol - 1))
                    {
                        minCol--;
                        minRow = Math.Min(minRow, r);
                        maxRow = Math.Max(maxRow, r);
                        expanded = true;
                        break;
                    }
                }
            }

            if (maxCol < ColumnCount - 1)
            {
                for (int r = Math.Max(0, minRow - 1); r <= Math.Min(RowCount - 1, maxRow + 1); r++)
                {
                    if (CellHasData(r, maxCol + 1))
                    {
                        maxCol++;
                        minRow = Math.Min(minRow, r);
                        maxRow = Math.Max(maxRow, r);
                        expanded = true;
                        break;
                    }
                }
            }
        } while (expanded);

        return new CellRangeAddress(new CellAddress(minRow, minCol), new CellAddress(maxRow, maxCol));
    }

    public IEnumerable<CellPosition> PopulatedPositions
    {
        get
        {
            var set = new HashSet<CellPosition>(_content.Keys);
            foreach (var key in _values.Keys)
                set.Add(key);
            if (ImportedWorksheet is not null)
            {
                foreach (var row in ImportedWorksheet.Rows)
                {
                    foreach (var cell in row.Cells)
                    {
                        set.Add(new CellPosition(cell.Address.Row, cell.Address.Column));
                    }
                }
            }
            return set;
        }
    }

    public WorkbookModel? Workbook { get; internal set; }
    private Broiler.Documents.Model.Spreadsheets.SpreadsheetWorksheet? _importedWorksheet;
    public Broiler.Documents.Model.Spreadsheets.SpreadsheetWorksheet? ImportedWorksheet
    {
        get => _importedWorksheet;
        set
        {
            _importedWorksheet = value;
            _values.Clear();
            _content.Clear();
            _formulaCells.Clear();
            _importedFormulaCells.Clear();
            _merges.Clear();
            _conditionalFormats.Clear();
            _dataValidations.Clear();
            _hiddenRows.Clear();
            _hiddenColumns.Clear();
            _autoFilter = value?.AutoFilter;
            if (value is not null)
            {
                _showGridlines = value.ShowGridlines;
                _frozenRows = Math.Clamp(value.FrozenRows, 0, RowCount);
                _frozenColumns = Math.Clamp(value.FrozenColumns, 0, ColumnCount);
                _splitRows = Math.Clamp(value.SplitRows, 0, RowCount);
                _splitColumns = Math.Clamp(value.SplitColumns, 0, ColumnCount);
                if (value.ConditionalFormats is { Count: > 0 } cfs)
                {
                    _conditionalFormats.AddRange(cfs);
                }

                if (value.DataValidations is { Count: > 0 } dvs)
                {
                    _dataValidations.AddRange(dvs);
                }

                // From here on the grid's own state is what counts. Saving never looks back at the imported rows and
                // columns, so whatever is shown, resized or ungrouped afterwards is also what gets written.
                for (int column = 0; column < Math.Min(ColumnCount, value.ColumnWidths?.Count ?? 0); column++)
                {
                    if (value.ColumnWidths![column] > 0)
                        _customColumnWidths[column] = value.ColumnWidths[column];
                }

                foreach (var column in value.Columns ?? [])
                {
                    if (column.ColumnIndex >= ColumnCount) continue;
                    if (column.Hidden)
                        _hiddenColumns.Add(column.ColumnIndex);
                    if (column.OutlineLevel > 0)
                        _columnOutlineLevels[column.ColumnIndex] = Math.Min(8, column.OutlineLevel);
                }

                foreach (var row in value.Rows)
                {
                    if (row.Hidden)
                        _hiddenRows.Add(row.RowIndex);
                    if (row.Height is > 0 && row.RowIndex < RowCount)
                        _customRowHeights[row.RowIndex] = row.Height.Value;
                    if (row.OutlineLevel > 0 && row.RowIndex < RowCount)
                        _rowOutlineLevels[row.RowIndex] = Math.Min(8, row.OutlineLevel);
                    foreach (var cell in row.Cells)
                    {
                        var position = new CellPosition(cell.Address.Row, cell.Address.Column);
                        string text = GetImportedText(cell);
                        if (text.Length > 0)
                            _values[position] = text;
                        if (cell.Formula is not null)
                            _importedFormulaCells.Add(position);
                        if (cell.ColumnSpan > 1 || cell.RowSpan > 1)
                        {
                            _merges.Add(new CellMergeRange(cell.Address.Row, cell.Address.Column, cell.RowSpan, cell.ColumnSpan));
                        }
                    }
                }
            }

            _calculationDirty = true;

            // The stored state the history refers to is gone.
            Workbook?.History.Reset();
        }
    }

    private bool _calculationDirty = true;
    private IReadOnlyList<FormulaIssue> _formulaIssues = [];
    private IReadOnlyDictionary<CellAddress, IReadOnlySet<CellAddress>> _dependencies = new Dictionary<CellAddress, IReadOnlySet<CellAddress>>();
    public IReadOnlyList<FormulaIssue> FormulaIssues { get { EnsureCalculated(); return _formulaIssues; } }
    public IReadOnlyDictionary<CellAddress, IReadOnlySet<CellAddress>> FormulaDependencies { get { EnsureCalculated(); return _dependencies; } }
    public string ImportNotice { get; internal set; } = string.Empty;
    public WorksheetPrintSetup PrintSetup { get; set; } = new();
    private bool _showGridlines = true;
    public bool ShowGridlines
    {
        get => _showGridlines;
        set
        {
            if (_showGridlines != value)
            {
                using var edit = BeginEdit("Gridlines", SheetAspects.View);
                _showGridlines = value;
                edit.Raise(SheetEvents.Cells);
            }
        }
    }

    private int _frozenRows;
    public int FrozenRows
    {
        get => _frozenRows;
        set
        {
            var clamped = Math.Clamp(value, 0, RowCount);
            if (_frozenRows != clamped)
            {
                using var edit = BeginEdit("Freeze panes", SheetAspects.View);
                _frozenRows = clamped;
                edit.Raise(SheetEvents.Cells);
            }
        }
    }

    private int _frozenColumns;
    public int FrozenColumns
    {
        get => _frozenColumns;
        set
        {
            var clamped = Math.Clamp(value, 0, ColumnCount);
            if (_frozenColumns != clamped)
            {
                using var edit = BeginEdit("Freeze panes", SheetAspects.View);
                _frozenColumns = clamped;
                edit.Raise(SheetEvents.Cells);
            }
        }
    }

    public void FreezePanes(int rows, int columns)
    {
        using var edit = BeginEdit("Freeze panes", SheetAspects.View);
        if (rows > 0 || columns > 0)
        {
            _splitRows = 0;
            _splitColumns = 0;
            edit.Raise(SheetEvents.Split);
        }
        FrozenRows = rows;
        FrozenColumns = columns;
    }

    public void UnfreezePanes()
    {
        using var edit = BeginEdit("Unfreeze panes", SheetAspects.View);
        FrozenRows = 0;
        FrozenColumns = 0;
    }

    private int _splitRows;

    /// <summary>The number of rows at which the sheet viewport is split (0 for none).</summary>
    public int SplitRows
    {
        get => _splitRows;
        set => SetSplit(value, _splitColumns);
    }

    private int _splitColumns;

    /// <summary>The number of columns at which the sheet viewport is split (0 for none).</summary>
    public int SplitColumns
    {
        get => _splitColumns;
        set => SetSplit(_splitRows, value);
    }

    /// <summary>Whether this sheet has an active viewport split.</summary>
    public bool HasSplit => _splitRows > 0 || _splitColumns > 0;

    /// <summary>Fired when split rows or split columns change.</summary>
    public event EventHandler? SplitChanged;

    /// <summary>Sets the split pane boundaries in rows and columns.</summary>
    public void SetSplit(int splitRows, int splitColumns)
    {
        var clampedRows = Math.Clamp(splitRows, 0, RowCount);
        var clampedCols = Math.Clamp(splitColumns, 0, ColumnCount);
        if (_splitRows != clampedRows || _splitColumns != clampedCols)
        {
            using var edit = BeginEdit(clampedRows > 0 || clampedCols > 0 ? "Split panes" : "Remove split", SheetAspects.View);
            if (clampedRows > 0 || clampedCols > 0)
            {
                _frozenRows = 0;
                _frozenColumns = 0;
            }
            _splitRows = clampedRows;
            _splitColumns = clampedCols;
            edit.Raise(SheetEvents.Split | SheetEvents.Cells);
        }
    }

    /// <summary>Removes any active viewport split.</summary>
    public void RemoveSplit() => SetSplit(0, 0);

    /// <summary>Toggles viewport splitting on or off.</summary>
    public void ToggleSplit(int? splitRow = null, int? splitCol = null)
    {
        if (HasSplit)
        {
            RemoveSplit();
        }
        else
        {
            int r = splitRow ?? (RowCount > 1 ? 1 : 0);
            int c = splitCol ?? (ColumnCount > 1 ? 1 : 0);
            SetSplit(r, c);
        }
    }

    public void ToggleGridlines() => ShowGridlines = !ShowGridlines;
    public SheetModel(int rows = DefaultRows, int columns = DefaultColumns, Func<int, int, string?>? initialValue = null, int maxRows = MaximumRows, int maxColumns = MaximumColumns)
    {
        // Validate limits before allocating or invoking caller code.
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRows, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxRows, MaximumRows);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxColumns, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxColumns, MaximumColumns);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, maxRows);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, maxColumns);
        MaxRows = maxRows;
        MaxColumns = maxColumns;
        RowCount = rows;
        ColumnCount = columns;
        if (initialValue is not null)
        {
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    string? val = initialValue(row, column);
                    if (!string.IsNullOrEmpty(val))
                    {
                        _values[new CellPosition(row, column)] = val;
                    }
                }
            }
        }
    }

    public event EventHandler? Changed;
    public int MaxRows { get; }
    public int MaxColumns { get; }
    public int RowCount { get; }
    public int ColumnCount { get; }

    /// <summary>Gets or sets a value using zero-based row and column indices.</summary>
    public string this[int row, int column]
    {
        get
        {
            ValidateIndices(row, column);
            EnsureCalculated();
            return GetStoredText(new CellPosition(row, column));
        }
        set
        {
            ValidateIndices(row, column);
            string next = value ?? string.Empty;
            var pos = new CellPosition(row, column);
            var before = GetStoredContent(row, column);

            // Only a formula's text depends on calculation. Everything else can be compared without it.
            string current = before.Formula is null ? GetStoredText(pos) : this[row, column];
            if (current == next || (next.Length > 0 && IsCoveredCell(row, column))) return;

            using var edit = BeginEdit("Edit cell");
            StoreCell(pos, before with
            {
                Value = next.Length == 0 ? CellValue.Empty : CellValue.FromText(next),
                Input = next,
                Formula = null,
                CachedText = null,
                Hyperlink = next.Length == 0 ? null : before.Hyperlink,
                Font = next.Length == 0 && before.Hyperlink is not null ? before.Font with { LinkHref = null } : before.Font,
            }, next);
            _calculationDirty = true;
            edit.Raise(SheetEvents.Cells | SheetEvents.Values);
        }
    }

    /// <summary>The text a cell shows, as last calculated.</summary>
    private string GetStoredText(CellPosition position)
    {
        if (_values.TryGetValue(position, out string? text))
            return text;

        // A cell that was edited to be empty has content but no text. It must not show the imported value again.
        return _content.ContainsKey(position) ? string.Empty : GetImportedText(position);
    }

    private string GetImportedText(CellPosition position) =>
        ImportedWorksheet?[position.Row, position.Column] is { } original ? GetImportedText(original) : string.Empty;

    private static string GetImportedText(SpreadsheetCell original)
    {
        string raw = original.Value.Format();
        string text = original.CachedText ?? raw;

        // XLSX files store the bare number next to its format, and their reader turns days into ISO dates. Show both the way
        // they will look once the cell is edited.
        return original.NumberFormat is { } format && original.Value.IsNumber && (text == raw || IsIsoDate(text))
            ? CellNumberFormatter.Format(original.Value, format, System.Globalization.CultureInfo.InvariantCulture).Text
            : text;
    }

    private static bool IsIsoDate(string text) => DateOnly.TryParseExact(text, "yyyy-MM-dd",
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);

    private CellContent? GetImportedContent(CellPosition position)
    {
        if (ImportedWorksheet?[position.Row, position.Column] is not { } original)
            return null;

        return new CellContent(
            original.Value,
            original.Formula ?? CellContent.ToInput(original.Value, original.NumberFormat),
            original.Formula,
            original.NumberFormat,
            original.Formula is null ? null : original.CachedText,
            Shading: original.Shading,
            Font: original.Font,
            Borders: original.Borders,
            Alignment: original.Alignment,
            VerticalAlignment: original.VerticalAlignment,
            ColumnSpan: original.ColumnSpan,
            RowSpan: original.RowSpan,
            WrapText: original.WrapText,
            Note: original.Note is { Author: "Author" } note ? note with { Author = null } : original.Note, // XLSX files call someone without a name that
            Hyperlink: original.Hyperlink);
    }

    private static CellContent CreateTextContent(string text) =>
        new(text.Length == 0 ? CellValue.Empty : CellValue.FromText(text), text);

    /// <summary>Gets or sets a value using a cell position.</summary>
    public string this[CellPosition position]
    {
        get => this[position.Row, position.Column];
        set => this[position.Row, position.Column] = value;
    }

    public CellContent GetContent(int row, int column)
    {
        EnsureCalculated();
        return GetStoredContent(row, column);
    }

    private CellContent GetStoredContent(int row, int column)
    {
        ValidateIndices(row, column);
        var position = new CellPosition(row, column);
        if (_content.TryGetValue(position, out var content))
        {
            if (TryGetMerge(row, column, out int r0, out int c0, out int cs, out int rs))
            {
                if (row == r0 && column == c0 && (content.ColumnSpan != cs || content.RowSpan != rs))
                    return content with { ColumnSpan = cs, RowSpan = rs };
            }

            return content;
        }

        if (GetImportedContent(position) is { } imported)
            return imported;
        int defCs = 1, defRs = 1;
        if (TryGetMerge(row, column, out int mr0, out int mc0, out int mcs, out int mrs) && row == mr0 && column == mc0)
        {
            defCs = mcs;
            defRs = mrs;
        }

        return CreateTextContent(_values.GetValueOrDefault(position) ?? string.Empty) with { ColumnSpan = defCs, RowSpan = defRs };
    }

    public string GetEditText(int row, int column) => GetContent(row, column).Input;
    public bool HasEditedContent(int row, int column) => _content.ContainsKey(new CellPosition(row, column));
    public void SetInput(int row, int column, string input, CellEntryMode mode = CellEntryMode.Auto, bool force = false)
    {
        ArgumentNullException.ThrowIfNull(input);
        input = CellText.UnifyLineBreaks(input);
        var before = GetStoredContent(row, column);
        if (!force && mode == CellEntryMode.Auto && input == before.Input) return;
        if (input.Length > 0 && IsCoveredCell(row, column)) return;

        // Clearing a cell also removes its link, which would otherwise stay behind with nothing to show for it.
        bool dropsLink = input.Length == 0 && before.Hyperlink is not null;
        var next = CellContent.Parse(input, mode, before.NumberFormat) with
        {
            Shading = before.Shading,
            Font = dropsLink ? before.Font with { LinkHref = null } : before.Font,
            Borders = before.Borders,
            Alignment = before.Alignment,
            VerticalAlignment = before.VerticalAlignment,
            ColumnSpan = before.ColumnSpan,
            RowSpan = before.RowSpan,
            Padding = before.Padding,
            WrapText = before.WrapText || input.Contains('\n'),
            Note = before.Note,
            Hyperlink = dropsLink ? null : before.Hyperlink
        };
        string display = next.Display;
        using var edit = BeginEdit("Edit cell");
        StoreCell(new CellPosition(row, column), next, display);
        _calculationDirty = true;
        if (before != next) edit.Raise(SheetEvents.Cells | SheetEvents.Values);
    }

    /// <summary>
    /// Writes a complete cell: typed value or formula, number format, style, note and link. The cell keeps its place
    /// in any merged range. Used to move cells without reading their text again.
    /// </summary>
    internal void PutCell(int row, int column, CellContent content)
    {
        if (IsCoveredCell(row, column)) return;
        var before = GetStoredContent(row, column);
        var next = content with { ColumnSpan = before.ColumnSpan, RowSpan = before.RowSpan };
        using var edit = BeginEdit("Edit cell");
        StoreCell(new CellPosition(row, column), next, next.Display);
        _calculationDirty = true;
        if (before != next) edit.Raise(SheetEvents.Cells | SheetEvents.Values);
    }

    public string? GetCellNumberFormat(int row, int column) => GetContent(row, column).NumberFormat;
    public void SetNumberFormat(int row, int column, string? format)
    {
        var before = GetStoredContent(row, column);
        string? normalizedFormat = string.IsNullOrWhiteSpace(format) || string.Equals(format.Trim(), "General", StringComparison.OrdinalIgnoreCase)
            ? null
            : format.Trim();
        var next = before with
        {
            NumberFormat = normalizedFormat,
            CachedText = before.Formula is not null && !before.Value.IsEmpty
                ? CellNumberFormatter.Format(before.Value, normalizedFormat, System.Globalization.CultureInfo.InvariantCulture).Text
                : before.CachedText
        };
        if (before == next) return;
        string display = next.Display; // Validate/format before mutating the model.
        using var edit = BeginEdit("Number format");
        StoreCell(new CellPosition(row, column), next, display);
        _calculationDirty = true;
        edit.Raise(SheetEvents.Cells | SheetEvents.Values);
    }

    /// <summary>Replaces a cell's style, note or link without touching its value. Returns without effect when equal.</summary>
    private void Restyle(int row, int column, string label, Func<CellContent, CellContent> change)
    {
        var before = GetStoredContent(row, column);
        var next = change(before);
        if (before == next) return;

        using var edit = BeginEdit(label);
        var position = new CellPosition(row, column);
        StoreCell(position, next, GetStoredText(position));
        edit.Raise(SheetEvents.Cells);
    }

    public void SetCellShading(int row, int column, BColor shading) =>
        Restyle(row, column, "Fill color", c => c with { Shading = shading });

    public void SetCellFont(int row, int column, InlineStyle font) =>
        Restyle(row, column, "Font", c => c with { Font = font });

    public void SetCellBorders(int row, int column, CellBorders borders) =>
        Restyle(row, column, "Borders", c => c with { Borders = borders });

    public void SetCellAlignment(int row, int column, TextAlignment alignment) =>
        Restyle(row, column, "Alignment", c => c with { Alignment = alignment });

    public void SetCellVerticalAlignment(int row, int column, CellVerticalAlignment verticalAlignment) =>
        Restyle(row, column, "Alignment", c => c with { VerticalAlignment = verticalAlignment });

    public bool GetCellWrapText(int row, int column) => GetContent(row, column).WrapText;
    public void SetCellWrapText(int row, int column, bool wrapText) =>
        Restyle(row, column, "Wrap text", c => c with { WrapText = wrapText });

    public CellNote? GetCellNote(int row, int column) => GetContent(row, column).Note;

    public void SetCellNote(int row, int column, CellNote? note)
    {
        if (row < 0 || row >= RowCount || column < 0 || column >= ColumnCount)
            return;

        Restyle(row, column, note is null ? "Delete note" : "Note", c => c with { Note = note });
    }

    public void SetCellNote(int row, int column, string? noteText, string? author = null, DateTimeOffset? timestamp = null)
    {
        if (string.IsNullOrWhiteSpace(noteText))
            SetCellNote(row, column, (CellNote?)null);
        else
            SetCellNote(row, column, new CellNote(noteText.Trim(), string.IsNullOrWhiteSpace(author) ? null : author.Trim(), timestamp ?? DateTimeOffset.UtcNow));
    }

    public void ClearCellNote(int row, int column) => SetCellNote(row, column, (CellNote?)null);
    public bool HasCellNote(int row, int column) => GetCellNote(row, column) is not null;

    /// <summary>Gets the hyperlink attached to the specified cell, or null if none.</summary>
    public CellHyperlink? GetCellHyperlink(int row, int column) => GetContent(row, column).Hyperlink;

    /// <summary>Attaches or removes a hyperlink on the specified cell.</summary>
    public void SetCellHyperlink(int row, int column, CellHyperlink? hyperlink)
    {
        var content = GetStoredContent(row, column);
        if (content.Hyperlink == hyperlink) return;

        // If setting a hyperlink and cell has default font, style it as standard link (blue + underline)
        var font = content.Font;
        if (hyperlink is not null && font == default)
        {
            font = new InlineStyle { Foreground = new BColor(17, 85, 204), Underline = true, LinkHref = hyperlink.Target };
        }
        else if (hyperlink is not null && !font.IsLink)
        {
            font = font with { LinkHref = hyperlink.Target };
        }
        else if (hyperlink is null && font.IsLink)
        {
            font = font with { LinkHref = null };
        }

        Restyle(row, column, hyperlink is null ? "Remove link" : "Link", c => c with { Hyperlink = hyperlink, Font = font });
    }

    /// <summary>Attaches a hyperlink with the specified target and optional tooltip on the cell.</summary>
    public void SetCellHyperlink(int row, int column, string? target, string? tooltip = null)
    {
        if (string.IsNullOrWhiteSpace(target))
            SetCellHyperlink(row, column, (CellHyperlink?)null);
        else
            SetCellHyperlink(row, column, new CellHyperlink(target.Trim(), string.IsNullOrWhiteSpace(tooltip) ? null : tooltip.Trim()));
    }

    /// <summary>Removes any hyperlink from the specified cell.</summary>
    public void ClearCellHyperlink(int row, int column) => SetCellHyperlink(row, column, (CellHyperlink?)null);

    /// <summary>Gets whether the specified cell has a hyperlink attached.</summary>
    public bool HasCellHyperlink(int row, int column) => GetCellHyperlink(row, column) is not null;
    public void SetCellSpan(int row, int column, int columnSpan, int rowSpan)
    {
        if (columnSpan > 1 || rowSpan > 1)
            MergeCells(row, column, row + rowSpan - 1, column + columnSpan - 1, center: false);
        else
            Unmerge(row, column);
    }

    public bool TryGetMerge(int row, int column, out int rootRow, out int rootColumn, out int colSpan, out int rowSpan)
    {
        for (int i = 0; i < _merges.Count; i++)
        {
            var m = _merges[i];
            if (m.Contains(row, column))
            {
                rootRow = m.StartRow;
                rootColumn = m.StartColumn;
                colSpan = m.ColumnSpan;
                rowSpan = m.RowSpan;
                return true;
            }
        }

        rootRow = row;
        rootColumn = column;
        colSpan = 1;
        rowSpan = 1;
        return false;
    }

    /// <summary>
    /// Whether a merged range shows another cell in this place. Such a cell stays empty: nobody would see what is in it, and
    /// files do not keep it.
    /// </summary>
    public bool IsCoveredCell(int row, int column)
    {
        for (int i = 0; i < _merges.Count; i++)
        {
            var m = _merges[i];
            if (m.Contains(row, column) && !m.IsRoot(row, column))
                return true;
        }

        return false;
    }

    public bool IsMergedRoot(int row, int column)
    {
        for (int i = 0; i < _merges.Count; i++)
        {
            if (_merges[i].IsRoot(row, column))
                return true;
        }

        return false;
    }

    public void MergeCells(int startRow, int startCol, int endRow, int endCol, bool center = true)
    {
        int r0 = Math.Clamp(Math.Min(startRow, endRow), 0, RowCount - 1);
        int r1 = Math.Clamp(Math.Max(startRow, endRow), 0, RowCount - 1);
        int c0 = Math.Clamp(Math.Min(startCol, endCol), 0, ColumnCount - 1);
        int c1 = Math.Clamp(Math.Max(startCol, endCol), 0, ColumnCount - 1);
        int rowSpan = r1 - r0 + 1;
        int colSpan = c1 - c0 + 1;
        if (rowSpan <= 1 && colSpan <= 1)
            return;
        using var edit = BeginEdit("Merge cells", SheetAspects.Merges);
        foreach (var replaced in _merges.Where(m => m.StartRow <= r1 && m.EndRow >= r0 && m.StartColumn <= c1 && m.EndColumn >= c0).ToArray())
            DropMerge(replaced);
        _merges.Add(new CellMergeRange(r0, c0, rowSpan, colSpan));
        var rootPosition = new CellPosition(r0, c0);
        var root = GetStoredContent(r0, c0);
        StoreCell(rootPosition, root with
        {
            ColumnSpan = colSpan,
            RowSpan = rowSpan,
            Alignment = center ? TextAlignment.Center : root.Alignment
        }, GetStoredText(rootPosition));
        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
            {
                if (r == r0 && c == c0) continue;
                StoreCell(new CellPosition(r, c), GetStoredContent(r, c) with
                {
                    Value = CellValue.Empty,
                    Input = string.Empty,
                    Formula = null,
                    CachedText = null,
                    ColumnSpan = 1,
                    RowSpan = 1
                }, string.Empty);
            }
        }

        _calculationDirty = true;
        edit.Raise(SheetEvents.Cells | SheetEvents.Values);
    }

    private void DropMerge(CellMergeRange merge)
    {
        _merges.Remove(merge);
        var position = new CellPosition(merge.StartRow, merge.StartColumn);
        StoreCell(position, GetStoredContent(merge.StartRow, merge.StartColumn) with { ColumnSpan = 1, RowSpan = 1 }, GetStoredText(position));
    }

    public void Unmerge(int row, int column)
    {
        for (int i = _merges.Count - 1; i >= 0; i--)
        {
            if (_merges[i].Contains(row, column))
            {
                using var edit = BeginEdit("Unmerge cells", SheetAspects.Merges);
                DropMerge(_merges[i]);
                edit.Raise(SheetEvents.Cells);
                return;
            }
        }
    }

    /// <summary>Raised when a column width or row height changed.</summary>
    public event Action? SizesChanged;

    /// <summary>The width set for a column, in points, or null when it has the default width.</summary>
    public double? GetColumnWidth(int column) =>
        _customColumnWidths.TryGetValue(column, out var w) ? w : null;
    public void SetColumnWidth(int column, double width)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
        if (GetColumnWidth(column) == width) return;
        using var edit = BeginEdit("Column width");
        StoreColumnWidth(column, width);
        edit.Raise(SheetEvents.Sizes | SheetEvents.Cells);
    }

    private void StoreColumnWidth(int column, double width)
    {
        History.RecordColumnWidth(this, column);
        RestoreColumnWidth(column, width);
    }

    public void SetColumnWidths(IReadOnlyList<double> widths)
    {
        ArgumentNullException.ThrowIfNull(widths);
        using var edit = BeginEdit("Column width");
        for (int c = 0; c < Math.Min(ColumnCount, widths.Count); c++)
            if (widths[c] > 0) StoreColumnWidth(c, widths[c]);
        edit.Raise(SheetEvents.Sizes | SheetEvents.Cells);
    }

    /// <summary>The height set for a row, in points, or null when it has the default height.</summary>
    public double? GetRowHeight(int row) =>
        _customRowHeights.TryGetValue(row, out var h) ? h : null;
    public void SetRowHeight(int row, double height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        if (GetRowHeight(row) == height) return;
        using var edit = BeginEdit("Row height");
        History.RecordRowHeight(this, row);
        RestoreRowHeight(row, height);
        edit.Raise(SheetEvents.Sizes | SheetEvents.Cells);
    }

    /// <summary>Returns a row to the default height.</summary>
    internal void ClearRowHeight(int row)
    {
        if (GetRowHeight(row) is null) return;
        using var edit = BeginEdit("Row height");
        History.RecordRowHeight(this, row);
        RestoreRowHeight(row, null);
        edit.Raise(SheetEvents.Sizes | SheetEvents.Cells);
    }

    public IReadOnlyList<double>? GetExplicitColumnWidths()
    {
        if (_customColumnWidths.Count == 0)
            return null;
        var widths = new double[ColumnCount];
        for (int c = 0; c < ColumnCount; c++)
            widths[c] = _customColumnWidths.GetValueOrDefault(c, DefaultColumnWidth);

        return widths;
    }

    public void Recalculate()
    {
        _calculationDirty = true;
        EnsureCalculated();
    }

    private void EnsureCalculated()
    {
        if (!_calculationDirty) return;
        _calculationDirty = false;
        if (_formulaCells.Count == 0 && _importedFormulaCells.Count == 0) { _formulaIssues = []; _dependencies = new Dictionary<CellAddress, IReadOnlySet<CellAddress>>(); return; }
        try
        {
            var result = SheetCalculation.Evaluate(this, GetStoredContent);
            _formulaIssues = result.Issues;
            _dependencies = result.Evaluation.Dependencies;
            foreach (var p in _formulaCells.Union(_importedFormulaCells).ToArray())
            {
                var input = GetStoredContent(p.Row, p.Column);
                if (input.Formula is null) continue;
                var value = result.Evaluation.GetValue(p.Row, p.Column);
                var cached = CellNumberFormatter.Format(value, input.NumberFormat, System.Globalization.CultureInfo.InvariantCulture).Text;

                // A result follows from the cells it refers to. It is not an edit, so it bypasses the history.
                RestoreCell(p, new CellSnapshot(input with { Value = value, CachedText = cached }, cached.Length == 0 ? null : cached), calculationChanged: false);
            }
        }
        catch { _calculationDirty = true; throw; }
    }

    private void ValidateIndices(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
    }
}

/// <summary>Represents a merged range of cells in a worksheet.</summary>
public readonly record struct CellMergeRange(int StartRow, int StartColumn, int RowSpan, int ColumnSpan)
{
    public int EndRow => StartRow + RowSpan - 1;
    public int EndColumn => StartColumn + ColumnSpan - 1;
    public bool Contains(int row, int col) =>
        row >= StartRow && row <= EndRow && col >= StartColumn && col <= EndColumn;
    public bool IsRoot(int row, int col) =>
        row == StartRow && col == StartColumn;
}

