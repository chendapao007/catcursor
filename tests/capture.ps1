# Captures clean verification screenshots of Cat cursor Lite over a test backdrop.
# NOTE: the test backdrop is shown on DISPLAY2 (offset 2560px) because DISPLAY1 is
# currently covered by a fullscreen browser video that sits on a higher plane.
# Usage: .\capture.ps1
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$backdrop = Join-Path $out 'Backdrop.exe'
& $csc /nologo /target:winexe "/out:$backdrop" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll (Join-Path $PSScriptRoot 'Backdrop.cs') 2>&1 | ForEach-Object { $_ }

function Shot([string]$name, [string]$label, [int]$px, [int]$py, [hashtable]$extra, [int]$shotAt, [int]$quitMs) {
    # screenshot region used by run-smoke is (px-500, py-340) 1000x680; backdrop is 120px larger on each side
    $bx = $px - 620; $by = $py - 460; $bw = 1240; $bh = 920
    $bargs = "$bx $by $bw $bh $($quitMs + 1600) `"$label`""
    $bd = Start-Process -FilePath $backdrop -ArgumentList $bargs -PassThru
    Start-Sleep -Milliseconds 500
    $ht = @{ Pointer = "$px,$py"; ShotAtMs = $shotAt; QuitMs = $quitMs; ShotOut = (Join-Path $out "$name.png") }
    if ($extra) { foreach ($k in $extra.Keys) { $ht[$k] = $extra[$k] } }
    & (Join-Path $PSScriptRoot 'run-smoke.ps1') @ht | Select-String -Pattern '^shot:' | ForEach-Object { "  " + $_.Line }
    $bd.WaitForExit(7000) | Out-Null
    "captured $name.png"
}

Shot 'demo-01-sit'    'Cat cursor Lite - sits after idle'           3380 950 @{} 3000 4200
Shot 'demo-02-meow'   'Cat cursor Lite - click, click = meow'        3380 950 @{ PressMs = 1500 } 2150 3600
Shot 'demo-03-roll'   'Cat cursor Lite - scroll = roll'              3380 950 @{ WheelMs = 1500 } 1950 3600
Shot 'demo-04-orange' 'Cat cursor Lite - orange striped, Large 1.25' 3380 950 @{ Coat = 'orange'; Scale = '1.25' } 3000 4200
Shot 'demo-05-dpi175' 'Cat cursor Lite - secondary display at 175%'  3100 1800 @{} 3000 4200
Get-ChildItem $out -Filter 'demo-*.png' | ForEach-Object { "{0}  {1:N0} bytes" -f $_.Name, $_.Length }