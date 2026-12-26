# Oathforge Performance 1.0. Build locally without installing or launching Valheim.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$Core,
    [string]$Csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    [string]$OutputDirectory=(Join-Path $PSScriptRoot 'build'),
    [switch]$CheckRelease,
    [switch]$Test,
    [switch]$CheckIntegrations
)
$ErrorActionPreference='Stop'
$expected='962E1C39425F800F9AEE9DAE9FA8EDDA146BAA64D35571D818515DC328C9073D'
$managed=(Resolve-Path -LiteralPath (Join-Path $Game 'valheim_Data\Managed')).Path
$Core=(Resolve-Path -LiteralPath $Core).Path
$inputs=@('SoftReferenceableAssets','assembly_valheim','assembly_utils','UnityEngine',
          'UnityEngine.CoreModule','UnityEngine.PhysicsModule','UnityEngine.AIModule','netstandard' |
          ForEach-Object { Join-Path $managed "$_.dll" })
$inputs+=@("$Core\0Harmony.dll","$Core\BepInEx.dll")
foreach($file in (@($Csc)+$inputs)){
    if(!(Test-Path -LiteralPath $file -PathType Leaf)){throw "Missing build input $file"}
}
$src=@(Get-ChildItem -LiteralPath "$PSScriptRoot\src" -File -Filter '*.cs' |
       Sort-Object Name | ForEach-Object FullName)
if($CheckRelease -and $src.Count -ne 22){throw 'Expected the 22 source files from Oathforge Performance 1.0.'}
$flags=@('/nologo','/deterministic+','/optimize+','/warnaserror+')+@($inputs | ForEach-Object {"/r:$_"})
$out=[IO.Directory]::CreateDirectory($OutputDirectory).FullName
$dll=Join-Path $out 'OathforgePerformance.dll'
& $Csc @flags /target:library "/out:$dll" @src
if($LASTEXITCODE){throw 'Plugin compilation failed.'}
$hash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
Write-Output "SHA-256 $hash"
if($CheckRelease){
    if($hash -cne $expected){throw 'The DLL differs from the package. Check the compiler and reference versions in BUILD.md.'}
    Write-Output 'Verified the Oathforge Performance 1.0 DLL.'
}
if($Test){
    $unit=Join-Path $out 'Unit.exe'
    & $Csc @flags /target:exe "/out:$unit" @src "$PSScriptRoot\tests\Unit.cs"
    if($LASTEXITCODE){throw 'Unit tests failed to compile.'}
    & $unit $Core $managed
    if($LASTEXITCODE){throw 'Unit tests failed.'}
}
if($CheckIntegrations){
    # Optional. Load only trusted, locally installed references from the documented versions.
    $plugins=Join-Path (Split-Path -Parent $Core) 'plugins'
    $shortcuts=@{ TeleportBoats='0.1.9'; TeleportCarts='0.3.1' }
    $fixtures=foreach($name in 'MagicPlugin','ValheimVehicles','TeleportBoats','TeleportCarts'){
        $files=@(Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter "$name.dll")
        if($files.Count -ne 1){throw "Expected one copy of $name.dll under $plugins"}
        if($shortcuts.ContainsKey($name) -and $files[0].VersionInfo.ProductVersion -ne $shortcuts[$name]){
            throw "The optional shortcut test needs $name $($shortcuts[$name]). See BUILD.md or omit -CheckIntegrations."
        }
        $files[0].FullName
    }
    & "$PSScriptRoot\tests\CheckShape.ps1" -Managed $managed -Core $Core
    $runner=Join-Path $out 'Check.exe'
    & $Csc @flags "/r:$Core\Mono.Cecil.dll" /target:exe "/out:$runner" @src "$PSScriptRoot\tests\CommandTest.cs"
    if($LASTEXITCODE){throw 'Integration tests failed to compile.'}
    [IO.File]::WriteAllText("$out\Check.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    & dotnet $runner $Core $managed @fixtures
    if($LASTEXITCODE){throw 'The integration checks failed. Check the versions of the local assemblies.'}
}
