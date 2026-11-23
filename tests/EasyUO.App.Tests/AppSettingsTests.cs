// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using EasyUO.App.Settings;
using Microsoft.Win32;
using NUnit.Framework;

namespace EasyUO.App.Tests
{
    /// <summary>
    /// The app's registry-backed settings. Each test uses its own subkey, so the real
    /// <c>HKCU\Software\EasyUO</c> key is never touched.
    /// </summary>
    [TestFixture]
    public class AppSettingsTests
    {
        private string testPath;

        [SetUp]
        public void SetUp()
        {
            testPath = @"Software\EasyUO\Tests\" + Guid.NewGuid().ToString("N");
        }

        [TearDown]
        public void TearDown()
        {
            Registry.CurrentUser.DeleteSubKeyTree(testPath, false);
        }

        [Test]
        public void A_fresh_key_reads_the_app_defaults()
        {
            using (AppSettings settings = AppSettings.Open(testPath))
            {
                Assert.That(settings.DontMoveCursor, Is.True);
                Assert.That(settings.FindOptions, Is.EqualTo(8));
                Assert.That(settings.FindHistory, Is.Empty);
                Assert.That(settings.ReplaceHistory, Is.Empty);
                Assert.That(settings.Reopen, Is.Empty);
                Assert.That(settings.CallStackVisible, Is.False);
            }
        }

        [Test]
        public void The_cursor_setting_round_trips()
        {
            using (AppSettings settings = AppSettings.Open(testPath))
            {
                settings.DontMoveCursor = false;
            }

            using (AppSettings settings = AppSettings.Open(testPath))
            {
                Assert.That(settings.DontMoveCursor, Is.False);
            }
        }

        [Test]
        public void The_find_options_and_histories_round_trip()
        {
            using (AppSettings settings = AppSettings.Open(testPath))
            {
                settings.FindOptions = 11;
                settings.FindHistory = "alpha\nbeta";
                settings.ReplaceHistory = "gamma";
            }

            using (AppSettings settings = AppSettings.Open(testPath))
            {
                Assert.That(settings.FindOptions, Is.EqualTo(11));
                Assert.That(settings.FindHistory, Is.EqualTo("alpha\nbeta"));
                Assert.That(settings.ReplaceHistory, Is.EqualTo("gamma"));
            }
        }

        [Test]
        public void The_reopen_list_round_trips()
        {
            using (AppSettings settings = AppSettings.Open(testPath))
            {
                settings.Reopen = "C:\\scripts\\one.euo\nC:\\scripts\\two.euo";
                settings.CallStackVisible = true;
            }

            using (AppSettings settings = AppSettings.Open(testPath))
            {
                Assert.That(settings.Reopen, Is.EqualTo("C:\\scripts\\one.euo\nC:\\scripts\\two.euo"));
                Assert.That(settings.CallStackVisible, Is.True);
            }
        }
    }
}
