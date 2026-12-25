# Diagnostic for the window-resize "tug" probe chain while the overlay is LIVE on DISPLAY2:
#   CatCursorLite.exe (test instance, virtual pointer on DISPLAY2 so the overlay is shown)
# + ResizeTarget.exe (a normal Sizable topmost window)
# + ProbeDump.exe   (WindowFromPoint -> GetAncestor(GA_ROOT) -> WM_NCHITTEST)
# Usage: .\tug-probe.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\CatCursorLite.exe'
$out = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$log = Join-Path $PSScriptRoot 'tug-probe.log'
$settingsFile = Join-Path $env:APPDATA 'Cat cursor\settings.json'
$hadSettings = Test-Path $settingsFile
$backup = if ($hadSettings) { [IO.File]::ReadAllText($settingsFile) } else { $null }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

& $csc /nologo /target:exe "/out:$out\ProbeDump.exe" (Join-Path $PSScriptRoot 'ProbeDump.cs') 2>&1 | ForEach-Object { $_ }
& $csc /nologo /target:winexe "/out:$out\ResizeTarget.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'ResizeTarget.cs') 2>&1 | ForEach-Object { $_ }

$wx = 2900; $wy = 500; $ww = 760; $wh = 520
$tp = $null
$app = $null
try {
    [IO.File]::WriteAllText($settingsFile, '{"hideCursor": false, "sound": false}')
    Remove-Item $log -ErrorAction SilentlyContinue
    $env:CC_DEBUG = '1'; $env:CC_LOG = $log; $env:CC_TEST_INSTANCE = 'probe'
    $env:CC_TEST_POINTER = '3100,900'; $env:CC_TEST_QUIT_MS = '8000'
    Remove-Item Env:CC_TEST_TUG_MS -ErrorAction SilentlyContinue

    $app = Start-Process -FilePath $exe -PassThru
    Start-Sleep -Milliseconds 1800
    $tp = Start-Process -FilePath "$out\ResizeTarget.exe" -ArgumentList "$wx $wy $ww $wh 9000 `"拖拽测试窗口（探针诊断）`"" -PassThru
    Start-Sleep -Milliseconds 900

    "window rect: ($wx,$wy)-$($wx + $ww),$($wy + $wh)  (DPI-scaled display, physical px)"
    & "$out\ProbeDump.exe" `
        "$($wx + $ww - 1),$($wy + [int]($wh / 2))" `
        "$($wx + $ww - 4),$($wy + [int]($wh / 2))" `
        "$($wx + $ww - 10),$($wy + [int]($wh / 2))" `
        "$($wx + [int]($ww / 2)),$($wy + [int]($wh / 2))" `
        "$($wx + 1),$($wy + [int]($wh / 2))" `
        "$($wx + $ww - 1),$($wy + 1)" | ForEach-Object { $_ }

    if (-not $app.WaitForExit(10000)) { $app.Kill(); 'TIMEOUT - killed app' }
    if (Test-Path $log) { '---- log (overlay lines) ----'; Get-Content $log | Select-String -Pattern 'DISPLAY2|active display' | Select-Object -First 8 | ForEach-Object { $_.Line } }
}
finally {
    Remove-Item Env:CC_TEST_QUIT_MS, Env:CC_TEST_INSTANCE, Env:CC_TEST_POINTER -ErrorAction SilentlyContinue
    if ($tp -and -not $tp.HasExited) { try { $tp.Kill() } catch { } }
    if ($app -and -not $app.HasExited) { try { $app.Kill() } catch { } }
    if ($hadSettings) { [IO.File]::WriteAllText($settingsFile, $backup) } else { Remove-Item $settingsFile -ErrorAction SilentlyContinue }
}