using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Broiler.Cells.Controls;
using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Text;
using Broiler.Input.Keyboard;
using Broiler.UI;
using Broiler.UI.AboutDialog.Standard;
using Broiler.UI.Button;
using Broiler.UI.Button.Standard;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Dialog;
using Broiler.UI.FileDialog;
using Broiler.UI.FileDialog.Standard;
using Broiler.UI.Label.Standard;
using Broiler.UI.Menu;
using Broiler.UI.Menu.Standard;
using Broiler.UI.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.TabView.Standard;
using Broiler.UI.Toolbar;
using Broiler.UI.Toolbar.Standard;
using Broiler.UI.Window;
using Broiler.UI.Window.Standard;
using Broiler.Documents;
using Broiler.Documents.Html;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Pagination;
using Broiler.UI.PrintDialog;
using Broiler.UI.PrintDialog.Standard;
namespace Broiler.Cells.UI;

/// <summary>
/// The main spreadsheet view combining Menu bar, Toolbar, Cell-Edit-Line,
/// Cell grid, and Status bar.
/// </summary>
/// <remarks>
/// The parts live in files of their own: Documents (open, save, close), Worksheets, Panels (floating editors), Search,
/// History (undo and redo), Status (the footer) and Layout (placement, shortcuts and focus order).
/// </remarks>
public partial class CellsView : UiElement
{
    public static readonly BColor Canvas = CellsPalette.Canvas;
    public static readonly StandardThemeTokens Theme = StandardThemeTokens.Light with
    {
        Surface = BColor.FromArgb(255, 255, 255, 255),
        Text = BColor.FromArgb(255, 30, 42, 54),
        TextMuted = BColor.FromArgb(255, 95, 110, 125),
        Border = BColor.FromArgb(255, 204, 210, 216),
        Accent = BColor.FromArgb(255, 42, 115, 197),
        FocusRing = BColor.FromArgb(255, 42, 115, 197),
        FontBody = new BFontStyle("Segoe UI", 14),
    };
    private readonly StandardMenu _menu;
    private readonly StandardToolbar _toolbar;
    private readonly CellEditLine _cellEditLine;
    private readonly CellControl _cellControl;
    private readonly StandardCommandDispatcher _dispatcher;
    private readonly bool _compactMode;
    private readonly Action<string>? _fileAction;
    private readonly Action<string>? _webAction;
    private readonly IUiPrintHost? _printHost;
    private bool _printing;
    private WorkbookModel _workbook = null!;

    private const string CustomFormat = "\0custom";
    private readonly ChoiceList<CellEntryMode> _entryMode = new("Cell entry mode", "How typed text is understood", [
        (CellEntryMode.Auto, "Auto"), (CellEntryMode.Formula, "Formula"), (CellEntryMode.Text, "Text"), (CellEntryMode.Number, "Number"),
        (CellEntryMode.Date, "Date"), (CellEntryMode.Boolean, "Boolean"), (CellEntryMode.Error, "Error")]);
    private readonly ChoiceList<string> _preset = new("Number format preset", "How numbers in the selected cells are shown", [
        .. CellFormatUtility.Presets.Select(p => (p.Format ?? "General", p.Name)), (CustomFormat, "Custom")]);
    private readonly StandardButton _applyValueButton = new() { Text = "Apply value", ToolTipText = "Read the cell's content again in the chosen entry mode", Font = PanelControls.Font, PaddingX = 6, PaddingY = 2 };
    private readonly StandardButton _calculateButton = new() { Text = "Calculate as formula", ToolTipText = "Calculate the expression you typed instead of keeping it as text", Font = PanelControls.Font, PaddingX = 6, PaddingY = 2, Visibility = UiVisibility.Collapsed };
    private readonly StandardEdit _numberFormat = new() { Text = "General", AccessibleName = "Number format code", ToolTipText = "Number format code, such as #,##0.00 (Enter to apply)", Font = PanelControls.Font, PaddingX = 6, PaddingY = 2 };
    private readonly StandardButton _applyFormatButton = new() { Text = "Apply format", ToolTipText = "Use the number format code on the selected cells", Font = PanelControls.Font, PaddingX = 6, PaddingY = 2 };
    private readonly Dictionary<StandardButton, Action<BRenderList, BRect, BColor>> _toolIcons = [];
    private (StandardButton Button, string Name, Func<bool> IsOn)[] _toggles = [];

    public CellsView(SheetModel sheet, bool compactMode = false, Action<string>? fileAction = null, Action<string>? webAction = null, IUiPrintHost? printHost = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        _compactMode = compactMode;
        _fileAction = fileAction;
        _webAction = webAction;
        _printHost = printHost;
        AccessibleName = ApplicationName;
        _dispatcher = new StandardCommandDispatcher();
        AddCommands();
        _toolbar = CreateToolbar();
        _menu = CreateMenu(webAction);
        _menu.AccessibleName = "Main menu";
        _menu.Focusable = true; // The toolkit opens the menu with the keyboard, but only once it has the focus.
        _cellControl = new CellControl(sheet, isEditingEnabled: true, areHeadersVisible: true);
        _cellControl.Grid.ApplicationKeys = HandleShortcut;
        _cellEditLine = new CellEditLine();
        _cellEditLine.Attach(_cellControl);

        // The order of the children is the order of Tab, and later ones are drawn above earlier ones.
        foreach (var element in new UiElement[] { _menu, _toolbar, _cellEditLine, _entryMode.Element, _applyValueButton, _calculateButton,
            _preset.Element, _numberFormat, _applyFormatButton, _cellControl })
            AddChild(element);
        AddWorksheetBar();
        AddFooter();
        AddPanels();

        _cellControl.SelectedCellChanged += (_, _) => RefreshActiveCell();
        _cellControl.SelectionChanged += (_, _) =>
        {
            RememberSelection();
            UpdateSelectionSummary();
            _validationPicklistPopup.Hide(); // The list belongs to the cell that was active.
        };
        _cellControl.Grid.ContentChanged += (_, _) =>
        {
            RefreshActiveCell();
            UpdateCalculationStatus();
            RefreshSearch();
        };
        _cellControl.Grid.DraftChanged += (_, _) => HideCalculationOffer();
        _cellControl.Grid.ExpressionKeptAsText += (_, cell) => OfferCalculation(cell);
        _cellControl.Grid.InputRejected += (_, message) => SetStatus(message);
        _cellControl.HyperlinkNavigated += (_, e) => FollowLink(e);
        _entryMode.Chosen += SetEntryMode;
        _preset.Chosen += format => RunCommand(() => ChooseFormat(format));
        _applyValueButton.Clicked += (_, _) => RunCommand(() => ApplySelectedInput(_cellEditLine.Text));
        _calculateButton.Clicked += (_, _) => RunCommand(CalculateActiveCell);
        _applyFormatButton.Clicked += (_, _) => RunCommand(() => ApplySelectedNumberFormat(_numberFormat.Text));
        _numberFormat.Submitted += (_, _) => RunCommand(() => ApplySelectedNumberFormat(_numberFormat.Text));

        _entryMode.Show(EntryMode);
        _openViews.Add(this);
        SetDocument(sheet);
        if (CellsSample.IsExample(_workbook))
            SetStatus(CellsSample.Notice);
    }

    public StandardMenu Menu => _menu;
    public StandardToolbar Toolbar => _toolbar;
    public CellEditLine CellEditLine => _cellEditLine;
    public CellControl CellControl => _cellControl;
    public StandardCommandDispatcher CommandDispatcher => _dispatcher;
    public UiWindow? OwnerWindow { get; set; }
    public Action<Uri>? OpenUrl { get; set; }
    public Func<BSize>? ViewportProvider { get; set; }

    /// <summary>Returns true when the host handles a clipboard command.</summary>
    public Func<string, bool>? ClipboardCommand { get; set; }

    /// <summary>Raised when the application may end. Unsaved work has been dealt with by then.</summary>
    public event EventHandler? ExitRequested;
    public event EventHandler<string>? TitleChanged;

    private void AddCommands()
    {
        void Add(string id, Action action) => _dispatcher.Add(new StandardCommand(id, () => RunCommand(action)));

        Add("file.new", NewDocument);
        Add("file.open", () => _ = OpenDocumentAsync());
        Add("file.save", SaveDocument);
        Add("file.save-as", () => _ = SaveDocumentAsAsync());
        Add("file.export-pdf", () => _ = ExportPdfAsync());
        Add("file.print", ShowPrintDialog);
        Add("file.close", CloseDocument);
        Add("file.exit", ExitApplication);
        Add("edit.undo", () => Undo());
        Add("edit.redo", () => Redo());
        Add("edit.cut", CutSelection);
        Add("edit.copy", CopySelection);
        Add("edit.paste", PasteSelection);
        Add("edit.clear", ClearSelection);
        Add("edit.find", ShowFind);
        Add("edit.replace", ShowReplace);
        Add("edit.find-next", () => FindNext());
        Add("edit.find-previous", () => FindPrevious());
        Add("edit.insert-note", ToggleNoteEditor);
        Add("edit.delete-note", DeleteSelectedNote);
        Add("edit.remove-hyperlink", RemoveSelectedHyperlink);
        Add("edit.fill-down", () => FillDown());
        Add("edit.fill-right", () => FillRight());
        Add("insert.hyperlink", OpenHyperlinkDialog);
        Add("help.about", () => ShowAbout());
        Add("help.info", () => ShowAbout());
        Add("format.bold", ToggleBoldSelected);
        Add("format.italic", ToggleItalicSelected);
        Add("format.underline", ToggleUnderlineSelected);
        Add("format.align-left", () => SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Left));
        Add("format.align-center", () => SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Center));
        Add("format.align-right", () => SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Right));
        Add("format.fill", () => ToggleSelectedFill(HighlightFill));
        Add("format.merge", ToggleMergeSelected);
        Add("format.appearance", OpenCellAppearance);
        Add("format.wrap-text", ToggleWrapTextSelected);
        Add("format.number.general", () => ApplySelectedNumberFormat(CellFormatPresets.General));
        Add("format.number.integer", () => ApplySelectedNumberFormat(CellFormatPresets.Integer));
        Add("format.number.decimal", () => ApplySelectedNumberFormat(CellFormatPresets.Decimal2));
        Add("format.number.currency", () => ApplySelectedNumberFormat(CellFormatPresets.Currency));
        Add("format.number.percentage", () => ApplySelectedNumberFormat(CellFormatPresets.Percentage));
        Add("format.number.short-date", () => ApplySelectedNumberFormat(CellFormatPresets.ShortDate));
        Add("format.number.long-date", () => ApplySelectedNumberFormat(CellFormatPresets.LongDate));
        Add("format.number.time", () => ApplySelectedNumberFormat(CellFormatPresets.Time));
        Add("format.number.datetime", () => ApplySelectedNumberFormat(CellFormatPresets.DateTime));
        Add("format.number.scientific", () => ApplySelectedNumberFormat(CellFormatPresets.Scientific));
        Add("format.number.text", () => ApplySelectedNumberFormat("@"));
        Add("format.number.increase-decimal", () => AdjustSelectedDecimals(1));
        Add("format.number.decrease-decimal", () => AdjustSelectedDecimals(-1));
        foreach (var choice in RuleChoices.ConditionalFormats)
            Add("format.conditional." + choice.Command, () => OpenConditionalFormatting(choice.Rule.Type, choice.Rule.Operator));
        Add("format.conditional.clear-selected", ClearSelectedConditionalFormatting);
        Add("format.conditional.clear-all", ClearAllConditionalFormatting);
        Add("format.conditional.manage", () => OpenConditionalFormatting());
        Add("data.recalculate", RecalculateWorkbook);
        Add("data.validation", OpenDataValidation);
        Add("data.validation.clear", ClearSelectedDataValidation);
        Add("data.sort-az", () => QuickSortActiveColumn(ascending: true));
        Add("data.sort-za", () => QuickSortActiveColumn(ascending: false));
        Add("data.sort", OpenSortDialog);
        Add("data.filter", ToggleAutoFilter);
        Add("data.filter.clear", ClearActiveFilter);
        Add("data.filter.reapply", ReapplyFilters);
        Add("data.group", GroupSelection);
        Add("data.ungroup", UngroupSelection);
        Add("data.show-detail", ShowDetailSelection);
        Add("data.hide-detail", HideDetailSelection);
        Add("view.toggle-gridlines", ToggleGridlines);
        Add("view.freeze-panes", ToggleFreezePanes);
        Add("view.unfreeze-panes", UnfreezePanes);
        Add("view.split", ToggleSplit);
        Add("view.split-horizontal", SplitHorizontal);
        Add("view.split-vertical", SplitVertical);
        Add("view.split-remove", RemoveSplit);
        Add("window.new-window", () => _ = OpenNewWindow());
    }

    /// <summary>
    /// Runs a command that a user started. What cannot be done is explained in the footer instead of ending the program.
    /// </summary>
    private void RunCommand(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or FormatException)
        {
            RefreshWorksheetTabs();
            SetStatus(error.Message);
            Session?.AnnounceStatus(this, error.Message);
        }
    }

    /// <summary>Finishes what is being typed. A refused draft stays open, and the reason is shown.</summary>
    private bool TryFinishEdits()
    {
        if (_cellControl.CommitEdit())
            return true;
        SetStatus(_cellControl.Grid.LastInputError ?? "The value in the active cell is not valid.");
        return false;
    }

    private void CommitWorksheetEdit()
    {
        if (!_cellControl.CommitEdit())
            throw new InvalidOperationException(_cellControl.Grid.LastInputError ?? "The value in the active cell is not valid.");
    }

    public void RecalculateWorkbook()
    {
        CommitWorksheetEdit();
        foreach (var worksheet in _workbook.Sheets) worksheet.Sheet.Recalculate();
        UpdateCalculationStatus();
        Invalidate(UiInvalidationKind.Render | UiInvalidationKind.Semantic);
    }

    private CellContent ActiveContent => _cellControl.Sheet.GetContent(ActiveCell.Row, ActiveCell.Column);

    /// <summary>Shows the active cell's number format and styles in the controls that change them.</summary>
    private void RefreshActiveCell()
    {
        string? format = ActiveContent.NumberFormat;
        if (Session?.FocusedElement != _numberFormat)
            _numberFormat.Text = format ?? "General";
        ShowPreset(format);

        UpdateToggles();
        HideCalculationOffer();
        UpdateSelectionSummary();
        RefreshSearch();
    }

    /// <summary>Marks the formatting buttons whose style the active cell has, in color and in the accessible name.</summary>
    private void UpdateToggles()
    {
        foreach (var (button, name, isOn) in _toggles)
        {
            // The theme decides what a plain button looks like. This one is never marked.
            bool on = isOn();
            button.Background = on ? CellsPalette.AccentLight : _undoButton.Background;
            button.BorderColor = on ? CellsPalette.Accent : _undoButton.BorderColor;
            button.AccessibleName = on ? $"{name}, on" : name;
        }
    }

    private void ShowPreset(string? format) => _preset.Show(
        CellFormatUtility.Presets.Where(p => string.Equals(p.Format ?? "General", format ?? "General", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Format ?? "General").FirstOrDefault(CustomFormat));

    public CellEntryMode EntryMode => _cellControl.Grid.EntryMode;
    public void SetEntryMode(CellEntryMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        _cellControl.Grid.EntryMode = mode;
        _entryMode.Show(mode);
        SetStatus(mode == CellEntryMode.Formula ? "Formula entry: begin with =. Supported formulas calculate automatically." : "Cell entry mode: " + mode);
    }

    /// <summary>The list of entry modes, with the active one selected.</summary>
    public ChoiceList<CellEntryMode> EntryModeList => _entryMode;

    /// <summary>The list of number format presets. It shows Custom for a format that is none of them.</summary>
    public ChoiceList<string> NumberFormatList => _preset;

    /// <summary>Reads a text in the chosen entry mode and enters it into the active cell, even if the cell has it already.</summary>
    public void ApplySelectedInput(string input)
    {
        if (_cellControl.SelectedCell is { } selected)
            _cellControl.Grid.SetCellValue(selected, input, force: true);
        if (!_cellControl.IsEditing)
            _cellControl.Grid.Focus();
    }

    /// <summary>The button that appears after an expression was typed in a mode that keeps it as text.</summary>
    public StandardButton CalculateButton => _calculateButton;

    private CellPosition? _offeredCell;
    private string _offer = string.Empty;

    private void OfferCalculation(CellPosition cell)
    {
        if (cell != _cellControl.SelectedCell)
            return;

        _offeredCell = cell;
        _calculateButton.AccessibleName = $"Calculate {cell.ToAddress()} as formula";
        _calculateButton.Visibility = UiVisibility.Visible;
        _offer = $"{cell.ToAddress()} holds the expression as text. Choose Calculate as formula to get its result.";
        SetStatus(_offer);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private void HideCalculationOffer()
    {
        if (_offeredCell is not { } cell)
            return;
        _offeredCell = null;
        _calculateButton.Visibility = UiVisibility.Collapsed;
        if (_message == _offer)
            SetStatus($"{cell.ToAddress()} holds the expression as text.");
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private void CalculateActiveCell()
    {
        if (_offeredCell is not { } cell)
            return;

        string expression = _cellControl.Sheet.GetEditText(cell.Row, cell.Column);
        ChangeSheet("Calculate as formula", sheet => sheet.SetInput(cell.Row, cell.Column, expression, CellEntryMode.Formula));
        HideCalculationOffer();
        if (_cellControl.Sheet.FormulaIssues.Count == 0)
            SetStatus($"{cell.ToAddress()} = {_cellControl.Sheet[cell]}");
        _cellControl.Grid.Focus();
    }

    public void ApplySelectedNumberFormat(string? format)
    {
        CommitWorksheetEdit();
        string? normalized = string.IsNullOrWhiteSpace(format) || string.Equals(format.Trim(), "General", StringComparison.OrdinalIgnoreCase)
            ? null : format.Trim();
        ChangeSelection("Number format", (sheet, r, c) => sheet.SetNumberFormat(r, c, normalized));
        _numberFormat.Text = normalized ?? "General";
        ShowPreset(normalized);
        SetStatus("Format applied. Raw values are retained; supported formulas calculate automatically.");
    }

    private void ChooseFormat(string format)
    {
        if (format == CustomFormat)
        {
            // There is nothing to apply yet. The code says what the cell has now and is the place to change it.
            _numberFormat.Focus();
            _numberFormat.SelectAll();
            SetStatus("Type a number format code and press Enter.");
            return;
        }

        ApplySelectedNumberFormat(format);
    }

    /// <summary>Applies the preset that follows the current one.</summary>
    public void CycleFormatPreset() => ApplySelectedNumberFormat(CellFormatUtility.GetNextPreset(_numberFormat.Text).Format);

    public void AdjustSelectedDecimals(int delta)
    {
        CommitWorksheetEdit();
        ChangeSelection("Decimal places", (sheet, r, c) =>
            sheet.SetNumberFormat(r, c, CellFormatUtility.AdjustDecimals(sheet.GetContent(r, c).NumberFormat, delta)));
        RefreshActiveCell();
        SetStatus("Decimal precision updated.");
    }

    private StandardMenu CreateMenu(Action<string>? webAction)
    {
        var menu = new StandardMenu
        {
            PresentationMode = UiMenuPresentationMode.MenuBar,
            CommandDispatcher = _dispatcher,
            Background = Canvas,
        };
        var fileMenu = new UiMenuItem("menu.file", "File") { AccessKey = 'F' };
        fileMenu.Children.Add(new UiMenuItem("file.new", "New") { AccessKey = 'N', Accelerator = "Ctrl+N", CommandName = "file.new" });
        fileMenu.Children.Add(new UiMenuItem("file.open", "Open") { AccessKey = 'O', Accelerator = "Ctrl+O", CommandName = "file.open" });
        fileMenu.Children.Add(new UiMenuItem("file.save", (_fileAction is null ? "Save" : "Export download")) { AccessKey = 'S', Accelerator = "Ctrl+S", CommandName = "file.save" });
        fileMenu.Children.Add(new UiMenuItem("file.save-as", (_fileAction is null ? "Save as" : "Export as")) { AccessKey = 'A', Accelerator = "Ctrl+Shift+S", CommandName = "file.save-as" });
        fileMenu.Children.Add(new UiMenuItem("file.export-pdf", "Export as PDF (.pdf)") { AccessKey = 'E', CommandName = "file.export-pdf" });
        fileMenu.Children.Add(new UiMenuItem("file.print", "Print...") { AccessKey = 'P', Accelerator = "Ctrl+P", CommandName = "file.print" });
        fileMenu.Children.Add(new UiMenuItem("file.sep1", "") { IsSeparator = true });
        fileMenu.Children.Add(new UiMenuItem("file.close", "Close") { AccessKey = 'C', Accelerator = "Ctrl+W", CommandName = "file.close" });
        fileMenu.Children.Add(new UiMenuItem("file.sep2", "") { IsSeparator = true });
        fileMenu.Children.Add(new UiMenuItem("file.exit", "Exit") { AccessKey = 'X', Accelerator = "Alt+F4", CommandName = "file.exit" });
        var editMenu = new UiMenuItem("menu.edit", "Edit") { AccessKey = 'E' };
        editMenu.Children.Add(_undoItem);
        editMenu.Children.Add(_redoItem);
        editMenu.Children.Add(new UiMenuItem("edit.sep0", "") { IsSeparator = true });
        editMenu.Children.Add(new UiMenuItem("edit.cut", "Cut") { AccessKey = 'T', Accelerator = "Ctrl+X", CommandName = "edit.cut" });
        editMenu.Children.Add(new UiMenuItem("edit.copy", "Copy") { AccessKey = 'C', Accelerator = "Ctrl+C", CommandName = "edit.copy" });
        editMenu.Children.Add(new UiMenuItem("edit.paste", "Paste") { AccessKey = 'P', Accelerator = "Ctrl+V", CommandName = "edit.paste" });
        editMenu.Children.Add(new UiMenuItem("edit.clear", "Clear") { AccessKey = 'L', Accelerator = "Delete", CommandName = "edit.clear" });
        editMenu.Children.Add(new UiMenuItem("edit.sep1", "") { IsSeparator = true });
        editMenu.Children.Add(new UiMenuItem("edit.find", "Find...") { AccessKey = 'F', Accelerator = "Ctrl+F", CommandName = "edit.find" });
        editMenu.Children.Add(new UiMenuItem("edit.replace", "Replace...") { AccessKey = 'R', Accelerator = "Ctrl+H", CommandName = "edit.replace" });
        editMenu.Children.Add(new UiMenuItem("edit.sep2", "") { IsSeparator = true });
        editMenu.Children.Add(new UiMenuItem("edit.insert-note", "Insert/Edit Note...") { AccessKey = 'N', Accelerator = "Shift+F2", CommandName = "edit.insert-note" });
        editMenu.Children.Add(new UiMenuItem("edit.delete-note", "Delete Note") { AccessKey = 'D', CommandName = "edit.delete-note" });
        editMenu.Children.Add(new UiMenuItem("edit.remove-hyperlink", "Remove Link") { AccessKey = 'K', CommandName = "edit.remove-hyperlink" });
        editMenu.Children.Add(new UiMenuItem("edit.sep3", "") { IsSeparator = true });
        var fillMenu = new UiMenuItem("edit.fill", "Fill") { AccessKey = 'I' };
        fillMenu.Children.Add(new UiMenuItem("edit.fill-down", "Down") { AccessKey = 'D', Accelerator = "Ctrl+D", CommandName = "edit.fill-down" });
        fillMenu.Children.Add(new UiMenuItem("edit.fill-right", "Right") { AccessKey = 'R', Accelerator = "Ctrl+R", CommandName = "edit.fill-right" });
        editMenu.Children.Add(fillMenu);

        var insertMenu = new UiMenuItem("menu.insert", "Insert") { AccessKey = 'I' };
        insertMenu.Children.Add(new UiMenuItem("insert.hyperlink", "Link...") { AccessKey = 'L', Accelerator = "Ctrl+K", CommandName = "insert.hyperlink" });
        insertMenu.Children.Add(new UiMenuItem("insert.note", "Note...") { AccessKey = 'N', Accelerator = "Shift+F2", CommandName = "edit.insert-note" });

        var formatMenu = new UiMenuItem("menu.format", "Format") { AccessKey = 'O' };
        formatMenu.Children.Add(new UiMenuItem("format.bold", "Bold") { AccessKey = 'B', Accelerator = "Ctrl+B", CommandName = "format.bold" });
        formatMenu.Children.Add(new UiMenuItem("format.italic", "Italic") { AccessKey = 'I', Accelerator = "Ctrl+I", CommandName = "format.italic" });
        formatMenu.Children.Add(new UiMenuItem("format.underline", "Underline") { AccessKey = 'U', Accelerator = "Ctrl+U", CommandName = "format.underline" });
        formatMenu.Children.Add(new UiMenuItem("format.appearance", "Cell Appearance...") { CommandName = "format.appearance" });
        formatMenu.Children.Add(new UiMenuItem("format.sep1", "") { IsSeparator = true });
        formatMenu.Children.Add(new UiMenuItem("format.merge", "Merge & Center") { AccessKey = 'M', CommandName = "format.merge" });
        formatMenu.Children.Add(new UiMenuItem("format.wrap-text", "Wrap Text") { AccessKey = 'W', CommandName = "format.wrap-text" });
        formatMenu.Children.Add(new UiMenuItem("format.sep2", "") { IsSeparator = true });

        var condMenu = new UiMenuItem("format.conditional", "Conditional Formatting") { AccessKey = 'C' };
        foreach (var choice in RuleChoices.ConditionalFormats)
            condMenu.Children.Add(new UiMenuItem("format.conditional." + choice.Command, choice.MenuText) { CommandName = "format.conditional." + choice.Command });
        condMenu.Children.Add(new UiMenuItem("format.conditional.sep1", "") { IsSeparator = true });
        condMenu.Children.Add(new UiMenuItem("format.conditional.clear-selected", "Clear Rules from Selected Cells") { CommandName = "format.conditional.clear-selected" });
        condMenu.Children.Add(new UiMenuItem("format.conditional.clear-all", "Clear Rules from Entire Sheet") { CommandName = "format.conditional.clear-all" });
        condMenu.Children.Add(new UiMenuItem("format.conditional.sep2", "") { IsSeparator = true });
        condMenu.Children.Add(new UiMenuItem("format.conditional.manage", "Manage Rules...") { CommandName = "format.conditional.manage" });
        formatMenu.Children.Add(condMenu);

        var dataMenu = new UiMenuItem("menu.data", "Data") { AccessKey = 'D' };
        dataMenu.Children.Add(new UiMenuItem("data.sort-az", "Sort A to Z") { AccessKey = 'S', CommandName = "data.sort-az" });
        dataMenu.Children.Add(new UiMenuItem("data.sort-za", "Sort Z to A") { AccessKey = 'Z', CommandName = "data.sort-za" });
        dataMenu.Children.Add(new UiMenuItem("data.sort", "Sort...") { AccessKey = 'O', CommandName = "data.sort" });
        dataMenu.Children.Add(new UiMenuItem("data.sep1", "") { IsSeparator = true });
        dataMenu.Children.Add(new UiMenuItem("data.filter", "Filter") { AccessKey = 'F', Accelerator = "Ctrl+Shift+L", CommandName = "data.filter" });
        dataMenu.Children.Add(new UiMenuItem("data.filter.clear", "Clear Filter") { AccessKey = 'L', CommandName = "data.filter.clear" });
        dataMenu.Children.Add(new UiMenuItem("data.filter.reapply", "Reapply Filter") { AccessKey = 'R', Accelerator = "Ctrl+Alt+L", CommandName = "data.filter.reapply" });
        dataMenu.Children.Add(new UiMenuItem("data.sep2", "") { IsSeparator = true });
        dataMenu.Children.Add(new UiMenuItem("data.validation", "Data Validation...") { AccessKey = 'V', CommandName = "data.validation" });
        dataMenu.Children.Add(new UiMenuItem("data.validation.clear", "Clear Validation") { AccessKey = 'C', CommandName = "data.validation.clear" });
        dataMenu.Children.Add(new UiMenuItem("data.sep3", "") { IsSeparator = true });

        var groupMenu = new UiMenuItem("data.group-outline", "Group & Outline") { AccessKey = 'G' };
        groupMenu.Children.Add(new UiMenuItem("data.group", "Group...") { AccessKey = 'G', Accelerator = "Shift+Alt+Right", CommandName = "data.group" });
        groupMenu.Children.Add(new UiMenuItem("data.ungroup", "Ungroup...") { AccessKey = 'U', Accelerator = "Shift+Alt+Left", CommandName = "data.ungroup" });
        groupMenu.Children.Add(new UiMenuItem("data.show-detail", "Show Detail") { AccessKey = 'S', CommandName = "data.show-detail" });
        groupMenu.Children.Add(new UiMenuItem("data.hide-detail", "Hide Detail") { AccessKey = 'H', CommandName = "data.hide-detail" });
        dataMenu.Children.Add(groupMenu);

        var viewMenu = new UiMenuItem("menu.view", "View") { AccessKey = 'V' };
        viewMenu.Children.Add(new UiMenuItem("view.toggle-gridlines", "Gridlines") { AccessKey = 'G', CommandName = "view.toggle-gridlines" });
        viewMenu.Children.Add(new UiMenuItem("view.freeze-panes", "Freeze Panes") { AccessKey = 'F', CommandName = "view.freeze-panes" });
        viewMenu.Children.Add(new UiMenuItem("view.unfreeze-panes", "Unfreeze Panes") { AccessKey = 'U', CommandName = "view.unfreeze-panes" });
        viewMenu.Children.Add(new UiMenuItem("view.sep1", "") { IsSeparator = true });
        viewMenu.Children.Add(new UiMenuItem("view.split", "Split") { AccessKey = 'S', CommandName = "view.split" });
        viewMenu.Children.Add(new UiMenuItem("view.split-horizontal", "Split Horizontal") { AccessKey = 'H', CommandName = "view.split-horizontal" });
        viewMenu.Children.Add(new UiMenuItem("view.split-vertical", "Split Vertical") { AccessKey = 'R', CommandName = "view.split-vertical" });
        viewMenu.Children.Add(new UiMenuItem("view.split-remove", "Remove Split") { AccessKey = 'M', CommandName = "view.split-remove" });

        var windowMenu = new UiMenuItem("menu.window", "Window") { AccessKey = 'W' };
        windowMenu.Children.Add(new UiMenuItem("window.new-window", "New Window") { AccessKey = 'N', Accelerator = "Ctrl+Shift+N", CommandName = "window.new-window" });
        var helpMenu = new UiMenuItem("menu.help", "Help") { AccessKey = 'H' };
        helpMenu.Children.Add(new UiMenuItem("help.about", "About") { AccessKey = 'A', CommandName = "help.about" });
        if (webAction is not null) {
            var officeMenu = new UiMenuItem("menu.office", "Office") { AccessKey = 'I' };
            foreach (var (id, label) in new[] { ("home", "Back to Office"), ("recovery", "Recovery…"), ("information", "Spreadsheet information…") }) {
                string action = id;
                string command = "office." + id;
                _dispatcher.Add(new StandardCommand(command, () => webAction(action)));
                officeMenu.Children.Add(new UiMenuItem(command, label) { CommandName = command });
            }
            menu.SetItems([fileMenu, editMenu, insertMenu, viewMenu, formatMenu, dataMenu, windowMenu, officeMenu, helpMenu]);
        } else {
            menu.SetItems([fileMenu, editMenu, insertMenu, viewMenu, formatMenu, dataMenu, windowMenu, helpMenu]);
        }

        return menu;
    }

    private StandardToolbar CreateToolbar()
    {
        double iconButtonExtent = _compactMode ? 40 : 30;
        double iconExtent = _compactMode ? 22 : 16;
        var toolbar = new StandardToolbar
        {
            ToolTipText = "Spreadsheet toolbar",
            Title = "Spreadsheet toolbar",
            PreferredSize = new BSize(0, _compactMode ? 48 : 38),
            Orientation = UiToolbarOrientation.Horizontal,
            Padding = 4,
            Spacing = 3,
            GroupExtent = _compactMode ? 12 : 9,
            Background = CellsPalette.ToolbarSurface,
            BorderColor = CellsPalette.MenuRule,
            SeparatorColor = CellsPalette.MenuRule,
            CornerRadius = 0,
            Foreground = CellsPalette.Title,
            PopupBackground = CellsPalette.MenuPopup,
            Font = new BFontStyle("Segoe UI", 14),
        };
        StandardButton CreateButton(string text, string tip, Action action, Action<BRenderList, BRect, BColor>? icon)
        {
            var btn = new StandardButton
            {
                Text = text,
                ToolTipText = tip,
                // The tip starts with what the button does. Captions such as "B" or ".0+" say little on their own.
                AccessibleName = SplitTip(tip).Name,
                PreferredSize = new BSize(iconButtonExtent, iconButtonExtent),
                PaddingX = 6,
                PaddingY = 4,
                IconPainter = icon,
                IconExtent = iconExtent,
                Background = CellsPalette.ToolbarButton,
                BorderColor = CellsPalette.ToolbarButtonBorder,
                CornerRadius = 3,
                Foreground = CellsPalette.Title,
            };
            btn.Clicked += (_, e) => RunTool(btn, action, e.Reason);
            if (icon is not null)
                _toolIcons[btn] = icon;
            return btn;
        }

        StandardButton newButton = CreateButton("New", "New spreadsheet (Ctrl+N)", NewDocument, CellsIcons.NewDocument);
        StandardButton openButton = CreateButton("Open", "Open (Ctrl+O)", () => _ = OpenDocumentAsync(), CellsIcons.OpenDocument);
        StandardButton saveButton = CreateButton(_fileAction is null ? "Save" : "Export", "Save / export (Ctrl+S)", SaveDocument, CellsIcons.Save);
        StandardButton saveAsButton = CreateButton(_fileAction is null ? "Save as" : "Export as", "Save / export as (Ctrl+Shift+S)", () => _ = SaveDocumentAsAsync(), CellsIcons.SaveAs);
        StandardButton printButton = CreateButton("Print", "Print (Ctrl+P)", ShowPrintDialog, CellsIcons.Print);
        _undoButton = CreateButton("Undo", "Undo (Ctrl+Z)", () => Undo(), CellsIcons.Undo);
        _redoButton = CreateButton("Redo", "Redo (Ctrl+Y)", () => Redo(), CellsIcons.Redo);
        StandardButton cutButton = CreateButton("Cut", "Cut (Ctrl+X)", CutSelection, CellsIcons.Cut);
        StandardButton copyButton = CreateButton("Copy", "Copy (Ctrl+C)", CopySelection, CellsIcons.Copy);
        StandardButton pasteButton = CreateButton("Paste", "Paste (Ctrl+V)", PasteSelection, CellsIcons.Paste);
        StandardButton clearButton = CreateButton("Clear", "Clear contents (Del)", ClearSelection, CellsIcons.Clear);
        StandardButton autoFitButton = CreateButton("AutoFit", "Fit column width to its content", AutoFitSelected, CellsIcons.AutoFit);
        StandardButton boldButton = CreateButton("B", "Bold (Ctrl+B)", ToggleBoldSelected, CellsIcons.Bold);
        StandardButton italicButton = CreateButton("I", "Italic (Ctrl+I)", ToggleItalicSelected, CellsIcons.Italic);
        StandardButton underlineButton = CreateButton("U", "Underline (Ctrl+U)", ToggleUnderlineSelected, CellsIcons.Underline);
        StandardButton alignLeftButton = CreateButton("Left", "Align left", () => SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Left), CellsIcons.AlignLeft);
        StandardButton alignCenterButton = CreateButton("Center", "Align center", () => SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Center), CellsIcons.AlignCenter);
        StandardButton alignRightButton = CreateButton("Right", "Align right", () => SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Right), CellsIcons.AlignRight);
        StandardButton appearanceButton = CreateButton("Appearance", "Cell text color, fill and borders", OpenCellAppearance, CellsIcons.Appearance);
        StandardButton fillButton = CreateButton("Fill", "Yellow fill", () => ToggleSelectedFill(HighlightFill), CellsIcons.FillColor);
        StandardButton mergeButton = CreateButton("Merge", "Merge and center (Ctrl+M)", ToggleMergeSelected, CellsIcons.MergeCells);
        StandardButton wrapButton = CreateButton("Wrap", "Wrap text", ToggleWrapTextSelected, CellsIcons.WrapText);
        StandardButton currencyButton = CreateButton("$", "Currency format", () => ApplySelectedNumberFormat(Broiler.Documents.Model.CellFormatPresets.Currency), CellsIcons.Currency);
        StandardButton percentButton = CreateButton("%", "Percentage format", () => ApplySelectedNumberFormat(Broiler.Documents.Model.CellFormatPresets.Percentage), CellsIcons.Percent);
        StandardButton commaButton = CreateButton(",", "Number format", () => ApplySelectedNumberFormat(Broiler.Documents.Model.CellFormatPresets.Decimal2), CellsIcons.Comma);
        StandardButton increaseDecButton = CreateButton(".0+", "Increase decimal places", () => AdjustSelectedDecimals(1), CellsIcons.IncreaseDecimal);
        StandardButton decreaseDecButton = CreateButton(".0-", "Decrease decimal places", () => AdjustSelectedDecimals(-1), CellsIcons.DecreaseDecimal);
        StandardButton gridlinesButton = CreateButton("Gridlines", "Show gridlines", ToggleGridlines, CellsIcons.Gridlines);
        StandardButton freezeButton = CreateButton("Freeze", "Freeze panes at the active cell", ToggleFreezePanes, CellsIcons.FreezePanes);
        StandardButton splitButton = CreateButton("Split", "Split panes at the active cell", ToggleSplit, CellsIcons.Split);
        StandardButton findButton = CreateButton("Find", "Find (Ctrl+F)", ShowFind, CellsIcons.Search);
        StandardButton noteButton = CreateButton("Note", "Cell note (Shift+F2)", ToggleNoteEditor, CellsIcons.CellNote);
        StandardButton linkButton = CreateButton("Link", "Link (Ctrl+K)", OpenHyperlinkDialog, CellsIcons.Link);
        StandardButton condFormatButton = CreateButton("Cond", "Conditional formatting", () => OpenConditionalFormatting(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.GreaterThan), CellsIcons.ConditionalFormatting);
        StandardButton dataValidationButton = CreateButton("Valid", "Data validation", OpenDataValidation, CellsIcons.DataValidation);
        StandardButton sortAzButton = CreateButton("A-Z", "Sort A to Z", () => QuickSortActiveColumn(ascending: true), CellsIcons.SortAscending);
        StandardButton sortZaButton = CreateButton("Z-A", "Sort Z to A", () => QuickSortActiveColumn(ascending: false), CellsIcons.SortDescending);
        StandardButton filterButton = CreateButton("Filter", "Filter (Ctrl+Shift+L)", ToggleAutoFilter, CellsIcons.Filter);
        StandardButton groupButton = CreateButton("Group", "Group rows or columns (Shift+Alt+Right)", () => GroupSelection(), CellsIcons.Group);
        StandardButton ungroupButton = CreateButton("Ungroup", "Ungroup rows or columns (Shift+Alt+Left)", () => UngroupSelection(), CellsIcons.Ungroup);
        toolbar.AddChild(newButton);
        toolbar.AddChild(openButton);
        toolbar.AddChild(saveButton);
        if (!_compactMode)
        {
            toolbar.AddChild(saveAsButton);
            toolbar.AddChild(printButton);
        }

        toolbar.AddChild(_undoButton);
        toolbar.AddChild(_redoButton);
        toolbar.AddChild(cutButton);
        toolbar.AddChild(copyButton);
        toolbar.AddChild(pasteButton);
        toolbar.AddChild(clearButton);
        toolbar.AddChild(findButton);
        toolbar.AddChild(noteButton);
        toolbar.AddChild(linkButton);
        if (!_compactMode)
            toolbar.AddChild(autoFitButton);
        toolbar.AddChild(boldButton);
        toolbar.AddChild(italicButton);
        toolbar.AddChild(underlineButton);
        toolbar.AddChild(appearanceButton);
        if (!_compactMode)
        {
            toolbar.AddChild(alignLeftButton);
            toolbar.AddChild(alignCenterButton);
            toolbar.AddChild(alignRightButton);
            toolbar.AddChild(mergeButton);
            toolbar.AddChild(wrapButton);
            toolbar.AddChild(fillButton);
            toolbar.AddChild(condFormatButton);
            toolbar.AddChild(dataValidationButton);
            toolbar.AddChild(sortAzButton);
            toolbar.AddChild(sortZaButton);
            toolbar.AddChild(filterButton);
            toolbar.AddChild(groupButton);
            toolbar.AddChild(ungroupButton);
            toolbar.AddChild(currencyButton);
            toolbar.AddChild(percentButton);
            toolbar.AddChild(commaButton);
            toolbar.AddChild(increaseDecButton);
            toolbar.AddChild(decreaseDecButton);
            toolbar.AddChild(gridlinesButton);
            toolbar.AddChild(freezeButton);
            toolbar.AddChild(splitButton);
        }

        toolbar.AddChild(CreateButton("Recalculate", "Recalculate workbook (F9)", RecalculateWorkbook, CellsIcons.Recalculate));
        // Gaps group the commands by what they are for: files, undo, clipboard and cells, font, cell appearance, data,
        // numbers, view.
        toolbar.SetBreakBefore(_undoButton, UiToolbarBreak.Gap);
        toolbar.SetBreakBefore(cutButton, UiToolbarBreak.Gap);
        if (!_compactMode)
        {
            toolbar.SetBreakBefore(condFormatButton, UiToolbarBreak.Gap);
            toolbar.SetBreakBefore(gridlinesButton, UiToolbarBreak.Gap);
        }

        _toggles = [
            (boldButton, "Bold", () => ActiveContent.Font.Bold),
            (italicButton, "Italic", () => ActiveContent.Font.Italic),
            (underlineButton, "Underline", () => ActiveContent.Font.Underline),
            (alignLeftButton, "Align left", () => ActiveContent.Alignment == Broiler.Documents.Model.TextAlignment.Left),
            (alignCenterButton, "Align center", () => ActiveContent.Alignment == Broiler.Documents.Model.TextAlignment.Center),
            (alignRightButton, "Align right", () => ActiveContent.Alignment == Broiler.Documents.Model.TextAlignment.Right),
            (mergeButton, "Merge and center", () => _cellControl.Sheet.TryGetMerge(ActiveCell.Row, ActiveCell.Column, out _, out _, out _, out _)),
            (wrapButton, "Wrap text", () => ActiveContent.WrapText),
            (gridlinesButton, "Gridlines", () => _cellControl.Sheet.ShowGridlines),
            (freezeButton, "Freeze panes", () => _cellControl.Sheet.FrozenRows > 0 || _cellControl.Sheet.FrozenColumns > 0),
            (splitButton, "Split panes", () => _cellControl.Sheet.HasSplit),
            (filterButton, "Filter", () => _cellControl.Sheet.AutoFilter is not null),
        ];
        if (!_compactMode)
            toolbar.SetBreakBefore(autoFitButton, UiToolbarBreak.Gap);
        toolbar.SetBreakBefore(boldButton, UiToolbarBreak.Gap);
        if (!_compactMode)
            toolbar.SetBreakBefore(currencyButton, UiToolbarBreak.Gap);
        if (!_compactMode)
            toolbar.SetBreakBefore(alignLeftButton, UiToolbarBreak.Gap);
        return toolbar;
    }

    /// <summary>Runs a toolbar command, and leaves the focus where the work continues.</summary>
    private void RunTool(StandardButton button, Action action, UiButtonActivationReason reason)
    {
        // The command may open something above the toolbar's drop-down, so that closes first.
        bool isInDropDown = _toolbar.OverflowItems.Contains(button);
        if (_toolbar.CloseOverflow())
            Session?.ReleaseInputCapture(_toolbar);
        bool hadFocus = Session?.FocusedElement == button;
        RunCommand(action);

        // Someone who clicked wants to go on in the sheet. Someone who came here with the keyboard stays on the button,
        // unless it is no longer shown.
        if (hadFocus && Session?.FocusedElement == button && (reason == UiButtonActivationReason.Pointer || isInDropDown || !button.CanFocus))
            _cellControl.Grid.KeyboardTarget.Focus();
    }

    public void CutSelection()
    {
        if (ClipboardCommand?.Invoke("cut") == true) return;

        // Without a clipboard to hold the cells, cutting would only delete them.
        if (TryFinishEdits() && CopyToClipboard())
            _cellControl.Grid.ClearSelection("Cut");
    }

    public void CopySelection()
    {
        if (ClipboardCommand?.Invoke("copy") == true) return;
        CopyToClipboard();
    }

    private bool CopyToClipboard()
    {
        if (Session?.Host is not IUiClipboardHost clipboard || _cellControl.Grid.GetSelectedRange() is not { } r)
            return false;

        if (r.StartRow == r.EndRow && r.StartCol == r.EndCol)
        {
            clipboard.SetText(_cellControl.Sheet[r.StartRow, r.StartCol]);
            return true;
        }

        var sb = new StringBuilder();
        for (int row = r.StartRow; row <= r.EndRow; row++)
        {
            if (row > r.StartRow) sb.AppendLine();
            for (int col = r.StartCol; col <= r.EndCol; col++)
            {
                if (col > r.StartCol) sb.Append('\t');
                string text = _cellControl.Sheet[row, col];
                if (text.Contains('\t') || text.Contains('\n') || text.Contains('\r') || text.Contains('"'))
                    sb.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
                else
                    sb.Append(text);
            }
        }

        clipboard.SetText(sb.ToString());
        return true;
    }

    public void PasteSelection()
    {
        if (ClipboardCommand?.Invoke("paste") == true) return;
        if (!TryFinishEdits() || _cellControl.SelectedCell is null) return;
        if (Session?.Host is not IUiClipboardHost clipboard || !clipboard.TryGetText(out string text) || string.IsNullOrEmpty(text)) return;

        var rows = ReadHtmlTable(text) ?? (text.Contains('\t') || text.Contains('\n') || text.Contains('\r') ? ParseTsv(text) : null);
        var range = GetSelectedOrActiveRange();
        List<(CellPosition Position, string Text)> cells = [];
        if (rows is null)
        {
            // One value fills the whole selection.
            cells.AddRange(SelectedCells().Select(cell => (cell, text)));
        }
        else
        {
            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < rows[r].Count; c++)
                    cells.Add((new CellPosition(range.StartRow + r, range.StartCol + c), rows[r][c]));
        }

        var sheet = _cellControl.Sheet;
        int outside = cells.Count(c => c.Position.Row >= sheet.RowCount || c.Position.Column >= sheet.ColumnCount);
        int covered = cells.Count(c => c.Text.Length > 0 && sheet.IsCoveredCell(c.Position.Row, c.Position.Column));
        int refused = _cellControl.Grid.SetCells("Paste", cells);
        string left = string.Join(" ", new[]
        {
            refused > 0 ? $"{CellRanges.DescribeCount(refused)} kept their value because the pasted one is not valid there." : "",
            covered > 0 ? $"{CellRanges.DescribeCount(covered)} could not be shown because a merged range covers the place. Unmerge it and paste again." : "",
            outside > 0 ? $"{CellRanges.DescribeCount(outside)} did not fit on this worksheet, which ends at {CellPosition.FormatAddress(sheet.RowCount - 1, sheet.ColumnCount - 1)}." : "",
        }.Where(s => s.Length > 0));
        SetStatus(left.Length > 0 ? left : $"Pasted {CellRanges.DescribeCount(cells.Count)}.");
    }

    private static List<List<string>>? ReadHtmlTable(string text)
    {
        if (!text.Contains("<table", StringComparison.OrdinalIgnoreCase) && !text.Contains("<tr", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            var result = new HtmlDocumentCodec().Read(stream);
            if (result.Status is not (DocumentResultStatus.Success or DocumentResultStatus.Partial) || result.Document is null)
                return null;
            var table = SpreadsheetWorkbook.FromRichTextDocument(result.Document).Sheets.FirstOrDefault();
            return table?.Rows.Select(row =>
            {
                var cells = new List<string>();
                foreach (var cell in row.Cells)
                {
                    while (cells.Count <= cell.Address.Column) cells.Add(string.Empty);
                    cells[cell.Address.Column] = cell.CachedText ?? string.Empty;
                }

                return cells;
            }).ToList();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null; // Not a table after all. The text is pasted as it is.
        }
    }

    private static List<List<string>> ParseTsv(string text)
    {
        var result = new List<List<string>>();
        var currentRow = new List<string>();
        var currentCell = new StringBuilder();
        bool inQuotes = false;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                {
                    currentCell.Append('"');
                    i += 2;
                    continue;
                }

                inQuotes = !inQuotes;
                i++;
                continue;
            }

            if (!inQuotes)
            {
                if (c == '\t')
                {
                    currentRow.Add(currentCell.ToString());
                    currentCell.Clear();
                    i++;
                    continue;
                }

                if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                        i++;
                    currentRow.Add(currentCell.ToString());
                    currentCell.Clear();
                    result.Add(currentRow);
                    currentRow = new List<string>();
                    i++;
                    continue;
                }

                if (c == '\n')
                {
                    currentRow.Add(currentCell.ToString());
                    currentCell.Clear();
                    result.Add(currentRow);
                    currentRow = new List<string>();
                    i++;
                    continue;
                }
            }

            currentCell.Append(c);
            i++;
        }

        if (currentCell.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentCell.ToString());
            result.Add(currentRow);
        }

        return result;
    }

    public void ClearSelection()
    {
        if (TryFinishEdits())
            _cellControl.Grid.ClearSelection();
    }

    public void ToggleGridlines()
    {
        ChangeSheet("Gridlines", sheet => sheet.ToggleGridlines());
        RefreshActiveCell();
    }

    public void ToggleFreezePanes()
    {
        ChangeSheet("Freeze panes", sheet =>
        {
            if (sheet.FrozenRows > 0 || sheet.FrozenColumns > 0)
                sheet.UnfreezePanes();
            else if (_cellControl.SelectedCell is { } cell)
                sheet.FreezePanes(cell.Row, cell.Column);
            else
                sheet.FreezePanes(1, 0);
        });
        RefreshActiveCell();
    }

    public void UnfreezePanes()
    {
        ChangeSheet("Unfreeze panes", sheet => sheet.UnfreezePanes());
        RefreshActiveCell();
    }

    public void ToggleSplit()
    {
        if (_cellControl.Sheet.HasSplit)
            RemoveSplit();
        else
            SplitAt((row, column) => (row, column));
    }

    public void SplitHorizontal() => SplitAt((row, _) => (row, 0));
    public void SplitVertical() => SplitAt((_, column) => (0, column));

    private void SplitAt(Func<int, int, (int Rows, int Columns)> choose)
    {
        ChangeSheet("Split panes", sheet =>
        {
            var (rows, columns) = choose(
                _cellControl.SelectedCell?.Row ?? (sheet.RowCount > 1 ? 1 : 0),
                _cellControl.SelectedCell?.Column ?? (sheet.ColumnCount > 1 ? 1 : 0));
            sheet.SetSplit(rows, columns);
        });
        RefreshActiveCell();
    }

    public void RemoveSplit()
    {
        ChangeSheet("Remove split", sheet => sheet.RemoveSplit());
        RefreshActiveCell();
    }

    public event EventHandler<CellsView>? NewWindowOpened;

    // The view that came first, and the views that were opened from it. They share this list.
    private List<CellsView> _openViews = [];

    public UiWindow? OpenNewWindow()
    {
        var secondaryView = new CellsView(_cellControl.Sheet, _compactMode, _fileAction, _webAction, _printHost)
        {
            _file = _file,
            _openViews = _openViews,
            ViewportProvider = ViewportProvider,
            OpenUrl = OpenUrl,
            DocumentWriter = DocumentWriter,
        };
        _openViews.Add(secondaryView);
        var window = new StandardWindow
        {
            Title = _file.Path is { } path ? $"{Path.GetFileName(path)}:2 - Broiler Cells" : "Broiler Cells (View 2)",
        };
        window.SetPlacement(new BRect(24, 24, 960, 640));
        window.AddChild(secondaryView);
        secondaryView.OwnerWindow = window;

        // Closing this window leaves its workbook, unless another window still shows it.
        bool mayClose = false;
        window.Closing += (_, e) =>
        {
            if (mayClose || _openViews.Any(v => v != secondaryView && ReferenceEquals(v._workbook, secondaryView._workbook)))
                return;
            e.Cancel = true;
            secondaryView.LeaveDocument("closing this window", () =>
            {
                mayClose = true;
                window.Close();
            });
        };
        window.Closed += (_, _) => _openViews.Remove(secondaryView);
        if (OwnerWindow?.Session is { } session)
            session.AddRoot(window);
        NewWindowOpened?.Invoke(this, secondaryView);
        return window;
    }

    private static readonly BColor HighlightFill = BColor.FromArgb(255, 255, 255, 153);

    public void ToggleWrapTextSelected()
    {
        bool wrap = !SelectedCells().Any(c => _cellControl.Sheet.GetCellWrapText(c.Row, c.Column));
        ChangeSelection("Wrap text", (sheet, r, c) => sheet.SetCellWrapText(r, c, wrap));
        SetStatus(wrap ? "Wrap text enabled on selection." : "Wrap text disabled on selection.");
    }

    public void ToggleMergeSelected()
    {
        CommitWorksheetEdit();
        var (sheet, range) = (_cellControl.Sheet, GetSelectedOrActiveRange());
        if (sheet.TryGetMerge(range.StartRow, range.StartCol, out int row, out int column, out int columns, out int rows)
            && row == range.StartRow && column == range.StartCol && row + rows - 1 == range.EndRow && column + columns - 1 == range.EndCol)
        {
            ChangeSheet("Unmerge cells", s => s.Unmerge(row, column));
            SetStatus("Cells unmerged.");
            return;
        }

        if (range.Start == range.End)
        {
            SetStatus("Select more than one cell to merge.");
            return;
        }

        ChangeSheet("Merge cells", s => s.MergeCells(range.StartRow, range.StartCol, range.EndRow, range.EndCol, center: true));
        _cellControl.SelectCell(new CellPosition(range.StartRow, range.StartCol));
        SetStatus($"Merged cells {range.Format()} and centered.");
    }

    public void AutoFitSelected()
    {
        if (TryFinishEdits() && _cellControl.SelectedCell is { } pos)
            _cellControl.AutoFitColumn(pos.Column);
    }

    /// <summary>
    /// The selected cells. For whole rows and columns, all cells in them. Cells that a merged range covers are left out.
    /// </summary>
    private IEnumerable<CellPosition> SelectedCells()
    {
        var grid = _cellControl.Grid;
        int rows = grid.Sheet.RowCount, columns = grid.Sheet.ColumnCount;
        var cells = grid.SelectedRows.Count > 0 ? grid.SelectedRows.SelectMany(r => Enumerable.Range(0, columns).Select(c => new CellPosition(r, c)))
            : grid.SelectedColumns.Count > 0 ? grid.SelectedColumns.SelectMany(c => Enumerable.Range(0, rows).Select(r => new CellPosition(r, c)))
            : GetSelectedOrActiveRange().EnumerateCells(rows, columns).Select(a => new CellPosition(a.Row, a.Column));
        return cells.Where(c => !grid.Sheet.IsCoveredCell(c.Row, c.Column));
    }

    /// <summary>Changes every selected cell as one undoable operation.</summary>
    private void ChangeSelection(string label, Action<SheetModel, int, int> change)
    {
        CommitWorksheetEdit();
        var cells = SelectedCells().ToArray();
        ChangeSheet(label, sheet =>
        {
            foreach (var cell in cells)
                change(sheet, cell.Row, cell.Column);
        });
    }

    private void OpenCellAppearance()
    {
        CommitWorksheetEdit();
        if (!TryGetDialogOwner(out var owner))
            return;

        // A merged cell is styled as a whole, including the cells it covers.
        var sheet = _cellControl.Sheet;
        var selection = new HashSet<CellPosition>();
        foreach (var cell in SelectedCells())
        {
            if (sheet.TryGetMerge(cell.Row, cell.Column, out int rootRow, out int rootColumn, out int columns, out int rows))
            {
                for (int r = rootRow; r < rootRow + rows; r++)
                    for (int c = rootColumn; c < rootColumn + columns; c++)
                        selection.Add(new CellPosition(r, c));
            }
            else
                selection.Add(cell);
        }

        var anchors = selection.Where(cell => !sheet.IsCoveredCell(cell.Row, cell.Column)).ToArray();
        var styles = anchors.Select(cell => sheet.GetContent(cell.Row, cell.Column))
            .Select(content => (content.Font.Foreground, content.Shading, content.Borders)).Distinct().Take(2).Count();
        KeepDialogFocus(CellAppearanceDialog.Show(owner, GetViewport(),
            styles > 1 ? "Selection contains mixed formats." : $"Selected cells: {anchors.Length}", InitialColor, Apply));

        BColor InitialColor(string action)
        {
            var colors = anchors.Select(cell => sheet.GetContent(cell.Row, cell.Column)).Select(content => action switch
            {
                "text" => content.Font.Foreground,
                "fill" => content.Shading,
                _ => content.Borders.Top.Color
            }).Distinct().Take(2).ToArray();
            return colors.Length == 1 ? colors[0] : default;
        }

        void Apply(string action, BColor color, double width, TableBorderStyle style)
        {
            if (!ReferenceEquals(sheet, _cellControl.Sheet))
                return;

            switch (action)
            {
                case "text":
                    ChangeEach("Text color", (r, c) => sheet.SetCellFont(r, c, sheet.GetContent(r, c).Font with { Foreground = color }));
                    break;
                case "fill":
                    ChangeEach("Fill color", (r, c) => sheet.SetCellShading(r, c, color));
                    break;
                default:
                    var preset = action switch
                    {
                        "outer" => CellBorderPreset.Outer,
                        "inner" => CellBorderPreset.Inner,
                        "all" => CellBorderPreset.All,
                        _ => CellBorderPreset.None
                    };
                    ChangeSheet("Borders", s => CellAppearance.ApplyBorders(s, selection, preset, color, width, style));
                    break;
            }
        }

        void ChangeEach(string label, Action<int, int> change) => ChangeSheet(label, _ =>
        {
            foreach (var cell in anchors)
                change(cell.Row, cell.Column);
        });
    }

    public void ToggleBoldSelected() => ToggleFont("Bold", f => f.Bold, (f, on) => f with { Bold = on });
    public void ToggleItalicSelected() => ToggleFont("Italic", f => f.Italic, (f, on) => f with { Italic = on });
    public void ToggleUnderlineSelected() => ToggleFont("Underline", f => f.Underline, (f, on) => f with { Underline = on });

    private void ToggleFont(string label, Func<InlineStyle, bool> isOn, Func<InlineStyle, bool, InlineStyle> set)
    {
        bool on = !SelectedCells().Any(c => isOn(_cellControl.Sheet.GetContent(c.Row, c.Column).Font));
        ChangeSelection(label, (sheet, r, c) => sheet.SetCellFont(r, c, set(sheet.GetContent(r, c).Font, on)));
    }

    public bool FillDown() => _cellControl.FillDown();
    public bool FillRight() => _cellControl.FillRight();

    public void SetSelectedAlignment(Broiler.Documents.Model.TextAlignment alignment) =>
        ChangeSelection("Alignment", (sheet, r, c) => sheet.SetCellAlignment(r, c, alignment));

    public void ToggleSelectedFill(BColor color)
    {
        var fill = SelectedCells().Any(c => _cellControl.Sheet.GetContent(c.Row, c.Column).Shading.A > 0) ? default : color;
        ChangeSelection("Fill color", (sheet, r, c) => sheet.SetCellShading(r, c, fill));
    }

    public void ShowPrintDialog()
    {
        if (_printing || !TryFinishEdits())
            return;
        if (_printHost is null)
        {
            _ = ExportPdfAsync();
            return;
        }

        if (!TryGetDialogOwner(out var owner))
            return;

        var paginator = new DocumentPaginator(DocumentPaginator.CreateDefaultSettings() with
        {
            DefaultFontFamily = "Segoe UI",
        });
        var richDoc = SheetDocumentSerializer.ToRichTextDocument(_cellControl.Sheet);
        string docName = string.IsNullOrEmpty(CurrentFilePath) ? "Spreadsheet" : Path.GetFileNameWithoutExtension(CurrentFilePath);
        var document = new RichTextPagedDocument(richDoc, docName, paginator);
        Task<UiPrintResult> printing;
        try
        {
            printing = UiPrintDialog.PrintAsync(_printHost, document, CreatePrintDialog, owner, GetPrintDialogPlacement());
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportFailure("Could not print", exception.Message, null);
            return;
        }

        _printing = true;
        SetStatus("Printing…");
        printing.ContinueWith(task => RunOnUiThread(() =>
        {
            _printing = false;
            if (task.IsFaulted)
                ReportFailure("Could not print", task.Exception?.GetBaseException().Message ?? "The print job failed.", null);
            else if (task.IsCanceled || task.Result.Outcome == UiPrintOutcome.Cancelled)
                SetStatus("Print cancelled");
            else
                SetStatus("Print completed successfully");
        }), TaskScheduler.Default);
    }

    private UiPrintDialog CreatePrintDialog() =>
        new StandardPrintDialog
        {
            PreferredSize = new BSize(680, 520),
            TitleFont = new BFontStyle("Segoe UI", 14, BFontWeight.SemiBold),
            LabelFont = new BFontStyle("Segoe UI", 13),
        };
    private BRect GetPrintDialogPlacement()
    {
        BSize size = GetViewport();
        return new BRect(Math.Max(20, (size.Width - 680) / 2), Math.Max(20, (size.Height - 520) / 2), 680, 520);
    }

    public StandardAboutDialog? ShowAbout()
    {
        var dialog = TryGetDialogOwner(out var owner) ? CellsAbout.Show(owner, GetViewport(), typeof(CellsView).Assembly, OpenUrl) : null;
        if (dialog is not null)
            KeepDialogFocus(dialog);
        return dialog;
    }

    public Task ShowAboutDialogAsync()
    {
        ShowAbout();
        return Task.CompletedTask;
    }

    private void FollowLink(CellHyperlinkNavigatedEventArgs e)
    {
        if (e.IsHandled)
            return;

        // Only web and mail addresses leave the application. Anything else could name a program to start.
        string target = e.Hyperlink.Target;
        if (!CellLinks.IsAddress(target))
        {
            if (!_cellControl.TryResolve(e.Hyperlink, out var sheet, out _))
            {
                SetStatus($"Not opened: “{target}” is neither a place in this workbook nor a web address.");
            }
            else if (!ReferenceEquals(sheet, _cellControl.Sheet) && Array.Exists(_editors, editor => editor.HasEdits))
            {
                // Another worksheet closes the editors of this one, so entries in them are settled first.
                e.IsHandled = true;
                SettlePanels(() => _cellControl.NavigateHyperlink(e.Hyperlink));
            }

            return;
        }

        e.IsHandled = true;
        if (_webAction is not null)
        {
            _webAction(target);
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            SetStatus($"Could not open {target}: {error.Message}");
        }
    }

    public void GroupSelection() => ChangeGroups("Group", "Group created.", _cellControl.GroupSelectedRows, _cellControl.GroupSelectedColumns);
    public void UngroupSelection() => ChangeGroups("Ungroup", "Group removed.", _cellControl.UngroupSelectedRows, _cellControl.UngroupSelectedColumns);
    public void ShowDetailSelection() => ChangeGroups("Show detail", "Outline detail shown.", _cellControl.ShowSelectedDetail);
    public void HideDetailSelection() => ChangeGroups("Hide detail", "Outline detail hidden.", _cellControl.HideSelectedDetail);

    private void ChangeGroups(string label, string status, Action rows, Action? columns = null)
    {
        _cellControl.Grid.Change(label, columns is not null && _cellControl.Grid.SelectedColumns.Count > 0 ? columns : rows);
        SetStatus(status);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopObservingWorkbook();
            _openViews.Remove(this);
        }

        base.Dispose(disposing);
    }
}
