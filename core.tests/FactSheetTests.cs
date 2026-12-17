// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for what the Facts part of the right edge shows (Stage 10, piece
/// 10c; boards S7-facts and S7-bone): a landmark's facts when its mark is
/// chosen (the collection's by kind, the line of their sources, one's own
/// under YOURS), the bone's with no mark chosen (what kind of bone, the bones
/// it meets, what passes and what is at risk gathered by their landmarks,
/// how it grows, the counts on the bone), a mark that is no landmark, facts
/// drawn on a painted area, and the words beside the folded part. Every
/// fact is written into a copy of the pack in memory, never into the pack.
/// </summary>
public static class FactSheetTests
{
    private static Fact Make(string bone, string landmark, string kind, string what = "", string role = "", string text = "", string source = "Test source") => new()
    {
        Bone = bone, Landmark = landmark, Kind = kind, What = what, Role = role, Text = text, Source = source,
    };

    public static void Run(ContentPack pack)
    {
        Bone? humerus = pack.Bones.FirstOrDefault(b => b.Id == "humerus_l");
        Check("fact sheet: the pack has the left humerus to test on", humerus != null);
        if (humerus == null) return;

        // ---- Nothing yet: the collection has no facts, and the person none.
        Annotation tubercleMark = new() { Id = "a1", Kind = AnnotationKind.Area, Name = "Greater Tubercle" };
        FactSheet empty = FactSheets.Of(pack, Array.Empty<Fact>(), humerus, "humerus_l_kontny", tubercleMark);
        Check($"fact sheet: with no facts, a mark named as a landmark shows the landmark: its name, its Latin and bone, nothing from the collection and none of yours (\"{empty.Title}\", \"{empty.About}\", \"{empty.Summary}\")",
            empty.ForMark && empty.Landmark?.Id == "humerus.greater_tubercle" && empty.Title == "Greater tubercle" && empty.About == "Tuberculum majus · humerus (left) · the mark chosen"
            && empty.Collection.Count == 0 && empty.Yours.Count == 0 && empty.Sources == "" && empty.Summary == "none yet" && empty.Aside == "");

        // ---- A copy of the pack with facts in memory.
        ContentPack withFacts = pack.WithOwnScans("", Array.Empty<Specimen>());
        Fact supra = Make("humerus", "humerus.greater_tubercle", FactKinds.Attaches, "Supraspinatus", FactRoles.Insertion);
        supra.Where = "superior facet";
        Fact infra = Make("humerus", "humerus.greater_tubercle", FactKinds.Attaches, "Infraspinatus", FactRoles.Insertion);
        Fact felt = Make("humerus", "humerus.greater_tubercle", FactKinds.Felt, text: "the bony point furthest out at the shoulder.");
        Fact breaksTubercle = Make("humerus", "humerus.greater_tubercle", FactKinds.Breaks, "Rotator cuff", source: "Second source");
        breaksTubercle.CheckedBy = "A. Anatomist";
        breaksTubercle.CheckedOn = "2026-12-09";
        Fact radialNerve = Make("humerus", "humerus.radial_groove", FactKinds.Passes, "Radial nerve");
        Fact profunda = Make("humerus", "humerus.radial_groove", FactKinds.Passes, "Profunda brachii artery");
        Fact neck = Make("humerus", "humerus.surgical_neck", FactKinds.Breaks, "Axillary nerve");
        Fact longBone = Make("humerus", "", FactKinds.KindOfBone, "Long bone");
        Fact meetsScapula = Make("humerus", "", FactKinds.Meets);
        meetsScapula.Meets = "scapula";
        meetsScapula.Joint = "glenohumeral joint";
        Fact grows = Make("humerus", "", FactKinds.Grows, text: "The shaft from about the 8th week.");
        Fact deltoid = Make("humerus", "humerus.deltoid_tuberosity", FactKinds.Attaches, "Deltoid", FactRoles.Insertion);
        Fact painted = Make("humerus", "", FactKinds.Attaches, "Coracobrachialis", FactRoles.Insertion);
        painted.Drawn = FactDrawing.Painted;
        painted.Scan = "humerus_l_kontny";
        painted.Feature = "p9";
        Fact femurKind = Make("femur", "", FactKinds.KindOfBone, "Long bone");
        withFacts.Facts = new List<Fact> { supra, infra, felt, breaksTubercle, radialNerve, profunda, neck, longBone, meetsScapula, grows, deltoid, painted, femurKind };
        bool deltoidKnown = withFacts.LandmarkById("humerus.deltoid_tuberosity") != null;

        Fact mine = Make("humerus", "humerus.greater_tubercle", FactKinds.Note, text: "SITS: three of the four insert here.", source: "");
        mine.Own = true;
        mine.Ask = true;
        Fact mineBone = Make("humerus", "", FactKinds.Note, text: "Mine about the bone.", source: "");
        mineBone.Own = true;
        Fact mineFemur = Make("femur", "", FactKinds.Note, text: "Not this bone.", source: "");
        mineFemur.Own = true;
        List<Fact> own = new() { mine, mineBone, mineFemur };

        // ---- A landmark's facts (S7-facts).
        FactSheet tubercle = FactSheets.Of(withFacts, own, humerus, "humerus_l_kontny", tubercleMark);
        List<string> headings = tubercle.Collection.Select(g => g.Heading).ToList();
        FactSheetGroup? attaches = tubercle.Collection.FirstOrDefault(g => g.Kind == FactKinds.Attaches);
        Check($"fact sheet: a landmark's facts from the collection are grouped by kind in the part's order ({string.Join(", ", headings)})",
            headings.SequenceEqual(new[] { "ATTACHES HERE", "FELT THROUGH THE SKIN", "IF IT BREAKS" }) && tubercle.CollectionFacts.Count == 4);
        Check($"fact sheet: an attachment's line says what, origin or insertion and where, with its role for the key ({string.Join(" | ", attaches?.Lines.Select(l => l.Text) ?? Enumerable.Empty<string>())})",
            attaches != null && attaches.Lines.Select(l => l.Text).SequenceEqual(new[] { "Supraspinatus · insertion · superior facet", "Infraspinatus · insertion" })
            && attaches.Lines.All(l => l.Role == FactRoles.Insertion && l.Facts.Count == 1));
        Check($"fact sheet: a fact that is its text begins with a capital; each line's tip is its source and who checked it (\"{tubercle.Collection[1].Lines[0].Text}\")",
            tubercle.Collection[1].Lines[0].Text == "The bony point furthest out at the shoulder."
            && tubercle.Collection[2].Lines[0].Tip == "Second source · checked by A. Anatomist, 2026-12-09" && attaches!.Lines[0].Tip == "Test source · not yet checked by an anatomist");
        Check($"fact sheet: the sources' line names each source once and how many an anatomist has checked (\"{tubercle.Sources}\")",
            tubercle.Sources == "Written by the team in author mode, each with its source: Test source; Second source · 1 of 4 checked by an anatomist");
        Check($"fact sheet: one's own facts of the landmark come under YOURS, not another landmark's or bone's; folded, the part says how many (\"{tubercle.Summary}\")",
            tubercle.Yours.SequenceEqual(new[] { mine }) && tubercle.Summary == "4 · 1 yours");
        Annotation otherSide = new() { Id = "x", Kind = AnnotationKind.Point, Name = "tuberculum majus" };
        Bone? right = pack.Bones.FirstOrDefault(b => b.Id == "humerus_r");
        Check("fact sheet: the right humerus shares them, and the Latin name of a mark finds the landmark too",
            right != null && FactSheets.Of(withFacts, own, right, "", otherSide) is { ForMark: true, CollectionFacts.Count: 4 } r && r.About.Contains("humerus (right)") && r.Yours.Count == 1);

        // ---- Facts drawn on a painted area of this scan; a mark that is no landmark.
        Annotation paint = new() { Id = "p9", Kind = AnnotationKind.Brush, Name = "My area" };
        FactSheet onPaint = FactSheets.Of(withFacts, own, humerus, "humerus_l_kontny", paint);
        Check($"fact sheet: a painted area with facts drawn on it shows them, under its own name (\"{onPaint.Title}\", \"{onPaint.About}\")",
            onPaint.ForMark && onPaint.Landmark == null && onPaint.Title == "My area" && onPaint.CollectionFacts.SequenceEqual(new[] { painted }));
        Check("fact sheet: the same area on another scan has none of them, so the bone's facts show",
            FactSheets.Of(withFacts, own, humerus, "another_scan", paint) is { ForMark: false } other && other.Aside.StartsWith("“My area” is not one of the humerus’s landmarks"));
        Annotation stray = new() { Id = "s1", Kind = AnnotationKind.Point, Name = "Test tubercle" };
        FactSheet strayed = FactSheets.Of(withFacts, own, humerus, "humerus_l_kontny", stray);
        Annotation distance = new() { Id = "d1", Kind = AnnotationKind.Distance, Name = "Greater tubercle" };
        Check($"fact sheet: a mark that is no landmark shows the bone's facts with a line saying so (\"{strayed.Aside}\"); a measurement, even one named as a landmark, the bone's without it",
            !strayed.ForMark && strayed.Aside == "“Test tubercle” is not one of the humerus’s landmarks in the names catalogue: the bone’s facts are shown."
            && FactSheets.Of(withFacts, own, humerus, "humerus_l_kontny", distance) is { ForMark: false, Aside: "" });

        // ---- The bone's facts (S7-bone).
        FactSheet bone = FactSheets.Of(withFacts, own, humerus, "humerus_l_kontny", null);
        Dictionary<string, List<string>> lines = bone.Collection.ToDictionary(g => g.Heading, g => g.Lines.Select(l => l.Text).ToList());
        Check($"fact sheet: with no mark chosen, the bone's: its name, Latin and side, and its kinds in S7-bone's order ({string.Join(", ", lines.Keys)}; \"{bone.About}\")",
            !bone.ForMark && bone.Title == "Humerus" && bone.About == $"{humerus.Latin} · left · no mark chosen: the bone’s facts"
            && lines.Keys.SequenceEqual(new[] { "WHAT KIND OF BONE", "MEETS", "WHAT PASSES", "IF IT BREAKS", "HOW IT GROWS", "ON THIS BONE" }));
        Check($"fact sheet: the bone met with its joint; what passes and what is at risk gathered by their landmarks ({string.Join(" | ", lines["WHAT PASSES"].Concat(lines["IF IT BREAKS"]))})",
            lines["MEETS"].SequenceEqual(new[] { "Scapula, at the glenohumeral joint" }) && lines["WHAT KIND OF BONE"].SequenceEqual(new[] { "Long bone" })
            && lines["WHAT PASSES"].SequenceEqual(new[] { "Radial groove · Radial nerve, Profunda brachii artery" })
            && lines["IF IT BREAKS"].SequenceEqual(new[] { "Greater tubercle · Rotator cuff", "Surgical neck of humerus · Axillary nerve" }));
        int attachCount = 4;
        string expectCount = $"{attachCount} attachments ({attachCount} insertions)";
        int landmarksWith = deltoidKnown ? 4 : 3;
        Check($"fact sheet: on this bone, how many attachments (origins and insertions) and how many of its landmarks have facts ({string.Join(" | ", lines["ON THIS BONE"])})",
            lines["ON THIS BONE"].Count == 2 && lines["ON THIS BONE"][0] == expectCount
            && lines["ON THIS BONE"][1] == $"Facts for {landmarksWith} of its {LandmarkChecklist.Listed(pack, humerus).Count} landmarks");
        Check("fact sheet: the bone's own facts under YOURS are those about the whole bone; another bone's facts never come",
            bone.Yours.SequenceEqual(new[] { mineBone }) && !bone.CollectionFacts.Contains(femurKind) && bone.CollectionFacts.Count == withFacts.Facts.Count - 2
            && bone.Sources.Contains("1 of ") && bone.Summary == $"{bone.CollectionFacts.Count} · 1 yours");
        Check("fact sheet: with no facts at all, the bone's shows nothing and says none yet",
            FactSheets.Of(pack, Array.Empty<Fact>(), humerus, "", null) is { Collection.Count: 0, Yours.Count: 0, Summary: "none yet", Sources: "" });
        Check("fact sheet: At finds the facts here from any list, one's own too, the same as the papers' FactsAt for the collection's",
            FactSheets.At(withFacts, own, humerus, "humerus_l_kontny", tubercleMark).SequenceEqual(new[] { mine })
            && FactSheets.At(withFacts, withFacts.Facts, humerus, "humerus_l_kontny", tubercleMark).SequenceEqual(new[] { supra, infra, felt, breaksTubercle }));
    }
}
