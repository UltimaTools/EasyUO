// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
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
    /// Port of <c>parser/EuoMenu.pas</c>'s <c>TMenuObj</c>: the EasyUO 1.5 MENU window logic.
    ///
    /// The control table is the original's <c>Ctrls</c> list: names are upper-cased once and
    /// every lookup is ordinal. The concrete classes that remain distinct are the ones the
    /// original distinguishes by <c>ClassName</c> -- TEXT, BUTTON, EDIT, MEMO, CHECK, COMBO, LIST,
    /// SHAPE and IMAGE -- because <see cref="Get"/> and <see cref="_Set"/> answer differently for
    /// each.
    ///
    /// The repaint burst is the Pascal <c>BurstBegin</c>/<c>Join</c>/<c>Flush</c> idea: hold the
    /// surface's layout while a script streams commands, then release it once the commands have
    /// been quiet for 30 ms (or after 100 ms regardless). A window that is not visible is not
    /// held; there is nothing on screen to flicker.
    /// </summary>
    public sealed partial class Menu15 : IMenuEngine
    {
        private readonly Dictionary<string, Control> controls =
            new Dictionary<string, Control>(StringComparer.Ordinal);

        private readonly Timer burstTimer;
        private readonly int uiThreadId;
        private bool burstHeld;
        private long burstStart;

        private const int BurstQuietMs = 30;
        private const int BurstMaxMs = 100;

        public Menu15()
        {
            Form = new MenuForm();
            Form.CreateControl();

            // CreateControl does not make a Form's handle. Without the handle,
            // InvokeRequired answers false on the script thread, so the first MENU command
            // would create the window there and the UI thread's variable reads would then
            // Invoke back to a script thread that is waiting on them. Force the handle on the
            // constructing (UI) thread and compare against that thread from now on.
            uiThreadId = Thread.CurrentThread.ManagedThreadId;
            _ = Form.Handle;   // force the window handle onto this thread
            Form.FormClosing += FormClosing;

            burstTimer = new Timer();
            burstTimer.Interval = BurstQuietMs;
            burstTimer.Tick += delegate { BurstFlush(); };

            Clear();
        }

        public MenuForm Form { get; private set; }

        private bool OnUiThread
        {
            get { return Thread.CurrentThread.ManagedThreadId == uiThreadId; }
        }

        public string FontName;
        public HorizontalAlignment FontAlign;
        public int FontSize;
        public int FontColor;
        public int FontBG;
        public FontStyle FontStyle;
        public bool FontTrans;

        private string menuButton = string.Empty;
        private string menuRes = "N/A";

        /// <summary>The name of the last clicked button, or CLOSED after the window is closed.</summary>
        public string MenuButton
        {
            get
            {
                return !OnUiThread
                    ? (string)Form.Invoke(new Func<string>(delegate { return menuButton; }))
                    : menuButton;
            }

            set
            {
                if (!OnUiThread)
                {
                    Form.Invoke(new Action(delegate { menuButton = value; }));
                }
                else
                {
                    menuButton = value;
                }
            }
        }

        /// <summary>The last MENU GET result, or N/A.</summary>
        public string MenuRes
        {
            get
            {
                return !OnUiThread
                    ? (string)Form.Invoke(new Func<string>(delegate { return menuRes; }))
                    : menuRes;
            }

            set
            {
                if (!OnUiThread)
                {
                    Form.Invoke(new Action(delegate { menuRes = value; }));
                }
                else
                {
                    menuRes = value;
                }
            }
        }

        public void Start()
        {
            Ui(delegate
            {
                BurstFlush();
                Clear();
            });
        }

        public void Stop()
        {
            Ui(delegate
            {
                BurstFlush();
                Form.Hide();
                Clear();
            });
        }

        public void Run(ParList line)
        {
            if (!OnUiThread)
            {
                ParList copy = Clone(line);
                Form.Invoke(new Action(delegate { RunCore(copy); }));
            }
            else
            {
                RunCore(line);
            }
        }

        private void Ui(Action action)
        {
            if (!OnUiThread)
            {
                Form.Invoke(action);
            }
            else
            {
                action();
            }
        }

        private static ParList Clone(ParList source)
        {
            ParList copy = new ParList();

            for (int i = 0; i < source.Count; i++)
            {
                copy.AddNew();
                Par token = copy.Last;
                token.Str = source[i].Str;
                token.StrU = source[i].StrU;
                token.Int = source[i].Int;
                token.IntValid = source[i].IntValid;
                token.CardValid = source[i].CardValid;
            }

            return copy;
        }

        public void Clear()
        {
            foreach (Control control in controls.Values)
            {
                control.Dispose();
            }

            controls.Clear();

            FontName = "Arial";
            FontAlign = HorizontalAlignment.Left;
            FontSize = 10;
            FontColor = VclColor.Black;
            FontBG = VclColor.FromSystemIndex(15);
            FontStyle = System.Drawing.FontStyle.Regular;
            FontTrans = false;
            menuRes = "N/A";
        }

        public void Dispose()
        {
            burstTimer.Stop();
            BurstFlush();

            Clear();
            Form.Dispose();
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Repaint burst.

        public void BurstBegin()
        {
            if (!Form.Visible)
            {
                return;
            }

            if (!burstHeld)
            {
                Form.Surface.SuspendLayout();
                burstHeld = true;
                burstStart = Environment.TickCount64;
            }
            else if (Environment.TickCount64 - burstStart > BurstMaxMs)
            {
                BurstFlush();
                return;
            }

            burstTimer.Stop();
            burstTimer.Start();
        }

        public void BurstJoin()
        {
            if (burstHeld)
            {
                BurstBegin();
            }
        }

        public void BurstFlush()
        {
            burstTimer.Stop();

            if (!burstHeld)
            {
                return;
            }

            burstHeld = false;
            Form.Surface.ResumeLayout(true);
            Form.Surface.Invalidate(true);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Named controls.

        public void Delete(string name)
        {
            string key = Latin1.AsciiUpper(name);

            if (controls.TryGetValue(key, out Control control))
            {
                control.Dispose();
                controls.Remove(key);
            }
        }

        /// <summary>MENU GET: EDIT/MEMO/COMBO/LIST/CHECK, deliberately not TEXT.</summary>
        public void Get(string name)
        {
            menuRes = "N/A";

            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return;
            }

            if (control is MenuMemo memo)
            {
                MenuRes = EuoConversion.ReplaceStr(
                    EuoConversion.ReplaceStr(memo.Text, "\r\n", "$"), "\n", "$");
            }
            else if (control is TextBox edit)
            {
                MenuRes = edit.Text;
            }
            else if (control is MenuCombo combo)
            {
                MenuRes = NumberText.IntToStr((int)(combo.Tag ?? -1) + 1);
            }
            else if (control is ListBox list)
            {
                MenuRes = NumberText.IntToStr(list.SelectedIndex + 1);
            }
            else if (control is CheckBox check)
            {
                MenuRes = check.Checked ? "-1" : "0";
            }
        }

        public void Set(string name, string text)
        {
            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return;
            }

            if (control is MenuMemo memo)
            {
                memo.Text = EuoConversion.ReplaceStr(text, "$", "\r\n");
            }
            else if (control is TextBox edit)
            {
                edit.Text = text;
            }
            else if (control is Label label)
            {
                label.Text = text;
            }
            else if (control is EasyUO.Menu.MenuButton button)
            {
                button.Text = text;
            }
            else if (control is CheckBox check)
            {
                check.Checked = EuoConversion.SToI64Def(text, 0, out bool converted) != 0 && converted;
            }
        }

        public void Activate(string name)
        {
            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return;
            }

            if (control is TextBoxBase
                || control is EasyUO.Menu.MenuButton
                || control is ComboBox
                || control is ListBox
                || control is CheckBox)
            {
                control.Focus();
                Form.ActiveControl = control;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Creation.

        public void TextCreate(string name, int x, int y, string text)
        {
            Label label = new Label();
            label.Left = x;
            label.Top = y;
            label.AutoSize = true;
            label.Width = 0;
            label.TextAlign = FontAlign == HorizontalAlignment.Left
                ? ContentAlignment.TopLeft
                : FontAlign == HorizontalAlignment.Right
                    ? ContentAlignment.TopRight
                    : ContentAlignment.TopCenter;

            ApplyFont(label);
            label.BackColor = FontTrans ? Color.Transparent : MenuImages.ToColor(FontBG);
            label.Text = SymbolFont.RemapForSymbolFont(
                EuoConversion.ReplaceStr(text, "$", "\r\n"), FontName);

            Attach(name, label);
        }

        public void ButtonCreate(string name, int x, int y, int width, int height, string text)
        {
            EasyUO.Menu.MenuButton button = new EasyUO.Menu.MenuButton();
            button.Left = x;
            button.Top = y;
            button.Width = width;
            button.Height = height;
            button.Text = SymbolFont.RemapForSymbolFont(text, FontName);

            ApplyFont(button);
            button.Click += delegate { MenuButton = Latin1.AsciiUpper(name); };

            Attach(name, button);
        }

        public void EditCreate(string name, int x, int y, int width, string text)
        {
            MenuEdit edit = new MenuEdit();
            edit.Left = x;
            edit.Top = y;
            edit.Width = width;
            edit.Text = text;

            ApplyFont(edit);
            Attach(name, edit);
        }

        public void MemoCreate(string name, int x, int y, int width, int height, string text)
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

            ApplyFont(memo);
            Attach(name, memo);
        }

        public void CheckCreate(
            string name, int x, int y, int width, int height, bool isChecked, string text)
        {
            CheckBox check = new CheckBox();
            check.AutoSize = false;
            check.Left = x;
            check.Top = y;
            check.Width = width;
            check.Height = height;
            check.Checked = isChecked;
            check.TextAlign = FontAlign == HorizontalAlignment.Right
                ? ContentAlignment.MiddleLeft
                : ContentAlignment.MiddleRight;
            check.Text = SymbolFont.RemapForSymbolFont(text, FontName);

            ApplyFont(check);
            Attach(name, check);
        }

        public void ComboCreate(string name, int x, int y, int width)
        {
            MenuCombo combo = new MenuCombo();
            combo.Left = x;
            combo.Top = y;
            combo.Width = width;
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.Tag = -1;
            combo.SelectedIndexChanged += delegate { combo.Tag = combo.SelectedIndex; };

            ApplyFont(combo);
            Attach(name, combo);
        }

        public void ListCreate(string name, int x, int y, int width, int height)
        {
            ListBox list = new ListBox();
            list.Left = x;
            list.Top = y;
            list.Width = width;
            list.Height = height;

            ApplyFont(list);
            Attach(name, list);
        }

        public void ComboListAdd(string name, string text)
        {
            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return;
            }

            if (control is ListBox list)
            {
                list.Items.Add(text);
            }
            else if (control is ComboBox combo)
            {
                combo.Items.Add(text);
            }
        }

        public void ComboListSelect(string name, int index)
        {
            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return;
            }

            if (control is ListBox list)
            {
                // LB_SETCURSEL: -1 clears, any other out-of-range index leaves it alone.
                if (index - 1 >= -1 && index - 1 < list.Items.Count)
                {
                    list.SelectedIndex = index - 1;
                }
            }
            else if (control is ComboBox combo)
            {
                combo.SelectedIndex = index - 1;
                combo.Tag = index - 1;
            }
        }

        public void ComboListClear(string name)
        {
            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return;
            }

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

        public void ShapeCreate(
            string name, int x, int y, int width, int height,
            int shapeType, int lineType, int lineWidth, int lineColor,
            int fillType, int fillColor)
        {
            MenuShape shape = new MenuShape();
            shape.Left = x;
            shape.Top = y;
            shape.Width = width;
            shape.Height = height;
            shape.ShapeType = shapeType;
            shape.LineType = lineType;
            shape.LineWidth = Math.Max(1, lineWidth);
            shape.LineColor = lineColor;
            shape.FillType = fillType;
            shape.FillColor = fillColor;

            Attach(name, shape);
        }

        public void ImageCreate(string name, int x, int y, int width, int height)
        {
            MenuImageBox image = new MenuImageBox();
            image.Left = x;
            image.Top = y;
            image.Image = MenuImages.NewMenuImage(width, height);
            image.Width = width;
            image.Height = height;
            image.SizeMode = PictureBoxSizeMode.StretchImage;

            Attach(name, image);
        }

        public void ImagePos(string name, int x, int y, int width = -1, int height = -1)
        {
            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control)
                || !(control is PictureBox image))
            {
                return;
            }

            image.Left = x;
            image.Top = y;

            // Both assignments use W's own >= 0 check, as the original did.
            if (width >= 0)
            {
                image.Width = width;
            }

            if (width >= 0)
            {
                image.Height = height;
            }

            image.SizeMode = PictureBoxSizeMode.StretchImage;
        }

        public void ImageLine(string name, int x1, int y1, int x2, int y2, int colour, int width = 1)
        {
            if (ImageOf(name, out MenuImageBox image))
            {
                MenuImages.Line((Bitmap)image.Image, x1, y1, x2, y2, colour, width);
                image.Refresh();
            }
        }

        public void ImageEllipse(
            string name, int x1, int y1, int x2, int y2, int colour, bool fill, int width = 1)
        {
            if (ImageOf(name, out MenuImageBox image))
            {
                MenuImages.Ellipse((Bitmap)image.Image, x1, y1, x2, y2, colour, fill, width);
                image.Refresh();
            }
        }

        public void ImageRectangle(
            string name, int x1, int y1, int x2, int y2, int colour, bool fill, int width = 1)
        {
            if (ImageOf(name, out MenuImageBox image))
            {
                MenuImages.Rectangle((Bitmap)image.Image, x1, y1, x2, y2, colour, fill, width);
                image.Refresh();
            }
        }

        public void ImagePix(string name, int x, int y, int colour)
        {
            if (ImageOf(name, out MenuImageBox image))
            {
                MenuImages.Pix((Bitmap)image.Image, x, y, colour);
                image.Refresh();
            }
        }

        /// <summary>PIXLINE's 3-bytes-per-pixel character encoding: A-Z, 1-6, 8 and 9.</summary>
        public void ImagePixLine(string name, int x, int y, string data)
        {
            if (!ImageOf(name, out MenuImageBox image))
            {
                return;
            }

            Bitmap bitmap = (Bitmap)image.Image;

            if (y < 0 || y >= bitmap.Height)
            {
                return;
            }

            int lastX = x - 1 + data.Length / 3;
            if (x < 0 || lastX >= bitmap.Width)
            {
                return;
            }

            string upper = Latin1.AsciiUpper(data);
            int at = 0;

            for (int px = x; px <= lastX; px++)
            {
                bool skip = false;

                for (int channel = 2; channel >= 0; channel--)
                {
                    char code = upper[at + (2 - channel)];
                    int value;

                    if (code >= 'A' && code <= 'Z')
                    {
                        value = 8 * (code - 'A');
                    }
                    else if (code >= '1' && code <= '6')
                    {
                        value = 8 * (code - 23);
                    }
                    else if (code == '9')
                    {
                        value = bitmap.GetPixel(px, y).B; // left unchanged; placeholder
                    }
                    else if (code == '8')
                    {
                        value = channel == 0 ? 0xFE : channel == 1 ? 0xEE : 0xED;
                    }
                    else
                    {
                        skip = true;
                        value = 0;
                        break;
                    }

                    if (code == '9')
                    {
                        // The original's empty case leaves the existing channel alone.
                        continue;
                    }

                    Color existing = bitmap.GetPixel(px, y);
                    int packed = existing.R | (existing.G << 8) | (existing.B << 16);
                    int shift = channel * 8;
                    packed = (packed & ~(0xFF << shift)) | (value << shift);

                    bitmap.SetPixel(
                        px, y,
                        Color.FromArgb(packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFF));
                }

                at += 3;

                if (skip)
                {
                    return;
                }
            }

            MenuImages.MakeTransparent(bitmap);
            image.Refresh();
        }

        public void ImageFloodFill(string name, int x, int y, int colour)
        {
            if (ImageOf(name, out MenuImageBox image))
            {
                MenuImages.FloodFill((Bitmap)image.Image, x, y, colour);
                image.Refresh();
            }
        }

        public void ImageFile(string name, int x, int y, string fileName)
        {
            if (ImageOf(name, out MenuImageBox image))
            {
                MenuImages.File((Bitmap)image.Image, x, y, fileName);
                image.Refresh();
            }
        }

        public void Test()
        {
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Font helpers.

        private void ApplyFont(Control control)
        {
            control.Font = new Font(
                FontName,
                Math.Max(1, FontSize),
                FontStyle,
                GraphicsUnit.Point);
            control.ForeColor = MenuImages.ToColor(FontColor);
            control.BackColor = MenuImages.ToColor(FontBG);
        }

        private void Attach(string name, Control control)
        {
            Form.Surface.SuspendLayout();
            try
            {
                control.Parent = Form.Surface;
            }
            finally
            {
                Form.Surface.ResumeLayout(false);
            }

            controls[Latin1.AsciiUpper(name)] = control;
        }

        private bool ImageOf(string name, out MenuImageBox image)
        {
            image = null;

            if (!controls.TryGetValue(Latin1.AsciiUpper(name), out Control control))
            {
                return false;
            }

            image = control as MenuImageBox;
            return image != null;
        }

        private void FormClosing(object sender, FormClosingEventArgs e)
        {
            // The form survives its own [X]; TMenuObj.Free is what destroys it.
            e.Cancel = true;
            Form.Hide();
            MenuButton = "CLOSED";
        }
    }

    /// <summary>Distinguishes the 1.5 EDIT from the multi-line MEMO extension.</summary>
    public sealed class MenuEdit : TextBox
    {
    }

    public sealed class MenuMemo : TextBox
    {
    }

    public sealed class MenuCombo : ComboBox
    {
    }

    /// <summary>A MENU IMAGE: a PictureBox over the colour-keyed bitmap.</summary>
    public sealed class MenuImageBox : PictureBox
    {
    }
}
