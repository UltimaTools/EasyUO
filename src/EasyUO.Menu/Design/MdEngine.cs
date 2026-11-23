// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace EasyUO.Menu.Design
{
    /// <summary>
    /// The MENU Designer's canvas engine (a port of the Pascal <c>mdengine.pas</c>;
    /// docs/menu-designer.md, section 7). The canvas is built by <see cref="Menu16"/> itself: one
    /// engine for the document (names are global in 1.6, as in the file), and a form is rebuilt by
    /// running the sub the generator writes for it, without the lines that show or hide something.
    /// So the canvas shows what the script will show -- label autosize, edit heights,
    /// right-aligned text, clamped form sizes, squeezed shapes, drawings, fonts, colours -- by
    /// construction, and runs the generator's output on every edit.
    ///
    /// The form windows themselves stay hidden: the canvas hosts each form's
    /// <see cref="MenuForm.Surface"/> in its tab. The engine also reads back the sizes controls
    /// give themselves into the model, for the inspector and for snapping.
    /// </summary>
    public sealed class MdEngine : IDisposable
    {
        private sealed class BuiltForm
        {
            public string Name;
            public MdComponent Form;
        }

        private readonly List<BuiltForm> built = new List<BuiltForm>();
        private MdDocument document;
        private Menu16 menu;

        /// <summary>What the last rebuild had to change to make the script work.</summary>
        public List<MdWarning> Warnings { get; } = new List<MdWarning>();

        /// <summary>The engine's own 1.6 state, for the canvas and the inspector.</summary>
        public Menu16 Menu
        {
            get { return menu; }
        }

        /// <summary>A new document: everything goes, form0 is made again, every form is built.</summary>
        public void Reset(MdDocument doc)
        {
            document = doc;
            menu?.Dispose();
            menu = new Menu16();
            menu.Start();
            built.Clear();
            RebuildAll();
        }

        /// <summary>A form removed from the document, or about to get another name.</summary>
        public void Forget(MdComponent form)
        {
            for (int i = built.Count - 1; i >= 0; i--)
            {
                if (built[i].Form == form)
                {
                    DeleteForm(built[i].Name);
                    built.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// <paramref name="form"/> built again from its sub. Names are global, so first everything
        /// the form will build is deleted wherever it is now (a component moved here from another
        /// form), and on form0, which stays, everything on it (so what was deleted, renamed or
        /// moved away goes too); another form goes with all it holds, under the name it was built
        /// with.
        /// </summary>
        public void Rebuild(MdComponent form)
        {
            List<string> mine = new List<string>();

            for (int i = 0; i < document.FormCount; i++)
            {
                foreach (MdComponent component in AllIn(document.Form(i)))
                {
                    if (component.FormOf == form && component != form)
                    {
                        mine.Add(component.Name);
                    }
                }
            }

            for (int i = 0; i < mine.Count; i++)
            {
                if (Registered(mine[i]) != null)
                {
                    MdScript.RunMenuLine(menu, "menu delete " + mine[i]);
                }
            }

            if (form.IsForm0)
            {
                MenuForm window = FormWindow(form);
                mine.Clear();

                if (window != null)
                {
                    for (int i = 0; i < menu.RegistryCount; i++)
                    {
                        if (menu.RegistryControl(i).Parent == window.Surface)
                        {
                            mine.Add(menu.RegistryName(i));
                        }
                    }
                }

                // A name already gone does nothing.
                for (int i = 0; i < mine.Count; i++)
                {
                    MdScript.RunMenuLine(menu, "menu delete " + mine[i]);
                }
            }
            else
            {
                Forget(form);
                DeleteForm(form.Name);
            }

            MdGenerator generator = new MdGenerator();
            List<string> lines = new List<string>();
            generator.FormLines(document, form, lines, true);
            MdScript.RunMenuLines(menu, lines);

            for (int i = 0; i < generator.Warnings.Count; i++)
            {
                Warnings.Add(generator.Warnings[i]);
            }

            if (!form.IsForm0)
            {
                built.Add(new BuiltForm { Name = form.Name, Form = form });
            }

            Measure(form);
        }

        /// <summary>Every form in the document, each from its own sub.</summary>
        public void RebuildAll()
        {
            Warnings.Clear();

            for (int i = 0; i < document.FormCount; i++)
            {
                Rebuild(document.Form(i));
            }
        }

        public Control Control(MdComponent component)
        {
            return Registered(component.Name);
        }

        public MenuForm FormWindow(MdComponent form)
        {
            return Registered(form.Name) as MenuForm;
        }

        /// <summary>The model component a hosted control is, or null.</summary>
        public MdComponent ComponentOf(Control control)
        {
            if (menu == null || control == null)
            {
                return null;
            }

            for (int i = 0; i < menu.RegistryCount; i++)
            {
                if (menu.RegistryControl(i) == control)
                {
                    return document.FindName(menu.RegistryName(i));
                }
            }

            return null;
        }

        /// <summary>
        /// The sizes 1.6 gives a control itself, into the model: what the inspector shows and what
        /// snapping measures. Fixed sizes and sizes on the creating line are the model's already.
        /// </summary>
        public void Measure(MdComponent form)
        {
            for (int i = 0; i < document.FormCount; i++)
            {
                foreach (MdComponent component in AllIn(document.Form(i)))
                {
                    if (component.FormOf != form)
                    {
                        continue;
                    }

                    Control control = Control(component);
                    if (control == null)
                    {
                        continue;
                    }

                    if (component.Row.W == MdSize.Fit
                        || (component.Row.W == MdSize.Auto && !component.FixedW))
                    {
                        component.Width = control.Width;
                    }

                    if (component.Row.H == MdSize.Fit
                        || (component.Row.H == MdSize.Auto && !component.FixedH))
                    {
                        component.Height = control.Height;
                    }

                    // A form's client area as Windows allows it (its minimum size).
                    if (component.IsForm && control is Form window)
                    {
                        component.Width = window.ClientSize.Width;
                        component.Height = window.ClientSize.Height;
                    }
                }
            }
        }

        public void Dispose()
        {
            menu?.Dispose();
            menu = null;
            built.Clear();
        }

        private Control Registered(string name)
        {
            if (menu == null)
            {
                return null;
            }

            string lower = Common.Text.Latin1.AsciiLower(name);

            for (int i = 0; i < menu.RegistryCount; i++)
            {
                if (menu.RegistryName(i) == lower)
                {
                    return menu.RegistryControl(i);
                }
            }

            return null;
        }

        private void DeleteForm(string name)
        {
            if (string.IsNullOrEmpty(name)
                || Common.Text.Latin1.AsciiLower(name) == MdTypes.Form0Name)
            {
                return;
            }

            MdScript.RunMenuLine(menu, "menu delete " + name);
        }

        /// <summary>The components of one form, its panels' too, in depth-first order.</summary>
        private static List<MdComponent> AllIn(MdComponent form)
        {
            List<MdComponent> result = new List<MdComponent>();
            Collect(form, result);
            return result;
        }

        private static void Collect(MdComponent component, List<MdComponent> list)
        {
            list.Add(component);
            for (int i = 0; i < component.ChildCount; i++)
            {
                Collect(component.Child(i), list);
            }
        }
    }

    /// <summary>
    /// The Preview (a port of <c>TMdPreview</c>): the whole saved file's MENU lines run through a
    /// <see cref="Menu16"/> of its own, in the order the file's header calls the subs, so the real
    /// windows appear as the script shows them.
    /// </summary>
    public sealed class MdPreview : IDisposable
    {
        private readonly Menu16 menu = new Menu16();

        public MdPreview(MdDocument document)
        {
            menu.Start();

            MdGenerator generator = new MdGenerator();
            List<string> lines = new List<string>();
            generator.FileLines(document, lines);
            MdScript.RunMenuLines(menu, lines);
        }

        public string MenuButton
        {
            get { return menu.MenuButton; }
        }

        public void Dispose()
        {
            menu.Dispose();
        }
    }
}
