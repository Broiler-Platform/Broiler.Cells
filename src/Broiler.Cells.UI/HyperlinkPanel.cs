using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Edit.Standard;

namespace Broiler.Cells.UI;

/// <summary>Inserts, changes and removes the link of one cell.</summary>
public sealed class HyperlinkPanel : CellsPanel
{
    public const double PanelWidth = 400;

    /// <summary>The height with a list of worksheets, for hosts that place the panel themselves.</summary>
    public const double PanelHeight = 230;

    private readonly PanelRow _sheetsRow;
    private readonly SheetLinks _sheets;
    private SheetModel? _from;
    private string? _previousTarget;

    public HyperlinkPanel() : base("Link", PanelWidth, labelWidth: 84)
    {
        DisplayEdit = PanelControls.Edit("Text to display", "Text shown in the cell");
        TargetEdit = PanelControls.Edit("Link address", "A web address, mailto:, or a place such as #Sheet2!A1");
        TooltipEdit = PanelControls.Edit("Screen tip", "Optional text to show when the pointer is over the cell");
        ApplyButton = PanelControls.Button("Apply", "Set the link (Enter)", Apply, "Apply link", isPrimary: true);
        RemoveButton = PanelControls.Button("Remove link", "Remove the link from the cell", Remove);
        CancelButton = PanelControls.Button("Cancel", "Close without changes (Esc)", Hide);
        _sheets = new SheetLinks(name =>
        {
            TargetEdit.Text = CellLinks.ToPlace(name);
            FocusField(TargetEdit);
        });

        Rows.Add("Text", new PanelItem(DisplayEdit));
        Rows.Add("Address", new PanelItem(TargetEdit));
        Rows.Add("Screen tip", new PanelItem(TooltipEdit));
        _sheetsRow = Rows.Add("Worksheets", new PanelItem(_sheets));
        AddAction(ApplyButton, 90);
        AddAction(RemoveButton, 110);
        AddAction(CancelButton, 90, atEnd: true);
        foreach (var edit in new[] { DisplayEdit, TargetEdit, TooltipEdit })
            edit.Submitted += (_, _) => Apply();
    }

    public event EventHandler<(int Row, int Column, string Target, string? Tooltip, string? DisplayText)>? HyperlinkApplied;
    public event EventHandler<(int Row, int Column)>? HyperlinkRemoved;
    public event EventHandler? CloseRequested;

    public int TargetRow { get; private set; }
    public int TargetColumn { get; private set; }
    public string CellAddressText { get; private set; } = string.Empty;
    public string DisplayText { get => DisplayEdit.Text; set => DisplayEdit.Text = value; }
    public string TargetText { get => TargetEdit.Text; set => TargetEdit.Text = value; }
    public string TooltipTextValue { get => TooltipEdit.Text; set => TooltipEdit.Text = value; }
    public StandardEdit DisplayEdit { get; }
    public StandardEdit TargetEdit { get; }
    public StandardEdit TooltipEdit { get; }
    public StandardButton ApplyButton { get; }
    public StandardButton RemoveButton { get; }
    public StandardButton CancelButton { get; }

    private protected override UiElement InitialFocus => TargetEdit.Text.Length == 0 ? TargetEdit : DisplayEdit;

    public void Show(int row, int column, string a1Address, string currentText, CellHyperlink? existingLink = null,
        WorkbookModel? workbook = null, SheetModel? sheet = null)
    {
        TargetRow = row;
        TargetColumn = column;
        CellAddressText = a1Address;
        DisplayEdit.Text = currentText ?? string.Empty;
        _previousTarget = existingLink?.Target;
        _from = sheet ?? workbook?.SelectedSheet.Sheet;
        TargetEdit.Text = _previousTarget ?? string.Empty;
        TooltipEdit.Text = existingLink?.Tooltip ?? string.Empty;
        RemoveButton.IsEnabled = existingLink is not null;
        _sheets.Show(workbook?.Sheets.Select(s => s.Name).Take(4) ?? []);
        _sheetsRow.Show(workbook is { Sheets.Count: > 1 });
        Open(sheet, $"{(existingLink is null ? "Insert" : "Edit")} link in {a1Address}");
    }

    private protected override object CaptureState() => (DisplayEdit.Text, TargetEdit.Text, TooltipEdit.Text);
    private protected override void Submit() => Apply();
    private protected override void OnClosed() => CloseRequested?.Invoke(this, EventArgs.Empty);
    private bool IsReady => IsPanelVisible && (TargetSheet is null || CheckTarget());

    public void Apply()
    {
        if (!IsReady)
            return;

        string target = TargetEdit.Text.Trim();
        if (target.Length == 0)
        {
            // An empty address removes an existing link. Without one there is nothing to do yet.
            if (RemoveButton.IsEnabled)
                Remove();
            else
                ShowError("Enter a web address, or a place in this workbook such as #Sheet2!A1.", TargetEdit);
            return;
        }

        if (target != _previousTarget && !TryComplete(ref target))
        {
            ShowError("Enter a web address with https://, a mail address with mailto:, or a place such as Sheet2!A1. Files keep no other links.", TargetEdit);
            return;
        }

        HyperlinkApplied?.Invoke(this, (TargetRow, TargetColumn, target,
            string.IsNullOrWhiteSpace(TooltipEdit.Text) ? null : TooltipEdit.Text.Trim(),
            string.IsNullOrWhiteSpace(DisplayEdit.Text) ? null : DisplayEdit.Text));
        Hide();
    }

    /// <summary>Accepts what files keep. Another link, such as the path of a file, would be gone after saving.</summary>
    private bool TryComplete(ref string target)
    {
        if (target.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            target = "https://" + target;
        if (CellLinks.IsAddress(target))
            return true;
        if (_from is not null && !CellLinks.TryFindPlace(target, _from, out _, out _))
            return false;

        if (!target.StartsWith('#'))
            target = "#" + target;
        return true;
    }

    public void Remove()
    {
        if (!IsReady)
            return;

        HyperlinkRemoved?.Invoke(this, (TargetRow, TargetColumn));
        Hide();
    }

    /// <summary>Buttons that fill in the address of a worksheet.</summary>
    private sealed class SheetLinks(Action<string> choose) : UiElement
    {
        public void Show(IEnumerable<string> names)
        {
            foreach (var child in Children.ToArray())
                RemoveChild(child);
            foreach (string name in names)
                AddChild(PanelControls.Button(name, $"Link to worksheet {name}", () => choose(name), $"Link to worksheet {name}"));
        }

        protected override BSize MeasureCore(BSize availableSize)
        {
            foreach (var child in Children)
                child.Measure(new BSize(availableSize.Width, PanelRows.LineHeight));
            return new BSize(availableSize.Width, PanelRows.LineHeight);
        }

        protected override void ArrangeCore(BRect finalRect)
        {
            double width = Math.Min(90, (finalRect.Width - 4 * Math.Max(0, Children.Count - 1)) / Math.Max(1, Children.Count));
            for (int i = 0; i < Children.Count; i++)
                Children[i].Arrange(new BRect(finalRect.X + i * (width + 4), finalRect.Y, width, PanelRows.LineHeight));
        }
    }
}
