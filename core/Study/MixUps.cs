// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>
/// One mix-up (L-16): a bone named for another in one of the three bone
/// questions (which bone is this, which bone is this part of, which bone is
/// this section from), counted over every session that counts results.
/// Both are bones by their stem (a paired bone's two sides as one).
/// </summary>
public sealed class MixUp
{
    /// <summary>The bone named.</summary>
    public string Chose { get; set; } = "";
    /// <summary>The bone it was.</summary>
    public string For { get; set; } = "";
    public int Times { get; set; }
    /// <summary>The day it was first made, as yyyy-mm-dd.</summary>
    public string First { get; set; } = "";
    /// <summary>The day it was last made, as yyyy-mm-dd.</summary>
    public string Last { get; set; } = "";
}

/// <summary>One line of My mix-ups: the pair in words, how often and when.</summary>
public sealed record MixUpRow(string Chose, string For, string ChoseName, string ForName, int Times, string Last);

/// <summary>
/// The person's mix-ups (L-16, page S6): which bone they named for which,
/// kept with their results on their own computer (never in the collection);
/// listed most often first for Your results' My mix-ups, said in a line
/// for the Study panel (Most often mixed up) and under a verdict (a mix-up
/// made before), and asked back to back by the ready-made session My mix-ups.
/// </summary>
public static class StudyMixUps
{
    /// <summary>The bone questions whose wrong bone is a mix-up: the three of D-271's reading (d), and a piece's (answered as "which bone" is, PC-3).</summary>
    public static bool IsBoneQuestion(QuestionKind kind) =>
        kind is QuestionKind.NameBone or QuestionKind.PartOfBone or QuestionKind.SectionOfBone or QuestionKind.PieceOfBone;

    /// <summary>
    /// The bone an answer named, by its stem, when it named one: the entry
    /// chosen from every name or named by a typed answer (<paramref name="entry"/>),
    /// else the choice's words found among the bones' names. Empty when no
    /// bone was named (I don't know, the time ran out, words that name no bone).
    /// </summary>
    public static string BoneNamed(string entry, string given, IReadOnlyList<NameEntry>? bones)
    {
        if (entry.Length > 0) return entry;
        string words = given.Trim();
        if (words.Length == 0 || bones == null) return "";
        foreach (NameEntry bone in bones)
            if (bone.Forms.Any(f => string.Equals(f.Trim(), words, StringComparison.OrdinalIgnoreCase))) return bone.Id;
        return "";
    }

    /// <summary>Every mix-up, most often first; then the latest; then by the bones' stems.</summary>
    public static List<MixUp> Ordered(StudyProgress progress) =>
        (progress.MixUps ?? new List<MixUp>())
            .Where(m => m.Times > 0 && m.Chose.Length > 0 && m.For.Length > 0)
            .OrderByDescending(m => m.Times)
            .ThenByDescending(m => StudyProgress.Days(m.Last) ?? 0)
            .ThenBy(m => m.Chose, StringComparer.Ordinal)
            .ThenBy(m => m.For, StringComparer.Ordinal)
            .ToList();

    /// <summary>How many times this bone was named for that one, so far.</summary>
    public static int Times(StudyProgress progress, string chose, string asked) =>
        progress.MixUps?.FirstOrDefault(m => m.Chose == chose && m.For == asked)?.Times ?? 0;

    /// <summary>A bone's name, said inside a sentence: "humerus", "hip bone", "Upper first molar" kept as the pack has it when it starts with two capitals.</summary>
    public static string InWords(ContentPack pack, string stem)
    {
        string name = NameOf(pack, stem);
        return name.Length > 1 && char.IsUpper(name[0]) && !char.IsUpper(name[1]) ? char.ToLower(name[0], CultureInfo.InvariantCulture) + name[1..] : name;
    }

    /// <summary>A bone's name by its stem, as the pack has it (without its side); the stem itself when the pack has no such bone.</summary>
    public static string NameOf(ContentPack pack, string stem)
    {
        Bone? bone = pack.Bones.FirstOrDefault(b => StudyKeys.BoneOf(b) == stem);
        return bone == null ? stem : pack.BoneName(bone);
    }

    /// <summary>Every mix-up as a line of My mix-ups, most often first.</summary>
    public static List<MixUpRow> Rows(ContentPack pack, StudyProgress progress) =>
        Ordered(progress).Select(m => new MixUpRow(m.Chose, m.For, NameOf(pack, m.Chose), NameOf(pack, m.For), m.Times, m.Last)).ToList();

    /// <summary>"humerus for femur": the mix-up made most often, for the Study panel's Most often mixed up; empty before the first.</summary>
    public static string MostOften(ContentPack pack, StudyProgress progress) =>
        Ordered(progress).FirstOrDefault() is { } most ? $"{InWords(pack, most.Chose)} for {InWords(pack, most.For)}" : "";

    /// <summary>"once", "twice", "3 times".</summary>
    public static string TimesInWords(int times) => times switch
    {
        1 => "once",
        2 => "twice",
        _ => times.ToString(CultureInfo.InvariantCulture) + " times",
    };

    /// <summary>
    /// The line under a verdict when a wrong bone repeats a mix-up made
    /// before: "A mix-up you have made once before: humerus for hip bone."
    /// <paramref name="before"/> counts the times before this one. Empty for a first.
    /// </summary>
    public static string MadeBefore(ContentPack pack, string chose, string asked, int before) =>
        before <= 0 ? "" : $"A mix-up you have made {TimesInWords(before)} before: {InWords(pack, chose)} for {InWords(pack, asked)}.";

    /// <summary>The pairs, most often first, each once whichever way it was made (humerus for femur and femur for humerus are one pair).</summary>
    public static List<(string Chose, string For)> Pairs(StudyProgress progress)
    {
        List<(string, string)> pairs = new();
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (MixUp mix in Ordered(progress))
        {
            string key = string.CompareOrdinal(mix.Chose, mix.For) < 0 ? mix.Chose + "|" + mix.For : mix.For + "|" + mix.Chose;
            if (seen.Add(key)) pairs.Add((mix.Chose, mix.For));
        }
        return pairs;
    }

    /// <summary>"4 pairs", "1 pair", "none yet": for the ready-made session's line in the Study panel.</summary>
    public static string PairsInWords(int pairs) => pairs switch
    {
        0 => "none yet",
        1 => "1 pair",
        _ => $"{pairs.ToString(CultureInfo.InvariantCulture)} pairs",
    };

    /// <summary>
    /// The questions of the ready-made session My mix-ups: for each pair,
    /// most often first, "which bone is this" on the bone it was and then on
    /// the bone named for it, back to back. A bone with no scan to ask it on
    /// is left out (its pair partner is still asked); each bone is asked once.
    /// </summary>
    public static List<Question> Order(ContentPack pack, IEnumerable<Question> pool, StudyProgress? progress)
    {
        if (progress == null) return new List<Question>();
        Dictionary<string, Question> byBone = new(StringComparer.Ordinal);
        foreach (Question question in pool.Where(q => q.Kind == QuestionKind.NameBone && !q.Repeat))
        {
            string stem = pack.BoneById(question.BoneId) is { } bone ? StudyKeys.BoneOf(bone) : question.BoneId;
            byBone.TryAdd(stem, question);
        }
        List<Question> chosen = new();
        HashSet<string> asked = new(StringComparer.Ordinal);
        foreach ((string chose, string wasFor) in Pairs(progress))
            foreach (string stem in new[] { wasFor, chose })
                if (asked.Add(stem) && byBone.TryGetValue(stem, out Question? question)) chosen.Add(question);
        return chosen;
    }

    /// <summary>How many pairs the ready-made session could ask now: those with at least one of their bones among the scans.</summary>
    public static int PairsToAsk(ContentPack pack, StudyProgress progress, IEnumerable<StudyScan> scans)
    {
        HashSet<string> scanned = scans.Select(s => StudyKeys.BoneOf(s.Bone)).ToHashSet(StringComparer.Ordinal);
        return Pairs(progress).Count(p => scanned.Contains(p.Chose) || scanned.Contains(p.For));
    }

    /// <summary>The bones of every mix-up, for colouring them on the map: those named, and those they were named for.</summary>
    public static (HashSet<string> Chosen, HashSet<string> Asked) Bones(IEnumerable<MixUp> mixUps)
    {
        HashSet<string> chosen = new(StringComparer.Ordinal), asked = new(StringComparer.Ordinal);
        foreach (MixUp mix in mixUps)
        {
            chosen.Add(mix.Chose);
            asked.Add(mix.For);
        }
        return (chosen, asked);
    }
}
