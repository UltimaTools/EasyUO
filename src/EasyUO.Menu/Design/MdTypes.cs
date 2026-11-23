// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.Common.Text;

namespace EasyUO.Menu.Design
{
    /// <summary>
    /// The MENU Designer's type, property and sub-command tables (a port of the Pascal
    /// <c>mdtypes.pas</c>; docs/menu-designer.md, sections 3.4 and 8).
    ///
    /// Keeping up with 1.6 MENU syntax: a new control kind is a new <see cref="MdType"/> row,
    /// its creating line in the generator and importer, its tests and its documentation
    /// section. A new 1.6 property is a new <see cref="MdTypeRow"/> mask lookup; the masks
    /// themselves stay in <see cref="Menu16"/>'s own table. A new sub-command goes in one of
    /// the three lists below.
    /// </summary>
    public static class MdTypes
    {
        /// <summary>What 1.6 gives every new control (TMenu16.ResetDefault).</summary>
        public const string DefaultFontName = "Arial";

        /// <summary>The default font size.</summary>
        public const int DefaultFontSize = 10;

        /// <summary>The default font colour, <c>clBlack</c>.</summary>
        public const int DefaultFontColour = 0;

        /// <summary><c>clBtnFace</c> as a Delphi 7 number, which is what a script reads.</summary>
        public const int DefaultColour = -16777201;

        /// <summary>The main window's name; form0 exists at a script's start.</summary>
        public const string Form0Name = "form0";

        /// <summary>The main window's initial title.</summary>
        public const string Form0Title = "EUO Menu";

        /// <summary>
        /// The version the designer writes into its header. It matches <c>#ReforgedVer</c>'s
        /// default in the interpreter until a build stamps its own.
        /// </summary>
        public static readonly string ReforgedVersion = EasyUO.Common.ReforgedVersion.Value;

        /// <summary>The sub-commands the generator writes and the importer reads.</summary>
        public static readonly string[] SubsWritten =
        {
            "FORM", "PANEL", "TEXT", "BUTTON", "EDIT", "MEMO", "CHECK", "RADIO", "COMBO", "LIST",
            "SHAPE", "IMAGE", "WINDOW", "FONT", "SETDEF", "SETPROP", "SHOW", "DELETE",
        };

        /// <summary>The sub-commands the importer reads but the generator never writes.</summary>
        public static readonly string[] SubsRead =
        {
            "HIDE", "CLEAR", "PUSHDEF", "POPDEF", "SET",
        };

        /// <summary>What a running script reads; the importer reports the line and leaves it out.</summary>
        public static readonly string[] SubsRuntime =
        {
            "GET", "GETNUM", "GETPROP", "GETDEF", "ACTIVATE",
        };

        /// <summary>Removed in EasyUO 1.6; the importer reports them.</summary>
        public static readonly string[] SubsRemoved =
        {
            "HIDEEUO", "TEST", "FONT TRANSPARENT", "IMAGE PIXLINE",
        };

        /// <summary>The type table, in <see cref="MdType"/> order.</summary>
        public static readonly MdTypeRow[] Rows =
        {
            new MdTypeRow
            {
                Name = "form", Kind = Menu16.KindForm,
                Create = "menu form {name} {x} {y} {w} {h} {text}",
                W = MdSize.Line, H = MdSize.Line, DefW = 200, DefH = 100,
                Container = true, HasText = true,
            },
            new MdTypeRow
            {
                Name = "panel", Kind = Menu16.KindPanel,
                Create = "menu panel {name} {x} {y} {w} {h}",
                W = MdSize.Line, H = MdSize.Line, DefW = 120, DefH = 60,
                Container = true,
            },
            new MdTypeRow
            {
                Name = "text", Kind = Menu16.KindText,
                Create = "menu text {name} {x} {y} {text}",
                W = MdSize.Auto, H = MdSize.Auto, DefW = 40, DefH = 16,
                DollarBreak = true, HasText = true, Align = MdAlign.Text,
            },
            new MdTypeRow
            {
                Name = "button", Kind = Menu16.KindButton,
                Create = "menu button {name} {x} {y} {w} {h} {text}",
                W = MdSize.Line, H = MdSize.Line, DefW = 80, DefH = 25,
                HasText = true,
            },
            new MdTypeRow
            {
                Name = "edit", Kind = Menu16.KindEdit,
                Create = "menu edit {name} {x} {y} {w} {text}",
                W = MdSize.Line, H = MdSize.Auto, DefW = 100, DefH = 24,
                HasText = true,
            },
            new MdTypeRow
            {
                Name = "memo", Kind = Menu16.KindMemo,
                Create = "menu memo {name} {x} {y} {w} {h} {text}",
                W = MdSize.Line, H = MdSize.Line, DefW = 150, DefH = 60,
                DollarBreak = true, HasText = true, Reforged = true,
            },
            new MdTypeRow
            {
                Name = "check", Kind = Menu16.KindCheck,
                Create = "menu check {name} {x} {y} {w} {h} {checked} {text}",
                W = MdSize.Line, H = MdSize.Line, DefW = 100, DefH = 20,
                HasText = true, Align = MdAlign.Check,
            },
            new MdTypeRow
            {
                Name = "radio", Kind = Menu16.KindRadio,
                Create = "menu radio {name} {x} {y} {w} {h} {checked} {text}",
                W = MdSize.Line, H = MdSize.Line, DefW = 100, DefH = 20,
                HasText = true, Align = MdAlign.Check,
            },
            new MdTypeRow
            {
                Name = "combo", Kind = Menu16.KindCombo,
                Create = "menu combo create {name} {x} {y} {w}",
                W = MdSize.Line, H = MdSize.Auto, DefW = 100, DefH = 24,
                Items = true,
            },
            new MdTypeRow
            {
                Name = "list", Kind = Menu16.KindList,
                Create = "menu list create {name} {x} {y} {w} {h}",
                W = MdSize.Line, H = MdSize.Line, DefW = 100, DefH = 80,
                Items = true,
            },
            new MdTypeRow
            {
                Name = "image", Kind = Menu16.KindImage,
                Create = "menu image create {name} {x} {y} {bw} {bh}",
                W = MdSize.Line, H = MdSize.Line, DefW = 64, DefH = 64,
                Drawing = true,
            },
            new MdTypeRow
            {
                Name = "shape", Kind = Menu16.KindImage,
                Create = "menu shape {name} {x} {y} {bw} {bh} {style} {linetype} {linewidth}"
                    + " {linecolor} {filltype} {fillcolor}",
                W = MdSize.Line, H = MdSize.Line, DefW = 50, DefH = 50,
            },
        };

        /// <summary>One row per property name in <see cref="Menu16"/>'s table.</summary>
        public static readonly MdPropRow[] Props =
        {
            new MdPropRow { Name = "alignment", Caption = "Alignment", Editor = MdEditor.Align },
            new MdPropRow { Name = "checked", Caption = "Checked", Editor = MdEditor.Bool },
            new MdPropRow { Name = "color", Caption = "Colour", Editor = MdEditor.Color },
            new MdPropRow { Name = "enabled", Caption = "Enabled", Editor = MdEditor.Bool },
            new MdPropRow { Name = "fontcolor", Caption = "Font colour", Editor = MdEditor.Color },
            new MdPropRow { Name = "fontname", Caption = "Font", Editor = MdEditor.FontName },
            new MdPropRow { Name = "fontsize", Caption = "Font size", Editor = MdEditor.Int },
            new MdPropRow { Name = "fontstyle", Caption = "Font style", Editor = MdEditor.FontStyle },
            new MdPropRow { Name = "height", Caption = "Height", Editor = MdEditor.Int },
            new MdPropRow { Name = "left", Caption = "Left", Editor = MdEditor.Int },
            new MdPropRow { Name = "parent", Caption = "Parent", Editor = MdEditor.Parent },
            new MdPropRow { Name = "text", Caption = "Text", Editor = MdEditor.Text },
            new MdPropRow { Name = "tooltip", Caption = "Tooltip", Editor = MdEditor.Text },
            new MdPropRow { Name = "top", Caption = "Top", Editor = MdEditor.Int },
            new MdPropRow { Name = "visible", Caption = "Visible", Editor = MdEditor.Bool },
            new MdPropRow { Name = "width", Caption = "Width", Editor = MdEditor.Int },
        };

        /// <summary>The type row of <paramref name="type"/>.</summary>
        public static MdTypeRow Row(MdType type)
        {
            return Rows[(int)type];
        }

        /// <summary>A palette label or a row name, case-insensitively.</summary>
        public static bool TypeByName(string name, out MdType type)
        {
            for (int i = 0; i < Rows.Length; i++)
            {
                if (Latin1.AsciiLower(Rows[i].Name) == Latin1.AsciiLower(name))
                {
                    type = (MdType)i;
                    return true;
                }
            }

            type = MdType.Form;
            return false;
        }

        /// <summary>The property's index in <see cref="Props"/>, or -1.</summary>
        public static int PropIndex(string name)
        {
            for (int i = 0; i < Props.Length; i++)
            {
                if (Latin1.AsciiLower(Props[i].Name) == Latin1.AsciiLower(name))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Does a control of this type have the property, according to
        /// <see cref="Menu16"/>'s own table?
        /// </summary>
        public static bool TypeHasProp(MdType type, string property)
        {
            return Menu16.KindHasProperty(Row(type).Kind, property);
        }

        /// <summary>Is <paramref name="value"/> in <paramref name="list"/>, ignoring case?</summary>
        public static bool InList(string value, string[] list)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (Latin1.AsciiLower(list[i]) == Latin1.AsciiLower(value))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The controls the designer's palette offers.</summary>
    public enum MdType
    {
        Form,
        Panel,
        Text,
        Button,
        Edit,
        Memo,
        Check,
        Radio,
        Combo,
        List,
        Image,
        Shape,
    }

    /// <summary>How one of a type's sizes reaches the script.</summary>
    public enum MdSize
    {
        /// <summary>On the creating line.</summary>
        Line,

        /// <summary>The control sizes itself; a fixed size is written with setprop.</summary>
        Auto,

        /// <summary>The control sizes itself, and the designer does not fix it.</summary>
        Fit,
    }

    /// <summary>What the <c>alignment</c> property means for a type.</summary>
    public enum MdAlign
    {
        None,

        /// <summary>0 left, 1 right, 2 centre, as setdef alignment and getprop read it.</summary>
        Text,

        /// <summary>0 text right of the box, 1 text left: setdef alignment before creating.</summary>
        Check,
    }

    /// <summary>How a property is edited in the inspector.</summary>
    public enum MdEditor
    {
        Text,
        Int,
        Bool,
        Color,
        FontName,
        FontStyle,
        Align,
        Parent,
    }

    /// <summary>One control type's generator and palette row.</summary>
    public sealed class MdTypeRow
    {
        /// <summary>Palette label, start of new names, heading on the components page.</summary>
        public string Name;

        /// <summary><see cref="Menu16"/>'s <c>MT_*</c> kind.</summary>
        public int Kind;

        /// <summary>The creating line, with <c>{field}</c> placeholders.</summary>
        public string Create;

        /// <summary>How the width reaches the script.</summary>
        public MdSize W;

        /// <summary>How the height reaches the script.</summary>
        public MdSize H;

        /// <summary>The size of a new one.</summary>
        public int DefW;

        /// <summary>The height of a new one.</summary>
        public int DefH;

        /// <summary>Forms and panels: the default parent becomes it.</summary>
        public bool Container;

        /// <summary>Combos and lists: items and a selection.</summary>
        public bool Items;

        /// <summary>Images: drawing operations.</summary>
        public bool Drawing;

        /// <summary>A <c>'$'</c> in its text is a line break.</summary>
        public bool DollarBreak;

        /// <summary>The creating line ends with a text.</summary>
        public bool HasText;

        /// <summary>What the <c>alignment</c> property means for this type.</summary>
        public MdAlign Align;

        /// <summary>A Reforged addition: real EasyUO 1.6 ignores the line.</summary>
        public bool Reforged;
    }

    /// <summary>One inspector property.</summary>
    public sealed class MdPropRow
    {
        /// <summary>The name in <see cref="Menu16"/>'s table (<c>getprop</c>/<c>setprop</c>).</summary>
        public string Name;

        /// <summary>The inspector label.</summary>
        public string Caption;

        /// <summary>The editor kind.</summary>
        public MdEditor Editor;
    }
}
