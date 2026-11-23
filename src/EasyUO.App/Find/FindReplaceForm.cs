// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.App.Settings;
using EasyUO.Common.UI;

namespace EasyUO.App.Find
{
    /// <summary>
    /// The app's Find/Replace window. The search itself is <see cref="FindEngine"/>; the app
    /// shell owns the editor state and performs the selection and replacement through the
    /// methods on <see cref="MainForm"/> that this form calls. The window is non-modal and
    /// remembers its options and find/replace history in the app's registry settings.
    /// </summary>
    public sealed class FindReplaceForm : Form
    {
        private readonly MainForm host;
        private readonly HistoryBox findBox = new HistoryBox();
        private readonly HistoryBox replaceBox = new HistoryBox();
        private readonly CheckBox matchCase = new CheckBox();
        private readonly CheckBox wholeWord = new CheckBox();
        private readonly CheckBox regularExpression = new CheckBox();
        private readonly CheckBox wrapAround = new CheckBox();
        private readonly RadioButton scopeScript = new RadioButton();
        private readonly RadioButton scopeSelection = new RadioButton();
        private readonly RadioButton scopeAll = new RadioButton();
        private readonly RadioButton directionDown = new RadioButton();
        private readonly RadioButton directionUp = new RadioButton();
        private readonly Label status = new Label();
        private readonly List<string> findHistory = new List<string>();
        private readonly List<string> replaceHistory = new List<string>();
        private readonly Button findButton = new Button();
        private readonly Button replaceButton = new Button();
        private readonly Button replaceAllButton = new Button();
        private readonly Button closeButton = new Button();

        public FindReplaceForm(MainForm host)
        {
            this.host = host;

            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            Text = "Find and Replace";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 272);
            KeyPreview = true;

            AddLabel("&Find:", 8, 12);
            AddLabel("Re&place:", 8, 42);
            AddBox(findBox, 70, 8, 254);
            AddBox(replaceBox, 70, 38, 254);

            AddButton(findButton, "Find &Next", 334, 7, FindClick);
            AddButton(replaceButton, "R&eplace", 334, 37, ReplaceClick);
            AddButton(replaceAllButton, "Replace &All", 334, 67, ReplaceAllClick);

            AddCheck(matchCase, "Match &case", 8, 72);
            AddCheck(wholeWord, "&Whole word", 8, 94);
            AddCheck(regularExpression, "Re&gular expression", 8, 116);
            AddCheck(wrapAround, "W&rap around", 170, 72);
            wrapAround.Checked = true;

            GroupBox scope = AddGroup("Scope", 8, 142, 424);
            AddRadio(scope, scopeScript, "Current &script", 8, 18, true);
            AddRadio(scope, scopeSelection, "Se&lection", 140, 18, false);
            AddRadio(scope, scopeAll, "All open scrip&ts", 250, 18, false);

            GroupBox direction = AddGroup("Direction", 8, 190, 180);
            AddRadio(direction, directionDown, "&Down", 8, 18, true);
            AddRadio(direction, directionUp, "&Up", 90, 18, false);

            status.Left = 8;
            status.Top = 240;
            status.Width = 318;
            status.Height = 20;
            status.AutoEllipsis = true;
            status.BackColor = AppTheme.Background;
            status.ForeColor = AppTheme.Text;
            Controls.Add(status);

            AddButton(closeButton, "Close", 334, 240, delegate { Hide(); });

            KeyDown += DialogKeyDown;
            findBox.InputKeyDown += DialogKeyDown;
            replaceBox.InputKeyDown += DialogKeyDown;

            AcceptButton = findButton;
            CancelButton = closeButton;
        }

        public void ShowFind()
        {
            Open(false);
        }

        public void ShowReplace()
        {
            Open(true);
        }

        public void FindAgain(bool backwards)
        {
            directionUp.Checked = backwards;
            directionDown.Checked = !backwards;
            FindClick(null, EventArgs.Empty);
        }

        public FindSettings CurrentSettings
        {
            get { return Settings(); }
        }

        /// <summary>
        /// Restores the options and both histories, as <c>eufinddlg.pas</c> does when it is
        /// created. The first entry of each history becomes the box's text.
        /// </summary>
        public void LoadSettings(AppSettings settings)
        {
            findHistory.Clear();
            replaceHistory.Clear();
            LoadHistory(findHistory, settings.FindHistory);
            LoadHistory(replaceHistory, settings.ReplaceHistory);

            if (findHistory.Count > 0)
            {
                findBox.Text = findHistory[0];
            }

            if (replaceHistory.Count > 0)
            {
                replaceBox.Text = replaceHistory[0];
            }

            SyncHistory(findBox, findHistory);
            SyncHistory(replaceBox, replaceHistory);

            int bits = settings.FindOptions;
            matchCase.Checked = (bits & 1) != 0;
            wholeWord.Checked = (bits & 2) != 0;
            regularExpression.Checked = (bits & 4) != 0;
            wrapAround.Checked = (bits & 8) != 0;
        }

        /// <summary>
        /// Saves the options and histories when the app closes. Bit 16 is the Pascal dialog's
        /// prompt-on-replace, which this one does not have; keeping it means the two apps can
        /// share the key without clearing a setting the other still uses.
        /// </summary>
        public void SaveSettings(AppSettings settings)
        {
            int bits = settings.FindOptions & 16;
            if (matchCase.Checked)
            {
                bits |= 1;
            }

            if (wholeWord.Checked)
            {
                bits |= 2;
            }

            if (regularExpression.Checked)
            {
                bits |= 4;
            }

            if (wrapAround.Checked)
            {
                bits |= 8;
            }

            settings.FindOptions = bits;
            settings.FindHistory = string.Join("\n", findHistory);
            settings.ReplaceHistory = string.Join("\n", replaceHistory);
        }

        private void Open(bool replace)
        {
            string selected = host.FindPrefill();
            if (!string.IsNullOrEmpty(selected))
            {
                findBox.Text = selected;
                if (selected.IndexOf('\n') >= 0)
                {
                    scopeSelection.Checked = true;
                }
            }

            if (findBox.Text.Length > 0)
            {
                findBox.SelectAll();
            }
            else
            {
                findBox.FocusInput();
            }

            if (replace)
            {
                replaceBox.FocusInput();
                replaceBox.SelectAll();
            }
            else
            {
                findBox.FocusInput();
            }

            Show(host);
            BringToFront();
            Activate();
        }

        private FindSettings Settings()
        {
            return new FindSettings
            {
                FindText = findBox.Text,
                ReplaceText = replaceBox.Text,
                MatchCase = matchCase.Checked,
                WholeWord = wholeWord.Checked,
                RegularExpression = regularExpression.Checked,
                WrapAround = wrapAround.Checked,
                Backwards = directionUp.Checked,
                Scope = scopeSelection.Checked
                    ? FindScope.Selection
                    : scopeAll.Checked ? FindScope.AllScripts : FindScope.Script,
            };
        }

        private void FindClick(object sender, EventArgs e)
        {
            FindSettings settings = Settings();
            if (!FindEngine.Validate(settings, out string error))
            {
                status.Text = error;
                return;
            }

            if (string.IsNullOrEmpty(settings.FindText))
            {
                status.Text = "Enter something to find.";
                return;
            }

            FindEngine.Remember(findHistory, settings.FindText);
            FindEngine.Remember(replaceHistory, settings.ReplaceText);
            SyncHistory(findBox, findHistory);
            SyncHistory(replaceBox, replaceHistory);

            status.Text = host.FindNext(settings);
        }

        private void ReplaceClick(object sender, EventArgs e)
        {
            FindSettings settings = Settings();
            if (!FindEngine.Validate(settings, out string error))
            {
                status.Text = error;
                return;
            }

            if (string.IsNullOrEmpty(settings.FindText))
            {
                status.Text = "Enter something to find.";
                return;
            }

            FindEngine.Remember(findHistory, settings.FindText);
            FindEngine.Remember(replaceHistory, settings.ReplaceText);
            SyncHistory(findBox, findHistory);
            SyncHistory(replaceBox, replaceHistory);

            status.Text = host.ReplaceCurrent(settings);
        }

        private void ReplaceAllClick(object sender, EventArgs e)
        {
            FindSettings settings = Settings();
            if (!FindEngine.Validate(settings, out string error))
            {
                status.Text = error;
                return;
            }

            if (string.IsNullOrEmpty(settings.FindText))
            {
                status.Text = "Enter something to find.";
                return;
            }

            FindEngine.Remember(findHistory, settings.FindText);
            FindEngine.Remember(replaceHistory, settings.ReplaceText);
            SyncHistory(findBox, findHistory);
            SyncHistory(replaceBox, replaceHistory);

            status.Text = host.ReplaceAll(settings);
        }

        private void DialogKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Hide();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                if (e.Shift)
                {
                    FindAgain(true);
                }
                else
                {
                    FindClick(null, EventArgs.Empty);
                }
            }
        }

        private void AddLabel(string text, int x, int y)
        {
            Label label = new Label();
            label.Text = text;
            label.Left = x;
            label.Top = y;
            label.AutoSize = true;
            label.BackColor = AppTheme.Background;
            label.ForeColor = AppTheme.Text;
            Controls.Add(label);
        }

        private void AddBox(HistoryBox box, int x, int y, int width)
        {
            box.Left = x;
            box.Top = y;
            box.Width = width;
            box.Height = 23;
            Controls.Add(box);
        }

        private void AddButton(Button button, string text, int x, int y, EventHandler click)
        {
            button.Text = text;
            button.Left = x;
            button.Top = y;
            button.Width = 98;
            button.Height = 25;
            button.Click += click;
            Controls.Add(button);
        }

        private void AddCheck(CheckBox box, string text, int x, int y)
        {
            box.Text = text;
            box.Left = x;
            box.Top = y;
            box.AutoSize = true;
            box.BackColor = AppTheme.Background;
            box.ForeColor = AppTheme.Text;
            Controls.Add(box);
        }

        private GroupBox AddGroup(string text, int x, int y, int width)
        {
            GroupBox group = new GroupBox();
            group.Text = text;
            group.Left = x;
            group.Top = y;
            group.Width = width;
            group.Height = 44;
            group.BackColor = AppTheme.Background;
            group.ForeColor = AppTheme.Text;
            Controls.Add(group);
            return group;
        }

        private void AddRadio(
            GroupBox parent, RadioButton radio, string text, int x, int y, bool selected)
        {
            radio.Text = text;
            radio.Left = x;
            radio.Top = y;
            radio.AutoSize = true;
            radio.Checked = selected;
            radio.BackColor = AppTheme.Background;
            radio.ForeColor = AppTheme.Text;
            parent.Controls.Add(radio);
        }

        private static void LoadHistory(List<string> history, string stored)
        {
            if (string.IsNullOrEmpty(stored))
            {
                return;
            }

            string[] lines = stored.Split(
                new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < lines.Length && history.Count < FindEngine.MaxHistory; i++)
            {
                if (!history.Contains(lines[i]))
                {
                    history.Add(lines[i]);
                }
            }
        }

        private static void SyncHistory(HistoryBox box, List<string> history)
        {
            box.SetHistory(history);
        }
    }
}
