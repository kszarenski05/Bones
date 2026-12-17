// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>How well a bone is known, for Your results on the whole skeleton (page G4-uses; answer 7, D-267).</summary>
public enum BoneStanding { NotStudied, Weak, Shaky, KnownWell }

/// <summary>
/// Your results bone by bone (page G4-uses; D-267's reading b: from the
/// schedule, FSRS's stability and lapses, not from a new measure). Each thing
/// asked is known well once FSRS holds it for three weeks or more; weak while
/// it is held for under two days (just missed) or has been forgotten twice or
/// more and is not yet held for three weeks; shaky otherwise. Something asked
/// in sessions that keep no schedule is weak under half right, else shaky. A
/// bone is weak when anything about it is, known well when everything asked
/// about it is, shaky otherwise, and not studied while nothing about it has
/// been asked. Results are kept by what is known (D-211): the left and right
/// bones share theirs, and a landmark of a set (a vertebra's body) counts for
/// every bone that has it.
/// </summary>
public static class BoneResults
{
    /// <summary>Held this many days or more: known well (as long-standing review programs call a card mature).</summary>
    public const double KnownWellDays = 21;
    /// <summary>Held fewer days than this: weak (it was just missed).</summary>
    public const double WeakDays = 2;
    /// <summary>Forgotten this many times or more, and not yet known well: weak.</summary>
    public const int WeakLapses = 2;

    /// <summary>How well one thing asked is known.</summary>
    public static BoneStanding StandingOf(StudyRecord record)
    {
        if (record.Asked <= 0) return BoneStanding.NotStudied;
        if (record.Stability > 0)
        {
            if (record.Stability >= KnownWellDays) return BoneStanding.KnownWell;
            return record.Stability < WeakDays || record.Lapses >= WeakLapses ? BoneStanding.Weak : BoneStanding.Shaky;
        }
        return record.Right * 2 < record.Asked ? BoneStanding.Weak : BoneStanding.Shaky;
    }

    /// <summary>The stems ("humerus", "t5", "tooth_13") each result's key is about: its bone's, or every bone that has the landmark it names.</summary>
    public static Dictionary<string, List<string>> StemsByKey(ContentPack pack, StudyProgress progress)
    {
        HashSet<string> stems = pack.Bones.Select(ContentPack.StemOf).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, List<string>> holders = new(StringComparer.Ordinal);
        foreach (string stem in stems)
            foreach (Landmark landmark in pack.LandmarksOfStem(stem))
            {
                if (!holders.TryGetValue(landmark.Id, out List<string>? list)) holders[landmark.Id] = list = new List<string>();
                if (!list.Contains(stem)) list.Add(stem);
            }
        Dictionary<string, List<string>> byKey = new(StringComparer.Ordinal);
        foreach (string key in progress.Items.Keys)
        {
            string[] parts = key.Split(':');
            List<string> about = parts.Length >= 2 && parts[0] == "landmark" && holders.TryGetValue(parts[1], out List<string>? having)
                ? having
                : StudyKeys.BoneOfKey(key) is { Length: > 0 } stem && stems.Contains(stem) ? new List<string> { stem } : new List<string>();
            if (about.Count > 0) byKey[key] = about;
        }
        return byKey;
    }

    /// <summary>Every bone and tooth of the pack (by id) and how well it is known.</summary>
    public static Dictionary<string, BoneStanding> Standings(ContentPack pack, StudyProgress progress)
    {
        Dictionary<string, List<BoneStanding>> byStem = new(StringComparer.Ordinal);
        foreach ((string key, List<string> stems) in StemsByKey(pack, progress))
        {
            if (!progress.Items.TryGetValue(key, out StudyRecord? record) || record.Asked <= 0) continue;
            BoneStanding standing = StandingOf(record);
            foreach (string stem in stems)
            {
                if (!byStem.TryGetValue(stem, out List<BoneStanding>? list)) byStem[stem] = list = new List<BoneStanding>();
                list.Add(standing);
            }
        }
        Dictionary<string, BoneStanding> standings = new(StringComparer.Ordinal);
        foreach (Bone bone in pack.Bones)
            standings[bone.Id] = byStem.TryGetValue(ContentPack.StemOf(bone), out List<BoneStanding>? all) ? Together(all) : BoneStanding.NotStudied;
        return standings;
    }

    /// <summary>A bone's standing from those of the things asked about it.</summary>
    public static BoneStanding Together(IReadOnlyCollection<BoneStanding> things) =>
        things.Count == 0 ? BoneStanding.NotStudied
        : things.Contains(BoneStanding.Weak) ? BoneStanding.Weak
        : things.All(t => t == BoneStanding.KnownWell) ? BoneStanding.KnownWell
        : BoneStanding.Shaky;

    /// <summary>The things asked about a bone (its questions' history), as keys of the results.</summary>
    public static List<string> KeysOf(ContentPack pack, StudyProgress progress, string boneId)
    {
        if (pack.BoneById(boneId) is not { } bone) return new List<string>();
        string stem = ContentPack.StemOf(bone);
        return StemsByKey(pack, progress).Where(kv => kv.Value.Contains(stem) && progress.Met(kv.Key)).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    /// <summary>How many bones and teeth stand at each level.</summary>
    public static Dictionary<BoneStanding, int> Counts(IReadOnlyDictionary<string, BoneStanding> standings) =>
        Enum.GetValues<BoneStanding>().ToDictionary(s => s, s => standings.Values.Count(v => v == s));

    /// <summary>A standing in words, as the legend says it.</summary>
    public static string Words(BoneStanding standing) => standing switch
    {
        BoneStanding.KnownWell => "Known well",
        BoneStanding.Shaky => "Shaky",
        BoneStanding.Weak => "Weak",
        _ => "Not studied yet",
    };
}
