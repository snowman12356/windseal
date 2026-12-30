namespace WwmTool;

// Writes down what happens around the person's own clicks: a window that hangs, a game that starts, connects, or ends badly
public static class Watcher {
    static long beat;   // when the window's thread was last seen, 0 = not watching
    static System.Threading.Timer timer;
    static bool? run, con;
    static DateTime from;

    // from the window's own timer. When it stays away, the window is stuck
    public static void Beat() {
        Interlocked.Exchange(ref beat, Environment.TickCount64);
        timer ??= new(_ => Look(), null, 1000, 1000);
    }

    public static void Rest() => Interlocked.Exchange(ref beat, 0);

    static long looked, stuck;
    static int busy;

    static void Look() {
        if (Interlocked.Exchange(ref busy, 1) == 1)
            return;
        try {
            long now = Environment.TickCount64, was = Interlocked.Read(ref beat), slept = looked == 0 ? 0 : now - looked;
            looked = now;
            if (was == 0 || slept > 5000)   // the PC slept: everything is late then
                return;
            if (stuck != 0 && was > stuck) {
                Log.Write("the window goes on, after " + (was - stuck) / 1000 + " s");
                stuck = 0;
            } else if (stuck == 0 && now - was > 5000) {
                stuck = was;
                Log.Problem("the window hasn't answered for 5 s. Last thing done: " + Log.Last);
            }
        } finally { busy = 0; }
    }

    // from Tick, every so often
    public static void Game_(Settings s, bool running, Hunter h) {
        bool c = h != null && h.Connected;
        if (run != running) {
            bool ended = run == true && !running;
            if (running) {
                from = DateTime.Now;
                Log.Write("the game is running" + (run == null ? " already" : "") + "; version " + Game.Build(s.Win64r) + ", loader " + (Game.LoaderOn(s.Win64r) ? Game.LoaderVersion(s.Win64r) : "off"));
            }
            run = running;
            if (ended)
                Ended(s, from.AddSeconds(-5));
        }
        if (con == c)
            return;
        if (c)
            Log.Write("connected to the loader" + (h.Speaks is var v ? ", version " + v + " of the connection" : ""));
        else if (con == true)
            Log.Write("the connection to the loader is gone" + (running ? ", though the game still runs" : ""));
        con = c;
    }

    static void Ended(Settings s, DateTime since) => Task.Run(async () => {
        await Task.Delay(4000);   // Windows needs a moment to write down a crash
        var windows = Crashes.Since(since);
        Log.Write("the game ended after " + (int)(DateTime.Now - since).TotalMinutes + " minutes. " + Report.HowItEnded(Game.LoaderLog(s.Win64r), windows));
        foreach (var x in windows)
            Log.Problem("Windows says: " + x);
        LogFolder.GameOver(s, windows);
    });
}
