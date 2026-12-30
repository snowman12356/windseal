namespace WwmTool;

// What Windseal is doing with the running game right now. Make a mod and the Library share it
public sealed class LiveGame : Part {
    public LiveGame(MainForm m) : base(m) { }

    // what was picked out in the game since Windseal opened, newest first: these are offered as the new ID
    public readonly List<uint> found = new();

    public void Found(IEnumerable<uint> l) {
        foreach (var x in l.Reverse()) {
            found.Remove(x);
            found.Insert(0, x);
        }
    }

    public bool Active;
    public HashSet<uint> Blink = new();
    public readonly SemaphoreSlim Reading = new(1);
    Grab grab;
    public Grab Grab => grab ??= new(hunter, Reading, () => Active);

    // While something is read that the window has to wait for. It's counted, so when two overlap, the first one to end doesn't end it for the
    // other; and "using" ends it, also when something goes wrong. From the window's own thread only
    int working;
    public bool Busy => working > 0;
    public IDisposable Working() => new Turn(this);

    sealed class Turn : IDisposable {
        LiveGame of;

        public Turn(LiveGame g) {
            of = g;
            of.working++;
        }

        public void Dispose() {
            if (of != null)
                of.working--;
            of = null;
        }
    }

    // starts reading from the game if that isn't on yet; false when the game has to be started first
    public bool GoLive() {
        if (hunter == null)
            throw new UserError("Windseal couldn't set up its connection to the game, so this doesn't work right now. Tools, Logs and report, says why.");
        if (Active && hunter.Connected)
            return true;
        if (Active)
            Find.StopHunt();
        if (!hunter.Connected) {
            if (!Game.Running && Ask("Start the game with mods?"))
                TryAsync(() => Play.Launch(true));
            else if (Game.Running)
                throw new UserError("The game isn't connected yet. Load your character first. If it still doesn't connect, the game is running without mods or in DirectX 11.");
            return false;
        }
        hunter.Start();
        Active = true;
        mods = Mods.List(s);
        return true;
    }
}
