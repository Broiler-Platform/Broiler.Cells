using Broiler.Cells.UI;
using Broiler.UI.Edit;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>What on-screen keyboards do with a word. The sequences were recorded from real ones on Android 11 and 16.</summary>
public sealed class ComposedTextTests
{
    /// <summary>A cell of the example, opened in the formula bar like with a finger.</summary>
    private static (CellsStage Stage, ComposedText Text) Edit(string cell)
    {
        var stage = new CellsStage(width: 411, height: 840, compactMode: true);
        stage.Click(stage.CellPoint(cell));
        stage.Click(stage.View.CellEditLine.EditBox);
        return (stage, new ComposedText((UiEdit)stage.Session.FocusedElement!, stage.App.Type));
    }

    [Fact]
    public void AWordThatWasOnlyMarkedStays()
    {
        var (stage, text) = Edit("A3");
        using var _ = stage;
        text.Mark(0, 4);
        Assert.Equal((4, 4), text.Selection); // Marking does not select.
        text.Finish();
        text.Commit("\n");
        Assert.Equal("Pens", stage.Sheet[2, 0]);
        Assert.False(stage.View.IsModified);
    }

    [Fact]
    public void AMarkedWordIsReplacedByTheNextVersion()
    {
        var (stage, text) = Edit("A2");
        using var _ = stage;
        text.Mark(0, 5);
        text.Compose("Papers");
        Assert.Equal(("Papers", (0, 6), (6, 6)), (text.Box.Text, text.Word, text.Selection));
        text.Mark(0, 6);
        text.Finish();
        text.Commit("\n");
        Assert.Equal("Papers", stage.Sheet[1, 0]);
    }

    [Fact]
    public void AWordGrowsAndShrinksWithEachLetter()
    {
        var (stage, text) = Edit("C3");
        using var _ = stage;
        text.Compose("F");
        text.Mark(0, 1);
        text.Compose("Fi");
        Assert.Equal(("Fi", (0, 2), (2, 2)), (text.Box.Text, text.Word, text.Selection));
        text.Compose("F");
        Assert.Equal(("F", (1, 1)), (text.Box.Text, text.Selection));
        text.Compose("");
        Assert.Equal(("", null), (text.Box.Text, text.Word));
        text.Compose("Ink");
        text.Commit("Ink");
        text.Commit(" ");
        text.Compose("red");
        text.Delete(1, 0); // A keyboard that deletes around the cursor.
        Assert.Equal("Ink re", text.Box.Text);
        text.Commit("\n");
        Assert.Equal("Ink re", stage.Sheet[2, 2]);
    }

    [Fact]
    public void AWordInTheMiddleLeavesTheRestAlone()
    {
        var (stage, text) = Edit("A5"); // Long text stays inside this cell
        using var _ = stage;
        text.Select(9, 9);
        text.Mark(5, 9);
        text.Compose("texts");
        text.Commit("lines");
        Assert.Equal(("Long lines stays inside this cell", (10, 10)), (text.Box.Text, text.Selection));
        text.Select(0, 5);
        text.Commit("");
        Assert.Equal("lines stays inside this cell", text.Box.Text);
    }

    [Theory]
    [InlineData("A1")]
    [InlineData("B5")]
    public void AWordInProgressIsKeptWhenAnotherCellIsTouched(string other)
    {
        var (stage, text) = Edit("C3");
        using var _ = stage;
        text.Compose("Fi");
        stage.Click(stage.CellPoint(other));
        Assert.Equal("Fi", stage.Sheet[2, 2]);
    }
}
