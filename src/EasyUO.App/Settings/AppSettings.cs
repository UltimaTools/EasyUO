// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using Microsoft.Win32;

namespace EasyUO.App.Settings
{
    /// <summary>
    /// The app's own settings, under <c>HKCU\Software\NeoEzUO</c>. The first start copies the
    /// values from the old <c>HKCU\Software\EasyUO</c> key, so an existing installation keeps
    /// its Find options and recent files. Values are written as they change and read back when
    /// the app starts.
    ///
    /// A locked-down registry is not a startup failure: a missing key reads as the defaults and a
    /// failed write is dropped, matching the port's handling of the persistent <c>*</c> variables.
    /// </summary>
    public sealed class AppSettings : IDisposable
    {
        public const string KeyPath = @"Software\NeoEzUO";

        private const string LegacyKeyPath = @"Software\EasyUO";

        private readonly RegistryKey key;

        private AppSettings(RegistryKey key)
        {
            this.key = key;
        }

        /// <summary>
        /// Opens the app's key, or a test's own subkey. Never throws: an unopenable key yields an
        /// instance that reads defaults and ignores writes.
        /// </summary>
        public static AppSettings Open(string path)
        {
            try
            {
                return new AppSettings(Registry.CurrentUser.CreateSubKey(path));
            }
            catch (Exception)
            {
                return new AppSettings(null);
            }
        }

        public static AppSettings Open()
        {
            AppSettings settings = Open(KeyPath);
            settings.Migrate();
            return settings;
        }

        /// <summary>
        /// Copies the known values from the old EasyUO key once, when the new key is empty.
        /// The old key is only read; the original EasyUO keeps using it unchanged.
        /// </summary>
        private void Migrate()
        {
            if (key == null)
            {
                return;
            }

            try
            {
                if (key.ValueCount > 0)
                {
                    return;
                }

                using (RegistryKey legacy = Registry.CurrentUser.OpenSubKey(LegacyKeyPath))
                {
                    if (legacy == null)
                    {
                        return;
                    }

                    string[] names =
                    {
                        "DontMoveCursor", "FindOptions", "FindHistory", "ReplaceHistory",
                        "Reopen", "CallStackVisible",
                    };

                    foreach (string name in names)
                    {
                        object value = legacy.GetValue(name);
                        if (value != null)
                        {
                            key.SetValue(name, value);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // A failed migration loses the old settings, not the app.
            }
        }

        /// <summary>
        /// The Pascal form starts with Tools &gt; Don't Move Cursor checked, so this defaults to
        /// true. Persisting it is a port addition; the Pascal build resets it on every start.
        /// </summary>
        public bool DontMoveCursor
        {
            get { return ReadInt("DontMoveCursor", 1) != 0; }
            set { Write("DontMoveCursor", value ? 1 : 0); }
        }

        /// <summary>
        /// The Find dialog's checkbox bits, as <c>eufinddlg.pas</c> stores them: 1 match case,
        /// 2 whole word, 4 regular expression, 8 wrap around, 16 prompt on replace. The
        /// dialog starts with wrap around checked, so a fresh key reads 8.
        /// </summary>
        public int FindOptions
        {
            get { return ReadInt("FindOptions", 8); }
            set { Write("FindOptions", value); }
        }

        public string FindHistory
        {
            get { return ReadString("FindHistory"); }
            set { Write("FindHistory", value ?? string.Empty); }
        }

        public string ReplaceHistory
        {
            get { return ReadString("ReplaceHistory"); }
            set { Write("ReplaceHistory", value ?? string.Empty); }
        }

        /// <summary>The MRU list's newline-separated paths, as <c>insthandler.pas</c> stores it.</summary>
        public string Reopen
        {
            get { return ReadString("Reopen"); }
            set { Write("Reopen", value ?? string.Empty); }
        }

        /// <summary>Whether the call-stack panel is shown (the Pascal build's own addition).</summary>
        public bool CallStackVisible
        {
            get { return ReadInt("CallStackVisible", 0) != 0; }
            set { Write("CallStackVisible", value ? 1 : 0); }
        }

        private int ReadInt(string name, int fallback)
        {
            if (key == null)
            {
                return fallback;
            }

            try
            {
                object value = key.GetValue(name);
                return value is int ? (int)value : fallback;
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        private string ReadString(string name)
        {
            if (key == null)
            {
                return string.Empty;
            }

            try
            {
                return key.GetValue(name) as string ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private void Write(string name, object value)
        {
            if (key == null)
            {
                return;
            }

            try
            {
                key.SetValue(name, value);
            }
            catch (Exception)
            {
                // A read-only registry loses the setting, not the app.
            }
        }

        public void Dispose()
        {
            if (key != null)
            {
                key.Dispose();
            }
        }
    }
}
