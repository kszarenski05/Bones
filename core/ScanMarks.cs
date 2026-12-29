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

/// <summary>A colour code of the person's own making: a name ("fracture", "osteoporosis", "exam 2") and a colour, to mark scans with.</summary>
public sealed class ColourCode
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"#rrggbb".</summary>
    public string Colour { get; set; } = "";
}

/// <summary>A colour and what it stands for, as shown beside a scan.</summary>
public sealed record ColourMark(string Name, string Colour);

/// <summary>
/// What a person has marked scans with, to manage many of them: colours,
/// ratings, and which to leave out of sight. Every source of scans has a
/// colour (given automatically, changed at will), so that where a model
/// is from can be seen at a glance; the person can make colour codes of
/// their own, for ailments or anything else, and put them on scans; they
/// can rate a scan from one star to five; and they can set scans aside
/// as ignored. Kept on their own computer; nothing here changes a scan.
/// </summary>
public sealed class ScanMarks
{
    /// <summary>Source of scans (as its records name it) to colour.</summary>
    public Dictionary<string, string> Sources { get; set; } = new();
    public List<ColourCode> Codes { get; set; } = new();
    /// <summary>Scan id to the ids of the codes put on it.</summary>
    public Dictionary<string, List<string>> Scans { get; set; } = new();
    /// <summary>Scan id to its rating, one to five stars. A scan with no rating is not listed.</summary>
    public Dictionary<string, int> Ratings { get; set; } = new();
    /// <summary>The scans set aside: left out of the lists unless ignored scans are asked for.</summary>
    public List<string> Ignored { get; set; } = new();

    public const int MostStars = 5;

    /// <summary>Colours given to sources in turn: told apart easily on a dark list, and from one another.</summary>
    public static readonly string[] Palette =
    {
        "#5b8def", "#3ddc97", "#ff9f1c", "#c77dff", "#2ec4f1", "#ff5a5f", "#ffd23f", "#ff8fd0", "#9bd15b", "#f4f4f4", "#b08968", "#7a8cff",
    };

    public const string UnknownColour = "#8a93a3";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Read the codes from a file. A missing file is none. A damaged one is none and a reason, with the damaged file copied aside first.</summary>
    public static ScanMarks Load(string path, out string problem)
    {
        problem = "";
        if (path.Length == 0 || !File.Exists(path)) return new ScanMarks();
        try
        {
            ScanMarks codes = JsonSerializer.Deserialize<ScanMarks>(File.ReadAllText(path), Options) ?? new ScanMarks();
            codes.Sources ??= new();
            codes.Codes ??= new();
            codes.Scans ??= new();
            codes.Ratings ??= new();
            codes.Ignored = (codes.Ignored ?? new()).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            foreach (string scan in codes.Ratings.Keys.ToList())
                if (codes.Ratings[scan] < 1 || codes.Ratings[scan] > MostStars) codes.Ratings.Remove(scan);
            codes.Codes.RemoveAll(c => c == null || string.IsNullOrEmpty(c.Id));
            foreach (ColourCode code in codes.Codes)
            {
                code.Name = string.IsNullOrWhiteSpace(code.Name) ? "Code" : code.Name.Trim();
                if (!IsColour(code.Colour)) code.Colour = Palette[0];
            }
            foreach (string source in codes.Sources.Keys.ToList())
                if (!IsColour(codes.Sources[source])) codes.Sources.Remove(source);
            HashSet<string> known = new(codes.Codes.Select(c => c.Id));
            foreach (string scan in codes.Scans.Keys.ToList())
            {
                codes.Scans[scan] = (codes.Scans[scan] ?? new()).Where(known.Contains).Distinct().ToList();
                if (codes.Scans[scan].Count == 0) codes.Scans.Remove(scan);
            }
            return codes;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = "The colour codes could not be read: " + e.Message;
            try
            {
                File.Copy(path, path + ".damaged", overwrite: true);
            }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return new ScanMarks();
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

    /// <summary>Is a text a colour written "#rrggbb"?</summary>
    public static bool IsColour(string? text) =>
        text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit);

    // ---- Sources ------------------------------------------------------------------

    /// <summary>
    /// Give a colour to every source that has none yet, each the first
    /// palette colour no other source is using (going round again when
    /// they run out). Returns true if any was given, so the caller knows
    /// to save.
    /// </summary>
    public bool EnsureSources(IEnumerable<string> sources)
    {
        bool changed = false;
        foreach (string source in sources.Where(s => s.Length > 0).Distinct().OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
        {
            if (Sources.ContainsKey(source)) continue;
            string? free = Palette.FirstOrDefault(colour => !Sources.Values.Contains(colour, StringComparer.OrdinalIgnoreCase));
            Sources[source] = free ?? Palette[Sources.Count % Palette.Length];
            changed = true;
        }
        return changed;
    }

    /// <summary>The colour of a source; the grey of the unknown for one never seen.</summary>
    public string SourceColour(string source) => Sources.TryGetValue(source, out string? colour) ? colour : UnknownColour;

    public bool SetSourceColour(string source, string colour)
    {
        if (source.Length == 0 || !IsColour(colour) || (Sources.TryGetValue(source, out string? now) && now == colour.ToLowerInvariant())) return false;
        Sources[source] = colour.ToLowerInvariant();
        return true;
    }

    // ---- The person's own codes ---------------------------------------------------

    public ColourCode? Find(string id) => Codes.FirstOrDefault(c => c.Id == id);

    /// <summary>Add a code. Its name is made its own if another code has it; with no colour given it takes the next of the palette.</summary>
    public ColourCode Add(string name, string colour = "")
    {
        string stem = name.Trim().Length > 0 ? name.Trim() : "New code", unique = stem;
        for (int n = 2; Codes.Any(c => string.Equals(c.Name, unique, StringComparison.OrdinalIgnoreCase)); n++) unique = $"{stem} {n}";
        int number = 1;
        while (Codes.Any(c => c.Id == "c" + number)) number++;
        ColourCode code = new()
        {
            Id = "c" + number, Name = unique,
            Colour = IsColour(colour) ? colour.ToLowerInvariant() : Palette[(Codes.Count + 5) % Palette.Length],
        };
        Codes.Add(code);
        return code;
    }

    public bool Rename(string id, string name)
    {
        if (Find(id) is not { } code || name.Trim().Length == 0 || code.Name == name.Trim()) return false;
        code.Name = name.Trim();
        return true;
    }

    public bool SetColour(string id, string colour)
    {
        if (Find(id) is not { } code || !IsColour(colour) || code.Colour == colour.ToLowerInvariant()) return false;
        code.Colour = colour.ToLowerInvariant();
        return true;
    }

    /// <summary>Take a code away, and off every scan that had it.</summary>
    public bool Remove(string id)
    {
        if (Codes.RemoveAll(c => c.Id == id) == 0) return false;
        foreach (string scan in Scans.Keys.ToList())
        {
            Scans[scan].Remove(id);
            if (Scans[scan].Count == 0) Scans.Remove(scan);
        }
        return true;
    }

    // ---- On scans -----------------------------------------------------------------

    public bool Has(string scanId, string codeId) => Scans.TryGetValue(scanId, out List<string>? ids) && ids.Contains(codeId);

    /// <summary>Put a code on a scan, or take it off. Returns false if nothing changed.</summary>
    public bool Assign(string scanId, string codeId, bool on)
    {
        if (scanId.Length == 0 || Find(codeId) == null || Has(scanId, codeId) == on) return false;
        if (on)
        {
            if (!Scans.TryGetValue(scanId, out List<string>? ids)) Scans[scanId] = ids = new List<string>();
            ids.Add(codeId);
        }
        else
        {
            Scans[scanId].Remove(codeId);
            if (Scans[scanId].Count == 0) Scans.Remove(scanId);
        }
        return true;
    }

    /// <summary>The person's codes on a scan, in the order the codes are listed.</summary>
    public List<ColourCode> CodesOn(string scanId) =>
        Scans.TryGetValue(scanId, out List<string>? ids) ? Codes.Where(c => ids.Contains(c.Id)).ToList() : new List<ColourCode>();

    // ---- Ratings and setting aside --------------------------------------------------

    /// <summary>A scan's rating: one to five stars, or 0 for none.</summary>
    public int RatingOf(string scanId) => Ratings.TryGetValue(scanId, out int stars) ? stars : 0;

    /// <summary>Rate a scan one to five stars, or take its rating away with 0. Returns false if nothing changed.</summary>
    public bool Rate(string scanId, int stars)
    {
        if (scanId.Length == 0 || stars < 0 || stars > MostStars || RatingOf(scanId) == stars) return false;
        if (stars == 0) Ratings.Remove(scanId);
        else Ratings[scanId] = stars;
        return true;
    }

    /// <summary>A rating as stars: "★★★☆☆"; empty for none.</summary>
    public static string Stars(int stars) =>
        stars < 1 ? "" : new string('★', Math.Min(stars, MostStars)) + new string('☆', Math.Max(0, MostStars - stars));

    public bool IsIgnored(string scanId) => Ignored.Contains(scanId);

    /// <summary>Set a scan aside, or bring it back. Returns false if nothing changed.</summary>
    public bool Ignore(string scanId, bool ignored)
    {
        if (scanId.Length == 0 || IsIgnored(scanId) == ignored) return false;
        if (ignored) Ignored.Add(scanId);
        else Ignored.Remove(scanId);
        return true;
    }

    // ---- Several scans at once (D-105) ----------------------------------------------

    /// <summary>The rating several scans share: one to five stars, 0 when none has one, -1 when they differ (or there are none).</summary>
    public int RatingOfAll(IReadOnlyCollection<string> scanIds)
    {
        if (scanIds.Count == 0) return -1;
        int first = RatingOf(scanIds.First());
        return scanIds.All(id => RatingOf(id) == first) ? first : -1;
    }

    /// <summary>How many of several scans carry a code.</summary>
    public int HowManyHave(IReadOnlyCollection<string> scanIds, string codeId) => scanIds.Count(id => Has(id, codeId));

    /// <summary>How many of several scans are set aside.</summary>
    public int HowManyIgnored(IReadOnlyCollection<string> scanIds) => scanIds.Count(IsIgnored);

    /// <summary>Rate every one of several scans alike (0 takes their ratings away). Returns how many changed.</summary>
    public int RateAll(IEnumerable<string> scanIds, int stars) => scanIds.Distinct().Count(id => Rate(id, stars));

    /// <summary>Put a code on every one of several scans, or take it off them all. Returns how many changed.</summary>
    public int AssignAll(IEnumerable<string> scanIds, string codeId, bool on) => scanIds.Distinct().Count(id => Assign(id, codeId, on));

    /// <summary>
    /// What a code's line does for several scans: when every one carries it, it is
    /// taken off them all; otherwise it is put on those that lack it.
    /// </summary>
    public bool PutOnAll(IReadOnlyCollection<string> scanIds, string codeId) => HowManyHave(scanIds, codeId) < scanIds.Count;

    /// <summary>Set several scans aside, or bring them all back. Returns how many changed.</summary>
    public int IgnoreAll(IEnumerable<string> scanIds, bool ignored) => scanIds.Distinct().Count(id => Ignore(id, ignored));

    /// <summary>A scan has gone from the app: everything marked on it goes too. Returns false if there was nothing.</summary>
    public bool Forget(string scanId)
    {
        bool any = Scans.Remove(scanId);
        any |= Ratings.Remove(scanId);
        any |= Ignored.Remove(scanId);
        return any;
    }

    /// <summary>
    /// A scan's id has changed (one of the person's own scans was renamed):
    /// its codes, rating and being set aside go with it. Returns false,
    /// changing nothing, if anything is already marked on the new id.
    /// </summary>
    public bool RenameScan(string oldId, string newId)
    {
        if (oldId == newId) return true;
        if (Scans.ContainsKey(newId) || Ratings.ContainsKey(newId) || Ignored.Contains(newId)) return false;
        if (Scans.Remove(oldId, out List<string>? codes)) Scans[newId] = codes;
        if (Ratings.Remove(oldId, out int stars)) Ratings[newId] = stars;
        int at = Ignored.IndexOf(oldId);
        if (at >= 0) Ignored[at] = newId;
        return true;
    }

    /// <summary>Is anything marked on this scan id?</summary>
    public bool Marks(string scanId) => Scans.ContainsKey(scanId) || Ratings.ContainsKey(scanId) || Ignored.Contains(scanId);

    /// <summary>Every colour shown beside a scan: where it is from first, then the person's codes on it.</summary>
    public List<ColourMark> MarksOf(string scanId, string source)
    {
        List<ColourMark> marks = new();
        if (source.Length > 0) marks.Add(new ColourMark("From " + source, SourceColour(source)));
        marks.AddRange(CodesOn(scanId).Select(c => new ColourMark(c.Name, c.Colour)));
        return marks;
    }
}
