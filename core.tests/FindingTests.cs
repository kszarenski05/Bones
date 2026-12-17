// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core.Import.Sources;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>The bar's find box and the window's text size (M12, stage B1).</summary>
public static class FindingTests
{
    public static void Run(ContentPack pack)
    {
        // ---- Finding a bone, a scan or a bookmark.
        List<FindEntry> entries = new()
        {
            new(FoundKind.Bone, "hip_bone_r", "Hip bone (right)", "os coxa pelvic bone"),
            new(FoundKind.Bone, "hip_bone_l", "Hip bone (left)", "os coxa pelvic bone"),
            new(FoundKind.Bone, "clavicle_l", "Clavicle (left)", "collar bone"),
            new(FoundKind.Scan, "hip_bone_r_uncg", "Hip bone (right) · UNCG Imaging Lab", "UNCG Imaging Lab"),
            new(FoundKind.Bookmark, "b1", "Acetabulum, close up", "Hip bone (right)"),
            new(FoundKind.Bone, "zygomatic_l", "Zygomatic bone (left)", "cheek bone"),
        };
        List<Found> hip = Finding.Search("hip", entries);
        Check("find: \"hip\" finds both hip bones and the hip scan, names that begin with it first, bones before scans",
            hip.Count == 4 && hip.Take(3).All(f => f.Rank == 0) && hip[0].Kind == FoundKind.Bone && hip[1].Kind == FoundKind.Bone && hip[2].Kind == FoundKind.Scan
            && hip[3].Kind == FoundKind.Bookmark && hip[3].Rank == 2);
        Check("find: case, accents and punctuation are ignored, and the words may come in any order",
            Finding.Search("RIGHT hip", entries).Select(f => f.Id).Take(2).SequenceEqual(new[] { "hip_bone_r", "hip_bone_r_uncg" })
            && Finding.Search("Zygomátic", entries).Single().Id == "zygomatic_l");
        Check("find: every word typed must begin a word (\"ip\" finds nothing; \"bone lef\" finds the left ones, the clavicle by its everyday name last)",
            Finding.Search("ip", entries).Count == 0 && Finding.Search("bone lef", entries).Select(f => f.Id).SequenceEqual(new[] { "hip_bone_l", "zygomatic_l", "clavicle_l" }));
        Check("find: an everyday name finds the bone, ranked after names that hold the words",
            Finding.Search("collar", entries).Single() is { Id: "clavicle_l", Rank: 2 } && Finding.Search("cheek", entries).Single().Id == "zygomatic_l");
        Check("find: nothing typed finds nothing, and the number found is limited",
            Finding.Search("  ", entries).Count == 0 && Finding.Search("bone", entries, most: 2).Count == 2);
        Check("find: each kind has its word", Finding.KindWord(FoundKind.Bone) == "bone" && Finding.KindWord(FoundKind.Scan) == "scan" && Finding.KindWord(FoundKind.Bookmark) == "bookmark");
        Check("find: the plain form of a name", Finding.Plain("  Hip-bone (Right) ") == "hip bone right");
        Check("find: one name matches what was typed as the Skeleton panel's box needs: nothing typed matches, every word must begin a word of the name or its other names",
            Finding.Matches("", "Hip bone (right)") && Finding.Matches("  ", "Femur") && Finding.Matches("hip RI", "Hip bone (right)") && !Finding.Matches("ip", "Hip bone (right)")
            && Finding.Matches("collar", "Clavicle (left)", "collar bone") && !Finding.Matches("collar", "Clavicle (left)"));

        // The pack's own bones, with their everyday names.
        List<FindEntry> bones = pack.Bones.Select(b => new FindEntry(FoundKind.Bone, b.Id, pack.StandardDisplayName(b), string.Join(' ', pack.EverydayNames(b)))).ToList();
        List<Found> collar = Finding.Search("collar bone", bones);
        Check($"find: in the pack, \"collar bone\" finds both clavicles ({string.Join(", ", collar.Select(f => f.Id))})",
            collar.Count == 2 && collar.All(f => f.Id.StartsWith("clavicle")));
        Check("find: in the pack, \"femur\" finds both femurs first", Finding.Search("femur", bones).Take(2).All(f => f.Id.StartsWith("femur") && f.Rank == 0));
        Check("find: a bone with no everyday name has none; the pack's bones.json gives them (D-215)", pack.EverydayNames(pack.BoneById("rib_2_l")!).Count == 0 && pack.EverydayNames(pack.BoneById("scapula_r")!).Contains("shoulder blade"));

        // ---- The window's text size.
        Check("text size: three steps, A−, A and A+",
            TextSize.Steps.Select(s => s.Text).SequenceEqual(new[] { "A−", "A", "A+" }) && TextSize.Steps.All(s => s.Tip.Length > 0));
        Check("text size: at A, body text written as 16 pixels is 14 (the approved look) and a title of 20 is 18",
            TextSize.Scaled(16, TextSize.AsStarted) == 14 && TextSize.Scaled(20, TextSize.AsStarted) == 18 && TextSize.Scaled(14, TextSize.AsStarted) == 12);
        Check("text size: A+ is the sizes as written, A− a step smaller than A",
            TextSize.Scaled(16, TextSize.Larger) == 16 && TextSize.Scaled(16, TextSize.Smaller) == 13 && TextSize.Scaled(16, TextSize.Smaller) < TextSize.Scaled(16, TextSize.AsStarted));
        Check("text size: nothing is drawn under 9 pixels, and a step kept in a file is brought within the three",
            TextSize.Scaled(9, TextSize.Smaller) == 9 && TextSize.Valid(5) == TextSize.Larger && TextSize.Valid(-3) == TextSize.Smaller && TextSize.Factor(7) == TextSize.Factor(TextSize.Larger));
    }
}
