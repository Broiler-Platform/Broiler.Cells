using Broiler.Cells.Core;

namespace Broiler.Cells.UI;

/// <summary>The example that every Cells head shows when it starts without a document.</summary>
public static class CellsSample
{
    /// <summary>Names the worksheet, so the tab says that this is not the user's own data.</summary>
    public const string WorksheetName = "Example";

    public const string Notice = "Example data. Choose File > New for an empty workbook.";

    /// <summary>
    /// Creates the example. Quantities are entered as numbers, so that a first formula over them calculates, and the
    /// result counts as saved.
    /// </summary>
    public static SheetModel Create()
    {
        var sheet = new SheetModel();
        sheet.SetInput(0, 0, "Item");
        sheet.SetInput(0, 1, "Quantity");
        sheet.SetInput(1, 0, "Paper");
        sheet.SetInput(1, 1, "12");
        sheet.SetInput(2, 0, "Pens");
        sheet.SetInput(2, 1, "4");
        sheet.SetInput(4, 0, "Long text stays inside this cell");
        sheet.SetInput(9, 9, "Last cell");

        // The workbook starts its history here, after the cells were filled in.
        _ = new WorkbookModel(sheet, WorksheetName);
        return sheet;
    }

    /// <summary>Whether a worksheet is the untouched example rather than a document.</summary>
    public static bool IsExample(WorkbookModel workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        return workbook.Sheets.Count == 1 && workbook.Sheets[0].Name == WorksheetName;
    }
}
