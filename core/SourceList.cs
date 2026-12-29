// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core;

/// <summary>One scan on the sources page.</summary>
public sealed class SourceEntry
{
    public string ScanId { get; init; } = "";
    public string Bone { get; init; } = "";
    public string Source { get; init; } = "";
    public string Credit { get; init; } = "";
    public string PageUrl { get; init; } = "";
    public string Licence { get; init; } = "";
    /// <summary>The address of the licence's own text, when the licence is one whose address is known.</summary>
    public string LicenceUrl { get; init; } = "";
    public string Method { get; init; } = "";
}

/// <summary>A website the collection's scans came from, as somewhere to look for more.</summary>
public sealed class SourcePlace
{
    public string Name { get; init; } = "";
    public string Address { get; init; } = "";
    public int Scans { get; init; }
    public List<string> Authors { get; init; } = new();
}

/// <summary>What the sources and licences page shows: the pack's scans, where they came from, and the person's own scans apart.</summary>
public sealed class SourceList
{
    public List<SourceEntry> Scans { get; } = new();
    public List<SourcePlace> Places { get; } = new();
    public List<SourceEntry> Own { get; } = new();
    /// <summary>The collection's generic models (D-300), not scans of real bone: credited together, apart from the scans.</summary>
    public List<SourceEntry> Generic { get; } = new();

    public static SourceList Of(ContentPack pack)
    {
        SourceList list = new();
        foreach (Specimen scan in pack.Specimens)
        {
            Bone? bone = pack.BoneById(scan.Bone);
            SourceEntry entry = new()
            {
                ScanId = scan.Id,
                Bone = bone != null ? pack.BoneDisplayName(bone) : scan.Bone,
                Source = scan.Provenance.Source,
                Credit = scan.Provenance.Attribution,
                PageUrl = IsWebAddress(scan.Provenance.PageUrl) ? scan.Provenance.PageUrl.Trim() : "",
                Licence = scan.Provenance.Licence,
                LicenceUrl = LicenceAddress(scan.Provenance.Licence),
                Method = scan.Provenance.Method,
            };
            (pack.IsOwn(scan) ? list.Own : scan.Generic ? list.Generic : list.Scans).Add(entry);
        }
        list.Scans.Sort((a, b) => string.Compare(a.Bone, b.Bone, StringComparison.OrdinalIgnoreCase));

        // The websites the pack's scans came from, most used first.
        foreach (IGrouping<string, SourceEntry> site in list.Scans.Where(s => s.PageUrl.Length > 0).GroupBy(s => SiteOf(s.PageUrl))
                     .OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            list.Places.Add(new SourcePlace
            {
                Name = site.Key,
                Address = "https://" + site.Key + "/",
                Scans = site.Count(),
                Authors = site.Select(s => s.Source).Where(s => s.Length > 0).Distinct().OrderBy(s => s).ToList(),
            });
        }
        return list;
    }

    /// <summary>
    /// The website a page address belongs to, without "www.". A site's
    /// own short-link address counts as the site: skfb.ly is Sketchfab's.
    /// </summary>
    public static string SiteOf(string pageUrl)
    {
        string host = new Uri(pageUrl).Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        return host == "skfb.ly" ? "sketchfab.com" : host;
    }

    private static bool IsWebAddress(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp);

    /// <summary>
    /// The address of a licence's own text, for the licences whose address
    /// follows from their name: the Creative Commons licences and CC0.
    /// Empty for anything else, so that no link is ever guessed.
    /// </summary>
    public static string LicenceAddress(string licence)
    {
        string name = licence.Trim().ToUpperInvariant();
        if (name.StartsWith("CC0") || name.Contains("CC ZERO")) return "https://creativecommons.org/publicdomain/zero/1.0/";
        Match match = Regex.Match(name, "^CC[ -]BY((?:[ -](?:NC|ND|SA))*)[ -]?(\\d\\.\\d)\\b");
        if (!match.Success) return "";
        string[] parts = match.Groups[1].Value.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
        // The parts have one right order: by, then nc, then nd or sa.
        string code = "by" + (parts.Contains("NC") ? "-nc" : "") + (parts.Contains("ND") ? "-nd" : parts.Contains("SA") ? "-sa" : "");
        return $"https://creativecommons.org/licenses/{code}/{match.Groups[2].Value}/";
    }
}
