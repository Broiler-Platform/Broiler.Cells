using Broiler.Cells.Core;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.RenderList;
using Broiler.Input.Keyboard;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.CheckBox.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.Label.Standard;

namespace Broiler.Cells.UI;

/// <summary>
/// The search bar. It stays open while the user works in the sheet, and it follows the active cell and worksheet instead of
/// being bound to one.
/// </summary>
public sealed class FindReplacePanel : UiElement
{
    public const double PanelWidth = 420;
    private const double Inset = 10;

    private readonly PanelRows _rows = new(0);
    private readonly PanelRow _replaceRow;
    private readonly PanelRow _statusRow;
    private readonly StandardEdit _findEdit;
    private readonly StandardEdit _replaceEdit;
    private readonly StandardLabel _matchCount;
    private readonly StandardButton _modeButton;
    private readonly StandardCheckBox _matchCase;
    private readonly StandardCheckBox _matchEntireCell;
    private readonly ChoiceList<bool> _lookIn;
    private readonly ChoiceList<CellSearchScope> _scope;
    private readonly PanelText _status = new();
    private bool _isReplaceMode;
    private bool _isShiftDown;

    public event EventHandler? FindNextRequested;
    public event EventHandler? FindPreviousRequested;
    public event EventHandler? ReplaceRequested;
    public event EventHandler? ReplaceAllRequested;
    public event EventHandler? CloseRequested;
    public event EventHandler? SearchTextChanged;
    public event EventHandler? OptionsChanged;

    public FindReplacePanel()
    {
        AccessibleName = "Find and replace";
        Visibility = UiVisibility.Collapsed;

        _findEdit = PanelControls.Edit("Find text", "Text to find (Enter for the next match, Shift+Enter for the previous one)");
        _replaceEdit = PanelControls.Edit("Replace with", "Text to put in its place (Enter to replace the match)");
        _matchCount = PanelControls.Label(string.Empty);
        _matchCount.AccessibleName = "Matches";
        var previous = PanelControls.Button("▲", "Find previous (Shift+F3)", () => FindPreviousRequested?.Invoke(this, EventArgs.Empty), "Find previous");
        var next = PanelControls.Button("▼", "Find next (F3)", () => FindNextRequested?.Invoke(this, EventArgs.Empty), "Find next");
        _modeButton = PanelControls.Button("Replace…", "Show the replacement (Ctrl+H)", ToggleMode);
        var close = PanelControls.Button("✕", "Close (Esc)", Hide, "Close find and replace");
        foreach (var small in new[] { previous, next, _modeButton, close })
            small.PaddingX = 4;
        var replace = PanelControls.Button("Replace", "Replace the selected match and go to the next one", () => ReplaceRequested?.Invoke(this, EventArgs.Empty), "Replace match");
        var replaceAll = PanelControls.Button("Replace all", "Replace every match", () => ReplaceAllRequested?.Invoke(this, EventArgs.Empty), "Replace all matches");
        _matchCase = PanelControls.CheckBox("Match case", "Tell capital and small letters apart");
        _matchEntireCell = PanelControls.CheckBox("Whole cell", "Find only cells with exactly this content");
        _lookIn = new ChoiceList<bool>("Look in", "Search what cells show, or what was typed into them", [(false, "In values"), (true, "In formulas")]);
        _scope = new ChoiceList<CellSearchScope>("Search", "Where to search", [(CellSearchScope.Sheet, "This sheet"), (CellSearchScope.Workbook, "Workbook")]);
        _lookIn.Show(false);
        _scope.Show(CellSearchScope.Sheet);

        _rows.Add(null, new PanelItem(_findEdit), new PanelItem(_matchCount, 74), new PanelItem(previous, 26), new PanelItem(next, 26),
            new PanelItem(_modeButton, 70), new PanelItem(close, 24));
        _replaceRow = _rows.Add(null, new PanelItem(_replaceEdit), new PanelItem(replace, 70), new PanelItem(replaceAll, 82));
        _rows.Add(null, new PanelItem(_matchCase, 94), new PanelItem(_matchEntireCell, 92), new PanelItem(_lookIn.Element, 98, _lookIn.Arrange),
            new PanelItem(_scope.Element, 98, _scope.Arrange));
        _statusRow = _rows.Add(null, new PanelItem(_status));
        _replaceRow.Show(false);
        _statusRow.Show(false);
        AddChild(_rows);

        _findEdit.Submitted += (_, _) => (_isShiftDown ? FindPreviousRequested : FindNextRequested)?.Invoke(this, EventArgs.Empty);
        _findEdit.TextChanged += (_, _) =>
        {
            SetStatus(string.Empty);
            SearchTextChanged?.Invoke(this, EventArgs.Empty);
        };
        _replaceEdit.Submitted += (_, _) => ReplaceRequested?.Invoke(this, EventArgs.Empty);
        _matchCase.CheckStateChanged += (_, _) => OnOptionChanged();
        _matchEntireCell.CheckStateChanged += (_, _) => OnOptionChanged();
        _lookIn.Chosen += _ => OnOptionChanged();
        _scope.Chosen += _ => OnOptionChanged();
    }

    /// <summary>The field that has the focus when the panel opens.</summary>
    public StandardEdit SearchEdit => _findEdit;

    public bool IsVisible => Visibility == UiVisibility.Visible;

    public bool IsReplaceMode
    {
        get => _isReplaceMode;
        set
        {
            if (_isReplaceMode == value)
                return;
            _isReplaceMode = value;
            _replaceRow.Show(value);
            _modeButton.Text = value ? "Find only" : "Replace…";
            _modeButton.AccessibleName = value ? "Hide the replacement" : "Show the replacement";
            _modeButton.ToolTipText = value ? "Hide the replacement (Ctrl+F)" : "Show the replacement (Ctrl+H)";
            InvalidateLayout();
        }
    }

    public string SearchText { get => _findEdit.Text; set => _findEdit.Text = value ?? string.Empty; }
    public string ReplaceText { get => _replaceEdit.Text; set => _replaceEdit.Text = value ?? string.Empty; }
    public bool MatchCase { get => _matchCase.IsChecked == true; set => _matchCase.IsChecked = value; }
    public bool MatchEntireCell { get => _matchEntireCell.IsChecked == true; set => _matchEntireCell.IsChecked = value; }

    public bool SearchFormulas
    {
        get => _lookIn.Value;
        set
        {
            _lookIn.Show(value);
            OnOptionChanged();
        }
    }

    public CellSearchScope Scope
    {
        get => _scope.Value;
        set
        {
            _scope.Show(value);
            OnOptionChanged();
        }
    }

    /// <summary>The number of matches, or which one of them is selected.</summary>
    public string MatchCountText => _matchCount.Text;

    public string StatusText => _status.Text;

    public CellSearchOptions GetOptions() => new()
    {
        SearchText = SearchText,
        ReplaceText = ReplaceText,
        MatchCase = MatchCase,
        MatchEntireCell = MatchEntireCell,
        SearchFormulas = SearchFormulas,
        Scope = Scope,
        WrapAround = true,
    };

    public void ShowFind() => Show(replace: false);
    public void ShowReplace() => Show(replace: true);

    private void Show(bool replace)
    {
        Visibility = UiVisibility.Visible;
        IsReplaceMode = replace;
        SetStatus(string.Empty);
        InvalidateLayout();

        // What to find comes first. It is selected, so that typing replaces the last search.
        var field = replace && SearchText.Length > 0 ? _replaceEdit : _findEdit;
        field.SelectAll();
        field.Focus();
    }

    public void Hide()
    {
        if (!IsVisible)
            return;

        Visibility = UiVisibility.Collapsed;
        InvalidateLayout();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleMode() => Show(!IsReplaceMode);

    /// <summary>Shows the number of matches, and which one of them is selected.</summary>
    /// <param name="currentMatchIndex">The selected match, or a negative number when the active cell is none.</param>
    public void UpdateMatchCount(int currentMatchIndex, int totalMatches)
    {
        bool isMiss = totalMatches <= 0 && SearchText.Length > 0;
        string text = SearchText.Length == 0 ? string.Empty
            : isMiss ? "No matches"
            : currentMatchIndex >= 0 ? $"{currentMatchIndex + 1} of {totalMatches}"
            : totalMatches == 1 ? "1 match" : $"{totalMatches} matches";
        _matchCount.Foreground = isMiss ? BColor.FromArgb(255, 176, 0, 32) : CellsPalette.Muted;
        if (_matchCount.Text == text)
            return;

        _matchCount.Text = text;
        _matchCount.AccessibleName = text.Length == 0 ? "Matches" : text;
        if (text.Length > 0)
            Session?.AnnounceStatus(_matchCount, text);
        InvalidateLayout();
    }

    /// <summary>Explains what a search or replacement did, in a line of its own.</summary>
    public void SetStatus(string message)
    {
        if (_status.Text == (message ?? string.Empty))
            return;
        _status.Text = message ?? string.Empty;
        _statusRow.Show(_status.Text.Length > 0);
        if (_status.Text.Length > 0)
            Session?.AnnounceStatus(_status, _status.Text);
        InvalidateLayout();
    }

    private void OnOptionChanged()
    {
        SetStatus(string.Empty);
        OptionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void InvalidateLayout() => Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);

    protected override bool OnInput(UiInputEvent input)
    {
        // The text box reports Enter without its modifiers, so remember whether Shift is down.
        if (input.Kind == UiInputEventKind.KeyboardKey && (input.NativeKeyCode == 0x10 || input.KeyName.EndsWith("Shift", StringComparison.OrdinalIgnoreCase)))
            _isShiftDown = input.KeyTransition != KeyboardKeyTransition.Up;

        if (CellsKeys.IsPress(input))
        {
            if (CellsKeys.Is(input, CellsKeys.Escape, "Escape"))
            {
                Hide();
                return true;
            }

            if (CellsKeys.Is(input, CellsKeys.Enter, "Enter"))
            {
                (CellsKeys.HasShift(input) ? FindPreviousRequested : FindNextRequested)?.Invoke(this, EventArgs.Empty);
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

    public double GetPreferredHeight(double width)
    {
        _rows.Measure(new BSize(Math.Max(0, width - Inset * 2), double.PositiveInfinity));
        return _rows.DesiredSize.Height + Inset * 2;
    }

    protected override BSize MeasureCore(BSize availableSize)
    {
        double width = Math.Min(PanelWidth, availableSize.Width);
        return new BSize(width, Math.Min(GetPreferredHeight(width), availableSize.Height));
    }

    protected override void ArrangeCore(BRect finalRect) => _rows.Arrange(new BRect(
        finalRect.Left + Inset, finalRect.Top + Inset, Math.Max(0, finalRect.Width - Inset * 2), Math.Max(0, finalRect.Height - Inset * 2)));

    protected override void RenderCore(UiRenderContext context)
    {
        var list = context.RenderList;
        list.FillRect(new BRect(Bounds.X + 3, Bounds.Y + 3, Bounds.Width, Bounds.Height), new BColor(0, 0, 0, 45));
        list.FillRect(Bounds, CellsPalette.Surface);
        list.StrokeRect(Bounds, CellsPalette.PanelBorder, 1);
        list.PushClip(Bounds);
        base.RenderCore(context);
        list.PopClip();
    }

    protected override UiSemanticNode GetSemanticNodeCore() => base.GetSemanticNodeCore() with { Role = UiSemanticRole.Dialog };
}
