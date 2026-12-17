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
/// Checks for Stage 10's second piece (10b; page S7 as answered, D-275):
/// the questions beyond names, asked from the facts, engine-free. The kinds
/// and the planner's Facts from; questions drawn from the facts on a scan
/// where the landmark is marked (what kind of bone it is with no scan when
/// there is none); several right answers, all to be named, typed one by
/// one, ticked or chosen, with what was missed and what does not belong
/// named; results kept by bone, landmark and kind; Climb; saved choices.
/// The collection has no facts: every fact here is written into a copy of
/// the pack in memory, never into the pack.
/// </summary>
public static class StudyFactsTests
{
    private static Fact Fact(string bone, string landmark, string kind, string what, string role = "", string drawn = FactDrawing.OnLandmark, bool own = false, bool ask = true) => new()
    {
        Id = $"{landmark}.{kind}.{StudyKeys.Word(what)}", Bone = bone, Landmark = landmark, Kind = kind, What = kind == FactKinds.Meets ? "" : what,
        Meets = kind == FactKinds.Meets ? what : "", Role = role, Source = own ? "" : "Test source", Drawn = landmark.Length > 0 ? drawn : FactDrawing.None, Own = own, Ask = ask,
    };

    private static StudyScan Scan(ContentPack pack, string bone, string id, params Annotation[] features) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        Features = features,
    };

    private static Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point, bool study = false) => new()
    {
        Id = id, Name = name, Kind = kind, Study = study,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
    };

    private static StudyOptions Only(params string[] kinds)
    {
        StudyOptions options = new() { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kinds.Contains(kind.Id);
        return options;
    }

    public static void Run(ContentPack shipped)
    {
        // ---- The kinds (S7-plan's Beyond names: eight, two of them not askable yet).
        List<StudyKind> beyond = StudyKinds.All.Where(k => k.BeyondNames).ToList();
        Check($"facts study: eight kinds beyond names after the others, off in a new session ({string.Join(", ", beyond.Select(k => k.Id))})",
            beyond.Select(k => k.Id).SequenceEqual(new[] { "attaches", "whose", "passes", "meets", "breaks", "kind_of_bone", "centre", "shows" })
            && beyond.All(k => !k.OnAtFirst && !k.OnTheBone) && StudyKinds.All.TakeWhile(k => !k.BeyondNames).Count() == 12
            && beyond.Where(k => k.NotYet).Select(k => k.Id).SequenceEqual(new[] { "centre", "shows" }));
        Check("facts study: the six asked from the facts can be answered from choices, every name, typed or on Climb, from choices at first; the two not yet askable say why",
            beyond.Where(k => !k.NotYet).All(k => k.Modes.SequenceEqual(new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb }) && k.Needs.HasFlag(KindNeeds.Facts))
            && StudyKinds.ById("centre")!.NeedsText == "A juvenile scan: none in the collection yet." && StudyKinds.ById("shows")!.NeedsText == "A recorded condition: none recorded yet.");
        StudyOptions fresh = new();
        Check("facts study: Facts from starts on Both", fresh.FactsFrom == FactsFrom.Both && beyond.All(k => !fresh.IsOn(k.Id)));

        // ---- Saved choices: Facts from and the new kinds kept; a session saved with Climb for all before the kinds came stays on Climb for all.
        StudyOptions saved = Only("attaches", "kind_of_bone");
        saved.FactsFrom = FactsFrom.Own;
        saved.Choice("attaches").Answer = AnswerMode.Typed;
        StudyOptions back = StudyOptions.FromText(saved.ToText());
        Check("facts study: Facts from and the kinds beyond names are saved with a session and read back",
            back.FactsFrom == FactsFrom.Own && back.IsOn("attaches") && back.IsOn("kind_of_bone") && !back.IsOn("whose") && back.Choice("attaches").Answer == AnswerMode.Typed
            && saved.ToText().Contains("\"factsFrom\": \"own\""));
        StudyOptions climbing = new();
        climbing.ClimbForAll = true;
        string oldText = climbing.ToText();
        foreach (StudyKind kind in beyond) oldText = oldText.Replace($"\"{kind.Id}\": {{", $"\"gone_{kind.Id}\": {{");
        StudyOptions old = StudyOptions.FromText(oldText);
        Check("facts study: a session saved with Climb for all before the kinds beyond names were added is still Climb for all",
            climbing.ClimbForAll && old.ClimbForAll && old.Choice("attaches").Answer == AnswerMode.Climb && StudyOptions.FromText(new StudyOptions().ToText()).Choice("attaches").Answer == AnswerMode.Choices);

        // ---- A copy of the pack with facts, in memory.
        ContentPack pack = shipped.WithOwnScans(shipped.Directory, Array.Empty<Specimen>());
        List<Fact> facts = new()
        {
            Fact("humerus", "humerus.greater_tubercle", FactKinds.Attaches, "Supraspinatus", FactRoles.Insertion),
            Fact("humerus", "humerus.greater_tubercle", FactKinds.Attaches, "Infraspinatus", FactRoles.Insertion),
            Fact("humerus", "humerus.greater_tubercle", FactKinds.Attaches, "Teres minor", FactRoles.Insertion),
            Fact("humerus", "humerus.deltoid_tuberosity", FactKinds.Attaches, "Deltoid", FactRoles.Insertion),
            Fact("humerus", "humerus.radial_groove", FactKinds.Passes, "Radial nerve"),
            Fact("humerus", "humerus.radial_groove", FactKinds.Passes, "Profunda brachii artery"),
            Fact("humerus", "humerus.groove_for_ulnar_nerve", FactKinds.Passes, "Ulnar nerve"),
            Fact("humerus", "humerus.surgical_neck", FactKinds.Breaks, "Axillary nerve"),
            Fact("humerus", "humerus.lateral_epicondyle", FactKinds.Breaks, "Radial nerve"),
            Fact("humerus", "humerus.head", FactKinds.Meets, "scapula"),
            Fact("humerus", "", FactKinds.KindOfBone, "Long bone"),
            Fact("femur", "", FactKinds.KindOfBone, "Long bone"),
            new Fact { Id = "humerus.greater_tubercle.felt.1", Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Felt, Text = "Felt below the acromion.", Source = "Test source" },
        };
        pack.Facts = facts;
        List<Fact> own = new()
        {
            Fact("humerus", "humerus.lesser_tubercle", FactKinds.Attaches, "Subscapularis", FactRoles.Insertion, own: true, ask: true),
            Fact("humerus", "humerus.medial_epicondyle", FactKinds.Attaches, "Pronator teres", FactRoles.Origin, own: true, ask: false),
        };
        StudyScan left = Scan(pack, "humerus_l", "humerus_test_l",
            Mark("f1", "Greater tubercle", AnnotationKind.Area), Mark("f2", "Radial groove", AnnotationKind.Line), Mark("f3", "Surgical neck"),
            Mark("f4", "Head", AnnotationKind.Area), Mark("f5", "Deltoid tuberosity"), Mark("f6", "Lesser tubercle"), Mark("f7", "Medial epicondyle"), Mark("f8", "Point 3"));
        StudyScan right = Scan(pack, "humerus_r", "humerus_test_r", Mark("g1", "greater tubercle"));
        List<StudyScan> scans = new() { left, right };
        StudyContext context = new() { OwnFacts = own };
        Random random = new(5);

        List<Question> all = StudyBuilder.Available(pack, scans, Only("attaches", "whose", "passes", "meets", "breaks", "kind_of_bone"), random, ownFacts: own);
        List<Question> attaches = all.Where(q => q.Kind == QuestionKind.AttachesHere && q.Landmark == "humerus.greater_tubercle").ToList();
        Question tubercle = attaches.First(q => q.SpecimenId == left.Specimen.Id);
        Check($"facts study: What attaches here? is asked on each scan where the landmark is marked (either side, any spelling), the mark lit ({attaches.Count}: {string.Join(", ", attaches.Select(q => q.SpecimenId))})",
            attaches.Count == 2 && tubercle.FeatureIds.SequenceEqual(new[] { "f1" }) && attaches.Single(q => q.SpecimenId == right.Specimen.Id).FeatureIds.SequenceEqual(new[] { "g1" }));
        Check($"facts study: its right answers are every muscle attaching there, in the facts' order, and it says how many ({tubercle.Prompt} {tubercle.Answer})",
            tubercle.RightNames.SequenceEqual(new[] { "Supraspinatus", "Infraspinatus", "Teres minor" }) && tubercle.RightIds.SequenceEqual(new[] { "supraspinatus", "infraspinatus", "teres_minor" })
            && tubercle.Prompt == "What attaches here? Name all three." && tubercle.FromFacts && tubercle.Answer == "Supraspinatus, Infraspinatus, Teres minor");
        Check($"facts study: kept by bone, landmark and kind, the same on either side ({tubercle.Key}); its results line names the landmark ({tubercle.Thing})",
            tubercle.Key == "fact:humerus:humerus.greater_tubercle:attaches" && attaches.All(q => q.Key == tubercle.Key) && tubercle.Thing == "Greater tubercle: what attaches"
            && StudyKeys.BoneOfKey(tubercle.Key) == "humerus" && StudyResults.SkillOf(tubercle.Key) == "what attaches");
        Check($"facts study: from choices, every right one among wrong ones of the same kind (the bone's other attachments first) ({string.Join(", ", tubercle.Choices)})",
            tubercle.Mode == AnswerMode.Choices && tubercle.Rights.Count == 3 && tubercle.Rights.Select(i => tubercle.Choices[i]).SequenceEqual(tubercle.RightNames)
            && tubercle.Correct == tubercle.Rights[0] && tubercle.Choices.Contains("Deltoid") && tubercle.Choices.Count >= 4 && tubercle.Choices.Distinct().Count() == tubercle.Choices.Count);
        Check("facts study: one question for each thing known, on one of the scans that can ask it",
            StudyBuilder.OnePerKey(all, null, new Random(1)).Count(q => q.Key == tubercle.Key) == 1);
        Check("facts study: a landmark marked on no scan in scope asks nothing (groove for the ulnar nerve)", !all.Any(q => q.Landmark == "humerus.groove_for_ulnar_nerve"));
        Question passes = all.Single(q => q.Kind == QuestionKind.PassesHere);
        Question breaks = all.Single(q => q.Kind == QuestionKind.AtRiskIfBreaks);
        Question meets = all.Single(q => q.Kind == QuestionKind.MeetsSurface);
        Check($"facts study: What passes here?, What is at risk if this breaks? and What meets this surface? ({passes.Prompt} / {breaks.Prompt} / {meets.Prompt} {meets.Answer})",
            passes.Prompt == "What passes here? Name both." && passes.RightNames.SequenceEqual(new[] { "Radial nerve", "Profunda brachii artery" }) && passes.FeatureIds.SequenceEqual(new[] { "f2" })
            && breaks.Prompt == "What is at risk if this breaks? Name it: there is one." && breaks.Answer == "Axillary nerve"
            && meets.RightIds.SequenceEqual(new[] { "scapula" }) && meets.Answer == "Scapula" && meets.NameList.Any(n => n.Id == "femur") && meets.Choices.Count == 4);
        List<Question> whose = all.Where(q => q.Kind == QuestionKind.WhoseAttachment).ToList();
        Check($"facts study: Whose attachment is this? only where one attachment has the area to itself (the deltoid tuberosity, your own subscapularis on the lesser tubercle; not the greater tubercle's three) ({string.Join(", ", whose.Select(q => q.Prompt + " " + q.Answer))})",
            whose.Count == 2 && whose[0].Prompt == "Whose insertion is this?" && whose[0].Answer == "Deltoid" && whose[0].Key == "fact:humerus:humerus.deltoid_tuberosity/deltoid:whose"
            && whose[1].Answer == "Subscapularis" && !whose.Any(q => q.Landmark == "humerus.greater_tubercle"));
        List<Question> kinds = all.Where(q => q.Kind == QuestionKind.KindOfBone).ToList();
        Question noScan = kinds.Single(q => q.SpecimenId.Length == 0);
        Check($"facts study: What kind of bone is it? on each scan of the bone, and with no scan for a bone that has none, named in the question ({noScan.Prompt}); the five kinds offered",
            kinds.Count(q => q.SpecimenId.Length > 0) == 2 && noScan.Prompt == "What kind of bone is the femur?" && noScan.BoneId == "femur"
            && kinds[0].Prompt == "What kind of bone is it?" && StudyFacts.BoneKinds.All(k => kinds[0].Choices.Contains(k)) && kinds[0].Choices.Count == 5 && kinds[0].Answer == "Long bone");
        Check("facts study: your own facts are asked when ticked Ask me about it, never when not; on Collection, never",
            all.Any(q => q.Landmark == "humerus.lesser_tubercle") && !all.Any(q => q.Landmark == "humerus.medial_epicondyle")
            && !StudyFacts.Questions(pack, scans, OnlyFrom(FactsFrom.Collection, "attaches"), own, random).Any(q => q.Landmark == "humerus.lesser_tubercle")
            && StudyFacts.Questions(pack, scans, OnlyFrom(FactsFrom.Own, "attaches"), own, random).All(q => q.Landmark == "humerus.lesser_tubercle"));
        Check("facts study: a fact of another kind asks none of these questions (felt through the skin)", !all.Any(q => q.FactIds.Contains("humerus.greater_tubercle.felt.1")));
        Check("facts study: an unnamed mark (\"Point 3\") never stands for a landmark", StudyFacts.CanPoint(Mark("x", "Greater tubercle")) && !StudyFacts.CanPoint(Mark("y", "Point 3")));

        // ---- Order on one bone: what kind of bone before which bone; the facts after the features are named.
        StudyOptions mixed = Only("bone", "feature", "attaches", "kind_of_bone");
        mixed.Length = 0;
        List<Question> session = StudyBuilder.Build(pack, new[] { Scan(pack, "humerus_l", "h", Mark("f1", "Greater tubercle", study: true)) }, mixed, new Random(3), context: context);
        List<QuestionKind> order = session.Select(q => q.Kind).ToList();
        Check($"facts study: on one bone, what kind of bone comes before which bone (the name gives it away), and the facts after the feature is named ({string.Join(", ", order)})",
            order.IndexOf(QuestionKind.KindOfBone) < order.IndexOf(QuestionKind.NameBone) && order.IndexOf(QuestionKind.NameFeature) < order.IndexOf(QuestionKind.AttachesHere));

        // ---- Judging several right answers (D-275, answer 4 and reading j).
        ListVerdict all3 = StudyFacts.JudgeTyped(tubercle, new[] { "teres minor", "Supraspinatus", "infraspinatus" }, Spelling.Close);
        Check($"facts study: typed, every one named in any order is right ({all3.Advice})", all3.Right && all3.Mark == AnswerMark.Right && all3.Advice == "Right: all three.");
        ListVerdict two = StudyFacts.JudgeTyped(tubercle, new[] { "Supraspinatus", "Infraspinatus" }, Spelling.Close);
        Check($"facts study: one missed is wrong, saying how many and which ({two.Advice})",
            !two.Right && two.Mark == AnswerMark.Wrong && two.Advice == "Not quite: 2 of 3. Missed: teres minor." && two.Missed.SequenceEqual(new[] { "Teres minor" }));
        ListVerdict extra = StudyFacts.JudgeTyped(tubercle, new[] { "Supraspinatus", "Infraspinatus", "Teres minor", "Deltoid" }, Spelling.Close);
        Check($"facts study: a name that does not belong is wrong too, saying which ({extra.Advice})",
            !extra.Right && extra.Advice == "Not quite: 3 of 3. Deltoid does not attach here." && extra.NotBelonging.SequenceEqual(new[] { "Deltoid" }));
        ListVerdict slip = StudyFacts.JudgeTyped(tubercle, new[] { "Supraspinatis", "Infraspinatus", "Teres minor" }, Spelling.Close);
        ListVerdict exact = StudyFacts.JudgeTyped(tubercle, new[] { "Supraspinatis", "Infraspinatus", "Teres minor" }, Spelling.Exact);
        Check($"facts study: a slip in one name is judged as for one name: right but close, the spelling pointed out ({slip.Advice}); under Exact, close and not right ({exact.Advice})",
            slip.Right && slip.Mark == AnswerMark.Close && slip.Advice.Contains("It is spelt “Supraspinatus”.") && !exact.Right && exact.Mark == AnswerMark.Close);
        ListVerdict twice = StudyFacts.JudgeTyped(tubercle, new[] { "Supraspinatus", "supraspinatus", "Infraspinatus", "Teres minor" }, Spelling.Close);
        ListVerdict none = StudyFacts.JudgeTyped(tubercle, Array.Empty<string>(), Spelling.Close);
        Check($"facts study: a name given twice counts once; nothing named is wrong ({none.Advice})", twice.Right && !none.Right && none.Advice == "Nothing named: there are three.");
        // The verdict as a session shows it (10e-1, S7-ask): its first sentence, then the rest; the right answers in a sentence.
        Check($"facts study: a verdict's first sentence and the rest, as a session shows them (\"{two.Head}\" / \"{two.Rest}\"; \"{all3.Head}\" / \"{all3.Rest}\")",
            two.Head == "Not quite: 2 of 3." && two.Rest == "Missed: teres minor." && all3.Head == "Right: all three." && all3.Rest == ""
            && extra.Rest == "Deltoid does not attach here." && slip.Head == "Right: all three." && slip.Rest == "It is spelt “Supraspinatus”." && none.Head == "Nothing named: there are three.");
        Check($"facts study: the right answers in a sentence ({StudyFacts.RightWords(tubercle)})", StudyFacts.RightWords(tubercle) == "supraspinatus, infraspinatus and teres minor");
        ListVerdict ticked = StudyFacts.JudgeTicked(tubercle, tubercle.Rights);
        ListVerdict tickedTwo = StudyFacts.JudgeTicked(tubercle, tubercle.Rights.Take(2));
        int wrongAt = Enumerable.Range(0, tubercle.Choices.Count).First(i => !tubercle.Rights.Contains(i));
        ListVerdict tickedExtra = StudyFacts.JudgeTicked(tubercle, tubercle.Rights.Append(wrongAt));
        Check($"facts study: from choices, right only when exactly the right ones are ticked ({tickedTwo.Advice} / {tickedExtra.Advice})",
            ticked.Right && !tickedTwo.Right && tickedTwo.Missed.Count == 1 && !tickedExtra.Right && tickedExtra.NotBelonging.SequenceEqual(new[] { tubercle.Choices[wrongAt] }));
        ListVerdict chosen = StudyFacts.JudgeChosen(tubercle, new[] { "teres_minor", "supraspinatus", "infraspinatus" });
        ListVerdict chosenWrong = StudyFacts.JudgeChosen(tubercle, new[] { "supraspinatus", "deltoid" });
        Check($"facts study: from every name, the same ({chosenWrong.Advice})", chosen.Right && !chosenWrong.Right && chosenWrong.Advice == "Not quite: 1 of 3. Missed: infraspinatus and teres minor. Deltoid does not attach here.");

        // ---- In a session: kept by landmark and kind, a miss asked again, the other ways of answering led to the list.
        StudyProgress progress = new();
        StudyOptions asked = Only("attaches");
        StudySession run = new(new[] { tubercle, breaks, passes, meets, noScan }, progress, "2026-12-10", options: asked);
        ListVerdict first = run.AnswerList(new[] { "Supraspinatus", "Infraspinatus" });
        StudyAnswer kept = run.LastAnswer!;
        Check($"facts study: a session's list answer is marked and kept under the landmark and kind, the miss asked again later ({kept.Advice})",
            !first.Right && !run.LastRight && kept.MissedNames.SequenceEqual(new[] { "Teres minor" }) && kept.Named.Count == 2 && progress.Items.ContainsKey(tubercle.Key)
            && progress.Items[tubercle.Key].Right == 0 && run.Questions.Count(q => q.Key == tubercle.Key) == 2 && run.Questions.Last(q => q.Key == tubercle.Key).Repeat);
        run.Next();
        bool viaChoice = run.AnswerChoice(breaks.Correct);
        run.Next();
        AnswerResult viaTyped = run.AnswerTyped("radial nerve", Array.Empty<NameEntry>());
        run.Next();
        bool viaName = run.AnswerName("scapula");
        run.Next();
        ListVerdict again = run.AnswerList(new[] { "Teres minor", "Infraspinatus", "Supraspinatus" });
        bool repeatNotCounted = again.Right && progress.Items[tubercle.Key].Asked == 1;
        run.Next();
        bool kindRight = run.AnswerChoice(noScan.Correct);
        Check($"facts study: answered from one choice, typed or from every name, a question with one right answer is right with it; one with two is not ({viaTyped.Verdict})",
            viaChoice && viaTyped.Verdict == AnswerVerdict.Wrong && viaName && repeatNotCounted && kindRight && progress.Items[noScan.Key].Right == 1 && noScan.Key == "fact:femur:bone:kind_of_bone");

        // ---- Climb: from four choices up; never two (it would hold no wrong one beside several right).
        StudyOptions climb = Only("attaches");
        climb.Choice("attaches").Answer = AnswerMode.Climb;
        Question climbs = StudyBuilder.Build(pack, scans, climb, new Random(2), context: context).First(q => q.Key == tubercle.Key);
        StudyProgress climbed = new();
        StudySession onClimb = new(new[] { climbs }, climbed, "2026-12-10", options: climb);
        onClimb.AnswerTicked(climbs.Rights);
        Check($"facts study: on Climb, a fact starts from four choices, every right one ticked; right goes up a rung ({StudyClimb.Note(climbs, null)})",
            climbs.Climbs && climbs.Rung == StudyClimb.FourChoices && climbs.RungFloor == StudyClimb.FourChoices && climbed.RungOf(climbs.Key, climbs.RungFloor) == StudyClimb.EveryName
            && StudyClimb.Note(climbs, null) == "Climbing: new on the ladder, so this fact starts from four.");

        // ---- Nothing wrong to offer: no question from choices; typed, there is.
        ContentPack lone = shipped.WithOwnScans(shipped.Directory, Array.Empty<Specimen>());
        lone.Facts = new List<Fact> { Fact("humerus", "humerus.surgical_neck", FactKinds.Breaks, "Axillary nerve") };
        StudyOptions typedBreaks = Only("breaks");
        typedBreaks.Choice("breaks").Answer = AnswerMode.Typed;
        Check("facts study: with no wrong name of its kind to offer, there is nothing to ask from choices; typed, there is",
            StudyFacts.Questions(lone, scans, Only("breaks"), null, random).Count == 0 && StudyFacts.Questions(lone, scans, typedBreaks, null, random).Count == 1);

        // ---- The planner's count, and why a kind asks nothing.
        StudyCount count = StudyPlanner.Count(pack, scans, Only("attaches", "kind_of_bone"), context: context);
        KindCount attachesCount = count.Kinds.Single(k => k.Kind.Id == "attaches"), whoseCount = count.Kinds.Single(k => k.Kind.Id == "whose"), centre = count.Kinds.Single(k => k.Kind.Id == "centre");
        Check($"facts study: the planner counts the kinds beyond names, one for each thing known ({count.ByKind}); the two not yet askable say why ({centre.Why})",
            attachesCount.Count == 3 && whoseCount.Count == 2 && count.Kinds.Single(k => k.Kind.Id == "kind_of_bone").Count == 2 && centre.Count == 0 && centre.Why == "A juvenile scan: none in the collection yet."
            && count.ByKind == "3 what attaches · 2 kind of bone" && count.Questions == 5 && count.Scans is >= 1 and <= 2);
        StudyCount empty = StudyPlanner.Count(shipped, scans, Only("attaches"));
        Check($"facts study: with the collection's facts not yet written, each kind says so ({empty.Kinds.Single(k => k.Kind.Id == "attaches").Why})",
            empty.Questions == 0 && empty.Kinds.Single(k => k.Kind.Id == "attaches").Why == "No such facts yet, in the collection or among your own ticked Ask me about it."
            && StudyPlanner.Count(shipped, scans, OnlyFrom(FactsFrom.Collection, "attaches")).Kinds.Single(k => k.Kind.Id == "attaches").Why == "The collection has no such facts yet: the team writes them in author mode.");
        Check("facts study: from choices with nothing wrong to offer, the planner says to answer typed",
            StudyPlanner.Count(lone, scans, Only("breaks")).Kinds.Single(k => k.Kind.Id == "breaks").Why.StartsWith("Only the right names to choose from"));
        Check("facts study: the shipped collection, with no facts, asks nothing beyond names whatever is ticked",
            StudyBuilder.Available(shipped, scans, Only(beyond.Select(k => k.Id).ToArray()), random).Count == 0);

        // ---- Where a question's facts came from, under its answer (10e-1, S7-ask).
        Question subscapularis = all.First(q => q.Kind == QuestionKind.WhoseAttachment && q.Answer == "Subscapularis");
        Question fromTwo = new() { Kind = QuestionKind.AttachesHere, FactIds = new List<string> { facts[3].Id, own[0].Id }, RightIds = new List<string> { "deltoid" } };
        string fromCollection = StudyFacts.AnsweredFrom(pack, own, tubercle), fromOwn = StudyFacts.AnsweredFrom(pack, own, subscapularis), fromBoth = StudyFacts.AnsweredFrom(pack, own, fromTwo);
        Check($"facts study: under an answer, where its facts came from: the collection's with their sources, your own, or both (\"{fromCollection}\" / \"{fromOwn}\" / \"{fromBoth}\")",
            fromCollection == "From the collection's facts, written by the team: Test source · not yet checked by an anatomist." && fromOwn == "From your own facts."
            && fromBoth == "From the collection's facts and your own. The collection's, written by the team: Test source · not yet checked by an anatomist."
            && StudyFacts.AnsweredFrom(pack, own, new Question { Kind = QuestionKind.NameFeature }) == "");

        // ---- The ready-made session "Beyond names" (10e-2; S7-plan's note): the kinds beyond names alone, greyed while it would ask nothing.
        SavedSession? readyBeyond = StudySessionsFile.ReadyMadeIn(shipped.Directory, out string readyProblem).FirstOrDefault(s => s.Id == "beyond_names");
        StudyOptions beyondOnly = readyBeyond?.Options.Copy() ?? new StudyOptions();
        Check("facts study: the collection's ready-made \"Beyond names\" asks the six askable kinds beyond names and nothing else, each from choices, from the collection's facts and one's own, 12 questions",
            readyProblem == "" && readyBeyond is { Name: "Beyond names", ReadyMade: true } && StudyFacts.OnlyBeyondNames(beyondOnly)
            && beyond.All(k => beyondOnly.IsOn(k.Id) == !k.NotYet && (k.NotYet || beyondOnly.Choice(k.Id).Answer == AnswerMode.Choices))
            && beyondOnly.FactsFrom == FactsFrom.Both && beyondOnly.Length == 12 && !StudyFacts.OnlyBeyondNames(new StudyOptions()) && !StudyFacts.OnlyBeyondNames(Only()));
        StudyOptions upperOwn = beyondOnly.Copy();
        upperOwn.Regions = new List<string> { "upper_limb" };
        upperOwn.FactsFrom = FactsFrom.Own;
        Check($"facts study: a session of the kinds beyond names alone is described so (\"{StudyPlanner.Describe(shipped, beyondOnly)}\"; \"{StudyPlanner.Describe(shipped, upperOwn)}\")",
            StudyPlanner.Describe(shipped, beyondOnly) == "beyond names · 12 questions · answers after each"
            && StudyPlanner.Describe(shipped, upperOwn) == "beyond names: upper limb · my own facts · 12 questions · answers after each"
            && StudyPlanner.Describe(shipped, Only("bone", "attaches")) == "everything · all · answers after each");
        List<Fact> ownAsked = new() { Fact("humerus", "humerus.lesser_tubercle", FactKinds.Attaches, "Subscapularis", FactRoles.Insertion, own: true, ask: true) };
        List<Fact> ownNotAsked = new() { Fact("humerus", "humerus.lesser_tubercle", FactKinds.Attaches, "Subscapularis", FactRoles.Insertion, own: true, ask: false) };
        StudyOptions collectionOnly = beyondOnly.Copy();
        collectionOnly.FactsFrom = FactsFrom.Collection;
        StudyOptions passesOnly = OnlyFrom(FactsFrom.Both, "passes");
        string noneAtAll = StudyFacts.NothingToAsk(shipped, beyondOnly, null);
        Check($"facts study: \"Beyond names\" would ask nothing while there are no facts of its kinds, saying why (\"{noneAtAll}\"); one's own ticked Ask me about it, or the collection's, are enough",
            noneAtAll == "the collection has no facts of the kinds it asks yet (the team writes them in author mode), and none of your own is ticked “Ask me about it”."
            && StudyFacts.NothingToAsk(shipped, beyondOnly, ownNotAsked) == noneAtAll && StudyFacts.NothingToAsk(shipped, beyondOnly, ownAsked) == ""
            && StudyFacts.NothingToAsk(pack, beyondOnly, null) == "" && StudyFacts.NothingToAsk(shipped, collectionOnly, ownAsked).StartsWith("the collection has no facts")
            && StudyFacts.NothingToAsk(pack, upperOwn, null) == "none of your own facts of the kinds it asks is ticked “Ask me about it”."
            && StudyFacts.NothingToAsk(shipped, passesOnly, ownAsked).Length > 0 && StudyFacts.NothingToAsk(shipped, Only("bone", "attaches"), null) == "");

        // ---- ASKED IN THIS SESSION (S7-ask): each kind asked so far, in the order first asked, with how it was answered.
        Question Asked(QuestionKind kind, AnswerMode mode, int choices = 4) => new() { Kind = kind, Mode = mode, Choices = Enumerable.Range(0, mode == AnswerMode.Choices ? choices : 0).Select(i => "c" + i).ToList() };
        List<Question> soFar = new()
        {
            Asked(QuestionKind.AttachesHere, AnswerMode.Typed), Asked(QuestionKind.PassesHere, AnswerMode.Choices), Asked(QuestionKind.AttachesHere, AnswerMode.Typed),
            Asked(QuestionKind.KindOfBone, AnswerMode.Choices, 5), Asked(QuestionKind.AtRiskIfBreaks, AnswerMode.Choices), Asked(QuestionKind.AtRiskIfBreaks, AnswerMode.EveryName),
        };
        List<(string Kind, string How)> listed = StudyFacts.AskedSoFar(soFar);
        Check($"facts study: ASKED IN THIS SESSION lists each kind asked so far once, in the order first asked, with how it was answered ({string.Join("; ", listed.Select(l => l.Kind + " · " + l.How))})",
            listed.SequenceEqual(new[] { ("What attaches here?", "typed"), ("What passes here?", "4 choices"), ("What kind of bone is it?", "5 choices"), ("What is at risk if this breaks?", "4 choices, every name") })
            && StudyFacts.AskedSoFar(Array.Empty<Question>()).Count == 0 && StudyFacts.AsksFromFacts(soFar) && !StudyFacts.AsksFromFacts(new[] { Asked(QuestionKind.NameBone, AnswerMode.Choices) })
            && StudyFacts.HowAnswered(Asked(QuestionKind.FindFeature, AnswerMode.OnBone)) == "on the bone" && StudyFacts.HowAnswered(Asked(QuestionKind.NameBone, AnswerMode.Choices, 2)) == "2 choices");
    }

    private static StudyOptions OnlyFrom(FactsFrom from, params string[] kinds)
    {
        StudyOptions options = Only(kinds);
        options.FactsFrom = from;
        return options;
    }
}
