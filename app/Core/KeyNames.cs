namespace WwmTool;

// Between a key you press and the loader's name for it, such as "alt no_ctrl no_shift VK_F6"
public static class KeyNames {
    static readonly Dictionary<Keys, string> Names = new() {
        [Keys.Back] = "VK_BACK", [Keys.Tab] = "VK_TAB", [Keys.Return] = "VK_RETURN", [Keys.Pause] = "VK_PAUSE", [Keys.Capital] = "VK_CAPITAL",
        [Keys.Space] = "VK_SPACE", [Keys.PageUp] = "VK_PRIOR", [Keys.PageDown] = "VK_NEXT", [Keys.End] = "VK_END", [Keys.Home] = "VK_HOME",
        [Keys.Left] = "VK_LEFT", [Keys.Up] = "VK_UP", [Keys.Right] = "VK_RIGHT", [Keys.Down] = "VK_DOWN", [Keys.Insert] = "VK_INSERT",
        [Keys.Delete] = "VK_DELETE", [Keys.Scroll] = "VK_SCROLL", [Keys.NumLock] = "VK_NUMLOCK",
        [Keys.Multiply] = "VK_MULTIPLY", [Keys.Add] = "VK_ADD", [Keys.Subtract] = "VK_SUBTRACT", [Keys.Decimal] = "VK_DECIMAL", [Keys.Divide] = "VK_DIVIDE",
        [Keys.ControlKey] = "VK_CONTROL", [Keys.ShiftKey] = "VK_SHIFT", [Keys.Menu] = "VK_MENU",
        [Keys.Oem1] = "VK_OEM_1", [Keys.Oemplus] = "VK_OEM_PLUS", [Keys.Oemcomma] = "VK_OEM_COMMA", [Keys.OemMinus] = "VK_OEM_MINUS",
        [Keys.OemPeriod] = "VK_OEM_PERIOD", [Keys.Oem2] = "VK_OEM_2", [Keys.Oem3] = "VK_OEM_3", [Keys.Oem4] = "VK_OEM_4", [Keys.Oem5] = "VK_OEM_5",
        [Keys.Oem6] = "VK_OEM_6", [Keys.Oem7] = "VK_OEM_7", [Keys.Oem102] = "VK_OEM_102"
    };

    // what those names are called on the keyboard
    public static readonly Dictionary<string, string> Shown = new(StringComparer.OrdinalIgnoreCase) {
        ["VK_MENU"] = "Alt", ["VK_CONTROL"] = "Ctrl", ["VK_SHIFT"] = "Shift", ["VK_BACK"] = "Backspace", ["VK_TAB"] = "Tab", ["VK_RETURN"] = "Enter",
        ["VK_PAUSE"] = "Pause", ["VK_CAPITAL"] = "Caps Lock", ["VK_SPACE"] = "Space", ["VK_PRIOR"] = "Page Up", ["VK_NEXT"] = "Page Down", ["VK_END"] = "End",
        ["VK_HOME"] = "Home", ["VK_LEFT"] = "Left", ["VK_UP"] = "Up", ["VK_RIGHT"] = "Right", ["VK_DOWN"] = "Down", ["VK_INSERT"] = "Insert",
        ["VK_DELETE"] = "Delete", ["VK_SCROLL"] = "Scroll Lock", ["VK_NUMLOCK"] = "Num Lock",
        ["VK_MULTIPLY"] = "Num *", ["VK_ADD"] = "Num +", ["VK_SUBTRACT"] = "Num -", ["VK_DECIMAL"] = "Num .", ["VK_DIVIDE"] = "Num /", ["VK_OEM_1"] = ";",
        ["VK_OEM_PLUS"] = "=", ["VK_OEM_COMMA"] = ",", ["VK_OEM_MINUS"] = "-", ["VK_OEM_PERIOD"] = ".", ["VK_OEM_2"] = "/", ["VK_OEM_3"] = "`",
        ["VK_OEM_4"] = "[", ["VK_OEM_5"] = "\\", ["VK_OEM_6"] = "]", ["VK_OEM_7"] = "'"
    };

    static KeyNames() {
        for (int i = 0; i < 10; i++) {
            Names[Keys.NumPad0 + i] = "VK_NUMPAD" + i;
            Shown["VK_NUMPAD" + i] = "Num " + i;
        }
        for (int i = 1; i <= 24; i++)
            Names[Keys.F1 + i - 1] = "VK_F" + i;
        for (var k = Keys.D0; k <= Keys.D9; k++)
            Names[k] = ((char)k).ToString();
        for (var k = Keys.A; k <= Keys.Z; k++)
            Names[k] = ((char)k).ToString();
    }

    // what it's called on the keyboard; "" for none
    public static string Say(string raw) => raw == "" ? "" : Mods.Nice(raw);

    public static Keys Code(string raw) => Names.FirstOrDefault(x => x.Value.Equals(raw, StringComparison.OrdinalIgnoreCase)).Key;

    // the loader watches the overlay's keys while the game is in front, and tells them to any program that knows how to ask. So never one that
    // people type words or numbers with. The same ones as in the loader's hunt.cpp
    public static bool ForOverlay(string raw) => Code(raw) is >= Keys.F1 and <= Keys.F24 or >= Keys.PageUp and <= Keys.Down or Keys.Insert or Keys.Delete or Keys.Pause or Keys.Capital
        or Keys.Scroll or Keys.NumLock or Keys.Tab or Keys.ShiftKey or Keys.ControlKey or Keys.Menu;

    // null when the loader has no name for it. loose = the old one didn't care about Ctrl, Alt and Shift, so a plain new one doesn't either
    public static string Raw(Keys pressed, bool loose = false) {
        if (!Names.TryGetValue(pressed & Keys.KeyCode, out var n))
            return null;
        if (n is "VK_MENU" or "VK_CONTROL" or "VK_SHIFT")
            return n;
        var held = new[] { ("ctrl", Keys.Control), ("alt", Keys.Alt), ("shift", Keys.Shift) }.Select(x => (x.Item1, on: (pressed & x.Item2) != 0)).ToList();
        if (held.All(x => !x.on))
            return loose ? n : "no_modifiers " + n;
        return string.Join(" ", held.Where(x => x.on).Select(x => x.Item1).Concat(held.Where(x => !x.on).Select(x => "no_" + x.Item1))) + " " + n;
    }

    // keys a game is likely to use itself
    public static bool Common(string raw) {
        var p = raw.Split(' ');
        return p.All(x => x.StartsWith("no_") || x == p[^1])
            && (p[^1].Length == 1
            || p[^1] is "VK_SPACE" or "VK_RETURN" or "VK_TAB" or "VK_SHIFT" or "VK_CONTROL" or "VK_MENU" or "VK_UP" or "VK_DOWN" or "VK_LEFT" or "VK_RIGHT");
    }
}
