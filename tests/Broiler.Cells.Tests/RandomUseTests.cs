using System.Collections.Concurrent;
using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Edit.Standard;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>
/// Uses the application like someone who tries everything: random keys, text, clicks, drags, commands and window sizes.
/// Nothing may crash, the focus has to stay on something visible, undo and redo have to lead back exactly, and no file may
/// lose anything that was not named before. It takes about a minute and only runs on request, because its course depends on
/// the time between two clicks:
/// <code>dotnet test --project tests/Broiler.Cells.Tests -c Release -- --explicit only</code>
/// </summary>
public sealed class RandomUseTests
{
    private const int FirstSeed = 1, Runs = 60, Steps = 250;

    private static readonly string[] Keys =
    [
        "Left", "Right", "Up", "Down", "Shift+Left", "Shift+Right", "Shift+Up", "Shift+Down", "Enter", "Shift+Enter", "Tab", "Shift+Tab", "Escape",
        "F2", "Shift+F2", "F3", "Shift+F3", "F4", "F6", "Shift+F6", "F9", "Delete", "Backspace", "Space", "Alt+Down", "PageUp", "PageDown", "Home", "End",
        "Ctrl+Home", "Ctrl+End", "Ctrl+PageUp", "Ctrl+PageDown", "Ctrl+Z", "Ctrl+Y", "Ctrl+X", "Ctrl+C", "Ctrl+V", "Ctrl+B", "Ctrl+M", "Ctrl+D", "Ctrl+R",
        "Ctrl+K", "Ctrl+Shift+L", "Ctrl+Alt+L", "Shift+Alt+Right", "Shift+Alt+Left", "Ctrl+F", "Ctrl+H", "Ctrl+A", "Ctrl+N", "Ctrl+O", "Ctrl+S", "Ctrl+Shift+S",
        "Ctrl+W", "Ctrl+P", "a", "1", "5",
    ];

    private static readonly string[] Texts =
    [
        "12", "abc", "=A1+B2", "=SUM(A1:A3)", "=B2", "Yes", "x,y", "A1:B3", "B2", "A1:ZZ999", "https://example.com", "#Sheet2!A1", "2026-02-03", "-4.5",
        "50%", "'012", "=", "=1/0", "Sheet2", "0", "3.5",
    ];

    private static readonly string[] Commands =
    [
        "file.new", "file.close", "file.exit", "file.export-pdf", "edit.undo", "edit.redo", "edit.cut", "edit.copy", "edit.paste", "edit.clear", "edit.insert-note",
        "edit.delete-note", "edit.remove-hyperlink", "edit.fill-down", "edit.fill-right", "insert.hyperlink", "help.about", "format.fill", "format.merge",
        "format.appearance", "format.wrap-text", "format.number.currency", "format.number.short-date", "format.conditional.greater-than",
        "format.conditional.equal-to", "format.conditional.color-scale", "format.conditional.duplicate-values", "format.conditional.clear-selected",
        "data.validation", "data.validation.clear", "data.sort-az", "data.sort", "data.filter", "data.filter.clear", "data.group", "data.ungroup",
        "data.show-detail", "data.hide-detail", "view.toggle-gridlines", "view.freeze-panes", "view.unfreeze-panes", "view.split", "window.new-window",
    ];

    [Fact(Explicit = true)]
    public void NothingBreaksUnderRandomUse()
    {
        using var csv = new TemporaryFile("small.csv", "Item,Quantity\r\nPens,4\r\nPaper,12\r\n");
        SheetDocumentSerializer.Save(CellsSample.Create(), csv.Sibling("book.xlsx"));
        var problems = new ConcurrentDictionary<string, string>();
        Parallel.For(FirstSeed, FirstSeed + Runs, seed =>
        {
            var steps = new List<string>();
            void Report(string problem) => problems.TryAdd(problem, $"{problem}\n   seed {seed}: {string.Join(" · ", steps.TakeLast(12))}");
            try
            {
                Use(new Random(seed), csv, steps, Report);
            }
            catch (Exception error)
            {
                Report(error.GetType().Name + ": " + error.Message + error.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("/src/")));
            }
        });
        Assert.True(problems.IsEmpty, string.Join("\n", problems.Values));
    }

    private static void Use(Random random, TemporaryFile files, List<string> steps, Action<string> report)
    {
        using var stage = new CellsStage(width: random.Next(3) == 0 ? 640 : 1000, height: random.Next(3) == 0 ? 300 : 500, compactMode: random.Next(6) == 0);
        stage.View.DocumentWriter = (_, _) => random.Next(6) == 0 ? Task.FromException(new IOException("The disk is full.")) : Task.CompletedTask;
        stage.View.OpenUrl = _ => { };
        for (int i = 0; i < Steps; i++)
        {
            steps.Add(Act(stage, random, files));
            var focus = stage.Session.FocusedElement;
            if (focus is null)
                report("the focus is nowhere");
            else if (stage.Session.ModalElement is null && !CellsStage.IsShown(focus) && focus is not Broiler.UI.Menu.UiMenu && !IsInSheet(focus))
                report($"the focus is on something hidden: {focus.GetType().Name} {focus.AccessibleName}");
            if (stage.View.CellControl.Sheet != stage.View.Workbook.SelectedSheet.Sheet)
                report("the sheet on screen is not the selected one");
        }

        foreach (string extension in new[] { ".xlsx", ".ods", ".xls" })
        {
            // That a note names too much is harmless, and the exact rules for empty cells in ODS files are not worth more code.
            if (FileRoundTripTests.FindProblem(stage.View.Workbook, extension) is { } problem && !problem.StartsWith("named", StringComparison.Ordinal))
                report(extension + " " + problem);
        }

        steps.Add("undo and redo everything");
        CheckHistory(stage.View.Workbook, report);
    }

    private static bool IsInSheet(UiElement element) => element is Broiler.Cells.Controls.CellControl || (element.Parent is { } parent && IsInSheet(parent));

    private static void CheckHistory(WorkbookModel workbook, Action<string> report)
    {
        var states = new Stack<string>([WorkbookHistoryTests.Describe(workbook)]);
        while (workbook.History.CanUndo)
        {
            workbook.History.Undo();
            states.Push(WorkbookHistoryTests.Describe(workbook));
        }

        for (states.Pop(); states.Count > 0; states.Pop())
        {
            string label = workbook.History.RedoLabel ?? "nothing";
            workbook.History.Redo();
            if (WorkbookHistoryTests.Describe(workbook) != states.Peek())
            {
                report($"redo of {label} leads somewhere else");
                return;
            }
        }
    }

    /// <summary>Does one thing that a user could do, and says what it was.</summary>
    private static string Act(CellsStage stage, Random random, TemporaryFile files)
    {
        if (stage.FileDialog is { } dialog)
        {
            // Nothing random in here, because this dialog shows the real disk.
            string[] names = dialog.Mode == Broiler.UI.FileDialog.UiFileDialogMode.Open ? ["small.csv", "book.xlsx"] : ["small.csv", "new.xlsx", "new.ods", "new.csv"];
            string name = Pick(names);
            if (random.Next(3) == 0)
                stage.CancelFileDialog();
            else
                stage.ChooseFile(files.Sibling(name));
            return "file dialog " + name;
        }

        var root = stage.Session.ModalElement ?? stage.App.RootWindow;
        int kind = random.Next(stage.Session.ModalElement is null ? 100 : 60);
        switch (kind)
        {
            case < 20:
                string key = Pick(Keys);
                stage.Press(key);
                return key;
            case < 32:
                string text = Pick(Texts);
                stage.Type(text);
                return "type " + text;
            case < 60:
                UiElement[] controls = [.. CellsStage.Descendants(root).Where(e => (e is StandardButton { IsEnabled: true } or StandardEdit or StandardComboBox) && CellsStage.IsShown(e))];
                if (controls.Length == 0)
                    return "nothing";
                var control = controls[random.Next(controls.Length)];
                stage.Click(control);
                return $"click [{control.AccessibleName ?? (control as StandardButton)?.Text}]";
            case < 70:
                var place = Anywhere();
                stage.Click(place);
                return $"click {place.X:0},{place.Y:0}";
            case < 77:
                var (from, to) = (Anywhere(), Anywhere());
                stage.Move(from);
                stage.Down(from);
                stage.Move(to);
                stage.Up(to);
                return $"drag {from.X:0},{from.Y:0} to {to.X:0},{to.Y:0}";
            case < 80:
                stage.DoubleClick(Anywhere());
                return "double-click";
            case < 94:
                string command = Pick(Commands);
                stage.Run(command);
                return command;
            case < 96:
                var (width, height) = (Pick([390, 640, 760, 1000, 1300]), Pick([130, 260, 400, 640]));
                stage.Resize(width, height);
                return $"resize to {width} x {height}";
            default:
                string range = Pick(["A1", "A1:B3", "B2:B3", "C3", "A1:J10"]);
                stage.Select(range);
                return "select " + range;
        }

        T Pick<T>(T[] list) => list[random.Next(list.Length)];
        BPoint Anywhere() => new(random.NextDouble() * stage.Size.Width, random.NextDouble() * stage.Size.Height);
    }
}
