# Oathforge Performance 0.1.9. Build locally without installing or launching Valheim.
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
$expected='937B89B2C7328E5EF53610FA8A84E2579414048D85DB84EE1D55FA98F20D2AF5'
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
if($CheckRelease -and $src.Count -ne 26){throw 'Expected 26 reviewed 0.1.9 source files.'}
$flags=@('/nologo','/deterministic+','/optimize+','/warnaserror+')+@($inputs | ForEach-Object {"/r:$_"})
$out=[IO.Directory]::CreateDirectory($OutputDirectory).FullName
$dll=Join-Path $out 'OathforgePerformance.dll'
& $Csc @flags /target:library "/out:$dll" @src
if($LASTEXITCODE){throw 'Plugin compilation failed.'}
$hash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
Write-Output "SHA-256 $hash"
if($CheckRelease){
    if($hash -cne $expected){throw 'The DLL differs from the package. Check the compiler and reference versions in BUILD.md.'}
    Write-Output 'Verified the Oathforge Performance 0.1.9 DLL.'
}
if($Test){
    $unit=Join-Path $out 'Unit.exe'
    & $Csc @flags /target:exe "/out:$unit" @src "$PSScriptRoot\tests\Unit.cs"
    if($LASTEXITCODE){throw 'Unit tests failed to compile.'}
    & $unit $Core $managed
    if($LASTEXITCODE){throw 'Unit tests failed.'}
    $leases=Join-Path $out 'FrameLeaseTests.exe'
    & $Csc @flags /target:exe "/out:$leases" "$PSScriptRoot\src\FrameLease.cs" "$PSScriptRoot\tests\FrameLeaseTests.cs"
    if($LASTEXITCODE){throw 'Frame lease checks did not compile'}
    & $leases
    if($LASTEXITCODE){throw 'Frame lease checks failed'}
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

    $optional=foreach($name in 'TradersExtended','ValheimVehicles'){
        $matchesForName=@(Get-ChildItem -LiteralPath $plugins -File -Filter "$name.dll" -Recurse)
        if($matchesForName.Count -ne 1){throw "The optional checks need one instance of $name.dll"}
        $matchesForName[0].FullName
    }
    $testHooks=Join-Path $out 'ObservedIntegrations.exe'
    & $Csc @flags "/r:$Core\Mono.Cecil.dll" /target:exe "/out:$testHooks" "$PSScriptRoot\src\TraderScan.cs" "$PSScriptRoot\src\ShipScratch.cs" "$PSScriptRoot\tests\ObservedIntegrations.cs"
    if($LASTEXITCODE){throw 'The trader and ship tests did not compile'}
    [IO.File]::WriteAllText("$out\ObservedIntegrations.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    & dotnet $testHooks $Core $managed @optional
    if($LASTEXITCODE){throw 'Trader or ship checks failed'}
}
