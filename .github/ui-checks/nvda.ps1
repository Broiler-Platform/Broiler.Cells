# Uses the program with the keyboard while NVDA runs, and prints what NVDA says after each step.
$ErrorActionPreference = 'Stop'
$out = (New-Item -ItemType Directory -Force 'artifacts/nvda').FullName
$log = "$out\nvda.log"

. "$PSScriptRoot/tools.ps1"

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

Write-Pictures
