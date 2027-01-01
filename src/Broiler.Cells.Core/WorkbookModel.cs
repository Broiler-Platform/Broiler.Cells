namespace Broiler.Cells.Core;

/// <summary>An editable workbook whose sheets retain their own grid and import metadata.</summary>
public sealed class WorkbookModel
{
    private readonly List<WorksheetModel> _sheets = [];
    public IReadOnlyList<WorksheetModel> Sheets => _sheets;
    public int SelectedIndex { get; private set; }
    public WorksheetModel SelectedSheet => _sheets[SelectedIndex];

    /// <summary>Raised once per operation that changed any cell, rule, size, style or worksheet.</summary>
    public event EventHandler? Changed;
    public event EventHandler? SelectionChanged;
    public event EventHandler? StructureChanged;

    /// <summary>Raised when <see cref="IsModified"/> becomes true or false.</summary>
    public event EventHandler? ModifiedChanged;

    public WorkbookModel(SheetModel initial, string name = "Sheet1")
    {
        History = new WorkbookHistory(this);
        AddCore(initial, name);
    }

    /// <summary>The operations that can be undone and redone, and the revision that was last saved.</summary>
    public WorkbookHistory History { get; }

    /// <summary>
    /// Whether anything that belongs to the document differs from the last save. Selecting, scrolling and
    /// recalculating do not count.
    /// </summary>
    public bool IsModified => History.IsModified;

    /// <summary>Starts one undoable operation that may span several worksheets. Dispose the result to end it.</summary>
    public WorkbookChange BeginChange(string label, object? mergeKey = null) => History.Begin(label, mergeKey);

    private WorksheetModel AddCore(SheetModel sheet, string name)
    {
        ValidateName(name, null);
        if (_sheets.Any(s => ReferenceEquals(s.Sheet, sheet)))
            throw new ArgumentException("The same grid cannot be added twice.");
        if (sheet.Workbook is not null && sheet.Workbook != this)
            throw new ArgumentException("The sheet already belongs to a workbook.");
        var entry = new WorksheetModel(name.Trim(), sheet);
        _sheets.Add(entry);
        sheet.Workbook = this;
        return entry;
    }

    /// <summary>Calculates the worksheets that may refer to one of the changed sheets.</summary>
    internal void RecalculateDependents(IReadOnlyCollection<SheetModel> changed)
    {
        foreach (var entry in _sheets)
        {
            if (changed.Any(sheet => !ReferenceEquals(sheet, entry.Sheet)))
                entry.Sheet.Recalculate();
        }
    }

    internal void RecalculateAll()
    {
        foreach (var entry in _sheets)
            entry.Sheet.Recalculate();
    }

    internal void RaiseEvents(WorkbookEvents events)
    {
        if (events.HasFlag(WorkbookEvents.Structure)) StructureChanged?.Invoke(this, EventArgs.Empty);
        if (events.HasFlag(WorkbookEvents.Contents)) Changed?.Invoke(this, EventArgs.Empty);
        if (events.HasFlag(WorkbookEvents.Selection)) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void RaiseModifiedChanged() => ModifiedChanged?.Invoke(this, EventArgs.Empty);

    internal bool Contains(string worksheetId) => _sheets.Exists(s => s.Id == worksheetId);

    internal string? FindId(SheetModel sheet) => _sheets.Find(s => ReferenceEquals(s.Sheet, sheet))?.Id;

    /// <summary>Selects a worksheet without raising an event. Returns whether the selection moved.</summary>
    internal bool SelectQuietly(string worksheetId)
    {
        int index = _sheets.FindIndex(s => s.Id == worksheetId);
        if (index < 0 || index == SelectedIndex)
            return false;
        SelectedIndex = index;
        return true;
    }

    internal WorkbookStructure CaptureStructure() => new([.. _sheets], [.. _sheets.Select(s => s.Name)], SelectedSheet.Id);

    /// <summary>
    /// Puts worksheets back with the identity, order and names they had. A worksheet keeps its model while it is only
    /// in the history, so its contents return with it.
    /// </summary>
    internal WorkbookEvents RestoreStructure(WorkbookStructure structure)
    {
        var shown = SelectedSheet;
        foreach (var removed in _sheets.Except(structure.Sheets))
            removed.Sheet.Workbook = null;
        _sheets.Clear();
        for (int i = 0; i < structure.Sheets.Length; i++)
        {
            structure.Sheets[i].Name = structure.Names[i];
            structure.Sheets[i].Sheet.Workbook = this;
            _sheets.Add(structure.Sheets[i]);
        }

        SelectedIndex = Math.Max(0, _sheets.FindIndex(s => s.Id == structure.SelectedId));
        return WorkbookEvents.Structure | (shown == SelectedSheet ? WorkbookEvents.None : WorkbookEvents.Selection);
    }

    public bool TryGetSheet(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SheetModel? sheet)
    {
        var ws = _sheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        sheet = ws?.Sheet;
        return sheet is not null;
    }

    public void Select(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _sheets.Count);
        if (SelectedIndex == index) return;
        SelectedIndex = index;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public WorksheetModel Add(string? name = null, SheetModel? sheet = null)
    {
        if (name is null)
        {
            int number = 1;
            do { name = "Sheet" + number++; } while (_sheets.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)));
        }
        WorksheetModel added;
        using (BeginStructureChange("Add worksheet"))
        {
            added = AddCore(sheet ?? new SheetModel(), name);
            SelectQuietly(added.Id);
            History.Raise(WorkbookEvents.Structure | WorkbookEvents.Selection);
        }

        return added;
    }

    private WorkbookChange BeginStructureChange(string label)
    {
        var change = History.Begin(label);
        History.RecordStructure();
        return change;
    }

    public void Rename(int index, string name)
    {
        var sheet = _sheets[index];
        ValidateName(name, sheet);
        using (BeginStructureChange("Rename worksheet"))
        {
            sheet.Name = name.Trim();
            History.Raise(WorkbookEvents.Structure);
        }
    }

    public void Remove(int index)
    {
        if (_sheets.Count == 1) throw new InvalidOperationException("A workbook must retain at least one worksheet.");
        var removed = _sheets[index];
        var selected = SelectedSheet;
        using (BeginStructureChange("Remove worksheet"))
        {
            removed.Sheet.Workbook = null;
            _sheets.RemoveAt(index);
            SelectedIndex = removed == selected ? Math.Min(index, _sheets.Count - 1) : _sheets.IndexOf(selected);
            History.Raise(WorkbookEvents.Structure | WorkbookEvents.Selection);
        }
    }

    private void ValidateName(string name, WorksheetModel? except)
    {
        ArgumentNullException.ThrowIfNull(name);
        string trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 31 || trimmed.IndexOfAny("[]:*?/\\".ToCharArray()) >= 0
            || trimmed.StartsWith('\'') || trimmed.EndsWith('\'') || trimmed.Any(char.IsControl))
            throw new ArgumentException("Worksheet names must have 1–31 characters and cannot contain []:*?/\\ or begin/end with an apostrophe.");
        if (_sheets.Any(s => s != except && string.Equals(s.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A worksheet with that name already exists.");
    }
}

public sealed class WorksheetModel
{
    internal WorksheetModel(string name, SheetModel sheet) { Name = name; Sheet = sheet; }
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Name { get; internal set; }
    public SheetModel Sheet { get; }
}
