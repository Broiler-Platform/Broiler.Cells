using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;

namespace Broiler.Cells.Tests;

public sealed class CellRangesTests
{
    [Theory]
    [InlineData("A1:C3", "B2", "A1:C1, A2, C2, A3:C3")]   // center
    [InlineData("A1:B3", "A2", "A1:B1, B2, A3:B3")]       // edge
    [InlineData("A1:C3", "A1", "B1:C1, A2:C3")]           // corner
    [InlineData("A1:C3", "A2:C2", "A1:C1, A3:C3")]        // band
    [InlineData("A1:C3", "C3:Z99", "A1:C2, A3:B3")]       // partly outside
    [InlineData("A1:C3", "A1:C3", "")]
    [InlineData("A1:C3", "E5", "A1:C3")]
    public void SubtractLeavesTheRectanglesAroundTheCut(string source, string removed, string expected)
    {
        var remaining = CellRanges.Subtract([Range(source)], Range(removed));
        Assert.Equal(expected, CellRanges.Describe(remaining));

        // Check the cells too, so a wrong rectangle cannot hide behind a plausible address.
        var sheet = new SheetModel(100, 30);
        foreach (var cell in Range("A1:Z99").EnumerateCells(sheet.RowCount, sheet.ColumnCount))
        {
            bool kept = Range(source).Contains(cell) && !Range(removed).Contains(cell);
            Assert.Equal(kept ? 1 : 0, remaining.Count(r => r.Contains(cell)));
        }
    }

    [Fact]
    public void SubtractKeepsDisjointRangesAndTheirOrder()
    {
        CellRangeAddress[] ranges = [Range("F1:F9"), Range("A1:B3"), Range("D5:D6")];
        Assert.Equal("F1:F9, A1:B1, B2, A3:B3, D5:D6", CellRanges.Describe(CellRanges.Subtract(ranges, Range("A2"))));
        Assert.Same(ranges, CellRanges.Subtract(ranges, Range("H8")));
    }

    [Fact]
    public void CuttingAWholeColumnStopsAtTheLastRowAWorksheetCanHold()
    {
        Assert.Equal("A1:A4, A6:A1048576",
            CellRanges.Describe(CellRanges.Subtract([CellRangeAddress.ForColumns(0, 0)], Range("A5"))));
    }

    [Fact]
    public void CoversLooksAtAllRangesTogether()
    {
        Assert.True(CellRanges.Covers([Range("A1:A3"), Range("B1:B3")], Range("A2:B3")));
        Assert.False(CellRanges.Covers([Range("A1:A3"), Range("B1:B2")], Range("A2:B3")));
    }

    [Theory]
    [InlineData("A1:B3", "A1:B3")]
    [InlineData(" b3:a1 ", "A1:B3")]
    [InlineData("$C$4", "C4")]
    [InlineData("CV100", "CV100")]
    [InlineData("B:B", "B1:B100")]
    [InlineData("2:3", "A2:CV3")]
    public void TryParseReadsARangeInsideTheSheet(string text, string expected)
    {
        Assert.True(CellRanges.TryParse(text, new SheetModel(), out var range, out string error), error);
        Assert.Equal(expected, CellRanges.Describe(range));
    }

    [Theory]
    [InlineData(null, "Enter a cell range")]
    [InlineData("  ", "Enter a cell range")]
    [InlineData("A?", "not a cell range")]
    [InlineData("A1:B", "not a cell range")]
    [InlineData("A0", "not a cell range")]
    [InlineData("A1:B3,D4", "not a cell range")]
    [InlineData("CW100", "ends at CV100")]
    [InlineData("CW101", "ends at CV100")]
    [InlineData("A1:A101", "ends at CV100")]
    [InlineData("CW:CW", "ends at CV100")]
    public void TryParseRefusesEverythingElseWithAReason(string? text, string reason)
    {
        Assert.False(CellRanges.TryParse(text, new SheetModel(), out _, out string error));
        Assert.Contains(reason, error);
    }

    [Theory]
    [InlineData("B2", "1 cell")]
    [InlineData("A1:B3", "6 cells")]
    [InlineData("A1:CV100", "10,000 cells")]
    public void CellCountsAreReadable(string range, string expected) =>
        Assert.Equal(expected, CellRanges.DescribeCount(CellRanges.CountCells(Range(range))));
}
