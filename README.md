# Windseal (beta)

A free, source-available mod tool for the game Where Winds Meet. Unofficial and fan-made, by snowman12356.

**Mods can get your account banned.** Windseal hides nothing from the game or its anti-cheat.

- Play with or without mods, switch them on and off, set their order, see what clashes, change their keys and presets
- Collect what the game draws, and make mods from it: new pictures, a new shape in Blender, or hiding things
- Its own mod loader for DirectX 12, which runs 3DMigoto-style mods

**Download:** [releases](https://github.com/snowman12356/windseal/releases). **New to modding?** The [illustrated guide](https://snowman12356.github.io/windseal/) makes a first outfit mod, step by step.

## What's here

| Folder | |
|---|---|
| `app` | the program (C#, .NET 10, Windows Forms). `Core` has no window code; `Pages`, `Windows` and `Controls` are the window |
| `loader` | the mod loader, `dxgi.dll` (C++). See `loader/README.md` |
| `tests` | see `tests/README.txt` |
| `release-docs` | the README and the list of changes that come with a download, and the text for the download page |

## Build

- Program: `dotnet publish app/WwmModTool.csproj -c Release -o <folder>`
- Loader: `loader\build.bat <folder>` (needs the Visual Studio Build Tools with C++)
- Tests: `powershell -ExecutionPolicy Bypass -File tests\run.ps1`

When a source file is added, list it in `app/legal/shipped.txt`. The build says so if it's missing: the uninstaller goes by that list.

## Release

`powershell -ExecutionPolicy Bypass -File release.ps1` builds the program and packs everything `app/legal/shipped.txt` names into a folder and a zip.
Before that: raise `<Version>` in `app/WwmModTool.csproj` (`-beta` behind it shows as "beta" everywhere; take it off when it no longer is one), add to `release-docs/CHANGES.txt`, run the tests, and do `tests/SMOKE-TEST.md` in the real game.

## Licence

The program is source-available, not open source: free to use, change and share, but not to sell. That is MIT with the Commons Clause (`LICENSE.txt`).
The loader and `app/blender.py` are open source, GPL-3.0-or-later (`loader/LICENSE.txt`). Credits are in `app/legal/CREDITS.txt`. The game and its assets belong to Everstone Studio and NetEase Games.
