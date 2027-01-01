using System;
using Broiler.Cells.Controls;
using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.AboutDialog.Standard;
using Broiler.UI.Button.Standard;
using Broiler.UI.Toolbar;
using Broiler.UI.Toolbar.Standard;
using Xunit;

namespace Broiler.Cells.Tests;

public sealed class ToolbarAndEditLineTests
{
    [Fact]
    public void CellsViewExposesToolbarAndCellEditLine()
    {
        var sheet = new SheetModel(5, 5);
        var view = new CellsView(sheet);

        Assert.NotNull(view.Toolbar);
        Assert.NotNull(view.CellEditLine);
        Assert.NotNull(view.Menu);
        Assert.NotNull(view.CellControl);
        Assert.Same(sheet, view.CellControl.Sheet);
        Assert.Equal(UiToolbarOrientation.Horizontal, view.Toolbar.Orientation);
    }

    [Fact]
    public void ToolbarContainsActionButtons()
    {
        var sheet = new SheetModel(5, 5);
        var view = new CellsView(sheet);

        Assert.True(view.Toolbar.Children.Count >= 5);
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "New");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Open");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Save");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Cut");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Copy");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Paste");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Clear");
    }

    [Fact]
    public void CellEditLineSynchronizesWithSelectedCell()
    {
        var sheet = new SheetModel(5, 5);
        sheet[0, 0] = "Alpha";
        sheet[1, 2] = "Beta";

        var view = new CellsView(sheet);
        view.CellControl.SelectCell(new CellPosition(0, 0));

        Assert.Equal("A1", view.CellEditLine.AddressText);
        Assert.Equal("Alpha", view.CellEditLine.Text);

        view.CellControl.SelectCell(new CellPosition(1, 2));
        Assert.Equal("C2", view.CellEditLine.AddressText);
        Assert.Equal("Beta", view.CellEditLine.Text);
    }

    [Fact]
    public void CellEditLineCommitUpdatesSheetAndFiresCommittedEvent()
    {
        var sheet = new SheetModel(5, 5);
        sheet[0, 0] = "Initial";

        var view = new CellsView(sheet);
        view.CellControl.SelectCell(new CellPosition(0, 0));

        CellCommittedEventArgs? committedArgs = null;
        view.CellControl.CellCommitted += (_, args) => committedArgs = args;

        view.CellEditLine.Text = "ModifiedFromEditLine";
        view.CellEditLine.CommitEdit();

        Assert.Equal("ModifiedFromEditLine", sheet[0, 0]);
        Assert.NotNull(committedArgs);
        Assert.Equal(new CellPosition(0, 0), committedArgs.Position);
        Assert.Equal("Initial", committedArgs.OldValue);
        Assert.Equal("ModifiedFromEditLine", committedArgs.NewValue);
    }

    [Fact]
    public void CellEditLineCancelRevertsText()
    {
        var sheet = new SheetModel(5, 5);
        sheet[1, 1] = "Original";

        var view = new CellsView(sheet);
        view.CellControl.SelectCell(new CellPosition(1, 1));

        view.CellEditLine.Text = "UncommittedTyping";
        view.CellEditLine.CancelEdit();

        Assert.Equal("Original", view.CellEditLine.Text);
        Assert.Equal("Original", sheet[1, 1]);
    }

    [Fact]
    public void LayoutPlacesCellEditLineBetweenToolbarAndCellGrid()
    {
        var sheet = new SheetModel(5, 5);
        var view = new CellsView(sheet);

        view.Measure(new BSize(1000, 600));
        view.Arrange(new BRect(0, 0, 1000, 600));

        double menuBottom = view.Menu.Bounds.Bottom;
        double toolbarTop = view.Toolbar.Bounds.Top;
        double toolbarBottom = view.Toolbar.Bounds.Bottom;
        double editLineTop = view.CellEditLine.Bounds.Top;
        double editLineBottom = view.CellEditLine.Bounds.Bottom;
        double gridTop = view.CellControl.Bounds.Top;

        Assert.True(toolbarTop >= menuBottom, "Toolbar should be below Menu");
        Assert.True(editLineTop >= toolbarBottom, "Cell-Edit-Line should be below Toolbar");
        Assert.True(gridTop >= editLineBottom, "Cell Grid should be below Cell-Edit-Line");
    }

    [Fact]
    public void SetCellValueUpdatesGridAndSheet()
    {
        var sheet = new SheetModel(5, 5);
        var control = new CellControl(sheet);

        control.SetCellValue(new CellPosition(2, 3), "DirectValue");

        Assert.Equal("DirectValue", sheet[2, 3]);
    }

    [Fact]
    public void StandaloneCellEditLineAttachAndDetach()
    {
        var sheet = new SheetModel(3, 3);
        var control = new CellControl(sheet);
        var editLine = new CellEditLine();

        editLine.Attach(control);
        control.SelectCell(new CellPosition(0, 0));
        control.SetCellValue(new CellPosition(0, 0), "Hello");
        Assert.Equal("Hello", editLine.Text);

        editLine.Detach();
        control.SetCellValue(new CellPosition(0, 0), "World");
        Assert.Equal("Hello", editLine.Text);
    }

    [Fact]
    public void ControlsAndToolbarHaveTooltips()
    {
        var sheet = new SheetModel(5, 5);
        var view = new CellsView(sheet);

        Assert.Equal("Spreadsheet toolbar", view.Toolbar.ToolTipText);
        Assert.True(string.IsNullOrEmpty(view.CellControl.ToolTipText)); // It would cover cells and worksheet tabs.
        Assert.Equal("Cell formula line", view.CellEditLine.ToolTipText);

        var save = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OfType<StandardButton>(view.Toolbar.Children), b => b.Text == "Save");
        Assert.NotNull(save);
        Assert.Equal("Save / export (Ctrl+S)", save.ToolTipText);

        var recalc = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.OfType<StandardButton>(view.Toolbar.Children), b => b.Text == "Recalculate");
        Assert.NotNull(recalc);
        Assert.Equal("Recalculate workbook (F9)", recalc.ToolTipText);
    }

    [Fact]
    public void CellsAppManagesTooltipTickingOnDispatch()
    {
        bool ticking = false;
        var host = new CellsUiHost(() => new BSize(800, 600), () => 1.0, () => { }, _ => { });
        using var app = new CellsApp(host, () => { }, setTicking: t => ticking = t);

        Assert.False(app.WantsTick);
        Assert.False(ticking);
    }

    [Fact]
    public void ToolbarContainsFormattingActionButtons()
    {
        var sheet = new SheetModel(5, 5);
        var view = new CellsView(sheet);

        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "B");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "I");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "U");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Left");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Center");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Right");
        Assert.Contains(view.Toolbar.Children, c => c is StandardButton btn && btn.Text == "Fill");
    }

    [Fact]
    public void FormattingActionsToggleFontStyleAndAlignment()
    {
        var sheet = new SheetModel(3, 3);
        var view = new CellsView(sheet);
        view.CellControl.SelectCell(new CellPosition(1, 1));

        // Bold toggle
        Assert.False(sheet.GetContent(1, 1).Font.Bold);
        view.ToggleBoldSelected();
        Assert.True(sheet.GetContent(1, 1).Font.Bold);
        view.ToggleBoldSelected();
        Assert.False(sheet.GetContent(1, 1).Font.Bold);

        // Italic toggle
        view.ToggleItalicSelected();
        Assert.True(sheet.GetContent(1, 1).Font.Italic);

        // Underline toggle
        view.ToggleUnderlineSelected();
        Assert.True(sheet.GetContent(1, 1).Font.Underline);

        // Alignment
        view.SetSelectedAlignment(Broiler.Documents.Model.TextAlignment.Center);
        Assert.Equal(Broiler.Documents.Model.TextAlignment.Center, sheet.GetContent(1, 1).Alignment);

        // Shading / Fill toggle
        var yellow = Broiler.Graphics.Color.BColor.FromArgb(255, 255, 255, 153);
        Assert.Equal(0, sheet.GetContent(1, 1).Shading.A);
        view.ToggleSelectedFill(yellow);
        Assert.Equal(yellow, sheet.GetContent(1, 1).Shading);
        view.ToggleSelectedFill(yellow);
        Assert.Equal(0, sheet.GetContent(1, 1).Shading.A);
    }
}
