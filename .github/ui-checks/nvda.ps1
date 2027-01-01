# Uses the program with the keyboard while NVDA runs, and prints what NVDA says after each step.
$ErrorActionPreference = 'Stop'
$out = (New-Item -ItemType Directory -Force 'artifacts/nvda').FullName
$log = "$out\nvda.log"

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

    public static string Front()
    {
        var text = new StringBuilder(200);
        GetWindowText(GetForegroundWindow(), text, 200);
        return text.ToString();
    }
}
'@

$script:position = 0
function Read-Log {
    $stream = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
    $stream.Position = $script:position
    $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8)
    $text = $reader.ReadToEnd()
    $script:position = $stream.Length
    $reader.Dispose()
    return $text
}

function Save-Picture([string]$name) {
    $size = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Size
    $picture = [Drawing.Bitmap]::new($size.Width, $size.Height)
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.CopyFromScreen(0, 0, 0, 0, $size)
    $picture.Save("$out\$name.png")
    $graphics.Dispose(); $picture.Dispose()
}

function Step([string]$what, [scriptblock]$action, [int]$wait = 1300) {
    & $action
    Start-Sleep -Milliseconds $wait
    $said = foreach ($line in [regex]::Matches((Read-Log), '(?m)^Speaking \[(.*)\]\s*$')) {
        $text = $line.Groups[1].Value -replace "LangChangeCommand \('[^']*'\)", ''
        $words = [regex]::Matches($text, "'((?:[^'\\]|\\.)*)'|""((?:[^""\\]|\\.)*)""") | ForEach-Object { $_.Groups[1].Value + $_.Groups[2].Value }
        if ($words) { $words -join ' ' }
    }
    Write-Host ("{0,-30} in [{1}]: {2}" -f $what, [Keyboard]::Front(), ($said -join ' | '))
}

# NVDA without sound and questions.
$installer = Get-ChildItem "$env:RUNNER_TEMP\nvda\nvda_*.exe" | Select-Object -First 1
$portable = "$env:RUNNER_TEMP\nvda-portable"
Write-Host "Screen reader: $($installer.Name), $([Environment]::OSVersion.VersionString), screen $([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Size)"
Start-Process $installer.FullName -ArgumentList '--create-portable-silent', "--portable-path=$portable"
for ($i = 0; $i -lt 120 -and -not ((Test-Path "$portable\nvda.exe") -and -not (Get-Process nvda* -ErrorAction SilentlyContinue)); $i++) { Start-Sleep 1 }
New-Item -ItemType Directory -Force "$portable\userConfig" | Out-Null
@'
[general]
	language = en
	showWelcomeDialogAtStartup = False
	saveConfigurationOnExit = False
	playStartAndExitSounds = False
[update]
	autoCheck = False
	startupNotification = False
	allowUsageStats = False
	askedAllowUsageStats = True
[speech]
	synth = silence
[braille]
	display = noBraille
'@ | Set-Content "$portable\userConfig\nvda.ini"
Start-Process "$portable\nvda.exe" -ArgumentList '--minimal', '--log-level=12', "--log-file=$log"
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep 1
    if ((Test-Path $log) -and (Read-Log) -match 'NVDA initialized') { break }
}

$program = Start-Process 'src\Broiler.Cells.Windows\bin\Release\net10.0-windows\Broiler.Cells.Windows.exe' -PassThru
Step 'Start' { } 5000
Save-Picture 'start'
Step 'Right' { [Keyboard]::Press('Right') }
Step 'Left' { [Keyboard]::Press('Left') }
Step 'Shift+Down' { [Keyboard]::Press('Shift+Down') }
Step 'Ctrl+F' { [Keyboard]::Press('Ctrl+F') }
Step 'Pens' { [Keyboard]::Type('Pens') }
Step 'Enter' { [Keyboard]::Press('Enter') }
Save-Picture 'find'
Step 'Escape' { [Keyboard]::Press('Escape') }
Step 'F6' { [Keyboard]::Press('F6') }
Step 'F6' { [Keyboard]::Press('F6') }
Step 'Enter' { [Keyboard]::Press('Enter') }
foreach ($menu in 1..5) { Step 'Right' { [Keyboard]::Press('Right') } 900 }
foreach ($entry in 1..7) { Step 'Down' { [Keyboard]::Press('Down') } 900 }
Save-Picture 'menu'
Step 'Enter' { [Keyboard]::Press('Enter') }
Step 'Enter without items' { [Keyboard]::Press('Enter') }
Save-Picture 'validation'
Step 'Tab' { [Keyboard]::Press('Tab') }
Step 'Shift+Tab' { [Keyboard]::Press('Shift+Tab') }
Step 'Shift+Tab' { [Keyboard]::Press('Shift+Tab') }
Step 'Down opens the list' { [Keyboard]::Press('Down') }
Step 'Down' { [Keyboard]::Press('Down') }
Step 'Escape' { [Keyboard]::Press('Escape') }
Step 'Escape' { [Keyboard]::Press('Escape') }
Step 'draft' { [Keyboard]::Type('draft') }
Step 'Alt+F4' { [Keyboard]::Press('Alt+F4') } 2000
Save-Picture 'question'
Step 'Tab' { [Keyboard]::Press('Tab') }
Step 'Tab' { [Keyboard]::Press('Tab') }
Step 'Enter on Cancel' { [Keyboard]::Press('Enter') }
Step 'Ctrl+Shift+S' { [Keyboard]::Press('Ctrl+Shift+S') } 2000
Save-Picture 'save-as'
foreach ($control in 1..9) { Step 'Tab' { [Keyboard]::Press('Tab') } 1000 }
Step 'Escape' { [Keyboard]::Press('Escape') }
Step 'Alt+F4' { [Keyboard]::Press('Alt+F4') } 1500
Step 'Tab' { [Keyboard]::Press('Tab') }
Step 'Enter on Discard' { [Keyboard]::Press('Enter') } 2500
$program.Refresh()
Write-Host "Ended: $($program.HasExited), exit code $(if ($program.HasExited) { $program.ExitCode })"
Get-Process nvda* -ErrorAction SilentlyContinue | Stop-Process

# The pictures as text, for readers who only have the log.
foreach ($file in Get-ChildItem $out -Filter *.png) {
    Write-Host "PICTURE $($file.Name)"
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 4000) { Write-Host ('DATA ' + $text.Substring($i, [Math]::Min(4000, $text.Length - $i))) }
}
