// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Text;
using EasyUO.Common.Text;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;

namespace EasyUO.Menu.Design
{
    /// <summary>A value the generator could not write exactly as the canvas shows it.</summary>
    public sealed class MdWarning
    {
        public MdWarning(MdComponent component, string field, string message)
        {
            Component = component;
            Field = field;
            Message = message;
        }

        /// <summary>The control the value belongs to.</summary>
        public MdComponent Component { get; }

        /// <summary>The field, as the inspector names it.</summary>
        public string Field { get; }

        /// <summary>What will happen instead.</summary>
        public string Message { get; }

        /// <summary><c>name: field: message</c>, the Pascal list's text.</summary>
        public override string ToString()
        {
            return Component.Name + ": " + Field + ": " + Message;
        }
    }

    /// <summary>
    /// The MENU Designer's generator, model to script (a port of the Pascal <c>mdgenerate.pas</c>;
    /// docs/menu-designer.md, sections 4 and 5).
    ///
    /// The file: a header (a comment, <c>menu reforge mode 1.6</c>, a gosub per form, a
    /// <c>#MenuButton</c> wait, halt), then one sub per form, form0 first, named
    /// <c>menu_&lt;form&gt;</c>. Each sub stands alone, because 1.6's defaults are global: it
    /// deletes what it builds (so calling it again rebuilds the form), creates the form, resets
    /// every default, creates the components depth-first in z-order with a setdef before each one
    /// for whatever default differs, and shows the form if it is visible. No <c>menu clear</c>
    /// (it frees every other form) and no pushdef/popdef (1.6's FIFO order).
    ///
    /// Values are written as the canvas shows them, including the 1.6 quirks: a form's size is
    /// asked for and then set exactly; a right-aligned text is placed with setprop left; a text
    /// with a literal <c>$</c> is created empty and given its text with setprop; a caption that
    /// the tokeniser would change gets a warning and a safe version, so the line still works.
    /// </summary>
    public sealed class MdGenerator
    {
        private static readonly int[] StandardColours =
        {
            0x000000, 0x000080, 0x008000, 0x008080, 0x800000, 0x800080, 0x808000, 0x808080,
            0xC0C0C0, 0x0000FF, 0x00FF00, 0x00FFFF, 0xFF0000, 0xFF00FF, 0xFFFF00, 0xFFFFFF,
            0xC0DCC0, 0xF0CAA6, 0xF0FBFF, 0xA4A0A0,
        };

        private static readonly string[] StandardNames =
        {
            "Black", "Maroon", "Green", "Olive", "Navy", "Purple", "Teal", "Gray", "Silver",
            "Red", "Lime", "Yellow", "Blue", "Fuchsia", "Aqua", "White", "MoneyGreen",
            "SkyBlue", "Cream", "MedGray",
        };

        private static readonly string[] SystemNames =
        {
            "ScrollBar", "Background", "ActiveCaption", "InactiveCaption", "Menu", "Window",
            "WindowFrame", "MenuText", "WindowText", "CaptionText", "ActiveBorder",
            "InactiveBorder", "AppWorkSpace", "Highlight", "HighlightText", "BtnFace",
            "BtnShadow", "GrayText", "BtnText", "InactiveCaptionText", "BtnHighlight",
            "3DDkShadow", "3DLight", "InfoText", "InfoBk", null, "HotLight",
            "GradientActiveCaption", "GradientInactiveCaption", "MenuHighlight", "MenuBar",
        };

        private readonly List<string> output = new List<string>();
        private MdDocument document;
        private bool forCanvas;
        private string indent = string.Empty;

        private string defaultFontName;
        private int defaultSize;
        private int defaultStyle;
        private int defaultFontColour;
        private int defaultColour;
        private int defaultAlignment;
        private MdComponent defaultParent;

        /// <summary>Values the generator had to change, <c>name: field: message</c> each.</summary>
        public List<MdWarning> Warnings { get; } = new List<MdWarning>();

        /// <summary>
        /// The MENU lines of <paramref name="form"/>'s sub, without <c>sub</c> and <c>return</c>.
        /// <paramref name="canvas"/> leaves out what shows or hides a window or a component, for
        /// the designer's canvas.
        /// </summary>
        public void FormLines(
            MdDocument doc, MdComponent form, List<string> lines, bool canvas = false)
        {
            document = doc;
            output.Clear();
            forCanvas = canvas;
            indent = string.Empty;
            defaultParent = null;

            if (form.IsForm0)
            {
                EmitForm0(form);
            }
            else
            {
                EmitForm(form);
            }

            lines.AddRange(output);
        }

        /// <summary>The whole script: header, then a sub per form.</summary>
        public void FileLines(MdDocument doc, List<string> lines)
        {
            Warnings.Clear();
            HeaderLines(doc, lines);
            List<string> body = new List<string>();

            for (int i = 0; i < doc.FormCount; i++)
            {
                body.Clear();
                FormLines(doc, doc.Form(i), body);
                lines.Add(string.Empty);
                lines.Add("sub " + SubName(doc.Form(i)));

                for (int line = 0; line < body.Count; line++)
                {
                    lines.Add("  " + body[line]);
                }

                lines.Add("return");
            }
        }

        /// <summary>The sub that builds <paramref name="form"/>.</summary>
        public static string SubName(MdComponent form)
        {
            return "menu_" + form.Name;
        }

        /// <summary>The header a saved file starts with.</summary>
        public static void HeaderLines(MdDocument doc, List<string> lines)
        {
            lines.Add("; MENU windows made with the NeoEzUO Menu Designer "
                + MdTypes.ReforgedVersion);
            lines.Add("; Each form is built by its own sub, which can be called again to rebuild it.");
            lines.Add("menu reforge mode 1.6");

            for (int i = 0; i < doc.FormCount; i++)
            {
                lines.Add("gosub " + SubName(doc.Form(i)));
            }

            lines.Add("set #MenuButton N/A");
            lines.Add("while #MenuButton = N/A");
            lines.Add("  wait 1");
            lines.Add("halt");
        }

        /// <summary>
        /// A colour for a command that reads it with <c>SToCol</c>: a name both Delphi 7 and LCL
        /// know, or the number when they share no name.
        /// </summary>
        public static string ColorWord(int colour)
        {
            uint value = unchecked((uint)colour);
            string name = null;

            if ((value & 0xFFFFFF00u) == 0xFF000000u)
            {
                int index = colour & 0xFF;
                if (index >= 0 && index < SystemNames.Length && index <= 30)
                {
                    name = SystemNames[index];
                }
            }
            else
            {
                for (int i = 0; i < StandardColours.Length; i++)
                {
                    if (StandardColours[i] == colour)
                    {
                        name = StandardNames[i];
                        break;
                    }
                }
            }

            return name ?? Number(colour);
        }

        /// <summary><c>#true</c> or <c>#false</c>.</summary>
        public static string BoolWord(bool value)
        {
            return value ? "#true" : "#false";
        }

        /// <summary>What follows <c>menu image &lt;kind&gt; &lt;name&gt;</c> for one operation.</summary>
        public static string DrawOpArgs(MdDrawOp op)
        {
            StringBuilder result = new StringBuilder();
            result.Append(op.X1).Append(' ').Append(op.Y1);

            switch (op.Kind)
            {
                case MdDrawKind.Line:
                    result.Append(' ').Append(op.X2).Append(' ').Append(op.Y2)
                        .Append(' ').Append(ColorWord(op.Color))
                        .Append(' ').Append(op.PenWidth);
                    break;

                case MdDrawKind.Ellipse:
                case MdDrawKind.Rectangle:
                    result.Append(' ').Append(op.X2).Append(' ').Append(op.Y2)
                        .Append(' ').Append(ColorWord(op.Color))
                        .Append(' ').Append(op.Fill ? '1' : '0')
                        .Append(' ').Append(op.PenWidth);
                    break;

                case MdDrawKind.Pix:
                case MdDrawKind.FloodFill:
                    result.Append(' ').Append(ColorWord(op.Color));
                    break;

                case MdDrawKind.File:
                    result.Append(' ').Append(op.FileName ?? string.Empty);
                    break;
            }

            return result.ToString();
        }

        /// <summary>
        /// <paramref name="text"/> as it goes at the end of a line (line breaks as <c>$</c> where
        /// the command turns <c>$</c> into one), and what the command will really get from it
        /// after the line is split and glued as the interpreter does. True when that is
        /// <paramref name="text"/>.
        /// </summary>
        public static bool TextOnLine(
            string text, bool dollarBreak, out string written, out string shown)
        {
            if (dollarBreak)
            {
                written = text.Replace("\r\n", "$");
            }
            else
            {
                written = text.Replace("\r\n", " ");
            }

            written = written.Replace("\r", " ").Replace("\n", " ");

            List<string> words = new List<string>();
            MenuSelect.SplitScriptLine("menu x " + written, words);

            bool variables = false;
            for (int i = 2; i < words.Count; i++)
            {
                if (ScriptWords.IsVar(words[i]))
                {
                    variables = true;
                }
            }

            ScriptWords.GlueWords(words, null, false);

            StringBuilder result = new StringBuilder();
            for (int i = 2; i < words.Count; i++)
            {
                if (result.Length > 0)
                {
                    result.Append(' ');
                }

                result.Append(words[i]);
            }

            shown = result.ToString();
            if (dollarBreak)
            {
                shown = shown.Replace("$", "\r\n");
            }

            return shown == text && !variables;
        }

        /// <summary>
        /// A text as it is on a line (<see cref="TextOnLine"/>'s written form) without what
        /// tokenising would change: variable words, a lone <c>.</c> or <c>,</c>, words starting
        /// with <c>;</c>, and extra spaces.
        /// </summary>
        public static string SafeText(string written)
        {
            StringBuilder result = new StringBuilder();
            string[] words = written.Replace("\t", " ").Split(' ');

            for (int i = 0; i < words.Length; i++)
            {
                string word = words[i];

                if (word.Length == 0 || word == "." || word == "," || word[0] == ';'
                    || ScriptWords.IsVar(word))
                {
                    continue;
                }

                if (result.Length > 0)
                {
                    result.Append(' ');
                }

                result.Append(word);
            }

            return result.ToString();
        }

        private static string Number(int value)
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void Emit(string line)
        {
            output.Add(indent + line);
        }

        private void Warn(MdComponent component, string field, string message)
        {
            Warnings.Add(new MdWarning(component, field, message));
        }

        /// <summary>
        /// <paramref name="text"/> as it goes on the line. When it cannot be written as it is, the
        /// words that would be substituted, glued or cut off are left out and the spaces
        /// collapsed, so the line still works and shows what the canvas shows; the warning says
        /// what that is.
        /// </summary>
        private string Written(
            MdComponent component, string field, string text, bool dollarBreak)
        {
            if (TextOnLine(text, dollarBreak, out string written, out _))
            {
                return written;
            }

            written = SafeText(written);
            Warn(component, field,
                "cannot be written as it is; the script will show \"" + written + "\"");
            return written;
        }

        /// <summary>Every default, as 1.6 has them after a clear.</summary>
        private void ResetDefaults()
        {
            defaultFontName = MdTypes.DefaultFontName;
            defaultSize = MdTypes.DefaultFontSize;
            defaultStyle = 0;
            defaultFontColour = MdTypes.DefaultFontColour;
            defaultColour = MdTypes.DefaultColour;
            defaultAlignment = 0;

            Emit("menu font name " + defaultFontName);
            Emit("menu setdef fontsize " + Number(defaultSize));
            Emit("menu setdef fontstyle " + Number(defaultStyle));
            DefaultColor(true, defaultFontColour);
            DefaultColor(false, defaultColour);
            Emit("menu setdef alignment " + Number(defaultAlignment));
        }

        /// <summary>
        /// A default colour by name where one is shared; a system colour without one as
        /// setdef's Delphi 7 number, because setdef takes numbers only.
        /// </summary>
        private void DefaultColor(bool font, int colour)
        {
            string word = ColorWord(colour);
            bool unnamedSystem = word == Number(colour)
                && (unchecked((uint)colour) & 0xFFFFFF00u) == 0xFF000000u;

            if (unnamedSystem)
            {
                Emit(font
                    ? "menu setdef fontcolor " + word
                    : "menu setdef color " + word);
            }
            else
            {
                Emit(font
                    ? "menu font color " + word
                    : "menu font bgcolor " + word);
            }
        }

        /// <summary>The defaults <paramref name="component"/> is created with, where they differ.</summary>
        private void NeedDefaults(MdComponent component)
        {
            if (MdTypes.TypeHasProp(component.TypeId, "fontname"))
            {
                if (component.FontName != defaultFontName)
                {
                    Emit("menu font name " + Written(component, "font", component.FontName, false));
                    defaultFontName = component.FontName;
                }

                if (component.FontSize != defaultSize)
                {
                    Emit("menu setdef fontsize " + Number(component.FontSize));
                    defaultSize = component.FontSize;
                }

                if (component.FontStyle != defaultStyle)
                {
                    Emit("menu setdef fontstyle " + Number(component.FontStyle));
                    defaultStyle = component.FontStyle;
                }

                if (component.FontColor != defaultFontColour)
                {
                    DefaultColor(true, component.FontColor);
                    defaultFontColour = component.FontColor;
                }
            }

            if (MdTypes.TypeHasProp(component.TypeId, "color") && component.Color != defaultColour)
            {
                DefaultColor(false, component.Color);
                defaultColour = component.Color;
            }

            if (component.Row.Align != MdAlign.None && component.Alignment != defaultAlignment)
            {
                Emit("menu setdef alignment " + Number(component.Alignment));
                defaultAlignment = component.Alignment;
            }
        }

        private void NeedParent(MdComponent container)
        {
            if (defaultParent == container)
            {
                return;
            }

            Emit("menu setdef parent " + container.Name);
            defaultParent = container;
        }

        /// <summary>A text label whose <c>$</c> must stay a <c>$</c>.</summary>
        private static bool LiteralDollar(MdComponent component)
        {
            return component.TypeId == MdType.Text
                && component.Text.IndexOf('$') >= 0
                && component.Text.IndexOf('\r') < 0
                && component.Text.IndexOf('\n') < 0;
        }

        private string CreateLine(MdComponent component)
        {
            MdTypeRow row = component.Row;
            string result = row.Create;

            result = Field(result, "name", component.Name);
            result = Field(result, "x", Number(component.Left));
            result = Field(result, "y", Number(component.Top));
            result = Field(result, "w", Number(component.Width));
            result = Field(result, "h", Number(component.Height));
            result = Field(result, "bw", Number(component.BitmapW));
            result = Field(result, "bh", Number(component.BitmapH));
            result = Field(result, "checked", BoolWord(component.Checked));
            result = Field(result, "style", Number(component.ShapeStyle));
            result = Field(result, "linetype", component.LineOn ? "0" : "1");
            result = Field(result, "linewidth", Number(component.LineWidth));
            result = Field(result, "linecolor", ColorWord(component.LineColor));
            result = Field(result, "filltype", component.FillOn ? "7" : "0");
            result = Field(result, "fillcolor", ColorWord(component.FillColor));
            result = Field(
                result, "text",
                LiteralDollar(component)
                    ? string.Empty
                    : Written(component, "text", component.Text, row.DollarBreak));

            return result.TrimEnd();
        }

        /// <summary>What the creating line cannot carry, in an order the controls take it.</summary>
        private void AfterCreate(MdComponent component)
        {
            MdTypeRow row = component.Row;

            if (LiteralDollar(component))
            {
                Emit("menu setprop " + component.Name + " text "
                    + Written(component, "text", component.Text, false));
            }

            if (row.Items)
            {
                for (int i = 0; i < component.Items.Count; i++)
                {
                    Emit("menu " + row.Name + " add " + component.Name + " "
                        + Written(component, "item " + Number(i + 1), component.Items[i], false));
                }

                if (component.Selected > 0)
                {
                    Emit("menu " + row.Name + " select " + component.Name + " "
                        + Number(component.Selected));
                }
            }

            if (row.Drawing)
            {
                for (int i = 0; i < component.Ops.Count; i++)
                {
                    MdDrawOp op = component.Ops[i];

                    if (op.Kind == MdDrawKind.File
                        && (SafeText(op.FileName ?? string.Empty) != (op.FileName ?? string.Empty)
                            || (op.FileName ?? string.Empty).IndexOf(' ') >= 0
                            || string.IsNullOrEmpty(op.FileName)))
                    {
                        Warn(component, "drawing " + Number(i + 1),
                            "\"" + (op.FileName ?? string.Empty)
                            + "\" is not one word without variables, which is all menu image"
                            + " file reads; the picture is left out");
                        continue;
                    }

                    string line = "menu image " + MdDrawWords.All[(int)op.Kind] + " "
                        + component.Name + " " + DrawOpArgs(op);

                    if ((op.Kind == MdDrawKind.Line || op.Kind == MdDrawKind.Ellipse
                            || op.Kind == MdDrawKind.Rectangle)
                        && (op.X2 < 0 || op.Y2 < 0 || op.PenWidth < 0))
                    {
                        Warn(component, "drawing " + Number(i + 1),
                            "1.6 draws nothing with a negative x2, y2 or width");
                    }

                    Emit(line);
                }
            }

            if (row.Drawing || component.TypeId == MdType.Shape)
            {
                if (component.Stretch)
                {
                    Emit("menu image pos " + component.Name + " " + Number(component.Left)
                        + " " + Number(component.Top) + " " + Number(component.Width)
                        + " " + Number(component.Height));
                }
                else
                {
                    if (component.Width != component.BitmapW)
                    {
                        Emit("menu setprop " + component.Name + " width "
                            + Number(component.Width));
                    }

                    if (component.Height != component.BitmapH)
                    {
                        Emit("menu setprop " + component.Name + " height "
                            + Number(component.Height));
                    }
                }
            }

            if (component.TypeId == MdType.Shape
                && (component.ShapeStyle == 1 || component.ShapeStyle == 5
                    || component.ShapeStyle == 6)
                && component.BitmapW != component.BitmapH)
            {
                Warn(component, "shape",
                    "1.6 draws style " + Number(component.ShapeStyle)
                    + " in a square: it shrinks the longer side and centres it");
            }

            if (row.W == MdSize.Auto && component.FixedW)
            {
                Emit("menu setprop " + component.Name + " width " + Number(component.Width));
            }

            if (row.H == MdSize.Auto && component.FixedH)
            {
                Emit("menu setprop " + component.Name + " height " + Number(component.Height));
            }

            if (row.Align == MdAlign.Text && component.Alignment == 1)
            {
                Emit("menu setprop " + component.Name + " left " + Number(component.Left));
            }

            if (component.Tooltip.Length > 0)
            {
                Emit("menu setprop " + component.Name + " tooltip "
                    + Written(component, "tooltip", component.Tooltip, false));
            }

            if (!component.Enabled)
            {
                Emit("menu setprop " + component.Name + " enabled #false");
            }

            if (!component.Visible && !forCanvas)
            {
                Emit("menu setprop " + component.Name + " visible #false");
            }
        }

        private void EmitComponent(MdComponent component)
        {
            NeedParent(component.Parent);
            NeedDefaults(component);

            if (component.Row.W == MdSize.Line && component.Width < 0 && !component.IsContainer)
            {
                Warn(component, "width", "1.6 does not create it with a negative width");
            }

            if (component.Row.H == MdSize.Line && component.Height < 0 && !component.IsContainer)
            {
                Warn(component, "height", "1.6 does not create it with a negative height");
            }

            Emit(CreateLine(component));
            AfterCreate(component);

            if (component.IsContainer)
            {
                defaultParent = component;

                for (int i = 0; i < component.ChildCount; i++)
                {
                    EmitComponent(component.Child(i));
                }
            }
        }

        private void EmitForm0(MdComponent form)
        {
            for (int i = 0; i < form.ChildCount; i++)
            {
                Emit("menu delete " + form.Child(i).Name);
            }

            Emit("menu window title " + Written(form, "title", form.Text, false));
            Emit("menu window size " + Number(form.Width) + " " + Number(form.Height));
            Emit("menu window color " + ColorWord(form.Color));

            if (form.Transparency >= 0)
            {
                Emit("menu window transparent " + Number(form.Transparency));
            }

            if (form.Tooltip.Length > 0)
            {
                Emit("menu setprop form0 tooltip "
                    + Written(form, "tooltip", form.Tooltip, false));
            }

            if (!form.Enabled)
            {
                Emit("menu setprop form0 enabled #false");
            }

            Emit("menu setdef parent form0");
            defaultParent = form;
            ResetDefaults();

            for (int i = 0; i < form.ChildCount; i++)
            {
                EmitComponent(form.Child(i));
            }

            if (forCanvas)
            {
                return;
            }

            if (form.Visible)
            {
                Emit("menu show " + Number(form.Left) + " " + Number(form.Top));
            }
            else
            {
                Emit("menu setprop form0 left " + Number(form.Left));
                Emit("menu setprop form0 top " + Number(form.Top));
                Emit("menu hide");
            }
        }

        private void EmitForm(MdComponent form)
        {
            Emit("menu delete " + form.Name);
            Emit(("menu form " + form.Name + " " + Number(form.Left) + " " + Number(form.Top)
                + " " + Number(form.Width) + " " + Number(form.Height) + " "
                + Written(form, "title", form.Text, false)).TrimEnd());
            Emit("menu setprop " + form.Name + " width " + Number(form.Width));
            Emit("menu setprop " + form.Name + " height " + Number(form.Height));

            if (form.Color != MdTypes.DefaultColour)
            {
                Emit("menu setprop " + form.Name + " color " + Number(form.Color));
            }

            if (form.Tooltip.Length > 0)
            {
                Emit("menu setprop " + form.Name + " tooltip "
                    + Written(form, "tooltip", form.Tooltip, false));
            }

            if (!form.Enabled)
            {
                Emit("menu setprop " + form.Name + " enabled #false");
            }

            defaultParent = form;
            ResetDefaults();

            for (int i = 0; i < form.ChildCount; i++)
            {
                EmitComponent(form.Child(i));
            }

            if (form.Visible && !forCanvas)
            {
                Emit("menu setprop " + form.Name + " visible #true");
            }
        }

        private static string Field(string line, string key, string value)
        {
            return line.Replace("{" + key + "}", value);
        }
    }
}
