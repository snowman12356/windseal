using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// Stress tests: impatient clicking, bad files, files that can't be written, things that aren't there. tests\stress.ps1 runs them.
// No game is started: where one is needed, FakeLoader answers in the loader's place, over the same shared memory
public static partial class Drive {
    // ---- real clicks, through the window's own message queue, so everything that normally holds a click back does so here too
    [DllImport("user32")] static extern bool PostMessage(nint h, int m, nint w, nint l);
    [DllImport("user32")] static extern bool IsWindowEnabled(nint h);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern nint GetAncestor(nint h, uint what);

    const int Times = 20;

    // every second click arrives as Windows' double click, as it does when a person clicks fast
    static async Task Clicks(Control c, int times = Times, Point? at = null, int gap = 15, bool right = false) {
        var p = at ?? new Point(c.Width / 2, c.Height / 2);
        nint h = c.Handle, where = p.Y << 16 | p.X & 0xFFFF, top = GetAncestor(h, 2);
        await Task.Run(() => {
            for (int i = 0; i < times; i++) {
                if (IsWindowVisible(h) && IsWindowEnabled(h) && IsWindowEnabled(top)) {
                    PostMessage(h, i % 2 == 1 ? 0x203 : 0x201, 1, where);
                    PostMessage(h, 0x202, 0, where);
                }
                Thread.Sleep(gap);
            }
        });
        await Calm(c.FindForm());
    }

    // until everything that was clicked is done
    static async Task Calm(Control f, int ms = 20000) {
        await Task.Delay(120);
        if (f != null)
            await Wait(() => f.IsDisposed || !f.UseWaitCursor && Application.OpenForms.Count <= 1, ms);
        await Task.Delay(80);
    }

    // what .NET or Windows says by itself, which tells a person nothing
    static readonly Regex Untold = new("Object reference|Parameter|Index was|Could not find|cannot find|being used by another|invalid|denied|Nullable|Collection was|Sequence|Cross-thread|disposed|syntax is incorrect|not a valid|is not empty|already exist[s]?\\.$|Exception");
    static string RawBox() => string.Join(" | ", Bot.Boxes.Where(x => Untold.IsMatch(x)).GroupBy(x => x).Select(g => g.Count() + "x " + g.Key));
    // what the person would read, or null when it worked
    static string Reads(Action a) {
        try {
            a();
            return null;
        } catch (Exception e) { return Plain.Words(e); }
    }
    static void Quiet(string what) {
        T(what + ": no raw system message", RawBox() == "", RawBox());
        Bot.Boxes.Clear();
    }
    static string Shot(string d) => string.Join("\n", All_(d).Select(f => f + " " + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(File.ReadAllBytes(Path.Combine(d, f))))));
    static bool NoLeftovers(Box b) => !Directory.EnumerateFileSystemEntries(b.Dir, "*", SearchOption.AllDirectories).Any(x => x.EndsWith(".part") || x.EndsWith(".new"));
    static string[] Copies(string mod) => Directory.Exists(Path.Combine(Settings.Home, "Ini history", mod))
        ? Directory.GetFiles(Path.Combine(Settings.Home, "Ini history", mod), "*.ini", SearchOption.AllDirectories) : Array.Empty<string>();
    static void Drop(MainForm f, params string[] files) => typeof(Control).GetMethod("OnDragDrop", All).Invoke(f, new object[] {
        new DragEventArgs(new DataObject(DataFormats.FileDrop, files), 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy) });

    // another program that has a file open
    static int Hold(string file) {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Console.WriteLine("held");
        Console.ReadLine();
        return 0;
    }
    sealed class Held : IDisposable {
        readonly System.Diagnostics.Process p;
        public Held(string file) {
            var i = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            i.ArgumentList.Add("--hold");
            i.ArgumentList.Add(file);
            p = System.Diagnostics.Process.Start(i);
            if (p.StandardOutput.ReadLine() != "held")
                throw new Exception("couldn't hold " + file);
        }
        public void Dispose() {
            p.StandardInput.WriteLine();
            p.WaitForExit(5000);
            p.Dispose();
        }
    }

    // a folder this account may read but not write to
    sealed class NoWriting : IDisposable {
        readonly DirectoryInfo d;
        readonly FileSystemAccessRule rule = new(System.Security.Principal.WindowsIdentity.GetCurrent().User,
            FileSystemRights.Write | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny);
        public NoWriting(string dir) {
            d = new(dir);
            var a = d.GetAccessControl();
            a.AddAccessRule(rule);
            d.SetAccessControl(a);
        }
        public void Dispose() {
            var a = d.GetAccessControl();
            a.RemoveAccessRule(rule);
            d.SetAccessControl(a);
        }
    }

    // ================= the map
    static string Inside(string name) {
        using var r = new StreamReader(typeof(Drive).Assembly.GetManifestResourceStream(name));
        return r.ReadToEnd();
    }

    static void Run_map() {
        var src = string.Join("\n", typeof(Drive).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("src/")).Select(Inside));
        var map = Inside("CONTROLS.md");
        var made = new HashSet<string>();
        foreach (var pattern in new[] { "(?:Ui\\.(?:Btn|InkBtn|Chk)|Do|Spot|Link|Tick|Card|AddPage|new PlayButton)\\(\"([^\"]+)\"", "Item\\([^,()]+, (?:null|\"[^\"]*\"), \"([^\"]+)\"" })
            foreach (Match m in Regex.Matches(src, pattern))
                made.Add(m.Groups[1].Value);
        T("the source's controls are found", made.Count > 80, made.Count + " different names");
        var missing = made.Where(x => !map.Contains("`" + x + "`")).ToList();
        T("every one is in CONTROLS.md", missing.Count == 0, string.Join(", ", missing));
        var listed = map.Split('\n').Where(l => l.StartsWith("| `")).Select(l => Regex.Match(l, "^\\| `([^`]+)`").Groups[1].Value).Where(x => x != ".bak").ToList();
        var gone = listed.Where(x => !src.Contains("\"" + x + "\"")).Distinct().ToList();
        T("nothing in CONTROLS.md is gone from the source", listed.Count > 80 && gone.Count == 0, listed.Count + " lines. Gone: " + string.Join(", ", gone));
        foreach (Match m in Regex.Matches(map, "`(?:(\\w+)\\.)?(\\w+)(?:\\([^`]*\\))?`"))
            if (m.Groups[1].Success && m.Groups[1].Value is not ("d3dx" or "blender" or "wwm" or "StressT" or "stress") && !Regex.IsMatch(src, "\\b" + m.Groups[2].Value + "\\b"))
                T("a function in CONTROLS.md exists", false, m.Value);
    }

    // ================= everything, 20 times
    static void Run_every() {
        var b = New("a");
        Set(b, "0a1b2c99");
        Mod(b, @"G1\Twin", "[TextureOverride_1]\nhash = 77770001\n");
        Bot.OnBox = (_, k) => k == MessageBoxButtons.YesNo ? DialogResult.No : DialogResult.OK;
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var names = string.Join(",", Mods.List(s).Select(m => m.Name).Order());
            var clicked = new HashSet<string>();
            foreach (var page in new[] { "Play", "My mods", "Library", "Make a mod", "Tools" })
                foreach (int step in page == "Make a mod" ? new[] { 1, 2, 3 } : new[] { 0 }) {
                    int n = 0;
                    async Task Open() {
                        f.Go(page);
                        if (step > 0)
                            Call(f, "Step", step);
                        await Task.Delay(60);
                    }
                    await Open();
                    var kinds = Tree(f).Where(c => c is AntdUI.Button or AntdUI.Checkbox or ToolCard or PlayButton or LinkLabel or DropArea).ToList();
                    foreach (var c in kinds) {
                        if (c.IsDisposed || !c.Visible || !c.Enabled)
                            continue;
                        int before = unhandled.Count;
                        await Clicks(c, gap: 4);
                        clicked.Add(page + step + c.Text);
                        n++;
                        if (unhandled.Count > before)
                            Note("after " + c.Text + ": " + unhandled[^1]);
                        if (RawBox() != "") {
                            T(page + " " + step + ", " + c.Text + ": no raw system message", false, RawBox());
                            Bot.Boxes.Clear();
                        }
                        Put(f, "started", default(DateTime));
                        await Open();
                    }
                    T(page + (step > 0 ? ", step " + step : "") + ": " + n + " controls, " + Times + " clicks each", (n > 0 || step == 3) && !f.UseWaitCursor);   // step 3 has none until something is ticked; see "spam"
                }
            f.Go("My mods");
            await Task.Delay(100);
            var items = AllItems(f);
            foreach (var i in items) {
                Pick(f, m => m.Name == "Hat");
                for (int k = 0; k < Times; k++)
                    i.PerformClick();
                await Calm(f);
                if (RawBox() != "")
                    T("menu " + i.Text + ": no raw system message", false, RawBox());
                Bot.Boxes.Clear();
            }
            T("the menu: " + items.Count + " items, " + Times + " clicks each", items.Count >= 18);
            T("the same mods are there", string.Join(",", Mods.List(s).Select(m => m.Name).Order()) == names);
            T("and nothing half done is left", NoLeftovers(b));
            T("still usable", f.Enabled && !f.UseWaitCursor && Err(() => f.Go("Play")) == null);
        });
    }

    // ================= impatient clicking
    static void Run_spam() {
        var b = New("a");
        var hat = File.ReadAllText(b.M(@"Hat\Hat.ini"));
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            s.Warned = true;
            s.RunBefore = "echo one start";
            int Starts() => Bot.Started.Count(x => x.Contains("cmd.exe"));
            var play = Get<PlayButton>(f, "play");
            var plain = Get<PlayButton>(f, "plain");
            bool One() => File.Exists(Path.Combine(b.W, "dxgi.dll")) != File.Exists(Path.Combine(b.W, "dxgi.dll.off"));
            f.Go("Play");
            await Task.Delay(200);
            await Clicks(play);
            T("Play with mods x20 starts it once", Starts() == 1 && Game.LoaderOn(b.W), Starts() + " starts");
            T("both buttons are off meanwhile", !play.Enabled && !plain.Enabled);
            Put(f, "started", default(DateTime));
            Call(f, "Tick");
            await Clicks(plain);
            T("Play without mods x20 starts it once", Starts() == 2 && !Game.LoaderOn(b.W) && One(), Starts() + " starts");
            for (int i = 0; i < Times; i++) {
                Put(f, "started", default(DateTime));
                Call(f, "Tick");
                await Clicks(i % 2 == 0 ? play : plain, 1, gap: 1);
            }
            T("with, without, 20 times over: always one loader file, and off at the end", One() && !Game.LoaderOn(b.W) && Starts() == 2 + Times, Starts() + " starts");
            Quiet("Play");

            int had = Backups.List(s).Count;
            await Clicks(B(f, "Back up now"));
            var made = Backups.List(s);
            T("Back up now x20: every backup is whole", made.Count > had && made.All(x => File.Exists(Path.Combine(x, "mods", "Mods", "Hat", "Hat.ini")) && File.Exists(Path.Combine(x, "game", "wwm_dx12.ini"))), made.Count - had + " made");
            Quiet("Back up now");

            f.Go("My mods");
            await Task.Delay(200);
            var g = Grid(f);
            Point Switch(string mod) {
                var row = g.Rows.Cast<DataGridViewRow>().First(r => ((Mod)r.Tag).Name == mod);
                var q = g.GetCellDisplayRectangle(0, row.Index, true);
                return new(q.X + q.Width / 2, q.Y + q.Height / 2);
            }
            await Clicks(g, 1, Switch("Hat"));
            T("one click on the switch turns a mod off", Find(b, "Hat") is { On: false });
            await Clicks(g, Times - 1, Switch("Hat"));
            T("20 clicks: back where it was", Find(b, "Hat") is { On: true } && File.ReadAllText(b.M(@"Hat\Hat.ini")) == hat, "on: " + Find(b, "Hat")?.On);
            await Clicks(g, Times + 1, Switch("Hat"));
            T("21: the other way", Find(b, "Hat") is { On: false });
            for (int i = 0; i < Times; i++)
                await Clicks(g, 1, Switch(new[] { "Hat", "Body", "HideUI" }[i % 3]), 1);
            T("three mods in turn: none lost, none doubled", Mods.List(s).Count == 3 && Directory.GetDirectories(b.M("")).Length == 3 && NoLeftovers(b), string.Join(", ", Directory.GetDirectories(b.M("")).Select(Path.GetFileName)));
            foreach (var m in Mods.List(s).Where(m => !m.On))
                Mods.Set(s, m, true);
            f.Go("My mods");
            Pick(f, m => m.Name == "Hat");
            var order = string.Join(",", Mods.List(s).Select(m => m.Name));
            foreach (var way in new[] { Keys.Down, Keys.Up })
                for (int i = 0; i < Times; i++) {
                    var none = new Message();
                    Call(g, "ProcessCmdKey", none, Keys.Alt | way);
                }
            await Calm(f);
            T("Alt+Down x20, Alt+Up x20: the same mods, Hat first", Mods.List(s).Count == 3 && Mods.List(s)[0].Name == "Hat", order + " > " + string.Join(",", Mods.List(s).Select(m => m.Name)));
            Quiet("My mods");

            Call(f, "OpenSet", Set(b, "0a1b2c99 Scarf"));
            await Task.Delay(400);
            Gallery(f).Controls[0].Controls.OfType<AntdUI.Checkbox>().First().Checked = true;
            Call(f, "Step", 3);
            await Clicks(Get<AntdUI.Button>(f, "build"));
            T("Make the mod x20 makes one", Mods.List(s).Count == 4 && Find(b, "Scarf") != null, string.Join(", ", Mods.List(s).Select(m => m.Name)) + " " + LastBox);
            Quiet("Make the mod");
            if (Find(b, "Scarf") != null)
                Mods.Remove(s, Find(b, "Scarf"));
            f.Go("My mods");

            var find = Get<TextBox>(f, "modFind");
            for (int i = 0; i < Times; i++)
                find.Text = i % 2 == 0 ? "ha" : "zzz";
            find.Text = "";
            T("searching back and forth: all mods are back", g.Rows.Count == 3);
            var nav = Tree(f).OfType<NavItem>().ToList();
            for (int i = 0; i < Times * 2; i++)
                await Clicks(nav[i % nav.Count], 1, gap: 1);
            T("the five pages, 8 times round: one page shows", new[] { "Play", "My mods", "Library", "Make a mod", "Tools" }.Count(f.On) == 1 && nav.Count(n => n.Selected) == 1);
            Quiet("Pages");
        });
    }

    // ================= the loader's side of the shared memory, as in loader\src\hunt.inl
    sealed class FakeLoader : IDisposable {
        readonly System.IO.MemoryMappedFiles.MemoryMappedFile m;
        readonly System.IO.MemoryMappedFiles.MemoryMappedViewAccessor v;
        readonly Thread t;
        volatile bool stop;
        public int ReloadTakes = 150, ExportTakes = 60, Meshes = 6, Reloads;
        public volatile bool Answers = true;
        public readonly List<uint> Exports = new();
        public uint On => v.ReadUInt32(8);
        public FakeLoader() {
            m = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateOrOpen(Environment.GetEnvironmentVariable("WWMTOOL_TEST_MEMORY"), 632 + 48 * 8192);
            v = m.CreateViewAccessor();
            v.Write(4, 6u);
            v.Write(16, (uint)Environment.TickCount);
            v.Write(0, 0x544E5548u);
            t = new(Loop) { IsBackground = true };
            t.Start();
        }
        void Loop() {
            uint seen = v.ReadUInt32(32), frame = 0;
            for (; !stop; Thread.Sleep(50)) {   // the real one looks every 50 ms too
                v.Write(16, (uint)Environment.TickCount);
                if (Answers && v.ReadUInt32(568) is var q && q != v.ReadUInt32(572)) {
                    Thread.Sleep(ReloadTakes);
                    Reloads++;
                    v.Write(572, q);
                }
                if (v.ReadUInt32(8) == 0)
                    continue;
                v.Write(20, ++frame);
                for (int i = 0; i < Meshes; i++) {
                    long at = 632 + 48 * i;
                    if (v.ReadUInt32(at) != 2) {
                        v.Write(at + 4, 0x10000001u + (uint)i);
                        v.Write(at + 8, 1u);
                        v.Write(at + 12, 300u);
                        v.Write(at + 24, 7ul);
                        v.Write(at, 2u);
                    }
                    v.Write(at + 40, frame);
                }
                if (!Answers || v.ReadUInt32(32) is var e && e == seen)
                    continue;
                seen = v.ReadUInt32(32);
                uint ib = v.ReadUInt32(36);
                var b = new byte[520];
                v.ReadArray(48, b, 0, b.Length);
                Thread.Sleep(ExportTakes);
                int n = 0;
                try {
                    var tex = new byte[48 + 16 * 8 * 4];
                    Array.Fill(tex, (byte)(ib * 9), 48, tex.Length - 48);
                    "WWMTEX1"u8.CopyTo(tex);
                    foreach (var (o, x) in new[] { (8, 16), (12, 8), (16, 28), (20, 0) })
                        BitConverter.GetBytes(x).CopyTo(tex, o);
                    File.WriteAllBytes(Path.Combine(Encoding.Unicode.GetString(b).TrimEnd('\0'), "t00.wwmtex"), tex);
                    n = 1;
                } catch (IOException) { } catch (UnauthorizedAccessException) { }
                lock (Exports)
                    Exports.Add(ib);
                v.Write(44, n);
                v.Write(40, seen);
            }
        }
        public void Dispose() {
            stop = true;
            t.Join();
            v.Write(0, 0u);
            v.Dispose();
            m.Dispose();
        }
    }

    static void Run_huntspam() {
        var b = New("a");
        using var loader = new FakeLoader();
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var hunter = Get<Hunter>(f, "hunter");
            await Wait(() => hunter.Connected);
            T("connected", hunter.Connected && hunter.CanReload);
            int Marked() => hunter.Rows().Count(r => (r.Flag & 1) != 0);
            bool Live() => Get<bool>(f, "Active");
            var main1 = Get<AntdUI.Button>(f, "main1");
            var stop1 = Get<AntdUI.Button>(f, "stop1");
            f.Go("Make a mod");
            await Task.Delay(200);
            int good = 0;
            for (int i = 0; i < Times; i++) {
                await Clicks(main1, 1, gap: 1);
                bool on = Live() && loader.On == 1;
                await Clicks(stop1, 1, gap: 1);
                if (on && !Live() && loader.On == 0)
                    good++;
            }
            T("Start, Cancel, 20 times: on and off each time", good == Times, good + " of " + Times);
            await Clicks(main1);
            T("Start x20 ends in the questions, not in an error", Live() && Bot.Boxes.All(x => x.StartsWith("Nothing to search yet")), LastBox);   // the second click can be there before the first mesh
            Bot.Boxes.Clear();
            var yes = Get<AntdUI.Button>(f, "yes");
            if (yes.Visible)
                await Clicks(yes);
            T("Yes x20 stops at one thing", Get<Finder>(f, "finder") is null or { Done: true });
            if (Live())
                await Clicks(stop1);
            T("Cancel x20: off, and nothing blinks", !Live() && loader.On == 0 && Marked() == 0, Marked() + " marked");
            await Clicks(main1, 1);
            var full = Get<AntdUI.Checkbox>(f, "full");
            for (int i = 0; i < Times + 1; i++)
                full.Checked = !full.Checked;
            await Task.Delay(300);
            var hg = Get<DataGridView>(f, "hg");
            T("Show the full list x21: every mesh once", full.Checked && hg.Rows.Count == loader.Meshes, hg.Rows.Count + " lines");
            Call(f, "StopHunt");
            Quiet("Make a mod");

            // reload: the loader looks every 50 ms and takes a while to read the mods
            f.Go("My mods");
            await Wait(() => Get<ToolCard>(f, "reload").Visible);
            await Clicks(Get<ToolCard>(f, "reload"), 1);
            await Task.Delay(500);
            T("Reload in game once", loader.Reloads == 1 && Bot.Boxes.Count == 0, LastBox);
            await Clicks(Get<ToolCard>(f, "reload"));
            await Task.Delay(3000);
            T("Reload in game x20: it did reload, so it doesn't say the game didn't answer", Bot.Boxes.Count == 0, Bot.Boxes.Count + "x " + LastBox);
            Bot.Boxes.Clear();
            loader.Answers = false;
            await Clicks(Get<ToolCard>(f, "reload"), 1);
            await Task.Delay(3000);
            T("a game that hangs is explained once", Bot.Boxes.Count == 1 && LastBox.Contains("didn't answer"), Bot.Boxes.Count + "x " + LastBox);
            loader.Answers = true;
            await Task.Delay(300);
            Bot.Boxes.Clear();

            // collecting
            f.Go("Library");
            await Task.Delay(200);
            var collect = Get<AntdUI.Button>(f, "collect");
            await Clicks(collect);
            await Task.Delay(1500);
            T("Start collecting x20: off again", !Get<bool>(f, "collecting"));
            T("what was saved is whole", Library.List(s).All(a => File.Exists(a.Thumb) && Library.Colour(a.Dir, a.Id) != null));
            async Task Fresh() {
                Library.Delete(s, Library.List(s));
                await (Task)Call(f, "LoadLibrary");
                lock (loader.Exports)
                    loader.Exports.Clear();
            }
            loader.Meshes = 12;
            loader.ExportTakes = 250;
            await Fresh();
            await Clicks(collect, 1);
            await Wait(() => Library.List(s).Count == 12, 15000);
            T("started once: everything is collected, each read once", Library.List(s).Count == 12 && loader.Exports.Count == 12, Library.List(s).Count + " of 12, read " + loader.Exports.Count + " times");
            await Clicks(collect, 1);
            await Task.Delay(900);
            await Fresh();
            await Clicks(collect, 1);
            await Wait(() => { lock (loader.Exports) return loader.Exports.Count >= 1; });
            await Clicks(collect, 2, gap: 1);
            T("double click on Stop collecting: it goes on", Get<bool>(f, "collecting"));
            await Wait(() => Library.List(s).Count == 12, 15000);
            await Task.Delay(800);
            List<uint> twice;
            lock (loader.Exports)
                twice = loader.Exports.GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            T("and still collects everything", Library.List(s).Count == 12, Library.List(s).Count + " of 12. Log: " + (File.Exists(Log.At) ? string.Join(" / ", File.ReadLines(Log.At).Where(x => x.Contains("library")).Take(3)) : "none"));
            T("and read from the game once, not by two collectors at a time", twice.Count <= 1, twice.Count + " of 12 were read more than once");
            if (Get<bool>(f, "collecting"))
                await Clicks(collect, 1);
            await Task.Delay(900);
            T("nothing half done in the library", !Directory.GetDirectories(s.Library, "*.part").Any());
            Quiet("Library");
        });
    }

    // ================= bad files
    static void Run_badinput() {
        var b = New("a");
        string P(string n) => Path.Combine(b.Dir, n);
        const string ini = "[TextureOverride_X]\nhash = 0000beef\nps-t0 = Resource_X\n[Resource_X]\nfilename = x.dds\n";
        byte[] Good() => File.ReadAllBytes(Zip(b, "good.zip", ("Good/g.ini", ini), ("Good/x.dds", new string('x', 5000))));
        var bad = new List<(string what, string file)>();
        void Put1(string what, string name, byte[] bytes) {
            File.WriteAllBytes(P(name), bytes);
            bad.Add((what, P(name)));
        }
        var z = Good();
        Put1("text called .zip", "text.zip", Encoding.UTF8.GetBytes("not a zip"));
        Put1("an empty file called .zip", "nothing.zip", Array.Empty<byte>());
        Put1("a .zip cut off halfway", "half.zip", z[..(z.Length / 2)]);
        var hurt = z.ToArray();
        for (int i = 40; i < 70; i++)
            hurt[i] ^= 0x5A;
        Put1("a .zip with damaged contents", "hurt.zip", hurt);
        Put1("a damaged .7z", "bad.7z", Encoding.UTF8.GetBytes("7z\xbc\xaf'\x1c junk"));
        Directory.CreateDirectory(P("Empty folder"));
        bad.Add(("an empty folder", P("Empty folder")));
        Directory.CreateDirectory(P(@"Pictures only\deep"));
        File.WriteAllText(P(@"Pictures only\deep\a.dds"), "x");
        bad.Add(("a folder without .ini", P("Pictures only")));
        bad.Add(("a .zip without .ini", Zip(b, "noini.zip", ("Thing/a.dds", "x"), ("Thing/readme.txt", "hi"))));
        bad.Add(("a .zip with only desktop.ini", Zip(b, "desk.zip", ("Thing/desktop.ini", "x"), ("d3dx.ini", "x"))));
        bad.Add(("a file that's gone", P("gone.zip")));

        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var was = Shot(b.Mods);
            int temps() => Directory.GetDirectories(Path.GetTempPath(), "wwmmod*").Length;
            int t0 = temps();
            foreach (var (what, file) in bad) {
                Bot.Boxes.Clear();
                Drop(f, file);
                await Calm(f);
                T("dropping " + what + " is explained, and changes nothing", Bot.Boxes.Count == 1 && RawBox() == "" && Shot(b.Mods) == was, Bot.Boxes.Count + "x " + LastBox);
            }
            T("no temporary folders are left", temps() <= t0, temps() - t0 + " left");
            Bot.Boxes.Clear();
            Drop(f, bad.Select(x => x.file).Append(Zip(b, "fine.zip", ("Fine/f.ini", ini))).ToArray());
            await Calm(f);
            T("all of them and a good one at once: the good one is added", Find(b, "Fine") != null && Bot.Boxes.Count >= bad.Count, Bot.Boxes.Count + " messages");
            Quiet("Dropping");

            // names a person can really have
            foreach (var n in new[] { "with   spaces", "Hat & Cape (v2) [final] {x} 50% #1", "it's ok, really; yes=no!", "$HOME @me ^caret~ `tick`", "帽子 모자 Ñandú", "🎩 top hat", "-dash", "a.b.c" }) {
                Bot.Boxes.Clear();
                var d = Directory.CreateDirectory(Path.Combine(P("from & to 100%"), n)).FullName;
                File.WriteAllText(Path.Combine(d, "m.ini"), ini);
                File.WriteAllText(Path.Combine(d, "x.dds"), "x");
                Drop(f, d);
                await Calm(f);
                var m = Find(b, n);
                string e = m == null ? "not installed: " + LastBox : Err(() => {
                    for (int i = 0; i < Times; i++)
                        Mods.Set(s, Find(b, n), i % 2 == 1);
                    Mods.AddKey(s, Find(b, n), "F9");
                    if (Presets.Read(s, Find(b, n)) is not { Count: 1 } p)
                        throw new Exception("the new key isn't a preset");
                    Presets.Set(s, p[0], "0");
                    if (!Presets.Is(s, Presets.Read(s, Find(b, n))[0], "0"))
                        throw new Exception("the preset isn't kept");
                    Mods.SwapId(Find(b, n), 0xbeef, 0xcafe);
                    Mods.Check(s, Find(b, n));
                    var zip = Path.Combine(P("from & to 100%"), n + ".zip");
                    Mods.Pack(s, Find(b, n), zip);
                    Mods.Remove(s, Find(b, n));
                    Mods.Install(s, zip);
                    if (Find(b, n) is not { On: true } back || !back.Meshes.SequenceEqual(new[] { 0xcafeu }))
                        throw new Exception("not the same after packing and adding it again");
                    Mods.Remove(s, Find(b, n));
                });
                T("the whole round with \"" + n + "\"", e == null, e);
            }
            Bot.Boxes.Clear();

            // .ini files that can't be written, put in the mods folder by hand
            Mod(b, "Stone", "[TextureOverride_S]\nhash = 0a1b2c3d\nps-t0 = null\n\n[KeyStone]\nkey = F7\ntype = cycle\n$x = 0, 1\n");
            Mod(b, "Rock", "[TextureOverride_R]\nhash = 00abcdef\nps-t0 = null\n");
            foreach (var n in new[] { "Stone", "Rock" })
                File.SetAttributes(b.M(n + "\\" + n + ".ini"), FileAttributes.ReadOnly);
            var stone = File.ReadAllBytes(b.M(@"Stone\Stone.ini"));
            bool Whole() => File.ReadAllBytes(Find(b, "Stone").Inis[0]).AsSpan().SequenceEqual(stone);
            f.Go("My mods");
            await Task.Delay(150);
            Pick(f, m => m.Name == "Stone");
            Bot.Boxes.Clear();
            await Choose(f, "Turn");
            T("read-only .ini: the switch works", Find(b, "Stone") is { On: false } && RawBox() == "", LastBox);
            T("and the list shows it", ((Mod)Grid(f).CurrentRow.Tag).Name == "Stone" && !Cur(f).On && Directory.Exists(Cur(f).Dir));
            await Choose(f, "Turn");
            T("and back on", Find(b, "Stone") is { On: true } && Cur(f).On && Directory.Exists(Cur(f).Dir) && RawBox() == "", LastBox);
            Bot.Boxes.Clear();
            Pick(f, m => m.Name == "Stone");
            for (int i = 0; i < 4; i++)
                await Choose(f, i < 2 ? "Move up" : "Move down");
            T("read-only .ini: the load order gives no raw message", RawBox() == "", RawBox());
            T("and the list still fits the folders", Grid(f).Rows.Cast<DataGridViewRow>().All(r => Directory.Exists(((Mod)r.Tag).Dir)));
            Bot.Boxes.Clear();
            Pick(f, m => m.Name == "Rock");
            answers.Enqueue(new[] { "F8" });
            await Choose(f, "Add an on/off key");
            T("read-only .ini: an on/off key is added, or it's explained", Find(b, "Rock").RawKeys.Contains("F8") || Bot.Boxes.Count == 1 && RawBox() == "", LastBox);
            Bot.Boxes.Clear();
            var k = ModKeys.Read(s, Find(b, "Stone"))[0];
            Call(f, "ShowKeys", true);
            Pick(f, m => m.Name == "Stone");
            await Task.Delay(100);
            await ((Task)Call(f, "ChangeKey", k, "F11")).ContinueWith(x => { if (x.IsFaulted) Bot.Boxes.Add(Plain.Words(x.Exception)); });
            T("read-only .ini: a key is changed, or it's explained", ModKeys.Read(s, Find(b, "Stone"))[0].Raw == "F11" || Whole() && RawBox() == "", LastBox);
            Bot.Boxes.Clear();
            using (var ed = new IniEditor(s, Find(b, "Stone"), () => Task.FromResult(false))) {
                ed.Show();
                ed.Box.AppendText("; mine\r\n");
                await ed.SaveNow();
                T("read-only .ini: the editor saves, or explains and keeps what was typed", !ed.Changed || ed.Box.Text.Contains("; mine") && Bot.Boxes.Count == 1 && RawBox() == "", LastBox);
                Bot.OnBox = (_, _) => DialogResult.Yes;
                ed.Close();
            }
            Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            T("no .new files are left", NoLeftovers(b));
            Bot.Boxes.Clear();

            // something else takes a mod away while the list shows it
            var ways = AllItems(f).Select(i => i.Text).Where(t => !t.StartsWith("Changed mesh") && !t.StartsWith("Remove")).ToList();
            foreach (var gone in new[] { "its .ini", "the whole mod" }) {
                var said = new List<string>();
                foreach (var way in ways) {
                    var d = Mod(b, "Ghost", ini);
                    f.Go("My mods");
                    Call(f, "LoadMods", d);
                    if (gone == "its .ini")
                        File.Delete(Path.Combine(d, "Ghost.ini"));
                    else
                        Directory.Delete(d, true);
                    Bot.Boxes.Clear();
                    answers.Clear();
                    answers.Enqueue(way.StartsWith("Fix") ? new[] { null, "0000cafe", MeshIds.OneMod } : new[] { "F6" });
                    var i = AllItems(f).FirstOrDefault(x => x.Text == way) ?? Menu(f, "Turn");
                    i.Enabled = true;
                    i.PerformClick();
                    await Calm(f, 3000);
                    if (RawBox() != "")
                        said.Add(way + ": " + RawBox());
                    foreach (var x in new[] { "Ghost", "DISABLED_Ghost", "F6", @"F6\Ghost" })
                        if (Directory.Exists(b.M(x)))
                            Mods.Delete(b.M(x));
                }
                if (gone != "its .ini") {
                    var d = Mod(b, "Ghost", ini);
                    Call(f, "LoadMods", d);
                    var g = Grid(f);
                    var at = g.GetCellDisplayRectangle(1, g.CurrentRow.Index, true);
                    Directory.Delete(d, true);
                    Bot.Boxes.Clear();
                    await Clicks(g, 1, new Point(at.X + 20, at.Y + at.Height / 2));
                    T("clicking it says so, and it leaves the list", Bot.Boxes.Count == 1 && LastBox == "\"Ghost\" isn't there any more." && !g.Rows.Cast<DataGridViewRow>().Any(r => ((Mod)r.Tag).Name == "Ghost"), Bot.Boxes.Count + "x " + LastBox);
                }
                T(gone + " is deleted while the list shows it: no raw system message in " + ways.Count + " menu items", said.Count == 0, said.Count + ": " + string.Join(" | ", said));
            }
            Bot.Boxes.Clear();
        });
    }

    // ================= Fix its mesh ID
    static void Run_idfix() {
        var b = New("a");
        var s = b.S;
        const string many = "; hash = 0a1b2c3d in a note\r\n[TextureOverride_One]\r\nhash = 0a1b2c3d\r\nmatch_first_index = 0\r\nps-t0 = null\r\n\r\n"
            + "[TextureOverride_Two]\r\n\tHASH=0A1B2C3D ; same mesh\r\nmatch_first_index = 300\r\n\r\n[TextureOverride_Other]\r\nhash = 11111111\r\n\r\n"
            + "[ShaderOverride_S]\r\nhash = 0a1b2c3d0a1b2c3d\r\n\r\n[TextureOverride_NoHash]\r\nps-t0 = null\r\n\r\n[Resource_a]\r\nfilename = 0a1b2c3d.dds\r\n";
        Mod(b, "Many", many);
        var f1 = b.M(@"Many\Many.ini");
        T("several blocks: both with this ID change, nothing else", Mods.SwapId(Find(b, "Many"), 0x0a1b2c3d, 0xdeadbeef) == 2
            && File.ReadAllText(f1) == many.Replace("One]\r\nhash = 0a1b2c3d", "One]\r\nhash = deadbeef").Replace("HASH=0A1B2C3D", "HASH=deadbeef"), File.ReadAllText(f1));
        T("the file as it was is kept, letter for letter", Copies("Many") is { Length: 1 } c && File.ReadAllText(c[0]) == many);
        var now = File.ReadAllBytes(f1);
        T("an ID that isn't in it: nothing changes, no copy", Mods.SwapId(Find(b, "Many"), 0x22222222, 0x33333333) == 0 && File.ReadAllBytes(f1).AsSpan().SequenceEqual(now) && Copies("Many").Length == 1);
        Mods.SwapId(Find(b, "Many"), 0xdeadbeef, 0x0a1b2c3d);
        for (int i = 0; i < Times; i++)
            Mods.SwapId(Find(b, "Many"), i % 2 == 0 ? 0x0a1b2c3du : 0xdeadbeef, i % 2 == 0 ? 0xdeadbeefu : 0x0a1b2c3d);
        T("there and back 20 times: only the ID's capitals differ", File.ReadAllText(f1).Equals(many, StringComparison.OrdinalIgnoreCase), File.ReadAllText(f1));
        File.WriteAllText(f1, many);

        // can't be written
        string e;
        void Safe(string what, string mod, Func<IDisposable> block, params string[] files) {
            var was = files.ToDictionary(x => x, File.ReadAllBytes);
            using (block())
                e = Reads(() => Mods.SwapId(Find(b, mod), 0x0a1b2c3d, 0xdeadbeef));
            bool done = files.All(x => File.ReadAllText(x).Contains("deadbeef")), same = files.All(x => File.ReadAllBytes(x).AsSpan().SequenceEqual(was[x]));
            T(what + ": all of it or nothing", done || same, same ? "" : "changed: " + string.Join(", ", files.Where(x => !File.ReadAllBytes(x).AsSpan().SequenceEqual(was[x])).Select(Path.GetFileName)));
            T(what + ": works, or says why in plain words", e == null ? done : !Untold.IsMatch(e) && files.Any(x => e.Contains("\"" + Path.GetFileName(x) + "\"")), e);
            foreach (var (x, y) in was) {
                File.SetAttributes(x, FileAttributes.Normal);
                File.WriteAllBytes(x, y);
            }
            T(what + ": no .new files are left", NoLeftovers(b));
        }
        IDisposable Set1(string x) {
            File.SetAttributes(x, FileAttributes.ReadOnly);
            return new MemoryStream();
        }
        Safe("a read-only .ini", "Many", () => Set1(f1), f1);
        Safe("an .ini open in another program", "Many", () => new Held(f1), f1);
        Safe("no write permission", "Many", () => new NoWriting(b.M("Many")), f1);
        Mod(b, "Pair", "[TextureOverride_A]\nhash = 0a1b2c3d\nps-t0 = null\n", "a.ini");
        Mod(b, "Pair", "[TextureOverride_B]\nhash = 0a1b2c3d\nps-t1 = null\n", "b.ini");
        Safe("two .ini files, the second read-only", "Pair", () => Set1(b.M(@"Pair\b.ini")), b.M(@"Pair\a.ini"), b.M(@"Pair\b.ini"));
        Safe("two .ini files, the second open in another program", "Pair", () => new FileStream(b.M(@"Pair\b.ini"), FileMode.Open, FileAccess.Read, FileShare.Read), b.M(@"Pair\a.ini"), b.M(@"Pair\b.ini"));

        var odd = Path.Combine(Mod(b, "it's 'mine'", "x"), "it's 'mine'.ini");
        File.SetAttributes(odd, FileAttributes.ReadOnly);
        T("a name with quotes in it is said whole", Reads(() => IniText.Write(odd, "y")) is { } q && q.StartsWith("\"it's 'mine'.ini\" is read-only"), Reads(() => IniText.Write(odd, "y")));
        File.SetAttributes(odd, FileAttributes.Normal);
        Mods.Delete(Path.GetDirectoryName(odd));

        // the list for all mods
        var list = Path.Combine(b.Mods, "mesh_ids.ini");
        MeshIds.Change(s, 0x01010101, 0x02020202);
        var kept = File.ReadAllBytes(list);
        File.SetAttributes(list, FileAttributes.ReadOnly);
        e = Reads(() => MeshIds.Change(s, 0x0a1b2c3d, 0xdeadbeef));
        T("a read-only list for all mods stays whole", e == null || File.ReadAllBytes(list).AsSpan().SequenceEqual(kept), e);
        T("and it's written, or explained in plain words", e == null || !Untold.IsMatch(e) && e.Contains("mesh_ids.ini"), e);
        File.SetAttributes(list, FileAttributes.Normal);
        File.Delete(list);

        Gui(async f => {
            f.Go("My mods");
            await Task.Delay(150);
            async Task<string> Ask(string mod, params string[] a) {
                Bot.Boxes.Clear();
                Pick(f, m => m.Name == mod);
                answers.Enqueue(a);
                await Choose(f, "Fix its mesh ID");
                return LastBox;
            }
            foreach (var (what, id) in new[] { ("nothing", ""), ("too short", "1234"), ("not an ID", "zzzzzzzz"), ("a shader's ID", "0a1b2c3d0a1b2c3d") })
                T("new ID: " + what + " is refused", (await Ask("Many", null, id, MeshIds.OneMod)).Contains("8 characters") && File.ReadAllText(f1) == many, LastBox);
            await Ask("Many", "99999999", "deadbeef", MeshIds.OneMod);
            T("an old ID that isn't in the mod changes nothing", Bot.Boxes.Count == 0 && File.ReadAllText(f1) == many, LastBox);   // it says so in a short message that goes away by itself
            await Ask("Many", "0a1b2c3d", "deadbeef", MeshIds.OneMod);
            T("the window changes both places", Bot.Boxes.Count == 0 && Regex.Matches(File.ReadAllText(f1), "(?m)=\\s*deadbeef").Count == 2, LastBox);
            using (var ed = new IniEditor(s, Find(b, "Many"), () => Task.FromResult(false))) {
                ed.Show();
                ed.Previous();
                await ed.SaveNow();
                T("Last version, Save: as it was", File.ReadAllText(f1) == many && !ed.Changed, File.ReadAllText(f1));
            }
            T("a mod that changes no mesh is explained", (await Ask("HideUI", null, "deadbeef", MeshIds.OneMod)).Contains("doesn't change any mesh"), LastBox);
            Quiet("Fix its mesh ID");
        });
    }

    // ================= things that aren't there
    static void Run_missing() {
        if (System.Diagnostics.Process.GetProcessesByName("wwm").Length > 0) {
            Note("skipped: close the game to run this one");
            return;
        }
        Environment.SetEnvironmentVariable("WWMTOOL_TEST_CLOSED", null);   // so Launch does its real checks. Starting programs is still replaced by Stubs.cs
        Missing();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Missing() {
        var b = New("a");
        var dir = Set(b, "0a1b2c99");
        File.WriteAllText(Shapes.Out(dir), "a shape");
        var exe = Path.Combine(b.W, "wwm.exe");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            s.Warned = true;
            var play = Get<PlayButton>(f, "play");
            string Health() => string.Join(" ", Tree(f).OfType<Label>().Where(l => l.Text.StartsWith("!  ")).Select(l => l.Text));
            async Task Click(Control c, string what, string says) {
                Bot.Boxes.Clear();
                Bot.Started.Clear();
                await Clicks(c, 1);
                T(what, Bot.Boxes.Count == 1 && LastBox.Contains(says) && RawBox() == "" && Bot.Started.Count == 0, Bot.Boxes.Count + "x " + LastBox + " / " + string.Join(", ", Bot.Started));
            }
            f.Go("Play");
            await Clicks(play, 1);
            T("with the game there, it would be started", Bot.Started.Count == 1 && Bot.Boxes.Count == 0, string.Join(" | ", Bot.Started) + LastBox);
            Put(f, "started", default(DateTime));
            File.Move(exe, exe + ".gone");
            f.Go("Play");
            await Task.Delay(100);
            T("wwm.exe gone: the page says so", Health().Contains("wasn't found"), Health());
            await Click(play, "Play with mods without wwm.exe is explained", "wasn't found");
            T("and can be pressed again", play.Enabled);
            await Click(Get<PlayButton>(f, "plain"), "Play without mods without wwm.exe is explained", "wasn't found");

            foreach (var (page, button) in new[] { ("Make a mod", "main1"), ("Library", "collect") }) {
                f.Go(page);
                await Task.Delay(100);
                Bot.OnBox = (_, _) => DialogResult.No;
                Bot.Boxes.Clear();
                await Clicks(Get<AntdUI.Button>(f, button), 1);
                T(page + " with the game closed asks to start it; No does nothing", Bot.Boxes.Count == 1 && LastBox.StartsWith("Start the game") && !Get<bool>(f, "Active") && !Get<bool>(f, "collecting"), LastBox);
                Bot.OnBox = (_, _) => DialogResult.Yes;
                Bot.Boxes.Clear();
                await Clicks(Get<AntdUI.Button>(f, button), 1);
                T("Yes without wwm.exe is explained", Bot.Boxes.Count == 2 && LastBox.Contains("wasn't found"), string.Join(" | ", Bot.Boxes));
            }
            File.Move(exe + ".gone", exe);

            // the loader
            var dll = Path.Combine(b.W, "dxgi.dll");
            foreach (var x in new[] { dll, dll + ".off" })
                if (File.Exists(x))
                    File.Move(x, dll + ".kept", true);
            f.Go("Play");
            T("no loader: the page says so", Health().Contains("loader"), Health());
            await Click(play, "Play with mods without the loader is explained", "loader");
            File.WriteAllText(dll, "something else");
            await Click(play, "someone else's dxgi.dll is left alone", "isn't Windseal's");
            T("letter for letter", File.ReadAllText(dll) == "something else");
            File.Move(dll + ".kept", dll, true);

            // the connection to the game couldn't be made
            var hunter = Get<Hunter>(f, "hunter");
            f.hunter = null;
            f.Go("Make a mod");
            await Click(Get<AntdUI.Button>(f, "main1"), "no connection at all is explained", "connection");
            f.hunter = hunter;

            // Blender
            Call(f, "OpenSet", dir);
            await Task.Delay(300);
            var blend = Tree(f).OfType<AntdUI.Button>().First(x => x.Text.StartsWith("Edit its shape"));
            var fake = Path.Combine(b.Dir, "blender.exe");
            File.WriteAllText(fake, "not a program");
            s.Blender = fake;
            await Clicks(blend, 1);
            T("Blender where it was picked is started", Bot.Started.LastOrDefault()?.StartsWith(fake) == true, Bot.Started.LastOrDefault());
            File.Delete(fake);
            Bot.Started.Clear();
            Bot.Boxes.Clear();
            int asked = Bot.Log.Count(x => x.StartsWith("file dialog") && x.Contains("blender"));
            await Clicks(blend, 1);
            asked = Bot.Log.Count(x => x.StartsWith("file dialog") && x.Contains("blender")) - asked;
            if (Shapes.FindBlender(new Settings()) is { } real)
                T("a picked Blender that's gone: the installed one is used", Bot.Started.Count == 1 && Bot.Started[0].StartsWith(real) && asked == 0, string.Join(" | ", Bot.Started));
            else
                T("no Blender: it asks where it is, and Cancel does nothing", Bot.Started.Count == 0 && asked == 1 && Bot.Boxes.Count == 0, LastBox);
            File.Delete(Shapes.Out(dir));
            Bot.Boxes.Clear();
            T("a set without a shape is explained", Friendly(Err(() => Call(f, "OpenBlender"))));

            // the rest
            s.Paint = Path.Combine(b.Dir, "gone.exe");
            Bot.Started.Clear();
            await Clicks(Tree(Gallery(f)).OfType<PictureBox>().First(), 1);
            T("a paint program that's gone: Windows' own is used", Bot.Started.Count == 1 && Bot.Started[0].Contains(".png") && Bot.Boxes.Count == 0, string.Join(" | ", Bot.Started) + LastBox);
            Directory.Move(b.Mods, b.Mods + " gone");
            foreach (var page in new[] { "Play", "My mods", "Library", "Make a mod", "Tools" })
                f.Go(page);
            await Calm(f);
            T("the mods folder is gone: every page opens", RawBox() == "", RawBox());
            f.Go("Play");
            T("and Play says so", Health().Contains("mods folder"), Health());
            Bot.Boxes.Clear();
            await Clicks(B(f, "Back up now"), 1);
            T("nothing to back up is explained", Bot.Boxes.Count == 1 && RawBox() == "", LastBox);
        });
    }

    // ================= clearing up
    static void Run_cleanup() {
        var b = New("a");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var empty = Get<ToolCard>(f, "empty");
            void Junk(string name, int files) {
                var d = Path.Combine(s.Removed, name);
                for (int i = 0; i < files; i++) {
                    if (i % 100 == 0)
                        Directory.CreateDirectory(Path.Combine(d, "part " + i / 100));
                    File.WriteAllBytes(Path.Combine(d, "part " + i / 100, i + ".dds"), new byte[2000]);
                }
                File.WriteAllText(Path.Combine(d, "m.ini"), "x");
                File.SetAttributes(Path.Combine(d, "m.ini"), FileAttributes.ReadOnly);
            }
            f.Go("My mods");
            await Task.Delay(100);
            T("nothing removed: no card to press", !empty.Visible);
            Bot.Boxes.Clear();
            var e = "";
            try {
                await (Task)Call(f, "Empty");
            } catch (Exception x) { e = x.Message; }
            T("and nothing to delete is explained", e.Contains("no removed mods"), e);

            // huge
            foreach (var n in new[] { "Big 1", "Big 2", "Big 3" })
                Junk(n, 3000);
            f.Go("My mods");
            await Task.Delay(100);
            T("the card counts them", empty.Visible && empty.Line.StartsWith("3 "), empty.Line);
            Bot.OnBox = (_, _) => DialogResult.No;
            await Clicks(empty);
            T("answered No: all there", Directory.GetDirectories(s.Removed).Length == 3);
            Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            Bot.Boxes.Clear();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long still = 0, last = 0;
            using (var beat = new System.Windows.Forms.Timer { Interval = 15 }) {
                beat.Tick += (_, _) => { still = Math.Max(still, sw.ElapsedMilliseconds - last); last = sw.ElapsedMilliseconds; };
                beat.Start();
                await Clicks(empty);
            }
            T("9,000 files are deleted", Directory.GetDirectories(s.Removed).Length == 0 && !empty.Visible, sw.ElapsedMilliseconds + " ms");
            T("the window doesn't freeze meanwhile", still < 1000, "longest " + still + " ms");
            T("asked once, however often it's clicked", Bot.Boxes.Count(x => x.StartsWith("Delete")) == 1, Bot.Boxes.Count + " messages: " + LastBox);
            Quiet("Removed mods");

            // in use by another program
            foreach (var n in new[] { "A free", "B in use", "C free" })
                Junk(n, 20);
            f.Go("My mods");
            await Task.Delay(100);
            using (new Held(Path.Combine(s.Removed, "B in use", "part 0", "3.dds"))) {
                await Clicks(empty, 1);
                T("one file in use: said once, in plain words", Bot.Boxes.Count == 2 && RawBox() == "", LastBox);
                T("the others are deleted all the same", !Directory.Exists(Path.Combine(s.Removed, "A free")) && !Directory.Exists(Path.Combine(s.Removed, "C free")), string.Join(", ", Directory.GetDirectories(s.Removed).Select(Path.GetFileName)));
                T("the card still offers what's left", empty.Visible && empty.Line.StartsWith(Directory.GetDirectories(s.Removed).Length + " "), empty.Line);
            }
            Bot.Boxes.Clear();
            await Clicks(empty, 1);
            T("and once it's free, it goes", Directory.GetDirectories(s.Removed).Length == 0 && !empty.Visible, LastBox);
            T("the installed mods are untouched", Mods.List(s).Count == 3);
            Bot.Boxes.Clear();

            // the library
            void Thing(int i) {
                var d = Path.Combine(s.Library, (0x20000000 + i).ToString("x8"));
                Directory.CreateDirectory(d);
                File.WriteAllText(d + "\\item.json", "{\"triangles\":9,\"pictures\":1,\"added\":\"2026-12-27T10:00:00\"}");
                File.WriteAllBytes(d + "\\" + Path.GetFileName(d) + "_t00.png", new byte[500]);
            }
            var wall = Get<Tiles>(f, "wall");
            async Task DeleteAll() {
                f.Go("Library");
                await Task.Delay(400);
                Call(wall, "OnKeyDown", new KeyEventArgs(Keys.Control | Keys.A));
                await Task.Delay(50);
                await Clicks(Get<AntdUI.Button>(f, "libDelete"));
                await Task.Delay(300);
            }
            for (int i = 0; i < 2000; i++)
                Thing(i);
            Directory.CreateDirectory(Path.Combine(s.Library, "30000000.part"));
            sw.Restart();
            await DeleteAll();
            T("a library of 2,000: empty, with what a stopped run left", Directory.GetDirectories(s.Library).Length == 0 && wall.Items.Count == 0, sw.ElapsedMilliseconds + " ms, " + Directory.GetDirectories(s.Library).Length + " left");
            Quiet("Library");
            for (int i = 0; i < 5; i++)
                Thing(i);
            using (new Held(Path.Combine(s.Library, "20000002", "20000002_t00.png"))) {
                await DeleteAll();
                T("one thing in use: said in plain words", Bot.Boxes.Count >= 2 && RawBox() == "", string.Join(" | ", Bot.Boxes));
                T("the wall shows what's really there", wall.Items.All(a => Directory.Exists(a.Dir) && File.Exists(Path.Combine(a.Dir, "item.json"))), wall.Items.Count + " shown, " + Directory.GetDirectories(s.Library).Length + " there");
                T("only that one stays, and it's whole", wall.Items.Count == 1 && Directory.GetFiles(wall.Items[0].Dir).Length == 2 && Directory.GetDirectories(s.Library).Length == 1);
            }
            await DeleteAll();
            T("and once it's free, it goes too", Directory.GetDirectories(s.Library).Length == 0 && wall.Items.Count == 0);
            Bot.Boxes.Clear();
        });
    }
}
