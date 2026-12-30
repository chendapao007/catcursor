$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dir=Join-Path $env:TEMP ("cat-render-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $dir | Out-Null
try {
Copy-Item "$root\_sdk\pkg\lib\net462\Microsoft.Web.WebView2.Core.dll","$root\_sdk\pkg\runtimes\win-x64\native\WebView2Loader.dll" $dir
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 "/out:$dir\RenderCheck.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll "/r:$dir\Microsoft.Web.WebView2.Core.dll" "$root\src\Native.cs" "$root\src\CatCursor.cs" "$root\src\Settings.cs" "$root\src\DesktopIcons.cs" "$root\src\OverlayForm.cs" "$root\src\SpriteSurface.cs" "$PSScriptRoot\RenderCheck.cs"
if ($LASTEXITCODE) { throw 'build failed' }
& "$dir\RenderCheck.exe" "$root\web" "$dir\Profile"
if ($LASTEXITCODE) { throw "render check failed" }
} finally {
    $resolved = (Resolve-Path -LiteralPath $dir).Path
    if ((Split-Path -Parent $resolved) -eq (Resolve-Path $env:TEMP).Path.TrimEnd('\') -and
        (Split-Path -Leaf $resolved) -match '^cat-render-[0-9a-f-]{36}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction SilentlyContinue
    }
}
