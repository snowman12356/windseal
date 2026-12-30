namespace WwmTool;

public static partial class Drive {
    // one job at a time, no clicks meanwhile, and nothing that goes wrong stays quiet
    static void Run_jobs() {
        var b = New("a");
        File.WriteAllText(Path.Combine(b.Home, "settings.json"), "{ \"Win64r\": 7 }");
        Gui(async f => {
            T("damaged settings are mentioned when the window opens", Bot.Boxes.Any(x => x.Contains("settings (damaged).json")), string.Join(" | ", Bot.Boxes));
            var jobs = Get<Jobs>(f, "jobs");
            int inside = 0, most = 0;
            var order = new List<int>();
            void Job(int n) {
                most = Math.Max(most, Interlocked.Increment(ref inside));
                Thread.Sleep(120);
                lock (order)
                    order.Add(n);
                Interlocked.Decrement(ref inside);
            }
            var all = Task.WhenAll(Enumerable.Range(0, 4).Select(i => jobs.Run(() => Job(i))));
            var click = Message.Create(Tree(f).First(c => c is DataGridView).Handle, 0x201, 0, 0);
            var paint = Message.Create(f.Handle, 0xF, 0, 0);
            T("busy: waits, takes no clicks, still paints", jobs.Working && f.UseWaitCursor && jobs.PreFilterMessage(ref click) && !jobs.PreFilterMessage(ref paint));
            using (var other = new Form()) {
                var there = Message.Create(other.Handle, 0x201, 0, 0);
                T("another window still takes them", !jobs.PreFilterMessage(ref there));
            }
            await all;
            T("one at a time, in order", most == 1 && order.SequenceEqual(new[] { 0, 1, 2, 3 }), most + ": " + string.Join(",", order));
            var click2 = jobs.Run(() => Thread.Sleep(120), clicks: true);
            T("a quick job still takes clicks, and the window waits for it", jobs.Working && f.UseWaitCursor && !jobs.PreFilterMessage(ref paint));
            var hard = jobs.Run(() => Thread.Sleep(60));
            await click2;
            await hard;
            T("both kinds let go", !jobs.Working && !f.UseWaitCursor);
            bool behind = false;
            var quiet = jobs.Behind(() => { Thread.Sleep(150); behind = true; });
            await Task.Delay(30);
            T("work behind the window takes no clicks away", !jobs.Working && !f.UseWaitCursor && !behind);
            bool after = false;
            await jobs.Run(() => after = behind);
            await quiet;
            T("and a job you ask for waits for it", after);
            T("free again", !jobs.Working && !f.UseWaitCursor);
            var e = "";
            try {
                await jobs.Run(() => throw new IOException("on purpose"));
            } catch (IOException x) { e = x.Message; }
            T("a job that fails says so and lets go", e == "on purpose" && !jobs.Working);

            // the offer to start the game, from the Library
            File.Delete(Path.Combine(b.W, "wwm.exe"));
            Get<Settings>(f, "s").Win64r = b.W;
            Get<Settings>(f, "s").Warned = true;
            Directory.Delete(b.W, true);
            Directory.CreateDirectory(b.W);
            Bot.Boxes.Clear();
            Call(f, "GoLive");
            await Wait(() => Bot.Boxes.Count > 1, 3000);
            T("a start that fails is mentioned", Bot.Boxes.Count == 2 && Bot.Boxes[0].StartsWith("Start the game"), string.Join(" | ", Bot.Boxes));
            var log = File.Exists(Log.At) ? File.ReadAllText(Log.At) : "";
            T("the log says what was wrong", log.Contains("settings.json is damaged"), log);

            // closing in the middle of a job waits for it
            bool done = false;
            var last = jobs.Run(() => { Thread.Sleep(400); done = true; });
            f.Close();
            T("closing waits for the job", !f.IsDisposed && f.Visible && !done);
            await last;
            await Task.Delay(300);
            T("and then closes", done && (f.IsDisposed || !f.Visible));
        });
    }
}
