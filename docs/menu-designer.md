# NeoEzUO MENU Designer

`NeoEzUOMenuDesigner.exe` lays out EasyUO **1.6 MENU** windows visually and writes
the matching `.euo` script. It reads those scripts back, so a window can be
designed, saved, pasted into another script, and edited again later.

The designer is included in every NeoEzUO release. It is a separate program from
the script editor.

## The window

| Area | What it does |
|---|---|
| **Palette** (left) | The 1.6 control types. Click one, then click on a form to place it; press Esc to cancel. |
| **Structure** (left, below the palette) | The forms and their child controls. Select a component here or on the canvas. |
| **Canvas** (centre) | One tab per form, drawn by the real 1.6 MENU code. Drag to move, drag the handles to resize. |
| **Inspector** (right) | The selected component's properties: name, position, size, text, colours, alignment and the rest. |
| **Script** (bottom) | The generated MENU script. It updates as the canvas changes. |
| **Messages** (bottom) | Problems found while reading a script, and save/read status. |

## A first window

1. **File → New design**.
2. **Form → New form** to add the first window.
3. Click a control in the palette, then click inside the form to place it.
4. Set its caption, name and other properties in the inspector.
5. Press **F9** or click **Preview** to see the form as the script will build it.
6. **File → Save** writes a plain `.euo` file.

A saved file starts with `menu reforge mode 1.6`, calls one `menu_<form>` sub per
form, then waits for the window's `#MenuButton` and halts. Each sub builds its
form from scratch, so calling it again rebuilds the window. The forms and subs can
be pasted into a larger script; call the `menu_<form>` sub when the window should
appear.

## Opening an existing script

- **File → Open** reads an `.euo` or `.txt` script.
- **File → Paste script** reads the clipboard instead.

Only `menu` lines are imported; the rest of the script is ignored. If the file
contained other lines, or MENU lines the designer could not read, saving over it
asks first because those lines would be lost. Save As under a new name to keep the
original intact.

The designer always writes 1.6 MENU code. A script that would run under the old
1.5 logic is read as 1.6, and the generated file starts with
`menu reforge mode 1.6`; the Messages pane records the difference.

## Editing the generated script

The script pane is editable. After changing it by hand, press **Ctrl+Enter** or
click **Apply to canvas** to read it back into the designer. This is the same
importer as **File → Open**, so only 1.6 MENU lines are read.

## Grid and alignment

- **View → Show grid** draws the layout grid.
- **View → Snap to grid** and **Snap to components** control snapping. Hold Alt
  while dragging to turn snapping off temporarily.
- **View → Grid size** sets a grid from 4 to 64 pixels.
- **Arrange** aligns, centres, distributes and sizes a multiple selection, and
  controls z-order.

## Limits

- The designer writes **MENU 1.6** only. It does not produce 1.5 windows.
- It lays out MENU windows; it does not run the rest of your script.
- Properties that 1.6 does not have are not offered.
- The generated script uses the same 1.6 quirks as the interpreter; the canvas is
  the reference for what the script will draw.
