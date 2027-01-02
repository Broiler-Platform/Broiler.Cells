using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.CheckBox.Standard;

namespace Broiler.Cells.UI;

/// <summary>Sorts a range by up to four columns.</summary>
public sealed class SortDialog : CellsPanel
{
    public const double DialogWidth = 440;
    private const int MaxLevels = 4;

    // All four lines exist from the start, so that a list keeps its place and the focus when levels come and go.
    private readonly ChoiceList<bool>[] _orders = new ChoiceList<bool>[MaxLevels];
    private readonly ChoiceList<int>[] _columns = new ChoiceList<int>[MaxLevels];
    private readonly PanelRow[] _rows = new PanelRow[MaxLevels];
    private readonly ColumnSlot[] _slots = new ColumnSlot[MaxLevels];
    private readonly StandardCheckBox _headersBox = PanelControls.CheckBox("My data has headers", "Keep the first row in place and use it to name the columns");
    private readonly StandardButton _addLevel, _deleteLevel;
    private readonly List<SortLevelItem> _levels = [];

    public SortDialog() : base("Sort", DialogWidth, labelWidth: 64)
    {
        _addLevel = PanelControls.Button("Add level", "Sort equal rows by another column", AddLevel, "Add sort level");
        _deleteLevel = PanelControls.Button("Delete level", "Remove the last sort level", DeleteLevel, "Delete last sort level");
        SortButton = PanelControls.Button("Sort", "Sort the range (Enter)", ApplySort, isPrimary: true);
        CancelButton = PanelControls.Button("Cancel", "Close without sorting (Esc)", Hide);

        Rows.Add(null, new PanelItem(_headersBox, 190), new PanelItem(_addLevel, 90), new PanelItem(_deleteLevel, 100));
        for (int i = 0; i < MaxLevels; i++)
        {
            int level = i;
            _orders[i] = new ChoiceList<bool>($"Order of level {i + 1}", "Sort order", [(true, "A to Z, 0 to 9"), (false, "Z to A, 9 to 0")]);
            _orders[i].Chosen += ascending => _levels[level].Ascending = ascending;
            _slots[i] = new ColumnSlot();
            _rows[i] = Rows.Add(i == 0 ? "Sort by" : "Then by", new PanelItem(_slots[i], Arrange: _slots[i].Arrange), new PanelItem(_orders[i].Element, 150, _orders[i].Arrange));
        }

        AddAction(SortButton, 90);
        AddAction(CancelButton, 90, atEnd: true);
        _headersBox.IsChecked = true;
        _headersBox.CheckStateChanged += (_, _) => RefreshColumns();
    }

    public CellRangeAddress CurrentRange { get; private set; }
    public bool HasHeaders => _headersBox.IsChecked == true;
    public IReadOnlyList<SortLevelItem> Levels => _levels;
    public StandardButton SortButton { get; }
    public StandardButton CancelButton { get; }
    public StandardButton AddLevelButton => _addLevel;
    public StandardButton DeleteLevelButton => _deleteLevel;
    public StandardCheckBox HeadersBox => _headersBox;

    /// <summary>The column list of a sort level.</summary>
    public ChoiceList<int> ColumnList(int level) => _columns[level];

    /// <summary>The order list of a sort level.</summary>
    public ChoiceList<bool> OrderList(int level) => _orders[level];

    public event Action? SortApplied;
    public event Action? CloseRequested;

    private protected override UiElement InitialFocus => _columns[0].Element;

    public void Show(SheetModel sheet, CellRangeAddress range)
    {
        CurrentRange = range;
        _levels.Clear();
        _levels.Add(new SortLevelItem { ColumnIndex = range.Start.Column, Ascending = true });
        _headersBox.IsChecked = true;
        _sheet = sheet;
        RefreshColumns();
        Open(sheet, $"Sort {CellRanges.Describe(range)}");
    }

    private SheetModel? _sheet;

    private void AddLevel()
    {
        int columns = CurrentRange.EndCol - CurrentRange.StartCol + 1;
        if (_levels.Count >= Math.Min(MaxLevels, columns))
            return;

        int next = Enumerable.Range(CurrentRange.StartCol, columns).First(c => _levels.TrueForAll(l => l.ColumnIndex != c));
        _levels.Add(new SortLevelItem { ColumnIndex = next, Ascending = true });
        RefreshColumns();
        FocusField(_columns[_levels.Count - 1].Element);
    }

    private void DeleteLevel()
    {
        if (_levels.Count <= 1)
            return;

        _levels.RemoveAt(_levels.Count - 1);
        RefreshColumns();
    }

    /// <summary>Shows one line per level. The lists are made again because headers decide what the columns are called.</summary>
    private void RefreshColumns()
    {
        for (int i = 0; i < MaxLevels; i++)
        {
            bool used = i < _levels.Count;
            if (_columns[i] is null || used)
            {
                int level = i;
                bool hadFocus = _columns[i] is not null && Session?.FocusedElement == _columns[i].Element;
                _columns[i] = new ChoiceList<int>($"Column of level {i + 1}", "Column to sort by",
                    Enumerable.Range(CurrentRange.StartCol, CurrentRange.EndCol - CurrentRange.StartCol + 1).Take(MaxListedColumns).Select(c => (c, GetColumnTitle(c))));
                _columns[i].Chosen += column => _levels[level].ColumnIndex = column;
                _slots[i].Show(_columns[i]);
                if (hadFocus) _columns[i].Element.Focus();
            }

            _rows[i].Show(used);
            if (used)
            {
                _columns[i].Show(_levels[i].ColumnIndex);
                _orders[i].Show(_levels[i].Ascending);
            }
        }

        int columns = CurrentRange.EndCol - CurrentRange.StartCol + 1;
        _addLevel.IsEnabled = _levels.Count < Math.Min(MaxLevels, columns);
        _deleteLevel.IsEnabled = _levels.Count > 1;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    // The toolkit's list does not scroll. More columns than this cannot be shown in the smallest supported window.
    private const int MaxListedColumns = 24;

    private protected override object CaptureState() =>
        (HasHeaders, string.Join(',', _levels.Select(l => $"{l.ColumnIndex}{(l.Ascending ? '+' : '-')}")));

    private protected override void Submit() => ApplySort();
    private protected override void OnClosed() => CloseRequested?.Invoke();

    public void ApplySort()
    {
        if (!CheckTarget())
            return;

        try
        {
            var keys = _levels.Select(l => new SortKey(l.ColumnIndex, l.Ascending)).ToList();
            Change("Sort", () => TableSortEngine.SortRange(TargetSheet!, CurrentRange, keys, HasHeaders));
        }
        catch (InvalidOperationException error)
        {
            ShowError(error.Message, null);
            return;
        }

        SortApplied?.Invoke();
        Hide();
    }

    public string GetColumnTitle(int columnIndex)
    {
        string letters = CellAddress.ColumnToLetters(columnIndex);
        string header = HasHeaders && _sheet is not null && columnIndex < _sheet.ColumnCount && CurrentRange.StartRow < _sheet.RowCount
            ? _sheet[CurrentRange.StartRow, columnIndex] : string.Empty;
        return string.IsNullOrWhiteSpace(header) ? $"Column {letters}" : header.Length > 24 ? header[..22] + "…" : header;
    }

    /// <summary>Holds the current column list of one level.</summary>
    private sealed class ColumnSlot : UiElement
    {
        private ChoiceList<int>? _list;

        public void Show(ChoiceList<int> list)
        {
            if (_list is not null)
                RemoveChild(_list.Element);
            _list = list;
            AddChild(list.Element);
        }

        protected override BSize MeasureCore(BSize availableSize) => _list?.Element.Measure(availableSize) ?? default;
        protected override void ArrangeCore(BRect finalRect) => _list?.Arrange(finalRect);
    }

    public sealed class SortLevelItem
    {
        public int ColumnIndex { get; set; }
        public bool Ascending { get; set; } = true;
    }
}
