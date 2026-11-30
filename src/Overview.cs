using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Stickies_Window
{
    // Notes Overview, iOS style: a frosted-glass panel that slides down from the top of the screen.
    // The glass blurs and tints with whatever is behind it (Windows acrylic). Every note is a card in its own
    // color, newest first; the cards float in one after another.
    //   Type to search all notes (Chinese works too), Up / Down to move, Enter or a click opens, Esc closes.
    class OverviewForm : Form
    {
        static OverviewForm current;

        // ---------- Windows plumbing ----------
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; public POINT(int a, int b) { x = a; y = b; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int AccentState, AccentFlags, GradientColor, AnimationId; }
        [StructLayout(LayoutKind.Sequential)] struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }

        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, ULW_ALPHA = 2;

        static int S(int v) { return NoteForm.S(v); }

        // ---------- state ----------
        readonly Timer tick = new Timer();
        List<NoteForm> shown = new List<NoteForm>();
        string query = "";
        int selected, hover = -1;
        float scroll, scrollTarget;
        float open;                  // 0 = hidden, 1 = fully shown
        bool closing;
        DateTime animStart;
        bool caretOn = true;
        DateTime caretAt = DateTime.Now;
        bool dirty = true;
        int W, H, R;
        Point home;                  // where the panel rests

        static readonly Color Ink = Color.FromArgb(0x1C, 0x1C, 0x1E);
        static readonly Color Soft = Color.FromArgb(0x6E, 0x6E, 0x73);

        public static bool IsOpen { get { return current != null && !current.IsDisposed && current.Visible && !current.closing; } }

        public static void ShowOverview()
        {
            if (current == null || current.IsDisposed) current = new OverviewForm();
            current.Open();
        }

        OverviewForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            KeyPreview = true;
            Text = "Notes Overview";
            tick.Interval = 15;
            tick.Tick += (s, e) => Step();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        // ---------- opening and closing (with motion) ----------
        void Open()
        {
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            W = S(400);
            H = Math.Min(S(580), wa.Height - S(60));
            R = S(22);
            home = new Point(wa.Left + (wa.Width - W) / 2, wa.Top + S(14));
            query = "";
            scroll = scrollTarget = 0;
            hover = -1;
            Reload();

            if (!Visible)
            {
                Bounds = new Rectangle(home.X, home.Y - S(20), W, H);
                open = 0;
                closing = false;
                animStart = DateTime.Now;
                Show();
                ApplyShape();
            }
            else closing = false;
            Activate();
            dirty = true;
            tick.Start();
            Render();
        }

        void CloseAnimated()
        {
            if (closing || !Visible) return;
            closing = true;
            animStart = DateTime.Now;
        }

        void ApplyShape()
        {
            try { SetWindowRgn(Handle, CreateRoundRectRgn(0, 0, W + 1, H + 1, R * 2 + 4, R * 2 + 4), true); } catch { }
            try
            {
                // acrylic: blurs and tints with what is behind the panel (Windows 10 1803 and later)
                var accent = new AccentPolicy { AccentState = 4, AccentFlags = 2, GradientColor = 0x26F7F3EE };
                int size = Marshal.SizeOf(accent);
                IntPtr p = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, p, false);
                    var data = new WindowCompositionAttributeData { Attribute = 19, Data = p, SizeOfData = size };
                    SetWindowCompositionAttribute(Handle, ref data);
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            catch { }
        }

        static float EaseOut(float t) { t = Math.Max(0, Math.Min(1, t)); return 1 - (float)Math.Pow(1 - t, 3); }

        void Step()
        {
            double ms = (DateTime.Now - animStart).TotalMilliseconds;
            if (closing)
            {
                open = 1 - EaseOut((float)(ms / 170.0));
                dirty = true;
                if (open <= 0.001f) { closing = false; tick.Stop(); Hide(); return; }
            }
            else if (open < 1)
            {
                open = EaseOut((float)(ms / 260.0));
                dirty = true;
            }
            if (Math.Abs(scroll - scrollTarget) > 0.5f) { scroll += (scrollTarget - scroll) * 0.28f; dirty = true; }
            else if (scroll != scrollTarget) { scroll = scrollTarget; dirty = true; }
            if ((DateTime.Now - caretAt).TotalMilliseconds > 530) { caretOn = !caretOn; caretAt = DateTime.Now; dirty = true; }
            if (dirty) Render();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CloseAnimated();
        }

        // ---------- the list ----------
        void Reload()
        {
            string q = query.Trim();
            shown = NoteManager.Instance.AllNotes
                .Where(n => q.Length == 0 || n.PlainText.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                .OrderByDescending(n => n.Data.Created)
                .ToList();
            selected = shown.Count > 0 ? 0 : -1;
            scrollTarget = 0;
            dirty = true;
        }

        int ListTop { get { return S(104); } }
        int CardH { get { return S(76); } }
        int CardGap { get { return S(10); } }

        Rectangle CardRect(int i)
        {
            int y = ListTop + i * (CardH + CardGap) - (int)scroll;
            return new Rectangle(S(16), y, W - S(32), CardH);
        }

        int MaxScroll { get { return Math.Max(0, shown.Count * (CardH + CardGap) - (H - ListTop - S(14))); } }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = i * (CardH + CardGap), bottom = top + CardH, view = H - ListTop - S(14);
            if (top < scrollTarget) scrollTarget = top;
            else if (bottom > scrollTarget + view) scrollTarget = bottom - view;
            scrollTarget = Math.Max(0, Math.Min(MaxScroll, scrollTarget));
        }

        void OpenAt(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            NoteForm n = shown[i];
            CloseAnimated();
            if (!n.IsDisposed) { n.RestoreNote(); n.FocusText(); }
        }

        // ---------- keyboard ----------
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    if (query.Length > 0) { query = ""; Reload(); } else CloseAnimated();
                    return true;
                case Keys.Enter: OpenAt(selected); return true;
                case Keys.Down:
                    if (shown.Count > 0) { selected = Math.Min(shown.Count - 1, selected + 1); EnsureVisible(selected); dirty = true; }
                    return true;
                case Keys.Up:
                    if (shown.Count > 0) { selected = Math.Max(0, selected - 1); EnsureVisible(selected); dirty = true; }
                    return true;
                case Keys.Control | Keys.Back:
                    query = ""; Reload(); return true;
                case Keys.Control | Keys.F: return true;          // the search box is always ready
                case Keys.Control | Keys.V:
                    try { if (Clipboard.ContainsText()) { query += Clipboard.GetText().Replace("\r", " ").Replace("\n", " "); Reload(); } } catch { }
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.KeyChar == '\b') { if (query.Length > 0) { query = query.Substring(0, query.Length - 1); Reload(); } }
            else if (!char.IsControl(e.KeyChar)) { query += e.KeyChar; Reload(); }
            caretOn = true;
            caretAt = DateTime.Now;
            e.Handled = true;
        }

        // ---------- mouse ----------
        int CardAt(Point p)
        {
            if (p.Y < ListTop) return -1;
            for (int i = 0; i < shown.Count; i++) if (CardRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = CardAt(e.Location);
            if (h != hover) { hover = h; dirty = true; }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; dirty = true; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) OpenAt(CardAt(e.Location));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scrollTarget = Math.Max(0, Math.Min(MaxScroll, scrollTarget - e.Delta / 120f * S(70)));
            dirty = true;
        }

        // ---------- drawing ----------
        void Render()
        {
            if (!IsHandleCreated || W <= 0 || H <= 0) return;
            dirty = false;
            float e = Math.Max(0, Math.Min(1, open));
            using (var bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    DrawPanel(g);
                }
                int y = home.Y - (int)(S(20) * (1 - e));
                Push(bmp, new Point(home.X, y), (byte)(255 * e));
            }
        }

        void DrawPanel(Graphics g)
        {
            var all = new Rectangle(1, 1, W - 3, H - 3);
            // frosted glass: a light veil over the blurred background, brighter at the top
            using (var path = NoteForm.RoundRect(all, R))
            {
                using (var b = new LinearGradientBrush(all, Color.FromArgb(95, 255, 255, 255), Color.FromArgb(55, 246, 244, 240), 90f))
                    g.FillPath(b, path);
                using (var p = new Pen(Color.FromArgb(170, 255, 255, 255), 1.2f)) g.DrawPath(p, path);
            }

            // header
            using (var fTitle = new Font("Segoe UI Semibold", 17f))
            using (var fCount = new Font("Segoe UI", 9.5f))
            using (var ink = new SolidBrush(Ink))
            using (var soft = new SolidBrush(Soft))
            {
                g.DrawString("Notes", fTitle, ink, S(18), S(12));
                string c = shown.Count + (shown.Count == 1 ? " note" : " notes");
                SizeF cs = g.MeasureString(c, fCount);
                g.DrawString(c, fCount, soft, W - S(18) - cs.Width, S(22));
            }

            // search pill
            var pill = new Rectangle(S(16), S(56), W - S(32), S(34));
            using (var path = NoteForm.RoundRect(pill, S(11)))
            using (var b = new SolidBrush(Color.FromArgb(22, 0, 0, 0)))
                g.FillPath(b, path);
            using (var p = new Pen(Soft, S(2) / 1.4f))
            {
                int cx = pill.X + S(16), cy = pill.Y + pill.Height / 2 - S(1);
                g.DrawEllipse(p, cx - S(6), cy - S(6), S(11), S(11));
                g.DrawLine(p, cx + S(3), cy + S(3), cx + S(7), cy + S(7));
            }
            using (var f = new Font("Segoe UI", 10.5f))
            {
                float tx = pill.X + S(32), ty = pill.Y + (pill.Height - f.GetHeight(g)) / 2;
                if (query.Length == 0)
                    using (var b = new SolidBrush(Soft)) g.DrawString("Search notes", f, b, tx, ty);
                else
                    using (var b = new SolidBrush(Ink)) g.DrawString(query, f, b, tx, ty);
                if (caretOn)
                {
                    float w = query.Length == 0 ? 0 : g.MeasureString(query, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    using (var p = new Pen(Color.FromArgb(0x0A, 0x84, 0xFF), S(2)))
                        g.DrawLine(p, tx + w + S(3), pill.Y + S(8), tx + w + S(3), pill.Bottom - S(8));
                }
            }

            // cards
            Region old = g.Clip;
            g.SetClip(new Rectangle(0, ListTop - S(4), W, H - ListTop - S(6)));
            if (shown.Count == 0)
            {
                using (var f = new Font("Segoe UI", 10f))
                using (var b = new SolidBrush(Soft))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString(query.Length > 0 ? "No notes match \u201C" + query + "\u201D" : "No notes yet", f, b,
                        new RectangleF(0, ListTop + S(30), W, S(40)), sf);
            }
            for (int i = 0; i < shown.Count; i++)
            {
                Rectangle r = CardRect(i);
                if (r.Bottom < ListTop - S(10) || r.Top > H) continue;
                // the cards float in one after another
                float t = Math.Max(0, Math.Min(1, open * 1.6f - i * 0.12f));
                float k = closing ? open : EaseOut(t);
                r.Offset(0, (int)(S(18) * (1 - k)));
                DrawCard(g, shown[i], r, i == selected, i == hover, (int)(255 * k));
            }
            g.Clip = old;
        }

        void DrawCard(Graphics g, NoteForm n, Rectangle r, bool sel, bool hov, int alpha)
        {
            if (n.IsDisposed || alpha <= 0) return;
            Color fill = Palette.For(n.Data);
            Color ink = n.DefaultText;
            int rad = S(15);

            using (var shadow = NoteForm.RoundRect(new Rectangle(r.X, r.Y + S(3), r.Width, r.Height), rad))
            using (var b = new SolidBrush(Color.FromArgb(alpha * 22 / 255, 0, 0, 0)))
                g.FillPath(b, shadow);

            using (var path = NoteForm.RoundRect(r, rad))
            {
                using (var b = new SolidBrush(Color.FromArgb(alpha * 232 / 255, fill))) g.FillPath(b, path);
                // glass shine on the top half
                var top = new Rectangle(r.X, r.Y, r.Width, r.Height / 2 + 1);
                using (var b = new LinearGradientBrush(top, Color.FromArgb(alpha * 70 / 255, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillPath(b, path);
                if (hov) using (var b = new SolidBrush(Color.FromArgb(alpha * 40 / 255, 255, 255, 255))) g.FillPath(b, path);
                using (var p = new Pen(sel ? Color.FromArgb(alpha * 200 / 255, 0x0A, 0x84, 0xFF) : Color.FromArgb(alpha * 60 / 255, 255, 255, 255), sel ? S(2) : 1))
                    g.DrawPath(p, path);
            }

            string[] lines = n.PlainText.Replace("\r", "").Split('\n')
                .Select(l => l.Replace("\uFFFC", "").Trim()).Where(l => l.Length > 0).Take(3).ToArray();
            string title = lines.Length > 0 ? lines[0] : "(empty note)";
            string rest = string.Join("  \u00B7  ", lines.Skip(1).ToArray());

            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            using (var fTitle = new Font("Segoe UI Semibold", 10.5f))
            using (var fBody = new Font("Segoe UI", 9.5f))
            using (var fMeta = new Font("Segoe UI", 8f))
            using (var bInk = new SolidBrush(Color.FromArgb(alpha, ink)))
            using (var bSoft = new SolidBrush(Color.FromArgb(alpha * 165 / 255, ink)))
            {
                string date = n.Data.Created.ToString("MMM d");
                SizeF ds = g.MeasureString(date, fMeta);
                int x = r.X + S(14), w = r.Width - S(28);
                g.DrawString(date, fMeta, bSoft, r.Right - S(14) - ds.Width, r.Y + S(12));
                g.DrawString(title, fTitle, bInk, new RectangleF(x, r.Y + S(10), w - ds.Width - S(8), S(22)), sf);
                g.DrawString(rest.Length > 0 ? rest : " ", fBody, bSoft, new RectangleF(x, r.Y + S(33), w, S(20)), sf);

                var tags = new List<string>();
                if (n.Data.OnTop) tags.Add("on top");
                if (n.IsMinimized) tags.Add("minimized");
                if (n.Data.Collapsed) tags.Add("collapsed");
                if (n.Data.Ink != null && n.Data.Ink.Count > 0) tags.Add("drawing");
                if (tags.Count > 0)
                    g.DrawString(string.Join("  \u00B7  ", tags.ToArray()), fMeta, bSoft, x, r.Bottom - S(21));
            }
        }

        void Push(Bitmap bmp, Point at, byte alpha)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = SelectObject(mem, hbmp);
            try
            {
                var size = new SIZE(bmp.Width, bmp.Height);
                var src = new POINT(0, 0);
                var dst = new POINT(at.X, at.Y);
                var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
                UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(hbmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; CloseAnimated(); return; }
            base.OnFormClosing(e);
        }
    }
}
