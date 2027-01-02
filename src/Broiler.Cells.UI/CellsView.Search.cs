using Broiler.Cells.Core;
using Broiler.UI;

namespace Broiler.Cells.UI;

/// <summary>Find and Replace. It follows the active cell and worksheet instead of being bound to one.</summary>
public partial class CellsView
{
    public FindReplacePanel FindReplace => _findReplacePanel;
    public bool IsFindReplaceVisible => _findReplacePanel.IsVisible;

    public void ShowFind() => ShowSearch(replace: false);
    public void ShowReplace() => ShowSearch(replace: true);

    private void ShowSearch(bool replace)
    {
        if (replace)
            _findReplacePanel.ShowReplace();
        else
            _findReplacePanel.ShowFind();
        MoveChildToFront(_findReplacePanel);
        RequestFocus(Session?.FocusedElement);
        RefreshSearch();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    public void CloseFindReplace() => _findReplacePanel.Hide();

    /// <summary>
    /// All matches in the searched scope. Every place that lists or counts matches uses this, with the identity of the
    /// worksheet, so that a match found by navigation is recognized in the list.
    /// </summary>
    private IReadOnlyList<CellSearchResult> FindMatches(CellSearchOptions options) => options.Scope == CellSearchScope.Workbook
        ? CellSearchEngine.FindAllInWorkbook(_workbook, options)
        : CellSearchEngine.FindAll(_cellControl.Sheet, options, _workbook.SelectedSheet.Id, _workbook.SelectedSheet.Name);

    /// <summary>Shows how many matches there are, and which one of them is the active cell.</summary>
    private int RefreshSearch()
    {
        if (!_findReplacePanel.IsVisible)
            return 0;

        var options = _findReplacePanel.GetOptions();
        var matches = options.SearchText.Length == 0 ? [] : FindMatches(options);
        int current = -1;
        for (int i = 0; i < matches.Count && current < 0; i++)
        {
            if (matches[i].SheetId == _workbook.SelectedSheet.Id && matches[i].Position == _cellControl.SelectedCell)
                current = i;
        }

        _findReplacePanel.UpdateMatchCount(current, matches.Count);
        return matches.Count;
    }

    public CellSearchResult? FindNext() => Find(forward: true);
    public CellSearchResult? FindPrevious() => Find(forward: false);

    private CellSearchResult? Find(bool forward)
    {
        // Moving on leaves the cell, so what was typed there is finished first. Without that, it would also not be found.
        if (!TryFinishEdits())
            return null;

        var options = _findReplacePanel.GetOptions();
        if (options.SearchText.Length == 0)
        {
            _findReplacePanel.UpdateMatchCount(-1, 0);
            _findReplacePanel.SetStatus("Enter text to find.");
            return null;
        }

        CellSearchResult? result;
        int sheetIndex = _workbook.SelectedIndex;
        var (sheet, active) = (_workbook.SelectedSheet, _cellControl.SelectedCell);
        if (options.Scope == CellSearchScope.Workbook)
        {
            result = forward
                ? CellSearchEngine.FindNextInWorkbook(_workbook, sheetIndex, active, options, out sheetIndex)
                : CellSearchEngine.FindPreviousInWorkbook(_workbook, sheetIndex, active, options, out sheetIndex);
        }
        else
        {
            result = forward
                ? CellSearchEngine.FindNext(sheet.Sheet, active, options, sheet.Id, sheet.Name)
                : CellSearchEngine.FindPrevious(sheet.Sheet, active, options, sheet.Id, sheet.Name);
        }

        _findReplacePanel.SetStatus(string.Empty);
        if (result is null)
        {
            _findReplacePanel.UpdateMatchCount(-1, 0);
            return null;
        }

        if (sheetIndex != _workbook.SelectedIndex)
        {
            SelectWorksheet(sheetIndex);
            if (_workbook.SelectedIndex != sheetIndex)
                return null; // An editor with entries kept the worksheet.
        }

        _cellControl.SelectCell(result.Position);
        _cellControl.ScrollCellIntoView(result.Position);
        RefreshSearch();
        Invalidate(UiInvalidationKind.Render);
        return result;
    }

    public bool ReplaceNext()
    {
        var options = _findReplacePanel.GetOptions();
        if (options.SearchText.Length == 0)
        {
            _findReplacePanel.SetStatus("Enter text to find.");
            return false;
        }

        if (!TryFinishEdits())
            return false;

        // Replace what is selected, or go to the first match and replace that.
        if (_cellControl.SelectedCell is not { } cell || !CellSearchEngine.IsMatch(_cellControl.Sheet, cell.Row, cell.Column, options, out _, out _))
        {
            if (FindNext() is not { } next)
            {
                _findReplacePanel.SetStatus("No match to replace.");
                return false;
            }

            cell = next.Position;
        }

        bool replaced = false;
        ChangeSheet("Replace", sheet => replaced = CellSearchEngine.Replace(sheet, cell, options));
        FindNext();
        _findReplacePanel.SetStatus(replaced ? "Replaced 1 occurrence." : "The match is a calculated result. Search in formulas to change it.");
        return replaced;
    }

    public int ReplaceAll()
    {
        var options = _findReplacePanel.GetOptions();
        if (options.SearchText.Length == 0)
        {
            _findReplacePanel.SetStatus("Enter text to find.");
            return 0;
        }

        if (!TryFinishEdits())
            return 0;

        bool everywhere = options.Scope == CellSearchScope.Workbook;
        int matches = FindMatches(options).Count;
        int count = 0;
        ChangeSheet("Replace all", sheet => count = everywhere
            ? CellSearchEngine.ReplaceAllInWorkbook(_workbook, options)
            : CellSearchEngine.ReplaceAll(sheet, options));

        RefreshSearch();
        string skipped = matches > count ? $" {matches - count} calculated or unchanged {(matches - count == 1 ? "match was" : "matches were")} left as is." : string.Empty;
        _findReplacePanel.SetStatus($"Replaced {count} occurrence{(count == 1 ? "" : "s")} in {(everywhere ? "workbook" : "sheet")}.{skipped}");
        Invalidate(UiInvalidationKind.Render);
        return count;
    }
}
