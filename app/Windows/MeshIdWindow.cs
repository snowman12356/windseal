namespace WwmTool;

// The mesh IDs that were changed for all mods, each with a way back
public class MeshIdWindow : InkWindow {
    public bool Changed;
    readonly Settings s;
    readonly FlowLayoutPanel rows = new() {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        Padding = new(16, 14, 16, 8)
    };

    public MeshIdWindow(Settings s) : base("Changed mesh IDs", sized: false) {
        this.s = s;
        Controls.Add(rows);
        int n = List();
        ClientSize = new(U(500), Math.Min(U(76 + 48 * Math.Max(1, n)), Screen.PrimaryScreen.WorkingArea.Height - 80));
    }

    int List() {
        var ids = MeshIds.Read(s);
        rows.SuspendLayout();
        foreach (var c in rows.Controls.Cast<Control>().ToList())
            c.Dispose();
        rows.Controls.Clear();
        rows.Controls.Add(Ui.Txt(ids.Count == 0 ? "None" : "These count for every mod.", true));
        foreach (var (a, b) in ids.OrderBy(x => s.Label(x.Value), StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Key)) {
            var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Size = new(U(456), U(44)), Margin = new(0) };
            row.ColumnStyles.Add(new(SizeType.Percent, 100));
            row.ColumnStyles.Add(new(SizeType.AutoSize));
            var id = b.ToString("x8");
            row.Controls.Add(new Label {
                Text = a.ToString("x8") + "  →  " + id + (s.Names.TryGetValue(id, out var name) ? "   " + name : ""), Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false, ForeColor = Ui.Fg, Font = new Font("Segoe UI", 10.5f)
            }, 0, 0);
            row.Controls.Add(Ui.Btn("Undo", (_, _) => BeginInvoke(() => Undo(a))), 1, 0);
            rows.Controls.Add(row);
        }
        rows.ResumeLayout();
        return ids.Count;
    }

    void Undo(uint a) {
        try {
            MeshIds.Undo(s, a);
            Changed = true;
            List();
        } catch (Exception e) { MessageBox.Show(this, Plain.Words(e), Text); }
    }
}
