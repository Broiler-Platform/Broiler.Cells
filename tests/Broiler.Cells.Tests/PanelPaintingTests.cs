using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.ScrollView.Standard;
using Xunit;
using static Broiler.Cells.Tests.OpenPanels;

namespace Broiler.Cells.Tests;

/// <summary>
/// What a panel holds can be seen and clicked, and nothing behind it reacts. A control that is in the tree can still be
/// invisible, so these checks look at the pixels.
/// </summary>
public sealed class PanelPaintingTests
{
    public static TheoryData<string> Panels => [.. PanelNames];

    [Theory, MemberData(nameof(Panels))]
    public void EveryControlIsPaintedAtTheLaunchSize(string name)
    {
        using var stage = Open(name, 1000, 400, out var panel);
        var controls = ControlsIn(panel).Where(c => Visible(c).Height > c.Bounds.Height - 1).ToArray();
        Assert.True(controls.Length > 1);
        Assert.Empty(stage.FindUnpainted(controls));
    }

    [Theory, MemberData(nameof(Panels))]
    public void AClickLandsOnTheControlThatIsSeen(string name)
    {
        using var stage = Open(name, 1000, 400, out var panel);
        foreach (var control in ControlsIn(panel).Where(c => c.CanFocus && Visible(c).Height > c.Bounds.Height - 1).ToArray())
        {
            // Pressing is enough to see who answers. Letting go elsewhere keeps buttons from doing their work.
            stage.Down(CellsStage.Center(control.Bounds));
            Assert.Same(control, stage.Session.FocusedElement);
            stage.Up(new BPoint(-5, -5));
            if (control is StandardComboBox)
                stage.Press("Escape");
        }
    }

    [Theory, MemberData(nameof(Panels))]
    public void NothingBehindAPanelReacts(string name)
    {
        using var stage = Open(name, 1000, 400, out var panel);
        string? cell = stage.View.AddressText;
        int sheets = stage.View.Workbook.Sheets.Count;
        var tab = stage.View.WorksheetTabs.SelectedTab;

        // The edges of the panel, and the gaps between its controls.
        for (double x = panel.Bounds.Left + 2; x < panel.Bounds.Right; x += 23)
        {
            for (double y = panel.Bounds.Top + 2; y < panel.Bounds.Bottom; y += 17)
            {
                var point = new BPoint(x, y);
                if (ControlsIn(panel).Any(c => c.Bounds.Contains(point)) || CellsStage.Descendants(panel).OfType<StandardScrollView>().Any(s => s.Bounds.Contains(point)))
                    continue;
                stage.Click(point);
            }
        }

        Assert.Equal(CellsStage.IsShown(panel), panel.Visibility == UiVisibility.Visible);
        Assert.True(CellsStage.IsShown(panel));
        Assert.Equal(cell, stage.View.AddressText);
        Assert.Equal(sheets, stage.View.Workbook.Sheets.Count);
        Assert.Same(tab, stage.View.WorksheetTabs.SelectedTab);
    }

    [Fact]
    public void TheTooltipGoesAwayAsSoonAsSomeoneTypes()
    {
        using var stage = Open("validation", 1000, 400, out _);
        var source = stage.Edit("Source");
        stage.Click(source);
        stage.Move(CellsStage.Center(source.Bounds));
        for (int i = 0; i < 60; i++)
            stage.App.AnimationTick();
        stage.Type("Yes,No");
        Assert.False(stage.App.WantsTick);
        Assert.Empty(stage.FindUnpainted([source]));
    }
}
