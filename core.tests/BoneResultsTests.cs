// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Your results bone by bone, for the whole skeleton (page G4-uses; D-267's
/// reading b: from the schedule, FSRS's stability and lapses): each thing's
/// standing, a bone's from its things', the left and right sharing theirs, a
/// set's landmark counting for every bone that has it, a bone's history.
/// </summary>
public static class BoneResultsTests
{
    public static void Run(ContentPack pack)
    {
        static StudyRecord Thing(int asked, int right, double stability = 0, int lapses = 0) =>
            new() { Asked = asked, Right = right, Stability = stability, Lapses = lapses, Last = "2026-12-01", Due = stability > 0 ? "2026-12-20" : "" };

        Check("results on the map: one thing is known well once held for three weeks; weak when just missed or forgotten twice and not yet held for three weeks; shaky otherwise",
            BoneResults.StandingOf(Thing(4, 4, 21)) == BoneStanding.KnownWell
            && BoneResults.StandingOf(Thing(4, 3, 30, lapses: 3)) == BoneStanding.KnownWell
            && BoneResults.StandingOf(Thing(3, 2, 1.5)) == BoneStanding.Weak
            && BoneResults.StandingOf(Thing(6, 5, 9, lapses: 2)) == BoneStanding.Weak
            && BoneResults.StandingOf(Thing(2, 2, 3.2)) == BoneStanding.Shaky
            && BoneResults.StandingOf(new StudyRecord()) == BoneStanding.NotStudied);
        Check("results on the map: a thing asked with no schedule kept is weak under half right, else shaky",
            BoneResults.StandingOf(Thing(4, 1)) == BoneStanding.Weak && BoneResults.StandingOf(Thing(4, 2)) == BoneStanding.Shaky);
        Check("results on the map: a bone is weak when anything about it is, known well when everything is, shaky otherwise",
            BoneResults.Together(new[] { BoneStanding.KnownWell, BoneStanding.Weak }) == BoneStanding.Weak
            && BoneResults.Together(new[] { BoneStanding.KnownWell, BoneStanding.KnownWell }) == BoneStanding.KnownWell
            && BoneResults.Together(new[] { BoneStanding.KnownWell, BoneStanding.Shaky }) == BoneStanding.Shaky
            && BoneResults.Together(new BoneStanding[0]) == BoneStanding.NotStudied);

        StudyProgress progress = new();
        progress.Items["bone:humerus"] = Thing(5, 5, 30);
        progress.Items["landmark:humerus.head:name"] = Thing(3, 3, 25);
        progress.Items["bone:femur"] = Thing(2, 2, 5);
        progress.Items["bone:zygomatic"] = Thing(3, 1, 1.2);
        progress.Items["side:hip_bone"] = Thing(4, 2);
        progress.Items["bone:scapula"] = Thing(6, 5, 10, lapses: 3);
        progress.Items["landmark:vertebra.vertebral_body:name"] = Thing(2, 2, 30);
        progress.Items["bone:tooth_13"] = Thing(1, 1, 3);
        progress.Items["fact:something:name"] = Thing(1, 0, 1);
        Dictionary<string, BoneStanding> standings = BoneResults.Standings(pack, progress);
        Check("results on the map: every bone and tooth of the collection has a standing", standings.Count == pack.Bones.Count);
        Check("results on the map: the left and right bones share their results (D-211): both humeri known well, both femurs shaky",
            standings["humerus_l"] == BoneStanding.KnownWell && standings["humerus_r"] == BoneStanding.KnownWell
            && standings["femur_l"] == BoneStanding.Shaky && standings["femur_r"] == BoneStanding.Shaky);
        Check("results on the map: a bone just missed is weak; one forgotten again and again is weak; one asked with no schedule, half right, shaky",
            standings["zygomatic_l"] == BoneStanding.Weak && standings["scapula_r"] == BoneStanding.Weak && standings["hip_bone_r"] == BoneStanding.Shaky);
        Check("results on the map: a landmark of a set counts for every bone that has it: the vertebral body for C2 to L5, not for the atlas, which lacks it",
            standings["c2_axis"] == BoneStanding.KnownWell && standings["l5"] == BoneStanding.KnownWell && standings["t7"] == BoneStanding.KnownWell
            && standings["c1_atlas"] == BoneStanding.NotStudied);
        Check("results on the map: a tooth keeps its own; a bone never asked about is not studied yet; a fact about no bone colours none",
            standings["tooth_13"] == BoneStanding.Shaky && standings["tooth_23"] == BoneStanding.NotStudied && standings["radius_l"] == BoneStanding.NotStudied);
        List<string> history = BoneResults.KeysOf(pack, progress, "humerus_r");
        Check("results on the map: a bone's history is every thing asked about it, its other side's too",
            history.SequenceEqual(new[] { "bone:humerus", "landmark:humerus.head:name" }));
        Dictionary<BoneStanding, int> counts = BoneResults.Counts(standings);
        Check($"results on the map: the counts add up to every bone and tooth ({counts[BoneStanding.KnownWell]} known well, {counts[BoneStanding.Shaky]} shaky, {counts[BoneStanding.Weak]} weak)",
            counts.Values.Sum() == pack.Bones.Count && counts[BoneStanding.Weak] == 4 && BoneResults.Words(BoneStanding.NotStudied) == "Not studied yet");
    }
}
