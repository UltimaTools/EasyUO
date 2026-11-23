// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Text;

namespace EasyUO.Common.Graphics
{
    /// <summary>
    /// VCL/LCL colour values as the scripting layer sees them: a 32-bit integer, not a
    /// <c>System.Drawing.Color</c>.
    ///
    /// Three encodings meet here, and keeping them straight is the whole point of this type:
    ///
    /// - A plain colour is <c>$00BBGGRR</c> (blue in the high byte), so <c>clRed</c> is
    ///   <c>$0000FF</c> and a numeric script value of 255 means red.
    /// - A system colour is <c>$80000000 or index</c> in LCL -- for example <c>clBtnFace</c> is
    ///   <c>$8000000F</c> -- and LCL resolves it with <c>GetSysColor</c>.
    /// - Delphi 7, whose numbers scripts save and menus write back, encoded the same system
    ///   colours as <c>$FF000000 or index</c>. <see cref="ColorToVcl"/> and
    ///   <see cref="ColorFromVcl"/> convert between the two, exactly as the Pascal menu layer
    ///   does, because a menu's stored colour value is script-visible.
    ///
    /// The named colours are the identifiers both Delphi 7 and LCL know: the twenty standard
    /// colours plus the Win32 system colours (<c>COLOR_SCROLLBAR</c> 0 through
    /// <c>COLOR_MENUHILIGHT</c> 30). LCL's extra non-Win32 aliases are not included; no EasyUO
    /// script can rely on them without breaking on the original Delphi 7 build.
    /// </summary>
    public static class VclColor
    {
        /// <summary><c>clBlack</c> and friends: <c>$00BBGGRR</c>.</summary>
        public const int Black = 0x000000;
        public const int Maroon = 0x000080;
        public const int Green = 0x008000;
        public const int Olive = 0x008080;
        public const int Navy = 0x800000;
        public const int Purple = 0x800080;
        public const int Teal = 0x808000;
        public const int Gray = 0x808080;
        public const int Silver = 0xC0C0C0;
        public const int Red = 0x0000FF;
        public const int Lime = 0x00FF00;
        public const int Yellow = 0x00FFFF;
        public const int Blue = 0xFF0000;
        public const int Fuchsia = 0xFF00FF;
        public const int Aqua = 0xFFFF00;
        public const int White = 0xFFFFFF;
        public const int MoneyGreen = 0xC0DCC0;
        public const int SkyBlue = 0xF0CAA6;
        public const int Cream = 0xF0FBFF;
        public const int MedGray = 0xA4A0A0;

        /// <summary><c>clNone</c> and <c>clDefault</c>: not colours, but names the menu accepts.</summary>
        public const int None = 0x1FFFFFFF;
        public const int Default = 0x20000000;

        /// <summary>The flag that marks a TColor as an index into <c>GetSysColor</c>.</summary>
        public const uint SystemColorFlag = 0x80000000u;

        /// <summary>The Delphi 7 flag for the same thing, which is what a script sees.</summary>
        public const uint DelphiSystemColorFlag = 0xFF000000u;

        private static readonly Dictionary<string, int> Names = BuildNames();

        /// <summary>
        /// <c>StringToColor('cl' + name)</c>, the way the interpreter resolves a colour argument:
        /// the name has no <c>cl</c> prefix here and case does not matter. Returns false for
        /// anything unknown, which is what the Pascal code catches as a conversion failure.
        /// </summary>
        public static bool TryParseName(string name, out int value)
        {
            value = 0;

            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return Names.TryGetValue(Latin1.AsciiLower(ByteString.Trim(name)), out value);
        }

        /// <summary>A system colour from its Win32 <c>COLOR_*</c> index, in LCL encoding.</summary>
        public static int FromSystemIndex(int index)
        {
            return unchecked((int)(SystemColorFlag | (uint)(index & 0xFF)));
        }

        /// <summary>True if <paramref name="value"/> is a system colour index rather than a plain colour.</summary>
        public static bool IsSystemColor(int value)
        {
            return ((uint)value & 0xFF000000u) == SystemColorFlag;
        }

        /// <summary>
        /// The system-colour index inside <paramref name="value"/>, for <c>GetSysColor</c>.
        /// Only meaningful when <see cref="IsSystemColor"/> is true.
        /// </summary>
        public static int SystemIndex(int value)
        {
            return value & 0xFF;
        }

        /// <summary>
        /// LCL colour to the value a script reads (port of <c>EuoMenuCommon.ColorToVcl</c>):
        /// system colours move their flag from <c>$80</c> to <c>$FF</c>, plain colours pass
        /// through untouched.
        /// </summary>
        public static int ColorToVcl(int color)
        {
            if (((uint)color & 0xFF000000u) == SystemColorFlag)
            {
                return unchecked((int)(DelphiSystemColorFlag | ((uint)color & 0xFFu)));
            }

            return color;
        }

        /// <summary>
        /// The reverse (port of <c>EuoMenuCommon.ColorFromVcl</c>): a script value becomes an LCL
        /// colour, with system colours relaxed back to the <c>$80</c> flag.
        /// </summary>
        public static int ColorFromVcl(int color)
        {
            if (((uint)color & 0xFFFFFF00u) == DelphiSystemColorFlag)
            {
                return unchecked((int)(SystemColorFlag | ((uint)color & 0xFFu)));
            }

            return color;
        }

        private static Dictionary<string, int> BuildNames()
        {
            // Keys are lower case: lookup lowercases the input, and Latin1.AsciiLower is the
            // only case folding allowed on byte strings.
            Dictionary<string, int> names = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                { "black", Black },
                { "maroon", Maroon },
                { "green", Green },
                { "olive", Olive },
                { "navy", Navy },
                { "purple", Purple },
                { "teal", Teal },
                { "gray", Gray },
                { "grey", Gray },
                { "silver", Silver },
                { "red", Red },
                { "lime", Lime },
                { "yellow", Yellow },
                { "blue", Blue },
                { "fuchsia", Fuchsia },
                { "aqua", Aqua },
                { "white", White },
                { "moneygreen", MoneyGreen },
                { "skyblue", SkyBlue },
                { "cream", Cream },
                { "medgray", MedGray },
                { "none", None },
                { "default", Default },
            };

            // Win32 system colours, in COLOR_* order. The indices are the Windows SDK's, which is
            // what both Delphi and LCL define their clXxx constants in terms of.
            AddSystem(names, "scrollbar", 0);
            AddSystem(names, "background", 1);
            AddSystem(names, "desktop", 1);
            AddSystem(names, "activecaption", 2);
            AddSystem(names, "inactivecaption", 3);
            AddSystem(names, "menu", 4);
            AddSystem(names, "window", 5);
            AddSystem(names, "windowframe", 6);
            AddSystem(names, "menutext", 7);
            AddSystem(names, "windowtext", 8);
            AddSystem(names, "captiontext", 9);
            AddSystem(names, "activeborder", 10);
            AddSystem(names, "inactiveborder", 11);
            AddSystem(names, "appworkspace", 12);
            AddSystem(names, "highlight", 13);
            AddSystem(names, "highlighttext", 14);
            AddSystem(names, "btnface", 15);
            AddSystem(names, "3dface", 15);
            AddSystem(names, "btnshadow", 16);
            AddSystem(names, "3dshadow", 16);
            AddSystem(names, "graytext", 17);
            AddSystem(names, "btntext", 18);
            AddSystem(names, "inactivecaptiontext", 19);
            AddSystem(names, "btnhighlight", 20);
            AddSystem(names, "3dhighlight", 20);
            AddSystem(names, "btnhilight", 20);
            AddSystem(names, "3ddkshadow", 21);
            AddSystem(names, "3dlight", 22);
            AddSystem(names, "infotext", 23);
            AddSystem(names, "infobk", 24);
            AddSystem(names, "hotlight", 26);
            AddSystem(names, "gradientactivecaption", 27);
            AddSystem(names, "gradientinactivecaption", 28);
            AddSystem(names, "menubar", 29);
            AddSystem(names, "menuhighlight", 30);

            return names;
        }

        private static void AddSystem(Dictionary<string, int> names, string name, int index)
        {
            names[name] = FromSystemIndex(index);
        }
    }
}
