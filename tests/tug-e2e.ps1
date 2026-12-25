# End-to-end test for the window-resize "tug" (拔河猫) action.
#   - launches tests\out\ResizeTarget.exe (a normal Sizable topmost WinForms window) on DISPLAY2
#   - launches dist\CatCursorLite.exe (test instance, hideCursor=false, sound=false) with the virtual-pointer
#     drag hook CC_TEST_TUG_DRAG: the REAL host path runs (ResizeProbe WM_NCHITTEST on the real window edge
#     -> pending -> 8px -> active -> updates -> LButtonUp -> end), but the real mouse is never touched.
#   - captures screenshots (idle / dragging / hold / release / after) and prints the tug log lines
# Usage: .\tug-e2e.ps1
param(
    [int]$DragPx = 190,
    [int]$DragSteps = 19,
    [int]$StepMs = 18,
    [int]$HoldMs = 260,
    [int]$TriggerMs = 2600,
    [int]$QuitMs = 5600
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
$wx = 2900; $wy = 500; $ww = 760; $wh = 520
$rightEdge = $wx + $ww - 1
$midY = $wy + [int]($wh / 2)
$tp = $null
try {
    [IO.File]::WriteAllText($settingsFile, '{"hideCursor": false, "sound": false}')
    Remove-Item $log -ErrorAction SilentlyContinue
    $env:CC_DEBUG = '1'; $env:CC_LOG = $log; $env:CC_TEST_INSTANCE = 'e2e'
    $env:CC_TEST_QUIT_MS = "$QuitMs"
    $env:CC_TEST_TUG_MS = "$TriggerMs"
    $env:CC_TEST_TUG_DRAG = "$rightEdge,$midY,$DragPx,$DragSteps,$StepMs,$HoldMs"
    Remove-Item Env:CC_TEST_POINTER -ErrorAction SilentlyContinue

    $tp = Start-Process -FilePath $target -ArgumentList "$wx $wy $ww $wh 20000 `"拖拽测试窗口（拖动右边框）`"" -PassThru
    Start-Sleep -Milliseconds 600

    $script:sw = [Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath $exe -PassThru

    function WaitUntil([int]$ms) { $r = $ms - $script:sw.ElapsedMilliseconds; if ($r -gt 0) { Start-Sleep -Milliseconds ([int]$r) } }

    $dragDone = $TriggerMs + 260 + $DragSteps * $StepMs
    WaitUntil ($TriggerMs + 120)
    Shot 'tug-e2e-00-idle.png' ($rightEdge - 150) $midY
    WaitUntil ($dragDone + 20)
    Shot 'tug-e2e-01-drag.png' ($rightEdge + $DragPx - 180) $midY
    WaitUntil ($dragDone + $HoldMs - 30)
    Shot 'tug-e2e-02-drag-hold.png' ($rightEdge + $DragPx - 180) $midY
    WaitUntil ($dragDone + $HoldMs + 100)
    Shot 'tug-e2e-03-release.png' ($rightEdge + $DragPx - 180) $midY
    WaitUntil ($dragDone + $HoldMs + 650)
    Shot 'tug-e2e-04-after.png' ($rightEdge + $DragPx - 180) $midY

    if (-not $app.WaitForExit(15000)) { $app.Kill(); 'TIMEOUT - killed app' } else { "app exit code: $($app.ExitCode)" }
}
finally {
    Remove-Item Env:CC_TEST_QUIT_MS, Env:CC_TEST_INSTANCE, Env:CC_TEST_POINTER, Env:CC_TEST_TUG_MS, Env:CC_TEST_TUG_DRAG -ErrorAction SilentlyContinue
    if ($hadSettings) { [IO.File]::WriteAllText($settingsFile, $backup) } else { Remove-Item $settingsFile -ErrorAction SilentlyContinue }
    if ($tp -and -not $tp.HasExited) { try { $tp.Kill() } catch { } }
}
if (Test-Path $log) { '---- log (tug lines) ----'; Get-Content $log | Select-String -Pattern 'tug|test drag' | ForEach-Object { $_.Line } }