using System.Numerics;
namespace WwmTool;

public static partial class Drive {
    // Get my character, against the stand-in with SIMCROWD=1 and our own loader: the body and two small meshes on one person, the third on another
    static void Run_character() {
        var b = LiveBox();
        var ini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(ini,
        System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(ini), @"(?m)^mods_dir = [^\r\n]*",
            _ => "mods_dir = " + b.Mods));
        StartHeard();
        try {
            Gui(async f => {
                var s = Get<Settings>(f, "s");
                var hunter = Get<Hunter>(f, "hunter");
                await Wait(() => hunter.Connected,
                    9000);
                await Task.Delay(1000);
                f.Go("Make a mod");
                await Press(f, "Start", 1300);
                T("the button is there",
                    hunter.CanPeople && Buttons(f).Any(x => x.Text == "Get my character"));
                Pic(f,
                    "start");
                CharacterWindow w = null;
                var seen = new List<string>();
                int turn = 0;
                Exception bad = null;
                Action<CharacterWindow> act = null;
                Bot.OnForm = x => {
                    if (x is not CharacterWindow c) {
                        x.Close();
                        return;
                    }
                    w = c;
                    turn++;
                    seen.Add(string.Join("+",
                    Get<List<uint>>(c, "ids")
                        .Select(i => i.ToString("x8"))));
                    try {
                        act(c);
                    } catch (Exception e) { bad = e; c.Close(); }
                };
                async Task Go(Action<CharacterWindow> a) {
                    act = a;
                    seen.Clear();
                    turn = 0;
                    Bot.Boxes.Clear();
                    await Press(f,
                    "Get my character", 200);
                    await Wait(() => !Get<bool>(f, "busy") && Get<AntdUI.Button>(f, "me").Enabled, 25000);
                    await Task.Delay(200);
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                await Go(c => {
                    Pic(c, "window");
                    T("nothing picked: nothing to get",
                    !Buttons(c)
                        .Any(x => x.Text.StartsWith("Get it")
                        || x.Text.StartsWith("Hide it")));
                    c.DialogResult = DialogResult.Cancel;
                });
                T("one person with three things on",
                    bad == null && seen.Count == 1 && seen[0].Split('+').Length == 3 && seen[0].StartsWith("b08e2121"),
                    bad?.ToString()
                        ?? string.Join(" | ", seen)
                        + LastBox); /* the stand-in's body is a tangle of huge triangles that takes seconds to draw; real outfits take about 20 ms */
                T("it takes seconds",
                    sw.ElapsedMilliseconds < 12000, sw.ElapsedMilliseconds + " ms");
                T("closing it changes nothing",
                    Get<int>(f, "stepNow") == 1 && Mods.List(s).Count == 0
                        && !Directory.Exists(Path.Combine(s.Textures, ".character")));
                T("nothing was marked or blinking after it",
                    hunter.Rows().All(r => r.Flag == 0), string.Join(",", hunter.Rows().Select(r => r.Flag).Distinct()));
                await Go(c => { if (turn < 3) B(c, "Someone else").PerformClick(); else c.Close(); });
                T("someone else, and back to the first",
                    bad == null && seen.Count == 3 && seen[1].Split('+').Length == 1 && seen[2] == seen[0], bad?.ToString() ?? string.Join(" | ", seen));
                await Go(c => {
                    var v = c.View;
                    T("one click picks a whole thing", v.Parts == 3);
                    v.Toggle(0);
                    Pic(c, "picked");
                    T("and says so",
                    Get<Label>(c, "info").Text.StartsWith("1 picked"), Get<Label>(c, "info").Text);
                    T("it's the body", c.Picked.SequenceEqual(new[] { 0xb08e2121 }));
                    B(c,
                    "Get it")
                    .PerformClick();
                });
                await Wait(() => Get<int>(f,
                    "stepNow") == 2,
                    15000);
                await Task.Delay(400);
                var set = Get<string>(f, "setDir");
                T("Get it opens step 2 with it",
                    bad == null && Get<int>(f, "stepNow") == 2 && set != null && Path.GetFileName(set).StartsWith("b08e2121") && File.Exists(Shapes.Out(set)),
                    bad?.ToString() ?? set + LastBox);
                T("its parts are all there", Shapes.Load(set).Single().Ranges.Count == 2);
                Call(f, "Step",
                    1);
                await Task.Delay(300);
                answers.Clear();
                var was = Bot.OnForm;
                int asked = 0;
                Bot.OnForm = x => {
                    if (x is AskWindow q) {
                        asked++;
                        Bot.OnForm = was;
                        (q.AcceptButton as AntdUI.Button
                        ?? B(q, "Hide it")).PerformClick();
                        return;
                    }
                    was(x);
                };
                act = c => {
                    foreach (var id in new[] {
                1, 2 })
                        c.View.Toggle(Get<List<(string id, int piece, int part)>>(c.View, "all")
                .FindIndex(y => y.part == id));
                    B(c,
                "Hide it")
                .PerformClick();
                };
                seen.Clear();
                await Press(f,
            "Get my character", 200);
                await Wait(() => Mods.List(s).Count > 0, 15000);
                await Task.Delay(900);
                var m = Mods.List(s)
            .FirstOrDefault();
                T("Hide it hides just those",
            bad == null && asked == 1 && m is { On: true } && m.Meshes.Count == 2 && !m.Meshes.Contains(0xb08e2121) && Mods.Check(s, m).Count == 0,
            bad?.ToString() ?? LastBox + asked);
                act = c => c.Close();
                Bot.Boxes.Clear();
                StopGame();
                await Task.Delay(100);
                if (Buttons(f).Any(x => x.Text == "Get my character"))
                    await Press(f,
                    "Get my character", 300);
                await Wait(() => !Get<bool>(f, "live"), 9000);
                T("the game closing in the middle is no trouble",
                    !Get<bool>(f, "live") && !Get<bool>(f, "busy"), LastBox);
            });
        } finally { StopGame(); }
    }

    // sorting out who is who, with made-up scenes
    static void Run_people() {
        Matrix4x4 At(float x, float y, float z) =>
        Matrix4x4.CreateRotationY(.7f) * Matrix4x4.CreateTranslation(x, y, z);
        People.Worn W(uint ib, int n, Matrix4x4 at, uint frame = 1) => new(ib, n, frame, at);
        T("nobody", People.Sort(new()).Count == 0);
        var me = At(-2966.2f, 37.7f,
            -972.5f);
        var l = People.Sort(new() { W(1, 9000, me), W(2, 25000, me), W(3, 700, At(-2966.1f, 39.2f, -972.4f)),
                W(9, 12000, At(-2964.9f, 37.7f, -972.5f)), W(8, 4000, At(-2964.9f, 37.7f, -972.5f)) });
        T("two people next to each other stay apart",
            l.Count == 2 && l[0].Wears.Count == 3 && l[1].Wears.Count == 2);
        T("the most detailed comes first, its biggest thing first",
            l[0].Wears[0].Ib == 2);
        T("hair higher up belongs to it", l[0].Wears.Any(x => x.Ib == 3));
        l = People.Sort(new() { W(1, 9000, me, 1), W(1, 9000, At(-2966.0f, 37.7f, -972.5f), 2),
            W(2, 10, At(-2966.0f, 37.7f, -972.5f), 2) });
        T("only one moment counts, so walking makes no doubles",
            l.Count == 1 && l[0].Wears.Count == 2);
        l = People.Sort(new() { W(1, 900, me), W(1, 900, At(0, 0, 0)) });
        T("two people in the same clothes",
            l.Count == 2);
        var big = Enumerable.Range(0, 4000)
            .Select(i => W((uint)i, i, At(i % 200 * 2, 0, i / 200 * 2)))
            .ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        T("a crowd is quick", People.Sort(big).Count == 4000 && sw.ElapsedMilliseconds < 3000,
            sw.ElapsedMilliseconds + " ms");
        var d = Path.Combine(Root,
            "who.bin");
        foreach (var (n, x) in new[] { ("empty", Array.Empty<byte>()),
                ("cut short", System.Text.Encoding.ASCII.GetBytes("WWMWHO1\0").Concat(BitConverter.GetBytes(50)).ToArray()),
                ("rubbish", new byte[500]) }) {
            File.WriteAllBytes(d, x);
            T("a file that is " + n,
                    Err(() => { if (People.Read(d).Count != 0) throw new Exception("read something"); }) == null);
        }
    }
}
