using Broiler.Cells.Core;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.ScrollView.Standard;
using Xunit;
using static Broiler.Cells.Tests.CellsFixtures;
using static Broiler.Cells.Tests.OpenPanels;

namespace Broiler.Cells.Tests;

/// <summary>Panels fit into the window at every size, and every control in them can be reached.</summary>
public sealed class PanelLayoutTests
{
    public static TheoryData<string> Panels => [.. PanelNames];
    public static TheoryData<string, double, double> PanelsAndSizes => new(from panel in PanelNames from size in Sizes select (panel, size.Width, size.Height));

    [Theory, MemberData(nameof(PanelsAndSizes))]
    public void EveryControlIsInsideTheWindowOrCanBeScrolledTo(string name, double width, double height)
    {
        using var stage = Open(name, width, height, out var panel);
        double menu = stage.View.Menu.Bounds.Bottom;
        AssertInside(panel.Bounds, new BRect(0, menu, width, height - menu), name);

        var controls = ControlsIn(panel).ToArray();
        foreach (var control in controls)
        {
            bool scrolls = control.Parent is { } && CellsStage.Descendants(panel).OfType<StandardScrollView>().Any(s => CellsStage.Descendants(s).Contains(control));
            AssertInside(scrolls ? new BRect(control.Bounds.X, panel.Bounds.Y, control.Bounds.Width, 1) : control.Bounds, panel.Bounds, $"{name}: {control.AccessibleName}");
        }

        // Nothing lies on top of anything else.
        for (int i = 0; i < controls.Length; i++)
        {
            for (int j = i + 1; j < controls.Length; j++)
            {
                var overlap = Intersect(Visible(controls[i]), Visible(controls[j]));
                Assert.True(overlap.Width < 1 || overlap.Height < 1, $"{name}: {controls[i].AccessibleName} overlaps {controls[j].AccessibleName}");
            }
        }

        // Tab reaches every control, shows it completely, and stays in the panel.
        var reached = new HashSet<UiElement>();
        for (int i = 0; i <= controls.Length; i++)
        {
            stage.Press("Tab");
            var focused = stage.Session.FocusedElement!;
            Assert.Contains(focused, CellsStage.Descendants(panel));
            Assert.Equal(focused.Bounds.Height, Visible(focused).Height, 1);
            AssertInside(focused.Bounds, panel.Bounds, $"{name}: {focused.AccessibleName}");
            reached.Add(focused);
        }

        Assert.Empty(controls.Where(c => c.CanFocus && !reached.Contains(c)).Select(c => c.AccessibleName));
    }

    [Theory, MemberData(nameof(Panels))]
    public void AClosedPanelIsGoneForClicksTabAndScreenReaders(string name)
    {
        using var stage = Open(name, 1000, 400, out var panel);
        var where = CellsStage.Center(panel.Bounds);
        var controls = ControlsIn(panel).ToArray();
        stage.Press("Escape");
        Assert.Equal(UiVisibility.Collapsed, panel.Visibility);
        Assert.True(stage.IsFocusOnSheet);
        Assert.All(controls, c => Assert.False(c.CanFocus));

        // What was behind it answers again.
        if (stage.View.CellControl.Bounds.Contains(where))
        {
            stage.Click(where);
            Assert.True(stage.IsFocusOnSheet);
        }

        stage.Press("F6");
        for (int i = 0; i < 40; i++)
        {
            stage.Press("Tab");
            Assert.DoesNotContain(stage.Session.FocusedElement, controls);
        }
    }

    [Theory, MemberData(nameof(Panels))]
    public void AnOpenPanelFollowsTheWindow(string name)
    {
        using var stage = Open(name, 1000, 700, out var panel);
        foreach (var (width, height) in Sizes.Append((1920, 1000)))
        {
            stage.Resize(width, height);
            double menu = stage.View.Menu.Bounds.Bottom;
            AssertInside(panel.Bounds, new BRect(0, menu, width, height - menu), name);
            Assert.All(ControlsIn(panel).Where(c => c.Parent == panel), c => AssertInside(c.Bounds, panel.Bounds, $"{name}: {c.AccessibleName}"));
        }
    }

    /// <summary>The keyboard of a phone appears with the focus on a field, and takes a third of the window or more.</summary>
    [Theory, MemberData(nameof(Panels))]
    public void TheFieldWithTheFocusStaysInSightWhenTheKeyboardAppears(string name)
    {
        using var stage = Open(name, 390, 800, out var panel);
        foreach (var field in CellsStage.Descendants(panel).OfType<StandardEdit>().Where(CellsStage.IsShown).ToArray())
        {
            field.Focus();
            stage.Frame();
            stage.Resize(390, 440);
            var visible = field.GetVisibleBounds();
            Assert.True(visible.Height >= field.Bounds.Height - 1 && visible.Bottom <= 440, $"{name}: {field.AccessibleName} is at {field.Bounds}, visible {visible}.");
            stage.Resize(390, 800);
        }
    }

    [Fact]
    public void ALongFilterListScrollsAndKeepsItsActionsInView()
    {
        var sheet = new SheetModel(100, 5);
        sheet.SetInput(0, 0, "Name");
        for (int r = 1; r < 100; r++)
            sheet.SetInput(r, 0, $"Value {r:00}");
        using var stage = new CellsStage(sheet);
        stage.Select("A1:A100");
        stage.Run("data.filter");
        stage.Select("A1");
        stage.Press("Alt+Down");
        var popup = stage.View.FilterDropdownPopup;
        AssertInside(popup.Bounds, new BRect(0, 0, 1000, 400), "filter");
        AssertInside(popup.OkButton.Bounds, popup.Bounds, "OK");

        // Clear everything, go to the last value with the keyboard, and keep only that one.
        stage.Press("Tab", "Space", "Tab");
        stage.TabTo("Values to show");
        stage.Press("End", "Space", "Enter");
        Assert.False(popup.IsPopupVisible);
        Assert.Equal(["A1", "A100"], sheet.Where("A1:A100", (r, _) => !sheet.IsRowHidden(r)));
    }

    [Fact]
    public void ListsInAPanelOpenCompletelyInsideTheWindow()
    {
        foreach (var (width, height) in Sizes)
        {
            using var stage = Open("comparison", width, height, out var panel);
            foreach (var list in CellsStage.Descendants(panel).OfType<StandardComboBox>().Where(CellsStage.IsShown).ToArray())
            {
                list.Focus();
                new Broiler.UI.Standard.StandardFocusScope(stage.Session).TryFocus(list);
                stage.Frame();
                stage.Press("Down");
                AssertInside(list.OverlayBounds, new BRect(0, 0, width, height), $"{list.AccessibleName} at {width}×{height}");
                stage.Press("Escape");
                Assert.True(CellsStage.IsShown(panel), "Escape closes the list first.");
            }
        }
    }
}
