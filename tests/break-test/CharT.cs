using System.Numerics;
namespace WwmTool;

public static partial class Drive {
    // Get my character, against the stand-in with SIMCROWD=1 and our own loader: the body and two small meshes on one person, the third on another
    static void Run_character() {
        var b = LiveBox();
        var ini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(ini,
        System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(ini), @"(?m)^mods_dir = [^\r\n]*", _ => "mods_dir = " + b.Mods));
        StartHeard();
        try {
            Gui(async f => {
                var s = Get<Settings>(f, "s");
                var hunter = Get<Hunter>(f, "hunter");
                await Wait(() => hunter.Connected, 9000);
                await Task.Delay(1000);
                f.Go("Make a mod");
                await Press(f, "Start", 1300);
                T("the button is there", hunter.CanPeople && Buttons(f).Any(x => x.Text == "Get my character"));
                Pic(f, "start");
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
                    seen.Add(string.Join("+", Get<List<uint>>(c, "ids").Select(i => i.ToString("x8"))));
                    try {
                        act(c);
                    } catch (Exception e) { bad = e; c.Close(); }
                };
                async Task Go(Action<CharacterWindow> a) {
                    act = a;
                    seen.Clear();
                    turn = 0;
                    Bot.Boxes.Clear();
                    await Press(f, "Get my character", 200);
                    await Wait(() => !Get<bool>(f, "Busy") && Get<AntdUI.Button>(f, "me").Enabled, 25000);
                    await Task.Delay(200);
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                await Go(c => {
                    Pic(c, "window");
                    T("nothing picked: nothing to get", !Buttons(c).Any(x => x.Text.StartsWith("Get it") || x.Text.StartsWith("Hide it")));
                    c.DialogResult = DialogResult.Cancel;
                });
                T("one person with three things on",
                    bad == null && seen.Count == 1 && seen[0].Split('+').Length == 3 && seen[0].StartsWith("b08e2121"),
                    bad?.ToString()
                        ?? string.Join(" | ", seen)
                        + LastBox); /* the stand-in's body is a tangle of huge triangles that takes seconds to draw; real outfits take about 20 ms */
                T("it takes seconds", sw.ElapsedMilliseconds < 12000, sw.ElapsedMilliseconds + " ms");
                T("closing it changes nothing",
                    Get<int>(f, "stepNow") == 1 && Mods.List(s).Count == 0 && !Directory.Exists(Path.Combine(s.Textures, ".character")));
                T("nothing was marked or blinking after it",
                    hunter.Rows().All(r => r.Flag == 0), string.Join(",", hunter.Rows().Select(r => r.Flag).Distinct()));
                await Go(c => {
                    T("the third mesh stands alone, so it's nobody", !Buttons(c).Any(x => x.Text == "Someone else"));
                    c.Close();
                });
                T("only one person was shown", bad == null && seen.Count == 1, bad?.ToString() ?? string.Join(" | ", seen));
                await Go(c => {
                    var v = c.View;
                    T("one click picks a whole thing", v.Parts == 3);
                    v.Toggle(0);
                    Pic(c, "picked");
                    T("and says so", Get<Label>(c, "info").Text.StartsWith("1 picked"), Get<Label>(c, "info").Text);
                    T("it's the body", c.Picked.SequenceEqual(new[] { 0xb08e2121 }));
                    B(c, "Get it").PerformClick();
                });
                await Wait(() => Get<int>(f, "stepNow") == 2, 15000);
                await Task.Delay(400);
                var set = Get<string>(f, "setDir");
                T("Get it opens step 2 with it",
                    bad == null && Get<int>(f, "stepNow") == 2 && set != null && Path.GetFileName(set).StartsWith("b08e2121") && File.Exists(Shapes.Out(set)),
                    bad?.ToString() ?? set + LastBox);
                T("its parts are all there", Shapes.Load(set).Single().Ranges.Count == 2);
                Call(f, "Step", 1);
                await Task.Delay(300);
                answers.Clear();
                var was = Bot.OnForm;
                int asked = 0;
                Bot.OnForm = x => {
                    if (x is AskWindow q) {
                        asked++;
                        Bot.OnForm = was;
                        (q.AcceptButton as AntdUI.Button ?? B(q, "Hide it")).PerformClick();
                        return;
                    }
                    was(x);
                };
                act = c => {
                    foreach (var id in new[] { 1, 2 })
                        c.View.Toggle(Get<List<(string id, int piece, int part)>>(c.View, "all").FindIndex(y => y.part == id));
                    B(c, "Hide it").PerformClick();
                };
                seen.Clear();
                await Press(f, "Get my character", 200);
                await Wait(() => Mods.List(s).Count > 0, 15000);
                await Task.Delay(900);
                var m = Mods.List(s).FirstOrDefault();
                T("Hide it hides just those",
            bad == null && asked == 1 && m is { On: true } && m.Meshes.Count == 2 && !m.Meshes.Contains(0xb08e2121) && Mods.Check(s, m).Count == 0,
            bad?.ToString() ?? LastBox + asked);
                act = c => c.Close();
                Bot.Boxes.Clear();
                StopGame();
                await Task.Delay(100);
                if (Buttons(f).Any(x => x.Text == "Get my character"))
                    await Press(f, "Get my character", 300);
                await Wait(() => !Get<bool>(f, "Active"), 9000);
                T("the game closing in the middle is no trouble", !Get<bool>(f, "Active") && !Get<bool>(f, "Busy"), LastBox);
            });
        } finally { StopGame(); }
    }

    // sorting out who is who, with made-up scenes
    static void Run_people() {
        Matrix4x4 At(float x, float y, float z) => Matrix4x4.CreateRotationY(.7f) * Matrix4x4.CreateTranslation(x, y, z);
        People.Worn W(uint ib, int n, Matrix4x4 at, uint frame = 1) => new(ib, n, frame, at);
        T("nobody", People.Sort(new()).Count == 0);
        var me = At(-2966.2f, 37.7f, -972.5f);
        var l = People.Sort(new() { W(1, 9000, me), W(2, 25000, me), W(3, 700, At(-2966.1f, 39.2f, -972.4f)),
                W(9, 12000, At(-2964.9f, 37.7f, -972.5f)), W(8, 4000, At(-2964.9f, 37.7f, -972.5f)) });
        T("two people next to each other stay apart", l.Count == 2 && l[0].Wears.Count == 3 && l[1].Wears.Count == 2);
        T("the most detailed comes first, its biggest thing first", l[0].Wears[0].Ib == 2);
        T("hair higher up belongs to it", l[0].Wears.Any(x => x.Ib == 3));
        l = People.Sort(new() { W(1, 9000, me, 1), W(1, 9000, At(-2966.0f, 37.7f, -972.5f), 2), W(2, 10, At(-2966.0f, 37.7f, -972.5f), 2) });
        T("only one moment counts, so walking makes no doubles", l.Count == 1 && l[0].Wears.Count == 2);
        l = People.Sort(new() { W(1, 900, me), W(2, 900, me), W(1, 900, At(9, 0, 0)), W(2, 900, At(9, 0, 0)) });
        T("two people in the same clothes", l.Count == 2);
        l = People.Sort(new() { W(1, 9000, me), W(2, 25000, me), W(3, 700, me), W(4, 9360, At(-2966.9f, 39.1f, -973.0f)), W(9, 9000, At(-2963.0f, 37.7f, -972.5f)), W(8, 9, At(-2963.0f, 37.7f, -972.5f)) });
        T("a sword on the back belongs to its owner, someone further off doesn't", l.Count == 2 && l[0].Wears.Count == 4 && l[0].Wears.Any(x => x.Ib == 4), l.Count + " people");
        People.Worn[] Two(uint a, int n, float x) => new[] { W(a, n, At(x, 0, 0)), W(a + 1, n, At(x, 0, 0)) };
        var crowd = People.Sort(Two(10, 9000, 0).Concat(Two(20, 5000, 9)).Concat(Two(30, 400, 2)).ToList());
        string Order(params uint[] mine) => string.Join(",", People.Others(crowd, mine.ToHashSet()).Select(p => p.Wears[0].Ib / 10));
        T("Grab NPC: the nearest first, you last", Order() == "3,2,1", Order());
        T("you are who Get my character found, also when someone else is more detailed", Order(20, 21) == "1,3,2" || Order(20, 21) == "3,1,2", Order(20, 21));
        T("the nearest to you, not to the most detailed one", Order(20, 21) == "3,1,2", Order(20, 21));
        T("when you're not in view, nobody is moved to the end", Order(77, 78) == "1,2,3", Order(77, 78));
        T("one person alone stays", People.Others(crowd.Take(1).ToList(), new()).Count == 1 && People.Others(new(), new()).Count == 0);
        var big = Enumerable.Range(0, 4000).SelectMany(i => new[] { W((uint)i, i, At(i % 200 * 2 + 1, 0, i / 200 * 2)), W((uint)i + 9000, i, At(i % 200 * 2 + 1, 0, i / 200 * 2)) }).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // what else the game draws with bones
        var flat = new Matrix4x4(0, 0, 0, 0, 1.2f, 1, 32, 0, 16, .1f, 0, 0, 0, 4, 50000, 1);
        var scene = new List<People.Worn>();
        for (uint f = 1; f <= 30; f++) {
            var walk = At(-2966 + f * .02f, 37.7f, -972.5f);
            scene.AddRange(new[] { W(1, 9000, walk, f), W(2, 25000, walk, f), W(3, 700, walk, f), W(4, 900, At(-2966.3f, 39.2f, -972.5f + f * .01f), f),
                W(20, 90000, At(-2960, 37, -970), f), W(21, 50, flat, f), W(22, 50, flat, f), W(30, 800, At(-2967, 38.7f, -972), f), W(31, 800, At(-2967, 38.7f, -972), f) });
            if (f == 7)
                scene.AddRange(Enumerable.Range(40, 20).Select(i => W((uint)i, 70000, Matrix4x4.Identity, f)));
            if (f % 4 == 0)
                scene.AddRange(new[] { W(1, 9000, Matrix4x4.Identity, f), W(2, 25000, Matrix4x4.Identity, f), W(3, 700, Matrix4x4.Identity, f) });
        }
        l = People.Sort(scene);
        T("a tree, water and things drawn for a moment are nobody", l.Count == 1, l.Count + " people");
        T("a walking person keeps clothes, hat and a sword of two parts", l.Count > 0 && string.Join(",", l[0].Wears.Select(x => x.Ib).Order()) == "1,2,3,4,30,31",
            l.Count == 0 ? "nobody" : string.Join(",", l[0].Wears.Select(x => x.Ib).Order()));
        T("you are found by the outfit you put on", People.Wearing(crowd, new uint[] { 21, 77 })?.Wears[0].Ib == 20 && People.Wearing(crowd, new uint[] { 77 }) == null);
        // what's around: a pot at 2 m, the same one again at 50 m, a wall, something with numbers that are no place, and your own coat
        var round = People.Around(new() { W(1, 9000, me), W(2, 25000, me), new(50, 300, 0, At(-2964.2f, 37.7f, -972.5f), true), new(50, 300, 0, At(-2916, 37.7f, -972.5f), true),
            new(51, 90000, 0, At(-2966.2f, 37.7f, -962.5f), true), new(52, 60, 0, flat, true), new(53, 60, 0, At(900, 0, 900), true) }, new());
        T("what's around: how far, by the nearest of each", round.far.Count == 4 && Math.Abs(round.far[50] - 2) < .01f && Math.Abs(round.far[51] - 10) < .01f && !round.far.ContainsKey(52) && !round.far.ContainsKey(53), string.Join(" ", round.far));
        T("and what's yours", round.yours.SetEquals(new uint[] { 1, 2 }));
        T("walls are nobody", People.Sort(new() { new(60, 9, 0, me, true), new(61, 9, 0, me, true) }).Count == 0);
        T("one thing alone is nobody", People.Sort(new() { W(1, 9000, me) }).Count == 0);
        T("a person is a person, also a child", People.Human(new(1.6f, 1.8f, .5f), 1) && People.Human(new(1, 1.1f, .4f), 1));
        T("a goose and a horse are not", !People.Human(new(.3f, .5f, .6f), 2) && !People.Human(new(.7f, 1.8f, 2.4f), 1) && !People.Human(new(.3f, .6f, .3f), 1));
        // Wang Fuhu's hat and body, as the game had them on 2026-12-29
        Matrix4x4 body = Matrix4x4.CreateTranslation(-3127.69f, -51.57f, -709.14f),
            hat = new(.867f, -.395f, .305f, 0, .412f, .911f, .009f, 0, -.281f, .118f, .952f, 0, -3128.341f, -51.42f, -709.024f, 1),
            sword = new(0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, -3127.29f, -50.57f, -709.04f, 1);
        Vector3 chest = new(0, 1.3f, 0), head = new(0, 1.75f, 0), own = new(0, .6f, 0);
        bool Same(Matrix4x4 a, Matrix4x4 b) => (a.Translation - b.Translation).Length() < .01f && Math.Abs(a.M11 - b.M11) + Math.Abs(a.M12 - b.M12) < .01f;
        var at = People.Places(body, new() { (hat, head), (body, chest), (body, new(0, .5f, 0)), (sword, own) });
        T("a hat sits on the head that stands still, also when it comes first", Same(at[0], Matrix4x4.Identity));
        T("the body stands in the middle", Same(at[1], Matrix4x4.Identity) && Same(at[2], Matrix4x4.Identity));
        Matrix4x4.Invert(body, out var home);
        T("what's held stays in the hand", Same(at[3], sword * home) && at[3].Translation.Y > .9f);
        var pole = Matrix4x4.CreateTranslation(-3127.29f, -50.57f, -709.04f);
        T("so does a long pole made from its foot up", People.Places(body, new() { (body, chest), (body, chest), (pole, new(0, 1.4f, 0)) })[2].Translation.Y > .9f);
        T("no pieces, no places", People.Places(body, new()).Count == 0);
        T("a crowd is quick", People.Sort(big).Count == 4000 && sw.ElapsedMilliseconds < 3000, sw.ElapsedMilliseconds + " ms");
        var d = Path.Combine(Root, "who.bin");
        foreach (var (n, x) in new[] { ("empty", Array.Empty<byte>()),
                ("cut short", System.Text.Encoding.ASCII.GetBytes("WWMWHO1\0").Concat(BitConverter.GetBytes(50)).ToArray()),
                ("rubbish", new byte[500]) }) {
            File.WriteAllBytes(d, x);
            T("a file that is " + n,
                    Err(() => { if (People.Read(d).Count != 0) throw new Exception("read something"); }) == null);
        }
    }
}
