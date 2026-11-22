using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using EasyUO.Common.Text;
using EasyUO.Engine.Client;
using EasyUO.Menu;
using EasyUO.Parser.Script;

namespace EasyUO.App
{
    /// <summary>
    /// The editor shell: one script tab per document, the executor behind Run/Stop/Step, and the
    /// variable view. This is the functional first pass of <c>easyuo/main.pas</c>; the Pascal
    /// window's toolbar icons, syntax highlighter, find dialog, code completion and settings are
    /// still to come.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly TabControl tabs = new TabControl();
        private readonly ListView variables = new ListView();
        private readonly StatusStrip status = new StatusStrip();
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel();
        private readonly ClientSelector clientPicker = new ClientSelector();
        private ToolStripComboBox clientBox;
        private string clientSignature = string.Empty;
        private uint selectedClient = 1;
        private readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();

        private int untitled;
        private ScriptDocument variablesDocument;

        public MainForm()
        {
            Text = "EasyUO";
            Width = 1000;
            Height = 700;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            BuildMenu();
            BuildLayout();

            updateTimer.Interval = 250;
            updateTimer.Tick += delegate
            {
                RefreshClientPicker();
                UpdateVariableView();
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

            ToolStripMenuItem file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add("&New", null, delegate { NewTab(); });
            file.DropDownItems.Add("&Open...", null, delegate { OpenFile(); });
            file.DropDownItems.Add("&Save", null, delegate { SaveFile(false); });
            file.DropDownItems.Add("Save &As...", null, delegate { SaveFile(true); });
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("E&xit", null, delegate { Close(); });

            ToolStripMenuItem script = new ToolStripMenuItem("&Script");
            script.DropDownItems.Add("&Run", null, delegate { Run(); });
            script.DropDownItems.Add("&Pause", null, delegate { Pause(); });
            script.DropDownItems.Add("S&top", null, delegate { Stop(); });
            script.DropDownItems.Add(new ToolStripSeparator());
            script.DropDownItems.Add("Step &Into", null, delegate { Step(Executor.StepInto); });
            script.DropDownItems.Add("Step &Over", null, delegate { Step(Executor.StepOver); });
            script.DropDownItems.Add("Step O&ut", null, delegate { Step(Executor.StepOut); });

            ToolStripMenuItem help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add("&About", null, delegate
            {
                MessageBox.Show(
                    this,
                    "EasyUO Reforged\n\nA C# port of EasyUO.\n\nSee PORTING.md for the parity notes.",
                    "About EasyUO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            });

            menu.Items.Add(file);
            menu.Items.Add(script);
            menu.Items.Add(help);
            MainMenuStrip = menu;
            Controls.Add(menu);
        }

        private void BuildLayout()
        {
            ToolStrip toolbar = new ToolStrip();
            toolbar.GripStyle = ToolStripGripStyle.Hidden;
            toolbar.Items.Add(new ToolStripButton("Run", null, delegate { Run(); }));
            toolbar.Items.Add(new ToolStripButton("Pause", null, delegate { Pause(); }));
            toolbar.Items.Add(new ToolStripButton("Stop", null, delegate { Stop(); }));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(new ToolStripButton("Step", null, delegate { Step(Executor.StepInto); }));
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

            variables.Dock = DockStyle.Fill;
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
            split.Panel2.Controls.Add(variables);

            status.Items.Add(statusText);
            statusText.Text = "Ready";

            ResizeVariableColumns();

            Controls.Add(split);
            Controls.Add(toolbar);
            Controls.Add(status);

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
            page.Controls.Add(document.Editor);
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

                document.Path = dialog.FileName;
                document.Name = Path.GetFileName(dialog.FileName);
                document.Page.Text = document.Name;
                document.Editor.Text = Latin1.ToDisplayText(
                    Latin1.FromUtf8Text(File.ReadAllText(dialog.FileName, Encoding.UTF8)));
            }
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
            if (document == null)
            {
                return;
            }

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
                document.Executor.State = Executor.PlayState;
                statusText.Text = "Running";
            }
            catch (Exception error)
            {
                statusText.Text = error.Message;
            }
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
                    ? "A UO client is running elevated; run EasyUO as administrator."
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
                    statusText.Text = "Paused at line " + (document.Executor.CurLine + 1);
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

            clientPicker.Dispose();
            base.OnFormClosed(e);
        }

        private sealed class ScriptDocument : IDisposable
        {
            public TabPage Page;
            public RichTextBox Editor = new RichTextBox();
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
                Editor.BackColor = Color.White;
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
