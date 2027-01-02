using Broiler.UI;
using Broiler.UI.Edit;

namespace Broiler.Cells.UI;

/// <summary>
/// A text box as an on-screen keyboard uses it. Such a keyboard composes a word letter by letter, and comes back to words
/// that are already there to correct them. A word in progress is ordinary text here, and only its place is remembered. So
/// it does not matter when, or whether, the keyboard says that it is done with it.
/// </summary>
/// <param name="box">The text box that has the focus.</param>
/// <param name="type">Types text at the cursor, in place of what is selected, like any other input.</param>
public sealed class ComposedText(UiEdit box, Action<string> type)
{
    public UiEdit Box { get; } = box;

    /// <summary>Where the word is that the keyboard still works on.</summary>
    public (int Start, int End)? Word { get; private set; }

    /// <summary>What is selected, or the position of the cursor twice.</summary>
    public (int Start, int End) Selection => Box.HasSelection ? (Box.SelectionStart, Box.SelectionEnd) : (Box.CaretIndex, Box.CaretIndex);

    /// <summary>Notes that the keyboard works on a word that is already there. This does not change the text.</summary>
    public void Mark(int start, int end) => Word = start >= 0 && start < end && end <= Box.Text.Length ? (start, end) : null;

    /// <summary>Puts a new version of the word in place of the last one.</summary>
    public void Compose(string text)
    {
        int start = Replace(text);
        Word = text.Length > 0 ? (start, start + text.Length) : null;
    }

    /// <summary>Puts the final version of the word in place of the last one.</summary>
    public void Commit(string text)
    {
        if (text == "\n")
            type(text); // Enter, which replaces nothing.
        else
            Replace(text);
        Word = null;
    }

    /// <summary>Leaves the word as it is.</summary>
    public void Finish() => Word = null;

    public void Select(int start, int end) => Box.SetSelection(Math.Min(start, end), Math.Abs(end - start));

    /// <summary>Deletes around the cursor, together with what is selected.</summary>
    public void Delete(int before, int after)
    {
        Word = null;
        var (start, end) = Selection;
        start = Math.Max(0, start - Math.Max(0, before));
        end = Math.Min(Box.Text.Length, end + Math.Max(0, after));
        Select(end, end);
        (Box as IUiTextEditor)?.DeleteSurroundingText(end - start, 0);
    }

    private int Replace(string text)
    {
        var (start, end) = Word ?? Selection;
        Select(start, end);
        if (text.Length > 0)
            type(text);
        else
            Delete(0, 0);
        return start;
    }
}
