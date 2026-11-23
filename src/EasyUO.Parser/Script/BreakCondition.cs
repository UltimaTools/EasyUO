// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoBreakCondition.pas</c> (a port addition): evaluates a conditional
    /// breakpoint's condition text.
    ///
    /// Deliberately a simple, restricted grammar rather than the real expression language: exactly
    /// one comparison,
    ///
    /// <code>
    ///   &lt;#var-or-%var-or-*var-or-!var&gt; &lt;op&gt; &lt;literal&gt;
    /// </code>
    ///
    /// with one of <c>=</c>, <c>&lt;&gt;</c>, <c>&gt;</c>, <c>&lt;</c>, <c>&gt;=</c>, <c>&lt;=</c>.
    /// That is a scope decision, not a shortcut: the real evaluator only runs on a token list built
    /// from the script's own line buffer, and feeding it a user-typed string would mean either
    /// injecting a fake line into the live script (risking the GOTO/GOSUB and frame bookkeeping) or
    /// adding a second parsing path. "Has this variable reached that value yet" is the real case,
    /// and this grammar covers it.
    ///
    /// The variable is read through <see cref="VarLookup"/>, which handles every variable kind the
    /// same way script code does.
    ///
    /// Comparison: numeric when both sides parse as integers, else case-insensitive text. A literal
    /// may be quoted to force the text comparison even when it looks numeric (<c>%code = "007"</c>);
    /// the quotes are stripped, not compared.
    ///
    /// Operator detection is a plain substring search in a longest-first order, not a tokenizer, so
    /// <c>&gt;=</c> is never split as <c>&gt;</c> followed by <c>=</c>. A quoted literal that
    /// itself contains an operator can therefore be mis-read; that is accepted, since realistic
    /// conditions are short numeric tests.
    ///
    /// A malformed or unparseable condition answers **true** (always break): if the condition
    /// cannot be understood it is safer to stop and let the user notice than to silently never
    /// trigger a breakpoint that looks active.
    /// </summary>
    public static class BreakCondition
    {
        /// <summary>The condition's variable, by name as the script wrote it.</summary>
        public delegate string VarLookup(string name);

        /// <summary>Longest first: <c>&gt;=</c> and <c>&lt;=</c> must be found before the bare characters they contain.</summary>
        private static readonly string[] Operators = { "<>", ">=", "<=", "=", ">", "<" };

        public static bool Eval(VarLookup lookup, string condition)
        {
            string text = (condition ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                return true;
            }

            string op = string.Empty;
            int at = -1;

            for (int i = 0; i < Operators.Length; i++)
            {
                at = text.IndexOf(Operators[i], StringComparison.Ordinal);
                if (at >= 0)
                {
                    op = Operators[i];
                    break;
                }
            }

            if (at < 0)
            {
                return true;
            }

            string variable = text.Substring(0, at).Trim();
            string literal = text.Substring(at + op.Length).Trim();

            if (variable.Length == 0 || literal.Length == 0)
            {
                return true;
            }

            char sigil = variable[0];
            if (sigil != '#' && sigil != '%' && sigil != '*' && sigil != '!')
            {
                return true;
            }

            string value = lookup(variable);

            if (literal.Length >= 2 && literal[0] == '"' && literal[literal.Length - 1] == '"')
            {
                literal = literal.Substring(1, literal.Length - 2);
            }

            if (TryNumber(value, out long left) && TryNumber(literal, out long right))
            {
                switch (op)
                {
                    case "=":
                        return left == right;
                    case "<>":
                        return left != right;
                    case ">":
                        return left > right;
                    case "<":
                        return left < right;
                    case ">=":
                        return left >= right;
                    default:
                        return left <= right;
                }
            }

            int order = string.Compare(value, literal, StringComparison.InvariantCultureIgnoreCase);
            switch (op)
            {
                case "=":
                    return order == 0;
                case "<>":
                    return order != 0;
                case ">":
                    return order > 0;
                case "<":
                    return order < 0;
                case ">=":
                    return order >= 0;
                default:
                    return order <= 0;
            }
        }

        /// <summary>The language's number parsing: decimal, or hexadecimal after <c>$</c> / <c>0x</c>.</summary>
        private static bool TryNumber(string text, out long value)
        {
            value = EasyUO.Parser.Text.EuoConversion.SToI64Def(text, 0, out bool converted);
            return converted;
        }
    }
}
