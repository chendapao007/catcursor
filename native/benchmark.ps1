$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Set-Location $root
$d=Join-Path $root 'tests/out/native'
New-Item -ItemType Directory -Force -Path $d | Out-Null
$p=Start-Process -FilePath (Resolve-Path 'dist-native/CatNative.exe') -WindowStyle Hidden -ArgumentList '--benchmark','tests/out/native/native.csv' -PassThru
$rows=foreach($sec in 1..19) {
    Start-Sleep -Milliseconds 1000
    if($p.HasExited){break}
    $p.Refresh()
    $privateWS=$null
    try {
        $perf=[System.Diagnostics.PerformanceCounterCategory]::new('Process').ReadCategory()
        $counter=$perf['ID Process'].Values | Where-Object {$_.RawValue -eq $p.Id} | Select-Object -First 1
        if ($counter) {$privateWS=[Math]::Round($perf['Working Set - Private'][$counter.InstanceName].RawValue/1MB,1)}
    } catch { $privateWS=$null }
    [PSCustomObject]@{seconds=[Math]::Round(((Get-Date)-$p.StartTime).TotalSeconds,1);working_MiB=[Math]::Round($p.WorkingSet64/1MB,1);private_MiB=[Math]::Round($p.PrivateMemorySize64/1MB,1);privateWS_MiB=$privateWS}
}
$p.WaitForExit()
if($p.ExitCode){throw "CatNative benchmark failed ($($p.ExitCode))"}
$rows | Export-Csv -LiteralPath "$d/memory.csv" -NoTypeInformation
Get-Content "$d/native.csv"
$rows | Select-Object -Last 5 | Format-Table
$test=Import-Csv -LiteralPath "$d/native.csv"
if ($test.Count -ne 4) {throw "missing results"}
foreach($r in $test) {
    if ($r.frames -ne $r.presented) {throw "failed to present a layered frame"}
    if ([double]$r.working_MiB -gt 50) { Write-Warning "Above prototype target for $($r.mode)" }
}
