// Main window: header, list on the left, map in the middle, details on the right; start page while no mission is open.
// Mission.cs reads the file, Details.cs decides what is shown about an object, MapView.cs draws, this file connects them.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MissionViewer
{
    public class MainForm : FramedForm
    {
        const int Gap = 10, Top_ = 86; const string AppName = "DCS Mission Viewer";
        readonly string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        readonly Settings settings;
        readonly List<Layer> layers = Layer.All(); readonly Dictionary<string, MiniToggle> toggles = new Dictionary<string, MiniToggle>();
        Mission mission; Details details; object selected; int loadNo; bool stopped; string dcs = "";
        Manifest appUpdate;

        readonly Header header = new Header();
        readonly RoundButton openBtn = new RoundButton("Open...", true), reloadBtn = new RoundButton("Reload", false), updateBtn = new RoundButton("Update", true);
        readonly MiniToggle autoCheck = new MiniToggle("Check for updates on start");
        readonly RoundPanel left = new RoundPanel(), middle = new RoundPanel(), right = new RoundPanel(), searchPanel = new RoundPanel(), layerPanel = new RoundPanel(), start = new RoundPanel();
        readonly TabBar tabs = new TabBar("Units", "Triggers", "Zones", "Mission", "Kneeboards"); readonly TextBox search = new TextBox(); readonly ItemList list = new ItemList();
        readonly MapView map = new MapView(); readonly DetailPanel detail = new DetailPanel();
        readonly RoundButton layerBtn = new RoundButton("Layers", false), fitBtn = new RoundButton("Fit", false), inBtn = new RoundButton("+", false), outBtn = new RoundButton("−", false);
        readonly Segments bgMap = new Segments("DCS", "OSM", "Topo", "Satellite"), bgLevel = new Segments("Full", "Muted", "Off"), bgMode = new Segments("Dark", "Light");
        readonly ItemList recent = new ItemList(); readonly Label startText = new Label(); readonly RoundButton startOpen = new RoundButton("Open a mission...", true), assoc = new RoundButton("", false), linkBtn = new RoundButton("", false);
        readonly PageView page = new PageView(); readonly RoundButton prevBtn = new RoundButton("‹", false), nextBtn = new RoundButton("›", false), pageFit = new RoundButton("Fit", false), pageSave = new RoundButton("Save as...", false); 
        readonly Segments pageKind = new Segments("Mission", "Aircraft"); List<KneeboardPage> allPages = new List<KneeboardPage>(), pages = new List<KneeboardPage>();     // pages: those of the chosen kind
        int leftW, rightW, grab;                               // widths of the side panels, grab: which gap is being dragged (1, 2)

        public MainForm(string file)
        {
            Text = AppName; ClientSize = new Size(1360, 840); MinimumSize = new Size(900, 560); StartPosition = FormStartPosition.CenterScreen; AllowDrop = true; KeyPreview = true;
            settings = new Settings(Path.Combine(baseDir, "settings.ini")); Log.FilePath = Path.Combine(baseDir, "update.log");
            leftW = Number("LeftWidth", 350, 330, 700); rightW = Number("RightWidth", 370, 260, 800);
            RestoreWindow();
            dcs = settings.Get("DcsPath", ""); if (!DcsLocator.IsDcs(dcs)) dcs = DcsLocator.Find() ?? "";

            BuildHeader(); BuildLeft(); BuildMiddle(); BuildRight(); BuildStart();
            Controls.AddRange(new Control[] { start, left, middle, right, header });
            DragEnter += delegate(object s, DragEventArgs e) { e.Effect = Dropped(e) != null ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate(object s, DragEventArgs e) { string f = Dropped(e); if (f != null) BeginInvoke((Action)delegate { OpenMission(f); }); };
            SelfUpdate.CleanupOld(Application.ExecutablePath);
            ShowMission(null); Arrange();
            if (!string.IsNullOrEmpty(file)) Shown += delegate { OpenMission(file); };
        }

        int Number(string key, int def, int min, int max) { int v; return int.TryParse(settings.Get(key, ""), out v) ? Math.Max(min, Math.Min(max, v)) : def; }
        static string Dropped(DragEventArgs e) { string[] f = e.Data.GetData(DataFormats.FileDrop) as string[]; return f != null && f.Length > 0 && File.Exists(f[0]) ? f[0] : null; }

        // ---- building the window

        void BuildHeader()
        {
            header.Radius = CornerRadius; header.Size = new Size(ClientSize.Width - 2, 74); header.Dock = DockStyle.Top; int w = header.Width; AnchorStyles tr = AnchorStyles.Top | AnchorStyles.Right;
            CaptionButton min = new CaptionButton("min"), max = new CaptionButton("max"), close = new CaptionButton("close");
            close.Location = new Point(w - 46, 10); max.Location = new Point(w - 82, 10); min.Location = new Point(w - 118, 10);
            min.Click += delegate { WindowState = FormWindowState.Minimized; }; max.Click += delegate { ToggleMax(); }; close.Click += delegate { Close(); }; header.DoubleClicked += delegate { ToggleMax(); };
            autoCheck.BackColor = Theme.Panel; autoCheck.On = settings.GetBool("CheckForUpdates", true); autoCheck.Location = new Point(w - autoCheck.Width - 14, 44);
            autoCheck.Changed += delegate { settings.Set("CheckForUpdates", autoCheck.On ? "true" : "false"); SaveSettings(); };
            reloadBtn.Bounds = new Rectangle(w - 218, 11, 84, 28); openBtn.Bounds = new Rectangle(w - 312, 11, 88, 28); updateBtn.Bounds = new Rectangle(w - 470, 11, 150, 28); updateBtn.Visible = false;
            foreach (RoundButton b in new RoundButton[] { openBtn, reloadBtn, updateBtn }) { b.Font = new Font("Segoe UI", 9f, b.Primary ? FontStyle.Bold : FontStyle.Regular); b.BackColor = Theme.Panel; }
            openBtn.Click += delegate { AskFile(); }; reloadBtn.Click += delegate { Reload_(); }; updateBtn.Click += delegate { InstallAppUpdate(); };
            linkBtn.Font = new Font("Segoe UI", 8.5f); linkBtn.BackColor = Theme.Panel; linkBtn.Bounds = new Rectangle(autoCheck.Left - 158, 45, 146, 22); linkBtn.Click += delegate { LinkFiles(); };
            foreach (Control c in new Control[] { close, max, min, autoCheck, linkBtn, reloadBtn, openBtn, updateBtn }) { c.Anchor = tr; header.Controls.Add(c); }
            RoundButton supportBtn = SupportDialog.HeaderButton(this); header.Controls.Add(supportBtn); SupportDialog.Place(supportBtn, updateBtn, -312);
        }

        void BuildLeft()
        {
            left.Padding = new Padding(4, 8, 4, 8);
            searchPanel.Fill = Theme.Field; searchPanel.Radius = 15; searchPanel.Padding = new Padding(12, 7, 12, 4); search.BorderStyle = BorderStyle.None; search.BackColor = Theme.Field; search.ForeColor = Theme.Text; search.Font = new Font("Segoe UI", 9f); search.Dock = DockStyle.Fill;
            searchPanel.Controls.Add(search); Theme.Cue(search, "Search name, type, country...");
            search.TextChanged += delegate { FillList(); }; tabs.Changed += delegate { FillList(); ShowPages(); };
            search.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { search.Text = ""; e.SuppressKeyPress = true; } else if (e.KeyCode == Keys.Down) { list.Focus(); e.SuppressKeyPress = true; } };
            list.Picked += delegate { Pick(list.Selected, false, false); }; list.Opened += delegate { if (list.Selected is Entry) Follow(list.Selected); else Pick(list.Selected, true, false); };
            pageKind.Visible = false; pageKind.Changed += delegate { ChoosePages(pageKind.Active); FillList(); ShowPages(); }; left.Controls.AddRange(new Control[] { searchPanel, tabs, pageKind, list });
        }

        void BuildMiddle()
        {
            middle.Padding = new Padding(1); middle.Fill = Theme.Field; foreach (Layer l in layers) l.On = settings.GetBool("Layer" + l.Key, l.On); map.SetLayers(layers);
            map.Picked += delegate(object o) { Pick(o, false, true); }; middle.Controls.Add(map);
            layerPanel.Visible = settings.GetBool("LayersOpen", false); layerPanel.Fill = Theme.Panel;
            AddChoice("BACKGROUND MAP", 12, bgMap, MapIds, "BackgroundMap"); AddChoice(null, 62, bgLevel, Levels, "BackgroundLevel"); AddChoice("MAP MODE", 98, bgMode, Modes, "MapMode"); ApplyBackground();
            int[] y = { 156, 156 }; string group = null; int col = 0;
            foreach (Layer l in layers)
            {
                if (l.Group != group)
                {
                    group = l.Group; col = group == "MAP" || group == "SIDES" || group == "MISSION" ? 0 : 1; if (y[col] > 156) y[col] += 6;
                    Label h = new Label(); h.Text = group; h.AutoSize = true; h.ForeColor = Theme.Orange; h.BackColor = Theme.Panel; h.Font = new Font("Segoe UI Semibold", 7.5f); h.Location = new Point(12 + col * 142, y[col]); layerPanel.Controls.Add(h); y[col] += 18;
                }
                MiniToggle t = new MiniToggle(l.Name); t.BackColor = Theme.Panel; t.On = l.On; t.Location = new Point(12 + col * 142, y[col]); y[col] += 22; Layer layer = l; toggles[l.Key] = t; layerPanel.Controls.Add(t);
                t.Changed += delegate { layer.On = t.On; settings.Set("Layer" + layer.Key, t.On ? "true" : "false"); SaveSettings(); map.Invalidate(); };
            }
            RoundButton folder = new RoundButton("DCS folder...", false); folder.Font = new Font("Segoe UI", 8.5f); folder.Bounds = new Rectangle(154, y[1] + 8, 128, 26); folder.Click += delegate { AskDcs(); }; layerPanel.Controls.Add(folder);
            layerPanel.Size = new Size(296, Math.Max(y[0], y[1] + 38) + 10);
            foreach (RoundButton b in new RoundButton[] { layerBtn, fitBtn, inBtn, outBtn }) { b.Font = new Font("Segoe UI", 9f); Theme.Clip(b, 12); }
            Theme.Clip(layerPanel, 12);
            layerBtn.Click += delegate { layerPanel.Visible = !layerPanel.Visible; settings.Set("LayersOpen", layerPanel.Visible ? "true" : "false"); SaveSettings(); };
            fitBtn.Click += delegate { map.FitAll(); }; inBtn.Click += delegate { map.Zoom(0.6, new Point(map.Width / 2, map.Height / 2)); }; outBtn.Click += delegate { map.Zoom(1 / 0.6, new Point(map.Width / 2, map.Height / 2)); };
            page.Visible = false; middle.Controls.Add(page); foreach (RoundButton b in new RoundButton[] { prevBtn, nextBtn, pageFit, pageSave }) { b.Font = new Font("Segoe UI", 9f); Theme.Clip(b, 12); }
            prevBtn.Click += delegate { Turn(-1); }; nextBtn.Click += delegate { Turn(1); }; pageFit.Click += delegate { page.Fit(); }; pageSave.Click += delegate { SavePage(); }; page.Controls.AddRange(new Control[] { prevBtn, nextBtn, pageFit, pageSave });
            map.Controls.AddRange(new Control[] { layerBtn, fitBtn, inBtn, outBtn, layerPanel });
        }

        static readonly string[] MapIds = { "dcs", "osm", "topo", "sat" }, Levels = { "full", "muted", "off" }, Modes = { "dark", "light" };
        void AddChoice(string title, int y, Segments s, string[] values, string key)
        {
            if (title != null) { Label h = new Label(); h.Text = title; h.AutoSize = true; h.ForeColor = Theme.Orange; h.BackColor = Theme.Panel; h.Font = new Font("Segoe UI Semibold", 7.5f); h.Location = new Point(12, y); layerPanel.Controls.Add(h); y += 20; }
            s.Bounds = new Rectangle(12, y, 272, 26); s.Active = Math.Max(0, Array.IndexOf(values, settings.Get(key, values[0]))); layerPanel.Controls.Add(s);
            s.Changed += delegate { settings.Set(key, values[s.Active]); SaveSettings(); ApplyBackground(); if (s == bgMap && mission != null) LoadBackground(); };
        }
        void ApplyBackground() { map.Level = Levels[bgLevel.Active]; map.Light = bgMode.Active == 1; map.Invalidate(); }

        void BuildRight()
        {
            right.Padding = new Padding(4, 8, 4, 8); detail.Dock = DockStyle.Fill; right.Controls.Add(detail);
            foreach (string s in settings.Get("Sections", "").Split('|')) { int i = s.LastIndexOf(':'); if (i > 0) detail.Closed[s.Substring(0, i)] = s.EndsWith("closed"); }
            detail.FoldChanged += delegate
            {
                List<string> l = new List<string>(); foreach (KeyValuePair<string, bool> kv in detail.Closed) if (kv.Key.IndexOf('|') < 0) l.Add(kv.Key + ":" + (kv.Value ? "closed" : "open"));
                settings.Set("Sections", string.Join("|", l.ToArray())); SaveSettings();
            };
            detail.LinkClicked += Follow; detail.Copied += delegate(string s) { map.Notice = "Copied: " + (s.Length > 40 ? s.Substring(0, 40) + "..." : s); map.Invalidate(); };
        }

        void BuildStart()
        {
            start.Padding = new Padding(1); startText.AutoSize = false; startText.TextAlign = ContentAlignment.MiddleCenter; startText.BackColor = Theme.Panel; startText.ForeColor = Theme.Text; startText.UseMnemonic = false;
            startOpen.Click += delegate { AskFile(); }; assoc.Click += delegate { LinkFiles(); }; recent.Empty = "Missions you open are listed here.";
            recent.Picked += delegate { string f = recent.Selected as string; if (f != null) BeginInvoke((Action)delegate { OpenMission(f); }); };
            start.Controls.AddRange(new Control[] { startText, startOpen, assoc, recent });
        }

        void Arrange()
        {
            if (header.Width == 0 || WindowState == FormWindowState.Minimized) return; int w = ClientSize.Width, h = ClientSize.Height - Top_ - 14; if (h < 100) return;
            int l = Math.Min(leftW, w / 3), r = Math.Min(rightW, w * 2 / 5);
            start.Bounds = new Rectangle(14, Top_, w - 28, h);
            left.Bounds = new Rectangle(14, Top_, l, h); right.Bounds = new Rectangle(w - 14 - r, Top_, r, h); middle.Bounds = new Rectangle(14 + l + Gap, Top_, w - 28 - l - r - 2 * Gap, h);
            searchPanel.Bounds = new Rectangle(8, 8, l - 16, 30); tabs.Bounds = new Rectangle(6, 42, l - 12, 30); int top = tabs.Active == 4 ? 114 : 76; pageKind.Bounds = new Rectangle(10, 80, l - 20, 26); list.Bounds = new Rectangle(4, top, l - 8, h - top - 8);
            map.Bounds = new Rectangle(4, 4, middle.Width - 8, h - 8); int x = map.Width - 10;
            layerBtn.Bounds = new Rectangle(x - 80, 10, 80, 28); fitBtn.Bounds = new Rectangle(x - 80 - 60, 10, 54, 28); outBtn.Bounds = new Rectangle(x - 140 - 40, 10, 34, 28); inBtn.Bounds = new Rectangle(x - 180 - 40, 10, 34, 28);
            page.Bounds = map.Bounds; pageSave.Bounds = new Rectangle(x - 90, 10, 90, 28); pageFit.Bounds = new Rectangle(x - 150, 10, 54, 28); prevBtn.Bounds = new Rectangle(10, 10, 40, 28); nextBtn.Bounds = new Rectangle(56, 10, 40, 28);
            layerPanel.Location = new Point(x - layerPanel.Width, 44);
            int cw = Math.Min(640, start.Width - 60), cx = (start.Width - cw) / 2; startText.Bounds = new Rectangle(cx, 34, cw, 50); startOpen.Bounds = new Rectangle(cx + cw / 2 - 90, 92, 180, 40);
            assoc.Bounds = new Rectangle(cx + cw / 2 - 130, start.Height - 50, 260, 32); recent.Bounds = new Rectangle(cx, 156, cw, Math.Max(40, start.Height - 156 - 66));
            header.SubRight = linkBtn.Left - 10;
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (header != null && start.Parent != null) { header.Radius = WindowState == FormWindowState.Maximized ? 0 : CornerRadius; Arrange(); } }
        void ToggleMax() { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }

        // the gaps between the panels can be dragged
        int GapAt(Point p) { return mission == null || p.Y < Top_ ? 0 : p.X >= left.Right && p.X < middle.Left ? 1 : p.X >= middle.Right && p.X < right.Left ? 2 : 0; }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) grab = GapAt(e.Location); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); Cursor = grab != 0 || GapAt(e.Location) != 0 ? Cursors.VSplit : Cursors.Default; if (grab == 0) return;
            if (grab == 1) leftW = Math.Max(330, Math.Min(700, e.X - 14 - Gap / 2)); else rightW = Math.Max(260, Math.Min(800, ClientSize.Width - 14 - e.X - Gap / 2)); Arrange(); Update();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (grab != 0) { grab = 0; settings.Set("LeftWidth", leftW.ToString()); settings.Set("RightWidth", rightW.ToString()); SaveSettings(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Cursor = Cursors.Default; }

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (k == (Keys.Control | Keys.O)) { AskFile(); return true; }
            if (k == Keys.F5 || k == (Keys.Control | Keys.R)) { Reload_(); return true; }
            if (k == (Keys.Control | Keys.F) && mission != null) { search.Focus(); search.SelectAll(); return true; }
            if ((k == Keys.Left || k == Keys.Right || k == Keys.PageUp || k == Keys.PageDown) && page.Visible && !search.Focused) { Turn(k == Keys.Left || k == Keys.PageUp ? -1 : 1); return true; }
            if (k == Keys.Escape && mission != null && !search.Focused) { Pick(null, false, true); return true; }
            return base.ProcessCmdKey(ref msg, k);
        }

        void SaveSettings() { try { settings.Save(); } catch (Exception e) { Log.Write("settings: " + e.Message); } }

        void RestoreWindow()
        {
            string[] p = settings.Get("Window", "").Split(','); int[] v = new int[4]; if (p.Length < 4) return; for (int i = 0; i < 4; i++) if (!int.TryParse(p[i], out v[i])) return;
            Rectangle r = new Rectangle(v[0], v[1], Math.Max(MinimumSize.Width, v[2]), Math.Max(MinimumSize.Height, v[3])); bool visible = false;
            foreach (Screen s in Screen.AllScreens) { Rectangle c = Rectangle.Intersect(s.WorkingArea, new Rectangle(r.X, r.Y, r.Width, 60)); if (c.Width > 200 && c.Height > 40) visible = true; }
            if (!visible) return; StartPosition = FormStartPosition.Manual; Bounds = r; if (p.Length > 4 && p[4] == "max") Shown += delegate { WindowState = FormWindowState.Maximized; };
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e); if (e.Cancel) return; stopped = true; Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            settings.Set("Window", r.X + "," + r.Y + "," + r.Width + "," + r.Height + (WindowState == FormWindowState.Maximized ? ",max" : "")); SaveSettings(); map.Background = null;
        }

        // ---- opening a mission

        void AskFile()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Open a DCS mission"; d.Filter = "DCS missions (*.miz)|*.miz|All files (*.*)|*.*";
                string dir = mission != null ? Path.GetDirectoryName(mission.FilePath) : settings.Get("LastFolder", "");
                if (!Directory.Exists(dir)) foreach (string n in new string[] { "DCS", "DCS.openbeta" }) { dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", n, "Missions"); if (Directory.Exists(dir)) break; }
                if (Directory.Exists(dir)) d.InitialDirectory = dir; if (d.ShowDialog(this) == DialogResult.OK) OpenMission(d.FileName);
            }
        }
        void Reload_() { if (mission != null) OpenMission(mission.FilePath); }

        void OpenMission(string path)
        {
            int no = ++loadNo; header.Sub = "Opening " + Path.GetFileName(path) + "..."; if (mission == null) startText.Text = header.Sub; UseWaitCursor = true;
            Background(delegate
            {
                Mission m = null; string error = null;
                try { m = Mission.Load(Path.GetFullPath(path)); }
                catch (Exception e) { error = e is FileNotFoundException || e is DirectoryNotFoundException ? "The file does not exist any more." : e.Message; Log.Write("open failed: " + e.GetType().Name + ": " + e.Message); }
                Ui(delegate
                {
                    if (no != loadNo) return; UseWaitCursor = false;
                    if (m == null) { Titles(); FillRecent(); MessageBox.Show(this, "The mission could not be opened:\n" + path + "\n\n" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    Remember(m.FilePath); ShowMission(m);
                });
            });
        }

        void ShowMission(Mission m)
        {
            bool same = m != null && mission != null && string.Equals(m.FilePath, mission.FilePath, StringComparison.OrdinalIgnoreCase); string theatre = mission == null ? null : mission.Theatre;
            mission = m; details = m == null ? null : new Details(m); selected = null; reloadBtn.Enabled = m != null;
            start.Visible = m == null; left.Visible = middle.Visible = right.Visible = m != null; Titles(); Arrange();
            if (m == null) { FillRecent(); return; } allPages = Kneeboards.Find(m, Kneeboards.OwnFolder(m.FilePath)); ChoosePages(same ? pageKind.Active : allPages.Count > 0 && allPages[0].Own ? 1 : 0);
            if (!same || theatre != m.Theatre) { map.Mission = m; LoadBackground(); } else map.Replace(m);
            if (!same) search.Text = ""; FillList(); Pick(null, false, false); ShowPages();
        }

        void Titles()
        {
            startText.Text = "Open a DCS mission (.miz), or drop the file here. The viewer only reads it and never changes it."; ShowLink();
            Text = mission == null ? AppName : Path.GetFileName(mission.FilePath) + " - " + AppName;
            if (mission == null) { header.Sub = "v" + AppInfo.Version + "  ·  Look into DCS World missions: units, triggers, zones"; return; }
            int units = 0; foreach (Group g in mission.Groups) units += g.Units.Count;
            header.Sub = "v" + AppInfo.Version + "  ·  " + Path.GetFileName(mission.FilePath) + "  ·  " + mission.Theatre + "  ·  " + Details.N(units) + " units, " + mission.Triggers.Count + " triggers, " + mission.Zones.Count + " zones";
        }

        void LoadBackground()
        {
            Action redraw = delegate { Ui(delegate { map.Invalidate(); }); }; string cache = Path.Combine(baseDir, "cache"); OnlineSource online = OnlineSource.Find(MapIds[bgMap.Active]);
            if (online != null)
            {
                map.Notice = mission.Projection == null ? "This map is not known: no background" : ""; map.Background = mission.Projection == null ? null : new OnlineMap(online, mission.Projection, cache, redraw); return;
            }
            string t = Charts.FindTerrain(dcs, mission.Theatre);
            map.Notice = t != null ? "" : dcs.Length == 0 ? "DCS not found: pick its folder or another map in Layers" : "This map is not installed: pick another one in Layers";
            map.Background = t == null ? null : new Charts(t, cache, redraw);
        }
        void AskDcs()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Folder of DCS World (it contains Mods\\terrains). The charts of the maps are read from there."; d.SelectedPath = dcs; if (d.ShowDialog(this) != DialogResult.OK) return;
                if (!DcsLocator.IsDcs(d.SelectedPath)) { MessageBox.Show(this, "This is not the folder of DCS World: Mods\\terrains is missing.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                dcs = d.SelectedPath; settings.Set("DcsPath", dcs); SaveSettings(); if (mission != null) LoadBackground();
            }
        }

        List<string> Recent() { List<string> l = new List<string>(); for (int i = 1; i <= 12; i++) { string f = settings.Get("Recent" + i, ""); if (f.Length > 0) l.Add(f); } return l; }
        void Remember(string f)
        {
            List<string> l = Recent(); l.RemoveAll(delegate(string s) { return string.Equals(s, f, StringComparison.OrdinalIgnoreCase); }); l.Insert(0, f);
            for (int i = 0; i < 12; i++) settings.Set("Recent" + (i + 1), i < l.Count ? l[i] : ""); settings.Set("LastFolder", Path.GetDirectoryName(f)); SaveSettings();
        }
        void FillRecent()
        {
            List<ListItem> l = new List<ListItem>(); foreach (string f in Recent()) { if (!File.Exists(f)) continue; ListItem i = new ListItem(); i.Title = Path.GetFileName(f); i.Sub = Path.GetDirectoryName(f); i.Value = f; l.Add(i); }
            if (l.Count > 0) { ListItem h = new ListItem(); h.Header = "RECENT MISSIONS"; h.Children = l.Count; l.Insert(0, h); } recent.SetItems(l);
        }

        // ---- list

        bool Match(params string[] s)
        {
            foreach (string word in search.Text.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            { bool hit = false; foreach (string x in s) if (x != null && x.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0) { hit = true; break; } if (!hit) return false; }
            return true;
        }
        static void AddPart(List<ListItem> all, string head, Color color, List<ListItem> part) { if (part.Count == 0) return; ListItem h = new ListItem(); h.Header = head; h.Dot = color; h.Children = part.Count; all.Add(h); all.AddRange(part); }
        static ListItem Item(object value, string title, string sub, string tag, Color dot) { ListItem i = new ListItem(); i.Value = value; i.Title = title; i.Sub = sub; i.Tag = tag; i.Dot = dot; return i; }

        void FillList()
        {
            if (mission == null) return; List<ListItem> l = new List<ListItem>(); list.Empty = search.Text.Length > 0 ? "Nothing found for \"" + search.Text + "\"." : "This mission has none.";
            if (tabs.Active == 0)
                foreach (Side s in new Side[] { Side.Blue, Side.Red, Side.Neutral })
                    foreach (Kind k in Enum.GetValues(typeof(Kind)))
                    {
                        List<ListItem> p = new List<ListItem>();
                        foreach (Group g in mission.Groups)
                        {
                            if (g.Side != s || g.Kind != k) continue; string units = ""; if (search.Text.Length > 0) foreach (Unit u in g.Units) units += u.Name + "\n" + u.Type + "\n";
                            if (Match(g.Name, g.TypeSummary, g.Country, units, g.Flyable ? "player client" : "", g.Late ? "late activation" : "")) p.Add(Item(g, g.Name, g.TypeSummary + "  ·  " + g.Country, g.Flyable ? "PLAYER" : g.Late ? "LATE" : "", Theme.Of(s)));
                        }
                        AddPart(l, (s + "  ·  " + (k == Kind.Vehicle ? "Ground units" : k == Kind.Static ? "Static objects" : k + "s")).ToUpperInvariant(), Theme.Of(s), p);
                    }
            else if (tabs.Active == 1)
                foreach (List<Trigger> src in new List<Trigger>[] { mission.Triggers, mission.Goals })
                {
                    List<ListItem> p = new List<ListItem>();
                    foreach (Trigger t in src)
                    {
                        string ev = t.Event.Length > 0 ? Details.EventName(t.Event) : ""; int n = Details.Count(t.Rules);
                        string sub = t.Goal ? "Score " + t.Raw.Str("score") + ", " + t.Raw.Str("side").ToLowerInvariant() : t.TypeName; sub += "  ·  " + n + (n == 1 ? " condition" : " conditions") + (t.Goal ? "" : ", " + t.Actions.Count + (t.Actions.Count == 1 ? " action" : " actions"));
                        if (Match(t.Name, t.TypeName, ev, TriggerWords(t))) p.Add(Item(t, t.Number + "  " + t.Name, sub, ev, Color.Empty));
                    }
                    AddPart(l, src == mission.Goals ? "MISSION GOALS" : "TRIGGERS IN ORDER", Theme.Orange, p);
                }
            else if (tabs.Active == 4)
            {
                list.Empty = search.Text.Length > 0 ? list.Empty : pageKind.Active == 0 ? "This mission has no kneeboard pages." : "You have no kneeboard pages of your own for the aircraft in this mission."; List<ListItem> p = new List<ListItem>(); string head = null;
                foreach (KneeboardPage k in pages)
                {
                    string type = k.Aircraft.Length == 0 ? "All aircraft" : Data.TypeName(k.Aircraft), h = type.ToUpperInvariant(); if (h != head) { AddPart(l, head, Theme.Orange, p); p = new List<ListItem>(); head = h; }
                    if (Match(k.FileName, k.Aircraft, type, "")) p.Add(Item(k, k.Title, "Page " + k.Number + " of " + k.Count + "  ·  " + ContentDialog.SizeText(k.Size), "", Color.Empty));
                }
                AddPart(l, head, Theme.Orange, p);
            }
            else if (tabs.Active == 2)
            {
                List<Zone> z = new List<Zone>(mission.Zones); z.Sort(delegate(Zone a, Zone b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); }); List<ListItem> p = new List<ListItem>();
                foreach (Zone x in z) { int n = mission.UsedIn(x).Count; if (Match(x.Name)) p.Add(Item(x, x.Name, (x.Quad != null ? "Polygon" : "Radius " + Details.N(x.Radius) + " m") + (n > 0 ? "  ·  used in " + n + (n == 1 ? " trigger" : " triggers") : ""), "", Color.FromArgb(255, Color.FromArgb((int)x.Argb)))); }
                AddPart(l, "TRIGGER ZONES", Theme.Orange, p);
            }
            else
            {
                if (Match("Overview", "briefing weather")) l.Add(Item(mission, "Overview", "Briefing, weather, date, player slots", "", Color.Empty));
                foreach (string kind in new string[] { "Script", "Picture", "Sound", "Text", "File", "Mission data" })
                {
                    List<ListItem> p = new List<ListItem>(); foreach (Entry e in mission.Entries) if (ContentDialog.KindOf(e.Path) == kind && !Kneeboards.IsPage(e) && Match(e.Path)) p.Add(Item(e, e.FileName, ContentDialog.Describe(e) + "  ·  " + e.Path, "", Color.Empty));
                    AddPart(l, kind == "Mission data" ? "MISSION DATA" : kind == "File" ? "OTHER FILES" : (kind + "s").ToUpperInvariant(), Theme.Orange, p);
                }
                foreach (Side s in new Side[] { Side.Blue, Side.Red, Side.Neutral })
                { List<ListItem> p = new List<ListItem>(); foreach (Field f in mission.Airfields) if (f.Side == s && Match(f.Info.Name, "airfield")) p.Add(Item(f, f.Info.Name, f.Info.Radio, f.Info.Tacan.Length > 0 ? "TACAN" : "", Theme.Of(s))); AddPart(l, s.ToString().ToUpperInvariant() + "  ·  AIRFIELDS", Theme.Of(s), p); }
            }
            tabs.SetText(0, "Units " + mission.Groups.Count); tabs.SetText(1, "Triggers " + (mission.Triggers.Count + mission.Goals.Count)); tabs.SetText(2, "Zones " + mission.Zones.Count); tabs.SetText(4, "Kneeboards" + (allPages.Count > 0 ? " " + allPages.Count : ""));
            list.SetItems(l); list.Select(InList(selected), true);
        }
        // Names, texts and flags inside a trigger, so that the search finds "flag 20" users or a script function.
        string TriggerWords(Trigger t)
        {
            if (search.Text.Length == 0) return ""; System.Text.StringBuilder sb = new System.Text.StringBuilder(); List<LuaTable> all = new List<LuaTable>(t.Rules); all.AddRange(t.Actions);
            foreach (LuaTable p in all)
            {
                Predicate q = Data.Predicate(p.Str("predicate")); if (q != null) sb.Append(q.Name).Append('\n');
                foreach (KeyValuePair<object, object> kv in p.Items)
                {
                    string k = kv.Key as string; if (k == null || kv.Value is LuaTable || (q != null && q.Fields != null && Array.IndexOf(q.Fields, k) < 0)) continue;
                    string v = LuaTable.Text(kv.Value); object o = mission.Target(k, kv.Value); sb.Append(o != null ? o.ToString() : k == "file" || k == "picture" ? mission.FileOf(v) : k == "text" || k == "radiotext" ? mission.Localized(v) : k + "=" + v).Append('\n');
                }
            }
            return sb.ToString();
        }
        static object InList(object o) { return o is Unit ? ((Unit)o).Group : o; }

        // ---- selection

        // show: bring it into view on the map; fromMap: the list follows
        void Pick(object o, bool show, bool fromMap)
        {
            if (mission == null) return; if (o is Mission) o = null;
            if (o is Group && ((Group)o).Units.Count == 1) o = ((Group)o).Units[0];
            selected = o; if (map.Notice.StartsWith("Copied")) map.Notice = ""; map.Selected = o; if (o != null && !(o is Entry) && !(o is KneeboardPage) && (show || !fromMap)) map.Show(o);
            detail.Card = o is KneeboardPage ? PageCard((KneeboardPage)o) : o is Entry ? FileCard((Entry)o) : details.For(o ?? mission);
            if (fromMap && o != null) { int tab = o is Unit || o is Group ? 0 : o is Trigger ? 1 : o is Zone ? 2 : o is KneeboardPage ? 4 : 3; if (tabs.Active != tab) { if (search.Text.Length > 0) search.Text = ""; tabs.Active = tab; } }
            list.Select(o == null && tabs.Active == 3 ? mission : InList(o), fromMap);
        }

        // ---- kneeboards: while their tab is open, the page takes the place of the map

        // 0 = pages in the mission file, 1 = the player's own pages for the aircraft
        void ChoosePages(int kind)
        {
            pageKind.Active = kind; int own = 0; pages = new List<KneeboardPage>(); foreach (KneeboardPage k in allPages) { if (k.Own) own++; if (k.Own == (kind == 1)) pages.Add(k); }
            pageKind.SetText(0, "Mission " + (allPages.Count - own)); pageKind.SetText(1, "Aircraft " + own);
        }
        void ShowPages()
        {
            bool on = mission != null && tabs.Active == 4; pageKind.Visible = on; Arrange(); if (on && !pages.Contains(selected as KneeboardPage)) Pick(pages.Count > 0 ? pages[0] : null, false, false); else if (!on && selected is KneeboardPage) Pick(null, false, false);
            if (on && pages.Count == 0) page.Clear("No kneeboard pages"); else if (!on) page.Clear("");
            page.Visible = on; map.Visible = !on; foreach (RoundButton b in new RoundButton[] { prevBtn, nextBtn, pageFit, pageSave }) b.Visible = pages.Count > 0;
        }
        void Turn(int by) { int i = pages.IndexOf(selected as KneeboardPage); if (pages.Count == 0) return; Pick(pages[Math.Max(0, Math.Min(pages.Count - 1, i + by))], false, false); list.Select(selected, true); }

        // Reads the picture as well: its size belongs on the card
        Card PageCard(KneeboardPage k)
        {
            string error = null; try { page.SetPage(k.Read(mission)); } catch (Exception e) { error = e.Message; Log.Write("kneeboard " + k.FileName + ": " + e.Message); page.Clear("This page could not be shown."); }
            Card c = new Card(); c.Title = k.Title; c.Sub = "Kneeboard page " + k.Number + " of " + k.Count; Section s = new Section("Page"); s.Add("Aircraft", k.Aircraft.Length == 0 ? "All" : Data.TypeName(k.Aircraft)); s.Add("From", k.Own ? "Your own kneeboard folder, not part of the mission" : "This mission");
            if (page.HasPage) s.Add("Picture", page.PageSize.Width + " x " + page.PageSize.Height + ", " + ContentDialog.SizeText(k.Size)); s.Add("File", k.Own ? k.OwnFile : k.Entry.Path); s.Add("Problem", error); c.Sections.Add(s); return c;
        }
        void SavePage()
        {
            KneeboardPage k = selected as KneeboardPage; if (k == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.FileName = k.FileName; d.Filter = "All files (*.*)|*.*"; if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllBytes(d.FileName, k.Read(mission)); } catch (Exception e) { MessageBox.Show(this, "The page could not be saved:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        Card FileCard(Entry e)
        {
            Card c = new Card(); c.Title = e.FileName; c.Sub = ContentDialog.Describe(e); Section s = new Section("File"); s.Add("Path", e.Path); s.Add("Content", ContentDialog.KindOf(e.Path) == "Sound" ? "Save..." : "Show...", e); c.Sections.Add(s); return c;
        }

        void Follow(object o)
        {
            TextView t = o as TextView; Entry e = o as Entry;
            try
            {
                if (t != null) using (ContentDialog d = new ContentDialog(t.Title, "From " + (selected ?? mission.Theatre), t.Text, null, null)) d.ShowDialog(this);
                else if (e != null) using (ContentDialog d = ContentDialog.For(mission, e)) d.ShowDialog(this);
                else Pick(o, true, true);
            }
            catch (Exception x) { MessageBox.Show(this, "This could not be shown:\n" + x.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // ---- .miz files

        void ShowLink()
        {
            bool on = FileLink.IsLinked(Application.ExecutablePath); linkBtn.Text = on ? "✓ .miz files linked" : "Link .miz files"; linkBtn.Invalidate();
            assoc.Text = on ? "✓ .miz files open with this app" : "Open .miz files with this app"; assoc.Invalidate();
        }
        void LinkFiles()
        {
            string exe = Application.ExecutablePath;
            try
            {
                if (FileLink.IsLinked(exe)) { MessageBox.Show(this, "A double-click on a .miz file already opens this app.\n\nTo choose another program: right-click a .miz file > Open with > Choose another app.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (FileLink.Link(exe)) { ShowLink(); MessageBox.Show(this, "Done: a double-click on a .miz file now opens this app.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                MessageBox.Show(this, "Another program is chosen for .miz files. Windows lets only you change that.\n\nThe Windows settings open now: click .miz there, pick " + AppName + " and confirm.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                FileLink.OpenSettings();
            }
            catch (Exception e) { Log.Write("link .miz: " + e.Message); MessageBox.Show(this, "This did not work:\n" + e.Message + "\n\nYou can choose the app yourself: right-click a .miz file > Open with > Choose another app > Always.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); ShowLink(); }                     // back from the Windows settings

        // ---- updates (same as in MissionScripting Manager; errors of the automatic check are only logged)

        static void Background(Action work) { ThreadPool.QueueUserWorkItem(delegate { work(); }); }
        void Ui(Action a) { try { if (!stopped && !IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e); if (!autoCheck.On) return; string url = settings.Get("UpdateManifestUrl", AppInfo.ManifestUrl);
            Background(delegate
            {
                try
                {
                    Manifest m = Manifest.Parse(Http.GetString(url)); Log.Write("manifest: latest " + m.Version + ", running " + AppInfo.Version);
                    if (Manifest.IsNewer(m.Version, AppInfo.Version) && !string.IsNullOrEmpty(m.ExeUrl)) Ui(delegate { appUpdate = m; updateBtn.Text = "Update to v" + m.Version; updateBtn.Visible = true; });
                }
                catch (Exception x) { Log.Write("app update check failed: " + x.Message); }
            });
        }

        void InstallAppUpdate()
        {
            Manifest m = appUpdate; if (m == null) return; updateBtn.Enabled = false; updateBtn.Text = "Downloading..."; string exe = Application.ExecutablePath;
            Background(delegate
            {
                try
                {
                    SelfUpdate.Install(m, exe); Log.Write("updated to " + m.Version);
                    Ui(delegate { System.Diagnostics.Process.Start(exe, mission != null ? "\"" + mission.FilePath + "\"" : ""); Close(); });
                }
                catch (Exception x)
                {
                    Log.Write("app update failed: " + x.Message);
                    Ui(delegate
                    {
                        updateBtn.Enabled = true; updateBtn.Text = "Update to v" + m.Version;
                        if (MessageBox.Show(this, "The update could not be installed:\n" + x.Message + "\n\nOpen the download page on GitHub instead?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                            try { System.Diagnostics.Process.Start("https://github.com/" + AppInfo.Repo + "/releases/latest"); } catch { }
                    });
                }
            });
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args.Length > 0 ? args[0] : null));
        }
    }
}
