# Every control in Windseal, and what it does

Made from the source of 1.8.0. The "map" suite in `stress.ps1` compares this file with the source: a button that isn't listed here,
or a line here whose button is gone, fails the test. Names in `code` are the exact words on the control.

"Suites" are the tests that already use it with real answers. every, spam, huntspam, badinput, idfix, missing and cleanup are run by
`stress.ps1`, the others by `run.ps1`. On top of what's named here, "every" clicks everything it can reach 20 times in a row.

## The window (MainForm)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Play` | menu | `Go("Play")`, then `PlayPage.Open` > `LoadHealth` | pages, spam |
| `My mods` | menu | `Go`, then `ModsPage.Open` > `LoadMods` | pages, spam |
| `Library` | menu | `Go`, then `LibraryPage.Open` > `LoadLibrary` | library, spam |
| `Make a mod` | menu | `Go`, then `MakePage.Open` > `Step` | make, spam |
| `Tools` | menu | `Go`, then `ToolsPage.Open` > `LoadFolders` | tools, spam |
| anywhere in the window | drop zone | zip, rar, 7z or folder: `ModsPage.Install` > `Mods.Install`. `.glb`: `ChangeStep.TakeShape` | drop, badinput |
| Library page | drop zone | png, jpg or bmp: `LibraryPage.DropTarget` > `SwapPicture` | library |

## Play (PlayPage)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Play with mods` | button | `Launch(true)`: ban warning, `Mods.Fix`, `Order.Apply`, `Game.SetLoader`, `Extras.Ready`, `RunBefore`, `Game.Launch` | pages, whenplay, spam, missing |
| `Play without mods` | button | `Launch(false)`: `Game.SetLoader` renames dxgi.dll to dxgi.dll.off, then `Game.Launch` | pages, spam |
| `Set up…` | button | `SetUp` > SetupWindow. Only there while something is missing or the mod loader is old; opens by itself the first time | setup |
| `Mods look right` | button | keeps `Game.Build` as `LastBuild` | pages |
| `Back up now` | button | `Backups.Make` | pages, backup, spam |
| `Restore a backup…` | button | `Restore` > `Backups.Restore` | pages, backup |
| `Change DirectX version…` | button | `Game.PickDirectX`, opens Steam's properties window | pages |

## My mods (ModsPage)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| switch in the list | toggle | `Flip` > `Mods.Set`, `Order.Apply`, `Reload` | mods, spam, badinput |
| double click on a mod | mouse | `Flip` | menu |
| click on a mod | mouse | `ShowKeys` | keys |
| crossed swords | button | `ShowClashes` > ConflictWindow | order |
| dragging a mod | drag and drop | `Reorder` > `Order.Move` | order |
| column heads | button | `SortBy` | order |
| `Reload in game` | card | `MainForm.Reload` > `Hunter.Reload`. Only there while the game is connected | live, huntspam |
| `Removed mods` | card | `Empty` > `Mods.Purge`, deletes for good. Only there when there are any | pages, cleanup |
| Drop mods here | click | `PickMod` > `Install` | drop |
| Search | text | `ShowMods` | order, spam |

Right click on a mod, or `More  ▾` in the keys panel:

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Turn on or off` | menu | `Flip` | pages, menu |
| `Rename…` | menu | `RenameMod` > `Mods.Move` | rename |
| `Presets…` | menu | `OpenPresets` > PresetWindow | windows |
| `Keys` | menu | `ShowKeys` | keys |
| `Show conflicts` | menu | `ShowClashes` | order |
| `Move up` | menu | `Step1(-1)` > `Order.Move` | order, spam |
| `Move down` | menu | `Step1(1)` > `Order.Move` | order, spam |
| `Group…` | menu | `PutInGroup` > `Mods.Move` | pages |
| `Edit pictures` | menu | `ModMaker.OpenMod` | pictures |
| `Edit .ini` | menu | `Edit` > IniEditor | windows |
| `Open folder` | menu | `Shell.Open` | pages |
| `More` | menu | opens the rest | menu |
| `Add an on/off key…` | menu, button | `AddKeyTo` > `Mods.AddKey` | keys, badinput |
| `Check for mistakes` | menu | `CheckOne` > `Mods.Check` | pages |
| `Make a copy…` | menu | `CopyMod` > `Mods.Duplicate` | pages |
| `Pack to share…` | menu | `PackMod` > `Mods.Pack` | pages |
| `Fix its mesh ID…` | menu | `FixId` > `MeshIds.Change` (all mods) or `Mods.SwapId` (this mod) | meshids, idfix |
| `Changed mesh IDs…` | menu | `ShowIds` > MeshIdWindow > `MeshIds.Undo` | meshids |
| `Remove` | menu | `RemoveMod` > `Mods.Remove`, moves it to Removed mods | pages |

Keys panel (KeyPane, KeyRow):

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| a key | click, then press the new key | `ChangeKey` > `ModKeys.Change` | keys, badinput |
| name or pencil | click | `RenameMod` | rename |
| picture | click | `Shell.Open` | picture |
| ✕ | click | `KeyPane.Shut` | keys |

## Library (LibraryPage)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Start collecting` | toggle | `Collect` > `Hunter.Export`, `Library.Add` | library, huntspam |
| Sort | dropdown | `SortAssets` | library |
| `On screen now` | tick box | `ShowAssets`; in step 1 `Tick` | library, live |
| Search | text | `ShowAssets` | library, biglib |
| things on the wall | click, double click | `LibraryButtons`; double click `UseAssets` | library |
| `Use it  →` | button | `UseAssets` > `Library.Use` | library |
| `Swap its picture…` | button | `SwapPicture` > `Library.Swap` | library, safe |
| `Edit in Blender` | button | `UseAssets`, then `ChangeStep.OpenBlender` | library |
| `Blink it in the game` | button | `ShowInGame` > `Hunter.Blink` | library |
| `Name it…` | button | `NameThing`, kept in settings | library, live |
| `Delete…` | button | `Library.Delete`, then `Library.Sweep` | library, cleanup |

## Make a mod, step 1 (FindStep)

The three steps at the top are clickable: `MakePage.Step`.

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Start` | button | `Main1` > `LiveGame.GoLive` > `Hunter.Start`; later also Something else…, Get it, Try again, It's off now, It's on now | live, huntspam, missing |
| `Get my character` | button | `Character` > `Hunter.Export(Who, Many)` > CharacterWindow | character |
| `Grab my outfit` | button | `Outfit` > `Watch` | hunttest |
| `Yes, it's blinking` | button | `Finder.Answer(true)` | find, live, huntspam |
| `No` | button | `Finder.Answer(false)` | find, live, huntspam |
| `Cancel` | button | `StopHunt` > `Hunter.Stop`; in questions it closes them | live, huntspam |
| `Show the full list` | tick box | `Fill` | live, huntspam |
| `More options` | tick box | `Buttons` | live |
| `Get their pictures  →` | button | `Export` > `Hunter.Export`; shown as Get it or Get all | live |
| `Hide it` | button | `HideIt` > `Hiding.Make` | hide |
| `Deselect all` | button | `Mark` | live |
| `Copy ID` | button | clipboard | live |
| `Blink what I select` | tick box | `Picked` > `Hunter.Blink` | live |
| Show only new things | button | sets `baseline` | live |
| `Sort again` | button | `Fill` | live |
| ✕ on a picked thing | click | `Mark` | live |

## Make a mod, step 2 (ChangeStep)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| picture set | dropdown | `LoadGallery` | make |
| `Next  →` | button | `Step(3)` | make |
| `Show everything` | tick box | `ShowCards` | make |
| `Open folder` | button | `Shell.Open` | make |
| `Remove these` | button | `RemoveSet` > `Bin.Send`, Recycle Bin | make |
| `Start over` | button | `MakePage.StartOver` | make |
| `Hide parts…` | button | `HideParts` > HideWindow > `Hiding.Save` | hide |
| `Edit its shape in Blender` | button | `OpenBlender` > `Shapes.FindBlender`, `Shapes.Script`, starts Blender | make, missing |
| `Use a .glb file…` | button | `TakeShape` > `GameMesh.ReadGlb` | make |
| `Use my edited shape` | tick box | read by `Shape` | make |
| a picture | click | opens it in the paint program, or Windows' own | make, missing |
| tick box on a picture | tick box | read by `Ticked` | make |

## Make a mod, step 3 (FinishStep)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| Name, Group | text, dropdown | read by `Build` | make |
| `Make the mod` | button | `Build` > `ModMaker.MakeMod`, or `ModMaker.SaveBack` as Save into the mod | make |

## Tools (ToolsPage)

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Check all mods` | card | `CheckAll` > `Mods.Check` | tools |
| `New empty mod…` | card | `NewEmpty` > `Mods.Blank` | tools |
| `Loader log` | card | `LoaderLog` > `Shell.Open` | tools |
| `PNG → DDS…` | card | `ToDds` > `TextureFile.ToDds` | tools |
| `DDS → PNG…` | card | `ToPng` > `TextureFile.DdsToPng` | tools |
| `When you play…` | card | `WhenPlaying` > `LoaderIni.SetDlls`, `Extras.Ready` | whenplay |
| `Mods` | card | `Folders.UseMods` | tools, safe |
| `Pictures` | card | `TexturesDir` | tools |
| `Library` | card | `LibraryDir` | tools |
| `Backups` | card | `BackupsDir` | tools |
| `Removed mods` | card | `RemovedDir` | tools |
| `Game` | card | `PickGame` > `PlayPage.UseGame` | tools, versions |
| `Paint program` | card | `Paint` | tools |
| `Blender` | card | `Blender` | tools |
| `Reset` | button | back to the default folder or program | tools |
| `Licence and credits…` | link | LegalWindow | legal |
| `Uninstall…` | link | `RemoveWindseal` > UninstallWindow > `Uninstall.Run` | uninstui |

## Small windows

| Control | Kind | What it runs | Suites |
|---|---|---|---|
| `Change…` | button, set up | picks the game or the mods folder | setup |
| `Set up` | button, set up | `Setup.Run`; says Done afterwards | setup |
| `Not now` | button, set up | closes it | setup |
| `Pick…` | button, in questions | file window | whenplay |
| `Save` | button, .ini editor | `SaveNow` | windows, badinput |
| `Last version` | button, .ini editor | `Previous` | windows, idfix |
| file list, Find | dropdown, text, .ini editor | `Open`, `FindNext` | windows |
| preset values | buttons | `Presets.Set`, `Reload` | windows |
| `Let ` | button, conflicts, with the mod's name | `Reorder` | order |
| `Turn off ` | button, conflicts, with the mod's name | `Mods.Set` | order |
| file and line | links, conflicts | IniEditor at that line | order |
| `Undo` | button, changed mesh IDs | `MeshIds.Undo` | meshids |
| the figure | drag, wheel, click | `PartView`: turn, zoom, `Toggle` | hide, character |
| `Smaller pieces` | tick box, hide parts | `PartView.Small` | hide |
| `See it without them` | tick box, hide parts | `PartView.Without` | hide |
| `Hide nothing` | button, hide parts | `PartView.Clear` | hide |
| `Done` | button, hide parts | `Hiding.Save` | hide |
| `Get it  →` | button, my character | `Export` | character |
| `Someone else` | button, my character | the next person | character |
| `Pick nothing` | button, my character | `PartView.Clear` | character |
| Keep my mods, Remove my mods | radio buttons, uninstall | `Uninstall.Make`; the mod loader goes either way | uninst, uninstui |
| Also remove my pictures, library and backups | tick box, uninstall | `Uninstall.Make` | uninstui |
| `Uninstall` | button, uninstall | `Uninstall.Run` | uninstui |
| page | dropdown, licence | `Legal.Text` | legal |

## Keys in Windseal

| Keys | Where | What it runs |
|---|---|---|
| F2 | My mods | `RenameMod` |
| Ctrl+F | My mods, Library, .ini editor | goes to the search box |
| Esc | My mods | empties the search, else closes the keys panel; stops a drag |
| Alt+Up, Alt+Down | My mods | `Step1` |
| Esc | Make a mod, step 1 | `FindStep.Back` |
| Left, Right | the three steps | `Step` |
| arrows, Enter, Ctrl+A, Ctrl/Shift+click | Library wall | picks, opens |
| Enter, Space | buttons, cards, menu | the same as a click |
| Ctrl+S, Ctrl+A, Enter in Find | .ini editor | save, select all, next |
| Esc | small windows | closes them |

## Keys in the game (loader, `loader\src\mods.cpp`)

| Keys | What it does |
|---|---|
| F10, without Ctrl, Alt or Shift | reads all mods again. `[Hunting] reload_config` in d3dx.ini changes it |
| a mod's own `[Key...]` | whatever the mod says. Numpad keys only do something when a mod uses them (`VK_NUMPAD0` to `9`) |

Windseal has no Numpad keys of its own, and draws no panel over the game. In the game you only see blinking, and labels a mod brings along.

## Names from the test request that Windseal doesn't use

| Asked for | What it is here |
|---|---|
| WhereWindsMeet.exe | `wwm.exe` |
| Hunter mode | Make a mod, `Start` and `Cancel` |
| Hash Updater | `Fix its mesh ID…` |
| `.bak` backup | a dated copy in `Ini history\<mod>\<file>\`; Last version in the .ini editor brings it back |
| Clear Dumps | no such button. What piles up is in Removed mods and the Library; those are tested instead |
| Blender auto-bone export | Swap in my model, in Blender's side panel (`blender.py`) |
