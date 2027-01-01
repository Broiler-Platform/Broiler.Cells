using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;

namespace Broiler.Cells.Core;

/// <summary>One kind of content that a file format would leave out.</summary>
/// <param name="Worksheet">The worksheet it is on.</param>
/// <param name="Content">What is left out, such as <c>2 formulas (only their results are written)</c>.</param>
/// <param name="IsLayout">
/// Whether it only concerns how the worksheet is shown, such as a column width. Nobody loses work with it, so it is
/// mentioned but does not stop a save.
/// </param>
public sealed record FormatOmission(string Worksheet, string Content, bool IsLayout = false);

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
                {
                    if (sheet.DataValidations.Any(v => v.Type is DataValidationType.Custom or DataValidationType.Time))
                        omissions.Add(new FormatOmission(name, "the conditions of custom and time validations"));
                }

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
        foreach (var position in sheet.PopulatedPositions)
        {
            var content = sheet.GetContent(position.Row, position.Column);
            string text = sheet[position];
            if (content.Formula is not null)
                formulas++;
            else if (content.Value.IsNumber && text != content.Input && text != content.Value.Format())
                numberFormats++;

            if (content.Font != default || content.Shading.A > 0 || content.Borders != default
                || content.Alignment != TextAlignment.Left || content.VerticalAlignment is not (CellVerticalAlignment.Center or CellVerticalAlignment.Top)
                || (content.WrapText && !text.Contains('\n')))
                styles++;
            if (content.Note is not null) notes++;
            if (content.Hyperlink is not null) links++;
        }

        AddCount(formulas, "formula", "(only results are written)");
        AddCount(numberFormats, "formatted number", "(only the displayed text is written)");
        AddCount(styles, "styled cell");
        AddCount(notes, "note");
        AddCount(links, "link");
        AddCount(sheet.Merges.Count, "merged range");
        AddCount(sheet.DataValidations.Count, "data validation rule");
        AddCount(sheet.ConditionalFormats.Count, "conditional format");

        if (sheet.GetExplicitColumnWidths() is not null || Enumerable.Range(0, sheet.RowCount).Any(r => sheet.GetRowHeight(r) is not null))
            AddLayout("column widths and row heights");
        if (sheet.AutoFilter is not null)
            AddLayout("the filter");
        if (sheet.MaxRowOutlineLevel > 0 || sheet.MaxColumnOutlineLevel > 0)
            AddLayout("row and column groups");
        if (sheet.FrozenRows > 0 || sheet.FrozenColumns > 0 || sheet.HasSplit)
            AddLayout("frozen or split panes");

        void AddCount(int count, string singular, string? detail = null)
        {
            if (count > 0)
                omissions.Add(new FormatOmission(name, $"{count} {singular}{(count == 1 ? "" : "s")}{(detail is null ? "" : " " + detail)}"));
        }

        void AddLayout(string content) => omissions.Add(new FormatOmission(name, content, IsLayout: true));
    }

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

        void Add(string content) => omissions.Add(new FormatOmission(name, content));
    }

    private static IEnumerable<(string Name, SheetModel Sheet)> Worksheets(SheetModel sheet) =>
        sheet.Workbook?.Sheets.Select(s => (s.Name, s.Sheet)) ?? [(NameOf(sheet), sheet)];

    private static string NameOf(SheetModel sheet) =>
        sheet.Workbook?.Sheets.FirstOrDefault(s => ReferenceEquals(s.Sheet, sheet))?.Name ?? "Sheet1";

    private static string Extension(string fileName) => Path.GetExtension(fileName).ToLowerInvariant();
}
