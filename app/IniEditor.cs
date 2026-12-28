namespace WwmTool;

// A mod's .ini file, edited as text. It keeps its line endings and is saved as UTF-8, and the
// version being replaced is copied to "Ini history" next to the tool before every save.
public class IniEditor : Form {
    readonly Settings s;
    readonly Mod mod;
    readonly Func<Task<bool>> reload;

    public readonly TextBox Box = new() {
        Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsTab = true,
        AcceptsReturn = true, MaxLength = 0, HideSelection = false, Font = new Font("Consolas", 10.5f), BackColor = Ui.Card, ForeColor = Ui.Fg,
        BorderStyle = BorderStyle.None
    };

    readonly ComboBox files = new() {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Ui.Card, ForeColor = Ui.Fg,
        Margin = new(0, 6, 10, 0)
    };

    readonly Label info = Ui.Txt("", true);

    readonly TextBox find = new() {
        BackColor = Ui.Card, ForeColor = Ui.Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Find (Enter)",
        Margin = new(10, 8, 0, 0)
    };

    readonly string[] paths;
    string path, loaded = "";
    bool crlf, old;   // old = in a text format the game can't read, so saving is worth it even with no edits
    int open = -1;

    public IniEditor(Settings settings, Mod m, Func<Task<bool>> reloadInGame) {
        s = settings;
        mod = m;
        reload = reloadInGame;
        paths = m.AllInis.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length == 0)
            throw new Exception("This mod has no .ini file.");
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Settings of " + m.Name;
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        KeyPreview = true;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(LogicalToDeviceUnits(900), Math.Min(LogicalToDeviceUnits(660), Screen.PrimaryScreen.WorkingArea.Height - 80));
        files.Width = LogicalToDeviceUnits(240);
        find.Width = LogicalToDeviceUnits(150);
        files.Items.AddRange(paths.Select(p => (object)Path.GetRelativePath(m.Dir, p)).ToArray());

        var top = Ui.Bar(files,
            Ui.Btn("Save", async (_, _) => await SaveNow(), true),
            Ui.Btn("Last version", (_, _) => Guard(Previous)),
            find);
        top.Padding = new(10, 8, 10, 0);
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(58), Padding = new(10, 6, 10, 4) };
        info.AutoSize = false;
        info.Dock = DockStyle.Fill;
        bottom.Controls.Add(info);
        Controls.Add(Box);
        Controls.Add(bottom);
        Controls.Add(top);

        find.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FindNext(); } };
        files.SelectedIndexChanged += (_, _) => {
            if (files.SelectedIndex == open)
                return;
            if (!MayLeave()) {
                files.SelectedIndex = open;
                return;
            }
            Guard(() => Open(files.SelectedIndex));
        };
        FormClosing += (_, e) => e.Cancel = !MayLeave();
        KeyDown += async (_, e) => {
            if (e.Control && e.KeyCode == Keys.S) {
                e.SuppressKeyPress = true;
                await SaveNow();
            } else if (e.Control && e.KeyCode == Keys.F) {
                e.SuppressKeyPress = true;
                find.Focus();
                find.SelectAll();
            } else if (e.Control && e.KeyCode == Keys.A && Box.Focused) {
                e.SuppressKeyPress = true;
                Box.SelectAll();
            }
        };
        files.SelectedIndex = Math.Max(0, Array.FindIndex(paths, p => Path.GetDirectoryName(p) == m.Dir));
        if (open < 0)
            Open(files.SelectedIndex);
        Shown += (_, _) => { Box.Focus(); Box.Select(0, 0); };
    }

    public void GoTo(string file, int line) {
        int i = Array.FindIndex(paths, p => p.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i != open)
            files.SelectedIndex = i;
        Shown += (_, _) => {
            int at = 0,
            n = Math.Min(line - 1,
                Box.Lines.Length - 1);
            var t = Box.Text;
            for (int k = 0; k < n
                    && at >= 0; k++) {
                int x = t.IndexOf('\n', at);
                if (x < 0)
                    break;
                at = x + 1;
            }
            int end = t.IndexOf('\r',
                at);
            Box.Select(at, (end < 0 ? t.Length : end) - at);
            Box.ScrollToCaret();
        };
    }

    public bool Changed => Box.Text != loaded;

    void Guard(Action a) {
        try {
            a();
        } catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
    }

    static string Lines(string t) => t.Replace("\0", "").Replace("\r\n", "\n").Replace("\n", "\r\n");

    void Open(int i) {
        var text = IniText.Read(paths[i]);
        path = paths[i];
        old = !IniText.Good(File.ReadAllBytes(path));
        crlf = text.Contains("\r\n");
        open = i;
        Box.Text = Lines(text);
        loaded = Box.Text;
        Box.Select(0, 0);
        info.Text = old ? "The game can't read this file yet. Press Save to fix it." : "";
    }

    bool MayLeave() {
        if (!Changed)
            return true;
        return MessageBox.Show(this, "Close without saving?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    string History => IniText.History(mod, path);

    IEnumerable<string> Versions => Directory.Exists(History) ? Directory.GetFiles(History, "*.ini").OrderDescending(StringComparer.Ordinal)
        : Enumerable.Empty<string>();

    // puts the newest saved version that differs back into the box; nothing changes on disk until Save
    public void Previous() {
        foreach (var v in Versions) {
            var t = Lines(IniText.Read(v));
            if (Order.Strip(t) == Order.Strip(Box.Text))   // the load order lines aren't a version of their own
                continue;
            Box.Text = t;
            info.Text = "From " + File.GetLastWriteTime(v).ToString("g") + ". Press Save to keep it.";
            return;
        }
        info.Text = "No earlier version";
    }

    public async Task SaveNow() {
        try {
            if (!Changed && !old) {
                info.Text = "No changes";
                return;
            }
            Mods.Ready();
            var now = IniText.Read(path);
            if (Lines(now) != loaded
                && MessageBox.Show(this, "The file was changed elsewhere. Save over it?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            var copy = IniText.NewCopy(mod, path);
            File.Copy(path, copy, true);
            File.SetLastWriteTime(copy, DateTime.Now);
            IniText.Write(path, crlf ? Box.Text : Box.Text.Replace("\r\n", "\n"));
            loaded = Box.Text;
            old = false;
            var problems = Mods.Check(s, mod);
            bool live = await reload();
            info.Text = "Saved" + (live ? ", live in the game. " : ". ")
                + (problems.Count == 0 ? "" : problems.Count + " to look at: " + string.Join("   |   ", problems.Take(3)));
        } catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
    }

    void FindNext() {
        if (find.Text.Length == 0)
            return;
        int at = Box.Text.IndexOf(find.Text, Box.SelectionStart + Box.SelectionLength, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            at = Box.Text.IndexOf(find.Text, StringComparison.OrdinalIgnoreCase);
        if (at < 0) {
            info.Text = "\"" + find.Text + "\" isn't in this file.";
            return;
        }
        Box.Select(at, find.Text.Length);
        Box.ScrollToCaret();
    }
}
