using System.ComponentModel;
using System.Runtime.InteropServices;
using Broiler.Native.Windows;

namespace Broiler.Cells.Windows;

/// <summary>
/// Turns the close button, Alt+F4 and the system menu into a question. <c>Direct2DWindow</c> destroys its window when
/// WM_CLOSE arrives and offers no way to cancel, so this answers the message before the window sees it. The application
/// destroys the window itself once unsaved work is dealt with.
/// </summary>
internal sealed class CellsWindowCloseGuard : IDisposable
{
    private const uint Close = 0x0010;
    private const uint NonClientDestroy = 0x0082;
    private const nuint Id = 1;

    private readonly Action _requestClose;
    private readonly WindowNative.SubclassProc _callback;
    private IntPtr _window;

    public CellsWindowCloseGuard(IntPtr window, Action requestClose)
    {
        _window = window;
        _requestClose = requestClose;

        // Windows keeps the pointer, so the delegate has to live as long as the window.
        _callback = HandleMessage;
        if (!WindowNative.SetWindowSubclass(window, _callback, Id, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public void Dispose()
    {
        if (_window == IntPtr.Zero)
            return;
        WindowNative.RemoveWindowSubclass(_window, _callback, Id);
        _window = IntPtr.Zero;
    }

    private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, nuint subclassId, nuint referenceData)
    {
        if (message == Close)
        {
            _requestClose();
            return IntPtr.Zero;
        }

        if (message == NonClientDestroy)
            Dispose();
        return WindowNative.DefSubclassProc(window, message, wParam, lParam);
    }
}
