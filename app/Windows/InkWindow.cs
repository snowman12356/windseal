using System.Runtime.InteropServices;
namespace WwmTool;

// What every window of ours beside the main one starts with
public class InkWindow : Form {
    protected InkWindow(string title, bool sized = true, bool escape = true) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = title;
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;
        if (escape)
            KeyDown += (_, e) => {
                if (e.KeyCode == Keys.Escape)
                    Close();
            };
        if (!sized) {
            MaximizeBox = MinimizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
        }
    }

    protected void Bad(Exception e) {
        Log.Told(e);
        MessageBox.Show(this, Plain.Words(e), Text);
    }

    protected int U(int n) => LogicalToDeviceUnits(n);

    protected static FlowLayoutPanel Heading(string text, Control below) {
        var head = Ui.Txt(text, false, 17f);
        head.Font = new Font(Ui.Serif, 17f);
        head.ForeColor = Ui.Hot;
        var top = new FlowLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(14, 10, 14, 4)
        };
        top.Controls.Add(head);
        top.Controls.Add(below);
        return top;
    }

    // never larger than the screen
    protected void Fit(int w, int h, int least, int low) {
        var room = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new(Math.Min(U(w), room.Width - 60), Math.Min(U(h), room.Height - 80));
        MinimumSize = LogicalToDeviceUnits(new Size(least, low));
    }
}

// What a window without the Windows frame has to do by itself
static class Frameless {
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern nint SendMessage(nint h, int m, nint w, nint l);
    public const int Cut = 12;

    // there's no title bar, so any empty spot moves it
    public static void Drag(Form f, MouseEventArgs e) {
        if (e.Button != MouseButtons.Left)
            return;
        ReleaseCapture();
        SendMessage(f.Handle, 0xA1, 2, 0);
    }

    public static void CutCorners(Form f) {
        if (f.Width < 40 || f.Height < 40)
            return;
        using var path = PlayButton.Frame(new RectangleF(0, 0, f.Width, f.Height), f.LogicalToDeviceUnits(Cut));
        var old = f.Region;
        f.Region = new Region(path);
        old?.Dispose();
        f.Invalidate();
    }
}

// A window in our own gold frame instead of the Windows one, with a heading and, for Set up and Uninstall, the seal; sizes are scaled by hand
public class FramedWindow : InkWindow {
    protected readonly int wide, inner, left;
    protected readonly Label title;
    readonly int rule;
    readonly bool stamped;
    // without the seal everything sits this much higher
    protected int Up => stamped ? 0 : U(62);

    protected FramedWindow(string name, string heading, int width, bool seal = true) : base(name, sized: false) {
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        ShowInTaskbar = false;
        wide = U(width);
        left = U(38);
        inner = wide - left * 2;
        stamped = seal;
        rule = U(144) - Up;
        title = Centred(TitleFont.At(21f), Ui.Hot, U(86) - Up, U(44));
        title.Text = heading;
        MouseDown += Grab;
    }

    protected Label Centred(Font f, Color c, int y, int h) {
        var l = new Label {
            Font = f, ForeColor = c, BackColor = Color.Transparent, UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleCenter, Bounds = new(left, y, inner, h)
        };
        l.MouseDown += Grab;
        Controls.Add(l);
        return l;
    }

    protected void AddButtons(AntdUI.Button no, AntdUI.Button go) {
        foreach (var b in new[] { no, go }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0);
            Controls.Add(b);
        }
        no.Size = new(U(130), U(44));
        go.Size = new(U(190), U(44));
    }

    protected void Grab(object o, MouseEventArgs e) => Frameless.Drag(this, e);

    protected override CreateParams CreateParams {
        get {
            var p = base.CreateParams;
            p.ClassStyle |= 0x20000;
            return p;
        }
    }   // a soft shadow

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        Frameless.CutCorners(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        float k = DeviceDpi / 96f;
        AskWindow.Paper(e.Graphics, ClientRectangle, k, Ui.Hot, rule);
        if (stamped)
            AskWindow.Seal(e.Graphics, k, Width / 2f, U(54), "风");
    }
}
