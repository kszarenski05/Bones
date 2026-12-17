// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for Stage 10's piece 10c-3 (S7-facts): Test me on this landmark
/// (its choices, the marks that stand for the landmark, whether it has
/// something to ask, and which of a session's questions it keeps, in which
/// order), the mark an answered question was about, and a landmark's facts
/// in brief, as Learn this bone and a session's answer show them. Every fact
/// is written into a copy of the pack in memory, never into the pack.
/// </summary>
public static class LandmarkTestTests
{
    private static Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point, bool study = true) => new()
    {
        Id = id, Name = name, Kind = kind, Study = study,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Distance ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
    };

    public static void Run(ContentPack shipped)
    {
        Bone? humerus = shipped.BoneById("humerus_l");
        Check("landmark test: the pack has the left humerus to test on", humerus != null);
        if (humerus == null) return;

        // ---- Its choices.
        StudyOptions options = LandmarkTest.Options();
        List<string> on = StudyKinds.All.Where(k => options.IsOn(k.Id)).Select(k => k.Id).ToList();
        Check($"landmark test: Test me on this landmark names it and finds it, and asks of it the questions beyond names that are asked of a landmark, nothing else ({string.Join(", ", on)})",
            on.SequenceEqual(new[] { "feature", "find", "attaches", "whose", "passes", "meets", "breaks" }));
        Check("landmark test: every kind that can climb is on Climb, every question asked once, marked as it goes and counted, facts from both",
            options.ClimbForAll && options.Choice(StudyKinds.Feature).Answer == AnswerMode.Climb && options.Choice(StudyKinds.Attaches).Answer == AnswerMode.Climb
            && options.Length == 0 && !options.AnswersAtEnd && options.CountResults && options.AskMissedAgain && options.FactsFrom == FactsFrom.Both && !options.Review);

        // ---- The marks that stand for the landmark; whether it has something to ask.
        List<Annotation> marks = new()
        {
            Mark("a1", "Greater Tubercle", AnnotationKind.Area), Mark("a2", "Lesser tubercle"), Mark("a3", "greater tubercle", study: false),
            Mark("d1", "Greater tubercle", AnnotationKind.Distance), Mark("a4", "My own bump"),
        };
        List<Annotation> its = LandmarkTest.Marks(shipped, humerus, marks, "humerus.greater_tubercle");
        Check($"landmark test: the marks of the landmark are those named as it, by any spelling of its name, and never a measurement ({string.Join(", ", its.Select(m => m.Id))})",
            its.Select(m => m.Id).SequenceEqual(new[] { "a1", "a3" }) && LandmarkTest.Marks(shipped, humerus, marks, "").Count == 0);
        Check("landmark test: it has something to ask when one of its marks may be asked about in sessions; not when none may",
            LandmarkTest.CanTest(its) && !LandmarkTest.CanTest(its.Where(m => m.Id == "a3")) && !LandmarkTest.CanTest(Array.Empty<Annotation>()));
        string tip = LandmarkTest.Tip("Greater tubercle", true), notTip = LandmarkTest.Tip("Greater tubercle", false);
        Check($"landmark test: its tip says what it starts, or why it cannot (\"{tip}\")",
            tip.StartsWith("A session on the greater tubercle, on this scan: its name, by Climb") && notTip.StartsWith("This mark is not asked about in study sessions")
            && LandmarkTest.ButtonText == "Test me on this landmark");

        // ---- Which questions it keeps, from a session made with its choices on a scan of the humerus, with facts in a copy of the pack.
        ContentPack pack = shipped.WithOwnScans(shipped.Directory, Array.Empty<Specimen>());
        FactsFile made = new();
        foreach (Fact fact in new[]
        {
            new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Attaches, What = "Supraspinatus", Role = FactRoles.Insertion, Source = "Test source" },
            new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Attaches, What = "Infraspinatus", Role = FactRoles.Insertion, Source = "Test source" },
            new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Breaks, What = "Rotator cuff", Source = "Test source" },
            new Fact { Bone = "humerus", Landmark = "humerus.lesser_tubercle", Kind = FactKinds.Attaches, What = "Subscapularis", Role = FactRoles.Insertion, Source = "Test source" },
            new Fact { Bone = "humerus", Kind = FactKinds.KindOfBone, What = "Long bone", Source = "Test source" },
        }) made.Add(fact);
        pack.Facts = made.Facts.ToList();
        StudyScan scan = new()
        {
            Specimen = new Specimen { Id = "humerus_test_l", Bone = "humerus_l" }, Bone = pack.BoneById("humerus_l")!,
            Features = new[] { Mark("f1", "Greater tubercle", AnnotationKind.Area), Mark("f2", "Lesser tubercle", AnnotationKind.Area), Mark("f3", "Deltoid tuberosity") },
        };
        List<Question> session = StudyBuilder.Build(pack, new[] { scan }, LandmarkTest.Options(), new Random(4), context: new StudyContext());
        List<Question> kept = LandmarkTest.Keep(session, "humerus.greater_tubercle", new[] { "f1" });
        List<QuestionKind> kinds = kept.Select(q => q.Kind).ToList();
        Check($"landmark test: of a session on the scan it keeps the landmark's questions only: its name first, then finding it, then what attaches there and what is at risk if it breaks ({string.Join(", ", kinds)}; of {session.Count})",
            kinds.SequenceEqual(new[] { QuestionKind.NameFeature, QuestionKind.FindFeature, QuestionKind.AttachesHere, QuestionKind.AtRiskIfBreaks })
            && kept.All(q => q.FeatureIds.Contains("f1") || q.Landmark == "humerus.greater_tubercle")
            && session.Any(q => q.FeatureIds.Contains("f2")) && kept.All(q => !q.FeatureIds.Contains("f2") && q.Landmark != "humerus.lesser_tubercle")
            && kept[0].Climbs && kept[2].RightNames.Count == 2);
        // With the questions beyond names left out (as a session on screen does until 10e), its name and finding it.
        StudyOptions namesOnly = LandmarkTest.Options();
        foreach (StudyKind kind in StudyKinds.All.Where(k => k.BeyondNames)) namesOnly.Choice(kind.Id).On = false;
        List<Question> names = LandmarkTest.Keep(StudyBuilder.Build(pack, new[] { scan }, namesOnly, new Random(4), context: new StudyContext()), "humerus.greater_tubercle", new[] { "f1" });
        Check($"landmark test: with the questions beyond names left out, it names the landmark and finds it ({string.Join(", ", names.Select(q => q.Kind))})",
            names.Select(q => q.Kind).SequenceEqual(new[] { QuestionKind.NameFeature, QuestionKind.FindFeature }));

        // ---- The mark an answered question was about.
        Question named = new() { Kind = QuestionKind.NameFeature, FeatureIds = new[] { "f1" } };
        Question found = new() { Kind = QuestionKind.FindFeature, FeatureIds = new[] { "f1", "f9" } };
        Question bone = new() { Kind = QuestionKind.NameBone };
        Question fromFacts = kept.FirstOrDefault(q => q.FromFacts) ?? new Question();
        Question secondPart = new() { Kind = QuestionKind.NameFeature, FeatureIds = new[] { "f1" }, StationPart = 2 };
        Check("landmark test: a question named, found, traced or painted was about its mark; a bone's question, one asked from the facts (they are its note) and a paper's second part show no landmark's facts after",
            LandmarkTest.AnsweredMark(named) == "f1" && LandmarkTest.AnsweredMark(found) == "f1" && LandmarkTest.AnsweredMark(bone) == ""
            && fromFacts.FromFacts && LandmarkTest.AnsweredMark(fromFacts) == "" && LandmarkTest.AnsweredMark(secondPart) == "");

        // ---- A landmark's facts in brief (Learn this bone's steps; after an answer).
        Annotation tubercle = scan.Features[0], deltoid = scan.Features[2], bump = Mark("b1", "My own bump");
        Fact mine = new() { Bone = "humerus", Landmark = "humerus.deltoid_tuberosity", Kind = FactKinds.Note, Text = "Mine: halfway down.", Own = true, Ask = true };
        FactSheet? brief = FactSheets.WithMark(pack, Array.Empty<Fact>(), humerus, "humerus_test_l", tubercle);
        FactSheet? yours = FactSheets.WithMark(pack, new[] { mine }, humerus, "humerus_test_l", deltoid);
        Check($"landmark test: in brief, a landmark with facts shows its sheet: the collection's by kind ({string.Join(", ", brief?.Collection.Select(g => g.Heading) ?? Enumerable.Empty<string>())}); one with only one's own, those",
            brief is { ForMark: true, Title: "Greater tubercle" } && brief.Collection.Select(g => g.Heading).SequenceEqual(new[] { "ATTACHES HERE", "IF IT BREAKS" }) && brief.Yours.Count == 0
            && yours is { Title: "Deltoid tuberosity" } && yours.CollectionFacts.Count == 0 && yours.Yours.Count == 1);
        Check("landmark test: in brief, nothing for a landmark with no facts, a mark that is no landmark (never the bone's facts in its place), or no mark",
            FactSheets.WithMark(pack, Array.Empty<Fact>(), humerus, "humerus_test_l", deltoid) == null
            && FactSheets.WithMark(pack, Array.Empty<Fact>(), humerus, "humerus_test_l", bump) == null
            && FactSheets.WithMark(pack, Array.Empty<Fact>(), humerus, "humerus_test_l", null) == null
            && FactSheets.WithMark(shipped, Array.Empty<Fact>(), humerus, "humerus_test_l", tubercle) == null);
    }
}
