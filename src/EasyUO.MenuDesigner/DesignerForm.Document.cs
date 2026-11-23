// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using EasyUO.Common.UI;
using EasyUO.Menu.Design;

namespace EasyUO.MenuDesigner
{
    public sealed partial class DesignerForm
    {
        ////////////////////////////////////////////////////////////////////////////////
        // The model, the tabs and the tree.

        /// <summary>A whole new model: Undo, Open, Paste, Apply.</summary>
        private void SetDocument(MdDocument next)
        {
            DonePlacing();
            List<string> names = new List<string>();

            for (int i = 0; i < selection.Count; i++)
            {
                names.Add(selection[i].Name);
            }

            int page = pages.SelectedIndex;

            FreeViews(true);
            engine.Reset(next);
            document = next;
            RebuildTabs();

            selection.Clear();

            for (int i = 0; i < names.Count; i++)
            {
                MdComponent found = document.FindName(names[i]);
                if (found != null)
                {
                    selection.Add(found);
                }
            }

            if (selection.Count == 0)
            {
                if (page >= 0 && page < document.FormCount)
                {
                    selection.Add(document.Form(page));
                }
                else
                {
                    selection.Add(document.Form0);
                }
            }

            if (page >= 0 && page < pages.TabCount)
            {
                updating = true;
                pages.SelectedIndex = page;
                updating = false;
            }

            WriteScript();
            BuildTree();
            SelectionChanged();
            UpdateTitle();
        }

        /// <summary>
        /// The tabs go. A Surface the engine still has is detached (the next view hosts it);
        /// one whose form is gone, or every one when <paramref name="disposeAll"/> says the
        /// engine itself is about to be reset, is disposed with the view.
        /// </summary>
        private void FreeViews(bool disposeAll = false)
        {
            updating = true;

            try
            {
                for (int i = 0; i < views.Count; i++)
                {
                    MdComponent form = views[i].FormComponent;
                    bool dead = disposeAll
                        || !document.AllComponents().Contains(form)
                        || engine.FormWindow(form) == null;

                    views[i].ReleaseSurface(dead);
                }

                while (pages.TabPages.Count > 0)
                {
                    TabPage page = pages.TabPages[0];
                    pages.TabPages.Remove(page);
                    page.Dispose();
                }

                views.Clear();
            }
            finally
            {
                updating = false;
            }
        }

        /// <summary>A tab and a view per form, in the document's order.</summary>
        private void RebuildTabs()
        {
            int keep = pages.SelectedIndex;
            updating = true;

            try
            {
                FreeViews();
                updating = true;

                for (int i = 0; i < document.FormCount; i++)
                {
                    MdComponent form = document.Form(i);

                    TabPage page = new TabPage(form.Name);
                    page.Tag = form;
                    page.BackColor = AppTheme.Workspace;
                    page.UseVisualStyleBackColor = false;
                    page.Padding = new Padding(0);

                    Panel box = new Panel();
                    box.Dock = DockStyle.Fill;
                    box.AutoScroll = true;
                    box.BackColor = AppTheme.Workspace;

                    MdCanvasView view = new MdCanvasView(document, engine, form, selection);
                    view.Left = 16;
                    view.Top = 16;
                    view.Snap = snap;
                    view.ShowGrid = showGrid;
                    view.BeforeChange = BeforeChange;
                    view.AfterChange = AfterChange;
                    view.SelectChanged = SelectionChanged;
                    view.Placed = DonePlacing;

                    box.Controls.Add(view);
                    page.Controls.Add(box);
                    pages.TabPages.Add(page);
                    views.Add(view);
                    view.Host();
                }

                if (keep >= 0 && keep < pages.TabCount)
                {
                    pages.SelectedIndex = keep;
                }
                else if (pages.TabCount > 0)
                {
                    pages.SelectedIndex = 0;
                }
            }
            finally
            {
                updating = false;
            }
        }

        private MdCanvasView ViewOf(MdComponent form)
        {
            for (int i = 0; i < views.Count; i++)
            {
                if (views[i].FormComponent == form)
                {
                    return views[i];
                }
            }

            return null;
        }

        private void PageChanged(object sender, EventArgs e)
        {
            if (updating)
            {
                return;
            }

            MdCanvasView view = ActiveView;
            if (view == null)
            {
                return;
            }

            selection.Clear();
            selection.Add(view.FormComponent);
            DonePlacing();
            SelectionChanged();
        }

        private void BuildTree()
        {
            updating = true;
            tree.BeginUpdate();

            try
            {
                tree.Nodes.Clear();

                for (int i = 0; i < document.FormCount; i++)
                {
                    AddNode(null, document.Form(i));
                }

                tree.ExpandAll();
            }
            finally
            {
                tree.EndUpdate();
                updating = false;
            }

            if (selection.Count > 0)
            {
                SelectTreeNode(selection[0]);
            }
        }

        private void AddNode(TreeNode parent, MdComponent component)
        {
            string text = component.Name + "  (" + component.Row.Name + ")";

            if (!component.Visible)
            {
                text += "  hidden";
            }

            TreeNode node = new TreeNode(text);
            node.Tag = component;
            node.ForeColor = component.Visible ? AppTheme.Text : AppTheme.PanelOutline;

            if (parent == null)
            {
                tree.Nodes.Add(node);
            }
            else
            {
                parent.Nodes.Add(node);
            }

            for (int i = 0; i < component.ChildCount; i++)
            {
                AddNode(node, component.Child(i));
            }
        }

        private void SelectTreeNode(MdComponent component)
        {
            TreeNode node = FindNode(tree.Nodes, component);
            if (node == null || tree.SelectedNode == node)
            {
                return;
            }

            updating = true;
            tree.SelectedNode = node;
            node.EnsureVisible();
            updating = false;
        }

        private static TreeNode FindNode(TreeNodeCollection nodes, MdComponent component)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Tag == component)
                {
                    return nodes[i];
                }

                TreeNode deeper = FindNode(nodes[i].Nodes, component);
                if (deeper != null)
                {
                    return deeper;
                }
            }

            return null;
        }

        private void TreeSelected(object sender, TreeViewEventArgs e)
        {
            if (updating || e.Node == null || !(e.Node.Tag is MdComponent component))
            {
                return;
            }

            if (selection.Count == 1 && selection[0] == component)
            {
                return;
            }

            selection.Clear();
            selection.Add(component);

            for (int i = 0; i < document.FormCount; i++)
            {
                if (document.Form(i) == component.FormOf)
                {
                    updating = true;
                    pages.SelectedIndex = i;
                    updating = false;
                    break;
                }
            }

            DonePlacing();
            SelectionChanged();
        }

        private void TreeItemDrag(object sender, ItemDragEventArgs e)
        {
            if (e.Item is TreeNode node)
            {
                tree.DoDragDrop(node, DragDropEffects.Move);
            }
        }

        private void TreeDragOver(object sender, DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;

            if (!(e.Data.GetData(typeof(TreeNode)) is TreeNode source)
                || !(source.Tag is MdComponent dragged))
            {
                return;
            }

            Point point = tree.PointToClient(new Point(e.X, e.Y));
            TreeNode target = tree.GetNodeAt(point);

            if (target == null || !(target.Tag is MdComponent box))
            {
                return;
            }

            if (box.IsContainer && document.CanMoveTo(dragged, box))
            {
                e.Effect = DragDropEffects.Move;
            }
            else if (box.Parent != null && document.CanMoveTo(dragged, box.Parent))
            {
                e.Effect = DragDropEffects.Move;
            }
        }

        /// <summary>Dropped on a form or a panel: into it, on top. On a component: just under it.</summary>
        private void TreeDragDrop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(typeof(TreeNode)) is TreeNode source)
                || !(source.Tag is MdComponent dragged))
            {
                return;
            }

            Point point = tree.PointToClient(new Point(e.X, e.Y));
            TreeNode target = tree.GetNodeAt(point);

            if (target == null || !(target.Tag is MdComponent box)
                || dragged == box || dragged.IsForm)
            {
                return;
            }

            BeforeChange();

            if (box.IsContainer)
            {
                document.MoveTo(dragged, box);
            }
            else
            {
                document.MoveTo(
                    dragged, box.Parent, box.Parent.Children.IndexOf(box));
            }

            selection.Clear();
            selection.Add(dragged);
            AfterChange(null);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The model changes only between these two. BeforeChange keeps the state for Undo.

        private void BeforeChange()
        {
            undoStack.Add(document.Clone());

            while (undoStack.Count > MaxUndo)
            {
                undoStack.RemoveAt(0);
            }

            redoStack.Clear();
        }

        /// <summary>
        /// New design, Open and Paste script start a design of their own: Undo going back into
        /// the one before would bring that back under the new one's file name, for Save to write
        /// over it. (Apply is an edit of the design on show, and stays undoable.)
        /// </summary>
        private void ClearHistory()
        {
            undoStack.Clear();
            redoStack.Clear();
        }

        /// <summary>F built again (null: every form, and the tabs, after a change between forms).</summary>
        private void AfterChange(MdComponent form)
        {
            DonePlacing();
            modified = true;
            showsSource = false;
            loadReport.Clear();

            if (form == null || pages.TabCount != document.FormCount)
            {
                engine.RebuildAll();
                RebuildTabs();
            }
            else
            {
                engine.Rebuild(form);
                MdCanvasView view = ViewOf(form);

                if (view != null)
                {
                    view.Host();
                    int index = views.IndexOf(view);

                    if (index >= 0 && index < pages.TabCount)
                    {
                        pages.TabPages[index].Text = form.Name;
                    }
                }
            }

            WriteScript();
            BuildTree();
            SelectionChanged();
            UpdateTitle();
        }

        private void DoUndo(bool redo)
        {
            List<MdDocument> from = redo ? redoStack : undoStack;
            List<MdDocument> into = redo ? undoStack : redoStack;

            if (from.Count == 0)
            {
                return;
            }

            MdDocument previous = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            into.Add(document.Clone());
            showsSource = false;
            loadReport.Clear();
            SetDocument(previous);
            modified = true;
            UpdateTitle();
        }

        private void SelectionChanged()
        {
            MdComponent current = selection.Count > 0
                ? selection[0]
                : ActiveView != null ? ActiveView.FormComponent : document.Form0;

            inspector.Warnings.Clear();
            inspector.Warnings.AddRange(engine.Warnings);
            inspector.ShowComponent(document, current);

            for (int i = 0; i < views.Count; i++)
            {
                views[i].UpdateMarks();
            }

            SelectTreeNode(current);
            UpdateStatus();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The script pane and the messages.

        /// <summary>The script pane: the file the design saves as.</summary>
        private void WriteScript()
        {
            if (showsSource)
            {
                return;
            }

            MdGenerator generator = new MdGenerator();
            List<string> lines = new List<string>();
            generator.FileLines(document, lines);

            engine.Warnings.Clear();
            engine.Warnings.AddRange(generator.Warnings);

            updating = true;

            try
            {
                int start = script.SelectionStart;
                script.Text = string.Join("\r\n", lines);
                script.SelectionStart = Math.Min(start, script.TextLength);
                script.SelectionLength = 0;
            }
            finally
            {
                updating = false;
            }

            scriptHeader.Text = "Script (what Save writes)";
            ShowWarnings();
        }

        private void ScriptChanged(object sender, EventArgs e)
        {
            if (updating)
            {
                return;
            }

            scriptHeader.Text = "Script, edited: Apply to rebuild the canvas from it";
        }

        private void ShowWarnings()
        {
            messages.BeginUpdate();
            messageLines.Clear();

            try
            {
                messages.Items.Clear();

                for (int i = 0; i < loadReport.Count; i++)
                {
                    messages.Items.Add(loadReport[i].ToString());
                    messageLines.Add(loadReport[i].LineNo);
                }

                for (int i = 0; i < engine.Warnings.Count; i++)
                {
                    messages.Items.Add(engine.Warnings[i].ToString());
                    messageLines.Add(0);
                }

                if (messages.Items.Count == 0)
                {
                    messages.Items.Add("No warnings.");
                    messageLines.Add(0);
                }
            }
            finally
            {
                messages.EndUpdate();
            }
        }

        private void MessageDoubleClick(object sender, EventArgs e)
        {
            if (messages.SelectedIndex < 0 || messages.SelectedIndex >= messageLines.Count)
            {
                return;
            }

            int line = messageLines[messages.SelectedIndex];

            if (line <= 0 || !showsSource)
            {
                return;
            }

            int offset = 0;
            string[] lines = script.Lines;

            for (int i = 0; i < line - 1 && i < lines.Length; i++)
            {
                offset += lines[i].Length + 1;
            }

            script.SelectionStart = Math.Min(offset, script.TextLength);
            script.SelectionLength = 0;
            script.ScrollToCaret();
            script.Focus();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Loading and saving.

        /// <summary>Lines (or the file when the text is null) read into a new model, with the report.</summary>
        private void LoadText(IReadOnlyList<string> lines, string fromFile)
        {
            MdDocument next = new MdDocument();
            MdImporter importer = new MdImporter();

            try
            {
                importer.Import(lines, next);
            }
            finally
            {
                importer.Dispose();
            }

            loadReport.Clear();
            loadReport.AddRange(importer.Report);
            dropped = 0;

            for (int i = 0; i < loadReport.Count; i++)
            {
                if (loadReport[i].LineNo > 0)
                {
                    dropped++;
                }
            }

            foreign.Clear();

            if (fromFile.Length > 0)
            {
                foreach (MdForeignLine line in MdFile.ForeignLines(lines, next))
                {
                    foreign.Add(line.ToString());
                }
            }

            SetDocument(next);

            // With a report, the pane keeps the text as read so its line numbers can be found.
            showsSource = loadReport.Count > 0;

            if (showsSource)
            {
                updating = true;

                try
                {
                    script.Text = string.Join("\r\n", lines);
                    script.SelectionStart = 0;
                }
                finally
                {
                    updating = false;
                }

                scriptHeader.Text =
                    "Script as read: the next change rewrites it in the designer's layout";
            }

            ShowWarnings();
        }

        private bool ConfirmDiscard()
        {
            if (!modified)
            {
                return true;
            }

            string name = fileName.Length == 0 ? "Untitled" : Path.GetFileName(fileName);
            DialogResult answer = MessageBox.Show(
                this,
                "Save the changes to " + name + "?",
                "MENU Designer",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (answer == DialogResult.Yes)
            {
                return DoSave(false);
            }

            return answer == DialogResult.No;
        }

        private void DoNew()
        {
            if (!ConfirmDiscard())
            {
                return;
            }

            fileName = string.Empty;
            foreign.Clear();
            dropped = 0;
            loadReport.Clear();
            showsSource = false;
            SetDocument(new MdDocument());
            ClearHistory();
            modified = false;
            UpdateTitle();
        }

        private void DoOpen()
        {
            if (!ConfirmDiscard())
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "Scripts (*.euo; *.txt)|*.euo;*.txt|All files (*.*)|*.*";
                dialog.Title = "Open a script with MENU windows";

                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    OpenPath(dialog.FileName, false);
                }
            }
        }

        private void OpenPath(string path, bool confirm)
        {
            if (confirm && !ConfirmDiscard())
            {
                return;
            }

            List<string> lines = new List<string>();

            try
            {
                MdFile.LoadScript(path, lines);
            }
            catch (IOException error)
            {
                ShowMessageText(error.Message);
                return;
            }

            fileName = path;
            LoadText(lines, path);
            ClearHistory();
            modified = false;
            UpdateTitle();
        }

        /// <summary>Saving over a loaded file that held more than the designer reads asks first.</summary>
        private bool DoSave(bool askName)
        {
            if (askName || fileName.Length == 0)
            {
                using (SaveFileDialog dialog = new SaveFileDialog())
                {
                    dialog.Filter = "EasyUO scripts (*.euo)|*.euo|All files (*.*)|*.*";
                    dialog.DefaultExt = "euo";
                    dialog.OverwritePrompt = true;

                    if (dialog.ShowDialog(this) != DialogResult.OK)
                    {
                        return false;
                    }

                    if (!string.Equals(
                        Path.GetFullPath(dialog.FileName),
                        Path.GetFullPath(fileName.Length == 0 ? "." : fileName),
                        StringComparison.OrdinalIgnoreCase))
                    {
                        foreign.Clear();
                        dropped = 0;
                    }

                    fileName = dialog.FileName;
                }
            }

            if (foreign.Count > 0 || dropped > 0)
            {
                StringBuilder text = new StringBuilder();
                text.Append("Saving over ").Append(Path.GetFileName(fileName))
                    .Append(" replaces it with the MENU windows only.");

                if (foreign.Count > 0)
                {
                    text.Append("\r\n\r\n").Append(foreign.Count)
                        .Append(" lines that are not MENU lines would be lost:");

                    for (int i = 0; i < Math.Min(5, foreign.Count); i++)
                    {
                        text.Append("\r\n  ").Append(foreign[i]);
                    }

                    if (foreign.Count > 5)
                    {
                        text.Append("\r\n  ...");
                    }
                }

                if (dropped > 0)
                {
                    text.Append("\r\n\r\n").Append(dropped)
                        .Append(" MENU lines the designer could not read would be lost too")
                        .Append(" (see Messages).");
                }

                DialogResult answer = MessageBox.Show(
                    this, text.ToString(), "Save over the file?",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);

                if (answer == DialogResult.Cancel)
                {
                    return false;
                }

                if (answer == DialogResult.No)
                {
                    return DoSave(true);
                }
            }

            MdGenerator generator = new MdGenerator();
            List<string> lines = new List<string>();
            generator.FileLines(document, lines);

            try
            {
                MdFile.SaveScript(fileName, lines);
            }
            catch (IOException error)
            {
                ShowMessageText(error.Message);
                return false;
            }

            foreign.Clear();
            dropped = 0;
            modified = false;
            UpdateTitle();
            ShowMessageText("Saved " + fileName);
            return true;
        }

        private void DoPaste()
        {
            if (!Clipboard.ContainsText())
            {
                ShowMessageText("The clipboard has no text.");
                return;
            }

            if (!ConfirmDiscard())
            {
                return;
            }

            List<string> lines = new List<string>(
                Clipboard.GetText().Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));

            fileName = string.Empty;
            foreign.Clear();
            dropped = 0;
            LoadText(lines, string.Empty);
            ClearHistory();
            modified = true;
            UpdateTitle();
        }

        /// <summary>The script pane, edited by hand, read back into the canvas.</summary>
        private void DoApply()
        {
            List<string> lines = new List<string>();
            lines.AddRange(script.Lines);
            BeforeChange();
            LoadText(lines, string.Empty);
            modified = true;
            UpdateTitle();
        }
    }
}
