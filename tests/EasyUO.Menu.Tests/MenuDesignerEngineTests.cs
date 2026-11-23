// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Windows.Forms;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The canvas engine (a port of the Pascal <c>mdengine.pas</c>): forms built by the real 1.6
    /// engine from the generated canvas subs, components found by name, sizes measured back into
    /// the model, and a rebuild replacing what the form held before.
    /// </summary>
    [TestFixture]
    public class MenuDesignerEngineTests
    {
        private MdDocument doc;
        private MdEngine engine;

        [SetUp]
        public void SetUp()
        {
            doc = new MdDocument();
            engine = new MdEngine();
        }

        [TearDown]
        public void TearDown()
        {
            engine.Dispose();
        }

        private void Reset()
        {
            engine.Reset(doc);
        }

        [Test]
        public void Form0_is_built_from_its_own_sub()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 10, 10, "ok");
            button.Text = "OK";

            Reset();

            MenuForm window = engine.FormWindow(doc.Form0);
            Assert.That(window, Is.Not.Null);
            Assert.That(window.Visible, Is.False, "the form itself stays hidden");

            Control control = engine.Control(button);
            Assert.That(control, Is.Not.Null);
            Assert.That(control.Text, Is.EqualTo("OK"));
            Assert.That(control.Parent, Is.SameAs(window.Surface));
            Assert.That(engine.ComponentOf(control), Is.SameAs(button));
        }

        [Test]
        public void Auto_sizes_are_measured_back()
        {
            MdComponent text = doc.Add(MdType.Text, doc.Form0, 10, 10, "t");
            text.Text = "A rather wide caption";

            Reset();

            Control control = engine.Control(text);
            Assert.That(control, Is.Not.Null);
            Assert.That(text.Width, Is.EqualTo(control.Width));
            Assert.That(text.Width, Is.GreaterThan(40), "wider than the new text default");
            Assert.That(text.Height, Is.EqualTo(control.Height));
        }

        [Test]
        public void A_rebuild_replaces_the_old_controls()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 10, 10, "ok");
            button.Text = "First";
            Reset();

            button.Text = "Second";
            engine.Rebuild(doc.Form0);

            Assert.That(engine.Control(button).Text, Is.EqualTo("Second"));
            Assert.That(CountNamed("ok"), Is.EqualTo(1), "no duplicate left behind");
        }

        [Test]
        public void A_deleted_component_leaves_the_window()
        {
            MdComponent keep = doc.Add(MdType.Button, doc.Form0, 10, 10, "keep");
            MdComponent gone = doc.Add(MdType.Button, doc.Form0, 10, 40, "gone");
            Reset();

            doc.Remove(gone);
            engine.Rebuild(doc.Form0);

            Assert.That(engine.Control(keep), Is.Not.Null);
            Assert.That(engine.Control(gone), Is.Null);
        }

        [Test]
        public void A_moved_component_is_built_in_its_new_parent()
        {
            MdComponent panel = doc.Add(MdType.Panel, doc.Form0, 10, 10, "box");
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 20, 20, "ok");
            Reset();

            doc.MoveTo(button, panel);
            engine.Rebuild(doc.Form0);

            Assert.That(engine.Control(button).Parent, Is.SameAs(engine.Control(panel)));
        }

        [Test]
        public void Other_forms_get_their_own_window_once()
        {
            MdComponent form = doc.AddForm("opts");
            MdComponent button = doc.Add(MdType.Button, form, 5, 5, "ok");
            form.Visible = true;

            Reset();

            MenuForm window = engine.FormWindow(form);
            Assert.That(window, Is.Not.Null);
            Assert.That(window.Visible, Is.False, "the canvas shows the surface, not the window");
            Assert.That(engine.Control(button), Is.Not.Null);

            engine.Rebuild(form);
            engine.Rebuild(form);

            Assert.That(CountNamed("ok"), Is.EqualTo(1), "each rebuild replaces the last");
            Assert.That(engine.Warnings, Is.Empty);
        }

        [Test]
        public void Forgetting_a_form_deletes_its_window()
        {
            MdComponent form = doc.AddForm("opts");
            Reset();

            Control before = engine.Control(form);
            Assert.That(before, Is.Not.Null);

            engine.Forget(form);
            Assert.That(engine.Control(form), Is.Null, "the old name is gone");
            Assert.That(before.IsDisposed, Is.True);
        }

        [Test]
        public void A_warning_reaches_the_engine()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            button.Text = ". Hi %name ;)";

            Reset();

            Assert.That(engine.Warnings.Count, Is.EqualTo(1));
            Assert.That(engine.Warnings[0].Component, Is.SameAs(button));
            Assert.That(engine.Warnings[0].ToString(), Does.StartWith("ok: text:"));
        }

        [Test]
        public void A_form_sizes_itself_to_its_client_area()
        {
            doc.Form0.Width = 400;
            doc.Form0.Height = 200;

            Reset();

            MenuForm window = engine.FormWindow(doc.Form0);
            Assert.That(doc.Form0.Width, Is.EqualTo(window.ClientSize.Width));
            Assert.That(doc.Form0.Height, Is.EqualTo(window.ClientSize.Height));
        }

        private int CountNamed(string name)
        {
            int count = 0;

            for (int i = 0; i < engine.Menu.RegistryCount; i++)
            {
                if (engine.Menu.RegistryName(i) == name)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
