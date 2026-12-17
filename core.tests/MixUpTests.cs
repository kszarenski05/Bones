// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// My mix-ups (Stage 9, page S6, L-16): a wrong bone named in one of the
/// three bone questions is counted as a mix-up with the results, by the
/// bones' stems; not in practice, nor for a feature, a side or a skip; the
/// list most often first; the line under a verdict; the pairs back to back
/// for the ready-made session; kept and read again; forgotten with the
/// results; and the collection's six study sets easily confused.
/// </summary>
public static class MixUpTests
{
    private static StudyScan Scan(ContentPack pack, string bone, string id) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        SideBasis = SideBasis.StatedBySource,
    };

    private static StudyOptions Bones(AnswerMode mode)
    {
        StudyOptions options = new() { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kind.Id == StudyKinds.Bone;
        options.Choice(StudyKinds.Bone).Answer = mode;
        return options;
    }

    public static void Run(ContentPack pack)
    {
        StudyScan hip = Scan(pack, "hip_bone_r", "hip1"), humerus = Scan(pack, "humerus_l", "hum1"), femur = Scan(pack, "femur_r", "fem1");
        List<NameEntry> names = StudyNames.Bones(pack, NameForms.Either);
        const string day = "2026-12-09";

        // ---- Counted as answers are given.
        StudyOptions every = Bones(AnswerMode.EveryName);
        Question onHip = StudyBuilder.Available(pack, new[] { hip }, every, new Random(1)).Single();
        StudyProgress progress = new();
        StudySession session = new(new[] { onHip }, progress, day, options: every) { BoneNames = names };
        session.AnswerName("humerus", names);
        Check("mix-ups: the humerus chosen from every name for the hip bone is a mix-up, by the bones' stems, with the day",
            session.LastAnswer!.BoneNamed == "humerus" && session.LastAnswer.IsMixUp && session.LastAnswer.MixUpBefore == 0
            && progress.MixUps.Count == 1 && progress.MixUps[0] is { Chose: "humerus", For: "hip_bone", Times: 1, First: day, Last: day });

        session = new StudySession(new[] { onHip }, progress, "2026-12-10", options: every) { BoneNames = names };
        session.AnswerName("humerus", names);
        Check("mix-ups: made again, it is counted again and the answer knows it was made once before",
            progress.MixUps.Single().Times == 2 && progress.MixUps[0].Last == "2026-12-10" && session.LastAnswer!.MixUpBefore == 1
            && StudyMixUps.MadeBefore(pack, "humerus", "hip_bone", session.LastAnswer.MixUpBefore) == "A mix-up you have made once before: humerus for hip bone.");

        StudyOptions choices = Bones(AnswerMode.Choices);
        Question fromFour = StudyBuilder.Available(pack, new[] { hip }, choices, new Random(3)).Single();
        int wrong = Enumerable.Range(0, fromFour.Choices.Count).First(i => i != fromFour.Correct);
        string wrongStem = StudyMixUps.BoneNamed("", fromFour.Choices[wrong], names);
        progress = new StudyProgress();
        session = new StudySession(new[] { fromFour }, progress, day, options: choices) { BoneNames = names };
        session.AnswerChoice(wrong);
        Check($"mix-ups: a wrong one of four choices is told as a bone by its name ({fromFour.Choices[wrong]} → {wrongStem})",
            wrongStem.Length > 0 && progress.MixUps.Single().Chose == wrongStem && progress.MixUps[0].For == "hip_bone");
        progress = new StudyProgress();
        session = new StudySession(new[] { fromFour }, progress, day, options: choices);
        session.AnswerChoice(wrong);
        Check("mix-ups: without the bones' names a choice cannot be told as a bone, and nothing is counted", progress.MixUps.Count == 0 && !session.LastAnswer!.IsMixUp);

        StudyOptions typed = Bones(AnswerMode.Typed);
        Question typedQ = StudyBuilder.Available(pack, new[] { hip }, typed, new Random(1)).Single();
        progress = new StudyProgress();
        session = new StudySession(new[] { typedQ }, progress, day, options: typed) { BoneNames = names };
        session.AnswerTyped("femur", names);
        Check("mix-ups: a typed answer naming another bone is a mix-up (the femur for the hip bone)", progress.MixUps.Single() is { Chose: "femur", For: "hip_bone" });
        progress = new StudyProgress();
        session = new StudySession(new[] { typedQ }, progress, day, options: typed) { BoneNames = names };
        session.AnswerTyped("blorp", names);
        Check("mix-ups: typed words that name no bone are no mix-up", progress.MixUps.Count == 0 && !session.LastAnswer!.IsMixUp && !session.LastRight);

        progress = new StudyProgress();
        session = new StudySession(new[] { onHip }, progress, day, options: every) { BoneNames = names };
        session.GiveUp();
        Check("mix-ups: I don't know is no mix-up", progress.MixUps.Count == 0);
        session = new StudySession(new[] { onHip }, progress, day, options: every) { BoneNames = names };
        session.AnswerName("hip_bone", names);
        Check("mix-ups: the right bone is no mix-up", progress.MixUps.Count == 0 && session.LastRight);

        StudyOptions practice = Bones(AnswerMode.EveryName);
        practice.CountResults = false;
        progress = new StudyProgress();
        session = new StudySession(new[] { onHip }, progress, day, options: practice) { BoneNames = names };
        session.AnswerName("humerus", names);
        Check("mix-ups: practice keeps none, though the answer still names the bone chosen (for Compare)",
            progress.MixUps.Count == 0 && session.LastAnswer!.BoneNamed == "humerus");

        StudyOptions parts = Bones(AnswerMode.EveryName);
        parts.Choice(StudyKinds.Bone).On = false;
        foreach (StudyKind kind in StudyKinds.All.Where(k => k.Kind is QuestionKind.PartOfBone or QuestionKind.SectionOfBone or QuestionKind.SideOfBone))
        {
            parts.Choice(kind.Id).On = true;
            parts.Choice(kind.Id).Answer = kind.Modes.Contains(AnswerMode.EveryName) ? AnswerMode.EveryName : kind.Modes[0];
        }
        List<Question> threeMore = StudyBuilder.Available(pack, new[] { hip }, parts, new Random(1));
        progress = new StudyProgress();
        foreach (Question q in threeMore)
        {
            session = new StudySession(new[] { q }, progress, day, options: parts) { BoneNames = names };
            if (q.Kind == QuestionKind.SideOfBone) session.AnswerChoice(q.Correct == 0 ? 1 : 0);
            else session.AnswerName("femur", names);
        }
        Check($"mix-ups: a wrong bone for a part or a section counts too ({threeMore.Count} questions); a wrong side does not",
            threeMore.Any(q => q.Kind == QuestionKind.SideOfBone) && threeMore.Count(q => q.Kind is QuestionKind.PartOfBone or QuestionKind.SectionOfBone) == 2
            && progress.MixUps.Single() is { Chose: "femur", For: "hip_bone", Times: 2 });

        // A miss asked again comes back without counting again.
        StudyOptions again = Bones(AnswerMode.EveryName);
        again.AskMissedAgain = true;
        progress = new StudyProgress();
        session = new StudySession(new[] { onHip, StudyBuilder.Available(pack, new[] { humerus }, again, new Random(1)).Single() }, progress, day, options: again) { BoneNames = names };
        session.AnswerName("femur", names);
        session.Next();
        session.AnswerName("humerus", names);
        session.Next();
        session.AnswerName("femur", names);
        Check("mix-ups: a missed question asked again is not counted again", session.LastAnswer!.Repeat && progress.MixUps.Single().Times == 1 && session.LastAnswer.MixUpBefore == 1);

        // ---- The list, the words.
        progress = new StudyProgress();
        progress.MixUpMade("humerus", "femur", "2026-12-07");
        progress.MixUpMade("humerus", "femur", "2026-12-08");
        progress.MixUpMade("humerus", "femur", "2026-12-08");
        progress.MixUpMade("capitate", "hamate", "2026-12-09");
        progress.MixUpMade("capitate", "hamate", "2026-12-09");
        progress.MixUpMade("tooth_16", "tooth_46", "2026-12-06");
        progress.MixUpMade("tooth_16", "tooth_46", "2026-12-06");
        progress.MixUpMade("scapula", "hip_bone", "2026-12-09");
        progress.MixUpMade("femur", "humerus", "2026-12-09");
        Check("mix-ups: a bone named for itself is never a mix-up", progress.MixUpMade("femur", "femur", day) == 0 && progress.MixUps.Count == 5);
        List<MixUpRow> rows = StudyMixUps.Rows(pack, progress);
        Check("mix-ups: listed most often first, then the latest: humerus for femur 3, capitate for hamate 2 (today), the molars 2, then the ones made once",
            rows.Select(r => $"{r.Chose}>{r.For}:{r.Times}").SequenceEqual(new[] { "humerus>femur:3", "capitate>hamate:2", "tooth_16>tooth_46:2", "femur>humerus:1", "scapula>hip_bone:1" })
            && rows[0].ChoseName == "Humerus" && rows[0].ForName == "Femur");
        Check("mix-ups: Most often mixed up says the first in a line: humerus for femur", StudyMixUps.MostOften(pack, progress) == "humerus for femur"
            && StudyMixUps.MostOften(pack, new StudyProgress()) == "");
        Check("mix-ups: a pair is one whichever way it was made: 4 pairs of 5 mix-ups",
            StudyMixUps.Pairs(progress).Count == 4 && StudyMixUps.PairsInWords(4) == "4 pairs" && StudyMixUps.PairsInWords(1) == "1 pair" && StudyMixUps.PairsInWords(0) == "none yet");
        Check("mix-ups: times in words", StudyMixUps.TimesInWords(1) == "once" && StudyMixUps.TimesInWords(2) == "twice" && StudyMixUps.TimesInWords(5) == "5 times"
            && StudyMixUps.MadeBefore(pack, "capitate", "hamate", 2) == "A mix-up you have made twice before: capitate for hamate." && StudyMixUps.MadeBefore(pack, "capitate", "hamate", 0) == "");

        // ---- The ready-made session: each pair back to back.
        progress = new StudyProgress();
        progress.MixUpMade("humerus", "femur", "2026-12-08");
        progress.MixUpMade("humerus", "femur", "2026-12-08");
        progress.MixUpMade("scapula", "hip_bone", "2026-12-09");
        StudyOptions mixUps = new() { Length = 20, Order = SessionOrder.MixUps };
        List<StudyScan> scans = new() { hip, humerus, femur, Scan(pack, "zygomatic_l", "zyg1") };
        List<Question> asked = StudyBuilder.Build(pack, scans, mixUps, new Random(1), progress);
        Check($"mix-ups: the ready-made session asks which bone, each pair back to back, most often first; a bone with no scan (the scapula) left out ({string.Join(", ", asked.Select(q => q.BoneId))})",
            asked.All(q => q.Kind == QuestionKind.NameBone) && asked.Select(q => q.BoneId).SequenceEqual(new[] { "femur_r", "humerus_l", "hip_bone_r" }));
        Check("mix-ups: the pairs it can ask now: those with a bone among the scans", StudyMixUps.PairsToAsk(pack, progress, scans) == 2
            && StudyMixUps.PairsToAsk(pack, progress, new[] { Scan(pack, "zygomatic_l", "z") }) == 0);
        Check("mix-ups: with none made, it asks nothing", StudyBuilder.Build(pack, scans, mixUps, new Random(1), new StudyProgress()).Count == 0);
        Check("mix-ups: its line says what it asks", StudyPlanner.Describe(pack, mixUps).StartsWith("the bones I take for each other, back to back"));
        StudyOptions onStem = new() { Length = 10 };
        onStem.Regions.Add("hip_bone");
        Check($"plan: a session on a bone by its stem (both its sides) names the bone in its line, not its stem ({StudyPlanner.Describe(pack, onStem)})",
            StudyPlanner.Describe(pack, onStem).StartsWith("hip bone · "));

        // ---- Kept, read again and forgotten.
        string folder = Path.Combine(Path.GetTempPath(), "bones-mixups-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(folder, "study-results.json");
            progress.Save(path);
            StudyProgress back = StudyProgress.Load(path, out string problem);
            Check("mix-ups: kept with the results and read again", problem.Length == 0 && back.MixUps.Count == 2 && back.MixUps[0] is { Chose: "humerus", For: "femur", Times: 2 }
                && File.ReadAllText(path).Contains("\"mixUps\""));
            File.WriteAllText(path, "{\"schema\": 2, \"items\": {}}");
            Check("mix-ups: results kept before mix-ups read with none", StudyProgress.Load(path, out _).MixUps.Count == 0);
            File.WriteAllText(path, "{\"schema\": 2, \"items\": {}, \"mixUps\": [null, {\"chose\": \"\", \"for\": \"femur\", \"times\": 1}, {\"chose\": \"femur\", \"for\": \"humerus\", \"times\": 2}]}");
            Check("mix-ups: a damaged line is dropped as they are read", StudyProgress.Load(path, out _).MixUps.Single().Chose == "femur");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        // ---- The collection's study sets easily confused.
        Dictionary<string, int> sets = pack.ChildGroups("sets").Where(g => g.Confusable).ToDictionary(g => pack.GroupName(g.Id), g => pack.BonesInGroup(g.Id).Count);
        Check($"mix-ups: the collection names six study sets easily confused ({string.Join(", ", sets.Select(s => $"{s.Key} {s.Value}"))})",
            sets.Count == 6 && sets["Carpals"] == 16 && sets["Cuneiforms"] == 6 && sets["Metacarpals and metatarsals"] == 20
            && sets["Cervical, thoracic and lumbar vertebrae"] == 24 && sets["Ribs"] == 24 && sets["Upper and lower molars"] == 12);
        Check("mix-ups: a set easily confused is a study set, not a region: a carpal's hint is still its region",
            StudyPlanner.RegionOf(pack, pack.BoneById("capitate_l")!) == StudyPlanner.RegionOf(pack, pack.BoneById("scaphoid_l")!)
            && !StudyPlanner.RegionOf(pack, pack.BoneById("capitate_l")!).StartsWith("confused"));
    }
}
