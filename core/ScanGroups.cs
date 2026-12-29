// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>A group of scans made by the app from what is known of them: every scan from one source, every scan with four stars, and so on.</summary>
public sealed class ScanGroup
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>"#rrggbb", or empty for a group with no colour of its own.</summary>
    public string Colour { get; init; } = "";
    public string Tip { get; init; } = "";
    public List<string> Scans { get; init; } = new();
}

/// <summary>
/// The groups the app makes by itself, so that a person with many scans
/// can get to them by where they are from, how they rated them, the
/// colour codes they put on them, and whether their bone is still to be
/// settled. Nothing is stored: the groups follow the scans and the marks.
/// </summary>
public static class ScanGroups
{
    public const string UnknownId = "unknown", VerifyId = "verify", IgnoredId = "ignored";
    public const string SourcePrefix = "source:", StarsPrefix = "stars:", CodePrefix = "code:";
    public const string OwnSource = "Your own scans";

    /// <summary>
    /// A short name for where a scan is from, out of the source its record
    /// states: the person or institution named first, without the
    /// collection, the department or the website that follow. Empty for
    /// one of the person's own scans, whose record names only its file.
    /// </summary>
    public static string SourceName(string source)
    {
        string text = (source ?? "").Trim();
        if (text.Length == 0 || text.StartsWith("Your own scan", StringComparison.OrdinalIgnoreCase)) return "";
        int cut = text.Length;
        foreach (string mark in new[] { ",", " (", ";", " - ", " – ", " — ", ": " })
        {
            int at = text.IndexOf(mark, StringComparison.Ordinal);
            if (at > 0 && at < cut) cut = at;
        }
        return text[..cut].Trim().Trim('"', '\'', '“', '”').Trim();
    }

    /// <summary>
    /// The groups, in the order they are listed: scans whose bone is
    /// unknown, scans whose bone is to be verified, one group for each
    /// source, one for each rating in use (best first), one for each of
    /// the person's colour codes in use, and the scans set aside (only
    /// when those are on show; a scan set aside is in no other group).
    /// </summary>
    /// <param name="sourceOf">The short name of where a scan is from.</param>
    /// <param name="toVerify">Whether a scan of unknown bone is known to be one of a few bones.</param>
    public static List<ScanGroup> Of(ContentPack pack, ScanMarks marks, Func<Specimen, string> sourceOf, Func<Specimen, bool> toVerify, bool showIgnored)
    {
        List<ScanGroup> groups = new();
        List<Specimen> all = pack.Specimens.ToList();
        List<Specimen> inUse = all.Where(s => !marks.IsIgnored(s.Id)).ToList();

        List<Specimen> unknown = inUse.Where(s => s.Bone == ContentPack.UnknownBoneId).ToList();
        List<string> verify = unknown.Where(toVerify).Select(s => s.Id).ToList();
        List<string> lost = unknown.Where(s => !verify.Contains(s.Id)).Select(s => s.Id).ToList();
        if (lost.Count > 0)
            groups.Add(new ScanGroup { Id = UnknownId, Name = "Unknown bones", Scans = lost, Tip = "Scans whose bone could not be told from their names. Right-click one to assign it to a bone" });
        if (verify.Count > 0)
            groups.Add(new ScanGroup { Id = VerifyId, Name = "To verify", Scans = verify, Tip = "Scans known to be one of a few bones, but not which: the side, or the number, is still to be settled. Right-click one to assign it to a bone" });

        foreach (IGrouping<string, Specimen> source in inUse.GroupBy(s => sourceOf(s) is { Length: > 0 } name ? name : OwnSource).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            groups.Add(new ScanGroup
            {
                Id = SourcePrefix + source.Key, Name = "From " + source.Key, Colour = marks.SourceColour(source.Key),
                Scans = source.Select(s => s.Id).ToList(), Tip = "Every scan from this source",
            });

        for (int stars = ScanMarks.MostStars; stars >= 1; stars--)
        {
            List<string> rated = inUse.Where(s => marks.RatingOf(s.Id) == stars).Select(s => s.Id).ToList();
            if (rated.Count > 0)
                groups.Add(new ScanGroup { Id = StarsPrefix + stars, Name = stars == 1 ? "1 star" : $"{stars} stars", Scans = rated, Tip = $"Every scan you rated {stars} star{(stars == 1 ? "" : "s")}" });
        }

        foreach (ColourCode code in marks.Codes)
        {
            List<string> coded = inUse.Where(s => marks.Has(s.Id, code.Id)).Select(s => s.Id).ToList();
            if (coded.Count > 0)
                groups.Add(new ScanGroup { Id = CodePrefix + code.Id, Name = code.Name, Colour = code.Colour, Scans = coded, Tip = "Every scan you marked with this colour code" });
        }

        if (showIgnored)
        {
            List<string> ignored = all.Where(s => marks.IsIgnored(s.Id)).Select(s => s.Id).ToList();
            if (ignored.Count > 0)
                groups.Add(new ScanGroup { Id = IgnoredId, Name = "Ignored", Scans = ignored, Tip = "Scans you set aside. Right-click one to stop ignoring it" });
        }
        return groups;
    }
}
