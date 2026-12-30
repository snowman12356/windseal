# Windseal loader

Runs 3DMigoto/GIMI-style mods in Where Winds Meet, DirectX 12. One file, `dxgi.dll`, next to `wwm.exe`.
Copyright (c) 2026 snowman12356. GPL-3.0-or-later (LICENSE.txt). Uses MinHook by Tsuda Kageyu (BSD, `minhook\LICENSE.txt`). The `.ini` format and the ID
formulas are those of 3DMigoto by Chiri, Bo3b Johnson and Ian Munsie. Contains nothing from the older wwm-dx12 loader.

It hides nothing from the game or its anti-cheat. Modding can get an account banned.

## Files
- `src\main.cpp` start, passes everything else on to Windows' own dxgi.dll
- `src\hooks.cpp` the functions of DirectX that are followed, and how the loader gets in; `src\dx.h` those functions by number, and locks
- `src\engine.cpp` what's done for each picture: reading the mods, their keys, drawing on it
- `src\track.cpp` the game's texture tables, buffers and mesh IDs; `src\pipes.cpp` its pipelines and the replaced vertex shaders; `src\lists.h` what each list has set
- `src\draw.cpp` draws a mod in place of the game's mesh; `src\colour.cpp` the yellow and pink of what's picked
- `src\mods.cpp` reads mods, keys, saved presets; `src\version.h` has the version
- `src\pulse.cpp` how it's going, for the log
- `src\hunt.cpp` finding for Windseal, over the shared memory `Local\WwmHuntV1` (its layout is in `hunt.h`); `src\collect.cpp` notes what's asked for while the
  game draws, `src\save.cpp` saves it, `src\freeze.cpp` holds the picture still
- `src\gpu.cpp` loads pictures, meshes and shaders in the background; finished shaders are kept in `wwm_dx12\shaders` in the game folder
- `build.bat <folder>` builds dxgi.dll there (Windseal's own `loader.ps1` does that and writes its checksum down); `built\` holds the last tested one
- `tests\` (this and `built\` aren't in the download) the stand-in game on the game's own DirectX files, a picture compare, a mod reader test, tests of the saved settings (`saved.cpp`), and of `post` lines, damaged mods and faults (`post.cpp`), of what mods and other programs may not do (`limits.cpp`, `conform.cpp`), what the log says when things go wrong (`health.cpp`), small mods

## Settings
Reads `wwm_dx12.ini` (`mods_dir`, `mods_on`, `debug`, `load_dll`), in UTF-8, UTF-16 or this PC's own text format, and so for mods' `.ini` files. Writes `windseal_loader.log` in the game folder.
`load_dll = <whole path>` loads one more DLL into the game, such as ReShade64.dll; one line for each. DirectX 12 with mods on only.
`mesh_ids.ini`, next to `d3dx.ini`, lists meshes that got a new ID in a game update: `old = new`, 8 characters each. It counts for the
`hash` of every `[TextureOverride]`, one step only. Windseal writes it; it's read again on F10.
F10 reloads all mods; `[Hunting] reload_config` in `d3dx.ini` changes the key.

## Limits
The game runs as administrator, and mods come from anyone. So:
- A mod names files only inside `mods_dir` (`modFile` in `common.cpp`), also in `#include`. `..\Other mod\a.dds` is fine, anything outside is left out and logged.
- `.bin` shaders that come with a mod aren't used: the loader makes its own from the `.hlsl`.
- One draw or picture runs at most 100,000 commands, and draws at most 16 million points in place of a mesh; an expression has at most 1,000 parts, an `.ini` 16 MB,
  a stride 2,048 bytes. A section that never ends is switched off and named in the log, also one that a key runs, or that runs after the draw.
- The loader writes only in `wwm_dx12` in the game folder, its log, and `d3dx_user.ini`, and never through a link (`makeOwn`). Links the player put in the mods folder are followed, but never to another computer (`leadsAway`), and not back to a folder they're in (`Trail`).
- The shared memory is only for the person who is signed in and who the game runs as. Since version 11 of its layout `expDir` is where the loader says it saves,
  not where it's told to; `ASK_WHO` answers every 2 seconds at most; only keys nobody types with are watched, and only for a `Windseal.exe`.

## Works
Texture swaps, model swaps, hiding by mesh or shader, `handling = skip`, `draw`/`drawindexed` (also `from_caller`, `auto`),
command lists, `post` lines (after the draw; an `if` around them counts), custom compute shaders, on-screen labels, constants, `global persist`, if/elif/else, `$active`-style
conditions, keys (cycle, toggle, hold), `match_priority`, `match_first_index`, namespaces, replacement vertex shaders
(below). For Windseal: finding by blinking, exporting shapes and pictures, small pictures, live reload,
since 0.3 who wears what, and reading several meshes together (`ASK_WHO`, `ASK_MANY` in `hunt.h`), and since 0.9 meshes
that stay hidden until the player shows them again or the game restarts (`Hidden` in `hunt.h`),
and Freeze frame, which holds the shown picture still while the game goes on (`freezeFrame`).
Since 0.10 what's marked blinks in the frozen picture too: two pictures are taken, with and without it, and shown in turn.
Also since 0.10 a mesh the game uploads in one go with other things gets its ID by reading it back (`askId`, `readIds`), and
the log says what is drawn but can't be listed, each time Windseal asks who wears what (`sayUnlisted`).

Since 0.11 the log also says what is drawn in a way that isn't followed, such as mesh shaders ("not followed:", `sayBlind`), and a pipeline with
a part that isn't known (`stream.h`) is read up to there instead of being skipped.

Since 0.12 pipelines from the game's own cache (`dx12.psolib`) are followed from the moment it's opened. Before, those were missed, and with
them every mesh drawn that way.

## The log
`windseal_loader.log` in the game folder, from the last start; `windseal_loader.1.log` to `.5.log` are the ones before. Windseal's problem report has them all.
Folders of the PC are left out: `<mods>`, `<game>` and `<elsewhere>` stand in for them (`masked` in `common.cpp`), and the game's command line is never written.

- Lines with `! ` say that something is wrong. Look for those first.
- **It went wrong in the loader:** "the loader made a mistake", then `where:` (the place and address), `while:` (which section, mesh or file) and `called from:`.
  `tests\where.py <log or report>` turns places like `dxgi.dll+0x1234` into lines of source. It needs the `dxgi.dll` and `dxgi.pdb` of that very build, so keep
  them in `built\` as `dxgi <version>.dll` and `.pdb`; the log's `build` number says whether they match.
- **How it ended:** "the game closed normally" is the last line of a game that closed by itself. The real game often ends without it, also when nothing is wrong,
  so only a fault in this log or a crash that Windows wrote down says that it crashed.
- **Colours** (0.14, `colour.cpp`): "colouring what's picked: targets of format ..." lists the DXGI formats the game draws a picked mesh into, and which of them get the
  colour. A picked mesh that looks odd instead of yellow or pink means the wrong one was taken: fix `colourTargets`.
- **Hangs:** "no new picture for 10 s" says whether it's the loader that's busy, and with what. The game being minimised looks the same.
- **The graphics card:** "the graphics card was lost", with DirectX's reason.
- After 10 and 30 seconds, then every minute: `running` (pictures, draws, how many of those the loader can't follow or left out), `follows` (what it keeps
  track of, and memory: numbers that only grow are a leak) and `mods` (files and sections that are ready, waiting, broken, or never drawn).
- "isn't followed, though it was asked for": a hook that wasn't switched on, the fault that kept the game's pipeline cache out of sight until 0.12.
- "not drawn by the game so far": a mesh ID that changed in a game update looks like this.

`tests\health.cpp` provokes a fault, a hang, a lost graphics card and a missing file, and checks what the log says.

## Replacement vertex shaders
Put `<the game's shader ID, 16 characters>-vs.dxil` in a folder called `ShaderFixes_DX12`, inside the mod or next to `Mods`.
They have to be compiled for DirectX 12 (DXIL) and take the same inputs as the game's. One is used only where a mod draws a
mesh with that shader; the rest of the game keeps its own. If two have the same ID, the one next to `Mods` wins. They are read
when the game starts, not on F10. One that can't be used is named in the log, with the reason.

`data = 1.0 2.0 3.0` in a `[Resource]` without a file gives a buffer its numbers, as its `format` says; with a format of one byte also `"letters"`.
What `array` has room for beyond them is 0. `blend` takes ADD, SUBTRACT, REV_SUBTRACT, MIN and MAX; `topology` lists and strips of triangles and lines, and points.

## Not yet
What a mod asks for and isn't done is named in the log ("can't be done yet"), and Windseal's check of a mod names it too.
- in `[TextureOverride]` and `[ShaderOverride]`: `match_first_vertex`, `match_vertex_count`, `filter_index`, `checktextureoverride` other than `ib`, `iteration`, `override_byte_stride`,
  `override_vertex_count`, `uav_byte_stride`, `max_executions_per_frame`, `depth_filter`, `partner`, `model`. The section then counts for every draw of its mesh or shader
- in `[CustomShader]`: `hs`, `ds`, `gs`, `sampler`, `depth_...`, `fill` other than solid, and `o0` other than the finished picture
- custom shaders that draw while the game draws a mesh: they draw from `[Present]` and keys only
- `delay` and `transition` in `[Key]`, and `[Preset]` sections
- replacement pixel shaders, and `.hlsl` or `.txt` files in `ShaderFixes_DX12`
- mods in DirectX 11: the game runs there without mods
- `ResourceX = copy ...` / `ref ...`, matching by picture or vertex buffer ID, `[ShaderRegex]`
- `match_first_index` where the game draws a mesh indirectly: the parts can't be told apart there

## Worth knowing
The first constants of a mesh with bones start with where it stands (3 rows of 4). All the pieces one person wears have the
same place, in the world and in the character screen; Windseal goes by that to find a whole outfit.

The game brings its own newer DirectX 12. After a reset it gives every command list its own function table that leads
straight into the graphics driver, so following the shared functions misses nearly every draw. See `ownTable`.

The game makes its big texture table again and again (7 times in the first 3 minutes of play). Places in `g_big` are used
again; 0.1 ran out after 8.

Tests: give every run its own `WWMTOOL_TEST_MEMORY`. Two tests on one name switch each other off.
