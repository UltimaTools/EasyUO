// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using EasyUO.Common.Syntax;
using EasyUO.Common.UI;
using EasyUO.Menu.Design;
using EasyUO.MenuDesigner.Resources;
using Microsoft.Win32;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// The MENU Designer's main window (a port of the Pascal <c>mdmain.pas</c>;
    /// see docs/menu-designer.md), built entirely in code. Left: the palette and the
    /// structure tree. Centre: one tab per form, each a <see cref="MdCanvasView"/> hosting the
    /// form as <see cref="MdEngine"/> builds it. Right: the property inspector. Bottom: the
    /// script and the messages.
    ///
    /// Every change to the model goes through <see cref="BeforeChange"/> (an undo snapshot) and
    /// <see cref="AfterChange"/> (the form built again, the script written again, the views
    /// refreshed).
    /// </summary>
    public sealed partial class DesignerForm : Form
    {
        private const string SettingsKey = @"Software\NeoEzUO\MENU Designer";
        private const string LegacySettingsKey = @"Software\EasyUO Reforged\MENU Designer";
        private const int MaxUndo = 100;

        private static readonly string[] AlignIcons =
        {
            "AlignLeft", "AlignRight", "AlignTop", "AlignBottom", "CentreH",
            "CentreV", "ParentH", "ParentV", "SpreadH", "SpreadV", "SameWidth",
            "SameHeight", "SameSize",
        };

        private static readonly string[] AlignCaptions =
        {
            "Align &left edges", "Align &right edges", "Align &top edges",
            "Align &bottom edges", "Align &centres across", "Align centres &down",
            "Centre in parent across", "Centre in parent down", "&Spread across", "Spread &down",
            "Same &width", "Same &height", "Same si&ze",
        };

        private readonly MdEngine engine = new MdEngine();
        private readonly List<MdComponent> selection = new List<MdComponent>();
        private readonly List<MdCanvasView> views = new List<MdCanvasView>();
        private readonly List<MdDocument> undoStack = new List<MdDocument>();
        private readonly List<MdDocument> redoStack = new List<MdDocument>();
        private readonly List<MdReportEntry> loadReport = new List<MdReportEntry>();
        private readonly List<string> foreign = new List<string>();
        private readonly List<Button> paletteButtons = new List<Button>();
        private readonly List<int> messageLines = new List<int>();
        private readonly ImageList designerIcons = new ImageList();
        private readonly List<Image> paletteGlyphs = new List<Image>();
        private readonly Timer highlightTimer = new Timer();
        private readonly List<EuoToken> syntaxTokens = new List<EuoToken>();
        private Font scriptBold;
        private Font scriptItalic;
        private Font scriptBoldItalic;

        private readonly TabControl pages = new TabControl();
        private readonly TreeView tree = new TreeView();
        private readonly FlowLayoutPanel palette = new FlowLayoutPanel();
        private readonly MdInspectorPanel inspector = new MdInspectorPanel();
        private readonly RichTextBox script = new RichTextBox();
        private readonly ListBox messages = new ListBox();
        private readonly Label scriptHeader = new Label();

        private readonly ToolStripStatusLabel statusSelection = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusSnap = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusLogic = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statusMessage = new ToolStripStatusLabel();

        private readonly ToolStripButton previewButton = new ToolStripButton("Preview");

        private readonly ToolStripMenuItem gridItem = new ToolStripMenuItem("Show &grid");
        private readonly ToolStripMenuItem snapGridItem = new ToolStripMenuItem("Snap to g&rid");
        private readonly ToolStripMenuItem snapEdgeItem = new ToolStripMenuItem("Snap to &components");
        private readonly ToolStripMenuItem previewItem = new ToolStripMenuItem("&Preview");

        private readonly SplitContainer root = new SplitContainer();
        private readonly SplitContainer content = new SplitContainer();
        private readonly SplitContainer rightSplit = new SplitContainer();
        private readonly SplitContainer bottomSplit = new SplitContainer();
        private readonly SplitContainer leftSplit = new SplitContainer();

        private MdDocument document = new MdDocument();
        private MdSnap snap = MdSnap.Default();
        private bool showGrid = true;
        private string fileName = string.Empty;
        private bool modified;
        private bool showsSource;
        private bool updating;
        private int dropped;
        private MdType? placingType;
        private MdPreview preview;
        private Timer previewTimer;

        public DesignerForm()
        {
            Text = "EUO MENU Designer";
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            Width = 1200;
            Height = 780;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            BuildMenu();
            BuildLayout();

            LoadSettings();

            SetDocument(new MdDocument());

            modified = false;
            UpdateTitle();

            string[] args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && File.Exists(args[1]))
            {
                OpenPath(args[1], false);
            }
        }

        private void BuildMenu()
        {
            designerIcons.ColorDepth = ColorDepth.Depth32Bit;
            designerIcons.ImageSize = new Size(16, 16);
            DesignerIcons.LoadInto(designerIcons);

            MenuStrip menu = new MenuStrip();
            menu.BackColor = AppTheme.Gutter;
            menu.ForeColor = AppTheme.Text;
            menu.ImageList = designerIcons;

            ToolStripMenuItem file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add(Item("&New design", Keys.Control | Keys.N, DoNew, "NewDesign"));
            file.DropDownItems.Add(Item("&Open...", Keys.Control | Keys.O, DoOpen, "Open"));
            file.DropDownItems.Add(Item("&Save", Keys.Control | Keys.S, delegate { DoSave(false); }, "Save"));
            file.DropDownItems.Add(Item("Save &As...", Keys.None, delegate { DoSave(true); }, "SaveAs"));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(
                Item("&Paste script", Keys.Control | Keys.Shift | Keys.V, DoPaste, "Paste"));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item("E&xit", Keys.None, Close, "Exit"));

            ToolStripMenuItem edit = new ToolStripMenuItem("&Edit");
            edit.DropDownItems.Add(
                Item("&Undo", Keys.Control | Keys.Z, delegate { DoUndo(false); }, "Undo"));
            edit.DropDownItems.Add(
                Item("&Redo", Keys.Control | Keys.Y, delegate { DoUndo(true); }, "Redo"));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(Item("&Delete", Keys.None, DoDelete, "Delete"));
            edit.DropDownItems.Add(Item("Select &all", Keys.None, SelectAll, "SelectAll"));

            ToolStripMenuItem form = new ToolStripMenuItem("F&orm");
            form.DropDownItems.Add(Item("&New form", Keys.None, DoNewForm, "NewForm"));
            form.DropDownItems.Add(Item("&Delete form", Keys.None, DoDeleteForm, "DeleteForm"));
            form.DropDownItems.Add(Item("Move &left", Keys.None, delegate { DoMoveForm(-1); }, "MoveLeft"));
            form.DropDownItems.Add(Item("Move &right", Keys.None, delegate { DoMoveForm(1); }, "MoveRight"));

            ToolStripMenuItem arrange = new ToolStripMenuItem("&Arrange");

            for (int i = 0; i < AlignCaptions.Length; i++)
            {
                MdAlignOp op = (MdAlignOp)i;
                arrange.DropDownItems.Add(
                    Item(
                        AlignCaptions[i], Keys.None, delegate { DoAlign(op); },
                        AlignIcons[i]));

                if (op == MdAlignOp.Bottom || op == MdAlignOp.CentreV
                    || op == MdAlignOp.ParentV || op == MdAlignOp.SpreadV)
                {
                    arrange.DropDownItems.Add(new ToolStripSeparator());
                }
            }

            arrange.DropDownItems.Add(new ToolStripSeparator());
            arrange.DropDownItems.Add(Item("Bring to &front", Keys.None, delegate { DoZOrder(true); }, "Front"));
            arrange.DropDownItems.Add(Item("Send to bac&k", Keys.None, delegate { DoZOrder(false); }, "Back"));

            ToolStripMenuItem view = new ToolStripMenuItem("&View");
            gridItem.ShortcutKeys = Keys.None;
            gridItem.Click += delegate
            {
                showGrid = !showGrid;
                gridItem.Checked = showGrid;
                RefreshViews();
            };
            snapGridItem.Click += delegate
            {
                snap.ToGrid = !snap.ToGrid;
                snapGridItem.Checked = snap.ToGrid;
                RefreshViews();
            };
            snapEdgeItem.Click += delegate
            {
                snap.ToEdges = !snap.ToEdges;
                snapEdgeItem.Checked = snap.ToEdges;
                RefreshViews();
            };
            previewItem.ShortcutKeys = Keys.F9;
            previewItem.Click += delegate { TogglePreview(); };

            view.DropDownItems.Add(gridItem);
            view.DropDownItems.Add(snapGridItem);
            view.DropDownItems.Add(snapEdgeItem);
            view.DropDownItems.Add(Item("Grid &size...", Keys.None, DoGridSize, "GridSize"));
            view.DropDownItems.Add(new ToolStripSeparator());
            view.DropDownItems.Add(previewItem);

            ToolStripMenuItem help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add(Item("&Help", Keys.F1, ShowHelp, "Help"));
            help.DropDownItems.Add(Item("&About...", Keys.None, ShowAbout, "About"));

            menu.Items.Add(file);
            menu.Items.Add(edit);
            menu.Items.Add(form);
            menu.Items.Add(arrange);
            menu.Items.Add(view);
            menu.Items.Add(help);
            MainMenuStrip = menu;

            ToolStrip toolbar = new ToolStrip();
            toolbar.GripStyle = ToolStripGripStyle.Hidden;
            toolbar.BackColor = AppTheme.Gutter;
            toolbar.ForeColor = AppTheme.Text;
            toolbar.RenderMode = ToolStripRenderMode.System;
            toolbar.ImageList = designerIcons;
            toolbar.ImageScalingSize = new Size(16, 16);
            toolbar.Items.Add(Tool("New", "A new, empty design", DoNew, "NewDesign"));
            toolbar.Items.Add(Tool("Open", "Open an .euo file", DoOpen, "Open"));
            toolbar.Items.Add(
                Tool("Save", "Save the design as an .euo file", delegate { DoSave(false); }, "Save"));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(Tool("Undo", "Undo", delegate { DoUndo(false); }, "Undo"));
            toolbar.Items.Add(Tool("Redo", "Redo", delegate { DoUndo(true); }, "Redo"));
            toolbar.Items.Add(Tool("Delete", "Delete the selection", DoDelete, "Delete"));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(
                Tool("Left", "Align left edges", delegate { DoAlign(MdAlignOp.Left); }, "AlignLeft"));
            toolbar.Items.Add(
                Tool("Right", "Align right edges", delegate { DoAlign(MdAlignOp.Right); }, "AlignRight"));
            toolbar.Items.Add(
                Tool("Top", "Align top edges", delegate { DoAlign(MdAlignOp.Top); }, "AlignTop"));
            toolbar.Items.Add(
                Tool("Bottom", "Align bottom edges", delegate { DoAlign(MdAlignOp.Bottom); }, "AlignBottom"));
            toolbar.Items.Add(
                Tool("Spread", "Spread across, equal gaps", delegate { DoAlign(MdAlignOp.SpreadH); }, "SpreadH"));
            toolbar.Items.Add(
                Tool("Same size", "Make the same size as the first selected",
                    delegate { DoAlign(MdAlignOp.SameSize); }, "SameSize"));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(Tool("New form", "Add a form", DoNewForm, "NewForm"));
            previewButton.ImageKey = "Preview";
            previewButton.ToolTipText = "Show the windows as the script will (F9)";
            previewButton.Click += delegate { TogglePreview(); };
            toolbar.Items.Add(previewButton);

            StatusStrip status = new StatusStrip();
            status.BackColor = AppTheme.Gutter;
            status.ForeColor = AppTheme.Text;
            statusSelection.AutoSize = false;
            statusSelection.Width = 300;
            statusSelection.TextAlign = ContentAlignment.MiddleLeft;
            statusSnap.AutoSize = false;
            statusSnap.Width = 220;
            statusSnap.TextAlign = ContentAlignment.MiddleLeft;
            statusLogic.AutoSize = false;
            statusLogic.Width = 90;
            statusLogic.Text = "MENU 1.6";
            statusMessage.Spring = true;
            statusMessage.TextAlign = ContentAlignment.MiddleLeft;
            status.Items.Add(statusSelection);
            status.Items.Add(statusSnap);
            status.Items.Add(statusLogic);
            status.Items.Add(statusMessage);

            Controls.Add(root);
            Controls.Add(status);
            Controls.Add(toolbar);
            Controls.Add(menu);
        }

        private static ToolStripMenuItem Item(
            string caption, Keys shortcut, Action action, string icon = null)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(caption);
            item.ShortcutKeys = shortcut;
            item.Click += delegate { action(); };

            if (icon != null)
            {
                item.ImageKey = icon;
            }

            return item;
        }

        private static ToolStripButton Tool(
            string caption, string tip, Action action, string icon = null)
        {
            ToolStripButton button = new ToolStripButton(caption);
            button.ToolTipText = tip;
            button.DisplayStyle = icon == null
                ? ToolStripItemDisplayStyle.Text
                : ToolStripItemDisplayStyle.ImageAndText;
            button.TextImageRelation = TextImageRelation.ImageAboveText;

            if (icon != null)
            {
                button.ImageKey = icon;
            }

            button.Click += delegate { action(); };
            return button;
        }

        private void BuildLayout()
        {
            root.Dock = DockStyle.Fill;
            root.Orientation = Orientation.Horizontal;
            root.FixedPanel = FixedPanel.Panel2;
            root.SplitterWidth = 5;

            content.Dock = DockStyle.Fill;
            content.Orientation = Orientation.Vertical;
            content.FixedPanel = FixedPanel.Panel1;
            content.SplitterWidth = 5;

            rightSplit.Dock = DockStyle.Fill;
            rightSplit.Orientation = Orientation.Vertical;
            rightSplit.FixedPanel = FixedPanel.Panel2;
            rightSplit.SplitterWidth = 5;

            root.Panel1.Controls.Add(content);
            root.Panel2.Controls.Add(BuildBottom());
            content.Panel1.Controls.Add(BuildLeft());
            content.Panel2.Controls.Add(rightSplit);

            pages.Dock = DockStyle.Fill;
            pages.SelectedIndexChanged += PageChanged;
            rightSplit.Panel1.Controls.Add(pages);
            rightSplit.Panel2.Controls.Add(BuildInspector());
        }

        private Control BuildLeft()
        {
            Panel left = new Panel();
            left.Dock = DockStyle.Fill;
            left.BackColor = AppTheme.Background;
            left.Padding = new Padding(4);

            leftSplit.Dock = DockStyle.Fill;
            leftSplit.Orientation = Orientation.Horizontal;
            leftSplit.FixedPanel = FixedPanel.Panel1;
            leftSplit.SplitterWidth = 5;

            Panel paletteBox = new Panel();
            paletteBox.Dock = DockStyle.Fill;
            paletteBox.AutoScroll = true;
            paletteBox.BackColor = AppTheme.Background;

            Label heading = new Label();
            heading.Text = "Palette: click, then click the form";
            heading.Dock = DockStyle.Top;
            heading.Height = 20;
            heading.ForeColor = AppTheme.Text;

            palette.Dock = DockStyle.Top;
            palette.FlowDirection = FlowDirection.TopDown;
            palette.WrapContents = false;
            palette.AutoSize = true;
            palette.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            palette.BackColor = AppTheme.Background;
            palette.Margin = new Padding(0);

            Label structure = new Label();
            structure.Text = "Structure";
            structure.Dock = DockStyle.Top;
            structure.Height = 20;
            structure.ForeColor = AppTheme.Text;

            tree.Dock = DockStyle.Fill;
            tree.BackColor = AppTheme.Background;
            tree.ForeColor = AppTheme.Text;
            tree.HideSelection = false;
            tree.FullRowSelect = true;
            tree.AllowDrop = true;
            tree.Indent = 16;
            tree.AfterSelect += TreeSelected;
            tree.ItemDrag += TreeItemDrag;
            tree.DragOver += TreeDragOver;
            tree.DragDrop += TreeDragDrop;

            paletteBox.Controls.Add(palette);
            paletteBox.Controls.Add(heading);

            Panel treeBox = new Panel();
            treeBox.Dock = DockStyle.Fill;
            treeBox.BackColor = AppTheme.Background;
            treeBox.Controls.Add(tree);
            treeBox.Controls.Add(structure);

            leftSplit.Panel1.Controls.Add(paletteBox);
            leftSplit.Panel2.Controls.Add(treeBox);
            left.Controls.Add(leftSplit);

            return left;
        }

        private Control BuildInspector()
        {
            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.BackColor = AppTheme.Background;
            right.Padding = new Padding(4);

            Label heading = new Label();
            heading.Text = "Properties";
            heading.Dock = DockStyle.Top;
            heading.Height = 20;
            heading.ForeColor = AppTheme.Text;

            inspector.Dock = DockStyle.Fill;
            inspector.BeforeChange = BeforeChange;
            inspector.AfterChange = AfterChange;
            inspector.Message = ShowMessageText;

            right.Controls.Add(inspector);
            right.Controls.Add(heading);
            return right;
        }

        private Control BuildBottom()
        {
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Fill;
            bottom.BackColor = AppTheme.Background;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 28;
            header.BackColor = AppTheme.Gutter;

            Button apply = new Button();
            apply.Text = "Apply to canvas (Ctrl+Enter)";
            apply.Dock = DockStyle.Right;
            apply.Width = 190;
            apply.FlatStyle = FlatStyle.Flat;
            apply.BackColor = AppTheme.Gutter;
            apply.ForeColor = AppTheme.Text;
            apply.Click += delegate { DoApply(); };
            header.Controls.Add(apply);

            scriptHeader.Dock = DockStyle.Fill;
            scriptHeader.Text = "Script";
            scriptHeader.TextAlign = ContentAlignment.MiddleLeft;
            scriptHeader.Padding = new Padding(6, 0, 0, 0);
            scriptHeader.ForeColor = AppTheme.Text;
            header.Controls.Add(scriptHeader);

            bottomSplit.Dock = DockStyle.Fill;
            bottomSplit.Orientation = Orientation.Vertical;
            bottomSplit.FixedPanel = FixedPanel.Panel2;
            bottomSplit.SplitterWidth = 5;

            script.Dock = DockStyle.Fill;
            script.BackColor = AppTheme.Background;
            script.ForeColor = AppTheme.Text;
            script.Font = new Font("Consolas", 10f);
            script.WordWrap = false;
            script.AcceptsTab = true;
            script.DetectUrls = false;
            script.ScrollBars = RichTextBoxScrollBars.Both;
            script.HideSelection = false;
            script.TextChanged += ScriptChanged;
            highlightTimer.Interval = 150;
            highlightTimer.Tick += delegate
            {
                highlightTimer.Stop();
                HighlightScript();
            };

            messages.Dock = DockStyle.Fill;
            messages.BackColor = AppTheme.Background;
            messages.ForeColor = AppTheme.Text;
            messages.IntegralHeight = false;
            messages.DoubleClick += MessageDoubleClick;

            bottomSplit.Panel1.Controls.Add(script);
            bottomSplit.Panel2.Controls.Add(messages);

            bottom.Controls.Add(bottomSplit);
            bottom.Controls.Add(header);
            return bottom;
        }

        private void BuildPalette()
        {
            palette.Controls.Clear();
            paletteButtons.Clear();

            List<MdType> types = new List<MdType>();
            for (int i = 0; i < MdTypes.Rows.Length; i++)
            {
                if ((MdType)i == MdType.Form)
                {
                    continue;
                }

                types.Add((MdType)i);
            }

            types.Sort(delegate(MdType left, MdType right)
            {
                return string.Compare(
                    MdTypes.Row(left).Name, MdTypes.Row(right).Name,
                    StringComparison.OrdinalIgnoreCase);
            });

            for (int i = 0; i < types.Count; i++)
            {
                MdType type = types[i];
                MdTypeRow row = MdTypes.Row(type);

                Button button = new Button();
                button.Text = row.Name + (row.Reforged ? " (Reforged only)" : string.Empty);
                Image glyph = DesignerIcons.Glyph(row.Name);
                if (glyph != null)
                {
                    paletteGlyphs.Add(glyph);
                    button.Image = glyph;
                    button.ImageAlign = ContentAlignment.MiddleLeft;
                    button.TextImageRelation = TextImageRelation.ImageBeforeText;
                    button.TextAlign = ContentAlignment.MiddleLeft;
                }
                button.Tag = type;
                button.Width = 176;
                button.Height = 30;
                button.FlatStyle = FlatStyle.Flat;
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(6, 0, 0, 0);
                button.BackColor = AppTheme.Gutter;
                button.ForeColor = AppTheme.Text;
                button.Click += PaletteClick;
                palette.Controls.Add(button);
                paletteButtons.Add(button);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            try
            {
                root.SplitterDistance = Math.Max(200, root.Height - 240);
                content.SplitterDistance = 210;
                leftSplit.SplitterDistance = Math.Max(200, leftSplit.Height - 170);
                rightSplit.SplitterDistance = Math.Max(320, rightSplit.Width - 300);
                bottomSplit.SplitterDistance = Math.Max(300, bottomSplit.Width - 430);
            }
            catch (InvalidOperationException)
            {
                // A window too small for the distances gets the defaults.
            }

            BuildPalette();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SelectionChanged();
            ActiveView?.Focus();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!ConfirmDiscard())
            {
                e.Cancel = true;
                return;
            }

            preview?.Dispose();
            preview = null;
            SaveSettings();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            engine.Dispose();

            for (int i = 0; i < paletteGlyphs.Count; i++)
            {
                paletteGlyphs[i].Dispose();
            }

            paletteGlyphs.Clear();
            designerIcons.Dispose();
            highlightTimer.Dispose();
            scriptBold?.Dispose();
            scriptItalic?.Dispose();
            scriptBoldItalic?.Dispose();
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter) && script.Focused)
            {
                DoApply();
                return true;
            }

            if (keyData == Keys.F9)
            {
                TogglePreview();
                return true;
            }

            if (keyData == Keys.F1)
            {
                ShowHelp();
                return true;
            }

            if (keyData == Keys.Delete && ActiveView != null && ActiveView.Focused)
            {
                DoDelete();
                return true;
            }

            if (keyData == (Keys.Control | Keys.A) && ActiveView != null && ActiveView.Focused)
            {
                SelectAll();
                return true;
            }

            if (keyData == (Keys.Control | Keys.Z) && !script.Focused)
            {
                DoUndo(false);
                return true;
            }

            if (keyData == (Keys.Control | Keys.Y) && !script.Focused)
            {
                DoUndo(true);
                return true;
            }

            return base.ProcessCmdKey(ref message, keyData);
        }

        private MdCanvasView ActiveView
        {
            get
            {
                int index = pages.SelectedIndex;
                return index >= 0 && index < views.Count ? views[index] : null;
            }
        }

        /// <summary>
        /// Colours the script pane with the editor's own vocabulary (<see cref="EuoSyntax"/>):
        /// commands bold, built-ins and variables teal, comments grey italic, strings and numbers
        /// green, operators and brackets red.
        /// </summary>
        private void HighlightScript()
        {
            if (script.IsDisposed || script.TextLength == 0)
            {
                return;
            }

            if (scriptBold == null)
            {
                scriptBold = new Font(script.Font, FontStyle.Bold);
                scriptItalic = new Font(script.Font, FontStyle.Italic);
                scriptBoldItalic = new Font(script.Font, FontStyle.Bold | FontStyle.Italic);
            }

            int start = script.SelectionStart;
            int length = script.SelectionLength;

            script.SuspendLayout();

            try
            {
                script.SelectAll();
                script.SelectionColor = AppTheme.Text;
                script.SelectionFont = script.Font;

                string[] lines = script.Lines;
                int offset = 0;

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];

                    if (line.Length > 0)
                    {
                        EuoSyntax.Tokenize(line, syntaxTokens);

                        for (int t = 0; t < syntaxTokens.Count; t++)
                        {
                            EuoToken token = syntaxTokens[t];
                            script.Select(offset + token.Start, token.Length);
                            script.SelectionColor = SyntaxColour(token.Kind);
                            script.SelectionFont = SyntaxFont(token.Kind);
                        }
                    }

                    offset += line.Length + 1;
                }
            }
            finally
            {
                script.Select(Math.Min(start, script.TextLength), length);
                script.ResumeLayout();
            }
        }

        private Font SyntaxFont(EuoTokenKind kind)
        {
            switch (kind)
            {
                case EuoTokenKind.Command:
                case EuoTokenKind.Bracket:
                    return scriptBold;

                case EuoTokenKind.Comment:
                    return scriptItalic;

                default:
                    return script.Font;
            }
        }

        private static Color SyntaxColour(EuoTokenKind kind)
        {
            switch (kind)
            {
                case EuoTokenKind.Command:
                    return Color.Black;

                case EuoTokenKind.SystemVariable:
                case EuoTokenKind.UserVariable:
                case EuoTokenKind.PersistentVariable:
                case EuoTokenKind.Namespace:
                    return Color.FromArgb(0, 128, 192);

                case EuoTokenKind.Comment:
                    return Color.FromArgb(128, 128, 128);

                case EuoTokenKind.String:
                case EuoTokenKind.Number:
                case EuoTokenKind.Hex:
                    return Color.FromArgb(0, 213, 0);

                case EuoTokenKind.Operator:
                case EuoTokenKind.Bracket:
                    return Color.Red;

                default:
                    return AppTheme.Text;
            }
        }

        private void UpdateTitle()
        {
            string name = fileName.Length == 0 ? "Untitled" : Path.GetFileName(fileName);

            if (modified)
            {
                name += " *";
            }

            Text = name + " - NeoEzUO Menu Designer " + MdTypes.ReforgedVersion;
        }

        private void UpdateStatus()
        {
            if (selection.Count == 0)
            {
                statusSelection.Text = string.Empty;
            }
            else
            {
                MdComponent first = selection[0];
                statusSelection.Text = first.Name + "  " + first.Left + ", " + first.Top
                    + "  " + first.Width + " x " + first.Height
                    + (selection.Count > 1 ? "  (+" + (selection.Count - 1) + ")" : string.Empty);
            }

            string snapText = "Snap:";
            if (snap.ToGrid)
            {
                snapText += " grid " + snap.Grid;
            }

            if (snap.ToEdges)
            {
                snapText += " edges";
            }

            if (!snap.ToGrid && !snap.ToEdges)
            {
                snapText += " off";
            }

            statusSnap.Text = snapText + "  (Alt: off)";
            statusMessage.Text = preview != null
                ? "Preview: #MenuButton = " + preview.MenuButton
                : statusMessage.Text;
        }

        private void ShowMessageText(string text)
        {
            statusMessage.Text = text;
            System.Media.SystemSounds.Beep.Play();
        }

        private void RefreshViews()
        {
            for (int i = 0; i < views.Count; i++)
            {
                views[i].Snap = snap;
                views[i].ShowGrid = showGrid;
                views[i].Host();
            }

            UpdateStatus();
        }

        private void LoadSettings()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey)
                ?? Registry.CurrentUser.OpenSubKey(LegacySettingsKey))
            {
                if (key == null)
                {
                    return;
                }

                if (key.GetValue("Grid") is int grid)
                {
                    snap.Grid = Math.Max(4, Math.Min(64, grid));
                }

                if (key.GetValue("SnapToGrid") is int toGrid)
                {
                    snap.ToGrid = toGrid != 0;
                }

                if (key.GetValue("SnapToEdges") is int toEdges)
                {
                    snap.ToEdges = toEdges != 0;
                }

                if (key.GetValue("ShowGrid") is int gridOn)
                {
                    showGrid = gridOn != 0;
                }
            }

            gridItem.Checked = showGrid;
            snapGridItem.Checked = snap.ToGrid;
            snapEdgeItem.Checked = snap.ToEdges;
        }

        private void SaveSettings()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key == null)
                    {
                        return;
                    }

                    key.SetValue("Grid", snap.Grid, RegistryValueKind.DWord);
                    key.SetValue("SnapToGrid", snap.ToGrid ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("SnapToEdges", snap.ToEdges ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowGrid", showGrid ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception)
            {
                // The designer works without its remembered settings.
            }
        }

        private void ShowHelp()
        {
            string path = Path.Combine(
                AppContext.BaseDirectory, "docs", "menu-designer.md");

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = File.Exists(path)
                        ? path
                        : "https://github.com/UltimaTools/EasyUO/blob/main/docs/menu-designer.md",
                    UseShellExecute = true,
                });
            }
            catch (Exception)
            {
                MessageBox.Show(
                    this,
                    "Could not open the MENU Designer guide.",
                    "NeoEzUO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void ShowAbout()
        {
            MessageBox.Show(
                this,
                "NeoEzUO Menu Designer " + MdTypes.ReforgedVersion + "\r\n\r\n"
                + "Lays out EasyUO MENU windows for the EasyUO 1.6 MENU logic and reads them"
                + " back from scripts.\r\n\r\n"
                + "Based on EasyUO by Cheffe (2000-2015). This is an independent project and"
                + " is not endorsed by the original author.\r\n\r\n"
                + "With thanks to Cheffe and the EasyUO community, the EasyUO Reforged Pascal"
                + " contributors, ClassicUO (pathfinder rules), and Roland Hahn / Lazarus"
                + " (general-purpose icons, CC0).\r\n\r\n"
                + "https://github.com/UltimaTools/EasyUO",
                "About NeoEzUO",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }
}
