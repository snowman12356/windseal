namespace WwmTool;

public static partial class Drive {
    // lines the tool wrote under its old name are still recognised and taken out
    static void Run_name() {
        T("old order lines are still understood",
        Order.Strip("[TextureOverride_a]\nhash = 1\n; load order, set by WWM Mod Tool (was 3)\nmatch_priority = 2003\nps-t0 = x") == "[TextureOverride_a]\nhash = 1\nmatch_priority = 3\nps-t0 = x");
        T("and new ones",
        Order.Strip("a\n; load order, set by Windseal\nmatch_priority = 2000\nb") == "a\nb");
    }
}
