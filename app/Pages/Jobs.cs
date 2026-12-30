namespace WwmTool;

// Work on the mods and pictures, away from the window's own thread: one job at a time, in the order they were asked for. While one runs,
// the window takes no clicks or keys, so a mod can't be switched in the middle of a restore, and it only closes once the job is done
public sealed class Jobs : IMessageFilter {
    readonly Form window;
    readonly SemaphoreSlim one = new(1);
    int waiting, blocking;
    bool close;
    public bool Working => waiting > 0;

    public Jobs(Form f) {
        window = f;
        f.FormClosing += (_, e) => {
            if (!Working)
                return;
            e.Cancel = close = true;
        };
    }

    // Called from the window's thread. clicks: the window goes on taking them, for a quick job that may be asked for several times in a row
    public async Task Run(Action job, bool clicks = false) {
        using var busy = Hold();
        if (!clicks && blocking++ == 0)
            Application.AddMessageFilter(this);
        try {
            await one.WaitAsync();
            try {
                await Task.Run(job);
            } finally { one.Release(); }
        } finally {
            if (!clicks && --blocking == 0)
                Application.RemoveMessageFilter(this);
        }
    }

    // busy until it's disposed, also between the jobs of one piece of work: the window only closes after it
    public IDisposable Hold() {
        if (waiting++ == 0)
            window.UseWaitCursor = true;
        return new Held(this);
    }

    sealed class Held : IDisposable {
        Jobs of;
        public Held(Jobs j) => of = j;

        public void Dispose() {
            if (of is not { } j)
                return;
            of = null;
            if (--j.waiting > 0)
                return;
            j.window.UseWaitCursor = false;
            if (j.close)
                j.window.BeginInvoke(j.window.Close);
        }
    }

    // the same queue, for work nobody asked for by a click, such as collecting: the window goes on taking clicks
    public async Task Behind(Action job) {
        await one.WaitAsync();
        try {
            await Task.Run(job);
        } finally { one.Release(); }
    }

    // mouse and keyboard only, and only for this window: moving it, painting and its small question windows go on as usual
    public bool PreFilterMessage(ref Message m) => m.Msg is >= 0x100 and <= 0x109 or >= 0x200 and <= 0x20E && Control.FromChildHandle(m.HWnd)?.FindForm() == window;
}
