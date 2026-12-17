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
/// Checks for Stage 10's piece 10d (S7-attach): which attachments of a bone
/// are drawn on a scan and where (on every mark of their landmark, or on the
/// area painted for them on that scan), which are listed only and why, the
/// areas they make (one for each mark and role), Both, Origins, Insertions
/// and one muscle alone, the strip's counts and words, and Facts' list of
/// them (10d-2: by role, facing the view, the far side in words, those not
/// drawn with why). Every fact is
/// written into a copy of the pack in memory, never into the pack.
/// </summary>
public static class FactAttachmentsTests
{
    private static Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point) => new()
    {
        Id = id, Name = name, Kind = kind,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Distance ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
    };

    private static Fact Attaches(string landmark, string what, string role, string drawn = FactDrawing.OnLandmark, string scan = "", string feature = "") => new()
    {
        Bone = "humerus", Landmark = landmark, Kind = FactKinds.Attaches, What = what, Role = role, Source = "Test source",
        Drawn = drawn, Scan = scan, Feature = feature,
    };

    public static void Run(ContentPack shipped)
    {
        Bone? humerus = shipped.BoneById("humerus_l"), right = shipped.BoneById("humerus_r");
        Check("attachments: the pack has the left and right humerus to test on", humerus != null && right != null);
        if (humerus == null || right == null) return;
        int shippedFacts = shipped.Facts.Count;

        List<Annotation> marks = new()
        {
            Mark("a1", "Greater tubercle", AnnotationKind.Area), Mark("a2", "greater tubercle"), Mark("p1", "Brachialis area", AnnotationKind.Brush),
            Mark("d1", "Deltoid tuberosity", AnnotationKind.Distance), Mark("a3", "Lesser tubercle", AnnotationKind.Area),
        };

        // ---- None at all.
        ContentPack pack = shipped.WithOwnScans(shipped.Directory, Array.Empty<Specimen>());
        pack.Facts = new List<Fact>();
        AttachmentPlan empty = FactAttachments.Of(pack, Array.Empty<Fact>(), humerus, "s1", marks);
        Check($"attachments: with no facts nothing is drawn, and the strip says why (\"{empty.WhyNone}\")",
            empty.All.Count == 0 && empty.Areas.Count == 0 && empty.From == "" && empty.WhyNone.StartsWith("The collection has no attachments for the humerus yet"));

        // ---- The collection's and one's own.
        FactsFile made = new();
        foreach (Fact fact in new[]
        {
            Attaches("humerus.greater_tubercle", "supraspinatus", FactRoles.Insertion),
            Attaches("humerus.greater_tubercle", "Infraspinatus", FactRoles.Insertion),
            Attaches("humerus.greater_tubercle", "Coracohumeral ligament", ""),
            Attaches("humerus.deltoid_tuberosity", "Deltoid", FactRoles.Insertion),
            Attaches("", "Brachialis", FactRoles.Origin, FactDrawing.Painted, "s1", "p1"),
            Attaches("humerus.intertubercular_sulcus", "Teres major", FactRoles.Insertion, FactDrawing.None),
            new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Breaks, What = "Rotator cuff", Source = "Test source" },
            new Fact { Bone = "femur", Landmark = "femur.greater_trochanter", Kind = FactKinds.Attaches, What = "Gluteus medius", Role = FactRoles.Insertion, Source = "Test source", Drawn = FactDrawing.OnLandmark },
        }) made.Add(fact);
        pack.Facts = made.Facts.ToList();
        List<Fact> own = new()
        {
            new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Attaches, What = "Teres minor", Role = FactRoles.Insertion, Drawn = FactDrawing.OnLandmark, Own = true, Ask = true },
            new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Attaches, What = "Supraspinatus", Role = FactRoles.Insertion, Drawn = FactDrawing.OnLandmark, Own = true },
        };
        AttachmentPlan plan = FactAttachments.Of(pack, own, humerus, "s1", marks);
        Check($"attachments: every attachment of the bone, the collection's in its order then one's own, none of another bone's and no other kind ({string.Join(", ", plan.All.Select(a => a.Name))})",
            plan.All.Select(a => a.Name).SequenceEqual(new[] { "Supraspinatus", "Infraspinatus", "Coracohumeral ligament", "Deltoid", "Brachialis", "Teres major", "Teres minor", "Supraspinatus" })
            && plan.All.Count(a => a.Own) == 2 && plan.All[0].Place == "Greater tubercle");
        AttachmentOnBone supra = plan.All[0];
        Check($"attachments: one drawn on its landmark is drawn on every mark standing for it, by any spelling, never on a measurement ({string.Join(", ", supra.MarkIds)})",
            supra.MarkIds.SequenceEqual(new[] { "a1", "a2" }) && supra.Drawn && supra.NotDrawn == "" && supra.Label == "Supraspinatus · insertion");
        AttachmentOnBone deltoid = plan.All.Single(a => a.Name == "Deltoid"), teresMajor = plan.All.Single(a => a.Name == "Teres major"), brachialis = plan.All.Single(a => a.Name == "Brachialis");
        Check($"attachments: one whose landmark is not marked on this scan, or listed only, is not drawn, saying why (\"{deltoid.NotDrawn}\"; \"{teresMajor.NotDrawn}\")",
            !deltoid.Drawn && deltoid.NotDrawn.Contains("deltoid tuberosity, is not marked on this scan") && !teresMajor.Drawn && teresMajor.NotDrawn.Contains("listed only")
            && plan.Listed.Select(a => a.Name).SequenceEqual(new[] { "Deltoid", "Teres major" }));
        Check("attachments: one painted on this scan is drawn on its painted area, an origin",
            brachialis.MarkIds.SequenceEqual(new[] { "p1" }) && brachialis.RoleWord == "origin" && brachialis.Landmark == "");
        Check($"attachments: the areas are one for each mark and role, the names on each once, the collection's before one's own ({string.Join("; ", plan.Areas.Select(a => a.MarkId + "/" + a.Role + ": " + string.Join(", ", a.Attachments.Select(x => x.Name))))})",
            plan.Areas.Count == 5
            && plan.Areas[0].MarkId == "a1" && plan.Areas[0].Role == FactRoles.Insertion && plan.Areas[0].Attachments.Select(a => a.Name).SequenceEqual(new[] { "Supraspinatus", "Infraspinatus", "Teres minor" })
            && plan.Areas[0].Attachments.All(a => !a.Own || a.Name == "Teres minor")
            && plan.Areas.Any(a => a.MarkId == "a2" && a.Role == FactRoles.Insertion && a.Attachments.Count == 3)
            && plan.Areas.Count(a => a.Role == "") == 2 && plan.Areas.Any(a => a.MarkId == "p1" && a.Role == FactRoles.Origin));
        List<(string Role, string Words)> counts = FactAttachments.Counts(plan);
        Check($"attachments: the strip counts those drawn: origins, insertions and those not said, from the collection and yours, one's own saying what the collection's says counted once ({string.Join(", ", counts.Select(c => c.Words))}; {plan.From})",
            plan.Origins == 1 && plan.Insertions == 3 && plan.NotSaid == 1 && plan.WhyNone == "" && plan.Drawn.Count == 5
            && counts.Select(c => c.Words).SequenceEqual(new[] { "1 origin", "3 insertions", "1 not said" }) && plan.From == "from the collection and yours");

        // ---- Both, Origins, Insertions, and one muscle alone.
        AttachmentPlan origins = FactAttachments.Of(pack, own, humerus, "s1", marks, AttachmentShow.Origins);
        AttachmentPlan insertions = FactAttachments.Of(pack, own, humerus, "s1", marks, AttachmentShow.Insertions);
        AttachmentPlan alone = FactAttachments.Of(pack, own, humerus, "s1", marks, alone: "teres MINOR");
        Check($"attachments: Origins shows the origins alone, Insertions the insertions, one muscle alone itself, every attachment still listed ({origins.Drawn.Count}, {insertions.Drawn.Count}, {alone.Drawn.Count})",
            origins.Drawn.Select(a => a.Name).SequenceEqual(new[] { "Brachialis" }) && origins.Areas.Count == 1 && origins.From == "from the collection"
            && insertions.Drawn.All(a => a.Role == FactRoles.Insertion) && insertions.Drawn.Count == 3 && insertions.NotSaid == 0
            && alone.Drawn.Select(a => a.Name).SequenceEqual(new[] { "Teres minor" }) && alone.From == "yours" && alone.All.Count == plan.All.Count);
        AttachmentPlan deltoidAlone = FactAttachments.Of(pack, own, humerus, "s1", marks, alone: "Deltoid");
        AttachmentPlan noOrigins = FactAttachments.Of(pack, own, humerus, "s2", marks, AttachmentShow.Origins);
        Check($"attachments: with none of those shown drawn, the strip says why (\"{deltoidAlone.WhyNone}\"; \"{noOrigins.WhyNone}\")",
            deltoidAlone.Drawn.Count == 0 && deltoidAlone.WhyNone == "Deltoid is not drawn on this scan."
            && noOrigins.Drawn.Count == 0 && noOrigins.WhyNone.StartsWith("No origin is drawn on this scan"));
        Check("attachments: an unknown choice is read as Both", FactAttachments.Of(pack, own, humerus, "s1", marks, "sideways").Drawn.Count == plan.Drawn.Count);

        // ---- Another scan; the other side; paint gone.
        AttachmentPlan other = FactAttachments.Of(pack, own, right, "s2", marks);
        AttachmentOnBone brachialisThere = other.All.Single(a => a.Name == "Brachialis");
        Check($"attachments: left and right share them; one painted on another scan is listed only there (\"{brachialisThere.NotDrawn}\")",
            other.All.Count == plan.All.Count && !brachialisThere.Drawn && brachialisThere.NotDrawn == "it is painted on another scan."
            && other.All.Single(a => a.Name == "Infraspinatus").MarkIds.SequenceEqual(new[] { "a1", "a2" }));
        List<Annotation> unpainted = marks.Where(m => m.Id != "p1").Append(Mark("p1", "Brachialis area", AnnotationKind.Area)).ToList();
        AttachmentOnBone gone = FactAttachments.Of(pack, own, humerus, "s1", unpainted).All.Single(a => a.Name == "Brachialis");
        Check($"attachments: a painted area that is no longer paint on its scan leaves it listed only (\"{gone.NotDrawn}\")",
            !gone.Drawn && gone.NotDrawn == "the area painted for it is no longer on this scan.");
        AttachmentPlan unmarked = FactAttachments.Of(pack, Array.Empty<Fact>(), humerus, "s3", new List<Annotation> { Mark("x", "My own bump") });
        Check($"attachments: with none of their landmarks marked, the strip says so (\"{unmarked.WhyNone}\")",
            unmarked.Drawn.Count == 0 && unmarked.WhyNone.StartsWith("None of the humerus’s 6 attachments is drawn on this scan"));

        // ---- Facts' list (10d-2): the rows facing the view by role, the far side in words, those not drawn with why.
        Check($"attachments: Shown is every attachment drawn by the choice whichever muscle is alone, one's own saying the collection's once ({string.Join(", ", alone.Shown.Select(a => a.Name))})",
            plan.Shown.Count == plan.Drawn.Count && alone.Shown.Select(a => a.Name).SequenceEqual(plan.Shown.Select(a => a.Name)) && alone.Drawn.Count == 1
            && origins.Shown.Select(a => a.Name).SequenceEqual(new[] { "Brachialis" }) && plan.Shown.Count(a => a.Name == "Supraspinatus") == 1);
        AttachmentListing facingAll = FactAttachments.Listing(plan, _ => true);
        Check($"attachments: Facts' list, all facing: a heading for each role with its count seen from here, each a row, nothing on the far side ({string.Join("; ", facingAll.Groups.Select(g => g.Heading + ": " + string.Join(", ", g.Rows.Select(FactAttachments.RowWords))))})",
            facingAll.Groups.Select(g => g.Heading).SequenceEqual(new[] { "ORIGINS · 1 SEEN FROM HERE", "INSERTIONS · 3 SEEN FROM HERE", "ORIGIN OR INSERTION NOT SAID · 1 SEEN FROM HERE" })
            && facingAll.Groups[0].Rows.Single().Name == "Brachialis" && facingAll.Groups[1].Rows.Select(FactAttachments.RowWords).SequenceEqual(new[] { "Supraspinatus", "Infraspinatus", "Teres minor · yours" })
            && facingAll.AwayHeading == "" && facingAll.AwayWords == "" && facingAll.None == "");
        Check($"attachments: Facts' list says those not drawn on this scan, with why ({facingAll.ListedHeading}: {string.Join(" | ", facingAll.ListedLines)})",
            facingAll.ListedHeading == "NOT DRAWN ON THIS SCAN · 2" && facingAll.ListedLines.Count == 2
            && facingAll.ListedLines[0] == "Deltoid · insertion: its landmark, the deltoid tuberosity, is not marked on this scan." && facingAll.ListedLines[1].StartsWith("Teres major · insertion: it is listed only"));
        AttachmentListing front = FactAttachments.Listing(plan, a => a.Role != FactRoles.Insertion || a.Name == "Supraspinatus", AttachmentListing.Front);
        Check($"attachments: Facts' list with the view on the scan's front: those facing seen from the front, the rest seen from behind counted in words (\"{front.AwayHeading}\": \"{front.AwayWords}\")",
            front.Groups.Select(g => g.Heading).SequenceEqual(new[] { "ORIGINS · 1 SEEN FROM THE FRONT", "INSERTIONS · 1 SEEN FROM THE FRONT", "ORIGIN OR INSERTION NOT SAID · 1 SEEN FROM THE FRONT" })
            && front.AwayHeading == "SEEN FROM BEHIND · 2" && front.AwayWords == "Infraspinatus, teres minor (insertions)" && front.Away.Count == 2);
        AttachmentListing behind = FactAttachments.Listing(plan, a => a.Role == FactRoles.Insertion, AttachmentListing.Behind);
        AttachmentListing farSide = FactAttachments.Listing(plan, _ => false);
        Check($"attachments: from behind the words turn round, and with a scan not set up seen from here and on the far side (\"{behind.AwayHeading}\": \"{behind.AwayWords}\"; \"{farSide.AwayHeading}\")",
            behind.Groups.Single().Heading == "INSERTIONS · 3 SEEN FROM BEHIND" && behind.AwayHeading == "SEEN FROM THE FRONT · 2"
            && behind.AwayWords == "Brachialis (origin); coracohumeral ligament (origin or insertion not said)"
            && farSide.Groups.Count == 0 && farSide.AwayHeading == "ON THE FAR SIDE · 5" && farSide.None == "");
        AttachmentListing originsList = FactAttachments.Listing(origins, _ => true);
        Check($"attachments: with Origins chosen the list holds the origins alone, and those not drawn among them ({string.Join("; ", originsList.Groups.Select(g => g.Heading))}; \"{originsList.ListedHeading}\")",
            originsList.Groups.Select(g => g.Heading).SequenceEqual(new[] { "ORIGINS · 1 SEEN FROM HERE" }) && originsList.ListedHeading == "");
        AttachmentListing nothing = FactAttachments.Listing(noOrigins, _ => true), none = FactAttachments.Listing(empty, _ => true);
        Check($"attachments: with nothing to list, the list says why (\"{nothing.None}\"; \"{none.None}\")",
            nothing.Groups.Count == 0 && nothing.None.StartsWith("No origin is drawn on this scan") && none.None.StartsWith("The collection has no attachments for the humerus yet"));
        Check("attachments: the pack's own facts are untouched (only a copy in memory had any)", shipped.Facts.Count == shippedFacts);
    }
}
