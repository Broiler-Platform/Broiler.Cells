using Android.Content;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Broiler.Cells.UI;
using Broiler.Hosting.Android;
using Broiler.UI;
using Broiler.UI.Edit;
using Java.Lang;

namespace Broiler.Cells.Android;

/// <summary>
/// Connects the on-screen keyboard with the text box that has the focus. The view of the hosting package does this too, but
/// it reports a wrong cursor position, and it loses a word that the keyboard only marked and then confirmed. So this view
/// has the focus instead. It draws nothing, and <see cref="ComposedText"/> does the work.
/// </summary>
internal sealed class CellsKeyboardView : View
{
    private readonly AndroidBroilerView _view;
    private readonly System.Action<string> _type;
    private ComposedText? _text;
    private (int Start, int End, int WordStart, int WordEnd) _reported;
    private int _accent;

    public CellsKeyboardView(Context context, AndroidBroilerView view, System.Action<string> type)
        : base(context)
    {
        _view = view;
        _type = type;
        _view.Focusable = false;
        Focusable = true;
        FocusableInTouchMode = true;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            DefaultFocusHighlightEnabled = false;
    }

    /// <summary>Forgets the text box when the window is gone. The keyboard still says goodbye to it after that.</summary>
    public void Close() => _text = null;

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        RequestFocus();
    }

    /// <summary>
    /// Without a text box, the keys of an attached keyboard belong to the application. Otherwise the on-screen keyboard sees
    /// them first, can open itself, and keeps letters and Enter for a text box that is not there.
    /// </summary>
    public override bool OnKeyPreIme(Keycode keyCode, KeyEvent? e) =>
        (_text is null && e is not null && Press(e)) || base.OnKeyPreIme(keyCode, e);

    /// <summary>Hands a key to the application. An accent that is typed before its letter waits for it.</summary>
    public bool Press(KeyEvent key)
    {
        int character = key.Action == KeyEventActions.Down ? key.UnicodeChar : 0;
        int plain = character & KeyCharacterMap.CombiningAccentMask;
        if (_accent != 0 && plain != 0)
        {
            int combined = KeyCharacterMap.GetDeadChar(_accent, plain);
            _accent = 0;
            if (combined != 0)
            {
                _type(char.ConvertFromUtf32(combined));
                return true;
            }
        }

        if ((character & KeyCharacterMap.CombiningAccent) == 0)
            return _view.ProcessKeyEvent(key);
        _accent = plain;
        return true;
    }

    public override bool OnCheckIsTextEditor() => _text is not null;

    public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs)
    {
        if (_text is not { } text || outAttrs is null)
            return null;
        outAttrs.InputType = InputTypes.ClassText | InputTypes.TextFlagCapSentences | InputTypes.TextFlagMultiLine;
        outAttrs.ImeOptions = ImeFlags.NoExtractUi;
        (outAttrs.InitialSelStart, outAttrs.InitialSelEnd) = text.Selection;
        return new Connection(this, text);
    }

    /// <summary>Shows the keyboard for the text box with this cursor, tells it about a new position, or hides it.</summary>
    public void NotifyCaretChanged(UiTextCaretInfo? caret)
    {
        if (caret?.Owner is not UiEdit box || Context?.GetSystemService(Context.InputMethodService) is not InputMethodManager keyboard)
        {
            _text = null;
            _view.NotifyCaretChanged(null);
            return;
        }

        if (_text?.Box != box)
        {
            _text = new ComposedText(box, _type);
            _reported = (_text.Selection.Start, _text.Selection.End, -1, -1);
            RequestFocus();
            keyboard.RestartInput(this);
            keyboard.ShowSoftInput(this, ShowFlags.Implicit);
            return;
        }

        var (wordStart, wordEnd) = _text.Word ?? (-1, -1);
        var now = (_text.Selection.Start, _text.Selection.End, wordStart, wordEnd);
        if (_reported == now)
            return;
        _reported = now;
        keyboard.UpdateSelection(this, now.Start, now.End, wordStart, wordEnd);
    }

    private sealed class Connection(CellsKeyboardView view, ComposedText text) : BaseInputConnection(view, true)
    {
        private bool Do(System.Action<ComposedText> action)
        {
            // The text box can be gone, or another one can have the focus by now.
            if (view._text != text)
                return false;
            action(text);
            view._view.InvalidateFrame();
            return true;
        }

        public override bool SetComposingRegion(int start, int end) => Do(t => t.Mark(start, end));
        public override bool SetComposingText(ICharSequence? word, int newCursorPosition) => Do(t => t.Compose(word?.ToString() ?? string.Empty));
        public override bool CommitText(ICharSequence? word, int newCursorPosition) => Do(t => t.Commit(word?.ToString() ?? string.Empty));
        public override bool FinishComposingText() => Do(t => t.Finish());
        public override bool DeleteSurroundingText(int beforeLength, int afterLength) => Do(t => t.Delete(beforeLength, afterLength));
        public override bool SetSelection(int start, int end) => Do(t => t.Select(start, end));
        public override bool PerformEditorAction(ImeAction editorAction) => Do(t => t.Commit("\n"));

        // Android 14 and later. Without this, the text would only change in a copy that nobody sees.
        public override bool ReplaceText(int start, int end, ICharSequence word, int newCursorPosition, TextAttribute? textAttribute) => Do(t =>
        {
            t.Finish();
            t.Select(start, end);
            t.Commit(word.ToString());
        });

        private string Text => text.Box.Text;
        public override ICharSequence? GetTextBeforeCursorFormatted(int length, GetTextFlags flags) =>
            new String(Text[System.Math.Max(0, text.Selection.Start - System.Math.Max(0, length))..text.Selection.Start]);
        public override ICharSequence? GetTextAfterCursorFormatted(int length, GetTextFlags flags) =>
            new String(Text[text.Selection.End..(text.Selection.End + System.Math.Clamp(length, 0, Text.Length - text.Selection.End))]);
        public override ICharSequence? GetSelectedTextFormatted(GetTextFlags flags) =>
            text.Box.HasSelection ? new String(Text[text.Selection.Start..text.Selection.End]) : null;
        public override CapitalizationMode GetCursorCapsMode(CapitalizationMode reqModes) => TextUtils.GetCapsMode(Text, text.Selection.Start, reqModes);
    }
}
