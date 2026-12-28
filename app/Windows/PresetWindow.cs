using System.Globalization;
namespace WwmTool;

public class PresetWindow : Form {
    public PresetWindow(Settings s, Mod m, Func<Task<bool>> reload) {
        var choices = Presets.Read(s, m);
        if (choices.Count == 0)
            throw new Exception(m.Name + " has no presets.");
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Presets of " + m.Name;
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MaximizeBox = MinimizeBox = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        FormBorderStyle = FormBorderStyle.FixedDialog;
        var rows = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            Padding = new(16, 12, 16, 8)
        };
        var info = Ui.Txt(m.On ? "" : "Mod is off", true);
        info.MaximumSize = new(LogicalToDeviceUnits(520), 0);
        info.Margin = new(0, 12, 0, 0);
        foreach (var c in choices) {
            var title = Ui.Txt(c.Title + (c.Key == "" ? "" : "   (" + c.Key + ")"), false, 11f, true);
            title.Margin = new(0, 8, 0, 4);
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new(0), MaximumSize = new(LogicalToDeviceUnits(520), 0) };
            var values = c.Values.OrderBy(v => double.TryParse(v, CultureInfo.InvariantCulture, out var n) ? n : 0).ToArray();
            bool toggle = values.SequenceEqual(new[] { "0", "1" });
            var buttons = new List<(AntdUI.Button button, string value)>();
            void Mark() {
                foreach (var (b, v) in buttons)
                    Ui.Primary(b, Presets.Is(s, c, v));
            }
            foreach (var v in values) {
                var value = v;
                var b = Ui.Btn(toggle ? value == "1" ? "On" : "Off" : value, async (_, _) => {
                    try {
                        Presets.Set(s, c, value);
                        Mark();
                        bool live = await reload();
                        info.Text = live ? "Switched in the game" : Game.Running ? "Saved. Restart the game to see it." : "Saved";
                    } catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
                });
                buttons.Add((b, value));
                bar.Controls.Add(b);
            }
            Mark();
            rows.Controls.Add(title);
            rows.Controls.Add(bar);
        }
        rows.Controls.Add(info);
        Controls.Add(rows);
        ClientSize = new(LogicalToDeviceUnits(560), Math.Min(LogicalToDeviceUnits(96 + 78 * choices.Count), Screen.PrimaryScreen.WorkingArea.Height - 80));
    }
}
