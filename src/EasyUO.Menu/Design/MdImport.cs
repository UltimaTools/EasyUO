// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Graphics;
using EasyUO.Common.Text;
using EasyUO.Parser.Menu;
using EasyUO.Parser.Text;
using System.Windows.Forms;

namespace EasyUO.Menu.Design
{
    /// <summary>Why a line of the script did not become part of the design.</summary>
    public enum MdReportKind
    {
        /// <summary>The script runs under the 1.5 logic; the designer reads it as 1.6.</summary>
        Logic15,

        /// <summary>The line uses a variable only the running script knows.</summary>
        Variable,

        /// <summary>A running script reads it; it is not a window design.</summary>
        Runtime,

        /// <summary>Removed in EasyUO 1.6.</summary>
        Removed,

        /// <summary>Not a MENU sub-command of EasyUO 1.6.</summary>
        Unknown,

        /// <summary>1.6 does nothing with it.</summary>
        NoEffect,

        /// <summary>The name is already taken; 1.6 shows it but nothing can reach it.</summary>
        Duplicate,

        /// <summary>It would delete the main window.</summary>
        Form0Deleted,

        /// <summary>Its container is gone, so it has no window above it.</summary>
        NoParent,

        /// <summary>Its container is not a form or a panel.</summary>
        BadParent,

        /// <summary>Its name cannot be used in a script.</summary>
        BadName,
    }

    /// <summary>One line the importer left out, with the reason.</summary>
    public sealed class MdReportEntry
    {
        public MdReportEntry(int lineNo, MdReportKind kind, string message)
        {
            LineNo = lineNo;
            Kind = kind;
            Message = message;
        }

        /// <summary>1-based; 0 when it is about the whole text.</summary>
        public int LineNo { get; }

        public MdReportKind Kind { get; }

        public string Message { get; }

        /// <summary><c>Line n: message</c>, the Pascal report's text.</summary>
        public override string ToString()
        {
            return LineNo > 0 ? "Line " + LineNo + ": " + Message : Message;
        }
    }

    /// <summary>
    /// The MENU Designer's importer, script to model (a port of the Pascal
    /// <c>mdimport.pas</c>; docs/menu-designer.md, section 6).
    ///
    /// Only MENU lines are read, in file order, whatever control flow is around them; every
    /// other command is ignored. Each line is read as the interpreter reads it
    /// (<see cref="MdLineReader"/>). Lines that cannot be modelled are left out and listed in
    /// the report with their line number: a variable other than the five constants, what a
    /// running script reads (get, getprop, activate, ...), what 1.6 removed, an unknown
    /// sub-command.
    ///
    /// The rest runs through a private, hidden <see cref="Menu16"/>, so 1.6's state machine --
    /// default parent, pushdef/popdef in their FIFO order, clear, delete, duplicate names -- is
    /// replayed by 1.6's own logic, not by a second copy of its rules. Only what would put a
    /// window on screen is kept aside: <c>menu show</c>, <c>menu hide</c> and
    /// <c>setprop &lt;form&gt; visible</c> set the form's <c>Visible</c> in the model instead of
    /// running. At the end every registered control is read back, with getprop and menu get
    /// through <see cref="Menu16.Run"/>, and becomes the model. Alongside the replay the
    /// importer notes what the windows cannot tell afterwards: a shape's parameters and an
    /// image's drawing operations (pixels by then), form0's transparency, and whether a text's
    /// or an edit's size was set after 1.6 last fitted it.
    /// </summary>
    public sealed class MdImporter : IDisposable
    {
        /// <summary>What the windows cannot tell about a control once the lines have run.</summary>
        private sealed class Track
        {
            public Control Control;
            public int LineNo;
            public bool IsShape;
            public int Style;
            public bool LineOn;
            public int LineW;
            public int LineCol;
            public bool FillOn;
            public int FillCol;
            public bool FixedW;
            public bool FixedH;
            public bool Shown;
            public bool Stretch;
            public readonly List<MdDrawOp> Ops = new List<MdDrawOp>();
        }

        private readonly List<Track> tracks = new List<Track>();
        private Menu16 menu;
        private int transparency = -1;

        /// <summary>What the last import left out, in line order.</summary>
        public List<MdReportEntry> Report { get; } = new List<MdReportEntry>();

        /// <summary>Reads <paramref name="lines"/> into a new document.</summary>
        public void Import(IReadOnlyList<string> lines, MdDocument document)
        {
            document.Clear();
            Report.Clear();
            transparency = -1;
            tracks.Clear();

            if (MenuSelect.Choose(lines, null, out _) == MenuLogic.Menu15)
            {
                Note(
                    0, MdReportKind.Logic15,
                    "In NeoEzUO this script runs under the MENU 1.5 logic. The designer"
                    + " reads it as 1.6, and a file it saves starts with \"menu reforge mode 1.6\".");
            }

            menu?.Dispose();
            menu = new Menu16();
            menu.Start();

            MdLineReader reader = new MdLineReader(lines);

            while (reader.Next())
            {
                if (reader.IsMenu)
                {
                    ReadLine(reader);
                }
            }

            ReadBack(document);
        }

        /// <summary>The report as text, a line each.</summary>
        public string ReportText()
        {
            System.Text.StringBuilder result = new System.Text.StringBuilder();

            for (int i = 0; i < Report.Count; i++)
            {
                result.Append(Report[i]).Append(Environment.NewLine);
            }

            return result.ToString();
        }

        public void Dispose()
        {
            menu?.Dispose();
            menu = null;
        }

        private void Note(int lineNo, MdReportKind kind, string message)
        {
            Report.Add(new MdReportEntry(lineNo, kind, message));
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The registry, read through Menu16's read-only views.

        private Control Registered(string name)
        {
            string lower = Latin1.AsciiLower(name);
            for (int i = 0; i < menu.RegistryCount; i++)
            {
                if (menu.RegistryName(i) == lower)
                {
                    return menu.RegistryControl(i);
                }
            }

            return null;
        }

        private int IndexOf(Control control)
        {
            for (int i = 0; i < menu.RegistryCount; i++)
            {
                if (menu.RegistryControl(i) == control)
                {
                    return i;
                }
            }

            return -1;
        }

        private Track TrackOf(Control control)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i].Control == control)
                {
                    return tracks[i];
                }
            }

            return null;
        }

        /// <summary>
        /// A control just created starts with nothing noted. A deleted control's note goes: the
        /// model only reads what is still registered.
        /// </summary>
        private Track NewTrack(Control control, int lineNo)
        {
            Track old = TrackOf(control);
            if (old != null)
            {
                tracks.Remove(old);
            }

            Track track = new Track { Control = control, LineNo = lineNo };
            tracks.Add(track);
            return track;
        }

        private int LineOf(Control control)
        {
            Track track = TrackOf(control);
            return track != null ? track.LineNo : 0;
        }

        private string GetProp(string name, string property)
        {
            MdScript.RunMenuLine(menu, "menu getprop " + name + " " + property);
            return menu.MenuRes;
        }

        private int Prop(string name, string property, int fallback)
        {
            return (int)EuoConversion.SToI64Def(GetProp(name, property), fallback, out _);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // A creating line: run it, and see what it did to the registry.

        private void ReadCreate(MdLineReader reader, string name)
        {
            Control before = Registered(name);
            MdScript.RunWords(menu, reader.Words);
            Control after = Registered(name);

            if (before != null && after == before)
            {
                Note(
                    reader.LineNo, MdReportKind.Duplicate,
                    "\"" + Latin1.AsciiLower(name) + "\" is already a name. EasyUO 1.6 shows this"
                    + " control but nothing can reach it, so it is not loaded.");
                return;
            }

            if (after == null)
            {
                Note(
                    reader.LineNo, MdReportKind.NoEffect,
                    "EasyUO 1.6 does nothing with this line (a value it needs is missing or out"
                    + " of range).");
                return;
            }

            Track track = NewTrack(after, reader.LineNo);

            if (reader.Sub == "SHAPE")
            {
                track.IsShape = true;
                track.Style = (int)EuoConversion.SToI64Def(reader.Word(7), 0, out _);
                track.LineOn = (int)EuoConversion.SToI64Def(reader.Word(8), 0, out _) != 1;
                track.LineW = (int)EuoConversion.SToI64Def(reader.Word(9), 0, out _);
                track.LineCol = VclColor.ColorToVcl(
                    EuoConversion.SToCol(reader.Word(10), out _));
                track.FillOn = (int)EuoConversion.SToI64Def(reader.Word(11), 0, out _) == 7;
                track.FillCol = VclColor.ColorToVcl(
                    EuoConversion.SToCol(reader.Word(12), out _));
            }
        }

        /// <summary>
        /// A drawing operation as <c>menu image &lt;kind&gt; &lt;name&gt; &lt;values&gt;</c>
        /// carries it, the values from <paramref name="first"/>: what 1.6 would draw, with its
        /// checks. False when 1.6 draws nothing; <paramref name="known"/> is false for a kind
        /// 1.6 does not have.
        /// </summary>
        public static bool ParseDrawOp(
            string kindWord, IReadOnlyList<string> words, int first,
            out MdDrawOp op, out bool known)
        {
            op = new MdDrawOp();
            known = false;

            for (int i = 0; i < MdDrawWords.All.Length; i++)
            {
                if (Latin1.AsciiLower(MdDrawWords.All[i]) == Latin1.AsciiLower(kindWord))
                {
                    op.Kind = (MdDrawKind)i;
                    known = true;
                }
            }

            if (!known)
            {
                return false;
            }

            int need;
            if (op.Kind == MdDrawKind.Line)
            {
                need = 5;
            }
            else if (op.Kind == MdDrawKind.Ellipse || op.Kind == MdDrawKind.Rectangle)
            {
                need = 6;
            }
            else
            {
                need = 3;
            }

            string Arg(int offset)
            {
                return first + offset < words.Count ? words[first + offset] : string.Empty;
            }

            bool result = words.Count - first >= need
                && EuoConversion.IsNumber(Arg(0)) && EuoConversion.IsNumber(Arg(1));

            op.X1 = (int)EuoConversion.SToI64Def(Arg(0), 0, out _);
            op.Y1 = (int)EuoConversion.SToI64Def(Arg(1), 0, out _);

            switch (op.Kind)
            {
                case MdDrawKind.Line:
                case MdDrawKind.Ellipse:
                case MdDrawKind.Rectangle:
                    op.X2 = (int)EuoConversion.SToI64Def(Arg(2), -1, out _);
                    op.Y2 = (int)EuoConversion.SToI64Def(Arg(3), -1, out _);

                    // 1.6 draws nothing with a negative or missing corner.
                    result = result && EuoConversion.IsNumber(Arg(2))
                        && EuoConversion.IsNumber(Arg(3)) && op.X2 >= 0 && op.Y2 >= 0;
                    op.Color = VclColor.ColorToVcl(EuoConversion.SToCol(Arg(4), out bool colourOk));
                    result = result && colourOk;
                    op.PenWidth = 1;

                    if (op.Kind == MdDrawKind.Line)
                    {
                        if (words.Count - first > 5 && EuoConversion.IsNumber(Arg(5))
                            && (int)EuoConversion.SToI64Def(Arg(5), -1, out _) >= 0)
                        {
                            op.PenWidth = (int)EuoConversion.SToI64Def(Arg(5), 1, out _);
                        }
                    }
                    else
                    {
                        op.Fill = (int)EuoConversion.SToI64Def(Arg(5), 0, out _) != 0;

                        if (words.Count - first > 6 && EuoConversion.IsNumber(Arg(6))
                            && (int)EuoConversion.SToI64Def(Arg(6), -1, out _) >= 0)
                        {
                            op.PenWidth = (int)EuoConversion.SToI64Def(Arg(6), 1, out _);
                        }
                    }

                    break;

                case MdDrawKind.Pix:
                case MdDrawKind.FloodFill:
                    op.Color = VclColor.ColorToVcl(EuoConversion.SToCol(Arg(2), out bool pixOk));
                    result = result && pixOk;
                    break;

                case MdDrawKind.File:
                    op.FileName = Arg(2);
                    break;
            }

            return result;
        }

        /// <summary>MENU IMAGE drawing, noted for the image the name reaches now.</summary>
        private void ReadImageOp(MdLineReader reader)
        {
            string kind = Latin1.AsciiUpper(reader.Word(2));
            Control control = Registered(reader.Word(3));
            MdScript.RunWords(menu, reader.Words);

            if (kind == "POS")
            {
                // With a size, "image pos" sizes any control, as setprop width/height would.
                if ((control is Label || control is TextBox || control is ComboBox)
                    && reader.Words.Count >= 8
                    && EuoConversion.IsNumber(reader.Word(6))
                    && EuoConversion.IsNumber(reader.Word(7))
                    && (int)EuoConversion.SToI64Def(reader.Word(6), -1, out _) >= 0
                    && (int)EuoConversion.SToI64Def(reader.Word(7), -1, out _) >= 0)
                {
                    Track sized = TrackOf(control) ?? NewTrack(control, reader.LineNo);
                    sized.FixedW = control is Label;
                    sized.FixedH = true;
                }

                if (control is PictureBox && reader.Words.Count >= 8
                    && EuoConversion.IsNumber(reader.Word(6))
                    && EuoConversion.IsNumber(reader.Word(7)))
                {
                    Track stretched = TrackOf(control) ?? NewTrack(control, reader.LineNo);
                    stretched.Stretch = true;
                }

                return;
            }

            bool ok = ParseDrawOp(kind, reader.Words, 4, out MdDrawOp op, out bool known);

            if (!known)
            {
                Note(
                    reader.LineNo, MdReportKind.Unknown,
                    "menu image " + Latin1.AsciiLower(kind)
                    + " is not a MENU sub-command of EasyUO 1.6.");
                return;
            }

            if (!(control is PictureBox))
            {
                Note(
                    reader.LineNo, MdReportKind.NoEffect,
                    "\"" + Latin1.AsciiLower(reader.Word(3))
                    + "\" is not an image: nothing is drawn.");
                return;
            }

            if (!ok)
            {
                Note(
                    reader.LineNo, MdReportKind.NoEffect,
                    "EasyUO 1.6 draws nothing for this line (a value it needs is missing or not"
                    + " a number or colour).");
                return;
            }

            Track track = TrackOf(control) ?? NewTrack(control, reader.LineNo);
            track.Ops.Add(op);
        }

        ////////////////////////////////////////////////////////////////////////////////

        private void ReadLine(MdLineReader reader)
        {
            string sub = reader.Sub;
            string second = Latin1.AsciiUpper(reader.Word(2));

            if (reader.Variable.Length > 0)
            {
                Note(
                    reader.LineNo, MdReportKind.Variable,
                    "uses " + reader.Variable + ", which is only known when the script runs.");
                return;
            }

            if (sub == "REFORGE")
            {
                return;   // the designer writes its own
            }

            if (sub.Length == 0)
            {
                return;
            }

            if (MdTypes.InList(sub, MdTypes.SubsRuntime))
            {
                Note(
                    reader.LineNo, MdReportKind.Runtime,
                    "menu " + Latin1.AsciiLower(sub)
                    + " is read by a running script; not a window design.");
                return;
            }

            if (MdTypes.InList(sub, MdTypes.SubsRemoved)
                || MdTypes.InList(sub + " " + second, MdTypes.SubsRemoved))
            {
                Note(
                    reader.LineNo, MdReportKind.Removed,
                    "EasyUO 1.6 removed menu "
                    + Latin1.AsciiLower((sub + " " + second).Trim()) + ".");
                return;
            }

            if (!(MdTypes.InList(sub, MdTypes.SubsWritten)
                || MdTypes.InList(sub, MdTypes.SubsRead)))
            {
                Note(
                    reader.LineNo, MdReportKind.Unknown,
                    "menu " + Latin1.AsciiLower(sub)
                    + " is not a MENU sub-command of EasyUO 1.6.");
                return;
            }

            Control form0 = Registered(MdTypes.Form0Name);

            // What would put a window on screen is noted, not run.
            if (sub == "SHOW")
            {
                if (!(form0 is MenuForm shown))
                {
                    return;
                }

                if (reader.Words.Count >= 4
                    && EuoConversion.IsNumber(reader.Word(2))
                    && EuoConversion.IsNumber(reader.Word(3)))
                {
                    shown.Left = (int)EuoConversion.SToI64Def(reader.Word(2), shown.Left, out _);
                    shown.Top = (int)EuoConversion.SToI64Def(reader.Word(3), shown.Top, out _);
                }

                Track track = TrackOf(form0) ?? NewTrack(form0, reader.LineNo);
                track.Shown = true;
                return;
            }

            if (sub == "HIDE")
            {
                if (!(form0 is MenuForm))
                {
                    return;
                }

                Track track = TrackOf(form0) ?? NewTrack(form0, reader.LineNo);
                track.Shown = false;
                return;
            }

            if (sub == "SETPROP" && Latin1.AsciiLower(reader.Word(3)) == "visible")
            {
                Control control = Registered(reader.Word(2));

                if (control is Form)
                {
                    Track track = TrackOf(control) ?? NewTrack(control, reader.LineNo);
                    track.Shown =
                        (int)EuoConversion.SToI64Def(reader.Word(4), 0, out _) != 0;
                    return;
                }
            }

            if (sub == "DELETE" && Latin1.AsciiLower(reader.Word(2)) == MdTypes.Form0Name)
            {
                Note(
                    reader.LineNo, MdReportKind.Form0Deleted,
                    "menu delete form0 destroys the main window until the script starts again;"
                    + " the designer always has form0, so this line is not read.");
                return;
            }

            // Transparency is a layered window's alpha afterwards; the value asked for is kept.
            if (sub == "WINDOW" && second == "TRANSPARENT" && reader.Words.Count > 3
                && EuoConversion.IsNumber(reader.Word(3))
                && (int)EuoConversion.SToI64Def(reader.Word(3), -1, out _) >= 0
                && (int)EuoConversion.SToI64Def(reader.Word(3), -1, out _) < 101
                && form0 is MenuForm)
            {
                transparency = (int)EuoConversion.SToI64Def(reader.Word(3), -1, out _);
            }

            // Creating lines.
            if (sub == "FORM" || sub == "PANEL" || sub == "TEXT" || sub == "BUTTON"
                || sub == "EDIT" || sub == "MEMO" || sub == "CHECK" || sub == "RADIO"
                || sub == "SHAPE")
            {
                ReadCreate(reader, reader.Word(2));
                return;
            }

            if ((sub == "LIST" || sub == "COMBO" || sub == "IMAGE") && second == "CREATE")
            {
                ReadCreate(reader, reader.Word(3));
                return;
            }

            if (sub == "IMAGE")
            {
                ReadImageOp(reader);
                return;
            }

            // A text's or an edit's size: fixed by setprop until 1.6 fits it again.
            if (sub == "SETPROP")
            {
                Control control = Registered(reader.Word(2));
                string third = Latin1.AsciiLower(reader.Word(3));

                if (control is Label || control is TextBox || control is ComboBox)
                {
                    Track track = TrackOf(control) ?? NewTrack(control, reader.LineNo);

                    if (third == "width" && control is Label)
                    {
                        track.FixedW = true;
                    }

                    if (third == "height")
                    {
                        track.FixedH = true;
                    }

                    // 1.6 fits a label again after a text or font change, an edit after a
                    // font change.
                    if ((third.StartsWith("font", StringComparison.Ordinal)
                            && !(control is ComboBox))
                        || (third == "text" && control is Label))
                    {
                        track.FixedW = false;
                        track.FixedH = false;
                    }
                }
            }

            if (sub == "SET")
            {
                Control control = Registered(reader.Word(2));
                Track track = TrackOf(control);

                if (control is Label && track != null)
                {
                    track.FixedW = false;
                    track.FixedH = false;
                }
            }

            MdScript.RunWords(menu, reader.Words);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Reading the registry back.

        private static bool TypeOfKind(int kind, bool isShape, out MdType type)
        {
            if (kind == Menu16.KindImage && isShape)
            {
                type = MdType.Shape;
                return true;
            }

            for (int i = 0; i < MdTypes.Rows.Length; i++)
            {
                if (MdTypes.Rows[i].Kind == kind && (MdType)i != MdType.Shape)
                {
                    type = (MdType)i;
                    return true;
                }
            }

            type = MdType.Form;
            return false;
        }

        /// <summary>One registered control as a model component, not yet in a parent.</summary>
        private MdComponent ReadComponent(MdDocument document, int index)
        {
            string name = menu.RegistryName(index);
            Control control = menu.RegistryControl(index);
            Track track = TrackOf(control);

            if (!TypeOfKind(menu.RegistryKind(index), track != null && track.IsShape, out MdType type))
            {
                return null;
            }

            MdComponent result;
            if (name == MdTypes.Form0Name)
            {
                result = document.Form0;
            }
            else
            {
                result = new MdComponent(type);
            }

            result.Name = name;
            result.Left = Prop(name, "left", 0);
            result.Top = Prop(name, "top", 0);
            result.Width = Prop(name, "width", 0);
            result.Height = Prop(name, "height", 0);

            if (MdTypes.TypeHasProp(type, "text"))
            {
                result.Text = GetProp(name, "text");

                if (type == MdType.Memo)
                {
                    result.Text = EuoConversion.ReplaceStr(result.Text, "$", "\r\n");
                }
            }

            result.Tooltip = GetProp(name, "tooltip");
            result.Enabled = Prop(name, "enabled", -1) != 0;
            result.Visible = type == MdType.Form
                ? track != null && track.Shown
                : Prop(name, "visible", -1) != 0;

            if (MdTypes.TypeHasProp(type, "checked"))
            {
                result.Checked = Prop(name, "checked", 0) != 0;
            }

            if (MdTypes.TypeHasProp(type, "color"))
            {
                result.Color = Prop(name, "color", MdTypes.DefaultColour);
            }

            if (MdTypes.TypeHasProp(type, "fontname"))
            {
                result.FontName = GetProp(name, "fontname");
                result.FontSize = Prop(name, "fontsize", MdTypes.DefaultFontSize);
                result.FontStyle = Prop(name, "fontstyle", 0);
                result.FontColor = Prop(name, "fontcolor", 0);
            }

            switch (MdTypes.Row(type).Align)
            {
                case MdAlign.Text:
                    result.Alignment = Prop(name, "alignment", 0);
                    break;

                case MdAlign.Check:
                    // 1.6 reads a check box's alignment inverted and a radio button's as stored.
                    if (type == MdType.Radio)
                    {
                        result.Alignment = Prop(name, "alignment", 1) == 0 ? 1 : 0;
                    }
                    else
                    {
                        result.Alignment = Prop(name, "alignment", 0) == 1 ? 1 : 0;
                    }

                    break;
            }

            if (MdTypes.Row(type).Items)
            {
                if (control is ComboBox combo)
                {
                    foreach (object item in combo.Items)
                    {
                        result.Items.Add(item?.ToString() ?? string.Empty);
                    }
                }
                else if (control is ListBox list)
                {
                    foreach (object item in list.Items)
                    {
                        result.Items.Add(item?.ToString() ?? string.Empty);
                    }
                }

                MdScript.RunMenuLine(menu, "menu get " + name);
                result.Selected = (int)EuoConversion.SToI64Def(menu.MenuRes, 0, out _);
            }

            if (control is PictureBox image)
            {
                if (image.Image != null)
                {
                    result.BitmapW = image.Image.Width;
                    result.BitmapH = image.Image.Height;
                }

                result.Stretch = track != null && track.Stretch;
            }
            else if (type == MdType.Shape)
            {
                // A 1.6 shape draws into a bitmap of its own size, so the two agree.
                result.BitmapW = result.Width;
                result.BitmapH = result.Height;
            }

            if (track != null)
            {
                result.FixedW = track.FixedW;
                result.FixedH = track.FixedH;

                if (track.IsShape)
                {
                    result.ShapeStyle = track.Style;
                    result.LineOn = track.LineOn;
                    result.LineWidth = track.LineW;
                    result.LineColor = track.LineCol;
                    result.FillOn = track.FillOn;
                    result.FillColor = track.FillCol;
                }

                for (int i = 0; i < track.Ops.Count; i++)
                {
                    result.AddOp(track.Ops[i]);
                }
            }

            if (result.IsForm0)
            {
                result.Transparency = transparency;
            }

            return result;
        }

        /// <summary>
        /// The registered controls as the model: forms in the order they were made, form0 first,
        /// and in each form or panel its children in z-order.
        /// </summary>
        private void ReadBack(MdDocument document)
        {
            List<MdComponent> components = new List<MdComponent>();
            HashSet<MdComponent> done = new HashSet<MdComponent>();

            for (int i = 0; i < menu.RegistryCount; i++)
            {
                Control control = menu.RegistryControl(i);
                MdComponent component = ReadComponent(document, i);

                if (component == null)
                {
                    Note(
                        LineOf(control), MdReportKind.Unknown,
                        "\"" + menu.RegistryName(i)
                        + "\" is a kind of control the designer does not have.");
                }
                else if (!component.IsForm0)
                {
                    string problem = document.NameProblem(component.Name, null);

                    if (problem.Length > 0)
                    {
                        Note(LineOf(control), MdReportKind.BadName, problem + " Not loaded.");
                        component = null;
                    }
                }

                components.Add(component);
            }

            // Forms first, in the order they were made.
            for (int i = 0; i < menu.RegistryCount; i++)
            {
                MdComponent component = components[i];

                if (component == null || !component.IsForm)
                {
                    continue;
                }

                if (!component.IsForm0)
                {
                    document.AddExistingForm(component);
                }

                done.Add(component);
                Place(component, menu.RegistryControl(i), components, done);
            }

            // Whatever is left has no form above it, or a parent that is neither a form nor a
            // panel.
            for (int i = 0; i < menu.RegistryCount; i++)
            {
                MdComponent component = components[i];

                if (component == null || done.Contains(component))
                {
                    continue;
                }

                Control control = menu.RegistryControl(i);
                Control parent = Menu16.ScriptParent(control);
                int at = IndexOf(parent);

                if (parent == null || at < 0)
                {
                    Note(
                        LineOf(control), MdReportKind.NoParent,
                        "\"" + component.Name + "\" is in no window (its container was deleted,"
                        + " or is a duplicate nothing can reach). Not loaded.");
                }
                else if (menu.RegistryKind(at) == Menu16.KindForm
                    || menu.RegistryKind(at) == Menu16.KindPanel)
                {
                    Note(
                        LineOf(control), MdReportKind.NoParent,
                        "\"" + component.Name + "\" is inside \"" + menu.RegistryName(at)
                        + "\", which is not loaded. Not loaded.");
                }
                else
                {
                    Note(
                        LineOf(control), MdReportKind.BadParent,
                        "\"" + component.Name + "\" is inside \"" + menu.RegistryName(at)
                        + "\", which is not a form or a panel. Not loaded.");
                }
            }
        }

        /// <summary>Place the children of a container, in z-order, then theirs.</summary>
        private void Place(
            MdComponent owner,
            Control control,
            List<MdComponent> components,
            HashSet<MdComponent> done)
        {
            Control box = control is MenuForm form ? form.Surface : control;

            for (int i = 0; i < box.Controls.Count; i++)
            {
                Control child = box.Controls[i];
                int at = IndexOf(child);

                if (at < 0 || components[at] == null || done.Contains(components[at]))
                {
                    continue;
                }

                components[at].Parent = owner;
                owner.Children.Add(components[at]);
                done.Add(components[at]);

                if (components[at].IsContainer)
                {
                    Place(components[at], child, components, done);
                }
            }
        }
    }
}
