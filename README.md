# Windseal

A free mod tool for the game Where Winds Meet, with source code. Unofficial and fan-made, by snowman12356.

**Mods can get your account banned.** Windseal hides nothing from the game or its anti-cheat.

- Play with or without mods, switch them on and off, set their order, see what clashes, change their keys and presets
- Collect what the game draws, and make mods from it: new pictures, a new shape in Blender, or hiding things
- Its own mod loader for DirectX 12, which runs 3DMigoto-style mods

## What's here

| Folder | |
|---|---|
| `app` | the program (C#, .NET 8, Windows Forms). `Core` has no window code; `Pages`, `Windows` and `Controls` are the window |
| `loader` | the mod loader, `dxgi.dll` (C++). See `loader/README.md` |
| `tests` | see `tests/README.txt` |
| `release-docs` | the README that comes with a download |

## Build

- Program: `dotnet publish app/WwmModTool.csproj -c Release -o <folder>`
- Loader: `loader\build.bat <folder>` (needs the Visual Studio Build Tools with C++)
- Tests: `powershell -ExecutionPolicy Bypass -File tests\run.ps1`

When a source file is added, list it in `app/legal/shipped.txt`. The build says so if it's missing: the uninstaller goes by that list.

## Licence

The program is free to use, change and share, but not to sell: MIT with the Commons Clause (`LICENSE.txt`). The loader and `app/blender.py` are
GPL-3.0-or-later (`loader/LICENSE.txt`). Credits are in `app/legal/CREDITS.txt`. The game and its assets belong to Everstone Studio and NetEase Games.
