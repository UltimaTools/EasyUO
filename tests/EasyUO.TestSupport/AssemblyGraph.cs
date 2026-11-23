// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;

namespace EasyUO.TestSupport
{
    /// <summary>
    /// The layer rules from PORTING.md, expressed as something a test can check.
    /// Reference counts are DIRECT references: that is what ProjectReference emits
    /// and what a mistaken `using System.Windows.Forms` in the parser would add.
    /// </summary>
    public static class AssemblyGraph
    {
        public static Assembly Load(string simpleName)
        {
            return Assembly.Load(simpleName);
        }

        public static IReadOnlyList<string> DirectReferences(Assembly assembly)
        {
            AssemblyName[] names = assembly.GetReferencedAssemblies();
            List<string> result = new List<string>(names.Length);
            foreach (AssemblyName name in names)
            {
                result.Add(name.Name);
            }

            return result;
        }

        public static bool References(Assembly assembly, string simpleName)
        {
            foreach (string name in DirectReferences(assembly))
            {
                if (string.Equals(name, simpleName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A readable list for assertion messages.</summary>
        public static string Describe(Assembly assembly)
        {
            List<string> names = new List<string>(DirectReferences(assembly));
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return assembly.GetName().Name + " -> " + string.Join(", ", names);
        }
    }
}
