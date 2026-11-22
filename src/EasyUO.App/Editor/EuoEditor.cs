using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EasyUO.App.Editor
{
    /// <summary>
    /// The script editor: a RichTextBox that colours the EasyUO language as it is typed.
    ///
    /// The vocabulary and tokenizer live in <see cref="EuoSyntax"/>; this class only turns the
    /// spans into character formatting. Formatting is deferred by a short timer so a burst of
    /// keystrokes is one pass, and the caret, selection and first visible line are restored
    /// around the pass so colouring never moves the user.
    /// </summary>
    public sealed class EuoEditor : RichTextBox
    {
        private const int WmSetRedraw = 0x000B;
        private const int WmHScroll = 0x0114;
        private const int WmVScroll = 0x0115;
        private const int WmMouseWheel = 0x020A;
        private const int EmGetFirstVisibleLine = 0x00CE;
        private const int EmLineScroll = 0x00B6;

        private static readonly Color CommandColor = Color.Black;
        private static readonly Color SystemColor = Color.FromArgb(0, 128, 192);
        private static readonly Color CommentColor = Color.FromArgb(128, 128, 128);
        private static readonly Color LiteralColor = Color.FromArgb(0, 213, 0);
        private static readonly Color OperatorColor = Color.Red;

        private readonly Timer highlightTimer = new Timer();
        private readonly List<EuoToken> tokens = new List<EuoToken>();

        private Font regularFont;
        private Font boldFont;
        private Font italicFont;
        private Font boldItalicFont;
        private bool highlighting;
        private bool disposed;

        public EuoEditor()
        {
            highlightTimer.Interval = 120;
            highlightTimer.Tick += delegate
            {
                highlightTimer.Stop();
                HighlightNow();
            };

            DetectUrls = false;
            HideSelection = false;
            WordWrap = false;
            AcceptsTab = true;
            BackColor = Color.White;
            ForeColor = Color.Black;

            SelectionChanged += delegate { ScheduleHighlight(); };
            VisibleChanged += delegate { ScheduleHighlight(); };
        }

        /// <summary>Runs the pending colour pass now. Called by the timer; public for tests.</summary>
        public void HighlightNow()
        {
            if (disposed || highlighting || !IsHandleCreated)
            {
                return;
            }

            highlighting = true;
            highlightTimer.Stop();
            int savedStart = SelectionStart;
            int savedLength = SelectionLength;
            int savedLine = SendMessage(Handle, EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32();

            SendMessage(Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);

            try
            {
                Font baseFont = BaseFont();
                ApplyVisibleText(baseFont);

                int length = TextLength;
                int start = Math.Min(savedStart, length);
                int selectionLength = Math.Min(savedLength, length - start);
                Select(start, selectionLength);

                // Leave the insertion point on the default attributes, so the next typed
                // character is coloured by the next pass rather than inheriting the token
                // that happened to end at the caret. Do not repaint a real selection's
                // formatting: it would turn the selected token back to the default colour.
                if (selectionLength == 0)
                {
                    SelectionFont = baseFont;
                    SelectionColor = ForeColor;
                }

                int now = SendMessage(Handle, EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if (now != savedLine)
                {
                    SendMessage(Handle, EmLineScroll, IntPtr.Zero, (IntPtr)(savedLine - now));
                }
            }
            finally
            {
                SendMessage(Handle, WmSetRedraw, (IntPtr)1, IntPtr.Zero);
                Invalidate();
                highlighting = false;
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            ScheduleHighlight();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);

            // RichTextBox.Font reflects the current selection, so selecting a bold command
            // fires this with a bold face. Only a change of family or size is a real editor
            // font change; the token style pass keeps its own regular base font.
            if (highlighting)
            {
                return;
            }

            bool baseChanged = regularFont == null
                || regularFont.FontFamily.Name != Font.FontFamily.Name
                || regularFont.Size != Font.Size;

            if (baseChanged)
            {
                ClearStyleFonts();
                ScheduleHighlight();
            }
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            ScheduleHighlight();
        }

        protected override void Dispose(bool disposing)
        {
            disposed = true;
            if (disposing)
            {
                highlightTimer.Dispose();
                ClearStyleFonts();
            }

            base.Dispose(disposing);
        }

        private void ScheduleHighlight()
        {
            if (disposed || highlighting)
            {
                return;
            }

            highlightTimer.Stop();
            highlightTimer.Start();
        }

        /// <summary>
        /// Colours the visible lines, plus a little above and below, and always the caret's line.
        /// This is what keeps a 100 KB script responsive: SynEdit likewise paints visible lines,
        /// not the whole file.
        /// </summary>
        private void ApplyVisibleText(Font baseFont)
        {
            if (TextLength == 0)
            {
                return;
            }

            int firstVisible = SendMessage(
                Handle, EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32();
            int visibleCount = Math.Max(1, ClientSize.Height / Math.Max(1, Font.Height)) + 4;
            int lastLine = GetLineFromCharIndex(TextLength - 1);
            int caretLine = GetLineFromCharIndex(SelectionStart);

            int first = Math.Max(0, firstVisible - 2);
            int last = Math.Min(lastLine, firstVisible + visibleCount);

            first = Math.Max(0, Math.Min(first, caretLine - 1));
            last = Math.Min(lastLine, Math.Max(last, caretLine + 1));

            for (int lineIndex = first; lineIndex <= last; lineIndex++)
            {
                int start = GetFirstCharIndexFromLine(lineIndex);
                if (start < 0)
                {
                    break;
                }

                int end = lineIndex < lastLine
                    ? GetFirstCharIndexFromLine(lineIndex + 1)
                    : TextLength;
                if (end < 0 || end > TextLength)
                {
                    end = TextLength;
                }

                int length = end - start;
                while (length > 0 && (Text[start + length - 1] == '\r' || Text[start + length - 1] == '\n'))
                {
                    length--;
                }

                Select(start, length);
                SelectionFont = baseFont;
                SelectionColor = ForeColor;

                string line = Text.Substring(start, length);
                EuoSyntax.Tokenize(line, tokens);

                for (int i = 0; i < tokens.Count; i++)
                {
                    EuoToken token = tokens[i];
                    Select(start + token.Start, token.Length);
                    SelectionColor = ColourOf(token.Kind);

                    FontStyle style = StyleOf(token.Kind);
                    if (style != FontStyle.Regular)
                    {
                        SelectionFont = StyleFont(baseFont, style);
                    }
                }
            }
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);

            if (message.Msg == WmVScroll || message.Msg == WmHScroll || message.Msg == WmMouseWheel)
            {
                ScheduleHighlight();
            }
        }

        private Font BaseFont()
        {
            if (regularFont == null || regularFont.FontFamily.Name != Font.FontFamily.Name
                || regularFont.Size != Font.Size)
            {
                ClearStyleFonts();
                regularFont = new Font(Font.FontFamily, Font.Size, FontStyle.Regular);
            }

            return regularFont;
        }

        private Font StyleFont(Font baseFont, FontStyle style)
        {
            switch (style)
            {
                case FontStyle.Bold:
                    return boldFont ?? (boldFont = new Font(baseFont, FontStyle.Bold));

                case FontStyle.Italic:
                    return italicFont ?? (italicFont = new Font(baseFont, FontStyle.Italic));

                default:
                    return boldItalicFont
                        ?? (boldItalicFont = new Font(baseFont, FontStyle.Bold | FontStyle.Italic));
            }
        }

        private void ClearStyleFonts()
        {
            regularFont?.Dispose();
            boldFont?.Dispose();
            italicFont?.Dispose();
            boldItalicFont?.Dispose();
            regularFont = null;
            boldFont = null;
            italicFont = null;
            boldItalicFont = null;
        }

        private static Color ColourOf(EuoTokenKind kind)
        {
            switch (kind)
            {
                case EuoTokenKind.Command:
                    return CommandColor;

                case EuoTokenKind.SystemVariable:
                case EuoTokenKind.UserVariable:
                case EuoTokenKind.PersistentVariable:
                case EuoTokenKind.Namespace:
                    return SystemColor;

                case EuoTokenKind.Comment:
                    return CommentColor;

                case EuoTokenKind.String:
                case EuoTokenKind.Number:
                case EuoTokenKind.Hex:
                    return LiteralColor;

                case EuoTokenKind.Operator:
                case EuoTokenKind.Bracket:
                    return OperatorColor;

                default:
                    return Color.Black;
            }
        }

        private static FontStyle StyleOf(EuoTokenKind kind)
        {
            switch (kind)
            {
                case EuoTokenKind.Command:
                case EuoTokenKind.Bracket:
                    return FontStyle.Bold;

                case EuoTokenKind.Comment:
                    return FontStyle.Italic;

                default:
                    return FontStyle.Regular;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
