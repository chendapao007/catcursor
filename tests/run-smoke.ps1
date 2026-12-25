# Cat cursor Lite smoke test helper.
# Runs dist\CatCursorLite.exe for a few seconds with hideCursor=false (so the real pointer is untouched),
# optionally captures a screenshot around the cursor, then restores the shared settings file.
param(
    [int]$QuitMs = 4200,
    [int]$ShotAtMs = 3200,
    [string]$ShotOut = "",
    [int]$ToggleMs = 0,
    [int]$PressMs = 0,
    [int]$WheelMs = 0,
    [int]$TugMs = 0,
    [string]$Scale = "",
    [string]$Coat = "",
    [string]$Pointer = "",
    [switch]$NoShot
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\CatCursorLite.exe'
$log = Join-Path $PSScriptRoot 'smoke.log'
$settingsFile = Join-Path $env:APPDATA 'Cat cursor\settings.json'
$hadSettings = Test-Path $settingsFile
$backup = if ($hadSettings) { [IO.File]::ReadAllText($settingsFile) } else { $null }

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Cur {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int n);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
}
'@
# Make this thread Per-Monitor-V2 aware so GetSystemMetrics / CopyFromScreen use real physical
# pixels on mixed-DPI setups (the host pwsh process is DPI-unaware; on a 175% monitor its
# virtual screen metrics are shrunk to 914x1463 which broke the capture region math).
[void][Cur]::SetThreadDpiAwarenessContext([IntPtr](-4))
Add-Type -AssemblyName System.Drawing

try {
    New-Item -ItemType Directory -Force -Path (Split-Path $settingsFile) | Out-Null
    $coatPart = if ($Coat) { ",`"coat`":`"$Coat`"" } else { "" }
    $scalePart = if ($Scale) { ",`"scale`":$Scale" } else { "" }
    [IO.File]::WriteAllText($settingsFile, '{"hideCursor": false' + $coatPart + $scalePart + '}')
    Remove-Item $log -ErrorAction SilentlyContinue

    $env:CC_DEBUG = '1'
    $env:CC_LOG = $log
    $env:CC_TEST_QUIT_MS = "$QuitMs"
    if ($ToggleMs -gt 0) { $env:CC_TEST_TOGGLE_MS = "$ToggleMs" } else { Remove-Item Env:CC_TEST_TOGGLE_MS -ErrorAction SilentlyContinue }
    if ($PressMs -gt 0) { $env:CC_TEST_PRESS_MS = "$PressMs" } else { Remove-Item Env:CC_TEST_PRESS_MS -ErrorAction SilentlyContinue }
    if ($Pointer) { $env:CC_TEST_POINTER = $Pointer } else { Remove-Item Env:CC_TEST_POINTER -ErrorAction SilentlyContinue }
    if ($WheelMs -gt 0) { $env:CC_TEST_WHEEL_MS = "$WheelMs" } else { Remove-Item Env:CC_TEST_WHEEL_MS -ErrorAction SilentlyContinue }
    if ($TugMs -gt 0) { $env:CC_TEST_TUG_MS = "$TugMs" } else { Remove-Item Env:CC_TEST_TUG_MS -ErrorAction SilentlyContinue }

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $exe -PassThru
    if (-not $NoShot -and $ShotOut) {
        Start-Sleep -Milliseconds $ShotAtMs
        $pt = New-Object Cur+POINT
        [void][Cur]::GetCursorPos([ref]$pt)
        if ($Pointer) { $pp = $Pointer.Split(","); $pt.X = [int]$pp[0]; $pt.Y = [int]$pp[1] }
        $vx = [Cur]::GetSystemMetrics(76); $vy = [Cur]::GetSystemMetrics(77); $vw = [Cur]::GetSystemMetrics(78); $vh = [Cur]::GetSystemMetrics(79)
        $w = [Math]::Min(1000, $vw); $h = [Math]::Min(680, $vh)
        $x = [Math]::Max($vx, [Math]::Min($pt.X - [int]($w / 2), $vx + $vw - $w))
        $y = [Math]::Max($vy, [Math]::Min($pt.Y - [int]($h / 2), $vy + $vh - $h))
        $bmp = New-Object System.Drawing.Bitmap $w, $h
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size $w, $h))
        $g.Dispose()
        $bmp.Save($ShotOut, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        "shot: $ShotOut  region=($x,$y ${w}x$h) cursor=($($pt.X),$($pt.Y)) at $($sw.ElapsedMilliseconds)ms"
    }
    if (-not $p.WaitForExit(15000)) { $p.Kill(); "TIMEOUT - killed" } else { "exit code: $($p.ExitCode) after $($sw.ElapsedMilliseconds)ms" }
}
finally {
    Remove-Item Env:CC_TEST_QUIT_MS, Env:CC_TEST_TOGGLE_MS, Env:CC_TEST_PRESS_MS, Env:CC_TEST_POINTER, Env:CC_TEST_WHEEL_MS, Env:CC_TEST_TUG_MS -ErrorAction SilentlyContinue
    if ($hadSettings) { [IO.File]::WriteAllText($settingsFile, $backup) } else { Remove-Item $settingsFile -ErrorAction SilentlyContinue }
}
if (Test-Path $log) { "---- log ----"; Get-Content $log }