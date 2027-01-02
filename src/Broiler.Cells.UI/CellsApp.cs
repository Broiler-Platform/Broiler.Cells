using System;
using Broiler.Cells.Controls;
using Broiler.Cells.Core;
using Broiler.Graphics;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Text;
using Broiler.Input;
using Broiler.Input.Keyboard;
using Broiler.Input.Text;
using Broiler.UI;
using Broiler.UI.Standard;
using Broiler.UI.Toolbar.Standard;
using Broiler.UI.Tooltip.Standard;
using Broiler.UI.Window;
using Broiler.UI.Window.Standard;

namespace Broiler.Cells.UI;

/// <summary>
/// The top-level application coordinating UI session, window, menu, toolbar,
/// edit line, and grid for Broiler Cells across all platforms.
/// </summary>
public sealed class CellsApp : IDisposable
{
    private const string ApplicationName = "Broiler Cells";

    private readonly CellsUiHost _host;
    private readonly UiSession _session;
    private readonly StandardWindow _rootWindow;
    private readonly StandardTooltip _tooltip;
    private readonly StandardTooltipController _tooltips;
    private readonly CellsView _view;
    private readonly Action _requestClose;
    private readonly Action<string>? _setWindowTitle;
    private readonly Action<bool>? _setTicking;
    private readonly bool _compactMode;
    private bool _isTicking;

    public CellsApp(
        CellsUiHost host,
        Action requestClose,
        SheetModel? initialSheet = null,
        bool compactMode = false,
        Action<string>? setWindowTitle = null,
        Action<Uri>? openUrl = null,
        Action<string>? fileAction = null,
        Action<string>? webAction = null,
        Action<bool>? setTicking = null,
        IUiPrintHost? printHost = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _requestClose = requestClose ?? throw new ArgumentNullException(nameof(requestClose));
        _setWindowTitle = setWindowTitle;
        _setTicking = setTicking;
        _compactMode = compactMode;

        _session = new StandardUiSessionBuilder()
            .WithDispatcher(new ImmediateUiDispatcher())
            .Build(_host);

        SheetModel sheet = initialSheet ?? CellsSample.Create();
        _view = new CellsView(sheet, compactMode: _compactMode, fileAction: fileAction, webAction: webAction, printHost: printHost ?? (host as IUiPrintHost))
        {
            OpenUrl = openUrl,
            ViewportProvider = () => _host.ViewportSize,
        };

        _rootWindow = new StandardWindow
        {
            Title = ApplicationName,
            Background = CellsPalette.Canvas,
            BorderThickness = 0,
            Chrome = UiWindowChrome.None,
        };

        _tooltip = new StandardTooltip
        {
            Font = new BFontStyle("Segoe UI", 12),
            Background = CellsPalette.MenuPopup,
            Foreground = CellsPalette.Title,
            BorderColor = CellsPalette.WindowBorder,
        };
        _tooltips = new StandardTooltipController(_tooltip);

        _view.OwnerWindow = _rootWindow;
        _view.ExitRequested += (_, _) => _requestClose();
        _view.TitleChanged += (_, title) => _setWindowTitle?.Invoke(title);

        _rootWindow.AddChild(_view);
        _session.AddRoot(_rootWindow);
        _rootWindow.OpenOwnedWindow(_tooltip, new BRect(0, 0, 1, 1));
        _tooltip.Deactivate();

        StandardThemeController.Apply(_session, CellsView.Theme);

        // Typing works from the start, without a click first.
        _view.CellControl.Grid.Focus();
    }

    private bool _isEnterDown;
    private long _typed;

    public UiSession Session => _session;
    public CellsView View => _view;
    public StandardWindow RootWindow => _rootWindow;
    public StandardToolbar Toolbar => _view.Toolbar;
    public CellEditLine CellEditLine => _view.CellEditLine;
    public CellControl CellControl => _view.CellControl;
    public string WindowTitle => _view.WindowTitle;

    public BRenderList RenderFrame() => _session.RenderFrame();

    /// <summary>
    /// Ends the application after unsaved work was dealt with. Hosts call this for every way to close their window.
    /// </summary>
    public void RequestClose() => _view.ExitApplication();

    /// <summary>What the back button of a device does: closes what is in front, and only then the application.</summary>
    public void GoBack()
    {
        if (!_view.CloseFront())
            RequestClose();
    }

    public bool Dispatch(UiInputEvent input)
    {
        input = CellsKeys.WithWindowsNumber(input);
        if (input.Kind == UiInputEventKind.KeyboardKey && CellsKeys.Is(input, CellsKeys.Enter, "Enter"))
            _isEnterDown = CellsKeys.IsPress(input);
        else if (input is { Kind: UiInputEventKind.TextInput, Text: "\n" })
            return _isEnterDown ? Dispatch(EnterText(input)) : PressEnter(input);

        bool handled = _session.DispatchInput(input) || CellsView.MoveFocusInDialog(_session, input);
        UpdateTooltip(input);
        return handled;
    }

    /// <summary>Types text that no key produced, such as a word from an on-screen keyboard.</summary>
    public void Type(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        var header = new InputEventHeader(InputDeviceId.FromOpaqueValue("cells-text"), new InputTimestamp(++_typed, TimeSpan.TicksPerSecond, "text"), _typed);
        Dispatch(UiInputEvent.FromTextInput(new TextInputEvent(header, text, InputEventSource.Synthetic)));
    }

    /// <summary>
    /// Presses the key for a line break that came without one, which is how the on-screen keyboard of a phone sends Enter.
    /// </summary>
    private bool PressEnter(UiInputEvent text)
    {
        UiInputEvent Key(KeyboardKeyTransition transition) => UiInputEvent.FromKeyboardKey(new KeyboardKeyEvent(text.Header, KeyboardKey.FromName("Enter"),
            transition, KeyboardModifierState.None, CellsKeys.Enter, ScanCode: 0, RepeatCount: 1, IsExtended: false, WasDown: false, Source: text.Source));

        bool handled = Dispatch(Key(KeyboardKeyTransition.Down));
        handled |= Dispatch(text);
        return Dispatch(Key(KeyboardKeyTransition.Up)) || handled;
    }

    /// <summary>The character that Windows adds to the Enter key, and that the controls therefore expect.</summary>
    private static UiInputEvent EnterText(UiInputEvent text) => UiInputEvent.FromTextInput(new TextInputEvent(text.Header, "\r", text.Source));

    public void AnimationTick()
    {
        if (_tooltips.Tick())
            _host.RequestInvalidate();

        SyncTicking();
    }

    public bool WantsTick => _tooltips.IsWaiting;

    private void UpdateTooltip(UiInputEvent input)
    {
        bool changed = input.Kind == UiInputEventKind.PointerMove
            ? _tooltips.PointerMoved(input.Position)
            : _tooltips.Dismiss();

        SyncTicking();
        if (changed)
            _host.RequestInvalidate();
    }

    private void SyncTicking()
    {
        bool wanted = _tooltips.IsWaiting;
        if (wanted == _isTicking)
            return;

        _isTicking = wanted;
        _setTicking?.Invoke(wanted);
    }

    public void Dispose()
    {
        _session.Dispose();
        _host.Dispose();
    }
}
