using Broiler.UI;
using Broiler.UI.Button.Standard;

namespace Broiler.Cells.UI;

/// <summary>
/// Shows a message in full, however long it is, until the user closes it. Used for failures and for text that the
/// footer has to cut off.
/// </summary>
public class MessagePanel : CellsPanel
{
    public const double PanelWidth = 440;

    private readonly PanelText _message = new(CellsPalette.Title);
    private readonly StandardButton _action;
    private Action? _run;

    public MessagePanel() : this("Message")
    {
    }

    private protected MessagePanel(string title) : base(title, PanelWidth, labelWidth: 0)
    {
        _action = PanelControls.Button(string.Empty, string.Empty, () =>
        {
            var run = _run;
            Hide();
            run?.Invoke();
        });
        CloseButton = PanelControls.Button("OK", "Close this message (Enter or Esc)", Hide, "Close message", isPrimary: true);
        Rows.Add(null, new PanelItem(_message));
        AddAction(_action, 120);
        AddAction(CloseButton, 80, atEnd: true);
    }

    public event Action? Closed;

    public string Heading { get; private set; } = string.Empty;
    public string MessageText => _message.Text;
    public StandardButton CloseButton { get; }

    /// <summary>The button that offers a way out, or null when the message has none.</summary>
    public StandardButton? ActionButton => _action.Visibility == UiVisibility.Visible ? _action : null;

    private protected override UiElement InitialFocus => CloseButton;

    /// <param name="heading">What happened, in a few words.</param>
    /// <param name="message">The whole message.</param>
    /// <param name="action">A caption and what it does, to offer something more useful than closing.</param>
    public void Show(string heading, string message, (string Text, Action Run)? action = null)
    {
        Heading = heading;
        _message.Text = message;
        _run = action?.Run;
        _action.Text = action?.Text ?? string.Empty;
        _action.AccessibleName = _action.Text;
        _action.Visibility = action is null ? UiVisibility.Collapsed : UiVisibility.Visible;
        Open(null, heading);
        Session?.AnnounceStatus(this, $"{heading}. {message}");
    }

    private protected override object CaptureState() => string.Empty;
    private protected override void Submit() => Hide();
    private protected override void OnClosed() => Closed?.Invoke();
}
