using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Stickies_Window
{
    // Links on images.
    //  - Click an image, press Ctrl+K and type (or paste) a web address. Clicking the image later opens it.
    //  - An image copied from Chrome / Edge ("Copy image") gets the page it came from as its link automatically.
    // The link is not stored inside the text (the text engine has nowhere to keep it). Instead the picture's
    // data is fingerprinted and the fingerprint is linked to the address in notes.xml. So the link follows the
    // picture when it is moved, cut and pasted, or copied into another note, and nothing in the text can break.
    partial class NoteForm
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref Point lp);
        const int EM_GETSCROLLPOS = 0x4DD, EM_SETSCROLLPOS = 0x4DE, WM_SETREDRAW = 0x000B;

        // ---------- remembering the view while we peek at the text ----------
        Point SaveView(out int ss, out int sl)
        {
            ss = text.SelectionStart;
            sl = text.SelectionLength;
            Point p = Point.Empty;
            SendMessage(text.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref p);
            SendMessage(text.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            return p;
        }

        void RestoreView(Point scroll, int ss, int sl)
        {
            text.Select(ss, sl);
            SendMessage(text.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref scroll);
            SendMessage(text.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            text.Invalidate();
        }

        // ---------- finding images ----------
        // True if the character at idx is a picture (the selection must be free to move)
        bool IsImageRaw(int idx)
        {
            if (idx < 0 || idx >= text.TextLength) return false;
            text.Select(idx, 1);
            return (text.SelectionType & RichTextBoxSelectionTypes.Object) != 0;
        }

        // The fingerprint of the picture at idx, or null
        string ImageHashRaw(int idx)
        {
            if (!IsImageRaw(idx)) return null;
            return HashPicture(text.SelectedRtf);
        }

        // The picture's own bytes, taken out of the RTF ({\pict ... hex ...}), fingerprinted with MD5
        static string HashPicture(string rtf)
        {
            if (string.IsNullOrEmpty(rtf)) return null;
            int i = rtf.IndexOf("{\\pict", StringComparison.Ordinal);
            if (i < 0) return null;
            int depth = 0, j = i;
            for (; j < rtf.Length; j++)
            {
                char c = rtf[j];
                if (c == '\\') { j++; continue; }
                if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) break; }
            }
            if (j >= rtf.Length) return null;
            string inner = rtf.Substring(i + 1, j - i - 1);
            string before;
            do { before = inner; inner = Regex.Replace(inner, @"\{[^{}]*\}", ""); } while (inner != before);   // nested groups
            inner = Regex.Replace(inner, @"\\[a-zA-Z]+-?\d* ?", "");                                         // control words
            var hex = new StringBuilder(inner.Length);
            foreach (char c in inner)
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) hex.Append(char.ToLowerInvariant(c));
            if (hex.Length < 16) return null;
            using (var md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.ASCII.GetBytes(hex.ToString()));
                var sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        static ImageLink FindLink(string hash)
        {
            if (hash == null) return null;
            foreach (ImageLink l in NoteManager.Instance.Data.ImageLinks)
                if (l.Hash == hash) return l;
            return null;
        }

        static void SetLink(string hash, string url)
        {
            if (hash == null) return;
            var links = NoteManager.Instance.Data.ImageLinks;
            ImageLink l = FindLink(hash);
            if (string.IsNullOrEmpty(url)) { if (l != null) links.Remove(l); }
            else if (l != null) l.Url = url;
            else links.Add(new ImageLink { Hash = hash, Url = url });
            NoteManager.Instance.QueueSave();
        }

        // ---------- where the pictures are (asked from the text box itself) ----------
        [StructLayout(LayoutKind.Sequential)]
        struct REOBJECT
        {
            public int cbStruct, cp;
            public Guid clsid;
            public IntPtr poleobj, pstg, polesite;
            public int cx, cy;
            public uint dvaspect, dwFlags, dwUser;
        }

        [ComImport, Guid("00020D00-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IRichEditOle
        {
            [PreserveSig] int GetClientSite(out IntPtr site);
            [PreserveSig] int GetObjectCount();
            [PreserveSig] int GetLinkCount();
            [PreserveSig] int GetObject(int iob, ref REOBJECT obj, uint flags);
        }

        IRichEditOle reOle;

        // Character positions of every picture in the note, in order
        List<int> ImagePositions()
        {
            var l = new List<int>();
            try
            {
                if (reOle == null)
                {
                    IntPtr p;
                    SendMessage(text.Handle, EM_GETOLEINTERFACE, IntPtr.Zero, out p);
                    if (p == IntPtr.Zero) return l;
                    reOle = (IRichEditOle)Marshal.GetObjectForIUnknown(p);
                    Marshal.Release(p);
                }
                int n = reOle.GetObjectCount();
                for (int i = 0; i < n; i++)
                {
                    var o = new REOBJECT();
                    o.cbStruct = Marshal.SizeOf(typeof(REOBJECT));
                    if (reOle.GetObject(i, ref o, 0) == 0) l.Add(o.cp);
                }
            }
            catch { }
            l.Sort();
            return l;
        }

        // ---------- clicking a linked image ----------
        // Which picture (if any) is under the mouse: its character index, or -1. Nothing is selected or moved.
        public int ImageUnder(Point p)
        {
            try
            {
                int n = text.TextLength;
                if (n == 0) return -1;
                List<int> pics = ImagePositions();
                if (pics.Count == 0) return -1;
                int idx = text.GetCharIndexFromPosition(p);
                foreach (int c in new[] { idx, idx - 1 })
                {
                    if (c < 0 || c >= n || !pics.Contains(c)) continue;
                    Point a = text.GetPositionFromCharIndex(c);
                    Point b = text.GetPositionFromCharIndex(Math.Min(c + 1, n));
                    bool insideX = p.X >= a.X - 2 && (b.Y != a.Y || p.X <= b.X + 2);
                    if (insideX && p.Y >= a.Y - 2) return c;
                }
            }
            catch { }
            return -1;
        }

        // Which picture of this note it is (0 = the first one)
        int ImageOrdinal(int idx)
        {
            int k = 0;
            foreach (int c in ImagePositions()) if (c < idx) k++;
            return k;
        }

        // Double-click on a picture: add or change its link
        public void EditImageLinkAt(int idx)
        {
            if (idx < 0) return;
            text.Select(idx, 1);
            hoverIdx = -1;
            EditImageLink();
        }

        string OrdinalLink(int ordinal)
        {
            if (Data.ImageUrls == null) return null;
            string key = ordinal.ToString() + "\t";
            foreach (string s in Data.ImageUrls) if (s.StartsWith(key)) return s.Substring(key.Length);
            return null;
        }

        void SetOrdinalLink(int idx, string url)
        {
            if (Data.ImageUrls == null) Data.ImageUrls = new List<string>();
            string key = ImageOrdinal(idx).ToString() + "\t";
            Data.ImageUrls.RemoveAll(s => s.StartsWith(key));
            if (!string.IsNullOrEmpty(url)) Data.ImageUrls.Add(key + url);
            NoteManager.Instance.QueueSave();
        }

        // The link of the picture at idx: by the picture's fingerprint, else by its place in this note
        public string LinkOfImage(int idx)
        {
            if (idx < 0) return null;
            string url = null;
            if (NoteManager.Instance.Data.ImageLinks.Count > 0)
            {
                int ss, sl;
                Point view = SaveView(out ss, out sl);
                try { ImageLink l = FindLink(ImageHashRaw(idx)); if (l != null) url = l.Url; }
                catch { }
                finally { RestoreView(view, ss, sl); }
            }
            return url ?? OrdinalLink(ImageOrdinal(idx));
        }

        // True if the mouse is over a picture that has a link (for the hand cursor)
        public bool HasLinkAt(Point p)
        {
            if (NoteManager.Instance.Data.ImageLinks.Count == 0 && (Data.ImageUrls == null || Data.ImageUrls.Count == 0)) return false;
            int idx = ImageUnder(p);
            if (idx < 0) return false;
            if (idx == hoverIdx && text.TextLength == hoverLen) return hoverHas;
            hoverIdx = idx; hoverLen = text.TextLength;
            hoverHas = LinkOfImage(idx) != null;
            return hoverHas;
        }
        int hoverIdx = -1, hoverLen = -1;
        bool hoverHas;

        // Called before the text box sees a left click: a click on a linked picture opens the link
        public bool TryOpenImageLinkAt(Point p)
        {
            int idx = ImageUnder(p);
            string url = LinkOfImage(idx);
            if (url == null) return false;
            OpenLink(url);
            return true;
        }

        // ---------- Ctrl+K ----------
        // With an image selected (click it first): add, change or remove its link
        void EditImageLink()
        {
            int ss, sl;
            string hash = null;
            Point view = SaveView(out ss, out sl);
            try
            {
                for (int i = ss; i < ss + Math.Max(sl, 1) && hash == null; i++) hash = ImageHashRaw(i);
            }
            catch { }
            finally { RestoreView(view, ss, sl); }

            if (hash == null)
            {
                MessageBox.Show(this, "Double-click an image (or click it and press Ctrl+K) to give it a link.",
                    "Image link", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int imgIdx = ss;
            foreach (int c in ImagePositions()) if (c >= ss && c < ss + Math.Max(sl, 1)) { imgIdx = c; break; }
            ImageLink cur = FindLink(hash);
            string start = cur != null ? cur.Url : (OrdinalLink(ImageOrdinal(imgIdx)) ?? "");
            if (start.Length == 0)
            {
                try
                {
                    string clip = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                    if (LooksLikeUrl(clip)) start = clip;
                }
                catch { }
            }

            string url = InputBox.Ask(this, "Image link",
                "Web address to open when this image is clicked (leave empty to remove the link):", start);
            if (url == null) return;
            url = url.Trim();
            if (url.Length > 0 && !Regex.IsMatch(url, @"^[a-zA-Z][a-zA-Z0-9+.-]*:")) url = "https://" + url;
            SetLink(hash, url);
            SetOrdinalLink(imgIdx, url);
            hoverIdx = -1;
        }

        static bool LooksLikeUrl(string s)
        {
            return Regex.IsMatch(s ?? "", @"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase);
        }

        // ---------- pasting an image copied from a web page ----------
        // Pastes it ourselves, then links every pasted picture to the page it came from. Returns false
        // (and pastes nothing) when the clipboard isn't a web image, so the normal paste runs instead.
        public bool PasteWebImage()
        {
            string source = null;
            try
            {
                if (!Clipboard.ContainsImage() || !Clipboard.ContainsText(TextDataFormat.Html)) return false;
                Match m = Regex.Match(Clipboard.GetText(TextDataFormat.Html), @"^SourceURL:(\S+)", RegexOptions.Multiline);
                if (m.Success) source = m.Groups[1].Value.Trim();
            }
            catch { return false; }
            if (string.IsNullOrEmpty(source) || !LooksLikeUrl(source)) return false;

            int from = text.SelectionStart;
            text.Paste();
            int to = text.SelectionStart;

            int ss, sl;
            Point view = SaveView(out ss, out sl);
            try
            {
                for (int i = from; i < to; i++)
                {
                    string h = ImageHashRaw(i);
                    if (h != null && FindLink(h) == null) { SetLink(h, source); SetOrdinalLink(i, source); }
                }
            }
            catch { }
            finally { RestoreView(view, ss, sl); }
            return true;
        }
    }

    // A small "type a value" box
    static class InputBox
    {
        public static string Ask(IWin32Window owner, string title, string prompt, string value)
        {
            using (var f = new Form())
            {
                f.Text = title;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.ShowInTaskbar = false;
                f.TopMost = true;
                f.AutoScaleMode = AutoScaleMode.None;
                f.ClientSize = new Size(NoteForm.S(420), NoteForm.S(116));

                var label = new Label { Text = prompt };
                label.SetBounds(NoteForm.S(12), NoteForm.S(10), NoteForm.S(396), NoteForm.S(34));

                var box = new TextBox { Text = value ?? "" };
                box.SetBounds(NoteForm.S(12), NoteForm.S(46), NoteForm.S(396), NoteForm.S(24));

                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
                ok.SetBounds(NoteForm.S(252), NoteForm.S(80), NoteForm.S(75), NoteForm.S(26));
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
                cancel.SetBounds(NoteForm.S(333), NoteForm.S(80), NoteForm.S(75), NoteForm.S(26));

                f.Controls.AddRange(new Control[] { label, box, ok, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.Shown += (s, e) => { box.Focus(); box.SelectAll(); };
                return f.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
            }
        }
    }
}
