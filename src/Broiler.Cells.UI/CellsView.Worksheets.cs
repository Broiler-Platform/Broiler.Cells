using Broiler.Cells.Core;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.Input.Mouse;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.Menu;
using Broiler.UI.Menu.Standard;
using Broiler.UI.Standard;
using Broiler.UI.TabView.Standard;

namespace Broiler.Cells.UI;

/// <summary>Worksheets: the tab strip, switching, and the commands that add, rename and remove them.</summary>
public partial class CellsView
{
    private readonly StandardTabView _sheetTabs = new() { HeaderHeight = 30, AccessibleName = "Worksheets", ToolTipText = "Worksheets (F2 renames the current one)" };
    private readonly StandardButton _previousSheet = new() { Text = "‹", AccessibleName = "Previous worksheet", ToolTipText = "Previous worksheet (Ctrl+PageUp)" };
    private readonly StandardButton _nextSheet = new() { Text = "›", AccessibleName = "Next worksheet", ToolTipText = "Next worksheet (Ctrl+PageDown)" };
    private readonly StandardButton _addSheet = new() { Text = "+", AccessibleName = "Add worksheet", ToolTipText = "Add worksheet" };
    private readonly StandardButton _renameSheet = new() { Text = "Rename", AccessibleName = "Rename worksheet", ToolTipText = "Rename worksheet (F2 on the tab)" };
    private readonly StandardButton _removeSheet = new() { Text = "Remove", AccessibleName = "Remove worksheet", ToolTipText = "Remove worksheet" };
    private readonly StandardButton _sheetActions = new() { Text = "⋯", AccessibleName = "Worksheet actions", ToolTipText = "Add, rename or remove a worksheet" };
    private readonly StandardEdit _sheetName = new() { AccessibleName = "Worksheet name", ToolTipText = "New name (Enter to rename, Esc to keep the old one)", Visibility = UiVisibility.Collapsed };
    private readonly StandardMenu _worksheetMenu = new() { PresentationMode = UiMenuPresentationMode.ContextMenu, AccessibleName = "Worksheet actions" };
    // Selections by worksheet. Those of removed worksheets stay, because Undo can bring the worksheets back.
    private readonly Dictionary<string, WorksheetSelection> _sheetSelections = [];
    private WorksheetModel? _displayedWorksheet;
    private bool _isShowingWorksheet;
    private string? _pendingRemoval;
    private double _tabsWidth = 440;
    private bool _updatingTabs;
    private UiTimestamp _lastTabPress;
    private string? _lastTabPressed;

    public WorkbookModel Workbook => _workbook;
    public StandardTabView WorksheetTabs => _sheetTabs;

    /// <summary>The field that replaces the tab while a worksheet is being renamed.</summary>
    public StandardEdit WorksheetNameEdit => _sheetName;
    public bool IsRenamingWorksheet => _sheetName.Visibility == UiVisibility.Visible;

    private void AddWorksheetBar()
    {
        foreach (var element in new UiElement[] { _previousSheet, _nextSheet, _sheetTabs, _sheetName, _addSheet, _renameSheet, _removeSheet, _sheetActions, _worksheetMenu })
            AddChild(element);

        _sheetTabs.SelectionChanged += (_, _) =>
        {
            if (!_updatingTabs && _sheetTabs.SelectedTab is { } tab)
                RunCommand(() => SelectWorksheet(IndexOf(tab.Id)));
        };
        _sheetTabs.Reordering += (_, e) => e.Cancel = true;
        _sheetTabs.CloseRequested += (_, e) => RunCommand(() =>
        {
            SelectWorksheet(IndexOf(e.Id));
            RequestRemoveWorksheet();
        });
        _previousSheet.Clicked += (_, _) => RunCommand(() => StepWorksheet(-1));
        _nextSheet.Clicked += (_, _) => RunCommand(() => StepWorksheet(1));
        _addSheet.Clicked += (_, _) => RunCommand(AddWorksheet);
        _renameSheet.Clicked += (_, _) => RunCommand(BeginRenameWorksheet);
        _removeSheet.Clicked += (_, _) => RunCommand(RequestRemoveWorksheet);
        _sheetActions.Clicked += (_, _) => OpenWorksheetMenu(_sheetActions.Bounds);
        _sheetName.Submitted += (_, _) => FinishRename(keepOpenOnError: true);

        _dispatcher.Add(new StandardCommand("worksheet.add", () => RunCommand(AddWorksheet)));
        _dispatcher.Add(new StandardCommand("worksheet.rename", () => RunCommand(BeginRenameWorksheet)));
        _dispatcher.Add(new StandardCommand("worksheet.remove", () => RunCommand(AskToRemoveWorksheet)));
        _dispatcher.Add(new StandardCommand("worksheet.previous", () => RunCommand(() => StepWorksheet(-1))));
        _dispatcher.Add(new StandardCommand("worksheet.next", () => RunCommand(() => StepWorksheet(1))));
        _worksheetMenu.CommandDispatcher = _dispatcher;
        _worksheetMenu.SetItems([
            new UiMenuItem("worksheet.rename", "Rename…") { AccessKey = 'R', Accelerator = "F2", CommandName = "worksheet.rename" },
            new UiMenuItem("worksheet.remove", "Remove…") { AccessKey = 'D', CommandName = "worksheet.remove" },
            new UiMenuItem("worksheet.add", "Add worksheet") { AccessKey = 'A', CommandName = "worksheet.add" },
            new UiMenuItem("worksheet.sep", "") { IsSeparator = true },
            new UiMenuItem("worksheet.previous", "Previous worksheet") { AccessKey = 'P', Accelerator = "Ctrl+PageUp", CommandName = "worksheet.previous" },
            new UiMenuItem("worksheet.next", "Next worksheet") { AccessKey = 'N', Accelerator = "Ctrl+PageDown", CommandName = "worksheet.next" },
        ]);
    }

    private int IndexOf(string worksheetId) => _workbook.Sheets.ToList().FindIndex(s => s.Id == worksheetId);

    /// <summary>Install a complete document, including imported worksheets and metadata.</summary>
    public void SetDocument(SheetModel sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        StopObservingWorkbook();
        HideSheetPanels();
        _workbook = sheet.Workbook ?? new WorkbookModel(sheet);
        _workbook.StructureChanged += WorkbookStructureChanged;
        _workbook.SelectionChanged += WorkbookSelectionChanged;
        _workbook.ModifiedChanged += OnModifiedChanged;
        _workbook.History.Changed += OnHistoryChanged;
        _displayedWorksheet = null;
        _sheetSelections.Clear();
        ShowWorksheet();
        RefreshWorksheetTabs();
        RefreshHistoryCommands();
        UpdateTitle();
    }

    private void StopObservingWorkbook()
    {
        if (_workbook is null)
            return;
        _workbook.StructureChanged -= WorkbookStructureChanged;
        _workbook.SelectionChanged -= WorkbookSelectionChanged;
        _workbook.ModifiedChanged -= OnModifiedChanged;
        _workbook.History.Changed -= OnHistoryChanged;
    }

    private void OnModifiedChanged(object? sender, EventArgs args) => UpdateTitle();

    public void SelectWorksheet(int index)
    {
        CommitWorksheetEdit();
        if (index == _workbook.SelectedIndex)
            return;
        SettlePanels(() => _workbook.Select(index));
        if (_workbook.SelectedIndex != index)
            RefreshWorksheetTabs();
    }

    private void StepWorksheet(int step) =>
        SelectWorksheet((_workbook.SelectedIndex + step + _workbook.Sheets.Count) % _workbook.Sheets.Count);

    public void AddWorksheet()
    {
        CommitWorksheetEdit();
        SettlePanels(() => _workbook.Add());
    }

    public void RenameWorksheet(string name)
    {
        CommitWorksheetEdit();
        _workbook.Rename(_workbook.SelectedIndex, name);
        SetStatus("Worksheet renamed. Formulas that refer to the old name show an error until they are changed.");
    }

    public void RemoveWorksheet()
    {
        if (_workbook.Sheets.Count == 1)
            throw new InvalidOperationException("A workbook needs at least one worksheet.");

        CommitWorksheetEdit();
        SettlePanels(() =>
        {
            string name = _workbook.SelectedSheet.Name;
            _workbook.Remove(_workbook.SelectedIndex);
            SetStatus($"Removed worksheet “{name}”. Undo brings it back.");
        });
    }

    /// <summary>Removes the worksheet on the second press of its button. Anything else in between keeps it.</summary>
    private void RequestRemoveWorksheet()
    {
        if (_workbook.Sheets.Count == 1 || _pendingRemoval == _workbook.SelectedSheet.Id)
        {
            EndRemovalRequest();
            RemoveWorksheet();
            return;
        }

        _pendingRemoval = _workbook.SelectedSheet.Id;
        _removeSheet.Text = "Confirm remove";
        _removeSheet.AccessibleName = $"Confirm: remove worksheet {_workbook.SelectedSheet.Name}";
        SetQuestion($"Remove worksheet “{_workbook.SelectedSheet.Name}” and everything on it? Choose Confirm remove, or select another worksheet to keep it. Undo brings it back.");
    }

    private void EndRemovalRequest()
    {
        _pendingRemoval = null;
        _removeSheet.Text = "Remove";
        _removeSheet.AccessibleName = "Remove worksheet";
        SetQuestion(null);
    }

    private void AskToRemoveWorksheet()
    {
        if (_workbook.Sheets.Count == 1)
        {
            RemoveWorksheet();
            return;
        }

        if (!TryGetDialogOwner(out var owner))
            return;
        Ask(owner, "Remove worksheet?", $"Remove “{_workbook.SelectedSheet.Name}” and everything on it? Undo brings it back.",
            [("Remove worksheet", () => RunCommand(RemoveWorksheet)), ("Keep worksheet", () => { })], preferLast: true);
    }

    private void OpenWorksheetMenu(BRect anchor)
    {
        _worksheetMenu.Items.First(i => i.Id == "worksheet.remove").IsEnabled = _workbook.Sheets.Count > 1;
        _worksheetMenu.PopupAnchorBounds = anchor;
        MoveChildToFront(_worksheetMenu);
        _worksheetMenu.OpenPopup();
    }

    /// <summary>Turns the current tab into a field with its name.</summary>
    public void BeginRenameWorksheet()
    {
        CommitWorksheetEdit();
        _sheetName.Text = _workbook.SelectedSheet.Name;
        _sheetName.Visibility = UiVisibility.Visible;
        _sheetName.SelectAll();
        RequestFocus(_sheetName);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private void FinishRename(bool keepOpenOnError)
    {
        if (!IsRenamingWorksheet)
            return;

        try
        {
            if (_sheetName.Text.Trim() != _workbook.SelectedSheet.Name)
                RenameWorksheet(_sheetName.Text);
            EndRename();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SetStatus(error.Message);
            Session?.AnnounceStatus(_sheetName, error.Message);
            if (!keepOpenOnError)
                EndRename();
        }
    }

    private void EndRename()
    {
        if (!IsRenamingWorksheet)
            return;

        bool hadFocus = Session?.FocusedElement == _sheetName;
        _sheetName.Visibility = UiVisibility.Collapsed;
        if (hadFocus)
            _sheetTabs.Focus();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    /// <summary>Starts a rename on a double click of a tab, and ends one when the focus goes elsewhere.</summary>
    private void ObserveRename(UiInputEvent input)
    {
        if (IsRenamingWorksheet && Session?.FocusedElement is { } focused && focused != _sheetName && focused != _renameSheet && _requestedFocus is null)
            FinishRename(keepOpenOnError: false);

        if (input.Kind != UiInputEventKind.PointerButton || input.MouseButtonTransition != MouseButtonTransition.Down)
            return;

        bool onTab = _sheetTabs.SelectedIndex >= 0 && _sheetTabs.GetTabHeaderBounds(_sheetTabs.SelectedIndex).Contains(input.Position)
            && !IsBehindDialog && !Overlays.Any(o => o.Visibility == UiVisibility.Visible && o.Bounds.Contains(input.Position));
        if (!onTab)
        {
            _lastTabPressed = null;
            return;
        }

        if (input.MouseButton == MouseButton.Right)
        {
            OpenWorksheetMenu(_sheetTabs.GetTabHeaderBounds(_sheetTabs.SelectedIndex));
            return;
        }

        var now = Session!.Clock.Now;
        string id = _workbook.SelectedSheet.Id;
        if (_lastTabPressed == id && now.Elapsed - _lastTabPress.Elapsed < TimeSpan.FromMilliseconds(400))
        {
            _lastTabPressed = null;
            RunCommand(BeginRenameWorksheet);
            return;
        }

        _lastTabPressed = id;
        _lastTabPress = now;
    }

    private void WorkbookStructureChanged(object? sender, EventArgs args)
    {
        EndRemovalRequest();
        EndRename();
        foreach (var editor in _editors.Where(e => e.IsPanelVisible))
            editor.RefreshHeading();
        RefreshWorksheetTabs();
    }

    private void WorkbookSelectionChanged(object? sender, EventArgs args)
    {
        ShowWorksheet();
        RefreshWorksheetTabs();
    }

    /// <summary>
    /// Notes the selection whenever it changes, and not only when the worksheet is left. A worksheet that is removed is
    /// already gone when the view hears about it.
    /// </summary>
    private void RememberSelection()
    {
        if (!_isShowingWorksheet && _displayedWorksheet is { } shown && ReferenceEquals(_cellControl.Sheet, shown.Sheet) && _cellControl.Grid.CaptureSelection() is { } selection)
            _sheetSelections[shown.Id] = selection;
    }

    private void ShowWorksheet()
    {
        // Whoever switched the worksheet, an editor for the old one must not stay open.
        if (_displayedWorksheet is not null && _displayedWorksheet != _workbook.SelectedSheet)
            HideSheetPanels();
        EndRemovalRequest();
        EndRename();

        _displayedWorksheet = _workbook.SelectedSheet;
        _isShowingWorksheet = true;
        try
        {
            _cellControl.SetSheet(_displayedWorksheet.Sheet);
            if (_sheetSelections.TryGetValue(_displayedWorksheet.Id, out var selection))
                _cellControl.Grid.RestoreSelection(selection);
            else
                _cellControl.SelectCell(new CellPosition(0, 0));
        }
        finally { _isShowingWorksheet = false; }
        RememberSelection();

        _reportedFormulaIssues = string.Empty;
        SetStatus($"Worksheet: {_displayedWorksheet.Name} ({_workbook.SelectedIndex + 1}/{_workbook.Sheets.Count}); supported formulas calculate automatically.");
        UpdateCalculationStatus();
        RefreshActiveCell();
        RefreshSearch();
        Invalidate(UiInvalidationKind.Measure);
    }

    private void RefreshWorksheetTabs()
    {
        var page = GetTabPage();
        _updatingTabs = true;
        try
        {
            if (!_sheetTabs.Tabs.Select(t => (t.Id, t.Header)).SequenceEqual(page))
            {
                foreach (var tab in _sheetTabs.Tabs.ToArray()) _sheetTabs.RemoveTab(tab.Id);
                foreach (var (id, header) in page) _sheetTabs.AddTab(id, header);
                Invalidate(UiInvalidationKind.Measure);
            }

            _sheetTabs.SelectTab(_workbook.SelectedSheet.Id);
        }
        finally { _updatingTabs = false; }
        _previousSheet.IsEnabled = _nextSheet.IsEnabled = _workbook.Sheets.Count > 1;
    }

    /// <summary>
    /// The tabs to show: as many worksheets as fit into the bar side by side, in pages, and the page that holds the current
    /// one. A name is only shortened when it does not fit alone.
    /// </summary>
    private (string Id, string Header)[] GetTabPage()
    {
        int first = 0, count = 0;
        double used = 0;
        for (int i = 0; i < _workbook.Sheets.Count; i++)
        {
            double width = TabWidth(_workbook.Sheets[i].Name);
            if (i > first && used + width > _tabsWidth)
            {
                if (i > _workbook.SelectedIndex)
                    break;
                (first, used) = (i, 0);
            }

            used += width;
            count = i - first + 1;
        }

        return [.. _workbook.Sheets.Skip(first).Take(count).Select(s => (s.Id, Shorten(s.Name)))];

        double TabWidth(string name) => Math.Max(48, BTextMeasurer.MeasureAdvance(name, _sheetTabs.Font) + _sheetTabs.HeaderPaddingX * 2);

        string Shorten(string name)
        {
            string text = name;
            for (int length = name.Length - 1; length > 0 && TabWidth(text) > _tabsWidth; length--)
                text = name[..length] + "…";
            return text;
        }
    }
}
