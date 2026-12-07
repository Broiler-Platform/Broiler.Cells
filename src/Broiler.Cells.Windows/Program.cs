using System.Runtime.InteropServices;
using Broiler.Graphics.Imaging;
using Broiler.Media;
using Broiler.Media.Image.Managed;
using Broiler.Native.Windows;

namespace Broiler.Cells.Windows;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        _ = WindowNative.SetProcessDpiAwarenessContext(new nint(-4));
        BImageCodecs.Use(new MediaCodecCatalog(ManagedImageCodecs.CreateCodecs()));
        try
        {
            using var window = new CellsWindow();
            return window.Run();
        }
        catch (Exception error)
        {
            _ = WindowNative.MessageBox(0, error.ToString(), "Broiler Cells", 0x10);
            return 1;
        }
    }
}
