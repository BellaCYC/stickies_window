using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Stickies_Window
{
    // One pen or highlighter line drawn on a note. Points are in the note's page coordinates
    // (x from the left of the text, y from the top of the page, so drawings scroll with the text).
    public class InkStroke
    {
        public int Kind;          // 0 = pen, 1 = highlighter
        public int Argb;
        public float Width;
        public string Points = "";   // "x,y x,y ..."

        List<Point> cache;

        public List<Point> GetPoints()
        {
            if (cache != null) return cache;
            cache = new List<Point>();
            foreach (string p in (Points ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] xy = p.Split(',');
                int x, y;
                if (xy.Length == 2 && int.TryParse(xy[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
                    && int.TryParse(xy[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y))
                    cache.Add(new Point(x, y));
            }
            return cache;
        }

        public void SetPoints(List<Point> pts)
        {
            cache = new List<Point>(pts);
            var sb = new StringBuilder();
            foreach (Point p in pts)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(p.X.ToString(CultureInfo.InvariantCulture)).Append(',').Append(p.Y.ToString(CultureInfo.InvariantCulture));
            }
            Points = sb.ToString();
        }
    }

    // Ctrl+Shift+P: draw or highlight right on top of the note.
    //   P pen, H highlighter, E eraser, C next color, Ctrl+Z undo, Shift+Delete clear all, Esc (or Ctrl+Shift+P) done.
    partial class NoteForm
    {
        InkLayer ink;

        public bool InkActive { get { return ink != null && !ink.IsDisposed && ink.Drawing; } }

        void EnsureInk()
        {
            if (ink == null || ink.IsDisposed) ink = new InkLayer(this, text, viewport);
        }

        public void ToggleInk()
        {
            if (Data.Collapsed) SetCollapsed(false, true);
            EnsureInk();
            ink.SetDrawing(!ink.Drawing);
        }

        public void HandleInkKey(Keys k)
        {
            if (ink == null) return;
            switch (k)
            {
                case Keys.Escape:
                case Keys.Control | Keys.Shift | Keys.P: ink.SetDrawing(false); break;
                case Keys.P: ink.SetTool(InkLayer.Tool.Pen); break;
                case Keys.H: ink.SetTool(InkLayer.Tool.Highlighter); break;
                case Keys.E: ink.SetTool(InkLayer.Tool.Eraser); break;
                case Keys.C: ink.NextColor(); break;
                case Keys.Control | Keys.Z: ink.Undo(); break;
                case Keys.Shift | Keys.Delete: ink.ClearAll(); break;
            }
        }

        // Called when the drawing changed, so it gets saved
        public void InkChanged()
        {
            dirty = true;
            NoteManager.Instance.QueueSave();
        }

        void StartInkIfNeeded()
        {
            if (Data.Ink != null && Data.Ink.Count > 0) EnsureInk();
        }
    }

    // A see-through window that sits exactly over the note's text and shows the drawings.
    // While you are not drawing, clicks go straight through it to the text.
    class InkLayer : Form
    {
        public enum Tool { Pen, Highlighter, Eraser }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; public POINT(int a, int b) { x = a; y = b; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref Point lp);

        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const int GWL_EXSTYLE = -20, ULW_ALPHA = 2, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3,
                  WM_MOUSEWHEEL = 0x20A, EM_GETSCROLLPOS = 0x4DD;

        static readonly Color[] PenColors =
        {
            Color.FromArgb(0x22, 0x22, 0x22), Color.FromArgb(0xD6, 0x45, 0x41),
            Color.FromArgb(0x2E, 0x6F, 0xD8), Color.FromArgb(0x2E, 0x9E, 0x5B)
        };
        static readonly Color[] MarkerColors =
        {
            Color.FromArgb(0xFF, 0xE1, 0x4D), Color.FromArgb(0xFF, 0x8F, 0xB1),
            Color.FromArgb(0x8F, 0xE3, 0xA0), Color.FromArgb(0x8E, 0xC9, 0xFF)
        };
        const int MarkerAlpha = 110;

        readonly NoteForm note;
        readonly RichTextBox text;
        readonly Control area;
        readonly Timer timer = new Timer();

        public bool Drawing { get; private set; }
        Tool tool = Tool.Pen;
        int penColor, markerColor;

        List<Point> live;                 // the line being drawn right now (page coordinates)
        Rectangle lastRect;
        Point lastScroll;
        bool needRender = true;

        // undo: each entry is either one added stroke, or the strokes one eraser drag removed
        class UndoStep { public InkStroke Added; public List<InkStroke> Erased; }
        readonly List<UndoStep> undo = new List<UndoStep>();
        UndoStep erasing;

        public InkLayer(NoteForm n, RichTextBox t, Control a)
        {
            note = n;
            text = t;
            area = a;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Cursor = Cursors.Cross;
            timer.Interval = 30;
            timer.Tick += (s, e) => Sync();
            Owner = n;
            timer.Start();
            Sync();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                if (!Drawing) cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        List<InkStroke> Strokes
        {
            get
            {
                if (note.Data.Ink == null) note.Data.Ink = new List<InkStroke>();
                return note.Data.Ink;
            }
        }

        // ---------- modes ----------
        public void SetDrawing(bool on)
        {
            Drawing = on;
            live = null;
            if (IsHandleCreated)
            {
                int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                ex = on ? (ex & ~WS_EX_TRANSPARENT) : (ex | WS_EX_TRANSPARENT);
                SetWindowLong(Handle, GWL_EXSTYLE, ex);
            }
            needRender = true;
            Sync();
            if (!on) note.FocusText();
        }

        public void SetTool(Tool t)
        {
            tool = t;
            needRender = true;
            Sync();
        }

        public void NextColor()
        {
            if (tool == Tool.Highlighter) markerColor = (markerColor + 1) % MarkerColors.Length;
            else { tool = Tool.Pen; penColor = (penColor + 1) % PenColors.Length; }
            needRender = true;
            Sync();
        }

        public void Undo()
        {
            if (undo.Count == 0) { System.Media.SystemSounds.Beep.Play(); return; }
            UndoStep u = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            if (u.Added != null) Strokes.Remove(u.Added);
            if (u.Erased != null) Strokes.AddRange(u.Erased);
            Changed();
        }

        public void ClearAll()
        {
            if (Strokes.Count == 0) return;
            undo.Add(new UndoStep { Erased = new List<InkStroke>(Strokes) });
            Strokes.Clear();
            Changed();
        }

        void Changed()
        {
            note.InkChanged();
            needRender = true;
            Sync();
        }

        // ---------- keeping up with the note ----------
        Point ScrollPos()
        {
            Point p = Point.Empty;
            if (text.IsHandleCreated) SendMessage(text.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref p);
            return p;
        }

        void Sync()
        {
            if (note.IsDisposed) { timer.Stop(); return; }
            bool want = note.Visible && !note.IsMinimized && !note.Data.Collapsed && area.Visible
                        && area.Width > 0 && area.Height > 0 && (Drawing || Strokes.Count > 0);
            if (!want)
            {
                if (Visible) Hide();
                return;
            }
            Rectangle r = area.RectangleToScreen(area.ClientRectangle);
            Point sc = ScrollPos();
            if (TopMost != note.TopMost) TopMost = note.TopMost;
            if (!Visible) { Show(); needRender = true; }
            if (needRender || r != lastRect || sc != lastScroll)
            {
                lastRect = r;
                lastScroll = sc;
                needRender = false;
                Render();
            }
        }

        // ---------- drawing the picture ----------
        void Render()
        {
            Rectangle r = lastRect;
            if (r.Width <= 0 || r.Height <= 0 || !IsHandleCreated) return;
            using (var bmp = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // while drawing, an almost invisible film catches the mouse everywhere
                    g.Clear(Drawing ? Color.FromArgb(1, 0, 0, 0) : Color.Transparent);
                    g.TranslateTransform(-lastScroll.X, -lastScroll.Y);
                    foreach (InkStroke s in Strokes) DrawStroke(g, s.Kind, Palette.FromArgbInt(s.Argb), s.Width, s.GetPoints());
                    if (live != null && live.Count > 0) DrawStroke(g, KindNow(), ColorNow(), WidthNow(), live);
                    g.ResetTransform();
                    if (Drawing) DrawHint(g, r.Size);
                }
                Push(bmp, r.Location);
            }
        }

        static void DrawStroke(Graphics g, int kind, Color c, float width, List<Point> pts)
        {
            if (pts.Count == 0) return;
            Color col = kind == 1 ? Color.FromArgb(MarkerAlpha, c) : c;
            using (var p = new Pen(col, width))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                if (pts.Count == 1)
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, pts[0].X - width / 2, pts[0].Y - width / 2, width, width);
                else g.DrawLines(p, pts.ToArray());
            }
        }

        void DrawHint(Graphics g, Size size)
        {
            string toolName = tool == Tool.Pen ? "Pen" : tool == Tool.Highlighter ? "Highlighter" : "Eraser";
            string msg = toolName + "   P pen  H highlight  E erase  C color  Ctrl+Z undo  Esc done";
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var f = new Font("Segoe UI", 8f))
            {
                SizeF sz = g.MeasureString(msg, f);
                int pad = NoteForm.S(6);
                var box = new Rectangle(NoteForm.S(4), size.Height - (int)sz.Height - pad * 2 - NoteForm.S(4),
                                        Math.Min(size.Width - NoteForm.S(8), (int)sz.Width + pad * 2 + NoteForm.S(16)), (int)sz.Height + pad);
                using (var path = NoteForm.RoundRect(box, NoteForm.S(6)))
                using (var b = new SolidBrush(Color.FromArgb(215, 0x2A, 0x27, 0x24)))
                    g.FillPath(b, path);
                // the color dot
                if (tool != Tool.Eraser)
                    using (var b = new SolidBrush(ColorNow()))
                        g.FillEllipse(b, box.X + pad, box.Y + (box.Height - NoteForm.S(10)) / 2, NoteForm.S(10), NoteForm.S(10));
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(msg, f, b, new RectangleF(box.X + pad + NoteForm.S(14), box.Y + pad / 2f, box.Width - pad - NoteForm.S(14), box.Height));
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

        int KindNow() { return tool == Tool.Highlighter ? 1 : 0; }
        Color ColorNow() { return tool == Tool.Highlighter ? MarkerColors[markerColor] : PenColors[penColor]; }
        float WidthNow() { return tool == Tool.Highlighter ? NoteForm.S(16) : NoteForm.S(3); }

        // ---------- mouse ----------
        Point ToPage(Point client) { return new Point(client.X + lastScroll.X, client.Y + lastScroll.Y); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Drawing || e.Button != MouseButtons.Left) return;
            if (tool == Tool.Eraser)
            {
                erasing = new UndoStep { Erased = new List<InkStroke>() };
                EraseAt(ToPage(e.Location));
                return;
            }
            live = new List<Point>();
            live.Add(ToPage(e.Location));
            needRender = true;
            Sync();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Drawing || e.Button != MouseButtons.Left) return;
            if (tool == Tool.Eraser) { if (erasing != null) EraseAt(ToPage(e.Location)); return; }
            if (live == null) return;
            Point p = ToPage(e.Location);
            Point lastP = live[live.Count - 1];
            if (Math.Abs(p.X - lastP.X) + Math.Abs(p.Y - lastP.Y) < 2) return;
            live.Add(p);
            needRender = true;
            Sync();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (erasing != null)
            {
                if (erasing.Erased.Count > 0) undo.Add(erasing);
                erasing = null;
                return;
            }
            if (live == null) return;
            var s = new InkStroke { Kind = KindNow(), Argb = ColorNow().ToArgb(), Width = WidthNow() };
            s.SetPoints(live);
            live = null;
            Strokes.Add(s);
            undo.Add(new UndoStep { Added = s });
            Changed();
        }

        void EraseAt(Point p)
        {
            int reach = NoteForm.S(10);
            bool any = false;
            for (int i = Strokes.Count - 1; i >= 0; i--)
            {
                InkStroke s = Strokes[i];
                int r = reach + (int)(s.Width / 2);
                foreach (Point q in s.GetPoints())
                {
                    if (Math.Abs(q.X - p.X) <= r && Math.Abs(q.Y - p.Y) <= r)
                    {
                        erasing.Erased.Add(s);
                        Strokes.RemoveAt(i);
                        any = true;
                        break;
                    }
                }
            }
            if (any) Changed();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
            if (m.Msg == WM_MOUSEWHEEL && text.IsHandleCreated)
            {
                SendMessage(text.Handle, WM_MOUSEWHEEL, m.WParam, m.LParam);   // scrolling still scrolls the note
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Stop(); timer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
