using Broiler.Cells.Controls;
using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Dialog;
using Broiler.UI.Standard;

namespace Broiler.Cells.UI;

/// <summary>
/// The floating editors. Each one is bound to the worksheet it was opened for. At most one of them is open next to Find,
/// which stays open while cells and worksheets change, because that is what it is for.
/// </summary>
public partial class CellsView
{
    private readonly FindReplacePanel _findReplacePanel = new();
    private readonly NoteEditPanel _noteEditPanel = new();
    private readonly ConditionalFormatPanel _conditionalFormatPanel = new();
    private readonly DataValidationPanel _dataValidationPanel = new();
    private readonly SortDialog _sortDialog = new();
    private readonly HyperlinkPanel _hyperlinkPanel = new();
    private readonly FilterDropdownPopup _filterDropdownPopup = new();
    private readonly ValidationPicklistPopup _validationPicklistPopup = new();
    private readonly ValidationAlertCard _validationAlertCard = new();
    private readonly MessagePanel _messagePanel = new();
    private CellsPanel[] _editors = [];

    // Where the focus belongs once the current input is dealt with. See OnInputDispatched.
    private UiElement? _requestedFocus;
    private UiElement? _dialogFocus;

    public ConditionalFormatPanel ConditionalFormatDialog => _conditionalFormatPanel;
    public bool IsConditionalFormatDialogVisible => _conditionalFormatPanel.IsPanelVisible;
    public DataValidationPanel DataValidationDialog => _dataValidationPanel;
    public bool IsDataValidationDialogVisible => _dataValidationPanel.IsPanelVisible;
    public HyperlinkPanel HyperlinkDialog => _hyperlinkPanel;
    public bool IsHyperlinkDialogVisible => _hyperlinkPanel.IsPanelVisible;
    public NoteEditPanel NoteEditor => _noteEditPanel;
    public bool IsNoteEditorVisible => _noteEditPanel.IsPanelVisible;
    public ValidationPicklistPopup ValidationPicklistPopup => _validationPicklistPopup;
    public bool IsValidationPicklistVisible => _validationPicklistPopup.IsPopupVisible;
    public ValidationAlertCard ValidationAlertCard => _validationAlertCard;
    public bool IsValidationAlertVisible => _validationAlertCard.IsCardVisible;
    public FilterDropdownPopup FilterDropdownPopup => _filterDropdownPopup;
    public bool IsFilterDropdownVisible => _filterDropdownPopup.IsPopupVisible;
    public SortDialog SortDialog => _sortDialog;
    public bool IsSortDialogVisible => _sortDialog.IsPanelVisible;

    /// <summary>The panel that explains failures and shows long messages in full.</summary>
    public MessagePanel MessageDialog => _messagePanel;

    public string? LastValidationError { get; private set; }
    public ValidationResult? LastValidationResult { get; private set; }

    /// <summary>Everything that floats above the sheet, from back to front.</summary>
    private IEnumerable<UiElement> Overlays => Children.Where(c => c is CellsPanel or FindReplacePanel || c == _validationPicklistPopup);

    private void AddPanels()
    {
        _editors = [_noteEditPanel, _conditionalFormatPanel, _dataValidationPanel, _sortDialog, _hyperlinkPanel, _filterDropdownPopup];
        foreach (var editor in _editors)
        {
            editor.IsTargetCurrent = sheet => ReferenceEquals(sheet, _cellControl.Sheet) && ReferenceEquals(sheet.Workbook, _workbook);
            editor.ChangeRunner = (label, change) => _cellControl.Grid.Change(label, change);
        }

        // Later children are drawn above earlier ones and get the pointer first. Panels come after everything else.
        AddChild(_findReplacePanel);
        foreach (var editor in _editors)
            AddChild(editor);
        AddChild(_validationPicklistPopup);
        AddChild(_validationAlertCard);
        AddChild(_messagePanel);

        _hyperlinkPanel.HyperlinkApplied += (_, e) => ApplyHyperlink(e.Row, e.Column, e.Target, e.Tooltip, e.DisplayText);
        _hyperlinkPanel.HyperlinkRemoved += (_, e) => ChangeSheet("Remove link", sheet => sheet.ClearCellHyperlink(e.Row, e.Column));
        _noteEditPanel.NoteSaved += (_, e) => ChangeSheet("Note", sheet => sheet.SetCellNote(e.Row, e.Column, e.Text, e.Author));
        _noteEditPanel.NoteDeleted += (_, e) => ChangeSheet("Delete note", sheet => sheet.ClearCellNote(e.Row, e.Column));
        _conditionalFormatPanel.RuleApplied += (_, _) => SetStatus($"Formatting added to {CellRanges.Describe(_conditionalFormatPanel.CurrentRange)}.");
        _conditionalFormatPanel.RulesCleared += (_, _) => SetStatus($"Cleared formatting rules on {CellRanges.Describe(_conditionalFormatPanel.CurrentRange)}.");
        _dataValidationPanel.ValidationApplied += (_, _) => SetStatus($"Validation set on {CellRanges.Describe(_dataValidationPanel.CurrentRange)}."
            + (_dataValidationPanel.IsFormulaOnlyKept ? " Cells keeps the formula in the file but does not check it." : string.Empty));
        _dataValidationPanel.ValidationCleared += (_, _) => SetStatus($"Cleared validation on {CellRanges.Describe(_dataValidationPanel.CurrentRange)}.");
        _sortDialog.SortApplied += () => SetStatus($"Sorted {CellRanges.Describe(_sortDialog.CurrentRange)}.");
        _filterDropdownPopup.FilterApplied += (column, _, _) => ReportFilter(column);
        _filterDropdownPopup.ClearFilterRequested += ReportFilter;

        _hyperlinkPanel.CloseRequested += (_, _) => OnPanelClosed();
        _noteEditPanel.CloseRequested += (_, _) => OnPanelClosed();
        _conditionalFormatPanel.CloseRequested += (_, _) => OnPanelClosed();
        _dataValidationPanel.CloseRequested += (_, _) => OnPanelClosed();
        _sortDialog.CloseRequested += OnPanelClosed;
        _filterDropdownPopup.Closed += OnPanelClosed;
        _validationPicklistPopup.Closed += OnPanelClosed;
        _validationAlertCard.Dismissed += OnPanelClosed;
        _messagePanel.Closed += OnPanelClosed;
        _validationPicklistPopup.ItemSelected += (row, column, value) => _cellControl.SetCellValue(row, column, value);

        _findReplacePanel.FindNextRequested += (_, _) => FindNext();
        _findReplacePanel.FindPreviousRequested += (_, _) => FindPrevious();
        _findReplacePanel.ReplaceRequested += (_, _) => RunCommand(() => ReplaceNext());
        _findReplacePanel.ReplaceAllRequested += (_, _) => RunCommand(() => ReplaceAll());
        _findReplacePanel.CloseRequested += (_, _) => OnPanelClosed();
        _findReplacePanel.SearchTextChanged += (_, _) => RefreshSearch();
        _findReplacePanel.OptionsChanged += (_, _) => RefreshSearch();

        _cellControl.OpenDropdownRequested += (row, column, rule, bounds) => ShowValidationPicklist(row, column, rule, bounds);
        _cellControl.ValidationFailed += (row, column, result) => HandleValidationFailed(row, column, result);
        _cellControl.FilterDropdownRequested += (column, bounds) => RunCommand(() => ShowFilterDropdown(column, bounds));
    }

    private void ReportFilter(int column)
    {
        var sheet = _cellControl.Sheet;
        int shown = sheet.AutoFilter is { } filter
            ? Enumerable.Range(filter.Range.StartRow + 1, filter.Range.EndRow - filter.Range.StartRow).Count(row => !sheet.IsRowHidden(row)) : 0;
        SetStatus(sheet.AutoFilter?.GetColumn(column) is null
            ? $"Filter cleared on column {CellAddress.ColumnToLetters(column)}."
            : $"Filtered by column {CellAddress.ColumnToLetters(column)}: {shown} {(shown == 1 ? "row" : "rows")} shown.");
    }

    /// <summary>Changes the sheet on screen as one undoable operation.</summary>
    private void ChangeSheet(string label, Action<SheetModel> change) => _cellControl.Grid.Change(label, () => change(_cellControl.Sheet));

    /// <summary>
    /// Opens one editor for the current selection. An open one closes first, and asks when it has entries that were not
    /// applied.
    /// </summary>
    private void OpenEditor(CellsPanel editor, Action show)
    {
        if (!TryFinishEdits())
            return;

        SettlePanels(() =>
        {
            foreach (var open in _editors)
                open.Hide();
            show();
            MoveChildToFront(editor);
            RequestFocus(Session?.FocusedElement);
            Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
        });
    }

    /// <summary>
    /// Runs something that would close an editor. Entries that were not applied are only dropped when the user says so.
    /// </summary>
    /// <param name="stay">Runs when the user goes on editing instead.</param>
    private void SettlePanels(Action proceed, Action? stay = null)
    {
        var edited = Array.Find(_editors, e => e.HasEdits);
        if (edited is null)
        {
            proceed();
            return;
        }

        if (!TryGetDialogOwner(out var owner))
        {
            SetStatus($"“{edited.AccessibleName}” has entries that are not applied. Apply them or close the panel first.");
            stay?.Invoke();
            return;
        }

        Ask(owner, "Discard your entries?", $"“{edited.AccessibleName}” has entries that were not applied. Going on closes it without them.",
        [
            ("Discard entries", () =>
            {
                edited.Hide();
                SettlePanels(proceed, stay);
            }),
            ("Keep editing", () =>
            {
                // The tab strip may already show the worksheet that was asked for.
                RefreshWorksheetTabs();
                if (edited.IsPanelVisible)
                    edited.FocusFirst();
                stay?.Invoke();
            }),
        ], preferLast: true);
    }

    /// <summary>Closes everything that belongs to a worksheet which is no longer shown.</summary>
    private void HideSheetPanels()
    {
        foreach (var editor in _editors)
            editor.Hide();
        _validationPicklistPopup.Hide();
        _validationAlertCard.Hide();
    }

    private void OnPanelClosed()
    {
        // What was edited is on the sheet, so that is where the keyboard continues. A refused draft is still open there.
        RequestFocus(_cellControl.Grid.KeyboardTarget);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    /// <summary>
    /// Moves the focus, and keeps it there when the command came from a menu. A menu gives the focus back to where it
    /// was after it ran a command, which would take it away from the panel that the command opened.
    /// </summary>
    private void RequestFocus(UiElement? element)
    {
        if (element is null || Session is null)
            return;

        element.Focus();
        if (IsRunningFromMenu)
            _requestedFocus = element;
    }

    private bool IsRunningFromMenu => _menu.IsOpen || _worksheetMenu.IsOpen;

    private readonly HighlightSpeech _highlightSpeech = new();
    private bool _wasMenuOpen;

    private void OnInputDispatched(object? sender, UiInputEvent input)
    {
        if (_isLow) // What is shown depends on the focus then.
            Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
        ObserveRename(input);
        UpdateToolbarStop();

        // The menu takes Escape also when it is closed. Then the key leads back to the sheet, like everywhere else.
        if (!_wasMenuOpen && Session?.FocusedElement == _menu && CellsKeys.IsPress(input) && CellsKeys.Is(input, CellsKeys.Escape, "Escape"))
            ReturnToSheet();
        _wasMenuOpen = _menu.IsOpen;

        if (Session is not { } session || (_requestedFocus is null && _dialogFocus is null))
        {
            KeepFocusVisible();
            return;
        }

        // A menu command chosen with Space is followed by the space itself. Let it pass where it does nothing, instead of
        // typing it into the field that is about to get the focus.
        if (CellsKeys.IsPress(input) && CellsKeys.Is(input, CellsKeys.Space, "Space"))
        {
            session.SetFocus(this);
            return;
        }

        if (input.Kind == UiInputEventKind.TextInput)
            return;

        // A dialog is above everything, so its field comes first.
        var wanted = session.ModalElement is null ? _requestedFocus : _dialogFocus;
        _requestedFocus = null;
        _dialogFocus = null;
        if (wanted is { IsDisposed: false, CanFocus: true } && wanted.Session == session)
            session.SetFocus(wanted);
        KeepFocusVisible();
    }

    /// <summary>
    /// Makes sure that the keyboard works on something the user can see. A menu, for example, gives the focus back to where
    /// it was, and that may be closed by now, or behind the dialog that the menu opened.
    /// </summary>
    private void KeepFocusVisible()
    {
        if (Session is not { } session)
            return;

        if (session.ModalElement is { } modal)
        {
            if (!modal.ContainsFocus())
                new StandardFocusScope(session).MoveFocus(1, modal);
        }
        else if (session.FocusedElement is { } focused && IsHidden(focused))
        {
            _cellControl.Grid.KeyboardTarget.Focus();
        }
    }

    /// <summary>Whether a control of this view is not shown. Toolbar buttons that do not fit only lose their place.</summary>
    private bool IsHidden(UiElement control)
    {
        bool isHidden = control.Parent == _toolbar && control.Bounds.IsEmpty;
        for (var element = control; element is not null; element = element.Parent)
        {
            if (element == this)
                return isHidden;
            isHidden |= element.Visibility != UiVisibility.Visible;
        }

        return false; // it belongs to another window
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        if (Session is { } session)
        {
            session.InputDispatched += OnInputDispatched;
            session.InputDispatched += _highlightSpeech.OnInputDispatched;
        }
    }

    protected override void OnDetached()
    {
        if (Session is { } session)
        {
            session.InputDispatched -= OnInputDispatched;
            session.InputDispatched -= _highlightSpeech.OnInputDispatched;
        }
        base.OnDetached();
    }

    /// <summary>Closes the dialog, menu or panel in front. Returns false when there is none.</summary>
    public bool CloseFront()
    {
        if (OwnerWindow?.Session?.ModalElement is UiDialog dialog)
        {
            dialog.Cancel();
            return true;
        }

        return _menu.ClosePopup() || _worksheetMenu.ClosePopup() || _toolbar.CloseOverflow() || CloseFrontPanel();
    }

    /// <summary>Closes the front panel. Returns false when none is open.</summary>
    private bool CloseFrontPanel()
    {
        switch (Overlays.LastOrDefault(o => o.Visibility == UiVisibility.Visible))
        {
            case CellsPanel panel: panel.Hide(); return true;
            case FindReplacePanel find: find.Hide(); return true;
            case null: return false;
            default: _validationPicklistPopup.Hide(); return true;
        }
    }

    /// <summary>
    /// Places the open panels inside <paramref name="area"/>, which is everything below the menu. Nothing leaves it: a
    /// panel moves up over the toolbars first, and gets a scrolling body when even that is not enough.
    /// </summary>
    private void ArrangePanels(BRect area, double sheetTop, double footerTop)
    {
        double findBottom = sheetTop;
        if (_findReplacePanel.IsVisible)
        {
            double width = Math.Min(FindReplacePanel.PanelWidth, area.Width);
            double height = Math.Min(_findReplacePanel.GetPreferredHeight(width), area.Height);
            var bounds = new BRect(area.Right - width - 8, Fit(sheetTop + 4, height), width, height);
            bounds = new BRect(Math.Max(area.Left, bounds.X), bounds.Y, width, height);
            _findReplacePanel.Measure(new BSize(width, height));
            _findReplacePanel.Arrange(bounds);
            findBottom = bounds.Bottom;
        }

        foreach (var editor in _editors.Where(e => e.IsPanelVisible))
        {
            if (editor == _filterDropdownPopup)
            {
                // The column may have moved since the popup was opened.
                int header = _cellControl.Sheet.AutoFilter?.Range.StartRow ?? 0;
                if (_cellControl.Grid.TryGetFilterButtonBounds(header, _filterDropdownPopup.Column, out var button))
                    _filterDropdownPopup.MoveTo(button);
                Put(_filterDropdownPopup, _filterDropdownPopup.Place(area));
                continue;
            }

            var size = Natural(editor);
            bool atRight = editor == _noteEditPanel;
            double x = atRight ? area.Right - size.Width - 8 : area.Left + (area.Width - size.Width) / 2;
            double y = atRight && findBottom + size.Height <= area.Bottom ? findBottom + 4 : sheetTop + 8;
            Put(editor, new BRect(Math.Max(area.Left, x), Fit(y, size.Height), size.Width, size.Height));
        }

        if (_validationPicklistPopup.IsPopupVisible)
        {
            _validationPicklistPopup.MoveTo(CellGrid.GetDropdownButtonBounds(
                _cellControl.Grid.CellBounds(_validationPicklistPopup.TargetRow, _validationPicklistPopup.TargetCol)));
            var bounds = _validationPicklistPopup.ComputeDesiredBounds(area.Right, area.Bottom);
            _validationPicklistPopup.Measure(bounds.Size);
            _validationPicklistPopup.Arrange(bounds);
        }

        foreach (var message in new CellsPanel[] { _validationAlertCard, _messagePanel }.Where(m => m.IsPanelVisible))
        {
            var size = Natural(message);
            Put(message, new BRect(area.Left + (area.Width - size.Width) / 2, Fit(footerTop - size.Height - 6, size.Height), size.Width, size.Height));
        }

        BSize Natural(CellsPanel panel)
        {
            double width = Math.Min(panel.NaturalWidth, area.Width);
            return new BSize(width, Math.Min(panel.GetNaturalHeight(width), area.Height));
        }

        double Fit(double top, double height) => Math.Max(area.Top, Math.Min(top, area.Bottom - height));

        static void Put(CellsPanel panel, BRect bounds)
        {
            panel.Measure(bounds.Size);
            panel.Arrange(bounds);
        }
    }

    public void ShowNoteEditor(int row, int column) => OpenEditor(_noteEditPanel, () =>
        _noteEditPanel.Show(row, column, new CellAddress(row, column).Format(), _cellControl.Sheet.GetCellNote(row, column), _cellControl.Sheet));

    public void ToggleNoteEditor()
    {
        if (_noteEditPanel.IsPanelVisible)
        {
            SettlePanels(CloseNoteEditor);
            return;
        }

        var cell = ActiveCell;
        ShowNoteEditor(cell.Row, cell.Column);
    }

    public void CloseNoteEditor() => _noteEditPanel.Hide();

    public void DeleteSelectedNote()
    {
        if (_cellControl.SelectedCell is not { } cell)
            return;
        if (_noteEditPanel.TargetRow == cell.Row && _noteEditPanel.TargetColumn == cell.Column)
            _noteEditPanel.Hide();
        ChangeSheet("Delete note", sheet => sheet.ClearCellNote(cell.Row, cell.Column));
    }

    public void OpenHyperlinkDialog() => OpenEditor(_hyperlinkPanel, () =>
    {
        var cell = ActiveCell;
        _hyperlinkPanel.Show(cell.Row, cell.Column, cell.ToAddress(), _cellControl.Sheet[cell],
            _cellControl.Sheet.GetCellHyperlink(cell.Row, cell.Column), _workbook, _cellControl.Sheet);
    });

    public void CloseHyperlinkDialog() => _hyperlinkPanel.Hide();

    public void RemoveSelectedHyperlink()
    {
        var cell = ActiveCell;
        if (_hyperlinkPanel.TargetRow == cell.Row && _hyperlinkPanel.TargetColumn == cell.Column)
            _hyperlinkPanel.Hide();
        ChangeSheet("Remove link", sheet => sheet.ClearCellHyperlink(cell.Row, cell.Column));
    }

    private void ApplyHyperlink(int row, int column, string target, string? tooltip, string? displayText) => ChangeSheet("Link", sheet =>
    {
        // A link needs something to click on, so an empty cell shows the address. Places are easier to read without marks.
        string current = sheet[row, column];
        if (string.IsNullOrEmpty(displayText))
            displayText = current.Length > 0 ? current : CellLinks.IsAddress(target) ? target : target.Replace("#", "").Replace("'", "");

        // The text and the link are one edit. Replacing the text must not turn a number or formula that stays as it is.
        if (displayText != current)
            _cellControl.SetCellValue(row, column, displayText);
        sheet.SetCellHyperlink(row, column, new CellHyperlink(target, tooltip));
    });

    public CellRangeAddress GetSelectedOrActiveRange()
    {
        if (_cellControl.Grid.GetSelectedRange() is { } range)
            return new CellRangeAddress(new CellAddress(range.StartRow, range.StartCol), new CellAddress(range.EndRow, range.EndCol));
        var cell = new CellAddress(ActiveCell.Row, ActiveCell.Column);
        return new CellRangeAddress(cell, cell);
    }

    private CellPosition ActiveCell => _cellControl.SelectedCell ?? new CellPosition(0, 0);

    public void OpenConditionalFormatting(ConditionalFormatRuleType ruleType = ConditionalFormatRuleType.CellIs, ConditionalFormatOperator op = ConditionalFormatOperator.GreaterThan) =>
        OpenEditor(_conditionalFormatPanel, () => _conditionalFormatPanel.ShowForRange(GetSelectedOrActiveRange(), _cellControl.Sheet, ruleType, op));

    public void CloseConditionalFormatting() => _conditionalFormatPanel.Hide();

    public void ClearSelectedConditionalFormatting()
    {
        var range = GetSelectedOrActiveRange();
        if (_cellControl.Sheet.GetFormatsRescopedByClearing(range).Count > 0)
        {
            // Clearing would change how other cells look. The panel explains that and asks.
            OpenEditor(_conditionalFormatPanel, () =>
            {
                _conditionalFormatPanel.ShowForRange(range, _cellControl.Sheet);
                _conditionalFormatPanel.Clear();
            });
            return;
        }

        bool cleared = false;
        ChangeSheet("Clear conditional formatting", sheet => cleared = sheet.ClearConditionalFormats(range));
        SetStatus(cleared ? $"Cleared formatting rules on {CellRanges.Describe(range)}." : $"There are no formatting rules on {CellRanges.Describe(range)}.");
    }

    public void ClearAllConditionalFormatting()
    {
        ChangeSheet("Clear conditional formatting", sheet => sheet.ClearConditionalFormats());
        SetStatus("Cleared all formatting rules on this worksheet.");
    }

    public void OpenDataValidation() => OpenEditor(_dataValidationPanel, () =>
    {
        var range = GetSelectedOrActiveRange();
        _dataValidationPanel.ShowForRange(range, _cellControl.Sheet, _cellControl.Sheet.GetDataValidation(range.StartRow, range.StartCol));
    });

    public void CloseDataValidation() => _dataValidationPanel.Hide();

    public void ClearSelectedDataValidation()
    {
        var range = GetSelectedOrActiveRange();
        ChangeSheet("Clear data validation", sheet => sheet.ClearDataValidations(range));
        SetStatus($"Cleared data validation on {range.Format()}");
    }

    public void ShowValidationPicklist(int row, int col, DataValidation dv, BRect btnBounds)
    {
        var items = DataValidationEngine.GetValidationListItems(_cellControl.Sheet, row, col, dv);
        if (items.Count == 0)
        {
            SetStatus("The list for this cell is empty.");
            return;
        }

        _validationPicklistPopup.Show(row, col, items, btnBounds, _cellControl.Sheet[row, col]);
        MoveChildToFront(_validationPicklistPopup);
        RequestFocus(_validationPicklistPopup);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    public void HandleValidationFailed(int row, int col, ValidationResult res)
    {
        LastValidationError = res.ErrorMessage;
        LastValidationResult = res;
        SetStatus($"{new CellPosition(row, col).ToAddress()}: {res.ErrorTitle}. {res.ErrorMessage}");
        _validationAlertCard.Show(res);
        MoveChildToFront(_validationAlertCard);
        RequestFocus(_validationAlertCard.CloseButton);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    public void OpenSortDialog()
    {
        var range = GetSelectedOrActiveRange();
        if (range.Start == range.End)
            range = _cellControl.Sheet.GetDataRegion(new CellPosition(range.StartRow, range.StartCol));
        if (range.StartRow == range.EndRow)
        {
            SetStatus("Select at least two rows to sort, or a cell in a table.");
            return;
        }

        OpenEditor(_sortDialog, () => _sortDialog.Show(_cellControl.Sheet, range));
    }

    public void CloseSortDialog() => _sortDialog.Hide();

    public void ShowFilterDropdown(int column, BRect btnBounds) =>
        OpenEditor(_filterDropdownPopup, () => _filterDropdownPopup.Show(_cellControl.Sheet, column, btnBounds));

    public void ToggleAutoFilter()
    {
        _filterDropdownPopup.Hide(); // It belongs to the filter that is about to go.
        _cellControl.ToggleAutoFilter();
        SetStatus(_cellControl.Sheet.AutoFilter is { } filter ? $"AutoFilter enabled on {CellRanges.Describe(filter.Range)}" : "AutoFilter removed");
    }

    public void QuickSortActiveColumn(bool ascending)
    {
        long before = _workbook.History.Revision;
        string column = CellAddress.ColumnToLetters(ActiveCell.Column), order = ascending ? "A to Z" : "Z to A";
        _cellControl.QuickSort(ActiveCell.Column, ascending);
        SetStatus(_workbook.History.Revision != before ? $"Sorted Column {column} {order}"
            : $"Column {column} is already sorted {order}. The first row counts as a header; Data > Sort can include it.");
    }

    public void ClearActiveFilter()
    {
        if (_cellControl.Sheet.AutoFilter is null)
            return;
        int column = ActiveCell.Column;
        ChangeSheet("Clear filter", sheet => sheet.ClearFilter(column));
        SetStatus($"Cleared filter on column {CellAddress.ColumnToLetters(column)}");
    }

    public void ReapplyFilters()
    {
        if (_cellControl.Sheet.AutoFilter is null)
            return;
        ChangeSheet("Reapply filter", sheet => sheet.ReapplyFilters());
        SetStatus("Reapplied all filters");
    }
}
