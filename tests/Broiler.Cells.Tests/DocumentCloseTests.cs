using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Geometry;
using Broiler.UI.Standard;
using Broiler.UI.Window.Standard;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>
/// Every way to leave a workbook goes through one decision: New, Open, Close, Exit, and the window's close button, which
/// Alt+F4 uses too.
/// </summary>
public sealed class DocumentCloseTests
{
    private static readonly string[] Ways = ["new", "close", "open", "exit", "window"];
    public static TheoryData<string> WaysToLeave => [.. Ways];
    public static TheoryData<string, string> WaysToLeaveWhileTyping => new(
        from way in Ways from editor in new[] { "cell", "formula bar" } select (way, editor));

    private static void Leave(CellsStage stage, string way)
    {
        switch (way)
        {
            case "new": stage.Press("Ctrl+N"); break;
            case "close": stage.Press("Ctrl+W"); break;
            case "open": stage.Press("Ctrl+O"); break;
            case "exit": stage.Run("file.exit"); break;
            case "window":
                stage.App.RequestClose();
                stage.Frame();
                break;
        }
    }

    private static bool HasLeft(CellsStage stage, string way, WorkbookModel before) => way switch
    {
        "exit" or "window" => stage.Exits == 1,
        "open" => stage.FileDialog is not null,
        _ => stage.View.Workbook != before,
    };

    private static CellsStage Modified(out WorkbookModel workbook)
    {
        var stage = new CellsStage();
        workbook = stage.View.Workbook;
        stage.Select("D4");
        stage.Type("new");
        stage.Press("Enter");
        stage.Select("B2:C3");
        return stage;
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void ACleanWorkbookIsLeftWithoutAQuestion(string way)
    {
        using var stage = new CellsStage();
        var before = stage.View.Workbook;
        Leave(stage, way);
        Assert.Null(stage.Question);
        Assert.True(HasLeft(stage, way, before));
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void AModifiedWorkbookAsksOnceAndCancelKeepsEverything(string way)
    {
        using var stage = Modified(out var before);
        Leave(stage, way);
        var question = stage.Question;
        Assert.NotNull(question);
        Assert.Equal(["Save", "Discard", "Cancel"], stage.Answers);

        // The same request again, such as a second press of Alt+F4, is the same question.
        Leave(stage, way);
        Assert.Same(question, stage.Question);

        stage.Answer("Cancel");
        Assert.Null(stage.Question);
        Assert.False(HasLeft(stage, way, before));
        Assert.Same(before, stage.View.Workbook);
        Assert.Equal("new", stage.Sheet[3, 3]);
        Assert.Equal("B2:C3 · 4 cells", stage.View.SelectionSummary);
        Assert.True(stage.View.IsModified);
        Assert.True(stage.IsFocusOnSheet);

        // And the question comes back when the user tries again.
        Leave(stage, way);
        Assert.NotNull(stage.Question);
        stage.Press("Escape");
        Assert.Null(stage.Question);
        Assert.False(HasLeft(stage, way, before));
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void DiscardLeaves(string way)
    {
        using var stage = Modified(out var before);
        Leave(stage, way);
        stage.Answer("Discard");
        Assert.True(HasLeft(stage, way, before));
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void SaveWritesEverythingAndThenLeaves(string way)
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = new CellsStage(CellsFixtures.TwoSheets().Sheets[0].Sheet);
        var before = stage.View.Workbook;
        Assert.Equal(SaveOutcome.Saved, stage.View.Save(file.Path));
        stage.Select("D4");
        stage.Type("new");
        stage.Press("Enter");

        Leave(stage, way);
        Assert.Contains("book.xlsx", stage.QuestionText);
        stage.Answer("Save");
        Assert.True(HasLeft(stage, way, before));

        var saved = SheetDocumentSerializer.Load(file.Path).Workbook!;
        Assert.Equal("new", saved.Sheets[0].Sheet[3, 3]);
        Assert.Equal(CellsFixtures.SecondSentinel, saved.Sheets[1].Sheet[0, 0]);
    }

    [Theory, MemberData(nameof(WaysToLeaveWhileTyping))]
    public void TextThatIsStillBeingTypedCountsAsWork(string way, string editor)
    {
        using var stage = new CellsStage();
        var before = stage.View.Workbook;
        stage.Select("D4");
        if (editor == "formula bar")
            stage.Click(stage.View.CellEditLine.EditBox);
        stage.Type("half a thought");
        Assert.False(stage.View.IsModified);

        Leave(stage, way);
        Assert.NotNull(stage.Question);
        stage.Answer("Cancel");
        Assert.False(HasLeft(stage, way, before));
        Assert.Equal("half a thought", stage.Sheet[3, 3]);
        Assert.Equal("half a thought", stage.View.CellEditLine.Text);
    }

    [Theory, MemberData(nameof(WaysToLeaveWhileTyping))]
    public void TextThatIsNotValidKeepsTheEditorOpen(string way, string editor)
    {
        using var stage = new CellsStage();
        var before = stage.View.Workbook;
        stage.View.SetEntryMode(CellEntryMode.Number);
        stage.Select("D4");
        if (editor == "formula bar")
            stage.Click(stage.View.CellEditLine.EditBox);
        stage.Type("twelve");

        Leave(stage, way);
        Assert.Null(stage.Question);
        Assert.False(HasLeft(stage, way, before));
        Assert.Equal("twelve", stage.View.CellControl.Grid.Draft);
        Assert.Equal(string.Empty, stage.Sheet[3, 3]);
        Assert.Equal(stage.View.CellControl.Grid.LastInputError, stage.View.StatusText);
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void AFailedSaveKeepsTheWorkbookOpenAndExplainsWhy(string way)
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = new CellsStage();
        var before = stage.View.Workbook;
        stage.View.Save(file.Path);
        stage.Sheet.SetInput(3, 3, "new");
        string reason = "There is not enough space on the disk. " + new string('x', 300);
        stage.View.DocumentWriter = (_, _) => throw new IOException(reason);

        Leave(stage, way);
        stage.Answer("Save");
        Assert.False(HasLeft(stage, way, before));
        Assert.Same(before, stage.View.Workbook);
        Assert.True(stage.View.IsModified);
        Assert.EndsWith(" *", stage.Title);
        Assert.Equal(file.Path, stage.View.CurrentFilePath);

        // The whole reason stays on screen until the user closes it.
        Assert.True(stage.View.MessageDialog.IsPanelVisible);
        Assert.Contains("book.xlsx", stage.View.MessageDialog.Heading);
        Assert.Contains(reason, stage.View.MessageDialog.MessageText);
        stage.Press("Enter");
        Assert.False(stage.View.MessageDialog.IsPanelVisible);
        Assert.True(stage.IsFocusOnSheet);
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void ClosingThePickerKeepsTheWorkbookOpen(string way)
    {
        using var stage = Modified(out var before);
        Leave(stage, way);
        stage.Answer("Save");
        stage.CancelFileDialog();
        Assert.Null(stage.Question);
        Assert.False(HasLeft(stage, way, before));
        Assert.Same(before, stage.View.Workbook);
        Assert.True(stage.View.IsModified);
        Assert.Null(stage.View.CurrentFilePath);
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void ExportingAPartDoesNotCountAsSaving(string way)
    {
        using var file = new TemporaryFile("part.csv");
        using var stage = Modified(out var before);
        stage.View.AddWorksheet();
        stage.Sheet.SetInput(0, 0, CellsFixtures.SecondSentinel);

        Leave(stage, way);
        stage.Answer("Save");
        stage.ChooseFile(file.Path);
        Assert.Contains("Example", stage.QuestionText);
        stage.Answer("Export “Sheet1” as CSV");

        Assert.StartsWith(CellsFixtures.SecondSentinel, File.ReadAllText(file.Path));
        Assert.False(HasLeft(stage, way, before));
        Assert.True(stage.View.IsModified);
        Assert.Null(stage.View.CurrentFilePath);
        Assert.Contains("not saved", stage.View.StatusText);
    }

    [Fact]
    public void AnEditMadeDuringASlowSaveIsStillUnsavedAfterwards()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = Modified(out _);
        var write = new TaskCompletionSource();
        stage.View.DocumentWriter = (_, _) => write.Task;
        stage.Press("Ctrl+S");
        stage.ChooseFile(file.Path);

        // Nothing is settled while the file is being written.
        Assert.Contains("Saving", stage.View.StatusText);
        Assert.Null(stage.View.CurrentFilePath);
        Assert.True(stage.View.IsModified);

        stage.Select("E5");
        stage.Type("later");
        stage.Press("Enter");
        write.SetResult();
        WaitFor(() => stage.Title == "Broiler Cells - book.xlsx *");
        Assert.True(stage.View.IsModified);
        Assert.Equal(file.Path, stage.View.CurrentFilePath);

        // Undoing that edit leads back to what was written.
        stage.Press("Ctrl+Z");
        Assert.False(stage.View.IsModified);
        Assert.Equal("Broiler Cells - book.xlsx", stage.Title);
    }

    [Theory, MemberData(nameof(WaysToLeave))]
    public void LeavingWaitsForASaveInProgress(string way)
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = Modified(out var before);
        var write = new TaskCompletionSource();
        stage.View.DocumentWriter = (_, _) => write.Task;
        stage.Press("Ctrl+S");
        stage.ChooseFile(file.Path);

        Leave(stage, way);
        Assert.Null(stage.Question);
        Assert.False(HasLeft(stage, way, before));
        write.SetResult();
        WaitFor(() => HasLeft(stage, way, before));
        Assert.Null(stage.Question);
    }

    [Fact]
    public void ASlowSaveThatFailsIsNotForgotten()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = Modified(out _);
        var write = new TaskCompletionSource();
        stage.View.DocumentWriter = (_, _) => write.Task;
        stage.Press("Ctrl+S");
        stage.ChooseFile(file.Path);
        stage.App.RequestClose();
        write.SetException(new IOException("The network path was not found."));
        WaitFor(() => stage.Question is not null);

        // The close that was waiting asks again, because there still is something to lose.
        Assert.Equal(0, stage.Exits);
        Assert.Contains("The network path was not found.", stage.View.MessageDialog.MessageText);
        Assert.Null(stage.View.CurrentFilePath);
    }

    [Fact]
    public void TwoSavesOfOneFileDoNotOverlap()
    {
        using var file = new TemporaryFile("book.xlsx");
        using var stage = Modified(out _);
        stage.View.Save(file.Path);
        var writes = new List<TaskCompletionSource>();
        stage.View.DocumentWriter = (_, _) =>
        {
            writes.Add(new TaskCompletionSource());
            return writes[^1].Task;
        };
        stage.Press("Ctrl+S", "Ctrl+S");
        Assert.Single(writes);
        writes[0].SetResult();
        WaitFor(() => writes.Count == 2);
        writes[1].SetResult();
        WaitFor(() => stage.View.StatusText.StartsWith("Saved", StringComparison.Ordinal));
    }

    [Fact]
    public void ASaveIsSettledOnTheThreadOfTheInterface()
    {
        // The Windows host runs posted work between window messages. Until then, nothing may look saved.
        using var file = new TemporaryFile("book.xlsx");
        var dispatcher = new StandardQueuedUiDispatcher();
        var host = new CellsUiHost(() => new BSize(1000, 400), () => 1, () => { }, _ => { });
        using var session = new StandardUiSessionBuilder().WithDispatcher(dispatcher).Build(host);
        var window = new StandardWindow();
        var view = new CellsView(CellsSample.Create()) { OwnerWindow = window };
        window.AddChild(view);
        session.AddRoot(window);
        int exits = 0;
        view.ExitRequested += (_, _) => exits++;

        view.Save(file.Path);
        view.CellControl.Sheet.SetInput(3, 3, "new");
        var write = new TaskCompletionSource();
        view.DocumentWriter = (_, _) => write.Task;
        view.SaveDocument();
        view.ExitApplication();
        Assert.Equal(0, exits);

        write.SetResult();
        WaitFor(() => dispatcher.HasPendingWork);
        Assert.True(view.IsModified);
        Assert.Equal(0, exits);

        // The save and the exit that waited for it follow in order, here on this thread.
        dispatcher.Drain();
        Assert.False(view.IsModified);
        Assert.Equal(1, exits);
    }

    [Fact]
    public void AWorkbookInASecondWindowIsNotForgotten()
    {
        using var stage = Modified(out var first);
        CellsView? second = null;
        stage.View.NewWindowOpened += (_, view) => second = view;
        var window = stage.View.OpenNewWindow()!;
        stage.Frame();

        // Both windows show the same workbook, so it is one question.
        stage.App.RequestClose();
        stage.Answer("Discard");
        Assert.Equal(1, stage.Exits);

        // Another workbook in the second window is another question.
        second!.SetDocument(new SheetModel(5, 5));
        second.CellControl.Sheet.SetInput(0, 0, "other work");
        stage.App.RequestClose();
        stage.Answer("Discard");
        Assert.Equal(1, stage.Exits);
        stage.Answer("Cancel");
        Assert.Equal(1, stage.Exits);

        // And so is closing just that window.
        Assert.False(window.Close());
        Assert.NotNull(stage.Question);
        stage.Answer("Discard");
        Assert.True(window.IsClosed);
        Assert.Same(first, stage.View.Workbook);
    }

    private static void WaitFor(Func<bool> condition) =>
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), "The expected state was not reached in time.");
}
