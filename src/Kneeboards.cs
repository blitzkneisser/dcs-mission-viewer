// Kneeboard pages: those inside the mission (for all aircraft or for one type) and the player's own from Saved Games.
// Kneeboards.Find makes the list, PageView shows one page in the middle of the window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MissionViewer
{
    public class KneeboardPage
    {
        public string Aircraft = "";                          // type id, "" = all aircraft
        public Entry Entry; public string OwnFile;            // one of the two: in the mission, or a file of the player
        public int Number, Count; public long Size;           // page x of y in its group
        public bool Own { get { return OwnFile != null; } }
        public string FileName { get { return Own ? Path.GetFileName(OwnFile) : Entry.FileName; } }
        public string Title { get { return Path.GetFileNameWithoutExtension(FileName); } }
        public byte[] Read(Mission m) { return Own ? File.ReadAllBytes(OwnFile) : m.Read(Entry.Path); }
        public override string ToString() { return FileName; }
    }

    public static class Kneeboards
    {
        static readonly Regex InMission = new Regex(@"^KNEEBOARD/(?:([^/]+)/)?IMAGES/[^/]+\.(png|jpe?g|bmp)$", RegexOptions.IgnoreCase), Picture = new Regex(@"\.(png|jpe?g|bmp)$", RegexOptions.IgnoreCase);
        public static bool IsPage(Entry e) { return InMission.IsMatch(e.Path); }

        // Order: mission for all aircraft, mission by type, own pages by type. ownFolder may be null.
        public static List<KneeboardPage> Find(Mission m, string ownFolder)
        {
            List<KneeboardPage> all = new List<KneeboardPage>(); SortedDictionary<string, List<KneeboardPage>> by = new SortedDictionary<string, List<KneeboardPage>>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry e in m.Entries)
            {
                Match x = InMission.Match(e.Path); if (!x.Success) continue; KneeboardPage p = new KneeboardPage(); p.Entry = e; p.Size = e.Size; p.Aircraft = x.Groups[1].Value; Add(by, p);
            }
            Take(by, all);
            if (ownFolder != null)
            {
                // Only types that fly in this mission: the folder can hold the pages of every module
                HashSet<string> types = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (Group g in m.Groups) if (g.Kind == Kind.Plane || g.Kind == Kind.Helicopter) foreach (Unit u in g.Units) types.Add(u.Type);
                foreach (string t in types)
                    try
                    {
                        string dir = Path.Combine(ownFolder, t); if (t.Length == 0 || t.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || t.Trim('.').Length == 0 || !Directory.Exists(dir)) continue;
                        foreach (FileInfo f in new DirectoryInfo(dir).GetFiles()) if (Picture.IsMatch(f.Name)) { KneeboardPage p = new KneeboardPage(); p.OwnFile = f.FullName; p.Size = f.Length; p.Aircraft = t; Add(by, p); }
                    }
                    catch (Exception x) { Log.Write("kneeboards: " + x.Message); }
                Take(by, all);
            }
            return all;
        }
        static void Add(SortedDictionary<string, List<KneeboardPage>> by, KneeboardPage p) { List<KneeboardPage> l; if (!by.TryGetValue(p.Aircraft, out l)) by[p.Aircraft] = l = new List<KneeboardPage>(); l.Add(p); }
        static void Take(SortedDictionary<string, List<KneeboardPage>> by, List<KneeboardPage> all)
        {
            foreach (List<KneeboardPage> l in by.Values)
            {
                l.Sort(delegate(KneeboardPage a, KneeboardPage b) { return string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase); });
                for (int i = 0; i < l.Count; i++) { l[i].Number = i + 1; l[i].Count = l.Count; } all.AddRange(l);
            }
            by.Clear();
        }

        // The Kneeboard folder beside the Missions folder the file lies in, else the one of the usual DCS folders.
        public static string OwnFolder(string missionFile)
        {
            try
            {
                for (DirectoryInfo d = new FileInfo(missionFile).Directory; d != null; d = d.Parent)
                    if (d.Name.Equals("Missions", StringComparison.OrdinalIgnoreCase) && d.Parent != null) { string k = Path.Combine(d.Parent.FullName, "Kneeboard"); if (Directory.Exists(k)) return k; }
                foreach (string n in new string[] { "DCS", "DCS.openbeta" }) { string k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", n, "Kneeboard"); if (Directory.Exists(k)) return k; }
            }
            catch (Exception e) { Log.Write("kneeboards: " + e.Message); }
            return null;
        }
    }

    // One page: fits the window, wheel zooms at the cursor, drag moves, double click fits again.
    class PageView : Control
    {
        Bitmap page; string text = ""; float zoom = 1, cx, cy; Point last; bool drag;       // zoom 1 = fits; cx, cy: shift of the centre in pixels
        public PageView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = Theme.Field; Font = new Font("Segoe UI", 9f);
        }
        public bool HasPage { get { return page != null; } }
        public Size PageSize { get { return page == null ? Size.Empty : page.Size; } }
        public void Clear(string message) { if (page != null) page.Dispose(); page = null; text = message; Fit(); }
        public void SetPage(byte[] data)
        {
            Bitmap b; using (MemoryStream s = new MemoryStream(data)) using (Image i = Image.FromStream(s))
            { b = new Bitmap(i.Width, i.Height, PixelFormat.Format32bppPArgb); using (Graphics g = Graphics.FromImage(b)) g.DrawImage(i, 0, 0, i.Width, i.Height); }
            Clear(""); page = b;
        }
        public void Fit() { zoom = 1; cx = cy = 0; Invalidate(); }
        float Scale_ { get { return Math.Min((Width - 24f) / page.Width, (Height - 60f) / page.Height) * zoom; } }        // 60: room for the buttons on top
        public void Zoom(double f, Point at)
        {
            if (page == null) return; float z = Math.Max(1, Math.Min(12, (float)(zoom * f))), k = z / zoom; float dx = at.X - Width / 2f, dy = at.Y - Height / 2f - 18;
            cx = dx - (dx - cx) * k; cy = dy - (dy - cy) * k; zoom = z; Limit();
        }
        void Limit()
        {
            float mx = Math.Max(0, (page.Width * Scale_ - Width + 24) / 2), my = Math.Max(0, (page.Height * Scale_ - Height + 60) / 2); cx = Math.Max(-mx, Math.Min(mx, cx)); cy = Math.Max(-my, Math.Min(my, cy)); Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (page != null && Width > 60 && Height > 90) Limit(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Zoom(Math.Pow(1.25, e.Delta / 120.0), e.Location); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Form f = FindForm(); if (f != null && f.ContainsFocus && !(f.ActiveControl is TextBox)) Focus(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Clicks == 2) { Fit(); return; } drag = page != null; last = e.Location; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (!drag) return; cx += e.X - last.X; cy += e.Y - last.Y; last = e.Location; Limit(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor);
            if (page == null) { TextRenderer.DrawText(g, text, Font, new Rectangle(30, 0, Width - 60, Height), Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix); return; }
            if (Width < 60 || Height < 90) return; float s = Scale_, w = page.Width * s, h = page.Height * s; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(page, new RectangleF((Width - w) / 2 + cx, (Height - h) / 2 + 18 + cy, w, h));
        }
        protected override void Dispose(bool d) { if (d && page != null) page.Dispose(); base.Dispose(d); }
    }
}
