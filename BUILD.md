# Reproduce Oathforge Performance 3.7.1

The build uses local references. It does not download dependencies or start Valheim. Use your own installation of the game and BepInEx. Build from the repository root in PowerShell 7 with Visual Studio 2022 Build Tools installed.

## Reference versions

| Component | Version |
| --- | --- |
| Valheim | Windows client 1.0.32 |
| Unity | 6000.0.85.11544624 as reported by BepInEx |
| BepInExPack Valheim | 5.4.2360 with loader 5.4.23.6 |
| C# compiler | Visual Studio 2022 Build Tools, Roslyn 4.14.0-3.26424.7 (a528c90a) |

## Compile and test

Replace both example paths with your local directories. The release uses 38 files under [src](src) and three files under [adaptive](adaptive), sorted together by filename.

~~~powershell
$game = 'D:\Games\Valheim'
$core = 'D:\ValheimProfile\BepInEx\core'
.\build.ps1 -Game $game -Core $core -CheckRelease -Test
~~~

The compiler, references and file bytes affect the deterministic build. Pass `-Csc` to select your compiler. If you need to build against different local references, omit `-CheckRelease` and review the differences.

**Output** · `build/OathforgePerformance.dll`

**SHA256** · `E4A432D4D6141C054E263AB6C9975F9A714810BA227F03FE60055584A781C23F`

## Offline compatibility checks

To test the worker plan, collision buffers, trader checks, compatibility messages and seasonal settings against the reviewed libraries, add `-CheckCompatibility -Python python` to the build command. Use 64-bit Python 3 on Windows. This optional suite runs test programs through the local Mono runtime without launching Valheim.

Use an isolated copy of BepInEx. The runner looks for ValheimRAFT, Valheim Community Patch, TradersExtended and Seasonality in the package folders under `BepInEx/plugins` next to the selected core directory. [The runner](tests/check-compatibility.py) lists the exact folder names and verifies the expected binaries before loading them. A mismatched file stops the test.

Use `-CheckIntegrations` for the optional local integration suite with Python 3, .NET 8 and the corresponding mod fixtures. Pass `-Python` to choose an interpreter. The optional `-VehicleFixture` takes a ValheimRAFT 6.0.4 plugins directory. The optional `-EpicLootFixture` takes the path to an Epic Loot DLL. No third party DLLs are distributed.

## Packaging

[verified.json](verified.json) pins the single DLL to its ZIP location. Use [THUNDERSTORE.md](THUNDERSTORE.md) for the package README. Include [manifest.json](manifest.json), [icon.png](icon.png) and [CHANGELOG.md](CHANGELOG.md) at the ZIP root. Leave out tests, configs, debug files, caches and references.
