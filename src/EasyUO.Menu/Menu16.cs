// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Thread = System.Threading.Thread;
using System.Windows.Forms;
using EasyUO.Common.Graphics;
using EasyUO.Common.Text;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Script;
using EasyUO.Parser.Text;

namespace EasyUO.Menu
{
    /// <summary>
    /// Port of <c>parser/EuoMenu16.pas</c>'s <c>TMenu16</c>: the EasyUO 1.6 MENU logic. The
    /// control registry is the binary's TObjMgr (names lower-case, first registration wins,
    /// unregistered controls are kept and freed with the interpreter), and the command syntax is
    /// TOldParser.MenuProc's.
    ///
    /// This slice implements the controls, the command parser and the GET/SET answers. The
    /// compiled property table (GETPROP/SETPROP/GETDEF/SETDEF) and the golden geometry replay are
    /// the next slice; those commands are accepted and leave the defaults alone for now.
    /// </summary>
    public sealed partial class Menu16 : IMenuEngine
    {
        private const int MtForm = 0x001;
        private const int MtPanel = 0x002;
        private const int MtText = 0x004;
        private const int MtButton = 0x008;
        private const int MtEdit = 0x010;
        private const int MtCheck = 0x020;
        private const int MtRadio = 0x040;
        private const int MtCombo = 0x080;
        private const int MtList = 0x100;
        private const int MtImage = 0x200;
        private const int MtMemo = 0x800;

        // The same kinds under names the designer may use: its type table is keyed by them.
        public const int KindForm = MtForm;
        public const int KindPanel = MtPanel;
        public const int KindText = MtText;
        public const int KindButton = MtButton;
        public const int KindEdit = MtEdit;
        public const int KindCheck = MtCheck;
        public const int KindRadio = MtRadio;
        public const int KindCombo = MtCombo;
        public const int KindList = MtList;
        public const int KindImage = MtImage;
        public const int KindMemo = MtMemo;

        private sealed class Item
        {
            public string Name;
            public Control Control;
            public int Kind;
            public string RawText;
            public bool HasRaw;
        }

        private readonly Dictionary<Control, string> fallbackNames = new Dictionary<Control, string>();

        private sealed class Defaults
        {
            public int Alignment;
            public int Colour = VclColor.ColorToVcl(VclColor.FromSystemIndex(15));
            public int FontColour = VclColor.Black;
            public Font Font = new Font("Arial", 10f);
            public Control Parent;
        }

        private readonly List<Item> items = new List<Item>();
        private readonly List<Control> created = new List<Control>();
        private readonly List<Defaults> defaultStack = new List<Defaults>();
        private readonly Dictionary<Control, bool> visibility = new Dictionary<Control, bool>();
        private readonly Dictionary<Control, string> tooltips = new Dictionary<Control, string>();
        private readonly Dictionary<Form, Size> clientSizes = new Dictionary<Form, Size>();
        private readonly MenuForm dispatcher;
        private readonly int uiThreadId;

        private Defaults defaults = new Defaults();
        private Control protect;
        private string menuButton = string.Empty;
        private string menuRes = string.Empty;

        public Menu16()
        {
            dispatcher = new MenuForm();
            dispatcher.CreateControl();
            dispatcher.Visible = false;

            // See Menu15: without a handle on the constructing thread, the first command would
            // create the window on the script thread and the UI thread would deadlock invoking
            // back into it.
            uiThreadId = Thread.CurrentThread.ManagedThreadId;
            _ = dispatcher.Handle;   // force the window handle onto this thread
        }

        private bool OnUiThread
        {
            get { return Thread.CurrentThread.ManagedThreadId == uiThreadId; }
        }

        public string MenuButton
        {
            get
            {
                return !OnUiThread
                    ? (string)dispatcher.Invoke(new Func<string>(delegate { return menuButton; }))
                    : menuButton == "form0" ? "CLOSED" : menuButton;
            }

            set
            {
                if (!OnUiThread)
                {
                    dispatcher.Invoke(new Action(delegate { menuButton = value ?? string.Empty; }));
                }
                else
                {
                    menuButton = value ?? string.Empty;
                }
            }
        }

        public string MenuRes
        {
            get
            {
                return !OnUiThread
                    ? (string)dispatcher.Invoke(new Func<string>(delegate { return menuRes; }))
                    : menuRes;
            }

            set
            {
                if (!OnUiThread)
                {
                    dispatcher.Invoke(new Action(delegate { menuRes = value ?? string.Empty; }));
                }
                else
                {
                    menuRes = value ?? string.Empty;
                }
            }
        }

        public void Start()
        {
            Ui(delegate
            {
                ClearMenu();
                menuRes = string.Empty;
                FormCreate("form0", 100, 100, 295, 170, "EUO Menu");
            });
        }

        public void Stop()
        {
            Ui(delegate
            {
                ClearMenu();
                menuRes = string.Empty;
            });
        }

        public void Dispose()
        {
            Ui(delegate
            {
                ClearMenu();
                dispatcher.Dispose();
            });
        }

        public void Run(ParList line)
        {
            if (!OnUiThread)
            {
                ParList copy = Clone(line);
                dispatcher.Invoke(new Action(delegate { RunCore(copy); }));
            }
            else
            {
                RunCore(line);
            }
        }

        private void RunCore(ParList line)
        {
            if (line.Count < 2)
            {
                return;
            }

            string sub = line[1].StrU;

            if (sub == "SHOW")
            {
                MenuForm form = Form0();
                if (form == null)
                {
                    return;
                }

                if (line.Count >= 4 && line[2].IntValid && line[3].IntValid)
                {
                    form.Left = (int)line[2].Int;
                    form.Top = (int)line[3].Int;
                }

                visibility[form] = true;
                form.Show();
                form.TopMost = true;
            }
            else if (sub == "HIDE")
            {
                MenuForm form = Form0();
                if (form != null)
                {
                    visibility[form] = false;
                    form.Hide();
                }
            }
            else if (sub == "HIDEEUO")
            {
                MenuForm form = Form0();
                if (form != null)
                {
                    form.HideEUO();
                }
            }
            else if (sub == "CLEAR")
            {
                MenuClear();
            }
            else if (sub == "DELETE")
            {
                if (line.Count > 2)
                {
                    Delete(FindCtrl(line[2].Str));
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
                if (!EuoConversion.IsNumber(menuRes) && line.Count > 3)
                {
                    menuRes = line[3].Str;
                }
            }
            else if (sub == "SET")
            {
                if (line.Count > 2)
                {
                    SetValue(line[2].Str, Rest(line, 3));
                }
            }
            else if (sub == "GETPROP")
            {
                if (line.Count > 3)
                {
                    Item item = Find(line[2].Str);
                    if (item != null)
                    {
                        int value;
                        bool flag;
                        ShowRes(
                            GetProp(item, item.Control, item.Kind, line[3].Str, out value, out flag),
                            value, flag);
                    }
                }
            }
            else if (sub == "SETPROP")
            {
                if (line.Count > 4)
                {
                    Item item = Find(line[2].Str);
                    if (item != null)
                    {
                        SetProp(item, item.Control, item.Kind, line[3].Str, Rest(line, 4), line[4].Int);
                    }
                }
            }
            else if (sub == "PUSHDEF")
            {
                PushDef();
            }
            else if (sub == "POPDEF")
            {
                PopDef();
            }
            else if (sub == "GETDEF")
            {
                if (line.Count > 2)
                {
                    int value;
                    bool flag;
                    ShowRes(
                        GetProp(null, null, 0x400, line[2].Str, out value, out flag), value, flag);
                }
            }
            else if (sub == "SETDEF")
            {
                if (line.Count > 3)
                {
                    SetProp(null, null, 0x400, line[2].Str, Rest(line, 3), line[3].Int);
                }
            }
            else if (sub == "WINDOW")
            {
                RunWindow(line);
            }
            else if (sub == "FONT")
            {
                RunFont(line);
            }
            else if (sub == "FORM")
            {
                if (line.Count >= 7
                    && line[3].IntValid && line[4].IntValid
                    && line[5].IntValid && line[6].IntValid)
                {
                    FormCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, (int)line[6].Int, Rest(line, 7));
                }
            }
            else if (sub == "PANEL")
            {
                if (line.Count >= 7
                    && line[3].IntValid && line[4].IntValid
                    && line[5].IntValid && line[6].IntValid)
                {
                    PanelCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, (int)line[6].Int);
                }
            }
            else if (sub == "TEXT")
            {
                if (line.Count >= 5 && line[3].IntValid && line[4].IntValid)
                {
                    TextCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        EuoConversion.ReplaceStr(Rest(line, 5), "$", "\r\n"));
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
                        (int)line[5].Int, (int)line[6].Int, Rest(line, 7));
                }
            }
            else if (sub == "EDIT")
            {
                if (line.Count >= 6
                    && line[3].IntValid && line[4].IntValid && line[5].CardValid)
                {
                    EditCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, Rest(line, 6));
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
                        (int)line[5].Int, (int)line[6].Int, Rest(line, 7));
                }
            }
            else if (sub == "CHECK" || sub == "RADIO")
            {
                if (line.Count >= 8
                    && line[3].IntValid && line[4].IntValid
                    && line[5].CardValid && line[6].CardValid && line[7].IntValid)
                {
                    CheckCreate(
                        line[2].Str, (int)line[3].Int, (int)line[4].Int,
                        (int)line[5].Int, (int)line[6].Int, line[7].Int != 0,
                        Rest(line, 8), sub == "RADIO");
                }
            }
            else if (sub == "LIST" || sub == "COMBO")
            {
                RunList(sub, line);
            }
            else if (sub == "SHAPE")
            {
                RunShape(line);
            }
            else if (sub == "IMAGE")
            {
                if (line[2].StrU == "CREATE"
                    && line.Count >= 8
                    && line[4].IntValid && line[5].IntValid
                    && line[6].CardValid && line[7].CardValid)
                {
                    ImageCreate(
                        line[3].Str, (int)line[4].Int, (int)line[5].Int,
                        (int)line[6].Int, (int)line[7].Int);
                }

                RunImage(line);
            }
        }

        private void RunWindow(ParList line)
        {
            MenuForm form = Form0();
            if (form == null || line.Count < 3)
            {
                return;
            }

            if (line[2].StrU == "SIZE")
            {
                if (line.Count >= 5 && line[3].CardValid && line[4].CardValid)
                {
                    form.ClientSize = new Size(
                        Math.Max(MinimumClientWidth, (int)line[3].Int),
                        Math.Max(MinimumClientHeight, (int)line[4].Int));
                    clientSizes[form] = form.ClientSize;
                }
            }
            else if (line[2].StrU == "COLOR")
            {
                if (line.Count >= 4)
                {
                    int colour = EuoConversion.SToCol(line[3].Str, out bool converted);
                    if (converted)
                    {
                        form.BackColor = MenuImages.ToColor(colour);
                    }
                }
            }
            else if (line[2].StrU == "TITLE")
            {
                form.Text = Rest(line, 3);
            }
            else if (line[2].StrU == "TRANSPARENT")
            {
                if (line.Count > 3 && line[3].CardValid && line[3].Int < 101)
                {
                    form.SetTransparency((byte)(line[3].Int * 235 / 100 + 20));
                }
            }
        }

        private void RunFont(ParList line)
        {
            if (line.Count < 3)
            {
                return;
            }

            if (line[2].StrU == "NAME" && line.Count > 3)
            {
                defaults.Font = new Font(
                    Rest(line, 3), defaults.Font.Size, defaults.Font.Style);
            }
            else if (line[2].StrU == "ALIGN" && line.Count >= 4)
            {
                if (line[3].StrU == "LEFT")
                {
                    defaults.Alignment = 0;
                }

                if (line[3].StrU == "RIGHT")
                {
                    defaults.Alignment = 1;
                }

                if (line[3].StrU == "CENTER")
                {
                    defaults.Alignment = 2;
                }
            }
            else if (line[2].StrU == "SIZE" && line.Count > 3 && line[3].CardValid)
            {
                defaults.Font = new Font(
                    defaults.Font.Name, (float)line[3].Int, defaults.Font.Style);
            }
            else if (line[2].StrU == "COLOR" && line.Count >= 4)
            {
                int colour = EuoConversion.SToCol(line[3].Str, out bool converted);
                if (converted)
                {
                    defaults.Font = new Font(
                        defaults.Font.Name, defaults.Font.Size, defaults.Font.Style);
                    // Font colour is per control in WinForms; keep it in the defaults object.
                    defaults.FontColour = VclColor.ColorToVcl(colour);
                }
            }
            else if (line[2].StrU == "BGCOLOR" && line.Count >= 4)
            {
                int colour = EuoConversion.SToCol(line[3].Str, out bool converted);
                if (converted)
                {
                    defaults.Colour = VclColor.ColorToVcl(colour);
                }
            }
            else if (line[2].StrU == "STYLE")
            {
                FontStyle style = System.Drawing.FontStyle.Regular;
                if (line.Count >= 4)
                {
                    string value = line[3].StrU;
                    if (value.IndexOf('B') >= 0)
                    {
                        style |= System.Drawing.FontStyle.Bold;
                    }

                    if (value.IndexOf('I') >= 0)
                    {
                        style |= System.Drawing.FontStyle.Italic;
                    }

                    if (value.IndexOf('U') >= 0)
                    {
                        style |= System.Drawing.FontStyle.Underline;
                    }

                    if (value.IndexOf('S') >= 0)
                    {
                        style |= System.Drawing.FontStyle.Strikeout;
                    }
                }

                defaults.Font = new Font(defaults.Font.Name, defaults.Font.Size, style);
            }
        }

        private void RunList(string sub, ParList line)
        {
            if (line.Count < 3)
            {
                return;
            }

            if (line[2].StrU == "CREATE")
            {
                if (sub == "LIST")
                {
                    if (line.Count >= 8
                        && line[4].IntValid && line[5].IntValid
                        && line[6].CardValid && line[7].CardValid)
                    {
                        ListCreate(
                            line[3].Str, (int)line[4].Int, (int)line[5].Int,
                            (int)line[6].Int, (int)line[7].Int);
                    }
                }
                else if (line.Count >= 7
                    && line[4].IntValid && line[5].IntValid && line[6].CardValid)
                {
                    ComboCreate(
                        line[3].Str, (int)line[4].Int, (int)line[5].Int, (int)line[6].Int);
                }
            }

            if (line.Count < 4)
            {
                return;
            }

            if (line[2].StrU == "ADD")
            {
                ComboListAdd(line[3].Str, Rest(line, 4));
            }
            else if (line[2].StrU == "CLEAR")
            {
                ComboListClear(line[3].Str);
            }
            else if (line[2].StrU == "SELECT" && line.Count > 4 && line[4].IntValid)
            {
                ComboListSelect(line[3].Str, (int)line[4].Int);
            }
        }

        private void RunShape(ParList line)
        {
            if (line.Count < 13
                || !(line[3].IntValid && line[4].IntValid)
                || !(line[5].CardValid && line[6].CardValid && line[7].CardValid)
                || !(line[8].CardValid && line[9].CardValid && line[11].CardValid))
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
                (int)line[5].Int, (int)line[6].Int, (int)line[7].Int,
                (int)line[9].Int, lineColour, fillColour,
                line[8].Int != 1, line[11].Int == 7);
        }

        private void RunImage(ParList line)
        {
            if (line.Count < 6 || !(line[4].IntValid && line[5].IntValid))
            {
                return;
            }

            Control control = FindCtrl(line[3].Str);
            if (control == null)
            {
                return;
            }

            PictureBox image = control as PictureBox;
            if (image == null)
            {
                return;
            }

            if (line[2].StrU == "POS")
            {
                image.Left = (int)line[4].Int;
                image.Top = (int)line[5].Int;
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
                    MenuImages.Pix((Bitmap)image.Image, (int)line[4].Int, (int)line[5].Int, colour);
                    image.Refresh();
                }
            }

            if (line[2].StrU == "FLOODFILL")
            {
                int colour = EuoConversion.SToCol(line[6].Str, out bool converted);
                if (converted)
                {
                    MenuImages.FloodFill(
                        (Bitmap)image.Image, (int)line[4].Int, (int)line[5].Int, colour);
                    image.Refresh();
                }
            }

            if (line[2].StrU == "FILE")
            {
                MenuImages.File(
                    (Bitmap)image.Image, (int)line[4].Int, (int)line[5].Int, line[6].Str);
                image.Refresh();
            }

            if (line.Count < 8 || !(line[6].CardValid && line[7].CardValid))
            {
                return;
            }

            if (line[2].StrU == "POS")
            {
                image.Width = (int)line[6].Int;
                image.Height = (int)line[7].Int;
                image.SizeMode = PictureBoxSizeMode.StretchImage;
            }

            if (line.Count < 9)
            {
                return;
            }

            int lineColour2 = EuoConversion.SToCol(line[8].Str, out bool lineConverted);
            if (!lineConverted)
            {
                return;
            }

            int width = 1;
            if (line[2].StrU == "LINE")
            {
                if (line.Count > 9 && line[9].CardValid)
                {
                    width = (int)line[9].Int;
                }

                MenuImages.Line(
                    (Bitmap)image.Image, (int)line[4].Int, (int)line[5].Int,
                    (int)line[6].Int, (int)line[7].Int, lineColour2, width);
                image.Refresh();
            }

            if (line.Count < 10)
            {
                return;
            }

            if (line[2].StrU == "ELLIPSE")
            {
                MenuImages.Ellipse(
                    (Bitmap)image.Image, (int)line[4].Int, (int)line[5].Int,
                    (int)line[6].Int, (int)line[7].Int, lineColour2, line[9].Int != 0, width);
                image.Refresh();
            }

            if (line[2].StrU == "RECTANGLE")
            {
                MenuImages.Rectangle(
                    (Bitmap)image.Image, (int)line[4].Int, (int)line[5].Int,
                    (int)line[6].Int, (int)line[7].Int, lineColour2, line[9].Int != 0, width);
                image.Refresh();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Creation and registry.

        /// <summary>
        /// The smallest client size 1.6 keeps: Windows' track minimum less its frame. The
        /// reference build (96 dpi, its single-border frame) made these 130x20, which is also
        /// what the golden recording shows; the constants keep the port machine-independent.
        /// </summary>
        private const int MinimumClientWidth = 130;

        /// <summary>The smallest client height, 130x20's height.</summary>
        private const int MinimumClientHeight = 20;

        private void FormCreate(string name, int x, int y, int width, int height, string caption)
        {
            MenuForm form = new MenuForm();
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.Left = x;
            form.Top = y;

            // A tiny or negative size clamps up to 1.6's minimum client size before the
            // 10-pixel frame allowance is added.
            form.ClientSize = new Size(
                Math.Max(MinimumClientWidth, Math.Max(0, width) + 10),
                Math.Max(MinimumClientHeight, Math.Max(0, height) + 10));
            clientSizes[form] = form.ClientSize;
            form.Text = caption;
            form.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                e.Cancel = true;
                form.Hide();
                menuButton = "form0";
            };

            visibility[form] = false;
            created.Add(form);
            AddCtrl(form, name, MtForm);
            SetDefaultParent(form);
        }

        private void PanelCreate(string name, int x, int y, int width, int height)
        {
            Panel panel = new Panel();
            panel.Left = x;
            panel.Top = y;
            panel.Width = width;
            panel.Height = height;
            panel.BorderStyle = BorderStyle.None;
            panel.BackColor = MenuImages.ToColor(defaults.Colour);
            panel.Parent = DefaultBox();
            created.Add(panel);
            AddCtrl(panel, name, MtPanel);
            SetDefaultParent(panel);
        }

        private void TextCreate(string name, int x, int y, string text)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.Left = x;
            label.Top = y;
            label.Width = 0;
            label.TextAlign = defaults.Alignment == 0
                ? ContentAlignment.TopLeft
                : defaults.Alignment == 1 ? ContentAlignment.TopRight : ContentAlignment.TopCenter;
            ApplyDefaults(label);
            label.Parent = DefaultBox();
            created.Add(label);
            SetCaption(AddCtrl(label, name, MtText), label, text);
        }

        private void ButtonCreate(string name, int x, int y, int width, int height, string text)
        {
            MenuButton button = new MenuButton();
            button.Left = x;
            button.Top = y;
            button.Width = width;
            button.Height = height;
            ApplyDefaults(button);
            button.Parent = DefaultBox();
            created.Add(button);

            Item registered = AddCtrl(button, name, MtButton);
            if (registered != null)
            {
                // A duplicate button stays on screen but is not in the registry; a click on it
                // records nothing.
                button.Click += delegate { menuButton = Latin1.AsciiLower(name); };
            }

            SetCaption(registered, button, text);
        }

        private void EditCreate(string name, int x, int y, int width, string text)
        {
            MenuEdit edit = new MenuEdit();

            // A single-line TextBox otherwise re-measures its height from the font and ignores
            // an explicit setprop height; VCL's TEdit keeps the height the script asked for.
            edit.AutoSize = false;
            edit.Left = x;
            edit.Top = y;
            edit.Width = width;
            edit.Text = text;
            ApplyDefaults(edit);

            // VCL TCustomEdit.AdjustHeight: the font's line height plus eight border pixels.
            edit.Height = edit.Font.Height + 8;
            edit.Parent = DefaultBox();
            created.Add(edit);
            AddCtrl(edit, name, MtEdit);
        }

        private void MemoCreate(string name, int x, int y, int width, int height, string text)
        {
            MenuMemo memo = new MenuMemo();
            memo.Left = x;
            memo.Top = y;
            memo.Width = width;
            memo.Height = height;
            memo.Multiline = true;
            memo.ScrollBars = ScrollBars.Both;
            memo.WordWrap = false;
            memo.AcceptsTab = false;
            memo.Text = EuoConversion.ReplaceStr(text, "$", "\r\n");
            ApplyDefaults(memo);
            memo.Parent = DefaultBox();
            created.Add(memo);
            AddCtrl(memo, name, MtMemo);
        }

        private void CheckCreate(
            string name, int x, int y, int width, int height,
            bool isChecked, string text, bool radio)
        {
            Control check = radio ? (Control)new RadioButton() : new CheckBox();
            check.AutoSize = false;
            check.Left = x;
            check.Top = y;
            check.Width = width;
            check.Height = height;
            if (!radio)
            {
                ((CheckBox)check).Checked = isChecked;
            }

            check.Tag = defaults.Alignment == 1 ? 0 : 1;
            ApplyCheckAlignment(check);
            ApplyDefaults(check);
            check.Parent = DefaultBox();

            if (radio)
            {
                ((RadioButton)check).Checked = isChecked;
            }

            created.Add(check);
            fallbackNames[check] = Latin1.AsciiLower(name);
            SetCaption(AddCtrl(check, name, radio ? MtRadio : MtCheck), check, text);
        }

        private void ComboCreate(string name, int x, int y, int width)
        {
            MenuCombo combo = new MenuCombo();
            combo.Left = x;
            combo.Top = y;
            combo.Width = width;
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.Tag = -1;
            combo.SelectedIndexChanged += delegate { combo.Tag = combo.SelectedIndex; };
            ApplyDefaults(combo);

            // WinForms reports 23 for the default 10 pt combo; VCL's TComboBox is two pixels
            // taller. Keep the script-visible height in step with the golden without changing
            // the native drop-down control's own height.
            comboHeights[combo] = combo.Height + 2;
            combo.Parent = DefaultBox();
            created.Add(combo);
            AddCtrl(combo, name, MtCombo);
        }

        private void ListCreate(string name, int x, int y, int width, int height)
        {
            ListBox list = new ListBox();
            list.Left = x;
            list.Top = y;
            list.Width = width;
            list.Height = height;
            ApplyDefaults(list);
            list.Parent = DefaultBox();
            created.Add(list);
            AddCtrl(list, name, MtList);
        }

        private void ImageCreate(string name, int x, int y, int width, int height)
        {
            MenuImageBox image = new MenuImageBox();
            image.Left = x;
            image.Top = y;
            image.Width = width;
            image.Height = height;
            image.Image = MenuImages.NewMenuImage(width, height);
            image.SizeMode = PictureBoxSizeMode.StretchImage;
            image.Parent = DefaultBox();
            created.Add(image);
            AddCtrl(image, name, MtImage);
        }

        private void ShapeCreate(
            string name, int x, int y, int width, int height, int shapeType,
            int lineWidth, int lineColour, int fillColour, bool lineOn, bool fillOn)
        {
            MenuShape shape = new MenuShape();
            int side = Math.Min(width, height);

            if (shapeType == 1 || shapeType == 5 || shapeType == 6)
            {
                x += (width - side) / 2;
                y += (height - side) / 2;
                width = side;
                height = side;
            }

            shape.Left = x;
            shape.Top = y;
            shape.Width = width;
            shape.Height = height;
            shape.ShapeType = shapeType;
            shape.LineType = 0;
            shape.LineWidth = Math.Max(1, lineWidth);
            shape.LineColor = lineColour;
            shape.LineOn = lineOn;
            shape.FillType = 0;
            shape.FillColor = fillColour;
            shape.FillOn = fillOn;
            shape.Parent = DefaultBox();
            created.Add(shape);
            AddCtrl(shape, name, MtImage);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Values.

        private void Get(string name)
        {
            menuRes = "N/A";
            Control control = FindCtrl(name);
            if (control == null)
            {
                return;
            }

            if (control is MenuMemo memo)
            {
                menuRes = EuoConversion.ReplaceStr(
                    EuoConversion.ReplaceStr(memo.Text, "\r\n", "$"), "\n", "$");
            }
            else if (control is TextBox edit)
            {
                menuRes = edit.Text;
            }
            else if (control is ComboBox combo)
            {
                menuRes = NumberText.IntToStr((int)(combo.Tag ?? -1) + 1);
            }
            else if (control is ListBox list)
            {
                menuRes = NumberText.IntToStr(list.SelectedIndex + 1);
            }
            else if (control is RadioButton radio)
            {
                menuRes = radio.Checked ? "-1" : "0";
            }
            else if (control is CheckBox check)
            {
                menuRes = check.Checked ? "-1" : "0";
            }
        }

        private void SetValue(string name, string text)
        {
            Item item = Find(name);
            if (item == null)
            {
                return;
            }

            if (item.Control is MenuMemo memo)
            {
                memo.Text = EuoConversion.ReplaceStr(text, "$", "\r\n");
            }
            else if (item.Control is TextBox edit)
            {
                edit.Text = text;
            }
            else if (item.Control is Label label)
            {
                SetCaption(item, label, text);
            }
            else if (item.Control is MenuButton button)
            {
                SetCaption(item, button, text);
            }
            else if (item.Control is RadioButton radio)
            {
                radio.Checked = EuoConversion.SToI64Def(text, 0) != 0;
            }
            else if (item.Control is CheckBox check)
            {
                check.Checked = EuoConversion.SToI64Def(text, 0) != 0;
            }
        }

        private void SetCaption(Item item, Control control, string text)
        {
            string shown = control is MenuForm
                ? text
                : SymbolFont.RemapForSymbolFont(text, control.Font.Name);

            control.Text = shown;

            // Port of TMenu16Label.FitText: a 1.6 text control is created with Width=0 and
            // AutoSize off, then measured to the VCL DrawText rectangle. Without this the
            // label exists with the right caption and no visible width.
            if (control is Label label)
            {
                FitText(label);
            }

            if (item != null)
            {
                item.RawText = text;
                item.HasRaw = shown != text;
            }
        }

        /// <summary>
        /// VCL's TCustomLabel.AdjustBounds: measure the caption with the label's font, then set
        /// the bounds to the measured rectangle; a right-aligned label keeps its right edge.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct DrawTextRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private const uint DtCalcRect = 0x0400;
        private const uint DtExpandTabs = 0x0040;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DrawTextW(
            IntPtr hdc, string text, int length, ref DrawTextRect rect, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        private static void FitText(Label label)
        {
            string text = label.Text;
            if (text.Length == 0 || text == "&")
            {
                text += " ";
            }

            // The same measurement the VCL label's AdjustBounds uses: DrawText on the screen
            // with the label's own font, DT_CALCRECT, no word break for a plain label.
            DrawTextRect rect = new DrawTextRect { Left = 0, Top = 0, Right = 10000, Bottom = 10000 };
            IntPtr dc = GetDC(IntPtr.Zero);
            IntPtr font = label.Font.ToHfont();
            IntPtr old = SelectObject(dc, font);

            try
            {
                DrawTextW(dc, text, text.Length, ref rect, DtCalcRect | DtExpandTabs);
            }
            finally
            {
                SelectObject(dc, old);
                DeleteObject(font);
                ReleaseDC(IntPtr.Zero, dc);
            }

            int width = Math.Max(1, rect.Right - rect.Left);
            int height = Math.Max(1, rect.Bottom - rect.Top);
            int left = label.Left;
            if (label.TextAlign == ContentAlignment.TopRight)
            {
                left += label.Width - width;
            }

            label.SetBounds(left, label.Top, width, height);
        }

        private void ComboListAdd(string name, string text)
        {
            Control control = FindCtrl(name);

            if (control is ListBox list)
            {
                list.Items.Add(text);
            }
            else if (control is ComboBox combo)
            {
                combo.Items.Add(text);
            }
        }

        private void ComboListSelect(string name, int index)
        {
            Control control = FindCtrl(name);

            if (control is ListBox list)
            {
                if (index - 1 >= -1 && index - 1 < list.Items.Count)
                {
                    list.SelectedIndex = index - 1;
                }
            }
            else if (control is ComboBox combo)
            {
                if (index - 1 >= -1 && index - 1 < combo.Items.Count)
                {
                    combo.SelectedIndex = index - 1;
                }

                combo.Tag = index - 1;
            }
        }

        private void ComboListClear(string name)
        {
            Control control = FindCtrl(name);

            if (control is ListBox list)
            {
                list.Items.Clear();
            }
            else if (control is ComboBox combo)
            {
                combo.Items.Clear();
                combo.Tag = -1;
            }
        }

        private void Activate(string name)
        {
            Control control = FindCtrl(name);
            if (control == null)
            {
                return;
            }

            MenuForm form = control.FindForm() as MenuForm;
            if (form != null)
            {
                form.Activate();
            }

            if (control is TextBoxBase || control is MenuButton
                || control is ComboBox || control is ListBox || control is CheckBox)
            {
                control.Focus();
            }
        }

        private void MenuClear()
        {
            Control form = FindCtrl("form0");
            protect = form;
            ClearMenu();
            protect = null;

            if (form != null)
            {
                AddCtrl(form, "form0", MtForm);
                SetDefaultParent(form);
            }
            else
            {
                SetDefaultParent(null);
            }
        }

        private void ClearMenu()
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Control != protect)
                {
                    FreeCtrl(items[i].Control);
                    items.RemoveAt(i);
                }
            }

            for (int i = defaultStack.Count - 1; i >= 0; i--)
            {
                defaultStack[i].Font.Dispose();
                defaultStack.RemoveAt(i);
            }

            defaults = new Defaults();
            visibility.Clear();
            tooltips.Clear();
            clientSizes.Clear();
            comboHeights.Clear();
            fallbackNames.Clear();
            menuButton = string.Empty;
            strRes = string.Empty;
        }

        private void Delete(Control control)
        {
            if (control == null)
            {
                return;
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Control candidate = items[i].Control;

                if (candidate == control || IsDescendant(candidate, control))
                {
                    items.RemoveAt(i);
                }
            }

            FreeCtrl(control);
        }

        private static bool IsDescendant(Control candidate, Control parent)
        {
            for (Control up = candidate.Parent; up != null; up = up.Parent)
            {
                if (up == parent)
                {
                    return true;
                }
            }

            return false;
        }

        private void FreeCtrl(Control control)
        {
            if (control == null)
            {
                return;
            }

            if (control == protect)
            {
                return;
            }

            created.Remove(control);
            control.Dispose();
        }

        private MenuForm Form0()
        {
            return FindCtrl("form0") as MenuForm;
        }

        private Control DefaultBox()
        {
            if (defaults.Parent is MenuForm form)
            {
                return form.Surface;
            }

            return defaults.Parent;
        }

        private void SetDefaultParent(Control control)
        {
            if (control is MenuForm form)
            {
                defaults.Parent = form;
            }
            else
            {
                defaults.Parent = control;
            }
        }

        private void ApplyDefaults(Control control)
        {
            control.Font = new Font(defaults.Font.Name, defaults.Font.Size, defaults.Font.Style);
            control.ForeColor = MenuImages.ToColor(defaults.FontColour);
            control.BackColor = MenuImages.ToColor(defaults.Colour);
        }

        private Item AddCtrl(Control control, string name, int kind)
        {
            if (control == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (Find(name) != null || Find(control) != null)
            {
                fallbackNames[control] = Latin1.AsciiLower(name);
                return null;
            }

            fallbackNames[control] = Latin1.AsciiLower(name);
            Item added = new Item();
            added.Name = Latin1.AsciiLower(name);
            added.Control = control;
            added.Kind = kind;
            items.Add(added);
            return added;
        }

        private Item Find(string name)
        {
            string key = Latin1.AsciiLower(name);

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Name == key)
                {
                    return items[i];
                }
            }

            return null;
        }

        private Item Find(Control control)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Control == control)
                {
                    return items[i];
                }
            }

            return null;
        }

        private Control FindCtrl(string name)
        {
            Item item = Find(name);
            return item == null ? null : item.Control;
        }

        private static string Rest(ParList line, int first)
        {
            string result = string.Empty;

            for (int i = first; i < line.Count; i++)
            {
                result += line[i].Str + " ";
            }

            return ByteString.Trim(result);
        }

        private ParList Clone(ParList source)
        {
            ParList copy = new ParList();

            for (int i = 0; i < source.Count; i++)
            {
                copy.AddNew();
                copy.Last.Str = source[i].Str;
                copy.Last.StrU = source[i].StrU;
                copy.Last.Int = source[i].Int;
                copy.Last.IntValid = source[i].IntValid;
                copy.Last.CardValid = source[i].CardValid;
            }

            return copy;
        }

        private void Ui(Action action)
        {
            if (!OnUiThread)
            {
                dispatcher.Invoke(action);
            }
            else
            {
                action();
            }
        }

        /// <summary>The forms currently registered, for the golden replay and the designer.</summary>
        public IEnumerable<MenuForm> Forms
        {
            get
            {
                // Every form made here, registered or not: a duplicate form still exists on
                // screen, as 1.6's Created list kept it.
                for (int i = 0; i < created.Count; i++)
                {
                    if (created[i] is MenuForm form)
                    {
                        yield return form;
                    }
                }
            }
        }
    }
}
