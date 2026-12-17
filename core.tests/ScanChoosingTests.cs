// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Several scans chosen at once in the bone list (D-105): a range from the
/// last row clicked, in the order shown and only rows that stand for a scan;
/// a row added or taken out; what a right-click acts on; the rows kept when
/// the list is drawn again; and the marks put on several scans at once.
/// </summary>
public static class ScanChoosingTests
{
    public static void Run()
    {
        List<string> shown = new() { "group:skull", "scan:a", "femur_l", "group:spine", "scan:b", "scan:c", "atlas" };
        bool Scan(string row) => row.StartsWith("scan:") || row == "femur_l";

        Check("choosing several: Shift+click chooses the rows from the last one clicked to this one, in the order shown, leaving out headings and bones with no scan",
            ScanChoosing.Range(shown, "scan:a", "scan:c", Scan).SequenceEqual(new[] { "scan:a", "femur_l", "scan:b", "scan:c" }));
        Check("choosing several: a range clicked upwards is the same rows, in the order shown",
            ScanChoosing.Range(shown, "scan:c", "femur_l", Scan).SequenceEqual(new[] { "femur_l", "scan:b", "scan:c" }));
        Check("choosing several: with no row clicked before (or one no longer shown), Shift+click chooses the row clicked alone",
            ScanChoosing.Range(shown, "", "scan:b", Scan).SequenceEqual(new[] { "scan:b" }) && ScanChoosing.Range(shown, "scan:gone", "scan:b", Scan).SequenceEqual(new[] { "scan:b" })
            && ScanChoosing.Range(shown, "scan:a", "scan:gone", Scan).Count == 0 && ScanChoosing.Range(shown, "scan:a", "atlas", Scan).SequenceEqual(new[] { "scan:a", "femur_l", "scan:b", "scan:c" }));
        Check("choosing several: Ctrl+click adds a row at the end, and takes out one already chosen",
            ScanChoosing.Toggled(new[] { "scan:a" }, "scan:c").SequenceEqual(new[] { "scan:a", "scan:c" })
            && ScanChoosing.Toggled(new[] { "scan:a", "scan:c" }, "scan:a").SequenceEqual(new[] { "scan:c" })
            && ScanChoosing.Toggled(new[] { "scan:a", "scan:a", "" }, "").SequenceEqual(new[] { "scan:a" }));
        Check("choosing several: a right-click on a scan among several chosen acts on them all; on any other scan, on that scan alone; on a row with no scan, on nothing",
            ScanChoosing.MenuActsOn(new[] { "a", "b", "c" }, "b").SequenceEqual(new[] { "a", "b", "c" })
            && ScanChoosing.MenuActsOn(new[] { "a", "b", "c" }, "d").SequenceEqual(new[] { "d" })
            && ScanChoosing.MenuActsOn(new[] { "a" }, "a").SequenceEqual(new[] { "a" })
            && ScanChoosing.MenuActsOn(new[] { "a", "b" }, "").Count == 0);
        Check("choosing several: when the list is drawn again the rows chosen keep the list's order, and those gone or set aside drop out",
            ScanChoosing.StillThere(new[] { "scan:c", "scan:gone", "scan:a", "group:spine" }, shown, Scan).SequenceEqual(new[] { "scan:a", "scan:c" }));
        Equal("choosing several: how many, in words", "1 scan · 3 scans", ScanChoosing.HowMany(1) + " · " + ScanChoosing.HowMany(3));

        ScanMarks marks = new();
        ColourCode fracture = marks.Add("Fracture", "#ff0000");
        string[] three = { "a", "b", "c" };
        marks.Rate("a", 4);
        Check("several scans: the rating they share is said only when they all have it (-1 when they differ, 0 when none has one)",
            marks.RatingOfAll(three) == -1 && marks.RatingOfAll(new[] { "b", "c" }) == 0 && marks.RatingOfAll(new[] { "a" }) == 4 && marks.RatingOfAll(new string[0]) == -1);
        Check("several scans: rated together, every one has the rating, and only those that changed are counted",
            marks.RateAll(three, 4) == 2 && marks.RatingOfAll(three) == 4 && marks.RateAll(three, 0) == 3 && three.All(id => marks.RatingOf(id) == 0));
        marks.Assign("b", fracture.Id, true);
        Check("several scans: a code carried by some is put on them all; carried by all, it is taken off them all",
            marks.HowManyHave(three, fracture.Id) == 1 && marks.PutOnAll(three, fracture.Id) && marks.AssignAll(three, fracture.Id, true) == 2
            && marks.HowManyHave(three, fracture.Id) == 3 && !marks.PutOnAll(three, fracture.Id) && marks.AssignAll(three, fracture.Id, false) == 3 && marks.HowManyHave(three, fracture.Id) == 0);
        Check("several scans: set aside together and brought back together",
            marks.IgnoreAll(new[] { "a", "c", "a" }, true) == 2 && marks.HowManyIgnored(three) == 2 && marks.IgnoreAll(three, false) == 2 && marks.HowManyIgnored(three) == 0);
    }
}
