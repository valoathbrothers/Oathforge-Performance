# Reproduce Oathforge Performance 3.7.0

The build uses local references. It does not download dependencies or start Valheim. Use your own installation of the game and BepInEx. Build from the repository root in PowerShell 7 with Visual Studio 2022 Build Tools installed.

## Reference versions

| Component | Version |
| --- | --- |
| Valheim | Windows client 1.0.32 |
| Unity | 6000.0.85.11544624 as reported by BepInEx |
| BepInExPack Valheim | 5.4.2360 with loader 5.4.23.6 |
| C# compiler | Visual Studio 2022 Build Tools, Roslyn 4.14.0-3.26424.7 (a528c90a) |

## Compile and test

Replace both example paths with your local directories. The release uses 32 files under [src](src) followed by the three files under [adaptive](adaptive). Each group uses filename order.

~~~powershell
$game = 'D:\Games\Valheim'
$core = 'D:\ValheimProfile\BepInEx\core'
.\build.ps1 -Game $game -Core $core -CheckRelease -Test
~~~

The compiler, references and file bytes affect the deterministic build. Pass `-Csc` to select your compiler. If you need to build against different local references, omit `-CheckRelease` and review the differences.

**Output** · `build/OathforgePerformance.dll`

**SHA256** · `726E0FDF1F716421AB4F2DC85648648941B350BCFF68B9CBE113153BF0EFB8D3`

Use `-CheckIntegrations` for the optional local integration suite with Python 3, .NET 8 and the corresponding mod fixtures. Pass `-Python` to choose an interpreter. The optional `-VehicleFixture` takes a ValheimRAFT 6.0.4 plugins directory. The optional `-EpicLootFixture` takes the path to an Epic Loot DLL. No third party DLLs are distributed.

## Packaging

[verified.json](verified.json) pins the single DLL to its ZIP location. Use [THUNDERSTORE.md](THUNDERSTORE.md) for the package README. Include [manifest.json](manifest.json), [icon.png](icon.png) and [CHANGELOG.md](CHANGELOG.md) at the ZIP root. Leave out tests, configs, debug files, caches and references.
