// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;
using EasyUO.Common.Text;
using EasyUO.Parser.Script;

namespace EasyUO.Menu.Design
{
    /// <summary>The drawing operations an image can carry.</summary>
    public enum MdDrawKind
    {
        Line,
        Ellipse,
        Rectangle,
        Pix,
        FloodFill,
        File,
    }

    /// <summary>The word each drawing operation puts after <c>menu image</c>.</summary>
    public static class MdDrawWords
    {
        public static readonly string[] All =
        {
            "line", "ellipse", "rectangle", "pix", "floodfill", "file",
        };
    }

    /// <summary>One <c>menu image</c> drawing operation.</summary>
    public struct MdDrawOp
    {
        public MdDrawKind Kind;
        public int X1;
        public int Y1;

        /// <summary>Line, ellipse and rectangle: the other corner, not a size.</summary>
        public int X2;

        /// <summary>Line, ellipse and rectangle: the other corner, not a size.</summary>
        public int Y2;

        /// <summary>A Delphi 7 number.</summary>
        public int Color;

        /// <summary>Ellipse and rectangle.</summary>
        public bool Fill;

        /// <summary>Line, ellipse and rectangle.</summary>
        public int PenWidth;

        /// <summary><c>menu image file</c>.</summary>
        public string FileName;
    }

    /// <summary>
    /// One control: a form, a panel, or a component in one (a port of the Pascal
    /// <c>TMdComponent</c>). Every value is held as the 1.6 logic reads it back with
    /// <c>getprop</c>: positions and sizes as on screen, colours as Delphi 7 numbers, font
    /// styles as 1.6's bits, names lower-case.
    ///
    /// For check and radio boxes <see cref="Alignment"/> is the side of the text (0 right of the
    /// box, 1 left); the generator and importer map it to and from 1.6's inverted values.
    /// </summary>
    public sealed class MdComponent
    {
        private readonly List<MdComponent> children = new List<MdComponent>();

        /// <summary>A new control with 1.6's defaults.</summary>
        public MdComponent(MdType type)
        {
            TypeId = type;
            Width = MdTypes.Row(type).DefW;
            Height = MdTypes.Row(type).DefH;
            Enabled = true;
            Visible = true;
            Color = MdTypes.DefaultColour;
            FontName = MdTypes.DefaultFontName;
            FontSize = MdTypes.DefaultFontSize;
            FontColor = MdTypes.DefaultFontColour;
            LineOn = true;
            LineWidth = 1;
            BitmapW = Width;
            BitmapH = Height;
            Transparency = -1;
        }

        public MdType TypeId { get; set; }

        public string Name { get; set; }

        /// <summary>Null for a form.</summary>
        public MdComponent Parent { get; set; }

        /// <summary>In z-order; forms and panels have children.</summary>
        public List<MdComponent> Children
        {
            get { return children; }
        }

        public int Left { get; set; }

        public int Top { get; set; }

        /// <summary>A form: its client area.</summary>
        public int Width { get; set; }

        public int Height { get; set; }

        /// <summary>An <see cref="MdSize.Auto"/> size written with <c>setprop</c>.</summary>
        public bool FixedW { get; set; }

        /// <summary>An <see cref="MdSize.Auto"/> height written with <c>setprop</c>.</summary>
        public bool FixedH { get; set; }

        /// <summary>Caption, title or edit text; line breaks as <c>\r\n</c>.</summary>
        public string Text { get; set; } = string.Empty;

        public string Tooltip { get; set; } = string.Empty;

        public bool Enabled { get; set; }

        public bool Visible { get; set; }

        public bool Checked { get; set; }

        /// <summary>A Delphi 7 number.</summary>
        public int Color { get; set; }

        public string FontName { get; set; }

        public int FontSize { get; set; }

        /// <summary>1 bold, 2 italic, 4 underline, 8 strike-out.</summary>
        public int FontStyle { get; set; }

        public int FontColor { get; set; }

        public int Alignment { get; set; }

        /// <summary>Combo and list items.</summary>
        public List<string> Items { get; } = new List<string>();

        /// <summary>1-based as <c>select</c> writes it; 0 means none.</summary>
        public int Selected { get; set; }

        /// <summary>0..6 as <c>menu shape</c> takes it.</summary>
        public int ShapeStyle { get; set; }

        public bool LineOn { get; set; }

        public int LineWidth { get; set; }

        public int LineColor { get; set; }

        public bool FillOn { get; set; }

        public int FillColor { get; set; }

        /// <summary>An image's bitmap; shown at <see cref="Width"/> x <see cref="Height"/> when stretched.</summary>
        public int BitmapW { get; set; }

        /// <summary>An image's bitmap height.</summary>
        public int BitmapH { get; set; }

        public bool Stretch { get; set; }

        /// <summary>The drawing operations of an image.</summary>
        public List<MdDrawOp> Ops { get; } = new List<MdDrawOp>();

        /// <summary>Form0: -1 none, else 0..100 as <c>window transparent</c> takes it.</summary>
        public int Transparency { get; set; }

        public MdTypeRow Row
        {
            get { return MdTypes.Row(TypeId); }
        }

        public bool IsForm
        {
            get { return TypeId == MdType.Form; }
        }

        public bool IsForm0
        {
            get { return IsForm && Latin1.AsciiLower(Name) == MdTypes.Form0Name; }
        }

        public bool IsContainer
        {
            get { return Row.Container; }
        }

        /// <summary>The form this component lives in.</summary>
        public MdComponent FormOf
        {
            get
            {
                MdComponent result = this;
                while (result.Parent != null)
                {
                    result = result.Parent;
                }

                return result;
            }
        }

        public int ChildCount
        {
            get { return children.Count; }
        }

        public MdComponent Child(int index)
        {
            return children[index];
        }

        public void AddOp(MdDrawOp op)
        {
            Ops.Add(op);
        }

        /// <summary>Everything but the name, the parent and the children.</summary>
        public void AssignValues(MdComponent source)
        {
            TypeId = source.TypeId;
            Left = source.Left;
            Top = source.Top;
            Width = source.Width;
            Height = source.Height;
            FixedW = source.FixedW;
            FixedH = source.FixedH;
            Text = source.Text;
            Tooltip = source.Tooltip;
            Enabled = source.Enabled;
            Visible = source.Visible;
            Checked = source.Checked;
            Color = source.Color;
            FontName = source.FontName;
            FontSize = source.FontSize;
            FontStyle = source.FontStyle;
            FontColor = source.FontColor;
            Alignment = source.Alignment;
            Items.Clear();
            Items.AddRange(source.Items);
            Selected = source.Selected;
            ShapeStyle = source.ShapeStyle;
            LineOn = source.LineOn;
            LineWidth = source.LineWidth;
            LineColor = source.LineColor;
            FillOn = source.FillOn;
            FillColor = source.FillColor;
            BitmapW = source.BitmapW;
            BitmapH = source.BitmapH;
            Stretch = source.Stretch;
            Ops.Clear();
            Ops.AddRange(source.Ops);
            Transparency = source.Transparency;
        }
    }

    /// <summary>
    /// A MENU document: an ordered list of forms, form0 first; a form or a panel holds
    /// components in z-order (a port of the Pascal <c>TMdDocument</c>). No GUI: the tests and
    /// the canvas use it directly.
    /// </summary>
    public sealed class MdDocument
    {
        private readonly List<MdComponent> forms = new List<MdComponent>();

        public MdDocument()
        {
            Clear();
        }

        /// <summary>
        /// Back to a new document: form0 alone, as 1.6 creates it at a script's start
        /// (100,100 and 295x170 asked, which the frame makes 305x180).
        /// </summary>
        public void Clear()
        {
            forms.Clear();

            MdComponent form0 = new MdComponent(MdType.Form);
            form0.Name = MdTypes.Form0Name;
            form0.Left = 100;
            form0.Top = 100;
            form0.Width = 305;
            form0.Height = 180;
            form0.Text = MdTypes.Form0Title;
            forms.Add(form0);
        }

        public int FormCount
        {
            get { return forms.Count; }
        }

        public MdComponent Form(int index)
        {
            return forms[index];
        }

        public MdComponent Form0
        {
            get { return forms[0]; }
        }

        /// <summary>Every form and component, depth-first in z-order.</summary>
        public List<MdComponent> AllComponents()
        {
            List<MdComponent> list = new List<MdComponent>();
            for (int i = 0; i < forms.Count; i++)
            {
                Collect(forms[i], list);
            }

            return list;
        }

        private static void Collect(MdComponent component, List<MdComponent> list)
        {
            list.Add(component);
            for (int i = 0; i < component.ChildCount; i++)
            {
                Collect(component.Child(i), list);
            }
        }

        public MdComponent FindName(string name)
        {
            List<MdComponent> list = AllComponents();
            for (int i = 0; i < list.Count; i++)
            {
                if (Latin1.AsciiLower(list[i].Name) == Latin1.AsciiLower(name))
                {
                    return list[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Why <paramref name="name"/> cannot be a name for <paramref name="owner"/> (empty when
        /// it can). Names are one word and unique across every form, because 1.6 has one
        /// registry for all of them and leaves a duplicate unreachable.
        /// </summary>
        public string NameProblem(string name, MdComponent owner)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "A name is needed.";
            }

            for (int i = 0; i < name.Length; i++)
            {
                if (name[i] <= ' ')
                {
                    return "A name is one word, without spaces.";
                }
            }

            if (name[0] == ';')
            {
                return "A name cannot start with \";\": the rest of the line would be a comment.";
            }

            if (name == "." || name == ",")
            {
                return "\"" + name + "\" alone glues the words around it together.";
            }

            if (ScriptWords.IsVar(name))
            {
                return "\"" + name + "\" reads as a variable.";
            }

            if (Latin1.AsciiLower(name) == MdTypes.Form0Name
                && !(owner != null && owner.IsForm0))
            {
                return "form0 is the main window's name.";
            }

            MdComponent other = FindName(name);
            if (other != null && other != owner)
            {
                return "\"" + Latin1.AsciiLower(name) + "\" is already the name of a "
                    + other.Row.Name + ".";
            }

            return string.Empty;
        }

        /// <summary>The first free <c>prefix1</c>, <c>prefix2</c>, ...</summary>
        public string UniqueName(string prefix)
        {
            int number = 1;
            string result;

            do
            {
                result = Latin1.AsciiLower(prefix) + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                number++;
            }
            while (FindName(result) != null);

            return result;
        }

        /// <summary>A new form after the others; 1.6 creates every form hidden.</summary>
        public MdComponent AddForm(string name)
        {
            MdComponent form = new MdComponent(MdType.Form);
            form.Name = string.IsNullOrEmpty(name) ? UniqueName("form") : Latin1.AsciiLower(name);
            form.Left = 400;
            form.Top = 200;
            form.Text = form.Name;
            form.Visible = false;
            forms.Add(form);
            return form;
        }

        /// <summary>A form built elsewhere (the importer), after the others.</summary>
        public void AddExistingForm(MdComponent form)
        {
            form.Parent = null;
            forms.Add(form);
        }

        /// <summary>
        /// A new component of <paramref name="type"/> in <paramref name="parent"/> (a form or a
        /// panel) at <paramref name="x"/>, <paramref name="y"/>, on top of its siblings.
        /// </summary>
        public MdComponent Add(MdType type, MdComponent parent, int x, int y, string name = "")
        {
            if (type == MdType.Form)
            {
                return AddForm(name);
            }

            MdComponent component = new MdComponent(type);
            component.Name = string.IsNullOrEmpty(name)
                ? UniqueName(MdTypes.Row(type).Name)
                : Latin1.AsciiLower(name);
            component.Left = x;
            component.Top = y;

            if (MdTypes.Row(type).HasText && type != MdType.Edit && type != MdType.Memo)
            {
                component.Text = component.Name;
            }

            if (type == MdType.Shape)
            {
                component.LineColor = 0;
                component.FillColor = 0xFFFFFF;
            }

            component.Parent = parent;
            parent.Children.Add(component);
            return component;
        }

        /// <summary>Removes <paramref name="component"/> with everything in it. Form0 cannot go.</summary>
        public void Remove(MdComponent component)
        {
            if (component.IsForm0)
            {
                return;
            }

            if (component.Parent == null)
            {
                forms.Remove(component);
            }
            else
            {
                component.Parent.Children.Remove(component);
            }
        }

        /// <summary>Forms after form0 can change places; form0 stays first.</summary>
        public void MoveForm(MdComponent component, int index)
        {
            if (component.IsForm0 || !forms.Contains(component))
            {
                return;
            }

            if (index < 1)
            {
                index = 1;
            }

            if (index > FormCount - 1)
            {
                index = FormCount - 1;
            }

            forms.Remove(component);
            forms.Insert(index, component);
        }

        /// <summary>
        /// A component can go into a form or a panel, but not into itself or one of its own
        /// children.
        /// </summary>
        public bool CanMoveTo(MdComponent component, MdComponent newParent)
        {
            if (component.IsForm || newParent == null || !newParent.IsContainer)
            {
                return false;
            }

            for (MdComponent up = newParent; up != null; up = up.Parent)
            {
                if (up == component)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Into <paramref name="newParent"/> at <paramref name="index"/> in its z-order (-1: on
        /// top). A checked radio keeps its check and the others in its new parent lose theirs.
        /// </summary>
        public void MoveTo(MdComponent component, MdComponent newParent, int index = -1)
        {
            if (!CanMoveTo(component, newParent))
            {
                return;
            }

            component.Parent.Children.Remove(component);

            if (index < 0 || index > newParent.ChildCount)
            {
                index = newParent.ChildCount;
            }

            newParent.Children.Insert(index, component);
            component.Parent = newParent;

            if (component.TypeId == MdType.Radio && component.Checked)
            {
                SetChecked(component, true);
            }
        }

        /// <summary>
        /// 1.6 groups radio buttons by parent: checking one unchecks the others in the same
        /// parent.
        /// </summary>
        public void SetChecked(MdComponent component, bool value)
        {
            component.Checked = value;

            if (component.TypeId != MdType.Radio || !value || component.Parent == null)
            {
                return;
            }

            for (int i = 0; i < component.Parent.ChildCount; i++)
            {
                MdComponent sibling = component.Parent.Child(i);
                if (sibling != component && sibling.TypeId == MdType.Radio)
                {
                    sibling.Checked = false;
                }
            }
        }

        /// <summary>A deep copy, form0 first.</summary>
        public MdDocument Clone()
        {
            MdDocument result = new MdDocument();
            result.forms.Clear();

            for (int i = 0; i < forms.Count; i++)
            {
                result.forms.Add(CloneComponent(forms[i], null));
            }

            return result;
        }

        private static MdComponent CloneComponent(MdComponent source, MdComponent newParent)
        {
            MdComponent result = new MdComponent(source.TypeId);
            result.Name = source.Name;
            result.AssignValues(source);
            result.Parent = newParent;

            for (int i = 0; i < source.ChildCount; i++)
            {
                result.Children.Add(CloneComponent(source.Child(i), result));
            }

            return result;
        }

        /// <summary>
        /// Every component in file order, one line each: two documents with the same dump build
        /// the same windows.
        /// </summary>
        public string Dump()
        {
            StringBuilder result = new StringBuilder();
            List<MdComponent> list = AllComponents();

            for (int i = 0; i < list.Count; i++)
            {
                result.Append(DumpComponent(list[i]));
                result.Append(Environment.NewLine);
            }

            return result.ToString();
        }

        /// <summary>One line with every value that applies to the component's type.</summary>
        public static string DumpComponent(MdComponent component)
        {
            MdTypeRow row = component.Row;
            string parent = component.Parent != null ? component.Parent.Name : "-";

            StringBuilder result = new StringBuilder();
            result.Append(row.Name).Append(' ').Append(component.Name)
                .Append(" in ").Append(parent)
                .Append(" at ").Append(component.Left).Append(',').Append(component.Top)
                .Append(" size ").Append(component.Width).Append(',').Append(component.Height);

            if (row.W == MdSize.Auto)
            {
                result.Append(" fixedw=").Append(BoolString(component.FixedW));
            }

            if (row.H == MdSize.Auto)
            {
                result.Append(" fixedh=").Append(BoolString(component.FixedH));
            }

            if (MdTypes.TypeHasProp(component.TypeId, "text"))
            {
                result.Append(" text=").Append(Quoted(component.Text));
            }

            result.Append(" tooltip=").Append(Quoted(component.Tooltip))
                .Append(" enabled=").Append(BoolString(component.Enabled))
                .Append(" visible=").Append(BoolString(component.Visible));

            if (MdTypes.TypeHasProp(component.TypeId, "checked"))
            {
                result.Append(" checked=").Append(BoolString(component.Checked));
            }

            if (MdTypes.TypeHasProp(component.TypeId, "color"))
            {
                result.Append(" color=").Append(component.Color);
            }

            if (MdTypes.TypeHasProp(component.TypeId, "fontname"))
            {
                result.Append(" font=").Append(Quoted(component.FontName))
                    .Append(',').Append(component.FontSize)
                    .Append(',').Append(component.FontStyle)
                    .Append(',').Append(component.FontColor);
            }

            if (row.Align != MdAlign.None)
            {
                result.Append(" align=").Append(component.Alignment);
            }

            if (row.Items)
            {
                result.Append(" items=");
                for (int i = 0; i < component.Items.Count; i++)
                {
                    result.Append(Quoted(component.Items[i])).Append(';');
                }

                result.Append(" selected=").Append(component.Selected);
            }

            if (component.TypeId == MdType.Shape)
            {
                result.Append(" shape=").Append(component.ShapeStyle)
                    .Append(" line=").Append(BoolString(component.LineOn))
                    .Append(',').Append(component.LineWidth)
                    .Append(',').Append(component.LineColor)
                    .Append(" fill=").Append(BoolString(component.FillOn))
                    .Append(',').Append(component.FillColor);
            }

            if (row.Drawing)
            {
                result.Append(" bitmap=").Append(component.BitmapW).Append(',')
                    .Append(component.BitmapH)
                    .Append(" stretch=").Append(BoolString(component.Stretch))
                    .Append(" ops=");

                for (int i = 0; i < component.Ops.Count; i++)
                {
                    MdDrawOp op = component.Ops[i];
                    result.Append((int)op.Kind).Append(':')
                        .Append(op.X1).Append(',').Append(op.Y1).Append(',')
                        .Append(op.X2).Append(',').Append(op.Y2).Append(',')
                        .Append(op.Color).Append(',').Append(BoolString(op.Fill)).Append(',')
                        .Append(op.PenWidth).Append(',').Append(Quoted(op.FileName)).Append(';');
                }
            }

            if (component.IsForm0)
            {
                result.Append(" transparency=").Append(component.Transparency);
            }

            return result.ToString();
        }

        private static string BoolString(bool value)
        {
            return value ? "1" : "0";
        }

        private static string Quoted(string value)
        {
            if (value == null)
            {
                value = string.Empty;
            }

            return "\""
                + value.Replace("\r\n", "\\n").Replace("\"", "\\\"")
                + "\"";
        }
    }
}
