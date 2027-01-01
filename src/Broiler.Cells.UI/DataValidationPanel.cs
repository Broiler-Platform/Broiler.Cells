using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.CheckBox.Standard;
using Broiler.UI.Edit.Standard;

namespace Broiler.Cells.UI;

/// <summary>Creates, changes and clears the data validation of one range.</summary>
public sealed class DataValidationPanel : CellsPanel
{
    public const double PanelWidth = 400;

    private readonly ChoiceList<DataValidationType> _type = new("Allow", "What may be entered", RuleChoices.ValidationTypes);
    private readonly ChoiceList<DataValidationOperator> _operator = new("Condition", "How the value is compared", RuleChoices.ValidationOperators);
    private readonly ChoiceList<DataValidationErrorStyle> _alert = new("Alert", "What happens when a value is not allowed", RuleChoices.AlertStyles);
    private readonly PanelRow _operatorRow, _firstRow, _secondRow, _optionsRow, _alertRow, _messageRow;
    private readonly StandardCheckBox _allowBlank = PanelControls.CheckBox("Ignore blank", "Accept empty cells");
    private readonly StandardCheckBox _showDropdown = PanelControls.CheckBox("In-cell list", "Show a button with the allowed items on the active cell");

    public DataValidationPanel() : base("Data Validation", PanelWidth)
    {
        RangeEdit = PanelControls.Edit("Validation range", "Cells to validate, such as A1:A10");
        Val1Edit = PanelControls.Edit("Source", string.Empty);
        Val2Edit = PanelControls.Edit("Maximum", "Largest allowed value");
        ErrorMsgEdit = PanelControls.Edit("Error message", "Optional text to show when a value is not allowed");
        ApplyButton = PanelControls.Button("Apply", "Validate the range (Enter)", Apply, "Apply validation", isPrimary: true);
        ClearButton = PanelControls.Button("Clear", "Remove validation from the range", Clear, "Clear validation from the range");

        Rows.Add("Range", new PanelItem(RangeEdit));
        Rows.Add("Allow", new PanelItem(_type.Element, Arrange: _type.Arrange));
        _operatorRow = Rows.Add("Condition", new PanelItem(_operator.Element, Arrange: _operator.Arrange));
        _firstRow = Rows.Add("Source", new PanelItem(Val1Edit));
        _secondRow = Rows.Add("Maximum", new PanelItem(Val2Edit));
        _optionsRow = Rows.Add(string.Empty, new PanelItem(_allowBlank, 120), new PanelItem(_showDropdown, 120));
        _alertRow = Rows.Add("Alert", new PanelItem(_alert.Element, Arrange: _alert.Arrange));
        _messageRow = Rows.Add("Message", new PanelItem(ErrorMsgEdit));
        AddAction(ApplyButton, 90);
        AddAction(ClearButton, 90);
        AddAction(PanelControls.Button("Close", "Close without changes (Esc)", Hide), 90, atEnd: true);

        _type.Chosen += _ => ShowFields();
        _operator.Chosen += _ => ShowFields();
        foreach (var edit in new[] { RangeEdit, Val1Edit, Val2Edit, ErrorMsgEdit })
            edit.Submitted += (_, _) => Apply();
        Reset();
    }

    public event EventHandler? ValidationApplied;
    public event EventHandler? ValidationCleared;
    public event EventHandler? CloseRequested;

    /// <summary>The range the panel was opened for, or last applied to.</summary>
    public CellRangeAddress CurrentRange { get; private set; }

    public DataValidationType SelectedType => _type.Value;
    public DataValidationOperator SelectedOperator => _operator.Value;
    public DataValidationErrorStyle SelectedErrorStyle => _alert.Value;

    /// <summary>Whether the rule is a formula that Cells does not calculate. Only TRUE and FALSE have an effect here.</summary>
    internal bool IsFormulaOnlyKept => SelectedType == DataValidationType.Custom && !bool.TryParse(Val1Edit.Text.Trim().TrimStart('='), out _);

    public bool AllowBlank => _allowBlank.IsChecked == true;
    public bool ShowDropdown => _showDropdown.IsChecked == true;

    public StandardEdit RangeEdit { get; }
    public StandardEdit Val1Edit { get; }
    public StandardEdit Val2Edit { get; }
    public StandardEdit ErrorMsgEdit { get; }
    public StandardButton ApplyButton { get; }
    public StandardButton ClearButton { get; }

    private protected override UiElement InitialFocus => Val1Edit.Visibility == UiVisibility.Visible ? Val1Edit : _type.Element;

    /// <summary>Chooses the sheet for a later <see cref="ShowForRange"/> without one.</summary>
    public void SetSheet(SheetModel sheet) => _defaultSheet = sheet;

    private SheetModel? _defaultSheet;
    private (string? First, string? Second) _openedLimits;

    public void ShowForRange(CellRangeAddress range, SheetModel? sheet = null, DataValidation? existing = null)
    {
        CurrentRange = range;
        RangeEdit.Text = CellRanges.Describe(range);
        Reset();
        _openedLimits = (existing?.Formula1, existing?.Formula2);
        if (existing is not null)
        {
            _type.Show(existing.Type);
            _operator.Show(existing.Operator);
            _alert.Show(existing.ErrorStyle);
            Val1Edit.Text = existing.Formula1 ?? string.Empty;
            Val2Edit.Text = existing.Formula2 ?? string.Empty;
            ErrorMsgEdit.Text = existing.ErrorMessage ?? string.Empty;
            _allowBlank.IsChecked = existing.AllowBlank;
            _showDropdown.IsChecked = existing.ShowDropdown;
        }

        ShowFields();
        Open(sheet ?? _defaultSheet);
    }

    private void Reset()
    {
        _type.Show(DataValidationType.List);
        _operator.Show(DataValidationOperator.Between);
        _alert.Show(DataValidationErrorStyle.Stop);
        Val1Edit.Text = string.Empty;
        Val2Edit.Text = string.Empty;
        ErrorMsgEdit.Text = string.Empty;
        _allowBlank.IsChecked = true;
        _showDropdown.IsChecked = true;
        ShowFields();
    }

    public void SelectType(DataValidationType type)
    {
        _type.Show(type);
        ShowFields();
    }

    public void SelectOperator(DataValidationOperator op)
    {
        _operator.Show(op);
        ShowFields();
    }

    public void SelectAlertStyle(DataValidationErrorStyle style) => _alert.Show(style);
    public void ToggleAllowBlank() => _allowBlank.IsChecked = !AllowBlank;
    public void ToggleShowDropdown() => _showDropdown.IsChecked = !ShowDropdown;

    private bool Compares => SelectedType is DataValidationType.WholeNumber or DataValidationType.Decimal or DataValidationType.Date or DataValidationType.TextLength;
    private bool NeedsTwoValues => Compares && SelectedOperator is DataValidationOperator.Between or DataValidationOperator.NotBetween;

    /// <summary>Shows the fields that the chosen kind of rule uses, and names them after what they hold.</summary>
    private void ShowFields()
    {
        string first = SelectedType switch
        {
            DataValidationType.List => "Source",
            DataValidationType.Custom => "Formula",
            _ => NeedsTwoValues ? "Minimum" : "Value",
        };
        _firstRow.Label!.Text = first;
        Val1Edit.AccessibleName = first;
        Val1Edit.ToolTipText = SelectedType switch
        {
            DataValidationType.List => "Items separated by commas, or a range such as =D1:D5",
            DataValidationType.Custom => "TRUE or FALSE. Other formulas are kept in the file but not checked.",
            DataValidationType.Date => "A date such as 2026-01-31",
            DataValidationType.TextLength => "A number of characters",
            _ => "A number",
        };

        bool validates = SelectedType != DataValidationType.None;
        _operatorRow.Show(Compares);
        _firstRow.Show(validates);
        _secondRow.Show(NeedsTwoValues);
        _optionsRow.Show(validates);
        _showDropdown.Visibility = SelectedType == DataValidationType.List ? UiVisibility.Visible : UiVisibility.Collapsed;
        _alertRow.Show(validates);
        _messageRow.Show(validates);
        ClearError();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private protected override object CaptureState() => (RangeEdit.Text, SelectedType, SelectedOperator, SelectedErrorStyle,
        Val1Edit.Text, Val2Edit.Text, ErrorMsgEdit.Text, (AllowBlank, ShowDropdown));

    private protected override void Submit() => Apply();
    private protected override void OnClosed() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void Apply()
    {
        if (!CheckTarget() || !TryReadRange(RangeEdit, out var range))
            return;

        string first = Val1Edit.Text.Trim(), second = Val2Edit.Text.Trim(), message = ErrorMsgEdit.Text.Trim();
        if (SelectedType == DataValidationType.None)
        {
            ClearRange(range);
            return;
        }

        if (first.Length == 0)
        {
            ShowError(SelectedType == DataValidationType.List ? "Enter the allowed items, such as Yes,No, or a range such as =D1:D5." : "Enter a value to compare with.", Val1Edit);
            return;
        }

        if (NeedsTwoValues && second.Length == 0)
        {
            ShowError("Enter the largest allowed value too.", Val2Edit);
            return;
        }

        // The limits of an opened rule may be references. They stay as they are until someone changes them.
        if (Compares && (first, NeedsTwoValues ? second : null) != _openedLimits)
        {
            string expected = SelectedType switch
            {
                DataValidationType.Date => "Enter a date such as 2026-01-31.",
                DataValidationType.Decimal => "Enter a number such as 10 or 2.5.",
                _ => "Enter a whole number such as 10.",
            };
            var wrong = !DataValidationEngine.IsLimit(SelectedType, first) ? Val1Edit
                : NeedsTwoValues && !DataValidationEngine.IsLimit(SelectedType, second) ? Val2Edit : null;
            if (wrong is not null)
            {
                ShowError(expected, wrong);
                return;
            }

            if (NeedsTwoValues && !DataValidationEngine.AreInOrder(SelectedType, first, second))
            {
                ShowError("The maximum is smaller than the minimum.", Val2Edit);
                return;
            }
        }

        var rule = new DataValidation(
            Ranges: [range],
            Type: SelectedType,
            Operator: SelectedOperator,
            Formula1: first,
            Formula2: NeedsTwoValues ? second : null,
            AllowBlank: AllowBlank,
            ShowDropdown: ShowDropdown,
            ShowInputMessage: false,
            ErrorTitle: "Invalid Value",
            ErrorMessage: message.Length > 0 ? message : null,
            ErrorStyle: SelectedErrorStyle);
        Change("Data validation", () => TargetSheet!.SetDataValidation(range, rule));
        CurrentRange = range;
        ValidationApplied?.Invoke(this, EventArgs.Empty);
        Hide();
    }

    public void Clear()
    {
        if (CheckTarget() && TryReadRange(RangeEdit, out var range))
            ClearRange(range);
    }

    private void ClearRange(CellRangeAddress range)
    {
        Change("Clear data validation", () => TargetSheet!.ClearDataValidations(range));
        CurrentRange = range;
        ValidationCleared?.Invoke(this, EventArgs.Empty);
        Hide();
    }
}
