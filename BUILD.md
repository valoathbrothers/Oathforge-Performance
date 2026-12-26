# Build Oathforge Performance 2.0

The package is **2.0.0**. BepInEx reports internal build **0.1.9**. Use the corresponding source snapshot to reproduce the plugin.

## Reference build

| Component | Tested version |
| --- | --- |
| Client | Valheim 1.0.32 on 64-bit Windows |
| Unity | 6000.0.85f2 |
| BepInExPack Valheim | 5.4.2360 with loader 5.4.23.6 |
| Compiler | Visual Studio 2022 Build Tools, Roslyn 4.14.0-3.26424.7 (a528c90a) |

Use your own local installation of Valheim and BepInEx. The build reads `0Harmony` and `BepInEx` from the profile's `BepInEx/core` folder. It reads `assembly_valheim`, `assembly_utils`, `SoftReferenceableAssets`, `netstandard`, `UnityEngine` and Unity's Core, Physics and AI modules from `valheim_Data/Managed`.

## Compile and verify

Open PowerShell in the repository root and replace the two example paths. The first folder contains `valheim.exe`. The second contains `BepInEx.dll`.

```powershell
$game = 'D:\SteamLibrary\steamapps\common\Valheim'
$core = 'D:\ValheimProfile\BepInEx\core'
.\build.ps1 -Game $game -Core $core -CheckRelease -Test
```

[build.ps1](build.ps1) compiles the 26 files in [src](src) in filename order. It creates `build/OathforgePerformance.dll` and, with `-Test`, separate offline test programs. It does not install the plugin, launch the game or open saves. Use `-Csc` to select a different path to the .NET Framework Roslyn compiler.

**Expected SHA-256 for the packaged plugin**

```text
937B89B2C7328E5EF53610FA8A84E2579414048D85DB84EE1D55FA98F20D2AF5
```

`-CheckRelease` fails on a different hash. Compare the compiler, reference DLLs and original source bytes before investigating a mismatch. For development builds you can omit this check. To inspect the DLL extracted from the distribution ZIP, run the following from its extracted root.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath '.\plugins\OathforgePerformance.dll'
```

## Offline tests

[Unit.cs](tests/Unit.cs) exercises terrain scheduling, navigation, object data, inputs, equipment buffers, scheduling conditions and fallback paths. The reference run passed 263,300 checks. [FrameLeaseTests.cs](tests/FrameLeaseTests.cs) exercises 570,284 state transitions and assertions, including external changes, failed writes and release on loss of eligibility. These tests use the game and loader references listed above. They require no gameplay mods.

### Optional integration checks

The following command also inspects specific game methods and supported plugin versions. Use a **separate test profile** with trusted local assemblies. It requires the .NET 8 runtime, `Mono.Cecil.dll` from BepInEx and one copy of each of these DLLs in the profile's `BepInEx/plugins` tree.

| File | Tested version |
| --- | --- |
| `MagicPlugin.dll` | 1.0.0 |
| `AdventureBackpacks.dll` | 2.4.12.0 |
| `ValheimVehicles.dll` | 3.7.2 (ValheimRAFT 5.1.4) |
| `TradersExtended.dll` | 2.0.6 |
| `TeleportBoats.dll` | 0.1.9 |
| `TeleportCarts.dll` | 0.3.1 |

```powershell
.\build.ps1 -Game $game -Core $core -CheckRelease -Test -CheckIntegrations
```

[CheckShape.ps1](tests/CheckShape.ps1) reads module metadata and method instructions. [CommandTest.cs](tests/CommandTest.cs) loads assemblies with .NET, checks the original paths and tests deliberately changed instruction lists in memory. [ObservedIntegrations.cs](tests/ObservedIntegrations.cs) verifies the ship and trader method shapes, fallback on changed branches, collision handling and nested buffer usage. Its 350,118 assertions use locally installed assemblies. No third-party plugin binaries are included here.

The shortcut test specifically exercises the newer idle-input path. The older boat 0.1.8 and cart 0.3.0 builds do not provide the same test inputs. Omit `-CheckIntegrations` if you lack a matching profile. A declined optimization or an unmatched test input alone does not establish gameplay incompatibility.
