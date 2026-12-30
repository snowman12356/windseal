namespace WwmTool;

// The logs to read, and the one button that saves everything to send along
public class LogWindow : FramedWindow {
    [System.Runtime.InteropServices.DllImport("uxtheme", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(nint h, string app, string ids);
    readonly TextBox box = new() {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = Ui.Card,
        ForeColor = Ui.Fg, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f), HideSelection = true
    };

    public readonly ComboBox Pick = new AskWindow.InkCombo {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, AccessibleName = "What to show"
    };

    readonly Settings s;
    readonly List<(string name, Func<string> text)> pages = new();
    readonly AntdUI.Button save;
    public readonly ComboBox Keep = new AskWindow.InkCombo {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, AccessibleName = "How many to keep"
    };
    string report;
    public string Words => box.Text;

    public LogWindow(Settings s) : base("Logs and report", "Logs and report", 980, seal: false) {
        this.s = s;
        pages.Add(("Problem report: everything in one file", () => report ??= Report.Make(s)));
        string At(string f) => When.Full(s, File.GetLastWriteTime(f));
        foreach (var f in LogFolder.Crashed)
            pages.Add(("Crash, " + At(f), () => Report.Read(f)));
        var l = Report.LoaderLogs(s.Win64r);
        // the older ones are only in the Logs folder. A copy has the time of its game in its name
        l.AddRange(LogFolder.Games.Where(k => !l.Any(f => Path.GetFileName(k) == LogFolder.NameOf(f))).ToList());
        for (int i = 0; i < l.Count; i++) {
            var f = l[i];
            pages.Add(((i == 0 ? "Mod loader, last start" : "Mod loader, earlier") + ", " + At(f), () => Report.Read(f)));
        }
        pages.Add(("Windseal", () => File.Exists(Log.At) ? Report.Read(Log.At) : "Nothing yet"));
        save = Ui.InkBtn("Save to a folder…", async (_, _) => await Save(), true);
        foreach (int n in LogFolder.Choices.Append(s.KeepLogs).Distinct().Order())
            Keep.Items.Add(n);
        Keep.SelectedItem = s.KeepLogs;
        Keep.Width = U(64);
        Keep.SelectedIndexChanged += (_, _) => Try(() => {
            s.KeepLogs = (int)Keep.SelectedItem;
            s.Save();
            LogFolder.Trim(s);
        });
        var tell = Centred(new Font("Segoe UI", 10.5f), Ui.Dim, U(154) - Up, U(28));
        tell.Text = "Your name and folders are left out. Nothing is sent by itself.";
        // as tall as suits the text, and never taller than the screen
        int tall = Math.Max(U(500), Math.Min(U(720), Screen.PrimaryScreen.WorkingArea.Height - U(40)));
        Pick.Bounds = new(left, U(194) - Up, inner, U(32));
        Pick.ItemHeight = U(24);
        var sheet = new Panel { Bounds = new(left, U(236) - Up, inner, tall - U(236) + Up - U(150)), BackColor = Ui.Card, Padding = new(U(10)) };
        sheet.Paint += (_, e) => {
            using var pen = new Pen(Ui.Line, U(1));
            e.Graphics.DrawRectangle(pen, 0, 0, sheet.Width - 1, sheet.Height - 1);
        };
        box.Dock = DockStyle.Fill;
        sheet.Controls.Add(box);
        box.HandleCreated += (_, _) => SetWindowTheme(box.Handle, "DarkMode_Explorer", null);
        int y = sheet.Bottom + U(14);
        Label Small(string words, int x, int w) {
            var l = new Label {
                Text = words, ForeColor = Ui.Dim, BackColor = Color.Transparent, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new(x, y, w, U(30))
            };
            l.MouseDown += Grab;
            Controls.Add(l);
            return l;
        }
        var first = Small("Keep the last", left, U(96));
        Keep.Bounds = new(first.Right, y + U(1), U(70), U(30));
        Keep.ItemHeight = U(22);
        Small("games and crashes", Keep.Right + U(8), U(160));
        var open = Ui.Btn("Open the Logs folder", (_, _) => Try(() => {
            Directory.CreateDirectory(LogFolder.At);
            Shell.Open(LogFolder.At);
        }));
        var close = Ui.Btn("Close", (_, _) => Close());
        y += U(48);
        foreach (var (b, w) in new[] { (close, 130), (open, 220), (save, 220) }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0);
            b.Size = new(U(w), U(44));
        }
        close.Location = new((wide - close.Width - open.Width - save.Width - U(28)) / 2, y);
        open.Location = new(close.Right + U(14), y);
        save.Location = new(open.Right + U(14), y);
        Controls.AddRange(new Control[] { Pick, sheet, Keep, close, open, save });
        ClientSize = new(wide, tall);
        Pick.Items.AddRange(pages.Select(p => (object)p.name).ToArray());
        Pick.SelectedIndexChanged += async (_, _) => await Turn();
        Shown += (_, _) => {
            Pick.SelectedIndex = 0;
            Pick.Focus();
        };
    }

    void Try(Action a) {
        try {
            a();
        } catch (Exception e) {
            Log.Error("In the log window", e);
            MessageBox.Show(this, Plain.Words(e), Text);
        }
    }

    async Task Turn() {
        int at = Pick.SelectedIndex;
        box.Text = "One moment…";
        string t;
        try {
            t = await Task.Run(pages[at].text);
        } catch (Exception e) {
            Log.Error("Couldn't show a log", e);
            t = Plain.Words(e);
        }
        if (IsDisposed || at != Pick.SelectedIndex)
            return;
        box.Text = t.Replace("\r\n", "\n").Replace("\n", "\r\n");
        box.Select(0, 0);
    }

    async Task Save() {
        using var d = new FolderBrowserDialog { Description = "Where should the report go?", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        save.Enabled = false;
        try {
            var to = Path.Combine(d.SelectedPath, Report.FileName);
            await Task.Run(() => SafeFile.Write(to, report = Report.Make(s)));   // as things are now, not as they were when the window opened
            Log.Write("saved a report");
            MessageBox.Show(this, "Saved:\n" + to + "\n\nLook it over, then send that one file.", Text);
            Shell.Open(d.SelectedPath);
        } catch (Exception e) {
            Log.Error("Couldn't save a report", e);
            MessageBox.Show(this, Plain.Words(e), Text);
        } finally { save.Enabled = true; }
    }
}
