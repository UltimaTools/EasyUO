// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Drawing;
using System.Windows.Forms;

namespace EasyUO.Menu
{
    /// <summary>
    /// Port of <c>EuoMenuCommon.pas</c>'s <c>TEuoMenuForm</c>: the top-level MENU window.
    ///
    /// The Pascal built a plain LCL form whose only non-default properties were position,
    /// size, caption, colour and font, made it topmost by hand, and put every control on a
    /// borderless child panel so a repaint hold would not make the top-level window look
    /// hidden. WinForms gives the same shape directly: <see cref="Surface"/> is the panel the
    /// MENU logic parents controls to, <see cref="Form.TopMost"/> is the WS_EX_TOPMOST flag, and
    /// <see cref="Form.Opacity"/> is the LCL alpha-blend pair.
    /// </summary>
    public sealed class MenuForm : Form
    {
        public MenuForm()
        {
            Left = 10;
            Top = 10;
            Width = 200;
            Height = 100;
            Text = "EUO Menu";
            BackColor = SystemColors.ButtonFace;
            Font = new Font("Arial", 8f);
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            TopMost = true;
            Visible = false;
            KeyPreview = true;

            Surface = new Panel();
            Surface.BorderStyle = BorderStyle.None;
            Surface.Dock = DockStyle.Fill;
            Surface.BackColor = BackColor;
            Controls.Add(Surface);
        }

        /// <summary>The parent of every MENU control.</summary>
        public Panel Surface { get; private set; }

        /// <summary>LCL AlphaBlendValue: 0..255.</summary>
        public void SetTransparency(byte value)
        {
            AllowTransparency = true;
            Opacity = value / 255.0;
        }

        public void ShowEUO()
        {
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }

            Show();
        }

        public void HideEUO()
        {
            WindowState = FormWindowState.Minimized;
            Show();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            TextBoxBase edit = ActiveControl as TextBoxBase;

            if (edit != null && e.Control && !e.Alt && !e.Shift)
            {
                switch (e.KeyCode)
                {
                    case Keys.A:
                        edit.SelectAll();
                        e.SuppressKeyPress = true;
                        break;

                    case Keys.C:
                        edit.Copy();
                        e.SuppressKeyPress = true;
                        break;

                    case Keys.X:
                        edit.Cut();
                        e.SuppressKeyPress = true;
                        break;

                    case Keys.V:
                        edit.Paste();
                        e.SuppressKeyPress = true;
                        break;

                    case Keys.Z:
                        edit.Undo();
                        e.SuppressKeyPress = true;
                        break;
                }
            }

            base.OnKeyDown(e);
        }
    }
}
