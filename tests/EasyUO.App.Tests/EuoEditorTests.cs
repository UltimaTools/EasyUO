// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using EasyUO.App.Editor;
using EasyUO.Common.UI;
using EasyUO.TestSupport;
using NUnit.Framework;

namespace EasyUO.App.Tests
{
    /// <summary>
    /// The highlighter's rendering half: the tokenizer is headless, but the editor has to apply
    /// the spans to a real RichTextBox without moving the caret or throwing. The control is
    /// created on an STA thread and never shown.
    /// </summary>
    [TestFixture]
    public class EuoEditorTests
    {
        private static Exception RunOnSta(Action action)
        {
            Exception failure = null;
            Thread thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception error)
                {
                    failure = error;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.That(thread.Join(10000), Is.True, "the editor thread did not finish");
            return failure;
        }

        [Test]
        public void Commands_and_variables_receive_their_colours_and_weights()
        {
            Exception failure = RunOnSta(() =>
            {
                using (EuoEditor editor = new EuoEditor())
                {
                    editor.Font = new Font("Consolas", 10f);
                    editor.CreateControl();
                    editor.Text = "SET %x 10 ; note";
                    editor.HighlightNow();

                    editor.Select(0, 3);
                    Assert.That(editor.SelectionColor.ToArgb(), Is.EqualTo(Color.Black.ToArgb()));
                    Assert.That(editor.SelectionFont.Bold, Is.True, "SET is a command");

                    editor.Select(4, 2);
                    Assert.That(
                        editor.SelectionColor.ToArgb(),
                        Is.EqualTo(Color.FromArgb(0, 128, 192).ToArgb()));

                    editor.Select(7, 2);
                    Assert.That(
                        editor.SelectionColor.ToArgb(),
                        Is.EqualTo(Color.FromArgb(0, 213, 0).ToArgb()));
                }
            });

            Assert.That(failure, Is.Null);
        }

        [Test]
        public void The_editor_uses_the_sandstone_background()
        {
            Exception failure = RunOnSta(() =>
            {
                using (EuoEditor editor = new EuoEditor())
                {
                    Assert.That(
                        editor.BackColor.ToArgb(),
                        Is.EqualTo(AppTheme.Background.ToArgb()));
                }
            });

            Assert.That(failure, Is.Null);
        }

        [Test]
        public void Breakpoint_lines_are_announced_once_per_change()
        {
            Exception failure = RunOnSta(() =>
            {
                using (EuoEditor editor = new EuoEditor())
                {
                    editor.Font = new Font("Consolas", 10f);
                    editor.CreateControl();
                    editor.Text = "SET %x 1\nSET %y 2";

                    int changes = 0;
                    List<int> seen = null;
                    editor.BreakpointsChanged += delegate(List<int> lines)
                    {
                        changes++;
                        seen = lines;
                    };

                    editor.SetBreakpoints(new[] { 2 });
                    editor.SetBreakpoints(new[] { 2 });
                    editor.SetBreakpoints(new[] { 1, 2 });

                    Assert.That(changes, Is.EqualTo(2));
                    Assert.That(seen, Is.EquivalentTo(new[] { 1, 2 }));
                }
            });

            Assert.That(failure, Is.Null);
        }

        [Test]
        public void A_large_script_highlights_in_reasonable_time()
        {
            string script = File.ReadAllText(
                RepoPaths.ExistingFixture("scripts", "all-commands-test.euo"));

            Exception failure = RunOnSta(() =>
            {
                using (EuoEditor editor = new EuoEditor())
                {
                    editor.Font = new Font("Consolas", 10f);
                    editor.CreateControl();
                    editor.Text = script;

                    Stopwatch watch = Stopwatch.StartNew();
                    editor.HighlightNow();
                    watch.Stop();

                    TestContext.Out.WriteLine("highlight ms: " + watch.ElapsedMilliseconds);
                    Assert.That(watch.ElapsedMilliseconds, Is.LessThan(5000));
                }
            });

            Assert.That(failure, Is.Null);
        }

        [Test]
        public void A_bold_selection_does_not_become_the_base_font()
        {
            Exception failure = RunOnSta(() =>
            {
                using (EuoEditor editor = new EuoEditor())
                {
                    editor.Font = new Font("Consolas", 10f);
                    editor.CreateControl();
                    editor.Text = "SET %x 10";
                    editor.Select(0, 3);                 // the bold SET command is the selection
                    editor.HighlightNow();

                    Assert.That(editor.SelectionFont.Bold, Is.True, "SET stays bold");
                    Assert.That(editor.SelectionColor.ToArgb(), Is.EqualTo(Color.Black.ToArgb()));

                    editor.Select(4, 2);                 // %x must still be the regular base font
                    Assert.That(editor.SelectionFont.Bold, Is.False);
                    Assert.That(
                        editor.SelectionColor.ToArgb(),
                        Is.EqualTo(Color.FromArgb(0, 128, 192).ToArgb()));
                }
            });

            Assert.That(failure, Is.Null);
        }

        [Test]
        public void Highlighting_preserves_the_caret_and_selection()
        {
            Exception failure = RunOnSta(() =>
            {
                using (EuoEditor editor = new EuoEditor())
                {
                    editor.Font = new Font("Consolas", 10f);
                    editor.CreateControl();
                    editor.Text = "SET %x 10\r\nIF #CHARPOSX > 100\r\nHALT";
                    editor.Select(4, 2);
                    editor.HighlightNow();

                    Assert.That(editor.SelectionStart, Is.EqualTo(4));
                    Assert.That(editor.SelectionLength, Is.EqualTo(2));
                }
            });

            Assert.That(failure, Is.Null);
        }
    }
}
