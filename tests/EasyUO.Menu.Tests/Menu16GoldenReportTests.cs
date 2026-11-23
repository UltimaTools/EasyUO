// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using NUnit.Framework;

namespace EasyUO.Menu.Tests
{
    /// <summary>
    /// Report-only replay of the 1.6 golden probes: run the recorded script through the real
    /// interpreter and compare the caption each probe writes. Geometry, window styles and pixels
    /// are not checked here; those are the separate capture replay.
    /// </summary>
    [TestFixture]
    public class Menu16GoldenReportTests
    {
        private static readonly string[] Probes =
        {
            "defaults",
            "defaults_stack",
            "font",
            "forms",
            "get_set",
            "hide_clear",
            "parent",
            "props_get",
            "props_set",
            "restart",
            "shapes",
            "stale",
            "validation",
            "window",
            "delete",
            "delete_form0",
            "align",
            "panels_radio",
            "duplicates",
        };

        [TestCaseSource(nameof(Probes))]
        public void The_probe_report_matches_the_recording(string probe)
        {
            GoldenReplay.Run(
                probe,
                delegate(GoldenStep step, string report)
                {
                    Assert.That(report, Is.EqualTo(step.Report), probe + " report " + step.Arg);
                },
                null);
        }
    }
}
