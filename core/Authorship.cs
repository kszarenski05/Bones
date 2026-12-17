// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// Who made Bones and on what terms it is given away. The original authors
/// are always named first, in full; anyone else who contributes is listed
/// beneath them as a contributing author (CONTRIBUTORS.txt in the app's
/// folder). The licence (LICENSE.txt) requires every copy and every changed
/// version to name them the same way.
/// </summary>
public static class Authorship
{
    /// <summary>The original authors, exactly as every copy must name them, first and in full.</summary>
    public const string OriginalAuthors = "David Szarenski, Kaitlyn Szarenski";

    /// <summary>The copyright line.</summary>
    public const string CopyrightLine = "Copyright © 2026 David Szarenski and Kaitlyn Szarenski";

    /// <summary>The licence Bones is given away under, by name.</summary>
    public const string LicenceName = "Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International";

    /// <summary>The licence's short name.</summary>
    public const string LicenceShortName = "CC BY-NC-SA 4.0";

    /// <summary>The licence's page, and its legal code.</summary>
    public const string LicencePage = "https://creativecommons.org/licenses/by-nc-sa/4.0/",
        LicenceCodePage = "https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode";

    /// <summary>The list of contributing authors, in the app's folder.</summary>
    public const string ContributorsFileName = "CONTRIBUTORS.txt";

    /// <summary>The licence's full text, in the app's licences folder (the same text as LICENSE.txt beside the app's folder).</summary>
    public const string LicenceFileName = "Bones-LICENSE.txt";

    /// <summary>
    /// The contributing authors listed in a CONTRIBUTORS.txt: one to a line,
    /// in the file's order. Blank lines, lines starting with #, repeats and
    /// the original authors' own names are left out: the original authors
    /// are named above the list, never in it.
    /// </summary>
    public static IReadOnlyList<string> ContributingAuthors(string? text)
    {
        List<string> names = new();
        if (string.IsNullOrEmpty(text)) return names;
        HashSet<string> originals = new(OriginalAuthors.Split(',').Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (originals.Contains(line) || names.Contains(line, StringComparer.OrdinalIgnoreCase)) continue;
            names.Add(line);
        }
        return names;
    }
}
