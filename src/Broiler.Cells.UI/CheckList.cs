using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Text;
using Broiler.Input.Mouse;
using Broiler.UI;

namespace Broiler.Cells.UI;

/// <summary>
/// A list of values that are switched on and off. It draws only the visible lines, so a column with thousands of
/// different values stays usable, and it is worked with the arrow keys and Space.
/// </summary>
internal sealed class CheckList : UiElement, IPanelFill
{
    private const double ItemHeight = 22;
    private const int MostVisibleItems = 7;
    private const int LeastVisibleItems = 3;
    private const double ScrollbarWidth = 8;

    private IReadOnlyList<Item> _items = [];
    private int _active;
    private int _first;
    private int _maximumVisibleItems = MostVisibleItems;

    public CheckList(string name)
    {
        AccessibleName = name;
        Focusable = true;
    }

    public sealed class Item(string text)
    {
        public string Text { get; } = text;
        public bool IsChecked { get; set; } = true;
    }

    public event Action? Changed;

    public IReadOnlyList<Item> Items => _items;
    public int ActiveIndex => _active;

    public void Show(IReadOnlyList<Item> items)
    {
        _items = items;
        _active = 0;
        _first = 0;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render | UiInvalidationKind.Semantic);
    }

    /// <summary>Shows as many lines as fit into the height, within reason.</summary>
    public void FitInto(double height)
    {
        int lines = Math.Clamp((int)((height - 2) / ItemHeight), LeastVisibleItems, MostVisibleItems);
        if (lines == _maximumVisibleItems)
            return;
        _maximumVisibleItems = lines;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private int VisibleCount => Math.Max(1, (int)((Bounds.Height - 2) / ItemHeight));
    private int LastFirst => Math.Max(0, _items.Count - VisibleCount);

    protected override BSize MeasureCore(BSize availableSize) =>
        new(availableSize.Width, Math.Clamp(_items.Count, 1, _maximumVisibleItems) * ItemHeight + 2);

    private BRect ItemBounds(int index) =>
        new(Bounds.X + 1, Bounds.Y + 1 + (index - _first) * ItemHeight, Math.Max(0, Bounds.Width - 2), ItemHeight);

    private void Toggle(int index)
    {
        if (index < 0 || index >= _items.Count)
            return;

        _items[index].IsChecked = !_items[index].IsChecked;
        Invalidate(UiInvalidationKind.Render | UiInvalidationKind.Semantic);
        Session?.AnnounceStatus(this, Describe(_items[index]));
        Changed?.Invoke();
    }

    private void Activate(int index)
    {
        if (_items.Count == 0)
            return;

        _active = Math.Clamp(index, 0, _items.Count - 1);
        if (_active < _first)
            _first = _active;
        else if (_active >= _first + VisibleCount)
            _first = _active - VisibleCount + 1;
        BringIntoView(ItemBounds(_active));
        Invalidate(UiInvalidationKind.Render | UiInvalidationKind.Semantic);
        Session?.AnnounceStatus(this, Describe(_items[_active]));
    }

    private static string Describe(Item item) => $"{item.Text}, {(item.IsChecked ? "checked" : "not checked")}";

    protected override bool OnInput(UiInputEvent input)
    {
        if (input.Kind == UiInputEventKind.PointerButton && input.MouseButton == MouseButton.Left
            && input.MouseButtonTransition == MouseButtonTransition.Down && Bounds.Contains(input.Position))
        {
            Focus();
            int index = _first + (int)((input.Position.Y - Bounds.Y - 1) / ItemHeight);
            if (index < _items.Count)
            {
                _active = index;
                Toggle(index);
            }

            return true;
        }

        if (input.Kind == UiInputEventKind.PointerWheel)
        {
            int next = Math.Clamp(_first - (int)Math.Round(input.WheelDeltaNotches * 3), 0, LastFirst);
            if (next == _first)
                return false; // At the end, the wheel scrolls the panel.
            _first = next;
            InvalidateRender();
            return true;
        }

        if (!CellsKeys.IsPress(input))
            return base.OnInput(input);

        int? target =
            CellsKeys.Is(input, CellsKeys.Up, "Up") ? _active - 1 :
            CellsKeys.Is(input, CellsKeys.Down, "Down") ? _active + 1 :
            CellsKeys.Is(input, CellsKeys.PageUp, "PageUp") ? _active - VisibleCount :
            CellsKeys.Is(input, CellsKeys.PageDown, "PageDown") ? _active + VisibleCount :
            CellsKeys.Is(input, CellsKeys.Home, "Home") ? 0 :
            CellsKeys.Is(input, CellsKeys.End, "End") ? _items.Count - 1 : null;
        if (target is { } position)
        {
            Activate(position);
            return true;
        }

        if (CellsKeys.Is(input, CellsKeys.Space, "Space"))
        {
            Toggle(_active);
            return true;
        }

        return base.OnInput(input);
    }

    protected override void RenderCore(UiRenderContext context)
    {
        var list = context.RenderList;
        list.FillRect(Bounds, CellsPalette.Surface);
        list.PushClip(Bounds);
        bool focused = Session?.FocusedElement == this;
        bool scrolls = _items.Count > VisibleCount;
        for (int i = _first; i < Math.Min(_items.Count, _first + VisibleCount + 1); i++)
        {
            var row = ItemBounds(i);
            if (i == _active && focused)
                list.FillRect(row, CellsPalette.AccentLight);
            DrawBox(list, row.X + 5, row.Y + 4, _items[i].IsChecked);
            list.PushClip(new BRect(row.X + 26, row.Y, Math.Max(0, row.Width - 28 - (scrolls ? ScrollbarWidth : 0)), row.Height));
            list.DrawText(new BTextRun(_items[i].Text, PanelControls.Font, CellsPalette.Title), new BPoint(row.X + 26, row.Y + 3));
            list.PopClip();
        }

        if (_items.Count == 0)
            list.DrawText(new BTextRun("No matching values", PanelControls.Font, CellsPalette.Muted), new BPoint(Bounds.X + 8, Bounds.Y + 4));
        if (scrolls)
        {
            double track = Bounds.Height - 4;
            double thumb = Math.Max(14, track * VisibleCount / _items.Count);
            double top = Bounds.Y + 2 + (LastFirst == 0 ? 0 : (track - thumb) * _first / LastFirst);
            list.FillRect(new BRect(Bounds.Right - ScrollbarWidth, top, ScrollbarWidth - 2, thumb), CellsPalette.PanelBorder);
        }

        list.PopClip();
        list.StrokeRect(Bounds, focused ? CellsPalette.Accent : CellsPalette.WindowBorder, focused ? 2 : 1);
        base.RenderCore(context);
    }

    private static void DrawBox(BRenderList list, double x, double y, bool isChecked)
    {
        var box = new BRect(x, y, 14, 14);
        list.FillRect(box, isChecked ? CellsPalette.Accent : CellsPalette.Surface);
        list.StrokeRect(box, isChecked ? CellsPalette.Accent : CellsPalette.PanelBorder, 1);
        if (!isChecked)
            return;

        // A check mark of two strokes, drawn as short steps because the render list has no diagonal lines.
        for (int i = 0; i < 4; i++)
            list.FillRect(new BRect(x + 3 + i, y + 6 + i, 1.6, 2), BColor.White);
        for (int i = 0; i < 6; i++)
            list.FillRect(new BRect(x + 6 + i, y + 9 - i, 1.6, 2), BColor.White);
    }

    protected override UiSemanticNode GetSemanticNodeCore()
    {
        int count = Math.Min(_items.Count - _first, VisibleCount);
        var children = Enumerable.Range(_first, Math.Max(0, count)).Select(i => new UiSemanticNode(UiSemanticRole.CheckBox, _items[i].Text, ItemBounds(i),
            UiSemanticState.Visible | UiSemanticState.Enabled | (_items[i].IsChecked ? UiSemanticState.Checked : UiSemanticState.None)
            | (i == _active && Session?.FocusedElement == this ? UiSemanticState.Selected : UiSemanticState.None), [])).ToArray();
        return base.GetSemanticNodeCore() with { Role = UiSemanticRole.ListView, Children = children };
    }
}
