// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;

namespace EasyUO.App.Editor
{
    /// <summary>
    /// A small no-activate list under the caret. The editor keeps the keyboard focus; this form
    /// only paints the candidates, so Up/Down/Enter/Tab stay in <see cref="EuoEditor"/>.
    /// </summary>
    public sealed class CompletionPopup : Form
    {
        private readonly ListBox list = new ListBox();

        public event Action<string> Chosen;

        public event Action Canceled;

        public CompletionPopup()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Width = 240;
            Height = 160;

            list.Parent = this;
            list.Dock = DockStyle.Fill;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.IntegralHeight = false;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = 18;
            list.TabStop = false;
            list.Font = new Font("Consolas", 10f);
            list.BackColor = AppTheme.Background;
            list.DrawItem += DrawItem;
            BackColor = AppTheme.Background;
            list.KeyDown += ListKeyDown;
            Deactivate += delegate { Hide(); };
        }

        public bool VisibleItems
        {
            get { return Visible; }
        }

        public string SelectedValue
        {
            get { return list.SelectedItem as string; }
        }

        public void ShowAt(RichTextBox editor, int caret, List<string> values)
        {
            SetCandidates(values);
            Reposition(editor, caret);

            // Show(owner) refuses a form that is already visible; a second Ctrl+Space
            // must reposition the open list, not throw.
            if (Visible)
            {
                Hide();
            }

            Show(editor.FindForm());
            list.Focus();
            list.SelectedIndex = values.Count > 0 ? 0 : -1;
        }

        /// <summary>Moves the open list to the caret without closing it.</summary>
        public void Reposition(RichTextBox editor, int caret)
        {
            Point caretPoint = editor.GetPositionFromCharIndex(caret);
            Point screen = editor.PointToScreen(caretPoint);
            Rectangle working = Screen.FromControl(editor).WorkingArea;

            int x = Math.Min(screen.X, working.Right - Width);
            int y = screen.Y + list.ItemHeight;
            if (y + Height > working.Bottom)
            {
                y = Math.Max(working.Top, screen.Y - Height);
            }

            Location = new Point(Math.Max(working.Left, x), y);
        }

        public void SetCandidates(List<string> values)
        {
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                for (int i = 0; i < values.Count; i++)
                {
                    list.Items.Add(values[i]);
                }

                list.SelectedIndex = values.Count > 0 ? 0 : -1;
                list.TopIndex = 0;
                Height = Math.Min(Math.Max(1, values.Count), 12) * list.ItemHeight + 4;
            }
            finally
            {
                list.EndUpdate();
            }
        }

        public void MoveSelection(int delta)
        {
            if (list.Items.Count == 0)
            {
                return;
            }

            int index = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + delta));
            list.SelectedIndex = index;
            if (index < list.TopIndex)
            {
                list.TopIndex = index;
            }
            else if (index >= list.TopIndex + Math.Max(1, list.ClientSize.Height / list.ItemHeight))
            {
                list.TopIndex = Math.Max(0, index - list.ClientSize.Height / list.ItemHeight + 1);
            }
        }

        public void Dismiss()
        {
            Hide();
        }

        private void ListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab)
            {
                string value = SelectedValue;
                Hide();
                if (!string.IsNullOrEmpty(value) && Chosen != null)
                {
                    Chosen(value);
                }

                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Hide();
                if (Canceled != null)
                {
                    Canceled();
                }

                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0)
            {
                return;
            }

            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color back = selected ? SystemColors.Highlight : AppTheme.Background;
            Color fore = selected ? SystemColors.HighlightText : AppTheme.Text;

            using (SolidBrush brush = new SolidBrush(back))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            TextRenderer.DrawText(
                e.Graphics,
                list.Items[e.Index].ToString(),
                list.Font,
                e.Bounds,
                fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
