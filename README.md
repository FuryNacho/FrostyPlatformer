# FrostyPlatformer
Penguin After All.
A side-scrolling platformer with a penguin protagonist.
Private project — published to GitHub as version control and backup.

## Origin
Started as OlcSideScrollingConsoleGame (.NET Framework 4.7.2, PixelEngine).
Extensively refactored (SOLID principles, 500+ unit tests, clean architecture).
Now on .NET 10 with MonoGame (DesktopGL) as the engine, assets loaded at runtime.

## Controls

| Action | Keyboard | Xbox controller |
|--------|----------|-----------------|
| Move   | Arrow keys | D-Pad |
| Jump   | Up / Space | A |
| Run (power) | Z / B | X |
| Confirm | Space / X / S | A |
| Pause / Cancel | Escape / P | Start |

| Shortcut | Action |
|----------|--------|
| F11 | Toggle fullscreen |

The game window is resizable. The 256×224 native resolution is always preserved
with pillarbox/letterbox — no stretching.

## Assets
Sprites, maps, and audio live under `FrostyPlatformer/Resources/Assets/` and are
version-controlled. Runtime-generated files (settings, high scores) stay local.

## Map format
Maps are stored as Tiled JSON (`.json`) in `Resources/Assets/MapData/Tiled/`.
Each map has the layers `Tiles` (visual) and `Collision` (solid/non-solid).
Objects (energy, enemies, portal) live in the `Objects` layer.

To convert maps from the original format (existing maps are kept; `--overwrite`
replaces them, which removes their objects):
```
cd Tools/ConvertMaps
dotnet run
```

## Building the packages
```
python Tools/build_packages.py artifacts/<new folder>
```
Builds self-contained zip files for Windows x64, Linux x64 and Raspberry Pi (Linux arm64),
plus `SHA256SUMS.txt`. Requires Python, git and a .NET SDK that can build .NET 10. The folder must be
new or empty. The script stops on any warning, and if a package holds anything other
than the version-controlled files, such as save files or logs.

## Checking a download
Put `SHA256SUMS.txt` in the same folder as the zip file.

Windows (PowerShell) — compare the result with the line in `SHA256SUMS.txt`; upper or
lower case does not matter:
```
Get-FileHash PenguinAfterAll-win-x64.zip
```
Linux — should print `OK` after the file name:
```
sha256sum -c SHA256SUMS.txt --ignore-missing
```
A matching sum only shows that the file arrived intact and is the one on the list.
It does not prove who made it.
