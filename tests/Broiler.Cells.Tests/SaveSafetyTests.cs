using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>Saving never drops content or replaces a file without saying so first.</summary>
public sealed class SaveSafetyTests
{
    private const string Csv = "Item,Quantity\r\nPaper,12\r\nPens,4\r\n";

    /// <summary>A CSV file that was opened, and whose workbook then gained a second worksheet.</summary>
    private static CellsStage CsvWithSecondSheet(TemporaryFile file)
    {
        var stage = new CellsStage();
        stage.View.Load(file.Path);
        stage.View.AddWorksheet();
        stage.Select("A1");
        stage.Type(CellsFixtures.SecondSentinel);
        stage.Press("Enter");
        return stage;
    }

    [Fact]
    public void ACsvThatGainedAWorksheetIsNotOverwrittenWithoutAQuestion()
    {
        using var file = new TemporaryFile("stock.csv", Csv);
        byte[] original = File.ReadAllBytes(file.Path);
        using var stage = CsvWithSecondSheet(file);

        stage.Press("Ctrl+S");
        Assert.Equal(["Save workbook as XLSX…", "Export “Sheet2” as CSV", "Cancel"], stage.Answers);
        Assert.Contains("“Sheet2”", stage.QuestionText);
        Assert.Contains("stock.csv", stage.QuestionText);
        Assert.Contains("Sheet1", stage.QuestionText);

        stage.Answer("Cancel");
        Assert.Equal(original, File.ReadAllBytes(file.Path));
        Assert.True(stage.View.IsModified);
        Assert.Equal(2, stage.View.Workbook.Sheets.Count);
    }

    [Fact]
    public void AFormatThatRefusesTheWorkbookIsNotOffered()
    {
        using var file = new TemporaryFile("book.ods");
        using var stage = new CellsStage();
        stage.View.Save(file.Path);
        stage.Select("B2:B3");
        stage.Pick(stage.View.NumberFormatList.Element, "Currency");

        stage.Press("Ctrl+S");
        Assert.Equal(["Save workbook as XLSX…", "Cancel"], stage.Answers);
        Assert.Contains("2 number formats that ODS files do not have", stage.QuestionText);
        stage.Answer("Save workbook as XLSX…");
        stage.ChooseFile(file.Sibling("book.xlsx"));
        Assert.False(stage.View.IsModified);
        Assert.Equal("$12.00", SheetDocumentSerializer.Load(file.Sibling("book.xlsx"))[1, 1]);
    }

    /// <summary>Word copies a break within a paragraph as a vertical tab, which kept the whole workbook from being saved.</summary>
    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void TextWithControlCharactersCanBeSaved(string extension)
    {
        using var file = new TemporaryFile("copy" + extension);
        using var csv = new TemporaryFile("import.csv", "from a file\u0001,b\r\n");
        using var stage = new CellsStage();
        stage.View.Load(csv.Path);
        stage.Select("A2");
        stage.Clipboard = "first\vsecond";
        stage.Press("Ctrl+V");
        Assert.Equal("first\nsecond", stage.Sheet[1, 0] + stage.Sheet[2, 0]);
        Assert.Equal(SaveOutcome.Saved, stage.View.Save(file.Path));
        Assert.Equal("from a file", SheetDocumentSerializer.Load(file.Path)[0, 0]);
    }

    [Fact]
    public void TheOfferedWorkbookFormatKeepsBothWorksheets()
    {
        using var file = new TemporaryFile("stock.csv", Csv);
        byte[] original = File.ReadAllBytes(file.Path);
        using var stage = CsvWithSecondSheet(file);

        stage.Press("Ctrl+S");
        stage.Answer("Save workbook as XLSX…");
        Assert.Equal("stock.xlsx", stage.FileDialog!.FileName);
        stage.ChooseFile(file.Sibling("stock.xlsx"));

        Assert.False(stage.View.IsModified);
        Assert.Equal(file.Sibling("stock.xlsx"), stage.View.CurrentFilePath);
        Assert.Equal(original, File.ReadAllBytes(file.Path));
        var saved = SheetDocumentSerializer.Load(file.Sibling("stock.xlsx")).Workbook!;
        Assert.Equal(["Sheet1", "Sheet2"], saved.Sheets.Select(s => s.Name));
        Assert.Equal("Pens", saved.Sheets[0].Sheet[2, 0]);
        Assert.Equal(CellsFixtures.SecondSentinel, saved.Sheets[1].Sheet[0, 0]);
    }

    public static TheoryData<string, string> ContentThatCsvCannotHold => new()
    {
        { "format.bold", "1 styled cell" },
        { "format.fill", "1 styled cell" },
        { "formula", "1 formula" },
        { "validation", "1 data validation rule" },
        { "note", "1 note" },
    };

    [Theory, MemberData(nameof(ContentThatCsvCannotHold))]
    public void ASingleWorksheetIsCheckedToo(string change, string expected)
    {
        using var file = new TemporaryFile("stock.csv", Csv);
        byte[] original = File.ReadAllBytes(file.Path);
        using var stage = new CellsStage();
        stage.View.Load(file.Path);
        stage.Select("B2");
        switch (change)
        {
            case "formula": stage.Sheet.SetInput(3, 1, "=SUM(B2:B3)", CellEntryMode.Formula); break;
            case "validation": stage.Sheet.AddDataValidation(CellsFixtures.ListRule("Yes,No", "B2")); break;
            case "note": stage.Sheet.SetCellNote(1, 1, "counted twice"); break;
            default: stage.Run(change); break;
        }

        stage.Press("Ctrl+S");
        Assert.Contains(expected, stage.QuestionText);
        stage.Press("Escape");
        Assert.Equal(original, File.ReadAllBytes(file.Path));
    }

    [Fact]
    public void WithoutAWindowToAskInAPartialFileIsNotWritten()
    {
        using var file = new TemporaryFile("stock.csv", Csv);
        byte[] original = File.ReadAllBytes(file.Path);
        var view = new CellsView(new SheetModel(5, 5));
        view.Load(file.Path);
        view.AddWorksheet();
        view.SaveDocument();
        Assert.Equal(original, File.ReadAllBytes(file.Path));
        Assert.StartsWith("Not saved", view.StatusText);
        Assert.True(view.IsModified);
    }

    [Fact]
    public void FilesThatDifferInCapitalLettersAreDifferentWhereTheSystemSaysSo()
    {
        if (!OperatingSystem.IsLinux())
            return;
        using var file = new TemporaryFile("stock.csv", Csv);
        File.WriteAllText(file.Sibling("Stock.csv"), "keep me");
        using var stage = new CellsStage();
        stage.View.Load(file.Path);
        stage.Press("Ctrl+Shift+S");
        stage.ChooseFile(file.Sibling("Stock.csv"));
        Assert.Contains("already exists", stage.QuestionText);
        stage.Answer("Cancel");
        Assert.Equal("keep me", File.ReadAllText(file.Sibling("Stock.csv")));
    }

    [Fact]
    public void PlainTextIsSavedToCsvWithoutAQuestion()
    {
        using var file = new TemporaryFile("stock.csv", Csv);
        using var stage = new CellsStage();
        stage.View.Load(file.Path);
        stage.Select("A4");
        stage.Type("Glue");
        stage.Press("Enter", "Ctrl+S");
        Assert.Null(stage.Question);
        Assert.False(stage.View.IsModified);
        Assert.Contains("Glue", File.ReadAllText(file.Path));
        Assert.Equal("Broiler Cells - stock.csv", stage.Title);
    }

    [Fact]
    public void AnExportKeepsThePathAndTheUnsavedMarkOfTheWorkbook()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = new CellsStage();
        stage.View.Save(file.Path);
        stage.Select("B2");
        stage.Press("Ctrl+B", "Ctrl+Shift+S");
        stage.ChooseFile(file.Sibling("copy.csv"));
        stage.Answer("Export “Example” as CSV");
        Assert.True(File.Exists(file.Sibling("copy.csv")));
        Assert.Equal(file.Path, stage.View.CurrentFilePath);
        Assert.Equal("Broiler Cells - book.xlsx *", stage.Title);
        Assert.True(stage.View.IsModified);
    }

    [Fact]
    public void AnXlsFileIsNeverWrittenIncomplete()
    {
        using var file = new TemporaryFile("book.xls", "someone else's file");
        using var stage = new CellsStage();
        stage.Sheet.SetCellNote(1, 1, "a note that XLS cannot hold");
        stage.Press("Ctrl+Shift+S");
        stage.ChooseFile(file.Path);
        stage.Answer("Replace");
        Assert.Equal(["Save workbook as XLSX…", "Cancel"], stage.Answers);
        stage.Answer("Cancel");
        Assert.Equal("someone else's file", File.ReadAllText(file.Path));
        Assert.Equal(["book.xls"], file.FileNames);
    }

    [Fact]
    public void AnotherFileIsOnlyReplacedAfterAQuestion()
    {
        using var file = new TemporaryFile("other.csv", "keep me");
        using var stage = new CellsStage();
        stage.Press("Ctrl+Shift+S");
        stage.ChooseFile(file.Path);
        Assert.Equal(["Replace", "Choose another name", "Cancel"], stage.Answers);
        Assert.Contains("other.csv", stage.QuestionText);

        // The safe answer has the focus, so pressing Enter without reading changes nothing.
        stage.Press("Enter");
        Assert.Equal("keep me", File.ReadAllText(file.Path));
        Assert.Null(stage.View.CurrentFilePath);

        stage.Press("Ctrl+Shift+S");
        stage.ChooseFile(file.Path);
        stage.Answer("Choose another name");
        Assert.NotNull(stage.FileDialog);
        stage.CancelFileDialog();
        Assert.Equal("keep me", File.ReadAllText(file.Path));

        stage.Press("Ctrl+Shift+S");
        stage.ChooseFile(file.Path);
        stage.Answer("Replace");
        Assert.StartsWith("Item,Quantity", File.ReadAllText(file.Path));
        Assert.Equal(file.Path, stage.View.CurrentFilePath);

        // From now on it is this workbook's own file.
        stage.Select("A4");
        stage.Type("Glue");
        stage.Press("Enter", "Ctrl+S");
        Assert.Null(stage.Question);
        Assert.Contains("Glue", File.ReadAllText(file.Path));
    }

    [Theory]
    [InlineData(".xlsx")]
    [InlineData(".ods")]
    public void AnOpenedWorkbookKeepsItsOriginal(string extension)
    {
        using var file = new TemporaryFile("original" + extension);
        SheetDocumentSerializer.Save(CellsFixtures.TwoSheets().Sheets[0].Sheet, file.Path);
        byte[] original = File.ReadAllBytes(file.Path);
        using var stage = new CellsStage();
        stage.View.Load(file.Path);
        stage.Select("C3");
        stage.Type("changed");
        stage.Press("Enter", "Ctrl+S");

        // Save proposes another name, because Cells does not overwrite a workbook it may not understand completely.
        Assert.Equal($"original (edited){extension}", stage.FileDialog!.FileName);
        stage.ChooseFile(file.Path);
        Assert.True(stage.View.MessageDialog.IsPanelVisible || stage.Question is not null);
        if (stage.Question is not null)
            stage.Answer("Replace");
        Assert.True(stage.View.MessageDialog.IsPanelVisible);
        Assert.Equal(original, File.ReadAllBytes(file.Path));
        Assert.True(stage.View.IsModified);

        // The message offers the way out.
        stage.Click(stage.View.MessageDialog.ActionButton!);
        stage.ChooseFile(file.Sibling("copy" + extension));
        Assert.False(stage.View.IsModified);
        Assert.Equal("changed", SheetDocumentSerializer.Load(file.Sibling("copy" + extension)).Workbook!.Sheets[0].Sheet[2, 2]);
    }

    [Theory]
    [InlineData("broken.xlsx", "this is not a zip archive")]
    [InlineData("missing.csv", null)]
    public void AFileThatCannotBeReadLeavesTheWorkbookAlone(string name, string? contents)
    {
        using var file = new TemporaryFile(name, contents);
        using var stage = new CellsStage();
        var before = stage.View.Workbook;
        stage.Select("B3");
        stage.Press("Ctrl+O");
        stage.ChooseFile(file.Path);
        Assert.True(stage.View.MessageDialog.IsPanelVisible);
        Assert.Contains(name, stage.View.MessageDialog.Heading);
        Assert.Contains("unchanged", stage.View.MessageDialog.MessageText);
        Assert.Same(before, stage.View.Workbook);
        Assert.Equal("B3", stage.View.AddressText);
        Assert.Null(stage.View.CurrentFilePath);
    }

    [Fact]
    public void AnotherWorkbookReplacesThisOneOnceItWasRead()
    {
        using var file = new TemporaryFile("stock.csv", Csv);
        using var stage = new CellsStage();
        stage.Press("Ctrl+O");
        stage.ChooseFile(file.Path);
        Assert.Equal("Pens", stage.Sheet[2, 0]);
        Assert.Equal(file.Path, stage.View.CurrentFilePath);
        Assert.False(stage.View.IsModified);
        Assert.False(stage.History.CanUndo);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Fact]
    public void TheTitleAndTheFooterSayWhetherThereIsUnsavedWork()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = new CellsStage();
        var unsaved = stage.Find<Broiler.UI.Label.Standard.StandardLabel>("Unsaved changes");
        Assert.Equal("Broiler Cells", stage.Title);
        Assert.False(CellsStage.IsShown(unsaved));

        // Looking around is not a change, and neither is calculating again.
        stage.Press("Down", "Shift+Right", "Ctrl+F", "Escape", "F9");
        stage.View.CellControl.ScrollCellIntoView(50, 20);
        stage.Frame();
        Assert.False(stage.View.IsModified);

        stage.Select("B2");
        stage.Press("Ctrl+I");
        Assert.Equal("Broiler Cells *", stage.Title);
        Assert.True(CellsStage.IsShown(unsaved));

        stage.View.Save(file.Path);
        stage.Frame();
        Assert.Equal("Broiler Cells - book.xlsx", stage.Title);
        Assert.False(CellsStage.IsShown(unsaved));
    }

    public static TheoryData<string> Changes => ["worksheet", "rename", "validation", "conditional format", "note", "link", "merge", "width", "style", "filter", "freeze"];

    [Theory, MemberData(nameof(Changes))]
    public void EveryKindOfChangeCountsAsUnsavedWork(string change)
    {
        using var stage = new CellsStage();
        stage.Select("B2:B3");
        var sheet = stage.Sheet;
        switch (change)
        {
            case "worksheet": stage.View.AddWorksheet(); break;
            case "rename": stage.View.RenameWorksheet("Stock"); break;
            case "validation": sheet.AddDataValidation(CellsFixtures.ListRule("1,2", "B2")); break;
            case "conditional format":
                sheet.AddConditionalFormat(CellsFixtures.Highlight(new ConditionalFormatRule(ConditionalFormatRuleType.CellIs,
                    ConditionalFormatOperator.Equal, "12"), "B2:B3"));
                break;
            case "note": sheet.SetCellNote(1, 1, "a note"); break;
            case "link": sheet.SetCellHyperlink(1, 1, new CellHyperlink("https://example.org/")); break;
            case "merge": stage.Press("Ctrl+M"); break;
            case "width": stage.View.CellControl.Grid.SetColumnWidth(1, 200); break;
            case "style": stage.Press("Ctrl+U"); break;
            case "filter": stage.Press("Ctrl+Shift+L"); break;
            case "freeze": stage.Run("view.freeze-panes"); break;
        }

        Assert.True(stage.View.IsModified);
        Assert.EndsWith(" *", stage.Title);
        stage.App.RequestClose();
        Assert.NotNull(stage.Question);
    }

    [Fact]
    public async Task ThePublicSaveTaskEndsWhenTheFileIsWritten()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = new CellsStage();
        var write = new TaskCompletionSource();
        stage.View.DocumentWriter = (_, _) => write.Task;
        var saving = stage.View.SaveDocumentAsAsync();
        stage.Frame();
        stage.ChooseFile(file.Path);
        Assert.False(saving.IsCompleted);
        write.SetResult();
        Assert.True(await saving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        // The same for opening, whatever makes the user stay.
        stage.Sheet.SetInput(5, 5, "x");
        var opening = stage.View.OpenDocumentAsync();
        stage.Frame();
        stage.Answer("Cancel");
        Assert.False(await opening.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        stage.Run("data.validation");
        stage.Type("draft");
        opening = stage.View.OpenDocumentAsync();
        stage.Frame();
        stage.Answer("Keep editing");
        Assert.False(await opening.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        stage.Press("Escape");

        var cancelled = stage.View.SaveDocumentAsAsync();
        stage.Frame();
        stage.CancelFileDialog();
        Assert.False(await cancelled.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }
}
