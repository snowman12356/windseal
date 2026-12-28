using System.Numerics;
namespace WwmTool;

public partial class MainForm {
    async Task Character() {
        if (!live)
            return;
        var tmp = Path.Combine(s.Textures, ".character");
        busy = true;
        me.Enabled = false;
        List<uint> want = null;
        var wish = CharacterWindow.Wish.Nothing;
        async Task<int> Ask(uint what, string dir) {
            await reading.WaitAsync();
            try {
                return live ? await hunter.Export(what, dir) : -1;
            } finally { reading.Release(); }
        }
        try {
            if (Directory.Exists(tmp))
                Mods.Delete(tmp);
            hint.Text = "Looking at who's there…";
            if (await Ask(Hunter.Who, tmp) < 0)
                throw new Exception("The game stopped answering.");
            var who = await Task.Run(() => People.Sort(People.Read(Path.Combine(tmp, "who.bin"))));
            if (who.Count == 0)
                throw new Exception("Nobody found. Open your character screen, or stand where you can see yourself, and try again.");
            for (int k = 0; wish is CharacterWindow.Wish.Nothing or CharacterWindow.Wish.Other; k = (k + 1) % who.Count) {
                var p = who[k];
                var dir = Path.Combine(tmp, k.ToString());
                busy = true;
                if (!Directory.Exists(dir)) {
                    hint.Text = "Reading " + p.Wears.Count + (p.Wears.Count == 1 ? " piece" : " pieces") + ". Keep it on screen…";
                    hunter.Together(p.Wears.Select(x => x.Ib).ToHashSet());
                    try {
                        if (await Ask(Hunter.Many, dir) < 0)
                            throw new Exception("The game stopped answering.");
                    } finally { hunter.Together(new()); }
                }
                var things = new List<(Hiding.Thing, string)>();
                var at = new List<Matrix4x4>();
                Matrix4x4.Invert(p.Wears[0].At, out var home);
                await Work(() => {
                    foreach (var w in p.Wears)
                        try {
                            var f = Path.Combine(dir, w.Ib.ToString("x8"));
                            if (!File.Exists(f + ".wwmmesh"))
                                continue;
                            var m = GameMesh.Load(f + ".wwmmesh", w.Ib.ToString("x8"));
                            if (!File.Exists(f + ".png") && File.Exists(f + ".wwmtex"))
                                using (var b = TextureFile.Small(f + ".wwmtex"))
                                    b?.Save(f + ".png");
                            things.Add((Hiding.Split(m), File.Exists(f + ".png") ? f + ".png" : null));
                            at.Add(w.At * home);
                        } catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("Left out a piece that can't be read, " + w.Ib.ToString("x8"), e); }
                });
                if (!live)
                    return;
                if (things.Count == 0) {
                    if (k + 1 < who.Count) {
                        wish = CharacterWindow.Wish.Other;
                        continue;
                    }
                    throw new Exception("That character couldn't be read. Stand still, keep it on screen and try again.");
                }
                busy = false;
                using var win = new CharacterWindow(things, at, who.Count > 1, x => s.Names.GetValueOrDefault(x.ToString("x8")));
                if (win.ShowDialog(this) != DialogResult.OK)
                    return;
                wish = win.Want;
                want = win.Picked;
            }
        } finally {
            busy = false;
            me.Enabled = true;
            SafeFile.Remove(tmp);
            Tick();
        }
        if (!live)
            return;
        if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want);
        else
            await Export(want);
    }
}
