using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Stickies_Window
{
    // Notes Overview: every note as a stack of colored cards, newest on top.
    // Type to filter, Up / Down to move, Enter (or a click) opens the note, Esc closes.
    class OverviewForm : Form
    {
        static OverviewForm current;

        readonly TextBox search = new TextBox();
        readonly ListBox list = new ListBox();
        readonly Label hint = new Label();
        List<NoteForm> shown = new List<NoteForm>();

        static int S(int v) { return NoteForm.S(v); }

        // Opens the overview, or brings it back if it is already open
        public static void ShowOverview()
        {
            if (current == null || current.IsDisposed) current = new OverviewForm();
            current.Reload();
            current.Show();
            current.TopMost = true;
            current.Activate();
            current.search.Focus();
            current.search.SelectAll();
        }

        OverviewForm()
        {
            Text = "Notes Overview";
            Icon = NoteManager.AppIcon;
            ShowInTaskbar = false;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            BackColor = Color.FromArgb(0xF4, 0xF1, 0xEC);
            MinimumSize = new Size(S(280), S(300));
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(S(380), Math.Min(S(600), wa.Height - S(40)));
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);

            search.Font = new Font("Segoe UI", 10.5f);
            search.BorderStyle = BorderStyle.FixedSingle;
            search.TextChanged += (s, e) => Reload();

            hint.Text = "Type to filter  \u00B7  \u2191\u2193 move  \u00B7  Enter open  \u00B7  Esc close";
            hint.ForeColor = Color.FromArgb(0x80, 0x78, 0x70);
            hint.Font = new Font("Segoe UI", 8.5f);
            hint.TextAlign = ContentAlignment.MiddleLeft;

            list.DrawMode = DrawMode.OwnerDrawVariable;
            list.BorderStyle = BorderStyle.None;
            list.BackColor = BackColor;
            list.IntegralHeight = false;
            list.MeasureItem += (s, e) => e.ItemHeight = S(86);
            list.DrawItem += DrawCard;
            list.MouseClick += (s, e) =>
            {
                int i = list.IndexFromPoint(e.Location);
                if (i >= 0) OpenAt(i);
            };

            Controls.AddRange(new Control[] { search, hint, list });
            Resize += (s, e) => LayoutParts();
            LayoutParts();
        }

        void LayoutParts()
        {
            int pad = S(10);
            search.SetBounds(pad, pad, ClientSize.Width - pad * 2, S(28));
            hint.SetBounds(pad, search.Bottom + S(2), ClientSize.Width - pad * 2, S(20));
            list.SetBounds(pad, hint.Bottom + S(4), ClientSize.Width - pad * 2, ClientSize.Height - hint.Bottom - S(4) - pad);
        }

        void Reload()
        {
            string q = search.Text.Trim();
            shown = NoteManager.Instance.AllNotes
                .Where(n => q.Length == 0 || n.PlainText.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                .OrderByDescending(n => n.Data.Created)
                .ToList();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var n in shown) list.Items.Add(n);
            list.EndUpdate();
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            Text = "Notes Overview (" + shown.Count + ")";
        }

        void OpenAt(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            NoteForm n = shown[i];
            Hide();
            if (!n.IsDisposed)
            {
                n.RestoreNote();
                n.FocusText();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: Hide(); return true;
                case Keys.Enter: OpenAt(list.SelectedIndex); return true;
                case Keys.Down:
                    if (list.Items.Count > 0) list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1);
                    return true;
                case Keys.Up:
                    if (list.Items.Count > 0) list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Closing only hides it, so it opens instantly next time
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            TopMost = false;
        }

        // One note as a card: its color, first line in bold, the next lines, and a small status line
        void DrawCard(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= shown.Count) return;
            NoteForm n = shown[e.Index];
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(list.BackColor)) g.FillRectangle(bg, e.Bounds);
            if (n.IsDisposed) return;

            Rectangle r = new Rectangle(e.Bounds.X + S(2), e.Bounds.Y + S(4), e.Bounds.Width - S(5), e.Bounds.Height - S(8));
            Color fill = Palette.For(n.Data);
            Color ink = n.DefaultText;
            bool sel = (e.State & DrawItemState.Selected) != 0;

            using (var path = NoteForm.RoundRect(r, S(8)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(sel ? Color.FromArgb(0x3A, 0x35, 0x30) : Color.FromArgb(40, 0, 0, 0), sel ? S(2) : 1))
                    g.DrawPath(p, path);
            }

            string[] lines = n.PlainText.Replace("\r", "").Split('\n')
                .Select(l => l.Trim()).Where(l => l.Length > 0).Take(3).ToArray();
            string title = lines.Length > 0 ? lines[0] : "(empty note)";
            string rest = string.Join("   ", lines.Skip(1).ToArray());

            int x = r.X + S(12), w = r.Width - S(24);
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            using (var fTitle = new Font("Segoe UI Semibold", 10.5f))
            using (var fBody = new Font("Segoe UI", 9.5f))
            using (var fMeta = new Font("Segoe UI", 8f))
            {
                TextRenderer.DrawText(g, title, fTitle, new Rectangle(x, r.Y + S(8), w, S(22)), ink, flags);
                TextRenderer.DrawText(g, rest, fBody, new Rectangle(x, r.Y + S(31), w, S(20)), ink, flags);

                var meta = new List<string>();
                meta.Add(n.Data.Created.ToString("MMM d, HH:mm"));
                if (n.Data.OnTop) meta.Add("on top");
                if (n.IsMinimized) meta.Add("minimized");
                if (n.Data.Collapsed) meta.Add("collapsed");
                if (n.Data.Ink != null && n.Data.Ink.Count > 0) meta.Add("drawing");
                Color metaInk = Color.FromArgb(150, ink);
                TextRenderer.DrawText(g, string.Join("  \u00B7  ", meta.ToArray()), fMeta,
                    new Rectangle(x, r.Bottom - S(22), w, S(18)), metaInk, flags);
            }
        }
    }
}
