namespace WwmTool;

public static partial class Drive {
    static void Run_legal() {
        var b = New("a");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var play = Get<PlayButton>(f, "play");
            string warned = null;
            var answer = DialogResult.Cancel;
            Bot.OnForm = x => {
                if (x is AskWindow) {
                    warned = string.Join(" ", x.Controls.OfType<Label>().Select(l => l.Text));
                    Pic(x, "risk");
                    x.DialogResult = answer;
                } else
                    x.Close();
            };
            Game.SetLoader(b.W, false);
            Call(play, "OnClick", EventArgs.Empty);
            await Task.Delay(100);
            T("the first start with mods warns about bans", warned?.Contains("banned") == true, warned ?? "no warning");
            T("Cancel doesn't start anything", !Game.LoaderOn(b.W) && !s.Warned);
            answer = DialogResult.OK;
            Call(play, "OnClick", EventArgs.Empty);
            await Task.Delay(100);
            T("Accept does, and is remembered", Game.LoaderOn(b.W) && Settings.Load().Warned);
            Put(f, "started", default(DateTime));
            Call(f, "Tick");
            warned = null;
            Call(play, "OnClick", EventArgs.Empty);
            await Task.Delay(100);
            T("it's asked only once", warned == null, warned);
            LegalWindow w = null;
            var seen = new List<string>();
            Bot.OnForm = x => {
                w = x as LegalWindow;
                if (w == null) {
                    x.Close();
                    return;
                }
                for (int i = 0; i < w.Pick.Items.Count; i++) {
                    w.Pick.SelectedIndex = i;
                    seen.Add(w.Words);
                }
                w.Pick.SelectedIndex = 0;
                Pic(w, "window");
                w.Close();
            };
            f.Go("Tools");
            await Task.Delay(200);
            await Press(f, "Licence and credits");
            T("Licence and credits shows all eight texts", seen.Count == 8 && seen.All(x => x.Length > 700),
                string.Join(", ", seen.Select(x => x.Length)));
            T("the right ones",
                seen[0].Contains("Commons Clause") && seen[0].Contains("free or paid") && seen[1].Contains("DarkStarSword") && seen[1].Contains("Jälmgrant")
                    && seen[2].Contains("banned") && seen[3].Contains("Apache License") && seen[4].Contains("Ms-PL") && seen[5].Contains(".NET Foundation")
                    && seen[6].Contains("GNU GENERAL PUBLIC LICENSE") && seen[7].Contains("SIL OPEN FONT LICENSE") && seen[7].Contains("ZCOOL XiaoWei"));
            void Fits(string size) {
                var cards = Tree(f).OfType<ToolCard>().Where(c => c.Visible).ToList();
                var page = cards[0].Parent;
                var about = Tree(f).OfType<LinkLabel>().First().Parent.Parent;
                T(size + " window: all 15 cards fit above the about text",
                cards.Count == 15 && cards.All(c => c.Bottom <= page.ClientSize.Height && c.Right <= page.ClientSize.Width) && page.Bottom <= about.Top,
                page.ClientSize + ", lowest " + cards.Max(c => c.Bottom));
                T(size + " window: the about text fits whole",
                about.Controls.Cast<Control>().All(c => c.Right <= about.ClientSize.Width && c.Bottom <= about.ClientSize.Height)
                    && about.Bottom <= about.Parent.ClientSize.Height);
                Pic(f, size);
            }
            Fits("normal");
            f.Size = f.MinimumSize;
            await Task.Delay(250);
            Fits("small");
            // a dxgi.dll of something else, such as ReShade or another mod loader
            File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(b.W, "dxgi.dll"), true);
            var h = Game.Health(s);
            T("another dxgi.dll is explained", h.Any(x => !x.ok && x.text.Contains("isn't Windseal's mod loader")),
                string.Join(" | ", h.Select(x => x.text)));
            var no = Err(() => Game.SetLoader(b.W, true));
            T("and playing with mods says so", Friendly(no), no);
            File.Delete(Path.Combine(b.W, "dxgi.dll"));
            T("no loader at all is explained", Game.Health(s).Any(x => x.text.Contains("mod loader (dxgi.dll) is missing")));
        });
    }
}
