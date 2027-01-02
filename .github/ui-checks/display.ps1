# Changes the scaling and the size of the running program, and takes pictures of it.
$ErrorActionPreference = 'Stop'
$out = (New-Item -ItemType Directory -Force 'artifacts/display').FullName
. "$PSScriptRoot/tools.ps1"

Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class Display
{
    [StructLayout(LayoutKind.Sequential)] struct Header { public int Type, Size; public uint AdapterLow; public int AdapterHigh; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct Scales { public Header Header; public int Least, Current, Most; }
    [StructLayout(LayoutKind.Sequential)] struct Scale { public Header Header; public int Steps; }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] path, ref uint modes, byte[] mode, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref Scales info);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref Scale info);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect area);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect area);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool paint);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    static readonly int[] Percent = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    static Header First(int type, int size)
    {
        uint paths, modes;
        Check(GetDisplayConfigBufferSizes(2, out paths, out modes));
        byte[] path = new byte[paths * 72], mode = new byte[modes * 64];
        Check(QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero));
        return new Header { Type = type, Size = size, AdapterLow = BitConverter.ToUInt32(path, 0), AdapterHigh = BitConverter.ToInt32(path, 4), Id = BitConverter.ToUInt32(path, 8) };
    }

    static void Check(int error) { if (error != 0) throw new Win32Exception(error); }

    // The steps count from the scaling that Windows recommends for the display.
    public static string SetScale(int percent)
    {
        var scales = new Scales { Header = First(-3, Marshal.SizeOf(typeof(Scales))) };
        Check(DisplayConfigGetDeviceInfo(ref scales));
        int recommended = -scales.Least, wanted = Array.IndexOf(Percent, percent) - recommended;
        string range = Percent[0] + " to " + Percent[recommended + scales.Most] + "%";
        if (wanted > scales.Most) return "not available, only " + range;
        var scale = new Scale { Header = First(-4, Marshal.SizeOf(typeof(Scale))), Steps = wanted };
        Check(DisplayConfigSetDeviceInfo(ref scale));
        return "set, possible are " + range;
    }

    public static string Describe(IntPtr window)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        Rect client, outer;
        GetClientRect(window, out client); GetWindowRect(window, out outer);
        uint dpi = GetDpiForWindow(window);
        return string.Format("{0} dpi, {1} x {2} pixels inside, {3:0} x {4:0} units, at {5},{6}", dpi, client.Right, client.Bottom, client.Right * 96.0 / dpi, client.Bottom * 96.0 / dpi, outer.Left, outer.Top);
    }

    // The window with a little of what is around it.
    public static int[] Area(IntPtr window)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        int[] screen = { 0, 0, GetSystemMetrics(0), GetSystemMetrics(1) };
        Rect outer;
        GetWindowRect(window, out outer);
        int left = Math.Max(0, outer.Left - 20), top = Math.Max(0, outer.Top - 20);
        return new[] { left, top, Math.Min(screen[2], outer.Right + 20) - left, Math.Min(screen[3], outer.Bottom + 20) - top };
    }

    public static void Resize(IntPtr window, int width, int height)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        Rect client, outer;
        GetClientRect(window, out client); GetWindowRect(window, out outer);
        MoveWindow(window, outer.Left, outer.Top, width + outer.Right - outer.Left - client.Right, height + outer.Bottom - outer.Top - client.Bottom, true);
    }

    public static void Show(IntPtr window, int command) { ShowWindow(window, command); }

    [StructLayout(LayoutKind.Sequential)] struct TitleBar
    {
        public int Size; public Rect Bar;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public int[] States;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public Rect[] Buttons;
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr GetTitleBar(IntPtr window, uint message, IntPtr zero, ref TitleBar bar);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr HitTest(IntPtr window, uint message, IntPtr zero, IntPtr point);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);

    // Clicks the close button like a hand does. The answer 20 means that Windows sees the button at this place.
    public static string ClickClose(IntPtr window)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        var bar = new TitleBar { Size = Marshal.SizeOf(typeof(TitleBar)), States = new int[6], Buttons = new Rect[6] };
        GetTitleBar(window, 0x033F, IntPtr.Zero, ref bar);
        int x = (bar.Buttons[5].Left + bar.Buttons[5].Right) / 2, y = (bar.Buttons[5].Top + bar.Buttons[5].Bottom) / 2;
        var hit = HitTest(window, 0x0084, IntPtr.Zero, new IntPtr((y << 16) | (x & 0xFFFF)));
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(300);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(60);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        return string.Format("at {0},{1}, which is part {2} of the window", x, y, hit);
    }
}
'@

function Look([string]$name, [int]$wait = 1500) {
    Start-Sleep -Milliseconds $wait
    Save-Picture $name ([Display]::Area($window))
    Write-Host ("{0,-22} in [{1}]: {2}" -f $name, [Keyboard]::Front(), [Display]::Describe($window))
}

powershell -NoProfile -Command 'Set-DisplayResolution -Width 1920 -Height 1080 -Force'
Start-Sleep 2
Write-Host "Screen: $([Keyboard]::Screen() -join ', ')"
$program = Start-Process 'src\Broiler.Cells.Windows\bin\Release\net10.0-windows\Broiler.Cells.Windows.exe' -PassThru
for ($i = 0; $i -lt 40 -and $program.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 250; $program.Refresh() }
$window = $program.MainWindowHandle
Look '100' 3000
foreach ($key in 'F6', 'F6', 'Enter', 'Right', 'Right', 'Right', 'Right', 'Right', 'Down', 'Down', 'Down', 'Down', 'Down', 'Down', 'Down', 'Enter', 'Enter') { [Keyboard]::Press($key) }
Look '100-panel'
foreach ($percent in 125, 150) {
    Write-Host "Scaling $percent%: $([Display]::SetScale($percent))"
    Look "$percent-panel" 4000
}
[Keyboard]::Press('Escape')
[Keyboard]::Type('draft')
[Keyboard]::Press('Alt+F4')
Look '150-question' 2500
[Keyboard]::Press('Escape')
[Keyboard]::Press('Ctrl+O')
Look '150-question-open' 2500
[Keyboard]::Press('Escape')
[Keyboard]::Press('Ctrl+Shift+S')
Look '150-save-as' 2500
[Keyboard]::Press('Escape')
[Keyboard]::Press('Alt+F4')
Write-Host "Scaling 100%: $([Display]::SetScale(100))"
Look '100-question' 4000
[Keyboard]::Press('Escape')
foreach ($width in 768, 740, 690, 640, 500) {
    [Display]::Resize($window, $width, 400)
    Look "width-$width"
}
[Display]::Resize($window, 1000, 200)
Look 'height-200'
[Display]::Show($window, 3)
Look 'maximized'
[Display]::Show($window, 6); Start-Sleep 1; [Display]::Show($window, 9)
Look 'restored'
[Display]::Resize($window, 1000, 400)
Write-Host "Click on the close button $([Display]::ClickClose($window))"
Look 'clicked-close' 2500
[Keyboard]::Press('Escape')
Look 'clicked-cancel'
Write-Host "Click on the close button $([Display]::ClickClose($window))"
Look 'clicked-again' 2500
[Keyboard]::Press('Tab'); [Keyboard]::Press('Enter')
Start-Sleep 3; $program.Refresh()
Write-Host "Ended after Discard: $($program.HasExited), exit code $(if ($program.HasExited) { $program.ExitCode })"
if (-not $program.HasExited) { $program.Kill() }
Write-Pictures
