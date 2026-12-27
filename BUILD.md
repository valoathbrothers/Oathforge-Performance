# Reproduce Oathforge Performance 3.0.0

Use your own Valheim and BepInEx installation. No game files, other mods or reference libraries are included. The script builds offline and does not launch Valheim or install the DLL.

## Reference versions

| Component | Version |
| --- | --- |
| Valheim | Windows client 1.0.32 |
| Unity | 6000.0.85.11544624 as reported by BepInEx |
| BepInExPack Valheim | 5.4.2360 with loader 5.4.23.6 |
| C# compiler | Visual Studio 2022 Build Tools, Roslyn 4.14.0-3.26424.7 (a528c90a) |

## Compile and test

From the repository root in PowerShell 7, replace the two example paths with the game directory and the directory containing `BepInEx.dll`.

```powershell
$game = 'D:\Games\Valheim'
$core = 'D:\ValheimProfile\BepInEx\core'
.\build.ps1 -Game $game -Core $core -CheckRelease -Test
```

The script compiles all 29 C# files in [src](src) in filename order. `-Csc` selects another path to the .NET Framework Roslyn compiler. `-CheckRelease` verifies the output against the tested SHA-256. Different compilers or reference versions may produce different bytes.

| File | Expected SHA-256 |
| --- | --- |
| `build/OathforgePerformance.dll` | `4EB4563D8F7722693F70CA46DC2ACDFE6108C0D8A6E6E86A0B40391BC4214330` |

The standard check runs the unit, integration ownership and frame queue tests. The tests use local game and loader references. They do not measure GPU timing or require a running world.

## Optional mod fixtures

Use only trusted, isolated test fixtures. These checks may load the supplied assemblies. The following example assumes a reviewed test installation.

```powershell
$plugins = Join-Path (Split-Path -Parent $core) 'plugins'
$epic = Join-Path $plugins 'RandyKnapp-EpicLoot\EpicLoot.dll'
.\build.ps1 -Game $game -Core $core -CheckRelease -Test -CheckIntegrations -EpicLootFixture $epic
```

The optional integration suite needs .NET 8, Mono.Cecil and one matching copy of each tested plugin under the sibling `plugins` directory. The reference set used AdventureBackpacks 2.4.12, MagicPlugin 2.2.2, ValheimRAFT 5.1.4, TeleportBoats 0.1.9, TeleportCarts 0.3.1, Traders Extended 2.0.6 and Epic Loot 0.16.4. `-CheckIntegrations` also compiles a standalone getter test. It does not run that executable automatically. `-EpicLootFixture` runs the separate handler proof.

## Distribution

Only `OathforgePerformance.dll` belongs in `BepInEx/plugins`. Leave test programs and references out of the package. [verified.json](verified.json) identifies the tested DLL inside the ZIP. [THUNDERSTORE.md](THUNDERSTORE.md) supplies the package README. See the [review guide](REVIEW.md) and [test results](BENCHMARKS.md).
