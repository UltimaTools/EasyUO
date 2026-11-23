// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// The interpreter's <c>GetCmd</c> for one line, and the block scanner's <c>EuoLineCmd</c>:
    /// the first token of the trimmed line, upper-cased, cut at the first space, tab or semicolon.
    ///
    /// It lives on its own because two features that must agree with the interpreter about what a
    /// line's command is read it without running anything: the block scanner (editor folding and
    /// Format Script) and the jump-target lookup behind Ctrl+click. A brace counts as a command
    /// only when it is that first token, which is what this answers.
    /// </summary>
    public static class LineCommand
    {
        public static string Of(string line)
        {
            string text = Latin1.AsciiUpper((line ?? string.Empty).Trim());

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\t' || text[i] == ' ' || text[i] == ';')
                {
                    return text.Substring(0, i);
                }
            }

            return text;
        }
    }
}
