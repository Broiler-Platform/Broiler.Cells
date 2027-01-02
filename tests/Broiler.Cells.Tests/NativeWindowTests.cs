using Broiler.Cells.Windows;
using Broiler.Graphics.Geometry;
using Broiler.Native.Windows;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>
/// The real program in real windows: what the title bar sends, where Windows puts the keyboard, and how the windows of
/// dialogs work with the main window. What does not depend on windows is tested on <see cref="CellsStage"/>.
/// </summary>
public sealed class NativeWindowTests
{
    private const string Reason = "This opens real windows, so it needs Windows.";
    private const string Question = "Unsaved changes";

    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task TypingNeedsNoClick() => NativeStage.Run(stage =>
    {
        Assert.True(stage.IsBackInMain);
        stage.Type("first");
        stage.Press("Enter");
        Assert.Equal("first", stage.View.CellControl.Sheet.GetEditText(1, 1));
    });

    [Theory(Skip = Reason, SkipUnless = nameof(IsWindows))]
    [InlineData("close button")]
    [InlineData("Alt+F4")]
    public Task ClosingAsksAndCancelKeepsEverything(string way) => NativeStage.Run(stage =>
    {
        stage.Type("draft"); // Still in the editor of the cell.
        Close();
        stage.Dialog(Question);

        stage.Command(stage.Main, NativeStage.CloseCommand); // Once more, as the taskbar can.
        stage.Dialog(Question);

        stage.Press("Escape");
        Assert.True(stage.IsBackInMain);
        Assert.True(stage.View.HasUnsavedWork);
        Assert.Equal("draft", stage.View.CellControl.Sheet.GetEditText(1, 1));

        stage.Type("more");
        stage.Press("Enter");
        Assert.Equal("more", stage.View.CellControl.Sheet.GetEditText(1, 1));
        Close();
        stage.Dialog(Question);

        void Close()
        {
            if (way == "Alt+F4")
                stage.Press(way);
            else
                stage.Command(stage.Main, NativeStage.CloseCommand);
        }
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task AltF4InTheQuestionMeansCancel() => NativeStage.Run(stage =>
    {
        stage.Type("draft");
        stage.Press("Alt+F4", "Alt+F4");
        Assert.True(stage.IsBackInMain);
        Assert.True(stage.View.HasUnsavedWork);
    });

    /// <summary>
    /// The title bar sends this while it still handles the click, and nothing is drawn until that is over. So the question
    /// has to come later.
    /// </summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task TheQuestionWaitsUntilTheClickIsOver() => NativeStage.Run(stage =>
    {
        stage.Type("draft");
        NativeStage.SendMessage(stage.Main, 0x0010, 0, 0);
        Assert.Empty(stage.Dialogs);
        stage.Settle();
        stage.Dialog(Question);
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task SigningOutWaitsForUnsavedWork() => NativeStage.Run(stage =>
    {
        const uint queryEndSession = 0x0011;
        Assert.Equal(1, NativeStage.SendMessage(stage.Main, queryEndSession, 0, 0));
        stage.Settle();
        Assert.True(stage.IsBackInMain);

        stage.Type("draft");
        Assert.Equal(0, NativeStage.SendMessage(stage.Main, queryEndSession, 0, 0));
        stage.Settle();
        stage.Dialog(Question);
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task DiscardEndsTheProgram() => NativeStage.Run(stage =>
    {
        stage.Type("draft");
        stage.Command(stage.Main, NativeStage.CloseCommand);
        stage.Press("Tab", "Enter");
        Assert.True(stage.HasEnded);
        Assert.False(NativeStage.IsWindow(stage.Main));
    });

    /// <summary>
    /// Drawing begins with the work that is waiting, and the answer to the question is such work. A window that goes away
    /// while it is being drawn would end the program with an error.
    /// </summary>
    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task TheWindowOutlivesItsOwnDrawing() => NativeStage.Run(stage =>
    {
        stage.Type("draft");
        stage.Command(stage.Main, NativeStage.CloseCommand);
        stage.Press("Tab");
        stage.PressAndDraw("Enter");
        Assert.Empty(stage.Dialogs);
        Assert.True(NativeStage.IsWindow(stage.Main));
        stage.Settle();
        Assert.True(stage.HasEnded);
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task WithoutChangesNothingIsAsked() => NativeStage.Run(stage =>
    {
        stage.Command(stage.Main, NativeStage.CloseCommand);
        Assert.True(stage.HasEnded);
        Assert.False(NativeStage.IsWindow(stage.Main));
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task CancelInTheFileDialogKeepsTheWindow() => NativeStage.Run(stage =>
    {
        stage.Type("draft");
        stage.Command(stage.Main, NativeStage.CloseCommand);
        stage.Press("Enter");
        stage.Dialog("Save As");
        stage.Press("Escape");
        Assert.True(stage.IsBackInMain);
        Assert.True(stage.View.HasUnsavedWork);
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task AMinimizedWindowComesBackToAsk() => NativeStage.Run(stage =>
    {
        stage.Type("draft");
        stage.Press("Enter");
        stage.Command(stage.Main, NativeStage.MinimizeCommand);
        Assert.True(NativeStage.IsIconic(stage.Main));
        stage.Command(stage.Main, NativeStage.CloseCommand);
        Assert.False(NativeStage.IsIconic(stage.Main));
        stage.Dialog(Question);
        stage.Press("Escape");
        Assert.True(stage.IsBackInMain);
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task MinimizingKeepsTheSize() => NativeStage.Run(stage =>
    {
        var size = stage.View.ViewportProvider!();
        Assert.Equal((1000, 400), (Math.Round(size.Width), Math.Round(size.Height)));
        stage.Command(stage.Main, NativeStage.MinimizeCommand);
        stage.Command(stage.Main, NativeStage.RestoreCommand);
        Assert.Equal(size, stage.View.ViewportProvider!());
        Assert.True(stage.IsBackInMain);
    });

    [Theory(Skip = Reason, SkipUnless = nameof(IsWindows))]
    [InlineData("file.open", "Open")]
    [InlineData("file.save-as", "Save As")]
    [InlineData("file.print", "Export as PDF")]
    [InlineData("help.about", "About Broiler Cells")]
    [InlineData("format.appearance", "Cell Appearance")]
    public Task EveryDialogTakesTheKeyboardAndGivesItBack(string command, string title) => NativeStage.Run(stage =>
    {
        Assert.True(stage.View.CommandDispatcher.TryExecute(command));
        stage.Settle();
        stage.Dialog(title);
        stage.Press("Tab");
        stage.Dialog(title);
        stage.Press("Escape");
        Assert.True(stage.IsBackInMain);
    });

    /// <summary>The scaling is the one of the window that the dialog belongs to. It can differ from the one at the start.</summary>
    [Theory]
    [InlineData(1.0, 360, 246, 480, 108)]
    [InlineData(1.5, 490, 319, 720, 162)]
    public void ADialogIsScaledLikeItsWindow(double scale, int x, int y, int width, int height)
    {
        var monitor = new WindowNative.RECT(0, 0, 1920, 1040);
        Assert.Equal((x, y, width, height), CellsHostWindow.FindPlace(new BRect(260, 146, 480, 108), 100, 100, scale, monitor));
    }

    [Theory]
    [InlineData(-1900, 20, -1640, 0)] // A monitor on the left, and a window at its upper edge.
    [InlineData(-300, 900, -820, 520)]
    public void ADialogStaysOnTheMonitorOfItsWindow(int windowX, int windowY, int x, int y)
    {
        var monitor = new WindowNative.RECT(-1920, 0, 0, 1040);
        Assert.Equal((x, y, 820, 520), CellsHostWindow.FindPlace(new BRect(260, -60, 820, 520), windowX, windowY, 1, monitor));
    }

    [Theory(Skip = Reason, SkipUnless = nameof(IsWindows))]
    [InlineData("file.exit", Question)]
    [InlineData("file.save-as", "Save As")]
    public Task ADialogIsInTheMiddleOfItsWindow(string command, string title) => NativeStage.Run(stage =>
    {
        Assert.True(WindowNative.SetWindowPos(stage.Main, 0, 30, 90, 900, 480, WindowNative.SwpNoZOrder)); // Not in the middle of the screen.
        stage.Type("draft");
        stage.Press("Enter");
        Assert.True(stage.View.CommandDispatcher.TryExecute(command));
        stage.Settle();
        var (x, y) = NativeStage.Middle(stage.Dialog(title));
        var (mainX, mainY) = NativeStage.Middle(stage.Main);
        Assert.InRange(x - mainX, -3, 3);
        Assert.InRange(y - mainY, 0, 30); // The title bar is not part of the area it is centered in.
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task AScreenReaderFollowsTheKeyboard() => NativeStage.Run(stage =>
    {
        using var reader = new ScreenReader(stage);
        Assert.Equal("Sheet", reader.Focus.Name);
        stage.Press("Ctrl+F");
        stage.Type("Pens");
        Assert.Equal(("Find text", "Pens"), reader.Focus);
        reader.WaitForFocus("Find text");
        stage.Press("Enter");
        reader.WaitFor("1 of 1");

        reader.Forget();
        stage.Press("Escape");
        reader.WaitForFocus("Sheet");
        stage.Press("Right");
        reader.WaitFor("B3 4");

        Assert.True(stage.View.CommandDispatcher.TryExecute("data.validation"));
        stage.Settle();
        Assert.Equal("Source", reader.Focus.Name);
        stage.Press("Enter");
        reader.WaitFor("Enter the allowed items");
        Assert.Equal("Source", reader.Focus.Name);
    });

    [Fact(Skip = Reason, SkipUnless = nameof(IsWindows))]
    public Task AScreenReaderHearsTheQuestionAndItsAnswers() => NativeStage.Run(stage =>
    {
        using var reader = new ScreenReader(stage);
        stage.Type("draft");
        reader.Forget();
        stage.Command(stage.Main, NativeStage.CloseCommand);
        stage.Dialog(Question);
        reader.WaitFor("Save your changes to this workbook before closing Broiler Cells?");
        Assert.Equal("Save", reader.Focus.Name);
        stage.Press("Tab");
        Assert.Equal("Discard", reader.Focus.Name);
        reader.WaitForFocus("Discard");
        stage.Press("Escape");
        Assert.Equal("Sheet", reader.Focus.Name);

        stage.Press("Ctrl+Shift+S");
        stage.Dialog("Save As");
        stage.Type("report");
        Assert.Equal(("File name", "report.csv"), reader.Focus);
    });
}
