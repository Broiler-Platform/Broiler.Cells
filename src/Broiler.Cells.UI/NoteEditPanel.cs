using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Edit.Standard;

namespace Broiler.Cells.UI;

/// <summary>Writes, changes and deletes the note of one cell.</summary>
public sealed class NoteEditPanel : CellsPanel
{
    public const double PanelWidth = 320;

    public NoteEditPanel() : base("Note", PanelWidth, labelWidth: 56)
    {
        AuthorEdit = PanelControls.Edit("Author", "Author name (optional)");
        TextEdit = PanelControls.Edit("Note text", "Text of the note (Enter to save)");
        SaveButton = PanelControls.Button("Save", "Save the note (Enter)", Save, "Save note", isPrimary: true);
        DeleteButton = PanelControls.Button("Delete", "Remove the note from the cell", Delete, "Delete note");
        CancelButton = PanelControls.Button("Cancel", "Close without changes (Esc)", Hide);
        Rows.Add("Text", new PanelItem(TextEdit));
        Rows.Add("Author", new PanelItem(AuthorEdit));
        AddAction(SaveButton, 80);
        AddAction(DeleteButton, 80);
        AddAction(CancelButton, 80, atEnd: true);
        AuthorEdit.Submitted += (_, _) => Save();
        TextEdit.Submitted += (_, _) => Save();
    }

    public event EventHandler<(int Row, int Column, string Text, string? Author)>? NoteSaved;
    public event EventHandler<(int Row, int Column)>? NoteDeleted;
    public event EventHandler? CloseRequested;

    public int TargetRow { get; private set; }
    public int TargetColumn { get; private set; }
    public string CellAddressText { get; private set; } = string.Empty;
    public string NoteText { get => TextEdit.Text; set => TextEdit.Text = value; }
    public string NoteAuthor { get => AuthorEdit.Text; set => AuthorEdit.Text = value; }
    public StandardEdit TextEdit { get; }
    public StandardEdit AuthorEdit { get; }
    public StandardButton SaveButton { get; }
    public StandardButton DeleteButton { get; }
    public StandardButton CancelButton { get; }

    private protected override UiElement InitialFocus => TextEdit;
    private protected override BColor SurfaceColor => new(254, 249, 217);

    public void Show(int row, int column, string a1Address, CellNote? existingNote = null, SheetModel? sheet = null)
    {
        TargetRow = row;
        TargetColumn = column;
        CellAddressText = a1Address;
        AuthorEdit.Text = existingNote?.Author ?? string.Empty;
        TextEdit.Text = existingNote?.Text ?? string.Empty;
        DeleteButton.IsEnabled = existingNote is not null;
        Open(sheet, $"Note for {a1Address}");
    }

    private protected override object CaptureState() => (TextEdit.Text, AuthorEdit.Text);
    private protected override void Submit() => Save();
    private protected override void OnClosed() => CloseRequested?.Invoke(this, EventArgs.Empty);

    // A panel that is used on its own has no sheet to check. Its owner decides what to do with the events.
    private bool IsReady => IsPanelVisible && (TargetSheet is null || CheckTarget());

    public void Save()
    {
        if (!IsReady)
            return;

        string text = TextEdit.Text.Trim(), author = AuthorEdit.Text.Trim();
        if (text.Length == 0)
        {
            Delete();
            return;
        }

        NoteSaved?.Invoke(this, (TargetRow, TargetColumn, text, author.Length > 0 ? author : null));
        Hide();
    }

    public void Delete()
    {
        if (!IsReady)
            return;

        NoteDeleted?.Invoke(this, (TargetRow, TargetColumn));
        Hide();
    }
}
