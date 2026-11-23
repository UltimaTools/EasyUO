// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Text;

namespace EasyUO.Common.Interop
{
    /// <summary>
    /// The key-name table shared by <c>KEY</c> (<c>TUOCmd.GetVK</c>) and <c>ONHOTKEY</c>
    /// (<c>TStdCmd.GetVK</c>): the two Pascal routines were byte-identical, so the port keeps one
    /// copy here instead of a third.
    ///
    /// A single character is its own virtual-key code only when it is <c>A</c>..<c>Z</c> or
    /// <c>0</c>..<c>9</c>; <c>F1</c>..<c>F9</c> are arithmetic, while <c>F10</c>..<c>F12</c> must
    /// come from the table. Anything else answers 0.
    ///
    /// Casing is ASCII-only, like the Pascal <c>UpperCase</c>: a key name is ASCII by definition,
    /// and culture-aware casing would make a non-ASCII name behave differently here than it did
    /// there.
    /// </summary>
    public static class VirtualKeys
    {
        private static readonly string[] Names =
        {
            "F10", "F11", "F12", "ESC", "BACK", "TAB", "ENTER", "PAUSE", "CAPSLOCK", "SPACE",
            "PGUP", "PGDN", "END", "HOME", "LEFT", "RIGHT", "UP", "DOWN", "PRNSCR", "INSERT",
            "DELETE", "NUMLOCK", "SCROLLLOCK",
        };

        private static readonly uint[] Codes =
        {
            NativeMethods.VK_F10, NativeMethods.VK_F11, NativeMethods.VK_F12,
            NativeMethods.VK_ESCAPE, NativeMethods.VK_BACK, NativeMethods.VK_TAB,
            NativeMethods.VK_RETURN, NativeMethods.VK_PAUSE, NativeMethods.VK_CAPITAL,
            NativeMethods.VK_SPACE, NativeMethods.VK_PRIOR, NativeMethods.VK_NEXT,
            NativeMethods.VK_END, NativeMethods.VK_HOME, NativeMethods.VK_LEFT,
            NativeMethods.VK_RIGHT, NativeMethods.VK_UP, NativeMethods.VK_DOWN,
            NativeMethods.VK_SNAPSHOT, NativeMethods.VK_INSERT, NativeMethods.VK_DELETE,
            NativeMethods.VK_NUMLOCK, NativeMethods.VK_SCROLL,
        };

        /// <summary>The virtual-key code of a key name, 0 when it is not one.</summary>
        public static uint FromName(string key)
        {
            key = Latin1.AsciiUpper(key ?? string.Empty);

            uint result = 0;

            if (key.Length == 1)
            {
                char character = key[0];
                if ((character >= 'A' && character <= 'Z') || (character >= '0' && character <= '9'))
                {
                    result = character;
                }
            }

            if (key.Length == 2)
            {
                if (key[0] == 'F' && key[1] >= '1' && key[1] <= '9')
                {
                    result = (uint)(NativeMethods.VK_F1 + (key[1] - '1'));
                }
            }

            if (result == 0)
            {
                for (int i = 0; i < Names.Length; i++)
                {
                    if (key == Names[i])
                    {
                        result = Codes[i];
                    }
                }
            }

            return result;
        }
    }
}
