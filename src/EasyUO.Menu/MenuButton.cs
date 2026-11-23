// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Drawing;
using System.Windows.Forms;

namespace EasyUO.Menu
{
    /// <summary>
    /// Port of <c>EuoMenuCommon.pas</c>'s <c>TEuoMenuButton</c>, the replacement for the original
    /// TBitBtnWithColor: a self-painted button that honours Font and Color and draws a raised
    /// border, lowered while pressed. A normal WinForms Button would not honour a solid
    /// background reliably; this keeps the two properties MENU scripts actually use.
    /// </summary>
    public sealed class MenuButton : Control
    {
        private bool pressed;

        public MenuButton()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.Opaque,
                true);

            TabStop = true;
        }

        /// <summary>
        /// Raises <see cref="Control.Click"/>, as a real click would. The golden report replay
        /// uses it to inject the recording's clicks without a window station.
        /// </summary>
        public void PerformClick()
        {
            OnClick(EventArgs.Empty);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);

            // A self-painted control does not repaint itself when Text changes.
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle bounds = ClientRectangle;

            e.Graphics.FillRectangle(new SolidBrush(BackColor), bounds);
            ControlPaint.DrawBorder3D(
                e.Graphics,
                bounds,
                pressed ? Border3DStyle.Sunken : Border3DStyle.Raised);

            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                bounds,
                ForeColor,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.WordBreak);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressed = false;
                Invalidate();
            }

            base.OnMouseUp(e);
        }
    }
}
