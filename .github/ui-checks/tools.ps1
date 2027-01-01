# What the checks on Windows share: a keyboard, and pictures of the screen in the folder $out.
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class Keyboard
{
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint kind);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char character);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int length);

    static readonly Dictionary<string, byte> Names = new Dictionary<string, byte>
    {
        { "Enter", 13 }, { "Tab", 9 }, { "Escape", 27 }, { "Space", 32 }, { "Ctrl", 17 }, { "Shift", 16 }, { "Alt", 18 },
        { "Left", 37 }, { "Up", 38 }, { "Right", 39 }, { "Down", 40 }, { "F2", 113 }, { "F4", 115 }, { "F6", 117 },
    };

    static void Send(byte key, bool down)
    {
        uint extended = key >= 33 && key <= 46 ? 1u : 0u; // Otherwise the arrow keys are those of the number pad.
        keybd_event(key, (byte)MapVirtualKey(key, 0), extended | (down ? 0u : 2u), UIntPtr.Zero);
        Thread.Sleep(25);
    }

    public static void Press(string gesture)
    {
        string[] parts = gesture.Split('+');
        byte[] keys = Array.ConvertAll(parts, p => Names.ContainsKey(p) ? Names[p] : (byte)char.ToUpperInvariant(p[0]));
        foreach (byte key in keys) Send(key, true);
        Array.Reverse(keys);
        foreach (byte key in keys) Send(key, false);
        Thread.Sleep(120);
    }

    public static void Type(string text)
    {
        foreach (char character in text)
        {
            short key = VkKeyScan(character);
            if ((key & 0x100) != 0) Send(16, true);
            Send((byte)key, true);
            Send((byte)key, false);
            if ((key & 0x100) != 0) Send(16, false);
        }
    }

    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    // In real pixels, whatever the scaling is.
    public static int[] Screen()
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        return new[] { 0, 0, GetSystemMetrics(0), GetSystemMetrics(1) };
    }

    public static string Front()
    {
        var text = new StringBuilder(200);
        GetWindowText(GetForegroundWindow(), text, 200);
        return text.ToString();
    }
}
'@

# Takes a picture of an area (left, top, width, height), or of the whole screen.
function Save-Picture([string]$name, [int[]]$area = [Keyboard]::Screen()) {
    $picture = [Drawing.Bitmap]::new($area[2], $area[3])
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.CopyFromScreen($area[0], $area[1], 0, 0, $picture.Size)
    $picture.Save("$out\$name.png")
    $graphics.Dispose(); $picture.Dispose()
}

function Write-Pictures {
    # As text, for readers who only have the log.
    foreach ($file in Get-ChildItem $out -Filter *.png) {
        Write-Host "PICTURE $($file.Name)"
        $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
        for ($i = 0; $i -lt $text.Length; $i += 4000) { Write-Host ('DATA ' + $text.Substring($i, [Math]::Min(4000, $text.Length - $i))) }
    }
}
