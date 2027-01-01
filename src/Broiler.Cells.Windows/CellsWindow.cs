using System.Runtime.InteropServices;
using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Graphics.Text;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Imaging;
using Broiler.Graphics.Rendering;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Resources;
using Broiler.Graphics.Windowing;
using Broiler.Graphics.Windows;
using Broiler.Hosting.Windows;
using Broiler.Hosting.Windows.Accessibility;
using Broiler.Hosting.Windows.Input;
using Broiler.Input;
using Broiler.Input.Keyboard;
using Broiler.Input.Mouse;
using Broiler.Native.Windows;
using Broiler.UI;
using Broiler.UI.Standard;
using Broiler.UI.Tooltip.Standard;
using Broiler.UI.Window;
using Broiler.UI.Window.Standard;

namespace Broiler.Cells.Windows;

internal sealed class CellsWindow : Direct2DWindow, IUiHost, IUiCursorHost, IUiImageHost, IUiWindowHost, IUiClipboardHost
{
    // The smallest size in which every panel can be used. It has to be below the size at the start: Windows enforces it on
    // the first resize and after minimizing.
    private const int MinClientWidth = 640, MinClientHeight = 300;

    private nint _activeCursorHandle;
    private readonly List<CellsHostWindow> _dialogWindows = [];
    private WindowsClipboard? _clipboard;
    private const int TooltipTickMilliseconds = 33;
    private readonly StandardTooltip _tooltip;
    private readonly StandardTooltipController _tooltips;
    private bool _isTicking;
    private readonly UiSession _session;
    private readonly CellsView _view;
    private readonly StandardWindow _rootWindow;
    private readonly StandardQueuedUiDispatcher _dispatcher;
    private WindowsInputBridge? _inputBridge;
    private CellsWindowCloseGuard? _closeGuard;
    private WindowsAutomationBridge? _automation;

    // Direct2DWindow still exposes the graphics input events. Keep this adapter at the host boundary.
#pragma warning disable CS0618
    private readonly StandardLegacyGraphicsInputAdapter _input = new("broiler-cells");
#pragma warning restore CS0618

    public CellsWindow() : base(new BWindowOptions
    {
        Title = "Broiler Cells",
        ClientWidth = 1000,
        ClientHeight = 400,
        ClearColor = CellsView.Canvas,
        RenderOptions = new BRenderOptions(Antialias: true, VSync: true, SubpixelText: true),
    })
    {
        _dispatcher = new StandardQueuedUiDispatcher(() => PostToUiThread(DrainDispatcher));
        _session = new StandardUiSessionBuilder().WithDispatcher(_dispatcher).Build(this);
        _view = new CellsView(CellsSample.Create());
        _rootWindow = new StandardWindow
        {
            Chrome = UiWindowChrome.None,
            BorderThickness = 0,
            Background = CellsView.Canvas,
        };
        _tooltip = new StandardTooltip
        {
            Font = new BFontStyle("Segoe UI", 12),
            Background = CellsPalette.MenuPopup,
            Foreground = CellsPalette.Title,
            BorderColor = CellsPalette.WindowBorder,
        };
        _tooltips = new StandardTooltipController(_tooltip);

        _rootWindow.AddChild(_view);
        _view.OwnerWindow = _rootWindow;
        _view.ViewportProvider = () => ClientSize;

        // The close button and Alt+F4 arrive here too, through the close guard, after unsaved work was dealt with. An answer
        // can run while the window is drawn, so the window goes away afterwards and not in the middle of that.
        _view.ExitRequested += (_, _) => PostToUiThread(Close);
        _view.TitleChanged += (_, newTitle) => SetTitle(newTitle);

        _session.AddRoot(_rootWindow);
        _rootWindow.OpenOwnedWindow(_tooltip, new BRect(0, 0, 1, 1));
        _tooltip.Deactivate();

        StandardThemeController.Apply(_session, CellsView.Theme);
        _view.CellControl.SelectCell(new CellPosition(1, 1));
        _view.CellControl.Grid.Focus();
    }

    /// <summary>What the window shows, for tests.</summary>
    internal CellsView View => _view;

    private void SetTicking(bool ticking)
    {
        if (ticking)
            StartAnimationTimer(TooltipTickMilliseconds);
        else
            StopAnimationTimer();
    }

    private void SyncTicking()
    {
        bool wanted = _tooltips.IsWaiting;
        if (wanted == _isTicking)
            return;

        _isTicking = wanted;
        SetTicking(wanted);
    }

    protected override void OnAnimationTick()
    {
        if (_tooltips.Tick())
            Invalidate();

        SyncTicking();
    }

    BSize IUiHost.ViewportSize => ClientSize;
    double IUiHost.Scale => DpiScale;
    BRenderList IUiHost.CreateRenderList(int capacity) => new(capacity);
    void IUiHost.Invalidate(UiInvalidation invalidation) => Invalidate();
    void IUiHost.Present(BRenderList renderList) { } // The native window presents BuildRenderList's result.

    public IUiHostWindow CreateHostWindow(UiHostWindowRequest request) => CreateDialogWindow(this, request);

    private IUiHostWindow CreateDialogWindow(BWindow owner, UiHostWindowRequest request)
    {
        var window = new CellsHostWindow(ToScreenPlacement(owner, request), owner, CreateDialogWindow,
            () => _clipboard is not null && _clipboard.TryGetText(out string text) ? text : null,
            text => _clipboard?.SetText(text));
        _dialogWindows.Add(window);
        window.Closed += (_, _) => _dialogWindows.Remove(window);
        window.Show();
        return window;
    }

    private static UiHostWindowRequest ToScreenPlacement(BWindow owner, UiHostWindowRequest request)
    {
        if (request.Placement.IsEmpty || owner.NativeHandle == 0)
            return request;
        var origin = default(WindowNative.POINT);
        if (!WindowNative.ClientToScreen(owner.NativeHandle, ref origin))
            return request;
        double scale = owner.DpiScale > 0 ? owner.DpiScale : 1;
        var placement = request.Placement;
        return request with
        {
            Placement = new BRect(origin.X / scale + placement.X, origin.Y / scale + placement.Y,
                placement.Width, placement.Height),
        };
    }

    bool IUiClipboardHost.TryGetText(out string text)
    {
        text = string.Empty;
        return _clipboard is not null && _clipboard.TryGetText(out text);
    }

    void IUiClipboardHost.SetText(string text) => _clipboard?.SetText(text);

    BImageHandle IUiImageHost.CreateImage(ReadOnlySpan<byte> encodedImage)
    {
        try
        {
            return Renderer?.CreateImage(encodedImage) ?? BImageHandle.Invalid;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return BImageHandle.Invalid;
        }
    }

    BImageHandle IUiImageHost.CreateImage(BPixelBuffer pixels)
    {
        try
        {
            return Renderer?.CreateImage(pixels) ?? BImageHandle.Invalid;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return BImageHandle.Invalid;
        }
    }

    void IUiImageHost.ReleaseImage(BImageHandle image)
    {
        if (image.IsValid)
            Renderer?.ReleaseImage(image);
    }

    protected override void OnCreated()
    {
        // The message can arrive while Windows still handles a click on the title bar. A question that opens in the middle
        // of that is not drawn until the next input, so it waits until the click is over.
        _closeGuard = new CellsWindowCloseGuard(NativeHandle, () => PostToUiThread(RequestClose), () => _view.HasUnsavedWork);
        _clipboard = new WindowsClipboard(NativeHandle);
        _inputBridge = new WindowsInputBridge(NativeHandle, RenderNativeHandle, _session,
            scaleProvider: () => DpiScale, invalidateAction: Invalidate);
        _automation = new WindowsAutomationBridge(RenderNativeHandle, _session, _rootWindow, () => DpiScale);
    }

    private void RequestClose()
    {
        // A question is shown next to this window, and a minimized window is nowhere on the screen.
        if (_view.HasUnsavedWork && WindowState == BWindowState.Minimized)
            SetWindowState(BWindowState.Normal);
        _view.ExitApplication();

        // The answer may have to come from the user, and the question is part of this window.
        if (!IsDisposed && NativeHandle != IntPtr.Zero)
            Invalidate();
    }

    protected override BRenderList? BuildRenderList(BSize clientSize)
    {
        DrainDispatcher();
        return _session.RenderFrame();
    }

    /// <summary>
    /// Runs the work other threads posted back to the UI. A callback that throws is logged
    /// rather than taking the window down, which is how Direct2DWindow treats callbacks
    /// posted to it.
    /// </summary>
    private void DrainDispatcher()
    {
        try
        {
            _dispatcher.Drain();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    protected override void OnResized(BSize clientSize, double dpiScale) => Invalidate();
    protected override void OnPointerDown(BPointerEventArgs e) => DispatchPointerButton(e);
    protected override void OnPointerUp(BPointerEventArgs e) => DispatchPointerButton(e);
    protected override void OnPointerMove(BPointerEventArgs e) => Dispatch(_input.FromPointerMove(e));
    protected override void OnMouseWheel(BMouseWheelEventArgs e) => Dispatch(_input.FromMouseWheel(e));
    protected override void OnTextInput(BTextInputEventArgs e) => Dispatch(_input.FromText(e));
    protected override void OnKeyDown(BKeyEventArgs e) => Dispatch(_input.FromKey(e, KeyboardKeyTransition.Down));
    protected override void OnKeyUp(BKeyEventArgs e) => Dispatch(_input.FromKey(e, KeyboardKeyTransition.Up));

    private void DispatchPointerButton(BPointerEventArgs e)
    {
        // The legacy graphics adapter drops pointer modifiers. Read the state of
        // the current Windows message so Ctrl/Shift header selection reaches the grid.
        var input = _input.FromPointerButton(e);
        InputModifiers modifiers = InputModifiers.None;
        if (WindowNative.GetKeyState(0x11) < 0)
            modifiers |= InputModifiers.Control;
        if (WindowNative.GetKeyState(0x10) < 0)
            modifiers |= InputModifiers.Shift;
        if (WindowNative.GetKeyState(0x12) < 0)
            modifiers |= InputModifiers.Alt;

        MouseButtons buttons = MouseButtons.None;
        if (e.Buttons.HasFlag(BMouseButtons.Left)) buttons |= MouseButtons.Left;
        if (e.Buttons.HasFlag(BMouseButtons.Right)) buttons |= MouseButtons.Right;
        if (e.Buttons.HasFlag(BMouseButtons.Middle)) buttons |= MouseButtons.Middle;
        Dispatch(UiInputEvent.FromMouseButton(new MouseButtonEvent(input.Header,
            InputPoint.ClientDeviceIndependentPixels(e.Position.X, e.Position.Y), buttons,
            input.MouseButton, input.MouseButtonTransition!.Value, InputEventSource.Synthetic, modifiers)));
    }

    private void Dispatch(UiInputEvent input)
    {
        bool handled = _session.DispatchInput(input) || CellsView.MoveFocusInDialog(_session, input);
        bool changed = input.Kind == UiInputEventKind.PointerMove
            ? _tooltips.PointerMoved(input.Position)
            : _tooltips.Dismiss();

        SyncTicking();
        if (handled || changed)
            Invalidate();
    }

    public void SetCursor(UiCursorShape shape)
    {
        nint cursor = shape switch
        {
            UiCursorShape.ResizeHorizontal => WindowNative.LoadCursor(0, 32644),
            UiCursorShape.ResizeVertical => WindowNative.LoadCursor(0, 32645),
            UiCursorShape.Hand => WindowNative.LoadCursor(0, 32649),
            UiCursorShape.Text => WindowNative.LoadCursor(0, 32513),
            UiCursorShape.Wait => WindowNative.LoadCursor(0, 32514),
            _ => WindowNative.LoadCursor(0, 32512),
        };
        _activeCursorHandle = cursor;
        WindowNative.SetCursor(cursor);
    }

    protected override void OnNativeWindowMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (message == 0x0020 /* WM_SETCURSOR */ && _activeCursorHandle != 0)
        {
            WindowNative.SetCursor(_activeCursorHandle);
        }

        base.OnNativeWindowMessage(hwnd, message, wParam, lParam);
        if (hwnd == NativeHandle)
        {
            WindowsWindowSizing.OnMessage(hwnd, message, lParam, DpiScale, MinClientWidth, MinClientHeight);
            _inputBridge?.OnTopLevelMessage(message, wParam, lParam);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var window in Enumerable.Reverse(_dialogWindows.ToArray()))
                window.Dispose();
            _dialogWindows.Clear();
            _closeGuard?.Dispose();
            _automation?.Dispose();
            _inputBridge?.Dispose();
            _session.Dispose();
        }
        base.Dispose(disposing);
    }
}
