using System.Diagnostics;
using System.Text;
namespace WwmTool;

// The findings of the conformance audit of 2026-12-30 in the app: archives that say nothing about their size, text and links without an end,
// damaged shapes, and who says which program is started
public static partial class Drive {
    static long Ms(Action a) {
        var t = Stopwatch.StartNew();
        a();
        return t.ElapsedMilliseconds;
    }

    static void Run_conform() {
        var b = New("a");
        var s = b.S;
        const string ini = "[TextureOverrideA]\nhash = 0a1b2c3d\nhandling = skip\n";

        // ---- archives
        File.WriteAllBytes(Path.Combine(b.Dir, "zeros"), new byte[40 << 20]);
        Seven("a -tbzip2 silent.7z zeros", b.Dir);
        Seven("a -tgzip liar.7z zeros", b.Dir);
        var no = Err(() => Mods.Install(s, Path.Combine(b.Dir, "silent.7z")));
        T("an archive that doesn't say how much is in it is refused", Friendly(no) && no.Contains("doesn't say how much"), no);
        var g = File.ReadAllBytes(Path.Combine(b.Dir, "liar.7z"));
        BitConverter.TryWriteBytes(g.AsSpan(g.Length - 4), 100);   // where a .gz says how long it is
        File.WriteAllBytes(Path.Combine(b.Dir, "liar.7z"), g);
        int Temps() => Directory.GetDirectories(Path.GetTempPath(), "wwmmod*").Length;
        int temps = Temps();
        Mods.Limit = 1 << 20;
        try {
            no = Err(() => Mods.Install(s, Path.Combine(b.Dir, "liar.7z")));
            T("one that says 100 bytes and holds 40 MB too", Friendly(no) && no.Contains("more than a mod can be"), no);
        } finally { Mods.Limit = 8L << 30; }
        T("nothing of it is left", Temps() <= temps);
        var ok = Directory.CreateDirectory(Path.Combine(b.Dir, "Plain", "tex")).Parent.FullName;
        File.WriteAllText(Path.Combine(ok, "a.ini"), ini);
        File.WriteAllText(Path.Combine(ok, "tex", "empty.txt"), "");
        Directory.CreateDirectory(Path.Combine(ok, "nothing"));
        foreach (var kind in new[] { "7z", "zip" }) {
            Seven("a -t" + kind + " Plain" + kind + ".7z Plain", b.Dir);
            var e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "Plain" + kind + ".7z")));
            T("a usual one with folders and an empty file goes in: " + kind, e == null && Find(b, "Plain") != null, e);
            if (Find(b, "Plain") is { } m)
                Mods.Delete(m.Dir);
        }

        // ---- text without an end. One letter that isn't UTF-8 makes it look for the names of pictures
        var blank = Encoding.Latin1.GetBytes(new string('\n', 4 << 20) + "[Resource_\u00e9]\nfilename =   h\u00fct.dds  \n");
        string text = null;
        long ms = Ms(() => text = IniText.Text(blank, n => n.Contains("t.dds")));
        T("4 million empty lines are read at once", ms < 3000 && text.EndsWith(".dds  \n"), ms + " ms");
        var file = Mod(b, "Blank", ini) + "\\Blank.ini";
        File.WriteAllText(file, new string('\n', 4 << 20) + ini);
        ms = Ms(() => no = Err(() => Mods.AddKey(s, Find(b, "Blank"), "F7")));
        T("a key for a mod with as many", ms < 6000 && no == null && File.ReadAllText(file).Contains("VK_F7"), ms + " ms " + no);
        Mods.Delete(b.M("Blank"));
        List<string> seen = new();
        IniText.Text(Encoding.Latin1.GetBytes("filename = caf\u00e9.dds\r\n\tFILENAME=\u00fcb er.dds \r\nfilename =\r\n; filename = n\u00f6.dds\r\n"), n => { seen.Add(n); return false; });
        T("the names of pictures are found as before", seen.Contains("caf\u00e9.dds") && seen.Contains("\u00fcb er.dds") && !seen.Any(x => x.Contains('\r') || x.StartsWith("n\u00f6")), string.Join("|", seen.Distinct()));

        // ---- links that lead back
        var loop = Mod(b, "Loop", ini);
        Junction(Path.Combine(loop, "back"), loop);
        Junction(Path.Combine(loop, "back2"), b.Mods);
        Junction(Path.Combine(Directory.CreateDirectory(Path.Combine(loop, "deep", "er")).FullName, "back3"), Path.Combine(loop, "deep"));
        var near = Directory.CreateDirectory(Path.Combine(b.Dir, "near")).FullName;
        File.WriteAllText(Path.Combine(near, "n.ini"), ini.Replace("0a1b", "0a1c"));
        Junction(Path.Combine(loop, "near"), near);
        List<Mod> l = null;
        ms = Ms(() => l = Mods.List(s));
        var one = l.FirstOrDefault(x => x.Name == "Loop");
        T("a mod with links that lead back is listed", ms < 3000 && one != null && l.Any(x => x.Name == "Hat"), ms + " ms");
        T("  with only its own files", one != null && one.AllInis.Length == 2, one == null ? "" : string.Join(" | ", one.AllInis));
        T("and the person's own link in it still counts", one != null && one.Inis.Any(x => x.EndsWith(@"near\n.ini")), one == null ? "" : string.Join(" | ", one.Inis));
        T("the others in the list have their files as before", Find(b, "Hat").AllInis.Length == 1 && Mods.Files(b.M("Hat")).Count() == 2);
        var copy = Path.Combine(b.Dir, "copy");
        ms = Ms(() => no = Err(() => Mods.CopyDir(b.Mods, copy)));
        T("a backup of it ends", ms < 5000 && no == null && File.Exists(Path.Combine(copy, @"Mods\Loop\near\n.ini")) && !Directory.Exists(Path.Combine(copy, @"Mods\Loop\back")), ms + " ms " + no);
        foreach (var x in new[] { "back", "back2", "near", @"deep\er\back3" })
            Directory.Delete(Path.Combine(loop, x));
        T("what the links led to is still there", File.Exists(Path.Combine(near, "n.ini")) && File.Exists(Path.Combine(loop, "Loop.ini")));

        // ---- where the loader saves, as the shared memory says
        var own = Path.Combine(b.W, "wwm_dx12", "export");
        T("only the loader's own folder is fetched from", Hunter.Right(own) && !new[] { "", b.W, Path.Combine(b.Dir, "wwm_dx12", "export"), own + @"\..\export", @"\\192.0.2.1\a\wwm_dx12\export", @"wwm_dx12\export", own + "2" }.Any(Hunter.Right));

        // ---- saved meshes that are damaged
        byte[] Shape(int size = 2, int stride = 12, int first = 0, int count = 3, int bytes = 6, int cut = 0) {
            using var o = new MemoryStream();
            using var w = new BinaryWriter(o);
            w.Write(Encoding.ASCII.GetBytes("WWMMESH1"));
            foreach (var x in new[] { 1, 1, bytes, size, 1, 0, 0, 0 })
                w.Write(x);
            w.Write(Encoding.ASCII.GetBytes("POSITION".PadRight(32, '\0')));
            foreach (var x in new[] { 0, 6, 0, 0, 0,   0, stride, 36, 0,   count, first, 0 })
                w.Write(x);
            w.Write(new byte[148 * 4 + 36]);
            foreach (var x in new short[] { 0, 1, 2 })
                w.Write(x);
            return o.ToArray()[..^cut];
        }
        string Load(byte[] x) {
            var p = Path.Combine(b.Dir, "x.wwmmesh");
            File.WriteAllBytes(p, x);
            return Err(() => GameMesh.Load(p, "0a1b2c3d"));
        }
        T("a whole mesh loads", Load(Shape()) == null, Load(Shape()));
        T("damaged ones are named", new[] { Shape(size: 0), Shape(size: 3), Shape(stride: 0), Shape(stride: -12), Shape(bytes: -1), Shape(cut: 2) }.Select(Load).All(Friendly));
        T("a part that ends past what a number can hold is left out", Load(Shape(first: int.MaxValue, count: 3)) == null && GameMesh.Load(Path.Combine(b.Dir, "x.wwmmesh"), "0a1b2c3d").Ranges.Single().First == 0);

        // ---- files that are swapped in whole
        var swap = Path.Combine(b.Dir, "swap.txt");
        SafeFile.Write(swap, "one");
        SafeFile.Make(swap, q => { using var w = new BinaryWriter(q); w.Write((byte)'2'); });   // closes it itself, as the pictures do
        T("a file is swapped in, also when what writes it closes it", File.ReadAllText(swap) == "2" && !File.Exists(swap + ".new"));

        // ---- 7-Zip as administrator
        var before = Setup.Elevated;
        Setup.Elevated = () => true;
        var seven = (string)typeof(Mods).GetMethod("SevenZip", All).Invoke(null, null);
        Setup.Elevated = before;
        T("as administrator 7-Zip is still found where it's installed", seven?.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) == true, seven);

        // ---- which programs were picked here
        var exe = Path.Combine(b.W, "wwm.exe");
        bool was = Trust.Program(exe);
        Trust.AddProgram(exe);
        T("a program that was picked is known, however it's written", !was && Trust.Program(exe.ToUpperInvariant()) && !Trust.Program(exe + "2") && !Trust.Command(exe));
    }

    static void Run_conformprog() {
        var b = New("a");
        var dir = Set(b, "0a1b2c99");
        File.WriteAllText(Shapes.Out(dir), "a shape");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            f.Go("Make a mod");
            Call(f, "OpenSet", dir);
            await Task.Delay(300);
            var blend = Tree(f).OfType<AntdUI.Button>().First(x => x.Text?.StartsWith("Edit its shape") == true);
            var fake = Path.Combine(b.Dir, "planted.exe");
            File.WriteAllText(fake, "not a program");
            var asked = new List<string>();
            var answer = DialogResult.Cancel;
            Bot.OnForm = w => {
                asked.Add(string.Join(" ", w.Controls.OfType<Label>().Select(x => x.Text)));
                Pic(w, "asked");
                w.DialogResult = answer;
            };
            foreach (var (what, set, go) in new (string, Action<string>, Func<Task>)[] {
                ("Blender", x => s.Blender = x, () => Clicks(blend, 1)),
                ("paint program", x => s.Paint = x, () => Clicks(Tree(Gallery(f)).OfType<PictureBox>().First(), 2)) }) {
                var x = Path.Combine(b.Dir, what + ".exe");
                File.Copy(fake, x);
                set(x);
                answer = DialogResult.Cancel;
                asked.Clear();
                Bot.Started.Clear();
                await go();
                T(what + " that's only in the settings is named first, and Cancel starts nothing", asked.Count == 1 && asked[0].Contains(x) && Bot.Started.Count == 0, string.Join(" | ", asked.Concat(Bot.Started)));
                answer = DialogResult.OK;
                await go();
                T("  with a yes it starts", asked.Count == 2 && Bot.Started.Count == 1 && Bot.Started[0].StartsWith(x), string.Join(" | ", Bot.Started));
                await go();
                T("  and isn't asked again", asked.Count == 2 && Bot.Started.Count == 2);
                set("");
            }
            Bot.OnForm = null;
        });
    }
}
