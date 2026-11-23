// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Text;
using EasyUO.Common.Graphics;
using EasyUO.Common.Text;
using EasyUO.Parser.Text;

namespace EasyUO.Menu.Design
{
    /// <summary>
    /// How the property inspector shows and reads a value, and what it puts into the model (a
    /// port of the headless half of the Pascal <c>mdinspector.pas</c>; docs/menu-designer.md,
    /// section 9). Values are shown and read the way the script writes them: colours by name or
    /// number, booleans yes/no, styles by name.
    ///
    /// The rows themselves come from the type and property tables; this class is what a row's
    /// editor asks when it commits. Keeping it here -- apart from the window -- means a typed
    /// value is tested without a grid.
    /// </summary>
    public static class MdProperties
    {
        /// <summary>A line break, as a one-line cell shows it.</summary>
        public const string LineMark = "\u00B6";

        /// <summary>Yes or no, the inspector's booleans.</summary>
        public static string YesNo(bool value)
        {
            return value ? "yes" : "no";
        }

        /// <summary>A colour as the script names it, or its number when it has no name.</summary>
        public static string ColorText(int colour)
        {
            return MdGenerator.ColorWord(colour);
        }

        /// <summary>
        /// A colour as the script commands read it: a number, or a colour name (with or without
        /// <c>cl</c>).
        /// </summary>
        public static bool ReadColor(string text, out int colour)
        {
            string value = (text ?? string.Empty).Trim();
            colour = 0;

            if (Latin1.AsciiLower(AsciiPrefix(value, 2)) == "cl" && !EuoConversion.IsNumber(value))
            {
                value = value.Substring(2);
            }

            int lcl = EuoConversion.SToCol(value, out bool converted);
            if (!converted)
            {
                return false;
            }

            colour = VclColor.ColorToVcl(lcl);
            return true;
        }

        /// <summary>The four font-style bits as words, <c>plain</c> when none is set.</summary>
        public static string StyleText(int style)
        {
            StringBuilder result = new StringBuilder();

            if ((style & 1) != 0)
            {
                result.Append("bold ");
            }

            if ((style & 2) != 0)
            {
                result.Append("italic ");
            }

            if ((style & 4) != 0)
            {
                result.Append("underline ");
            }

            if ((style & 8) != 0)
            {
                result.Append("strikeout ");
            }

            string text = result.ToString().Trim();
            return text.Length == 0 ? "plain" : text;
        }

        /// <summary><see cref="StyleText"/>'s reverse; an unknown word means no style.</summary>
        public static int ReadStyle(string text)
        {
            string lower = Latin1.AsciiLower(text ?? string.Empty);
            int result = 0;

            if (lower.Contains("bold"))
            {
                result |= 1;
            }

            if (lower.Contains("italic"))
            {
                result |= 2;
            }

            if (lower.Contains("underline"))
            {
                result |= 4;
            }

            if (lower.Contains("strike"))
            {
                result |= 8;
            }

            return result;
        }

        /// <summary>A text as one cell shows it: each line break is a <see cref="LineMark"/>.</summary>
        public static string ShownText(string text)
        {
            return (text ?? string.Empty).Replace("\r\n", LineMark);
        }

        /// <summary>
        /// The value typed into a row, into the model. False with the reason when it cannot be;
        /// <paramref name="wholeDoc"/> says the change reaches beyond one form (a name or a
        /// parent), so the canvas and the tree must be rebuilt, not just one tab.
        /// </summary>
        public static bool Apply(
            MdDocument document, MdComponent component, string key, string value,
            out string problem, out bool wholeDoc)
        {
            problem = string.Empty;
            wholeDoc = false;
            string text = value ?? string.Empty;

            if (key == "name")
            {
                text = Latin1.AsciiLower(text.Trim());

                if (text == component.Name)
                {
                    return true;
                }

                if (component.IsForm0)
                {
                    problem = "form0 is the main window: its name cannot change.";
                    return false;
                }

                problem = document.NameProblem(text, component);
                if (problem.Length > 0)
                {
                    return false;
                }

                component.Name = text;
                wholeDoc = true;
            }
            else if (key == "left" || key == "top" || key == "width" || key == "height"
                || key == "fontsize" || key == "selected" || key == "linewidth"
                || key == "bitmapw" || key == "bitmaph")
            {
                if (!WholeNumber(text, out int number))
                {
                    problem = "\"" + text.Trim() + "\" is not a whole number.";
                    return false;
                }

                if (key == "left")
                {
                    component.Left = number;
                }
                else if (key == "top")
                {
                    component.Top = number;
                }
                else if (key == "width")
                {
                    component.Width = number;
                    if (component.Row.W == MdSize.Auto)
                    {
                        component.FixedW = true;
                    }

                    if ((component.Row.Drawing || component.TypeId == MdType.Shape)
                        && !component.Stretch)
                    {
                        component.BitmapW = number;
                    }
                }
                else if (key == "height")
                {
                    component.Height = number;
                    if (component.Row.H == MdSize.Auto)
                    {
                        component.FixedH = true;
                    }

                    if ((component.Row.Drawing || component.TypeId == MdType.Shape)
                        && !component.Stretch)
                    {
                        component.BitmapH = number;
                    }
                }
                else if (key == "fontsize")
                {
                    component.FontSize = number;
                }
                else if (key == "selected")
                {
                    if (number < 0 || number > component.Items.Count)
                    {
                        problem = "Selected is 0 (none) or the number of an item, 1 to "
                            + component.Items.Count + ".";
                        return false;
                    }

                    component.Selected = number;
                }
                else if (key == "linewidth")
                {
                    component.LineWidth = number;
                }
                else if (key == "bitmapw")
                {
                    component.BitmapW = number;
                }
                else
                {
                    component.BitmapH = number;
                }

                if (component.TypeId == MdType.Shape
                    && (component.ShapeStyle == 1 || component.ShapeStyle == 5
                        || component.ShapeStyle == 6)
                    && (key == "width" || key == "height"))
                {
                    component.Width = number;
                    component.Height = number;
                    component.BitmapW = number;
                    component.BitmapH = number;
                }
            }
            else if (key == "text")
            {
                component.Text = component.Row.DollarBreak
                    ? text.Replace(LineMark, "\r\n")
                    : text;
            }
            else if (key == "tooltip")
            {
                component.Tooltip = text;
            }
            else if (key == "color" || key == "fontcolor" || key == "linecolor"
                || key == "fillcolor")
            {
                if (!ReadColor(text, out int colour))
                {
                    problem = "\"" + text + "\" is not a colour: a number, or a name such as"
                        + " red or BtnFace.";
                    return false;
                }

                if (key == "color")
                {
                    component.Color = colour;
                }
                else if (key == "fontcolor")
                {
                    component.FontColor = colour;
                }
                else if (key == "linecolor")
                {
                    component.LineColor = colour;
                }
                else
                {
                    component.FillColor = colour;
                }
            }
            else if (key == "fontname")
            {
                if (text.Trim().Length == 0)
                {
                    problem = "A font name is needed.";
                    return false;
                }

                component.FontName = text.Trim();
            }
            else if (key == "fontstyle")
            {
                component.FontStyle = ReadStyle(text);
            }
            else if (key == "alignment")
            {
                if (component.Row.Align == MdAlign.Check)
                {
                    component.Alignment =
                        Latin1.AsciiLower(text.Trim()) == "left" ? 1 : 0;
                }
                else if (Latin1.AsciiLower(text.Trim()) == "right")
                {
                    component.Alignment = 1;
                }
                else if (Latin1.AsciiLower(AsciiPrefix(text.Trim(), 4)) == "cent")
                {
                    component.Alignment = 2;
                }
                else
                {
                    component.Alignment = 0;
                }
            }
            else if (key == "checked")
            {
                document.SetChecked(component, Yes(text));
            }
            else if (key == "enabled")
            {
                component.Enabled = Yes(text);
            }
            else if (key == "visible")
            {
                component.Visible = Yes(text);
            }
            else if (key == "fixedw")
            {
                component.FixedW = Yes(text);
            }
            else if (key == "fixedh")
            {
                component.FixedH = Yes(text);
            }
            else if (key == "lineon")
            {
                component.LineOn = Yes(text);
            }
            else if (key == "fillon")
            {
                component.FillOn = Yes(text);
            }
            else if (key == "stretch")
            {
                component.Stretch = Yes(text);

                if (!component.Stretch)
                {
                    component.Width = component.BitmapW;
                    component.Height = component.BitmapH;
                }
            }
            else if (key == "shapestyle")
            {
                string trimmed = text.Trim();
                int style = trimmed.Length > 0
                    ? (int)EuoConversion.SToI64Def(trimmed.Substring(0, 1), 0, out _)
                    : 0;
                component.ShapeStyle = style;

                if (style == 1 || style == 5 || style == 6)
                {
                    component.Height = component.Width;
                    component.BitmapW = component.Width;
                    component.BitmapH = component.Width;
                }
            }
            else if (key == "transparency")
            {
                if (Latin1.AsciiLower(text.Trim()) == "none" || text.Trim().Length == 0)
                {
                    component.Transparency = -1;
                }
                else
                {
                    if (!WholeNumber(text, out int number) || number < 0 || number > 100)
                    {
                        problem = "Transparency is none or 0 to 100.";
                        return false;
                    }

                    component.Transparency = number;
                }
            }
            else if (key == "parent")
            {
                MdComponent parent = document.FindName(text.Trim());

                if (parent == null || !document.CanMoveTo(component, parent))
                {
                    problem = "\"" + text + "\" is not a form or a panel this can go into.";
                    return false;
                }

                document.MoveTo(component, parent);
                wholeDoc = true;
            }

            return true;
        }

        private static string AsciiPrefix(string text, int length)
        {
            return text.Length <= length ? text : text.Substring(0, length);
        }

        private static bool WholeNumber(string text, out int value)
        {
            long parsed = EuoConversion.SToI64Def(text, 0, out bool converted);
            value = (int)parsed;
            return converted && parsed >= int.MinValue && parsed <= int.MaxValue;
        }

        private static bool Yes(string text)
        {
            string value = Latin1.AsciiLower((text ?? string.Empty).Trim());
            return value == "yes" || value == "1" || value == "true";
        }
    }
}
