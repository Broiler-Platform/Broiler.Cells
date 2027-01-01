using Broiler.Input.Keyboard;
using Broiler.UI;
using Broiler.UI.Standard;

namespace Broiler.Cells.UI;

/// <summary>Reads keys the same way on every host, and moves the focus with Tab, which the toolkit leaves to the application.</summary>
internal static class CellsKeys
{
    public const int Backspace = 0x08, Tab = 0x09, Enter = 0x0D, Shift = 0x10, Escape = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22,
        End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Delete = 0x2E, Apps = 0x5D,
        F2 = 0x71, F3 = 0x72, F6 = 0x75, F9 = 0x78;

    /// <summary>
    /// Whether the event is about the given key. Windows reports most keys only by number, the other hosts by name.
    /// </summary>
    public static bool Is(UiInputEvent input, int nativeKeyCode, string name) =>
        input.NativeKeyCode == nativeKeyCode ||
        string.Equals(input.KeyName, name, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(input.KeyName, "VirtualKey:" + nativeKeyCode.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>
    /// Gives a key the number it has on Windows. The controls compare numbers, but Linux and Android send their own: there
    /// 13 is the equals sign or the digit 6 instead of Enter, and on Android the letter R has the number of Delete.
    /// </summary>
    public static UiInputEvent WithWindowsNumber(UiInputEvent input)
    {
        // Windows gives no names. A letter that is not Latin names a character of the keyboard layout, not the key, and a
        // browser adds the right number to it.
        if (input.Kind != UiInputEventKind.KeyboardKey || input.KeyTransition is not { } transition || input.KeyName is not { Length: > 0 } name
            || name == KeyboardKey.Unknown.Name || name.StartsWith("VirtualKey:", StringComparison.Ordinal) || !char.IsAscii(name[0]))
            return input;

        int number = WindowsNumber(name);
        return number == input.NativeKeyCode ? input : UiInputEvent.FromKeyboardKey(new KeyboardKeyEvent(input.Header, KeyboardKey.FromName(name),
            transition, input.KeyModifiers, number, ScanCode: 0, RepeatCount: 1, IsExtended: false, WasDown: false, Source: input.Source));
    }

    private static int WindowsNumber(string name)
    {
        foreach (string prefix in new[] { "Key", "Digit", "Arrow" })
        {
            if (name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal))
                name = name[prefix.Length..];
        }

        if (name.Length == 1)
            return char.IsAsciiLetterOrDigit(name[0]) ? char.ToUpperInvariant(name[0]) : 0;
        if (name[0] == 'F' && int.TryParse(name.AsSpan(1), out int function) && function is >= 1 and <= 24)
            return 0x6F + function;
        return name switch
        {
            "Backspace" => Backspace,
            "Tab" => Tab,
            "Enter" or "NumpadEnter" => Enter,
            "Shift" or "ShiftLeft" or "ShiftRight" => Shift,
            "Control" or "ControlLeft" or "ControlRight" => 0x11,
            "Alt" or "AltLeft" or "AltRight" => 0x12,
            "Escape" => Escape,
            "Space" => Space,
            "PageUp" => PageUp,
            "PageDown" => PageDown,
            "End" => End,
            "Home" => Home,
            "Left" => Left,
            "Up" => Up,
            "Right" => Right,
            "Down" => Down,
            "Insert" => 0x2D,
            "Delete" => Delete,
            "ContextMenu" => Apps,
            _ => 0,
        };
    }

    /// <summary>
    /// Whether a key went down. The release of a key never acts: a panel opened with Enter still receives that key's
    /// release, and must not take it as an answer.
    /// </summary>
    public static bool IsPress(UiInputEvent input) =>
        input.Kind == UiInputEventKind.KeyboardKey && input.KeyTransition == KeyboardKeyTransition.Down;

    public static bool HasShift(UiInputEvent input) => input.KeyModifiers.HasFlag(KeyboardModifierState.Shift);
    public static bool HasControl(UiInputEvent input) => input.KeyModifiers.HasFlag(KeyboardModifierState.Control);
    public static bool HasAlt(UiInputEvent input) => input.KeyModifiers.HasFlag(KeyboardModifierState.Alt);

    /// <summary>Moves the focus with Tab and Shift+Tab, within <paramref name="scope"/>.</summary>
    /// <returns>Whether the event was a Tab key.</returns>
    public static bool HandleTab(UiInputEvent input, UiElement scope)
    {
        if (!IsPress(input) || !Is(input, Tab, "Tab") || HasControl(input) || HasAlt(input) || scope.Session is not { } session)
            return false;

        new StandardFocusScope(session).MoveFocus(HasShift(input) ? -1 : 1, scope);
        return true;
    }

    /// <summary>
    /// Puts the focus on the first control of a dialog that did not choose one itself, so that the keyboard and a screen
    /// reader have a place to begin.
    /// </summary>
    public static void FocusFirst(UiElement dialog)
    {
        if (dialog.Session is { } session && (session.FocusedElement == dialog || !dialog.ContainsFocus()))
            new StandardFocusScope(session).MoveFocus(1, dialog);
    }

    /// <summary>Describes a container. An element of the toolkit does not say that it is enabled, and a screen reader then calls it unavailable.</summary>
    public static UiSemanticNode As(this UiSemanticNode node, UiSemanticRole role) =>
        node with { Role = role, State = node.State | UiSemanticState.Enabled };

    /// <summary>Whether the focus is on the element or on something in it.</summary>
    public static bool ContainsFocus(this UiElement element)
    {
        for (var focused = element.Session?.FocusedElement; focused is not null; focused = focused.Parent)
        {
            if (focused == element)
                return true;
        }

        return false;
    }
}
