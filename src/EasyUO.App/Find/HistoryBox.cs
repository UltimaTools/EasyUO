// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;

namespace EasyUO.App.Find
{
    /// <summary>
    /// A themed replacement for the Find dialog's editable history combo: a sandstone text box
    /// plus a small arrow that drops its remembered values. A ComboBox's inner edit is a native
    /// child that ignores the app palette, which left two white fields in the dialog.
    /// </summary>
    public sealed class HistoryBox : UserControl
    {
        private readonly TextBox input = new TextBox();
        private readonly Button drop = new Button();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private List<string> history = new List<string>();

        public HistoryBox()
        {
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            Height = 23;

            input.Dock = DockStyle.Fill;
            input.BorderStyle = BorderStyle.FixedSingle;
            input.BackColor = AppTheme.Background;
            input.ForeColor = AppTheme.Text;
            input.KeyDown += InputKeyDownHandler;
            Controls.Add(input);

            drop.Dock = DockStyle.Right;
            drop.Width = 20;
            drop.FlatStyle = FlatStyle.Flat;
            drop.FlatAppearance.BorderSize = 0;
            drop.BackColor = AppTheme.Background;
            drop.ForeColor = AppTheme.Text;
            drop.Text = "\u25BC";
            drop.TabStop = false;
            drop.Click += delegate { ShowHistory(); };
            Controls.Add(drop);

            menu.BackColor = AppTheme.Background;
            menu.ForeColor = AppTheme.Text;
        }

        public event KeyEventHandler InputKeyDown;

        public override string Text
        {
            get { return input.Text; }
            set { input.Text = value; }
        }

        public void SetHistory(List<string> values)
        {
            history = values ?? new List<string>();
        }

        public void SelectAll()
        {
            input.SelectAll();
        }

        public void FocusInput()
        {
            input.Focus();
        }

        private void InputKeyDownHandler(object sender, KeyEventArgs e)
        {
            if (InputKeyDown != null)
            {
                InputKeyDown(sender, e);
            }
        }

        private void ShowHistory()
        {
            menu.Items.Clear();

            if (history.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("(no history)");
                none.Enabled = false;
                menu.Items.Add(none);
            }
            else
            {
                for (int i = 0; i < history.Count; i++)
                {
                    string value = history[i];
                    ToolStripMenuItem item = new ToolStripMenuItem(value);
                    item.Click += delegate
                    {
                        input.Text = value;
                        input.SelectAll();
                    };
                    menu.Items.Add(item);
                }
            }

            menu.Show(this, new Point(0, Height));
        }
    }
}
