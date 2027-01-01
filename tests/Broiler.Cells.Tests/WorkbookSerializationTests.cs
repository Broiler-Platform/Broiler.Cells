using Broiler.Cells.Core;
using Broiler.Documents;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Documents.Ods;
using Broiler.Documents.Xls;
using Broiler.Documents.Xlsx;
using Broiler.Graphics.Color;
using Xunit;

namespace Broiler.Cells.Tests;

public sealed class WorkbookSerializationTests
{
    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void AppearanceOnEmptyCellSurvivesSaveAndReset(string extension)
    {
        var sheet = new SheetModel(2, 2);
        var color = new BColor(23, 89, 145);
        sheet.SetCellShading(1, 1, color);
        sheet.SetCellFont(1, 1, new InlineStyle { Foreground = color });
        sheet.SetCellBorders(1, 1, CellBorders.All(new TableBorder(color, 2, TableBorderStyle.Dashed)));

        SheetModel RoundTrip(SheetModel input)
        {
            using var bytes = new MemoryStream();
            SheetDocumentSerializer.Save(input, bytes, "appearance" + extension);
            bytes.Position = 0;
            return SheetDocumentSerializer.Load(bytes, "appearance" + extension);
        }

        var restored = RoundTrip(sheet);
        var content = restored.GetContent(1, 1);
        Assert.Equal(color, content.Shading);
        Assert.Equal(color, content.Font.Foreground);
        Assert.Equal(color, content.Borders.Top.Color);
        Assert.Equal(TableBorderStyle.Dashed, content.Borders.Top.Style);
        Assert.Equal(extension == ".xlsx" ? 1.5 : 2, content.Borders.Top.Width);
        Assert.True(content.Value.IsEmpty);

        restored.SetCellShading(1, 1, default);
        restored.SetCellFont(1, 1, content.Font with { Foreground = default });
        restored.SetCellBorders(1, 1, default);
        restored[1, 1] = "Keep the reset cell in the file";
        var exported = SheetDocumentSerializer.ToSpreadsheetWorkbook(restored).Sheets[0][1, 1]!;
        Assert.Equal(0, exported.Shading.A);
        Assert.Equal(0, exported.Font.Foreground.A);
        Assert.False(exported.Borders.IsVisible);
        var reset = RoundTrip(restored).GetContent(1, 1);
        Assert.Equal(0, reset.Shading.A);
        Assert.False(reset.Borders.IsVisible);
        Assert.NotEqual(color, reset.Font.Foreground);
    }

    private static DocumentCodec Codec(string extension) => extension switch
    {
        ".xls" => new XlsDocumentCodec(),
        ".xlsx" => new XlsxDocumentCodec(),
        ".ods" => new OdsDocumentCodec(),
        _ => throw new ArgumentOutOfRangeException(nameof(extension)),
    };
    private static SpreadsheetWorkbook Workbook(DocumentReadResult result) => result is XlsxReadResult x ? x.Workbook : ((OdsReadResult)result).Workbook;

    [Fact]
    public void XlsRoundTripRetainsMultipleWorksheets()
    {
        var workbook = new WorkbookModel(new SheetModel(2, 2), "First");
        workbook.SelectedSheet.Sheet[0, 0] = "one";
        var second = new SheetModel(2, 2);
        second[1, 1] = "two";
        workbook.Add("Second", second);

        using var output = new MemoryStream();
        SheetDocumentSerializer.Save(second, output, "book.XLS");
        output.Position = 0;
        var restored = SheetDocumentSerializer.Load(output, "book.XLS");

        Assert.True(SheetDocumentSerializer.IsWorkbook("book.XLS"));
        Assert.Equal(100, restored.RowCount);
        Assert.Equal(100, restored.ColumnCount);
        Assert.Equal("one", restored[0, 0]);
        Assert.Equal(2, restored.Workbook!.Sheets.Count);
        Assert.Equal("Second", restored.Workbook.Sheets[1].Name);
        Assert.Equal("two", restored.Workbook.Sheets[1].Sheet[1, 1]);
    }

    [Fact]
    public void XlsExportDoesNotPublishPartialOutput()
    {
        var sheet = new SheetModel(2, 2);
        sheet[0, 0] = "frozen";
        sheet.FreezePanes(1, 0);
        using var output = new MemoryStream();

        var error = Assert.Throws<InvalidDataException>(() => SheetDocumentSerializer.Save(sheet, output, "book.xls"));

        Assert.Contains("xls.write.sheet-view", error.Message);
        Assert.Equal(0L, output.Length);
    }

    // ODS currently serializes cell order; explicit blanks produce a valid sparse-position fixture.
    private static SpreadsheetWorkbook Dense(SpreadsheetWorkbook source) => new(source.Sheets.Select(sheet =>
        new SpreadsheetWorksheet(sheet.Name, Enumerable.Range(0, sheet.RowCount).Select(row =>
            new SpreadsheetRow(row, Enumerable.Range(0, sheet.ColumnCount).Select(col =>
                sheet[row, col] ?? new SpreadsheetCell(new CellAddress(row, col), CellValue.Empty)).ToArray())).ToArray())).ToArray());

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void TypedCellsFormulasSecondSheetAndSparseCoordinatesSurviveEditing(string extension)
    {
        var original = new SpreadsheetWorkbook([
            new SpreadsheetWorksheet("Budget", [
                new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromNumber(42))]),
                new SpreadsheetRow(1, []),
                new SpreadsheetRow(2, [
                    new SpreadsheetCell(new CellAddress(2, 1), CellValue.FromNumber(84), formula: "=A1*2", cachedText: "84"),
                    new SpreadsheetCell(new CellAddress(2, 2), CellValue.FromText("before"))])]),
            new SpreadsheetWorksheet("Retained", [new SpreadsheetRow(0, [new SpreadsheetCell(new CellAddress(0, 0), CellValue.True)])])]);
        using var input = new MemoryStream();
        Codec(extension).Write(Dense(original).ToRichTextDocument(), input);
        input.Position = 0;
        var sheet = SheetDocumentSerializer.Load(input, "budget" + extension);
        Assert.All(sheet.Workbook!.Sheets, worksheet =>
        {
            Assert.Equal(100, worksheet.Sheet.RowCount);
            Assert.Equal(100, worksheet.Sheet.ColumnCount);
        });
        sheet[99, 99] = "last cell";
        Assert.Equal("42", sheet[0, 0]);
        Assert.Equal("84", sheet[2, 1]);
        Assert.Contains("first of 2", sheet.ImportNotice);
        sheet[2, 2] = "edited <&> ü";
        using var output = new MemoryStream();
        SheetDocumentSerializer.Save(sheet, output, "copy" + extension);
        output.Position = 0;
        var restored = Workbook(Codec(extension).Read(output));
        Assert.Equal(2, restored.Sheets.Count);
        Assert.Equal("Budget", restored.Sheets[0].Name);
        Assert.Equal(42, restored.Sheets[0][0, 0]!.Value.Number);
        Assert.Equal("=A1*2", restored.Sheets[0][2, 1]!.Formula);
        Assert.Equal("edited <&> ü", restored.Sheets[0][2, 2]!.CachedText);
        Assert.Equal("last cell", restored.Sheets[0][99, 99]!.CachedText);
        Assert.True(restored.Sheets[1][0, 0]!.Value.Boolean);
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    [InlineData(".xls")]
    public void NewSheetExportsLiteralFormulaLikeTextAndMultilineUnicode(string extension)
    {
        var sheet = new SheetModel(2, 2);
        sheet[0, 0] = "=1+1";
        sheet[1, 1] = "first\nsecond ü";
        using var stream = new MemoryStream();
        SheetDocumentSerializer.Save(sheet, stream, "new" + extension);
        stream.Position = 0;
        var read = SheetDocumentSerializer.Load(stream, "new" + extension);
        Assert.Equal(sheet[0, 0], read[0, 0]);
        Assert.Equal(sheet[1, 1], read[1, 1]);
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    [InlineData(".xls")]
    public void OversizedWorkbookIsRefusedWithoutTruncation(string extension)
    {
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("TooWide", [new SpreadsheetRow(0,
            [new SpreadsheetCell(new CellAddress(0, SheetModel.MaximumColumns), CellValue.FromText("outside"))])])]);
        using var stream = new MemoryStream();
        Codec(extension).Write(Dense(workbook).ToRichTextDocument(), stream);
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => SheetDocumentSerializer.Load(stream, "wide" + extension));
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void DesktopImportProtectsOriginalButAllowsSavingACopy(string extension)
    {
        string original = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
        string copy = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
        try
        {
            var sheet = new SheetModel(2, 2);
            sheet[0, 0] = "before";
            SheetDocumentSerializer.Save(sheet, original);
            byte[] bytes = File.ReadAllBytes(original);
            var view = new Broiler.Cells.UI.CellsView(new SheetModel(1, 1));
            view.Load(original);
            Assert.Throws<InvalidDataException>(() => view.Save(original));
            Assert.Equal(bytes, File.ReadAllBytes(original));
            view.Save(copy);
            Assert.Equal("before", SheetDocumentSerializer.Load(copy)[0, 0]);
        }
        finally { File.Delete(original); File.Delete(copy); }
    }

    [Fact]
    public void UnsupportedExportDoesNotOverwriteDestination()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsm");
        try
        {
            File.WriteAllText(path, "original");
            Assert.Throws<NotSupportedException>(() => SheetDocumentSerializer.Save(new SheetModel(1, 1), path));
            Assert.Equal("original", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void CellStylingAndDimensionsSurviveEditing(string extension)
    {
        var font = new InlineStyle { Bold = true, Italic = true, FontSize = 14, Foreground = Broiler.Graphics.Color.BColor.Red };
        var borders = new CellBorders(new TableBorder(Broiler.Graphics.Color.BColor.Green, 1.5, TableBorderStyle.Solid), default, default, default);
        var shading = Broiler.Graphics.Color.BColor.Blue;
        var original = new SpreadsheetWorkbook([
            new SpreadsheetWorksheet("Styles", [
                new SpreadsheetRow(0, [
                    new SpreadsheetCell(new CellAddress(0, 0), CellValue.FromNumber(100), numberFormat: "#,##0.00", shading: shading)
                    {
                        Font = font,
                        Borders = borders,
                        Alignment = TextAlignment.Right,
                        VerticalAlignment = CellVerticalAlignment.Bottom
                    }
                ], height: 35)
            ], columnWidths: [120])
        ]);

        using var input = new MemoryStream();
        Codec(extension).Write(original.ToRichTextDocument(), input);
        input.Position = 0;

        var sheet = SheetDocumentSerializer.Load(input, "styles" + extension);
        Assert.Equal("100.00", sheet[0, 0]); // shown in its number format from the start, not only after an edit

        var loadedContent = sheet.GetContent(0, 0);
        Assert.Equal(shading, loadedContent.Shading);
        Assert.True(loadedContent.Font.Bold);
        Assert.Equal(TextAlignment.Right, loadedContent.Alignment);

        // Edit the value and resize dimensions
        sheet[0, 0] = "200";
        sheet.SetColumnWidth(0, 180);
        sheet.SetRowHeight(0, 45);

        using var output = new MemoryStream();
        SheetDocumentSerializer.Save(sheet, output, "edited" + extension);
        output.Position = 0;

        var restored = Workbook(Codec(extension).Read(output));
        var restoredCell = restored.Sheets[0][0, 0]!;
        Assert.Equal(shading, restoredCell.Shading);
        Assert.True(restoredCell.Font.Bold);
        Assert.True(restoredCell.Font.Italic);
        Assert.Equal(14, restoredCell.Font.FontSize);
        Assert.Equal(Broiler.Graphics.Color.BColor.Red, restoredCell.Font.Foreground);
        Assert.Equal(TextAlignment.Right, restoredCell.Alignment);
        Assert.Equal(CellVerticalAlignment.Bottom, restoredCell.VerticalAlignment);
        Assert.Equal(1.5, restoredCell.Borders.Left.Width);
        Assert.Equal(45, restored.Sheets[0].Rows[0].Height);
        Assert.Equal(180, restored.Sheets[0].ColumnWidths[0]);
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void RemovingImportedContentSurvivesSaving(string extension)
    {
        var source = new SheetModel(10, 10);
        source.SetInput(0, 0, "remove me");
        source.SetInput(1, 0, "12");
        source.SetInput(2, 0, "styled");
        source.SetCellNote(2, 0, "a note", "me");
        source.SetCellHyperlink(2, 0, "https://example.com");
        source.SetCellWrapText(2, 0, true);
        source.SetCellAlignment(2, 0, TextAlignment.Right);
        source.SetRowHidden(4, true);
        source.SetColumnWidth(3, 150);
        source.SetInput(9, 9, "last"); // ODS drops the layout of rows and columns after the last cell
        var sheet = Reopen(source, extension);
        Assert.True(sheet.IsRowHidden(4));
        Assert.Equal("https://example.com", sheet.GetCellHyperlink(2, 0)?.Target);

        sheet[0, 0] = string.Empty;
        sheet.SetInput(1, 0, string.Empty);
        sheet.ClearCellNote(2, 0);
        sheet.ClearCellHyperlink(2, 0);
        sheet.SetCellWrapText(2, 0, false);
        sheet.SetCellAlignment(2, 0, TextAlignment.Left);
        sheet.SetRowHidden(4, false);
        sheet.SetColumnWidth(3, 90);

        // First in the open workbook, where the old values used to show again at once.
        Assert.Equal(string.Empty, sheet[0, 0]);
        Assert.Equal(string.Empty, sheet[1, 0]);
        Assert.Equal("styled", sheet[2, 0]);

        var reopened = Reopen(sheet, extension);
        Assert.Equal(string.Empty, reopened[0, 0]);
        Assert.Equal(string.Empty, reopened[1, 0]);
        Assert.Equal("styled", reopened[2, 0]);
        Assert.Null(reopened.GetCellNote(2, 0));
        Assert.Null(reopened.GetCellHyperlink(2, 0));
        Assert.False(reopened.GetCellWrapText(2, 0));
        Assert.Equal(TextAlignment.Left, reopened.GetContent(2, 0).Alignment);
        Assert.False(reopened.IsRowHidden(4));
        Assert.Equal(90, reopened.GetColumnWidth(3)!.Value, 0);
    }

    [Fact]
    public void UngroupedAndExpandedRowsStayThatWayAfterSaving()
    {
        var source = new SheetModel(20, 10);
        source.SetInput(0, 0, "data");
        source.GroupRows(2, 4);
        source.GroupRows(8, 9);
        source.SetRowGroupCollapsed(2, 4, collapsed: true);
        source.SetRowHidden(12, true);
        var sheet = Reopen(source, ".xlsx");
        Assert.True(sheet.IsRowHidden(3));
        Assert.True(sheet.IsRowHidden(12));

        sheet.SetRowGroupCollapsed(2, 4, collapsed: false);
        sheet.UngroupRows(8, 9);

        // A row that was hidden on its own has nothing to do with the groups.
        Assert.True(sheet.IsRowHidden(12));
        var reopened = Reopen(sheet, ".xlsx");
        Assert.False(reopened.IsRowHidden(3));
        Assert.Equal(1, reopened.GetRowOutlineLevel(3));
        Assert.Equal(0, reopened.GetRowOutlineLevel(8));
        Assert.True(reopened.IsRowHidden(12));
    }

    private static SheetModel Reopen(SheetModel sheet, string extension)
    {
        using var stream = new MemoryStream();
        SheetDocumentSerializer.Save(sheet, stream, "copy" + extension);
        stream.Position = 0;
        return SheetDocumentSerializer.Load(stream, "copy" + extension);
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void AnOpenedDateLooksAndIsEditedLikeADate(string extension)
    {
        var source = new SheetModel(5, 5);
        source.SetInput(0, 0, "2026-02-03");
        source.SetInput(1, 0, "2026-02-03");
        source.SetNumberFormat(1, 0, "dd.mm.yyyy");
        var sheet = Reopen(source, extension);
        Assert.Equal(["2026-02-03", "03.02.2026"], [sheet[0, 0], sheet[1, 0]]);
        Assert.Equal(["2026-02-03", "2026-02-03"], [sheet.GetEditText(0, 0), sheet.GetEditText(1, 0)]);

        sheet.SetInput(1, 0, "2026-02-04");
        Assert.Equal("04.02.2026", sheet[1, 0]);
    }
}
