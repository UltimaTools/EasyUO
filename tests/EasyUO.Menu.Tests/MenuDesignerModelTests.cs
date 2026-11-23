// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Collections.Generic;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The designer's type table and document model (a port of the Pascal
    /// <c>MenuDesignerModelTests</c>): names, containment, radio groups, deep copies, and which
    /// properties each type has according to 1.6's own table.
    /// </summary>
    [TestFixture]
    public class MenuDesignerModelTests
    {
        private MdDocument doc;

        [SetUp]
        public void SetUp()
        {
            doc = new MdDocument();
        }

        [Test]
        public void A_new_document_has_form0()
        {
            MdComponent form0 = doc.Form0;

            Assert.That(doc.FormCount, Is.EqualTo(1));
            Assert.That(form0.Name, Is.EqualTo("form0"));
            Assert.That(form0.IsForm0, Is.True);
            Assert.That(form0.Text, Is.EqualTo("EUO Menu"));
            Assert.That(form0.Left, Is.EqualTo(100));
            Assert.That(form0.Width, Is.EqualTo(305));
            Assert.That(form0.Height, Is.EqualTo(180));
            Assert.That(form0.Transparency, Is.EqualTo(-1));
            Assert.That(form0.Visible, Is.True, "form0 is shown");
        }

        [Test]
        public void New_components_get_numbered_names()
        {
            MdComponent first = doc.Add(MdType.Button, doc.Form0, 10, 10);
            MdComponent second = doc.Add(MdType.Button, doc.Form0, 10, 40);

            Assert.That(first.Name, Is.EqualTo("button1"));
            Assert.That(second.Name, Is.EqualTo("button2"));
            Assert.That(first.Text, Is.EqualTo("button1"), "a new button shows its name");
            Assert.That(doc.AddForm(string.Empty).Name, Is.EqualTo("form1"));
        }

        [Test]
        public void Name_rules_match_the_script_s_own()
        {
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");

            Assert.That(doc.NameProblem("cancel", null), Is.Empty);
            Assert.That(doc.NameProblem("OK", button), Is.Empty, "its own name is fine");
            Assert.That(doc.NameProblem(string.Empty, null), Is.Not.Empty, "empty");
            Assert.That(doc.NameProblem("my button", null), Is.Not.Empty, "two words");
            Assert.That(doc.NameProblem(";x", null), Is.Not.Empty, "a comment");
            Assert.That(doc.NameProblem("%x", null), Is.Not.Empty, "a variable");
            Assert.That(doc.NameProblem("#true", null), Is.Not.Empty, "a system variable");
            Assert.That(doc.NameProblem(".", null), Is.Not.Empty, "a glue operator");
            Assert.That(doc.NameProblem("form0", null), Is.Not.Empty, "form0 is reserved");
            Assert.That(doc.NameProblem("form0", doc.Form0), Is.Empty, "form0 may keep its name");
            Assert.That(doc.NameProblem("%", null), Is.Empty, "\"%\" alone is not a variable");
        }

        [Test]
        public void Names_are_unique_across_forms()
        {
            doc.Add(MdType.Button, doc.Form0, 0, 0, "ok");
            MdComponent form = doc.AddForm("opts");

            Assert.That(doc.NameProblem("ok", null), Is.Not.Empty, "another form's control");
            Assert.That(doc.NameProblem("OK", null), Is.Not.Empty, "case does not matter");
            Assert.That(doc.NameProblem("opts", null), Is.Not.Empty, "a form's name");
            Assert.That(doc.Add(MdType.Button, form, 0, 0).Name, Is.EqualTo("button1"));
            Assert.That(doc.FindName("button1"), Is.Not.Null, "found in every form");
        }

        [Test]
        public void Form0_stays_first()
        {
            MdComponent a = doc.AddForm("a");
            MdComponent b = doc.AddForm("b");

            doc.MoveForm(b, 0);
            Assert.That(doc.Form(0).IsForm0, Is.True);
            Assert.That(doc.Form(1), Is.SameAs(b));
            Assert.That(doc.Form(2), Is.SameAs(a));

            doc.MoveForm(doc.Form0, 2);
            Assert.That(doc.Form(0).IsForm0, Is.True);
            Assert.That(a.Visible, Is.False, "a new form starts hidden, as in 1.6");
        }

        [Test]
        public void Form0_cannot_be_removed()
        {
            doc.Remove(doc.Form0);

            Assert.That(doc.FormCount, Is.EqualTo(1));
            Assert.That(doc.Form0.Name, Is.EqualTo("form0"));
        }

        [Test]
        public void Removing_a_form_removes_its_children()
        {
            MdComponent form = doc.AddForm("opts");
            MdComponent panel = doc.Add(MdType.Panel, form, 0, 0, "box");
            doc.Add(MdType.Check, panel, 5, 5, "loot");

            doc.Remove(form);

            Assert.That(doc.FormCount, Is.EqualTo(1));
            Assert.That(doc.FindName("loot"), Is.Null);
            Assert.That(doc.FindName("box"), Is.Null);
        }

        [Test]
        public void Containment_is_a_form_or_a_panel_and_never_a_cycle()
        {
            MdComponent panel1 = doc.Add(MdType.Panel, doc.Form0, 0, 0, "p1");
            MdComponent panel2 = doc.Add(MdType.Panel, panel1, 0, 0, "p2");
            MdComponent button = doc.Add(MdType.Button, doc.Form0, 0, 0, "b");

            Assert.That(doc.CanMoveTo(button, panel2), Is.True, "into a panel");
            Assert.That(doc.CanMoveTo(panel2, button), Is.False, "into a button");
            Assert.That(doc.CanMoveTo(panel1, panel1), Is.False, "into itself");
            Assert.That(doc.CanMoveTo(panel1, panel2), Is.False, "into its own child");
            Assert.That(doc.CanMoveTo(doc.Form0, panel1), Is.False, "a form goes nowhere");

            doc.MoveTo(button, panel2);
            Assert.That(button.Parent, Is.SameAs(panel2));
            Assert.That(doc.Form0.Children.IndexOf(panel1), Is.EqualTo(0));
            Assert.That(doc.Form0.ChildCount, Is.EqualTo(1));
            Assert.That(button.FormOf, Is.SameAs(doc.Form0));
        }

        [Test]
        public void Radio_groups_are_per_parent()
        {
            MdComponent first = doc.Add(MdType.Radio, doc.Form0, 0, 0, "r1");
            MdComponent second = doc.Add(MdType.Radio, doc.Form0, 0, 20, "r2");
            MdComponent panel = doc.Add(MdType.Panel, doc.Form0, 0, 50, "p");
            MdComponent third = doc.Add(MdType.Radio, panel, 0, 0, "r3");

            doc.SetChecked(first, true);
            doc.SetChecked(third, true);
            doc.SetChecked(second, true);

            Assert.That(first.Checked, Is.False, "same parent: unchecked");
            Assert.That(second.Checked, Is.True);
            Assert.That(third.Checked, Is.True, "another parent: kept");
        }

        [Test]
        public void Moving_a_checked_radio_keeps_one_check_per_parent()
        {
            MdComponent first = doc.Add(MdType.Radio, doc.Form0, 0, 0, "r1");
            MdComponent panel = doc.Add(MdType.Panel, doc.Form0, 0, 50, "p");
            MdComponent second = doc.Add(MdType.Radio, panel, 0, 0, "r2");

            doc.SetChecked(first, true);
            doc.SetChecked(second, true);
            doc.MoveTo(first, panel);

            Assert.That(first.Checked, Is.True);
            Assert.That(second.Checked, Is.False);
        }

        [Test]
        public void A_clone_is_deep_and_equal()
        {
            MdComponent combo = doc.Add(MdType.Combo, doc.Form0, 5, 5, "bag");
            combo.Items.Add("Backpack");
            combo.Selected = 1;

            MdComponent image = doc.Add(MdType.Image, doc.AddForm("pic"), 0, 0, "img");
            image.AddOp(new MdDrawOp { Kind = MdDrawKind.Line, X2 = 10, PenWidth = 1 });

            MdDocument copy = doc.Clone();

            Assert.That(copy.Dump(), Is.EqualTo(doc.Dump()));

            copy.FindName("bag").Items.Add("Bank");
            copy.FindName("img").Ops[0] = new MdDrawOp { Kind = MdDrawKind.Line, X2 = 20, PenWidth = 1 };

            Assert.That(doc.FindName("bag").Items.Count, Is.EqualTo(1), "the copy owns its items");
            Assert.That(doc.FindName("img").Ops[0].X2, Is.EqualTo(10), "the copy owns its drawing");
            Assert.That(copy.FindName("img").Parent, Is.SameAs(copy.Form(1)));
        }

        [Test]
        public void Properties_come_from_the_1_6_table()
        {
            Assert.That(MdTypes.TypeHasProp(MdType.Edit, "text"), Is.True);
            Assert.That(MdTypes.TypeHasProp(MdType.Memo, "fontname"), Is.True);
            Assert.That(MdTypes.TypeHasProp(MdType.Form, "text"), Is.True);
            Assert.That(MdTypes.TypeHasProp(MdType.Form, "width"), Is.True);
            Assert.That(MdTypes.TypeHasProp(MdType.Form, "parent"), Is.False, "forms have no parent");
            Assert.That(MdTypes.TypeHasProp(MdType.Image, "color"), Is.False, "images have no colour");
            Assert.That(MdTypes.TypeHasProp(MdType.Shape, "color"), Is.False, "shapes are images");
            Assert.That(MdTypes.TypeHasProp(MdType.Panel, "fontname"), Is.False);
            Assert.That(MdTypes.TypeHasProp(MdType.Radio, "checked"), Is.True);
            Assert.That(MdTypes.TypeHasProp(MdType.Button, "checked"), Is.False);
            Assert.That(MdTypes.TypeHasProp(MdType.Combo, "text"), Is.False);
        }

        [Test]
        public void Every_property_has_a_row_and_every_kind_has_a_type()
        {
            List<string> seen = new List<string>();

            foreach (MdPropRow row in MdTypes.Props)
            {
                if (!seen.Contains(row.Name))
                {
                    seen.Add(row.Name);
                    Assert.That(MdTypes.PropIndex(row.Name), Is.GreaterThanOrEqualTo(0), row.Name);
                }
            }

            int kinds = 0;
            for (int i = 0; i < MdTypes.Rows.Length; i++)
            {
                kinds |= MdTypes.Rows[i].Kind;
            }

            Assert.That(kinds, Is.EqualTo(
                Menu16.KindForm | Menu16.KindPanel | Menu16.KindText | Menu16.KindButton
                | Menu16.KindEdit | Menu16.KindCheck | Menu16.KindRadio | Menu16.KindCombo
                | Menu16.KindList | Menu16.KindImage | Menu16.KindMemo),
                "every control kind");
        }

        [Test]
        public void Types_are_found_by_name()
        {
            Assert.That(MdTypes.TypeByName("Shape", out MdType type), Is.True);
            Assert.That(type, Is.EqualTo(MdType.Shape));
            Assert.That(MdTypes.TypeByName("slider", out _), Is.False);
        }
    }
}
