$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Set-Location $root
& "$PSScriptRoot/build.ps1" -SingleFile
$test=Join-Path $root ('tests/out/verify-single-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $test | Out-Null
$exe=Join-Path $test 'CatNative.exe'
Copy-Item -LiteralPath "$root/dist-native/CatNative.exe" -Destination $exe

# Verify the release with only the EXE present and no pre-existing DLL cache.
$start=New-Object System.Diagnostics.ProcessStartInfo
$start.FileName=$exe
$start.WorkingDirectory=$test
$start.UseShellExecute=$false
$start.WindowStyle=[System.Diagnostics.ProcessWindowStyle]::Hidden
$start.EnvironmentVariables['LOCALAPPDATA']=Join-Path $test 'local'
$start.Arguments='--verify verified.txt'
$p=[System.Diagnostics.Process]::Start($start)
$p.WaitForExit()
if ($p.ExitCode) {
    if (Test-Path "$test/verified.txt.error.txt") { Get-Content "$test/verified.txt.error.txt" }
    throw "Standalone verification failed ($($p.ExitCode))"
}
Get-Content "$test/verified.txt"
$target=Join-Path $root 'CatNative.exe'
try {
    Copy-Item -LiteralPath $exe -Destination $target -Force -ErrorAction Stop
} catch [System.IO.IOException] {
    # Keep the running copy intact when Windows has locked the previous build.
    if (($_.Exception.HResult -band 65535) -notin 32,33) { throw }
    $target=Join-Path $root ('CatNative-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.exe')
    Copy-Item -LiteralPath $exe -Destination $target
}
Get-Item -LiteralPath $target | Format-Table Name,Length
