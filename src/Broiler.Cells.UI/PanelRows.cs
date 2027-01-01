using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.UI;
using Broiler.UI.Label;
using Broiler.UI.Label.Standard;
using Broiler.UI.Standard;

namespace Broiler.Cells.UI;

/// <summary>A control in a <see cref="PanelRow"/>.</summary>
/// <param name="Width">The width of the control, or 0 to share what is left of the line.</param>
/// <param name="Arrange">Places the control, when it needs more than its bounds.</param>
internal readonly record struct PanelItem(UiElement Element, double Width = 0, Action<BRect>? Arrange = null);

/// <summary>One labelled line of a panel. Controls that do not fit continue on the next line.</summary>
internal sealed class PanelRow(StandardLabel? label, PanelItem[] items)
{
    public StandardLabel? Label { get; } = label;
    public PanelItem[] Items { get; } = items;
    public bool IsVisible { get; private set; } = true;

    /// <summary>Shows or hides the whole line. Hidden controls take no space and cannot be reached with Tab.</summary>
    public void Show(bool visible)
    {
        IsVisible = visible;
        var visibility = visible ? UiVisibility.Visible : UiVisibility.Collapsed;
        if (Label is not null) Label.Visibility = visibility;
        foreach (var item in Items)
            item.Element.Visibility = visibility;
    }
}

/// <summary>Stacks labelled lines of controls, and shows an error right under the control it is about.</summary>
internal sealed class PanelRows : UiElement
{
    public const double LineHeight = 26;
    private const double LineGap = 6;
    private const double ItemGap = 6;
    private const double MinimumSharedWidth = 90;

    private readonly List<PanelRow> _rows = [];
    private readonly double _labelWidth;
    private readonly StandardLabel _error = new(string.Empty, StandardLabelRole.Danger)
    {
        IsLiteral = true,
        Font = PanelControls.Font,
        Foreground = BColor.FromArgb(255, 176, 0, 32),
        Wrapping = UiTextWrapping.Wrap,
        Visibility = UiVisibility.Collapsed,
        AccessibleName = "Error",
    };
    private UiElement? _errorField;

    public PanelRows(double labelWidth)
    {
        _labelWidth = labelWidth;
        AddChild(_error);
    }

    public string ErrorText => _error.Visibility == UiVisibility.Visible ? _error.Text : string.Empty;

    public PanelRow Add(string? label, params PanelItem[] items)
    {
        var caption = label is null ? null : PanelControls.Label(label);
        var row = new PanelRow(caption, items);
        _rows.Add(row);
        if (caption is not null) AddChild(caption);
        foreach (var item in items)
            AddChild(item.Element);
        return row;
    }

    /// <summary>Shows a message below the line that holds the field, or below all lines without one.</summary>
    public void ShowError(string message, UiElement? field)
    {
        ClearError();
        _error.Text = message;
        _error.AccessibleName = "Error: " + message;
        _error.Visibility = UiVisibility.Visible;
        _errorField = field;
        if (field is not null)
            field.ErrorMessage = _error;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    public void ClearError()
    {
        if (_errorField is not null)
            _errorField.ErrorMessage = null;
        _errorField = null;
        if (_error.Visibility == UiVisibility.Collapsed)
            return;

        _error.Text = string.Empty;
        _error.Visibility = UiVisibility.Collapsed;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    protected override BSize MeasureCore(BSize availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 360 : availableSize.Width;
        return new BSize(width, Lay(new BRect(0, 0, width, 0), arrange: false));
    }

    protected override void ArrangeCore(BRect finalRect) => Lay(finalRect, arrange: true);

    /// <summary>Measures or places all lines, and returns the height they need.</summary>
    private double Lay(BRect area, bool arrange)
    {
        double y = area.Top;
        bool errorPlaced = _error.Visibility == UiVisibility.Collapsed;
        foreach (var row in _rows)
        {
            if (!row.IsVisible)
                continue;

            double indent = row.Label is null ? 0 : _labelWidth;
            if (row.Label is { } label)
            {
                label.Measure(new BSize(indent, LineHeight));
                if (arrange)
                    label.Arrange(new BRect(area.Left, y + Math.Max(0, (LineHeight - label.DesiredSize.Height) / 2), indent - ItemGap, label.DesiredSize.Height));
            }

            y = LayItems(row, area.Left + indent, area.Right, y, arrange) + LineGap;
            if (!errorPlaced && row.Items.Any(i => i.Element == _errorField))
            {
                LayError();
                errorPlaced = true;
            }
        }

        if (!errorPlaced)
            LayError();
        return Math.Max(0, y - LineGap - area.Top);

        void LayError()
        {
            _error.Measure(new BSize(area.Width, double.PositiveInfinity));
            if (arrange)
                _error.Arrange(new BRect(area.Left, y, area.Width, _error.DesiredSize.Height));
            y += _error.DesiredSize.Height + LineGap;
        }
    }

    private static double LayItems(PanelRow row, double left, double right, double y, bool arrange)
    {
        for (int first = 0; first < row.Items.Length;)
        {
            // Take as many controls as fit on this line, and at least one.
            double used = 0;
            int last = first;
            for (; last < row.Items.Length; last++)
            {
                double needed = (row.Items[last].Width > 0 ? row.Items[last].Width : MinimumSharedWidth) + (last > first ? ItemGap : 0);
                if (last > first && used + needed > right - left)
                    break;
                used += needed;
            }

            var line = row.Items[first..last];
            double fixedWidth = line.Sum(i => i.Width) + ItemGap * (line.Length - 1);
            int shared = line.Count(i => i.Width <= 0);
            double sharedWidth = shared == 0 ? 0 : Math.Max(0, (right - left - fixedWidth) / shared);
            double height = LineHeight;
            double x = left;
            foreach (var item in line)
            {
                double width = Math.Min(item.Width > 0 ? item.Width : sharedWidth, Math.Max(0, right - x));
                item.Element.Measure(new BSize(width, double.PositiveInfinity));
                double itemHeight = item.Element is IPanelFill ? item.Element.DesiredSize.Height : LineHeight;
                if (arrange)
                    (item.Arrange ?? item.Element.Arrange)(new BRect(x, y, width, itemHeight));
                height = Math.Max(height, itemHeight);
                x += width + ItemGap;
            }

            y += height;
            first = last;
            if (first < row.Items.Length)
                y += ItemGap;
        }

        return y;
    }

    // The rows themselves are only a place to stand for the controls in them.
    protected override UiSemanticNode GetSemanticNodeCore() => base.GetSemanticNodeCore() with { Role = UiSemanticRole.Group };
}

/// <summary>Marks a control that decides its own height instead of taking one line.</summary>
internal interface IPanelFill;

/// <summary>A text that takes as many lines as it needs.</summary>
internal sealed class PanelText : UiElement, IPanelFill
{
    private readonly StandardLabel _label;

    public PanelText(BColor? color = null)
    {
        _label = PanelControls.Label(string.Empty);
        _label.Foreground = color ?? CellsPalette.Muted;
        _label.Wrapping = UiTextWrapping.Wrap;
        _label.Trimming = UiTextTrimming.None;
        AddChild(_label);
    }

    public string Text
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            _label.AccessibleName = value;
            Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
        }
    }

    protected override BSize MeasureCore(BSize availableSize) => new(availableSize.Width, _label.Measure(availableSize).Height);
    protected override void ArrangeCore(BRect finalRect) => _label.Arrange(finalRect);
    protected override UiSemanticNode GetSemanticNodeCore() => base.GetSemanticNodeCore() with { Role = UiSemanticRole.Group };
}
