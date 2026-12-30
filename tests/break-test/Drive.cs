using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
namespace WwmTool;

public static partial class Drive {
    // ---- plumbing
    static StreamWriter o;
    static int bad;
    static readonly List<string> unhandled = new();
    public static string Root, Name;
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    static void T(string n, bool ok, string more = "") {
        more = (more ?? "").Replace("\r", "").Replace("\n", " / ");
        o.WriteLine((ok ? "ok    " : "BREAK ") + n + (more == "" ? "" : "  [" + (more.Length > 260 ? more[..260] + "…" : more) + "]"));
        o.Flush();
        if (!ok)
            bad++;
    }
    static void Note(string t) {
        o.WriteLine("      " + t.Replace("\r", "").Replace("\n", " / "));
        o.Flush();
    }
    // a folder of your own that some tests read, named in an environment variable; without it they are skipped
    static string Mine(string variable) {
        var d = Environment.GetEnvironmentVariable(variable);
        if (Directory.Exists(d))
            return d;
        Note("skipped: set " + variable + " to run this");
        return null;
    }
    // runs something and returns the message it failed with, or null
    static string Err(Action a) {
        try {
            a();
            return null;
        } catch (Exception e) {
            while (e is TargetInvocationException or AggregateException && e.InnerException != null)
                e = e.InnerException;
            return e.GetType().Name + ": " + e.Message;
        }
    }
    static bool Friendly(string m) => m != null && m.StartsWith("UserError: ");
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    // the window is made of parts, so what isn't in the window itself is looked for in those
    static IEnumerable<object> Within(object x) => x is MainForm ? x.GetType().GetFields(All).Where(f => typeof(Part).IsAssignableFrom(f.FieldType)).Select(f => f.GetValue(x)).Prepend(x) : new[] { x };

    static (object owner, FieldInfo field) Field(object x, string n) => Within(x).Select(o => (o, f: o.GetType().GetField(n, All | BindingFlags.DeclaredOnly))).First(q => q.f != null);

    static F Get<F>(object x, string n) {
        if (x is not MainForm)
            return (F)x.GetType().GetField(n, All).GetValue(x);
        // a value that's worked out, such as Busy, is a property
        foreach (var part in Within(x))
            if (part.GetType().GetProperty(n, All | BindingFlags.DeclaredOnly) is { } p && p.PropertyType == typeof(F) && part.GetType().GetField(n, All | BindingFlags.DeclaredOnly) == null)
                return (F)p.GetValue(part);
        var (o, f) = Field(x, n);
        return (F)f.GetValue(o);
    }

    static void Put(MainForm f, string n, object v) {
        var (o, field) = Field(f, n);
        field.SetValue(o, v);
    }

    static object Call(object x, string n, params object[] a) {
        bool Fits(MethodInfo m) => m.Name == n && m.GetParameters() is var p && p.Length >= a.Length && p.Skip(a.Length).All(q => q.IsOptional);
        object Do(object o, MethodInfo m) => m.Invoke(o, a.Concat(Enumerable.Repeat(Type.Missing, m.GetParameters().Length - a.Length)).ToArray());
        if (x is MainForm)
            foreach (var o in Within(x))
                if (o.GetType().GetMethods(All | BindingFlags.DeclaredOnly).Where(Fits).MinBy(m => m.GetParameters().Length) is { } m)
                    return Do(o, m);
        return Do(x, x.GetType().GetMethods(All).Where(Fits).OrderBy(m => m.GetParameters().Length).First());
    }

    // ---- a throwaway game, mods folder and tool folder
    public class Box {
        public string Dir, W, Mods, Home;
        public Settings S;
        public string M(string p) => Path.Combine(Mods, "Mods", p);
    }
    static string TestFiles => Path.Combine(Root, "..", "hr");

    static Box New(string name) {
        var b = new Box { Dir = Path.Combine(Root, Name + "-" + name) };
        if (Directory.Exists(b.Dir)) {
            foreach (var f in Directory.GetFiles(b.Dir, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(b.Dir, true);
        }
        b.W = Path.Combine(b.Dir, @"steamapps\common\Where Winds Meet\Engine\Binaries\Win64r");
        b.Mods = Path.Combine(b.Dir, "mods");
        b.Home = Path.Combine(b.Dir, "home");
        Directory.CreateDirectory(b.W);
        Directory.CreateDirectory(b.Mods + "\\Mods");
        Directory.CreateDirectory(b.Home);
        foreach (var f in new[] { "wwm.exe", "dxgi.dll" })
            File.Copy(Path.Combine(TestFiles, f), Path.Combine(b.W, f));
        File.WriteAllText(Path.Combine(b.W, "wwm_dx12.ini"), "[wwm-dx12]\r\nmods_dir = " + b.Mods + "\r\nmods_on = 1\r\n");
        File.WriteAllText(Path.Combine(b.W, "windseal_loader.log"), "session: DirectX 12\n");
        File.WriteAllText(Path.Combine(b.Dir, "steamapps", "appmanifest_3564740.acf"), "\"AppState\"\n{\n\t\"buildid\"\t\t\"27614371\"\n}\n");
        File.Copy(Path.Combine(TestFiles, @"mods\d3dx.ini"), Path.Combine(b.Mods, "d3dx.ini"));
        Mod(b, "HideUI",
            "[Constants]\nglobal persist $hide_ui = 0\n\n[KeyHideUI]\nkey = no_modifiers 5\ntype = cycle\n$hide_ui = 1, 0\n\n[ShaderOverride_x]\nhash = 8578c65abaf0f97b\nif $hide_ui == 1\n    handling = skip\nendif\n");
        Mod(b, "Body",
            "[Constants]\nglobal persist $size = 1\nglobal persist $nude = 1\n\n[KeyBody_Size]\nkey = alt no_ctrl no_shift 6\ntype = cycle\n$size = 0, 1, 2\n\n[KeyBody_On]\nkey = VK_OEM_5\ntype = cycle\n$nude = 0, 1\n\n[TextureOverride_Body]\nhash = b08e2121\nif $nude == 1\nps-t0 = Resource_Body\nendif\n\n[Resource_Body]\nfilename = body.dds\n");
        Dds4(b.M(@"Body\body.dds"), 8, 8);
        Mod(b, "Hat", "[TextureOverride_Hat]\nhash = 0a1b2c3d\nps-t0 = Resource_Hat\n\n[Resource_Hat]\nfilename = hat.dds\n");
        Dds4(b.M(@"Hat\hat.dds"), 16, 8);
        Settings.Home = b.Home + "\\";
        Trust.At = Path.Combine(b.Dir, "confirmed", "confirmed.txt");
        b.S = new Settings { Win64r = b.W, ModsDir = b.Mods, LastBuild = "27614371" };
        b.S.Save();
        return b;
    }

    static string Mod(Box b, string p, string ini, string file = null) {
        var d = b.M(p);
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, file ?? Path.GetFileName(p) + ".ini"), ini);
        return d;
    }
    static void Png(string p, int w, int h, Color c, bool alpha = false) {
        using var m = new Bitmap(w, h, alpha ? System.Drawing.Imaging.PixelFormat.Format32bppArgb
            : System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(m))
            g.Clear(c);
        m.Save(p, System.Drawing.Imaging.ImageFormat.Png);
    }
    static void Dds4(string p, int w, int h, Color? c = null) {
        var t = Path.GetTempFileName();
        Png(t, w, h, c ?? Color.FromArgb(10, 120, 200));
        TextureFile.ToDds(t, null, false, p);
        File.Delete(t);
    }
    static string Zip(Box b, string name, params (string, string)[] e) {
        var z = Path.Combine(b.Dir, name);
        File.Delete(z);
        using var a = ZipFile.Open(z, ZipArchiveMode.Create);
        foreach (var (n, t) in e) {
            using var q = new StreamWriter(a.CreateEntry(n).Open());
            q.Write(t);
        }
        return z;
    }
    static Mod Find(Box b, string n) => Mods.List(b.S).FirstOrDefault(m => m.Name == n);
    static string Set(Box b, string name, bool shape = false) {
        var d = Path.Combine(b.S.Textures, name);
        Directory.CreateDirectory(d);
        var id = name[..8];
        foreach (int t in new[] { 0, 3, 11 }) {
            var p = Path.Combine(d, id + "_t" + t.ToString("00") + ".png");
            Png(p, 64, 32, Color.FromArgb(t * 9, 90, 140));
            File.WriteAllText(Path.ChangeExtension(p, ".json"),
                    "{\"mesh\":\"" + id + "\",\"slot\":" + t + ",\"w\":64,\"h\":32,\"srgb\":" + (t == 0 ? "true" : "false") + ",\"fmt\":99}");
            File.SetLastWriteTime(p, DateTime.Now.AddMinutes(-5));
            File.SetLastWriteTime(Path.ChangeExtension(p, ".json"), DateTime.Now.AddMinutes(-5));
        }
        return d;
    }
    // ---- the window
    static IEnumerable<Control> Tree(Control c) {
        foreach (Control x in c.Controls) {
            yield return x;
            foreach (var y in Tree(x))
                yield return y;
        }
    }
    static List<AntdUI.Button> Buttons(Control f) => Tree(f).OfType<AntdUI.Button>().Where(b => b.Visible && b.Enabled).ToList();
    static AntdUI.Button B(Control f, string text) =>
        Buttons(f).FirstOrDefault(b => b.Text.StartsWith(text))
            ?? throw new Exception("no button \"" + text + "\" among: " + string.Join(", ", Buttons(f).Select(b => b.Text)));
    static async Task Wait(Func<bool> until, int ms = 8000) {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        do
            await Task.Delay(30);
        while (!until() && sw.ElapsedMilliseconds < ms);
    }
    static async Task Press(Control f, string text, int settle = 120) {
        if (f is MainForm m
            && (text is "Turn on / off" or "Presets" or "Edit .ini")) {
            Menu(m, text == "Turn on / off" ? "Turn" : text).Enabled = true;
            await Choose(m, text == "Turn on / off" ? "Turn" : text);
            await Task.Delay(settle);
            return;
        }
        if (text.Contains("Add a mod")) {
            Call(Tree(f).OfType<DropArea>().Single(), "OnClick", EventArgs.Empty);
            await Task.Delay(settle);
            while (f.UseWaitCursor)
                await Task.Delay(30);
            await Task.Delay(40);
            return;
        }
        if (text == "Empty removed")
            text = "Removed mods";
        var card = Tree(f).FirstOrDefault(x => x.Visible && x is ToolCard or LinkLabel && x.Visible && x.Text.StartsWith(text));
        if (card is LinkLabel link)
            Call(link, "OnLinkClicked", new LinkLabelLinkClickedEventArgs(link.Links[0]));
        else if (card != null)
            Call(card, "OnClick", EventArgs.Empty);
        else
            B(f, text).PerformClick();
        await Task.Delay(settle);
        while (f.UseWaitCursor)
            await Task.Delay(30);
        await Task.Delay(40);
    }
    static void Pic(Control f, string n) {
        using var b = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(b, new(0, 0, f.Width, f.Height));
        Directory.CreateDirectory(Path.Combine(Root, "pics"));
        b.Save(Path.Combine(Root, "pics", Name + "-" + n + ".png"));
    }
    static void Fill(Form f, params string[] v) {
        var l = Tree(f).Where(c => c is TextBox or ComboBox).ToList();
        for (int i = 0; i < v.Length && i < l.Count; i++)
            if (v[i] != null)
                l[i].Text = v[i];
    }
    // answers the next small question window; null closes it
    static readonly Queue<string[]> answers = new();
    static readonly HashSet<Form> seen = new();
    static readonly List<string> forms = new();
    static void Watch() {
        var t = new System.Windows.Forms.Timer { Interval = 40 };
        t.Tick += (_, _) => {
            foreach (var f in Application.OpenForms.Cast<Form>().ToList()) {
                if (f is MainForm || !f.Visible || !f.IsHandleCreated || f.GetType().Namespace == "AntdUI" || f.GetType().FullName.StartsWith("AntdUI")
            || !seen.Add(f))
                    continue;
                forms.Add(f.Text);
                Bot.Log.Add("window " + f.Text);
                if (Bot.OnForm != null) {
                    Bot.OnForm(f);
                    continue;
                }
                if (f is IniEditor or PresetWindow) {
                    f.Close();
                    continue;
                }
                if (answers.Count > 0) {
                    var a = answers.Dequeue();
                    if (a == null) {
                        f.DialogResult = DialogResult.Cancel;
                        continue;
                    }
                    Fill(f, a);
                    (f.AcceptButton as AntdUI.Button ?? Buttons(f)[0]).PerformClick();
                } else
                    f.DialogResult = DialogResult.Cancel;
            }
        };
        t.Start();
    }
    static int Gui(Func<MainForm, Task> body) {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => {
            unhandled.Add(e.Exception.GetType().Name + ": " + e.Exception.Message + " @ "
            + (e.Exception.StackTrace ?? "").Split('\n').FirstOrDefault(x => x.Contains("WwmTool"))?.Trim());
        };
        using var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new(0, 0) };
        Watch();
        f.Shown += async (_, _) => {
            try {
                await body(f);
            } catch (Exception e) {
                T("test ran to the end", false, e.ToString());
            }
            if (!f.IsDisposed)
                f.Close();
        };
        Application.Run(f);
        return 0;
    }
    // ---- a separate desktop, so nothing shows up in front of the person
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SI {
        public int cb;
        public string r, desk, title;
        public int x, y, xs, ys, xc, yc, fill, flags;
        public short show, r2;
        public nint r3, i, o, e;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PI {
        public nint p, t;
        public int pid, tid;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateDesktop(string n, nint a, nint b, int f, uint acc, nint s);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string a, StringBuilder c, nint p, nint t, bool h, uint f, nint e, string d, ref SI s, out PI i);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport("kernel32")] static extern bool TerminateProcess(nint h, uint c);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(nint h, out uint c);
    static int Desk(string root, string[] names) {
        // one of its own, when suites that click run side by side: a window of another one could lie on top
        var desk = Environment.GetEnvironmentVariable("DRIVE_DESK") ?? "wwmtest";
        CreateDesktop(desk, 0, 0, 0, 0x10000000, 0);
        var run = names.Select(n => {
            var si = new SI { cb = Marshal.SizeOf<SI>(), desk = desk };
            if (!CreateProcess(null, new StringBuilder("\"" + Environment.ProcessPath + "\" \"" + root + "\" " + n), 0, 0, false, 0x08000000,
                    0, null, ref si, out var pi))
                throw new Exception("start " + Marshal.GetLastWin32Error());
            return (n, pi);
        })
            .ToList();
        var end = Environment.TickCount64 + int.Parse(Environment.GetEnvironmentVariable("DRIVE_SECONDS") ?? "55") * 1000L;
        foreach (var (n, pi) in run) {
            if (WaitForSingleObject(pi.p, (uint)Math.Max(0, end - Environment.TickCount64)) != 0) {
                TerminateProcess(pi.p, 99);
                Console.WriteLine("### " + n + " HUNG and was stopped");
            }
            GetExitCodeProcess(pi.p, out var c);
            Console.WriteLine("### " + n + " exit " + (int)c);
            var lf = Path.Combine(root, n.Replace(' ', '_') + ".txt");
            if (File.Exists(lf))
                Console.WriteLine(File.ReadAllText(lf));
        }
        return 0;
    }

    [STAThread]
    static int Main(string[] a) {
        if (a[0] == "--deskrun") {
            CreateDesktop("wwmtest", 0, 0, 0, 0x10000000, 0);
            var si = new SI { cb = Marshal.SizeOf<SI>(), desk = "wwmtest" };
            if (!CreateProcess(null, new StringBuilder(string.Join(" ", a[2..].Select(x => "\"" + x + "\""))), 0, 0, false, 0x08000000, 0, null,
                    ref si, out var pi))
                throw new Exception("start " + Marshal.GetLastWin32Error());
            if (WaitForSingleObject(pi.p, uint.Parse(a[1]) * 1000) != 0) {
                TerminateProcess(pi.p, 99);
                return 99;
            }
            GetExitCodeProcess(pi.p, out var rc);
            return (int)rc;
        }
        if (a[0] == "--hold")
            return Hold(a[1]);
        if (a[0] == "--desk")
            return Desk(a[1], a[2..]);
        Root = a[0];
        Name = a[1];
        Environment.SetEnvironmentVariable("WWMTOOL_TEST_MEMORY",
            Environment.GetEnvironmentVariable("WWMTOOL_TEST_MEMORY") ?? "Local\\WwmDrive" + string.Join("_", a[1..]));
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Ui.Look();
        Console.OutputEncoding = Encoding.UTF8;
        o = new(Path.Combine(Root, string.Join("_", a[1..]) + ".txt"), false, new UTF8Encoding(false));
        var m = typeof(Drive).GetMethod("Run_" + Name, All);
        try {
            m.Invoke(null, a[2..].Length == 0 ? null : new object[] { a[2..] });
        } catch (Exception e) { T("test ran to the end", false, e.ToString()); }
        foreach (var u in unhandled.GroupBy(x => x))
            T("no unhandled error", false, u.Count() + " times " + u.Key);
        o.WriteLine(bad == 0 ? "== all fine" : "== " + bad + " BROKEN");
        o.Dispose();
        return bad;
    }
}
