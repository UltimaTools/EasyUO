// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;
using EasyUO.Common.Collections;
using EasyUO.Common.Text;
using Microsoft.Win32;

namespace EasyUO.Parser.Script
{
    /// <summary>
    /// The persistent-variable store: names are upper-cased and kept sorted so a lookup is the same
    /// binary search the interpreter uses everywhere, and access is serialised because a script
    /// runs on its own thread while the variable tree reads from the UI thread.
    ///
    /// <see cref="GetVar"/> answers <c>N/A</c> for an unset name, which is the language's spelling
    /// of "no value" and is what the interpreter tests against.
    /// </summary>
    public sealed class VarList
    {
        public const string NoValue = "N/A";

        private readonly object gate = new object();
        private readonly List<string> names = new List<string>();
        private readonly List<string> values = new List<string>();

        public void Clear()
        {
            lock (gate)
            {
                names.Clear();
                values.Clear();
            }
        }

        public void SetVar(string name, string value)
        {
            lock (gate)
            {
                string key = Latin1.AsciiUpper(name);

                SortedSearch.FindSortedPos(names, key, out int at);
                if (at < names.Count && names[at] == key)
                {
                    values[at] = value;
                }
                else
                {
                    names.Insert(at, key);
                    values.Insert(at, value);
                }
            }
        }

        public string GetVar(string name)
        {
            lock (gate)
            {
                SortedSearch.FindSortedPos(names, Latin1.AsciiUpper(name), out int at);
                if (at < names.Count && names[at] == Latin1.AsciiUpper(name))
                {
                    return values[at];
                }

                return NoValue;
            }
        }

        /// <summary>
        /// The names starting with <paramref name="find"/>, prefix removed, one per line -- what
        /// the variable tree lists. Names, not values.
        /// </summary>
        public string ListVars(string find)
        {
            lock (gate)
            {
                string prefix = Latin1.AsciiUpper(find);
                List<string> matches = new List<string>();

                SortedSearch.FindSortedPos(names, prefix, out int at);
                while (at < names.Count && names[at].StartsWith(prefix, StringComparison.Ordinal))
                {
                    matches.Add(names[at].Substring(prefix.Length));
                    at++;
                }

                return string.Join("\r\n", matches);
            }
        }

        /// <summary>
        /// Removes every name starting with <paramref name="find"/>, or only the first when
        /// <paramref name="exact"/> is set (which <c>DelVar</c> uses to remove one entry).
        /// </summary>
        public void DelVars(string find, bool exact)
        {
            lock (gate)
            {
                string prefix = Latin1.AsciiUpper(find);

                SortedSearch.FindSortedPos(names, prefix, out int at);
                while (at < names.Count && names[at].StartsWith(prefix, StringComparison.Ordinal))
                {
                    names.RemoveAt(at);
                    values.RemoveAt(at);

                    if (exact)
                    {
                        break;
                    }
                }
            }
        }
    }

    /// <summary>Which namespace store <c>!</c> variables go to.</summary>
    public enum NSType
    {
        Global,
        Local,
    }

    /// <summary>
    /// Port of <c>parser/EuoVariables.pas</c>'s <c>TVars</c>: the three variable spaces, chosen by
    /// the name's first character.
    ///
    ///   - <c>%name</c> is a user variable, per run.
    ///   - <c>!name</c> is a namespace variable. It is stored under
    ///     <c>!&lt;namespace&gt;~&lt;name&gt;</c> in either the local store (per interpreter) or
    ///     the global store -- and the global store is **one process-wide instance**, so two
    ///     interpreters sharing a namespace see each other's values. That sharing is deliberate:
    ///     it is how a namespace persists across script runs.
    ///   - <c>*name</c> is a persistent variable, kept in the registry under
    ///     <c>HKCU\Software\EasyUO</c>, and read back only when the stored value is a string.
    ///
    /// A name with any other first character is not a variable and is ignored.
    /// </summary>
    public sealed class VarStore : IDisposable
    {
        /// <summary>
        /// The one process-wide NAMESPACE GLOBAL store. It is meant to be shared by every
        /// interpreter in the process; making it per-instance would silently break namespaces.
        /// </summary>
        private static readonly VarList GlobalNamespace = new VarList();

        private readonly object gate = new object();
        private readonly RegistryKey registry;
        private string namespaceName = "std";

        public VarStore()
        {
            UserVars = new VarList();
            NSLocal = new VarList();
            NSGlobal = GlobalNamespace;
            NSType = NSType.Local;

            try
            {
                registry = Registry.CurrentUser.CreateSubKey(@"Software\EasyUO");
            }
            catch (Exception)
            {
                // A locked-down registry is no reason to fail a run: * variables just don't persist.
                registry = null;
            }
        }

        public VarList UserVars { get; private set; }

        public VarList NSLocal { get; private set; }

        public VarList NSGlobal { get; private set; }

        public NSType NSType { get; set; }

        public string NSName
        {
            get
            {
                lock (gate)
                {
                    return namespaceName;
                }
            }

            set
            {
                lock (gate)
                {
                    namespaceName = value;
                }
            }
        }

        /// <summary>The one process-wide NAMESPACE GLOBAL store.</summary>
        public static VarList NSGlobalSingleton()
        {
            return GlobalNamespace;
        }

        public void SetVar(string name, string value)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            switch (name[0])
            {
                case '%':
                    UserVars.SetVar(name, value);
                    break;

                case '!':
                    string qualified = Qualify(name);
                    if (NSType == NSType.Local)
                    {
                        NSLocal.SetVar(qualified, value);
                    }
                    else
                    {
                        NSGlobal.SetVar(qualified, value);
                    }

                    break;

                case '*':
                    if (registry != null)
                    {
                        try
                        {
                            registry.SetValue(name, value);
                        }
                        catch (Exception)
                        {
                            // A value the registry refuses is simply not persisted.
                        }
                    }

                    break;
            }
        }

        public string GetVar(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return VarList.NoValue;
            }

            switch (name[0])
            {
                case '%':
                    return UserVars.GetVar(name);

                case '!':
                    string qualified = Qualify(name);
                    return NSType == NSType.Local
                        ? NSLocal.GetVar(qualified)
                        : NSGlobal.GetVar(qualified);

                case '*':
                    if (registry != null)
                    {
                        try
                        {
                            return registry.GetValue(name, null) is string text ? text : VarList.NoValue;
                        }
                        catch (Exception)
                        {
                            return VarList.NoValue;
                        }
                    }

                    return VarList.NoValue;

                default:
                    return VarList.NoValue;
            }
        }

        /// <summary>The stored key for a <c>!</c> name: <c>!&lt;namespace&gt;~&lt;name&gt;</c>.</summary>
        private string Qualify(string name)
        {
            lock (gate)
            {
                return "!" + namespaceName + "~" + name.Substring(1);
            }
        }

        public void Dispose()
        {
            registry?.Dispose();
        }
    }
}
