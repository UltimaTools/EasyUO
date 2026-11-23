// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.Graphics;
using EasyUO.Common.Text;
using EasyUO.Parser.Text;

namespace EasyUO.Menu
{
    public sealed partial class Menu16
    {
        private const int PtStr = 1;
        private const int PtInt = 2;
        private const int PtBool = 3;

        private const int PiAlignment = 0;
        private const int PiChecked = 1;
        private const int PiColor = 2;
        private const int PiEnabled = 3;
        private const int PiFontColor = 4;
        private const int PiFontName = 5;
        private const int PiFontSize = 6;
        private const int PiFontStyle = 7;
        private const int PiClientHeight = 8;
        private const int PiHeight = 9;
        private const int PiLeft = 10;
        private const int PiParent = 11;
        private const int PiCaption = 12;
        private const int PiText = 13;
        private const int PiTooltip = 14;
        private const int PiTop = 15;
        private const int PiVisible = 16;
        private const int PiClientWidth = 17;
        private const int PiWidth = 18;

        private const int MtDefault = 0x400;

        /// <summary>
        /// Does a control of <paramref name="kind"/> have <paramref name="property"/>? The
        /// designer's type table asks this instead of copying the masks, so a new property in
        /// the table reaches the designer without a second list to keep in step.
        /// </summary>
        public static bool KindHasProperty(int kind, string property)
        {
            for (int i = 0; i < Props.Length; i++)
            {
                if (Latin1.AsciiLower(Props[i].Name) == Latin1.AsciiLower(property)
                    && (Props[i].Mask & kind) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The registry's controls in creation order, for the designer's importer.</summary>
        public int RegistryCount
        {
            get { return items.Count; }
        }

        /// <summary>The registered name at <paramref name="index"/> (already lower-case).</summary>
        public string RegistryName(int index)
        {
            return items[index].Name;
        }

        /// <summary>The control at <paramref name="index"/>.</summary>
        public Control RegistryControl(int index)
        {
            return items[index].Control;
        }

        /// <summary>The <c>MT_*</c> kind at <paramref name="index"/>.</summary>
        public int RegistryKind(int index)
        {
            return items[index].Kind;
        }

        private sealed class PropRow
        {
            public string Name;
            public int Id;
            public int Type;
            public int Mask;
        }

        private static readonly PropRow[] Props =
        {
            new PropRow { Name = "alignment", Id = PiAlignment, Type = PtInt, Mask = 0x464 },
            new PropRow { Name = "checked", Id = PiChecked, Type = PtBool, Mask = 0x060 },
            new PropRow { Name = "color", Id = PiColor, Type = PtInt, Mask = 0x5FF | MtMemo },
            new PropRow { Name = "enabled", Id = PiEnabled, Type = PtBool, Mask = 0x3FF | MtMemo },
            new PropRow { Name = "fontcolor", Id = PiFontColor, Type = PtInt, Mask = 0x5FC | MtMemo },
            new PropRow { Name = "fontname", Id = PiFontName, Type = PtStr, Mask = 0x5FC | MtMemo },
            new PropRow { Name = "fontsize", Id = PiFontSize, Type = PtInt, Mask = 0x5FC | MtMemo },
            new PropRow { Name = "fontstyle", Id = PiFontStyle, Type = PtInt, Mask = 0x5FC | MtMemo },
            new PropRow { Name = "height", Id = PiClientHeight, Type = PtInt, Mask = MtForm },
            new PropRow { Name = "height", Id = PiHeight, Type = PtInt, Mask = 0x3FE | MtMemo },
            new PropRow { Name = "left", Id = PiLeft, Type = PtInt, Mask = 0x3FF | MtMemo },
            new PropRow { Name = "parent", Id = PiParent, Type = PtStr, Mask = 0x7FE | MtMemo },
            new PropRow { Name = "text", Id = PiCaption, Type = PtStr, Mask = 0x06D },
            new PropRow { Name = "text", Id = PiText, Type = PtStr, Mask = MtEdit | MtMemo },
            new PropRow { Name = "tooltip", Id = PiTooltip, Type = PtStr, Mask = 0x3FF | MtMemo },
            new PropRow { Name = "top", Id = PiTop, Type = PtInt, Mask = 0x3FF | MtMemo },
            new PropRow { Name = "visible", Id = PiVisible, Type = PtBool, Mask = 0x3FF | MtMemo },
            new PropRow { Name = "width", Id = PiClientWidth, Type = PtInt, Mask = MtForm },
            new PropRow { Name = "width", Id = PiWidth, Type = PtInt, Mask = 0x3FE | MtMemo },
        };

        private string strRes = string.Empty;

        /// <summary>
        /// A WinForms ComboBox fixes its own height from the font. 1.6's TComboBox does not, so
        /// keep the script's requested height and answer GETPROP from it; the visual height stays
        /// the system one.
        /// </summary>
        private readonly Dictionary<Control, int> comboHeights = new Dictionary<Control, int>();

        private static int FindProp(string name, int kind)
        {
            string key = Latin1.AsciiLower(name);

            for (int i = 0; i < Props.Length; i++)
            {
                if (Props[i].Name == key && (Props[i].Mask & kind) != 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private int GetProp(
            Item item, Control control, int kind, string propertyName, out int intValue, out bool boolValue)
        {
            intValue = 0;
            boolValue = false;

            int row = FindProp(propertyName, kind);
            if (row < 0)
            {
                return 0;
            }

            switch (Props[row].Id)
            {
                case PiAlignment:
                    if (kind == MtDefault)
                    {
                        intValue = defaults.Alignment;
                    }
                    else if (control is CheckBox || control is RadioButton)
                    {
                        intValue = (int)(control.Tag ?? 0);
                        if (kind == MtCheck)
                        {
                            intValue = SwapAlign(intValue);
                        }
                    }
                    else if (control is Label label)
                    {
                        intValue = label.TextAlign == ContentAlignment.TopRight
                            ? 1
                            : label.TextAlign == ContentAlignment.TopCenter ? 2 : 0;
                    }

                    break;

                case PiChecked:
                    if (control is RadioButton radio)
                    {
                        boolValue = radio.Checked;
                    }
                    else if (control is CheckBox check)
                    {
                        boolValue = check.Checked;
                    }

                    break;

                case PiColor:
                    intValue = kind == MtDefault
                        ? defaults.Colour
                        : MenuImages.ToVcl(control.BackColor);
                    break;

                case PiEnabled:
                    boolValue = control == null || control.Enabled;
                    break;

                case PiFontColor:
                    intValue = kind == MtDefault
                        ? defaults.FontColour
                        : MenuImages.ToVcl(control.ForeColor);
                    break;

                case PiFontName:
                    strRes = kind == MtDefault ? defaults.Font.Name : control.Font.Name;
                    break;

                case PiFontSize:
                    intValue = (int)Math.Round(
                        kind == MtDefault ? defaults.Font.Size : control.Font.Size);
                    break;

                case PiFontStyle:
                    intValue = StyleToInt(kind == MtDefault ? defaults.Font.Style : control.Font.Style);
                    break;

                case PiClientHeight:
                    intValue = control is Form formHeight
                        && clientSizes.TryGetValue(formHeight, out Size storedHeight)
                        ? storedHeight.Height
                        : control is Form currentHeight ? currentHeight.ClientSize.Height : 0;
                    break;

                case PiHeight:
                    intValue = control == null
                        ? 0
                        : control is ComboBox && comboHeights.TryGetValue(control, out int comboHeight)
                            ? comboHeight
                            : control.Height;
                    break;

                case PiLeft:
                    intValue = control == null ? 0 : control.Left;
                    break;

                case PiParent:
                    // NameOf fails for an unregistered parent (a duplicate form, a surface
                    // panel, a deleted default parent). The original leaves the previous StrRes
                    // in place then, which is why a later GETPROP can answer an older name.
                    string parentName = RegisteredNameOf(
                        kind == MtDefault ? defaults.Parent : ParentOf(control));
                    if (parentName.Length > 0)
                    {
                        strRes = parentName;
                    }

                    break;

                case PiCaption:
                    strRes = CaptionOf(item, control);
                    break;

                case PiText:
                    if (control is MenuMemo memo)
                    {
                        strRes = EuoConversion.ReplaceStr(
                            EuoConversion.ReplaceStr(memo.Text, "\r\n", "$"), "\n", "$");
                    }
                    else if (control is TextBox edit)
                    {
                        strRes = edit.Text;
                    }

                    break;

                case PiTooltip:
                    strRes = control != null && tooltips.TryGetValue(control, out string tip)
                        ? tip
                        : string.Empty;
                    break;

                case PiTop:
                    intValue = control == null ? 0 : control.Top;
                    break;

                case PiVisible:
                    if (kind == MtDefault)
                    {
                        boolValue = true;
                    }
                    else if (control is Form form)
                    {
                        // A window's own shown/hidden state, not a child control's.
                        boolValue = visibility.TryGetValue(form, out bool formVisible)
                            ? formVisible
                            : form.Visible;
                    }
                    else if (control != null)
                    {
                        // VCL's C.Visible is the control's own flag; a label in a hidden form
                        // still reads visible. Only an explicit setprop changes it.
                        boolValue = !visibility.TryGetValue(control, out bool own) || own;
                    }

                    break;

                case PiClientWidth:
                    intValue = control is Form formWidth
                        && clientSizes.TryGetValue(formWidth, out Size storedWidth)
                        ? storedWidth.Width
                        : control is Form currentWidth ? currentWidth.ClientSize.Width : 0;
                    break;

                case PiWidth:
                    intValue = control == null ? 0 : control.Width;
                    break;
            }

            return Props[row].Type;
        }

        private void SetProp(
            Item item, Control control, int kind, string propertyName, string stringValue, long intValue)
        {
            int row = FindProp(propertyName, kind);
            if (row < 0)
            {
                return;
            }

            int value = unchecked((int)intValue);
            bool flag = intValue != 0;

            switch (Props[row].Id)
            {
                case PiAlignment:
                    if (kind == MtDefault)
                    {
                        defaults.Alignment = value;
                    }
                    else if (control is CheckBox || control is RadioButton)
                    {
                        control.Tag = kind == MtCheck ? SwapAlign(value) : value;
                        ApplyCheckAlignment(control);
                    }
                    else if (control is Label label && value >= 0 && value <= 2)
                    {
                        label.TextAlign = value == 0
                            ? ContentAlignment.TopLeft
                            : value == 1 ? ContentAlignment.TopRight : ContentAlignment.TopCenter;
                    }

                    break;

                case PiChecked:
                    if (control is RadioButton radio)
                    {
                        radio.Checked = flag;
                    }
                    else if (control is CheckBox check)
                    {
                        check.Checked = flag;
                    }

                    break;

                case PiColor:
                    if (kind == MtDefault)
                    {
                        defaults.Colour = value;
                    }
                    else
                    {
                        control.BackColor = MenuImages.ToColor(value);
                    }

                    break;

                case PiEnabled:
                    if (control != null)
                    {
                        control.Enabled = flag;
                    }

                    break;

                case PiFontColor:
                    if (kind == MtDefault)
                    {
                        defaults.FontColour = value;
                    }
                    else
                    {
                        control.ForeColor = MenuImages.ToColor(value);
                    }

                    break;

                case PiFontName:
                    if (kind == MtDefault)
                    {
                        defaults.Font = new Font(stringValue, defaults.Font.Size, defaults.Font.Style);
                    }
                    else
                    {
                        control.Font = new Font(stringValue, control.Font.Size, control.Font.Style);
                    }

                    break;

                case PiFontSize:
                    if (kind == MtDefault)
                    {
                        defaults.Font = new Font(defaults.Font.Name, value, defaults.Font.Style);
                    }
                    else
                    {
                        control.Font = new Font(control.Font.Name, value, control.Font.Style);
                    }

                    break;

                case PiFontStyle:
                    if (kind == MtDefault)
                    {
                        defaults.Font = new Font(
                            defaults.Font.Name, defaults.Font.Size, IntToStyle(value));
                    }
                    else
                    {
                        control.Font = new Font(control.Font.Name, control.Font.Size, IntToStyle(value));
                    }

                    break;

                case PiClientHeight:
                    if (control is Form formHeight)
                    {
                        int height = Math.Max(33, value);
                        formHeight.ClientSize = new Size(formHeight.ClientSize.Width, height);
                        clientSizes[formHeight] = new Size(formHeight.ClientSize.Width, height);
                    }

                    break;

                case PiHeight:
                    if (control is ComboBox)
                    {
                        comboHeights[control] = value;
                    }
                    else if (control != null)
                    {
                        control.Height = Math.Max(0, value);
                    }

                    break;

                case PiLeft:
                    if (control != null)
                    {
                        control.Left = value;
                    }

                    break;

                case PiParent:
                    if (kind == MtDefault)
                    {
                        Control target = FindCtrl(stringValue);
                        if (target != null)
                        {
                            SetDefaultParent(target);
                        }
                    }
                    else
                    {
                        Reparent(control, stringValue);
                    }

                    break;

                case PiCaption:
                    SetCaption(item, control, stringValue);
                    break;

                case PiText:
                    if (control is MenuMemo memo)
                    {
                        memo.Text = EuoConversion.ReplaceStr(stringValue, "$", "\r\n");
                    }
                    else if (control is TextBox edit)
                    {
                        edit.Text = stringValue;
                    }

                    break;

                case PiTooltip:
                    if (control != null)
                    {
                        tooltips[control] = stringValue;
                    }

                    break;

                case PiTop:
                    if (control != null)
                    {
                        control.Top = value;
                    }

                    break;

                case PiVisible:
                    if (control != null)
                    {
                        visibility[control] = flag;
                        control.Visible = flag;
                    }

                    break;

                case PiClientWidth:
                    if (control is Form formWidth)
                    {
                        int width = Math.Max(130, value);
                        formWidth.ClientSize = new Size(width, formWidth.ClientSize.Height);
                        clientSizes[formWidth] = new Size(width, formWidth.ClientSize.Height);
                    }

                    break;

                case PiWidth:
                    if (control != null)
                    {
                        control.Width = Math.Max(0, value);
                    }

                    break;
            }
        }

        private void ShowRes(int type, int intValue, bool boolValue)
        {
            if (type == PtStr)
            {
                menuRes = strRes;
            }
            else if (type == PtInt)
            {
                menuRes = NumberText.IntToStr(intValue);
            }
            else if (type == PtBool)
            {
                menuRes = boolValue ? "-1" : "0";
            }
        }

        private void PushDef()
        {
            Defaults copy = new Defaults();
            copy.Alignment = 0;
            copy.Colour = defaults.Colour;
            copy.FontColour = defaults.FontColour;
            copy.Font = new Font(defaults.Font.Name, defaults.Font.Size, defaults.Font.Style);
            copy.Parent = defaults.Parent;
            defaultStack.Add(copy);
        }

        private void PopDef()
        {
            if (defaultStack.Count == 0)
            {
                return;
            }

            Defaults first = defaultStack[0];
            defaultStack.RemoveAt(0);
            defaults = first;
        }

        private static int SwapAlign(int value)
        {
            if (value == 0)
            {
                return 1;
            }

            if (value == 1)
            {
                return 0;
            }

            return value;
        }

        private static void ApplyCheckAlignment(Control control)
        {
            ContentAlignment alignment = (int)(control.Tag ?? 0) == 0
                ? ContentAlignment.MiddleLeft
                : ContentAlignment.MiddleRight;

            if (control is RadioButton radio)
            {
                radio.TextAlign = alignment;
            }
            else if (control is CheckBox check)
            {
                check.TextAlign = alignment;
            }
        }

        private static int StyleToInt(FontStyle style)
        {
            int value = 0;

            if ((style & FontStyle.Bold) != 0)
            {
                value |= 1;
            }

            if ((style & FontStyle.Italic) != 0)
            {
                value |= 2;
            }

            if ((style & FontStyle.Underline) != 0)
            {
                value |= 4;
            }

            if ((style & FontStyle.Strikeout) != 0)
            {
                value |= 8;
            }

            return value;
        }

        private static FontStyle IntToStyle(int value)
        {
            FontStyle style = FontStyle.Regular;

            if ((value & 1) != 0)
            {
                style |= FontStyle.Bold;
            }

            if ((value & 2) != 0)
            {
                style |= FontStyle.Italic;
            }

            if ((value & 4) != 0)
            {
                style |= FontStyle.Underline;
            }

            if ((value & 8) != 0)
            {
                style |= FontStyle.Strikeout;
            }

            return style;
        }

        private static Control ParentOf(Control control)
        {
            if (control == null)
            {
                return null;
            }

            if (control.Parent is Panel panel && panel.Parent is MenuForm menuForm
                && panel == menuForm.Surface)
            {
                return menuForm;
            }

            return control.Parent;
        }

        /// <summary>The default parent's registered/fallback name, for the designer and tests.</summary>
        public string DefaultParentName
        {
            get { return NameOf(defaults.Parent); }
        }

        /// <summary>
        /// The control a script sees as this control's parent: a form, not the borderless
        /// surface panel its controls actually live on.
        /// </summary>
        public static Control ScriptParent(Control control)
        {
            return ParentOf(control);
        }

        private string NameOf(Control control)
        {
            if (control == null)
            {
                return string.Empty;
            }

            Item item = Find(control);
            if (item != null)
            {
                return item.Name;
            }

            return fallbackNames.TryGetValue(control, out string name) ? name : string.Empty;
        }

        /// <summary>
        /// The original NameOf: only controls still in the registry have names. The fallback map
        /// exists for the designer; a duplicate form or a deleted default parent is nameless to
        /// a script, which is what makes GETPROP parent keep its previous string result.
        /// </summary>
        private string RegisteredNameOf(Control control)
        {
            Item item = control == null ? null : Find(control);
            return item != null ? item.Name : string.Empty;
        }

        private string CaptionOf(Item item, Control control)
        {
            if (item != null && item.HasRaw)
            {
                return item.RawText;
            }

            return control == null ? string.Empty : control.Text;
        }

        private void Reparent(Control control, string targetName)
        {
            if (control == null)
            {
                return;
            }

            Control target = FindCtrl(targetName);
            if (target == null)
            {
                return;
            }

            if (target is Label)
            {
                return;
            }

            Control container = target is MenuForm form ? form.Surface : target;

            for (Control up = container; up != null; up = up.Parent)
            {
                if (up == control)
                {
                    return;
                }
            }

            control.Parent = container;
        }
    }
}
