// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>Checks for study sessions: the questions made from a pack, the session itself, kept results and judging a spot on a bone.</summary>
public static class StudyTests
{
    public static void Run(ContentPack pack)
    {
        Questions(pack);
        Keys(pack);
        Sessions(pack);
        Hits();
        StudyMatcherTests.Run(pack);
    }

    private static StudyScan Scan(ContentPack pack, string bone, string id = "", string basis = "", params Annotation[] features) => new()
    {
        Specimen = new Specimen { Id = id.Length > 0 ? id : bone + "_test", Bone = bone },
        Bone = pack.BoneById(bone)!,
        SideBasis = basis,
        Features = features,
    };

    private static Annotation Feature(string id, string name, AnnotationKind kind = AnnotationKind.Point, bool study = true, string note = "") => new()
    {
        Id = id, Name = name, Kind = kind, Study = study, Note = note,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
    };

    private static void Questions(ContentPack pack)
    {
        Random random = new(7);
        StudyOptions bonesOnly = new() { NameFeatures = false, FindFeatures = false, Sides = false, Length = 0 };

        // ---- Which bone is this?
        StudyScan zygomatic = Scan(pack, "zygomatic_l");
        Question q = StudyBuilder.Available(pack, new[] { zygomatic }, bonesOnly, random).Single();
        HashSet<string> facial = new(pack.BonesInGroup("viscerocranium").Select(pack.BoneName));
        Check("study: a bone question offers four different answers, the right one among them",
            q.Kind == QuestionKind.NameBone && q.Choices.Count == 4 && q.Choices.Distinct().Count() == 4
            && q.Choices[q.Correct] == "Zygomatic bone" && q.Answer == "Zygomatic bone");
        Check("study: the wrong answers come from the same region (the other facial bones)", q.Choices.All(facial.Contains));
        Check("study: the answers name the bone without its side", q.Choices.All(c => !c.Contains("left") && !c.Contains("right")));
        Check("study: the question does not give the bone away", !q.Prompt.Contains("ygomatic"));

        // A region with too few names of its own borrows from the next region out.
        Question humerus = StudyBuilder.Available(pack, new[] { Scan(pack, "humerus_l") }, bonesOnly, random).Single();
        HashSet<string> upperLimb = new(pack.BonesInGroup("upper_limb").Select(pack.BoneName));
        HashSet<string> arm = new(pack.BonesInGroup("arm").Select(pack.BoneName));
        Check("study: a small region is filled out from the next region, nearest first",
            humerus.Choices.Count == 4 && humerus.Choices.All(upperLimb.Contains) && arm.All(humerus.Choices.Contains));

        Question tooth = StudyBuilder.Available(pack, new[] { Scan(pack, "tooth_11") }, bonesOnly, random).Single();
        HashSet<string> teeth = new(pack.Bones.Where(b => b.Kind == BoneKind.Tooth).Select(pack.BoneName));
        Check("study: a tooth is asked about as a tooth, with other teeth as the wrong answers",
            tooth.Prompt.Contains("tooth") && tooth.Choices.Count == 4 && tooth.Choices.All(teeth.Contains));

        // ---- Left or right?
        StudyOptions sidesOnly = new() { NameBones = false, NameFeatures = false, FindFeatures = false, Length = 0 };
        List<Question> sides = StudyBuilder.Available(pack, new[]
        {
            Scan(pack, "hip_bone_r", basis: SideBasis.StatedBySource),
            Scan(pack, "femur_l", basis: SideBasis.Confirmed),
            Scan(pack, "humerus_l", basis: SideBasis.ReadFromScan),
            Scan(pack, "zygomatic_l", basis: ""),
            Scan(pack, "sternum", basis: SideBasis.NotApplicable),
            Scan(pack, "tooth_11", basis: SideBasis.StatedBySource),
        }, sidesOnly, random);
        Check("study: a side is asked only where the source states it or an anatomist has confirmed it",
            sides.Count == 2 && sides.All(s => s.Kind == QuestionKind.SideOfBone)
            && sides.Any(s => s.BoneId == "hip_bone_r") && sides.Any(s => s.BoneId == "femur_l"));
        Question hip = sides.First(s => s.BoneId == "hip_bone_r");
        Check("study: the side question offers left and right, and knows which is right",
            hip.Choices.SequenceEqual(new[] { "Left", "Right" }) && hip.Correct == 1 && hip.Answer == "Right" && hip.Prompt.StartsWith("Hip bone"));
        Check("study: the left femur's answer is left", sides.First(s => s.BoneId == "femur_l").Correct == 0);

        // ---- Features
        Annotation brushWithPaint = Feature("b1", "Painted", AnnotationKind.Brush);
        brushWithPaint.Painted = new List<int> { 0, 3 };
        Check("study: a feature can be asked about when it is named, marked for study and a mark on the bone",
            StudyBuilder.CanAsk(Feature("a", "Foramen")) && StudyBuilder.CanAsk(Feature("a", "Margin", AnnotationKind.Line))
            && StudyBuilder.CanAsk(Feature("a", "Process", AnnotationKind.Area)) && StudyBuilder.CanAsk(brushWithPaint));
        Check("study: not when it is unnamed, switched off for study, a measurement, or a brush with no paint",
            !StudyBuilder.CanAsk(Feature("a", "  ")) && !StudyBuilder.CanAsk(Feature("a", "Foramen", study: false))
            && !StudyBuilder.CanAsk(Feature("a", "Width", AnnotationKind.Distance)) && !StudyBuilder.CanAsk(Feature("a", "Outline", AnnotationKind.Polygon))
            && !StudyBuilder.CanAsk(Feature("a", "Painted", AnnotationKind.Brush)));
        Check("study: a feature still named as the app named it when placed is not asked about; a name of the person's is",
            !StudyBuilder.CanAsk(Feature("a", "Point 3")) && !StudyBuilder.CanAsk(Feature("a", "area 1", AnnotationKind.Area)) && !StudyBuilder.CanAsk(Feature("a", "Painted area 2", AnnotationKind.Line))
            && StudyBuilder.CanAsk(Feature("a", "Point of the chin")) && StudyBuilder.CanAsk(Feature("a", "Area 51 ridge")));

        StudyOptions namesOnly = new() { NameBones = false, Sides = false, FindFeatures = false, Length = 0 };
        StudyScan lonely = Scan(pack, "zygomatic_l", "z1", "", Feature("a1", "Infraorbital foramen"));
        Check("study: one feature alone cannot make a what-is-it-called question", StudyBuilder.Available(pack, new[] { lonely }, namesOnly, random).Count == 0);

        StudyScan two = Scan(pack, "zygomatic_l", "z2", "", Feature("a1", "Infraorbital foramen", note: "Passes the infraorbital nerve."), Feature("a2", "Orbital margin", AnnotationKind.Line));
        List<Question> twoNames = StudyBuilder.Available(pack, new[] { two }, namesOnly, random);
        Check("study: two features give two questions with two answers each",
            twoNames.Count == 2 && twoNames.All(n => n.Choices.Count == 2 && n.Choices[n.Correct] == n.Answer && n.FeatureIds.Count == 1));
        Check("study: a feature's note comes with its question, for showing once it is answered",
            twoNames.First(n => n.Answer == "Infraorbital foramen").Note == "Passes the infraorbital nerve.");
        Check("study: the question does not say the feature's name", twoNames.All(n => !n.Prompt.Contains(n.Answer)));

        StudyScan rich = Scan(pack, "zygomatic_l", "z3", "",
            Feature("a1", "Frontal process", AnnotationKind.Area), Feature("a2", "Temporal process", AnnotationKind.Area),
            Feature("a3", "Orbital margin", AnnotationKind.Line), Feature("a4", "Zygomaticofacial foramen"), Feature("a5", "Maxillary border", AnnotationKind.Line));
        StudyScan elsewhere = Scan(pack, "humerus_l", "h1", "", Feature("a1", "Deltoid tuberosity", AnnotationKind.Area), Feature("a2", "Olecranon fossa", AnnotationKind.Area));
        List<Question> richNames = StudyBuilder.Available(pack, new[] { rich, elsewhere }, namesOnly, random);
        HashSet<string> ownNames = new(rich.Features.Select(f => f.Name));
        Check("study: with enough features on the scan, the four answers all come from that scan",
            richNames.Where(n => n.SpecimenId == "z3").All(n => n.Choices.Count == 4 && n.Choices.All(ownNames.Contains)));
        Check("study: a scan with few features borrows names from other scans",
            richNames.Where(n => n.SpecimenId == "h1").All(n => n.Choices.Count == 4 && n.Choices.Contains("Deltoid tuberosity") && n.Choices.Contains("Olecranon fossa")));

        StudyOptions findOnly = new() { NameBones = false, Sides = false, NameFeatures = false, Length = 0 };
        StudyScan twins = Scan(pack, "sternum", "s1", "", Feature("a1", "Costal notch"), Feature("a2", "costal notch"), Feature("a3", "Jugular notch"), Feature("a4", "Width", AnnotationKind.Distance));
        List<Question> finds = StudyBuilder.Available(pack, new[] { twins }, findOnly, random);
        Check("study: a find question gives the name and no answers to choose from",
            finds.Count == 2 && finds.All(f => f.Kind == QuestionKind.FindFeature && f.Choices.Count == 0 && f.Correct == -1 && f.Prompt.Contains(f.Answer)));
        Check("study: features that share a name on one scan make one find question; any of them counts",
            finds.First(f => f.Answer == "Costal notch").FeatureIds.SequenceEqual(new[] { "a1", "a2" }));

        // ---- Region and counts
        StudyScan[] everything = { rich, elsewhere, Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource), twins };
        Check("study: choosing a region keeps only the scans of bones in it",
            StudyBuilder.ScansIn(pack, everything, "skull").Select(s => s.Specimen.Id).SequenceEqual(new[] { "z3" })
            && StudyBuilder.ScansIn(pack, everything, "appendicular").Count == 2
            && StudyBuilder.ScansIn(pack, everything, "").Count == 4);
        Dictionary<QuestionKind, int> counts = StudyBuilder.Count(pack, everything, "");
        Check("study: the count of what can be asked is right for each kind",
            counts[QuestionKind.NameBone] == 4 && counts[QuestionKind.SideOfBone] == 1 && counts[QuestionKind.NameFeature] == 9 && counts[QuestionKind.FindFeature] == 9);
        Check("study: a region with no scans has nothing to ask", StudyBuilder.Count(pack, everything, "foot").Values.Sum() == 0);

        // ---- A session's questions
        StudyOptions all = new() { Length = 0 };
        List<Question> session = StudyBuilder.Build(pack, everything, all, new Random(3));
        Check("study: with no limit every question is asked once (two features of one name on a scan are one thing known)", session.Count == 23 && session.Select(s => s.Key).Distinct().Count() == 23);
        bool ordered = true;
        foreach (IGrouping<string, Question> perScan in session.GroupBy(s => s.SpecimenId))
        {
            List<QuestionKind> kinds = perScan.Select(s => s.Kind).ToList();
            int bone = kinds.IndexOf(QuestionKind.NameBone), side = kinds.IndexOf(QuestionKind.SideOfBone);
            int firstFeature = kinds.FindIndex(k => k is QuestionKind.NameFeature or QuestionKind.FindFeature);
            if (bone != 0) ordered = false;
            if (side >= 0 && side != 1) ordered = false;
            if (firstFeature >= 0 && firstFeature < (side >= 0 ? 2 : 1)) ordered = false;
        }
        Check("study: on each scan the bone is asked first, then its side, then its features", ordered);
        Check("study: the same choices and the same shuffle give the same session",
            StudyBuilder.Build(pack, everything, all, new Random(3)).Select(s => s.Key).SequenceEqual(session.Select(s => s.Key)));
        Check("study: a different shuffle gives a different order",
            !StudyBuilder.Build(pack, everything, all, new Random(4)).Select(s => s.Key).SequenceEqual(session.Select(s => s.Key)));

        HashSet<string> unshowable = new() { session[0].Key, session[5].Key };
        Check("study: questions found not to be showable are left out of the count and of later sessions",
            StudyBuilder.Count(pack, everything, "", unshowable).Values.Sum() == 21
            && StudyBuilder.Build(pack, everything, all, new Random(3), null, unshowable).All(b => !unshowable.Contains(b.Key)));
        StudyOptions five = new() { Length = 5 };
        Check("study: a session of five asks five", StudyBuilder.Build(pack, everything, five, new Random(3)).Count == 5);
        StudyProgress progress = new();
        foreach (Question known in session.Where(s => s.SpecimenId != "p1")) progress.Record(known.Key, true, "2026-01-01");
        List<Question> fresh = StudyBuilder.Build(pack, everything, new StudyOptions { Length = 2 }, new Random(3), progress);
        Check("study: what has never been asked is asked first", fresh.Count == 2 && fresh.All(f => f.SpecimenId == "p1"));
        string weakest = session.First(s => s.SpecimenId == "z3" && s.Kind == QuestionKind.NameFeature).Key;
        foreach (Question known in session.Where(s => s.SpecimenId == "p1")) progress.Record(known.Key, true, "2026-01-02");
        progress.Record(weakest, false, "2026-01-02");
        progress.Record(weakest, false, "2026-01-02");
        Check("study: then what has most often been answered wrongly",
            StudyBuilder.Build(pack, everything, new StudyOptions { Length = 1 }, new Random(3), progress).Single().Key == weakest);
    }

    /// <summary>Results kept by what is known (L-03, D-211): keys by bone and name, both sides as one, and a scan not used last time preferred.</summary>
    private static void Keys(ContentPack pack)
    {
        Bone humerusLeft = pack.BoneById("humerus_l")!, humerusRight = pack.BoneById("humerus_r")!, tooth = pack.BoneById("tooth_11")!, sternum = pack.BoneById("sternum")!;
        Check("study keys: the left and the right humerus share their keys; a tooth keeps its own id; a midline bone has no side to take off",
            StudyKeys.BoneKey(humerusLeft) == "bone:humerus" && StudyKeys.BoneKey(humerusRight) == "bone:humerus" && StudyKeys.SideKey(humerusRight) == "side:humerus"
            && StudyKeys.BoneKey(tooth) == "bone:tooth_11" && StudyKeys.BoneKey(sternum) == "bone:sternum" && StudyKeys.WithoutSide("rib_2_l") == "rib_2");
        Check("study keys: a feature not in the catalogue is kept by its bone and its name, written plainly; a landmark by its id",
            StudyKeys.OwnKey(pack.BoneById("zygomatic_l")!, " Infraorbital  Foramen ", StudyKeys.SkillName) == "own:zygomatic:infraorbital_foramen:name"
            && StudyKeys.OwnKey(humerusRight, "Lister's tubercle (dorsal)", StudyKeys.SkillFind) == "own:humerus:lister_s_tubercle_dorsal:find"
            && StudyKeys.LandmarkKey("humerus.greater_tubercle", StudyKeys.SkillFind) == "landmark:humerus.greater_tubercle:find"
            && StudyKeys.Word("Os coxæ") == "os_coxae");

        StudyScan left = Scan(pack, "humerus_l", "h_left", SideBasis.StatedBySource, Feature("a1", "Deltoid tuberosity", AnnotationKind.Area), Feature("a2", "Olecranon fossa", AnnotationKind.Area));
        StudyScan right = Scan(pack, "humerus_r", "h_right", SideBasis.StatedBySource, Feature("b1", "Deltoid Tuberosity", AnnotationKind.Area), Feature("b2", "Olecranon fossa", AnnotationKind.Area));
        StudyScan[] both = { left, right };
        List<Question> session = StudyBuilder.Build(pack, both, new StudyOptions { Length = 0 }, new Random(5));
        Check($"study keys: two scans of the humerus, a left and a right, ask each thing once: which bone, its side, two names and two finds ({session.Count})",
            session.Count == 6 && session.Select(q => q.Key).Distinct().Count() == 6
            && session.Any(q => q.Key == "bone:humerus") && session.Any(q => q.Key == "side:humerus") && session.Any(q => q.Key == "landmark:humerus.deltoid_tuberosity:find"));
        Check("study keys: the count of what can be asked counts each thing once",
            StudyBuilder.Count(pack, both, "").Values.Sum() == 6);

        StudyProgress progress = new();
        progress.Record("bone:humerus", true, "2026-12-01", "h_left");
        bool alwaysOther = Enumerable.Range(0, 20).All(seed =>
            StudyBuilder.Build(pack, both, new StudyOptions { Length = 0, Sides = false, NameFeatures = false, FindFeatures = false }, new Random(seed), progress).Single().SpecimenId == "h_right");
        progress.Record("bone:humerus", false, "2026-12-02", "h_right");
        bool backAgain = Enumerable.Range(0, 20).All(seed =>
            StudyBuilder.Build(pack, both, new StudyOptions { Length = 0, Sides = false, NameFeatures = false, FindFeatures = false }, new Random(seed), progress).Single().SpecimenId == "h_left");
        Check("study keys: a thing known is asked on a scan it was not asked on last time, whatever the shuffle", alwaysOther && backAgain);
        Check("study keys: with only one scan of it, that scan is used again",
            StudyBuilder.Build(pack, new[] { left }, new StudyOptions { Length = 0, Sides = false, NameFeatures = false, FindFeatures = false }, new Random(1), progress).Single().SpecimenId == "h_left");

        StudyProgress scans = new();
        foreach (string scan in new[] { "a", "b", "c", "a", "d", "e", "f", "g" }) scans.Record("bone:femur", true, "2026-12-02", scan);
        Check("study keys: each answer keeps the scan it was asked on, the latest last, five at most, a scan asked again moved to the end",
            scans.Items["bone:femur"].Scans.SequenceEqual(new[] { "a", "d", "e", "f", "g" }) && scans.LastScan("bone:femur") == "g" && scans.LastScan("never") == ""
            && scans.Items["bone:femur"].Asked == 8 && new StudyProgress().Schema == 2);
        StudySession asked = new(session.Take(1), scans, "2026-12-02");
        asked.Answer(asked.Current!.Correct >= 0 ? asked.Current.Correct : 0);
        Check("study keys: a session records the scan each answer was given on", scans.LastScan(session[0].Key) == session[0].SpecimenId);
    }

    private static void Sessions(ContentPack pack)
    {
        StudyScan scan = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource, Feature("a1", "Acetabulum", AnnotationKind.Area), Feature("a2", "Iliac crest", AnnotationKind.Line));
        List<Question> questions = StudyBuilder.Build(pack, new[] { scan }, new StudyOptions { Length = 0 }, new Random(5));
        StudyProgress progress = new();
        StudySession session = new(questions, progress, "2026-11-28");
        Check("study session: starts on the first question, unanswered", session.Count == 6 && session.Index == 0 && !session.Answered && !session.IsOver && session.Current == questions[0]);

        Question first = session.Current!;
        Check("study session: the right answer is counted", session.Answer(first.Correct) && session.Answered && session.LastRight && session.Right == 1 && session.Asked == 1);
        Check("study session: a second answer to the same question changes nothing", !session.Answer((first.Correct + 1) % first.Choices.Count) && session.Right == 1 && session.Asked == 1 && session.Missed.Count == 0);
        Check("study session: moving on shows the next question", session.Next() && session.Index == 1 && !session.Answered);

        Question second = session.Current!;
        Check("study session: a wrong answer is kept as a miss, with the choice made",
            !session.Answer(1 - second.Correct) && session.Answered && !session.LastRight && session.LastChoice == 1 - second.Correct && session.Missed.Single() == second);
        session.Next();
        session.GiveUp();
        Check("study session: \"I don't know\" counts as a miss and shows the answer", session.Answered && !session.LastRight && session.Missed.Count == 2 && session.Asked == 3);
        session.Next();
        while (session.Current is { Kind: not QuestionKind.FindFeature }) { session.Answer(session.Current.Correct); session.Next(); }
        Check("study session: a find question is settled by whether the spot was on the feature",
            session.Current!.Kind == QuestionKind.FindFeature && session.AnswerFound(true) && session.LastRight);
        session.Next();
        while (!session.IsOver) { if (!session.Answered) session.GiveUp(); session.Next(); }
        Check("study session: it ends after the last question", session.IsOver && session.Current == null && !session.Next());
        Check("study session: every question asked is either right or a miss", session.Asked == session.Count && session.Right + session.Missed.Count == session.Asked);

        StudySession short3 = new(questions.Take(3));
        short3.Answer(short3.Current!.Correct);
        short3.Drop();
        Check("study session: an answered question cannot be dropped", short3.Count == 3);
        short3.Next();
        Question dropped = short3.Current!;
        short3.Drop();
        Check("study session: a question that cannot be shown is dropped without being counted, and the next one takes its place",
            short3.Count == 2 && short3.Index == 1 && short3.Current == questions[2] && short3.Current != dropped && short3.Asked == 1);
        short3.Drop();
        Check("study session: dropping the last question ends the session", short3.IsOver && short3.Count == 1 && short3.Right == 1);

        Check("study results: each answer is recorded against what was asked, with the day",
            progress.Items[first.Key].Asked == 1 && progress.Items[first.Key].Right == 1 && progress.Items[first.Key].Last == "2026-11-28"
            && progress.Items[second.Key].Asked == 1 && progress.Items[second.Key].Right == 0);
        Check("study results: never asked comes before often wrong, which comes before always right",
            progress.Priority("never") < progress.Priority(second.Key) && progress.Priority(second.Key) < progress.Priority(first.Key));

        string folder = Path.Combine(Path.GetTempPath(), "bones-study-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string file = Path.Combine(folder, "study", "human-adult.json");
            progress.Save(file);
            StudyProgress back = StudyProgress.Load(file, out string problem);
            Check("study results: saved and read back", problem.Length == 0 && back.Items.Count == progress.Items.Count
                && back.Items[first.Key].Right == 1 && back.Items[second.Key].Asked == 1 && back.Items[first.Key].Last == "2026-11-28");
            Check("study results: no file yet means no results, and no complaint", StudyProgress.Load(Path.Combine(folder, "none.json"), out string none).Items.Count == 0 && none.Length == 0);
            File.WriteAllText(file, "{ not json");
            Check("study results: a damaged file is reported and treated as empty", StudyProgress.Load(file, out string damaged).Items.Count == 0 && damaged.Length > 0);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void Hits()
    {
        double[] P(double x, double y, double z) => new[] { x, y, z };
        Annotation point = new() { Id = "a1", Kind = AnnotationKind.Point, Start = P(10, 0, 0) };
        Check("study hit: the distance to a point feature is the straight distance", Math.Abs(StudyHit.Distance(point, P(13, 4, 0)) - 5) < 1e-9);

        Annotation line = new() { Id = "a2", Kind = AnnotationKind.Line, Start = P(0, 0, 0), Stop = P(20, 0, 0), Path = new List<double[]> { P(0, 0, 0), P(10, 0, 0), P(20, 0, 0) } };
        Check("study hit: the distance to a line is to its nearest part, not to its ends",
            Math.Abs(StudyHit.Distance(line, P(5, 3, 0)) - 3) < 1e-9 && Math.Abs(StudyHit.Distance(line, P(24, 3, 0)) - 5) < 1e-9);

        Annotation area = new() { Id = "a3", Kind = AnnotationKind.Area, Start = P(0, 0, 0), Stop = P(6, 0, 0), Radius = 6 };
        Check("study hit: anywhere inside an area is on it; outside, the distance is to its edge",
            StudyHit.Distance(area, P(3, 3, 0)) == 0 && Math.Abs(StudyHit.Distance(area, P(10, 0, 0)) - 4) < 1e-9);

        // A model 100 across its half-diagonal: within 8 counts.
        Check("study hit: near enough counts, a little further does not",
            StudyHit.IsHit(new[] { point }, P(17, 0, 0), 100) && !StudyHit.IsHit(new[] { point }, P(19, 0, 0), 100));
        Check("study hit: a spot on any of several features counts",
            StudyHit.IsHit(new[] { point, area }, P(0, 1, 0), 10) && !StudyHit.IsHit(new[] { point, line }, P(5, 30, 0), 10));
        Check("study hit: nearness is judged against the size of the bone", Math.Abs(StudyHit.Tolerance(30) - 2.4) < 1e-9);

        // A flat sheet of 11 x 11 points, one unit apart; paint the corner patch.
        List<float> positions = new();
        List<int> indices = new();
        for (int y = 0; y <= 10; y++) for (int x = 0; x <= 10; x++) { positions.Add(x); positions.Add(y); positions.Add(0); }
        for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
            {
                int a = y * 11 + x, b = a + 1, c = a + 11, d = c + 1;
                indices.AddRange(new[] { a, b, c, b, d, c });
            }
        SurfaceGraph sheet = new(positions.ToArray(), indices.ToArray());
        Annotation paint = new() { Id = "a4", Kind = AnnotationKind.Brush, PaintedOf = sheet.PointCount, Painted = Measure.ToRuns(new[] { 0, 1, 2, 11, 12, 13 }) };
        Check("study hit: on painted surface the distance is nothing; off it, the distance to the nearest paint",
            StudyHit.Distance(paint, P(1.1, 0.9, 0), sheet) == 0 && Math.Abs(StudyHit.Distance(paint, P(6, 1, 0), sheet) - 4) < 1e-6);
        Check("study hit: paint cannot be judged without the surface, or on another version of the scan",
            double.IsPositiveInfinity(StudyHit.Distance(paint, P(1, 1, 0)))
            && double.IsPositiveInfinity(StudyHit.Distance(new Annotation { Kind = AnnotationKind.Brush, PaintedOf = 5, Painted = paint.Painted }, P(1, 1, 0), sheet)));
        Check("study hit: whether paint can be shown is known before the question is asked",
            StudyHit.CanBeShown(paint, sheet) && !StudyHit.CanBeShown(paint, null) && StudyHit.CanBeShown(point, null)
            && !StudyHit.CanBeShown(new Annotation { Kind = AnnotationKind.Brush, PaintedOf = 5, Painted = paint.Painted }, sheet));
    }
}
