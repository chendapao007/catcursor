# CatCursorLite build script
# Compiles src\*.cs with the .NET Framework 4.8 C# compiler (csc.exe) and assembles dist\.
# Usage:  .\build.ps1
param([ValidateSet("dist","dist-sprite","dist-resize","tests/out/release")][string]$OutputFolder = "dist")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sdk = Join-Path $root '_sdk\pkg'
$src = Join-Path $root 'src'
$dist = Join-Path $root $OutputFolder

if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
if (-not (Test-Path "$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll")) {
    throw "WebView2 SDK missing - expected under $sdk\lib\net462 (see README for the nuget download)"
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null
New-Item -ItemType Directory -Force -Path "$dist\web" | Out-Null

Write-Host "[1/3] compiling CatCursorLite.exe ..."
& $csc /nologo /optimize+ /target:winexe /codepage:65001 /out:"$dist\CatCursorLite.exe" `
    /win32icon:"$root\icon.ico" /win32manifest:"$src\app.manifest" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll `
    "/r:$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll" `
    "$src\Program.cs" "$src\TrayContext.cs" "$src\OverlayForm.cs" "$src\Native.cs" "$src\CatCursor.cs" "$src\ResizeProbe.cs" "$src\SpriteSurface.cs" "$src\Settings.cs" 2>&1 | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { throw "csc failed" }

Write-Host "[2/3] copying WebView2 runtime bits + web assets ..."
Copy-Item "$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll" "$dist\" -Force
Copy-Item "$sdk\runtimes\win-x64\native\WebView2Loader.dll" "$dist\" -Force
Copy-Item "$root\web\*" "$dist\web\" -Force
Copy-Item "$root\icon.ico" "$dist\" -Force
Copy-Item "$root\CatCursorLite.exe.config" "$dist\CatCursorLite.exe.config" -Force

Write-Host "[3/3] done"
$total = (Get-ChildItem $dist -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("dist: {0}  ({1:N0} bytes, {2:N2} MB, {3} files)" -f $dist, $total, ($total / 1MB), (Get-ChildItem $dist -Recurse -File).Count)
Get-ChildItem $dist -File | Sort-Object Length -Descending | ForEach-Object { "{0,10:N0}  {1}" -f $_.Length, $_.Name }
Get-ChildItem "$dist\web" -File | ForEach-Object { "{0,10:N0}  web\{1}" -f $_.Length, $_.Name }
