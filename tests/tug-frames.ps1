# Captures a burst of frames during a virtual-pointer resize drag, to review animation continuity
# (fade-in / stretch / fade-out). Uses the same virtual-pointer hook as tug-e2e.ps1.
# Output: tests\out\frames-<Name>\000.png ... plus a contact sheet tests\out\frames-<Name>.png (4 columns).
param(
    [int]$StartX = 0,
    [int]$StartY = 0,
    [int]$Dx = -190,
    [int]$Dy = 0,
    [int]$DragSteps = 19,
    [int]$StepMs = 18,
    [int]$HoldMs = 100,
    [int]$TriggerMs = 2600,
    [int]$QuitMs = 5400,
    [int]$IntervalMs = 55,
    [string]$Name = "seq",
    [int]$Cols = 4
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\CatCursorLite.exe'
$out = Join-Path $PSScriptRoot 'out'
$shotDir = Join-Path $out "frames-$Name"
if (Test-Path $shotDir) { Remove-Item $shotDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
$log = Join-Path $PSScriptRoot 'tug-frames.log'
$settingsFile = Join-Path $env:APPDATA 'Cat cursor\settings.json'
$hadSettings = Test-Path $settingsFile
$backup = if ($hadSettings) { [IO.File]::ReadAllText($settingsFile) } else { $null }

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$target = Join-Path $out 'ResizeTarget.exe'
if (-not (Test-Path $target)) {
    & $csc /nologo /target:winexe "/out:$target" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'ResizeTarget.cs') 2>&1 | ForEach-Object { $_ }
}
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class E2E2 {
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
}
'@
[void][E2E2]::SetThreadDpiAwarenessContext([IntPtr](-4))
Add-Type -AssemblyName System.Drawing

$wx = 2900; $wy = 500; $ww = 760; $wh = 520
if ($StartX -le 0) { $StartX = $wx + $ww - 1; $StartY = $wy + [int]($wh / 2) }
$endX = $StartX + $Dx; $endY = $StartY + $Dy
$midX = [int](($StartX + $endX) / 2); $midY = [int](($StartY + $endY) / 2)
$cw = 640; $ch = 560
$cx = [Math]::Max(2560, [Math]::Min($midX - [int]($cw / 2), 4160 - $cw))
$cy = [Math]::Max(0, [Math]::Min($midY - [int]($ch / 2), 2560 - $ch))

$tp = $null
$files = New-Object System.Collections.Generic.List[string]
try {
    [IO.File]::WriteAllText($settingsFile, '{"hideCursor": false, "sound": false}')
    Remove-Item $log -ErrorAction SilentlyContinue
    $env:CC_DEBUG = '1'; $env:CC_LOG = $log; $env:CC_TEST_INSTANCE = 'frames'
    $env:CC_TEST_QUIT_MS = "$QuitMs"
    $env:CC_TEST_TUG_MS = "$TriggerMs"
    $env:CC_TEST_TUG_DRAG = "$StartX,$StartY,$Dx,$DragSteps,$StepMs,$HoldMs,$Dy"
    Remove-Item Env:CC_TEST_POINTER -ErrorAction SilentlyContinue

    $tp = Start-Process -FilePath $target -ArgumentList "$wx $wy $ww $wh 20000 `"拖拽测试窗口（拖动边框）`"" -PassThru
    Start-Sleep -Milliseconds 600
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath $exe -PassThru

    # capture window: from TriggerMs+380ms (just before pointer set) to TriggerMs+2450ms
    $t0 = $TriggerMs + 380
    $t1 = [Math]::Min($QuitMs - 250, $TriggerMs + 2500)
    $wait = $t0 - $sw.ElapsedMilliseconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]$wait) }
    $idx = 0
    while ($sw.ElapsedMilliseconds -lt $t1) {
        $bmp = New-Object System.Drawing.Bitmap $cw, $ch
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($cx, $cy, 0, 0, (New-Object System.Drawing.Size $cw, $ch))
        $g.Dispose()
        $f = Join-Path $shotDir ("{0:D3}.png" -f $idx)
        $bmp.Save($f, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        $files.Add($f)
        $idx++
        $next = $t0 + $idx * $IntervalMs
        $w = $next - $sw.ElapsedMilliseconds
        if ($w -gt 0) { Start-Sleep -Milliseconds ([int]$w) }
    }
    $sw.Stop()
    if (-not $app.WaitForExit(15000)) { $app.Kill(); 'TIMEOUT' } else { "app exit code: $($app.ExitCode) frames=$idx" }
}
finally {
    Remove-Item Env:CC_TEST_QUIT_MS, Env:CC_TEST_INSTANCE, Env:CC_TEST_POINTER, Env:CC_TEST_TUG_MS, Env:CC_TEST_TUG_DRAG -ErrorAction SilentlyContinue
    if ($hadSettings) { [IO.File]::WriteAllText($settingsFile, $backup) } else { Remove-Item $settingsFile -ErrorAction SilentlyContinue }
    if ($tp -and -not $tp.HasExited) { try { $tp.Kill() } catch { } }
}

# contact sheet (thumbnail width 320 per cell), header strip shows frame index + capture time relative to trigger
$tw = 320; $th = [int]($ch * $tw / $cw)
$pad = 6; $hdr = 18
$n = $files.Count
$rows = [int][Math]::Ceiling($n / $Cols)
$sheetW = $Cols * ($tw + $pad) + $pad
$sheetH = $rows * ($th + $hdr + $pad) + $pad
$sheet = New-Object System.Drawing.Bitmap $sheetW, $sheetH
$sg = [System.Drawing.Graphics]::FromImage($sheet)
$sg.Clear([System.Drawing.Color]::FromArgb(24, 28, 34))
$sg.InterpolationMode = 'HighQualityBicubic'
$font = New-Object System.Drawing.Font 'Consolas', 9
$brush = [System.Drawing.Brushes]::White
for ($i = 0; $i -lt $n; $i++) {
    $r = [int][Math]::Floor($i / $Cols); $c = $i % $Cols
    $x = $pad + $c * ($tw + $pad); $y = $pad + $r * ($th + $hdr + $pad)
    $img = [System.Drawing.Image]::FromFile($files[$i])
    $sg.DrawImage($img, (New-Object System.Drawing.Rectangle $x, ($y + $hdr), $tw, $th))
    $img.Dispose()
    $rel = ($t0 + $i * $IntervalMs) - $TriggerMs
    $sg.DrawString(("#{0:D2}  t=+{1}ms" -f $i, $rel), $font, $brush, [single]$x, [single]$y)
}
$sg.Dispose()
$sheetPath = Join-Path $out "frames-$Name.png"
$sheet.Save($sheetPath, [System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
"sheet: $sheetPath ($n frames)"
if (Test-Path $log) { Get-Content $log | Select-String -Pattern 'tug start|tug end|reached' | ForEach-Object { $_.Line } }