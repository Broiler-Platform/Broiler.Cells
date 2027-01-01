using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.CheckBox.Standard;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.ScrollView.Standard;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>Opens each floating panel of the application the way a user does, in windows of different sizes.</summary>
internal static class OpenPanels
{
    public static readonly string[] PanelNames = ["validation", "comparison", "conditional format", "between", "sort", "filter", "note", "link", "find", "replace", "message", "alert"];

    /// <summary>
    /// The launch size on Windows, a taller one, both sides of the two layout widths, a low window, a phone, and what the
    /// launch size in pixels leaves on a display with 150% scaling.
    /// </summary>
    public static readonly (double Width, double Height)[] Sizes = [(1000, 400), (1000, 700), (761, 400), (759, 400), (701, 400), (699, 400), (640, 300), (390, 640), (667, 267)];

    public static CellsStage Open(string name, double width, double height, out UiElement panel)
    {
        var stage = new CellsStage(width: width, height: height, compactMode: width < 400);
        var view = stage.View;
        switch (name)
        {
            case "validation":
                stage.Select("A1:B3");
                stage.Run("data.validation");
                panel = view.DataValidationDialog;
                break;
            case "comparison":
                stage.Select("A1:B3");
                stage.Run("data.validation");
                view.DataValidationDialog.SelectType(Documents.Model.Spreadsheets.DataValidationType.WholeNumber);
                panel = view.DataValidationDialog;
                break;
            case "conditional format":
                stage.Select("A1:B3");
                stage.Run("format.conditional.equal-to");
                panel = view.ConditionalFormatDialog;
                break;
            case "between":
                stage.Select("A1:B3");
                stage.Run("format.conditional.between");
                panel = view.ConditionalFormatDialog;
                break;
            case "sort":
                stage.Select("A1:B3");
                stage.Run("data.sort");
                view.SortDialog.AddLevelButton.Click();
                panel = view.SortDialog;
                break;
            case "filter":
                stage.Select("A1:B3");
                stage.Run("data.filter");
                stage.Select("A1");
                stage.Press("Alt+Down");
                panel = view.FilterDropdownPopup;
                break;
            case "note":
                stage.Press("Shift+F2");
                panel = view.NoteEditor;
                break;
            case "link":
                view.AddWorksheet();
                stage.Press("Ctrl+K");
                panel = view.HyperlinkDialog;
                break;
            case "find":
                stage.Press("Ctrl+F");
                stage.Type("Pens");
                panel = view.FindReplace;
                break;
            case "replace":
                stage.Press("Ctrl+H");
                stage.Type("Pens");
                panel = view.FindReplace;
                break;
            case "message":
                view.MessageDialog.Show("Could not save", string.Join(' ', Enumerable.Repeat("There is not enough space on the disk.", 12)), ("Save as…", () => { }));
                panel = view.MessageDialog;
                break;
            default:
                view.HandleValidationFailed(1, 1, new ValidationResult(false, ErrorTitle: "Invalid Value", ErrorMessage: "Choose from the list."));
                panel = view.ValidationAlertCard;
                break;
        }

        stage.Frame();
        return stage;
    }

    public static IEnumerable<UiElement> ControlsIn(UiElement panel) => CellsStage.Descendants(panel)
        .Where(e => CellsStage.IsShown(e) && e is StandardButton or StandardEdit or StandardCheckBox or StandardComboBox
            || (CellsStage.IsShown(e) && e.GetType().Name == "CheckList"));

    /// <summary>The part of a control that its scrolling parents let through.</summary>
    public static BRect Visible(UiElement control)
    {
        var bounds = control.Bounds;
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is StandardScrollView)
                bounds = Intersect(bounds, parent.Bounds);
        }

        return bounds;
    }

    public static BRect Intersect(BRect a, BRect b)
    {
        double left = Math.Max(a.Left, b.Left), top = Math.Max(a.Top, b.Top);
        return new BRect(left, top, Math.Max(0, Math.Min(a.Right, b.Right) - left), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - top));
    }

    public static void AssertInside(BRect inner, BRect outer, string what) => Assert.True(
        inner.Left >= outer.Left - 0.5 && inner.Top >= outer.Top - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Bottom <= outer.Bottom + 0.5,
        $"{what} at {inner} leaves {outer}");
}
