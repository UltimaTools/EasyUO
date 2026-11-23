// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EasyUO.Menu.Design;
using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// The designer's files (a port of the Pascal <c>MenuDesignerFileTests</c>): a saved file
    /// loads back as the same model; it is byte for byte what the editor writes when it saves it
    /// again; encodings are read as the editor reads them; and the lines saving over a loaded
    /// file would delete are found.
    /// </summary>
    [TestFixture]
    public class MenuDesignerFileTests
    {
        private string dir;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(
                Path.GetTempPath(), "MenuDesignerFileTests" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }

        private string FileBytes(string name)
        {
            return Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(dir, name)));
        }

        private void WriteBytes(string name, byte[] bytes)
        {
            File.WriteAllBytes(Path.Combine(dir, name), bytes);
        }

        private static MdDocument SampleDocument()
        {
            MdDocument document = new MdDocument();
            document.Form0.Text = "Réglages";

            MdComponent button = document.Add(MdType.Button, document.Form0, 10, 10, "ok");
            button.Text = "Prêt";

            MdComponent check = document.Add(MdType.Check, document.Form0, 10, 40, "loot");
            check.Text = "Loot corpses";
            check.Checked = true;

            MdComponent form = document.AddForm("opts");
            MdComponent combo = document.Add(MdType.Combo, form, 5, 5, "bag");
            combo.Items.Add("Backpack");
            combo.Selected = 1;

            return document;
        }

        [Test]
        public void Save_then_load_is_the_model()
        {
            MdDocument source = SampleDocument();
            List<string> lines = new List<string>();
            new MdGenerator().FileLines(source, lines);
            MdFile.SaveScript(Path.Combine(dir, "a.euo"), lines);

            List<string> loaded = new List<string>();
            MdFile.LoadScript(Path.Combine(dir, "a.euo"), loaded);

            MdDocument copy = new MdDocument();
            using (MdImporter importer = new MdImporter())
            {
                importer.Import(loaded, copy);
                Assert.That(importer.Report, Is.Empty);
            }

            Assert.That(copy.Form0.Text, Is.EqualTo("Réglages"));
            Assert.That(copy.FindName("ok").Text, Is.EqualTo("Prêt"));
            Assert.That(copy.Form(1).Name, Is.EqualTo("opts"));
            Assert.That(copy.FindName("bag").Selected, Is.EqualTo(1));
            Assert.That(copy.FindName("loot").Checked, Is.True);
        }

        [Test]
        public void The_editor_saves_it_unchanged()
        {
            MdDocument source = SampleDocument();
            List<string> lines = new List<string>();
            new MdGenerator().FileLines(source, lines);
            MdFile.SaveScript(Path.Combine(dir, "designer.euo"), lines);

            List<string> loaded = new List<string>();
            MdFile.LoadScript(Path.Combine(dir, "designer.euo"), loaded);
            MdFile.SaveScript(Path.Combine(dir, "editor.euo"), loaded);

            Assert.That(
                FileBytes("editor.euo"), Is.EqualTo(FileBytes("designer.euo")));
        }

        [Test]
        public void Bytes_on_disk()
        {
            List<string> lines = new List<string> { "menu text t 0 0 é", "halt  " };
            MdFile.SaveScript(Path.Combine(dir, "b.euo"), lines);

            byte[] expected = Encoding.UTF8.GetBytes("menu text t 0 0 é\r\nhalt\r\n");
            Assert.That(
                File.ReadAllBytes(Path.Combine(dir, "b.euo")), Is.EqualTo(expected),
                "UTF-8, no BOM, CRLF after every line, no trailing spaces");
        }

        [Test]
        public void Cp1252_is_read()
        {
            WriteBytes("c.euo", new byte[]
            {
                (byte)'m', (byte)'e', (byte)'n', (byte)'u', (byte)' ',
                (byte)'t', (byte)'e', (byte)'x', (byte)'t', (byte)' ',
                (byte)'t', (byte)' ', (byte)'0', (byte)' ', (byte)'0', (byte)' ',
                (byte)'c', (byte)'a', (byte)'f', 0xE9, (byte)'\n',
                (byte)'h', (byte)'a', (byte)'l', (byte)'t',
            });

            List<string> lines = new List<string>();
            MdFile.LoadScript(Path.Combine(dir, "c.euo"), lines);

            Assert.That(lines.Count, Is.EqualTo(2));
            Assert.That(lines[0], Is.EqualTo("menu text t 0 0 café"));
        }

        [Test]
        public void Utf8_stays_utf8()
        {
            WriteBytes("d.euo", Encoding.UTF8.GetBytes("menu text t 0 0 café\r\n"));

            List<string> lines = new List<string>();
            MdFile.LoadScript(Path.Combine(dir, "d.euo"), lines);

            Assert.That(lines[0], Is.EqualTo("menu text t 0 0 café"));
        }

        [Test]
        public void A_designer_file_has_no_foreign_lines()
        {
            MdDocument source = SampleDocument();
            List<string> lines = new List<string>();
            new MdGenerator().FileLines(source, lines);

            MdDocument copy = new MdDocument();
            using (MdImporter importer = new MdImporter())
            {
                importer.Import(lines, copy);
            }

            Assert.That(MdFile.ForeignLines(lines, copy), Is.Empty);
        }

        [Test]
        public void Foreign_lines_are_found()
        {
            Assert.That(
                Foreign(
                    "menu reforge mode 1.6", "display ok hi", "; a comment", "gosub other", "",
                    "menu button b 0 0 50 20 B", "halt"),
                Is.EqualTo("line 2: display ok hi|line 4: gosub other"));

            Assert.That(
                Foreign("sub menu_gone", "return"),
                Is.EqualTo("line 1: sub menu_gone"),
                "a sub of a form that is not there");

            Assert.That(
                Foreign("gosub menu_form0", "halt", "sub menu_form0", "  menu text t 0 0 T",
                    "return"),
                Is.Empty, "the layout for the forms read");
        }

        private static string Foreign(params string[] script)
        {
            MdDocument document = new MdDocument();
            using (MdImporter importer = new MdImporter())
            {
                importer.Import(script, document);
            }

            List<string> found = new List<string>();
            foreach (MdForeignLine line in MdFile.ForeignLines(script, document))
            {
                found.Add(line.ToString());
            }

            return string.Join("|", found);
        }
    }
}
