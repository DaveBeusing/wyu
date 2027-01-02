param(
    [Parameter(Mandatory)][string]$Client,
    [switch]$ExpectLargerWindow
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Read-AlphaOverlay.ps1')
$clientPath = (Resolve-Path -LiteralPath $Client).Path
$fixture = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "wyu-alpha-$([guid]::NewGuid().ToString('N'))")
$slot = Join-Path $fixture.FullName 'slot'
$settings = Join-Path $fixture.FullName 'settings'
$settingsFile = Join-Path $settings 'settings.json'
$process = $null

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WyuAlphaTestNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    // The client draws in physical pixels. The window sizes in its settings are units of the display scale.
    public static double ClientWidth(IntPtr hwnd)
    {
        var previous = SetThreadDpiAwarenessContext((IntPtr)(-4));
        try { return GetClientRect(hwnd, out Rect rect) ? (rect.Right - rect.Left) * 96d / GetDpiForWindow(hwnd) : 0; }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
    [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr key, IntPtr flags);
}
'@

function Wait-Title([string]$Pattern) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $process.Refresh()
        if ($process.HasExited) { throw "Client exited with code $($process.ExitCode) waiting for '$Pattern'." }
        if ((Read-AlphaOverlay $process) -like $Pattern -or $process.MainWindowTitle -like $Pattern) { return }
        Start-Sleep -Milliseconds 50
    } while ($clock.Elapsed.TotalSeconds -lt 30)
    throw "Expected '$Pattern', saw '$($process.MainWindowTitle)'."
}

function Send-Key([int]$Key) {
    Focus-AlphaWindow $process
    $handle = $process.MainWindowHandle
    $flags = if ($Key -ge 37 -and $Key -le 40) { 0x01000001 } else { 1 }
    if (![WyuAlphaTestNative]::PostMessage($handle, 0x100, $Key, $flags) -or
        ![WyuAlphaTestNative]::PostMessage($handle, 0x101, $Key, ($flags -bor 0xC0000000))) {
        throw "Could not send key $Key."
    }
    Start-Sleep -Milliseconds 100
}

function Get-ClientWidth {
    $width = [WyuAlphaTestNative]::ClientWidth($process.MainWindowHandle)
    if ($width -le 0) { throw 'Cannot read client size.' }
    [Math]::Round($width)
}

function Stop-Client {
    if (!$process.CloseMainWindow() -or !$process.WaitForExit(20000) -or $process.ExitCode -ne 0) {
        throw 'Client did not exit cleanly.'
    }
}

try {
    $arguments = @('--prototype', "`"$slot`"", "`"$settings`"", '--text-panels')
    $process = Start-Process -FilePath $clientPath -ArgumentList $arguments -PassThru
    Wait-Title '*Start test mission*Empty slot*'
    if ($process.MainWindowTitle -like '*Start test mission*') { throw 'Menu leaked into the title bar.' }
    Send-Key 27
    if (Read-AlphaOverlay $process) { throw 'Escape did not hide the sidebar.' }
    Send-Key 27
    Wait-Title '*Start test mission*Empty slot*'
    Send-Key 112
    if ((Read-AlphaOverlay $process 'performance') -notlike '*FPS (observed)*GC collections*') {
        throw 'F1 did not show the FPS and GC overlay.'
    }
    Send-Key 112
    if (Read-AlphaOverlay $process 'performance') { throw 'F1 did not hide the performance overlay.' }
    if ((Get-ClientWidth) -ne 960) { throw "Unexpected default client width $(Get-ClientWidth)." }
    Send-Key 40
    Send-Key 40
    Send-Key 13
    Wait-Title '*> Window 960x540*Mouse 100%*Invert Off*'
    Send-Key 39
    Send-Key 40
    Send-Key 39
    Send-Key 40
    Send-Key 39
    1..9 | ForEach-Object { Send-Key 40 }
    Send-Key 13
    Wait-Title '*Settings saved*'
    $published = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
    $width = Get-ClientWidth
    if ($published.version -ne 1 -or $published.sensitivity -ne 125 -or !$published.invertVertical -or
        ($published.sizeIndex -eq 1 -and $width -ne 1280) -or ($published.sizeIndex -eq 0 -and $width -ne 960) -or
        ($ExpectLargerWindow -and $width -ne 1280)) { throw 'Settings were not applied as expected.' }
    $digest = (Get-FileHash -LiteralPath $settingsFile).Hash

    Send-Key 13
    Wait-Title '*Mouse 125%*Invert On*'
    Send-Key 38
    Send-Key 13
    Wait-Title '*Mouse 100%*Invert Off*'
    Send-Key 38
    Send-Key 13
    Wait-Title '*Settings saved*'
    if ((Get-FileHash -LiteralPath $settingsFile).Hash -ne $digest -or (Get-ClientWidth) -ne $width) {
        throw 'Cancel changed the applied settings.'
    }
    Send-Key 40
    Send-Key 13
    Wait-Title '*Controls 1/4*'
    Send-Key 13
    Wait-Title '*Controls 2/4*'
    Send-Key 27
    Wait-Title 'WYU | * | Arrows / Enter'
    Send-Key 13
    Wait-Title '*Controls 1/4*'
    Send-Key 27
    Wait-Title 'WYU | * | Arrows / Enter'
    Stop-Client
    Write-Host "PASS: Keyboard navigation, guidance skip/replay, Apply, staged reset and Cancel (client width $width)."

    Set-Content -LiteralPath (Join-Path $settings 'settings-interrupted.tmp') -Value '{"version":'
    $process = Start-Process -FilePath $clientPath -ArgumentList $arguments -PassThru
    Wait-Title '*Start test mission*Empty slot*'
    if ((Get-ClientWidth) -ne $width) { throw 'Window size did not survive restart.' }
    Send-Key 40
    Send-Key 40
    Send-Key 13
    Wait-Title '*Mouse 125%*Invert On*'
    Send-Key 27
    Wait-Title 'WYU | * | Arrows / Enter'
    Stop-Client
    Write-Host 'PASS: Relaunch kept the committed settings despite an incomplete staged write.'

    # Oversized recovery uses the same keyboard Apply flow and preserves exact bytes.
    [IO.File]::WriteAllText($settingsFile, (' ' * (64 * 1024 + 1)))
    $oversizedDigest = (Get-FileHash -LiteralPath $settingsFile).Hash
    $process = Start-Process -FilePath $clientPath -ArgumentList $arguments -PassThru
    Wait-Title '*Settings exceed 64 KiB; using defaults*'
    if ((Get-ClientWidth) -ne 960 -or (Get-FileHash -LiteralPath $settingsFile).Hash -ne $oversizedDigest) {
        throw 'Oversized recovery changed the original or failed to apply defaults.'
    }
    Send-Key 40
    Send-Key 40
    Send-Key 13
    Wait-Title '*Mouse 100%*Invert Off*'
    1..11 | ForEach-Object { Send-Key 40 }
    Send-Key 13
    Wait-Title '*Settings saved*'
    $oversizedBackups = @(Get-ChildItem -LiteralPath $settings -Filter 'settings-rejected-*.json')
    if ($oversizedBackups.Count -ne 1 -or (Get-FileHash -LiteralPath $oversizedBackups[0].FullName).Hash -ne $oversizedDigest) {
        throw 'Oversized settings were not retained exactly on Apply.'
    }
    Stop-Client
    Write-Host 'PASS: Oversized startup defaults, visible notice, keyboard Apply and original preservation.'
    Set-Content -LiteralPath $settingsFile -Value '{"version":'
    $badDigest = (Get-FileHash -LiteralPath $settingsFile).Hash
    $process = Start-Process -FilePath $clientPath -ArgumentList $arguments -PassThru
    Wait-Title '*Invalid settings; using defaults*'
    if ((Get-ClientWidth) -ne 960 -or (Get-FileHash -LiteralPath $settingsFile).Hash -ne $badDigest) {
        throw 'Recovery did not preserve the damaged file or restore safe defaults.'
    }
    Send-Key 40
    Send-Key 40
    Send-Key 13
    Wait-Title '*Mouse 100%*Invert Off*'
    1..11 | ForEach-Object { Send-Key 40 }
    Send-Key 13
    Wait-Title '*Settings saved*'
    $backup = @(Get-ChildItem -LiteralPath $settings -Filter 'settings-rejected-*.json')
    if ($backup.Count -ne 2 -or @($backup | Where-Object { (Get-FileHash -LiteralPath $_.FullName).Hash -eq $badDigest }).Count -ne 1) {
        throw 'The rejected file was not retained on Apply.'
    }
    Write-Host "PASS: Damaged settings recovered and original bytes retained. Evidence: $($fixture.FullName)"

    Send-Key 38
    Send-Key 38
    Send-Key 13
    Wait-Title '*Controls 1/4*'
    Send-Key 27
    Wait-Title 'Rescue beacon | Stone * | *Esc pause'
    Send-Key 27
    Wait-Title 'WYU paused*'
    Send-Key 27
    Wait-Title 'Rescue beacon | Stone * | *Esc pause'
    if (Read-AlphaOverlay $process) { throw 'Escape did not close the pause sidebar.' }
    Send-Key 112
    $sampleClock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $process.Refresh()
        $metrics = Read-AlphaOverlay $process 'performance'
        if ($metrics -match 'FPS \(observed\): [1-9]\d*[.,]\d') { break }
        Start-Sleep -Milliseconds 100
    } while ($sampleClock.Elapsed.TotalSeconds -lt 10)
    if ($metrics -notmatch 'FPS \(observed\): [1-9]\d*[.,]\d') { throw "No live FPS sample: $metrics" }
    Send-Key 112
    if (Read-AlphaOverlay $process 'performance') { throw 'F1 did not hide the in-game metrics.' }
    if (!$process.CloseMainWindow() -or !$process.WaitForExit(20000) -or $process.ExitCode -ne 0) {
        throw 'Client did not exit cleanly from the paused mission.'
    }
    Write-Host 'PASS: Skipping first-run guidance opened the rescue mission and the pause menu worked.'
    Write-Host 'PASS: ESC sidebar and F1 performance toggles worked, with a live FPS sample in the rescue scene.'
}
finally {
    if ($null -ne $process -and !$process.HasExited) {
        $process.Kill()
        $process.WaitForExit()
    }
}
