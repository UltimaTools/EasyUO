// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyUO.Common.UI;
using EasyUO.Menu.Design;

namespace EasyUO.MenuDesigner
{
    public sealed partial class DesignerForm
    {
        ////////////////////////////////////////////////////////////////////////////////
        // The palette.

        private void PaletteClick(object sender, EventArgs e)
        {
            Button button = (Button)sender;
            MdType type = (MdType)button.Tag;
            MdCanvasView view = ActiveView;

            if (view == null)
            {
                return;
            }

            if (placingType == type)
            {
                DonePlacing();
                statusMessage.Text = string.Empty;
                return;
            }

            DonePlacing();
            placingType = type;

            for (int i = 0; i < views.Count; i++)
            {
                views[i].Placing = views[i] == view;
                views[i].PlaceType = type;
            }

            button.BackColor = AppTheme.Header;
            statusMessage.Text = "Click on the form to place a " + MdTypes.Row(type).Name
                + " (Esc: cancel)";
        }

        private void DonePlacing()
        {
            placingType = null;

            for (int i = 0; i < views.Count; i++)
            {
                views[i].Placing = false;
            }

            for (int i = 0; i < paletteButtons.Count; i++)
            {
                paletteButtons[i].BackColor = AppTheme.Gutter;
            }

            statusMessage.Text = string.Empty;
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Editing commands.

        private void DoDelete()
        {
            if (selection.Count == 0)
            {
                return;
            }

            List<MdComponent> gone = new List<MdComponent>();

            for (int i = 0; i < selection.Count; i++)
            {
                if (!selection[i].IsForm0)
                {
                    gone.Add(selection[i]);
                }
            }

            if (gone.Count == 0)
            {
                ShowMessageText("form0 is the main window: it cannot be deleted.");
                return;
            }

            bool whole = false;

            for (int i = 0; i < gone.Count; i++)
            {
                if (gone[i].IsForm)
                {
                    whole = true;
                }
            }

            if (whole && MessageBox.Show(
                this,
                "Delete the form with everything in it?",
                "MENU Designer",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            BeforeChange();

            // A component inside another one going too goes with it.
            for (int i = gone.Count - 1; i >= 0; i--)
            {
                for (MdComponent parent = gone[i].Parent; parent != null; parent = parent.Parent)
                {
                    if (gone.Contains(parent))
                    {
                        gone.RemoveAt(i);
                        break;
                    }
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                if (gone[i].IsForm)
                {
                    engine.Forget(gone[i]);
                }

                document.Remove(gone[i]);
            }

            selection.Clear();
            AfterChange(null);
        }

        private void DoDeleteForm()
        {
            MdCanvasView view = ActiveView;
            if (view == null)
            {
                return;
            }

            selection.Clear();
            selection.Add(view.FormComponent);
            DoDelete();
        }

        private void SelectAll()
        {
            MdCanvasView view = ActiveView;
            if (view == null)
            {
                return;
            }

            selection.Clear();
            selection.AddRange(view.FormComponent.Children);
            SelectionChanged();
        }

        /// <summary>The selection, in the parent of its first component, against that first one.</summary>
        private void DoAlign(MdAlignOp op)
        {
            if (selection.Count == 0 || selection[0].IsForm)
            {
                return;
            }

            MdComponent parent = selection[0].Parent;
            List<MdComponent> parts = new List<MdComponent>();

            for (int i = 0; i < selection.Count; i++)
            {
                if (selection[i].Parent == parent)
                {
                    parts.Add(selection[i]);
                }
            }

            if (parts.Count < 2 && op != MdAlignOp.ParentH && op != MdAlignOp.ParentV)
            {
                ShowMessageText("Select two or more components in the same form or panel.");
                return;
            }

            Rectangle[] rectangles = new Rectangle[parts.Count];

            for (int i = 0; i < parts.Count; i++)
            {
                rectangles[i] = new Rectangle(
                    parts[i].Left, parts[i].Top, parts[i].Width, parts[i].Height);
            }

            MdGeometry.AlignRects(
                rectangles, op, new Rectangle(0, 0, parent.Width, parent.Height));

            BeforeChange();

            for (int i = 0; i < parts.Count; i++)
            {
                MdComponent component = parts[i];
                component.Left = rectangles[i].Left;
                component.Top = rectangles[i].Top;

                if (rectangles[i].Width != component.Width)
                {
                    component.Width = rectangles[i].Width;
                    if (component.Row.W == MdSize.Auto)
                    {
                        component.FixedW = true;
                    }
                }

                if (rectangles[i].Height != component.Height)
                {
                    component.Height = rectangles[i].Height;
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

            AfterChange(parent.FormOf);
        }

        /// <summary>Z-order is creation order in the script: in front means created later.</summary>
        private void DoZOrder(bool front)
        {
            MdComponent changed = null;

            for (int i = 0; i < selection.Count; i++)
            {
                MdComponent component = selection[i];
                if (component.IsForm)
                {
                    continue;
                }

                if (changed == null)
                {
                    BeforeChange();
                }

                component.Parent.Children.Remove(component);

                if (front)
                {
                    component.Parent.Children.Add(component);
                }
                else
                {
                    component.Parent.Children.Insert(0, component);
                }

                changed = component.FormOf;
            }

            if (changed != null)
            {
                AfterChange(changed);
            }
        }

        private void DoNewForm()
        {
            BeforeChange();
            MdComponent form = document.AddForm(string.Empty);
            selection.Clear();
            selection.Add(form);
            AfterChange(null);

            if (document.FormCount > 0)
            {
                updating = true;
                pages.SelectedIndex = document.FormCount - 1;
                updating = false;
            }
        }

        private void DoMoveForm(int delta)
        {
            MdCanvasView view = ActiveView;
            if (view == null || view.FormComponent.IsForm0)
            {
                return;
            }

            int index = pages.SelectedIndex + delta;
            if (index < 1 || index >= document.FormCount)
            {
                return;
            }

            BeforeChange();
            document.MoveForm(view.FormComponent, index);
            AfterChange(null);
            updating = true;
            pages.SelectedIndex = index;
            updating = false;
        }

        private void DoGridSize()
        {
            using (MdInputDialog dialog = new MdInputDialog(
                "Grid size", "Pixels between grid points (4 to 64):", snap.Grid.ToString()))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                if (!int.TryParse(dialog.Value.Trim(), out int value) || value < 4 || value > 64)
                {
                    ShowMessageText("The grid size is a number from 4 to 64.");
                    return;
                }

                snap.Grid = value;
                RefreshViews();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        // Preview.

        private void TogglePreview()
        {
            if (preview != null)
            {
                preview.Dispose();
                preview = null;
                previewTimer.Enabled = false;
                previewButton.Text = "Preview";
                previewItem.Checked = false;
                statusMessage.Text = string.Empty;
                return;
            }

            preview = new MdPreview(document);
            previewButton.Text = "Stop preview";
            previewItem.Checked = true;

            if (previewTimer == null)
            {
                previewTimer = new Timer();
                previewTimer.Interval = 250;
                previewTimer.Tick += delegate
                {
                    if (preview != null)
                    {
                        statusMessage.Text = "Preview: #MenuButton = " + preview.MenuButton;
                    }
                };
            }

            previewTimer.Enabled = true;
            statusMessage.Text = "Preview: #MenuButton = " + preview.MenuButton;
        }
    }
}
