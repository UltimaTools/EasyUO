// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;
using EasyUO.Menu.Design;
using EasyUO.Parser.Menu;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// The MENU Designer's property inspector (a port of the Pascal <c>mdinspector.pas</c>;
    /// docs/menu-designer.md, section 9). The rows of a component come from the tables: its 1.6
    /// properties from <see cref="Menu16"/>'s own table, the values only creating lines carry
    /// from its row in <see cref="MdTypes"/>. A value is shown and read the way the script writes
    /// it: colours by name or number, booleans yes/no. The rows are in alphabetical order of
    /// their captions.
    ///
    /// A value goes to the model on Enter, on a choice from a pick list, when an editor loses
    /// the focus, and before the inspector shows another component. A change is queued out of
    /// the editor's own event, as the Pascal queued it out of the grid's: applying it rebuilds
    /// the rows, which the editor must not see from inside its own event.
    /// </summary>
    public sealed class MdInspectorPanel : Panel
    {
        private enum EditorKind
        {
            Text,
            Pick,
            Ellipsis,
            ReadOnly,
        }

        private sealed class Row
        {
            public string Key;
            public string Caption;
            public string Value;
            public EditorKind Kind;
            public string[] Picks;
            public Control Editor;
            public Label CaptionLabel;
        }

        private static readonly string[] YesNo = { "yes", "no" };
        private static readonly string[] AlignNames = { "left", "right", "centre" };
        private static readonly string[] SideNames = { "right", "left" };

        private static readonly string[] ShapeNames =
        {
            "0 rectangle", "1 circle", "2 ellipse", "3 rectangle", "4 rectangle",
            "5 square", "6 nothing",
        };

        private readonly List<Row> rows = new List<Row>();
        private MdDocument document;
        private MdComponent component;
        private bool loading;
        private bool committing;
        private bool pendingRefresh;

        public MdInspectorPanel()
        {
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            AutoScroll = true;
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action BeforeChange { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action<MdComponent> AfterChange { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action<string> Message { get; set; }

        /// <summary>The generator's warnings, to tint the rows they are about.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<MdWarning> Warnings { get; } = new List<MdWarning>();

        /// <summary>Shows <paramref name="show"/>; what was typed for the last one still goes in.</summary>
        public void ShowComponent(MdDocument doc, MdComponent show)
        {
            if (committing)
            {
                document = doc;
                component = show;
                pendingRefresh = true;
                return;
            }

            CommitNow();
            document = doc;
            component = show;
            Refresh();
        }

        /// <summary>Rebuilds the rows from the model.</summary>
        public new void Refresh()
        {
            loading = true;

            try
            {
                SuspendLayout();

                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i].Editor != null)
                    {
                        Controls.Remove(rows[i].Editor);
                        rows[i].Editor.Dispose();
                    }

                    if (rows[i].CaptionLabel != null)
                    {
                        Controls.Remove(rows[i].CaptionLabel);
                        rows[i].CaptionLabel.Dispose();
                    }
                }

                rows.Clear();

                if (component != null && document != null)
                {
                    BuildRows();
                }

                LayoutRows();
                ResumeLayout(true);
            }
            finally
            {
                loading = false;
            }

            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (!loading)
            {
                LayoutRows();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Rows.

        private void BuildRows()
        {
            MdComponent c = component;
            MdTypeRow row = c.Row;

            Add("name", "Name", c.Name, EditorKind.Text);
            Add(
                "type", "Type", row.Name + (row.Reforged ? " (Reforged only)" : string.Empty),
                EditorKind.ReadOnly);

            if (c.IsForm)
            {
                Add("text", "Title", c.Text, EditorKind.Text);
                Add("left", "Left (screen)", Number(c.Left), EditorKind.Text);
                Add("top", "Top (screen)", Number(c.Top), EditorKind.Text);
                Add("width", "Width (inside)", Number(c.Width), EditorKind.Text);
                Add("height", "Height (inside)", Number(c.Height), EditorKind.Text);
                Add("color", "Colour", MdProperties.ColorText(c.Color), EditorKind.Ellipsis);
                Add("visible", "Shown", MdProperties.YesNo(c.Visible), EditorKind.Pick, YesNo);
                Add("enabled", "Enabled", MdProperties.YesNo(c.Enabled), EditorKind.Pick, YesNo);
                Add("tooltip", "Tooltip", c.Tooltip, EditorKind.Text);

                if (c.IsForm0)
                {
                    Add(
                        "transparency", "Transparency",
                        c.Transparency < 0 ? "none" : Number(c.Transparency),
                        EditorKind.Pick, new[] { "none", "0", "25", "50", "75", "100" });
                }

                SortRows();
                return;
            }

            Add("left", "Left", Number(c.Left), EditorKind.Text);
            Add("top", "Top", Number(c.Top), EditorKind.Text);

            if (row.W == MdSize.Auto)
            {
                Add(
                    "fixedw", "Width fixed", MdProperties.YesNo(c.FixedW),
                    EditorKind.Pick, YesNo);
            }

            Add(
                "width", "Width", Number(c.Width),
                row.W == MdSize.Fit ? EditorKind.ReadOnly : EditorKind.Text);

            if (row.H == MdSize.Auto)
            {
                Add(
                    "fixedh", "Height fixed", MdProperties.YesNo(c.FixedH),
                    EditorKind.Pick, YesNo);
            }

            Add(
                "height", "Height", Number(c.Height),
                row.H == MdSize.Fit ? EditorKind.ReadOnly : EditorKind.Text);

            if (MdTypes.TypeHasProp(c.TypeId, "text"))
            {
                Add(
                    "text", "Text",
                    row.DollarBreak ? MdProperties.ShownText(c.Text) : c.Text,
                    row.DollarBreak ? EditorKind.Ellipsis : EditorKind.Text);
            }

            switch (row.Align)
            {
                case MdAlign.Text:
                    Add(
                        "alignment", "Alignment",
                        AlignNames[Math.Max(0, Math.Min(2, c.Alignment))],
                        EditorKind.Pick, AlignNames);
                    break;

                case MdAlign.Check:
                    Add(
                        "alignment", "Text side",
                        c.Alignment == 1 ? "left" : "right",
                        EditorKind.Pick, SideNames);
                    break;
            }

            if (MdTypes.TypeHasProp(c.TypeId, "checked"))
            {
                Add(
                    "checked", "Checked", MdProperties.YesNo(c.Checked),
                    EditorKind.Pick, YesNo);
            }

            if (MdTypes.TypeHasProp(c.TypeId, "color"))
            {
                Add("color", "Colour", MdProperties.ColorText(c.Color), EditorKind.Ellipsis);
            }

            if (MdTypes.TypeHasProp(c.TypeId, "fontname"))
            {
                Add("fontname", "Font", c.FontName, EditorKind.Pick, ScreenFonts());
                Add("fontsize", "Font size", Number(c.FontSize), EditorKind.Text);
                Add(
                    "fontstyle", "Font style", MdProperties.StyleText(c.FontStyle),
                    EditorKind.Ellipsis);
                Add(
                    "fontcolor", "Font colour", MdProperties.ColorText(c.FontColor),
                    EditorKind.Ellipsis);
            }

            if (row.Items)
            {
                Add(
                    "items", "Items", c.Items.Count + " item(s)", EditorKind.Ellipsis);
                Add("selected", "Selected", Number(c.Selected), EditorKind.Text);
            }

            if (c.TypeId == MdType.Shape)
            {
                Add(
                    "shapestyle", "Shape",
                    ShapeNames[Math.Max(0, Math.Min(6, c.ShapeStyle))],
                    EditorKind.Pick, ShapeNames);
                Add("lineon", "Line", MdProperties.YesNo(c.LineOn), EditorKind.Pick, YesNo);
                Add("linewidth", "Line width", Number(c.LineWidth), EditorKind.Text);
                Add(
                    "linecolor", "Line colour", MdProperties.ColorText(c.LineColor),
                    EditorKind.Ellipsis);
                Add("fillon", "Fill", MdProperties.YesNo(c.FillOn), EditorKind.Pick, YesNo);
                Add(
                    "fillcolor", "Fill colour", MdProperties.ColorText(c.FillColor),
                    EditorKind.Ellipsis);
            }

            if (row.Drawing || c.TypeId == MdType.Shape)
            {
                Add("stretch", "Stretched", MdProperties.YesNo(c.Stretch), EditorKind.Pick, YesNo);

                if (c.Stretch)
                {
                    Add("bitmapw", "Picture width", Number(c.BitmapW), EditorKind.Text);
                    Add("bitmaph", "Picture height", Number(c.BitmapH), EditorKind.Text);
                }
            }

            if (row.Drawing)
            {
                Add(
                    "drawing", "Drawing", c.Ops.Count + " operations", EditorKind.Ellipsis);
            }

            if (MdTypes.TypeHasProp(c.TypeId, "tooltip"))
            {
                Add("tooltip", "Tooltip", c.Tooltip, EditorKind.Text);
            }

            if (MdTypes.TypeHasProp(c.TypeId, "enabled"))
            {
                Add("enabled", "Enabled", MdProperties.YesNo(c.Enabled), EditorKind.Pick, YesNo);
            }

            if (MdTypes.TypeHasProp(c.TypeId, "visible"))
            {
                Add("visible", "Visible", MdProperties.YesNo(c.Visible), EditorKind.Pick, YesNo);
            }

            if (MdTypes.TypeHasProp(c.TypeId, "parent"))
            {
                List<string> containers = Containers();
                Add("parent", "Parent", c.Parent.Name, EditorKind.Pick, containers.ToArray());
            }

            SortRows();
        }

        private void Add(
            string key, string caption, string value, EditorKind kind, string[] picks = null)
        {
            rows.Add(new Row
            {
                Key = key,
                Caption = caption,
                Value = value ?? string.Empty,
                Kind = kind,
                Picks = picks,
            });
        }

        private void SortRows()
        {
            rows.Sort(delegate(Row left, Row right)
            {
                return string.Compare(
                    left.Caption, right.Caption, StringComparison.OrdinalIgnoreCase);
            });
        }

        private List<string> Containers()
        {
            List<string> result = new List<string>();

            foreach (MdComponent candidate in document.AllComponents())
            {
                if (!candidate.IsContainer || candidate == component)
                {
                    continue;
                }

                bool inside = false;
                for (MdComponent up = candidate; up != null; up = up.Parent)
                {
                    if (up == component)
                    {
                        inside = true;
                    }
                }

                if (!inside)
                {
                    result.Add(candidate.Name);
                }
            }

            return result;
        }

        private static string[] ScreenFonts()
        {
            FontFamily[] families = FontFamily.Families;
            string[] names = new string[families.Length];

            for (int i = 0; i < families.Length; i++)
            {
                names[i] = families[i].Name;
            }

            return names;
        }

        private static string Number(int value)
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Editors.

        private void LayoutRows()
        {
            int y = 4;
            int width = Math.Max(160, ClientSize.Width - 8);

            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];

                if (row.Editor == null)
                {
                    row.Editor = BuildEditor(row);
                }

                row.Editor.SetBounds(118, y + 1, Math.Max(40, width - 122), 23);
                row.Editor.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                y += 27;
            }

            AutoScrollMinSize = new Size(0, y + 4);
        }

        private Control BuildEditor(Row row)
        {
            Control editor;
            bool warning = HasWarning(row.Key);

            switch (row.Kind)
            {
                case EditorKind.Pick:
                    ComboBox combo = new ComboBox();
                    combo.DropDownStyle = ComboBoxStyle.DropDownList;
                    combo.BackColor = warning ? AppTheme.Warning : AppTheme.Background;
                    combo.ForeColor = AppTheme.Text;
                    combo.Items.AddRange(row.Picks ?? new object[0]);
                    combo.SelectedItem = row.Value;

                    if (combo.SelectedIndex < 0)
                    {
                        combo.Items.Add(row.Value);
                        combo.SelectedItem = row.Value;
                    }

                    combo.SelectionChangeCommitted += delegate { QueueCommit(); };
                    combo.Leave += delegate { QueueCommit(); };
                    editor = combo;
                    break;

                case EditorKind.ReadOnly:
                    TextBox readOnly = new TextBox();
                    readOnly.ReadOnly = true;
                    readOnly.BackColor = AppTheme.Gutter;
                    readOnly.ForeColor = AppTheme.Text;
                    readOnly.Text = row.Value;
                    editor = readOnly;
                    break;

                case EditorKind.Ellipsis:
                    Panel box = new Panel();
                    box.BackColor = warning ? AppTheme.Warning : AppTheme.Background;
                    TextBox field = new TextBox();
                    field.Parent = box;
                    field.BorderStyle = BorderStyle.FixedSingle;
                    field.BackColor = box.BackColor;
                    field.ForeColor = AppTheme.Text;
                    field.Text = row.Value;
                    field.Dock = DockStyle.Fill;
                    field.KeyDown += delegate(object sender, KeyEventArgs e)
                    {
                        if (e.KeyCode == Keys.Enter)
                        {
                            e.SuppressKeyPress = true;
                            QueueCommit();
                        }
                    };

                    Button dots = new Button();
                    dots.Parent = box;
                    dots.Text = "\u2026";
                    dots.Dock = DockStyle.Right;
                    dots.Width = 24;
                    dots.FlatStyle = FlatStyle.Flat;
                    dots.BackColor = AppTheme.Gutter;
                    dots.ForeColor = AppTheme.Text;
                    dots.Click += delegate { EditValue(row); };
                    editor = box;
                    break;

                default:
                    TextBox text = new TextBox();
                    text.BackColor = warning ? AppTheme.Warning : AppTheme.Background;
                    text.ForeColor = AppTheme.Text;
                    text.Text = row.Value;
                    text.KeyDown += delegate(object sender, KeyEventArgs e)
                    {
                        if (e.KeyCode == Keys.Enter)
                        {
                            e.SuppressKeyPress = true;
                            QueueCommit();
                        }
                    };
                    text.Leave += delegate { QueueCommit(); };
                    editor = text;
                    break;
            }

            Controls.Add(editor);

            Label caption = new Label();
            caption.Text = row.Caption;
            caption.ForeColor = AppTheme.Text;
            caption.TextAlign = ContentAlignment.MiddleLeft;
            caption.AutoEllipsis = true;
            caption.SetBounds(4, rows.IndexOf(row) * 27 + 4, 110, 20);
            Controls.Add(caption);
            row.CaptionLabel = caption;

            return editor;
        }

        private bool HasWarning(string key)
        {
            if (component == null)
            {
                return false;
            }

            for (int i = 0; i < Warnings.Count; i++)
            {
                MdWarning warning = Warnings[i];

                if (warning.Component != component)
                {
                    continue;
                }

                string field = warning.Field ?? string.Empty;

                if (field.StartsWith("item", StringComparison.Ordinal))
                {
                    if (key == "items")
                    {
                        return true;
                    }
                }
                else if (field.StartsWith("drawing", StringComparison.Ordinal))
                {
                    if (key == "drawing")
                    {
                        return true;
                    }
                }
                else if (field == "font")
                {
                    if (key == "fontname")
                    {
                        return true;
                    }
                }
                else if (field == "shape")
                {
                    if (key == "shapestyle")
                    {
                        return true;
                    }
                }
                else if (field == "title")
                {
                    if (key == "text" && component.IsForm)
                    {
                        return true;
                    }
                }
                else if (field == key)
                {
                    return true;
                }
            }

            return false;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Applying values.

        private string ValueOf(Row row)
        {
            if (row.Kind == EditorKind.Pick && row.Editor is ComboBox combo)
            {
                return combo.SelectedItem?.ToString() ?? row.Value;
            }

            if (row.Editor is TextBox text)
            {
                return text.Text;
            }

            if (row.Editor is Panel panel)
            {
                foreach (Control child in panel.Controls)
                {
                    if (child is TextBox field)
                    {
                        return field.Text;
                    }
                }
            }

            return row.Value;
        }

        private void QueueCommit()
        {
            if (loading || committing || !IsHandleCreated)
            {
                return;
            }

            BeginInvoke(new Action(CommitAndRefresh));
        }

        private void CommitAndRefresh()
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            CommitNow();

            if (pendingRefresh)
            {
                pendingRefresh = false;
                Refresh();
            }
        }

        /// <summary>What was typed goes in; a refused value leaves the rows to show the model.</summary>
        private void CommitNow()
        {
            if (loading || committing || component == null || document == null)
            {
                return;
            }

            List<Row> changed = new List<Row>();

            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];

                if (row.Key == "type" || row.Key == "items" || row.Key == "drawing")
                {
                    continue;
                }

                string value = ValueOf(row);
                if (value != row.Value)
                {
                    changed.Add(row);
                    row.Value = value;
                }
            }

            if (changed.Count == 0)
            {
                return;
            }

            committing = true;

            try
            {
                BeforeChange?.Invoke();
                bool any = false;
                bool whole = false;

                for (int i = 0; i < changed.Count; i++)
                {
                    Row row = changed[i];

                    if (MdProperties.Apply(
                        document, component, row.Key, row.Value,
                        out string problem, out bool wholeDoc))
                    {
                        any = true;
                        whole = whole || wholeDoc;
                    }
                    else
                    {
                        Message?.Invoke(problem);
                    }
                }

                if (any)
                {
                    AfterChange?.Invoke(whole ? null : component.FormOf);
                }
                else
                {
                    pendingRefresh = true;
                }
            }
            finally
            {
                committing = false;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The dialogs behind a row's ellipsis.

        private void EditValue(Row row)
        {
            if (document == null || component == null)
            {
                return;
            }

            MdComponent target = component;

            switch (row.Key)
            {
                case "color":
                    PickColour(target, "color");
                    break;

                case "fontcolor":
                    PickColour(target, "fontcolor");
                    break;

                case "linecolor":
                    PickColour(target, "linecolor");
                    break;

                case "fillcolor":
                    PickColour(target, "fillcolor");
                    break;

                case "fontstyle":
                    PickFont(target);
                    break;

                case "text":
                    EditText(target);
                    break;

                case "items":
                    EditItems(target);
                    break;

                case "drawing":
                    EditDrawing(target);
                    break;
            }
        }

        private void ApplyChange(MdComponent target, Action change)
        {
            BeforeChange?.Invoke();
            change();
            AfterChange?.Invoke(target.FormOf);
        }

        private void PickColour(MdComponent target, string key)
        {
            int current = key == "color" ? target.Color
                : key == "fontcolor" ? target.FontColor
                : key == "linecolor" ? target.LineColor
                : target.FillColor;

            using (ColorDialog dialog = new ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.Color = Color.FromArgb(
                    255,
                    current & 0xFF,
                    (current >> 8) & 0xFF,
                    (current >> 16) & 0xFF);

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                int colour = dialog.Color.R | (dialog.Color.G << 8) | (dialog.Color.B << 16);
                ApplyChange(target, delegate
                {
                    if (key == "color")
                    {
                        target.Color = colour;
                    }
                    else if (key == "fontcolor")
                    {
                        target.FontColor = colour;
                    }
                    else if (key == "linecolor")
                    {
                        target.LineColor = colour;
                    }
                    else
                    {
                        target.FillColor = colour;
                    }
                });
            }
        }

        private void PickFont(MdComponent target)
        {
            using (FontDialog dialog = new FontDialog())
            {
                FontStyle style = FontStyle.Regular;

                if ((target.FontStyle & 1) != 0)
                {
                    style |= FontStyle.Bold;
                }

                if ((target.FontStyle & 2) != 0)
                {
                    style |= FontStyle.Italic;
                }

                if ((target.FontStyle & 4) != 0)
                {
                    style |= FontStyle.Underline;
                }

                if ((target.FontStyle & 8) != 0)
                {
                    style |= FontStyle.Strikeout;
                }

                try
                {
                    dialog.Font = new Font(target.FontName, target.FontSize, style);
                }
                catch (ArgumentException)
                {
                    dialog.Font = new Font("Arial", target.FontSize);
                }

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                Font chosen = dialog.Font;
                int fontColour = dialog.Color.R | (dialog.Color.G << 8) | (dialog.Color.B << 16);
                string name = chosen.Name;
                int size = (int)Math.Round(chosen.Size);
                int bits = 0;

                if (chosen.Bold)
                {
                    bits |= 1;
                }

                if (chosen.Italic)
                {
                    bits |= 2;
                }

                if (chosen.Underline)
                {
                    bits |= 4;
                }

                if (chosen.Strikeout)
                {
                    bits |= 8;
                }

                ApplyChange(target, delegate
                {
                    target.FontName = name;
                    target.FontSize = size;
                    target.FontColor = fontColour;
                    target.FontStyle = bits;
                });
            }
        }

        private void EditText(MdComponent target)
        {
            using (LinesDialog dialog = new LinesDialog(
                "Text of " + target.Name, "One line per line of text.", target.Text))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                string text = dialog.Lines.Replace("\r\n", "\n").TrimEnd(' ', '\t', '\r', '\n')
                    .Replace("\n", "\r\n");
                ApplyChange(target, delegate { target.Text = text; });
            }
        }

        private void EditItems(MdComponent target)
        {
            using (LinesDialog dialog = new LinesDialog(
                "Items of " + target.Name, "One item per line, in order.",
                string.Join("\r\n", target.Items)))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                List<string> items = new List<string>();

                foreach (string line in dialog.Lines.Replace("\r\n", "\n").Split('\n'))
                {
                    if (line.Trim().Length > 0)
                    {
                        items.Add(line.Trim());
                    }
                }

                ApplyChange(target, delegate
                {
                    target.Items.Clear();
                    target.Items.AddRange(items);

                    if (target.Selected > target.Items.Count)
                    {
                        target.Selected = 0;
                    }
                });
            }
        }

        private void EditDrawing(MdComponent target)
        {
            List<string> lines = new List<string>();

            for (int i = 0; i < target.Ops.Count; i++)
            {
                lines.Add(MdDrawWords.All[(int)target.Ops[i].Kind] + " "
                    + MdGenerator.DrawOpArgs(target.Ops[i]));
            }

            string hint =
                "One operation per line, in the order they are drawn, as menu image writes them"
                + " after the image's name: line x1 y1 x2 y2 colour [width], rectangle and"
                + " ellipse x1 y1 x2 y2 colour fill [width] (corners, not a size), pix and"
                + " floodfill x y colour, file x y filename.";

            while (true)
            {
                using (LinesDialog dialog = new LinesDialog(
                    "Drawing on " + target.Name, hint, string.Join("\r\n", lines)))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    lines.Clear();
                    lines.AddRange(dialog.Lines.Replace("\r\n", "\n").Split('\n'));
                }

                List<MdDrawOp> operations = new List<MdDrawOp>();
                string bad = string.Empty;
                int number = 0;

                foreach (string line in lines)
                {
                    number++;

                    if (line.Trim().Length == 0)
                    {
                        continue;
                    }

                    List<string> words = new List<string>();
                    MenuSelect.SplitScriptLine(line, words);

                    if (words.Count == 0
                        || !MdImporter.ParseDrawOp(
                            words[0], words, 1, out MdDrawOp op, out bool known)
                        || !known)
                    {
                        bad = "Line " + number + ", \"" + line.Trim()
                            + "\", is not an operation 1.6 draws.";
                        break;
                    }

                    operations.Add(op);
                }

                if (bad.Length > 0)
                {
                    MessageBox.Show(this, bad, "Drawing", MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    continue;
                }

                ApplyChange(target, delegate
                {
                    target.Ops.Clear();
                    target.Ops.AddRange(operations);
                });
                return;
            }
        }
    }

    /// <summary>A small sandstone dialog with a memo: one line per item or drawing operation.</summary>
    public sealed class LinesDialog : Form
    {
        private readonly TextBox memo;

        public LinesDialog(string title, string hint, string lines)
        {
            Text = title;
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            StartPosition = FormStartPosition.CenterParent;
            Width = 560;
            Height = 400;
            MinimizeBox = false;
            ShowInTaskbar = false;

            Label label = new Label();
            label.Text = hint;
            label.Dock = DockStyle.Top;
            label.Height = 56;
            label.Padding = new Padding(6);
            label.ForeColor = AppTheme.Text;
            Controls.Add(label);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Bottom;
            buttons.Height = 46;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Padding = new Padding(6, 8, 6, 8);
            buttons.BackColor = AppTheme.Background;
            Controls.Add(buttons);

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.BackColor = AppTheme.Gutter;
            cancel.ForeColor = AppTheme.Text;
            cancel.Width = 80;
            cancel.Height = 26;
            buttons.Controls.Add(cancel);

            Button ok = new Button();
            ok.Text = "OK";
            ok.DialogResult = DialogResult.OK;
            ok.FlatStyle = FlatStyle.Flat;
            ok.BackColor = AppTheme.Gutter;
            ok.ForeColor = AppTheme.Text;
            ok.Width = 80;
            ok.Height = 26;
            buttons.Controls.Add(ok);

            memo = new TextBox();
            memo.Multiline = true;
            memo.ScrollBars = ScrollBars.Both;
            memo.WordWrap = false;
            memo.AcceptsReturn = true;
            memo.Dock = DockStyle.Fill;
            memo.BackColor = AppTheme.Background;
            memo.ForeColor = AppTheme.Text;
            memo.Font = new Font("Courier New", 10f);
            memo.Text = lines;
            Controls.Add(memo);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Lines
        {
            get { return memo.Text; }
        }
    }
}
