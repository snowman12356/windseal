namespace WwmTool;

// Work on the mods and pictures, away from the window's own thread: one job at a time, in the order they were asked for. While one runs,
// the window takes no clicks or keys, so a mod can't be switched in the middle of a restore, and it only closes once the job is done
public sealed class Jobs : IMessageFilter {
    readonly Form window;
    readonly SemaphoreSlim one = new(1);
    int waiting;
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

    // called from the window's thread
    public async Task Run(Action job) {
        if (waiting++ == 0) {
            window.UseWaitCursor = true;
            Application.AddMessageFilter(this);
        }
        try {
            await one.WaitAsync();
            try {
                await Task.Run(job);
            } finally { one.Release(); }
        } finally {
            if (--waiting == 0) {
                Application.RemoveMessageFilter(this);
                window.UseWaitCursor = false;
                if (close)
                    window.BeginInvoke(window.Close);
            }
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
