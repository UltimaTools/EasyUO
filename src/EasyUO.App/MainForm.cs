// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using EasyUO.App.Dialogs;
using EasyUO.App.Editor;
using EasyUO.App.Find;
using EasyUO.App.Settings;
using EasyUO.App.Resources;
using EasyUO.Common;
using EasyUO.Common.Text;
using EasyUO.Common.UI;
using EasyUO.Engine.Client;
using EasyUO.Menu;
using EasyUO.Parser.Script;

namespace EasyUO.App
{
    /// <summary>
    /// The editor shell: one script tab per document, the executor behind Run/Stop/Step, and the
    /// variable view. This is the functional first pass of <c>easyuo/main.pas</c>. Syntax
    /// highlighting, Find/Replace, Ctrl+Space completion, the call-stack panel, the breakpoint
    /// commands with their gutter markers, the Pascal toolbar icon set and the registry-backed
    /// settings (the move-cursor flag, Find's options/history, the recent-file list and the
    /// panel's visibility) are in.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly TabControl tabs = new TabControl();
        private readonly ListView variables = new ListView();
        private readonly Panel callStackPanel = new Panel();
        private readonly Splitter callStackSplitter = new Splitter();
        private readonly ListBox callStack = new ListBox();
        private readonly List<CallStackEntry> callStackEntries = new List<CallStackEntry>();
        private int callStackNavigable;
        private ToolStripMenuItem showCallStack;
        private readonly StatusStrip status = new StatusStrip();
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel breakpointStatus = new ToolStripStatusLabel();
        private readonly ClientSelector clientPicker = new ClientSelector();
        private ToolStripComboBox clientBox;
        private string clientSignature = string.Empty;
        private uint selectedClient = 1;
        private readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        private readonly AppSettings settings = AppSettings.Open();
        private readonly List<string> recentFiles = new List<string>();
        private readonly ImageList toolbarIcons = new ImageList();

        private int untitled;
        private ScriptDocument variablesDocument;
        private FindReplaceForm findForm;
        private FindSettings lastFindSettings;
        private readonly FindState findState = new FindState();

        private sealed class FindState
        {
            public int Document = -1;
            public int RangeStart;
            public int RangeLength;
            public bool HasMatch;
            public string SettingsKey = string.Empty;
            public FindMatch Match;
        }

        public MainForm()
        {
            Text = "NeoEzUO " + ReforgedVersion.Value;
            Width = 1000;
            Height = 700;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            // The interpreter's "move cursor" flag is the inverse of the menu's checked state.
            Interpreter.MCDefault = !settings.DontMoveCursor;
            recentFiles.AddRange(RecentFiles.Parse(settings.Reopen));

            toolbarIcons.ImageSize = new Size(16, 16);
            toolbarIcons.ColorDepth = ColorDepth.Depth32Bit;
            ToolbarIcons.LoadInto(toolbarIcons);

            BuildMenu();
            BuildLayout();

            updateTimer.Interval = 250;
            updateTimer.Tick += delegate
            {
                RefreshClientPicker();
                UpdateVariableView();
                UpdateCallStack();
                RefreshBreakpoints(ActiveDocument);
            };
            updateTimer.Start();

            NewTab();
        }

        private ScriptDocument ActiveDocument
        {
            get { return tabs.SelectedTab == null ? null : tabs.SelectedTab.Tag as ScriptDocument; }
        }

        private void BuildMenu()
        {
            MenuStrip menu = new MenuStrip();
            menu.ImageList = toolbarIcons;

            ToolStripMenuItem file = new ToolStripMenuItem("&File");
            ToolStripItem newItem = file.DropDownItems.Add("&New", null, delegate { NewTab(); });
            newItem.ImageKey = "New";
            ToolStripItem openItem = file.DropDownItems.Add("&Open...", null, delegate { OpenFile(); });
            openItem.ImageKey = "Open";
            ToolStripMenuItem reopen = new ToolStripMenuItem("&Reopen");
            reopen.ImageKey = "Reopen";
            reopen.DropDownOpening += delegate { BuildReopenMenu(reopen); };
            reopen.DropDownItems.Add("...");
            file.DropDownItems.Add(reopen);
            file.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem saveItem = file.DropDownItems.Add("&Save", null, delegate { SaveFile(false); });
            saveItem.ImageKey = "Save";
            ToolStripItem saveAsItem = file.DropDownItems.Add("Save &As...", null, delegate { SaveFile(true); });
            saveAsItem.ImageKey = "SaveAll";
            file.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem exitItem = file.DropDownItems.Add("E&xit", null, delegate { Close(); });
            exitItem.ImageKey = "Close";

            ToolStripMenuItem edit = new ToolStripMenuItem("&Edit");
            ToolStripMenuItem find = new ToolStripMenuItem("&Find...", null, delegate { ShowFind(false); });
            find.ShortcutKeys = Keys.Control | Keys.F;
            find.ImageKey = "Find";
            ToolStripMenuItem replace = new ToolStripMenuItem("&Replace...", null, delegate { ShowFind(true); });
            replace.ShortcutKeys = Keys.Control | Keys.H;
            replace.ImageKey = "Replace";
            ToolStripMenuItem findNext = new ToolStripMenuItem("Find &Next", null, delegate { FindAgain(false); });
            findNext.ShortcutKeys = Keys.F3;
            ToolStripMenuItem findPrevious = new ToolStripMenuItem("Find Pre&vious", null, delegate { FindAgain(true); });
            findPrevious.ShortcutKeys = Keys.Shift | Keys.F3;
            ToolStripMenuItem complete = new ToolStripMenuItem("&Complete", null, delegate { Complete(); });
            complete.ShortcutKeys = Keys.Control | Keys.Space;
            edit.DropDownItems.Add(find);
            edit.DropDownItems.Add(replace);
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(findNext);
            edit.DropDownItems.Add(findPrevious);
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(complete);

            ToolStripMenuItem script = new ToolStripMenuItem("&Script");
            ToolStripItem runItem = script.DropDownItems.Add("&Run", null, delegate { Run(); });
            runItem.ImageKey = "Start";
            ToolStripItem pauseItem = script.DropDownItems.Add("&Pause", null, delegate { Pause(); });
            pauseItem.ImageKey = "Pause";
            ToolStripItem stopItem = script.DropDownItems.Add("S&top", null, delegate { Stop(); });
            stopItem.ImageKey = "Stop";
            script.DropDownItems.Add(new ToolStripSeparator());
            script.DropDownItems.Add("Step &Into", null, delegate { Step(Executor.StepInto); });
            script.DropDownItems.Add("Step &Over", null, delegate { Step(Executor.StepOver); });
            script.DropDownItems.Add("Step O&ut", null, delegate { Step(Executor.StepOut); });
            script.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem toggleBreakpoint =
                new ToolStripMenuItem("Toggle &Breakpoint", null, delegate { ToggleBreakpoint(); });
            toggleBreakpoint.ShortcutKeys = Keys.F4;
            ToolStripMenuItem runToCursor =
                new ToolStripMenuItem("R&un to Cursor", null, delegate { RunToCursor(); });
            runToCursor.ShortcutKeys = Keys.F5;
            script.DropDownItems.Add(toggleBreakpoint);
            script.DropDownItems.Add(runToCursor);
            script.DropDownItems.Add(
                "Breakpoint &Condition...", null, delegate { EditBreakpointCondition(); });
            script.DropDownItems.Add(
                "C&lear All Breakpoints", null, delegate { ClearBreakpoints(); });
            script.DropDownItems.Add(new ToolStripSeparator());

            showCallStack = new ToolStripMenuItem("Show Call &Stack");
            showCallStack.CheckOnClick = true;
            showCallStack.Checked = settings.CallStackVisible;
            showCallStack.CheckedChanged += delegate { SetCallStackVisible(showCallStack.Checked); };
            script.DropDownItems.Add(showCallStack);

            ToolStripMenuItem tools = new ToolStripMenuItem("&Tools");
            ToolStripMenuItem dontMoveCursor = new ToolStripMenuItem("&Don't Move Cursor");
            dontMoveCursor.CheckOnClick = true;
            dontMoveCursor.Checked = settings.DontMoveCursor;
            dontMoveCursor.CheckedChanged += delegate
            {
                settings.DontMoveCursor = dontMoveCursor.Checked;
                Interpreter.MCDefault = !dontMoveCursor.Checked;
            };
            tools.DropDownItems.Add(dontMoveCursor);

            ToolStripMenuItem help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add("&Read me", null, delegate { OpenDocument("README.md"); });
            help.DropDownItems.Add(
                "&Porting notes", null, delegate { OpenDocument("PORTING.md"); });
            help.DropDownItems.Add(
                "MENU &Designer", null, delegate { OpenDocument("docs/menu-designer.md"); });
            help.DropDownItems.Add(new ToolStripSeparator());
            help.DropDownItems.Add("&About", null, delegate
            {
                MessageBox.Show(
                    this,
                    "NeoEzUO " + ReforgedVersion.Value
                    + "\n\nEasyUO-compatible scripting for Ultima Online."
                    + "\n\nBased on EasyUO by Cheffe (2000-2015). This is an independent"
                    + " project and is not endorsed by the original author."
                    + "\n\nWith thanks to Cheffe and the EasyUO community, the EasyUO"
                    + " Reforged Pascal contributors, ClassicUO (pathfinder rules), and"
                    + " Roland Hahn / Lazarus (general-purpose icons, CC0)."
                    + "\n\nSee PORTING.md for the parity notes.",
                    "About NeoEzUO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            });

            menu.Items.Add(file);
            menu.Items.Add(edit);
            menu.Items.Add(script);
            menu.Items.Add(tools);
            menu.Items.Add(help);
            MainMenuStrip = menu;
        }

        private static ToolStripButton ToolButton(
            string text, string imageKey, EventHandler click)
        {
            ToolStripButton button = new ToolStripButton(text, null, click);
            button.ImageKey = imageKey;
            button.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            button.TextImageRelation = TextImageRelation.ImageAboveText;
            button.ToolTipText = text;
            return button;
        }

        private void BuildLayout()
        {
            ToolStrip toolbar = new ToolStrip();
            toolbar.GripStyle = ToolStripGripStyle.Hidden;
            toolbar.ImageList = toolbarIcons;
            toolbar.ImageScalingSize = new Size(16, 16);
            toolbar.AutoSize = true;
            toolbar.Padding = new Padding(4, 2, 4, 2);
            toolbar.Items.Add(ToolButton("New", "New", delegate { NewTab(); }));
            toolbar.Items.Add(ToolButton("Open", "Open", delegate { OpenFile(); }));
            toolbar.Items.Add(ToolButton("Save", "Save", delegate { SaveFile(false); }));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(ToolButton("Find", "Find", delegate { ShowFind(false); }));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(ToolButton("Run", "Start", delegate { Run(); }));
            toolbar.Items.Add(ToolButton("Pause", "Pause", delegate { Pause(); }));
            toolbar.Items.Add(ToolButton("Stop", "Stop", delegate { Stop(); }));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(new ToolStripLabel("Client:"));
            clientBox = new ToolStripComboBox();
            clientBox.DropDownStyle = ComboBoxStyle.DropDownList;
            clientBox.Width = 260;
            clientBox.SelectedIndexChanged += delegate
            {
                if (clientBox.SelectedIndex >= 0)
                {
                    selectedClient = (uint)(clientBox.SelectedIndex + 1);
                }
            };
            toolbar.Items.Add(clientBox);

            tabs.Dock = DockStyle.Fill;

            callStack.Dock = DockStyle.Fill;
            callStack.BackColor = AppTheme.Background;
            callStack.IntegralHeight = false;
            callStack.DoubleClick += delegate { CallStackDoubleClick(); };

            callStackPanel.Dock = DockStyle.Bottom;
            callStackPanel.Height = 90;
            callStackPanel.Visible = settings.CallStackVisible;
            callStackPanel.Controls.Add(callStack);

            callStackSplitter.Dock = DockStyle.Bottom;
            callStackSplitter.Height = 4;
            callStackSplitter.MinSize = 40;
            callStackSplitter.MinExtra = 120;
            callStackSplitter.Visible = settings.CallStackVisible;

            variables.Dock = DockStyle.Fill;
            variables.BackColor = AppTheme.Background;
            variables.View = View.Details;
            variables.FullRowSelect = true;
            variables.GridLines = true;
            variables.Scrollable = true;
            variables.Columns.Add("Variable", 130);
            variables.Columns.Add("Value", 170);
            variables.Resize += delegate { ResizeVariableColumns(); };
            variables.MouseDown += VariableMouseDown;
            variables.KeyDown += VariableKeyDown;

            ContextMenuStrip variableMenu = new ContextMenuStrip();
            variableMenu.Items.Add("Copy name", null, delegate { CopyVariable(false, true, false); });
            variableMenu.Items.Add("Copy value", null, delegate { CopyVariable(true, false, false); });
            variableMenu.Items.Add("Copy name=value", null, delegate { CopyVariable(true, true, true); });
            variables.ContextMenuStrip = variableMenu;

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.SplitterDistance = 700;
            split.Panel1.Controls.Add(tabs);
            split.Panel1.Controls.Add(callStackSplitter);
            split.Panel1.Controls.Add(callStackPanel);
            split.Panel2.Controls.Add(variables);

            status.Items.Add(statusText);
            status.Items.Add(breakpointStatus);
            breakpointStatus.BorderSides = ToolStripStatusLabelBorderSides.Left;
            breakpointStatus.Text = "Breakpoints: none";
            statusText.Text = "Ready";

            ResizeVariableColumns();

            Controls.Add(split);
            Controls.Add(toolbar);
            Controls.Add(status);
            Controls.Add(MainMenuStrip);

            // WinForms adds in reverse z-order; keep the menu above the toolbar and the working
            // area above the status strip.
            toolbar.Dock = DockStyle.Top;
            status.Dock = DockStyle.Bottom;
            menuDockFix();
        }

        private void VariableMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
            {
                return;
            }

            ListViewItem item = variables.GetItemAt(e.X, e.Y);
            if (item != null)
            {
                variables.SelectedItems.Clear();
                item.Selected = true;
                item.Focused = true;
            }
        }

        private void VariableKeyDown(object sender, KeyEventArgs e)
        {
            if (!e.Control || e.KeyCode != Keys.C)
            {
                return;
            }

            CopyVariable(true, true, true);
            e.SuppressKeyPress = true;
            e.Handled = true;
        }

        private void CopyVariable(bool copyValue, bool copyName, bool equals)
        {
            ListViewItem item = variables.FocusedItem
                ?? (variables.SelectedItems.Count > 0 ? variables.SelectedItems[0] : null);

            if (item == null)
            {
                return;
            }

            string name = item.Text;
            string value = item.SubItems.Count > 1 ? item.SubItems[1].Text : string.Empty;
            string text;

            if (copyName && copyValue)
            {
                text = name + (equals ? "=" : " ") + value;
            }
            else if (copyName)
            {
                text = name;
            }
            else
            {
                text = value;
            }

            try
            {
                Clipboard.SetText(text);
                statusText.Text = "Copied " + (copyName && copyValue ? "variable" : copyName ? "name" : "value");
            }
            catch (Exception error)
            {
                statusText.Text = error.Message;
            }
        }

        /// <summary>
        /// Keep the variable name and value columns inside the right-hand panel. A fixed 180/260
        /// pair overflowed the panel in the default layout, so the values were present but
        /// off-screen.
        /// </summary>
        private void ResizeVariableColumns()
        {
            if (variables.Columns.Count < 2)
            {
                return;
            }

            int width = variables.ClientSize.Width;

            if (width < 40)
            {
                return;
            }

            int nameWidth = Math.Max(80, width * 38 / 100);
            variables.Columns[0].Width = nameWidth;
            variables.Columns[1].Width = Math.Max(80, width - nameWidth - 4);
        }

        private void menuDockFix()
        {
            foreach (Control control in Controls)
            {
                if (control is MenuStrip)
                {
                    control.Dock = DockStyle.Top;
                }
            }
        }

        private void NewTab()
        {
            ScriptDocument document = new ScriptDocument();
            document.Editor.Text = string.Empty;
            document.Name = "Untitled" + (++untitled);

            TabPage page = new TabPage(document.Name);
            document.Page = page;
            document.Editor.Dock = DockStyle.Fill;

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.Controls.Add(document.Editor);
            host.Controls.Add(new BreakpointGutter(document.Editor));
            page.Controls.Add(host);
            page.Tag = document;

            tabs.TabPages.Add(page);
            tabs.SelectedTab = page;

            document.Editor.TextChanged += delegate { MarkDirty(document); };
        }

        private void MarkDirty(ScriptDocument document)
        {
            if (document.Page != null)
            {
                document.Page.Text = document.Name + "*";
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Find and replace. FindEngine does the searching; this side owns the tab state,
        // the current selection and the editor write.
        ////////////////////////////////////////////////////////////////////////////////

        private void ShowFind(bool replace)
        {
            if (findForm == null || findForm.IsDisposed)
            {
                findForm = new FindReplaceForm(this);
                findForm.LoadSettings(settings);
            }

            if (replace)
            {
                findForm.ShowReplace();
            }
            else
            {
                findForm.ShowFind();
            }
        }

        private void Complete()
        {
            ScriptDocument document = ActiveDocument;
            if (document != null)
            {
                document.Editor.ShowCompletion();
            }
        }

        private void FindAgain(bool backwards)
        {
            if (findForm != null && findForm.Visible)
            {
                findForm.FindAgain(backwards);
                return;
            }

            if (lastFindSettings == null)
            {
                ShowFind(false);
                return;
            }

            FindSettings settings = CloneSettings(lastFindSettings);
            settings.Backwards = backwards;
            statusText.Text = FindNext(settings);
        }

        /// <summary>The selected text, or the word at the caret including a variable sigil.</summary>
        public string FindPrefill()
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return string.Empty;
            }

            EuoEditor editor = document.Editor;
            if (editor.SelectionLength > 0)
            {
                return editor.SelectedText;
            }

            string text = editor.Text;
            int caret = Math.Max(0, Math.Min(editor.SelectionStart, text.Length));
            int start = caret;
            int end = caret;

            while (start > 0 && IsFindWordChar(text[start - 1]))
            {
                start--;
            }

            while (end < text.Length && IsFindWordChar(text[end]))
            {
                end++;
            }

            return start == end ? string.Empty : text.Substring(start, end - start);
        }

        /// <summary>Finds the next match and moves the active editor's selection to it.</summary>
        public string FindNext(FindSettings settings)
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return "No script.";
            }

            if (!FindEngine.Validate(settings, out string error))
            {
                return error;
            }

            if (string.IsNullOrEmpty(settings.FindText))
            {
                return "Enter something to find.";
            }

            lastFindSettings = CloneSettings(settings);
            string key = SettingsKey(settings);
            if (findState.SettingsKey != key)
            {
                findState.SettingsKey = key;
                findState.HasMatch = false;
                findState.Document = -1;
                findState.RangeLength = 0;
                findState.Match = null;
            }

            int active = DocumentIndex(document);
            int rangeStart = 0;
            int rangeEnd = document.Editor.TextLength;

            if (settings.Scope == FindScope.Selection)
            {
                CaptureRange(document, active);
                rangeStart = Math.Min(findState.RangeStart, rangeEnd);
                rangeEnd = Math.Min(rangeStart + findState.RangeLength, rangeEnd);
            }

            int selectionStart = document.Editor.SelectionStart;
            int selectionLength = document.Editor.SelectionLength;
            bool onLast = findState.HasMatch
                && findState.Document == active
                && selectionStart == findState.Match.Start
                && selectionLength == findState.Match.Length;

            int start;
            if (onLast)
            {
                start = settings.Backwards
                    ? findState.Match.Start
                    : findState.Match.Start + findState.Match.Length;
            }
            else
            {
                start = settings.Backwards
                    ? selectionStart
                    : selectionStart + selectionLength;
            }

            start = Math.Max(rangeStart, Math.Min(start, rangeEnd));
            string text = document.Editor.Text;
            bool wrapped = false;
            FindMatch match = null;
            bool found;

            if (!settings.Backwards)
            {
                found = FindEngine.TryFind(text, start, rangeEnd, settings, false, out match);
                if (!found && settings.WrapAround && start > rangeStart)
                {
                    found = FindEngine.TryFind(text, rangeStart, start, settings, false, out match);
                    wrapped = found;
                }
            }
            else
            {
                found = FindEngine.TryFind(text, rangeStart, start, settings, true, out match);
                if (!found && settings.WrapAround && start < rangeEnd)
                {
                    found = FindEngine.TryFind(text, start, rangeEnd, settings, true, out match);
                    wrapped = found;
                }
            }

            if (!found && settings.Scope == FindScope.AllScripts)
            {
                ScriptDocument other = FindInOtherDocuments(settings, active, out match);
                if (other != null)
                {
                    document = other;
                    active = DocumentIndex(document);
                    found = true;
                    wrapped = true;
                }
            }

            if (!found)
            {
                findState.HasMatch = false;
                findState.Match = null;
                return "No matches.";
            }

            document.Editor.Select(match.Start, match.Length);
            document.Editor.ScrollToCaret();
            if (tabs.SelectedTab != document.Page)
            {
                tabs.SelectedTab = document.Page;
            }

            findState.HasMatch = true;
            findState.Match = match;
            findState.Document = active;

            int total = CountMatches(settings);
            string prefix = wrapped ? "Wrapped. " : string.Empty;
            return prefix + (total == 1 ? "1 match." : total + " matches.");
        }

        /// <summary>Replaces the current match and moves to the next one.</summary>
        public string ReplaceCurrent(FindSettings settings)
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return "No script.";
            }

            if (IsReadOnly(document))
            {
                return "A running script can't be changed.";
            }

            if (!FindEngine.Validate(settings, out string error))
            {
                return error;
            }

            if (string.IsNullOrEmpty(settings.FindText))
            {
                return "Enter something to find.";
            }

            int active = DocumentIndex(document);
            bool onLast = findState.HasMatch
                && findState.Document == active
                && findState.SettingsKey == SettingsKey(settings)
                && document.Editor.SelectionStart == findState.Match.Start
                && document.Editor.SelectionLength == findState.Match.Length;

            if (!onLast)
            {
                string found = FindNext(settings);
                if (!findState.HasMatch)
                {
                    return found;
                }

                document = ActiveDocument;
                if (document == null)
                {
                    return "No script.";
                }

                active = DocumentIndex(document);
            }

            FindMatch match = findState.Match;
            string replacement = FindEngine.ReplacementFor(settings, match);
            int start = match.Start;

            document.Editor.Select(start, match.Length);
            document.Editor.SelectedText = replacement;
            findState.HasMatch = false;
            findState.Match = null;
            findState.Document = active;
            document.Editor.Select(start + replacement.Length, 0);

            return "Replaced. " + FindNext(settings);
        }

        /// <summary>Replaces every match in the current script or selection.</summary>
        public string ReplaceAll(FindSettings settings)
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return "No script.";
            }

            if (IsReadOnly(document))
            {
                return "A running script can't be changed.";
            }

            if (!FindEngine.Validate(settings, out string error))
            {
                return error;
            }

            if (string.IsNullOrEmpty(settings.FindText))
            {
                return "Enter something to find.";
            }

            int from = 0;
            int to = document.Editor.TextLength;
            if (settings.Scope == FindScope.Selection)
            {
                int activeIndex = DocumentIndex(document);
                CaptureRange(document, activeIndex);
                from = Math.Max(0, Math.Min(findState.RangeStart, to));
                to = Math.Max(from, Math.Min(from + findState.RangeLength, to));
            }

            int caret = document.Editor.SelectionStart;
            string replaced = FindEngine.ReplaceAll(
                document.Editor.Text, from, to, settings, out int count);

            if (count > 0)
            {
                document.Editor.Text = replaced;
                document.Editor.Select(Math.Min(caret, replaced.Length), 0);
                document.Editor.ScrollToCaret();
            }

            findState.HasMatch = false;
            findState.Match = null;
            findState.Document = -1;

            return count == 0
                ? "No matches."
                : "Replaced " + count + (count == 1 ? " match." : " matches.");
        }

        private ScriptDocument FindInOtherDocuments(
            FindSettings settings, int active, out FindMatch match)
        {
            match = null;
            int count = tabs.TabPages.Count;
            for (int step = 1; step < count; step++)
            {
                int index = settings.Backwards
                    ? (active - step + count) % count
                    : (active + step) % count;

                ScriptDocument document = DocumentAt(index);
                if (document == null)
                {
                    continue;
                }

                string text = document.Editor.Text;
                if (FindEngine.TryFind(
                    text, 0, text.Length, settings, settings.Backwards, out match))
                {
                    return document;
                }
            }

            return null;
        }

        private int CountMatches(FindSettings settings)
        {
            if (settings.Scope == FindScope.AllScripts)
            {
                int total = 0;
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    ScriptDocument document = DocumentAt(i);
                    if (document != null)
                    {
                        total += FindEngine.Count(
                            document.Editor.Text, 0, document.Editor.TextLength, settings);
                    }
                }

                return total;
            }

            ScriptDocument active = ActiveDocument;
            if (active == null)
            {
                return 0;
            }

            int from = 0;
            int to = active.Editor.TextLength;
            if (settings.Scope == FindScope.Selection)
            {
                CaptureRange(active, DocumentIndex(active));
                from = Math.Max(0, Math.Min(findState.RangeStart, to));
                to = Math.Max(from, Math.Min(from + findState.RangeLength, to));
            }

            return FindEngine.Count(active.Editor.Text, from, to, settings);
        }

        private void CaptureRange(ScriptDocument document, int index)
        {
            bool onLast = findState.HasMatch
                && findState.Document == index
                && document.Editor.SelectionStart == findState.Match.Start
                && document.Editor.SelectionLength == findState.Match.Length;

            if (!onLast && document.Editor.SelectionLength > 0)
            {
                findState.RangeStart = document.Editor.SelectionStart;
                findState.RangeLength = document.Editor.SelectionLength;
                findState.Document = index;
            }
            else if (findState.RangeLength == 0 || findState.Document != index)
            {
                findState.RangeStart = 0;
                findState.RangeLength = document.Editor.TextLength;
                findState.Document = index;
            }
        }

        private static bool IsReadOnly(ScriptDocument document)
        {
            return document.Executor != null && document.Executor.State != Executor.StopState;
        }

        private static bool IsFindWordChar(char value)
        {
            return char.IsLetterOrDigit(value)
                || value == '_'
                || value == '~'
                || value == '#'
                || value == '%'
                || value == '!'
                || value == '*';
        }

        private int DocumentIndex(ScriptDocument document)
        {
            for (int i = 0; i < tabs.TabPages.Count; i++)
            {
                if (tabs.TabPages[i].Tag == document)
                {
                    return i;
                }
            }

            return -1;
        }

        private ScriptDocument DocumentAt(int index)
        {
            return index >= 0 && index < tabs.TabPages.Count
                ? tabs.TabPages[index].Tag as ScriptDocument
                : null;
        }

        private static string SettingsKey(FindSettings settings)
        {
            return settings.FindText
                + (char)1 + settings.MatchCase
                + (char)1 + settings.WholeWord
                + (char)1 + settings.RegularExpression
                + (char)1 + (int)settings.Scope;
        }

        private static FindSettings CloneSettings(FindSettings settings)
        {
            return new FindSettings
            {
                FindText = settings.FindText,
                ReplaceText = settings.ReplaceText,
                MatchCase = settings.MatchCase,
                WholeWord = settings.WholeWord,
                RegularExpression = settings.RegularExpression,
                WrapAround = settings.WrapAround,
                Backwards = settings.Backwards,
                Scope = settings.Scope,
            };
        }

        private void OpenFile()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "EasyUO scripts (*.euo;*.txt)|*.euo;*.txt|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                ScriptDocument document = ActiveDocument;
                if (document == null)
                {
                    NewTab();
                    document = ActiveDocument;
                }

                LoadDocument(document, dialog.FileName);
                RememberRecent(dialog.FileName);
            }
        }

        private void BuildReopenMenu(ToolStripMenuItem reopen)
        {
            reopen.DropDownItems.Clear();

            if (recentFiles.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("(none)");
                none.Enabled = false;
                reopen.DropDownItems.Add(none);
                return;
            }

            for (int i = 0; i < recentFiles.Count; i++)
            {
                string path = recentFiles[i];
                ToolStripMenuItem item = new ToolStripMenuItem("&" + (i + 1) + " " + path);
                item.Click += delegate { OpenRecent(path); };
                reopen.DropDownItems.Add(item);
            }
        }

        private void OpenRecent(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                NewTab();
                document = ActiveDocument;
            }

            LoadDocument(document, path);
            RememberRecent(path);
        }

        private void LoadDocument(ScriptDocument document, string path)
        {
            document.Path = path;
            document.Name = Path.GetFileName(path);
            document.Page.Text = document.Name;
            document.Editor.Text = Latin1.ToDisplayText(
                Latin1.FromUtf8Text(File.ReadAllText(path, Encoding.UTF8)));

            // The tab's executor outlives the file that was open in it; its old line numbers
            // mean nothing against the new text.
            if (document.Executor != null)
            {
                document.Executor.ClearAllBreakpoints();
            }

            RefreshBreakpoints(document);
        }

        private void RememberRecent(string path)
        {
            RecentFiles.Add(recentFiles, path);
            settings.Reopen = RecentFiles.Store(recentFiles);
        }

        private void SaveFile(bool saveAs)
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return;
            }

            string path = document.Path;

            if (saveAs || string.IsNullOrEmpty(path))
            {
                using (SaveFileDialog dialog = new SaveFileDialog())
                {
                    dialog.Filter = "EasyUO scripts (*.euo)|*.euo|Text files (*.txt)|*.txt|All files (*.*)|*.*";
                    dialog.FileName = document.Name;
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    path = dialog.FileName;
                }
            }

            File.WriteAllText(
                path,
                Latin1.ToDisplayText(Latin1.FromUtf8Text(document.Editor.Text)),
                new UTF8Encoding(false));

            document.Path = path;
            document.Name = Path.GetFileName(path);
            document.Page.Text = document.Name;
        }

        private void Run()
        {
            ScriptDocument document = ActiveDocument;
            if (document != null)
            {
                StartScript(document, 0);
            }
        }

        /// <summary>
        /// The shared Run/Run-to-Cursor start path: attach the selected client, wait for the
        /// worker's first pause, load the editor text, then play (or play to a one-shot line).
        /// </summary>
        private void StartScript(ScriptDocument document, int runToLine)
        {
            try
            {
                document.EnsureExecutor();

                // Attach the selected client before the script starts.
                uint wanted = selectedClient;
                if (wanted == 0 || wanted > document.Executor.Parser.UOSel.Cnt)
                {
                    wanted = 1;
                }

                if (document.Executor.Parser.UOSel.Nr == 0
                    && document.Executor.Parser.UOSel.Cnt > 0)
                {
                    document.Executor.Parser.UOSel.SelectClient(wanted);
                }

                // LoadScript only takes effect once the worker has made its first pause.
                long start = Environment.TickCount64;
                while (!document.Executor.Paused
                    && Environment.TickCount64 - start < 2000
                    && document.Executor.State == Executor.StopState)
                {
                    Thread.Sleep(5);
                    Application.DoEvents();
                }

                document.Executor.LoadScript(document.Editor.Text);

                if (runToLine > 0)
                {
                    document.Executor.RunToLine(runToLine);
                }
                else
                {
                    document.Executor.State = Executor.PlayState;
                }

                statusText.Text = "Running";
            }
            catch (Exception error)
            {
                statusText.Text = error.Message;
            }
        }

        private void ToggleBreakpoint()
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return;
            }

            document.EnsureExecutor();
            int line = document.Editor.GetLineFromCharIndex(document.Editor.SelectionStart) + 1;
            document.Executor.ToggleBreakpoint(line);
            RefreshBreakpoints(document);
            statusText.Text = document.Executor.HasBreakpoint(line)
                ? "Breakpoint at line " + line
                : "Breakpoint cleared at line " + line;
        }

        private void RunToCursor()
        {
            ScriptDocument document = ActiveDocument;
            if (document != null)
            {
                int line = document.Editor.GetLineFromCharIndex(document.Editor.SelectionStart) + 1;
                StartScript(document, line);
            }
        }

        private void EditBreakpointCondition()
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return;
            }

            document.EnsureExecutor();
            int line = document.Editor.GetLineFromCharIndex(document.Editor.SelectionStart) + 1;
            string condition;

            using (InputPrompt prompt = new InputPrompt(
                "Breakpoint Condition",
                "Condition for line " + line.ToString()
                    + " (e.g. %i > 10 -- leave empty for an unconditional breakpoint):",
                document.Executor.BreakpointCondition(line)))
            {
                if (prompt.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                condition = prompt.Value;
            }

            document.Executor.SetBreakpointCondition(line, condition);
            RefreshBreakpoints(document);
        }

        private void ClearBreakpoints()
        {
            ScriptDocument document = ActiveDocument;
            if (document == null)
            {
                return;
            }

            if (document.Executor != null)
            {
                document.Executor.ClearAllBreakpoints();
            }

            RefreshBreakpoints(document);
        }

        private void RefreshBreakpoints(ScriptDocument document)
        {
            List<int> lines = document == null || document.Executor == null
                ? null
                : document.Executor.BreakpointLines;

            if (document != null)
            {
                document.Editor.SetBreakpoints(lines);
            }

            if (lines == null || lines.Count == 0)
            {
                breakpointStatus.Text = "Breakpoints: none";
                return;
            }

            lines.Sort();
            StringBuilder text = new StringBuilder("Breakpoints: ");
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0)
                {
                    text.Append(", ");
                }

                text.Append(lines[i]);
            }

            breakpointStatus.Text = text.ToString();
        }

        private void Pause()
        {
            ScriptDocument document = ActiveDocument;
            if (document != null && document.Executor != null)
            {
                document.Executor.State = Executor.PauseState;
                statusText.Text = "Paused";
            }
        }

        private void Stop()
        {
            ScriptDocument document = ActiveDocument;
            if (document != null && document.Executor != null)
            {
                document.Executor.State = Executor.StopState;
                statusText.Text = "Stopped";
            }
        }

        private void Step(int state)
        {
            ScriptDocument document = ActiveDocument;
            if (document != null && document.Executor != null)
            {
                document.Executor.State = state;
            }
        }

        private void RefreshClientPicker()
        {
            uint count = clientPicker.Cnt;
            StringBuilder signature = new StringBuilder();

            for (uint i = 1; i <= count; i++)
            {
                signature.Append(clientPicker.GetTitle(i)).Append((char)10);
            }

            if (signature.ToString() == clientSignature)
            {
                return;
            }

            clientSignature = signature.ToString();
            int keep = clientBox.SelectedIndex;
            clientBox.Items.Clear();

            for (uint i = 1; i <= count; i++)
            {
                string title = clientPicker.GetTitle(i);
                clientBox.Items.Add(
                    i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ": " + (title.Length == 0 ? "(untitled)" : title));
            }

            if (count == 0)
            {
                statusText.Text = clientPicker.DeniedCnt > 0
                    ? "A UO client is running elevated; run NeoEzUO as administrator."
                    : "No UO client found (waiting for a window class 'Ultima Online').";
            }
            else
            {
                clientBox.SelectedIndex = keep >= 0 && keep < clientBox.Items.Count
                    ? keep
                    : 0;
            }
        }

        private void UpdateVariableView()
        {
            ScriptDocument document = ActiveDocument;
            if (document == null || document.Executor == null)
            {
                variables.Items.Clear();
                return;
            }

            try
            {
                // Never block the UI thread on the interpreter lock: a MENU command holds that
                // lock while it waits for this thread to run the control update.
                if (!document.Executor.TryGetVarDump(50, out string dump))
                {
                    return;
                }

                if (document != variablesDocument)
                {
                    variables.Items.Clear();
                    variablesDocument = document;
                }

                // Update in place rather than clearing and rebuilding: a ListView rebuilt every
                // 250 ms jumps back to the top and makes scrolling impossible.
                Dictionary<string, ListViewItem> existing =
                    new Dictionary<string, ListViewItem>(StringComparer.Ordinal);

                foreach (ListViewItem item in variables.Items)
                {
                    existing[item.Text] = item;
                }

                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

                variables.BeginUpdate();
                try
                {
                    foreach (string line in dump.Split(new[] { "\r\n" }, StringSplitOptions.None))
                    {
                        int at = line.IndexOf(": ", StringComparison.Ordinal);
                        if (at < 0)
                        {
                            continue;
                        }

                        string name = line.Substring(0, at);
                        string value = line.Substring(at + 2);
                        seen.Add(name);

                        if (existing.TryGetValue(name, out ListViewItem item))
                        {
                            if (item.SubItems.Count < 2)
                            {
                                item.SubItems.Add(value);
                            }
                            else if (item.SubItems[1].Text != value)
                            {
                                item.SubItems[1].Text = value;
                            }
                        }
                        else
                        {
                            item = new ListViewItem(name);
                            item.SubItems.Add(value);
                            variables.Items.Add(item);
                            existing[name] = item;
                        }
                    }

                    for (int i = variables.Items.Count - 1; i >= 0; i--)
                    {
                        if (!seen.Contains(variables.Items[i].Text))
                        {
                            variables.Items.RemoveAt(i);
                        }
                    }
                }
                finally
                {
                    variables.EndUpdate();
                }

                if (document.Executor.State == Executor.StopState)
                {
                    statusText.Text = document.Executor.LastError.Length > 0
                        ? "Stopped: " + document.Executor.LastError
                        : "Stopped";
                }
                else if (document.Executor.State == Executor.PauseState)
                {
                    int line = document.Executor.BreakLine >= 0
                        ? document.Executor.BreakLine
                        : document.Executor.CurLine + 1;
                    statusText.Text = "Paused at line " + line;
                }
                else
                {
                    statusText.Text = "Running at line " + (document.Executor.CurLine + 1);
                }
            }
            catch (Exception error)
            {
                statusText.Text = error.Message;
            }
        }

        private void SetCallStackVisible(bool visible)
        {
            callStackPanel.Visible = visible;
            callStackSplitter.Visible = visible;
            settings.CallStackVisible = visible;

            if (!visible)
            {
                ClearCallStack();
            }
        }

        private void UpdateCallStack()
        {
            if (!callStackPanel.Visible)
            {
                return;
            }

            ScriptDocument document = ActiveDocument;
            Executor executor = document == null ? null : document.Executor;
            if (executor == null || executor.State != Executor.PauseState)
            {
                ClearCallStack();
                return;
            }

            if (!executor.TryGetCallStack(20, out List<CallStackEntry> frames, out int navigable))
            {
                return;
            }

            if (SameCallStack(frames, navigable))
            {
                return;
            }

            callStack.BeginUpdate();
            try
            {
                callStack.Items.Clear();
                callStackEntries.Clear();

                for (int i = 0; i < frames.Count; i++)
                {
                    callStack.Items.Add(frames[i].Text);
                    callStackEntries.Add(frames[i]);
                }

                callStackNavigable = navigable;
            }
            finally
            {
                callStack.EndUpdate();
            }
        }

        private bool SameCallStack(List<CallStackEntry> frames, int navigable)
        {
            if (navigable != callStackNavigable || frames.Count != callStackEntries.Count)
            {
                return false;
            }

            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i].Line != callStackEntries[i].Line
                    || frames[i].Text != callStackEntries[i].Text)
                {
                    return false;
                }
            }

            return true;
        }

        private void ClearCallStack()
        {
            if (callStack.Items.Count > 0)
            {
                callStack.Items.Clear();
            }

            callStackEntries.Clear();
            callStackNavigable = 0;
        }

        private void CallStackDoubleClick()
        {
            int index = callStack.SelectedIndex;
            ScriptDocument document = ActiveDocument;
            if (index < 0 || index >= callStackNavigable || document == null)
            {
                return;
            }

            int line = (int)callStackEntries[index].Line;
            int start = line > 0 ? document.Editor.GetFirstCharIndexFromLine(line - 1) : -1;
            if (start < 0)
            {
                return;
            }

            document.Editor.SelectionStart = start;
            document.Editor.SelectionLength = 0;
            document.Editor.ScrollToCaret();
            document.Editor.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                toolbarIcons.Dispose();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            foreach (TabPage page in tabs.TabPages)
            {
                ScriptDocument document = page.Tag as ScriptDocument;
                if (document != null)
                {
                    document.Dispose();
                }
            }

            if (findForm != null && !findForm.IsDisposed)
            {
                findForm.SaveSettings(settings);
            }

            settings.Dispose();
            clientPicker.Dispose();
            base.OnFormClosed(e);
        }

        /// <summary>
        /// Opens a documentation file shipped beside the executable. If the file is not there
        /// (running from a source tree), opens the project page instead.
        /// </summary>
        private void OpenDocument(string name)
        {
            string path = Path.Combine(AppContext.BaseDirectory, name);

            if (!File.Exists(path))
            {
                path = "https://github.com/UltimaTools/EasyUO";
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                });
            }
            catch (Exception)
            {
                MessageBox.Show(
                    this,
                    "Could not open " + name + ".",
                    "NeoEzUO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private sealed class ScriptDocument : IDisposable
        {
            public TabPage Page;
            public EuoEditor Editor = new EuoEditor();
            public string Path = string.Empty;
            public string Name = "Untitled";
            public Executor Executor;
            private Menu15 menu15;
            private Menu16 menu16;

            public ScriptDocument()
            {
                Editor.Font = new Font("Consolas", 10f);
                Editor.WordWrap = false;
                Editor.AcceptsTab = true;
                Editor.DetectUrls = false;
                Editor.HideSelection = false;
            }

            public void EnsureExecutor()
            {
                if (Executor != null)
                {
                    return;
                }

                // Both MENU engines are created on the UI thread; their Run methods marshal the
                // script thread back here.
                menu15 = new Menu15();
                menu16 = new Menu16();
                Executor = new Executor(0, menu15, menu16);
            }

            public void Dispose()
            {
                if (Executor != null)
                {
                    Executor.Dispose();
                    Executor = null;
                }

                menu15?.Dispose();
                menu16?.Dispose();
                Editor.Dispose();
            }
        }
    }
}
