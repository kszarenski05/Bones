// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Bones.Core.Import.Sources;

/// <summary>
/// What can be read out of a model page's title, tags and description for
/// filing the scan: which bone it is, which side, whether it is a juvenile
/// or pathological specimen, and what is left for a person to settle.
/// Nothing is guessed: where the page does not say, the reading says so.
/// </summary>
public sealed class PageReading
{
    /// <summary>The bone to file under, when the page settles it completely (side included); otherwise empty.</summary>
    public string BoneId { get; init; } = "";
    /// <summary>Every bone the page's wording fits: both sides when the side is not stated, or each vertebra of "C3 or C4".</summary>
    public List<string> Candidates { get; init; } = new();
    /// <summary>Text for the bone search box that brings the candidates up.</summary>
    public string Search { get; init; } = "";
    /// <summary>The bone's name as recognised, without its side: "Femur".</summary>
    public string BoneName { get; init; } = "";
    /// <summary>True when the page states left or right.</summary>
    public bool SideStated { get; init; }
    public SpecimenKind Kind { get; init; } = SpecimenKind.Reference;
    /// <summary>The age wording from the page, for a juvenile specimen.</summary>
    public string Age { get; init; } = "";
    /// <summary>A word in the title that suggests a condition ("fracture"), for a person to follow up on the page.</summary>
    public string ConditionWord { get; init; } = "";
    /// <summary>Sentences for the review note: what an anatomist still has to settle.</summary>
    public List<string> ReviewNotes { get; init; } = new();
    /// <summary>One line saying what was recognised, for showing to the person.</summary>
    public string Summary { get; init; } = "";

    // Other names scans go by on model pages (collar bone, os coxae…) are each bone's everyday names in the pack's bones.json (L-01, D-215).

    private static readonly string[] JuvenileWords = { "fetal", "foetal", "fetus", "foetus", "neonatal", "neonate", "newborn", "infant", "child", "juvenile", "subadult" };
    private static readonly string[] ConditionWords =
        { "fracture", "fractured", "pathological", "pathology", "arthritis", "osteoarthritis", "osteoporosis", "lesion", "tumor", "tumour", "healed", "deformity", "scoliosis" };

    /// <summary>Lower case, with everything but letters and digits turned into single spaces, and a space at each end.</summary>
    private static string Plain(string text)
    {
        StringBuilder plain = new(" ");
        foreach (char c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) plain.Append(c);
            else if (plain[^1] != ' ') plain.Append(' ');
        }
        if (plain[^1] != ' ') plain.Append(' ');
        return plain.ToString();
    }

    private static string Stem(Bone bone) => bone.Id.EndsWith("_l") || bone.Id.EndsWith("_r") ? bone.Id[..^2] : bone.Id;

    public static PageReading Read(ContentPack pack, SourceRecord record)
    {
        string title = Plain(record.Title);
        string tags = Plain(string.Join(" , ", record.Tags.Select(t => t.Replace('-', ' '))));

        // ---- Which bone: the names each bone goes by, longest first so "inferior nasal concha" is not read as "nasal".
        List<(string Name, string Stem)> names = new();
        foreach (IGrouping<string, Bone> group in pack.Bones.Where(b => b.Kind == BoneKind.Bone).GroupBy(Stem))
        {
            string name = Plain(pack.BoneName(group.First())).Trim();
            names.Add((name, group.Key));
            if (name.EndsWith(" bone")) names.Add((name[..^5], group.Key));
            if (name.EndsWith(" vertebra")) names.Add((name[..^9], group.Key));
            string latin = Plain(group.First().Latin).Trim();
            if (latin.Length > 3) names.Add((latin, group.Key));
            // "atlas c1" is also "atlas" and "c1".
            string[] words = name.Split(' ');
            if (words.Length == 2 && (words[1].Length <= 3 && char.IsDigit(words[1][^1])))
            {
                names.Add((words[0], group.Key));
                names.Add((words[1], group.Key));
            }
        }
        foreach (Bone bone in pack.Bones)
            foreach (string other in bone.Everyday)
                names.Add((Plain(other).Trim(), Stem(bone)));
        // A short name shared by several bones ("rib", from "rib 1" to "rib 12") names none of them.
        HashSet<string> shared = names.GroupBy(n => n.Name).Where(g => g.Select(n => n.Stem).Distinct().Count() > 1).Select(g => g.Key).ToHashSet();
        names = names.Where(n => n.Name.Length >= 2 && !shared.Contains(n.Name)).Distinct().OrderByDescending(n => n.Name.Length).ToList();

        // ---- Failing that, which kind of bone: "cervical vertebra", "rib", "metacarpal", "molar". The groups of
        // the skeleton that hold one kind of bone are named in the plural; a scan named in the singular is one of them.
        List<(string Name, BoneGroup Group)> kinds = new();
        foreach (BoneGroup group in pack.Groups)
        {
            string plural = Plain(pack.GroupName(group.Id)).Trim();
            if (plural.Contains(" and ") || plural.Contains("skeleton") || plural.Contains("sets") || plural.Contains("limb")) continue;
            string[] words = plural.Split(' ');
            string singular = words[0] switch
            {
                "phalanges" => "phalanx",
                "teeth" => "tooth",
                _ => words[^1] switch
                {
                    "vertebrae" => "vertebra",
                    "teeth" => "tooth",
                    // A plural in "s": ribs, metacarpals, molars. "Pelvis" is not one.
                    string last when last.Length > 3 && last.EndsWith('s') && !last.EndsWith("ss") && !last.EndsWith("is") && !last.EndsWith("us") => last[..^1],
                    _ => "",
                },
            };
            if (singular.Length == 0) continue;
            string one = words[0] is "phalanges" or "teeth" ? string.Join(" ", words.Skip(1).Prepend(singular)) : string.Join(" ", words.Take(words.Length - 1).Append(singular));
            kinds.Add((plural, group));
            kinds.Add((one, group));
            // "carpal bone" is also "carpal"; "phalanx of the hand" is also "phalanx".
            if (one.EndsWith(" bone")) kinds.Add((one[..^5], group));
            if (words[0] is "phalanges") { kinds.Add(("phalanx", group)); kinds.Add(("phalanges", group)); }
        }
        kinds = kinds.Where(k => k.Name.Length >= 3).Distinct().OrderByDescending(k => k.Name.Length).ToList();

        List<BoneGroup> FindKindsIn(string text)
        {
            foreach (IGrouping<string, (string Name, BoneGroup Group)> name in kinds.GroupBy(k => k.Name))
                if (text.Contains(" " + name.Key + " ")) return name.Select(k => k.Group).ToList();
            return new List<BoneGroup>();
        }

        List<string> FindIn(string text)
        {
            List<string> found = new();
            StringBuilder remaining = new(text);
            foreach ((string name, string stem) in names)
            {
                string needle = " " + name + " ";
                for (int at = remaining.ToString().IndexOf(needle, StringComparison.Ordinal); at >= 0; at = remaining.ToString().IndexOf(needle, StringComparison.Ordinal))
                {
                    if (!found.Contains(stem)) found.Add(stem);
                    // Blank the words out so that a shorter name inside them is not read as well.
                    for (int i = at + 1; i < at + needle.Length - 1; i++) remaining[i] = '#';
                }
            }
            return found;
        }

        List<string> stems = FindIn(title);
        if (stems.Count == 0) stems = FindIn(tags);

        // ---- Which side: only from the title or the tags, where "left" and "right" can mean nothing else.
        bool left = title.Contains(" left ") || tags.Contains(" left "), right = title.Contains(" right ") || tags.Contains(" right ");
        Side? side = left == right ? null : left ? Side.Left : Side.Right;

        List<string> candidates = new();
        List<string> notes = new();
        string boneId = "", boneName = "", search = "", summary;
        bool sideStated = false;

        List<BoneGroup> ofKind = stems.Count > 0 ? new List<BoneGroup>() : FindKindsIn(title);
        if (stems.Count == 0 && ofKind.Count == 0) ofKind = FindKindsIn(tags);

        if (stems.Count == 0 && ofKind.Count > 0)
        {
            // One of a kind of bone: which one is for a person to settle.
            List<Bone> fitting = ofKind.SelectMany(g => pack.BonesInGroup(g.Id)).GroupBy(b => b.Id).Select(g => g.First()).ToList();
            if (side != null && fitting.Any(b => b.Side != Side.Midline) && fitting.Any(b => b.Side == side))
            {
                fitting = fitting.Where(b => b.Side == side || b.Side == Side.Midline).ToList();
                sideStated = true;
            }
            candidates = fitting.Select(b => b.Id).ToList();
            string kindName = string.Join(" or ", ofKind.Select(g => pack.GroupName(g.Id).ToLowerInvariant()).Distinct());
            boneName = "one of the " + kindName;
            // The search box matches names, Latin included: "cervical" brings up the cervical vertebrae.
            string word = Plain(pack.GroupName(ofKind[0].Id)).Trim().Split(' ')[0];
            search = ofKind.Count > 1 || word is "phalanges" or "teeth" ? "" : word.Length > 4 && word.EndsWith('s') ? word[..^1] : word;
            if (candidates.Count == 1)
            {
                boneId = candidates[0];
                boneName = pack.BoneName(fitting[0]);
                summary = $"Recognised as: {boneName}.";
            }
            else
            {
                summary = $"Recognised as {boneName}. The page does not state which: choose it in the bone list (step 2).";
                notes.Add($"The source does not settle which of the {kindName} this is.");
            }
        }
        else if (stems.Count == 0)
        {
            summary = "No single bone was recognised in the page's title. Choose it in the bone list (step 2).";
        }
        else
        {
            List<Bone> fitting = pack.Bones.Where(b => stems.Contains(Stem(b))).ToList();
            bool sided = fitting.Any(b => b.Side != Side.Midline);
            if (sided && side != null)
            {
                fitting = fitting.Where(b => b.Side == side || b.Side == Side.Midline).ToList();
                sideStated = true;
            }
            candidates = fitting.Select(b => b.Id).ToList();
            boneName = pack.BoneName(fitting[0]);
            // The search box matches against names, so one bone's name brings up both of its sides.
            search = stems.Count == 1 ? boneName : "";

            if (stems.Count > 1)
            {
                string each = string.Join(" or ", stems.Select(s => pack.BoneName(pack.Bones.First(b => Stem(b) == s))));
                summary = $"The page's title fits more than one bone: {each}. Choose one in the bone list (step 2).";
                notes.Add($"The source does not settle which bone this is: {each}.");
                boneName = each;
            }
            else if (candidates.Count == 1)
            {
                boneId = candidates[0];
                summary = sideStated ? $"Recognised as: {boneName}, {(side == Side.Left ? "left" : "right")} (the page states the side)."
                    : $"Recognised as: {boneName}.";
            }
            else
            {
                summary = $"Recognised as: {boneName}. The page does not state left or right: choose the side in the bone list (step 2).";
                notes.Add("Side is not stated by the source.");
            }
        }

        // ---- Juvenile or pathological, from the title and tags.
        SpecimenKind kind = SpecimenKind.Reference;
        string age = "", conditionWord = "";
        string both = title + tags;
        Match years = Regex.Match(both, " (\\d{1,2}) (years?|months?|weeks?) old ");
        string? juvenile = JuvenileWords.FirstOrDefault(w => both.Contains(" " + w + " "));
        if (years.Success && (years.Groups[2].Value.StartsWith("month") || years.Groups[2].Value.StartsWith("week") || int.Parse(years.Groups[1].Value) < 18))
        {
            kind = SpecimenKind.Juvenile;
            age = years.Value.Trim() + " (as the page states)";
        }
        else if (juvenile != null)
        {
            kind = SpecimenKind.Juvenile;
            age = juvenile + " (as the page states; no age given)";
        }
        string? condition = ConditionWords.FirstOrDefault(w => title.Contains(" " + w + " "));
        if (condition != null)
        {
            conditionWord = condition;
            if (kind == SpecimenKind.Reference) kind = SpecimenKind.Pathological;
        }

        return new PageReading
        {
            BoneId = boneId,
            Candidates = candidates,
            Search = search,
            BoneName = boneName,
            SideStated = sideStated,
            Kind = kind,
            Age = age,
            ConditionWord = conditionWord,
            ReviewNotes = notes,
            Summary = summary,
        };
    }
}
