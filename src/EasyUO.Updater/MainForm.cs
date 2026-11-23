// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EasyUO.Common.Interop;
using EasyUO.Engine.Client;
using EasyUO.Common.UI;

namespace EasyUO.Updater
{
    /// <summary>
    /// Port of <c>tools/EUOUpdater/main.pas</c>: the scanner that turns a list of byte patterns
    /// into client addresses. The original's <c>uoxloader.pas</c> is dead code (nothing references
    /// it) and is deliberately not ported.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly Panel mainPanel = new Panel();
        private readonly TextBox scanMemo = new TextBox();
        private readonly TextBox resultMemo = new TextBox();
        private readonly Panel bottomPanel = new Panel();
        private readonly Button startButton = new Button();
        private readonly Label scanLabel = new Label();
        private readonly Label resultLabel = new Label();
        private readonly System.Windows.Forms.Timer sysTimer = new System.Windows.Forms.Timer();
        private readonly ClientSelector selector = new ClientSelector();

        private bool deniedWarned;

        public MainForm()
        {
            Text = "NeoEzUO Updater";
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            Width = 744;
            Height = 516;
            StartPosition = FormStartPosition.CenterScreen;

            BuildComponents();

            sysTimer.Interval = 250;
            sysTimer.Tick += SysTimerTick;
            sysTimer.Start();
        }

        private void BuildComponents()
        {
            mainPanel.Parent = this;
            mainPanel.Dock = DockStyle.Fill;
            mainPanel.BackColor = AppTheme.Background;
            mainPanel.Visible = false;

            TextBox scan = scanMemo;
            scan.Parent = mainPanel;
            scan.Dock = DockStyle.Fill;
            scan.BackColor = AppTheme.Background;
            scan.ForeColor = AppTheme.Text;
            scan.Font = new Font("Courier New", 9f);
            scan.Multiline = true;
            scan.ScrollBars = ScrollBars.Both;
            scan.AcceptsReturn = true;
            scan.AcceptsTab = true;
            scan.WordWrap = false;

            Splitter splitter = new Splitter();
            splitter.Parent = mainPanel;
            splitter.Dock = DockStyle.Right;

            TextBox result = resultMemo;
            result.Parent = mainPanel;
            result.Dock = DockStyle.Right;
            result.Width = 370;
            result.BackColor = AppTheme.Background;
            result.ForeColor = AppTheme.Text;
            result.Font = new Font("Courier New", 9f);
            result.Multiline = true;
            result.ScrollBars = ScrollBars.Both;
            result.AcceptsReturn = true;
            result.WordWrap = false;

            bottomPanel.Parent = mainPanel;
            bottomPanel.Dock = DockStyle.Bottom;
            bottomPanel.BackColor = AppTheme.Background;
            bottomPanel.Height = 74;

            scanLabel.Parent = bottomPanel;
            scanLabel.Left = 8;
            scanLabel.Top = 8;
            scanLabel.Text = "Scan Strings:";
            scanLabel.BackColor = AppTheme.Background;
            scanLabel.ForeColor = AppTheme.Text;

            resultLabel.Parent = bottomPanel;
            resultLabel.Left = 365;
            resultLabel.Top = 8;
            resultLabel.Text = "Result List:";
            resultLabel.BackColor = AppTheme.Background;
            resultLabel.ForeColor = AppTheme.Text;

            startButton.Parent = bottomPanel;
            startButton.Left = 8;
            startButton.Top = 32;
            startButton.Width = 97;
            startButton.Height = 25;
            startButton.Text = "Start";
            startButton.Click += StartButtonClick;

            Controls.Add(mainPanel);
        }

        private void SysTimerTick(object sender, EventArgs e)
        {
            if (selector.Nr > 0)
            {
                return;
            }

            if (selector.Cnt > 0)
            {
                selector.SelectClient(1);
            }

            mainPanel.Visible = selector.Cnt > 0;

            if (!deniedWarned && Visible && selector.Nr == 0 && selector.Cnt > 0
                && selector.DeniedCnt > 0)
            {
                deniedWarned = true;
                MessageBox.Show(
                    this,
                    "A UO client was found, but NeoEzUO Updater is not allowed to access it.\r\n\r\n"
                    + "The client is running with higher privileges (as administrator), so every "
                    + "scan would come back N/A. Restart NeoEzUO Updater with \"Run as administrator\", "
                    + "or start the client without administrator rights.",
                    "NeoEzUO Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void StartButtonClick(object sender, EventArgs e)
        {
            resultMemo.Clear();
            string previous = "empty";

            string[] lines = scanMemo.Text.Replace("\r\n", "\n").Split('\n');

            foreach (string raw in lines)
            {
                string line = raw;

                if (line.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.Length == 0)
                {
                    resultMemo.AppendText("\r\n");
                    continue;
                }

                string description;
                uint address;

                if (!GetAddress(line, out address, out description))
                {
                    if (previous != description)
                    {
                        resultMemo.AppendText("N/A " + description + "\r\n");
                    }
                }
                else
                {
                    if (previous == description && resultMemo.Text.Length > 0)
                    {
                        resultMemo.Text = resultMemo.Text.Substring(
                            0, Math.Max(0, resultMemo.Text.Length - 2));
                    }

                    resultMemo.AppendText(
                        "$" + address.ToString("X8", CultureInfo.InvariantCulture)
                        + " " + description + "\r\n");
                }

                previous = description;
            }
        }

        /// <summary>
        /// One scan line: <c>hexpattern;size;offset;flags;delta;description</c>. The flags are
        /// <c>C</c> (follow one pointer) and <c>B</c> (add the pointed-to address plus 4), the same
        /// two-letter grammar the original's updater used.
        /// </summary>
        private bool GetAddress(string line, out uint address, out string description)
        {
            address = 0;
            description = string.Empty;

            string text = line + ";";
            string[] parts = new string[7];

            for (int i = 1; i <= 6; i++)
            {
                parts[i] = string.Empty;
                int at = text.IndexOf(';');
                if (at < 0)
                {
                    continue;
                }

                parts[i] = text.Substring(0, at).Trim().ToUpperInvariant();
                text = text.Substring(at + 1);
            }

            description = parts[6];

            string pattern = string.Empty;
            while (parts[1].Length > 0)
            {
                int value;
                if (!int.TryParse(
                    parts[1].Substring(0, Math.Min(2, parts[1].Length)),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out value))
                {
                    value = 0;
                }

                pattern += (char)value;
                parts[1] = parts[1].Substring(Math.Min(2, parts[1].Length));
            }

            int joker;
            if (!int.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out joker))
            {
                joker = 1;
            }

            if (string.IsNullOrEmpty(pattern))
            {
                return false;
            }

            uint handle = selector.HProc;
            if (handle == 0)
            {
                return false;
            }

            uint delta = 0;
            uint found;

            PeImage.ImageInfo info;
            if (PeImage.ReadImageInfo(handle, out info)
                && (info.DllChars & PeImage.DynamicBaseFlag) != 0
                && info.CodeEnd > info.CodeStart)
            {
                delta = unchecked(info.Base - 0x400000);
                found = PeImage.SearchMemRange(
                    handle, pattern, (char)joker, info.CodeStart, info.CodeEnd);
            }
            else
            {
                found = PeImage.SearchMem(handle, pattern, (char)joker);
            }

            if (found < 1)
            {
                return false;
            }

            found = unchecked(found + (uint)ParseInt(parts[3]));

            uint pointer = found;
            if (parts[4].StartsWith("C", StringComparison.Ordinal))
            {
                byte[] buffer = new byte[4];
                if (ProcessMemory.ReadMem(handle, pointer, buffer))
                {
                    found = BitConverter.ToUInt32(buffer, 0);
                }
            }

            if (parts[4].Length > 1 && parts[4][1] == 'B')
            {
                found = unchecked(found + pointer + 4);
            }

            found = unchecked(found + (uint)ParseInt(parts[5]));
            found = unchecked(found - delta);

            address = found;
            return true;
        }

        private static int ParseInt(string text)
        {
            int value;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            sysTimer.Stop();
            selector.Dispose();
            base.OnFormClosed(e);
        }
    }
}
