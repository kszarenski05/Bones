// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Bones.Core;

/// <summary>A website to look for scans at: its name, its address, and what to look for there.</summary>
public sealed class Site
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    /// <summary>What to look for there, in a sentence or two. May be empty.</summary>
    public string About { get; set; } = "";

    public Site Copy() => new() { Name = Name, Address = Address, About = About };
}

/// <summary>
/// A list of sites as kept in a file. The collection's (sites.json, in the
/// pack) holds the sites it ships beyond those its scans came from, and a
/// builder's changes to those; a person's (your-sites.json, on their
/// computer) holds the sites they added for themselves and which of the
/// shipped ones they have hidden.
/// </summary>
public sealed class SiteFile
{
    public const string PackFileName = "sites.json", OwnFileName = "your-sites.json";

    public int Schema { get; set; } = 1;
    public List<Site> Sites { get; set; } = new();
    /// <summary>In a person's file: the shipped sites they have hidden, by <see cref="SiteBook.KeyOf"/>.</summary>
    public List<string> Hidden { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Read a list of sites. A missing file, or none given, is an empty list; a damaged one is reported and read as empty. Sites that cannot be used are dropped.</summary>
    public static SiteFile Load(string path, out string problem)
    {
        problem = "";
        if (path.Length == 0 || !File.Exists(path)) return new SiteFile();
        try
        {
            SiteFile file = JsonSerializer.Deserialize<SiteFile>(File.ReadAllText(path), Options) ?? new SiteFile();
            file.Sites ??= new List<Site>();
            file.Hidden ??= new List<string>();
            int before = file.Sites.Count;
            file.Sites.RemoveAll(s => s == null || SiteBook.Problem(s) != null);
            // One entry to a site: the first is kept.
            HashSet<string> seen = new();
            file.Sites.RemoveAll(s => !seen.Add(SiteBook.KeyOf(s.Address)));
            if (file.Sites.Count < before) problem = $"{before - file.Sites.Count} site{(before - file.Sites.Count == 1 ? "" : "s")} in {Path.GetFileName(path)} could not be used and {(before - file.Sites.Count == 1 ? "was" : "were")} left out.";
            file.Hidden = file.Hidden.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim().ToLowerInvariant()).Distinct().ToList();
            return file;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = $"The list of sites in {Path.GetFileName(path)} could not be read: " + e.Message;
            return new SiteFile();
        }
    }

    public void Save(string path)
    {
        if (path.Length == 0) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".writing";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Options).Replace("\r\n", "\n") + "\n");
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>One site as the sources page lists it, with what may be done with it.</summary>
public sealed class SiteRow
{
    /// <summary>The site, as <see cref="SiteBook.KeyOf"/> names it: its address's host without "www.".</summary>
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Address { get; init; } = "";
    public string About { get; init; } = "";
    /// <summary>How many of the collection's scans came from it (none for a site added to the list).</summary>
    public int Scans { get; init; }
    public List<string> Authors { get; init; } = new();
    /// <summary>True for a site of the collection's (its scans came from it, or the collection lists it): it can be hidden on a computer, not deleted there.</summary>
    public bool Shipped { get; init; }
    /// <summary>True when the collection's scans came from it: it stays on the list while they are in the collection.</summary>
    public bool FromScans { get; init; }
    /// <summary>True when the collection's own list of sites holds it (added or changed by a builder).</summary>
    public bool InPackFile { get; init; }
    /// <summary>True for a site the person added for themselves.</summary>
    public bool Own { get; init; }
    /// <summary>True for a shipped site the person has hidden.</summary>
    public bool Hidden { get; init; }
}

/// <summary>
/// The list of websites under "Finding more scans" (D-091): the sites the
/// collection's scans came from, the sites the collection ships beyond
/// those (kept with the pack), and a person's own additions (kept on their
/// computer). Sites are added, changed and removed from within the app. A
/// person may hide a shipped site but not delete it; someone building the
/// collection changes the collection's own list. A site is one host: the
/// same site is never listed twice.
/// </summary>
public static class SiteBook
{
    public const int LongestName = 200, LongestAddress = 2000, LongestAbout = 2000;

    /// <summary>The site an address belongs to: its host, in lower case, without "www."; empty if it is not a web address.</summary>
    public static string KeyOf(string address) =>
        Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && uri.Host.Length > 0
            ? SourceList.SiteOf(uri.ToString())
            : "";

    /// <summary>What is wrong with a site as typed, in a sentence; null if nothing.</summary>
    public static string? Problem(Site site)
    {
        string name = site.Name?.Trim() ?? "", address = site.Address?.Trim() ?? "", about = site.About?.Trim() ?? "";
        if (name.Length == 0) return "Give the site a name.";
        if (name.Length > LongestName) return $"The name is {name.Length:N0} characters; the most is {LongestName:N0}.";
        if (address.Length == 0) return "Give the site's address.";
        if (address.Length > LongestAddress) return "The address is too long.";
        if (KeyOf(address).Length == 0) return "The address must be a web address beginning https:// (or http://).";
        if (about.Length > LongestAbout) return $"What to look for is {about.Length:N0} characters; the most is {LongestAbout:N0}.";
        if ((name + address + about).Any(c => char.IsControl(c) && c is not '\n' and not '\t')) return "The text holds characters that cannot be shown.";
        return null;
    }

    /// <summary>A site as typed, tidied: spaces trimmed, an address with no scheme given https://.</summary>
    public static Site Tidy(Site site)
    {
        string address = site.Address?.Trim() ?? "";
        if (address.Length > 0 && !address.Contains("://")) address = "https://" + address;
        return new Site { Name = site.Name?.Trim() ?? "", Address = address, About = site.About?.Trim() ?? "" };
    }

    /// <summary>
    /// Every site, as the page lists it: the collection's first (those its
    /// scans came from, most used first, then those it lists), then the
    /// person's own, by name. Hidden sites are listed, marked hidden.
    /// </summary>
    public static List<SiteRow> Rows(SourceList sources, SiteFile pack, SiteFile own)
    {
        List<SiteRow> rows = new();
        Dictionary<string, Site> listed = new();
        foreach (Site site in pack.Sites)
        {
            string key = KeyOf(site.Address);
            if (key.Length > 0 && !listed.ContainsKey(key)) listed[key] = site;
        }
        HashSet<string> hidden = new(own.Hidden);
        HashSet<string> taken = new();
        foreach (SourcePlace place in sources.Places)
        {
            string key = KeyOf(place.Address);
            if (key.Length == 0 || !taken.Add(key)) continue;
            listed.TryGetValue(key, out Site? kept);
            rows.Add(new SiteRow
            {
                Key = key,
                Name = kept?.Name ?? place.Name,
                Address = kept?.Address ?? place.Address,
                About = kept?.About ?? "",
                Scans = place.Scans,
                Authors = place.Authors,
                Shipped = true,
                FromScans = true,
                InPackFile = kept != null,
                Hidden = hidden.Contains(key),
            });
        }
        foreach ((string key, Site site) in listed.Where(p => !taken.Contains(p.Key)).OrderBy(p => p.Value.Name, StringComparer.OrdinalIgnoreCase))
        {
            taken.Add(key);
            rows.Add(new SiteRow { Key = key, Name = site.Name, Address = site.Address, About = site.About, Shipped = true, InPackFile = true, Hidden = hidden.Contains(key) });
        }
        foreach (Site site in own.Sites.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            string key = KeyOf(site.Address);
            if (key.Length == 0 || !taken.Add(key)) continue;   // A site the collection now ships is listed once, as the collection's.
            rows.Add(new SiteRow { Key = key, Name = site.Name, Address = site.Address, About = site.About, Own = true });
        }
        return rows;
    }

    /// <summary>
    /// Add a site: to the collection's list when building it, otherwise to
    /// the person's own. Returns a problem in a sentence, or "" when added.
    /// </summary>
    public static string Add(List<SiteRow> rows, Site typed, bool forCollection, SiteFile pack, SiteFile own)
    {
        Site site = Tidy(typed);
        if (Problem(site) is { } problem) return problem;
        string key = KeyOf(site.Address);
        if (rows.FirstOrDefault(r => r.Key == key) is { } there)
            return there.Hidden ? $"{key} is already on the list, hidden: show hidden sites to see it, and show it again." : $"{key} is already on the list, as \"{there.Name}\".";
        (forCollection ? pack : own).Sites.Add(site);
        return "";
    }

    /// <summary>Can this site be changed here? Null if so; otherwise why not, in a sentence.</summary>
    public static string? CannotChange(SiteRow row, bool building) =>
        row.Own || (row.Shipped && building) ? null : "This site comes with the collection: it can be hidden here, but only someone building the collection can change it.";

    /// <summary>Can this site be removed here? Null if so; otherwise why not, in a sentence.</summary>
    public static string? CannotRemove(SiteRow row, bool building) =>
        row.Own ? null
        : row.FromScans ? "Scans in the collection came from this site, so it stays on the list while they are there. It can be hidden."
        : building ? null
        : "This site comes with the collection: it can be hidden here, but not removed.";

    /// <summary>
    /// Change a site: the person's own, or (when building) one of the
    /// collection's. The address of a site the collection's scans came
    /// from stays on that site. Returns a problem in a sentence, or "".
    /// </summary>
    public static string Change(List<SiteRow> rows, string key, Site typed, bool building, SiteFile pack, SiteFile own)
    {
        if (rows.FirstOrDefault(r => r.Key == key) is not { } row) return "That site is no longer on the list.";
        if (CannotChange(row, building) is { } why) return why;
        Site site = Tidy(typed);
        if (Problem(site) is { } problem) return problem;
        string newKey = KeyOf(site.Address);
        if (newKey != key)
        {
            if (row.FromScans) return $"Scans in the collection came from {key}: the address must stay on that site. Its name and what to look for there can change.";
            if (rows.FirstOrDefault(r => r.Key == newKey) is { } other) return $"{newKey} is already on the list, as \"{other.Name}\".";
        }
        SiteFile file = row.Own ? own : pack;
        int at = file.Sites.FindIndex(s => KeyOf(s.Address) == key);
        if (at >= 0) file.Sites[at] = site;
        else file.Sites.Add(site);   // A site the collection's scans came from, named or described for the first time.
        if (newKey != key && own.Hidden.Remove(key)) own.Hidden.Add(newKey);
        return "";
    }

    /// <summary>Remove a site: the person's own, or (when building) one the collection lists that none of its scans came from. Returns a problem in a sentence, or "".</summary>
    public static string Remove(List<SiteRow> rows, string key, bool building, SiteFile pack, SiteFile own)
    {
        if (rows.FirstOrDefault(r => r.Key == key) is not { } row) return "That site is no longer on the list.";
        if (CannotRemove(row, building) is { } why) return why;
        (row.Own ? own : pack).Sites.RemoveAll(s => KeyOf(s.Address) == key);
        return "";
    }

    /// <summary>Hide one of the collection's sites on this computer, or show it again. Returns a problem in a sentence, or "".</summary>
    public static string Hide(List<SiteRow> rows, string key, bool hide, SiteFile own)
    {
        if (rows.FirstOrDefault(r => r.Key == key) is not { } row) return "That site is no longer on the list.";
        if (!row.Shipped) return "Only the collection's sites are hidden; your own can be removed.";
        own.Hidden.Remove(key);
        if (hide) own.Hidden.Add(key);
        return "";
    }
}
