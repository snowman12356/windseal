using System.Runtime.CompilerServices;
namespace WwmTool;

// A piece of the window that does one thing. It reaches the others by name, and the window for what they all need
public abstract class Part {
    protected readonly MainForm main;
    protected Part(MainForm m) => main = m;

    protected PlayPage Play => main.Play;
    protected ModsPage ModList => main.ModList;
    protected LibraryPage Lib => main.Lib;
    protected MakePage Make => main.Make;
    protected FindStep Find => main.Find;
    protected ChangeStep Change => main.Change;
    protected FinishStep Finish => main.Finish;
    protected LiveGame Live => main.Live;
    protected Previews Previews => main.Previews;

    protected Settings s => main.s;
    protected Hunter hunter => main.hunter;
    protected ToolTip tip => main.tip;
    protected List<Mod> mods { get => main.mods; set => main.mods = value; }

    protected void Say(string t) => main.Say(t);
    protected void Warn(string t) => main.Warn(t);
    protected void Bad(Exception e) => main.Bad(e);
    protected bool Ask(string q) => main.Ask(q);
    protected static string[] AskFor(IWin32Window o, string title, string ok, params (string label, string val, string[] pick)[] q) => MainForm.AskFor(o, title, ok, q);
    protected bool NameThing(string id) => main.NameThing(id);

    protected void Try(Action a, [CallerArgumentExpression(nameof(a))] string what = null) => main.Try(a, what);
    protected void TryAsync(Func<Task> a, [CallerArgumentExpression(nameof(a))] string what = null) => main.TryAsync(a, what);
    protected Task Work(Action a) => main.Work(a);
    protected Task Quick(Action a) => main.Quick(a);   // the window goes on taking clicks
    protected Task Behind(Action a) => main.Behind(a);
    protected static Task Now(Action a) => MainForm.Now(a);

    protected void Go(string page) => main.Go(page);
    protected bool On(string page) => main.On(page);
    protected void Tick() => main.Tick();
    protected Task<bool> Reload() => main.Reload();
    protected Task<bool> Tell() => main.Tell();
    protected int LogicalToDeviceUnits(int n) => main.LogicalToDeviceUnits(n);
    protected Size LogicalToDeviceUnits(Size n) => main.LogicalToDeviceUnits(n);
    protected int DeviceDpi => main.DeviceDpi;
}

// One page of the menu
public abstract class Page : Part {
    protected Page(MainForm m) : base(m) { }
    public abstract Control View();         // called once, while the window is made
    public abstract void Open();            // each time the page is turned to
    public virtual void Look() { }          // every so often while it's open
    public virtual bool Key(Keys key) => false;

    // the name of the page, with its search box on the right
    protected TableLayoutPanel TitleBar(PartName name, TextBox find) {
        int U(int n) => LogicalToDeviceUnits(n);
        var title = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Height = U(40), Margin = new(0) };
        title.ColumnStyles.Add(new(SizeType.Percent, 100));
        title.ColumnStyles.Add(new(SizeType.Absolute, U(230)));
        title.RowStyles.Add(new(SizeType.Percent, 100));
        find.BackColor = Ui.Card;
        find.ForeColor = Ui.Fg;
        find.BorderStyle = BorderStyle.FixedSingle;
        find.Font = new Font("Segoe UI", 11f);
        find.PlaceholderText = "Search";
        find.Width = U(220);
        find.Margin = new(U(10), U(6), 0, 0);
        title.Controls.Add(name, 0, 0);
        title.Controls.Add(find, 1, 0);
        return title;
    }
}
