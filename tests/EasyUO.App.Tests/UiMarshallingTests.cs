// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;

namespace EasyUO.App.Tests
{
    /// <summary>
    /// The one piece of UI machinery every script thread depends on: a background thread
    /// queues work onto the UI thread and blocks until it has run. That is how the Pascal
    /// build's <c>TThread.Synchronize</c> becomes <see cref="Control.Invoke"/>, and the
    /// MENU and DISPLAY commands are synchronous from the script's point of view because of
    /// it. If this deadlocks or runs on the wrong thread, nothing else in the app works.
    ///
    /// The window is never shown: this has to pass on a machine with no game client.
    /// </summary>
    [TestFixture]
    public class UiMarshallingTests
    {
        [Test]
        public void Work_queued_from_another_thread_runs_on_the_ui_thread()
        {
            Form form = null;
            int uiThreadId = 0;
            Exception uiFailure = null;

            Thread uiThread = new Thread(() =>
            {
                try
                {
                    uiThreadId = Environment.CurrentManagedThreadId;

                    // The properties the MENU windows are built on: always on top of the
                    // game, and semi-transparent.
                    form = new Form
                    {
                        Text = "EasyUO",
                        TopMost = true,
                        Opacity = 0.9d,
                    };

                    Application.Run(form);
                }
                catch (Exception error)
                {
                    uiFailure = error;
                }
            });

            uiThread.SetApartmentState(ApartmentState.STA);
            uiThread.IsBackground = true;
            uiThread.Start();

            try
            {
                Assert.That(SpinWait.SpinUntil(() => form != null && form.IsHandleCreated, 10000), Is.True,
                    "the UI thread never created the window handle");

                int ranOn = 0;
                form.Invoke((Action)(() => ranOn = Environment.CurrentManagedThreadId));

                Assert.That(ranOn, Is.EqualTo(uiThreadId), "the work did not run on the UI thread");
                Assert.That(ranOn, Is.Not.EqualTo(Environment.CurrentManagedThreadId),
                    "the test thread is the UI thread, so nothing was marshalled");

                bool topMost = true;
                double opacity = 1d;
                form.Invoke((Action)(() =>
                {
                    topMost = form.TopMost;
                    opacity = form.Opacity;
                }));

                Assert.That(topMost, Is.True, "TopMost did not take");
                Assert.That(opacity, Is.EqualTo(0.9d), "Opacity did not take");
            }
            finally
            {
                if (form != null)
                {
                    form.Invoke((Action)(() => form.Close()));
                    Assert.That(uiThread.Join(10000), Is.True, "the UI thread did not stop");
                }
            }

            Assert.That(uiFailure, Is.Null);
        }

        [Test]
        public void The_app_assembly_is_named_NeoEzUO()
        {
            // NeoEzUO.exe is what users launch, and its assembly carries the same name.
            Assert.That(
                EasyUO.TestSupport.AssemblyGraph.Load("NeoEzUO").GetName().Name,
                Is.EqualTo("NeoEzUO"));
        }
    }
}
