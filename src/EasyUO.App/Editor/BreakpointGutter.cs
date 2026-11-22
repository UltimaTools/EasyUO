using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EasyUO.App.Editor
{
    /// <summary>
    /// The narrow margin beside the editor that marks breakpointed lines. A RichTextBox has no
    /// gutter of its own, and its character-background formatting is not reliable in this app,
    /// so the marker lives beside the text where a syntax pass cannot overwrite it.
    /// </summary>
    public sealed class BreakpointGutter : Control
    {
        private static readonly Color MarkerColor = Color.FromArgb(196, 32, 32);
        private static readonly Color GutterColor = Color.FromArgb(232, 220, 198);
        private static readonly Color EdgeColor = Color.FromArgb(208, 192, 166);

        private readonly EuoEditor editor;
        private List<int> lines = new List<int>();

        public BreakpointGutter(EuoEditor editor)
        {
            this.editor = editor;
            Width = 14;
            Dock = DockStyle.Left;
            BackColor = GutterColor;
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            editor.ViewChanged += EditorViewChanged;
            editor.BreakpointsChanged += EditorBreakpointsChanged;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            e.Graphics.Clear(BackColor);
            using (Pen edge = new Pen(EdgeColor))
            {
                e.Graphics.DrawLine(edge, Width - 1, 0, Width - 1, Height);
            }

            if (editor == null || !editor.IsHandleCreated || lines.Count == 0)
            {
                return;
            }

            int lineHeight = Math.Max(1, editor.Font.Height);
            int size = Math.Max(5, lineHeight - 7);
            int left = (Width - size) / 2;

            using (SolidBrush brush = new SolidBrush(MarkerColor))
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    int start = editor.GetFirstCharIndexFromLine(lines[i] - 1);
                    if (start < 0)
                    {
                        continue;
                    }

                    int top = editor.GetPositionFromCharIndex(start).Y
                        + (lineHeight - size) / 2;
                    if (top + size < 0 || top >= Height)
                    {
                        continue;
                    }

                    e.Graphics.FillEllipse(brush, left, top, size, size);
                }
            }
        }

        private void EditorViewChanged()
        {
            Invalidate();
        }

        private void EditorBreakpointsChanged(List<int> values)
        {
            lines = values;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                editor.ViewChanged -= EditorViewChanged;
                editor.BreakpointsChanged -= EditorBreakpointsChanged;
            }

            base.Dispose(disposing);
        }
    }
}
