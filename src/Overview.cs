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
    // The island (same idea as StillLife's): a tiny dark tab sits flush against the top edge of the screen.
    //   Point at it         -> it grows into a small dark pill showing how many notes you have ("glance")
    //   Stay a moment/click -> it opens into a small frosted-glass plate with every note as a card ("open")
    //   Move away, Esc, click elsewhere or the x -> it folds back into the tab.
    // Ctrl+Shift+O / Alt+Shift+O / the tray open it directly. Right-click the island to hide it
    // (Tray > Show Island brings it back). Shapes move with a little spring, like StillLife.
    class OverviewForm : Form
    {
        static OverviewForm current;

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
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);

        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000,
                  GWL_EXSTYLE = -20, ULW_ALPHA = 2;

        static int S(int v) { return NoteForm.S(v); }

        // StillLife colors
        static readonly Color InkC = Color.FromArgb(0x2F, 0x2E, 0x2B);
        static readonly Color GlassC = Color.FromArgb(0xF8, 0xF6, 0xF2);
        static readonly Color Soft = Color.FromArgb(0x5A, 0x56, 0x50);
        static readonly Color PillText = Color.FromArgb(0xE9, 0xE4, 0xDC);

        enum St { Rest, Glance, Open }
        St state = St.Rest;
        int stateSince, awaySince = -1;
        bool openedByKey, allowClose, accentOn;

        // the animated shape (physical pixels) and its spring velocities
        float w, h, gap, vw, vh, vg, fade;

        readonly Timer tick = new Timer();
        List<NoteForm> shown = new List<NoteForm>();
        string query = "";
        int selected, hover = -1;
        float scroll, scrollTarget;
        bool caretOn = true;
        DateTime caretAt = DateTime.Now;

        // ---------- starting, stopping, opening ----------
        public static bool IsOpen { get { return current != null && !current.IsDisposed && current.state == St.Open; } }
        public static bool Running { get { return current != null && !current.IsDisposed; } }

        public static void Start()
        {
            if (Running) return;
            current = new OverviewForm();
            current.Show();
        }

        public static void Stop()
        {
            if (!Running) return;
            current.allowClose = true;
            current.Close();
            current = null;
        }

        // Opens the plate directly (shortcut, tray, menu)
        public static void ShowOverview()
        {
            Start();
            current.openedByKey = true;
            current.Go(St.Open);
        }

        OverviewForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            KeyPreview = true;
            Text = "Stickies Island";
            w = RestSize.Width; h = RestSize.Height; gap = 0;
            Bounds = new Rectangle(0, 0, (int)w, (int)h);
            tick.Interval = 15;
            tick.Tick += (s, e) => Step();
            tick.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        Size RestSize { get { return new Size(S(56), S(6)); } }          // the tab: tiny, flush to the edge
        Size GlanceSize { get { return new Size(S(190), S(30)); } }
        Size OpenSize { get { return new Size(S(320), Math.Min(S(400), Screen.PrimaryScreen.Bounds.Height - S(80))); } }

        void Go(St s)
        {
            St was = state;
            state = s;
            stateSince = Environment.TickCount;
            awaySince = -1;
            if (s == St.Open)
            {
                if (was != St.Open) { query = ""; scroll = scrollTarget = 0; hover = -1; }
                Reload();
                SetExStyle(false, true);
                SetAccent(true);
                Activate();
                caretOn = true;
            }
            else
            {
                SetAccent(false);
                SetExStyle(s == St.Rest, false);
                openedByKey = false;
            }
        }

        void SetExStyle(bool clickThrough, bool activatable)
        {
            if (!IsHandleCreated) return;
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            ex = clickThrough ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
            ex = activatable ? (ex & ~WS_EX_NOACTIVATE) : (ex | WS_EX_NOACTIVATE);
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
        }

        // frosted glass behind the open plate only
        // (Windows' blur would fill the whole rectangle and square the corners off, so like StillLife the plate
        // uses a soft 96% glass color instead and keeps its rounded corners.)
        void SetAccent(bool on)
        {
            on = false;
            if (on == accentOn || !IsHandleCreated) return;
            accentOn = on;
            try
            {
                var accent = new AccentPolicy { AccentState = on ? 4 : 0, AccentFlags = 2, GradientColor = 0x30F2F6F8 };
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

        void Fold() { if (state != St.Rest) Go(St.Rest); }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (state == St.Open) Fold();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Fold(); return; }
            tick.Stop();
            base.OnFormClosing(e);
        }

        // ---------- every frame: follow the cursor, move the spring, draw ----------
        Rectangle IslandRect()
        {
            Rectangle sb = Screen.PrimaryScreen.Bounds;
            int iw = Math.Max(1, (int)Math.Round(w)), ih = Math.Max(1, (int)Math.Round(h));
            return new Rectangle(sb.Left + (sb.Width - iw) / 2, sb.Top + (int)Math.Round(gap), iw, ih);
        }

        void Step()
        {
            Point p = Cursor.Position;
            Rectangle r = IslandRect();
            int now = Environment.TickCount;
            if (state == St.Rest)
            {
                if (Rectangle.Inflate(r, S(10), S(6)).Contains(p) && Control.MouseButtons == MouseButtons.None) Go(St.Glance);
            }
            else if (state == St.Glance)
            {
                if (!Rectangle.Inflate(r, S(12), S(12)).Contains(p))
                {
                    if (awaySince < 0) awaySince = now;
                    else if (now - awaySince > 200) Go(St.Rest);
                }
                else
                {
                    awaySince = -1;
                    if (now - stateSince > 350) Go(St.Open);
                }
            }
            else if (!openedByKey)
            {
                if (!Rectangle.Inflate(r, S(24), S(24)).Contains(p))
                {
                    if (awaySince < 0) awaySince = now;
                    else if (now - awaySince > 250) Fold();
                }
                else awaySince = -1;
            }

            // a spring with a little overshoot, like StillLife's cubic-bezier(0.2, 0.9, 0.25, 1.12)
            Size target = state == St.Rest ? RestSize : state == St.Glance ? GlanceSize : OpenSize;
            float tg = state == St.Rest ? 0 : S(6);
            const float k = 0.20f, damp = 0.68f;
            vw = (vw + (target.Width - w) * k) * damp; w += vw;
            vh = (vh + (target.Height - h) * k) * damp; h += vh;
            vg = (vg + (tg - gap) * k) * damp; gap += vg;
            fade += ((state == St.Open ? 1 : 0) - fade) * 0.18f;
            if (Math.Abs(scroll - scrollTarget) > 0.5f) scroll += (scrollTarget - scroll) * 0.28f; else scroll = scrollTarget;
            if ((DateTime.Now - caretAt).TotalMilliseconds > 530) { caretOn = !caretOn; caretAt = DateTime.Now; }
            Render();
        }

        // ---------- drawing ----------
        void Render()
        {
            if (!IsHandleCreated) return;
            Rectangle r = IslandRect();
            int rad = Math.Max(1, Math.Min(r.Height / 2, S(state == St.Open ? 24 : 16)));
            bool flush = gap < S(2);          // the resting tab hangs from the very edge: only its lower corners are round
            try
            {
                IntPtr rgn = flush ? CreateRoundRectRgn(0, -rad, r.Width + 1, r.Height + 1, rad * 2, rad * 2)
                                   : CreateRoundRectRgn(0, 0, r.Width + 1, r.Height + 1, rad * 2, rad * 2);
                SetWindowRgn(Handle, rgn, false);
            }
            catch { }

            using (var bmp = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    // dark ink pill -> light frosted glass, following how far it has opened
                    float o = Math.Max(0, Math.Min(1, (h - GlanceSize.Height) / (float)Math.Max(1, OpenSize.Height - GlanceSize.Height)));
                    Color fill = Mix(Color.FromArgb(255, InkC), Color.FromArgb(245, GlassC), o);
                    var shape = flush ? new Rectangle(0, -rad, r.Width - 1, r.Height + rad - 1) : new Rectangle(0, 0, r.Width - 1, r.Height - 1);
                    using (var path = NoteForm.RoundRect(shape, rad))
                    {
                        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                        if (o > 0.05f) using (var pen = new Pen(Color.FromArgb((int)(220 * o), 255, 255, 255), 1.2f)) g.DrawPath(pen, path);
                    }
                    if (state == St.Glance && h > GlanceSize.Height * 0.7f && o < 0.2f) DrawGlance(g, r.Size);
                    if (fade > 0.02f && o > 0.6f) DrawPlate(g, r.Size, fade);
                }
                Push(bmp, r.Location);
            }
        }

        static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // the small dark pill: a dot per note color and the count
        void DrawGlance(Graphics g, Size sz)
        {
            var notes = NoteManager.Instance.AllNotes;
            int x = S(12), cy = sz.Height / 2, d = S(8);
            foreach (var n in notes.Take(5))
            {
                using (var b = new SolidBrush(Palette.For(n.Data))) g.FillEllipse(b, x, cy - d / 2, d, d);
                x += d + S(4);
            }
            using (var f = new Font("Segoe UI Semibold", 8.5f))
            using (var b = new SolidBrush(PillText))
            {
                string t = notes.Count + (notes.Count == 1 ? " note" : " notes");
                SizeF ts = g.MeasureString(t, f);
                g.DrawString(t, f, b, sz.Width - S(14) - ts.Width, (sz.Height - ts.Height) / 2);
            }
        }

        int ListTop { get { return S(88); } }
        int CardH { get { return S(54); } }
        int CardGap { get { return S(8); } }

        Rectangle CardRect(int i, Size sz)
        {
            int y = ListTop + i * (CardH + CardGap) - (int)scroll;
            return new Rectangle(S(12), y, sz.Width - S(24), CardH);
        }

        Rectangle CloseRect(Size sz) { return new Rectangle(sz.Width - S(36), S(12), S(22), S(22)); }

        void DrawPlate(Graphics g, Size sz, float a)
        {
            int A = (int)(255 * Math.Min(1, a));
            using (var fTitle = new Font("Segoe UI Semibold", 13f))
            using (var fSmall = new Font("Segoe UI", 8.5f))
            using (var ink = new SolidBrush(Color.FromArgb(A, InkC)))
            using (var soft = new SolidBrush(Color.FromArgb(A * 200 / 255, Soft)))
            {
                g.DrawString("Notes", fTitle, ink, S(14), S(10));
                SizeF ts = g.MeasureString("Notes", fTitle);
                g.DrawString(shown.Count.ToString(), fSmall, soft, S(14) + ts.Width, S(17));
            }
            Rectangle cr = CloseRect(sz);
            using (var b = new SolidBrush(Color.FromArgb(A * 30 / 255, 0, 0, 0))) g.FillEllipse(b, cr);
            using (var p = new Pen(Color.FromArgb(A * 200 / 255, InkC), S(2) / 1.5f))
            {
                int m = S(7);
                g.DrawLine(p, cr.Left + m, cr.Top + m, cr.Right - m, cr.Bottom - m);
                g.DrawLine(p, cr.Right - m, cr.Top + m, cr.Left + m, cr.Bottom - m);
            }

            var pill = new Rectangle(S(12), S(46), sz.Width - S(24), S(30));
            using (var path = NoteForm.RoundRect(pill, S(15)))
            using (var b = new SolidBrush(Color.FromArgb(A * 18 / 255, 47, 46, 43)))
                g.FillPath(b, path);
            using (var f = new Font("Segoe UI", 9.5f))
            {
                float tx = pill.X + S(14), ty = pill.Y + (pill.Height - f.GetHeight(g)) / 2;
                if (query.Length == 0)
                    using (var b = new SolidBrush(Color.FromArgb(A * 150 / 255, Soft))) g.DrawString("Search notes", f, b, tx, ty);
                else
                    using (var b = new SolidBrush(Color.FromArgb(A, InkC))) g.DrawString(query, f, b, tx, ty);
                if (caretOn && state == St.Open)
                {
                    float qw = query.Length == 0 ? 0 : g.MeasureString(query, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    using (var p = new Pen(Color.FromArgb(A, InkC), S(2) / 1.5f))
                        g.DrawLine(p, tx + qw + S(2), pill.Y + S(7), tx + qw + S(2), pill.Bottom - S(7));
                }
            }

            Region old = g.Clip;
            g.SetClip(new Rectangle(0, ListTop - S(4), sz.Width, Math.Max(1, sz.Height - ListTop - S(4))));
            if (shown.Count == 0)
                using (var f = new Font("Segoe UI", 9f))
                using (var b = new SolidBrush(Color.FromArgb(A * 150 / 255, Soft)))
                    g.DrawString(query.Length > 0 ? "No notes match" : "No notes yet", f, b, S(16), ListTop + S(10));
            for (int i = 0; i < shown.Count; i++)
            {
                Rectangle r = CardRect(i, sz);
                if (r.Bottom < ListTop - S(10) || r.Top > sz.Height) continue;
                float t = Math.Max(0, Math.Min(1, a * 1.5f - i * 0.1f));
                r.Offset(0, (int)(S(10) * (1 - t)));
                DrawCard(g, shown[i], r, i == selected, i == hover, (int)(255 * t));
            }
            g.Clip = old;
        }

        void DrawCard(Graphics g, NoteForm n, Rectangle r, bool sel, bool hov, int alpha)
        {
            if (n.IsDisposed || alpha <= 0) return;
            Color fill = Palette.For(n.Data), ink = n.DefaultText;
            using (var path = NoteForm.RoundRect(r, S(14)))
            {
                using (var b = new SolidBrush(Color.FromArgb(alpha * 235 / 255, fill))) g.FillPath(b, path);
                if (hov) using (var b = new SolidBrush(Color.FromArgb(alpha * 45 / 255, 255, 255, 255))) g.FillPath(b, path);
                using (var p = new Pen(sel ? Color.FromArgb(alpha * 170 / 255, InkC) : Color.FromArgb(alpha * 70 / 255, 255, 255, 255), sel ? S(2) / 1.4f : 1))
                    g.DrawPath(p, path);
            }
            string[] lines = n.PlainText.Replace("\r", "").Split('\n')
                .Select(l => l.Replace("\uFFFC", "").Trim()).Where(l => l.Length > 0).Take(2).ToArray();
            string title = lines.Length > 0 ? lines[0] : "(empty note)";
            string rest = lines.Length > 1 ? lines[1] : " ";
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            using (var fT = new Font("Segoe UI Semibold", 9.5f))
            using (var fB = new Font("Segoe UI", 8.5f))
            using (var bInk = new SolidBrush(Color.FromArgb(alpha, ink)))
            using (var bSoft = new SolidBrush(Color.FromArgb(alpha * 160 / 255, ink)))
            {
                string date = n.Data.Created.ToString("MMM d");
                SizeF ds = g.MeasureString(date, fB);
                int x = r.X + S(12), wdt = r.Width - S(24);
                g.DrawString(date, fB, bSoft, r.Right - S(12) - ds.Width, r.Y + S(8));
                g.DrawString(title, fT, bInk, new RectangleF(x, r.Y + S(7), wdt - ds.Width - S(6), S(20)), sf);
                g.DrawString(rest, fB, bSoft, new RectangleF(x, r.Y + S(28), wdt, S(18)), sf);
            }
        }

        void Push(Bitmap bmp, Point at)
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
                var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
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
        }

        int MaxScroll { get { return Math.Max(0, shown.Count * (CardH + CardGap) - (OpenSize.Height - ListTop - S(10))); } }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = i * (CardH + CardGap), bottom = top + CardH, view = OpenSize.Height - ListTop - S(10);
            if (top < scrollTarget) scrollTarget = top;
            else if (bottom > scrollTarget + view) scrollTarget = bottom - view;
            scrollTarget = Math.Max(0, Math.Min(MaxScroll, scrollTarget));
        }

        void OpenAt(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            NoteForm n = shown[i];
            Fold();
            if (!n.IsDisposed) { n.RestoreNote(); n.FocusText(); }
        }

        // ---------- keyboard (open plate only) ----------
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (state != St.Open) return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Escape:
                    if (query.Length > 0) { query = ""; Reload(); } else Fold();
                    return true;
                case Keys.Enter: OpenAt(selected); return true;
                case Keys.Down: if (shown.Count > 0) { selected = Math.Min(shown.Count - 1, selected + 1); EnsureVisible(selected); } return true;
                case Keys.Up: if (shown.Count > 0) { selected = Math.Max(0, selected - 1); EnsureVisible(selected); } return true;
                case Keys.Control | Keys.Back: query = ""; Reload(); return true;
                case Keys.Control | Keys.F: return true;
                case Keys.Control | Keys.V:
                    try { if (Clipboard.ContainsText()) { query += Clipboard.GetText().Replace("\r", " ").Replace("\n", " "); Reload(); } } catch { }
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (state != St.Open) return;
            if (e.KeyChar == '\b') { if (query.Length > 0) { query = query.Substring(0, query.Length - 1); Reload(); } }
            else if (!char.IsControl(e.KeyChar)) { query += e.KeyChar; Reload(); }
            caretOn = true;
            caretAt = DateTime.Now;
            e.Handled = true;
        }

        // ---------- mouse ----------
        int CardAt(Point p)
        {
            if (state != St.Open || p.Y < ListTop) return -1;
            Size sz = IslandRect().Size;
            for (int i = 0; i < shown.Count; i++) if (CardRect(i, sz).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            hover = CardAt(e.Location);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { ShowIslandMenu(); return; }
            if (e.Button != MouseButtons.Left) return;
            if (state == St.Glance) { Go(St.Open); return; }
            if (state != St.Open) return;
            if (CloseRect(IslandRect().Size).Contains(e.Location)) { Fold(); return; }
            OpenAt(CardAt(e.Location));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scrollTarget = Math.Max(0, Math.Min(MaxScroll, scrollTarget - e.Delta / 120f * S(60)));
        }

        void ShowIslandMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("Hide Island (Tray > Show Island brings it back)", null, (s, e) => NoteManager.Instance.SetIsland(false));
            m.Show(Cursor.Position);
        }
    }
}
