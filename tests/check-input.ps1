$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $env:TEMP ("cat-input-" + [Guid]::NewGuid())
New-Item -ItemType Directory -Force -Path $out | Out-Null
$sdk = Join-Path $root '_sdk\pkg\lib\net462\Microsoft.Web.WebView2.Core.dll'
try {
Copy-Item $sdk $out -Force
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 "/out:$out\DesktopInputTests.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll "/r:$sdk" "$root\src\TrayContext.cs" "$root\src\Settings.cs" "$root\src\Native.cs" "$root\src\CatCursor.cs" "$root\src\ResizeProbe.cs" "$root\src\DesktopIcons.cs" "$root\src\OverlayForm.cs" "$root\src\SpriteSurface.cs" "$PSScriptRoot\DesktopInputTests.cs"
if ($LASTEXITCODE) { throw "test build failed" }
& "$out\DesktopInputTests.exe"
if ($LASTEXITCODE) { throw "desktop input tests failed" }
} finally {
    Remove-Item -LiteralPath (Join-Path $out 'DesktopInputTests.exe') -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Join-Path $out 'Microsoft.Web.WebView2.Core.dll') -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $out -ErrorAction SilentlyContinue
}
