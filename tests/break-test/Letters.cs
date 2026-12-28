using System.IO.Compression;
using System.Text;
namespace WwmTool;

public static partial class Drive {
    static readonly StringBuilder said = new(); static void StartHeard() {
        lock (said)
            said.Clear();
        var i = new System.Diagnostics.ProcessStartInfo(Path.Combine(TestFiles,
        "wwm.exe"),
        "--commandline-dx12-control=1") {
            WorkingDirectory = TestFiles, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        game = System.Diagnostics.Process.Start(i);
        game.OutputDataReceived += (_,
                e) => {
                    if (e.Data != null)
                    lock (said)
                        said.AppendLine(e.Data);
                };
        game.BeginOutputReadLine();
    }
    static int Drawn() {
        lock (said) {
            var m = System.Text.RegularExpressions.Regex.Matches(said.ToString(), @"TEX \d+ width (-?\d+)");
            return m.Count == 0 ? -1
        : int.Parse(m[^1].Groups[1].Value);
        }
    }
    static string IniFor(string pic, string sec = "Body", string note = "") =>
        (note == "" ? "" : "; " + note + "\r\n") + "[TextureOverride_" + sec + "]\r\nhash = b08e2121\r\nps-t0 = Resource_" + sec + "\r\n\r\n[Resource_" + sec
            + "]\r\nfilename = " + pic + "\r\n";
    static string wide; static string Pack8(Box b, string zip, Encoding names,
        params (string n, byte[] d)[] e) {
        var z = Path.Combine(b.Dir, zip);
        File.Delete(z);
        using var f = File.Create(z);
        using var a = new ZipArchive(f,
            ZipArchiveMode.Create, false, names);
        foreach (var (n, d) in e) {
            using var s = a.CreateEntry(n).Open();
            s.Write(d);
        }
        return z;
    }

    static void Run_letters() {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding P(int n) =>
        Encoding.GetEncoding(n);
        var wini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(wini,
            System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(wini), @"(?m)^mods_dir = [^\r\n]*",
                _ => "mods_dir = " + Path.GetFullPath(TestFiles)
                    + "\\mods"));
        var saved = File.ReadAllBytes(wini);
        var b = LiveBox();
        var s = b.S;
        wide = Path.Combine(b.Dir,
            "wide.dds");
        Dds4(wide, 4096, 8);
        var dds = File.ReadAllBytes(wide);
        StartHeard();
        try {
            Gui(async f => {
                s = Get<Settings>(f, "s");
                b.S = s;
                var hunter = Get<Hunter>(f, "hunter");
                await Wait(() => hunter.Connected,
            9000);
                await Task.Delay(1500);
                T("nothing changed at first", Drawn() < 4000, Drawn() + "");
                async Task Clear() {
                    foreach (var m in Mods.List(s))
                        Mods.Delete(m.Dir);
                    await hunter.Reload();
                    await Task.Delay(350);
                }
                async Task See(string what, Action put,
                    string name = null) {
                    var e = Err(put);
                    await (Task)Call(f, "Reload");
                    await Task.Delay(400);
                    var l = Mods.List(s);
                    T(what,
                        e == null && Drawn() > 4000 && (name == null || l.Any(m => m.Name == name)) && l.All(m => Mods.Check(s, m).Count == 0),
                        (e ?? "") + " " + string.Join(", ", l.Select(m => m.Name + " (" + string.Join(" ", Directory.GetFiles(m.Dir).Select(Path.GetFileName)) + ")"))
                            + " drawn " + Drawn());
                    await Clear();
                }
                string Pieces(string x) {
                    var o = new StringBuilder();
                    foreach (var c in x)
                    if (c is >= '가' and <= '힣') {
                        int q = c - 0xAC00;
                        o.Append((char)(0x1100
                    + q / 588))
                    .Append((char)(0x1161 + q % 588 / 28));
                        if (q % 28 > 0)
                            o.Append((char)(0x11A7 + q % 28));
                    } else
                        o.Append(c);
                    return o.ToString();
                }
                foreach (var (what, page, n, pic, note) in new[] { ("old Chinese .zip", 936, "帽子", "颜色.dds", "红色的帽子"), ("old Korean .zip", 949, "모자", "색상.dds", "빨간 모자"),
                ("old Japanese .zip", 932, "着物カワイイ", "カラー.dds", "これは着物です"), ("old Taiwan .zip", 950, "紅色帽子", "顏色貼圖.dds", "紅色的帽子") })
                    await See(what,
                () => Mods.Install(s, Pack8(b, page + ".zip", P(page), (n + "/m.ini", P(page).GetBytes(IniFor(pic, "Body", note))), (n + "/" + pic, dds))),
                page == 950
                ? null : n);
                await See("old Western .zip with accents",
                    () => Mods.Install(s, Pack8(b, "w.zip", P(437), ("Café/m.ini", P(1252).GetBytes(IniFor("café.dds"))), ("Café/café.dds", dds))), "Café");
                await See("Chinese .zip names, newer .ini",
                    () => Mods.Install(s, Pack8(b, "mix.zip", P(936), ("黑发/m.ini", Encoding.UTF8.GetBytes(IniFor("黑色.dds", "头发"))), ("黑发/黑色.dds", dds))));
                await See("Korean .zip made on a Mac",
                    () => Mods.Install(s,
                        Pack8(b, "mac.zip", Encoding.Latin1,
                            (Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(Pieces("모자") + "/m.ini")), Encoding.UTF8.GetBytes(IniFor("색상.dds"))),
                            (Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(Pieces("모자") + "/" + Pieces("색상") + ".dds")), dds))),
                    "모자");
                await See("modern .zip, every script and emoji",
                    () => Mods.Install(s,
                        Pack8(b, "all.zip", Encoding.UTF8, ("帽子 모자 着物 Шляпа Ñ 👘/设置.ini", Encoding.UTF8.GetBytes(IniFor("颜色 색 é.dds"))),
                            ("帽子 모자 着物 Шляпа Ñ 👘/颜色 색 é.dds", dds))),
                    "帽子 모자 着物 Шляпа Ñ 👘");
                await See("UTF-16 .ini",
                    () => Mods.Install(s,
                        Pack8(b, "u16.zip", Encoding.UTF8, ("U/m.ini", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(IniFor("颜色.dds"))).ToArray()),
                            ("U/颜色.dds", dds))),
                    "U");
                var src = Path.Combine(b.Dir, "红帽");
                Directory.CreateDirectory(src);
                File.WriteAllBytes(src + "\\设置.ini",
                    P(936).GetBytes(IniFor("颜色.dds", "帽子")));
                File.WriteAllBytes(src + "\\颜色.dds", dds);
                Seven("a cn.7z 红帽", b.Dir);
                await See("Chinese .7z",
                    () => Mods.Install(s, Path.Combine(b.Dir, "cn.7z")), "红帽");
                await See("Chinese folder dropped in", () => Mods.Install(s, src), "红帽");
                // put there by hand, not through the tool
                await See("old-format mod copied in by hand: fixed at reload", () => Mods.CopyDir(src, b.M("手")), "手");
                T("the original is kept",
                    Directory.GetFiles(Path.Combine(b.Home, "Ini history"), "*.ini", SearchOption.AllDirectories)
                        .Any(x => File.ReadAllBytes(x).SequenceEqual(File.ReadAllBytes(src + "\\设置.ini"))));
                Mods.CopyDir(src, b.M("DISABLED_关"));
                T("Check says why it wouldn't load",
                    Mods.Check(s, Find(b, "关")).Any(x => x.Contains("old text format")));
                f.Go("My mods");
                await Task.Delay(100);
                Pick(f,
                    m => m.Name == "关");
                await See("turning on an old-format mod", () => { Call(f, "Flip"); }, "关");
                // made and changed in the tool
                var set = Path.Combine(b.Dir, "set");
                Directory.CreateDirectory(set);
                Png(set + "\\b08e2121_t00.png", 4096, 8,
                    Color.Red);
                File.WriteAllText(set + "\\b08e2121_t00.json",
                    "{\"mesh\":\"b08e2121\",\"slot\":0,\"w\":4096,\"h\":8,\"srgb\":false,\"fmt\":28}");
                foreach (var n in new[] { "帽子", "모자",
                    "👘" })
                    await See("a mod named "
                    + n + " made in the tool",
                () => Tex_.MakeMod(s, n, "套装", 0xb08e2121, new[] { set + "\\b08e2121_t00.png" }), n);
                await See("on/off key added to a Korean mod",
                    () => { Tex_.MakeMod(s, "모자", "", 0xb08e2121, new[] { set + "\\b08e2121_t00.png" }); Mods.AddKey(s, Find(b, "모자"), "F6"); }, "모자");
                var pre = "[Constants]\nglobal persist $v = 1\n[KeyV]\nkey = 8\ntype = cycle\n$v = 1, 2\n[TextureOverride_B]\nhash = b08e2121\nif $v == 2\nps-t0 = Resource_B\nendif\n[Resource_B]\nfilename = 色.dds\n";
                await See("a preset on a mod with capitals and Chinese",
                    () => {
                        Mod(b, "ÉTÉ Шляпа 帽子", pre, "m.ini");
                        File.WriteAllBytes(b.M("ÉTÉ Шляпа 帽子\\色.dds"), dds);
                        var m = Find(b, "ÉTÉ Шляпа 帽子");
                        Presets.Set(s,
                        Presets.Read(s, m).Single(), "2");
                    },
                    "ÉTÉ Шляпа 帽子");
                // the whole mods folder under such a name
                StopGame();
                await Wait(() => !hunter.Connected, 5000);
                var far = Path.Combine(b.Dir, "모드 帽子 é");
                Mods.CopyDir(src,
                    b.M("红帽"));
                IniText.Fix(Find(b, "红帽"));
                var e2 = Err(() => Folders.UseMods(s, far));
                T("a mods folder with such a path can be picked",
                    e2 == null && Settings.Load().ModsDir == far, e2);
                var bk = Backups.Make(s,
                    "备份");
                Err(() => Backups.Restore(s, bk));
                T("backup and restore keep that path",
                    LoaderIni.ModsDir(b.W) == far && Mods.List(s).Count == 1);
                StartHeard();
                await Task.Delay(5000);
                T("and its mods load", Drawn() > 4000,
                    "drawn " + Drawn());
                StopGame();
                Folders.UseMods(s, Path.Combine(b.W, "mods"));
                T("going back to a plain path makes the file plain again",
                    File.ReadAllBytes(wini).SequenceEqual(saved));
                Mod(b, "帽子 모자 着物", "[TextureOverride_1]\nhash = 00000001\n");
                Mod(b, @"套装\Café Ñ 👘",
                    "[TextureOverride_1]\nhash = 00000002\n[Key_한글]\nkey = 7\n");
                f.Go("My mods");
                await Task.Delay(200);
                Pic(f, "list");
            });
        } finally { StopGame(); File.WriteAllBytes(wini, saved); }
    }
}
