// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;
using System.Collections.Generic;

namespace EasyUO.App.Settings
{
    /// <summary>
    /// The File &gt; Reopen list, stored as <c>insthandler.pas</c> stores it: newline-separated
    /// paths, most recent first, at most <see cref="Limit"/>. Windows paths are compared without
    /// case so opening the same file with different casing does not make a duplicate entry.
    /// </summary>
    public static class RecentFiles
    {
        /// <summary>The Pascal build's <c>ReopenNr</c>.</summary>
        public const int Limit = 8;

        public static List<string> Parse(string stored)
        {
            List<string> files = new List<string>();
            if (string.IsNullOrEmpty(stored))
            {
                return files;
            }

            string[] lines = stored.Split(
                new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < lines.Length && files.Count < Limit; i++)
            {
                if (!Contains(files, lines[i]))
                {
                    files.Add(lines[i]);
                }
            }

            return files;
        }

        public static string Store(List<string> files)
        {
            return files == null ? string.Empty : string.Join("\n", files);
        }

        private static bool Contains(List<string> files, string path)
        {
            for (int i = 0; i < files.Count; i++)
            {
                if (string.Equals(files[i], path, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static void Add(List<string> files, string path)
        {
            if (files == null || string.IsNullOrEmpty(path))
            {
                return;
            }

            int at = files.FindIndex(delegate(string item)
            {
                return string.Equals(item, path, StringComparison.OrdinalIgnoreCase);
            });

            if (at >= 0)
            {
                files.RemoveAt(at);
            }

            files.Insert(0, path);

            if (files.Count > Limit)
            {
                files.RemoveRange(Limit, files.Count - Limit);
            }
        }
    }
}
