using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Imaging;
using Broiler.Graphics.Rendering;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Windowing;
using Broiler.Hosting.Windows.Accessibility;
using Broiler.Input;
using Broiler.Input.Keyboard;
using Broiler.Native.Windows.Accessibility;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Dialog.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.FileDialog.Standard;
using Broiler.UI.Menu;
using Broiler.UI.Standard;
using Xunit;

namespace Broiler.Cells.Tests;

/// <summary>
/// The whole application on a surface of a given size, without a native window. Keys and clicks take the same way as on
/// Windows: a key arrives by number, is followed by the character it types, and is released. Everything goes through the
/// session, so that focus, capture and the order of the elements count like they do for a user.
/// </summary>
internal sealed class CellsStage : IDisposable
{
    private static readonly BImageRenderer Renderer = new();

#pragma warning disable CS0618 // The adapter the Windows host uses.
    private readonly StandardLegacyGraphicsInputAdapter _input = new("cells-stage");
#pragma warning restore CS0618
    private readonly CellsUiHost _host;

    /// <summary>The size a new window has on Windows is the default.</summary>
    public CellsStage(SheetModel? sheet = null, double width = 1000, double height = 400, bool compactMode = false)
    {
        Size = new BSize(width, height);
        _host = new CellsUiHost(() => Size, () => 1, () => { }, _ => { }, () => Clipboard, text => Clipboard = text);
        App = new CellsApp(_host, () => Exits++, sheet, compactMode, title => Title = title);
        Title = App.WindowTitle;
        Frame();
    }

    public CellsApp App { get; }
    public CellsView View => App.View;
    public UiSession Session => App.Session;
    public SheetModel Sheet => View.CellControl.Sheet;
    public WorkbookHistory History => View.Workbook.History;
    public BSize Size { get; private set; }
    public string? Clipboard { get; set; }
    public string Title { get; private set; }

    /// <summary>How often the application was allowed to end.</summary>
    public int Exits { get; private set; }

    public BRenderList Frame() => App.RenderFrame();

    public void Resize(double width, double height)
    {
        Size = new BSize(width, height);
        App.RootWindow.Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
        Frame();
    }

    /// <summary>Selects cells the way a program does, and puts the focus on the sheet.</summary>
    public void Select(string address)
    {
        var range = CellsFixtures.Range(address);
        View.CellControl.SelectCell(new CellPosition(range.StartRow, range.StartCol));
        if (range.Start != range.End)
            View.CellControl.SelectCell(new CellPosition(range.EndRow, range.EndCol), extend: true);
        View.CellControl.Grid.Focus();
        Frame();
    }

    public bool Run(string command)
    {
        bool isKnown = View.CommandDispatcher.TryExecute(command);
        Frame();
        return isKnown;
    }

    /// <summary>Presses keys such as <c>Ctrl+Shift+Z</c>, <c>Enter</c> or <c>F3</c> one after the other.</summary>
    public void Press(params string[] gestures)
    {
        foreach (string gesture in gestures)
        {
            string[] parts = gesture.Split('+');
            bool control = parts.Contains("Ctrl"), shift = parts.Contains("Shift"), alt = parts.Contains("Alt");
            int key = KeyCode(parts[^1]);
            if (shift) Dispatch(_input.FromKey(new BKeyEventArgs(0x10, control, true, alt), KeyboardKeyTransition.Down));
            var args = new BKeyEventArgs(key, control, shift, alt);
            Dispatch(_input.FromKey(args, KeyboardKeyTransition.Down));
            if (!control && !alt && Character(key) is { } character)
                Dispatch(_input.FromText(new BTextInputEventArgs(character)));
            Dispatch(_input.FromKey(args, KeyboardKeyTransition.Up));
            if (shift) Dispatch(_input.FromKey(new BKeyEventArgs(0x10, control, false, alt), KeyboardKeyTransition.Up));
            Frame();
        }
    }

    /// <summary>Presses a key the way another system reports it: by name, with a number of its own.</summary>
    public void PressNamed(string name, int number, KeyboardModifierState modifiers = KeyboardModifierState.None, string text = "")
    {
        var header = new InputEventHeader(InputDeviceId.FromOpaqueValue("cells-stage"), new InputTimestamp(0, 1000, "cells-stage"), 1);
        void Send(KeyboardKeyTransition transition) =>
            Dispatch(UiInputEvent.FromKeyboardKey(new KeyboardKeyEvent(header, KeyboardKey.FromName(name), transition, modifiers, number, 0, 1, false, false)));
        Send(KeyboardKeyTransition.Down);
        foreach (char character in text)
            Dispatch(_input.FromText(new BTextInputEventArgs(character)));
        Send(KeyboardKeyTransition.Up);
        Frame();
    }

    /// <summary>Types characters. A line break alone is what the Enter key of an on-screen keyboard sends.</summary>
    public void Type(string text)
    {
        foreach (char character in text)
            Dispatch(_input.FromText(new BTextInputEventArgs(character)));
        Frame();
    }

    public void Click(BPoint point)
    {
        Move(point);
        Down(point);
        Up(point);
    }

    public void Click(UiElement element) => Click(Center(element.Bounds));

    public void DoubleClick(BPoint point)
    {
        Click(point);
        Click(point);
    }

    public void Move(BPoint point) => Dispatch(_input.FromPointerMove(new BPointerEventArgs(point, BMouseButtons.None, BMouseButtons.None)));

    public void Down(BPoint point, BMouseButtons button = BMouseButtons.Left)
    {
        Dispatch(_input.FromPointerButton(new BPointerEventArgs(point, button, button)));
        Frame();
    }

    public void Up(BPoint point, BMouseButtons button = BMouseButtons.Left)
    {
        Dispatch(_input.FromPointerButton(new BPointerEventArgs(point, BMouseButtons.None, button)));
        Frame();
    }

    public static BPoint Center(BRect bounds) => new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);

    /// <summary>The middle of a cell, in window coordinates.</summary>
    public BPoint CellPoint(string address)
    {
        var cell = CellsFixtures.Range(address).Start;
        return Center(View.CellControl.Grid.CellBounds(cell.Row, cell.Column));
    }

    private void Dispatch(UiInputEvent input) => App.Dispatch(input);

    public static int KeyCode(string name) => name switch
    {
        "Backspace" => 0x08, "Tab" => 0x09, "Enter" => 0x0D, "Escape" => 0x1B, "Space" => 0x20, "PageUp" => 0x21, "PageDown" => 0x22,
        "End" => 0x23, "Home" => 0x24, "Left" => 0x25, "Up" => 0x26, "Right" => 0x27, "Down" => 0x28, "Delete" => 0x2E,
        { Length: 1 } => char.ToUpperInvariant(name[0]),
        ['F', .. var number] when int.TryParse(number, out int f) => 0x6F + f,
        _ => throw new ArgumentException($"Unknown key '{name}'.", nameof(name)),
    };

    private static char? Character(int key) => key switch
    {
        0x08 => '\b', 0x09 => '\t', 0x0D => '\r', 0x1B => '\x1b', 0x20 => ' ',
        >= 'A' and <= 'Z' => (char)(key + 32),
        >= '0' and <= '9' => (char)key,
        _ => null,
    };

    /// <summary>Opens a menu with the mouse, walks to an item with the arrow keys and chooses it.</summary>
    public void Choose(string key, params string[] path)
    {
        var menu = View.Menu;
        int top = menu.Items.ToList().FindIndex(i => i.Text == path[0]);
        Assert.True(top >= 0, $"There is no menu {path[0]}.");
        Click(Center(menu.TopLevelBounds[top]));
        IList<UiMenuItem> level = menu.Items[top].Children;
        for (int depth = 1; depth < path.Length; depth++)
        {
            if (menu.SelectedPath.Count <= depth)
                Press("Down");
            for (int i = 0; i < level.Count && level[menu.SelectedPath[depth]].Text != path[depth]; i++)
                Press("Down");
            var item = level[menu.SelectedPath[depth]];
            Assert.Equal(path[depth], item.Text);
            Press(depth == path.Length - 1 ? key : "Enter");
            level = item.Children;
        }
    }

    /// <summary>What a screen reader is told about the focus: the name, and the value when the control has one.</summary>
    public (string? Name, string? Value) Focus
    {
        get
        {
            using var bridge = new WindowsAutomationBridge(0, Session, App.RootWindow);
            if (bridge.GetFocus() is not { } focus)
                return (null, null);
            string? value = focus is WindowsElementAutomationPeer peer && peer.GetPatternProvider(UiaNative.UiaValuePatternId) is IValueProvider provider
                ? provider.Value : null;
            return (focus.GetPropertyValue(UiaNative.UiaNamePropertyId) as string, value);
        }
    }

    /// <summary>Whether the focus is on the sheet or on the editor in the active cell.</summary>
    public bool IsFocusOnSheet => Session.FocusedElement == View.CellControl.Grid.KeyboardTarget;

    /// <summary>The question that has to be answered before work goes on.</summary>
    public StandardDialog? Question => Session.ModalElement as StandardDialog;
    public StandardFileDialog? FileDialog => Session.ModalElement as StandardFileDialog;
    public string[] Answers => Question is null ? [] : [.. Descendants(Question).OfType<StandardButton>().Select(b => b.Text)];

    /// <summary>Everything the question says, including its title.</summary>
    public string QuestionText => Question is null ? string.Empty
        : Question.Title + " " + string.Join(" ", Descendants(Question).OfType<Broiler.UI.Label.Standard.StandardLabel>().Select(l => l.Text));

    public void Answer(string text)
    {
        Assert.NotNull(Question);
        Frame();
        Click(Assert.Single(Descendants(Question).OfType<StandardButton>(), b => b.Text == text));
    }

    /// <summary>Goes to the folder of a file in the file dialog, names the file and accepts it.</summary>
    public void ChooseFile(string path)
    {
        Assert.NotNull(FileDialog);

        // The dialog only takes the last part of a typed path, so the folder has to be chosen.
        FileDialog.CurrentDirectory = Path.GetDirectoryName(path)!;
        FileDialog.FileName = Path.GetFileName(path);
        Assert.True(FileDialog.AcceptSelection(), "The file dialog did not accept " + path);
        Frame();
    }

    public void CancelFileDialog()
    {
        Assert.NotNull(FileDialog);
        Press("Escape");
        Assert.Null(FileDialog);
    }

    public static IEnumerable<UiElement> Descendants(UiElement element) =>
        element.Children.SelectMany(child => Descendants(child).Prepend(child));

    public static bool IsShown(UiElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e.Visibility != UiVisibility.Visible)
                return false;
        }

        return element.Bounds is { Width: > 0, Height: > 0 };
    }

    /// <summary>The control with the given accessible name.</summary>
    public T Find<T>(string name, UiElement? within = null) where T : UiElement =>
        Assert.Single(Descendants(within ?? App.RootWindow).OfType<T>(), e => e.AccessibleName == name);

    public StandardButton Button(string name, UiElement? within = null) => Find<StandardButton>(name, within);
    public StandardEdit Edit(string name, UiElement? within = null) => Find<StandardEdit>(name, within);

    /// <summary>Opens a list with the mouse and clicks one of its lines.</summary>
    public void Pick(StandardComboBox list, string text)
    {
        Click(list);
        int index = list.Items.ToList().FindIndex(i => i.Text == text);
        Assert.True(index >= 0, $"The list {list.AccessibleName} does not offer {text}.");
        var popup = list.OverlayBounds;
        Assert.False(popup.IsEmpty, $"The list {list.AccessibleName} did not open.");
        var line = new BRect(popup.X, popup.Y + index * list.ItemHeight, popup.Width, list.ItemHeight);
        Assert.True(line.Bottom <= Size.Height && line.Top >= 0, $"{text} is outside the window.");
        Click(Center(line));
        Assert.Equal(text, list.SelectedItem?.Text);
    }

    /// <summary>Opens the list that has the focus and chooses a line with the arrow keys.</summary>
    public void PickWithKeys(string text)
    {
        var list = Assert.IsType<StandardComboBox>(Session.FocusedElement);
        int index = list.Items.ToList().FindIndex(i => i.Text == text);
        Assert.True(index >= 0, $"The list {list.AccessibleName} does not offer {text}.");
        int steps = index - Math.Max(0, list.SelectedIndex);
        Press("Down");
        for (int i = 0; i < Math.Abs(steps); i++)
            Press(steps > 0 ? "Down" : "Up");
        Press("Enter");
        Assert.Equal(text, list.SelectedItem?.Text);
    }

    /// <summary>Presses Tab until the control with this accessible name has the focus.</summary>
    public void TabTo(string name, bool backwards = false)
    {
        for (int i = 0; i < 80; i++)
        {
            if (Session.FocusedElement?.AccessibleName?.StartsWith(name, StringComparison.Ordinal) == true)
                return;
            Press(backwards ? "Shift+Tab" : "Tab");
        }

        Assert.Fail($"Tab does not reach {name}.");
    }

    /// <summary>Leaves the sheet with F6 and goes on with Tab, the way to everything around it without a mouse.</summary>
    public void TabFromAreaTo(string name)
    {
        Press("F6");
        TabTo(name);
    }

    /// <summary>
    /// The controls of a panel whose pixels do not change when the control is hidden. Those are in the tree, but something
    /// else was drawn over them.
    /// </summary>
    public IReadOnlyList<string> FindUnpainted(IEnumerable<UiElement> controls)
    {
        List<string> unpainted = [];
        var focused = Session.FocusedElement; // it does not stay on a control that is hidden
        using var shown = Render();

        // Hiding a button can move the one next to it, so all places are noted before the first one is hidden.
        foreach (var (control, bounds) in controls.Select(c => (c, c.Bounds)).ToArray())
        {
            control.Visibility = UiVisibility.Hidden;
            using (var hidden = Render())
            {
                int changed = 0;
                for (int y = (int)bounds.Top; y < Math.Min(bounds.Bottom, Size.Height); y++)
                    for (int x = (int)bounds.Left; x < Math.Min(bounds.Right, Size.Width); x++)
                        changed += shown.GetPixel(x, y) != hidden.GetPixel(x, y) ? 1 : 0;
                if (changed < 10)
                    unpainted.Add($"{control.GetType().Name} {control.AccessibleName} at {bounds}");
            }

            control.Visibility = UiVisibility.Visible;
        }

        Frame();
        focused?.Focus();
        return unpainted;
    }

    /// <summary>The pixels a user would see.</summary>
    public BBitmap Render(double scale = 1) => Renderer.RenderToImage(Frame(), new BSurfaceDescriptor(Size, scale, BPixelFormat.Bgra8, false),
        new BFrameContext(CellsView.Canvas, 0, new BRenderOptions(Antialias: true, VSync: true, SubpixelText: false)));

    public void Dispose() => App.Dispose();
}
