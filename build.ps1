# Oathforge Performance 3.7.1. Build locally without installing or launching Valheim.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$Core,
    [string]$Csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe',
    [string]$OutputDirectory=(Join-Path $PSScriptRoot 'build'),
    [Alias('CheckRelease')][switch]$CheckCandidate,
    [switch]$Test,
    [switch]$CheckIntegrations,
    [switch]$CheckCompatibility,
    [string]$Cache=(Join-Path $env:APPDATA 'Thunderstore Mod Manager/DataFolder/Valheim/cache'),
    [string]$Python='python',
    [string]$EpicLootFixture,
    [string]$VehicleFixture
)
$ErrorActionPreference='Stop'
$expected='E4A432D4D6141C054E263AB6C9975F9A714810BA227F03FE60055584A781C23F'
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
$shared=Join-Path $PSScriptRoot 'adaptive'
if($CheckCandidate -and $src.Count -ne 38){throw 'Expected 38 local 3.7.1 adaptive candidate sources.'}
$recovery=@(Get-ChildItem -LiteralPath $shared -File -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
if($recovery.Count -ne 3){throw 'Expected three shared recovery sources.'}
$src=@(($src+$recovery) | Sort-Object { [IO.Path]::GetFileName($_) })
$flags=@('/nologo','/deterministic+','/optimize+','/warnaserror+')+@($inputs | ForEach-Object {"/r:$_"})
$out=[IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)).FullName
$dll=Join-Path $out 'OathforgePerformance.dll'
& $Csc @flags /target:library "/out:$dll" @src
if($LASTEXITCODE){throw 'Plugin compilation failed.'}
$hash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
Write-Output "SHA-256 $hash"
if($CheckCandidate){
    if($hash -cne $expected){throw 'The DLL differs from the release. Check the compiler and reference versions in BUILD.md.'}
    Write-Output 'Verified the Oathforge Performance 3.7.1 offline DLL.'
}
if($Test){
    $unit=Join-Path $out 'Unit.exe'
    & $Csc @flags /target:exe "/out:$unit" @src "$PSScriptRoot\tests\Unit.cs" "$PSScriptRoot\tests\PackGuardTests.cs"
    if($LASTEXITCODE){throw 'Unit tests failed to compile.'}
    & $unit $Core $managed
    if($LASTEXITCODE){throw 'Unit tests failed.'}
    $leases=Join-Path $out 'FrameLeaseTests.exe'
    & $Csc @flags /target:exe "/out:$leases" "$PSScriptRoot\src\FrameLease.cs" "$PSScriptRoot\tests\FrameLeaseTests.cs"
    if($LASTEXITCODE){throw 'Frame lease checks did not compile'}
    & $leases
    if($LASTEXITCODE){throw 'Frame lease checks failed'}
}
if($CheckCompatibility){
    # Run against explicitly selected, hash-checked fixtures without starting the game.
    foreach($suite in 'SceneryTests','ContactTests40','FieldPolicyTests','SeasonalTests'){
        $exe=Join-Path $out "$suite.exe"
        & $Csc @flags /target:exe "/out:$exe" @src "$PSScriptRoot\tests\$suite.cs"
        if($LASTEXITCODE){throw "$suite did not compile"}
        & $Python -I -B "$PSScriptRoot\tests\check-compatibility.py" $exe $Game $Core
        if($LASTEXITCODE){throw "$suite checks failed"}
    }
}
if($VehicleFixture){
    $folder=(Resolve-Path -LiteralPath $VehicleFixture).Path
    $runner=Join-Path $out 'VehicleFixture.exe'
    & $Csc @flags "/r:$Core\Mono.Cecil.dll" /target:exe "/out:$runner" @src "$PSScriptRoot\tests\VehicleFixture.cs"
    if($LASTEXITCODE){throw 'Vehicle fixture compile failed'}
    [IO.File]::WriteAllText("$out/VehicleFixture.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    & dotnet $runner $Core $managed $folder
    if($LASTEXITCODE){throw 'Vehicle fixture checks failed'}
}
if($EpicLootFixture){
    # Explicit trusted Epic Loot 0.16.4 fixture. Never search live profiles.
    $fixture=(Resolve-Path -LiteralPath $EpicLootFixture).Path
    $runner=Join-Path $out 'EpicProofTests.exe'
    & $Csc @flags "/r:$Core\Mono.Cecil.dll" /define:OFFLINE_PROOF /target:exe "/out:$runner" @src "$PSScriptRoot\tests\EpicProofTests.cs"
    if($LASTEXITCODE){throw 'Epic Loot checks did not compile.'}
    [IO.File]::WriteAllText("$out\EpicProofTests.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    & dotnet $runner $Core $managed $fixture
    if($LASTEXITCODE){throw 'Epic Loot checks failed.'}
}
if($CheckIntegrations){
    & $Csc @flags /target:exe "/out:$out\RebuildTests.exe" @src "$PSScriptRoot\tests\RebuildTests.cs"
    if($LASTEXITCODE){throw 'Getter tests failed to compile'}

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
    & $Csc @flags "/r:$Core\Mono.Cecil.dll" /target:exe "/out:$testHooks" @src "$PSScriptRoot\tests\ObservedIntegrations.cs"
    if($LASTEXITCODE){throw 'The trader and ship tests did not compile'}
    [IO.File]::WriteAllText("$out\ObservedIntegrations.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    & dotnet $testHooks $Core $managed @optional
    if($LASTEXITCODE){throw 'Trader or ship checks failed'}

    & "$PSScriptRoot\tests\CheckUpdates.ps1" -Game $Game -Core $Core -Cache $Cache -Csc $Csc -OutputDirectory $out -Python $Python
    & "$PSScriptRoot\tests\CheckObjectReads.ps1" -Game $Game -Core $Core -Cache $Cache -Csc $Csc -OutputDirectory (Join-Path $out 'object-tests') -Python $Python
    foreach($version in '2.0.0','2.0.1'){
        & $Python -I -B "$PSScriptRoot\tests\check-mono.py" $version --runner "$out\RebuildTests.exe" --game $Game --core $Core --cache $Cache
        if($LASTEXITCODE){throw "Mono review failed for Warfare $version"}
    }
}
