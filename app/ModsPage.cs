using System.Drawing.Drawing2D;
namespace WwmTool;

// How My mods looks: the same cards and titles as Tools, with a gold frame round the mod you're on
public partial class MainForm {
    Control ModsLayout(Control beside) {
        int U(int n) => LogicalToDeviceUnits(n);
        ToolCard Card(string name, string art, string line, Action act) => new(name, art, line, act) {
            Dock = DockStyle.None, Size = new(U(236), U(64)), Margin = new(0, 0, U(8), U(4))
        };
        reload = Card("Reload in game", "backups", "Show changes now",
            () => TryAsync(async () => { if (!await Reload()) throw new Exception("The game didn't answer. Reload needs the game running with mods in DirectX 12."); }));
        empty = Card("Removed mods", "removed", "", () => TryAsync(Empty));
        reload.Visible = empty.Visible = false;

        var title = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Height = U(40), Margin = new(0) };
        title.ColumnStyles.Add(new(SizeType.Percent, 100));
        title.ColumnStyles.Add(new(SizeType.Absolute, U(230)));
        title.RowStyles.Add(new(SizeType.Percent, 100));
        modFind.PlaceholderText = "Search";
        modFind.Width = U(220);
        modFind.Margin = new(U(10), U(6), 0, 0);
        title.Controls.Add(modPart, 0, 0);
        title.Controls.Add(modFind, 1, 0);

        pane.More += at => mg.ContextMenuStrip.Show(at, 0, at.Height);
        CardRows();
        var page = Stack(Ui.Bar(reload, empty), title, beside);
        // the dotted box is how a mod is added: drop it there, or click to pick the file
        page.Controls.Add(new DropArea(PickMod) { Dock = DockStyle.Bottom, Height = U(96) });
        return page;
    }

    // each row is drawn as a card with cut corners; the cells then draw only what's in them
    void CardRows() {
        mg.BackgroundColor = Ui.Bg;
        mg.CellBorderStyle = DataGridViewCellBorderStyle.None;
        mg.RowTemplate.Height = LogicalToDeviceUnits(46);
        mg.ColumnHeadersDefaultCellStyle.ForeColor = mg.ColumnHeadersDefaultCellStyle.SelectionForeColor = Ui.Dim;
        mg.Columns[1].DefaultCellStyle.Font = new Font(Ui.Serif, 12.5f);
        mg.RowPrePaint += (_, e) => {
            var g = e.Graphics;
            float k = DeviceDpi / 96f;
            var was = g.SmoothingMode;
            bool picked = (e.State & DataGridViewElementStates.Selected) != 0;
            using (var back = new SolidBrush(Ui.Bg))
                g.FillRectangle(back, e.RowBounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(e.RowBounds.X + k, e.RowBounds.Y + 2 * k, e.RowBounds.Width - 3 * k, e.RowBounds.Height - 4 * k);
            if (!picked) {
                using var plain = new SolidBrush(Ui.Card);
                g.FillRectangle(plain, r);
            } else
                using (var path = PlayButton.Frame(r, 8 * k))
                using (var fill = new LinearGradientBrush(r, Color.FromArgb(104, 40, 32), Ui.Card, LinearGradientMode.Horizontal))
                using (var edge = new Pen(Ui.Hot, 1.2f * k)) {
                    g.FillPath(fill, path);
                    g.DrawPath(edge, path);
                }
            g.SmoothingMode = was;
            e.PaintParts &= DataGridViewPaintParts.ContentForeground | DataGridViewPaintParts.ErrorIcon;
        };
    }
}
