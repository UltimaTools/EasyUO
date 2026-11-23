// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.Text;
using EasyUO.Parser.Script;
using EasyUO.Parser.Text;

namespace EasyUO.Menu
{
    public sealed partial class Menu15
    {
        /// <summary>
        /// The MENU command itself, moved here from the interpreter so the 1.5 logic owns its
        /// parsing and the interface has one <c>Run</c> entry. The argument checks, the burst
        /// boundaries and the order of the branches are the Pascal MenuProcSync's.
        /// </summary>
        private void RunCore(ParList line)
        {
            if (line.Count < 2)
            {
                return;
            }

            string sub = line[1].StrU;

            if (sub == "REFORGE")
            {
                return;
            }

            if (sub == "SET")
            {
                BurstJoin();
            }
            else if (sub != "SHOW" && sub != "HIDE" && sub != "HIDEEUO"
                && sub != "GET" && sub != "GETNUM" && sub != "ACTIVATE")
            {
                BurstBegin();
            }

            if (sub == "SHOW")
            {
                if (line.Count >= 4 && line[2].IntValid && line[3].IntValid)
                {
                    Form.Left = (int)line[2].Int;
                    Form.Top = (int)line[3].Int;
                }

                Form.Show();
                BurstFlush();
            }
            else if (sub == "HIDE")
            {
                BurstFlush();
                Form.Close();
            }
            else if (sub == "HIDEEUO")
            {
                BurstFlush();
                Form.HideEUO();
            }
            else if (sub == "CLEAR")
            {
                Clear();
            }
            else if (sub == "DELETE")
            {
                if (line.Count > 2)
                {
                    Delete(line[2].Str);
                }
            }
            else if (sub == "ACTIVATE")
            {
                if (line.Count > 2)
                {
                    Activate(line[2].Str);
                }
            }
            else if (sub == "GET")
            {
                if (line.Count > 2)
                {
                    Get(line[2].Str);
                }
            }
            else if (sub == "GETNUM")
            {
                if (line.Count < 3)
                {
                    return;
                }

                Get(line[2].Str);
                if (!EuoConversion.IsNumber(MenuRes) && line.Count > 3)
                {
                    MenuRes = line[3].Str;
                }
            }
            else if (sub == "SET")
            {
                if (line.Count > 2)
                {
                    Set(line[2].Str, GetParStr(line, 3));
                }
            }
            else if (sub == "WINDOW")
            {
                Window(line);
            }
            else if (sub == "FONT")
            {
                RunFont(line);
            }
            else if (sub == "TEXT")
            {
                if (line.Count >= 5 && line[3].IntValid && line[4].IntValid)
                {
                    TextCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int, GetParStr(line, 5));
                }
            }
            else if (sub == "BUTTON")
            {
                if (line.Count >= 7
                    && line[3].IntValid && line[4].IntValid
                    && line[5].CardValid && line[6].CardValid)
                {
                    ButtonCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, (int)line[6].Int, GetParStr(line, 7));
                }
            }
            else if (sub == "EDIT")
            {
                if (line.Count >= 6
                    && line[3].IntValid && line[4].IntValid && line[5].CardValid)
                {
                    EditCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, GetParStr(line, 6));
                }
            }
            else if (sub == "MEMO")
            {
                if (line.Count >= 7
                    && line[3].IntValid && line[4].IntValid
                    && line[5].CardValid && line[6].CardValid)
                {
                    MemoCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, (int)line[6].Int, GetParStr(line, 7));
                }
            }
            else if (sub == "CHECK")
            {
                if (line.Count >= 8
                    && line[3].IntValid && line[4].IntValid
                    && line[5].CardValid && line[6].CardValid && line[7].IntValid)
                {
                    CheckCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, (int)line[6].Int, line[7].Int != 0,
                        GetParStr(line, 8));
                }
            }
            else if (sub == "SHAPE")
            {
                Shape(line);
            }
            else if (sub == "COMBO" || sub == "LIST")
            {
                ComboList(sub, line);
            }
            else if (sub == "IMAGE")
            {
                Image(line);
            }
            else if (sub == "TEST")
            {
                Test();
            }
        }

        private void Window(ParList line)
        {
            if (line.Count < 3)
            {
                return;
            }

            if (line[2].StrU == "SIZE")
            {
                if (line.Count >= 5 && line[3].CardValid && line[4].CardValid)
                {
                    Form.ClientSize = new Size((int)line[3].Int, (int)line[4].Int);
                }
            }
            else if (line[2].StrU == "COLOR")
            {
                if (line.Count >= 4)
                {
                    int colour = EuoConversion.SToCol(line[3].Str, out bool converted);
                    if (converted)
                    {
                        Form.BackColor = MenuImages.ToColor(colour);
                    }
                }
            }
            else if (line[2].StrU == "TITLE")
            {
                Form.Text = GetParStr(line, 3);
            }
            else if (line[2].StrU == "TRANSPARENT")
            {
                if (line.Count > 3 && line[3].CardValid && line[3].Int < 101)
                {
                    Form.SetTransparency((byte)(line[3].Int * 235 / 100 + 20));
                }
            }
        }

        private void Shape(ParList line)
        {
            if (line.Count < 13
                || !(line[3].IntValid && line[4].IntValid)
                || !(line[5].IntValid && line[6].IntValid)
                || !(line[7].CardValid && line[8].CardValid)
                || !(line[9].CardValid && line[11].CardValid))
            {
                return;
            }

            int lineColour = EuoConversion.SToCol(line[10].Str, out bool lineConverted);
            if (!lineConverted)
            {
                return;
            }

            int fillColour = EuoConversion.SToCol(line[12].Str, out bool fillConverted);
            if (!fillConverted)
            {
                return;
            }

            ShapeCreate(
                line[2].Str, (int)line[3].Int, (int)line[4].Int,
                (int)line[5].Int, (int)line[6].Int,
                (int)line[7].Int, (int)line[8].Int, (int)line[9].Int, lineColour,
                (int)line[11].Int, fillColour);
        }

        private void ComboList(string sub, ParList line)
        {
            if (line.Count < 3)
            {
                return;
            }

            if (line[2].StrU == "ADD")
            {
                if (line.Count >= 4)
                {
                    ComboListAdd(line[3].Str, GetParStr(line, 4));
                }
            }
            else if (line[2].StrU == "SELECT")
            {
                if (line.Count >= 5 && line[4].IntValid)
                {
                    ComboListSelect(line[3].Str, (int)line[4].Int);
                }
            }
            else if (line[2].StrU == "CLEAR")
            {
                if (line.Count >= 4)
                {
                    ComboListClear(line[3].Str);
                }
            }
            else if (line[2].StrU == "CREATE")
            {
                if (line.Count < 7
                    || !(line[4].IntValid && line[5].IntValid)
                    || !line[6].CardValid)
                {
                    return;
                }

                if (sub == "COMBO")
                {
                    ComboCreate(
                        line[3].Str, (int)line[4].Int, (int)line[5].Int, (int)line[6].Int);
                }

                if (line.Count < 8 || !line[7].CardValid)
                {
                    return;
                }

                if (sub == "LIST")
                {
                    ListCreate(
                        line[3].Str, (int)line[4].Int, (int)line[5].Int,
                        (int)line[6].Int, (int)line[7].Int);
                }
            }
        }

        private void Image(ParList line)
        {
            if (line.Count < 6 || !(line[4].IntValid && line[5].IntValid))
            {
                return;
            }

            if (line[2].StrU == "POS")
            {
                if (line.Count > 7)
                {
                    if (line[6].IntValid && line[7].IntValid)
                    {
                        ImagePos(
                            line[3].Str, (int)line[4].Int, (int)line[5].Int,
                            (int)line[6].Int, (int)line[7].Int);
                    }
                }
                else
                {
                    ImagePos(line[3].Str, (int)line[4].Int, (int)line[5].Int);
                }
            }

            if (line.Count < 7)
            {
                return;
            }

            if (line[2].StrU == "PIX")
            {
                int colour = EuoConversion.SToCol(line[6].Str, out bool converted);
                if (converted)
                {
                    ImagePix(line[3].Str, (int)line[4].Int, (int)line[5].Int, colour);
                }
            }

            if (line[2].StrU == "FLOODFILL")
            {
                int colour = EuoConversion.SToCol(line[6].Str, out bool converted);
                if (converted)
                {
                    ImageFloodFill(line[3].Str, (int)line[4].Int, (int)line[5].Int, colour);
                }
            }

            if (line[2].StrU == "PIXLINE")
            {
                ImagePixLine(line[3].Str, (int)line[4].Int, (int)line[5].Int, line[6].Str);
            }

            if (line[2].StrU == "FILE")
            {
                ImageFile(line[3].Str, (int)line[4].Int, (int)line[5].Int, line[6].Str);
            }

            if (line.Count < 8 || !(line[6].IntValid && line[7].IntValid))
            {
                return;
            }

            if (line[2].StrU == "CREATE")
            {
                ImageCreate(
                    line[3].Str, (int)line[4].Int, (int)line[5].Int,
                    (int)line[6].Int, (int)line[7].Int);
            }

            if (line.Count < 9)
            {
                return;
            }

            int lineColour = EuoConversion.SToCol(line[8].Str, out bool lineConverted);
            if (!lineConverted)
            {
                return;
            }

            if (line[2].StrU == "LINE")
            {
                if (line.Count > 9 && line[9].IntValid)
                {
                    ImageLine(
                        line[3].Str, (int)line[4].Int, (int)line[5].Int,
                        (int)line[6].Int, (int)line[7].Int, lineColour, (int)line[9].Int);
                }
                else
                {
                    ImageLine(
                        line[3].Str, (int)line[4].Int, (int)line[5].Int,
                        (int)line[6].Int, (int)line[7].Int, lineColour);
                }
            }

            if (line.Count < 10)
            {
                return;
            }

            int width = 1;
            if (line.Count > 10 && line[10].IntValid)
            {
                width = (int)line[10].Int;
            }

            if (line[2].StrU == "ELLIPSE")
            {
                ImageEllipse(
                    line[3].Str, (int)line[4].Int, (int)line[5].Int,
                    (int)line[6].Int, (int)line[7].Int, lineColour, line[9].Int != 0, width);
            }

            if (line[2].StrU == "RECTANGLE")
            {
                ImageRectangle(
                    line[3].Str, (int)line[4].Int, (int)line[5].Int,
                    (int)line[6].Int, (int)line[7].Int, lineColour, line[9].Int != 0, width);
            }
        }

        private void RunFont(ParList line)
        {
            if (line.Count < 3)
            {
                return;
            }

            if (line[2].StrU == "NAME")
            {
                if (line.Count > 3)
                {
                    FontName = GetParStr(line, 3);
                }
            }
            else if (line[2].StrU == "ALIGN")
            {
                if (line.Count < 4)
                {
                    return;
                }

                if (line[3].StrU == "LEFT")
                {
                    FontAlign = HorizontalAlignment.Left;
                }

                if (line[3].StrU == "RIGHT")
                {
                    FontAlign = HorizontalAlignment.Right;
                }

                if (line[3].StrU == "CENTER")
                {
                    FontAlign = HorizontalAlignment.Center;
                }
            }
            else if (line[2].StrU == "SIZE")
            {
                if (line.Count > 3 && line[3].CardValid)
                {
                    FontSize = (int)line[3].Int;
                }
            }
            else if (line[2].StrU == "COLOR")
            {
                if (line.Count >= 4)
                {
                    int colour = EuoConversion.SToCol(line[3].Str, out bool converted);
                    if (converted)
                    {
                        FontColor = colour;
                    }
                }
            }
            else if (line[2].StrU == "BGCOLOR")
            {
                if (line.Count >= 4)
                {
                    int colour = EuoConversion.SToCol(line[3].Str, out bool converted);
                    if (converted)
                    {
                        FontBG = colour;
                    }
                }
            }
            else if (line[2].StrU == "STYLE")
            {
                FontStyle = System.Drawing.FontStyle.Regular;

                if (line.Count < 4)
                {
                    return;
                }

                string style = line[3].StrU;
                if (style.IndexOf('B') >= 0)
                {
                    FontStyle |= System.Drawing.FontStyle.Bold;
                }

                if (style.IndexOf('I') >= 0)
                {
                    FontStyle |= System.Drawing.FontStyle.Italic;
                }

                if (style.IndexOf('U') >= 0)
                {
                    FontStyle |= System.Drawing.FontStyle.Underline;
                }

                if (style.IndexOf('S') >= 0)
                {
                    FontStyle |= System.Drawing.FontStyle.Strikeout;
                }
            }
            else if (line[2].StrU == "TRANSPARENT")
            {
                if (line.Count > 3 && line[3].IntValid)
                {
                    FontTrans = line[3].Int != 0;
                }
            }
        }

        private static string GetParStr(ParList line, int first)
        {
            string result = string.Empty;

            for (int i = first; i < line.Count; i++)
            {
                result += line[i].Str + " ";
            }

            return ByteString.Trim(result);
        }
    }
}
