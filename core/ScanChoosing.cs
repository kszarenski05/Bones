// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// Several scans chosen at once in the bone list (D-105): Ctrl+click adds a
/// row to what is chosen or takes it out, Shift+click chooses every row from
/// the last one clicked to this one, in the order the list shows them; a
/// right-click on a row among those chosen acts on all of them, on any other
/// row on that row alone. Rows are known by the list's own ids; which of them
/// stand for a scan is the caller's to say.
/// </summary>
public static class ScanChoosing
{
    /// <summary>
    /// The rows from one to another, both included, in the order shown,
    /// keeping only those that can be chosen. With <paramref name="from"/> not
    /// among those shown, the row clicked alone (when it can be chosen).
    /// </summary>
    public static List<string> Range(IReadOnlyList<string> shown, string from, string to, Func<string, bool> canChoose)
    {
        int end = IndexOf(shown, to), start = IndexOf(shown, from);
        if (end < 0) return new List<string>();
        if (start < 0) start = end;
        int low = Math.Min(start, end), high = Math.Max(start, end);
        return shown.Skip(low).Take(high - low + 1).Where(canChoose).Distinct().ToList();
    }

    /// <summary>A row added to what is chosen, at the end, or taken out when it is there already.</summary>
    public static List<string> Toggled(IReadOnlyList<string> chosen, string row)
    {
        List<string> after = chosen.Where(r => r.Length > 0).Distinct().ToList();
        if (row.Length == 0) return after;
        if (!after.Remove(row)) after.Add(row);
        return after;
    }

    /// <summary>
    /// What a right-click on a row acts on: every scan chosen, when the scan
    /// of the row clicked is among them and more than one is chosen; the
    /// row's own scan alone otherwise; nothing for a row with no scan.
    /// </summary>
    public static List<string> MenuActsOn(IReadOnlyList<string> chosenScans, string clickedScan)
    {
        List<string> chosen = chosenScans.Where(s => s.Length > 0).Distinct().ToList();
        if (clickedScan.Length == 0) return new List<string>();
        return chosen.Count > 1 && chosen.Contains(clickedScan) ? chosen : new List<string> { clickedScan };
    }

    /// <summary>"1 scan", "3 scans".</summary>
    public static string HowMany(int count) => count == 1 ? "1 scan" : $"{count} scans";

    /// <summary>
    /// The rows chosen put in the order the list shows them, dropping any no
    /// longer shown or no longer able to be chosen (the list drawn again after
    /// scans were set aside or removed).
    /// </summary>
    public static List<string> StillThere(IReadOnlyList<string> chosen, IReadOnlyCollection<string> inList, Func<string, bool> canChoose)
    {
        HashSet<string> wanted = new(chosen);
        return inList.Where(r => wanted.Contains(r) && canChoose(r)).Distinct().ToList();
    }

    private static int IndexOf(IReadOnlyList<string> rows, string row)
    {
        if (row.Length == 0) return -1;
        for (int i = 0; i < rows.Count; i++) if (rows[i] == row) return i;
        return -1;
    }
}
