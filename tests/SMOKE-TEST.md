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

- [ ] Make a mod, **Start**, **Show the full list**, click a line. One thing blinks in the game, steadily.
- [ ] Click another line: the first stops, the second blinks.
- [ ] **Cancel**: nothing blinks any more, and nothing stays invisible.
- [ ] Open the character screen, press **Get my character**. Every piece is there and in its place. Click one, then **Get it**.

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

Write down the line, then keep these two files from before the next start, because the game writes the first one again:

- `windseal_loader.log` in the game folder (Tools, **Loader log**)
- `windseal.log` next to `Windseal.exe`

To get everything back: Play, **Restore a backup…**

Date: ________  Windseal: ________  Loader: ________  Game version: ________
