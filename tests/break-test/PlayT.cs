namespace WwmTool;
// "When you play" in Tools. EXTRA_DLL is any 64-bit DLL, best a real ReShade64.dll
public static partial class Drive {
    static void Run_whenplay() {
        var b = New("a");
        var dll = Environment.GetEnvironmentVariable("EXTRA_DLL") ?? Path.Combine(Environment.SystemDirectory, "version.dll");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            s.Warned = true;
            var ini = Path.Combine(b.W, "wwm_dx12.ini");
            var was = File.ReadAllText(ini);
            string Play() {
                Call(Tree(f).OfType<PlayButton>().First(x => x.Text == "Play with mods"), "OnClick", EventArgs.Empty);
                return "";
            }
            f.Go("Tools");
            await Task.Delay(300);
            Pic(f, "tools");
            f.Size = f.MinimumSize;
            await Task.Delay(200);
            Pic(f, "tools small");
            answers.Enqueue(null);
            await Press(f, "When you play");
            T("cancelled: nothing changed", File.ReadAllText(ini) == was && s.RunBefore == "");
            // the Pick buttons, and what's typed in stays after a mistake
            int shown = 0;
            string kept = null;
            Bot.OnBox = (t, k) => k == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            Bot.OnForm = w => {
                shown++;
                var box = Tree(w).OfType<TextBox>().ToList();
                var pick = Buttons(w).Where(x => x.Text.StartsWith("Pick")).ToList();
                if (shown == 1) {
                    T("three boxes, three Pick buttons", box.Count == 3 && pick.Count == 3);
                    Pic(w, "empty");
                    Bot.Files.Enqueue(new[] { Path.Combine(b.W, "wwm.exe") });
                    pick[0].PerformClick();
                    T("a program goes in with quotes", box[0].Text == "\"" + Path.Combine(b.W, "wwm.exe") + "\"", box[0].Text);
                    box[1].Text = "echo after";
                    box[2].Text = "C:\\gone\\x.dll";
                    Bot.Files.Enqueue(new[] { dll, Path.Combine(Environment.SystemDirectory, "winmm.dll") });
                    pick[2].PerformClick();
                    T("DLLs are added below", box[2].Lines.Length == 3, box[2].Text);
                    Pic(w, "full");
                } else {
                    kept = box[1].Text;
                    box[2].Text = dll;
                }
                B(w, "Save").PerformClick();
            };
            Bot.Boxes.Clear();
            await Press(f, "When you play", 900);
            T("a missing DLL is named", Bot.Boxes.Any(x => x.Contains("wasn't found") && x.Contains("gone")), string.Join(" | ", Bot.Boxes));
            T("the window comes back filled in", shown == 2 && kept == "echo after", shown + " " + kept);
            Bot.OnForm = null;
            T("saved for the loader", LoaderIni.Dlls(b.W).SequenceEqual(new[] { dll }) && LoaderIni.ModsDir(b.W) == b.Mods, File.ReadAllText(ini));
            T("commands saved", Settings.Load() is { RunAfter: "echo after" } l && l.RunBefore.Contains("wwm.exe"));
            T("ReShade gets its settings file", File.Exists(Path.Combine(b.W, "ReShade.ini")) == dll.Contains("ReShade"));
            T("the Play page lists it", Game.Health(s).Any(x => x.ok && x.text.Contains(Path.GetFileName(dll))));
            File.AppendAllText(Game.LoaderLog(b.W), "[1] couldn't load " + dll + " (Windows error 126)\n");
            T("and says when it didn't load", Game.Health(s).Any(x => !x.ok && x.text.Contains("couldn't be loaded")));
            // the order of things when Play is pressed
            f.Go("Play");
            await Task.Delay(200);
            Pic(f, "play");
            File.SetLastWriteTime(Game.LoaderLog(b.W), DateTime.Now.AddHours(-1));
            int Cmds() => Bot.Started.Count(x => x.Contains("cmd.exe"));
            Bot.Started.Clear();
            Play();
            await Task.Delay(400);
            T("the first command runs", Cmds() == 1, string.Join(" | ", Bot.Started));
            T("Play is off while the game starts", !Get<PlayButton>(f, "play").Enabled);
            Call(f, "RunAfter", true);
            T("the second waits for the loader", Cmds() == 1);
            File.AppendAllText(Game.LoaderLog(b.W), "new start\n");
            Call(f, "RunAfter", false);
            T("and for the game", Cmds() == 1);
            Call(f, "RunAfter", true);
            T("then it runs", Cmds() == 2);
            Call(f, "RunAfter", true);
            T("once", Cmds() == 2);
            // it has no window of its own, so Windseal says when it fails
            Bot.Real = true;
            int at = File.ReadAllText(Log.At).Length;
            Call(f, "Follow", Extras.Run("exit 0", b.W));
            await Task.Delay(700);
            T("a command that went well: nothing is said", !File.ReadAllText(Log.At)[at..].Contains("warned: "));
            Call(f, "Follow", Extras.Run("exit 3", b.W));
            await Wait(() => File.ReadAllText(Log.At)[at..].Contains("warned: "), 5000);
            Bot.Real = false;
            T("one that failed: it's said, and not as something that went well", File.ReadAllText(Log.At)[at..] is var said && said.Contains("ended with 3") && said.Contains("warned: The command after the game started reported a problem (3)"), Log.Tail(Log.At, 500));
            f.Go("Tools");
            answers.Enqueue(new[] { "", "", "" });
            await Press(f, "When you play", 300);
            T("emptied: all as before", File.ReadAllText(ini) == was && Settings.Load().RunBefore == "");
        });
    }
}
