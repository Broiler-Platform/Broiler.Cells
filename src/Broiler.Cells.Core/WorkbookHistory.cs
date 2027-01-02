using System.Runtime.InteropServices;

namespace Broiler.Cells.Core;

/// <summary>The cells, rows or columns selected on one worksheet.</summary>
public sealed record WorksheetSelection(
    string WorksheetId,
    CellPosition? Active,
    CellPosition? Anchor = null,
    IReadOnlyList<int>? Rows = null,
    IReadOnlyList<int>? Columns = null);

/// <summary>What an undo or redo did, so a view can name it and show where it happened.</summary>
public sealed record HistoryReplay(string Label, WorksheetSelection? Selection);

/// <summary>
/// An open change. Everything done to the workbook until <see cref="Dispose"/> is one operation: it is undone in one
/// step, and model events are raised once at the end rather than once per cell.
/// </summary>
public sealed class WorkbookChange : IDisposable
{
    private WorkbookHistory? _history;

    internal WorkbookChange(WorkbookHistory history) => _history = history;

    /// <summary>The selection to return to when this operation is undone. The outermost change decides.</summary>
    public WorksheetSelection? SelectionBefore
    {
        get => _history?.OpenSelectionBefore;
        set { if (_history is not null) _history.OpenSelectionBefore ??= value; }
    }

    /// <summary>The selection to return to when this operation is redone.</summary>
    public WorksheetSelection? SelectionAfter
    {
        get => _history?.OpenSelectionAfter;
        set { if (_history is not null) _history.OpenSelectionAfter = value; }
    }

    /// <summary>Takes back everything done in this change, and in any change around it, when it ends.</summary>
    public void Discard() => _history?.DiscardOpenChange();

    public void Dispose()
    {
        var history = _history;
        _history = null;
        history?.Exit();
    }
}

/// <summary>
/// The undo and redo lists of one workbook, together with the revision that tells whether its contents are saved.
/// </summary>
/// <remarks>
/// <para>
/// The sheet model reports the state it is about to overwrite. When the outermost change ends, the touched state is
/// compared with what is there now, and only real differences are kept. An edit that was cancelled, refused or
/// changed nothing therefore leaves no entry and does not mark the workbook as modified.
/// </para>
/// <para>
/// A revision number names one particular state of the contents. Undo returns to an earlier number and every new edit
/// takes a number that was never used, so comparing with the saved revision stays correct even after the saved state
/// has dropped out of the retained history.
/// </para>
/// <para>
/// A sheet that is not part of a workbook has a history of its own that only groups its events.
/// </para>
/// </remarks>
public sealed class WorkbookHistory
{
    /// <summary>How many operations are kept by default.</summary>
    public const int DefaultMaximumOperations = 100;

    /// <summary>
    /// How many changed cells are kept by default, across all operations. Measured with repeated 100 × 100 pastes,
    /// sorts and replacements, a retained cell costs up to 560 bytes, so this bounds the history at about 110 MB, or
    /// twenty operations that each fill a default worksheet.
    /// </summary>
    public const long DefaultMaximumCells = 200_000;

    private readonly WorkbookModel? _workbook;
    private readonly List<HistoryEntry> _undo = [];
    private readonly List<HistoryEntry> _redo = [];
    private readonly List<SheetJournal> _journals = [];
    private readonly Dictionary<SheetModel, SheetEvents> _events = new(ReferenceEqualityComparer.Instance);
    private SheetJournal? _lastJournal;
    private WorkbookStructure? _structureBefore;
    private WorkbookEvents _workbookEvents;
    private string _label = string.Empty;
    private object? _mergeKey;
    private int _depth;
    private bool _discard;
    private long _lastRevision;
    private int _maximumOperations = DefaultMaximumOperations;
    private long _maximumCells = DefaultMaximumCells;

    internal WorkbookHistory(WorkbookModel? workbook) => _workbook = workbook;

    /// <summary>Raised after the undo or redo list, the revision or the saved revision changed.</summary>
    public event EventHandler? Changed;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>The name of the operation that undo would take back, or null.</summary>
    public string? UndoLabel => CanUndo ? _undo[^1].Label : null;

    /// <summary>The name of the operation that redo would repeat, or null.</summary>
    public string? RedoLabel => CanRedo ? _redo[^1].Label : null;

    /// <summary>Names the current contents. It changes with every effective edit and returns to its old value on undo.</summary>
    public long Revision { get; private set; }

    /// <summary>The revision that was last written to a file, or that a new or opened workbook started with.</summary>
    public long SavedRevision { get; private set; }

    /// <summary>Whether the contents differ from the last saved revision.</summary>
    public bool IsModified => Revision != SavedRevision;

    /// <summary>Whether a change is being collected.</summary>
    public bool IsChangeOpen => _depth > 0;

    /// <summary>How many operations can be undone at most.</summary>
    public int MaximumOperations
    {
        get => _maximumOperations;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maximumOperations = value;
            Trim();
        }
    }

    /// <summary>
    /// How many changed cells are kept across all operations. The most recent operation is always kept, whatever its
    /// size, so an edit can be undone at least once.
    /// </summary>
    public long MaximumCells
    {
        get => _maximumCells;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maximumCells = value;
            Trim();
        }
    }

    /// <summary>The number of operations kept for undo and redo.</summary>
    public int RetainedOperations => _undo.Count + _redo.Count;

    /// <summary>The number of changed cells kept for undo and redo.</summary>
    public long RetainedCells { get; private set; }

    internal WorksheetSelection? OpenSelectionBefore { get; set; }
    internal WorksheetSelection? OpenSelectionAfter { get; set; }

    /// <summary>
    /// Starts an operation. Changes nest; the outermost one supplies the label. Consecutive operations that pass the
    /// same <paramref name="mergeKey"/>, such as the steps of one drag, are undone together.
    /// </summary>
    public WorkbookChange Begin(string label, object? mergeKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        Enter(label, mergeKey);
        return new WorkbookChange(this);
    }

    /// <summary>Takes back the most recent operation. Returns null when there is none.</summary>
    public HistoryReplay? Undo() => Replay(_undo, _redo, undo: true);

    /// <summary>Repeats the most recently undone operation. Returns null when there is none.</summary>
    public HistoryReplay? Redo() => Replay(_redo, _undo, undo: false);

    /// <summary>Records that a revision reached its file. Without an argument it is the current one.</summary>
    /// <remarks>
    /// Pass the revision that was captured when the write started. Edits made while the write was running then stay
    /// marked as modified.
    /// </remarks>
    public void MarkSaved(long? revision = null)
    {
        bool wasModified = IsModified;
        long saved = revision ?? Revision;
        if (saved == SavedRevision)
            return;

        SavedRevision = saved;
        RaiseChanged(wasModified);
    }

    /// <summary>Forgets all operations and treats the current contents as saved. For new and opened workbooks.</summary>
    public void Reset()
    {
        bool wasModified = IsModified;
        _undo.Clear();
        _redo.Clear();
        RetainedCells = 0;
        SavedRevision = Revision;
        RaiseChanged(wasModified);
    }

    internal void Enter(string label, object? mergeKey = null)
    {
        if (_depth++ > 0)
            return;

        _label = label;
        _mergeKey = mergeKey;
        _discard = false;
        OpenSelectionBefore = null;
        OpenSelectionAfter = null;
    }

    internal void Exit()
    {
        if (--_depth > 0)
            return;

        _depth = 0;
        Complete();
    }

    internal void DiscardOpenChange() => _discard = true;

    /// <summary>Notes an event to raise when the outermost change ends.</summary>
    internal void Raise(SheetModel sheet, SheetEvents events)
    {
        ref var pending = ref CollectionsMarshal.GetValueRefOrAddDefault(_events, sheet, out _);
        pending |= events;
    }

    internal void Raise(WorkbookEvents events) => _workbookEvents |= events;

    internal void RecordCell(SheetModel sheet, CellPosition position)
    {
        if (_workbook is null)
            return;

        ref var before = ref CollectionsMarshal.GetValueRefOrAddDefault(Journal(sheet).Cells, position, out bool known);
        if (!known)
            before = sheet.CaptureCell(position);
    }

    internal void RecordAspect(SheetModel sheet, SheetAspects aspect)
    {
        if (_workbook is null)
            return;

        var aspects = Journal(sheet).Aspects;
        if (!aspects.ContainsKey(aspect))
            aspects[aspect] = sheet.CaptureAspect(aspect);
    }

    internal void RecordColumnWidth(SheetModel sheet, int column)
    {
        if (_workbook is not null)
            Journal(sheet).ColumnWidths.TryAdd(column, sheet.GetColumnWidth(column));
    }

    internal void RecordRowHeight(SheetModel sheet, int row)
    {
        if (_workbook is not null)
            Journal(sheet).RowHeights.TryAdd(row, sheet.GetRowHeight(row));
    }

    internal void RecordStructure() => _structureBefore ??= _workbook?.CaptureStructure();

    private SheetJournal Journal(SheetModel sheet)
    {
        if (_lastJournal is not null && ReferenceEquals(_lastJournal.Sheet, sheet))
            return _lastJournal;

        foreach (var journal in _journals)
        {
            if (ReferenceEquals(journal.Sheet, sheet))
                return _lastJournal = journal;
        }

        _journals.Add(_lastJournal = new SheetJournal(sheet));
        return _lastJournal;
    }

    private void Complete()
    {
        bool wasModified = IsModified;
        HistoryEntry? entry = null;
        try
        {
            if (_workbook is not null)
                entry = CollectEntry();
            if (entry is not null && _discard)
            {
                Apply(entry, undo: true);
                entry = null;
            }
        }
        finally
        {
            _journals.Clear();
            _lastJournal = null;
            _structureBefore = null;
        }

        if (entry is not null)
            Push(entry);

        var (events, workbookEvents) = TakeEvents();
        if (entry is not null)
            workbookEvents |= WorkbookEvents.Contents;
        RaiseEvents(events, workbookEvents);
        if (entry is not null)
            RaiseChanged(wasModified);
    }

    private HistoryEntry? CollectEntry()
    {
        var sheets = new List<SheetDelta>(_journals.Count);
        foreach (var journal in _journals)
        {
            if (journal.ToDelta() is { } delta)
                sheets.Add(delta);
        }

        var structureAfter = _structureBefore is null ? null : _workbook!.CaptureStructure();
        bool structureChanged = structureAfter is not null && !structureAfter.Equals(_structureBefore);
        if (sheets.Count == 0 && !structureChanged)
            return null;

        return new HistoryEntry(_label, _mergeKey, sheets,
            structureChanged ? _structureBefore : null,
            structureChanged ? structureAfter : null,
            OpenSelectionBefore, OpenSelectionAfter);
    }

    private void Push(HistoryEntry entry)
    {
        bool mergeable = entry.MergeKey is not null && _redo.Count == 0 && _undo.Count > 0
            && Equals(_undo[^1].MergeKey, entry.MergeKey) && _undo[^1].RevisionAfter != SavedRevision
            && entry.StructureAfter is null && _undo[^1].StructureAfter is null;
        foreach (var undone in _redo)
            RetainedCells -= undone.Cells;
        _redo.Clear();

        if (mergeable)
        {
            var previous = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            RetainedCells -= previous.Cells;
            if (HistoryEntry.Merge(previous, entry) is not { } merged)
            {
                // The gesture ended where it started.
                Revision = previous.RevisionBefore;
                return;
            }

            entry = merged;
            entry.RevisionBefore = previous.RevisionBefore;
        }
        else
        {
            entry.RevisionBefore = Revision;
        }

        entry.RevisionAfter = ++_lastRevision;
        Revision = entry.RevisionAfter;
        _undo.Add(entry);
        RetainedCells += entry.Cells;
        Trim();
    }

    private void Trim()
    {
        int dropped = 0;
        while (_undo.Count - dropped > 1
            && (_undo.Count - dropped > MaximumOperations || RetainedCells > MaximumCells))
        {
            RetainedCells -= _undo[dropped++].Cells;
        }

        _undo.RemoveRange(0, dropped);
    }

    private HistoryReplay? Replay(List<HistoryEntry> from, List<HistoryEntry> to, bool undo)
    {
        if (_depth > 0)
            throw new InvalidOperationException("Finish the change in progress before undoing or redoing.");
        if (_workbook is null || from.Count == 0)
            return null;

        bool wasModified = IsModified;
        var entry = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(entry);
        Apply(entry, undo);
        Revision = undo ? entry.RevisionBefore : entry.RevisionAfter;

        var selection = (undo ? entry.SelectionBefore : entry.SelectionAfter) ?? AffectedSelection(entry);
        if (selection is not null && _workbook.SelectQuietly(selection.WorksheetId))
            _workbookEvents |= WorkbookEvents.Selection;

        var (events, workbookEvents) = TakeEvents();
        RaiseEvents(events, workbookEvents | WorkbookEvents.Contents);
        RaiseChanged(wasModified);
        return new HistoryReplay(entry.Label, selection is not null && _workbook.Contains(selection.WorksheetId) ? selection : null);
    }

    private void Apply(HistoryEntry entry, bool undo)
    {
        if ((undo ? entry.StructureBefore : entry.StructureAfter) is { } structure)
            _workbookEvents |= _workbook!.RestoreStructure(structure);
        foreach (var delta in entry.Sheets)
            Raise(delta.Sheet, delta.Apply(undo));
    }

    /// <summary>For an operation that recorded no selection, the worksheet and the area it touched.</summary>
    private WorksheetSelection? AffectedSelection(HistoryEntry entry)
    {
        foreach (var delta in entry.Sheets)
        {
            if (_workbook!.FindId(delta.Sheet) is not { } id)
                continue;
            if (delta.Cells.Length == 0)
                return new WorksheetSelection(id, null);

            int top = int.MaxValue, left = int.MaxValue, bottom = 0, right = 0;
            foreach (var cell in delta.Cells)
            {
                top = Math.Min(top, cell.Position.Row);
                left = Math.Min(left, cell.Position.Column);
                bottom = Math.Max(bottom, cell.Position.Row);
                right = Math.Max(right, cell.Position.Column);
            }

            return new WorksheetSelection(id, new CellPosition(bottom, right), new CellPosition(top, left));
        }

        return null;
    }

    private (KeyValuePair<SheetModel, SheetEvents>[] Sheets, WorkbookEvents Workbook) TakeEvents()
    {
        var taken = (_events.ToArray(), _workbookEvents);
        _events.Clear();
        _workbookEvents = WorkbookEvents.None;
        return taken;
    }

    private void RaiseEvents(KeyValuePair<SheetModel, SheetEvents>[] sheets, WorkbookEvents workbookEvents)
    {
        // Formulas refer to other worksheets by name, so adding, renaming or removing one affects all of them.
        if (workbookEvents.HasFlag(WorkbookEvents.Structure))
            _workbook?.RecalculateAll();
        else
            _workbook?.RecalculateDependents(sheets.Where(s => s.Value.HasFlag(SheetEvents.Values)).Select(s => s.Key).ToArray());

        foreach (var (sheet, events) in sheets)
        {
            sheet.RaiseEvents(events);
            if (events.HasFlag(SheetEvents.Cells))
                workbookEvents |= WorkbookEvents.Contents;
        }

        _workbook?.RaiseEvents(workbookEvents);
    }

    private void RaiseChanged(bool wasModified)
    {
        Changed?.Invoke(this, EventArgs.Empty);
        if (wasModified != IsModified)
            _workbook?.RaiseModifiedChanged();
    }
}

/// <summary>The parts of a sheet, other than cells and sizes, that are recorded as a whole.</summary>
[Flags]
internal enum SheetAspects
{
    None = 0,
    Merges = 1,
    ConditionalFormats = 2,
    DataValidations = 4,
    RowVisibility = 8,
    ColumnVisibility = 16,
    Outlines = 32,
    AutoFilter = 64,
    View = 128,
}

/// <summary>Sheet events waiting for the change that caused them to end.</summary>
[Flags]
internal enum SheetEvents
{
    None = 0,
    Cells = 1,

    /// <summary>A value may differ, so formulas on other sheets have to be calculated again.</summary>
    Values = 2,
    ConditionalFormats = 4,
    DataValidations = 8,
    RowVisibility = 16,
    ColumnVisibility = 32,
    Outlines = 64,
    AutoFilter = 128,
    Split = 256,
    Sizes = 512,
}

[Flags]
internal enum WorkbookEvents
{
    None = 0,
    Structure = 1,
    Contents = 2,
    Selection = 4,
}

/// <summary>What the model stores for one cell. Both parts are null for a cell that was never written.</summary>
internal readonly record struct CellSnapshot(CellContent? Content, string? Text);

internal readonly record struct CellChange(CellPosition Position, CellSnapshot Before, CellSnapshot After);

internal readonly record struct SizeChange(int Index, double? Before, double? After);

internal readonly record struct AspectChange(SheetAspects Aspect, object? Before, object? After);

/// <summary>The state one open change found before it wrote to a sheet.</summary>
internal sealed class SheetJournal(SheetModel sheet)
{
    public SheetModel Sheet { get; } = sheet;
    public Dictionary<CellPosition, CellSnapshot> Cells { get; } = [];
    public Dictionary<int, double?> ColumnWidths { get; } = [];
    public Dictionary<int, double?> RowHeights { get; } = [];
    public Dictionary<SheetAspects, object?> Aspects { get; } = [];

    /// <summary>Keeps what really differs now, or returns null when nothing does.</summary>
    public SheetDelta? ToDelta()
    {
        var cells = new List<CellChange>(Cells.Count);
        foreach (var (position, before) in Cells)
        {
            var after = Sheet.CaptureCell(position);
            if (!Sheet.IsSameCell(position, before, after))
                cells.Add(new CellChange(position, before, after));
        }

        var aspects = new List<AspectChange>(Aspects.Count);
        foreach (var (aspect, before) in Aspects)
        {
            var after = Sheet.CaptureAspect(aspect);
            if (!SheetModel.IsSameAspect(aspect, before, after))
                aspects.Add(new AspectChange(aspect, before, after));
        }

        var delta = new SheetDelta(Sheet, [.. cells],
            Sizes(ColumnWidths, Sheet.GetColumnWidth), Sizes(RowHeights, Sheet.GetRowHeight), [.. aspects]);
        return delta.IsEmpty ? null : delta;
    }

    private static SizeChange[] Sizes(Dictionary<int, double?> before, Func<int, double?> current) =>
        [.. before.Select(s => new SizeChange(s.Key, s.Value, current(s.Key))).Where(s => s.Before != s.After)];
}

/// <summary>One operation's effect on one sheet.</summary>
internal sealed class SheetDelta(SheetModel sheet, CellChange[] cells, SizeChange[] columnWidths, SizeChange[] rowHeights, AspectChange[] aspects)
{
    public SheetModel Sheet { get; } = sheet;
    public CellChange[] Cells { get; } = cells;
    public SizeChange[] ColumnWidths { get; } = columnWidths;
    public SizeChange[] RowHeights { get; } = rowHeights;
    public AspectChange[] Aspects { get; } = aspects;

    public bool IsEmpty => Cells.Length == 0 && ColumnWidths.Length == 0 && RowHeights.Length == 0 && Aspects.Length == 0;

    public SheetEvents Apply(bool undo)
    {
        var events = SheetEvents.None;
        foreach (var cell in Cells)
            Sheet.RestoreCell(cell.Position, undo ? cell.Before : cell.After);
        if (Cells.Length > 0)
            events |= SheetEvents.Cells | SheetEvents.Values;

        foreach (var width in ColumnWidths)
            Sheet.RestoreColumnWidth(width.Index, undo ? width.Before : width.After);
        foreach (var height in RowHeights)
            Sheet.RestoreRowHeight(height.Index, undo ? height.Before : height.After);
        if (ColumnWidths.Length > 0 || RowHeights.Length > 0)
            events |= SheetEvents.Cells | SheetEvents.Sizes;

        foreach (var aspect in Aspects)
            events |= Sheet.RestoreAspect(aspect.Aspect, undo ? aspect.Before : aspect.After);
        return events;
    }

    /// <summary>Combines two consecutive effects on the same sheet into one, without what cancelled out.</summary>
    public static SheetDelta Merge(SheetDelta first, SheetDelta second)
    {
        var sheet = first.Sheet;
        return new SheetDelta(sheet,
            [.. Join(first.Cells, second.Cells, c => c.Position, (a, b) => a with { After = b.After })
                .Where(c => !sheet.IsSameCell(c.Position, c.Before, c.After))],
            [.. Join(first.ColumnWidths, second.ColumnWidths, s => s.Index, (a, b) => a with { After = b.After }).Where(s => s.Before != s.After)],
            [.. Join(first.RowHeights, second.RowHeights, s => s.Index, (a, b) => a with { After = b.After }).Where(s => s.Before != s.After)],
            [.. Join(first.Aspects, second.Aspects, a => a.Aspect, (a, b) => a with { After = b.After })
                .Where(a => !SheetModel.IsSameAspect(a.Aspect, a.Before, a.After))]);
    }

    private static IEnumerable<T> Join<T, TKey>(T[] first, T[] second, Func<T, TKey> key, Func<T, T, T> combine) where TKey : notnull
    {
        var joined = first.ToDictionary(key);
        foreach (var item in second)
            joined[key(item)] = joined.TryGetValue(key(item), out var earlier) ? combine(earlier, item) : item;
        return joined.Values;
    }
}

/// <summary>One undoable operation.</summary>
internal sealed class HistoryEntry
{
    public HistoryEntry(string label, object? mergeKey, IReadOnlyList<SheetDelta> sheets,
        WorkbookStructure? structureBefore, WorkbookStructure? structureAfter,
        WorksheetSelection? selectionBefore, WorksheetSelection? selectionAfter)
    {
        Label = label;
        MergeKey = mergeKey;
        Sheets = sheets;
        StructureBefore = structureBefore;
        StructureAfter = structureAfter;
        SelectionBefore = selectionBefore;
        SelectionAfter = selectionAfter;
        Cells = 1 + sheets.Sum(s => (long)s.Cells.Length)
            + WorkbookStructure.CellsHeldOnlyByHistory(structureBefore, structureAfter);
    }

    public string Label { get; }
    public object? MergeKey { get; }
    public IReadOnlyList<SheetDelta> Sheets { get; }
    public WorkbookStructure? StructureBefore { get; }
    public WorkbookStructure? StructureAfter { get; }
    public WorksheetSelection? SelectionBefore { get; }
    public WorksheetSelection? SelectionAfter { get; }
    public long RevisionBefore { get; set; }
    public long RevisionAfter { get; set; }

    /// <summary>The weight of this entry against the history limit.</summary>
    public long Cells { get; }

    public static HistoryEntry? Merge(HistoryEntry first, HistoryEntry second)
    {
        var sheets = first.Sheets.ToList();
        foreach (var delta in second.Sheets)
        {
            int index = sheets.FindIndex(s => ReferenceEquals(s.Sheet, delta.Sheet));
            if (index < 0)
                sheets.Add(delta);
            else
                sheets[index] = SheetDelta.Merge(sheets[index], delta);
        }

        sheets.RemoveAll(s => s.IsEmpty);
        return sheets.Count == 0 ? null : new HistoryEntry(first.Label, first.MergeKey, sheets, null, null,
            first.SelectionBefore, second.SelectionAfter ?? first.SelectionAfter);
    }
}

/// <summary>The worksheets of a workbook in order, with the names they had, and which one was shown.</summary>
internal sealed record WorkbookStructure(WorksheetModel[] Sheets, string[] Names, string SelectedId)
{
    public bool Equals(WorkbookStructure? other) =>
        other is not null && Sheets.SequenceEqual(other.Sheets) && Names.SequenceEqual(other.Names, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Sheets.Length, Names.Length);

    /// <summary>The populated cells of worksheets that one side has and the other lacks.</summary>
    public static long CellsHeldOnlyByHistory(WorkbookStructure? before, WorkbookStructure? after)
    {
        if (before is null || after is null)
            return 0;
        return before.Sheets.Except(after.Sheets).Concat(after.Sheets.Except(before.Sheets))
            .Sum(s => (long)s.Sheet.PopulatedPositions.Count());
    }
}
