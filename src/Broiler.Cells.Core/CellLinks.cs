using Broiler.Documents;
using Broiler.Documents.Model;

namespace Broiler.Cells.Core;

/// <summary>
/// Reads and writes where links lead to. Apart from web and mail addresses these are places in the workbook: a cell such
/// as <c>A10</c> or <c>'My sheet'!A1</c>, a range, or the name of a worksheet, each with or without a leading <c>#</c>.
/// </summary>
public static class CellLinks
{
    /// <summary>Whether a target is a web or mail address. Files keep no other target outside the workbook.</summary>
    public static bool IsAddress(string target) => !target.StartsWith('#') && DocumentLinkTarget.IsAllowed(target);

    /// <summary>Writes the first cell of a worksheet as a target.</summary>
    public static string ToPlace(string worksheet) => $"#{Quote(worksheet)}!A1";

    /// <summary>Finds the cell that a target stands for, seen from the worksheet that has the link.</summary>
    public static bool TryFindPlace(string target, SheetModel from, out SheetModel sheet, out CellPosition cell) =>
        TryFindPlace(target, from, out sheet, out _, out cell);

    /// <summary>
    /// Gives a link the form that XLSX and ODS files keep. XLSX files lose a place that does not name its worksheet, and both
    /// lose a place with a space in it when it starts with <c>#</c>.
    /// </summary>
    public static CellHyperlink ForFile(CellHyperlink link, SheetModel from)
    {
        ArgumentNullException.ThrowIfNull(link);
        string target = link.Target;
        if (IsAddress(target))
            return link;

        if (TryFindPlace(target, from, out var sheet, out string reference, out _)
            && from.Workbook?.Sheets.FirstOrDefault(s => ReferenceEquals(s.Sheet, sheet)) is { } worksheet)
            target = $"#{Quote(worksheet.Name)}!{reference}";
        if (!DocumentLinkTarget.IsAllowed(target))
            target = target.TrimStart('#');
        return target == link.Target ? link : link with { Target = target };
    }

    private static bool TryFindPlace(string target, SheetModel from, out SheetModel sheet, out string reference, out CellPosition cell)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(from);
        string place = target.Trim().TrimStart('#').Trim();

        // OpenDocument programs separate the worksheet with a dot.
        int separator = place.LastIndexOf('!');
        if (separator < 0)
            separator = place.LastIndexOf('.');
        reference = place[(separator + 1)..].Trim();
        if (TryFindSheet(separator < 0 ? null : place[..separator], from, out sheet) && TryReadCell(reference, sheet, out cell))
            return true;

        // The name of a worksheet alone stands for its first cell.
        (reference, cell) = ("A1", default);
        return place.Length > 0 && from.Workbook is not null && TryFindSheet(place, from, out sheet);
    }

    private static bool TryFindSheet(string? name, SheetModel from, out SheetModel sheet)
    {
        sheet = from;
        if (name is null || from.Workbook is not { } workbook)
            return true;

        name = name.Trim();
        if (name.Length > 1 && name[0] == '\'' && name[^1] == '\'')
            name = name[1..^1].Replace("''", "'", StringComparison.Ordinal);
        if (!workbook.TryGetSheet(name, out var found))
            return false;
        sheet = found;
        return true;
    }

    // Of a range, the first cell is shown.
    private static bool TryReadCell(string reference, SheetModel sheet, out CellPosition cell)
    {
        int end = reference.IndexOf(':');
        bool isCell = CellAddress.TryParse(end < 0 ? reference : reference[..end], out var address)
            && address.Row < sheet.RowCount && address.Column < sheet.ColumnCount;
        cell = isCell ? new CellPosition(address.Row, address.Column) : default;
        return isCell;
    }

    // As in formulas, a name needs quotes unless it is a plain word that cannot be taken for a cell.
    private static string Quote(string name)
    {
        const int spreadsheetColumns = 16_384;
        bool isPlain = !char.IsDigit(name[0]) && name.All(c => char.IsLetterOrDigit(c) || c == '_')
            && !(CellAddress.TryParse(name, out var address) && address.Column < spreadsheetColumns);
        return isPlain ? name : $"'{name.Replace("'", "''", StringComparison.Ordinal)}'";
    }
}
