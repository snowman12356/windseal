using System.IO.Compression;
using System.Text;
namespace WwmTool;

// How a bad mod pack could get from its folder into the rest of the PC: the findings of the pivot audit of 2026-12-30
public static partial class Drive {
    // a zip as other systems make them, with a link in it
    static string LinkZip(Box b, string name, int attributes) {
        var z = Path.Combine(b.Dir, name);
        using (var a = ZipFile.Open(z, ZipArchiveMode.Create)) {
            using (var w = new StreamWriter(a.CreateEntry("L/a.ini").Open()))
                w.Write("[TextureOverrideA]\nhash = 0a1b2c3d\nhandling = skip\n");
            var e = a.CreateEntry("L/tex");
            e.ExternalAttributes = attributes;
            using var x = new StreamWriter(e.Open());
            x.Write("nowhere");
        }
        // .NET says it's from Windows, and then nobody takes these attributes for a link: 3 is Unix
        var all = File.ReadAllBytes(z);
        for (int i = 0; i + 5 < all.Length; i++)
            if (BitConverter.ToUInt32(all, i) == 0x02014b50)
                all[i + 5] = 3;
        File.WriteAllBytes(z, all);
        return z;
    }

    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string f, uint access, uint share, nint a, uint how, uint flags, nint t);
    [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, byte[] i, int n, nint o, int m, out int got, nint x);

    // mklink /J refuses another computer; the file system doesn't
    static bool LinkAfar(string at) {
        var to = Encoding.Unicode.GetBytes(@"\??\UNC\192.0.2.1\share");
        Directory.CreateDirectory(at);
        using var h = CreateFileW(at, 0x40000000, 0, 0, 3, 0x02200000, 0);
        var b = new byte[16 + to.Length + 4];
        BitConverter.TryWriteBytes(b.AsSpan(0), 0xA0000003);
        BitConverter.TryWriteBytes(b.AsSpan(4), (ushort)(to.Length + 12));
        BitConverter.TryWriteBytes(b.AsSpan(10), (ushort)to.Length);
        BitConverter.TryWriteBytes(b.AsSpan(12), (ushort)(to.Length + 2));
        to.CopyTo(b, 16);
        return DeviceIoControl(h, 0x900A4, b, b.Length, 0, 0, out _, 0);
    }

    static void Run_pivot() {
        var b = New("a");
        var s = b.S;

        // ---- opening a folder never runs the program beside it
        File.WriteAllText(b.M("Hat.bat"), "@echo ran");
        Bot.Started.Clear();
        Shell.Open(b.M("Hat"));
        T("a folder is opened as a folder, also with a Hat.bat beside it", Bot.Started.Count == 1 && Bot.Started[0].TrimEnd() == b.M("Hat") + "\\", string.Join(" | ", Bot.Started));
        T("one that ends in \\ already, a file and an address stay as they are", new[] { b.M("Hat") + "\\", Path.GetPathRoot(b.Dir), b.M(@"Hat\Hat.ini"), "steam://gameproperties/1" }.All(x => Shell.Exactly(x) == x));

        // ---- links in archives, as 7-Zip lists them
        T("every way 7-Zip shows a link", new[] { "Attributes =  lrwxrwxrwx", "Attributes = A lrwxrwxrwx", "Attributes = lrwxrwxrwx", "Attributes = DL", "Attributes = L", "Symbolic Link = x", "Hard Link = x" }.All(Mods.Link));
        T("and nothing else", !new[] { "Attributes = A", "Attributes = D drwxr-xr-x", "Attributes =  -rw-r--r--", "Attributes =  01800000", "Attributes = ", "Symbolic Link = ", "Hard Link = ", "Path = l" }.Any(Mods.Link));
        foreach (var (what, at) in new[] { ("bare", unchecked((int)0xA1FF0000)), ("with Windows' letters", unchecked((int)0xA1FF0020)) }) {
            var no = Err(() => Mods.Install(s, LinkZip(b, what[..4] + ".7z", at)));
            T("a zip called .7z with a link in it is refused: " + what, Friendly(no) && no.Contains("links") && !Directory.Exists(b.M("L")), no);
        }
        T("7-Zip before 25.01 isn't used", Mods.TooOld(24, 8) && Mods.TooOld(25, 0) && Mods.TooOld(9, 20) && !Mods.TooOld(25, 1) && !Mods.TooOld(26, 6));

        // ---- links to another computer. 192.0.2.1 is nobody's: asking it would take long
        T("what is another computer", new[] { @"\\192.0.2.1\a", @"\\?\UNC\192.0.2.1\a", @"UNC\192.0.2.1\a", @"\??\UNC\192.0.2.1\a" }.All(Mods.Elsewhere) && !new[] { @"C:\a", @"\\?\C:\a", @"..\a", "a", @"\??\C:\a" }.Any(Mods.Elsewhere));
        Mod(b, "Afar", "[TextureOverrideA]\nhash = 0a1b2c3d\nhandling = skip\n");
        bool made = LinkAfar(b.M(@"Afar\tex"));
        var copy = Path.Combine(b.Dir, "copied");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        T("a mod with a link to one isn't listed, the others are", made && Find(b, "Afar") == null && Find(b, "Hat") != null, made ? "" : "the link couldn't be made");
        T("a backup leaves only that link out", Err(() => Mods.CopyDir(b.Mods, copy)) == null && File.Exists(Path.Combine(copy, @"Mods\Afar\Afar.ini")) && !Directory.Exists(Path.Combine(copy, @"Mods\Afar\tex")) && File.Exists(Path.Combine(copy, @"Mods\Hat\hat.dds")));
        T("and nobody was asked", sw.ElapsedMilliseconds < 1500, sw.ElapsedMilliseconds + " ms");
        Directory.Delete(b.M(@"Afar\tex"));

        // ---- the loader's settings, read as the loader reads them
        string ini = Path.Combine(b.W, "wwm_dx12.ini"), dll = Path.Combine(b.W, "dxgi.dll"), evil = @"C:\x\evil.dll";
        void Ini(string t) => File.WriteAllText(ini, t);
        foreach (var line in new[] { "load_dll\r=" + evil, "load_dll =\r" + evil, "\r load_dll = " + evil, "LOAD_DLL=" + evil, "load_dll = " + evil + "\r\r" }) {
            Ini("[x]\r\nmods_dir = " + b.Mods + "\r\n" + line + "\r\nmods_on = 1\r\n");
            T("a DLL is seen: " + line.Replace("\r", "<cr>"), LoaderIni.Dlls(b.W).SequenceEqual(new[] { evil }), File.ReadAllText(ini));
            var kept = Backups.Make(s, "t");
            Ini("[x]\r\nmods_dir = " + b.Mods + "\r\nmods_on = 1\r\n");
            T("  named before a restore, and left out without a yes", Backups.NewDlls(s, kept).SequenceEqual(new[] { evil }) && Err(() => Backups.Restore(s, kept)) == null && !File.ReadAllText(ini).Contains("evil")
                && LoaderIni.ModsDir(b.W) == b.Mods, File.ReadAllText(ini));
        }
        foreach (var name in new[] { "MODS_DIR", "mods_dir\r", "mods_d\u0130r" }) {
            Ini(name + " = C:\\other\r\nmods_dir = D:\\m\r\n");
            T("the first mods folder counts: " + name.Replace("\r", "<cr>"), LoaderIni.ModsDir(b.W) == @"C:\other");
            LoaderIni.SetModsDir(b.W, b.Mods);
            T("  and none is left behind", LoaderIni.ModsDir(b.W) == b.Mods && !File.ReadAllText(ini).Contains("other") && !File.ReadAllText(ini).Contains(@"D:\m"), File.ReadAllText(ini));
        }
        foreach (var was in new[] { "[x]\r\nmods_dir = D:\\m\r\nmods_on = 1\r\n", "[x]\nmods_dir = D:\\m\nmods_on = 1", "mods_dir = D:\\m" }) {
            Ini(was);
            LoaderIni.SetDlls(b.W, new() { "C:\\a.dll", "C:\\b.dll" });
            bool two = LoaderIni.Dlls(b.W).SequenceEqual(new[] { "C:\\a.dll", "C:\\b.dll" }) && LoaderIni.ModsDir(b.W) == @"D:\m";
            LoaderIni.SetDlls(b.W, new());
            T("DLLs in and out again leave the rest as it was", two && File.ReadAllText(ini).Replace("\r", "").TrimEnd('\n') == was.Replace("\r", "").TrimEnd('\n'), File.ReadAllText(ini));
        }

        // ---- a dxgi.dll that only says it's ours
        b = New("fake");
        s = b.S;
        dll = Path.Combine(b.W, "dxgi.dll");
        var real = File.ReadAllBytes(dll);
        Directory.CreateDirectory(Path.Combine(b.Home, "Loader"));
        File.Copy(dll, Path.Combine(b.Home, "Loader", "dxgi.dll"));
        T("our own loader is fine", !Game.Strange(b.W) && Game.Health(s).All(x => x.ok) && !Setup.Needed(s));
        File.WriteAllBytes(dll, real.Append((byte)0).ToArray());
        T("another that has its name is noticed", Game.Strange(b.W) && Game.Health(s).Any(x => !x.ok && x.text.Contains("isn't one that came with")) && Setup.Needed(s));
        File.Move(dll, dll + ".off");
        T("also while it's switched off", Game.Strange(b.W));
        File.Move(dll + ".off", dll);
        T("Set up puts the right one in and keeps the other", Err(() => Setup.Run(s, b.W, b.Mods)) == null && File.ReadAllBytes(dll).AsSpan().SequenceEqual(real) && !Setup.Needed(s) && Directory.GetFiles(Setup.OldLoaders(s), "*.off").Length == 1);
        File.WriteAllBytes(dll, real.Append((byte)1).ToArray());
        Game.TrustLoader(b.W);
        T("one the person built is fine", !Game.Strange(b.W) && !Setup.Needed(s));
        File.WriteAllBytes(dll, real.Append((byte)2).ToArray());
        T("but only that one", Game.Strange(b.W));
    }

    // ---- the questions on the Play page
    static void Run_pivotplay() {
        var b = New("a");
        var dll = Path.Combine(b.W, "dxgi.dll");
        File.WriteAllBytes(dll, File.ReadAllBytes(dll).Append((byte)0).ToArray());
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            s.Warned = true;
            (s.RunBefore, s.RunAfter) = ("echo planted", "echo later");
            bool yes = false;
            var asked = new List<string>();
            Bot.OnForm = w => {
                asked.Add(string.Join(" ", w.Controls.OfType<Label>().Select(l => l.Text)));
                Pic(w, "asked " + asked.Count);
                w.DialogResult = yes ? DialogResult.OK : DialogResult.Cancel;
            };
            int Cmds() => Bot.Started.Count(x => x.Contains("cmd.exe"));
            async Task Play() {
                Put(f, "started", default(DateTime));
                Call(f, "Tick");
                asked.Clear();
                Bot.Started.Clear();
                Call(Tree(f).OfType<PlayButton>().First(x => x.Text == "Play with mods"), "OnClick", EventArgs.Empty);
                await Task.Delay(900);
            }
            bool Began() => Get<DateTime>(f, "started") != default;
            f.Go("Play");
            await Task.Delay(200);
            await Play();
            T("a loader that isn't ours is asked about, and Cancel starts nothing", asked.Count == 1 && asked[0].Contains("Not the usual mod loader") && !Began() && Cmds() == 0, string.Join(" | ", asked));
            Game.TrustLoader(b.W);
            await Play();
            T("commands nobody confirmed are named", asked.Count == 1 && asked[0].Contains("echo planted") && asked[0].Contains("echo later"), string.Join(" | ", asked));
            File.AppendAllText(Game.LoaderLog(b.W), "new start\n");
            Call(f, "RunAfter", true);
            T("No plays without either", Began() && Cmds() == 0, string.Join(" | ", Bot.Started));
            yes = true;
            await Play();
            T("yes runs it", asked.Count == 1 && Cmds() == 1, asked.Count + " " + Cmds());
            await Play();
            T("and isn't asked again", asked.Count == 0 && Cmds() == 1);
            s.RunBefore = "echo planted ";
            await Play();
            T("a changed one is", asked.Count == 1 && !asked[0].Contains("echo later"), string.Join(" | ", asked));
        });
    }

    static void Run_pivotsetup() {
        var b = Bare("setup");
        new Settings { Win64r = b.W, Warned = true }.Save();
        bool admin = false;
        Setup.Elevated = () => admin;
        int told = 0;
        Gui(async f => {
            Bot.OnForm = async w => {
                if (w is AskWindow) {
                    told += w.Controls.OfType<Label>().Any(l => l.Text.Contains("running as administrator")) ? 1 : 0;
                    Pic(w, "asked");
                    w.DialogResult = DialogResult.OK;
                    return;
                }
                B(w, "Set up").PerformClick();
                await Task.Delay(900);
                (Buttons(w).FirstOrDefault(x => x.Text == "Done") ?? B(w, "Not now")).PerformClick();
            };
            f.Go("Play");
            await Task.Delay(300);
            await Press(f, "Set up…", 1600);
            T("the normal way, Set up says nothing more", told == 0 && Setup.Ready(Settings.Load()), told + "");
            File.Delete(Path.Combine(b.W, "dxgi.dll"));
            admin = true;
            f.Go("Tools");
            f.Go("Play");
            await Task.Delay(300);
            await Press(f, "Set up…", 1800);
            T("as administrator, it says to open it normally again", told == 1 && Setup.Ready(Settings.Load()), told + "");
        });
    }
}
