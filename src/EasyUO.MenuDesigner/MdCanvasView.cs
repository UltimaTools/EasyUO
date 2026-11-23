// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;
using EasyUO.Menu;
using EasyUO.Menu.Design;

namespace EasyUO.MenuDesigner
{
    /// <summary>
    /// One form's canvas (a port of the Pascal <c>mdcanvas.pas</c>; docs/menu-designer.md,
    /// sections 7 and 9.2). It hosts the form's Surface, as <see cref="MdEngine"/> builds it,
    /// under a title bar it draws.
    ///
    /// Every window on the hosted surface answers <c>WM_NCHITTEST</c> with <c>HTTRANSPARENT</c>,
    /// so Windows hands the mouse to the canvas itself, which hit-tests the components by their
    /// bounds: buttons never click, edits never take the focus, combos never drop down. Selection
    /// outlines, handles, snap guides and the marquee are small panels above the surface, so they
    /// draw over native controls too, and are hit-test transparent as well.
    ///
    /// Dragging moves or sizes the real controls; on mouse-up the change goes into the model
    /// through <see cref="BeforeChange"/> / <see cref="AfterChange"/>, and the form is built
    /// again.
    /// </summary>
    public sealed class MdCanvasView : Panel
    {
        public const int TitleHeight = 24;
        private const int HandleSize = 6;

        private enum DragMode
        {
            None,
            Move,
            Resize,
            Marquee,
        }

        private enum Grip
        {
            TopLeft,
            Top,
            TopRight,
            Right,
            BottomRight,
            Bottom,
            BottomLeft,
            Left,
        }

        private sealed class Marker : Panel
        {
        }

        /// <summary>A window procedure in front of the control's: transparent to hit-testing.</summary>
        private sealed class HitTransparentWindow : NativeWindow
        {
            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0x0084)   // WM_NCHITTEST
                {
                    message.Result = new IntPtr(-1);   // HTTRANSPARENT
                    return;
                }

                base.WndProc(ref message);
            }
        }

        private readonly MdDocument document;
        private readonly MdEngine engine;
        private readonly MdComponent form;
        private readonly List<MdComponent> selection;
        private readonly List<Marker> markers = new List<Marker>();
        private readonly Dictionary<Control, HitTransparentWindow> hooks =
            new Dictionary<Control, HitTransparentWindow>();

        private Panel surface;
        private int markersUsed;
        private bool titleSelected;

        private DragMode mode;
        private Point down;
        private MdEdges edges;
        private Rectangle[] starts = new Rectangle[0];
        private MdComponent[] dragged = new MdComponent[0];
        private bool moved;

        public MdCanvasView(
            MdDocument document, MdEngine engine, MdComponent form, List<MdComponent> selection)
        {
            this.document = document;
            this.engine = engine;
            this.form = form;
            this.selection = selection;

            DoubleBuffered = true;
            SetStyle(ControlStyles.Selectable, true);
            BackColor = AppTheme.Workspace;
            TabStop = true;
            Snap = MdSnap.Default();
            ShowGrid = true;
        }

        /// <summary>How a move or resize snaps; the main window hands in its settings.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MdSnap Snap { get; set; }

        /// <summary>Draw the grid dots on the form.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowGrid { get; set; }

        /// <summary>The next click on the form places a component of <see cref="PlaceType"/>.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Placing { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MdType PlaceType { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action BeforeChange { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action<MdComponent> AfterChange { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action SelectChanged { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Action Placed { get; set; }

        public MdComponent FormComponent
        {
            get { return form; }
        }

        /// <summary>
        /// After the engine built the form: its Surface into this view, under the title bar.
        /// </summary>
        public void Host()
        {
            MenuForm window = engine.FormWindow(form);
            if (window == null)
            {
                return;
            }

            Panel next = window.Surface;

            if (surface != null && surface != next)
            {
                surface.Paint -= PaintGrid;
                surface.Parent = null;
                surface.Dispose();
            }

            if (surface != next)
            {
                next.Dock = DockStyle.None;
                next.Parent = this;
                surface = next;
                surface.Paint += PaintGrid;
            }

            surface.Dock = DockStyle.None;
            surface.SetBounds(0, TitleHeight, window.ClientSize.Width, window.ClientSize.Height);
            surface.BackColor = window.BackColor;

            SetBounds(
                Left, Top, window.ClientSize.Width, window.ClientSize.Height + TitleHeight);

            Hook(surface);
            BringMarkersToFront();
            Invalidate();
            surface.Invalidate();
            UpdateMarks();
        }

        /// <summary>The component under a view point: the deepest one, else the form.</summary>
        public MdComponent ComponentAt(Point point)
        {
            if (point.Y < TitleHeight)
            {
                return null;
            }

            MdComponent found = HitIn(form, new Point(point.X, point.Y - TitleHeight));
            return found ?? form;
        }

        /// <summary>Where a component is: its parent's origin in the view and its rectangle.</summary>
        public Rectangle ViewRect(MdComponent component)
        {
            Rectangle result = ParentRect(component);

            if (component.IsForm)
            {
                result.Offset(0, TitleHeight);
            }
            else
            {
                Point offset = Offset(component);
                result.Offset(offset.X, offset.Y);
            }

            return result;
        }

        /// <summary>Arrow keys: move by one pixel (Shift: a grid step); with Ctrl, size.</summary>
        public void Nudge(int dx, int dy, bool resize)
        {
            bool any = false;

            for (int i = 0; i < selection.Count; i++)
            {
                if (!selection[i].IsForm)
                {
                    any = true;
                }
            }

            if (!any)
            {
                return;
            }

            BeforeChange?.Invoke();

            for (int i = 0; i < selection.Count; i++)
            {
                MdComponent component = selection[i];
                if (component.IsForm)
                {
                    continue;
                }

                if (resize)
                {
                    if (dx != 0 && component.Row.W != MdSize.Fit)
                    {
                        component.Width = Math.Max(1, component.Width + dx);
                        if (component.Row.W == MdSize.Auto)
                        {
                            component.FixedW = true;
                        }
                    }

                    if (dy != 0 && component.Row.H != MdSize.Fit)
                    {
                        component.Height = Math.Max(1, component.Height + dy);
                        if (component.Row.H == MdSize.Auto)
                        {
                            component.FixedH = true;
                        }
                    }

                    if ((component.Row.Drawing || component.TypeId == MdType.Shape)
                        && !component.Stretch)
                    {
                        component.BitmapW = component.Width;
                        component.BitmapH = component.Height;
                    }
                }
                else
                {
                    component.Left += dx;
                    component.Top += dy;
                }
            }

            AfterChange?.Invoke(form);
        }

        /// <summary>
        /// Takes the form's Surface out of this view before the view goes: detached when the
        /// form still lives, disposed when it does not.
        /// </summary>
        public void ReleaseSurface(bool dispose)
        {
            if (surface == null)
            {
                return;
            }

            surface.Paint -= PaintGrid;

            if (!surface.IsDisposed)
            {
                if (dispose)
                {
                    surface.Dispose();
                }
                else
                {
                    surface.Parent = null;
                }
            }

            surface = null;
        }

        /// <summary>Redraw the outlines and handles over the hosted controls.</summary>
        public void UpdateMarks()
        {
            markersUsed = 0;

            if (surface != null)
            {
                foreach (MdComponent component in document.AllComponents())
                {
                    if (component.TypeId == MdType.Panel && component.FormOf == form)
                    {
                        Outline(ViewRect(component), AppTheme.PanelOutline, true);
                    }
                }

                for (int i = 0; i < selection.Count; i++)
                {
                    MdComponent component = selection[i];
                    if (component.FormOf != form)
                    {
                        continue;
                    }

                    Rectangle rectangle = ViewRect(component);

                    if (!component.IsForm)
                    {
                        Outline(
                            Rectangle.FromLTRB(
                                rectangle.Left - 1, rectangle.Top - 1,
                                rectangle.Right + 1, rectangle.Bottom + 1),
                            AppTheme.Selection, true);
                    }

                    if (selection.Count == 1)
                    {
                        for (int h = 0; h <= (int)Grip.Left; h++)
                        {
                            Grip handle = (Grip)h;

                            if (Resizable(component, handle))
                            {
                                HandleRect(rectangle, handle, out Rectangle box);
                                Mark(box, AppTheme.Selection);
                            }
                        }
                    }
                }
            }

            HideUnusedMarkers();

            bool active = selection.IndexOf(form) >= 0;
            if (active != titleSelected)
            {
                titleSelected = active;
                Invalidate(new Rectangle(0, 0, Width, TitleHeight));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Rectangle title = new Rectangle(0, 0, Width, TitleHeight);
            using (SolidBrush brush = new SolidBrush(
                titleSelected ? AppTheme.Header : AppTheme.HeaderInactive))
            {
                e.Graphics.FillRectangle(brush, title);
            }

            Rectangle text = new Rectangle(8, 0, Math.Max(0, Width - 16), TitleHeight);
            TextRenderer.DrawText(
                e.Graphics, form.Text + "   (" + form.Name + ")", Font, text,
                AppTheme.HeaderText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            using (Pen pen = new Pen(AppTheme.GutterEdge))
            {
                e.Graphics.DrawLine(pen, 0, TitleHeight - 1, Width, TitleHeight - 1);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    return true;
                default:
                    return base.IsInputKey(keyData);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            int step = e.Shift ? Math.Max(1, Snap.Grid) : 1;

            switch (e.KeyCode)
            {
                case Keys.Left:
                    Nudge(-step, 0, e.Control);
                    break;

                case Keys.Right:
                    Nudge(step, 0, e.Control);
                    break;

                case Keys.Up:
                    Nudge(0, -step, e.Control);
                    break;

                case Keys.Down:
                    Nudge(0, step, e.Control);
                    break;

                case Keys.Escape:
                    Placing = false;
                    break;

                default:
                    return;
            }

            e.Handled = true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            Focus();

            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            down = e.Location;
            moved = false;
            mode = DragMode.None;

            if (Placing)
            {
                Placing = false;
                MdComponent box = ContainerAt(e.Location, null);
                Point position = box.IsForm
                    ? new Point(e.Location.X, e.Location.Y - TitleHeight)
                    : Subtract(e.Location, ViewRect(box).Location);

                if (Snap.ToGrid && Snap.Grid > 1)
                {
                    position = new Point(
                        SnapToGrid(position.X), SnapToGrid(position.Y));
                }

                BeforeChange?.Invoke();
                MdComponent created = document.Add(PlaceType, box, position.X, position.Y);
                selection.Clear();
                selection.Add(created);
                AfterChange?.Invoke(form);
                Placed?.Invoke();
                return;
            }

            if (HandleAt(e.Location, out Grip handle))
            {
                mode = DragMode.Resize;
                edges = EdgesOf(handle);
            }
            else
            {
                MdComponent component = ComponentAt(e.Location);
                if (component == null)
                {
                    return;
                }

                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    if (selection.Contains(component))
                    {
                        selection.Remove(component);
                    }
                    else
                    {
                        selection.Add(component);
                    }
                }
                else if (!selection.Contains(component))
                {
                    selection.Clear();
                    selection.Add(component);
                }

                SelectChanged?.Invoke();

                if (component.IsForm)
                {
                    mode = DragMode.Marquee;
                }
                else
                {
                    mode = DragMode.Move;
                    edges = MdEdges.All;
                }
            }

            // What is dragged: the selection in this form, forms and their children aside.
            List<MdComponent> parts = new List<MdComponent>();
            List<Rectangle> boxes = new List<Rectangle>();

            if (mode == DragMode.Move || mode == DragMode.Resize)
            {
                for (int i = 0; i < selection.Count; i++)
                {
                    MdComponent component = selection[i];
                    if (component.FormOf != form || (component.IsForm && mode == DragMode.Move))
                    {
                        continue;
                    }

                    parts.Add(component);
                    boxes.Add(ParentRect(component));
                }
            }

            dragged = parts.ToArray();
            starts = boxes.ToArray();

            if ((mode == DragMode.Move || mode == DragMode.Resize) && dragged.Length == 0)
            {
                mode = DragMode.None;
            }

            Capture = true;
            UpdateMarks();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (mode == DragMode.None)
            {
                Cursor = HandleAt(e.Location, out Grip hover)
                    ? CursorOf(hover)
                    : Placing ? Cursors.Cross : Cursors.Default;
                return;
            }

            int dx = e.X - down.X;
            int dy = e.Y - down.Y;

            if (!moved && Math.Abs(dx) < 2 && Math.Abs(dy) < 2)
            {
                return;
            }

            moved = true;

            if (mode == DragMode.Marquee)
            {
                markersUsed = 0;
                Outline(
                    Rectangle.FromLTRB(
                        Math.Min(down.X, e.X), Math.Min(down.Y, e.Y),
                        Math.Max(down.X, e.X) + 1, Math.Max(down.Y, e.Y) + 1),
                    AppTheme.Selection, true);
                HideUnusedMarkers();
                return;
            }

            MdSnap snap = Snap;
            if ((ModifierKeys & Keys.Alt) != 0)
            {
                snap.ToGrid = false;
                snap.ToEdges = false;
            }

            // Snap the first dragged component; the others follow it.
            MdComponent first = dragged[0];
            Rectangle movedRect = MdGeometry.MovedRect(starts[0], edges, dx, dy);
            Rectangle parentBox;

            if (first.IsForm)
            {
                parentBox = new Rectangle(0, 0, 100000, 100000);
            }
            else if (first.Parent.IsForm)
            {
                parentBox = new Rectangle(0, 0, surface.Width, surface.Height);
            }
            else
            {
                Rectangle box = ParentRect(first.Parent);
                parentBox = new Rectangle(0, 0, box.Width, box.Height);
            }

            Rectangle snapped = MdGeometry.SnapRect(
                movedRect, edges, Siblings(first), parentBox, snap, out MdGuide[] guides);

            dx += snapped.Left - movedRect.Left;
            dy += snapped.Top - movedRect.Top;

            if (mode == DragMode.Resize)
            {
                SetLive(first, snapped);
            }
            else
            {
                for (int i = 0; i < dragged.Length; i++)
                {
                    SetLive(dragged[i], MdGeometry.MovedRect(starts[i], edges, dx, dy));
                }
            }

            UpdateMarks();
            markersUsed = 0;

            Point offset = first.IsForm
                ? new Point(0, TitleHeight)
                : Offset(first);

            for (int i = 0; i < guides.Length; i++)
            {
                if (guides[i].Vertical)
                {
                    Mark(
                        new Rectangle(
                            offset.X + guides[i].Pos, 0, 1, Height),
                        AppTheme.Guide);
                }
                else
                {
                    Mark(
                        new Rectangle(
                            0, offset.Y + guides[i].Pos, Width, 1),
                        AppTheme.Guide);
                }
            }

            HideUnusedMarkers();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;

            if (mode == DragMode.Marquee && moved)
            {
                Rectangle box = Rectangle.FromLTRB(
                    Math.Min(down.X, e.X), Math.Min(down.Y, e.Y),
                    Math.Max(down.X, e.X), Math.Max(down.Y, e.Y));

                if ((ModifierKeys & Keys.Shift) == 0)
                {
                    selection.Clear();
                }

                for (int i = 0; i < form.ChildCount; i++)
                {
                    MdComponent child = form.Child(i);
                    if (ViewRect(child).IntersectsWith(box) && !selection.Contains(child))
                    {
                        selection.Add(child);
                    }
                }

                if (selection.Count == 0)
                {
                    selection.Add(form);
                }

                SelectChanged?.Invoke();
            }
            else if ((mode == DragMode.Move || mode == DragMode.Resize) && moved)
            {
                Commit();
            }

            mode = DragMode.None;
            markersUsed = 0;   // the guides and the marquee go
            HideUnusedMarkers();
            UpdateMarks();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && surface != null)
            {
                surface.Paint -= PaintGrid;
            }

            base.Dispose(disposing);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // The live positions and sizes into the model; a drop onto another form or panel moves
        // the component into it.

        private void Commit()
        {
            BeforeChange?.Invoke();

            for (int i = 0; i < dragged.Length; i++)
            {
                MdComponent component = dragged[i];

                if (component.IsForm)
                {
                    component.Width = surface.Width;
                    component.Height = surface.Height;
                    continue;
                }

                Rectangle rectangle = ParentRect(component);
                component.Left = rectangle.Left;
                component.Top = rectangle.Top;

                bool widthChanged = rectangle.Width != starts[i].Width
                    || (mode == DragMode.Resize
                        && (edges & (MdEdges.Left | MdEdges.Right)) != 0);
                bool heightChanged = rectangle.Height != starts[i].Height
                    || (mode == DragMode.Resize
                        && (edges & (MdEdges.Top | MdEdges.Bottom)) != 0);

                if (widthChanged)
                {
                    component.Width = rectangle.Width;
                    if (component.Row.W == MdSize.Auto)
                    {
                        component.FixedW = true;
                    }
                }

                if (heightChanged)
                {
                    component.Height = rectangle.Height;
                    if (component.Row.H == MdSize.Auto)
                    {
                        component.FixedH = true;
                    }
                }

                if ((component.Row.Drawing || component.TypeId == MdType.Shape)
                    && !component.Stretch)
                {
                    component.BitmapW = component.Width;
                    component.BitmapH = component.Height;
                }
            }

            // One component dropped onto another container.
            if (mode == DragMode.Move && dragged.Length == 1)
            {
                MdComponent component = dragged[0];
                Point drop = PointToClient(Cursor.Position);
                MdComponent box = ContainerAt(drop, component);

                if (box != component.Parent && document.CanMoveTo(component, box))
                {
                    Point origin = ViewRect(component).Location;

                    if (box.IsForm)
                    {
                        origin.Offset(0, -TitleHeight);
                    }
                    else
                    {
                        origin = Subtract(origin, ViewRect(box).Location);
                    }

                    document.MoveTo(component, box);
                    component.Left = origin.X;
                    component.Top = origin.Y;
                }
            }

            AfterChange?.Invoke(form);
        }

        ////////////////////////////////////////////////////////////////////////////////

        private Rectangle ParentRect(MdComponent component)
        {
            if (component.IsForm)
            {
                return new Rectangle(0, 0, component.Width, component.Height);
            }

            Control control = engine.Control(component);
            return control != null
                ? control.Bounds
                : new Rectangle(component.Left, component.Top, component.Width, component.Height);
        }

        private Point Offset(MdComponent component)
        {
            Point result = new Point(0, TitleHeight);

            for (MdComponent parent = component.Parent;
                parent != null && !parent.IsForm;
                parent = parent.Parent)
            {
                Control control = engine.Control(parent);
                if (control != null)
                {
                    result.Offset(control.Left, control.Top);
                }
            }

            return result;
        }

        private MdComponent HitIn(MdComponent container, Point point)
        {
            for (int i = container.ChildCount - 1; i >= 0; i--)
            {
                MdComponent child = container.Child(i);
                Rectangle rectangle = ParentRect(child);

                if (!rectangle.Contains(point))
                {
                    continue;
                }

                if (child.IsContainer)
                {
                    MdComponent deeper = HitIn(
                        child, new Point(point.X - rectangle.X, point.Y - rectangle.Y));
                    if (deeper != null)
                    {
                        return deeper;
                    }
                }

                return child;
            }

            return null;
        }

        /// <summary>
        /// The form or panel a point drops into, leaving out <paramref name="skip"/> and what is
        /// inside it.
        /// </summary>
        private MdComponent ContainerAt(Point point, MdComponent skip)
        {
            return FindContainer(
                form, new Point(point.X, point.Y - TitleHeight), skip);
        }

        private MdComponent FindContainer(MdComponent container, Point point, MdComponent skip)
        {
            for (int i = container.ChildCount - 1; i >= 0; i--)
            {
                MdComponent child = container.Child(i);
                if (child == skip || !child.IsContainer)
                {
                    continue;
                }

                Rectangle rectangle = ParentRect(child);
                if (rectangle.Contains(point))
                {
                    return FindContainer(
                        child, new Point(point.X - rectangle.X, point.Y - rectangle.Y), skip);
                }
            }

            return container;
        }

        private Rectangle[] Siblings(MdComponent component)
        {
            List<Rectangle> result = new List<Rectangle>();

            if (component.Parent == null)
            {
                return result.ToArray();
            }

            for (int i = 0; i < component.Parent.ChildCount; i++)
            {
                MdComponent sibling = component.Parent.Child(i);
                if (!selection.Contains(sibling))
                {
                    result.Add(ParentRect(sibling));
                }
            }

            return result.ToArray();
        }

        private void SetLive(MdComponent component, Rectangle rectangle)
        {
            if (component.IsForm)
            {
                MenuForm window = engine.FormWindow(form);
                if (window == null)
                {
                    return;
                }

                surface.SetBounds(
                    0, TitleHeight, rectangle.Width, rectangle.Height);
                SetBounds(
                    Left, Top, rectangle.Width, rectangle.Height + TitleHeight);
                return;
            }

            Control control = engine.Control(component);
            if (control != null)
            {
                control.Bounds = rectangle;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Marks: outlines, handles and guides as small panels above the hosted controls.

        private void Outline(Rectangle rectangle, Color colour, bool border)
        {
            if (border)
            {
                Mark(new Rectangle(rectangle.Left, rectangle.Top, rectangle.Width, 1), colour);
                Mark(
                    new Rectangle(
                        rectangle.Left, rectangle.Bottom - 1, rectangle.Width, 1),
                    colour);
                Mark(new Rectangle(rectangle.Left, rectangle.Top, 1, rectangle.Height), colour);
                Mark(
                    new Rectangle(
                        rectangle.Right - 1, rectangle.Top, 1, rectangle.Height),
                    colour);
            }
        }

        private void Mark(Rectangle rectangle, Color colour)
        {
            Marker marker;

            if (markersUsed < markers.Count)
            {
                marker = markers[markersUsed];
            }
            else
            {
                marker = new Marker();
                marker.Parent = this;
                markers.Add(marker);
                Hook(marker);
            }

            markersUsed++;
            marker.BackColor = colour;

            if (marker.Bounds != rectangle)
            {
                marker.Bounds = rectangle;
            }

            if (!marker.Visible)
            {
                marker.Visible = true;
            }

            marker.BringToFront();
        }

        private void HideUnusedMarkers()
        {
            for (int i = markersUsed; i < markers.Count; i++)
            {
                if (markers[i].Visible)
                {
                    markers[i].Visible = false;
                }
            }
        }

        private void BringMarkersToFront()
        {
            for (int i = 0; i < markers.Count; i++)
            {
                markers[i].BringToFront();
            }
        }

        private static void HandleRect(Rectangle rectangle, Grip handle, out Rectangle box)
        {
            int x;
            int y;

            switch (handle)
            {
                case Grip.TopLeft:
                case Grip.Left:
                case Grip.BottomLeft:
                    x = rectangle.Left;
                    break;

                case Grip.Top:
                case Grip.Bottom:
                    x = (rectangle.Left + rectangle.Right) / 2;
                    break;

                default:
                    x = rectangle.Right;
                    break;
            }

            switch (handle)
            {
                case Grip.TopLeft:
                case Grip.Top:
                case Grip.TopRight:
                    y = rectangle.Top;
                    break;

                case Grip.Left:
                case Grip.Right:
                    y = (rectangle.Top + rectangle.Bottom) / 2;
                    break;

                default:
                    y = rectangle.Bottom;
                    break;
            }

            box = new Rectangle(
                x - HandleSize / 2, y - HandleSize / 2, HandleSize, HandleSize);
        }

        /// <summary>
        /// Which edges of a component the user can drag. A form only grows from its right and
        /// bottom.
        /// </summary>
        private static bool Resizable(MdComponent component, Grip handle)
        {
            MdTypeRow row = component.Row;
            bool width = row.W != MdSize.Fit;
            bool height = row.H != MdSize.Fit;
            bool result;

            if (component.IsForm)
            {
                result = handle == Grip.Right || handle == Grip.Bottom
                    || handle == Grip.BottomRight;
            }
            else
            {
                switch (handle)
                {
                    case Grip.Left:
                    case Grip.Right:
                        result = width;
                        break;

                    case Grip.Top:
                    case Grip.Bottom:
                        result = height;
                        break;

                    default:
                        result = width && height;
                        break;
                }
            }

            if (component.TypeId == MdType.Shape
                && (component.ShapeStyle == 1 || component.ShapeStyle == 5
                    || component.ShapeStyle == 6))
            {
                result = handle == Grip.TopLeft || handle == Grip.TopRight
                    || handle == Grip.BottomLeft || handle == Grip.BottomRight;
            }

            return result;
        }

        private bool HandleAt(Point point, out Grip handle)
        {
            handle = Grip.TopLeft;

            if (selection.Count != 1)
            {
                return false;
            }

            MdComponent component = selection[0];
            if (component.FormOf != form)
            {
                return false;
            }

            Rectangle rectangle = ViewRect(component);

            for (int i = 0; i <= (int)Grip.Left; i++)
            {
                Grip candidate = (Grip)i;

                if (!Resizable(component, candidate))
                {
                    continue;
                }

                HandleRect(rectangle, candidate, out Rectangle box);
                box.Inflate(2, 2);

                if (box.Contains(point))
                {
                    handle = candidate;
                    return true;
                }
            }

            return false;
        }

        private static MdEdges EdgesOf(Grip handle)
        {
            switch (handle)
            {
                case Grip.TopLeft:
                    return MdEdges.Left | MdEdges.Top;

                case Grip.Top:
                    return MdEdges.Top;

                case Grip.TopRight:
                    return MdEdges.Right | MdEdges.Top;

                case Grip.Right:
                    return MdEdges.Right;

                case Grip.BottomRight:
                    return MdEdges.Right | MdEdges.Bottom;

                case Grip.Bottom:
                    return MdEdges.Bottom;

                case Grip.BottomLeft:
                    return MdEdges.Left | MdEdges.Bottom;

                default:
                    return MdEdges.Left;
            }
        }

        private static Cursor CursorOf(Grip handle)
        {
            switch (handle)
            {
                case Grip.TopLeft:
                case Grip.BottomRight:
                    return Cursors.SizeNWSE;

                case Grip.TopRight:
                case Grip.BottomLeft:
                    return Cursors.SizeNESW;

                case Grip.Top:
                case Grip.Bottom:
                    return Cursors.SizeNS;

                default:
                    return Cursors.SizeWE;
            }
        }

        private void PaintGrid(object sender, PaintEventArgs e)
        {
            if (!ShowGrid || Snap.Grid < 4)
            {
                return;
            }

            using (SolidBrush brush = new SolidBrush(AppTheme.WorkspaceDot))
            {
                for (int y = 0; y < surface.Height; y += Snap.Grid)
                {
                    for (int x = 0; x < surface.Width; x += Snap.Grid)
                    {
                        e.Graphics.FillRectangle(brush, x, y, 1, 1);
                    }
                }
            }
        }

        private int SnapToGrid(int value)
        {
            return (int)Math.Round((double)value / Snap.Grid) * Snap.Grid;
        }

        private static Point Subtract(Point left, Point right)
        {
            return new Point(left.X - right.X, left.Y - right.Y);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Hit-test transparency for the hosted controls.

        private void Hook(Control control)
        {
            if (control == null)
            {
                return;
            }

            IntPtr handle = control.Handle;

            if (!hooks.TryGetValue(control, out HitTransparentWindow window)
                || window.Handle != handle)
            {
                window = new HitTransparentWindow();
                window.AssignHandle(handle);
                hooks[control] = window;
            }

            foreach (Control child in control.Controls)
            {
                Hook(child);
            }
        }
    }
}
