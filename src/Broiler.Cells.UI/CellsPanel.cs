using Broiler.Cells.Core;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Label;
using Broiler.UI.Label.Standard;
using Broiler.UI.ScrollView;
using Broiler.UI.ScrollView.Standard;
using Broiler.UI.Standard;

namespace Broiler.Cells.UI;

/// <summary>
/// The frame of every floating editor: a heading that names the worksheet, a body that scrolls when there is little room,
/// and a footer whose actions always stay in view.
/// </summary>
/// <remarks>
/// Panels are modeless. The grid stays usable next to them, so each panel is bound to the worksheet it was opened for and
/// checks it again before it changes anything. While the focus is inside, Tab stays inside and Escape closes.
/// </remarks>
public abstract class CellsPanel : UiElement
{
    private const double HeadingHeight = 34;
    private const double FooterHeight = 42;
    private const double Inset = 12;
    private const double CloseSize = 24;

    private readonly StandardLabel _heading;
    private readonly StandardButton _close;
    private readonly StandardScrollView _scroll;
    private readonly List<(StandardButton Button, double Width, bool AtEnd)> _actions = [];
    private readonly string _title;
    private string _subject = string.Empty;
    private object? _openedState;

    private protected CellsPanel(string title, double width, double labelWidth = 74)
    {
        _title = title;
        NaturalWidth = width;
        AccessibleName = title;
        Visibility = UiVisibility.Collapsed;

        _heading = new StandardLabel(title)
        {
            IsLiteral = true,
            Font = new BFontStyle("Segoe UI", 13, BFontWeight.SemiBold),
            Foreground = CellsPalette.Title,
            Trimming = UiTextTrimming.CharacterEllipsis,
        };
        _close = PanelControls.Button("✕", "Close (Esc)", Hide, "Close " + title);
        _close.BorderColor = BColor.Transparent;
        Rows = new PanelRows(labelWidth);
        _scroll = new StandardScrollView
        {
            AccessibleName = title + " settings",
            Constraint = UiScrollConstraint.ConstrainWidth,
            ScrollbarThickness = 10,
        };
        _scroll.AddChild(Rows);

        // Tab order is the order of the children: body, actions, close.
        AddChild(_heading);
        AddChild(_scroll);
        AddChild(_close);
    }

    private protected PanelRows Rows { get; }

    /// <summary>The width the panel takes when there is room for it.</summary>
    public double NaturalWidth { get; }

    public bool IsPanelVisible => Visibility == UiVisibility.Visible;

    /// <summary>The worksheet this panel was opened for.</summary>
    public SheetModel? TargetSheet { get; private set; }

    /// <summary>
    /// Says whether a worksheet is still the one on screen. The view that owns the panel supplies it. A panel that is used
    /// on its own works on the sheet it was given.
    /// </summary>
    internal Func<SheetModel, bool>? IsTargetCurrent { get; set; }

    /// <summary>Runs an undoable change. The view that owns the panel adds the selection to it.</summary>
    internal Action<string, Action>? ChangeRunner { get; set; }

    private protected void Change(string label, Action change)
    {
        if (ChangeRunner is { } run)
            run(label, change);
        else
            change();
    }

    /// <summary>The message shown in the panel, or an empty string.</summary>
    public string ErrorText => Rows.ErrorText;

    /// <summary>Whether the user changed something that closing would lose.</summary>
    public bool HasEdits => IsPanelVisible && !Equals(CaptureState(), _openedState);

    /// <summary>The control to start with.</summary>
    private protected abstract UiElement InitialFocus { get; }

    /// <summary>The values of all fields, for telling whether any of them changed since the panel was opened.</summary>
    private protected abstract object CaptureState();

    /// <summary>What Enter does.</summary>
    private protected abstract void Submit();

    /// <summary>Tells the view that the panel closed.</summary>
    private protected abstract void OnClosed();

    private protected virtual BColor SurfaceColor => CellsPalette.Surface;

    /// <summary>Adds an action to the footer. Actions at the start answer the panel, those at the end leave it.</summary>
    private protected void AddAction(StandardButton button, double width, bool atEnd = false)
    {
        _actions.Add((button, width, atEnd));
        AddChild(button);
        MoveChildToFront(_close);
    }

    private protected void Open(SheetModel? sheet, string? heading = null)
    {
        TargetSheet = sheet;
        _subject = heading ?? _title;
        RefreshHeading();
        Rows.ClearError();
        Visibility = UiVisibility.Visible;
        _scroll.SetOffset(new BPoint(0, 0));
        _openedState = CaptureState();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render | UiInvalidationKind.Semantic);
        FocusFirst();
    }

    /// <summary>Names the worksheet again, which the user may have renamed in the meantime.</summary>
    internal void RefreshHeading()
    {
        string? name = TargetSheet?.Workbook?.Sheets.FirstOrDefault(s => ReferenceEquals(s.Sheet, TargetSheet))?.Name;
        _heading.Text = name is null ? _subject : $"{_subject} on {name}";
        AccessibleName = _heading.Text;
    }

    public void Hide()
    {
        if (!IsPanelVisible)
            return;

        Visibility = UiVisibility.Collapsed;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render | UiInvalidationKind.Semantic);
        OnClosed();
    }

    /// <summary>Checks, right before a change, that it would still reach the worksheet the user is looking at.</summary>
    private protected bool CheckTarget()
    {
        if (TargetSheet is null)
            return false;
        if (IsTargetCurrent?.Invoke(TargetSheet) ?? true)
            return true;

        ShowError("The worksheet this panel was opened for is no longer shown. Nothing was changed. Close the panel and open it again.", null);
        return false;
    }

    /// <summary>Explains next to the field why nothing was changed, and lets the user correct it there.</summary>
    private protected void ShowError(string message, UiElement? field)
    {
        Rows.ShowError(message, field);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
        if (field is not null)
            FocusField(field);
        (field as Broiler.UI.Edit.Standard.StandardEdit)?.SelectAll();
        Session?.AnnounceStatus(this, message);
    }

    private protected void ClearError()
    {
        if (ErrorText.Length == 0)
            return;
        Rows.ClearError();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    /// <summary>Reads the range field against the target sheet. A bad range is explained and nothing is assumed.</summary>
    private protected bool TryReadRange(Broiler.UI.Edit.Standard.StandardEdit field, out Documents.Model.CellRangeAddress range)
    {
        if (CellRanges.TryParse(field.Text, TargetSheet!, out range, out string error))
        {
            ClearError();
            return true;
        }

        ShowError(error, field);
        return false;
    }

    /// <summary>The control that has the focus when the panel opens.</summary>
    internal UiElement FirstField => InitialFocus;

    internal void FocusFirst()
    {
        FocusField(InitialFocus);

        // Typing replaces what is there already, such as the items of an existing list.
        (InitialFocus as Broiler.UI.Edit.Standard.StandardEdit)?.SelectAll();
    }

    private protected void FocusField(UiElement field)
    {
        if (Session is not null)
            new StandardFocusScope(Session).TryFocus(field);
    }

    /// <summary>The height at which nothing scrolls.</summary>
    public double GetNaturalHeight(double width)
    {
        Rows.Measure(new BSize(Math.Max(0, width - Inset * 2), double.PositiveInfinity));
        return HeadingHeight + 8 + Rows.DesiredSize.Height + 8 + (_actions.Count > 0 ? FooterHeight : 0);
    }

    protected override BSize MeasureCore(BSize availableSize)
    {
        double width = Math.Min(NaturalWidth, availableSize.Width);
        double height = Math.Min(GetNaturalHeight(width), availableSize.Height);
        _heading.Measure(new BSize(Math.Max(0, width - Inset * 2 - CloseSize), HeadingHeight));
        _close.Measure(new BSize(CloseSize, CloseSize));
        foreach (var (button, actionWidth, _) in _actions)
            button.Measure(new BSize(actionWidth, 28));
        _scroll.Measure(new BSize(Math.Max(0, width - Inset * 2), Math.Max(0, height - HeadingHeight - FooterHeight)));
        return new BSize(width, height);
    }

    protected override void ArrangeCore(BRect finalRect)
    {
        double left = finalRect.Left + Inset;
        double right = finalRect.Right - Inset;
        _heading.Arrange(new BRect(left, finalRect.Top + Math.Max(0, (HeadingHeight - _heading.DesiredSize.Height) / 2),
            Math.Max(0, right - left - CloseSize), _heading.DesiredSize.Height));
        _close.Arrange(new BRect(right - CloseSize + 4, finalRect.Top + (HeadingHeight - CloseSize) / 2, CloseSize, CloseSize));

        double footer = _actions.Count > 0 ? FooterHeight : 0;
        double bodyTop = finalRect.Top + HeadingHeight + 8;
        _scroll.Arrange(new BRect(left, bodyTop, Math.Max(0, right - left), Math.Max(0, finalRect.Bottom - footer - 8 - bodyTop)));

        // The actions share the footer. They shrink together before any of them would leave it.
        double wanted = _actions.Where(a => a.Button.Visibility == UiVisibility.Visible).Sum(a => a.Width + 6) - 6;
        double scale = Math.Min(1, (right - left) / Math.Max(1, wanted));
        double actionTop = finalRect.Bottom - FooterHeight + 7;
        double start = left, end = right;
        foreach (var (button, actionWidth, _) in _actions.Where(a => !a.AtEnd && a.Button.Visibility == UiVisibility.Visible))
        {
            button.Arrange(new BRect(start, actionTop, actionWidth * scale, 28));
            start += (actionWidth + 6) * scale;
        }

        foreach (var (button, actionWidth, _) in _actions.Where(a => a.AtEnd && a.Button.Visibility == UiVisibility.Visible).Reverse())
        {
            button.Arrange(new BRect(end - actionWidth * scale, actionTop, actionWidth * scale, 28));
            end -= (actionWidth + 6) * scale;
        }
    }

    protected override void RenderCore(UiRenderContext context)
    {
        var list = context.RenderList;
        list.FillRect(new BRect(Bounds.X + 3, Bounds.Y + 3, Bounds.Width, Bounds.Height), new BColor(0, 0, 0, 45));
        list.FillRect(Bounds, SurfaceColor);
        list.StrokeRect(Bounds, CellsPalette.PanelBorder, 1);
        list.FillRect(new BRect(Bounds.X + 1, Bounds.Y + HeadingHeight, Bounds.Width - 2, 1), CellsPalette.WindowBorder);
        if (_actions.Count > 0)
            list.FillRect(new BRect(Bounds.X + 1, Bounds.Bottom - FooterHeight, Bounds.Width - 2, 1), CellsPalette.WindowBorder);

        // Everything above is background. The controls are children and come last, exactly once.
        base.RenderCore(context);
    }

    protected override bool OnInput(UiInputEvent input)
    {
        if (!IsPanelVisible)
            return false;

        if (CellsKeys.IsPress(input))
        {
            if (CellsKeys.Is(input, CellsKeys.Escape, "Escape"))
            {
                Hide();
                return true;
            }

            if (CellsKeys.Is(input, CellsKeys.Enter, "Enter"))
            {
                Submit();
                return true;
            }

            if (CellsKeys.HandleTab(input, this))
                return true;
        }

        // Nothing behind the panel reacts to the pointer while it is over the panel.
        if (input.Kind is UiInputEventKind.PointerButton or UiInputEventKind.PointerMove or UiInputEventKind.PointerWheel)
            return true;
        return base.OnInput(input);
    }

    protected override UiSemanticNode GetSemanticNodeCore() => base.GetSemanticNodeCore() with { Role = UiSemanticRole.Dialog };
}
