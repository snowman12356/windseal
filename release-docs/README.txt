WINDSEAL
A free mod tool for Where Winds Meet, by snowman12356

Add, switch, sort and make mods for Where Winds Meet, and change how your
character and the game look while it runs.

Unofficial and fan-made. Playing with mods can get your account banned.
Please read WARNING.txt first.


WHAT YOU NEED
  - Windows 10 or 11, 64-bit
  - Where Winds Meet, played in DirectX 12. Windseal looks for it by itself:
    Steam, Epic or the game's own launcher. Only the Steam version has been
    tested. If it isn't found, start the game once while Windseal is open, or
    click "Game" in Tools.
  - .NET 8 Desktop Runtime (x64), free from Microsoft. If it's missing,
    Windows offers to get it the first time you open Windseal.
    https://dotnet.microsoft.com/download/dotnet/8.0

  The mod loader comes with Windseal, in the "Loader" folder.

  Optional:
  - 7-Zip, to add mods that come as .rar or .7z
  - Blender, to change the shape of things


PUT IN THE MOD LOADER (once)
  1. Close the game.
  2. Make a folder for your mods, for example D:\WWM Mods. Any
     language is fine. In it, make a folder called Mods and an empty text
     file called d3dx.ini.
  3. Open the game's folder: in Steam, right-click the game, Manage, Browse
     local files, then open Engine\Binaries\Win64r. wwm.exe is in there.
     For other versions, "Game" in Tools shows the folder.
  4. Copy dxgi.dll from the "Loader" folder into it. If there's already a
     dxgi.dll there, move that one somewhere safe first.
  5. In the same folder, make a text file called wwm_dx12.ini with these two
     lines, and your own mods folder in the second:
         [wwm-dx12]
         mods_dir = D:\WWM Mods

  Windows may hide the end of file names. If it does, turn on "File name
  extensions" under View, so you don't end up with d3dx.ini.txt.

  Using another mod loader already? Windseal needs its own: move the other
  dxgi.dll out of the game folder first.


START
  1. Unzip Windseal into a folder of its own, for example D:\Windseal. Not in
     Program Files, because it keeps your backups and pictures next to itself.
  2. Open Windseal.exe. The Play page shows whether it found the game, the mod
     loader and your mods folder.
  3. Press "Back up now".
  4. Go to My mods and drop a mod on "Drop mods here".
  5. Close the game if it's open, then press "Play with mods". If Steam asks,
     pick DirectX 12. In DirectX 11 the game runs without mods.


EVERYDAY USE
  My mods     Click the switch to turn a mod on or off. Click a mod to see its
              keys, and click a key to change it. Drag mods up or down to set
              the load order: if two change the same thing, the lower one wins.
              Crossed swords mean two mods clash; click them to see why.
  Library     Press "Start collecting" while you play. What the game draws is
              saved with its pictures and shape, ready to change.
  Make a mod  Find one thing in the game, change it, and make a mod from it.
              The easy way: open your character screen in the game, press
              "Get my character", and click what you want.
              "Hide it" hides the whole thing. "Hide parts" in step 2 lets you
              click a belt, a cape or a sleeve to hide.
  Tools       Your folders, picture converters, a check of all mods, credits.
              "When you play" loads ReShade or other DLLs with your mods, and
              runs a command before the game or once it's running.

  Make a mod, the Library and changes that show up right away need the game
  running with mods. In the game, F10 loads all mods again.


IF SOMETHING IS WRONG
  - The Play page can't find something: check the steps for the mod loader.
    If only the game is missing, pick it in Tools.
  - A mod doesn't show: click "Check all mods" in Tools. "Loader log", also in
    Tools, says what the loader did the last time you played.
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
  - Tested with Blender 4.0. Other versions may work.


REMOVE IT
  In Tools, press "Uninstall...". You choose whether your mods stay:
  - Keep them, and they keep working in the game.
  - Remove them, and the mod loader goes too, so the game is back to normal.
  You can also have your pictures, library and backups removed. Mods and
  everything you made go to the Recycle Bin. Only things that belong to Windseal
  are removed; anything else in the same folder stays.


LICENCE AND CREDITS
  Windseal is free to use, change and share, but not to sell. Mods made with it
  are yours, free or paid. See LICENSE.txt and CREDITS.txt.
  The mod loader and the Blender script have a licence of their own,
  GPL 3.0 or later: see GPL-3.0.txt in "Licenses".
  The source code is all here: Windseal's in "Source", the mod loader's in
  "Loader", with the licence of MinHook, which it uses, in "Loader\minhook".
  What's new is in CHANGES.txt.
