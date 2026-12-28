using System.Numerics;
namespace WwmTool;

// Getting what was found: its pictures and shape, a whole outfit or character, or hiding it
public sealed partial class FindStep {
    HashSet<uint> without;

    // what's drawn now, sampled for a while so nothing that flickers in and out is missed
    async Task<List<HashSet<uint>>> Watch(int ms) {
        var l = new List<HashSet<uint>>();
        Live.Busy = true;
        main1.Enabled = false;
        try {
            for (int t = 0; t < ms && Live.Active; t += 150) {
                l.Add(hunter.Meshes(true).Where(m => m.Known).Select(m => m.Ib).ToHashSet());
                hint.Text = "Looking… stand still";
                await Task.Delay(150);
            }
        } finally { Live.Busy = false; main1.Enabled = true; }
        return l;
    }

    async Task Outfit() {
        var saw = await Watch(2500);
        if (!Live.Active || fit == 0)
            return;
        if (fit == 1) {
            without = saw.SelectMany(x => x).ToHashSet();
            fit = 2;
            Tick();
            return;
        }
        var got = OutfitOf(without, saw);
        if (got.Count == 0)
            throw new Exception("Nothing new showed up. Make sure the outfit is on and your character is in view, then press It's on now again. If you wore the same one before, press Cancel and start over.");
        fit = 0;
        baseline = null;
        order.Clear();
        full.Checked = true;
        Fill();
        Mark(got);
        if (hg.SelectedRows.Count > 0)
            hg.FirstDisplayedScrollingRowIndex = hg.SelectedRows.Cast<DataGridViewRow>().Min(r => r.Index);
        justFit = true;
        Tick();
    }

    public static List<uint> OutfitOf(HashSet<uint> off, List<HashSet<uint>> on) =>
        on.SelectMany(x => x).GroupBy(x => x).Where(g => !off.Contains(g.Key) && g.Count() * 4 >= on.Count * 3).Select(g => g.Key).ToList();

    static string Tidy(string n) {
        n = string.Concat(n.Split(Path.GetInvalidFileNameChars()));
        return IniText.Halves(IniText.Cut(n, 60)).Trim().TrimEnd('.', ' ');
    }

    public string SetDir(List<uint> l) {
        var first = s.Label(l[0]);
        return Mods.Unique(Path.Combine(s.Textures,
            l[0].ToString("x8") + (l.Count > 1 ? " + " + (l.Count - 1) + " more" : first != l[0].ToString("x8") ? " " + Tidy(first) : "")));
    }

    async Task Export(List<uint> l) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        if (l.Count > 12)
            throw new Exception("That's a lot at once. Pick up to 12 things.");
        Live.Found(l);
        var d = SetDir(l);
        main1.Enabled = ex.Enabled = false;
        Live.Busy = true;
        var miss = new List<string>();
        Live.Blink.Clear();
        hunter.Blink(_ => false);
        bool whole = false;
        try {
            for (int k = 0; k < l.Count; k++) {
                hint.Text = "Reading pictures" + (l.Count > 1 ? ", " + (k + 1) + " of " + l.Count : "") + ". Keep it on screen…";
                var tmp = Path.Combine(d, ".part");
                await Live.Reading.WaitAsync();
                int n;
                try {
                    n = Live.Active ? await hunter.Export(l[k], tmp) : -1;
                } finally { Live.Reading.Release(); }
                if (!Live.Active)
                    return;
                if (n < 0)
                    throw new Exception("The game stopped answering.");
                if (n == 0 && !File.Exists(Path.Combine(tmp, "mesh.wwmmesh")))
                    miss.Add(s.Label(l[k]));
                else {
                    var m = l[k].ToString("x8");
                    await Work(() => TextureFile.Convert(tmp, m, d));
                }
                if (n >= 0)
                    Shapes.Keep(d, tmp, l[k].ToString("x8"));
                if (Directory.Exists(tmp))
                    Directory.Delete(tmp, true);
            }
            whole = Live.Active;
        } finally {
            Live.Busy = false;
            main1.Enabled = true;
            bool empty = Directory.Exists(d) && !Directory.EnumerateFiles(d).Any() && !Directory.Exists(Path.Combine(d, "shape"));
            if (!whole || empty)
                SafeFile.Remove(d);
            Tick();
        }
        if (!whole)
            return;
        try {
            await Work(() => Shapes.Write(s, d));
        } catch (Exception e) { Say("No shape: " + Plain.Words(e)); }
        if (miss.Count == l.Count)
            throw new Exception("No pictures were found. Keep it on screen and try again. Some things, like effects, don't have any that can be read.");
        if (miss.Count > 0)
            Say("No pictures were found for " + string.Join(", ", miss) + ".");
        finder = null;
        Live.Blink.Clear();
        hunter.Blink(_ => false);
        Change.OpenSet(d);
    }

    async Task Character() {
        if (!Live.Active)
            return;
        var tmp = Path.Combine(s.Textures, ".character");
        Live.Busy = true;
        me.Enabled = false;
        List<uint> want = null;
        var wish = CharacterWindow.Wish.Nothing;
        async Task<int> Ask(uint what, string dir) {
            await Live.Reading.WaitAsync();
            try {
                return Live.Active ? await hunter.Export(what, dir) : -1;
            } finally { Live.Reading.Release(); }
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
                Live.Busy = true;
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
                if (!Live.Active)
                    return;
                if (things.Count == 0) {
                    if (k + 1 < who.Count) {
                        wish = CharacterWindow.Wish.Other;
                        continue;
                    }
                    throw new Exception("That character couldn't be read. Stand still, keep it on screen and try again.");
                }
                Live.Busy = false;
                using var win = new CharacterWindow(things, at, who.Count > 1, x => s.Names.GetValueOrDefault(x.ToString("x8")));
                if (win.ShowDialog(main) != DialogResult.OK)
                    return;
                wish = win.Want;
                want = win.Picked;
            }
        } finally {
            Live.Busy = false;
            me.Enabled = true;
            SafeFile.Remove(tmp);
            Tick();
        }
        if (!Live.Active)
            return;
        if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want);
        else
            await Export(want);
    }

    // whole things, straight from step 1
    async Task HideIt(List<uint> l) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        Live.Found(l);
        Hiding.Free(s, l);
        var named = l.Count == 1 && s.Names.TryGetValue(l[0].ToString("x8"), out var n) ? n : l.Count == 1 ? l[0].ToString("x8") : l.Count + " things";
        var a = AskFor(main, "Hide " + named, "Hide it", ("Name for the mod", "Hide " + named, null));
        if (a == null)
            return;
        string got = null;
        await Work(() => got = Hiding.Make(s, a[0], l));
        finder = null;
        Live.Blink.Clear();
        if (Live.Active)
            hunter.Blink(_ => false);
        Mark(new());
        await ModList.Changed();
        Tick();
        Say("Hidden. To get it back, turn off \"" + (got.Length > 30 ? IniText.Cut(got, 29) + "…" : got) + "\".");
    }
}
