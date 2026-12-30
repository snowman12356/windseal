# 5-minute check in the real game

Only what a test can't see: the real game, its picture, its keys, Blender. Mods can get an account banned, so use the account you
normally mod with. Tick a line only when you saw it happen.

**Before you start (not counted):** close the game. Close RivaTuner, Afterburner and other programs that draw over the game. Have one mod
with a key, such as HideUI (key 5).

Windows' own name for the game is `wwm.exe`. Windseal has no Numpad keys and draws no panel over the game; "overlay" below means the
blinking, and the labels some mods show.

## 1. Start (1 minute)

- [ ] Open Windseal. If **Set up…** is there, press it, then **Set up**. Play says **Ready**, in green.
- [ ] Press **Back up now**.
- [ ] Press **Play with mods** a few times, fast. The game starts **once**, in DirectX 12.
- [ ] With your character in view, the line at the bottom of Windseal says **Game running, live**.
- [ ] Your mods show in the game. No black screen, no flicker.

## 2. Keys (1 minute)

- [ ] HideUI: **5** hides the game's interface, **5** again brings it back.
- [ ] A mod with several keys: each one, with Alt or Ctrl where it needs that, does its one thing. My mods, click the mod, lists them.
- [ ] Alt+Tab to another program and press 5 there: nothing changes in the game. (In the game's own chat the keys do work. That's known.)
- [ ] **F10**: a short hitch, then the mods are back and your choices are kept.
- [ ] Only if a mod of yours uses Numpad keys: they work with Num Lock on. Try it with Num Lock off too.
- [ ] Back in the game: it still draws, the keys still work.

## 3. Finding things (1 minute)

- [ ] Make a mod, **Start**, **All meshes**, click a line. One thing turns yellow in the game, steadily; pink if a mod changes it. If it only looks odd, or nothing
      happens, note the "colouring what's picked" lines in the loader's log and pick Blinks in Preferences.
- [ ] Click another line: the first stops, the second has the colour.
- [ ] **Grab mesh**: a window with a list, the nearest things first, and the clicked one in 3D and in colour in the game. **Refresh** after walking: the list and the shapes start over.
      The whole mesh is in colour, also its glowing and see-through parts, and its shadow doesn't flicker.
- [ ] **Cancel**: nothing is coloured any more, and nothing stays invisible.
- [ ] Pick a line, **Hide for now**: it's gone and doesn't come back by itself, also after **Cancel**. **Show all hidden** brings it back.
- [ ] Hide it again and restart the game: it's back.
- [ ] With the list open, look at one thing close up, then from afar. Pick its line, **Add same picture**: the far one is picked too. Make a
      mod with a changed colour picture: it's there from both distances.
- [ ] **Start**, **Freeze frame**: the picture stands still, without flicker. **Unfreeze**: it goes on. Freeze it again and close Windseal:
      within a few seconds it goes on by itself.
- [ ] **Freeze frame**, then click a line of something on screen: a new still picture, and it's yellow in it. Click another: that one is.
- [ ] Stand next to someone and press **Grab NPC**: they come first, not you, with everything they wear, also the top.
- [ ] **Start**, walk up to someone from afar, **Grab NPC**, click a piece: the box for the same picture is there if the game has a far-away
      version. Get it, change the colour, make the mod: it stays when you walk away.
- [ ] With such a piece in step 2: walk away. The line about far away turns green by itself. Change the shape, make the mod: it looks the same
      close up and from afar, moves with the body, and doesn't flicker where one changes to the other.
- [ ] **Grab NPC**, **Grab all**: step 2 opens with everything they wear. A hat sits on the head. Right-click a piece first: it's red and
      isn't in step 2. **Someone else** never shows a tree or an animal.
- [ ] **Grab my outfit**, take it off and on as it says: the same view opens with only the outfit.
- [ ] Open the character screen, press **Get my character**. Every piece is there and in its place. Click one:
      it also gets a colour in the game. Click it again: it's gone. Click one, then **Get it**.

- [ ] In the game, press **Insert**: the overlay is on the game, with the mouse. Click the game: you can play, the overlay stays and clicks go
      through it. Hold **Caps Lock**: the mouse is on it; let go: the camera turns again and no key hangs. **Insert** twice: it's gone.
- [ ] In the overlay: **Grab NPC**, **Grab all**: step 2 opens in the big window. **My mods**: click a mod, what it changes turns pink; its switch works at once;
      **Refresh mods** loads them again.
- [ ] Alt+Tab to another program: the overlay is gone, and Insert and Caps Lock do there what they always do.

## 4. Blender (1.5 minutes)

- [ ] In step 2, press **Edit its shape in Blender**. Blender opens with the thing in it, with its picture on.
- [ ] Press N if the side panel is closed. The **WWM** tab has **Send to Windseal** and **Swap in my model**.
- [ ] Move a few points, press **Send to Windseal**. Windseal says **Shape ready** by itself.
- [ ] **Next**, **Make the mod**. It shows in the game right away.
- [ ] **Walk, run and jump.** The changed part bends with the body. Points that stay behind or shoot off mean the bones are wrong.
- [ ] If you have a model of your own: import it, put it in place, click it, **Swap in my model**. *Copy from original* gives it the bones
      of the nearest points. Send it, and do the walk again.

## 5. Changes while you play (30 seconds)

- [ ] My mods: switch the new mod off. It's gone from the game without a restart. Switch it on again: it's back.
- [ ] Close the game. Windseal says **Game closed** within a second or two and doesn't show an error.
- [ ] **Remove** the test mod.

## If something fails

Write down the line, then Tools, **Logs and report…**, **Save to a folder…**. That one file holds Windseal's log, the loader's logs of the last starts and
what Windows noted about crashes. `loader\tests\where.py <that file>` turns places such as `dxgi.dll+0x1234` into lines of the loader's source.

To get everything back: Play, **Restore a backup…**

Date: ________  Windseal: ________  Loader: ________  Game version: ________
