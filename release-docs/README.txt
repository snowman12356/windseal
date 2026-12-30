WINDSEAL (BETA)
A free mod tool for Where Winds Meet, by snowman12356

Add, switch, sort and make mods for Where Winds Meet, and change how your
character and the game look while it runs.

Unofficial and fan-made. Playing with mods can get your account banned.
Please read WARNING.txt first.


THIS IS A BETA
  It works, but not everything has been tried yet, so expect rough edges.
  - Only the Steam version of the game has been tested, and on few PCs.
  - A mod doesn't always show from far away by itself. "Make a mod" below says
    how to do that by hand.
  - Windseal isn't signed, so Windows or your antivirus may warn about it.
  Something wrong? "Logs and report" in Tools makes one file to send.


WHAT YOU NEED
  - Windows 10 or 11, 64-bit
  - Where Winds Meet, played in DirectX 12. Windseal looks for it by itself:
    Steam, Epic or the game's own launcher. Only the Steam version has been
    tested. If it isn't found, start the game once while Windseal is open, or
    click "Game" in Tools.
  - .NET 10 Desktop Runtime (x64), free from Microsoft. If it's missing,
    Windows offers to get it the first time you open Windseal.
    https://dotnet.microsoft.com/download/dotnet/10.0

  The mod loader comes with Windseal, in the "Loader" folder.

  Optional:
  - 7-Zip, to add mods that come as .rar or .7z. It has to be 25.01 or newer: older
    ones have a security hole
  - Blender, to change the shape of things


SET UP (once)
  1. Close the game.
  2. Unzip all of Windseal into a folder of its own, for example D:\Windseal.
     Not in Program Files, because it keeps your backups and pictures next to
     itself.
  3. Open Windseal.exe. The first time, Set up opens by itself. Later it's a
     button on the Play page, for as long as something is missing.
  4. It has found your game and picked a mods folder. Change them if you like,
     then press "Set up".

  That puts the mod loader (dxgi.dll) and its settings (wwm_dx12.ini) in the
  game folder and makes your mods folder. If a dxgi.dll of something else is
  there, Windseal asks first and keeps it under another name. If anything goes
  wrong, it puts everything back.


START
  1. Go to My mods and drop a mod on "Drop mods here".
  2. On the Play page, press "Play with mods". If Steam asks, pick DirectX 12.
     In DirectX 11 the game runs without mods.


EVERYDAY USE
  My mods     Click the switch to turn a mod on or off. Click a mod to see its
              keys, and click a key to change it. Drag mods up or down to set
              the load order: if two change the same thing, the lower one wins.
              Crossed swords mean two mods clash; click them to see why.
  Library     Press "Start collecting" while you play. What the game draws is
              saved with its pictures and shape, ready to change.
  Make a mod  Find one thing in the game, change it, and make a mod from it.
              The easy way: open your character screen in the game, press
              "Get my character", and click what you want. It
              turns yellow in the game too, or pink if a mod changes it.
              "Hide it" hides the whole thing. "Hide parts" in step 2 lets you
              click a belt, a cape or a sleeve to hide.
              "Hide for now" makes no mod: it stays hidden until you show it
              again or restart the game. "Grab NPC" is "Get my character" for
              the person next to you, and "Grab my outfit" shows only what
              you just put on. "Grab all" gets everything in that view.
              Right-click what you don't want: it turns red and is left out.
              "Grab mesh" lists what's around you, the nearest first, and shows
              what you click in 3D. "All meshes" is the whole list.
              "Freeze frame" holds the picture still;
              the game itself goes on. What you pick then gets its colour in a new
              still picture.
              Far away, the game often draws another mesh for the same thing.
              Look at it from both distances with "All meshes" open, pick
              it, and press "Add same picture" to change both. "Grab NPC"
              tries this by itself if you press Start and then walk up to
              them from afar.
              Far-away versions can take over your shape, hidden parts and
              pictures. In step 2, walk away from the thing in the game once,
              so they can be read. This doesn't always work by itself, so walk
              away and look before you share a mod. If the old look is back
              there, do it by hand: "Add same picture" in step 1, "Add far
              LOD..." in step 2, where you can click the right one yourself,
              or change the pictures in the folders "2 LOD" and "3 far LOD". A picture that is different there is under
              "Show everything". To shape one by hand, import "far shapes.glb"
              from the set's folder in Blender and keep its ID.
              Step 3 can make a zip to share as well.
              In the game, Insert opens an overlay with step 1 and your mods. Click
              a mod there to see in pink what it changes. Click the game to
              play on beside it, hold Caps Lock to use the mouse on it, and
              press Insert to close it. Windseal has to stay open. Preferences changes both keys,
              but not to ones you type with. The game has to run
              in a window or borderless, not in exclusive full screen.
  Tools       Your folders, picture converters, a check of all mods, credits.
              "When you play" loads ReShade or other DLLs with your mods, and
              runs a command before the game or once it's running. Those can do
              anything on your PC, so Windseal asks before it uses a new one.
  Preferences Bottom right on every page. The background is plain at first:
              click one of the four small pictures there to use a screenshot
              of your own.

  Make a mod, the Library and changes that show up right away need the game
  running with mods. In the game, F10 loads all mods again.


IF SOMETHING IS WRONG
  - The Play page says something is missing: press "Set up" there.
  - Set up can't do it? By hand: copy dxgi.dll from the "Loader" folder into the
    game folder, next to wwm.exe. Beside it, make a text file wwm_dx12.ini with
    the line  mods_dir = D:\WWM Mods  (your own mods folder). In that folder,
    make a folder Mods and an empty text file d3dx.ini.
  - A mod doesn't show: click "Check all mods" in Tools. "Logs and report",
    also in Tools, says what the loader did the last time you played.
  - You want help, or the game crashed: Tools, "Logs and report", then "Save to
    a folder". Send that one text file to whoever helps you. It holds versions,
    the names of your mods, what went wrong, and what Windows noted about
    crashes. Your name, your PC's name, your accounts and where your folders
    are get left out. Windseal sends nothing by itself. Look it over first.
    After a crash there's already a report in the Logs folder, beside Windseal.
    It keeps the last 10 games and 10 crashes. You can change how many in "Logs
    and report", and where the folder is with "Logs" in Tools.
  - Everything broke after a game update: play without mods until Windseal and
    the mods have been updated.
  - You want it all back as it was: "Restore a backup" on the Play page.
  - A mod's settings file got messed up: "Edit .ini", then "Last version",
    then "Save".
  - Mods stopped working after a game update: a mesh ID may have changed.
    Find the thing in "Make a mod", then right-click a mod for it in My mods
    and pick "More", "Fix its mesh ID". What you found is already filled in.
    That fixes it for all mods, also ones you add later, and leaves their files
    alone. To take it back: "More", "Changed mesh IDs".
    A mod that changes a shape may have to be made again.

  Windows or your antivirus stops it
  - Mod loaders work from inside the game, and some antivirus programs take
    that for something bad. If a file is missing after unzipping, look in the
    history of your antivirus. Only bring a file back if you got Windseal from
    the author's own page. Leave your antivirus on.
  - "Smart App Control" in Windows 11 can block programs that aren't signed,
    and Windseal isn't. Windows has no way to allow just one program, only to
    switch it off for everything. On some PCs it can't be switched on again
    without resetting Windows, so think about it first.

  Mods don't show, a black screen, or the game closes
  - Close other programs that draw over the game, such as RivaTuner, MSI
    Afterburner or the Discord and NVIDIA overlays, and try again. If that
    helps, turn them back on one at a time.
  - Turn off "Smooth Motion" for the game in the NVIDIA app.
  - ReShade is often installed as dxgi.dll, the same name as the mod loader,
    and only one file can have that name. Don't let it replace the loader. Take
    its ReShade64.dll instead: Tools, "When you play", last box.

  Blender
  - Tested with Blender 4.0 and 5.3. Other versions may work.


REMOVE IT
  In Tools, press "Uninstall...". You choose whether your mods stay:
  - Keep them, and their files stay where they are.
  - Remove them, and they go to the Recycle Bin.
  The mod loader goes either way, so the game is back to normal and no mods
  load. If Set up moved a dxgi.dll of yours out of the way, such as ReShade's,
  it's put back.
  You can also have your pictures, library and backups removed. Mods and
  everything you made go to the Recycle Bin. Only things that belong to Windseal
  are removed; anything else in the same folder stays.


LICENCE AND CREDITS
  Windseal is source-available, not open source: the source code comes with it,
  and it's free to use, change and share, but not to sell. Mods made with it
  are yours, free or paid. See LICENSE.txt and CREDITS.txt.
  The mod loader and the Blender script have a licence of their own, the open
  source GPL 3.0 or later: see GPL-3.0.txt in "Licenses".
  The source code is all here: Windseal's in "Source", the mod loader's in
  "Loader", with the licence of MinHook, which it uses, in "Loader\minhook".
  What's new is in CHANGES.txt.
