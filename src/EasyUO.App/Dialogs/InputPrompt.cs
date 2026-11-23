// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;

namespace EasyUO.App.Dialogs
{
    /// <summary>
    /// The themed replacement for the Pascal InputBox. App-owned dialogs share the warm palette;
    /// a native InputBox would leave a white rectangle in the middle of it.
    /// </summary>
    public sealed class InputPrompt : Form
    {
        private readonly TextBox value = new TextBox();

        public InputPrompt(string title, string prompt, string initial)
        {
            Text = title;
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(460, 132);

            Label label = new Label();
            label.Text = prompt;
            label.Left = 12;
            label.Top = 12;
            label.Width = 436;
            label.Height = 40;
            label.BackColor = AppTheme.Background;
            label.ForeColor = AppTheme.Text;
            Controls.Add(label);

            value.Left = 12;
            value.Top = 56;
            value.Width = 436;
            value.BackColor = AppTheme.Background;
            value.ForeColor = AppTheme.Text;
            value.Text = initial ?? string.Empty;
            Controls.Add(value);

            Button ok = new Button();
            ok.Text = "OK";
            ok.Left = 278;
            ok.Top = 94;
            ok.Width = 80;
            ok.Height = 25;
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.Left = 368;
            cancel.Top = 94;
            cancel.Width = 80;
            cancel.Height = 25;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            value.SelectAll();
        }

        public string Value
        {
            get { return value.Text; }
        }
    }
}
