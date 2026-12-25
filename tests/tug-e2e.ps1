# End-to-end test for the window-resize "tug" (拔河猫) action.
#   - launches tests\out\ResizeTarget.exe (a normal Sizable topmost WinForms window) on DISPLAY2
#   - launches dist\CatCursorLite.exe (test instance, hideCursor=false, sound=false) with the virtual-pointer
#     drag hook CC_TEST_TUG_DRAG: the REAL host path runs (ResizeProbe WM_NCHITTEST on the real window edge
#     -> pending -> 8px -> active -> updates -> LButtonUp -> end), but the real mouse is never touched.
#   - captures screenshots (idle / dragging / hold / release / after) and prints the tug log lines
# Usage examples:
#   .\tug-e2e.ps1                                                  # right border -> drag right 190
#   .\tug-e2e.ps1 -StartX 2901 -StartY 760 -Dx -190 -Dy 0 -Name left    # left border -> drag left
#   .\tug-e2e.ps1 -StartX 3280 -StartY 1019 -Dx 0 -Dy 190 -Name down    # bottom border -> drag down
param(
    [int]$StartX = 0,
    [int]$StartY = 0,
    [int]$Dx = 190,
    [int]$Dy = 0,
    [int]$WinX = 2900,
    [int]$WinY = 500,
    [int]$WinW = 760,
    [int]$WinH = 520,
    [int]$DragSteps = 19,
    [int]$StepMs = 18,
    [int]$HoldMs = 260,
    [int]$TriggerMs = 2600,
    [int]$QuitMs = 5600,
    [string]$Name = ""
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\CatCursorLite.exe'
$out = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$log = Join-Path $PSScriptRoot 'tug-e2e.log'
$settingsFile = Join-Path $env:APPDATA 'Cat cursor\settings.json'
$hadSettings = Test-Path $settingsFile
$backup = if ($hadSettings) { [IO.File]::ReadAllText($settingsFile) } else { $null }

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$target = Join-Path $out 'ResizeTarget.exe'
& $csc /nologo /target:winexe "/out:$target" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'ResizeTarget.cs') 2>&1 | ForEach-Object { $_ }

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class E2E {
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
}
'@
[void][E2E]::SetThreadDpiAwarenessContext([IntPtr](-4))
Add-Type -AssemblyName System.Drawing

function Shot([string]$name, [int]$cx, [int]$cy) {
    $w = 1000; $h = 680
    $x = [Math]::Max(2560, [Math]::Min($cx - [int]($w / 2), 4160 - $w))
    $y = [Math]::Max(0, [Math]::Min($cy - [int]($h / 2), 2560 - $h))
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size $w, $h))
    $g.Dispose()
    $bmp.Save((Join-Path $out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    "shot: $name (t=$([int]$script:sw.ElapsedMilliseconds)ms)"
}

# layout: target window on DISPLAY2 (2560,0 1600x2560 @175%)
$wx = $WinX; $wy = $WinY; $ww = $WinW; $wh = $WinH
if ($StartX -le 0) { $StartX = $wx + $ww - 1; $StartY = $wy + [int]($wh / 2) }
$tag = if ($Name) { "$Name-" } else { "" }
$endX = $StartX + $Dx; $endY = $StartY + $Dy
$midX = [int](($StartX + $endX) / 2); $midY = [int](($StartY + $endY) / 2)

$tp = $null
try {
    [IO.File]::WriteAllText($settingsFile, '{"hideCursor": false, "sound": false}')
    Remove-Item $log -ErrorAction SilentlyContinue
    $env:CC_DEBUG = '1'; $env:CC_LOG = $log; $env:CC_TEST_INSTANCE = 'e2e'
    $env:CC_TEST_QUIT_MS = "$QuitMs"
    $env:CC_TEST_TUG_MS = "$TriggerMs"
    $env:CC_TEST_TUG_DRAG = "$StartX,$StartY,$Dx,$DragSteps,$StepMs,$HoldMs,$Dy"
    Remove-Item Env:CC_TEST_POINTER -ErrorAction SilentlyContinue

    $tp = Start-Process -FilePath $target -ArgumentList "$wx $wy $ww $wh 20000 `"拖拽测试窗口（拖动边框）`"" -PassThru
    Start-Sleep -Milliseconds 600

    $script:sw = [Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath $exe -PassThru

    function WaitUntil([int]$ms) { $r = $ms - $script:sw.ElapsedMilliseconds; if ($r -gt 0) { Start-Sleep -Milliseconds ([int]$r) } }

    # host timeline (relative to app start): virtual pointer at TriggerMs+~0.4s, button down +260ms,
    # drag steps take ~600ms, hold HoldMs, button up. sw starts ~0.1s before app start; keep margins.
    $tPointer = $TriggerMs + 500
    $tDown = $tPointer + 260
    # WinForms Timer 的实际分辨率约 15.6ms：StepMs=18 实际每步约 31ms
    $effStep = if ($StepMs -le 16) { 15.6 } elseif ($StepMs -le 32) { 31.2 } else { $StepMs + 14.0 }
    $tReached = $tDown + [int]($DragSteps * $effStep) + 40
    $tUp = $tReached + $HoldMs
    WaitUntil ($tPointer + 100)
    Shot "tug-e2e-${tag}00-idle.png" $midX $midY
    WaitUntil ($tDown + 220)
    Shot "tug-e2e-${tag}01-drag.png" $midX $midY
    WaitUntil ($tReached + 100)
    Shot "tug-e2e-${tag}02-drag-hold.png" $midX $midY
    WaitUntil ($tUp + 45)
    Shot "tug-e2e-${tag}03-release.png" $midX $midY
    WaitUntil ($tUp + 700)
    Shot "tug-e2e-${tag}04-after.png" $midX $midY

    if (-not $app.WaitForExit(15000)) { $app.Kill(); 'TIMEOUT - killed app' } else { "app exit code: $($app.ExitCode)" }
}
finally {
    Remove-Item Env:CC_TEST_QUIT_MS, Env:CC_TEST_INSTANCE, Env:CC_TEST_POINTER, Env:CC_TEST_TUG_MS, Env:CC_TEST_TUG_DRAG -ErrorAction SilentlyContinue
    if ($hadSettings) { [IO.File]::WriteAllText($settingsFile, $backup) } else { Remove-Item $settingsFile -ErrorAction SilentlyContinue }
    if ($tp -and -not $tp.HasExited) { try { $tp.Kill() } catch { } }
}
if (Test-Path $log) { '---- log (tug lines) ----'; Get-Content $log | Select-String -Pattern 'tug|test drag' | ForEach-Object { $_.Line } }