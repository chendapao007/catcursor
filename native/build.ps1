param([string]$Output='dist-native',[switch]$SingleFile)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Set-Location $root
$cache=Join-Path $root '_sdk/native'
$bin=Join-Path $root $Output
New-Item -ItemType Directory -Force -Path $cache,$bin | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packages=@{
 'skiasharp/3.119.1'='4C856BE7636943D71A6F978909C1FF3981E334E4CA8700AAA4294AD9CF12E133'
 'skiasharp.nativeassets.win32/3.119.1'='C923E49FC4AB4A13AA862842DF7109E0726DF5D7AC0C8482E20008E054018B65'
 'system.buffers/4.6.1'='B00451E91D016FBEC091AD1E361F3A7015E1D91D4047F7E48A74455B2A673D79'
 'system.memory/4.6.3'='26078AEB758C9AE985E8BF851F973026061DA6A5EB4837204D0C2D2204C72955'
 'system.numerics.vectors/4.6.1'='2BC500A86DCB02F2032D6D877F9E2D6E9E4A79080E57239B4198679D4031F2C7'
 'system.runtime.compilerservices.unsafe/6.1.2'='5F6A7F53AF3465F92BEB6DA873EBE0E496206C313313B98BADEE4355A6B25937'
}
$redirects=@()
foreach ($id in $packages.Keys) {
    $name=$id.Replace('/','.')+'.nupkg'
    $path=Join-Path $cache $name
    if (!(Test-Path -LiteralPath $path)) {
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/$name" -OutFile $path
    }
    if ((Get-FileHash -LiteralPath $path).Hash -ne $packages[$id]) { throw "Package hash mismatch: $name" }
    $zip=[IO.Compression.ZipFile]::OpenRead($path)
    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName -match '^(lib/net462|runtimes/win-x64/native)/[^/]+\.dll$') {
                $target=Join-Path $bin $entry.Name
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$target,$true)
                if ($entry.Name.StartsWith('System.')) {
                    $asm=[Reflection.AssemblyName]::GetAssemblyName($target)
                    $token=[BitConverter]::ToString($asm.GetPublicKeyToken()).Replace('-','').ToLower()
                    $redirects+="<dependentAssembly><assemblyIdentity name='$($asm.Name)' publicKeyToken='$token' culture='neutral'/><bindingRedirect oldVersion='0.0.0.0-$($asm.Version)' newVersion='$($asm.Version)'/></dependentAssembly>"
                }
            } elseif ($entry.FullName -in 'LICENSE.txt','THIRD-PARTY-NOTICES.txt') {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $bin $entry.Name),$true)
            }
        }
    } finally { $zip.Dispose() }
}
"<configuration><runtime><assemblyBinding xmlns='urn:schemas-microsoft-com:asm.v1'>$($redirects -join '')</assemblyBinding></runtime></configuration>" | Set-Content -LiteralPath "$bin/CatNative.exe.config" -Encoding ascii
node native/export-motion.js "$cache/motion.bin" "$cache/feedback.bin"
if ($LASTEXITCODE) { throw 'Motion export failed' }
$extras=@()
if ($SingleFile) {
    $extras+=@('/main:CatCursorLite.SingleFile','native\SingleFile.cs')
    foreach ($dll in 'SkiaSharp','System.Buffers','System.Memory','System.Numerics.Vectors','System.Runtime.CompilerServices.Unsafe') {
        $extras+="/resource:$bin/$dll.dll,managed.$dll.dll"
    }
    $license=Get-Content -LiteralPath "$bin/LICENSE.txt" -Raw
    "MIT License`r`nCopyright (c) Microsoft Corporation. All rights reserved.`r`n`r`n"+$license.Substring($license.IndexOf('Permission is hereby granted')) | Set-Content -LiteralPath "$bin/DOTNET-LICENSE.txt" -Encoding utf8
    foreach ($file in 'libSkiaSharp.dll','LICENSE.txt','DOTNET-LICENSE.txt','THIRD-PARTY-NOTICES.txt') {
        $extras+="/resource:$bin/$file,$file"
    }
    $extras+="/resource:$PSScriptRoot/使用说明.txt,使用说明.txt"
}
$wpf="$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/WPF"
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /unsafe /codepage:65001 /win32icon:icon.ico /win32manifest:src\app.manifest "/out:$bin/CatNative.exe" "/resource:$cache/motion.bin,motion" "/resource:$cache/feedback.bin,feedback" /r:System.Numerics.dll /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/r:$wpf/WindowsBase.dll" "/r:$wpf/UIAutomationClient.dll" "/r:$wpf/UIAutomationTypes.dll" "/r:$bin/SkiaSharp.dll" "/r:$bin/System.Memory.dll" src\Native.cs src\CatCursor.cs src\SpriteSurface.cs src\ResizeProbe.cs native\DesktopIconProbe.cs native\ControlProbe.cs native\WindowPerchProbe.cs native\WindowPerch.cs native\AudioBeatProbe.cs native\Breeds.cs native\Personality.cs native\Interactions.cs native\ActionDetails.cs native\Liveliness.cs native\BreedMotion.cs native\AnimalRig.cs native\AnimalGait.cs native\AnimalActions.cs native\AnimalInteractions.cs native\AnimalTasks.cs native\ControlInteract.cs native\Motion.cs native\Turning.cs native\Life.cs native\Handoff.cs native\BongoState.cs native\BongoRenderer.cs native\Checks.cs native\Expressions.cs native\Renderer.cs native\BreedRenderer.cs native\Feedback.cs native\YarnCursor.cs native\Sound.cs native\TrayMenu.cs native\Prototype.cs @extras
if ($LASTEXITCODE) { throw 'C# compilation failed' }
Write-Host "Built $bin/CatNative.exe"
