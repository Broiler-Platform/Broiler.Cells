using Android.Content;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Broiler.Hosting.Android;
using Broiler.UI;
using Java.Lang;

namespace Broiler.Cells.Android;

/// <summary>
/// Connects the on-screen keyboard with the text box that has the focus. The view of the hosting package does this too, but
/// it keeps a word that is being composed or corrected apart from the text. When the keyboard only marked a word and then
/// confirmed it, the word was lost. Here such a word is ordinary text from the start, and only its place is remembered,
/// like in Android's own text boxes. This view has the focus for that, and draws nothing.
/// </summary>
internal sealed class CellsKeyboardView : View
{
    private readonly AndroidBroilerView _view;
    private UiElement? _textOwner;
    private Connection? _connection;
    private (int Start, int End, int WordStart, int WordEnd) _reported;

    public CellsKeyboardView(Context context, AndroidBroilerView view)
        : base(context)
    {
        _view = view;
        _view.Focusable = false;
        Focusable = true;
        FocusableInTouchMode = true;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            DefaultFocusHighlightEnabled = false;
    }

    /// <summary>Whether the window is gone. The keyboard still says goodbye to it after that.</summary>
    public bool IsClosed { get; set; }

    public override bool OnCheckIsTextEditor() => _textOwner is not null;

    public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs) => _connection =
        !IsClosed && _textOwner is not null && _view.OnCreateInputConnection(outAttrs) is { } editor ? new Connection(this, editor) : null;

    /// <summary>Shows the keyboard for the text box with this caret, tells it about a new position, or hides it.</summary>
    public void NotifyCaretChanged(UiTextCaretInfo? caret)
    {
        if (caret is null)
        {
            _textOwner = null;
            _view.NotifyCaretChanged(null);
            return;
        }

        if (Context?.GetSystemService(Context.InputMethodService) is not InputMethodManager keyboard)
            return;

        bool isNew = !ReferenceEquals(_textOwner, caret.Owner);
        if (isNew)
            _connection = null;
        var (wordStart, wordEnd) = _connection?.Word ?? (-1, -1);
        var now = (caret.SelectionStart, caret.SelectionStart + caret.SelectionLength, wordStart, wordEnd);
        if (isNew)
        {
            _textOwner = caret.Owner;
            RequestFocus();
            keyboard.RestartInput(this);
            keyboard.ShowSoftInput(this, ShowFlags.Implicit);
        }
        else if (_reported != now)
        {
            keyboard.UpdateSelection(this, now.Item1, now.Item2, wordStart, wordEnd);
        }

        _reported = now;
    }

    private sealed class Connection(CellsKeyboardView view, IInputConnection editor) : BaseInputConnection(view, true)
    {
        /// <summary>Where the word is that the keyboard still works on.</summary>
        public (int Start, int End)? Word { get; private set; }

        public override bool SetComposingRegion(int start, int end)
        {
            Word = end > start ? (start, end) : null;
            return !view.IsClosed;
        }

        public override bool SetComposingText(ICharSequence? text, int newCursorPosition)
        {
            if (view.IsClosed)
                return false;
            int start = Replace(text);
            Word = text?.Length() > 0 ? (start, start + text.Length()) : null;
            return true;
        }

        public override bool CommitText(ICharSequence? text, int newCursorPosition)
        {
            if (view.IsClosed)
                return false;
            if (text?.ToString() == "\n")
                editor.CommitText(text, newCursorPosition); // Enter, which does not replace anything.
            else
                Replace(text);
            Word = null;
            return true;
        }

        public override bool FinishComposingText()
        {
            Word = null;
            return !view.IsClosed;
        }

        /// <summary>Puts the text in place of the word, or of what is selected, and returns where it starts.</summary>
        private int Replace(ICharSequence? text)
        {
            if (Word is { } word)
                editor.SetSelection(word.Start, word.End);
            int selected = editor.GetSelectedTextFormatted(default)?.Length() ?? 0;
            int start = (editor.GetTextBeforeCursorFormatted(int.MaxValue, default)?.Length() ?? 0) - selected;
            if (text?.Length() > 0)
            {
                editor.CommitText(text, 1);
            }
            else if (selected > 0)
            {
                editor.SetSelection(start + selected, start + selected);
                editor.DeleteSurroundingText(selected, 0);
            }

            return start;
        }

        public override bool DeleteSurroundingText(int beforeLength, int afterLength)
        {
            Word = null;
            return !view.IsClosed && editor.DeleteSurroundingText(beforeLength, afterLength);
        }

        public override bool SetSelection(int start, int end) => !view.IsClosed && editor.SetSelection(start, end);
        public override bool PerformEditorAction(ImeAction editorAction) => !view.IsClosed && editor.PerformEditorAction(editorAction);
        public override ICharSequence? GetTextBeforeCursorFormatted(int length, GetTextFlags flags) => view.IsClosed ? null : editor.GetTextBeforeCursorFormatted(length, flags);
        public override ICharSequence? GetTextAfterCursorFormatted(int length, GetTextFlags flags) => view.IsClosed ? null : editor.GetTextAfterCursorFormatted(length, flags);
        public override ICharSequence? GetSelectedTextFormatted(GetTextFlags flags) => view.IsClosed ? null : editor.GetSelectedTextFormatted(flags);
    }
}
