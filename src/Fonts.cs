using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Stickies_Window
{
    // When the default font or size changes in Settings, existing notes follow it.
    // Only the note's main text changes: text in the note's most common size gets the new size, and text in
    // the old default font gets the new font. Headings you sized yourself, code blocks and checkboxes stay.
    partial class NoteForm
    {
        public void ApplyDefaultFont(string oldFace, string newFace, float newSize)
        {
            int n = text.TextLength;
            if (n == 0)
            {
                try { text.Font = new Font(newFace, newSize, text.Font.Style); } catch { }
                return;
            }

            int ss, sl;
            Point view = SaveView(out ss, out sl);
            try
            {
                string t = text.Text;
                var faces = new string[n];
                var sizes = new int[n];
                var skip = new bool[n];
                var count = new Dictionary<int, int>();
                int codeW = ColorTranslator.ToWin32(CodeBack);

                for (int i = 0; i < n; i++)
                {
                    text.Select(i, 1);
                    CHARFORMAT2 cf = GetCf(text);
                    faces[i] = (cf.dwMask & CFM_FACE) != 0 ? cf.szFaceName : null;
                    sizes[i] = (cf.dwMask & CFM_SIZE) != 0 ? cf.yHeight : 0;
                    bool code = (cf.dwMask & CFM_BACKCOLOR) != 0 && (cf.dwEffects & CFE_AUTOBACKCOLOR) == 0 && cf.crBackColor == codeW;
                    skip[i] = code || (cf.dwMask & CFM_SIZE) == 0 || t[i] == '\uFFFC';
                    if (!skip[i] && !char.IsWhiteSpace(t[i]) && sizes[i] > 0)
                    {
                        int c;
                        count.TryGetValue(sizes[i], out c);
                        count[sizes[i]] = c + 1;
                    }
                }

                int body = 0, best = -1;
                foreach (var kv in count) if (kv.Value > best) { best = kv.Value; body = kv.Key; }
                int newH = (int)Math.Round(newSize * 20);

                Func<int, int> action = i =>
                {
                    if (skip[i]) return 0;
                    int a = 0;
                    if (body != 0 && sizes[i] == body) a |= 1;
                    if (faces[i] != null && string.Equals(faces[i], oldFace, StringComparison.OrdinalIgnoreCase)) a |= 2;
                    return a;
                };

                int k = 0;
                while (k < n)
                {
                    int act = action(k);
                    if (act == 0) { k++; continue; }
                    int j = k + 1;
                    while (j < n && action(j) == act) j++;
                    text.Select(k, j - k);
                    if ((act & 2) != 0) SetFace(text, newFace);
                    if ((act & 1) != 0)
                    {
                        CHARFORMAT2 cf = NewCf(CFM_SIZE);
                        cf.yHeight = newH;
                        SetCf(text, cf);
                    }
                    k = j;
                }
                dirty = true;
            }
            catch (Exception ex) { Log.Write("apply font: " + ex.Message); }
            finally { RestoreView(view, ss, sl); }
        }
    }
}
