using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Broiler.Cells.Controls;
using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Cells.Tests;

public sealed class WorkbookLocaleTests
{
    private static CultureInfo Culture(string name) => CultureInfo.GetCultureInfo(name);

    private static SheetModel Sheet(string culture, int rows = 4, int columns = 4)
    {
        var sheet = new SheetModel(rows, columns);
        _ = new WorkbookModel(sheet) { Culture = Culture(culture) };
        return sheet;
    }

    [Theory]
    [InlineData("de-DE", "1234,5", "1234.5", "1234,5")]
    [InlineData("de-DE", "1.234,50", "1234.50", "1234,5")]
    [InlineData("de-DE", "1.234", "1234", "1234")]
    [InlineData("de-DE", "-0,5", "-0.5", "-0,5")]
    [InlineData("de-DE", ",5", "0.5", "0,5")]
    [InlineData("de-DE", "1,5E3", "1.5E3", "1500")]
    [InlineData("en-US", "1,234,567.5", "1234567.5", "1234567.5")]
    [InlineData("fr-FR", "1 234,5", "1234.5", "1234,5")]
    [InlineData("de-CH", "1'234.5", "1234.5", "1234.5")]
    [InlineData("hi-IN", "12,34,567", "1234567", "1234567")]
    [InlineData("sv-SE", "-1,5", "-1.5", null)]
    public void TypedNumbers_AreReadInTheLocale_AndStoredInvariant(string culture, string typed, string stored, string? shown)
    {
        var sheet = Sheet(culture);
        sheet.SetLocalInput(0, 0, typed);

        Assert.True(sheet.GetContent(0, 0).Value.IsNumber);
        Assert.Equal(double.Parse(stored, CultureInfo.InvariantCulture), sheet.GetContent(0, 0).Value.Number);
        Assert.Equal(stored, sheet.GetEditText(0, 0));
        if (shown is not null) Assert.Equal(shown, sheet.GetDisplayText(0, 0));
    }

    [Theory]
    [InlineData("de-DE", "1.5")]
    [InlineData("de-DE", "1.23.4")]
    [InlineData("en-US", "1,5")]
    [InlineData("de-DE", "007")]
    [InlineData("de-DE", "32.12.2026")]
    [InlineData("de-DE", "Haus")]
    public void TextTheLocaleReadsAsNoNumber_StaysText(string culture, string typed)
    {
        var sheet = Sheet(culture);
        sheet.SetLocalInput(0, 0, typed);

        Assert.True(sheet.GetContent(0, 0).Value.IsText);
        Assert.Equal(typed, sheet.GetDisplayText(0, 0));
        Assert.Equal(typed, sheet.GetLocalEditText(0, 0));
    }

    [Theory]
    [InlineData("de-DE", "31.12.2026", "2026-12-31", "31.12.2026")]
    [InlineData("de-DE", "1.2.26", "2026-02-01", "01.02.2026")]
    [InlineData("en-US", "2/1/2026", "2026-02-01", "2/1/2026")]
    [InlineData("en-GB", "2/1/2026", "2026-01-02", "02/01/2026")]
    [InlineData("de-DE", "2026-12-31", "2026-12-31", "31.12.2026")]
    [InlineData("de-DE", "31.12.2026 14:30", "2026-12-31T14:30:00", "31.12.2026 14:30:00")]
    [InlineData("th-TH", "2026-12-31", "2026-12-31", "2026-12-31")]
    public void TypedDates_AreReadInTheLocale_AndEditTextReadsBack(string culture, string typed, string stored, string edit)
    {
        var sheet = Sheet(culture);
        sheet.SetLocalInput(0, 0, typed);

        Assert.True(sheet.GetContent(0, 0).Value.IsNumber);
        Assert.Equal(stored, sheet.GetEditText(0, 0));
        Assert.Equal(edit, sheet.GetLocalEditText(0, 0));

        sheet.SetLocalInput(0, 1, edit);
        Assert.Equal(sheet.GetContent(0, 0).Value, sheet.GetContent(0, 1).Value);
    }

    [Fact]
    public void EditText_ReadsBackToTheSameNumber_InEveryCulture()
    {
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            foreach (string input in new[] { "1234.5", "-1234567.25", "0.5", "1E-05", "2026-02-01", "2026-02-01T03:04:05" })
            {
                string local = CellLocale.ToLocalText(input, culture);
                var (text, _) = CellLocale.ToInvariantInput(local, CellEntryMode.Auto, culture);
                Assert.True(text == input, $"{culture.Name}: {input} -> {local} -> {text}");
            }
        }
    }

    [Fact]
    public void ExplicitModes_RejectWhatTheLocaleDoesNotRead()
    {
        var sheet = Sheet("de-DE");
        Assert.Contains("1234,5", Assert.Throws<FormatException>(() => sheet.SetLocalInput(0, 0, "1.5", CellEntryMode.Number)).Message);
        Assert.Contains("31.12.2026", Assert.Throws<FormatException>(() => sheet.SetLocalInput(0, 0, "12/31/2026", CellEntryMode.Date)).Message);
        Assert.Equal(string.Empty, sheet.GetDisplayText(0, 0));
    }

    [Fact]
    public void ChangingTheLocale_ShowsFormattedAndCalculatedCellsAgain_WithoutChangingThem()
    {
        var sheet = new SheetModel(4, 4);
        var workbook = new WorkbookModel(sheet);
        sheet.SetInput(0, 0, "1234.5");
        sheet.SetNumberFormat(0, 0, "#,##0.00");
        sheet.SetInput(0, 1, "=A1/4", CellEntryMode.Formula);
        int changed = 0, cultureChanged = 0;
        workbook.Changed += (_, _) => changed++;
        workbook.CultureChanged += (_, _) => cultureChanged++;

        Assert.False(workbook.HasCulture);
        Assert.Equal("1,234.50", sheet.GetDisplayText(0, 0));
        workbook.Culture = Culture("de-DE");
        workbook.Culture = Culture("de-DE");

        Assert.Equal("1.234,50", sheet.GetDisplayText(0, 0));
        Assert.Equal("308,625", sheet.GetDisplayText(0, 1));
        Assert.Equal("=A1/4", sheet.GetLocalEditText(0, 1));
        Assert.Equal("1,234.50", sheet[0, 0]);
        Assert.Equal((0, 1), (changed, cultureChanged));

        workbook.Add("Second");
        Assert.Equal("de-DE", workbook.Sheets[1].Sheet.Culture.Name);
    }

    [Fact]
    public void Files_DoNotDependOnTheLocale()
    {
        foreach (string name in new[] { "a.csv", "a.md", "a.xlsx", "a.ods" })
        {
            byte[][] saved = new[] { "", "de-DE" }.Select(culture =>
            {
                var sheet = Sheet(culture);
                sheet.SetInput(0, 0, "1234.5");
                sheet.SetNumberFormat(0, 0, "#,##0.00");
                sheet.SetInput(1, 0, "0.5");
                using var output = new MemoryStream();
                SheetDocumentSerializer.Save(sheet, output, name);
                if (name is "a.csv" or "a.md") return output.ToArray();

                output.Position = 0;
                var loaded = SheetDocumentSerializer.Load(output, name);
                Assert.Equal(1234.5, loaded.GetContent(0, 0).Value.Number);
                Assert.False(loaded.Workbook!.HasCulture);
                loaded.Workbook.Culture = Culture("de-DE");
                Assert.Equal("1.234,50", loaded.GetDisplayText(0, 0));
                Assert.Equal("0,5", loaded.GetLocalEditText(1, 0));
                return Encoding.UTF8.GetBytes(loaded[0, 0] + "|" + loaded[1, 0]);
            }).ToArray();
            Assert.Equal(saved[0], saved[1]);
        }
    }

    [Fact]
    public void PrintedText_FollowsTheLocale()
    {
        var sheet = Sheet("de-DE");
        sheet.SetInput(0, 0, "1234.5");
        Assert.Contains(SheetDocumentSerializer.ToRichTextDocument(sheet).Paragraphs, p => p.Text == "1234,5");
        Assert.Equal("1234.5", SheetDocumentSerializer.ToSpreadsheetWorkbook(sheet).Sheets[0][0, 0]!.CachedText);
    }

    [Theory]
    [InlineData("1,5", true)]
    [InlineData("1.5", false)]
    [InlineData("1.234", false)]
    [InlineData("2,5", false)]
    public void Validation_ReadsTypedNumbersInTheLocale(string typed, bool valid)
    {
        var sheet = Sheet("de-DE");
        var rule = new DataValidation([new CellRangeAddress(new CellAddress(0, 0), new CellAddress(0, 0))],
            DataValidationType.Decimal, DataValidationOperator.Between, "1", "2");
        Assert.Equal(valid, DataValidationEngine.Validate(sheet, 0, 0, typed, rule).IsValid);
    }

    [Theory]
    [InlineData("31.12.2026", true)]
    [InlineData("12/31/2026", false)]
    [InlineData("31.12.2027", false)]
    public void Validation_ReadsTypedDatesInTheLocale(string typed, bool valid)
    {
        var sheet = Sheet("de-DE");
        var rule = new DataValidation([new CellRangeAddress(new CellAddress(0, 0), new CellAddress(0, 0))],
            DataValidationType.Date, DataValidationOperator.Between, "2026-01-01", "2026-12-31");
        Assert.Equal(valid, DataValidationEngine.Validate(sheet, 0, 0, typed, rule).IsValid);
    }

    [Fact]
    public void FindAndReplace_WorkOnWhatTheLocaleShows()
    {
        var sheet = Sheet("de-DE");
        sheet.SetInput(0, 0, "1234.5");
        Assert.False(CellSearchEngine.Replace(sheet, new CellPosition(0, 0), new CellSearchOptions { SearchText = "4.5", ReplaceText = "1" }));
        Assert.True(CellSearchEngine.Replace(sheet, new CellPosition(0, 0), new CellSearchOptions { SearchText = "4,5", ReplaceText = "9,25" }));
        Assert.Equal(1239.25, sheet.GetContent(0, 0).Value.Number);
    }

    [Fact]
    public void Sorting_KeepsNumbersNumbers()
    {
        var sheet = Sheet("de-DE", 3, 1);
        sheet.SetInput(0, 0, "2.5");
        sheet.SetInput(1, 0, "1.5");
        sheet.SetInput(2, 0, "10");
        TableSortEngine.SortRange(sheet, new CellRangeAddress(new CellAddress(0, 0), new CellAddress(2, 0)), [new Core.SortKey(0, true)], hasHeaders: false);

        Assert.Equal(["1,5", "2,5", "10"], Enumerable.Range(0, 3).Select(r => sheet.GetDisplayText(r, 0)));
        Assert.All(Enumerable.Range(0, 3), r => Assert.True(sheet.GetContent(r, 0).Value.IsNumber));
    }

    [Fact]
    public void View_UsesTheHostLocale_AndTheMenuChangesIt()
    {
        var sheet = new SheetModel(4, 4);
        using var app = new CellsApp(new CellsUiHost(() => new Broiler.Graphics.Geometry.BSize(900, 500), () => 1, () => { }, _ => { }),
            () => { }, sheet, defaultCulture: Culture("de-DE"));
        var view = app.View;
        view.CellControl.SelectCell(new CellPosition(0, 0));
        view.CellControl.SetCellValue(0, 0, "1.234,5");
        Assert.Equal("1234,5", view.CellEditLine.Text);

        // Committing the shown text unchanged must not touch the cell.
        int changed = 0;
        sheet.Changed += (_, _) => changed++;
        view.CellEditLine.CommitEdit();
        Assert.Equal(0, changed);

        view.SetWorkbookCulture(Culture("en-US"));
        Assert.Equal("1234.5", view.CellEditLine.Text);
        Assert.Equal(1234.5, sheet.GetContent(0, 0).Value.Number);

        // A second view of the same workbook keeps the choice; a new document starts in the host's locale.
        _ = new CellsView(sheet, defaultCulture: Culture("fr-FR"));
        Assert.Equal("en-US", sheet.Culture.Name);
        view.NewDocument();
        Assert.Equal("de-DE", view.Workbook.Culture.Name);
    }
}
