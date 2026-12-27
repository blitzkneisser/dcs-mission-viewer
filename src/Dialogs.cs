// FramedForm: borderless window with round corners, resize border and shadow (as in MissionScripting Manager, plus maximise).
// ContentDialog: shows a script, a text or a picture of the mission.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MissionViewer
{
    public class FramedForm : Form
    {
        protected const int CornerRadius = 16, Grip = 6;

        public FramedForm()
        {
            FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None; Font = new Font("Segoe UI", 9.5f);
            BackColor = Theme.Back; ForeColor = Theme.Text; Padding = new Padding(1); DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true);
            try { Icon = new Icon(typeof(FramedForm).Assembly.GetManifestResourceStream("app.ico")); } catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;                      // CS_DROPSHADOW
                cp.Style |= 0x20000 | 0x10000 | 0x80000;       // WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU
                return cp;
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width > 0 && Height > 0)
            {
                Region old = Region;
                if (WindowState == FormWindowState.Maximized) Region = null;
                else using (GraphicsPath p = new GraphicsPath())
                {
                    int d = CornerRadius * 2, w = Width, h = Height; p.AddArc(0, 0, d, d, 180, 90); p.AddArc(w - d, 0, d, d, 270, 90); p.AddArc(w - d, h - d, d, d, 0, 90); p.AddArc(0, h - d, d, d, 90, 90); p.CloseFigure();
                    Region = new Region(p);
                }
                if (old != null) old.Dispose();
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (WindowState == FormWindowState.Maximized) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), CornerRadius - 0.5f)) using (Pen pen = new Pen(Theme.Border, 1.2f)) e.Graphics.DrawPath(pen, p);
        }

        [StructLayout(LayoutKind.Sequential)] struct MinMax { public Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x24)                                 // WM_GETMINMAXINFO: a maximised window leaves the taskbar free
            {
                base.WndProc(ref m); Screen s = Screen.FromHandle(Handle); MinMax i = (MinMax)Marshal.PtrToStructure(m.LParam, typeof(MinMax));
                i.MaxPosition = new Point(s.WorkingArea.X - s.Bounds.X, s.WorkingArea.Y - s.Bounds.Y); i.MaxSize = new Point(s.WorkingArea.Width, s.WorkingArea.Height);
                Marshal.StructureToPtr(i, m.LParam, false); return;
            }
            base.WndProc(ref m);
            if (m.Msg == 0x84 && (int)m.Result == 1 && WindowState == FormWindowState.Normal)   // WM_NCHITTEST on the client area
            {
                Point p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                bool l = p.X < Grip, r = p.X >= ClientSize.Width - Grip, t = p.Y < Grip, b = p.Y >= ClientSize.Height - Grip;
                int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;
                if (hit != 0) m.Result = (IntPtr)hit;
            }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(Handle); }
    }

    class ContentDialog : FramedForm
    {
        readonly TextBox box = new TextBox();

        public static string SizeText(long n) { return n >= 1 << 20 ? (n / 1048576.0).ToString("0.0") + " MB" : n >= 1024 ? n / 1024 + " KB" : n + " bytes"; }
        public static string Describe(Entry e) { return KindOf(e.Path) + ", " + SizeText(e.Size); }
        public static string KindOf(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".lua": return "Script"; case ".ogg": case ".wav": case ".mp3": return "Sound";
                case ".png": case ".jpg": case ".jpeg": case ".bmp": case ".gif": return "Picture"; case ".txt": case ".md": case ".json": case ".xml": case ".cfg": return "Text";
                case "": return "Mission data"; default: return "File";
            }
        }

        // data = file content (offers "Save as"), or null for a text from the mission
        public ContentDialog(string title, string sub, string text, byte[] data, string fileName)
        {
            Text = title; ClientSize = new Size(860, 620); MinimumSize = new Size(420, 260); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
            Label t = new Label(); t.Text = title; t.UseMnemonic = false; t.AutoEllipsis = true; t.ForeColor = Theme.Orange; t.Font = new Font("Segoe UI Semibold", 12f); t.Bounds = new Rectangle(20, 14, 760, 24); t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Label s = new Label(); s.Text = sub; s.UseMnemonic = false; s.AutoEllipsis = true; s.ForeColor = Theme.Dim; s.Font = new Font("Segoe UI", 9f); s.Bounds = new Rectangle(21, 38, 760, 18); s.Anchor = t.Anchor;
            CaptionButton x = new CaptionButton("close"); x.BackColor = Theme.Back; x.Location = new Point(812, 12); x.Anchor = AnchorStyles.Top | AnchorStyles.Right; x.Click += delegate { Close(); };
            RoundPanel p = new RoundPanel(); p.Fill = Theme.Field; p.Bounds = new Rectangle(20, 64, 820, 492); p.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; p.Padding = new Padding(12, 10, 6, 8);
            Image img = null;
            if (text == null && data != null) try { img = Image.FromStream(new MemoryStream(data)); } catch { }
            if (img != null) { PictureBox b = new PictureBox(); b.Dock = DockStyle.Fill; b.SizeMode = PictureBoxSizeMode.Zoom; b.Image = img; b.BackColor = Theme.Field; p.Controls.Add(b); s.Text += "  ·  " + img.Width + " x " + img.Height; }
            else
            {
                box.Multiline = true; box.ReadOnly = true; box.ScrollBars = ScrollBars.Both; box.WordWrap = false; box.MaxLength = 0; box.Font = new Font("Consolas", 9.5f); box.BorderStyle = BorderStyle.None; box.Dock = DockStyle.Fill;
                box.BackColor = Theme.Field; box.ForeColor = Color.FromArgb(0xC8, 0xCC, 0xD0); p.Controls.Add(box);
                box.Text = (text ?? "This kind of file cannot be shown here. \"Save as...\" writes it to a folder of your choice.").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
            }
            RoundButton close = new RoundButton("Close", true), copy = new RoundButton("Copy all", false), save = new RoundButton("Save as...", false);
            close.Bounds = new Rectangle(740, 568, 100, 36); copy.Bounds = new Rectangle(630, 568, 100, 36); save.Bounds = new Rectangle(text == null ? 630 : 520, 568, 100, 36);
            foreach (RoundButton b in new RoundButton[] { close, copy, save }) { b.Anchor = AnchorStyles.Bottom | AnchorStyles.Right; Controls.Add(b); }
            copy.Visible = text != null; save.Visible = data != null;
            close.Click += delegate { Close(); }; copy.Click += delegate { try { Clipboard.SetText(text.Length == 0 ? " " : text); } catch { } };
            save.Click += delegate
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.FileName = fileName; d.Filter = "All files (*.*)|*.*"; if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { File.WriteAllBytes(d.FileName, data); } catch (Exception e) { MessageBox.Show(this, "The file could not be saved:\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            };
            Controls.AddRange(new Control[] { t, s, x, p });
            MouseEventHandler move = delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Header.Drag(this); }; t.MouseDown += move; s.MouseDown += move; MouseDown += move;
            FormClosed += delegate { if (img != null) img.Dispose(); };
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.DarkScrollbars(box); Theme.TabWidth(box, 16); box.Select(0, 0); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) Close(); }

        public static ContentDialog For(Mission m, Entry e)
        {
            byte[] d = m.Read(e.Path) ?? new byte[0]; string k = KindOf(e.Path);
            bool text = k == "Script" || k == "Text" || k == "Mission data";
            return new ContentDialog(e.FileName, e.Path + "  ·  " + Describe(e), text ? Encoding.UTF8.GetString(d).TrimStart('\uFEFF') : null, d, e.FileName);
        }
    }
}
