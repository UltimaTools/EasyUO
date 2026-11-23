// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using EasyUO.Common.Text;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// Port of <c>parser/EuoExpression.pas</c> (the original <c>TOldParser.Eval</c>): the script
    /// language's expression evaluator.
    ///
    /// This is deliberately **not** a recursive-descent parser. The original is an iterative,
    /// paren-scoped, six-fixed-precedence-pass algorithm that works destructively on the token
    /// list, collapsing "A op B" into one token and re-stringifying it so later passes see a plain
    /// number. That shape is preserved exactly, because rewriting it is the class of change the
    /// original author's guide warns breaks scripts in unpredictable ways.
    ///
    /// The behaviours that are easy to "fix" wrongly, and must not be:
    ///
    ///   - Brackets are found by taking the **first** ')' at or after the start, then the nearest
    ///     '(' before it -- the innermost pair, without ever building a tree.
    ///   - **Booleans are -1 (true) / 0 (false), not 1/0**, so a comparison result can be added to
    ///     a number.
    ///   - <c>=</c> and <c>&lt;&gt;</c> fall back to a case-insensitive string comparison when
    ///     either side is not a number; <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c> do
    ///     **not** -- they simply answer false. That asymmetry is real.
    ///   - <c>IN</c>/<c>NOTIN</c> test substring containment on the upper-cased forms: "A IN B"
    ///     means B contains A. An empty left side is contained in nothing (Pascal's Pos('' , s) is
    ///     0), so it makes IN false and NOTIN true.
    ///   - <c>&amp;&amp;</c> and <c>||</c> are raw 64-bit bitwise operations, which only behave
    ///     like logic because of the -1/0 encoding.
    ///   - Unary <c>!</c> is Pascal's **bitwise** NOT on 64 bits: it doubles as logical negation
    ///     only because -1 is all-ones and 0 is all-zeros. <c>!5</c> is -6, verbatim.
    ///   - <c>||</c> also matches the two bytes 0xA6 0xA6 (the codepage's "broken bar"), which the
    ///     source file used for the same operator -- not the ASCII spelling a second time.
    ///
    /// The evaluation is destructive: the evaluated range collapses to a single result token at
    /// <paramref name="first"/>, which is where the caller reads it.
    /// </summary>
    public static class Expression
    {
        /// <summary>
        /// Evaluates <paramref name="tokens"/> from <paramref name="first"/> to the end of the list
        /// (or to the next unconsumed ')'), leaving one numeric token at that index.
        /// </summary>
        public static void Eval(ParList tokens, int first)
        {
            int from;
            int to;
            bool end;

            do
            {
                // find brackets: the first ')' at/after first, then the nearest '(' before it
                to = -1;
                for (int i = first; i < tokens.Count; i++)
                {
                    if (tokens[i].StrU == ")")
                    {
                        to = i;
                        break;
                    }
                }

                from = -1;
                for (int i = to - 1; i >= first; i--)
                {
                    if (tokens[i].StrU == "(")
                    {
                        from = i;
                        break;
                    }
                }

                if (from == -1 || to == -1)
                {
                    from = first;
                    to = tokens.Count - 1;
                    end = true;
                }
                else
                {
                    tokens.Delete(to);
                    tokens.Delete(from);
                    to -= 2;
                    end = false;
                }

                // priority 5 (unary, right to left)
                for (int i = to; i > from; i--)
                {
                    int at = i - 1;

                    if (tokens[at].StrU == "!")
                    {
                        tokens[at + 1].Int = ~tokens[at + 1].Int;
                    }
                    else if (tokens[at].StrU == "ABS")
                    {
                        tokens[at + 1].Int = System.Math.Abs(tokens[at + 1].Int);
                    }
                    else
                    {
                        continue;
                    }

                    tokens.Delete(at);
                    to--;
                    CompleteInt(tokens[at]);
                }

                // priority 4: * / %
                for (int i = from; i < to - 1; i++)
                {
                    int at = i + 1;
                    bool collapsed = true;

                    if (tokens[at].StrU == "*")
                    {
                        tokens[at + 1].Int = tokens[at - 1].Int * tokens[at + 1].Int;
                    }
                    else if (tokens[at].StrU == "/")
                    {
                        tokens[at + 1].Int = tokens[at + 1].Int != 0
                            ? tokens[at - 1].Int / tokens[at + 1].Int
                            : 0;
                    }
                    else if (tokens[at].StrU == "%")
                    {
                        tokens[at + 1].Int = tokens[at + 1].Int != 0
                            ? tokens[at - 1].Int % tokens[at + 1].Int
                            : 0;
                    }
                    else
                    {
                        collapsed = false;
                    }

                    if (!collapsed)
                    {
                        continue;
                    }

                    int result = at - 1;
                    tokens.Delete(result);
                    tokens.Delete(result);
                    to -= 2;
                    CompleteInt(tokens[result]);
                    i = result - 1;   // the loop's i++ lands on the result
                }

                // priority 3: + -
                for (int i = from; i < to - 1; i++)
                {
                    int at = i + 1;
                    bool collapsed = true;

                    if (tokens[at].StrU == "+")
                    {
                        tokens[at + 1].Int = tokens[at - 1].Int + tokens[at + 1].Int;
                    }
                    else if (tokens[at].StrU == "-")
                    {
                        tokens[at + 1].Int = tokens[at - 1].Int - tokens[at + 1].Int;
                    }
                    else
                    {
                        collapsed = false;
                    }

                    if (!collapsed)
                    {
                        continue;
                    }

                    int result = at - 1;
                    tokens.Delete(result);
                    tokens.Delete(result);
                    to -= 2;
                    CompleteInt(tokens[result]);
                    i = result - 1;
                }

                // priority 2: comparisons and IN
                for (int i = from; i < to - 1; i++)
                {
                    int at = i + 1;
                    bool result;
                    string op = tokens[at].StrU;

                    if (op == "=")
                    {
                        result = tokens[at - 1].IntValid && tokens[at + 1].IntValid
                            ? tokens[at - 1].Int == tokens[at + 1].Int
                            : tokens[at - 1].StrU == tokens[at + 1].StrU;
                    }
                    else if (op == "<>")
                    {
                        result = tokens[at - 1].IntValid && tokens[at + 1].IntValid
                            ? tokens[at - 1].Int != tokens[at + 1].Int
                            : tokens[at - 1].StrU != tokens[at + 1].StrU;
                    }
                    else if (op == "<")
                    {
                        result = tokens[at - 1].IntValid && tokens[at + 1].IntValid
                            && tokens[at - 1].Int < tokens[at + 1].Int;
                    }
                    else if (op == ">")
                    {
                        result = tokens[at - 1].IntValid && tokens[at + 1].IntValid
                            && tokens[at - 1].Int > tokens[at + 1].Int;
                    }
                    else if (op == "<=" || op == "=<")
                    {
                        result = tokens[at - 1].IntValid && tokens[at + 1].IntValid
                            && tokens[at - 1].Int <= tokens[at + 1].Int;
                    }
                    else if (op == ">=" || op == "=>")
                    {
                        result = tokens[at - 1].IntValid && tokens[at + 1].IntValid
                            && tokens[at - 1].Int >= tokens[at + 1].Int;
                    }
                    else if (op == "IN")
                    {
                        result = Contains(tokens[at + 1].StrU, tokens[at - 1].StrU);
                    }
                    else if (op == "NOTIN")
                    {
                        result = !Contains(tokens[at + 1].StrU, tokens[at - 1].StrU);
                    }
                    else
                    {
                        continue;
                    }

                    tokens[at + 1].Int = result ? -1 : 0;

                    int collapsed = at - 1;
                    tokens.Delete(collapsed);
                    tokens.Delete(collapsed);
                    to -= 2;
                    CompleteInt(tokens[collapsed]);
                    i = collapsed - 1;
                }

                // priority 1: &&
                for (int i = from; i < to - 1; i++)
                {
                    int at = i + 1;
                    if (tokens[at].StrU != "&&")
                    {
                        continue;
                    }

                    tokens[at + 1].Int = tokens[at - 1].Int & tokens[at + 1].Int;

                    int collapsed = at - 1;
                    tokens.Delete(collapsed);
                    tokens.Delete(collapsed);
                    to -= 2;
                    CompleteInt(tokens[collapsed]);
                    i = collapsed - 1;
                }

                // priority 0: || (and the 0xA6 0xA6 spelling)
                for (int i = from; i < to - 1; i++)
                {
                    int at = i + 1;
                    if (tokens[at].StrU != "||" && tokens[at].StrU != "\u00A6\u00A6")
                    {
                        continue;
                    }

                    tokens[at + 1].Int = tokens[at - 1].Int | tokens[at + 1].Int;

                    int collapsed = at - 1;
                    tokens.Delete(collapsed);
                    tokens.Delete(collapsed);
                    to -= 2;
                    CompleteInt(tokens[collapsed]);
                    i = collapsed - 1;
                }
            }
            while (!end);
        }

        /// <summary>Pascal's Pos: an empty needle is in nothing, which C#'s IndexOf would not agree with.</summary>
        private static bool Contains(string haystack, string needle)
        {
            return needle.Length != 0 && haystack.IndexOf(needle, System.StringComparison.Ordinal) >= 0;
        }

        /// <summary>A numeric result as a token: the text, and both validity flags, refreshed.</summary>
        private static void CompleteInt(Par token)
        {
            token.Str = NumberText.IntToStr(token.Int);
            token.StrU = token.Str;
            token.IntValid = true;
            token.CardValid = token.Int >= 0;
        }
    }
}
