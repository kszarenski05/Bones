// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bones.Core.Tests;

/// <summary>
/// The licence and the authors: the licence's text at the top and in the
/// app is one text; it, the readme and About Bones name the original
/// authors first and in full; the contributing authors are read from their
/// list without the original authors; every source file carries the
/// licence's notice.
/// </summary>
internal static class LicenceTests
{
    internal const string SourceNotice = "SPDX-License-Identifier: CC-BY-NC-SA-4.0";

    internal static void Run(string repo)
    {
        static void Check(string name, bool ok) => Program.Check(name, ok);

        string top = Path.Combine(repo, "LICENSE.txt"), inApp = Path.Combine(repo, "app", "licences", Authorship.LicenceFileName);
        string licence = File.Exists(inApp) ? File.ReadAllText(inApp) : "";
        Check("licence: the app carries the licence in full, naming the original authors and how every copy must credit them",
            licence.Contains(Authorship.OriginalAuthors) && licence.Contains("Attribution-NonCommercial-ShareAlike 4.0 International Public License")
            && licence.Contains("NonCommercial means not primarily intended for") && licence.Contains("Section 3(a)(1)(A)(i)") && licence.Contains("first and in full")
            && licence.Contains("You may not sell Bones, or any part of it") && licence.Contains("4. CONTRIBUTIONS") && licence.Contains("5. PLEASE SHARE YOUR IMPROVEMENTS")
            && !licence.Contains("any other terms they choose"));
        Check("licence: LICENSE.txt at the top, where there is one, is the same text as the app's",
            !File.Exists(top) || File.ReadAllText(top) == licence);

        string readme = Path.Combine(repo, "readme.txt");
        if (File.Exists(readme))
        {
            string words = File.ReadAllText(readme);
            Check("readme: it names the original authors, the licence and that Bones is not for sale",
                words.Contains(Authorship.OriginalAuthors) && words.Contains(Authorship.LicenceShortName) && words.Contains("not for sale", StringComparison.OrdinalIgnoreCase));
        }

        string contributors = Path.Combine(repo, "app", Authorship.ContributorsFileName);
        IReadOnlyList<string> listed = Authorship.ContributingAuthors(File.Exists(contributors) ? File.ReadAllText(contributors) : null);
        Check("authors: the app carries its list of contributing authors, and the original authors are never in it",
            File.Exists(contributors) && listed.All(n => !Authorship.OriginalAuthors.Contains(n, StringComparison.OrdinalIgnoreCase)));
        IReadOnlyList<string> read = Authorship.ContributingAuthors("# a note\n\nAda Lovelace\r\nDavid Szarenski\n  Grace Hopper  \nada lovelace\n# Kaitlyn Szarenski\nKaitlyn Szarenski\n");
        Check("authors: a list is read one name to a line, in order, without notes, blank lines, repeats or the original authors",
            read.SequenceEqual(new[] { "Ada Lovelace", "Grace Hopper" }) && Authorship.ContributingAuthors(null).Count == 0 && Authorship.ContributingAuthors("").Count == 0);

        string bar = Path.Combine(repo, "app", "scripts", "MainBar.cs"), presets = Path.Combine(repo, "app", "export_presets.cfg");
        string barCode = File.Exists(bar) ? File.ReadAllText(bar) : "";
        Check("authors: About Bones names the original authors, then the contributing authors beneath them; the Windows build carries the list and the copyright",
            barCode.Contains("Append(\"Original authors\\n\").Append(Authorship.OriginalAuthors)")
            && barCode.IndexOf("Authorship.OriginalAuthors", StringComparison.Ordinal) < barCode.IndexOf("Contributing authors\\n", StringComparison.Ordinal)
            && File.Exists(presets) && File.ReadAllText(presets).Contains(Authorship.ContributorsFileName) && File.ReadAllText(presets).Contains("David Szarenski and Kaitlyn Szarenski"));

        // Every source file says, at its top, whose it is and on what terms: a part copied away takes its notice with it.
        List<string> without = new();
        foreach ((string area, string[] kinds) in new[] { ("app", new[] { ".cs" }), ("core", new[] { ".cs" }), ("core.tests", new[] { ".cs" }), ("tools", new[] { ".cs", ".py", ".cmd" }) })
        {
            string root = Path.Combine(repo, area);
            if (!Directory.Exists(root)) continue;
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(repo, file).Replace('\\', '/');
                if (!kinds.Contains(Path.GetExtension(file).ToLowerInvariant()) || relative.Contains("/.godot/") || relative.Contains("/bin/") || relative.Contains("/obj/")) continue;
                string head = string.Join("\n", File.ReadLines(file).Take(6));
                if (!head.Contains(SourceNotice) || !head.Contains("David Szarenski and Kaitlyn Szarenski")) without.Add(relative);
            }
        }
        foreach (string file in without.Take(20)) Console.WriteLine("  no licence notice at its top: " + file);
        Check($"licence: every source file carries the licence's notice at its top{(without.Count > 0 ? $" ({without.Count} do not)" : "")}", without.Count == 0);
    }
}
