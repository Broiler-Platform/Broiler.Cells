using Broiler.Cells.UI;
using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Broiler.Graphics;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Imaging;
using Broiler.Graphics.Rendering;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Resources;
using Broiler.Graphics.Windowing;
using Broiler.Graphics.Windows;
using Broiler.Hosting.Windows.Accessibility;
using Broiler.Input.Keyboard;
using Broiler.Native.Windows;
using Broiler.UI;
using Broiler.UI.Standard;

namespace Broiler.Cells.Windows;

/// <summary>
/// A second native window hosting a broken-out Cells dialog (Broiler.UI ADR 0025 and 0026). It is
/// a <see cref="Direct2DWindow"/> that does not own the thread's message loop — the main window's
/// loop services it, so closing a dialog does not quit Cells — and it exposes the neutral
/// <see cref="IUiHostWindow"/> and <see cref="IUiWindowChromeHost"/> contracts so a
/// <see cref="UiSession"/> can render into it, take its input, and drive its title bar.
/// </summary>
/// <remarks>
/// Created with <see cref="BWindowChrome.Owner"/>, so Windows draws no caption and the dialog keeps
/// the single title bar it already draws for itself.
///
/// Everything a host has to answer beyond the window — render lists, the clipboard, the caret,
/// image upload — is delegated to a <see cref="CellsUiHost"/> built over this window, so a dialog
/// behaves exactly as it did while it rendered inside the main window. In particular the clipboard
/// accessors are the main window's, which is what keeps Ctrl+V in a file dialog's name box talking
/// to the real Windows clipboard rather than to a private string.
/// </remarks>
[SupportedOSPlatform("windows7.0")]
internal sealed class CellsHostWindow : Direct2DWindow, IUiHostWindow, IUiWindowChromeHost,
    IUiWindowHost, IUiClipboardHost, IUiTextInputHost, IUiImageHost
{
    private const int DefaultWidth = 640, DefaultHeight = 420;

    private readonly CellsUiHost _host;
    private readonly Func<BWindow, UiHostWindowRequest, IUiHostWindow> _createDialogWindow;
    private readonly BWindow? _blocked;
    private readonly BWindow? _owner;
    private readonly BRect _placement;
    private UiSession? _session;
    private WindowsAutomationBridge? _automation;

#pragma warning disable CS0618
    private readonly StandardLegacyGraphicsInputAdapter _legacyInput = new("broiler-cells-dialog");
#pragma warning restore CS0618

    public CellsHostWindow(
        UiHostWindowRequest request,
        BWindow? owner,
        Func<BWindow, UiHostWindowRequest, IUiHostWindow> createDialogWindow,
        Func<string?>? getClipboardText,
        Action<string>? setClipboardText)
        : base(new BWindowOptions
        {
            Title = string.IsNullOrWhiteSpace(request.Title) ? "Broiler Cells" : request.Title,
            ClientWidth = ToClientExtent(request.Placement.Width, DefaultWidth),
            ClientHeight = ToClientExtent(request.Placement.Height, DefaultHeight),
            ClearColor = CellsView.Canvas,
            RenderOptions = new BRenderOptions(Antialias: true, VSync: true, SubpixelText: true),
            OwnsMessageLoop = false,
            Chrome = request.Chrome == UiHostWindowChrome.Owner ? BWindowChrome.Owner : BWindowChrome.System,
            Resizable = request.Resizable,

            // A modal dialog is owned by the window it blocks. Broiler.UI already refuses that
            // window's input, but refusing input does not keep the dialog in front of it: without
            // native ownership the user can raise the main window over a dialog it cannot respond
            // to, which reads as a hang. Ownership is what locks the z-order.
            Owner = request.IsModal ? owner : null,
        })
    {
        _createDialogWindow = createDialogWindow;
        _blocked = request.IsModal ? owner : null;
        _owner = owner;
        _placement = request.Placement;
        _host = new CellsUiHost(
            () => ClientSize,
            () => DpiScale,
            InvalidateIfAlive,
            static _ => { },
            getClipboardText,
            setClipboardText,
            getRenderer: () => Renderer);

        StateChanged += (_, _) => WindowStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // IUiHost - forwarded so this window answers exactly as the main window's host does.
    BSize IUiHost.ViewportSize => _host.ViewportSize;

    double IUiHost.Scale => _host.Scale;

    BRenderList IUiHost.CreateRenderList(int capacity) => _host.CreateRenderList(capacity);

    void IUiHost.Invalidate(UiInvalidation invalidation) => _host.Invalidate(invalidation);

    void IUiHost.Present(BRenderList renderList) => _host.Present(renderList);

    IUiHostWindow IUiWindowHost.CreateHostWindow(UiHostWindowRequest request) =>
        _createDialogWindow(this, request);

    // IUiHostWindow. SetTitle and CloseRequested come from BWindow, which already reports a
    // secondary window's WM_CLOSE as a request instead of destroying the window itself.
    public void Bind(UiSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));

        // For a screen reader, this window is as separate as it is for Windows. Without a bridge of its own, its title is
        // all there is to read.
        _automation = new WindowsAutomationBridge(RenderNativeHandle, session, session.Roots[0], () => DpiScale);
        InvalidateIfAlive();
    }

    protected override void OnCreated()
    {
        base.OnCreated();
        MoveToPlace();

        // Windows then leads clicks, Alt+Tab and the taskbar to the dialog. Otherwise the window behind it would take the
        // keyboard and do nothing with it.
        BlockOwner(true);
    }

    /// <summary>
    /// Goes to the place in the owner that the dialog asked for, or to the middle of it. A window is created for the scaling
    /// that Windows started with. The owner may have another one by now, on another monitor or after a change in the settings.
    /// </summary>
    private void MoveToPlace()
    {
        var origin = default(WindowNative.POINT);
        var monitor = new WindowNative.MONITORINFO { CbSize = (uint)Marshal.SizeOf<WindowNative.MONITORINFO>() };
        if (_owner is not { NativeHandle: not 0 } owner || !WindowNative.ClientToScreen(owner.NativeHandle, ref origin)
            || !WindowNative.GetMonitorInfo(WindowNative.MonitorFromWindow(owner.NativeHandle, WindowNative.MonitorDefaultToNearest), ref monitor))
            return;

        var place = _placement.IsEmpty
            ? new BRect((owner.ClientSize.Width - DefaultWidth) / 2, (owner.ClientSize.Height - DefaultHeight) / 2, DefaultWidth, DefaultHeight)
            : _placement;
        var (x, y, width, height) = FindPlace(place, origin.X, origin.Y, owner.DpiScale, monitor.RcWork);

        // On another monitor, the first call changes the scaling and with it the size. The second one corrects that.
        for (int i = 0; i < 2; i++)
            _ = WindowNative.SetWindowPos(NativeHandle, 0, x, y, width, height, WindowNative.SwpNoZOrder | WindowNative.SwpNoActivate);
    }

    /// <summary>Turns a place in the owner into pixels on the screen, and keeps it on the monitor as far as it fits.</summary>
    internal static (int X, int Y, int Width, int Height) FindPlace(BRect place, int originX, int originY, double scale, WindowNative.RECT monitor)
    {
        int width = (int)Math.Round(place.Width * scale), height = (int)Math.Round(place.Height * scale);
        int x = originX + (int)Math.Round(place.X * scale), y = originY + (int)Math.Round(place.Y * scale);
        return (Math.Max(monitor.Left, Math.Min(x, monitor.Right - width)), Math.Max(monitor.Top, Math.Min(y, monitor.Bottom - height)), width, height);
    }

    /// <summary>
    /// Enables the owner while the dialog still exists. Without an enabled window to go back to, Windows would activate
    /// another program.
    /// </summary>
    protected override void CloseCore()
    {
        BlockOwner(false);
        base.CloseCore();
    }

    private void BlockOwner(bool isBlocked)
    {
        if (_blocked is { IsDisposed: false, NativeHandle: not 0 } owner)
            _ = EnableWindow(owner.NativeHandle, !isBlocked);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnableWindow(nint window, [MarshalAs(UnmanagedType.Bool)] bool enable);

    public void Activate()
    {
        if (IsDisposed || NativeHandle == IntPtr.Zero)
            return;

        WindowNative.SetForegroundWindow(NativeHandle);
        InvalidateIfAlive();
    }

    // IUiWindowChromeHost
    public event EventHandler? WindowStateChanged;

    UiHostWindowChrome IUiWindowChromeHost.Chrome =>
        Options.Chrome == BWindowChrome.Owner ? UiHostWindowChrome.Owner : UiHostWindowChrome.System;

    bool IUiWindowChromeHost.IsResizable => Options.Resizable;

    UiHostWindowState IUiWindowChromeHost.WindowState => ToHostState(WindowState);

    void IUiWindowChromeHost.SetWindowState(UiHostWindowState state) => SetWindowState(state switch
    {
        UiHostWindowState.Minimized => BWindowState.Minimized,
        UiHostWindowState.Maximized => BWindowState.Maximized,
        _ => BWindowState.Normal,
    });

    void IUiWindowChromeHost.SetIcon(BPixelBuffer? icon) => SetIcon(icon);

    void IUiWindowChromeHost.RequestClose() => Close();

    void IUiWindowChromeHost.BeginMoveDrag() => BeginMoveDrag();

    void IUiWindowChromeHost.BeginResizeDrag(UiWindowEdge edge) => BeginResizeDrag(ToWindowEdge(edge));

    // IUiClipboardHost / IUiTextInputHost / IUiImageHost
    public bool TryGetText(out string text) => _host.TryGetText(out text);

    public void SetText(string text) => _host.SetText(text);

    public void PublishCaret(UiTextCaretInfo caret) => _host.PublishCaret(caret);

    public void ClearCaret(UiElement owner) => _host.ClearCaret(owner);

    public BImageHandle CreateImage(ReadOnlySpan<byte> encodedImage) => _host.CreateImage(encodedImage);

    public void ReleaseImage(BImageHandle image) => _host.ReleaseImage(image);

    protected override BRenderList? BuildRenderList(BSize clientSize) =>
        _session is { IsDisposed: false } session ? session.RenderFrame() : null;

    protected override void OnResized(BSize clientSize, double dpiScale) => InvalidateIfAlive();

    /// <summary>
    /// Windows gives the focus to the window itself, but only the surface inside it takes keys. Without this, the keyboard
    /// would do nothing in a dialog until someone clicks into it.
    /// </summary>
    protected override void OnNativeWindowMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        base.OnNativeWindowMessage(hwnd, message, wParam, lParam);
        if (hwnd == NativeHandle && message == WindowNative.WmSetFocus && RenderNativeHandle != 0)
            _ = WindowNative.SetFocus(RenderNativeHandle);
    }

    protected override void OnPointerDown(BPointerEventArgs e) => Dispatch(_legacyInput.FromPointerButton(e));

    protected override void OnPointerMove(BPointerEventArgs e) => Dispatch(_legacyInput.FromPointerMove(e));

    protected override void OnPointerUp(BPointerEventArgs e) => Dispatch(_legacyInput.FromPointerButton(e));

    protected override void OnMouseWheel(BMouseWheelEventArgs e) => Dispatch(_legacyInput.FromMouseWheel(e));

    protected override void OnKeyDown(BKeyEventArgs e) => Dispatch(_legacyInput.FromKey(e, KeyboardKeyTransition.Down));

    protected override void OnKeyUp(BKeyEventArgs e) => Dispatch(_legacyInput.FromKey(e, KeyboardKeyTransition.Up));

    protected override void OnTextInput(BTextInputEventArgs e) => Dispatch(_legacyInput.FromText(e));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _automation?.Dispose();

        // Destroy the native window when the framework disposes this host window.
        if (disposing && !IsDisposed)
            Close();

        if (disposing)
            _host.Dispose();

        base.Dispose(disposing);
    }

    private static UiHostWindowState ToHostState(BWindowState state) => state switch
    {
        BWindowState.Minimized => UiHostWindowState.Minimized,
        BWindowState.Maximized => UiHostWindowState.Maximized,
        _ => UiHostWindowState.Normal,
    };

    private static BWindowEdge ToWindowEdge(UiWindowEdge edge) => edge switch
    {
        UiWindowEdge.Left => BWindowEdge.Left,
        UiWindowEdge.Top => BWindowEdge.Top,
        UiWindowEdge.Right => BWindowEdge.Right,
        UiWindowEdge.Bottom => BWindowEdge.Bottom,
        UiWindowEdge.TopLeft => BWindowEdge.TopLeft,
        UiWindowEdge.TopRight => BWindowEdge.TopRight,
        UiWindowEdge.BottomLeft => BWindowEdge.BottomLeft,
        UiWindowEdge.BottomRight => BWindowEdge.BottomRight,
        _ => BWindowEdge.None,
    };

    /// <summary>
    /// Routes native input into the hosted session. Dispatching can close the dialog — its Cancel
    /// button, or the owner-drawn close button — which disposes the session *and* this window while
    /// the call is still on the stack, so nothing here may assume it is still alive once
    /// <see cref="UiSession.DispatchInput"/> returns.
    /// </summary>
    private void Dispatch(UiInputEvent input)
    {
        if (_session is null || _session.IsDisposed)
            return;

        if (_session.DispatchInput(input) || (!_session.IsDisposed && CellsView.MoveFocusInDialog(_session, input)))
            InvalidateIfAlive();
    }

    /// <summary>Repaints, unless this window is already gone. See <see cref="Dispatch"/>.</summary>
    private void InvalidateIfAlive()
    {
        if (!IsDisposed && NativeHandle != IntPtr.Zero)
            Invalidate();
    }

    private static int ToClientExtent(double requested, int fallback) =>
        requested > 1 ? (int)Math.Round(requested) : fallback;
}
