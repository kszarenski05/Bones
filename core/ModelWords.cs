// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// How many there are to look at, in words: real scans and generic models
/// each by its own name, so that neither is ever left out, nor passed off as
/// the other (D-300, D-315).
/// </summary>
public static class ModelWords
{
    /// <summary>"4 scans", "6 generic models", "1 scan and 2 generic models"; "none" when there is nothing.</summary>
    public static string Of(int scans, int generic) =>
        scans <= 0 && generic <= 0 ? "none"
        : generic <= 0 ? scans == 1 ? "1 scan" : $"{scans} scans"
        : scans <= 0 ? generic == 1 ? "1 generic model" : $"{generic} generic models"
        : $"{Of(scans, 0)} and {Of(0, generic)}";

    /// <summary>The same where there is little room: "4 scans", "2 generic", "1 scan, 2 generic"; "none" when there is nothing.</summary>
    public static string Short(int scans, int generic) =>
        generic <= 0 ? Of(scans, 0) : scans <= 0 ? $"{generic} generic" : $"{Of(scans, 0)}, {generic} generic";

    /// <summary>What one is called: "scan", or "generic model" where it is one (never a scan: D-300).</summary>
    public static string One(Specimen specimen) => specimen.Generic ? "generic model" : "scan";

    /// <summary>The words for these (<see cref="Of(int, int)"/>).</summary>
    public static string Of(IReadOnlyCollection<Specimen> from) => Of(from.Count(s => !s.Generic), from.Count(s => s.Generic));

    /// <summary>The short words for these (<see cref="Short(int, int)"/>).</summary>
    public static string Short(IReadOnlyCollection<Specimen> from) => Short(from.Count(s => !s.Generic), from.Count(s => s.Generic));
}
