using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
namespace WwmTool;

// A scrolling wall of pictures. Only the ones you can see are loaded.
public class Tiles : Control {
    // the dark scrollbar Windows has, in place of the white one
    [DllImport("uxtheme", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(nint window, string app, string ids);
    readonly VScrollBar bar = new() { Dock = DockStyle.Right, Visible = false };

    readonly Dictionary<string, Bitmap> thumbs = new();

    List<Asset> items = new();
    readonly HashSet<string> picked = new();
    int anchor = -1;
    public Func<Asset, string> Title = a => a.Id;
    public Func<Asset, string> Mark = _ => null;
    public Func<Asset, string> Under = a => a.Triangles.ToString("N0") + " triangles";   // the second line of one without a mark
    public Func<Asset, Bitmap> Picture;   // where the small pictures come from, when it isn't the thing's own file. They stay the giver's
    public bool Each;                     // a click adds one or takes it away, without Ctrl
    public HashSet<string> Chosen => picked.ToHashSet();
    public event Action Picked, Opened;

    public Tiles() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable,
            true);
        TabStop = true;
        BackColor = Ui.Bg;
        Font = new Font("Segoe UI", 9.5f);
        Controls.Add(bar);
        bar.HandleCreated += (_, _) => SetWindowTheme(bar.Handle, "DarkMode_Explorer", null);
        bar.Scroll += (_, _) => Invalidate();
    }

    float K => DeviceDpi / 96f;
    int W => (int)(156 * K);
    int H => (int)(196 * K);
    int Gap => (int)(10 * K);

    int Across => Math.Max(1, (Width - bar.Width) / (W + Gap));

    int Down => (items.Count + Across - 1) / Across * (H + Gap);
    public List<Asset> Items => items;
    public List<Asset> Selected => items.Where(a => picked.Contains(a.Id)).ToList();

    // keep: what's picked stays picked, also when it isn't in the list
    public void Set(List<Asset> list, bool keep = false) {
        items = list;
        int had = picked.Count;
        if (!keep)
            picked.IntersectWith(list.Select(a => a.Id));
        if (anchor >= list.Count)
            anchor = -1;
        Range();
        Invalidate();
        if (picked.Count != had)
            Picked?.Invoke();
    }

    public void Pick(IEnumerable<string> ids) {
        picked.Clear();
        picked.UnionWith(ids);
        Invalidate();
        Picked?.Invoke();
    }

    public void Top_() => Scroll(0);

    // the ones in view
    public IEnumerable<Asset> Seen() => items.Where((_, i) => Box(i) is var r && r.Bottom > 0 && r.Top < Height);

    public void Forget(string id) {
        if (thumbs.Remove(id, out var b))
            b?.Dispose();
    }

    void Range() {
        bar.Visible = Down > Height;
        bar.LargeChange = Math.Max(1, Height);
        bar.SmallChange = Math.Max(1, (H + Gap) / 2);
        bar.Maximum = Math.Max(0, Down);
        bar.Value = Math.Clamp(bar.Value, 0, Math.Max(0, Down - Height));
    }

    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        Range();
    }

    Rectangle Box(int i) => new(i % Across * (W + Gap), i / Across * (H + Gap) - bar.Value, W, H);

    int Index(Point p) {
        int c = p.X / (W + Gap), r = (p.Y + bar.Value) / (H + Gap), i = r * Across + c;
        return p.X >= 0 && p.Y >= 0 && c < Across && i < items.Count && Box(i).Contains(p) ? i : -1;
    }

    public Asset At(Point p) {
        int i = Index(p);
        return i < 0 ? null : items[i];
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        base.OnMouseWheel(e);
        Scroll(bar.Value - Math.Sign(e.Delta) * (H + Gap) / 2);
    }

    void Scroll(int to) {
        bar.Value = Math.Clamp(to, 0, Math.Max(0, Down - Height));
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        Focus();
        Choose(Index(e.Location), Each ? Keys.Control : ModifierKeys);
    }

    void Choose(int i, Keys k) {
        if (i < 0) {
            if ((k & (Keys.Control | Keys.Shift)) == 0)
                picked.Clear();
        } else if ((k & Keys.Shift) != 0 && anchor >= 0) {
            picked.Clear();
            for (int q = Math.Min(anchor, i); q <= Math.Max(anchor, i); q++)
                picked.Add(items[q].Id);
        } else if ((k & Keys.Control) != 0) {
            if (!picked.Remove(items[i].Id))
                picked.Add(items[i].Id);
            anchor = i;
        } else {
            picked.Clear();
            picked.Add(items[i].Id);
            anchor = i;
        }
        Invalidate();
        Picked?.Invoke();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e) {
        base.OnMouseDoubleClick(e);
        if (Index(e.Location) >= 0)
            Opened?.Invoke();
    }

    protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if (items.Count == 0)
            return;
        if (e.Control && e.KeyCode == Keys.A) {
            Pick(items.Select(a => a.Id));
            return;
        }
        if (Each)   // the arrows would pick one after the other
            return;
        if (e.KeyCode == Keys.Enter) {
            if (picked.Count > 0)
                Opened?.Invoke();
            return;
        }
        int step = e.KeyCode switch {
            Keys.Left => -1,
            Keys.Right => 1,
            Keys.Up => -Across,
            Keys.Down => Across,
            _ => 0
        };
        if (step == 0)
            return;
        int i = Math.Clamp(anchor + step, 0, items.Count - 1);
        Choose(i, Keys.None);
        var b = Box(i);
        if (b.Top < 0)
            Scroll(bar.Value + b.Top);
        else if (b.Bottom > Height)
            Scroll(bar.Value + b.Bottom - Height);
    }

    Bitmap Thumb(Asset a) {
        if (thumbs.TryGetValue(a.Id, out var b))
            return b;
        if (thumbs.Count > 400) {
            foreach (var x in thumbs.Values)
                x?.Dispose();
            thumbs.Clear();
        }
        try {
            b = TextureFile.Open(a.Thumb);
        } catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or ExternalException) { b = null; }
        return thumbs[a.Id] = b;
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        int first = Math.Max(0, bar.Value / (H + Gap) * Across);
        int pad = (int)(6 * K), pic = W - 2 * pad;
        for (int i = first; i < items.Count; i++) {
            var r = Box(i);
            if (r.Top > Height)
                break;
            var a = items[i];
            bool on = picked.Contains(a.Id);
            if (!on) {
                using var back = new SolidBrush(Ui.Card);
                g.FillRectangle(back, r);
            }
            var was = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (on)
                using (var path = PlayButton.Frame(new RectangleF(r.X + K, r.Y + K, r.Width - 2.5f * K, r.Height - 2.5f * K), 8 * K))
                using (var fill = new SolidBrush(Color.FromArgb(80, 40, 32)))
                using (var pen = new Pen(Ui.Hot, 1.4f * K)) {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            g.SmoothingMode = was;
            if ((Picture != null ? Picture(a) : Thumb(a)) is { } b)
                g.DrawImage(b, r.X + pad, r.Y + pad, pic, pic);
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, Title(a), Font, new Rectangle(r.X + pad, r.Y + pad + pic + (int)(3 * K), pic, (int)(18 * K)), Ui.Fg, flags);
            var mark = Mark(a);
            TextRenderer.DrawText(g, mark ?? Under(a), Font,
                new Rectangle(r.X + pad, r.Y + pad + pic + (int)(20 * K), pic, (int)(18 * K)), mark != null ? Ui.Hot : Ui.Dim, flags);
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing)
            foreach (var b in thumbs.Values)
                b?.Dispose();
        base.Dispose(disposing);
    }
}
