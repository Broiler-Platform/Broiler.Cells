using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Cells.Core;

/// <summary>One kind of content that a file format would leave out.</summary>
/// <param name="Worksheet">The worksheet it is on.</param>
/// <param name="Content">What is left out, such as <c>2 formulas (only their results are written)</c>.</param>
/// <param name="IsLayout">
/// Whether it only concerns how the worksheet is shown, such as a column width. Nobody loses work with it, so it is
/// mentioned but does not stop a save.
/// </param>
/// <param name="StopsExport">Whether the writer of this format refuses the whole workbook because of it.</param>
public sealed record FormatOmission(string Worksheet, string Content, bool IsLayout = false, bool StopsExport = false);

/// <summary>
/// Tells, before anything is written, what a file format cannot hold. The limits are those measured by saving and
/// reopening each feature with the document codecs; see docs/spreadsheet-file-support.md.
/// </summary>
public static class FormatOmissions
{
    /// <summary>Whether the format holds one worksheet's text and nothing else.</summary>
    public static bool IsTextOnly(string fileName) => Extension(fileName) is ".csv" or ".tsv";

    /// <summary>
    /// Whether a file in this format can stand for the workbook. HTML, PDF and Markdown cannot: they are made to be
    /// read, and opening one does not bring the workbook back.
    /// </summary>
    public static bool CanHoldDocument(string fileName) =>
        IsTextOnly(fileName) || SheetDocumentSerializer.IsWorkbook(fileName);

    /// <summary>
    /// Lists what saving the workbook under this name would leave out. Formats that hold a single worksheet are
    /// checked with <paramref name="activeSheet"/>, because that is the one they write.
    /// </summary>
    public static IReadOnlyList<FormatOmission> Find(SheetModel activeSheet, string fileName)
    {
        ArgumentNullException.ThrowIfNull(activeSheet);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var omissions = new List<FormatOmission>();
        string activeName = NameOf(activeSheet);

        switch (Extension(fileName))
        {
            case ".csv" or ".tsv":
                foreach (var other in activeSheet.Workbook?.Sheets ?? [])
                {
                    if (!ReferenceEquals(other.Sheet, activeSheet))
                        omissions.Add(new FormatOmission(other.Name, "the whole worksheet"));
                }

                AddTextOmissions(omissions, activeName, activeSheet);
                break;

            case ".xls":
                foreach (var (name, sheet) in Worksheets(activeSheet))
                    AddXlsOmissions(omissions, name, sheet);
                break;

            case ".ods":
                foreach (var (name, sheet) in Worksheets(activeSheet))
                    AddOdsOmissions(omissions, name, sheet);
                break;
        }

        return omissions;
    }

    /// <summary>Joins omissions into one readable sentence fragment, grouped by worksheet.</summary>
    public static string Describe(IEnumerable<FormatOmission> omissions) => string.Join("; ", omissions
        .GroupBy(o => o.Worksheet, StringComparer.Ordinal)
        .Select(sheet => $"{sheet.Key}: {string.Join(", ", sheet.Select(o => o.Content))}"));

    private static void AddTextOmissions(List<FormatOmission> omissions, string name, SheetModel sheet)
    {
        int formulas = 0, numberFormats = 0, styles = 0, notes = 0, links = 0;
        var usualFace = FindUsualFace(sheet);
        foreach (var position in sheet.PopulatedPositions)
        {
            var content = sheet.GetContent(position.Row, position.Column);
            string text = sheet[position];
            if (content.Formula is not null)
                formulas++;
            else if (content.Value.IsNumber && text != content.Input && text != content.Value.Format())
                numberFormats++;

            if (IsTextStyled(content, usualFace) || content.Shading.A > 0 || content.Borders.IsVisible || (content.WrapText && !text.Contains('\n')))
                styles++;
            if (content.Note is not null) notes++;
            if (content.Hyperlink is not null) links++;
        }

        AddCount(formulas, "formula", " (only results are written)");
        AddCount(numberFormats, "formatted number", " (only the displayed text is written)");
        AddCount(styles, "styled cell");
        AddCount(notes, "note");
        AddCount(links, "link");
        AddCount(sheet.Merges.Count, "merged range");
        AddCount(sheet.DataValidations.Count, "data validation rule");
        AddCount(sheet.ConditionalFormats.Count, "conditional format");

        if (sheet.GetExplicitColumnWidths() is not null || Enumerable.Range(0, sheet.RowCount).Any(r => sheet.GetRowHeight(r) is not null))
            AddLayout("column widths and row heights");
        if (sheet.HiddenRows.Count > 0 || sheet.HiddenColumns.Count > 0)
            AddLayout("which rows and columns are hidden");
        if (!sheet.ShowGridlines)
            AddLayout("hidden gridlines");
        if (sheet.AutoFilter is not null)
            AddLayout("the filter");
        if (sheet.MaxRowOutlineLevel > 0 || sheet.MaxColumnOutlineLevel > 0)
            AddLayout("row and column groups");
        if (sheet.FrozenRows > 0 || sheet.FrozenColumns > 0 || sheet.HasSplit)
            AddLayout("frozen or split panes");

        void AddCount(int count, string singular, string detail = "")
        {
            if (count > 0)
                omissions.Add(new FormatOmission(name, Count(count, singular) + detail));
        }

        void AddLayout(string content) => omissions.Add(new FormatOmission(name, content, IsLayout: true));
    }

    private static string Count(int count, string singular) => $"{count} {singular}{(count == 1 ? "" : "s")}";

    private static void AddOdsOmissions(List<FormatOmission> omissions, string name, SheetModel sheet)
    {
        var cells = sheet.PopulatedPositions.Where(p => !sheet.IsCoveredCell(p.Row, p.Column))
            .Select(p => (Position: p, Content: sheet.GetContent(p.Row, p.Column))).ToArray();
        int refused = cells.Count(c => c.Content.NumberFormat is { } format && !SheetDocumentSerializer.IsOdsNumberFormat(format));
        if (refused > 0)
            omissions.Add(new FormatOmission(name, Count(refused, "number format") + " that ODS files do not have", StopsExport: true));

        // Custom and time conditions are dropped, and "at least" and "at most" are read back as "equal to".
        int changed = sheet.DataValidations.Count(v => v.Type is DataValidationType.Custom or DataValidationType.Time
            || (v.Type is not (DataValidationType.List or DataValidationType.None)
                && v.Operator is DataValidationOperator.GreaterThanOrEqual or DataValidationOperator.LessThanOrEqual));
        if (changed > 0)
            omissions.Add(new FormatOmission(name, Count(changed, "data validation rule") + (changed == 1 ? " (its condition would change)" : " (their conditions would change)")));

        // A cell with nothing to see in it only keeps its properties when something follows in the same row.
        bool IsWritten((CellPosition Position, CellContent Content) cell) => !string.IsNullOrWhiteSpace(sheet[cell.Position])
            || cell.Content.Shading.A > 0 || cell.Content.Borders.IsVisible || cell.Content.Note is not null
            || sheet.IsMergedRoot(cell.Position.Row, cell.Position.Column);
        var written = cells.Where(IsWritten).ToArray();
        var lastInRow = written.GroupBy(c => c.Position.Row).ToDictionary(g => g.Key, g => g.Max(c => c.Position.Column));
        var empty = cells.Where(c => c.Position.Column > lastInRow.GetValueOrDefault(c.Position.Row, -1)).ToArray();
        int links = cells.Count(c => !IsWritten(c) && c.Content.Hyperlink is not null);
        if (links > 0)
            omissions.Add(new FormatOmission(name, Count(links, "link") + " without text"));
        var usualFace = FindUsualFace(sheet);
        if (empty.Any(c => c.Content.Hyperlink is null && (IsTextStyled(c.Content, usualFace) || c.Content.WrapText || c.Content.NumberFormat is not (null or "General"))))
            AddLayout("font, alignment and number format of empty cells");
        if (cells.Any(c => IsTransparent(c.Content.Shading) || (c.Content.Font.Foreground is { } color && IsTransparent(color))))
            AddLayout("transparency of colors");

        int lastRow = written.Select(c => c.Position.Row).DefaultIfEmpty(-1).Max(), lastColumn = written.Select(c => c.Position.Column).DefaultIfEmpty(-1).Max();
        if (Enumerable.Range(lastRow + 1, sheet.RowCount - lastRow - 1).Any(r => sheet.IsRowHidden(r) || sheet.GetRowOutlineLevel(r) > 0 || sheet.GetRowHeight(r) is not null)
            || Enumerable.Range(lastColumn + 1, sheet.ColumnCount - lastColumn - 1).Any(c => sheet.GetColumnWidth(c) is not null))
            AddLayout("sizes, hidden rows and row groups after the last entry");
        if (sheet.AutoFilter?.Columns?.Any(c => !c.IncludeBlanks) == true)
            AddLayout("whether the filter shows blank cells");

        void AddLayout(string content) => omissions.Add(new FormatOmission(name, content, IsLayout: true));
    }

    private static bool IsTransparent(BColor color) => color.A is > 0 and < 255;

    /// <summary>
    /// Whether someone chose how the text looks. Opened cells name a font, a color and the alignment of their kind of value
    /// even when nobody did.
    /// </summary>
    private static bool IsTextStyled(CellContent content, (string? Family, float? Size, BColor Color) usualFace)
    {
        var (font, face, value) = (content.Font, FaceOf(content.Font), content.Value);
        var natural = value.IsEmpty || value.IsText ? TextAlignment.Left : value.IsNumber ? TextAlignment.Right : TextAlignment.Center;
        return font.Bold || font.Italic || font.Underline || font.Strikethrough || (face != default && face != usualFace)
            || (content.Alignment != TextAlignment.Left && content.Alignment != natural)
            || content.VerticalAlignment is not (CellVerticalAlignment.Center or CellVerticalAlignment.Top);
    }

    private static (string? Family, float? Size, BColor Color) FaceOf(InlineStyle font) =>
        (font.FontFamily, font.FontSize, font.Foreground is { A: > 0 } color ? color : default);

    private static (string? Family, float? Size, BColor Color) FindUsualFace(SheetModel sheet) =>
        sheet.ImportedWorksheet?.Rows.SelectMany(r => r.Cells).GroupBy(c => FaceOf(c.Font)).MaxBy(g => g.Count())?.Key ?? default;

    // The XLS writer refuses the whole export when it meets one of these, so the list says why rather than what is lost.
    private static void AddXlsOmissions(List<FormatOmission> omissions, string name, SheetModel sheet)
    {
        if (sheet.Merges.Count > 0) Add("merged cells");
        if (sheet.DataValidations.Count > 0) Add("data validation");
        if (sheet.ConditionalFormats.Count > 0) Add("conditional formatting");
        if (sheet.AutoFilter is not null) Add("a filter");
        if (sheet.FrozenRows > 0 || sheet.FrozenColumns > 0 || sheet.HasSplit) Add("frozen or split panes");
        if (sheet.PopulatedPositions.Any(p => sheet.HasCellNote(p.Row, p.Column) || sheet.HasCellHyperlink(p.Row, p.Column)))
            Add("notes or links");

        void Add(string content) => omissions.Add(new FormatOmission(name, content, StopsExport: true));
    }

    private static IEnumerable<(string Name, SheetModel Sheet)> Worksheets(SheetModel sheet) =>
        sheet.Workbook?.Sheets.Select(s => (s.Name, s.Sheet)) ?? [(NameOf(sheet), sheet)];

    private static string NameOf(SheetModel sheet) =>
        sheet.Workbook?.Sheets.FirstOrDefault(s => ReferenceEquals(s.Sheet, sheet))?.Name ?? "Sheet1";

    private static string Extension(string fileName) => Path.GetExtension(fileName).ToLowerInvariant();
}
