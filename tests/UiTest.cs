// UI test: opens the real main window on a mission, works through lists, map and layers and saves screenshots in tests\work_ui.
// UiTest.exe <mission.miz> [name of a unit or group to select] [folder: opens every mission in it as well]
// UiTest.exe shot <mission.miz> <unit or group> <file.png>: picture for the README, without the DCS chart (not ours to publish).
// Private members of MainForm are reached by reflection: after renaming one, adjust the names used here.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using MissionViewer;

static class UiTest
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly string dir = AppDomain.CurrentDomain.BaseDirectory; static MainForm form; static int fails;
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }
    static T Get<T>(string name) { return (T)typeof(MainForm).GetField(name, Hidden).GetValue(form); }
    static void Call(string method, params object[] args) { typeof(MainForm).GetMethod(method, Hidden).Invoke(form, args); }
    static void Pump(int ms) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(5); } }
    static MapView Map { get { return Get<MapView>("map"); } }
    static void Settle() { Pump(150); for (int i = 0; i < 600; i++) { IBackground c = Map.Background; if (c == null || (c.Status.Length == 0 && !c.Loading) || c.Status.StartsWith("This")) break; Pump(50); } Pump(250); }
    static void Shot(string name) { Settle(); using (Bitmap b = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(Path.Combine(dir, name + ".png")); } }
    // From the screen: shows round corners, which DrawToBitmap leaves out
    static void ScreenShot(string name) { form.TopMost = true; form.Activate(); Settle(); using (Bitmap b = new Bitmap(form.Width, form.Height)) { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(form.Location, Point.Empty, form.Size); b.Save(Path.Combine(dir, name + ".png")); } form.TopMost = false; }
    static void Choose(string field, int i) { Segments s = Get<Segments>(field); if (s.Active != i) Mouse(s, "OnMouseDown", s.Width * (2 * i + 1) / (2 * (field == "bgMap" ? 4 : field == "bgLevel" ? 3 : 2)), 12, 0); }
    static void Layer(string key, bool on) { MiniToggle t = Get<Dictionary<string, MiniToggle>>("toggles")[key]; if (t.On != on) typeof(Control).GetMethod("OnClick", Hidden).Invoke(t, new object[] { EventArgs.Empty }); }
    static void Mouse(Control c, string what, int x, int y, int delta) { typeof(Control).GetMethod(what, Hidden, null, new Type[] { typeof(MouseEventArgs) }, null).Invoke(c, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, delta) }); }
    static void Open(string f) { Call("OpenMission", f); for (int i = 0; i < 400; i++) { Pump(10); Mission m = Get<Mission>("mission"); if (m != null && m.FilePath == Path.GetFullPath(f) && !form.UseWaitCursor) return; } Check("open " + f, false); }

    // The Support button opens the window; its two buttons lead to the right pages (no browser is started here); Esc closes it.
    static void Support()
    {
        List<string> opened = new List<string>(); SupportDialog.Open = delegate(string u) { opened.Add(u); }; bool shown = false, readable = true; MethodInfo click = typeof(Control).GetMethod("OnClick", Hidden);
        RoundButton button = null; foreach (Control c in Get<Control>("header").Controls) if (c.Text.EndsWith(" Support")) button = (RoundButton)c;
        Check("support button is in the header", button != null && button.Visible); if (button == null) return;
        foreach (Control c in button.Parent.Controls) if (c != button && c.Visible && c.Bounds.IntersectsWith(button.Bounds)) Check("support button covers " + c.Text, false);
        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 400;
        t.Tick += delegate
        {
            t.Stop(); SupportDialog d = null; foreach (Form f in Application.OpenForms) if (f is SupportDialog) d = (SupportDialog)f; if (d == null) return; shown = true;
            foreach (Control c in new List<Control>(Cast(d.Controls))) { if (c is RoundButton) click.Invoke(c, new object[] { EventArgs.Empty }); if (c is Label && TextRenderer.MeasureText(c.Text, c.Font, new Size(c.Width, 0), TextFormatFlags.WordBreak).Height > c.Height) readable = false; }
            using (Bitmap b = new Bitmap(d.Width, d.Height)) { d.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(Path.Combine(dir, "support.png")); }
            typeof(SupportDialog).GetMethod("OnKeyDown", Hidden).Invoke(d, new object[] { new KeyEventArgs(Keys.Escape) });
        };
        t.Start(); click.Invoke(button, new object[] { EventArgs.Empty });
        Check("support window: both links, whole text visible", shown && readable && string.Join(" ", opened.ToArray()) == "https://ko-fi.com/blitzkneisser https://buymeacoffee.com/blitzkneisser");
        Control update = Get<Control>("updateBtn"); int x = button.Left; Size full = form.Size; form.Size = form.MinimumSize; update.Visible = true; Pump(100); Shot("support_update"); Check("update button pushes the support button aside", button.Right <= update.Left && button.Left > 0);
        update.Visible = false; form.Size = full; Pump(100); Check("and back", button.Left == x);
    }
    static List<Control> Cast(Control.ControlCollection l) { List<Control> r = new List<Control>(); foreach (Control c in l) r.Add(c); return r; }

    [STAThread]
    static int Main(string[] a)
    {
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "CheckForUpdates=false\r\n");
        Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Check("no exception in the window: " + e.Exception, false); };
        Application.EnableVisualStyles(); form = new MainForm(null); form.Show();
        if (a[0] == "shot")
        {
            Open(a[1]); Choose("bgMap", 1); Choose("bgLevel", 0); Layer("Detection", false); foreach (string l in new string[] { "Grid", "AirRange" }) Layer(l, true); Settle();
            foreach (Group g in Get<Mission>("mission").Groups) if (g.Name == a[2]) { Call("Pick", g, false, true); break; } Get<Control>("layerPanel").Visible = true; Pump(100); ScreenShot("readme"); File.Copy(Path.Combine(dir, "readme.png"), a[3], true); form.Close(); return 0;
        }
        Shot("1_start"); Support();
        Open(a[0]); Mission m = Get<Mission>("mission"); Shot("2_mission"); Check("title names the file", form.Text.StartsWith(Path.GetFileName(a[0])));

        object pick = null; foreach (Group g in m.Groups) { if (pick == null && (a.Length < 2 ? g.Flyable : g.Name == a[1])) pick = g; if (a.Length > 1) foreach (Unit u in g.Units) if (u.Name == a[1]) pick = u; }
        if (pick == null) pick = m.Groups[0];
        Call("Pick", pick, true, true); Shot("3_unit"); object sel = Get<object>("selected"); Check("unit selected", sel is Unit || sel is Group);
        // a click on the map at the place of the unit selects a unit there
        Unit first = sel as Unit ?? ((Group)sel).Units[0]; MapView v = Map; Call("Pick", null, false, true); double x0 = v.XAt(0), z0 = v.ZAt(0), k = v.MetresPerPixel; int px = (int)((first.Z - z0) / k), py = (int)((x0 - first.X) / k);
        Mouse(v, "OnMouseMove", px, py, 0); Shot("4_tooltip"); Mouse(v, "OnMouseDown", px, py, 0); Mouse(v, "OnMouseUp", px, py, 0); Check("click on the map selects", Get<object>("selected") != null);
        double before = v.ZAt(px); Mouse(v, "OnMouseWheel", px, py, 120); Check("wheel keeps the place under the cursor", Math.Abs(v.ZAt(px) - before) < 0.01 && v.MetresPerPixel < k);

        TabBar tabs = Get<TabBar>("tabs"); tabs.Active = 1; if (m.Triggers.Count > 0) { Trigger best = m.Triggers[0]; foreach (Trigger t in m.Triggers) if (t.Rules.Count + t.Actions.Count > best.Rules.Count + best.Actions.Count) best = t; Call("Pick", best, true, true); } Shot("5_trigger");
        tabs.Active = 2; if (m.Zones.Count > 0) { Zone z = m.Zones[0]; foreach (Zone q in m.Zones) if (m.UsedIn(q).Count > m.UsedIn(z).Count) z = q; Call("Pick", z, true, true); } Shot("6_zone");
        tabs.Active = 3; Call("Pick", null, false, false); Map.FitAll(); foreach (string l in new string[] { "AirRange", "Detection", "Routes", "Grid" }) Layer(l, true); Shot("7_ranges");
        Get<Control>("layerPanel").Visible = true; ScreenShot("7_screen"); Get<Control>("layerPanel").Visible = false;
        foreach (string l in new string[] { "AirRange", "Detection", "Routes", "Grid", "Red" }) Layer(l, false); Layer("Red", true);
        Check("layers are saved", File.ReadAllText(Path.Combine(dir, "settings.ini")).Contains("LayerRed=true"));
        tabs.Active = 4; Segments kind = Get<Segments>("pageKind"); int all = Get<List<KneeboardPage>>("allPages").Count, seen = 0;
        for (int i = 1; i >= 0; i--) { if (kind.Active != i) Mouse(kind, "OnMouseDown", kind.Width * (2 * i + 1) / 4, 12, 0); List<KneeboardPage> q = Get<List<KneeboardPage>>("pages"); seen += q.Count; Shot("k_kind" + i); Check("kneeboards " + (i == 0 ? "mission " : "aircraft ") + q.Count, q.TrueForAll(delegate(KneeboardPage x) { return x.Own == (i == 1); }) && (q.Count == 0 ? !Get<PageView>("page").HasPage : Get<object>("selected") == q[0])); }
        Check("both kinds together are all pages", seen == all);
        List<KneeboardPage> pages = Get<List<KneeboardPage>>("pages"); Shot("k_1"); Check("kneeboard tab: " + pages.Count + " pages", Get<PageView>("page").Visible && !Map.Visible && Get<PageView>("page").HasPage == (pages.Count > 0));
        if (pages.Count > 1) { Call("Turn", 1); Check("next page", Get<object>("selected") == pages[1]); PageView pv = Get<PageView>("page"); Mouse(pv, "OnMouseWheel", pv.Width / 2, 150, 360); Shot("k_2"); Call("Turn", pages.Count); ScreenShot("k_3"); }
        tabs.Active = 0; Check("map is back", Map.Visible && !Get<PageView>("page").Visible && !(Get<object>("selected") is KneeboardPage));
        Call("Pick", pick, true, true); string[] maps = { "dcs", "osm", "topo", "sat" };
        for (int i = 0; i < 4; i++) if (i == 0 || Environment.GetEnvironmentVariable("ONLINE") == "1") { Choose("bgMap", i); Choose("bgMode", i % 2); Choose("bgLevel", 0); Shot("bg_" + maps[i] + "_near"); Map.FitAll(); Shot("bg_" + maps[i] + "_far"); Call("Pick", pick, true, true); if (i > 0) Check(maps[i] + " loaded: " + Map.Background.Status, Map.Background.Status.Length == 0); }
        Choose("bgMap", 0); Choose("bgMode", 1); Choose("bgLevel", 1); Map.FitAll(); Shot("bg_light_muted"); Get<Control>("layerPanel").Visible = true; ScreenShot("bg_panel"); Get<Control>("layerPanel").Visible = false; Choose("bgLevel", 2); Shot("bg_light_off"); Choose("bgMode", 0); Choose("bgLevel", 1); Shot("bg_dark_muted"); Choose("bgLevel", 0);
        Check("background choice is saved", File.ReadAllText(Path.Combine(dir, "settings.ini")).Contains("BackgroundLevel=full"));
        Get<TextBox>("search").Text = "zzz_nothing"; Pump(50); Get<TextBox>("search").Text = ""; tabs.Active = 0;
        form.WindowState = FormWindowState.Maximized; Pump(300); Rectangle wa = Screen.FromControl(form).WorkingArea; Check("maximised window leaves the taskbar free: " + form.Bounds, form.Bounds == wa); Shot("8_max"); form.WindowState = FormWindowState.Normal; Pump(200);
        Entry lua = m.Entries.Find(delegate(Entry e) { return e.Path.EndsWith(".lua"); });
        if (lua != null) using (ContentDialog d = ContentDialog.For(m, lua)) { d.StartPosition = FormStartPosition.CenterScreen; d.Show(form); Pump(300); using (Bitmap b = new Bitmap(d.Width, d.Height)) { d.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(Path.Combine(dir, "9_script.png")); } }
        Call("Reload_"); Pump(1500); Check("reload", !form.UseWaitCursor);
        if (a.Length > 2)
        {
            int n = 0; foreach (string f in Directory.GetFiles(a[2], "*.miz", SearchOption.AllDirectories)) { Open(f); n++; Mission q = Get<Mission>("mission"); for (int i = 0; i < 5; i++) { tabs.Active = i; Pump(15); } tabs.Active = 0; if (q.Groups.Count > 0) { Call("Pick", q.Groups[q.Groups.Count / 2], true, true); Pump(15); } }
            Console.WriteLine("opened " + n + " missions, memory " + (System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 >> 20) + " MB");
        }
        form.Close(); Console.WriteLine(fails == 0 ? "all passed" : fails + " FAILED"); return fails == 0 ? 0 : 1;
    }
}
