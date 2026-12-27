// "Support" button of the header and its window: why support helps, and the two pages for it.
// Shared by MissionScripting Manager, Mission Viewer and Loadout Manager: the files differ only in the namespace, change all three together.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace MissionViewer
{
    class SupportDialog : Form
    {
        public const string KoFi = "https://ko-fi.com/blitzkneisser", Coffee = "https://buymeacoffee.com/blitzkneisser";
        public const string Message = "This app is free. If you like it, you can support my work with a small tip.\n\n" +
            "The money pays for my AI subscriptions. They make it possible for me to write new tools and missions for DCS World.\n\n" +
            "Thank you, and have fun flying!";
        public static Action<string> Open = delegate(string url) { Process.Start(url); };      // the browser; the tests put their own in

        // The button for the header. It never opens anything by itself: the window appears only after a click.
        public static RoundButton HeaderButton(Form owner)
        {
            RoundButton b = new RoundButton("\u2665 Support", false); b.Size = new Size(84, 28); b.Font = new Font("Segoe UI", 9f); b.BackColor = Theme.Panel;
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right; b.Click += delegate { using (SupportDialog d = new SupportDialog()) d.ShowDialog(owner); }; return b;
        }

        // Keeps the button left of the other buttons, also when the update button appears.
        public static void Place(RoundButton b, Control update, int right)
        {
            EventHandler h = delegate { b.Location = new Point((update.Visible ? update.Left : right + update.Parent.Width) - b.Width - 6, update.Top + (update.Height - b.Height) / 2); };
            update.VisibleChanged += h; b.VisibleChanged += h; h(null, null);
        }

        public SupportDialog()
        {
            const int W = 480; Text = "Support"; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; KeyPreview = true; BackColor = Theme.Back; ForeColor = Theme.Text; Font = new Font("Segoe UI", 10f);
            try { Icon = new Icon(typeof(SupportDialog).Assembly.GetManifestResourceStream("app.ico")); } catch { }
            int h = TextRenderer.MeasureText(Message, Font, new Size(W - 52, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 8; ClientSize = new Size(W, h + 156);
            Label title = new Label(); title.Text = "SUPPORT NEW TOOLS AND MISSIONS"; title.ForeColor = Theme.Orange; title.Font = new Font("Segoe UI Semibold", 13f); title.Bounds = new Rectangle(21, 16, W - 42, 28);
            Label text = new Label(); text.Text = Message; text.UseMnemonic = false; text.Bounds = new Rectangle(23, 54, W - 46, h);
            Controls.Add(title); Controls.Add(text); AddLink("Ko-fi", KoFi, 24, h + 72); AddLink("Buy Me a Coffee", Coffee, 246, h + 72);
        }

        void AddLink(string name, string url, int x, int y)
        {
            RoundButton b = new RoundButton(name, true); b.Bounds = new Rectangle(x, y, 210, 38);
            Label l = new Label(); l.Text = url.Substring("https://".Length); l.ForeColor = Theme.Dim; l.Font = new Font("Segoe UI", 8.5f); l.TextAlign = ContentAlignment.TopCenter; l.Bounds = new Rectangle(x - 10, y + 44, 230, 20);
            b.Click += delegate
            {
                try { Open(url); } catch (Exception e) { MessageBox.Show(this, "The browser could not be opened: " + e.Message + "\n\nThe address is " + url, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
            };
            Controls.Add(b); Controls.Add(l);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(Handle); Theme.RoundCorners(Handle); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) Close(); }
    }
}
