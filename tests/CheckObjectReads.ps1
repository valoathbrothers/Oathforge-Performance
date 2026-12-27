# Standalone helper and emitted-branch checks. No live Harmony patches, Unity
# scene, Thunderstore profile, player data or game process are involved.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$Core,
    [string]$Cache=(Join-Path $env:APPDATA 'Thunderstore Mod Manager/DataFolder/Valheim/cache'),
    [string]$OutputDirectory=(Join-Path (Split-Path -Parent $PSScriptRoot) 'build/object-tests'),
    [string]$Python=(Join-Path $HOME '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'),
    [string]$Csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)
$ErrorActionPreference='Stop'
$m=Join-Path $Game 'valheim_Data/Managed'
$flags=@('/nologo','/deterministic+','/optimize+','/warnaserror+',"/r:$Core/0Harmony.dll")
foreach($lib in 'assembly_valheim','assembly_utils','UnityEngine','UnityEngine.CoreModule','netstandard'){
    $flags+="/r:$m/$lib.dll"
}
$output=[IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)).FullName
$runner=Join-Path $output 'ObjectChecks.exe'
& $Csc @flags /target:exe "/out:$runner" "$PSScriptRoot/../src/ObjectReads.cs" "$PSScriptRoot/ObjectChecks.cs"
if($LASTEXITCODE){throw 'Object lookup checks failed to compile'}
[IO.File]::WriteAllText("$output/ObjectChecks.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"},"configProperties":{"System.Runtime.TieredCompilation":false}}}')
& dotnet $runner $Core $m
if($LASTEXITCODE){throw 'Desktop object checks failed'}
& $Python -I -B "$PSScriptRoot/check-mono.py" 2.0.1 --game $Game --core $Core --cache $Cache --runner $runner --costs
if($LASTEXITCODE){throw 'Standalone Mono object checks failed'}
