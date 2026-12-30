using System.IO.Compression;
namespace WwmTool;

// The list of changed mesh IDs that counts for every mod
public static partial class Drive {
    static void Run_meshids() {
        var b = New("a");
        var s = b.S;
        var list = Path.Combine(b.Mods, "mesh_ids.ini");
        Mod(b, "Hat two", "; my own notes\n[TextureOverride_Hat]\nhash = 0A1B2C3D\nps-t0 = null\n");
        Mod(b, "Shape", "[TextureOverride_S]\nhash = 0a1b2c3d\nhandling = skip\nvb0 = Resource_S\ndraw = from_caller\n[Resource_S]\nfilename = s.buf\n");
        Mod(b, "New hat", "[TextureOverride_N]\nhash = 11112222\nps-t0 = null\n");
        var was = Mods.List(s).ToDictionary(m => m.Name, m => File.ReadAllText(m.Inis[0]));
        string Now(string n) => string.Join(",", Find(b, n).Meshes.Select(x => x.ToString("x8")));
        string Ids() => string.Join(" ", MeshIds.Read(s).OrderBy(x => x.Key).Select(x => x.Key.ToString("x8") + ">" + x.Value.ToString("x8")));
        T("nothing changed: no list", Ids() == "" && !File.Exists(list));
        T("before, the new mod clashes with none", !Conflicts.Find(s, Mods.List(s)).ContainsKey(b.M("New hat")));
        s.Names["0a1b2c3d"] = "Straw hat";
        MeshIds.Change(s, 0x0a1b2c3d, 0x11112222);
        T("one change counts for every mod", Now("Hat") == "11112222" && Now("Hat two") == "11112222" && Now("Body") == "b08e2121", Now("Hat two"));
        T("no mod's file was touched", Mods.List(s).All(m => File.ReadAllText(m.Inis[0]) == was[m.Name]));
        T("the name goes along", s.Names["11112222"] == "Straw hat" && s.Names["0a1b2c3d"] == "Straw hat");
        var c = Conflicts.Find(s, Mods.List(s));
        T("a mod with the new ID clashes with one with the old ID", c.TryGetValue(b.M("New hat"), out var l) && l.Any(x => x.Other.Name == "Hat"));
        T("so does a new mod for it", Friendly(Err(() => Hiding.Free(s, new[] { 0x11112222u }))) && Friendly(Err(() => Hiding.Free(s, new[] { 0x0a1b2c3du }))));
        T("a mod with a shape of its own is known", MeshIds.OwnShape(Find(b, "Shape"), MeshIds.Read(s), 0x11112222) && !MeshIds.OwnShape(Find(b, "Hat"), MeshIds.Read(s), 0x11112222));
        Order.Apply(s);
        T("the load order sees them as one mesh", Mods.List(s).Where(m => m.Name is "Hat" or "New hat").Count() == 2 && Err(() => { Order.Place(s, Find(b, "New hat"), 0); Order.Apply(s); }) == null
            && File.ReadAllText(Find(b, "New hat").Inis[0]).Contains("match_priority"), File.ReadAllText(Find(b, "New hat").Inis[0]));
        Order.Place(s, Find(b, "New hat"), 99);
        Order.Apply(s);

        MeshIds.Change(s, 0x11112222, 0x33334444);
        T("a second update: the oldest leads straight to the newest", Ids() == "0a1b2c3d>33334444 11112222>33334444", Ids());
        MeshIds.Change(s, 0x33334444, 0x0a1b2c3d);
        T("the game goes back to the first: no circle", Ids() == "11112222>0a1b2c3d 33334444>0a1b2c3d" && Now("Hat") == "0a1b2c3d" && Now("New hat") == "0a1b2c3d", Ids());
        MeshIds.Undo(s, 0x33334444);
        MeshIds.Undo(s, 0x11112222);
        T("undone, the list is gone", !File.Exists(list) && Now("New hat") == "11112222");
        T("the same ID twice is refused", Friendly(Err(() => MeshIds.Change(s, 5, 5))) && Friendly(Err(() => MeshIds.Change(s, 0, 5))));

        File.WriteAllText(list, "junk\n[x]\n0a1b2c3d = 1111\n = \n0a1b2c3d1 = 11112222\nzzzzzzzz = 11112222\n00000000 = 11112222\n; b08e2121 = 11112222\n 0A1B2C3D=ABCDEF01 \r\n");
        T("a damaged list: only whole lines count", Ids() == "0a1b2c3d>abcdef01", Ids());
        using (new FileStream(list, FileMode.Open, FileAccess.Read, FileShare.None)) {
            T("a list that can't be read stops nothing", Mods.List(s).Count > 3);
            T("and is never written over", Err(() => MeshIds.Change(s, 1, 2)) != null);
        }
        T("so it's still whole", Ids() == "0a1b2c3d>abcdef01");

        var zip = Path.Combine(b.Dir, "h.zip");
        Mods.Pack(s, Find(b, "Hat two"), zip);
        using (var z = ZipFile.OpenRead(zip))
        using (var r = new StreamReader(z.Entries.Single().Open()))
            T("a packed mod carries the new ID", r.ReadToEnd() == was["Hat two"].Replace("0A1B2C3D", "abcdef01"));
        T("only in this mod: the old ID in the file is found by its new one", Mods.SwapId(Find(b, "Hat two"), 0xabcdef01, 0x55556666, MeshIds.Read(s)) == 1
            && Now("Hat two") == "55556666" && Now("Hat") == "abcdef01");
        // only the ID changes, whatever the text is saved as
        foreach (var (n, enc) in new (string, System.Text.Encoding)[] { ("UTF-8", new System.Text.UTF8Encoding(false)), ("UTF-8 with a mark", new System.Text.UTF8Encoding(true)), ("UTF-16", System.Text.Encoding.Unicode) }) {
            var text = "; 衣服 é\r\n[TextureOverride_F]\r\nhash = 0f0f0f0f\r\nps-t0 = Resource_F\r\n[Resource_F]\r\nfilename = 衣服.dds\r\n";
            var d = Mod(b, "Format", "");
            var f = Path.Combine(d, "Format.ini");
            File.WriteAllText(f, text, enc);
            var bytes = File.ReadAllBytes(f);
            int c1 = Mods.SwapId(Find(b, "Format"), 0x0f0f0f0f, 0x0e0e0e0e);
            T("only in this mod, saved as " + n + ": the names in the file stay whole", c1 == 1 && IniText.Read(f) == text.Replace("0f0f0f0f", "0e0e0e0e"), IniText.Read(f));
            var kept = Directory.GetFiles(Path.Combine(Settings.Home, "Ini history", "Format"), "*.ini", SearchOption.AllDirectories).Max(StringComparer.Ordinal);
            T("and the copy in Ini history is the file as it was", File.ReadAllBytes(kept).AsSpan().SequenceEqual(bytes));
            Mods.Delete(d);
        }
        T("an ID from the list can't be the new one", Friendly(Err(() => Mods.SwapId(Find(b, "Hat two"), 0x55556666, 0x0a1b2c3d, MeshIds.Read(s)))));
        var set = Set(b, "0a1b2c3d");
        foreach (var n in new[] { "Hat", "Shape" })
            Mods.Set(s, Find(b, n), false);
        ModMaker.MakeMod(s, "Made", "", 0, new[] { Path.Combine(set, "0a1b2c3d_t00.png") });
        T("a mod made from older pictures gets the new ID", File.ReadAllText(Find(b, "Made").Inis[0]).Contains("hash = abcdef01"));
        T("a backup has the list", File.Exists(Path.Combine(Backups.Make(s, "x"), "mods", "mesh_ids.ini")));
        T("uninstalling the mods takes it along", Uninstall.Make(s, true, false, Array.Empty<string>()).Mods.Contains(list));
        T("and keeping them leaves it", !Uninstall.Make(s, false, false, Array.Empty<string>()).All.Contains(list));
        File.Delete(list);

        Gui(async f => {
            f.Go("My mods");
            await Task.Delay(150);
            Pick(f, m => m.Name == "Hat");
            answers.Enqueue(new[] { "0a1b2c3d", "deadbeef" });
            await Choose(f, "Fix its mesh ID");
            T("the window: all mods is what it does by itself", File.ReadAllText(list).Contains("0a1b2c3d = deadbeef") && Now("Hat") == "deadbeef" && LastBox.Contains("Shape"), LastBox);
            T("and the files still say the old ID", Find(b, "Hat").Inis.All(x => File.ReadAllText(x) == was["Hat"]));
            var show = Bot.OnForm;
            string text = null;
            Bot.OnForm = w => {
                text = string.Join("|", Tree(w).OfType<Label>().Select(x => x.Text));
                Pic(w, "ids");
                B(w, "Undo").PerformClick();
                w.BeginInvoke(() => { text += "|" + string.Join("|", Tree(w).OfType<Label>().Select(x => x.Text)); Pic(w, "ids-none"); w.Close(); });
            };
            await Choose(f, "Changed mesh IDs");
            await Task.Delay(200);
            Bot.OnForm = show;
            T("Changed mesh IDs lists it", text != null && text.Contains("0a1b2c3d  →  deadbeef"), text);
            T("Undo takes it back", !File.Exists(list) && Now("Hat") == "0a1b2c3d" && text.EndsWith("None"), text);
        });
    }
}
