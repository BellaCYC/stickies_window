using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace Stickies_Window
{
    // Screenshot to a note, like the Samsung screenshot: Alt+Shift+S from anywhere, drag over what you want.
    // The note gets the picture plus where it came from: the app and window title, and for a browser the
    // web address. Clicking the picture opens that page again (or the app, for a non-browser window).
    class SourceInfo
    {
        public string App = "";      // e.g. "Google Chrome"
        public string Title = "";    // window title
        public string Url;           // web address (browsers only)
        public string ExePath;       // the program, to reopen it

        public string Describe()
        {
            string t = Title.Length > 0 ? Title : App;
            return t.Length > 0 ? t : "Screen";
        }

        public string Link { get { return !string.IsNullOrEmpty(Url) ? Url : ExePath; } }
    }

    static class SourceDetector
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);

        static readonly string[] Browsers = { "chrome", "msedge", "brave", "firefox", "opera", "vivaldi", "arc" };

        public static IntPtr Foreground() { return GetForegroundWindow(); }

        // Who owns the window, its title, and (browsers) the address in the address bar
        public static SourceInfo Detect(IntPtr hwnd)
        {
            var info = new SourceInfo();
            if (hwnd == IntPtr.Zero) return info;
            try
            {
                var sb = new StringBuilder(512);
                GetWindowText(hwnd, sb, sb.Capacity);
                info.Title = sb.ToString().Trim();
                int pid;
                GetWindowThreadProcessId(hwnd, out pid);
                using (Process p = Process.GetProcessById(pid))
                {
                    string name = p.ProcessName;
                    try { info.ExePath = p.MainModule.FileName; } catch { }
                    try
                    {
                        if (info.ExePath != null)
                        {
                            string desc = FileVersionInfo.GetVersionInfo(info.ExePath).FileDescription;
                            info.App = string.IsNullOrEmpty(desc) ? name : desc;
                        }
                        else info.App = name;
                    }
                    catch { info.App = name; }

                    if (Array.IndexOf(Browsers, name.ToLowerInvariant()) >= 0) info.Url = BrowserUrl(hwnd);
                }
            }
            catch (Exception ex) { Log.Write("source: " + ex.Message); }
            return info;
        }

        // Reads the address bar through UI Automation (the first edit box in the browser window)
        static string BrowserUrl(IntPtr hwnd)
        {
            try
            {
                AutomationElement win = AutomationElement.FromHandle(hwnd);
                AutomationElement edit = win.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                if (edit == null) return null;
                object pat;
                if (!edit.TryGetCurrentPattern(ValuePattern.Pattern, out pat)) return null;
                string v = ((ValuePattern)pat).Current.Value;
                if (string.IsNullOrWhiteSpace(v) || v.Contains(" ")) return null;
                v = v.Trim();
                if (!v.Contains("://")) v = "https://" + v;
                return v;
            }
            catch { return null; }
        }
    }

    // The frozen screen: drag a rectangle, Esc cancels
    class SnipForm : Form
    {
        readonly Bitmap screen;
        readonly string hint;
        Point start;
        Rectangle sel = Rectangle.Empty;
        bool dragging;

        public Rectangle Selection { get { return sel; } }

        public SnipForm(Bitmap shot, Rectangle bounds, string sourceHint)
        {
            screen = shot;
            hint = sourceHint;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        int shownAt;

        // input that was already on its way when the screen froze (the click that opened it) is ignored
        bool Settled { get { return Environment.TickCount - shownAt > 250; } }

        protected override void OnShown(EventArgs e) { base.OnShown(e); shownAt = Environment.TickCount; Activate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { sel = Rectangle.Empty; DialogResult = DialogResult.Cancel; Close(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Settled) return;
            Log.Write("snip down " + e.Location + " client " + ClientSize + " bounds " + Bounds);
            if (e.Button != MouseButtons.Left) { DialogResult = DialogResult.Cancel; Close(); return; }
            dragging = true;
            start = e.Location;
            sel = new Rectangle(start, Size.Empty);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            sel = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            Log.Write("snip up " + e.Location + " sel " + sel);
            if (sel.Width < 4 || sel.Height < 4) { sel = Rectangle.Empty; Invalidate(); return; }
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(screen, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height),
                new Rectangle(0, 0, screen.Width, screen.Height), GraphicsUnit.Pixel);
            using (var dim = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            using (var rgn = new Region(ClientRectangle))
            {
                if (!sel.IsEmpty) rgn.Exclude(sel);
                g.FillRegion(dim, rgn);
            }
            if (!sel.IsEmpty)
                using (var p = new Pen(Color.White, 1)) g.DrawRectangle(p, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);

            string msg = "Drag over what you want to capture  \u00B7  Esc: cancel" + (hint.Length > 0 ? "\nSource: " + hint : "");
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var f = new Font("Segoe UI", 10f))
            {
                SizeF sz = g.MeasureString(msg, f);
                var r = new RectangleF((ClientSize.Width - sz.Width) / 2 - 14, NoteForm.S(24), sz.Width + 28, sz.Height + 14);
                using (var path = NoteForm.RoundRect(Rectangle.Round(r), NoteForm.S(10)))
                using (var b = new SolidBrush(Color.FromArgb(200, 30, 30, 32)))
                    g.FillPath(b, path);
                using (var b = new SolidBrush(Color.White))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString(msg, f, b, new RectangleF(r.X, r.Y + 7, r.Width, r.Height), sf);
            }
        }
    }

    static class Screenshot
    {
        static bool busy;

        public static void Take()
        {
            if (busy) return;
            busy = true;
            try
            {
                // what was in front, before anything of ours shows up
                IntPtr fg = SourceDetector.Foreground();
                SourceInfo src = null;
                var finder = new Thread(() => { src = SourceDetector.Detect(fg); });
                finder.IsBackground = true;
                finder.Start();

                Screen scr = Screen.FromPoint(Cursor.Position);
                Rectangle b = scr.Bounds;
                var shot = new Bitmap(b.Width, b.Height);
                using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);

                finder.Join(700);      // usually ready by now, so the hint can show it
                string hint = src != null ? src.Describe() : "";

                Rectangle sel;
                using (var f = new SnipForm(shot, b, hint))
                {
                    if (f.ShowDialog() != DialogResult.OK) { shot.Dispose(); return; }
                    sel = f.Selection;
                }

                sel = Rectangle.Intersect(sel, new Rectangle(Point.Empty, shot.Size));
                Log.Write("snip screen " + b + " shot " + shot.Size + " sel " + sel);
                if (sel.Width < 2 || sel.Height < 2) { shot.Dispose(); return; }
                Bitmap part = shot.Clone(sel, shot.PixelFormat);
                shot.Dispose();
                if (!finder.Join(8000) || src == null) src = new SourceInfo();   // a browser's address can take a few seconds to read
                Log.Write("screenshot source: " + src.App + " | " + src.Title + " | " + (src.Url ?? "-"));

                // keep a copy on the clipboard too, like a normal screenshot
                try { Clipboard.SetImage(part); } catch { }
                NoteManager.Instance.NewScreenshotNote(part, src);
            }
            catch (Exception ex) { Log.Write("screenshot: " + ex.Message); }
            finally { busy = false; }
        }
    }

    partial class NoteForm
    {
        // The picture, then where it came from. The picture links to the page (or the app).
        public void InsertScreenshot(Bitmap shot, SourceInfo src)
        {
            int maxW = Math.Max(S(120), viewport.ClientSize.Width - S(8));
            Bitmap fit = shot;
            if (shot.Width > maxW)
            {
                int h = (int)Math.Round(shot.Height * (maxW / (double)shot.Width));
                fit = new Bitmap(maxW, Math.Max(1, h));
                using (Graphics g = Graphics.FromImage(fit))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(shot, 0, 0, maxW, h);
                }
            }
            float dpi = 96f * S(100) / 100f;
            fit.SetResolution(dpi, dpi);       // shown at its real size on this screen

            text.Select(0, 0);
            InsertImage(fit);
            int after = text.TextLength;
            string line = "\n" + src.Describe();
            if (!string.IsNullOrEmpty(src.App) && src.Title.Length > 0 && src.Title.IndexOf(src.App, StringComparison.OrdinalIgnoreCase) < 0)
                line += "  (" + src.App + ")";
            if (!string.IsNullOrEmpty(src.Url)) line += "\n" + src.Url;
            text.Select(after, 0);
            text.SelectedText = line;

            string link = src.Link;
            if (!string.IsNullOrEmpty(link))
            {
                int ss, sl;
                Point view = SaveView(out ss, out sl);
                try
                {
                    for (int i = 0; i < Math.Min(3, text.TextLength); i++)
                    {
                        string hsh = ImageHashRaw(i);
                        if (hsh != null) { SetLink(hsh, link); SetOrdinalLink(i, link); break; }
                    }
                }
                catch { }
                finally { RestoreView(view, ss, sl); }
            }
            text.Select(text.TextLength, 0);
            if (fit != shot) fit.Dispose();
        }
    }
}
