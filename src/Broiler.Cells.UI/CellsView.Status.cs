using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Label;
using Broiler.UI.Label.Standard;
using Broiler.UI.Standard;

namespace Broiler.Cells.UI;

/// <summary>The footer: what is selected, what just happened, and whether there is unsaved work.</summary>
public partial class CellsView
{
    private static readonly BFontStyle FooterFont = new("Segoe UI", 12);

    private readonly StandardLabel _address = new(string.Empty)
    {
        IsLiteral = true, ToolTipText = "Selected range and number of cells", Font = FooterFont, Trimming = UiTextTrimming.CharacterEllipsis,
    };
    private readonly StandardLabel _status = new("Session only", StandardLabelRole.Muted)
    {
        IsLiteral = true, ToolTipText = "Latest message", Font = FooterFont, Trimming = UiTextTrimming.CharacterEllipsis,
    };
    private readonly StandardButton _readStatus = new()
    {
        Text = "More", AccessibleName = "Read the whole message", ToolTipText = "Read the whole message", Visibility = UiVisibility.Collapsed,
        PaddingX = 4, PaddingY = 1, Font = FooterFont,
    };
    private readonly StandardLabel _unsaved = new("Unsaved changes", StandardLabelRole.Muted)
    {
        AccessibleName = "Unsaved changes", ToolTipText = "The workbook has changes that no file holds yet", Font = FooterFont, Visibility = UiVisibility.Collapsed,
    };
    private string _message = "Session only";
    private string? _question;
    private string _reportedFormulaIssues = string.Empty;

    public StandardLabel AddressLabel => _address;
    public StandardLabel StatusLabel => _status;

    /// <summary>The address of the active cell.</summary>
    public string AddressText => _cellControl.SelectedAddress ?? string.Empty;

    /// <summary>The selected range and how many cells it has, such as <c>A1:B3 · 6 cells</c>.</summary>
    public string SelectionSummary => _address.Text;

    /// <summary>The whole message, even when the footer has to cut it off.</summary>
    public string StatusText => _status.Text;

    private void AddFooter()
    {
        foreach (var element in new UiElement[] { _address, _status, _readStatus, _unsaved })
            AddChild(element);
        _readStatus.Clicked += (_, _) => ShowMessage(_question is null ? "Message" : "Question", StatusText, null);
    }

    /// <summary>
    /// Reports something that needs no answer. While a question is open it stays visible, and the message follows when
    /// the question is settled.
    /// </summary>
    private void SetStatus(string message)
    {
        _message = message;
        if (_question is null)
            ShowStatus(message);
    }

    /// <summary>Lets a host say something in the footer, such as a limit of its window.</summary>
    public void ReportStatus(string message) => SetStatus(message);

    /// <summary>Asks for a confirmation in the footer. It stays there until it is answered or withdrawn with null.</summary>
    private void SetQuestion(string? question)
    {
        if (_question == question)
            return;
        _question = question;
        ShowStatus(question ?? _message);
    }

    private void ShowStatus(string text)
    {
        if (_status.Text == text)
            return;
        _status.Text = text;
        _status.AccessibleName = text;
        Session?.AnnounceStatus(_status, text);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    /// <summary>Explains a failure in full, and keeps it on screen until the user has dealt with it.</summary>
    private void ReportFailure(string heading, string message, (string Text, Action Run)? action)
    {
        SetStatus($"{heading}. {message}");
        ShowMessage(heading, message, action);
    }

    private void ShowMessage(string heading, string message, (string Text, Action Run)? action)
    {
        _messagePanel.Show(heading, message, action);
        MoveChildToFront(_messagePanel);
        RequestFocus(_messagePanel.CloseButton);
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    /// <summary>Reports formula errors when they appear, change or go away, and not again in between.</summary>
    private void UpdateCalculationStatus()
    {
        var issues = _cellControl.Sheet.FormulaIssues;
        string report = issues.Count == 0 ? string.Empty : $"{issues.Count} formula error(s): {issues[0].Cell.ToAddress()} — {issues[0].Message}";
        if (report == _reportedFormulaIssues)
            return;

        _reportedFormulaIssues = report;
        SetStatus(report.Length > 0 ? report : "Formula errors resolved; worksheet recalculated.");
    }

    private void UpdateSelectionSummary()
    {
        var grid = _cellControl.Grid;
        string summary = string.Empty;
        if (grid.GetSelectedRange() is { } bounds)
        {
            var range = new CellRangeAddress(new CellAddress(bounds.StartRow, bounds.StartCol), new CellAddress(bounds.EndRow, bounds.EndCol));
            long cells = CellRanges.CountCells(range);
            string name = CellRanges.Describe(range);

            // Rows and columns can be picked one by one, so their outer bounds may include some that are not selected.
            if (grid.SelectedRows.Count > 0)
                (name, cells) = (DescribeHeaders(grid.SelectedRows, "row", i => (i + 1).ToString()), (long)grid.SelectedRows.Count * grid.Sheet.ColumnCount);
            else if (grid.SelectedColumns.Count > 0)
                (name, cells) = (DescribeHeaders(grid.SelectedColumns, "column", CellAddress.ColumnToLetters), (long)grid.SelectedColumns.Count * grid.Sheet.RowCount);
            summary = $"{name} · {CellRanges.DescribeCount(cells)}";
        }

        if (_address.Text == summary)
            return;
        _address.Text = summary;
        _address.AccessibleName = "Selection: " + summary;

        // The sheet is one element for a screen reader, so moving through it has to be said.
        string content = _cellControl.SelectedCell is { } cell && !summary.Contains(':') ? _cellControl.Sheet[cell] : string.Empty;
        Session?.AnnounceStatus(grid, summary.Contains(':') ? summary : $"{AddressText} {(content.Length == 0 ? "empty" : content)}");
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private static string DescribeHeaders(IReadOnlyList<int> selected, string noun, Func<int, string> name)
    {
        bool connected = selected[^1] - selected[0] + 1 == selected.Count;
        return selected.Count == 1 ? $"{char.ToUpperInvariant(noun[0])}{noun[1..]} {name(selected[0])}"
            : connected ? $"{name(selected[0])}:{name(selected[^1])}" : $"{selected.Count} {noun}s";
    }

    /// <summary>Gives the message the room that the other parts of the footer leave, and offers the rest when it is cut off.</summary>
    private void ArrangeFooter(BRect footer)
    {
        const double gap = 12;
        double right = footer.Right - 12;
        if (_unsaved.Visibility == UiVisibility.Visible)
        {
            double width = Math.Min(BTextMeasurer.MeasureAdvance(_unsaved.Text, _unsaved.Font) + 4, footer.Width / 3);
            _unsaved.Measure(new BSize(width, footer.Height));
            _unsaved.Arrange(new BRect(right - width, footer.Top + 2, width, footer.Height - 4));
            right -= width + gap;
        }

        double left = footer.Left + 12;
        double summary = Math.Min(BTextMeasurer.MeasureAdvance(_address.Text, _address.Font) + 4, Math.Max(60, footer.Width / 3));
        _address.Measure(new BSize(summary, footer.Height));
        _address.Arrange(new BRect(left, footer.Top + 2, summary, footer.Height - 4));
        left += summary + gap;

        double room = Math.Max(0, right - left);
        bool isCut = BTextMeasurer.MeasureAdvance(_status.Text, _status.Font) > room;
        _readStatus.Visibility = isCut ? UiVisibility.Visible : UiVisibility.Collapsed;
        if (isCut)
        {
            const double moreWidth = 46;
            room = Math.Max(0, room - moreWidth - 4);
            _readStatus.Measure(new BSize(moreWidth, footer.Height));
            _readStatus.Arrange(new BRect(right - moreWidth, footer.Top + 1, moreWidth, footer.Height - 2));
        }

        _status.Measure(new BSize(room, footer.Height));
        _status.Arrange(new BRect(left, footer.Top + 2, room, footer.Height - 4));
    }
}
