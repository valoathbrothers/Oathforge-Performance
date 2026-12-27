# Standalone metadata and transpiler checks. No execution of plugin entry points.
[CmdletBinding()]
param(
  [Parameter(Mandatory)][string]$Game,
  [Parameter(Mandatory)][string]$Core,
  [Parameter(Mandatory)][string]$Cache,
  [string]$Python=(Join-Path $HOME '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'),
  [string]$OutputDirectory=(Join-Path (Split-Path -Parent $PSScriptRoot) 'build'),
  [string]$Csc='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)
$ErrorActionPreference='Stop'
$base=Split-Path -Parent $PSScriptRoot
$out=[IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)).FullName
$runner="$out/ObservedIntegrations.exe"
$m=Join-Path $Game 'valheim_Data/Managed'
$flags=@('/nologo','/deterministic+','/optimize+','/warnaserror+',"/r:$Core/Mono.Cecil.dll","/r:$Core/0Harmony.dll","/r:$Core/BepInEx.dll")
foreach($lib in 'assembly_valheim','assembly_utils','UnityEngine','UnityEngine.CoreModule','UnityEngine.PhysicsModule','netstandard'){
  $flags+="/r:$m/$lib.dll"
}
& $Csc @flags /target:exe "/out:$runner" "$base/src/RailHashes.cs" "$base/src/TraderScan.cs" "$base/src/ShipScratch.cs" "$base/src/RaftReview.cs" "$base/src/ObjectReads.cs" "$PSScriptRoot/ObservedIntegrations.cs"
if($LASTEXITCODE){throw 'Update checks did not compile'}
[IO.File]::WriteAllText("$out/ObservedIntegrations.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
$jotunn=Join-Path (Split-Path -Parent $Core) 'plugins/ValheimModding-Jotunn/Jotunn.dll'
if((Get-FileHash -LiteralPath $jotunn -Algorithm SHA256).Hash -cne '14EC62013295BA8C7F01FD4548B4FBCCFD7C3947FEB1B1A813F291EC384C72EC'){throw 'Recheck Jotunn'}
foreach($v in '5.1.4','6.0.4'){
    $mod=if($v -eq '5.1.4'){'0.52.1'}else{'0.52.2'}
    $vehicle="$Cache/zolantris-ValheimRAFT/$v/plugins"
    $traders="$Cache/shudnal-TradersExtended/2.0.6/TradersExtended.dll"
    $patch="$Cache/MidnightMods-ValheimCommunityPatch/$mod/plugins/ValheimCommunityPatch.dll"
    $expected=if($v -eq '5.1.4'){
        '021BB45FC0B155070658448E32988E42F5B21066F60F3BA908EBE0BDCA4D520B',
        '1E15930B847EE447E23831A67CDF1ABA7DA039547AA7AA347899AB10E523FEDD',
        '221617B332CE86560AFC00617B400E1EC097953D203624A51EA404CAE3F7CE14'
    } else {
        '45C2E11788B0BF1AACF79789D990ED2BFF184D07701EB26AE8FC73D2EF7B93F0',
        '5425A84A46191F2BB02912F850E30188358936466E425C1504214291EF57F2D4',
        '8BC141553D4CB1D8CC7C8A3C077E35246D2D89A990CC6737AD22BE517F435981'
    }
    $expected+='C973C480C91B563D802F489786F0360A775378C9EAF1D7D892C6D7E3BB783391'
    $index=0
    foreach($ref in "$vehicle/ValheimVehicles.dll","$vehicle/ValheimRAFT.dll",$patch,$traders){
        if((Get-FileHash -LiteralPath $ref -Algorithm SHA256).Hash -cne $expected[$index++]){
            throw "Recheck fixture $(Split-Path $ref -Leaf)"
        }
    }
    & dotnet $runner $Core $m $traders "$vehicle/ValheimVehicles.dll" "$vehicle/ValheimRAFT.dll" $v $patch $jotunn
    if($LASTEXITCODE){throw "Changed RAFT $v"}
}
$rail="$out/RailHashTests.exe"
& $Csc @flags /target:exe "/out:$rail" "$base/src/RailHashes.cs" "$base/src/TraderScan.cs" "$base/src/ShipScratch.cs" "$base/src/RaftReview.cs" "$PSScriptRoot/RailHashTests.cs"
if($LASTEXITCODE){throw 'Rail checks did not compile'}
[IO.File]::WriteAllText("$out/RailHashTests.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
& dotnet $rail $Core $m "$Cache/zolantris-ValheimRAFT/6.0.4/plugins"
if($LASTEXITCODE){throw 'Rail checks failed'}
& $Csc @flags /target:exe "/out:$out/EmitProbe.exe" "$PSScriptRoot/EmitProbe.cs"
if($LASTEXITCODE){throw 'Probe emitter failed to compile'}
foreach($scenario in 'good','alias','mixed'){
    $dir=[IO.Directory]::CreateDirectory("$out/synthetic/$scenario").FullName
    $define=@{good='GOOD';alias='ALIAS_CHANGED';mixed='WRONG_VERSION'}[$scenario]
    & $Csc @flags /target:library "/define:$define" "/out:$dir/SyntheticProbe.dll" "$PSScriptRoot/SyntheticRaft.cs"
    if($LASTEXITCODE){throw 'Companion probe failed to compile'}
    & "$out/EmitProbe.exe" $Core $m $dir
    if($LASTEXITCODE){throw 'Probe generation failed'}
    if($scenario -eq 'good'){
        & $Csc @flags /target:library /define:HOST "/r:$dir/ValheimVehicles.dll" "/out:$dir/ValheimRAFT.dll" "$PSScriptRoot/SyntheticRaft.cs"
        if($LASTEXITCODE){throw 'Host probe failed to compile'}
    }else{
        Copy-Item -LiteralPath "$out/synthetic/good/ValheimRAFT.dll" -Destination "$dir/ValheimRAFT.dll" -Force
    }
    & dotnet $runner $Core $m synthetic $dir $scenario
    if($LASTEXITCODE){throw "Desktop synthetic probe failed for $scenario"}
    & $Python -I -B "$PSScriptRoot/check-mono.py" 2.0.1 --runner $runner --game $Game --core $Core --cache $Cache --synthetic $scenario
    if($LASTEXITCODE){throw "Mono synthetic probe failed for $scenario"}
}
$costs=Join-Path $out 'RouteCosts.exe'
& $Csc @flags /target:exe "/out:$costs" "$base/src/ShipScratch.cs" "$base/src/RaftReview.cs" "$PSScriptRoot/RouteCosts.cs"
if($LASTEXITCODE){throw 'Could not compile ship storage checks'}
[IO.File]::WriteAllText("$out/RouteCosts.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"},"configProperties":{"System.Runtime.TieredCompilation":false}}}')
& dotnet $costs $Core $m
if($LASTEXITCODE){throw 'Desktop storage check failed'}
& $Python -I -B "$PSScriptRoot/check-mono.py" 2.0.1 --runner $costs --game $Game --core $Core --cache $Cache --costs
if($LASTEXITCODE){throw 'Mono storage check failed'}
