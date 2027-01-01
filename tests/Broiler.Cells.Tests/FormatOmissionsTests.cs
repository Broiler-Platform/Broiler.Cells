using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Graphics.Color;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

public sealed class FormatOmissionsTests
{
    private static string[] Lost(SheetModel sheet, string name) =>
        [.. FormatOmissions.Find(sheet, name).Where(o => !o.IsLayout).Select(o => $"{o.Worksheet}: {o.Content}")];

    [Fact]
    public void PlainCellsLoseNothingInACsvFile()
    {
        var sheet = SheetCsvSerializer.LoadForEditing(new MemoryStream("Item,Quantity\nPens,4\n"u8.ToArray()));
        _ = new WorkbookModel(sheet);
        sheet.SetInput(2, 0, "Paper");
        sheet.SetInput(2, 1, "12.50");
        sheet.SetInput(3, 0, "2026-02-03");
        sheet.SetInput(4, 0, "two\nlines");
        sheet.SetInput(5, 0, "'0012");
        sheet.SetColumnWidth(0, 120);

        Assert.Empty(Lost(sheet, "prices.csv"));
        Assert.Equal("column widths and row heights", Assert.Single(FormatOmissions.Find(sheet, "prices.csv")).Content);
        Assert.Empty(FormatOmissions.Find(sheet, "prices.xlsx"));
    }

    [Fact]
    public void ACsvFileNamesEverythingItWouldLeaveOut()
    {
        var workbook = TwoSheets();
        var sheet = workbook.Sheets[1].Sheet;
        sheet.SetInput(1, 0, "2");
        sheet.SetInput(2, 0, "=A2*2", CellEntryMode.Formula);
        sheet.SetInput(3, 0, "1234.5");
        sheet.SetNumberFormat(3, 0, "$#,##0.00");
        sheet.SetCellShading(4, 0, BColor.Red);
        sheet.SetCellFont(5, 0, new InlineStyle { Bold = true });
        sheet.SetCellNote(1, 0, "note");
        sheet.AddDataValidation(ListRule("a,b", "D1"));
        sheet.MergeCells(8, 0, 8, 1, center: false);
        sheet.AddConditionalFormat(Highlight(new(Documents.Model.Spreadsheets.ConditionalFormatRuleType.DuplicateValues), "A1:A3"));

        Assert.Equal([
            "Sheet1: the whole worksheet",
            "Sheet2: 1 formula (only results are written)",
            "Sheet2: 1 formatted number (only the displayed text is written)",
            "Sheet2: 2 styled cells",
            "Sheet2: 1 note",
            "Sheet2: 1 merged range",
            "Sheet2: 1 data validation rule",
            "Sheet2: 1 conditional format"], Lost(sheet, "export.csv"));
        Assert.Empty(FormatOmissions.Find(sheet, "export.xlsx"));
        Assert.Empty(FormatOmissions.Find(sheet, "export.ods"));
    }

    [Theory]
    [InlineData("a.csv", true, true)]
    [InlineData("a.TSV", true, true)]
    [InlineData("a.xlsx", false, true)]
    [InlineData("a.ods", false, true)]
    [InlineData("a.xls", false, true)]
    [InlineData("a.pdf", false, false)]
    [InlineData("a.html", false, false)]
    [InlineData("a.md", false, false)]
    public void OnlyFormatsThatBringTheWorkbookBackCountAsDocuments(string name, bool textOnly, bool document)
    {
        Assert.Equal(textOnly, FormatOmissions.IsTextOnly(name));
        Assert.Equal(document, FormatOmissions.CanHoldDocument(name));
    }

    [Fact]
    public void ARefusedXlsExportSaysWhichWorksheetAndWhat()
    {
        var workbook = TwoSheets();
        workbook.Sheets[1].Sheet.AddDataValidation(ListRule("a,b", "D1"));
        using var output = new MemoryStream();

        var error = Assert.Throws<InvalidDataException>(() => SheetDocumentSerializer.Save(workbook.Sheets[0].Sheet, output, "old.xls"));

        Assert.Contains("Sheet2: data validation", error.Message);
        Assert.Equal(0, output.Length);
    }
}
