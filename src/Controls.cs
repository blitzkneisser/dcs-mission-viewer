// Self-drawn controls for the dark, rounded look (plain WinForms + GDI+, builds with csc of .NET 4.x).
// Theme, RoundPanel, RoundButton, MiniToggle, CaptionButton and Header are the ones of MissionScripting Manager,
// so that both apps look the same. TabBar, ItemList and DetailPanel belong to this app.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MissionViewer
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(0x1A, 0x1B, 0x1E);
        public static readonly Color Panel = Color.FromArgb(0x26, 0x28, 0x2C);
        public static readonly Color Card = Color.FromArgb(0x2E, 0x30, 0x35);
        public static readonly Color CardHover = Color.FromArgb(0x36, 0x38, 0x3E);
        public static readonly Color Field = Color.FromArgb(0x14, 0x15, 0x17);
        public static readonly Color Border = Color.FromArgb(0x3F, 0x42, 0x48);
        public static readonly Color Text = Color.FromArgb(0xE2, 0xE3, 0xE5);
        public static readonly Color Dim = Color.FromArgb(0x96, 0x99, 0x9E);
        public static readonly Color Orange = Color.FromArgb(0xF7, 0x93, 0x1E);
        public static readonly Color OrangeHot = Color.FromArgb(0xFF, 0xA9, 0x45);
        public static readonly Color OrangeDown = Color.FromArgb(0xD8, 0x7A, 0x0E);
        public static readonly Color OrangeDim = Color.FromArgb(0x5E, 0x3E, 0x18);
        public static readonly Color Good = Color.FromArgb(0x7C, 0xC4, 0x6C);
        public static readonly Color Bad = Color.FromArgb(0xFF, 0x6B, 0x5E);
        public static readonly Color Blue = Color.FromArgb(0x5A, 0xA9, 0xF5);
        public static readonly Color Red = Color.FromArgb(0xF0, 0x5C, 0x52);
        public static readonly Color Neutral = Color.FromArgb(0xC9, 0xC6, 0x8A);
        public static Color Of(Side s) { return s == Side.Blue ? Blue : s == Side.Red ? Red : Neutral; }
        public static readonly Color Ink = Color.FromArgb(0x1A, 0x1A, 0x1A);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref int l);
        public static void TabWidth(TextBox t, int dialogUnits) { try { int v = dialogUnits; SendMessage(t.Handle, 0xCB, (IntPtr)1, ref v); t.Invalidate(); } catch { } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        public static void Cue(TextBox t, string text) { try { SendMessage(t.Handle, 0x1501, (IntPtr)1, text); } catch { } }       // grey hint in an empty box

        // Dark mode, no DWM corner rounding (the form clips itself) and dark caption colour (Windows 10 20H1+ / 11; ignored elsewhere).
        public static void StyleWindow(IntPtr h)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
                int round = 1; DwmSetWindowAttribute(h, 33, ref round, 4);           // DWMWA_WINDOW_CORNER_PREFERENCE = DONOTROUND (own 16 px region instead)
                int caption = Back.R | (Back.G << 8) | (Back.B << 16); DwmSetWindowAttribute(h, 35, ref caption, 4);
                int border = Border.R | (Border.G << 8) | (Border.B << 16); DwmSetWindowAttribute(h, 34, ref border, 4);
            }
            catch { }
        }

        // Standard Windows 11 rounding for normal (bordered) windows such as dialogs.
        public static void RoundCorners(IntPtr h) { try { int r = 2; DwmSetWindowAttribute(h, 33, ref r, 4); } catch { } }

        public static void DarkScrollbars(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        // Colour behind a control: the filling of a round panel is not its BackColor.
        public static Color Behind(Control c) { RoundPanel p = c.Parent as RoundPanel; return p != null ? p.Fill : c.Parent != null ? c.Parent.BackColor : Back; }

        // Cuts the corners off a control that lies on the map.
        public static void Clip(Control c, float rad)
        {
            EventHandler h = delegate { if (c.Width < 4 || c.Height < 4) return; using (GraphicsPath p = Round(new RectangleF(0, 0, c.Width, c.Height), rad)) c.Region = new Region(p); };
            c.SizeChanged += h; h(null, null);
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    // Rounded panel: fills a rounded rectangle, children sit inside the padding.
    class RoundPanel : Panel
    {
        public Color Fill = Theme.Panel, Edge = Theme.Border;
        public int Radius = 12;
        public RoundPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Padding = new Padding(10);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outside = Theme.Behind(this);
            e.Graphics.Clear(outside);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
            {
                using (SolidBrush b = new SolidBrush(Fill)) e.Graphics.FillPath(b, p);
                if (Edge != Color.Empty) using (Pen pen = new Pen(Edge)) e.Graphics.DrawPath(pen, p);
            }
        }
    }

    // Rounded flat button with hover / pressed / disabled states.
    class RoundButton : Control
    {
        public bool Primary;
        bool hover, down;
        public RoundButton(string text, bool primary)
        {
            Text = text; Primary = primary; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Font = new Font("Segoe UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = true; Focus(); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Behind(this));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill, edge, fg;
            if (Primary)
            {
                fill = !Enabled ? Theme.OrangeDim : down ? Theme.OrangeDown : hover ? Theme.OrangeHot : Theme.Orange;
                edge = fill; fg = Enabled ? Theme.Ink : Theme.Dim;
            }
            else
            {
                fill = !Enabled ? Theme.Panel : down ? Theme.OrangeDim : hover ? Theme.CardHover : Theme.Card;
                edge = hover && Enabled ? Theme.Orange : Theme.Border; fg = Enabled ? Theme.Text : Theme.Dim;
            }
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f - 2))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(edge, Focused && ShowFocusCues ? 2f : 1f)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // Small switch with a label, e.g. "Check for updates on start".
    class MiniToggle : Control
    {
        bool on, hover;
        public event EventHandler Changed;
        public MiniToggle(string text)
        {
            Text = text; Cursor = Cursors.Hand; Font = new Font("Segoe UI", 8.5f);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + 40, 20);
        }
        public bool On { get { return on; } set { on = value; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); on = !on; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle s = new Rectangle(1, (Height - 14) / 2, 26, 14);
            using (GraphicsPath p = Theme.Round(s, 7))
            {
                using (SolidBrush b = new SolidBrush(on ? (hover ? Theme.OrangeHot : Theme.Orange) : Theme.Field)) g.FillPath(b, p);
                using (Pen pen = new Pen(on ? Theme.Orange : (hover ? Theme.Orange : Theme.Border))) g.DrawPath(pen, p);
            }
            int k = 10; Rectangle knob = new Rectangle(on ? s.Right - k - 2 : s.X + 2, s.Y + 2, k, k);
            using (SolidBrush b = new SolidBrush(on ? Theme.Ink : Theme.Dim)) g.FillEllipse(b, knob);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Text, Font, new Point(s.Right + 6, (Height - Font.Height) / 2), hover ? Theme.Text : Theme.Dim);
        }
    }

    // Row of choices, one of them is active: Full | Muted | Off
    class Segments : Control
    {
        readonly string[] names; int active, hover = -1; public event EventHandler Changed;
        public Segments(params string[] n)
        {
            names = n; Height = 26; Font = new Font("Segoe UI", 8.5f); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        public int Active { get { return active; } set { active = value; Invalidate(); } }
        public void SetText(int i, string t) { names[i] = t; Invalidate(); }
        Rectangle Rect(int i) { return Rectangle.FromLTRB(2 + (Width - 4) * i / names.Length, 2, 2 + (Width - 4) * (i + 1) / names.Length, Height - 2); }
        int At(Point p) { for (int i = 0; i < names.Length; i++) if (Rect(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(e.Location); if (h != hover) { hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); int i = At(e.Location); if (i < 0 || i == active) return; Active = i; if (Changed != null) Changed(this, EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Behind(this)); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12)) { using (SolidBrush b = new SolidBrush(Theme.Field)) g.FillPath(b, p); using (Pen k = new Pen(Theme.Border)) g.DrawPath(k, p); }
            using (GraphicsPath p = Theme.Round(Rect(active), 10)) using (SolidBrush b = new SolidBrush(Theme.Orange)) g.FillPath(b, p);
            for (int i = 0; i < names.Length; i++) TextRenderer.DrawText(g, names[i], Font, Rect(i), i == active ? Theme.Ink : i == hover ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // Minimize / close button of the own title bar.
    class CaptionButton : Control
    {
        readonly bool close, max; bool hover, down;
        public CaptionButton(string kind)           // "close", "max" or "min"
        {
            close = kind == "close"; max = kind == "max"; Size = new Size(34, 28); Cursor = Cursors.Hand; BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hover)
            {
                Color c = close ? (down ? Color.FromArgb(0xB0, 0x20, 0x20) : Color.FromArgb(0xD9, 0x3A, 0x30)) : (down ? Theme.OrangeDim : Theme.CardHover);
                using (GraphicsPath p = Theme.Round(new RectangleF(1, 1, Width - 2, Height - 2), 7)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            }
            Color fg = hover ? Color.White : Theme.Dim;
            float cx = Width / 2f, cy = Height / 2f;
            using (Pen pen = new Pen(fg, 1.6f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (close) { g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5); g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5); }
                else if (max) g.DrawRectangle(pen, cx - 5, cy - 5, 10, 10);
                else g.DrawLine(pen, cx - 6, cy, cx + 6, cy);
            }
        }
    }

    // Header strip = own title bar: icon, title in orange, subtitle, thin orange line below; drag moves the window.
    class Header : Control
    {
        string sub = ""; public int SubRight = 600;                 // the subtitle ends here, buttons follow
        public string Sub { get { return sub; } set { sub = value; Invalidate(); } }
        public int Radius = 16;
        public event EventHandler DoubleClicked;
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public static void Drag(Form f) { ReleaseCapture(); SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }       // WM_NCLBUTTONDOWN, HTCAPTION

        public Header() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); Height = 74; BackColor = Theme.Panel; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Form f = FindForm();
            if (e.Clicks == 2) { if (e.Button == MouseButtons.Left && DoubleClicked != null) DoubleClicked(this, EventArgs.Empty); return; }
            if (e.Button == MouseButtons.Left && f != null) Drag(f);
        }

        // Let the window's resize border through at the top, left and right edge.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                Point p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                if (p.Y < 6 || p.X < 6 || p.X > Width - 6) { m.Result = (IntPtr)(-1); return; } // HTTRANSPARENT
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = new GraphicsPath())
            {
                float d = Radius * 2;
                if (Radius > 0) { p.AddArc(0, 0, d, d, 180, 90); p.AddArc(Width - d - 1, 0, d, d, 270, 90); } else p.AddLine(0, 0, Width, 0);
                p.AddLine(Width - 1, Height, 0, Height); p.CloseFigure();
                using (SolidBrush b = new SolidBrush(BackColor)) g.FillPath(b, p);
            }
            g.SmoothingMode = SmoothingMode.None;
            Icon ico = FindForm() != null ? FindForm().Icon : null;
            int x = 18;
            if (ico != null) using (Icon i = new Icon(ico, 40, 40)) { g.DrawIcon(i, new Rectangle(20, 16, 40, 40)); x = 70; }
            using (Font f = new Font("Segoe UI Semibold", 15f))
                TextRenderer.DrawText(g, "DCS MISSION VIEWER", f, new Point(x - 2, 12), Theme.Orange);
            using (Font f = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g, Sub, f, new Rectangle(x, 42, Math.Max(10, SubRight - x), 20), Theme.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (SolidBrush b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, 0, Height - 2, Width, 2);
        }
    }

    // Row of tabs; the active one has an orange line.
    class TabBar : Control
    {
        readonly string[] tabs; int active, hover = -1;
        public event EventHandler Changed;
        public TabBar(params string[] names)
        {
            tabs = names; Height = 30; Font = new Font("Segoe UI Semibold", 8.5f); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        public int Active { get { return active; } set { if (active == value) return; active = value; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); } }
        public void SetText(int i, string t) { tabs[i] = t; Invalidate(); }
        // As wide as their text needs, the rest is shared
        Rectangle Rect(int i)
        {
            int sum = 0, before = 0, own = 0; for (int k = 0; k < tabs.Length; k++) { int w = TextRenderer.MeasureText(tabs[k], Font, Size.Empty, TextFormatFlags.NoPadding).Width + 6; if (k < i) before += w; if (k == i) own = w; sum += w; }
            return Rectangle.FromLTRB(Width * before / sum, 0, Width * (before + own) / sum, Height);
        }
        int At(Point p) { for (int i = 0; i < tabs.Length; i++) if (Rect(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(e.Location); if (h != hover) { hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); int i = At(e.Location); if (i >= 0) Active = i; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Behind(this));
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            for (int i = 0; i < tabs.Length; i++)
            {
                Rectangle r = Rect(i);
                TextRenderer.DrawText(g, tabs[i], Font, r, i == active ? Theme.Orange : i == hover ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (i == active) using (SolidBrush b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, r.X + 4, Height - 2, r.Width - 8, 2);
            }
        }
    }

    // Base of the two scrolling panels: wheel, thin scroll bar on the right.
    abstract class ScrollArea : Control
    {
        protected int Offset, Total; bool drag; int dragY, dragOffset;
        protected ScrollArea()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Panel; Font = new Font("Segoe UI", 9f);
        }
        protected int Inner { get { return Width - 10; } }
        protected void Clamp() { Offset = Math.Max(0, Math.Min(Offset, Total - Height)); }
        public void ScrollTo(int o) { Offset = o; Clamp(); Invalidate(); }
        Rectangle Bar { get { if (Total <= Height || Height < 1) return Rectangle.Empty; int h = Math.Max(24, (int)((long)Height * Height / Total)); return new Rectangle(Width - 7, (int)((long)(Height - h) * Offset / (Total - Height)), 5, h); } }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(Offset - e.Delta * 60 / 120); OnMouseMove(e); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Form f = FindForm(); if (f != null && f.ContainsFocus && !(f.ActiveControl is TextBox)) Focus(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); Rectangle b = Bar;
            if (e.Button == MouseButtons.Left && !b.IsEmpty && e.X >= Width - 10)
            {
                if (e.Y < b.Y || e.Y > b.Bottom) ScrollTo((int)((long)(e.Y - b.Height / 2) * (Total - Height) / Math.Max(1, Height - b.Height)));
                drag = true; dragY = e.Y; dragOffset = Offset; return;
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag) { Rectangle b = Bar; if (!b.IsEmpty) ScrollTo(dragOffset + (int)((long)(e.Y - dragY) * (Total - Height) / Math.Max(1, Height - b.Height))); return; }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Clamp(); }
        protected void DrawBar(Graphics g)
        {
            Rectangle b = Bar; if (b.IsEmpty) return; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(b, 2.5f)) using (SolidBrush s = new SolidBrush(drag ? Theme.Orange : Color.FromArgb(0x5A, 0x5D, 0x64))) g.FillPath(s, p);
            g.SmoothingMode = SmoothingMode.None;
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    }

    class ListItem { public string Header, Title = "", Sub = "", Tag = ""; public object Value; public Color Dot = Color.Empty; public int Children; }

    // Long list with headers that can be folded; draws only the visible rows.
    class ItemList : ScrollArea
    {
        const int RowH = 40, HeadH = 28;
        List<ListItem> all = new List<ListItem>(); readonly List<ListItem> shown = new List<ListItem>(); readonly List<int> tops = new List<int>();
        readonly HashSet<string> closed = new HashSet<string>(); int hover = -1; object selected; public string Empty = "";
        public event EventHandler Picked, Opened;             // one click, double click
        public object Selected { get { return selected; } }

        public void SetItems(List<ListItem> items) { all = items; Offset = 0; Layout_(); }
        void Layout_()
        {
            shown.Clear(); tops.Clear(); int y = 0; bool skip = false;
            foreach (ListItem i in all)
            {
                if (i.Header != null) skip = closed.Contains(i.Header); else if (skip) continue;
                shown.Add(i); tops.Add(y); y += i.Header != null ? HeadH : RowH;
            }
            Total = y; hover = -1; Clamp(); Invalidate();
        }
        public void Select(object o, bool scroll)
        {
            selected = o; if (scroll && o != null)
            {
                string head = null; foreach (ListItem i in all) { if (i.Header != null) head = i.Header; else if (i.Value == o) { if (head != null && closed.Remove(head)) Layout_(); break; } }
                for (int k = 0; k < shown.Count; k++) if (shown[k].Header == null && shown[k].Value == o) { if (tops[k] < Offset || tops[k] + RowH > Offset + Height) ScrollTo(tops[k] - Height / 3); break; }
            }
            Invalidate();
        }
        int At(int y) { y += Offset; int a = 0, b = shown.Count - 1; while (a < b) { int c = (a + b + 1) / 2; if (tops[c] <= y) a = c; else b = c - 1; } return shown.Count > 0 && y >= 0 && y < Total ? a : -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(e.Y); if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (e.Button != MouseButtons.Left || (Total > Height && e.X >= Width - 10)) return;
            int i = At(e.Y); if (i < 0) return; ListItem it = shown[i];
            if (it.Header != null) { if (!closed.Remove(it.Header)) closed.Add(it.Header); Layout_(); return; }
            selected = it.Value; Invalidate(); if (e.Clicks == 2) { if (Opened != null) Opened(this, EventArgs.Empty); } else if (Picked != null) Picked(this, EventArgs.Empty);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); int step = e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : 0;
            if (e.KeyCode == Keys.Enter && Opened != null && selected != null) Opened(this, EventArgs.Empty);
            if (step == 0) return; int k = -1; for (int i = 0; i < shown.Count; i++) if (shown[i].Header == null && shown[i].Value == selected) { k = i; break; }
            for (k += step; k >= 0 && k < shown.Count; k += step) if (shown[k].Header == null) { Select(shown[k].Value, true); if (Picked != null) Picked(this, EventArgs.Empty); return; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor);
            if (shown.Count == 0) { TextRenderer.DrawText(g, Empty, Font, new Rectangle(12, 14, Width - 24, 80), Theme.Dim, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix); return; }
            using (Font bold = new Font("Segoe UI Semibold", 9f)) using (Font small = new Font("Segoe UI", 8f)) using (Font tiny = new Font("Segoe UI Semibold", 7f))
                for (int i = Math.Max(0, At(0)); i < shown.Count && tops[i] < Offset + Height; i++)
                {
                    ListItem it = shown[i]; int y = tops[i] - Offset;
                    if (it.Header != null)
                    {
                        bool c = closed.Contains(it.Header); g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (SolidBrush b = new SolidBrush(Theme.Dim)) g.FillPolygon(b, c ? new Point[] { new Point(8, y + 10), new Point(13, y + 14), new Point(8, y + 18) } : new Point[] { new Point(6, y + 12), new Point(15, y + 12), new Point(10, y + 17) });
                        g.SmoothingMode = SmoothingMode.None;
                        TextRenderer.DrawText(g, it.Header, tiny, new Rectangle(20, y, Inner - 60, HeadH), i == hover ? Theme.Text : it.Dot.IsEmpty ? Theme.Orange : it.Dot, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        TextRenderer.DrawText(g, it.Children.ToString(), tiny, new Rectangle(Inner - 50, y, 46, HeadH), Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Right); continue;
                    }
                    bool sel = it.Value == selected;
                    if (sel || i == hover)
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (GraphicsPath p = Theme.Round(new RectangleF(3, y + 1, Inner - 5, RowH - 3), 8))
                        { using (SolidBrush b = new SolidBrush(sel ? Theme.CardHover : Theme.Card)) g.FillPath(b, p); if (sel) using (Pen pen = new Pen(Theme.Orange, 1.4f)) g.DrawPath(pen, p); }
                        g.SmoothingMode = SmoothingMode.None;
                    }
                    int x = 12;
                    if (!it.Dot.IsEmpty) { g.SmoothingMode = SmoothingMode.AntiAlias; using (SolidBrush b = new SolidBrush(it.Dot)) g.FillEllipse(b, 11, y + 10, 8, 8); g.SmoothingMode = SmoothingMode.None; x = 24; }
                    int w = Inner - x - 6;
                    if (it.Tag.Length > 0)
                    {
                        int tw = TextRenderer.MeasureText(it.Tag, tiny).Width + 6; Rectangle r = new Rectangle(Inner - tw - 6, y + 6, tw, 14); g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (GraphicsPath p = Theme.Round(r, 7)) using (Pen pen = new Pen(Theme.Orange)) g.DrawPath(pen, p); g.SmoothingMode = SmoothingMode.None;
                        TextRenderer.DrawText(g, it.Tag, tiny, r, Theme.Orange, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix); w -= tw + 6;
                    }
                    TextRenderer.DrawText(g, it.Title, bold, new Rectangle(x, y + 4, w, 18), Theme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, it.Sub, small, new Rectangle(x, y + 20, Inner - x - 6, 16), Theme.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            DrawBar(g);
        }
    }

    // Details of one object: title, then sections that can be folded. Which sections are closed is remembered per title.
    class DetailPanel : ScrollArea
    {
        class Line { public int Y, H; public Section Sec; public Row Row; }
        Card card; readonly List<Line> lines = new List<Line>(); int hover = -1, laidOut = -1;
        public readonly Dictionary<string, bool> Closed = new Dictionary<string, bool>();
        public string Empty = ""; public event EventHandler FoldChanged; public event Action<object> LinkClicked; public event Action<string> Copied;
        const int LabelW = 116, HeadH = 30; const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
        readonly Font bold = new Font("Segoe UI Semibold", 9f), big = new Font("Segoe UI Semibold", 12f), head = new Font("Segoe UI Semibold", 8f);

        // "Units in the group (4)" and "Conditions (2)" fold together with other counts
        static string KeyOf(Section s) { int i = s.Title.IndexOf(" ("); return i > 0 ? s.Title.Substring(0, i) : s.Title; }
        bool IsClosed(Section s) { bool c; return Closed.TryGetValue(KeyOf(s), out c) ? c : s.ClosedAtFirst; }
        public Card Card { get { return card; } set { card = value; Offset = 0; laidOut = -1; hover = -1; Invalidate(); } }

        int TitleH() { return 14 + Math.Min(66, TextRenderer.MeasureText(card.Title, big, new Size(Inner - 28, 0), Wrap).Height) + 2 + Math.Min(50, TextRenderer.MeasureText(card.Sub.Length == 0 ? " " : card.Sub, Font, new Size(Inner - 28, 0), Wrap).Height) + 10; }
        int TextH(string s, Font f, int w) { return Math.Max(17, TextRenderer.MeasureText(s, f, new Size(w, 0), Wrap).Height); }

        void DoLayout()
        {
            lines.Clear(); laidOut = Width; if (card == null) { Total = 0; return; }
            int y = TitleH();
            foreach (Section s in card.Sections)
            {
                Line l = new Line(); l.Sec = s; l.Y = y; l.H = HeadH; lines.Add(l); y += HeadH; if (IsClosed(s)) continue;
                foreach (Row r in s.Rows)
                {
                    l = new Line(); l.Sec = s; l.Row = r; l.Y = y;
                    if (r.Label == "#") l.H = 24;
                    else if (r.Wide) l.H = (r.Label.Length > 0 ? 17 : 0) + TextH(r.Value, Font, Inner - 28) + 7;
                    else l.H = TextH(r.Value, Font, Inner - LabelW - 20) + 4;
                    lines.Add(l); y += l.H;
                }
                y += 6;
            }
            Total = y + 10; Clamp();
        }
        protected override void OnSizeChanged(EventArgs e) { laidOut = -1; base.OnSizeChanged(e); }

        int At(int y) { y += Offset; for (int i = 0; i < lines.Count; i++) if (y >= lines[i].Y && y < lines[i].Y + lines[i].H) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); int h = At(e.Y); if (h == hover) return; hover = h;
            Cursor = h >= 0 && (lines[h].Row == null || lines[h].Row.Link != null) ? Cursors.Hand : Cursors.Default; Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (Total > Height && e.X >= Width - 10) return; int i = At(e.Y); if (i < 0) return; Line l = lines[i];
            if (e.Button == MouseButtons.Right) { if (l.Row != null) try { Clipboard.SetText(l.Row.Value); if (Copied != null) Copied(l.Row.Value); } catch { } return; }
            if (e.Button != MouseButtons.Left) return;
            if (l.Row == null) { Closed[KeyOf(l.Sec)] = !IsClosed(l.Sec); laidOut = -1; Invalidate(); if (FoldChanged != null) FoldChanged(this, EventArgs.Empty); }
            else if (l.Row.Link != null && LinkClicked != null) LinkClicked(l.Row.Link);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor);
            if (card == null) { TextRenderer.DrawText(g, Empty, Font, new Rectangle(14, 16, Width - 28, Height - 20), Theme.Dim, Wrap); return; }
            if (laidOut != Width) DoLayout();
            int y = -Offset, w = Inner - 28;
            if (y + 140 > 0)
            {
                int th = Math.Min(66, TextRenderer.MeasureText(card.Title, big, new Size(w, 0), Wrap).Height);
                TextRenderer.DrawText(g, card.Title, big, new Rectangle(14, y + 12, w, th), card.Side.HasValue ? Theme.Of(card.Side.Value) : Theme.Orange, Wrap | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, card.Sub, Font, new Rectangle(14, y + 14 + th, w, 50), Theme.Text, Wrap | TextFormatFlags.EndEllipsis);
            }
            for (int i = 0; i < lines.Count; i++)
            {
                Line l = lines[i]; int t = l.Y - Offset; if (t + l.H < 0) continue; if (t > Height) break;
                if (l.Row == null)
                {
                    using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 10, t, Inner - 4, t);
                    bool c = IsClosed(l.Sec); g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush b = new SolidBrush(i == hover ? Theme.Orange : Theme.Dim)) g.FillPolygon(b, c ? new Point[] { new Point(16, t + 11), new Point(21, t + 15), new Point(16, t + 19) } : new Point[] { new Point(14, t + 13), new Point(23, t + 13), new Point(18, t + 18) });
                    g.SmoothingMode = SmoothingMode.None;
                    TextRenderer.DrawText(g, l.Sec.Title.ToUpperInvariant(), head, new Rectangle(28, t, Inner - 40, HeadH), i == hover ? Theme.Text : Theme.Orange, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis); continue;
                }
                Row r = l.Row; Color fg = r.Link != null ? (i == hover ? Theme.OrangeHot : Theme.Orange) : Theme.Text;
                if (r.Label == "#") TextRenderer.DrawText(g, r.Value, bold, new Rectangle(14, t + 5, w, 18), Theme.Good, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                else if (r.Wide)
                {
                    int o = 0; if (r.Label.Length > 0) { TextRenderer.DrawText(g, r.Label, Font, new Rectangle(14, t, w, 17), Theme.Dim, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis); o = 17; }
                    TextRenderer.DrawText(g, r.Value, Font, new Rectangle(14, t + o, w, l.H - o), fg, Wrap);
                }
                else
                {
                    TextRenderer.DrawText(g, r.Label, Font, new Rectangle(14, t, LabelW - 4, 17), Theme.Dim, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(g, r.Value, Font, new Rectangle(14 + LabelW, t, Inner - LabelW - 20, l.H), fg, Wrap);
                }
            }
            DrawBar(g);
        }
    }
}
