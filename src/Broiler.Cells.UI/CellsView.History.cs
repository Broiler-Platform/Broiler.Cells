using Broiler.Cells.Core;
using Broiler.UI.Button.Standard;
using Broiler.UI.Menu;

namespace Broiler.Cells.UI;

/// <summary>Undo and Redo of the workbook. Text that is still being typed has its own undo in the text box.</summary>
public partial class CellsView
{
    private readonly UiMenuItem _undoItem = new("edit.undo", "Undo") { AccessKey = 'U', Accelerator = "Ctrl+Z", CommandName = "edit.undo" };
    private readonly UiMenuItem _redoItem = new("edit.redo", "Redo") { AccessKey = 'O', Accelerator = "Ctrl+Y", CommandName = "edit.redo" };
    private StandardButton _undoButton = null!;
    private StandardButton _redoButton = null!;

    /// <summary>Takes back the most recent operation and shows where it was.</summary>
    public bool Undo() => Replay(undo: true);

    /// <summary>Repeats the operation that was taken back last.</summary>
    public bool Redo() => Replay(undo: false);

    private bool Replay(bool undo)
    {
        // What is being typed is newer than anything in the history, so it goes first.
        if (_cellControl.IsEditing)
        {
            if (!undo)
                return false;
            _cellControl.CancelEdit();
            SetStatus("Typing discarded.");
            return true;
        }

        var replay = undo ? _workbook.History.Undo() : _workbook.History.Redo();
        if (replay is null)
        {
            SetStatus(undo ? "There is nothing to undo." : "There is nothing to redo.");
            return false;
        }

        if (replay.Selection is { Active: { } active } selection && _cellControl.Sheet.WorksheetId == selection.WorksheetId)
        {
            _cellControl.Grid.RestoreSelection(selection);
            _cellControl.ScrollCellIntoView(active);
        }

        SetStatus($"{(undo ? "Undone" : "Redone")}: {replay.Label}.");
        return true;
    }

    private void OnHistoryChanged(object? sender, EventArgs args)
    {
        // Every change passes here, those to filters and panes included, which are not changes of cells.
        RefreshHistoryCommands();
        UpdateToggles();
        if (_cellControl.Sheet.AutoFilter is null)
            _filterDropdownPopup.Hide();
    }

    /// <summary>Names the operation in the menu and on the buttons, and disables what is not available.</summary>
    private void RefreshHistoryCommands()
    {
        var history = _workbook.History;
        Show(_undoItem, _undoButton, "Undo", history.UndoLabel, "Ctrl+Z");
        Show(_redoItem, _redoButton, "Redo", history.RedoLabel, "Ctrl+Y");

        static void Show(UiMenuItem item, StandardButton button, string verb, string? label, string shortcut)
        {
            string text = label is null ? verb : $"{verb} {label}";
            item.Text = text;
            item.IsEnabled = label is not null;
            button.IsEnabled = label is not null;
            button.AccessibleName = text;
            button.ToolTipText = $"{text} ({shortcut})";
        }
    }
}
