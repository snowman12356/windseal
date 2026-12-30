namespace WwmTool;

// Click it and press a key; Delete leaves it without one
public class KeyField : AntdUI.Button {
    public string Raw { get; private set; }   // the loader's name for the key, "" for none
    public event Action<string> Said;         // why a key wasn't taken, or "" when all is well
    bool waiting;

    public KeyField(string name, string raw) {
        AccessibleName = name;
        Font = new Font("Segoe UI", 10.5f);
        Radius = 3;
        BorderWidth = 1;
        WaveSize = 0;
        DefaultBack = Ui.Card;
        DefaultBorderColor = Ui.Line;
        ForeColor = Ui.Fg;
        Cursor = Cursors.Hand;
        TextAlign = ContentAlignment.MiddleLeft;
        Set(raw);
        Click += (_, _) => {
            waiting = true;
            Text = "Press a key…  (Delete for none)";
            DefaultBorderColor = Ui.Hot;
            Focus();
        };
    }

    void Set(string raw) {
        waiting = false;
        Raw = raw;
        Text = raw == "" ? "None" : KeyNames.Say(raw);
        DefaultBorderColor = Ui.Line;
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        if (waiting)
            Set(Raw);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k) => waiting ? Take(k & Keys.KeyCode) : base.ProcessCmdKey(ref msg, k);

    public bool Take(Keys k) {
        if (k == Keys.Escape)
            Set(Raw);
        else if (k == Keys.Delete)
            Set("");
        else if (KeyNames.Raw(k, true) is not { } raw)
            return true;
        else if (KeyNames.Common(raw)) {
            Said?.Invoke(KeyNames.Say(raw) + " is for playing and typing. Pick another key.");
            return true;
        } else if (k == Keys.F10) {
            Said?.Invoke("F10 already loads your mods again in the game. Pick another key.");
            return true;
        } else
            Set(raw);
        Said?.Invoke("");
        return true;
    }
}
