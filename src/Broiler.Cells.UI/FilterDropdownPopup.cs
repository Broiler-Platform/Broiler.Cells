using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Edit.Standard;

namespace Broiler.Cells.UI;

/// <summary>Sorts and filters by one column of an AutoFilter, next to that column's header button.</summary>
public sealed class FilterDropdownPopup : CellsPanel
{
    public const double PopupWidth = 260;

    /// <summary>The least height at which the heading, the search field and the actions are all in view.</summary>
    public const double PopupHeight = 150;

    private readonly CheckList _list = new("Values to show");
    private readonly CheckList _all = new("All listed values");
    private readonly CheckList.Item _allItem = new("(Select all)");
    private readonly StandardButton _sortAscending, _sortDescending, _clear;
    private readonly List<(CheckList.Item Item, string Value, bool IsBlank)> _values = [];
    private BRect _anchor;

    public FilterDropdownPopup() : base("Filter", PopupWidth, labelWidth: 0)
    {
        SearchEdit = PanelControls.Edit("Search values", "Show only values that contain this text");
        OkButton = PanelControls.Button("OK", "Show the checked values (Enter)", Apply, "Apply filter", isPrimary: true);
        CancelButton = PanelControls.Button("Cancel", "Close without changes (Esc)", Hide, "Cancel filter");
        _sortAscending = PanelControls.Button("Sort A to Z", "Sort the filtered range by this column", () => Sort(ascending: true));
        _sortDescending = PanelControls.Button("Sort Z to A", "Sort the filtered range by this column, backwards", () => Sort(ascending: false));
        _clear = PanelControls.Button("Clear filter", "Show all values of this column again", ClearColumn);

        Rows.Add(null, new PanelItem(SearchEdit));
        Rows.Add(null, new PanelItem(_all), new PanelItem(_clear, 84));
        Rows.Add(null, new PanelItem(_list));
        Rows.Add(null, new PanelItem(_sortAscending), new PanelItem(_sortDescending));
        AddAction(OkButton, 90);
        AddAction(CancelButton, 90, atEnd: true);

        SearchEdit.TextChanged += (_, _) => ShowMatches();
        SearchEdit.Submitted += (_, _) => Apply();
        _all.Show([_allItem]);
        _all.Changed += () =>
        {
            foreach (var item in _list.Items)
                item.IsChecked = _allItem.IsChecked;
            UpdateActions();
        };
        _list.Changed += UpdateActions;
    }

    public bool IsPopupVisible => IsPanelVisible;
    public int Column { get; private set; } = -1;
    public SheetModel? Sheet => TargetSheet;
    public StandardEdit SearchEdit { get; }
    public StandardButton OkButton { get; }
    public StandardButton CancelButton { get; }
    public StandardButton ClearButton => _clear;

    /// <summary>The values in the list, with whether each is checked.</summary>
    public IReadOnlyList<(string Text, bool IsChecked)> ListedValues => [.. _list.Items.Select(i => (i.Text, i.IsChecked))];

    public event Action<int, bool>? SortRequested;
    public event Action<int>? ClearFilterRequested;
    public event Action<int, IReadOnlyList<string>, bool>? FilterApplied;
    public event Action? Closed;

    private protected override UiElement InitialFocus => SearchEdit;

    public void Show(SheetModel sheet, int column, BRect anchorRect)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        Column = column;
        _anchor = anchorRect;

        _values.Clear();
        var filter = sheet.AutoFilter?.GetColumn(column);
        var chosen = filter is null ? null : new HashSet<string>(filter.Values, StringComparer.OrdinalIgnoreCase);
        var distinct = sheet.GetDistinctColumnValues(column, out bool hasBlanks);
        foreach (string value in distinct)
            _values.Add((new CheckList.Item(value) { IsChecked = chosen is null || chosen.Count == 0 || chosen.Contains(value) }, value, false));
        if (hasBlanks)
            _values.Add((new CheckList.Item("(Blanks)") { IsChecked = filter?.IncludeBlanks ?? true }, string.Empty, true));

        SearchEdit.Text = string.Empty;
        ShowMatches();
        _clear.IsEnabled = filter is not null;
        string header = sheet.AutoFilter is { } auto ? sheet[auto.Range.StartRow, column] : string.Empty;
        Open(sheet, "Filter " + (string.IsNullOrWhiteSpace(header) ? "column " + CellAddress.ColumnToLetters(column) : header));
    }

    private void ShowMatches()
    {
        string search = SearchEdit.Text.Trim();
        _list.Show([.. _values.Select(v => v.Item).Where(i => search.Length == 0 || i.Text.Contains(search, StringComparison.OrdinalIgnoreCase))]);
        UpdateActions();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private void UpdateActions()
    {
        _allItem.IsChecked = _list.Items.Count > 0 && _list.Items.All(i => i.IsChecked);
        _all.Invalidate(UiInvalidationKind.Render | UiInvalidationKind.Semantic);
        if (_list.Items.Any(i => i.IsChecked))
            ClearError();
    }

    /// <summary>
    /// The values the filter would keep. A search narrows the choice: only checked values that it lists count, so
    /// searching for one value and pressing Enter shows that value.
    /// </summary>
    private (List<string> Values, bool IncludeBlanks) GetChoice()
    {
        var listed = _list.Items.ToHashSet();
        var chosen = _values.Where(v => v.Item.IsChecked && listed.Contains(v.Item)).ToList();
        return ([.. chosen.Where(v => !v.IsBlank).Select(v => v.Value)], chosen.Exists(v => v.IsBlank));
    }

    public void Apply()
    {
        if (!CheckTarget())
            return;

        var (values, includeBlanks) = GetChoice();
        if (values.Count == 0 && !includeBlanks)
        {
            ShowError(_list.Items.Count == 0 ? "No value contains this text." : "Check at least one value to show.", SearchEdit);
            return;
        }

        // With everything checked there is nothing to filter, and new values should not be hidden later.
        if (_values.TrueForAll(v => v.Item.IsChecked) && _list.Items.Count == _values.Count)
            Change("Clear filter", () => TargetSheet!.ClearFilter(Column));
        else
            Change("Filter", () => TargetSheet!.ApplyFilter(Column, values, includeBlanks));
        FilterApplied?.Invoke(Column, values, includeBlanks);
        Hide();
    }

    private void Sort(bool ascending)
    {
        if (!CheckTarget())
            return;

        try
        {
            Change("Sort", () => TableSortEngine.QuickSort(TargetSheet!, TargetSheet!.AutoFilter?.Range, Column, ascending));
        }
        catch (InvalidOperationException error)
        {
            ShowError(error.Message, null);
            return;
        }

        SortRequested?.Invoke(Column, ascending);
        Hide();
    }

    private void ClearColumn()
    {
        if (!CheckTarget())
            return;

        Change("Clear filter", () => TargetSheet!.ClearFilter(Column));
        ClearFilterRequested?.Invoke(Column);
        Hide();
    }

    private protected override object CaptureState() => string.Join('\n', _values.Select(v => v.Item.IsChecked ? '1' : '0'));
    private protected override void Submit() => Apply();
    private protected override void OnClosed() => Closed?.Invoke();

    /// <summary>
    /// Places the popup below or above its column, whichever has more room, and makes it only as high as fits there.
    /// </summary>
    public BRect ComputeDesiredBounds(double viewWidth, double viewHeight)
    {
        if (!IsPanelVisible)
            return BRect.Empty;

        return Place(new BRect(0, 0, viewWidth, viewHeight));
    }

    internal BRect Place(BRect area)
    {
        double width = Math.Min(PopupWidth, area.Width);

        // The list gives up lines before the popup has to scroll as a whole.
        double room = Math.Max(area.Bottom - _anchor.Bottom, _anchor.Top - area.Top) - 2;
        _list.FitInto(room - (GetNaturalHeight(width) - _list.DesiredSize.Height));
        return AnchoredPlacement.Place(_anchor, new BSize(width, GetNaturalHeight(width)), area, PopupHeight);
    }

    /// <summary>Follows the column header when the sheet scrolled or the window changed its size.</summary>
    internal void MoveTo(BRect anchor) => _anchor = anchor;
}

/// <summary>Places popups that belong to a control or cell.</summary>
internal static class AnchoredPlacement
{
    private const double Gap = 2;

    /// <summary>
    /// Returns bounds next to the anchor that lie completely inside the area. The popup goes below if it fits there,
    /// otherwise to the side with more room, and is shortened to that room. When even <paramref name="minimumHeight"/>
    /// does not fit, it covers the anchor rather than leaving the area.
    /// </summary>
    public static BRect Place(BRect anchor, BSize size, BRect area, double minimumHeight)
    {
        double width = Math.Min(size.Width, area.Width);
        double x = Math.Clamp(anchor.Left, area.Left, Math.Max(area.Left, area.Right - width));
        double below = area.Bottom - anchor.Bottom - Gap;
        double above = anchor.Top - Gap - area.Top;
        bool isBelow = size.Height <= below || below >= above;
        double height = Math.Min(size.Height, Math.Max(isBelow ? below : above, Math.Min(minimumHeight, area.Height)));
        double y = isBelow ? anchor.Bottom + Gap : anchor.Top - Gap - height;
        return new BRect(x, Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - height)), width, height);
    }
}
