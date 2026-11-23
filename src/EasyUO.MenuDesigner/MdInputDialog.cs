// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;

namespace EasyUO.MenuDesigner
{
    /// <summary>A small sandstone prompt for one line of text (the grid size).</summary>
    public sealed class MdInputDialog : Form
    {
        private readonly TextBox field;

        public MdInputDialog(string title, string prompt, string value)
        {
            Text = title;
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(340, 110);

            Label label = new Label();
            label.Text = prompt;
            label.ForeColor = AppTheme.Text;
            label.SetBounds(10, 10, 320, 20);
            Controls.Add(label);

            field = new TextBox();
            field.Text = value;
            field.BackColor = AppTheme.Background;
            field.ForeColor = AppTheme.Text;
            field.SetBounds(10, 34, 320, 23);
            Controls.Add(field);

            Button ok = new Button();
            ok.Text = "OK";
            ok.DialogResult = DialogResult.OK;
            ok.FlatStyle = FlatStyle.Flat;
            ok.BackColor = AppTheme.Gutter;
            ok.ForeColor = AppTheme.Text;
            ok.SetBounds(164, 72, 76, 26);
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.BackColor = AppTheme.Gutter;
            cancel.ForeColor = AppTheme.Text;
            cancel.SetBounds(248, 72, 82, 26);
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Value
        {
            get { return this.field.Text; }
        }
    }
}
