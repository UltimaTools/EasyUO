using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using EasyUO.Common.Text;
using EasyUO.Common.UI;
using EasyUO.Menu;
using EasyUO.Parser.Script;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// The first functional pass of <c>tools/EUOMenuDesigner</c>: edit a MENU script and preview
    /// it by running it through the real 1.6 MENU engine. The Pascal designer's canvas, drag
    /// handles, property inspector and generated bindings are still to come; this is the text and
    /// preview half, which is enough to open a script and see its window.
    /// </summary>
    public sealed class DesignerForm : Form
    {
        private readonly RichTextBox editor = new RichTextBox();
        private readonly ToolStripStatusLabel status = new ToolStripStatusLabel();
        private readonly string pathPlaceholder = "Untitled menu";
        private Menu16 preview;

        public DesignerForm()
        {
            Text = "EUO MENU Designer";
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.Text;
            Width = 1000;
            Height = 700;
            StartPosition = FormStartPosition.CenterScreen;

            BuildMenu();
            BuildLayout();
        }

        private void BuildMenu()
        {
            MenuStrip menu = new MenuStrip();

            ToolStripMenuItem file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add("&Open...", null, delegate { OpenFile(); });
            file.DropDownItems.Add("&Save", null, delegate { SaveFile(); });
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("E&xit", null, delegate { Close(); });

            ToolStripMenuItem preview = new ToolStripMenuItem("&Preview");
            preview.DropDownItems.Add("&Run", null, delegate { Preview(); });
            preview.DropDownItems.Add("&Close windows", null, delegate { ClosePreview(); });

            menu.Items.Add(file);
            menu.Items.Add(preview);
            MainMenuStrip = menu;
            Controls.Add(menu);
        }

        private void BuildLayout()
        {
            ToolStrip toolbar = new ToolStrip();
            toolbar.GripStyle = ToolStripGripStyle.Hidden;
            toolbar.Items.Add(new ToolStripButton("Preview", null, delegate { Preview(); }));
            toolbar.Items.Add(new ToolStripButton("Close windows", null, delegate { ClosePreview(); }));
            toolbar.Dock = DockStyle.Top;

            editor.Dock = DockStyle.Fill;
            editor.BackColor = AppTheme.Background;
            editor.ForeColor = AppTheme.Text;
            editor.Font = new Font("Consolas", 10f);
            editor.WordWrap = false;
            editor.AcceptsTab = true;
            editor.DetectUrls = false;
            editor.Text =
                "menu reforge mode 1.6\r\n"
                + "menu form form0 100 100 280 160 My Menu\r\n"
                + "menu text title 20 20 Hello\r\n"
                + "menu button ok 20 60 80 24 OK\r\n"
                + "menu show\r\n"
                + "halt\r\n";

            StatusStrip strip = new StatusStrip();
            strip.Items.Add(status);
            status.Text = pathPlaceholder;

            Controls.Add(editor);
            Controls.Add(toolbar);
            Controls.Add(strip);
        }

        private void OpenFile()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "EasyUO scripts (*.euo;*.txt)|*.euo;*.txt|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                editor.Text = Latin1.ToDisplayText(
                    Latin1.FromUtf8Text(File.ReadAllText(dialog.FileName, Encoding.UTF8)));
                status.Text = Path.GetFileName(dialog.FileName);
            }
        }

        private void SaveFile()
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Filter = "EasyUO scripts (*.euo)|*.euo|Text files (*.txt)|*.txt";
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                File.WriteAllText(
                    dialog.FileName,
                    Latin1.ToDisplayText(Latin1.FromUtf8Text(editor.Text)),
                    new UTF8Encoding(false));
                status.Text = Path.GetFileName(dialog.FileName);
            }
        }

        private void Preview()
        {
            ClosePreview();

            preview = new Menu16();
            Interpreter interpreter = new Interpreter(0, null, preview);

            try
            {
                foreach (string line in editor.Text.Split(
                    new[] { "\r\n", "\n" }, StringSplitOptions.None))
                {
                    interpreter.ScrList.Scr.Add(line);
                }

                interpreter.Clear();
                interpreter.NextLine = 0;
                interpreter.ResInt = Interpreter.RES_OK;

                for (int step = 0; step < 200000; step++)
                {
                    if (interpreter.ResInt == Interpreter.RES_STOP
                        || interpreter.ResInt == Interpreter.RES_CLOSE)
                    {
                        break;
                    }

                    interpreter.PlayLine();
                }

                status.Text = "Preview: " + preview.Forms.Count() + " window(s)";
            }
            catch (Exception error)
            {
                status.Text = error.Message;
            }
            finally
            {
                interpreter.Dispose();
            }
        }

        private void ClosePreview()
        {
            if (preview == null)
            {
                return;
            }

            preview.Dispose();
            preview = null;
            status.Text = "Preview closed";
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ClosePreview();
            base.OnFormClosed(e);
        }
    }
}
