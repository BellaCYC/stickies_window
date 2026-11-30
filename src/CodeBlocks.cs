using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Stickies_Window
{
    // Code blocks, Markdown style:
    //   ```  then Enter (or Space)          -> a code block labeled "auto" that guesses its language from what you type
    //   ```python  then Enter (or Space)    -> a code block in that language
    // Inside a block: Enter keeps the indent. Leave it with ``` + Enter on its own line, or Enter on two empty lines.
    // The first line of a block is its label: type a language there any time to change it.
    // A block looks like Notion's dark code block: a dark rounded box that lets a little of the note's own
    // color show through (so it feels see-through), a soft border, the language in small gray letters at its
    // top right, Consolas text and One Dark syntax colors.
    partial class NoteForm
    {
        // dark, tinted by the note color
        Color CodeBack
        {
            get
            {
                Color n = Palette.For(Data), d = Color.FromArgb(0x1C, 0x1D, 0x21);
                const double k = 0.86;
                return Color.FromArgb((int)(n.R + (d.R - n.R) * k), (int)(n.G + (d.G - n.G) * k), (int)(n.B + (d.B - n.B) * k));
            }
        }
        Color CodeBorder { get { Color b = CodeBack; return Color.FromArgb(Math.Min(255, b.R + 34), Math.Min(255, b.G + 34), Math.Min(255, b.B + 34)); } }

        // any dark background marks a code block (highlights are always light colors)
        static bool IsCodeBackRef(int colorref)
        {
            Color c = ColorTranslator.FromWin32(colorref);
            return Palette.Luminance(c) < 0.06;
        }

        static readonly Color CodeText = Color.FromArgb(0xE3, 0xE5, 0xE8);
        static readonly Color CodeLabel = Color.FromArgb(0x9A, 0x9E, 0xA6);
        static readonly Color CKeyword = Color.FromArgb(0xC6, 0x78, 0xDD);
        static readonly Color CString = Color.FromArgb(0x98, 0xC3, 0x79);
        static readonly Color CComment = Color.FromArgb(0x7F, 0x84, 0x8E);
        static readonly Color CNumber = Color.FromArgb(0xD1, 0x9A, 0x66);
        static readonly Color CFunction = Color.FromArgb(0x61, 0xAF, 0xEF);
        static readonly Color CType = Color.FromArgb(0xE5, 0xC0, 0x7B);
        static readonly Color CProperty = Color.FromArgb(0xE0, 0x6C, 0x75);
        const string CodeFont = "Consolas", LabelFont = "Segoe UI";
        static int CodePad { get { return S(12); } }      // space between the box edge and the code

        Timer codeTimer;
        bool codeBusy;
        bool mayHaveCode;                                       // this note has (or had) a code block
        readonly List<int[]> codeBoxes = new List<int[]>();     // first and last character of each block

        // ---------- the box drawn around each block ----------
        // Finds the blocks (a moment after typing stops, not while painting)
        void RefreshCodeBoxes()
        {
            if (IsDisposed || !text.IsHandleCreated) return;
            if (!mayHaveCode)
            {
                if (codeBoxes.Count > 0) { codeBoxes.Clear(); text.Invalidate(); }
                return;
            }
            var found = new List<int[]>();
            int ss, sl;
            Point view = SaveView(out ss, out sl);
            try
            {
                string t = text.Text;
                int ls = 0, blockStart = -1, prevEnd = 0;
                while (true)
                {
                    int le = t.IndexOf('\n', ls);
                    if (le < 0) le = t.Length;
                    bool code = IsCodeLine(ls);
                    if (code && blockStart < 0) blockStart = ls;
                    if (!code && blockStart >= 0) { found.Add(new[] { blockStart, prevEnd }); blockStart = -1; }
                    prevEnd = le;
                    if (le >= t.Length) break;
                    ls = le + 1;
                }
                if (blockStart >= 0) found.Add(new[] { blockStart, prevEnd });
            }
            catch { }
            finally
            {
                codeBoxes.Clear();
                codeBoxes.AddRange(found);
                RestoreView(view, ss, sl);
            }
        }

        // Called after the text box paints: fills the parts of each block that have no text in them (padding,
        // the space after short lines, the rounded corners) and draws the thin border, so a block reads as one box
        public void PaintCodeBoxes()
        {
            if (codeBoxes.Count == 0 || !text.IsHandleCreated) return;
            int n = text.TextLength;
            int left = S(2), right = viewport.ClientSize.Width - S(4);
            if (right <= left + S(30)) return;
            int lineH = Math.Max(text.Font.Height, S(10));
            string t = text.Text;
            using (Graphics g = text.CreateGraphics())
            using (var fill = new SolidBrush(CodeBack))
            using (var pen = new Pen(CodeBorder))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (int[] b in codeBoxes)
                {
                    int s0 = Math.Min(b[0], n), e0 = Math.Min(b[1], n);
                    Point ps = text.GetPositionFromCharIndex(s0);
                    Point pe = text.GetPositionFromCharIndex(e0);
                    int top = ps.Y - S(3);
                    int bottom = e0 < n ? text.GetPositionFromCharIndex(e0 + 1).Y : pe.Y + lineH;
                    if (bottom < 0 || top > text.ClientSize.Height || bottom <= top) continue;
                    var box = new Rectangle(left, top, right - left, bottom - top);
                    using (var path = RoundRect(box, S(6)))
                    {
                        g.SetClip(path);
                        g.FillRectangle(fill, left, top, right - left, ps.Y - top);           // top padding
                        int ls = s0;
                        while (true)
                        {
                            int le = t.IndexOf('\n', ls);
                            if (le < 0 || le > e0) le = e0;
                            Point a = text.GetPositionFromCharIndex(ls);
                            Point z = text.GetPositionFromCharIndex(le);
                            int nextY = le < n ? text.GetPositionFromCharIndex(le + 1).Y : z.Y + lineH;
                            if (le >= e0) nextY = bottom;
                            g.FillRectangle(fill, left, a.Y, Math.Max(0, a.X - left), Math.Max(0, nextY - a.Y));   // left of the text
                            g.FillRectangle(fill, z.X, z.Y, Math.Max(0, right - z.X), Math.Max(0, nextY - z.Y));   // after the line
                            if (le >= e0) break;
                            ls = le + 1;
                        }
                        g.ResetClip();
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        void NoteMayHaveCode(string rtf)
        {
            if (rtf != null && rtf.Contains("Consolas")) mayHaveCode = true;
        }

        // ---------- is this line inside a code block? ----------
        bool IsCodeLine(int lineStart)
        {
            int n = text.TextLength;
            if (lineStart < n) text.Select(lineStart, 1); else text.Select(n, 0);
            CHARFORMAT2 cf = GetCf(text);
            return (cf.dwMask & CFM_BACKCOLOR) != 0 && (cf.dwEffects & CFE_AUTOBACKCOLOR) == 0
                   && IsCodeBackRef(cf.crBackColor);
        }

        bool IsCodeLineKeepView(int lineStart)
        {
            int ss, sl;
            Point view = SaveView(out ss, out sl);
            try { return IsCodeLine(lineStart); }
            finally { RestoreView(view, ss, sl); }
        }

        void CodeFormat(int start, int length, Color color, bool italic)
        {
            text.Select(start, length);
            SetFace(text, CodeFont);
            SetBack(text, CodeBack);
            SetTextColor(text, color);
            SetEffect(text, CFM_ITALIC, italic);
            SetEffect(text, CFM_BOLD, false);
            SetEffect(text, CFM_UNDERLINE, false);
            SetEffect(text, CFM_STRIKEOUT, false);
            text.SelectionIndent = CodePad;
            text.SelectionRightIndent = CodePad;
            text.SelectionAlignment = HorizontalAlignment.Left;
        }

        // The language label: small gray letters at the right
        void LabelFormat(int start, int length)
        {
            text.Select(start, length);
            Font f = text.SelectionFont ?? text.Font;
            SetFace(text, LabelFont);
            CHARFORMAT2 cf = NewCf(CFM_SIZE);
            cf.yHeight = LabelTwips(f.Size);
            SetCf(text, cf);
            SetBack(text, CodeBack);
            SetTextColor(text, CodeLabel);
            SetEffect(text, CFM_ITALIC, false);
            SetEffect(text, CFM_BOLD, false);
            text.SelectionIndent = CodePad;
            text.SelectionRightIndent = CodePad;
            text.SelectionAlignment = HorizontalAlignment.Right;
        }

        static int LabelTwips(float bodySize)
        {
            return (int)Math.Round(Math.Max(7f, Math.Min(bodySize * 0.75f, 10f)) * 20);
        }

        void NormalFormat(int start, int length)
        {
            text.Select(start, length);
            SetFace(text, text.Font.Name);
            ClearBack(text);
            SetTextColor(text, DefaultText);
            SetEffect(text, CFM_ITALIC, false);
        }

        // ---------- Enter / Space ----------
        // Returns true if the key was used for a code block
        public bool HandleCodeKey(Keys k)
        {
            if (text.SelectionLength != 0) return false;
            string t = text.Text;
            int caret = Math.Min(text.SelectionStart, t.Length);
            int ls = caret == 0 ? 0 : t.LastIndexOf('\n', caret - 1) + 1;
            int le = t.IndexOf('\n', caret);
            if (le < 0) le = t.Length;
            string before = t.Substring(ls, caret - ls);
            string line = t.Substring(ls, le - ls);

            Match start = Regex.Match(before, @"^\s*```([A-Za-z0-9+#._-]*)\s*$");
            if (k == Keys.Space && !start.Success) return false;     // typing spaces stays fast

            bool inCode = IsCodeLineKeepView(ls);
            if (!(start.Success && caret == le && !inCode) && (k != Keys.Return || !inCode)) return false;
            try
            {
                codeBusy = true;
                if (start.Success && caret == le && !inCode)
                {
                    StartCodeBlock(ls, caret, start.Groups[1].Value);
                    return true;
                }

                // ``` alone on a line inside a block: the block ends here
                if (line.Trim() == "```")
                {
                    ReplaceStyled(ls, le - ls + (le < t.Length ? 1 : 0), "\n", false, ls);
                    return true;
                }

                // Enter on an empty line just after another empty code line: leave the block
                // (lines holding only the indent count as empty)
                if (line.Trim().Length == 0 && ls > 0)
                {
                    int pe = ls - 1;                                   // the line break ending the previous line
                    int ps = pe == 0 ? 0 : t.LastIndexOf('\n', pe - 1) + 1;
                    if (t.Substring(ps, pe - ps).Trim().Length == 0 && IsCodeLineKeepView(ps))
                    {
                        ReplaceStyled(ps, le - ps + (le < t.Length ? 1 : 0), "\n", false, ps);
                        return true;
                    }
                }

                // a new code line that keeps this line's indent
                int ind = 0;
                while (ind < before.Length && (before[ind] == ' ' || before[ind] == '\t')) ind++;
                text.SelectedText = "\n" + before.Substring(0, ind);
                return true;
            }
            finally
            {
                codeBusy = false;
                ScheduleCode();
            }
        }

        // The ```lang line becomes the label line plus an empty code line, in ONE edit (one Undo step)
        void StartCodeBlock(int ls, int caret, string lang)
        {
            string label = lang.Length > 0 ? lang.ToLowerInvariant() : "auto";
            int len = caret - ls + (caret < text.TextLength ? 1 : 0);      // the line and its line break
            ReplaceStyled(ls, len, label + "\n\n", true, ls + label.Length + 1, label.Length);
        }

        // Puts s in place of [start, start+length) as one edit, so a single Undo takes it back.
        // code: the code-block look (the first labelLen characters get the gray label color); otherwise normal text.
        void ReplaceStyled(int start, int length, string s, bool code, int caretAfter, int labelLen = 0)
        {
            Font f = text.SelectionFont ?? text.Font;
            using (var tmp = new RichTextBox())
            {
                tmp.Font = code ? f : text.Font;
                tmp.ForeColor = DefaultText;
                tmp.Text = s;
                tmp.SelectAll();
                if (code)
                {
                    SetFace(tmp, CodeFont);
                    SetBack(tmp, CodeBack);
                    SetTextColor(tmp, CodeText);
                    SetEffect(tmp, CFM_ITALIC, false);
                    tmp.SelectionIndent = CodePad;
                    tmp.SelectionRightIndent = CodePad;
                    if (labelLen > 0)
                    {
                        tmp.Select(0, labelLen);
                        SetFace(tmp, LabelFont);
                        CHARFORMAT2 cf = NewCf(CFM_SIZE);
                        cf.yHeight = LabelTwips(f.Size);
                        SetCf(tmp, cf);
                        SetTextColor(tmp, CodeLabel);
                        tmp.SelectionAlignment = HorizontalAlignment.Right;
                    }
                    mayHaveCode = true;
                }
                else
                {
                    SetFace(tmp, text.Font.Name);
                    ClearBack(tmp);
                    SetTextColor(tmp, DefaultText);
                    tmp.SelectionIndent = 0;
                    tmp.SelectionRightIndent = 0;
                    tmp.SelectionAlignment = HorizontalAlignment.Left;
                }
                string rtf = StripFinalPar(tmp.Rtf);
                text.Select(start, Math.Max(0, Math.Min(length, text.TextLength - start)));
                text.SelectedRtf = rtf;
            }
            text.Select(Math.Min(caretAfter, text.TextLength), 0);
        }

        // ---------- syntax colors (a moment after you stop typing) ----------
        void ScheduleCode()
        {
            if (codeBusy) return;
            if (text.Composing) return;                 // never while a Chinese word is being typed
            if (codeTimer == null)
            {
                codeTimer = new Timer();
                codeTimer.Interval = 350;
                codeTimer.Tick += (s, e) =>
                {
                    codeTimer.Stop();
                    if (text.Composing) { codeTimer.Start(); return; }
                    HighlightBlockAtCaret();
                    RefreshCodeBoxes();
                };
            }
            codeTimer.Stop();
            codeTimer.Start();
        }

        // Only while typing inside a code block (checked without moving anything)
        bool CaretInCode()
        {
            CHARFORMAT2 cf = GetCf(text);
            return (cf.dwMask & CFM_BACKCOLOR) != 0 && (cf.dwEffects & CFE_AUTOBACKCOLOR) == 0
                   && IsCodeBackRef(cf.crBackColor);
        }

        void HighlightBlockAtCaret()
        {
            if (codeBusy || IsDisposed || text.TextLength == 0 || !text.IsHandleCreated) return;
            if (!CaretInCode()) return;
            int ss, sl;
            Point view = SaveView(out ss, out sl);
            codeBusy = true;
            TomUndo(TomSuspend);
            try
            {
                string t = text.Text;
                var starts = new List<int>();
                starts.Add(0);
                for (int i = 0; i < t.Length; i++) if (t[i] == '\n') starts.Add(i + 1);
                int ci = 0;
                for (int i = 0; i < starts.Count; i++) if (starts[i] <= ss) ci = i;
                if (!IsCodeLine(starts[ci])) return;

                int a = ci, b = ci;
                while (a > 0 && IsCodeLine(starts[a - 1])) a--;
                while (b + 1 < starts.Count && IsCodeLine(starts[b + 1])) b++;

                int blockStart = starts[a];
                int blockEnd = b + 1 < starts.Count ? starts[b + 1] - 1 : t.Length;
                int labelEnd = t.IndexOf('\n', blockStart);
                if (labelEnd < 0 || labelEnd > blockEnd) labelEnd = blockEnd;
                string label = t.Substring(blockStart, labelEnd - blockStart).Trim();
                int bodyStart = Math.Min(labelEnd + 1, blockEnd);
                string body = t.Substring(bodyStart, blockEnd - bodyStart);

                // "auto": guess the language and show the guess on the label line
                string lang;
                bool auto = label.Length == 0 || label.StartsWith("auto", StringComparison.OrdinalIgnoreCase);
                if (auto) lang = DetectLanguage(body);
                else lang = NormalizeLanguage(label);

                LabelFormat(blockStart, labelEnd - blockStart + (labelEnd < text.TextLength ? 1 : 0));
                if (blockEnd > bodyStart)
                {
                    CodeFormat(bodyStart, blockEnd - bodyStart, CodeText, false);
                    foreach (var tok in Tokenize(lang, body))
                    {
                        text.Select(bodyStart + tok.Start, tok.Length);
                        SetTextColor(text, tok.Color);
                    }
                }
            }
            catch (Exception ex) { Log.Write("code block: " + ex.Message); }
            finally
            {
                TomUndo(TomResume);
                codeBusy = false;
                RestoreView(view, ss, sl);
            }
        }

        // ---------- language guess ----------
        static readonly Dictionary<string, string[]> Hints = new Dictionary<string, string[]>
        {
            { "python", new[] { "def ", "import ", "elif ", "print(", "self.", "None", "True", "False", "):", "lambda " } },
            { "javascript", new[] { "function", "const ", "let ", "=>", "console.log", "===", "document.", "var " } },
            { "typescript", new[] { ": string", ": number", "interface ", ": boolean", "type ", "<T>" } },
            { "java", new[] { "public class", "System.out", "public static void", "private ", "new ", "String[]" } },
            { "csharp", new[] { "using System", "namespace ", "Console.Write", "public void", "var ", "string " } },
            { "cpp", new[] { "#include", "std::", "cout", "cin", "printf", "int main", "->" } },
            { "html", new[] { "<div", "<html", "</", "<p>", "<body", "<head", "<span", "class=\"" } },
            { "css", new[] { "px;", "color:", "margin:", "padding:", "font-", "display:", "{" } },
            { "sql", new[] { "select ", "from ", "where ", "insert ", "update ", "create table", "join " } },
            { "bash", new[] { "#!/bin", "echo ", "sudo ", "cd ", "fi", "export ", "$(" } },
            { "json", new[] { "\":", "{\"", "[{" } }
        };

        static string DetectLanguage(string code)
        {
            if (code.Trim().Length == 0) return "text";
            string low = code.ToLowerInvariant();
            string best = "text";
            int bestScore = 0;
            foreach (var kv in Hints)
            {
                int score = 0;
                foreach (string h in kv.Value)
                {
                    string needle = kv.Key == "sql" ? h : h;
                    string hay = kv.Key == "sql" || kv.Key == "html" ? low : code;
                    int at = 0;
                    while ((at = hay.IndexOf(needle, at, StringComparison.Ordinal)) >= 0) { score++; at += needle.Length; }
                }
                if (kv.Key == "json" && !(code.TrimStart().StartsWith("{") || code.TrimStart().StartsWith("["))) score = 0;
                if (score > bestScore) { bestScore = score; best = kv.Key; }
            }
            return bestScore >= 1 ? best : "text";
        }

        static string NormalizeLanguage(string label)
        {
            string l = label.ToLowerInvariant().Trim();
            switch (l)
            {
                case "py": case "python3": return "python";
                case "js": case "jsx": case "node": return "javascript";
                case "ts": case "tsx": return "typescript";
                case "c#": case "cs": return "csharp";
                case "c": case "c++": case "h": case "hpp": return "cpp";
                case "sh": case "shell": case "zsh": case "powershell": case "ps": case "bat": case "cmd": return "bash";
                case "htm": case "xml": case "svg": return "html";
                case "scss": case "less": return "css";
                case "mysql": case "sqlite": case "postgres": return "sql";
            }
            return l;
        }

        // ---------- tokens ----------
        class Tok { public int Start, Length; public Color Color; }

        static readonly Dictionary<string, HashSet<string>> Keywords = new Dictionary<string, HashSet<string>>
        {
            { "python", Set("and as assert async await break class continue def del elif else except False finally for from global if import in is lambda None nonlocal not or pass raise return True try while with yield self") },
            { "javascript", Set("break case catch class const continue debugger default delete do else export extends false finally for function if import in instanceof let new null return super switch this throw true try typeof var void while with yield async await of undefined") },
            { "typescript", Set("break case catch class const continue default delete do else export extends false finally for function if import in instanceof let new null return super switch this throw true try typeof var void while yield async await of interface type enum implements public private protected readonly as any number string boolean undefined") },
            { "java", Set("abstract boolean break byte case catch char class continue default do double else enum extends final finally float for if implements import instanceof int interface long new null package private protected public return short static super switch this throw throws true false try void while var") },
            { "csharp", Set("abstract as base bool break byte case catch char class const continue decimal default do double else enum false finally float for foreach if in int interface internal is long namespace new null object out override private protected public readonly ref return static string struct switch this throw true try using var virtual void while async await") },
            { "cpp", Set("auto bool break case char class const continue default delete do double else enum extern false float for goto if inline int long namespace new nullptr private protected public return short signed sizeof static struct switch template this true typedef typename union unsigned using virtual void volatile while include define std") },
            { "sql", Set("select from where insert into values update set delete create table drop alter join left right inner outer on group by order having limit as and or not null is in like distinct count sum avg min max primary key foreign references int varchar text union all exists between case when then else end") },
            { "bash", Set("if then else elif fi for do done while until case esac function in echo exit return export local sudo cd ls cat grep source") },
            { "json", Set("true false null") }
        };

        static HashSet<string> Set(string words)
        {
            return new HashSet<string>(words.Split(' '), StringComparer.Ordinal);
        }

        static readonly Regex CLike = new Regex(
            @"(?<c>//[^\n]*|/\*[\s\S]*?(\*/|$))|(?<s>""(\\.|[^""\\\n])*""?|'(\\.|[^'\\\n])*'?|`(\\.|[^`\\])*`?)|(?<n>\b(0x[0-9a-fA-F]+|\d+(\.\d+)?)\b)|(?<p>^[ \t]*#[a-zA-Z]+)|(?<w>\b[A-Za-z_][A-Za-z0-9_]*\b)",
            RegexOptions.Multiline);
        static readonly Regex HashComment = new Regex(
            @"(?<c>#[^\n]*)|(?<s>""""""[\s\S]*?(""""""|$)|'''[\s\S]*?('''|$)|""(\\.|[^""\\\n])*""?|'(\\.|[^'\\\n])*'?)|(?<n>\b\d+(\.\d+)?\b)|(?<w>\b[A-Za-z_][A-Za-z0-9_]*\b)",
            RegexOptions.Multiline);
        static readonly Regex SqlRx = new Regex(
            @"(?<c>--[^\n]*)|(?<s>'(''|[^'\n])*'?|""[^""\n]*""?)|(?<n>\b\d+(\.\d+)?\b)|(?<w>\b[A-Za-z_][A-Za-z0-9_]*\b)",
            RegexOptions.Multiline);
        static readonly Regex HtmlRx = new Regex(
            @"(?<c><!--[\s\S]*?(-->|$))|(?<t></?[A-Za-z][A-Za-z0-9-]*|/?>)|(?<a>\b[A-Za-z-]+(?==))|(?<s>""[^""]*""?|'[^']*'?)",
            RegexOptions.Multiline);
        static readonly Regex CssRx = new Regex(
            @"(?<c>/\*[\s\S]*?(\*/|$))|(?<a>[A-Za-z-]+(?=\s*:))|(?<s>""[^""\n]*""?|'[^'\n]*'?)|(?<n>-?\b\d+(\.\d+)?(px|em|rem|%|s|vh|vw)?\b|#[0-9a-fA-F]{3,8}\b)|(?<t>[.#]?[A-Za-z][A-Za-z0-9_-]*(?=[^{}\n]*\{))",
            RegexOptions.Multiline);
        static readonly Regex JsonRx = new Regex(
            @"(?<a>""(\\.|[^""\\\n])*""(?=\s*:))|(?<s>""(\\.|[^""\\\n])*""?)|(?<n>-?\b\d+(\.\d+)?([eE][+-]?\d+)?\b)|(?<w>\b[a-z]+\b)",
            RegexOptions.Multiline);
        static readonly Regex Plain = new Regex(
            @"(?<s>""(\\.|[^""\\\n])*""|'(\\.|[^'\\\n])*')|(?<n>\b\d+(\.\d+)?\b)", RegexOptions.Multiline);

        static List<Tok> Tokenize(string lang, string code)
        {
            var list = new List<Tok>();
            Regex rx;
            switch (lang)
            {
                case "python": case "bash": rx = HashComment; break;
                case "sql": rx = SqlRx; break;
                case "html": rx = HtmlRx; break;
                case "css": rx = CssRx; break;
                case "json": rx = JsonRx; break;
                case "javascript": case "typescript": case "java": case "csharp": case "cpp": rx = CLike; break;
                default: rx = Plain; break;
            }
            HashSet<string> kw;
            Keywords.TryGetValue(lang, out kw);
            bool caseless = lang == "sql";

            foreach (Match m in rx.Matches(code))
            {
                if (m.Length == 0) continue;
                Color? c = null;
                if (m.Groups["c"].Success) c = CComment;
                else if (m.Groups["s"].Success) c = CString;
                else if (m.Groups["n"].Success) c = CNumber;
                else if (m.Groups["p"].Success) c = CKeyword;
                else if (m.Groups["t"].Success) c = lang == "css" ? CFunction : CKeyword;
                else if (m.Groups["a"].Success) c = CProperty;
                else if (m.Groups["w"].Success)
                {
                    string w = m.Value;
                    if (kw != null && kw.Contains(caseless ? w.ToLowerInvariant() : w)) c = CKeyword;
                    else
                    {
                        int after = m.Index + m.Length;
                        while (after < code.Length && (code[after] == ' ' || code[after] == '\t')) after++;
                        if (after < code.Length && code[after] == '(') c = CFunction;
                        else if (lang != "python" && lang != "bash" && lang != "sql" && char.IsUpper(w[0]) && w.Length > 1) c = CType;
                    }
                }
                if (c.HasValue) list.Add(new Tok { Start = m.Index, Length = m.Length, Color = c.Value });
            }
            return list;
        }

        // ---------- keeping our coloring out of Undo (Text Object Model, where available) ----------
        const int EM_GETOLEINTERFACE = 0x43C, TomSuspend = -9999995, TomResume = -9999994;
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, out IntPtr l);
        object tomDoc;
        bool tomFailed;

        void TomUndo(int what)
        {
            if (tomFailed) return;
            try
            {
                if (tomDoc == null)
                {
                    IntPtr p;
                    SendMessage(text.Handle, EM_GETOLEINTERFACE, IntPtr.Zero, out p);
                    if (p == IntPtr.Zero) { tomFailed = true; return; }
                    tomDoc = Marshal.GetObjectForIUnknown(p);
                    Marshal.Release(p);
                }
                tomDoc.GetType().InvokeMember("Undo", BindingFlags.InvokeMethod, null, tomDoc, new object[] { what });
            }
            catch { tomFailed = true; }
        }
    }
}
