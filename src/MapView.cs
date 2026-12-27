// The map: chart, layers and symbols. Drag moves it, the wheel zooms at the cursor, a click picks the object below it
// (another click at the same place picks the next one). Coordinates are DCS metres: X = north, Z = east.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MissionViewer
{
    // A switch in the layer panel. Key is the name in settings.ini.
    public class Layer
    {
        public string Group, Key, Name; public bool On;
        public Layer(string group, string key, string name, bool on) { Group = group; Key = key; Name = name; On = on; }

        public static List<Layer> All()
        {
            return new List<Layer>(new Layer[] {
                new Layer("MAP", "Grid", "Grid (km)", false),
                new Layer("MAP", "Airfields", "Airfields", true), new Layer("MAP", "Bullseye", "Bullseye", true),
                new Layer("SIDES", "Blue", "Blue", true), new Layer("SIDES", "Red", "Red", true), new Layer("SIDES", "Neutral", "Neutral", true),
                new Layer("UNITS", "Plane", "Planes", true), new Layer("UNITS", "Helicopter", "Helicopters", true), new Layer("UNITS", "Vehicle", "Ground units", true),
                new Layer("UNITS", "Ship", "Ships", true), new Layer("UNITS", "Static", "Static objects", true), new Layer("UNITS", "Late", "Late activation", true),
                new Layer("UNITS", "Hidden", "Hidden groups", true),
                new Layer("SHOW", "Labels", "Names", true), new Layer("SHOW", "Types", "Unit types", false), new Layer("SHOW", "Routes", "All routes", false),
                new Layer("SHOW", "AirRange", "Air defence range", false), new Layer("SHOW", "Detection", "Detection range", false),
                new Layer("MISSION", "Zones", "Trigger zones", true), new Layer("MISSION", "ZoneNames", "Zone names", true), new Layer("MISSION", "Drawings", "Drawings", true)
            });
        }
    }

    class MapView : Control
    {
        Mission mission; IBackground background; object selected; readonly Dictionary<string, Layer> on = new Dictionary<string, Layer>();
        double cx, cz, mpp = 500;                              // centre of the view, metres per pixel
        Point down, last; bool dragging, moved; Point hoverAt; object hover;
        readonly List<RectangleF> taken = new List<RectangleF>();
        public event Action<object> Picked; public string Notice = "";
        const double MinMpp = 0.2, MaxMpp = 6000;

        public MapView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Field; Font = new Font("Segoe UI", 8f);
        }
        public void SetLayers(List<Layer> l) { foreach (Layer x in l) on[x.Key] = x; }
        bool On(string key) { Layer l; return on.TryGetValue(key, out l) && l.On; }
        public IBackground Background { get { return background; } set { if (background != null) background.Dispose(); background = value; Invalidate(); } }
        public string Level = "full"; public bool Light;           // background "full", "muted" or "off"; Light: light map with dark symbols
        public Mission Mission { get { return mission; } set { mission = value; selected = hover = null; if (value != null) FitAll(); Invalidate(); } }
        public void Replace(Mission m) { mission = m; selected = hover = null; Invalidate(); }       // same file again: keep the view
        public object Selected { get { return selected; } set { selected = value; Invalidate(); } }
        public double MetresPerPixel { get { return mpp; } }

        // ---- view

        PointF P(double x, double z) { return new PointF(Lim((z - cz) / mpp + Width / 2.0), Lim((cx - x) / mpp + Height / 2.0)); }
        static float Lim(double v) { return (float)Math.Max(-50000, Math.Min(50000, v)); }          // GDI+ fails with very large numbers
        public double XAt(int y) { return cx - (y - Height / 2.0) * mpp; }
        public double ZAt(int x) { return cz + (x - Width / 2.0) * mpp; }
        bool Near(PointF p, float m) { return p.X > -m && p.Y > -m && p.X < Width + m && p.Y < Height + m; }

        public void FitAll()
        {
            double[] b = null;
            if (mission != null) foreach (Group g in mission.Groups) if (g.Kind != Kind.Static || mission.Groups.Count < 20) foreach (Unit u in g.Units) Grow(ref b, u.X, u.Z);
            if (b == null && mission != null) foreach (Zone z in mission.Zones) Grow(ref b, z.X, z.Z);
            if (b == null && mission != null) foreach (Group g in mission.Groups) Grow(ref b, g.X, g.Z);
            if (b == null && mission != null) foreach (Field f in mission.Airfields) Grow(ref b, f.Info.X, f.Info.Z);
            if (b == null) b = new double[] { -1e5, -1e5, 1e5, 1e5 };
            Fit(b);
        }
        static void Grow(ref double[] b, double x, double z)
        {
            if (double.IsNaN(x) || double.IsNaN(z)) return;
            if (b == null) b = new double[] { x, z, x, z }; else { b[0] = Math.Min(b[0], x); b[1] = Math.Min(b[1], z); b[2] = Math.Max(b[2], x); b[3] = Math.Max(b[3], z); }
        }
        void Fit(double[] b)
        {
            cx = (b[0] + b[2]) / 2; cz = (b[1] + b[3]) / 2; double w = Math.Max(100, Width - 120), h = Math.Max(100, Height - 120);
            mpp = Math.Max(5, Math.Min(MaxMpp, Math.Max((b[2] - b[0]) / h, (b[3] - b[1]) / w))); Invalidate();
        }
        // Brings an object into view; zooms only if it would be too small or too large there.
        public void Show(object o)
        {
            double[] b = null; Unit u = o as Unit; Group g = u != null ? null : o as Group; Zone z = o as Zone; Field f = o as Field; Trigger t = o as Trigger;
            if (u != null) Grow(ref b, u.X, u.Z);
            if (g != null) foreach (Unit x in g.Units) Grow(ref b, x.X, x.Z);
            if (z != null) GrowZone(ref b, z);
            if (f != null) Grow(ref b, f.Info.X, f.Info.Z);
            if (t != null && mission != null)
                foreach (object x in TriggerObjects(t)) { if (x is Zone) GrowZone(ref b, (Zone)x); else if (x is Group) Grow(ref b, ((Group)x).X, ((Group)x).Z); else if (x is Unit) Grow(ref b, ((Unit)x).X, ((Unit)x).Z); }
            if (b == null) return;
            double size = Math.Max((b[2] - b[0]) / Math.Max(100, Height - 160), (b[3] - b[1]) / Math.Max(100, Width - 160));
            if (size > mpp) { Fit(b); return; }
            cx = (b[0] + b[2]) / 2; cz = (b[1] + b[3]) / 2; double want = z != null || t != null ? Math.Max(5, size * 4) : f != null ? 40 : 60; if (mpp > want) mpp = Math.Max(want, size); Invalidate();
        }
        static void GrowZone(ref double[] b, Zone z)
        {
            if (z.Quad != null) for (int i = 0; i < z.Quad.Length; i += 2) Grow(ref b, z.Quad[i], z.Quad[i + 1]);
            else { Grow(ref b, z.X - z.Radius, z.Z - z.Radius); Grow(ref b, z.X + z.Radius, z.Z + z.Radius); }
        }
        List<object> TriggerObjects(Trigger t)
        {
            List<object> r = new List<object>(); List<LuaTable> all = new List<LuaTable>(t.Rules); all.AddRange(t.Actions);
            foreach (LuaTable p in all)
            {
                Predicate q = Data.Predicate(p.Str("predicate"));
                foreach (KeyValuePair<object, object> kv in p.Items)
                {
                    string k = kv.Key as string; if (k == null || (q != null && q.Fields != null && Array.IndexOf(q.Fields, k) < 0)) continue;
                    object o = mission.Target(k, kv.Value); if (o != null && !(o is Field) && !r.Contains(o)) r.Add(o);
                }
            }
            return r;
        }
        public void Zoom(double factor, Point at)
        {
            double x = XAt(at.Y), z = ZAt(at.X); mpp = Math.Max(MinMpp, Math.Min(MaxMpp, mpp * factor));
            cx = x + (at.Y - Height / 2.0) * mpp; cz = z - (at.X - Width / 2.0) * mpp; Invalidate();
        }

        // ---- mouse

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (mission != null) Zoom(Math.Pow(e.Delta > 0 ? 0.75 : 1 / 0.75, Math.Abs(e.Delta) / 120.0), e.Location); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Form f = FindForm(); if (f != null && f.ContainsFocus && !(f.ActiveControl is TextBox)) Focus(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle) { down = last = e.Location; dragging = true; moved = false; } }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (mission == null) return; hoverAt = e.Location;
            if (dragging)
            {
                if (!moved && Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) < 5) return;
                moved = true; cz -= (e.X - last.X) * mpp; cx += (e.Y - last.Y) * mpp; last = e.Location; Cursor = Cursors.SizeAll; Invalidate(); return;
            }
            List<object> h = Hits(e.Location); object n = h.Count > 0 ? h[0] : null; Cursor = n != null ? Cursors.Hand : Cursors.Default;
            if (n != hover) { hover = n; Invalidate(); } else if (hover != null) Invalidate(); else Invalidate(new Rectangle(0, Height - 24, Width, 24));
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); bool click = dragging && !moved && e.Button == MouseButtons.Left; dragging = false; Cursor = Cursors.Default; if (!click || mission == null) return;
            List<object> h = Hits(e.Location); object pick = null;
            if (h.Count > 0) { int i = h.IndexOf(selected); pick = h[(i + 1) % h.Count]; }
            if (Picked != null) Picked(pick);
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = null; hoverAt = Point.Empty; Invalidate(); }

        // Everything at this place, best first: units, airfields, then zones from small to large.
        List<object> Hits(Point p)
        {
            List<KeyValuePair<double, object>> l = new List<KeyValuePair<double, object>>(); if (mission == null) return new List<object>();
            foreach (Group g in mission.Groups)
            {
                if (!Visible_(g)) continue; bool one = AsOne(g);
                foreach (Unit u in g.Units) { PointF q = P(u.X, u.Z); double d = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y)); if (d < 11) l.Add(new KeyValuePair<double, object>(d + (g.Kind == Kind.Static ? 5 : 0), one && g.Units.Count > 1 ? (object)g : u)); if (one) break; }
            }
            if (On("Airfields")) foreach (Field f in mission.Airfields) { PointF q = P(f.Info.X, f.Info.Z); double d = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y)); if (d < 11) l.Add(new KeyValuePair<double, object>(d + 8, f)); }
            if (On("Zones")) foreach (Zone z in mission.Zones) if (z.Contains(XAt(p.Y), ZAt(p.X)) || Math.Abs(P(z.X, z.Z).X - p.X) + Math.Abs(P(z.X, z.Z).Y - p.Y) < 7) l.Add(new KeyValuePair<double, object>(100 + z.Radius, z));
            l.Sort(delegate(KeyValuePair<double, object> a, KeyValuePair<double, object> b) { return a.Key.CompareTo(b.Key); });
            List<object> r = new List<object>(); foreach (KeyValuePair<double, object> kv in l) if (!r.Contains(kv.Value)) r.Add(kv.Value); return r;
        }

        bool Visible_(Group g)
        {
            if (g == selected || (selected is Unit && ((Unit)selected).Group == g)) return true;
            return On(g.Side.ToString()) && On(g.Kind.ToString()) && (!g.Late || On("Late")) && (!g.Hidden || On("Hidden"));
        }
        // Small groups become one symbol when their units would cover each other.
        bool AsOne(Group g)
        {
            if (g.Units.Count < 2) return true; double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue;
            foreach (Unit u in g.Units) { x0 = Math.Min(x0, u.X); x1 = Math.Max(x1, u.X); z0 = Math.Min(z0, u.Z); z1 = Math.Max(z1, u.Z); }
            return Math.Max(x1 - x0, z1 - z0) / mpp < 26;
        }

        // ---- drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Light ? Color.FromArgb(0xEC, 0xEB, 0xE6) : BackColor); if (mission == null) return; taken.Clear(); bool chart = false;
            if (background != null && Level != "off")
            {
                background.Draw(g, XAt(Height), ZAt(0), XAt(0), ZAt(Width), mpp); chart = background.Ready;
                int veil = Level == "muted" ? (Light ? 165 : 180) : (Light ? 25 : 95);           // keeps the symbols readable
                if (chart) using (SolidBrush b = new SolidBrush(Light ? Color.FromArgb(veil, 0xFF, 0xFF, 0xFF) : Color.FromArgb(veil, 0x14, 0x15, 0x17))) g.FillRectangle(b, ClientRectangle);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (On("Grid") || !chart) DrawGrid(g);
            if (On("Drawings")) foreach (Drawing d in mission.Drawings) DrawDrawing(g, d);
            if (On("Zones")) foreach (Zone z in mission.Zones) DrawZone(g, z, false);
            else if (selected is Zone) DrawZone(g, (Zone)selected, true);
            if (On("Airfields")) foreach (Field f in mission.Airfields) DrawField(g, f);
            if (On("Bullseye")) foreach (KeyValuePair<Side, double[]> b in mission.Bullseye) if (b.Key != Side.Neutral) DrawBullseye(g, b.Key, b.Value);
            if (On("Detection") || On("AirRange")) DrawRings(g);
            Group sel = selected is Unit ? ((Unit)selected).Group : selected as Group;
            if (On("Routes")) foreach (Group x in mission.Groups) if (x != sel && x.Route.Count > 1 && Visible_(x)) DrawRoute(g, x, false);
            if (sel != null) DrawRoute(g, sel, true);
            if (selected is Trigger) foreach (object o in TriggerObjects((Trigger)selected)) if (o is Zone) DrawZone(g, (Zone)o, true);

            List<Group> groups = new List<Group>(); foreach (Group x in mission.Groups) if (Visible_(x)) groups.Add(x);
            groups.Sort(delegate(Group a, Group b) { return Rank(a).CompareTo(Rank(b)); });
            foreach (Group x in groups) DrawGroup(g, x, x == sel);
            if (selected is Trigger) foreach (object o in TriggerObjects((Trigger)selected)) { if (o is Group) Mark(g, P(((Group)o).Units[0].X, ((Group)o).Units[0].Z)); if (o is Unit) Mark(g, P(((Unit)o).X, ((Unit)o).Z)); }
            if (selected is Unit) Mark(g, P(((Unit)selected).X, ((Unit)selected).Z)); else if (sel != null) Mark(g, P(sel.Units[0].X, sel.Units[0].Z));
            if (selected is Field) Mark(g, P(((Field)selected).Info.X, ((Field)selected).Info.Z));
            if (On("Labels") || On("Types")) { if (sel != null) LabelGroup(g, sel); for (int i = groups.Count - 1; i >= 0; i--) if (groups[i] != sel) LabelGroup(g, groups[i]); }
            if (On("Zones") && On("ZoneNames")) foreach (Zone z in mission.Zones)
            {
                double r = z.Radius / mpp; PointF p = P(z.X, z.Z);
                if (z == selected || r > 14 || mpp < 60) Label_(g, z.Name, new PointF(p.X, p.Y + 5), Light ? Color.FromArgb(0x3A, 0x34, 0x22) : Color.FromArgb(0xE8, 0xE0, 0xC8), z == selected);
            }
            DrawCredit(g); DrawTip(g); DrawBarBelow(g);
        }
        static int Rank(Group g) { return (g.Kind == Kind.Static ? 0 : g.Kind == Kind.Vehicle ? 10 : g.Kind == Kind.Ship ? 20 : 30) + (g.Flyable ? 5 : 0); }

        void DrawGrid(Graphics g)
        {
            double step = 1000; foreach (double s in new double[] { 1000, 5000, 10000, 50000, 100000, 500000 }) { step = s; if (s / mpp > 70) break; }
            using (Pen p = new Pen(Light ? Color.FromArgb(90, 0x50, 0x54, 0x5A) : Color.FromArgb(70, 0xB0, 0xB4, 0xBA)))
            {
                for (double x = Math.Ceiling(XAt(Height) / step) * step; x < XAt(0); x += step) { float y = P(x, cz).Y; g.DrawLine(p, 0, y, Width, y); }
                for (double z = Math.Ceiling(ZAt(0) / step) * step; z < ZAt(Width); z += step) { float x = P(cx, z).X; g.DrawLine(p, x, 0, x, Height); }
            }
        }

        // Dark map: light symbols with a dark rim. Light map: dark symbols with a light rim.
        Color Rim { get { return Light ? Color.FromArgb(215, 0xFF, 0xFF, 0xFF) : Color.FromArgb(200, 0x10, 0x11, 0x13); } }
        Color Edge { get { return Light ? Color.White : Color.FromArgb(0x10, 0x11, 0x13); } }
        Color TextColor { get { return Light ? Color.FromArgb(0x1C, 0x1D, 0x20) : Theme.Text; } }
        Color Accent { get { return Light ? Color.FromArgb(0xC4, 0x55, 0x00) : Theme.Orange; } }
        Color AccentHot { get { return Light ? Color.FromArgb(0x9A, 0x40, 0x00) : Theme.OrangeHot; } }
        Color Of(Side s) { return !Light ? Theme.Of(s) : s == Side.Blue ? Color.FromArgb(0x0A, 0x4A, 0xA6) : s == Side.Red ? Color.FromArgb(0xB0, 0x1E, 0x18) : Color.FromArgb(0x55, 0x50, 0x18); }
        // Colours chosen in the mission: too bright ones would vanish on a light map
        Color Readable(Color c) { return Light && c.GetBrightness() > 0.62f ? Color.FromArgb(c.A, c.R * 2 / 5, c.G * 2 / 5, c.B * 2 / 5) : c; }

        void DrawZone(Graphics g, Zone z, bool strong)
        {
            bool sel = z == selected || strong; PointF c = P(z.X, z.Z); float r = Lim(z.Radius / mpp); Color line = sel ? Accent : Readable(Color.FromArgb(230, (int)(z.Argb >> 16 & 255), (int)(z.Argb >> 8 & 255), (int)(z.Argb & 255)));
            if (z.Quad == null ? !Near(c, r) || r > 20000 : false) return;
            using (GraphicsPath p = new GraphicsPath())
            {
                if (z.Quad != null) { PointF[] q = new PointF[z.Quad.Length / 2]; for (int i = 0; i < q.Length; i++) q[i] = P(z.Quad[2 * i], z.Quad[2 * i + 1]); p.AddPolygon(q); }
                else { r = Math.Max(2.5f, r); p.AddEllipse(c.X - r, c.Y - r, 2 * r, 2 * r); }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(sel ? 50 : (int)Math.Min(70, z.Argb >> 24), line))) g.FillPath(b, p);
                using (Pen k = new Pen(Color.FromArgb(130, Rim), sel ? 4.5f : 3f)) g.DrawPath(k, p);
                using (Pen k = new Pen(line, sel ? 2.2f : 1.2f)) g.DrawPath(k, p);
            }
        }

        void DrawDrawing(Graphics g, Drawing d)
        {
            if (d.Raw.Has("visible") && !d.Raw.Bool("visible")) return; PointF at = P(d.X, d.Z);
            Color line = Color.FromArgb((int)d.Line), fill = Color.FromArgb((int)d.Fill);
            if (d.Points.Length >= 4)
            {
                PointF[] q = new PointF[d.Points.Length / 2]; for (int i = 0; i < q.Length; i++) q[i] = P(d.Points[2 * i], d.Points[2 * i + 1]);
                if (d.Kind == "Polygon" && fill.A > 0) using (SolidBrush b = new SolidBrush(fill)) g.FillPolygon(b, q);
                if (line.A > 0) using (Pen p = new Pen(line, (float)Math.Max(1, Math.Min(6, d.Raw.Num("thickness", 4) / 3))))
                {
                    string s = d.Raw.Str("style"); if (s.StartsWith("dash")) p.DashStyle = DashStyle.Dash; else if (s.StartsWith("dot")) p.DashStyle = DashStyle.Dot; g.DrawLines(p, q);
                }
            }
            else if (Near(at, 300) && d.Kind == "TextBox" && mpp < 900)
            {
                if (d.Text.Length == 0) return; float size = (float)Math.Max(7, Math.Min(16, d.Raw.Num("fontSize", 12) * 0.7));
                using (Font f = new Font("Segoe UI", size))
                {
                    SizeF s = g.MeasureString(d.Text, f); RectangleF r = new RectangleF(at.X, at.Y, s.Width + 6, s.Height + 4);
                    if (fill.A > 0) using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r); if (line.A == 0) line = TextColor;
                    using (SolidBrush b = new SolidBrush(line)) g.DrawString(d.Text, f, b, r.X + 3, r.Y + 2);
                }
            }
            else if (d.Kind == "Icon" && Near(at, 20)) using (Pen p = new Pen(line.A > 0 ? line : TextColor, 2)) { g.DrawLine(p, at.X - 5, at.Y, at.X + 5, at.Y); g.DrawLine(p, at.X, at.Y - 5, at.X, at.Y + 5); g.DrawEllipse(p, at.X - 5, at.Y - 5, 10, 10); }
        }

        void DrawField(Graphics g, Field f)
        {
            PointF p = P(f.Info.X, f.Info.Z); if (!Near(p, 200) && mpp > 5) return; Color c = Of(f.Side);
            if (mpp < 60) foreach (Runway r in f.Info.Runways) if (r.Exact)
            {
                float w = (float)Math.Max(3, 45 / mpp);
                using (Pen k = new Pen(Rim, w + 2.5f)) g.DrawLine(k, P(r.X1, r.Z1), P(r.X2, r.Z2)); using (Pen k = new Pen(Light ? Color.FromArgb(0x4A, 0x4E, 0x55) : Color.FromArgb(0xB8, 0xBC, 0xC2), w)) g.DrawLine(k, P(r.X1, r.Z1), P(r.X2, r.Z2));
            }
            if (mpp > 1500 && f.Side == Side.Neutral && f != selected) return;
            float s = mpp > 700 ? 5 : 8; AirfieldSign(g, f, p, s, c);
            if (On("Labels") && (mpp < 350 || f == selected)) Label_(g, f.Info.Name, new PointF(p.X, p.Y + s + 5), c, f == selected);
        }

        // As on aviation charts: disc with four ticks and the direction of the runway; a disc with an H for places without one.
        void AirfieldSign(Graphics g, Field f, PointF p, float s, Color c)
        {
            float t = s + 3.5f; bool pad = f.Info.Runways.Count == 0; if (pad) s -= 1;
            using (Pen rim = new Pen(Rim, 5)) using (Pen k = new Pen(c, 2.4f))
            {
                if (!pad) { g.DrawLine(rim, p.X - t - 1, p.Y, p.X + t + 1, p.Y); g.DrawLine(rim, p.X, p.Y - t - 1, p.X, p.Y + t + 1); }
                using (SolidBrush b = new SolidBrush(Rim)) g.FillEllipse(b, p.X - s - 1.6f, p.Y - s - 1.6f, 2 * s + 3.2f, 2 * s + 3.2f);
                if (!pad) { g.DrawLine(k, p.X - t, p.Y, p.X + t, p.Y); g.DrawLine(k, p.X, p.Y - t, p.X, p.Y + t); }
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, p.X - s, p.Y - s, 2 * s, 2 * s);
            }
            using (Pen k = new Pen(Edge, s > 6 ? 2.6f : 2f))
            {
                if (pad) { float h = s * 0.5f, w = s * 0.38f; k.Width = 1.7f; g.DrawLine(k, p.X - w, p.Y - h, p.X - w, p.Y + h); g.DrawLine(k, p.X + w, p.Y - h, p.X + w, p.Y + h); g.DrawLine(k, p.X - w, p.Y, p.X + w, p.Y); return; }
                double a = f.Info.Runways[0].Heading * Math.PI / 180; float dx = (float)Math.Sin(a) * (s - 1.8f), dy = -(float)Math.Cos(a) * (s - 1.8f); g.DrawLine(k, p.X - dx, p.Y - dy, p.X + dx, p.Y + dy);
            }
        }

        void DrawBullseye(Graphics g, Side side, double[] b)
        {
            PointF p = P(b[0], b[1]); if (!Near(p, 20)) return; using (Pen o = new Pen(Rim, 4)) g.DrawEllipse(o, p.X - 9, p.Y - 9, 18, 18);
            using (Pen k = new Pen(Of(side), 1.8f)) { g.DrawEllipse(k, p.X - 9, p.Y - 9, 18, 18); g.DrawEllipse(k, p.X - 4, p.Y - 4, 8, 8); g.DrawLine(k, p.X - 13, p.Y, p.X + 13, p.Y); g.DrawLine(k, p.X, p.Y - 13, p.X, p.Y + 13); }
        }

        void DrawRings(Graphics g)
        {
            foreach (Group x in mission.Groups)
            {
                if (x.Kind == Kind.Static || x.Kind == Kind.Plane || x.Kind == Kind.Helicopter || !Visible_(x)) continue; Color c = Of(x.Side); List<double> seen = new List<double>();
                foreach (Unit u in x.Units)
                {
                    if (u.Info == null || (u.Class != "AirDefence" && u.Class != "Ship")) continue;       // one ring per range and group is enough
                    if (On("AirRange") && u.Info.AirRange > 0 && !seen.Contains(u.Info.AirRange)) { seen.Add(u.Info.AirRange); Ring(g, u, u.Info.AirRange, c, false); }
                    if (On("Detection") && u.Info.Detection > 0 && !seen.Contains(-u.Info.Detection)) { seen.Add(-u.Info.Detection); Ring(g, u, u.Info.Detection, c, true); }
                }
            }
        }
        void Ring(Graphics g, Unit u, double range, Color c, bool dashed)
        {
            PointF p = P(u.X, u.Z); float r = (float)(range / mpp); if (r < 4 || r > 20000 || !Near(p, r)) return;
            if (!dashed) using (SolidBrush b = new SolidBrush(Color.FromArgb(16, c))) g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r);
            using (Pen k = new Pen(Color.FromArgb(dashed ? 150 : 220, c), dashed ? 1f : 1.5f)) { if (dashed) k.DashStyle = DashStyle.Dash; g.DrawEllipse(k, p.X - r, p.Y - r, 2 * r, 2 * r); }
        }

        void DrawRoute(Graphics g, Group x, bool strong)
        {
            if (x.Route.Count < 2) return; PointF[] q = new PointF[x.Route.Count]; for (int i = 0; i < q.Length; i++) q[i] = P(x.Route[i].X, x.Route[i].Z);
            Color c = strong ? Accent : Color.FromArgb(150, Of(x.Side));
            if (strong) using (Pen k = new Pen(Rim, 5)) g.DrawLines(k, q);
            using (Pen k = new Pen(c, strong ? 2.2f : 1.1f)) g.DrawLines(k, q); if (!strong) return;
            for (int i = 0; i < q.Length; i++)
            {
                if (!Near(q[i], 10)) continue; using (SolidBrush b = new SolidBrush(Rim)) g.FillEllipse(b, q[i].X - 5, q[i].Y - 5, 10, 10); using (Pen k = new Pen(c, 1.8f)) g.DrawEllipse(k, q[i].X - 4.5f, q[i].Y - 4.5f, 9, 9);
                Waypoint w = x.Route[i]; if (i > 0) Label_(g, w.Number + (w.Name.Length > 0 && w.Name != w.Number.ToString() ? " " + w.Name : ""), new PointF(q[i].X, q[i].Y + 5), AccentHot, false);
            }
        }

        void DrawGroup(Graphics g, Group x, bool sel)
        {
            if (AsOne(x)) { PointF p = P(x.Units[0].X, x.Units[0].Z); if (Near(p, 20)) Symbol(g, x.Units[0], p, x.Units.Count); return; }
            for (int i = x.Units.Count - 1; i >= 0; i--) { PointF p = P(x.Units[i].X, x.Units[i].Z); if (Near(p, 20)) Symbol(g, x.Units[i], p, 1); }
        }

        void Symbol(Graphics g, Unit u, PointF p, int count)
        {
            Group x = u.Group; Color c = Of(x.Side); if (x.Late) c = Color.FromArgb(165, c); bool player = u.Client || u.Player; float s = mpp > 900 ? 0.7f : 1f;
            using (SolidBrush fill = new SolidBrush(c)) using (Pen edge = new Pen(Color.FromArgb(x.Late ? 170 : 255, Edge), 1.4f)) using (Pen ink = new Pen(edge.Color, 1.5f))
            {
                if (x.Late) edge.DashStyle = DashStyle.Dash;
                if (x.Kind == Kind.Static) { float r = 3.2f * s; g.FillRectangle(fill, p.X - r, p.Y - r, 2 * r, 2 * r); g.DrawRectangle(edge, p.X - r, p.Y - r, 2 * r, 2 * r); return; }
                if (player) using (Pen o = new Pen(Accent, 1.8f)) g.DrawEllipse(o, p.X - 11 * s, p.Y - 11 * s, 22 * s, 22 * s);
                if (x.Kind == Kind.Vehicle) { Ground(g, u, p, s, fill, edge, ink); }
                else
                {
                    GraphicsState st = g.Save(); g.TranslateTransform(p.X, p.Y); g.RotateTransform((float)u.Heading); g.ScaleTransform(s, s);
                    if (x.Kind == Kind.Plane) Poly(g, fill, edge, 0, -9, 1.6f, -4, 9, 2, 9, 4, 1.6f, 2, 1.2f, 6, 4, 8.5f, 0, 7.5f, -4, 8.5f, -1.2f, 6, -1.6f, 2, -9, 4, -9, 2, -1.6f, -4);
                    else if (x.Kind == Kind.Helicopter)
                    {
                        Poly(g, fill, edge, 0, -6, 2.6f, -3, 2.4f, 2, 0.8f, 4, 0.8f, 9, -0.8f, 9, -0.8f, 4, -2.4f, 2, -2.6f, -3);
                        using (Pen o = new Pen(Color.FromArgb(230, Edge), 3.4f)) { g.DrawLine(o, -7, -8, 7, 6); g.DrawLine(o, 7, -8, -7, 6); } using (Pen r = new Pen(c, 1.6f)) { g.DrawLine(r, -7, -8, 7, 6); g.DrawLine(r, 7, -8, -7, 6); }
                    }
                    else Poly(g, fill, edge, 0, -10, 3.6f, -4, 3.6f, 8, -3.6f, 8, -3.6f, -4);
                    g.Restore(st);
                }
            }
            if (count > 1 && mpp < 500) using (Font f = new Font("Segoe UI Semibold", 6.5f)) using (SolidBrush b = new SolidBrush(Rim)) using (SolidBrush t = new SolidBrush(TextColor))
            { string n = count.ToString(); SizeF z = g.MeasureString(n, f); g.FillEllipse(b, p.X + 5, p.Y - 15, 12, 12); g.DrawString(n, f, t, p.X + 11 - z.Width / 2, p.Y - 9 - z.Height / 2); }
        }
        static void Poly(Graphics g, Brush b, Pen e, params float[] v)
        {
            PointF[] q = new PointF[v.Length / 2]; for (int i = 0; i < q.Length; i++) q[i] = new PointF(v[2 * i], v[2 * i + 1]); g.FillPolygon(b, q); g.DrawPolygon(e, q);
        }

        // Ground units after the NATO pattern: blue rectangle, red diamond, neutral square, with a sign for the kind of unit.
        void Ground(Graphics g, Unit u, PointF p, float s, Brush fill, Pen edge, Pen ink)
        {
            float w = 9 * s, h = 6 * s; Side side = u.Group.Side;
            if (side == Side.Red) { w = h = 9 * s; PointF[] d = { new PointF(p.X, p.Y - h), new PointF(p.X + w, p.Y), new PointF(p.X, p.Y + h), new PointF(p.X - w, p.Y) }; g.FillPolygon(fill, d); g.DrawPolygon(edge, d); }
            else { if (side == Side.Neutral) w = h = 7 * s; g.FillRectangle(fill, p.X - w, p.Y - h, 2 * w, 2 * h); g.DrawRectangle(edge, p.X - w, p.Y - h, 2 * w, 2 * h); }
            float a = 4.2f * s, b = 2.6f * s;
            switch (u.Class)
            {
                case "Armor": g.DrawEllipse(ink, p.X - a, p.Y - b, 2 * a, 2 * b); break;
                case "Artillery": case "MissilesSS": using (SolidBrush k = new SolidBrush(ink.Color)) g.FillEllipse(k, p.X - b, p.Y - b, 2 * b, 2 * b); break;
                case "AirDefence": g.DrawArc(ink, p.X - a, p.Y - 2.5f * s, 2 * a, 2 * a, 180, 180); break;
                case "Infantry": g.DrawLine(ink, p.X - a, p.Y - b, p.X + a, p.Y + b); g.DrawLine(ink, p.X + a, p.Y - b, p.X - a, p.Y + b); break;
                default: g.DrawLine(ink, p.X - a, p.Y, p.X + a, p.Y); break;
            }
        }

        void Mark(Graphics g, PointF p) { using (Pen k = new Pen(Rim, 5)) g.DrawEllipse(k, p.X - 15, p.Y - 15, 30, 30); using (Pen k = new Pen(Accent, 2.4f)) g.DrawEllipse(k, p.X - 15, p.Y - 15, 30, 30); }

        void LabelGroup(Graphics g, Group x)
        {
            bool sel = x == selected || (selected is Unit && ((Unit)selected).Group == x); PointF p = P(x.Units[0].X, x.Units[0].Z); if (!Near(p, 40)) return;
            if (!sel && (mpp > (x.Flyable ? 700 : 260) || (x.Kind == Kind.Static && mpp > 12))) return;
            string t = On("Labels") ? x.Name : ""; if (On("Types")) t += (t.Length > 0 ? "  ·  " : "") + x.TypeSummary; if (t.Length > 60) t = t.Substring(0, 58) + "...";
            Label_(g, t, new PointF(p.X, p.Y + (x.Kind == Kind.Static ? 4 : 11)), Of(x.Side), sel);
        }

        // Centred text below a point; left out where it would cover another one, unless it is important.
        void Label_(Graphics g, string t, PointF p, Color c, bool always)
        {
            if (t.Length == 0 || !Near(p, 60)) return; Size s = TextRenderer.MeasureText(g, t, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            RectangleF r = new RectangleF(p.X - s.Width / 2f - 3, p.Y, s.Width + 6, s.Height); if (!always) foreach (RectangleF o in taken) if (o.IntersectsWith(r)) return; taken.Add(r);
            using (GraphicsPath q = Theme.Round(r, 4)) using (SolidBrush b = new SolidBrush(Light ? Color.FromArgb(205, 0xFF, 0xFF, 0xFF) : Color.FromArgb(175, 0x14, 0x15, 0x17))) g.FillPath(b, q);
            TextRenderer.DrawText(g, t, Font, new Point((int)r.X + 3, (int)r.Y), c, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        // The licences of the online maps ask for their credit on the map itself.
        void DrawCredit(Graphics g)
        {
            if (background == null || Level == "off" || background.Credit.Length == 0) return; Size s = TextRenderer.MeasureText(background.Credit, Font); int w = Math.Min(s.Width, Width - 8); Rectangle r = new Rectangle(Width - w - 4, Height - 24 - s.Height - 4, w, s.Height + 2);
            using (SolidBrush k = new SolidBrush(Light ? Color.FromArgb(200, 0xFF, 0xFF, 0xFF) : Color.FromArgb(190, 0x14, 0x15, 0x17))) g.FillRectangle(k, r); TextRenderer.DrawText(g, background.Credit, Font, r, TextColor, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        void DrawTip(Graphics g)
        {
            if (hover == null || dragging || hoverAt.IsEmpty) return; string a = hover.ToString(), b = ""; Color c = Theme.Orange; Unit u = hover as Unit; Group x = hover as Group; Field f = hover as Field;
            if (u != null) { b = u.TypeName + (u.Client || u.Player ? "  ·  player slot" : ""); if (u.Group.Name != u.Name) b += "\n" + u.Group.Name; c = Theme.Of(u.Group.Side); }
            if (x != null) { b = x.TypeSummary; c = Theme.Of(x.Side); }
            if (f != null) { b = "Airfield, " + f.Side.ToString().ToLowerInvariant(); c = Theme.Of(f.Side); } if (hover is Zone) b = "Trigger zone";
            Size s1 = TextRenderer.MeasureText(a, Font), s2 = TextRenderer.MeasureText(b, Font); int w = Math.Min(420, Math.Max(s1.Width, s2.Width) + 16), h = s1.Height + s2.Height + 10;
            Rectangle r = new Rectangle(Math.Min(hoverAt.X + 16, Width - w - 4), Math.Min(hoverAt.Y + 16, Height - h - 28), w, h);
            using (GraphicsPath p = Theme.Round(r, 7)) { using (SolidBrush k = new SolidBrush(Color.FromArgb(240, Theme.Panel))) g.FillPath(k, p); using (Pen k = new Pen(Theme.Border)) g.DrawPath(k, p); }
            TextRenderer.DrawText(g, a, Font, new Rectangle(r.X + 6, r.Y + 5, w - 10, s1.Height), c, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis); TextRenderer.DrawText(g, b, Font, new Rectangle(r.X + 6, r.Y + 5 + s1.Height, w - 10, s2.Height), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        // Coordinates at the cursor, messages and the scale.
        void DrawBarBelow(Graphics g)
        {
            Rectangle r = new Rectangle(0, Height - 24, Width, 24); using (SolidBrush b = new SolidBrush(Color.FromArgb(215, Theme.Back))) g.FillRectangle(b, r); string t = "";
            if (!hoverAt.IsEmpty) { double x = XAt(hoverAt.Y), z = ZAt(hoverAt.X); t = mission.Projection != null ? mission.Projection.LatLon(x, z) + "     " + mission.Projection.Mgrs(x, z) : "x " + x.ToString("0") + "  z " + z.ToString("0"); }
            TextRenderer.DrawText(g, t, Font, new Rectangle(10, r.Y, Width / 2, 24), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            string s = Notice.Length == 0 && background != null && Level != "off" ? background.Status : Notice; double len = 1; foreach (double k in new double[] { 1, 2, 5, 10, 20, 50, 100, 200 }) { double m = k * 1852; if (m / mpp > 130) break; len = k; }
            float w = (float)(len * 1852 / mpp); string unit = len + " NM"; if (w > 200) { len = 100; foreach (double k in new double[] { 10, 50, 100, 500, 1000 }) { if (k / mpp > 130) break; len = k; } w = (float)(len / mpp); unit = len + " m"; }
            float x0 = Width - 14 - w; using (Pen k = new Pen(Theme.Text, 1.5f)) { g.DrawLine(k, x0, r.Y + 15, x0 + w, r.Y + 15); g.DrawLine(k, x0, r.Y + 10, x0, r.Y + 15); g.DrawLine(k, x0 + w, r.Y + 10, x0 + w, r.Y + 15); }
            TextRenderer.DrawText(g, unit, Font, new Rectangle((int)x0 - 80, r.Y, 74, 24), Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            TextRenderer.DrawText(g, s, Font, new Rectangle(Width / 2 - 40, r.Y, Math.Max(20, (int)x0 - 90 - Width / 2 + 40), 24), Theme.Orange, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
