using Android.Content;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Broiler.Hosting.Android;
using Broiler.UI;
using Java.Lang;

namespace Broiler.Cells.Android;

/// <summary>
/// Connects the on-screen keyboard with the text box that has the focus. The view of the hosting package can do that too,
/// but it selects a word that the keyboard marks for correction. The next letter then replaced the whole word, and Enter
/// deleted it. This view has the focus instead, draws nothing, and passes everything else on.
/// </summary>
internal sealed class CellsKeyboardView : View
{
    private readonly AndroidBroilerView _view;
    private UiElement? _textOwner;
    private (int Start, int End) _selection;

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

    /// <summary>Whether the window is gone. The keyboard still says goodbye after that, to an application that is no longer there.</summary>
    public bool IsClosed { get; set; }

    public override bool OnCheckIsTextEditor() => _textOwner is not null;

    public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs) =>
        !IsClosed && _textOwner is not null && _view.OnCreateInputConnection(outAttrs) is { } connection ? new Connection(this, connection) : null;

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

        var selection = (caret.SelectionStart, caret.SelectionStart + caret.SelectionLength);
        if (!ReferenceEquals(_textOwner, caret.Owner))
        {
            (_textOwner, _selection) = (caret.Owner, selection);
            RequestFocus();
            keyboard.RestartInput(this);
            keyboard.ShowSoftInput(this, ShowFlags.Implicit);
        }
        else if (_selection != selection)
        {
            _selection = selection;
            keyboard.UpdateSelection(this, selection.Item1, selection.Item2, -1, -1);
        }
    }

    private sealed class Connection(CellsKeyboardView view, IInputConnection target) : BaseInputConnection(view, true)
    {
        // A word that is already in the text and that the keyboard is about to replace.
        private (int Start, int End)? _word;

        private IInputConnection? Target => view.IsClosed ? null : target;

        public override bool SetComposingRegion(int start, int end)
        {
            _word = end > start ? (start, end) : null;
            return !view.IsClosed;
        }

        public override bool SetComposingText(ICharSequence? text, int newCursorPosition)
        {
            if (_word is { } word && text?.Length() is null or 0)
                return DeleteWord(word);
            SelectWord();
            return Target?.SetComposingText(text, newCursorPosition) ?? false;
        }

        public override bool CommitText(ICharSequence? text, int newCursorPosition)
        {
            if (_word is { } word && text?.Length() is null or 0)
                return DeleteWord(word);
            SelectWord();
            return Target?.CommitText(text, newCursorPosition) ?? false;
        }

        public override bool FinishComposingText()
        {
            _word = null; // It stays as it is.
            return Target?.FinishComposingText() ?? false;
        }

        private void SelectWord()
        {
            if (_word is { } word)
                Target?.SetSelection(word.Start, word.End);
            _word = null;
        }

        private bool DeleteWord((int Start, int End) word)
        {
            _word = null;
            Target?.SetSelection(word.End, word.End);
            return Target?.DeleteSurroundingText(word.End - word.Start, 0) ?? false;
        }

        public override bool DeleteSurroundingText(int beforeLength, int afterLength) => Target?.DeleteSurroundingText(beforeLength, afterLength) ?? false;
        public override bool SetSelection(int start, int end) => Target?.SetSelection(start, end) ?? false;
        public override bool PerformEditorAction(ImeAction editorAction) => Target?.PerformEditorAction(editorAction) ?? false;
        public override ICharSequence? GetTextBeforeCursorFormatted(int length, GetTextFlags flags) => Target?.GetTextBeforeCursorFormatted(length, flags);
        public override ICharSequence? GetTextAfterCursorFormatted(int length, GetTextFlags flags) => Target?.GetTextAfterCursorFormatted(length, flags);
        public override ICharSequence? GetSelectedTextFormatted(GetTextFlags flags) => Target?.GetSelectedTextFormatted(flags);
    }
}
