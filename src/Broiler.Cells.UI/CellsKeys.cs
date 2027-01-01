using Broiler.Input.Keyboard;
using Broiler.UI;
using Broiler.UI.Standard;

namespace Broiler.Cells.UI;

/// <summary>Reads keys the same way on every host, and moves the focus with Tab, which the toolkit leaves to the application.</summary>
internal static class CellsKeys
{
    public const int Backspace = 0x08, Tab = 0x09, Enter = 0x0D, Escape = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22,
        End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Delete = 0x2E, Apps = 0x5D,
        F2 = 0x71, F3 = 0x72, F6 = 0x75, F9 = 0x78;

    /// <summary>
    /// Whether the event is about the given key. Windows reports most keys only by number, the other hosts by name.
    /// </summary>
    public static bool Is(UiInputEvent input, int nativeKeyCode, string name) =>
        input.NativeKeyCode == nativeKeyCode ||
        string.Equals(input.KeyName, name, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(input.KeyName, "VirtualKey:" + nativeKeyCode.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Whether the event is a letter key, which has the code of its capital.</summary>
    public static bool IsLetter(UiInputEvent input, char letter) => Is(input, char.ToUpperInvariant(letter), letter.ToString());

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
