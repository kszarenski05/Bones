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
/// Checks for the study mode's Stage 6 (S3; D-249, D-250), its engine-free
/// part: the five kinds answered on the bone (put it in position, trace it,
/// paint it, label the bone, mystery bone), how each is marked, a bone's side
/// asked straight after it is put in position, and Climb (a rung for each
/// thing, for the session or kind by kind).
/// </summary>
public static class StudyOnBoneTests
{
    public static void Run(ContentPack pack)
    {
        Kinds();
        Options();
        Orienting(pack);
        Tracing(pack);
        Painting(pack);
        Labelling(pack);
        Mystery(pack);
        Climbing(pack);
        SideAfter(pack);
        Counting(pack);
    }

    private static StudyScan Scan(ContentPack pack, string bone, string id, string basis = "", bool setUp = false, params Annotation[] features) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        SideBasis = basis,
        Features = features,
        SetUp = setUp,
    };

    private static Annotation Feature(string id, string name, AnnotationKind kind = AnnotationKind.Point) => new()
    {
        Id = id, Name = name, Kind = kind, Study = true,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
        Painted = kind == AnnotationKind.Brush ? new List<int> { 0, 4 } : new List<int>(), PaintedOf = kind == AnnotationKind.Brush ? 100 : 0,
    };

    private static StudyOptions Only(string kind, int length = 0)
    {
        StudyOptions options = new() { Length = length };
        foreach (StudyKind k in StudyKinds.All) options.Choice(k.Id).On = k.Id == kind;
        return options;
    }

    private static bool Near(double a, double b, double within = 1e-6) => Math.Abs(a - b) <= within;

    // ---- The five kinds join the open list.
    private static void Kinds()
    {
        Check("on the bone kinds: S3's five follow S1's six and a piece (PC-3), in the planner's order (S7's kinds beyond names after them)",
            StudyKinds.All.Where(k => !k.BeyondNames).Select(k => k.Id).SequenceEqual(new[] { "bone", "side", "feature", "find", "part", "section", "piece", "orient", "trace", "paint", "label", "mystery" })
            && StudyKinds.All.SkipWhile(k => !k.BeyondNames).All(k => k.BeyondNames));
        Check("on the bone kinds: the five are under the planner's heading On the bone, off in a new session, and never on Climb",
            StudyKinds.All.Where(k => k.OnTheBone).Select(k => k.Id).SequenceEqual(new[] { "orient", "trace", "paint", "label", "mystery" })
            && StudyKinds.All.Where(k => k.OnTheBone).All(k => !k.OnAtFirst && !k.CanClimb));
        Check("on the bone kinds: Climb is a way of answering which bone and the marked feature, the last of each (and of the kinds beyond names)",
            StudyKinds.All.Where(k => k.CanClimb && !k.BeyondNames).Select(k => k.Id).SequenceEqual(new[] { "bone", "feature" })
            && StudyKinds.ById("bone")!.Modes[^1] == AnswerMode.Climb && StudyKinds.ById("feature")!.Modes[^1] == AnswerMode.Climb
            && StudyKinds.ById("bone")!.Modes[0] == AnswerMode.EveryName && StudyKinds.ById("feature")!.Modes[0] == AnswerMode.Choices);
        Check("on the bone kinds: each says what it needs: views set up, a line, an area or brush mark, several marks; a mystery bone only a scan",
            StudyKinds.ById("orient")!.Needs == KindNeeds.SetUpViews && StudyKinds.ById("trace")!.Needs == KindNeeds.LineMarks
            && StudyKinds.ById("paint")!.Needs == KindNeeds.AreaMarks && StudyKinds.ById("label")!.Needs == KindNeeds.SeveralMarks
            && StudyKinds.ById("mystery")!.Needs == KindNeeds.Scan && StudyKinds.All.All(k => k.NeedsText.Length > 0 && k.About.Length > 0));
        Check("on the bone kinds: a labelled bone is answered from a bank, typed, or by names put in place; a mystery bone as which bone is",
            StudyKinds.ById("label")!.Modes.SequenceEqual(new[] { AnswerMode.Bank, AnswerMode.Typed, AnswerMode.Place })
            && StudyKinds.ById("mystery")!.AnswersLike == "bone" && StudyKinds.ById("orient")!.Modes.Single() == AnswerMode.OnBone);
        Check("on the bone kinds: on one bone a mystery bone comes first, the bone is put in position after it is named and before its side, and it is labelled before its features are asked one by one",
            StudyKinds.ById("mystery")!.Rank < StudyKinds.ById("bone")!.Rank && StudyKinds.ById("bone")!.Rank < StudyKinds.ById("orient")!.Rank
            && StudyKinds.ById("orient")!.Rank < StudyKinds.ById("side")!.Rank && StudyKinds.ById("side")!.Rank < StudyKinds.ById("label")!.Rank
            && StudyKinds.ById("label")!.Rank < StudyKinds.ById("feature")!.Rank && StudyKinds.ById("trace")!.Rank == StudyKinds.ById("find")!.Rank);
        Check("on the bone kinds: every question kind has its line in the list, and its short name for the count",
            Enum.GetValues<QuestionKind>().All(q => StudyKinds.Of(q).Kind == q && StudyPlanner.ShortName(q) != q.ToString())
            && StudyPlanner.ShortName(QuestionKind.TraceFeature) == "trace it" && StudyPlanner.ShortName(QuestionKind.LabelBone) == "label the bone");
        Check("on the bone keys: the bone of a mystery bone's key and of a labelled bone's",
            StudyKeys.BoneOfKey("mystery:humerus") == "humerus" && StudyKeys.BoneOfKey("label:hip_bone") == "hip_bone" && StudyKeys.BoneOfKey("orient:humerus") == "humerus"
            && StudyKeys.BoneOfKey("landmark:hip_bone.iliac_crest:trace") == "hip_bone");
    }

    // ---- The new choices, kept and read; Climb for all.
    private static void Options()
    {
        StudyOptions fresh = new();
        Check("on the bone options: a new session asks none of the five, and nothing is on Climb",
            !fresh.Orients && !fresh.Traces && !fresh.Paints && !fresh.Labels && !fresh.Mysteries && !fresh.ClimbForAll
            && fresh.Choice("label").Pins == 8 && fresh.Choice("label").Answer == AnswerMode.Bank && fresh.Choice("mystery").Looks == 4
            && fresh.Choice("orient").Asked == OrientAsk.Position && fresh.Choice("trace").Near == Nearness.Normal);

        StudyOptions every = new();
        every.Choice("orient").On = true;
        every.Choice("orient").Asked = OrientAsk.Surface;
        every.Choice("orient").Near = Nearness.Loose;
        every.Choice("label").Pins = 6;
        every.Choice("label").Answer = AnswerMode.Place;
        every.Choice("mystery").Looks = 3;
        every.Choice("feature").Answer = AnswerMode.Climb;
        string text = every.ToText();
        StudyOptions back = StudyOptions.FromText(text);
        Check("on the bone options: the new choices are kept in a file and read back the same", back.ToText() == text
            && back.Choice("orient").Asked == OrientAsk.Surface && back.Choice("label").Pins == 6 && back.Choice("mystery").Looks == 3 && back.Choice("feature").Answer == AnswerMode.Climb);
        Check("on the bone options: the file names them in words", text.Contains("\"asked\": \"surface\"") && text.Contains("\"answer\": \"climb\"") && text.Contains("\"answer\": \"place\"")
            && !text.Contains("\"before\""));

        StudyOptions odd = StudyOptions.FromText("{ \"kinds\": { \"label\": { \"on\": true, \"answer\": \"climb\", \"pins\": 5 }, \"mystery\": { \"looks\": 9 }, \"orient\": { \"answer\": \"typed\" } } }");
        Check("on the bone options: what a file holds amiss is put right: pins 4, 6 or 8, looks 3 or 4, a way of answering the kind has",
            odd.Choice("label").Pins == 6 && odd.Choice("label").Answer == AnswerMode.Bank && odd.Choice("mystery").Looks == 4 && odd.Choice("orient").Answer == AnswerMode.OnBone);
        StudyOptions old = StudyOptions.FromText("{ \"kinds\": { \"bone\": { \"on\": true, \"answer\": \"typed\" } }, \"length\": 20 }");
        Check("on the bone options: a session saved before Stage 6 reads as it was, with the five kinds off",
            old.Choice("bone").Answer == AnswerMode.Typed && old.Length == 20 && StudyKinds.All.Where(k => k.OnTheBone).All(k => !old.IsOn(k.Id)));

        StudyOptions climb = new();
        climb.Choice("bone").Answer = AnswerMode.Typed;
        climb.ClimbForAll = true;
        bool allOn = climb.ClimbForAll && climb.Choice("bone").Answer == AnswerMode.Climb && climb.Choice("feature").Answer == AnswerMode.Climb;
        climb.Choice("feature").Answer = AnswerMode.EveryName;
        bool oneSetByItself = !climb.ClimbForAll && climb.Choice("bone").Answer == AnswerMode.Climb;
        climb.ClimbForAll = true;
        StudyOptions kept = StudyOptions.FromText(climb.ToText());
        kept.ClimbForAll = false;
        Check("on the bone options: Climb for all sets every kind answered by a name to Climb in one press; each can then be set by itself; As set for each kind puts each back as it was, also after the choices were saved",
            allOn && oneSetByItself && !kept.ClimbForAll && kept.Choice("bone").Answer == AnswerMode.Typed && kept.Choice("feature").Answer == AnswerMode.EveryName
            && kept.Choice("bone").Before == null);
        StudyOptions never = new();
        never.ClimbForAll = true;
        never.ClimbForAll = false;
        Check("on the bone options: Climb for all, then back: each kind as a new session has it",
            never.Choice("bone").Answer == AnswerMode.EveryName && never.Choice("feature").Answer == AnswerMode.Choices && never.Choice("bone").Before == null && !never.ToText().Contains("climb"));
        Check("on the bone options: a part, a section and a mystery bone follow which bone, Climb too",
            climb.AnswerChoice("part").Answer == AnswerMode.Climb && climb.AnswerChoice("mystery").Answer == AnswerMode.Climb);
    }

    // ---- Put it in position (L-10).
    private static void Orienting(ContentPack pack)
    {
        Check("orient: right and close in degrees for Close, Normal and Loose (S3-orient)",
            StudyOrient.Within(Nearness.Close) == (10, 25) && StudyOrient.Within(Nearness.Normal) == (20, 40) && StudyOrient.Within(Nearness.Loose) == (30, 60));

        double[] x = { 1, 0, 0 }, y = { 0, 1, 0 }, z = { 0, 0, 1 };
        Check("orient: the angle between two views: none for the same view; a quarter turn about the line of sight; a quarter turn to the side; half a turn",
            Near(StudyOrient.AngleBetweenViews(y, z, y, z), 0) && Near(StudyOrient.AngleBetweenViews(y, z, y, x), 90) && Near(StudyOrient.AngleBetweenViews(y, z, x, z), 90)
            && Near(StudyOrient.AngleBetweenViews(y, z, new double[] { 0, -1, 0 }, z), 180) && Near(StudyOrient.AngleBetween(x, new double[] { 1, 1, 0 }), 45));
        double[] turned = StudyOrient.Rotate(x, z, 90);
        Check("orient: a vector turned about an axis", Near(turned[0], 0) && Near(turned[1], 1) && Near(turned[2], 0));

        // A scan set up crookedly: right, anterior and superior are a turned frame.
        ModelOrientation set = new() { Right = StudyOrient.Rotate(x, new double[] { 1, 1, 1 }, 50), Anterior = StudyOrient.Rotate(y, new double[] { 1, 1, 1 }, 50), Superior = StudyOrient.Rotate(z, new double[] { 1, 1, 1 }, 50) };
        bool startsAway = true, surfaceAway = true, forms = true;
        int surfaces = 0, positions = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            Random random = new(seed);
            OrientTask position = StudyOrient.TaskFor(OrientAsk.Position, Nearness.Normal, random);
            (double[] from, double[] up) = StudyOrient.StartView(position, set);
            double off = StudyOrient.Off(position, set, from, up);
            if (off < StudyOrient.StartsAway - 1e-6 || !Near(off, position.AwayDegrees, 1e-6)) startsAway = false;
            OrientTask surface = StudyOrient.TaskFor(OrientAsk.Surface, Nearness.Close, random);
            (double[] sFrom, double[] sUp) = StudyOrient.StartView(surface, set);
            if (StudyOrient.Off(surface, set, sFrom, sUp) < StudyOrient.StartsAway - 1e-6) surfaceAway = false;
            if (position.Surface != null || surface.Surface == null || surface.RightWithin != 10 || position.CloseWithin != 40) forms = false;
            if (StudyOrient.TaskFor(OrientAsk.Either, Nearness.Normal, random).Surface != null) surfaces++; else positions++;
        }
        Check("orient: a scan starts at least 60 degrees from its place: by the task's turn for anatomical position; for a surface, that far from facing the viewer", startsAway && surfaceAway);
        Check("orient: anatomical position, a surface, or either (about half of each); the figures follow near enough", forms && surfaces > 60 && positions > 60);

        OrientTask task = new() { RightWithin = 20, CloseWithin = 40 };
        (double[] rightFrom, double[] rightUp) = StudyOrient.Target(task, set);
        Check("orient: anatomical position is the scan seen from in front with superior at the top; a view there is 0 degrees off; rolled 30 degrees, 30 off",
            Near(StudyOrient.AngleBetween(rightFrom, set.Anterior), 0) && Near(StudyOrient.AngleBetween(rightUp, set.Superior), 0) && Near(StudyOrient.Off(task, set, rightFrom, rightUp), 0)
            && Near(StudyOrient.Off(task, set, rightFrom, StudyOrient.Rotate(rightUp, rightFrom, 30)), 30));
        OrientTask medial = new() { Surface = BodyDirection.Left, RightWithin = 20, CloseWithin = 40 };
        (double[] medialFrom, double[] medialUp) = StudyOrient.Target(medial, set);
        Check("orient: a surface asked for: only where the viewer stands counts, not how the view is rolled",
            Near(StudyOrient.Off(medial, set, medialFrom, StudyOrient.Rotate(medialUp, medialFrom, 77)), 0) && Near(StudyOrient.Off(medial, set, StudyOrient.Rotate(medialFrom, medialUp, 25), medialUp), 25));
        Check("orient: marked by the angle: right within 20, close within 40, otherwise wrong; a view that cannot be read is wrong",
            StudyOrient.Mark(0, task) == AnswerMark.Right && StudyOrient.Mark(20, task) == AnswerMark.Right && StudyOrient.Mark(20.5, task) == AnswerMark.Close
            && StudyOrient.Mark(40, task) == AnswerMark.Close && StudyOrient.Mark(41, task) == AnswerMark.Wrong && StudyOrient.Mark(double.NaN, task) == AnswerMark.Wrong);
        Check("orient: the answer in words, as S3 writes it", StudyOrient.Words(AnswerMark.Close, 32.2, task) == "Close: 32° from its place."
            && StudyOrient.Words(AnswerMark.Right, 4, medial) == "Right: 4° from facing you." && StudyOrient.Rule(task) == "Right is within 20°, close within 40°.");

        StudyScan hip = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource, setUp: true);
        StudyScan humerus = Scan(pack, "humerus_l", "h1");
        List<Question> asked = StudyBuilder.Available(pack, new[] { hip, humerus }, Only("orient"), new Random(3));
        Question orient = asked.Single();
        Check("orient: asked only on a scan whose views are set up; the bone is named and its side is not; its own key; answered on the bone",
            orient.SpecimenId == "p1" && orient.Kind == QuestionKind.OrientBone && orient.Key == "orient:hip_bone" && orient.Prompt == "Put this hip bone in anatomical position"
            && orient.Mode == AnswerMode.OnBone && orient.Orient is { Surface: null, RightWithin: 20, CloseWithin: 40 } && orient.Thing == "Hip bone: in position"
            && !orient.Prompt.Contains("right", StringComparison.OrdinalIgnoreCase));
        StudyOptions bySurface = Only("orient");
        bySurface.Choice("orient").Asked = OrientAsk.Surface;
        List<string> prompts = Enumerable.Range(0, 60).Select(seed => StudyBuilder.Available(pack, new[] { hip }, bySurface, new Random(seed)).Single().Prompt).Distinct().OrderBy(p => p).ToList();
        Check($"orient: a surface asked for by the bone's own terms, toward the midline medial and away from it lateral, without naming the side ({string.Join("; ", prompts)})",
            prompts.Count == 6 && prompts.Contains("Turn this hip bone to show its medial surface") && prompts.Contains("Turn this hip bone to show its lateral surface")
            && prompts.Contains("Turn this hip bone to show its anterior surface") && prompts.All(p => !p.Contains(" right ") && !p.Contains(" left ")));
        StudyScan sternum = Scan(pack, "sternum", "s1", setUp: true);
        List<string> midline = Enumerable.Range(0, 60).Select(seed => StudyBuilder.Available(pack, new[] { sternum }, bySurface, new Random(seed)).Single().Prompt).Distinct().ToList();
        Check("orient: a midline bone's sides are its right side and its left side", midline.Contains("Turn this sternum to show its right side") && midline.Contains("Turn this sternum to show its left side"));
        StudyScan hand = new() { Specimen = new Specimen { Id = "m1", Bone = "humerus_l" }, Bone = pack.BoneById("humerus_l")!, SetUp = true, Labels = new DirectionLabels { Anterior = "Palmar" } };
        Check("orient: a scan's own names for its directions are used when it has them",
            Enumerable.Range(0, 60).Any(seed => StudyBuilder.Available(pack, new[] { hand }, bySurface, new Random(seed)).Single().Prompt == "Turn this humerus to show its palmar surface"));

        StudyProgress progress = new();
        StudySession session = new(new[] { orient, new Question(orient) { Key = "orient:b" }, new Question(orient) { Key = "orient:c" } }, progress, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
        AnswerMark first = session.AnswerOrient(12, seconds: 300);
        StudyAnswer answer = session.LastAnswer!;
        session.Next();
        AnswerMark second = session.AnswerOrient(32);
        string advice = session.LastAnswer!.Advice;
        session.Next();
        AnswerMark third = session.AnswerOrient(95);
        Check("orient: answered: right within its figure, close beyond it, wrong beyond that; only right counts; the angle and the words are kept",
            first == AnswerMark.Right && second == AnswerMark.Close && third == AnswerMark.Wrong && session.Right == 1 && session.Asked == 3 && session.Close == 1
            && answer.Degrees == 12 && advice == "Close: 32° from its place.");
        Check("orient: however long the turning took, a right answer is good (not hard for being slow); kept under the bone's key",
            answer.Rating == Rating.Good && progress.Items["orient:hip_bone"].Right == 1 && progress.Items["orient:hip_bone"].Name == "Hip bone: in position" && progress.Items["orient:b"].Right == 0);
    }

    // ---- Trace it (L-11).
    private static void Tracing(ContentPack pack)
    {
        List<double[]> crest = new() { new double[] { 0, 0, 0 }, new double[] { 50, 0, 0 }, new double[] { 100, 0, 0 } };
        List<double[]> Line(params double[] xy) => Enumerable.Range(0, xy.Length / 2).Select(i => new double[] { xy[i * 2], xy[i * 2 + 1], 0 }).ToList();

        TraceResult same = StudyTrace.Judge(crest, crest, 6);
        TraceResult beside = StudyTrace.Judge(crest, Line(0, 5, 100, 5), 6);
        TraceResult tooFar = StudyTrace.Judge(crest, Line(0, 7, 100, 7), 6);
        Check("trace: the same line, or one beside it within the tolerance, covers all of the right line; one just beyond the tolerance, none of it",
            same.Share == 1 && beside.Share == 1 && !same.ShortAtStart && !same.ShortAtEnd && same.Strayed == 0 && tooFar.Share == 0);
        TraceResult half = StudyTrace.Judge(crest, Line(0, 0, 50, 0), 6);
        Check($"trace: a line along the first half covers that half and what is within reach of its end ({half.Share:0.000}), and stopped short at the far end only",
            half.Share > 0.52 && half.Share < 0.60 && half.ShortAtEnd && !half.ShortAtStart && StudyTrace.Advice(half) == "Yours stopped short at one end.");
        TraceResult middle = StudyTrace.Judge(crest, Line(30, 0, 70, 0), 6);
        Check("trace: a line along the middle stopped short at both ends", middle.ShortAtStart && middle.ShortAtEnd && StudyTrace.Advice(middle) == "Yours stopped short at both ends.");
        TraceResult wandering = StudyTrace.Judge(crest, Line(0, 0, 100, 0, 100, 80), 6);
        Check($"trace: a line that covers it and then wanders off: all of the right line is near it, and the share of theirs that strayed is told ({wandering.Strayed:0.00})",
            wandering.Share == 1 && wandering.Strayed > 0.3 && wandering.Strayed < 0.45 && StudyTrace.Advice(wandering) == "Part of your line is away from it.");
        Check("trace: the way it was drawn does not matter: backwards, or in many short pieces",
            StudyTrace.Judge(crest, Line(100, 0, 0, 0), 6).Share == 1 && StudyTrace.Judge(crest, Line(0, 1, 20, -1, 40, 1, 60, -1, 80, 1, 100, 0), 6).Share == 1);
        Check("trace: a single click near it covers only what is within reach of it; no line at all, nothing",
            StudyTrace.Judge(crest, Line(50, 0), 6).Share is > 0.1 and < 0.15 && StudyTrace.Judge(crest, new List<double[]>(), 6).Share == 0 && StudyTrace.Judge(crest, crest, 0).Share == 0);
        Check("trace: marked by the share: right from 75 %, close from 50 % (S3-trace)",
            StudyTrace.Mark(0.86) == AnswerMark.Right && StudyTrace.Mark(0.75) == AnswerMark.Right && StudyTrace.Mark(0.74) == AnswerMark.Close && StudyTrace.Mark(0.5) == AnswerMark.Close
            && StudyTrace.Mark(0.49) == AnswerMark.Wrong);
        Check("trace: the answer in words, as S3 writes it", StudyTrace.Words(AnswerMark.Right, 0.861, "6 mm") == "Right: 86 % of it lies within 6 mm of your line.");
        Annotation path = new() { Kind = AnnotationKind.Line, Start = new double[] { 0, 0, 0 }, Stop = new double[] { 9, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 4, 1, 0 }, new double[] { 9, 0, 0 } } };
        Annotation ends = new() { Kind = AnnotationKind.Line, Start = new double[] { 0, 0, 0 }, Stop = new double[] { 9, 0, 0 } };
        Check("trace: a feature's right line is the points it passes through, or its start and stop", StudyTrace.LineOf(path).Count == 3 && StudyTrace.LineOf(ends).Count == 2);

        StudyScan hip = Scan(pack, "hip_bone_r", "p1", features: new[]
        {
            Feature("a1", "Iliac crest", AnnotationKind.Line), Feature("a2", "Lunate surface", AnnotationKind.Brush), Feature("a3", "Ischial spine"),
            Feature("a4", "My ridge", AnnotationKind.Line), Feature("a5", "Iliac crest", AnnotationKind.Line), Feature("a6", "Line 3", AnnotationKind.Line),
        });
        StudyOptions close = Only("trace");
        close.Choice("trace").Near = Nearness.Close;
        List<Question> traces = StudyBuilder.Available(pack, new[] { hip }, close, new Random(1));
        Question crestQuestion = traces.First(q => q.Answer == "Iliac crest");
        Check("trace: asked of features marked with a line (not points, paint or a line still named as it was placed); two marks with one name make one question",
            traces.Count == 2 && traces.All(q => q.Kind == QuestionKind.TraceFeature && q.Mode == AnswerMode.OnBone) && crestQuestion.FeatureIds.SequenceEqual(new[] { "a1", "a5" }));
        Check("trace: a landmark's own key with the skill trace, so that it is one thing known on every scan; a mark of the person's own by its bone and name; near enough sets the tolerance; right from 75 %, close from 50 %",
            crestQuestion.Key == "landmark:hip_bone.iliac_crest:trace" && traces.Any(q => q.Key == "own:hip_bone:my_ridge:trace") && crestQuestion.Prompt == "Trace it on the bone: Iliac crest"
            && crestQuestion.Tolerance == 0.05 && crestQuestion.RightFrom == 0.75 && crestQuestion.CloseFrom == 0.5 && crestQuestion.Thing == "Iliac crest: traced");

        StudyProgress progress = new();
        StudySession session = new(traces, progress, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
        AnswerMark right = session.AnswerTrace(0.86, "Right: 86 % of it lies within 6 mm of your line.");
        StudyAnswer kept = session.LastAnswer!;
        session.Next();
        AnswerMark closeMark = session.AnswerTrace(0.6);
        Check("trace: answered: marked by the share against the question's figures; the share and the app's words are kept; under the landmark's trace key",
            right == AnswerMark.Right && closeMark == AnswerMark.Close && kept.Share == 0.86 && kept.Advice.StartsWith("Right: 86 %") && kept.Right && !session.LastAnswer!.Right
            && progress.Items.ContainsKey("landmark:hip_bone.iliac_crest:trace") && session.Right == 1);
    }

    /// <summary>A flat sheet of squares, each split in two: n by n points, one unit apart, with the first row twice as finely spaced when asked.</summary>
    private static SurfaceGraph Sheet(int n)
    {
        List<float> positions = new();
        for (int row = 0; row < n; row++)
            for (int column = 0; column < n; column++)
                positions.AddRange(new float[] { column, row, 0 });
        List<int> indices = new();
        for (int row = 0; row + 1 < n; row++)
            for (int column = 0; column + 1 < n; column++)
            {
                int a = row * n + column, b = a + 1, c = a + n, d = c + 1;
                indices.AddRange(new[] { a, b, c, b, d, c });
            }
        return new SurfaceGraph(positions.ToArray(), indices.ToArray());
    }

    // ---- Paint it (L-11).
    private static void Painting(ContentPack pack)
    {
        Check("paint: right and close as shares of overlap for Close, Normal and Loose (S3-paint: 60 % and 35 % at Normal)",
            StudyPaint.From(Nearness.Normal) == (0.60, 0.35) && StudyPaint.From(Nearness.Close).Right > 0.60 && StudyPaint.From(Nearness.Loose).Right < 0.60
            && StudyPaint.From(Nearness.Close).Close > 0.35 && StudyPaint.From(Nearness.Loose).Close < 0.35);
        HashSet<int> a = new(Enumerable.Range(0, 10)), b = new(Enumerable.Range(5, 10));
        Check("paint: the overlap by points: those in both, out of those in either; the same paint 1; none in common, or no paint, 0",
            Near(StudyPaint.Overlap(a, b), 5.0 / 15) && StudyPaint.Overlap(a, a) == 1 && StudyPaint.Overlap(a, new HashSet<int>(Enumerable.Range(50, 5))) == 0
            && StudyPaint.Overlap(a, new HashSet<int>()) == 0 && StudyPaint.Overlap(new HashSet<int>(), a) == 0);

        SurfaceGraph sheet = Sheet(10);
        HashSet<int> Block(int fromColumn, int toColumn) => new(Enumerable.Range(0, 100).Where(p => p % 10 >= fromColumn && p % 10 <= toColumn));
        // Columns 0 to 5 against columns 3 to 8: by area, the strip between columns 3 and 5 (2 wide) out of the strip between 0 and 8 (8 wide).
        double byArea = StudyPaint.Overlap(sheet, Block(0, 5), Block(3, 8));
        Check($"paint: the overlap by area on the scan's surface: the triangles painted in both, out of those painted in either ({byArea:0.000})",
            Near(byArea, 2.0 / 8) && StudyPaint.Overlap(sheet, Block(0, 5), Block(0, 5)) == 1 && StudyPaint.Overlap(sheet, Block(0, 2), Block(6, 8)) == 0);
        Check("paint: paint that covers no whole triangle is compared by its points",
            Near(StudyPaint.Overlap(sheet, new HashSet<int> { 0, 22 }, new HashSet<int> { 0, 44 }), 1.0 / 3));

        Annotation brush = new() { Kind = AnnotationKind.Brush, Painted = Measure.ToRuns(Block(0, 2)), PaintedOf = 100 };
        Annotation stale = new() { Kind = AnnotationKind.Brush, Painted = Measure.ToRuns(Block(0, 2)), PaintedOf = 99 };
        Annotation area = new() { Kind = AnnotationKind.Area, Start = new double[] { 4, 4, 0 }, Radius = 1.1 };
        Annotation areaByEdge = new() { Kind = AnnotationKind.Area, Start = new double[] { 4, 4, 0 }, Stop = new double[] { 5.1, 4, 0 } };
        HashSet<int> reach = StudyPaint.PointsOf(area, sheet);
        Check("paint: the right area of a brush mark is its paint (none when it was painted on another version of the scan); of an area, everything within its reach of its centre along the surface",
            StudyPaint.PointsOf(brush, sheet).SetEquals(Block(0, 2)) && StudyPaint.PointsOf(stale, sheet).Count == 0
            && reach.SetEquals(new[] { 44, 43, 45, 34, 54 }) && StudyPaint.PointsOf(areaByEdge, sheet).SetEquals(reach)
            && StudyPaint.PointsOf(new Annotation { Kind = AnnotationKind.Point }, sheet).Count == 0);
        Check("paint: marked by the overlap; the answer and the rule in words",
            StudyPaint.Mark(0.6, 0.6, 0.35) == AnswerMark.Right && StudyPaint.Mark(0.59, 0.6, 0.35) == AnswerMark.Close && StudyPaint.Mark(0.34, 0.6, 0.35) == AnswerMark.Wrong
            && StudyPaint.Words(AnswerMark.Close, 0.484) == "Close: your paint and the right area overlap by 48 %." && StudyPaint.Rule(0.6, 0.35) == "Right from 60 %, close from 35 %.");

        StudyScan hip = Scan(pack, "hip_bone_r", "p1", features: new[]
        {
            Feature("a1", "Iliac crest", AnnotationKind.Line), Feature("a2", "Lunate surface", AnnotationKind.Brush), Feature("a3", "Ischial spine"),
            Feature("a4", "Acetabular fossa", AnnotationKind.Area), new Annotation { Id = "a5", Name = "Empty paint", Kind = AnnotationKind.Brush, Study = true },
        });
        StudyOptions loose = Only("paint");
        loose.Choice("paint").Near = Nearness.Loose;
        List<Question> paints = StudyBuilder.Available(pack, new[] { hip }, loose, new Random(1));
        Question lunate = paints.First(q => q.Answer == "Lunate surface");
        Check("paint: asked of features marked as an area or with the brush (not points or lines, nor a brush mark with no paint); the landmark's key with the skill paint; the figures follow near enough",
            paints.Count == 2 && paints.All(q => q.Kind == QuestionKind.PaintFeature && q.Mode == AnswerMode.OnBone) && lunate.Key == "landmark:hip_bone.lunate_surface:paint"
            && lunate.Prompt == "Paint it on the bone: Lunate surface" && lunate.RightFrom == 0.5 && lunate.CloseFrom == 0.25 && lunate.Thing == "Lunate surface: painted");

        StudyProgress progress = new();
        StudySession session = new(paints, progress, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
        AnswerMark first = session.AnswerPaint(0.3);
        string words = session.LastAnswer!.Advice;
        session.Next();
        AnswerMark second = session.AnswerPaint(0.2);
        Check("paint: answered: marked against the question's own figures (loose: close from 25 %); the overlap and its words kept",
            first == AnswerMark.Close && second == AnswerMark.Wrong && words == "Close: your paint and the right area overlap by 30 %." && session.Right == 0
            && session.Answers[0].Share == 0.3 && progress.Items.Count == 2);
    }

    // ---- Label the bone (L-12).
    private static void Labelling(ContentPack pack)
    {
        string[] marked = { "Head of humerus", "Greater tubercle", "Lesser tubercle", "Deltoid tuberosity", "Capitulum of humerus", "Trochlea of humerus", "Medial epicondyle of humerus",
            "Lateral epicondyle of humerus", "Radial groove", "Coronoid fossa" };
        StudyScan humerus = Scan(pack, "humerus_l", "h1", features: marked.Select((name, i) => Feature("f" + i, name)).Append(Feature("f99", "Head of humerus")).ToArray());
        Question label = StudyBuilder.Available(pack, new[] { humerus }, Only("label"), new Random(4)).Single();
        HashSet<string> pinNames = new(label.Pins.Select(p => p.Name));
        List<string> spare = label.Bank.Where(n => !pinNames.Contains(n)).ToList();
        Check("label: up to eight numbered pins on one scan, one for each name marked on it, numbered from 1; a name marked twice is one pin with both places",
            label.Kind == QuestionKind.LabelBone && label.Pins.Count == 8 && label.Pins.Select(p => p.Number).SequenceEqual(Enumerable.Range(1, 8)) && pinNames.Count == 8
            && pinNames.All(marked.Contains) && label.Pins.All(p => p.FeatureIds.Count >= 1) && label.Mode == AnswerMode.Bank && label.Key == "label:humerus"
            && label.Pins.Where(p => p.Name == "Head of humerus").All(p => p.FeatureIds.SequenceEqual(new[] { "f0", "f99" })));
        Check($"label: the bank holds the pins' names and two that belong to no pin, in the alphabet's order; the two are not marked on this scan ({string.Join(", ", spare)})",
            label.Bank.Count == 10 && spare.Count == 2 && label.Bank.SequenceEqual(label.Bank.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)) && spare.All(n => !marked.Contains(n)));
        Check("label: each pin keeps its own key: its landmark's with the skill label",
            label.Pins.All(p => p.Key == StudyBuilder.FeatureKey(pack, humerus.Bone, p.Name, "label") && p.Key.EndsWith(":label") && p.RightId == StudyNames.FeatureId(pack, humerus.Bone, p.Name))
            && label.Pins.Any(p => p.Key.StartsWith("landmark:humerus.")));
        bool numbersVary = Enumerable.Range(0, 20).Select(seed => StudyBuilder.Available(pack, new[] { humerus }, Only("label"), new Random(seed)).Single().Pins[0].Name).Distinct().Count() > 3;
        Check("label: which names are pinned, and their numbers, change from one time to the next", numbersVary);

        StudyOptions four = Only("label");
        four.Choice("label").Pins = 4;
        four.Choice("label").Answer = AnswerMode.Typed;
        Question small = StudyBuilder.Available(pack, new[] { humerus }, four, new Random(4)).Single();
        StudyScan two = Scan(pack, "humerus_l", "h2", features: new[] { Feature("g1", "Radial groove"), Feature("g2", "Coronoid fossa") });
        StudyScan one = Scan(pack, "humerus_l", "h3", features: new[] { Feature("g1", "Radial groove") });
        Question pair = StudyBuilder.Available(pack, new[] { two }, Only("label"), new Random(4)).Single();
        Check("label: up to four pins when chosen; typed when chosen; a scan with two names makes a question of two pins (its bank filled from the bone's other landmarks); one name, none",
            small.Pins.Count == 4 && small.Mode == AnswerMode.Typed && pair.Pins.Count == 2 && pair.Bank.Count == 4
            && StudyBuilder.Available(pack, new[] { one }, Only("label"), new Random(4)).Count == 0);
        Check("label: what it asks, in words (S3-label)",
            StudyLabel.Asks(label, "humerus") == "Eight pins on a humerus. Pick a pin, then its name. Two of the names belong to no pin."
            && StudyLabel.Asks(small, "ulna") == "Four pins on an ulna. Pick a pin, then type its name."
            && StudyLabel.Asks(new Question(pair) { Mode = AnswerMode.Place }, "humerus") == "Two names to place on a humerus. Pick a name, then click its place on the bone.");

        LabelPin pin = label.Pins[0];
        PinAnswer picked = StudyLabel.FromBank(pin, pin.Name.ToUpperInvariant()), other = StudyLabel.FromBank(pin, label.Pins[1].Name), none = StudyLabel.FromBank(pin, "");
        Check("label: a pin named from the bank is right when it is given its own name; left without a name, missed",
            picked.Right && picked.Mark == AnswerMark.Right && !other.Right && other.Mark == AnswerMark.Wrong && !none.Right && none.Advice == "Left without a name.");
        List<NameEntry> names = StudyNames.FeaturesOf(pack, humerus.Bone, new[] { humerus });
        LabelPin groove = label.Pins.Concat(small.Pins).FirstOrDefault(p => p.Name == "Radial groove") ?? pair.Pins.First(p => p.Name == "Radial groove");
        PinAnswer typed = StudyLabel.Typed(groove, "radial groove", names, Spelling.Close), slip = StudyLabel.Typed(groove, "radial grove", names, Spelling.Close);
        PinAnswer refused = StudyLabel.Typed(groove, "radial grove", names, Spelling.Exact), wrong = StudyLabel.Typed(groove, "coronoid fossa", names, Spelling.Close);
        Check("label: a pin's name typed is judged by the answer matcher with the session's spelling: a slip accepted is close and right, refused under Exact; another name is wrong",
            typed.Right && typed.Mark == AnswerMark.Right && slip.Right && slip.Mark == AnswerMark.Close && slip.Advice.Length > 0 && !refused.Right && refused.Mark == AnswerMark.Close
            && !wrong.Right && wrong.Mark == AnswerMark.Wrong);
        PinAnswer onIt = StudyLabel.Placed(pin, 3, 100, 0.08), nearIt = StudyLabel.Placed(pin, 12, 100, 0.08), farOff = StudyLabel.Placed(pin, 40, 100, 0.08);
        Check("label: a name put in its place is marked as find it is: on it, close within twice the distance allowed, or wrong",
            onIt.Right && nearIt.Mark == AnswerMark.Close && !nearIt.Right && Near(nearIt.Off, 1.5) && farOff.Mark == AnswerMark.Wrong);
        PinAnswer Right(int n) => new() { Number = n, Right = true, Mark = AnswerMark.Right };
        PinAnswer Wrong(int n) => new() { Number = n, Mark = AnswerMark.Wrong };
        Check("label: the question as a whole: right when every pin is, close when at least half are, otherwise wrong; in words",
            StudyLabel.MarkOf(new[] { Right(1), Right(2) }) == AnswerMark.Right && StudyLabel.MarkOf(new[] { Right(1), Wrong(2) }) == AnswerMark.Close
            && StudyLabel.MarkOf(new[] { Right(1), Wrong(2), Wrong(3) }) == AnswerMark.Wrong && StudyLabel.MarkOf(Array.Empty<PinAnswer>()) == AnswerMark.Wrong
            && StudyLabel.Words(new[] { Right(1), Wrong(2), Right(3) }) == "2 of 3 pins right." && StudyLabel.Words(new[] { Right(1), Right(2), Right(3) }) == "All 3 pins right."
            && StudyLabel.Words(new[] { Right(1), Right(2) }) == "Both pins right.");

        StudyProgress progress = new();
        StudySession session = new(new[] { label, pair }, progress, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
        // Six pins named rightly, one wrongly, one left out.
        List<PinAnswer> given = label.Pins.Take(6).Select(p => StudyLabel.FromBank(p, p.Name)).Append(StudyLabel.FromBank(label.Pins[6], label.Pins[7].Name)).ToList();
        AnswerMark mark = session.AnswerLabels(given);
        StudyAnswer answer = session.LastAnswer!;
        Check("label: answered: one question in the session, close with six of eight; a pin not answered is missed; the words say how many",
            mark == AnswerMark.Close && session.Asked == 1 && session.Right == 0 && answer.Pins.Count == 8 && answer.Pins.Count(p => p.Right) == 6
            && !answer.Pins[7].Right && answer.Advice == "6 of 8 pins right." && progress.AnswersOn("2026-12-06") == 1);
        Check("label: each pin keeps its own result under its own key, so that one missed comes back by itself; the question is kept too",
            label.Pins.Take(6).All(p => progress.Items[p.Key].Right == 1 && progress.Items[p.Key].Name == p.Name + ": labelled")
            && progress.Items[label.Pins[6].Key].Right == 0 && progress.Items[label.Pins[7].Key].Asked == 1 && progress.Items[label.Pins[7].Key].Right == 0
            && progress.Items["label:humerus"].Asked == 1 && progress.Items["label:humerus"].Right == 0 && progress.Items["label:humerus"].Name == "Humerus: labelled"
            && progress.IsDue(label.Pins[6].Key, "2026-12-07"));
        session.Next();
        AnswerMark all = session.AnswerLabels(pair.Pins.Select(p => StudyLabel.FromBank(p, p.Name)).ToList(), seconds: 500);
        Check("label: every pin right is right, and good however long it took", all == AnswerMark.Right && session.Right == 1 && session.LastAnswer!.Rating == Rating.Good);
        Check("label: a labelled bone takes its pins' time in the planner's estimate",
            StudyPlanner.SecondsFor(label, new StudyOptions()) == 64 && StudyPlanner.SecondsFor(small, new StudyOptions()) == 48 && StudyPlanner.SecondsFor(pair, new StudyOptions()) == 20);
    }

    // ---- Mystery bone (L-17).
    private static void Mystery(ContentPack pack)
    {
        Check("mystery: three or four looks, the first very close and the last the whole bone, each showing more than the one before",
            StudyMystery.Shares(4).Count == 4 && StudyMystery.Shares(3).Count == 3 && StudyMystery.Shares(4)[^1] == 1 && StudyMystery.Shares(3)[^1] == 1
            && StudyMystery.Shares(4).Zip(StudyMystery.Shares(4).Skip(1)).All(p => p.First < p.Second) && StudyMystery.Shares(4)[0] <= 1.0 / 6);
        Check("mystery: the look decides how soon it comes back: the first easy, the last hard, between good (D-250)",
            StudyMystery.RatingAt(1, 4) == Rating.Easy && StudyMystery.RatingAt(2, 4) == Rating.Good && StudyMystery.RatingAt(3, 4) == Rating.Good && StudyMystery.RatingAt(4, 4) == Rating.Hard
            && StudyMystery.RatingAt(3, 3) == Rating.Hard);

        StudyScan hip = Scan(pack, "hip_bone_r", "p1");
        StudyOptions options = Only("mystery");
        options.Choice("bone").Answer = AnswerMode.Choices;
        Question mystery = StudyBuilder.Available(pack, new[] { hip }, options, new Random(2)).Single();
        Check("mystery: its own key; a part very close with the looks to draw back through; answered as which bone is",
            mystery.Kind == QuestionKind.MysteryBone && mystery.Key == "mystery:hip_bone" && mystery.Part is { Closeness: PartCloseness.VeryClose } && mystery.Looks.SequenceEqual(StudyMystery.Shares(4))
            && mystery.Mode == AnswerMode.Choices && mystery.Choices.Count == 4 && mystery.Prompt == "Which bone is this part of?" && mystery.Thing == "Hip bone: as a mystery bone");
        options.Choice("mystery").Looks = 3;
        options.Choice("bone").Answer = AnswerMode.Climb;
        Question three = StudyBuilder.Build(pack, new[] { hip }, options, new Random(2)).Single();
        Check("mystery: three looks when chosen; with which bone on Climb it is answered from four choices and does not climb",
            three.Looks.Count == 3 && three.Mode == AnswerMode.Choices && !three.Climbs && three.Choices.Count == 4);

        StudyProgress progress = new();
        Question Again(string key) => new(mystery) { Key = key };
        StudySession session = new(new[] { mystery, Again("mystery:b"), Again("mystery:c"), Again("mystery:d") }, progress, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
        bool startsClose = session.Look == 1 && Near(session.LookShare, 1.0 / 8);
        session.AnswerChoice(mystery.Correct, seconds: 20);
        Rating atFirst = session.LastAnswer!.Rating;
        int lookKept = session.LastAnswer!.Look;
        bool noMore = !session.DrawBack();
        session.Next();
        bool back = session.Look == 1 && session.DrawBack() && session.Look == 2 && Near(session.LookShare, 0.25);
        session.AnswerChoice(mystery.Correct, seconds: 2);
        Rating atSecond = session.LastAnswer!.Rating;
        session.Next();
        session.DrawBack(); session.DrawBack(); session.DrawBack();
        bool wholeBone = session.Look == 4 && session.LookShare == 1 && !session.DrawBack();
        session.AnswerChoice(mystery.Correct, seconds: 2);
        Rating atLast = session.LastAnswer!.Rating;
        session.Next();
        session.DrawBack();
        session.AnswerChoice((mystery.Correct + 1) % 4);
        Check("mystery: it starts at the closest look; Draw back shows more, look by look, until the whole bone is in view; not once it is answered",
            startsClose && noMore && back && wholeBone);
        Check("mystery: right at any look counts as right; named at the first look it is easy, at the last hard, between good, whatever the time taken; the look is kept",
            atFirst == Rating.Easy && atSecond == Rating.Good && atLast == Rating.Hard && lookKept == 1 && session.Right == 3 && session.Answers[2].Look == 4);
        Check("mystery: a wrong answer ends it: missed, to come back soon",
            !session.LastAnswer!.Right && session.LastAnswer!.Rating == Rating.Again && session.LastAnswer!.Look == 2 && progress.Items["mystery:d"].Right == 0);
        StudySession hinted = new(new[] { new Question(mystery) { Hint = "In the region: Lower limb" } }, new StudyProgress(), "2026-12-06");
        hinted.UseHint();
        hinted.AnswerChoice(mystery.Correct);
        Check("mystery: named at the first look after a hint, it is hard, as any answer helped by a hint", hinted.LastAnswer!.Rating == Rating.Hard);
        StudySession skipping = new(new[] { mystery, Again("mystery:b") }, new StudyProgress(), "2026-12-06", options: new StudyOptions());
        skipping.DrawBack();
        bool skipped = skipping.Skip();
        Check("mystery: a skipped question starts again from its closest look when it comes back", skipped && skipping.Look == 1);
    }

    // ---- Climb (L-15).
    private static void Climbing(ContentPack pack)
    {
        Check("climb: four rungs: 2 choices, 4 choices, every name, typed; a feature's start from 4 choices",
            new[] { 0, 1, 2, 3 }.Select(StudyClimb.Title).SequenceEqual(new[] { "2 choices", "4 choices", "Every name", "Typed" })
            && new[] { 0, 1, 2, 3 }.Select(StudyClimb.ModeOf).SequenceEqual(new[] { AnswerMode.Choices, AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed })
            && StudyClimb.FloorOf(QuestionKind.NameBone) == 0 && StudyClimb.FloorOf(QuestionKind.PartOfBone) == 0 && StudyClimb.FloorOf(QuestionKind.NameFeature) == 1);
        Check("climb: right goes up one rung, a miss comes down one, never off the ladder nor below a thing's lowest rung",
            StudyClimb.After(0, true, 0) == 1 && StudyClimb.After(2, true, 0) == 3 && StudyClimb.After(3, true, 0) == 3 && StudyClimb.After(2, false, 0) == 1
            && StudyClimb.After(0, false, 0) == 0 && StudyClimb.After(1, false, 1) == 1 && StudyClimb.After(2, false, 1) == 1);

        StudyScan hip = Scan(pack, "hip_bone_r", "p1", features: new[] { Feature("a1", "Iliac crest"), Feature("a2", "Ischial spine"), Feature("a3", "Iliac fossa"), Feature("a4", "Ischial tuberosity") });
        StudyOptions options = Only("bone");
        options.Choice("bone").Answer = AnswerMode.Climb;
        StudyProgress progress = new();
        StudyContext today = new() { Day = "2026-12-06" };
        Question first = StudyBuilder.Build(pack, new[] { hip }, options, new Random(5), progress, context: today).Single();
        Check("climb: a bone never met on Climb starts from two choices: the right one and one other, in the order they stood in",
            first.Climbs && first.Rung == 0 && first.Mode == AnswerMode.Choices && first.Choices.Count == 2 && first.Choices[first.Correct] == "Hip bone"
            && first.ChoicesInFull.Count == 4 && first.ChoicesInFull[first.CorrectInFull] == "Hip bone" && first.ChoicesInFull.Contains(first.Choices[1 - first.Correct])
            && StudyClimb.RungsOf(first).SequenceEqual(new[] { 0, 1, 2, 3 }));
        Check("climb: the line under the strip, for something new on the ladder", StudyClimb.Note(first, null) == "Climbing: new on the ladder, so this bone starts from two.");

        // Answered rightly three times, then missed: 2 choices, 4 choices, every name, typed, and down to every name.
        List<string> ways = new();
        List<string> notes = new();
        for (int round = 0; round < 5; round++)
        {
            Question question = StudyBuilder.Build(pack, new[] { hip }, options, new Random(5 + round), progress, context: today).Single();
            ways.Add($"{question.Rung}:{question.Mode}:{question.Choices.Count}");
            notes.Add(StudyClimb.Note(question, progress.Items.GetValueOrDefault(question.Key)));
            StudySession session = new(new[] { question }, progress, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
            if (round == 3) session.AnswerTyped("scapula", StudyNames.Bones(pack));
            else if (question.Mode == AnswerMode.Choices) session.AnswerChoice(question.Correct);
            else if (question.Mode == AnswerMode.EveryName) session.AnswerName(question.RightId);
            else session.AnswerTyped("hip bone", StudyNames.Bones(pack));
        }
        Check($"climb: right moves a bone up a rung each time (2 choices, 4 choices, every name, typed); a miss brings it down one ({string.Join(" ", ways)})",
            ways.SequenceEqual(new[] { "0:Choices:2", "1:Choices:4", "2:EveryName:4", "3:Typed:4", "2:EveryName:4" }));
        Check($"climb: the line under the strip says how it went the last time ({string.Join(" | ", notes)})",
            notes[1] == "Climbing: you had this bone right from two last time." && notes[3] == "Climbing: you had this bone right from every name last time."
            && notes[4] == "Climbing: you missed this bone typed last time, so it is a rung down.");
        Check("climb: the rung is kept with the person's results, in their file",
            progress.Items["bone:hip_bone"] is { Climbed: true, Rung: 3, RungFrom: 2 } && progress.RungOf("bone:hip_bone", 0) == 3 && progress.RungOf("bone:femur", 0) == 0 && progress.RungOf("bone:femur", 1) == 1);

        StudyProgress top = new();
        top.Climb("bone:hip_bone", 3, 3);
        Question atTop = StudyBuilder.Build(pack, new[] { hip }, options, new Random(5), top, context: today).Single();
        Check("climb: at the top it is asked typed, and says so", atTop.Mode == AnswerMode.Typed && StudyClimb.Note(atTop, top.Items["bone:hip_bone"]) == "Climbing: at the top. You had this bone right typed last time.");

        StudyProgress practice = new();
        practice.Climb("bone:hip_bone", 1, 2);
        Question onTwo = StudyBuilder.Build(pack, new[] { hip }, options, new Random(5), practice, context: today).Single();
        StudySession missing = new(new[] { onTwo, new Question(onTwo) { Key = "bone:b" }, new Question(onTwo) { Key = "bone:c" } }, practice, "2026-12-06", options: new StudyOptions());
        missing.AnswerName("scapula");
        Question again = missing.Questions.First(q => q.Repeat);
        Check("climb: a bone missed is asked again later in the session a rung down (from four choices after every name), and kept a rung down",
            onTwo.Mode == AnswerMode.EveryName && again.Rung == 1 && again.Mode == AnswerMode.Choices && again.Choices.Count == 4 && practice.Items["bone:hip_bone"].Rung == 1);
        StudySession notKept = new(new[] { onTwo }, practice, "2026-12-06", options: new StudyOptions { CountResults = false });
        notKept.AnswerName(onTwo.RightId);
        Check("climb: in practice (results not counted) the rung does not move", practice.Items["bone:hip_bone"].Rung == 1);

        StudyOptions features = Only("feature");
        features.Choice("feature").Answer = AnswerMode.Climb;
        List<Question> named = StudyBuilder.Build(pack, new[] { hip }, features, new Random(5), new StudyProgress(), context: today);
        Check("climb: a feature starts from four choices, its lowest rung; its strip has three rungs",
            named.Count == 4 && named.All(q => q.Climbs && q.Rung == 1 && q.RungFloor == 1 && q.Mode == AnswerMode.Choices && q.Choices.Count == 4)
            && StudyClimb.RungsOf(named[0]).SequenceEqual(new[] { 1, 2, 3 }) && StudyClimb.Note(named[0], null) == "Climbing: new on the ladder, so this feature starts from four.");
        StudyScan lonely = Scan(pack, "zygomatic_l", "z2", features: new[] { Feature("a1", "Infraorbital foramen") });
        Question alone = StudyBuilder.Build(pack, new[] { lonely }, features, new Random(5), new StudyProgress(), context: today).Single();
        Check("climb: a feature with nothing else to choose from starts from every name", alone.Climbs && alone.Rung == 2 && alone.Mode == AnswerMode.EveryName && alone.RungFloor == 2);

        StudyOptions parts = Only("part");
        parts.Choice("bone").Answer = AnswerMode.Climb;
        StudyProgress partly = new();
        partly.Climb("bone:hip_bone", 2, 3);
        Question part = StudyBuilder.Build(pack, new[] { hip }, parts, new Random(5), partly, context: today).Single();
        Check("climb: a part of a bone follows which bone onto Climb, on its own rung (the bone's rung is the bone's)", part.Climbs && part.Key == "part:hip_bone" && part.Rung == 0 && part.Choices.Count == 2);

        StudyOptions sided = Only("bone");
        sided.Choice("bone").Answer = AnswerMode.Climb;
        sided.Choice("bone").Side = SideAsked.WhenSure;
        StudyScan sure = Scan(pack, "hip_bone_r", "p9", SideBasis.StatedBySource);
        StudyProgress withSide = new();
        Question both = StudyBuilder.Build(pack, new[] { sure }, sided, new Random(5), withSide, context: today).Single();
        StudySession sideSession = new(new[] { both }, withSide, "2026-12-06", options: new StudyOptions { AskMissedAgain = false });
        sideSession.AnswerChoice(both.Correct, Side.Left);
        Check("climb: with the side asked too, the rung follows the name: the right bone with the wrong side still climbs",
            both.SideAsked && !sideSession.LastRight && withSide.Items["bone:hip_bone"].Rung == 1 && withSide.Items["side:hip_bone"].Right == 0);

        Check("climb: a question that does not climb is left as it is; a saved session on Climb says so in its line",
            StudyClimb.Place(new Question { Mode = AnswerMode.Typed }, 0).Mode == AnswerMode.Typed && StudyPlanner.Describe(pack, options).Contains("Climb")
            && !StudyPlanner.Describe(pack, Only("bone")).Contains("Climb"));
        StudyProgress read = new();
        read.Climb("bone:hip_bone", 1, 2);
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bones-climb-" + Guid.NewGuid().ToString("N") + ".json");
        read.Save(path);
        StudyProgress loaded = StudyProgress.Load(path, out string problem);
        System.IO.File.Delete(path);
        Check("climb: the rung is written to the results file and read back", problem.Length == 0 && loaded.Items["bone:hip_bone"] is { Climbed: true, Rung: 2, RungFrom: 1 });
    }

    // ---- A bone's side, straight after it is put in position.
    private static void SideAfter(ContentPack pack)
    {
        StudyScan set = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource, setUp: true);
        StudyScan other = Scan(pack, "hip_bone_l", "p2", SideBasis.StatedBySource);
        StudyOptions options = new() { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kind.Id is "bone" or "side" or "orient";
        bool always = Enumerable.Range(0, 30).All(seed =>
        {
            List<Question> session = StudyBuilder.Build(pack, new[] { set, other }, options, new Random(seed));
            int orient = session.FindIndex(q => q.Kind == QuestionKind.OrientBone), side = session.FindIndex(q => q.Kind == QuestionKind.SideOfBone), bone = session.FindIndex(q => q.Kind == QuestionKind.NameBone);
            return session.Count == 3 && bone < orient && side == orient + 1 && session[side].SpecimenId == "p1" && session[side].Follows == "orient:hip_bone" && session[orient].Follows == "";
        });
        Check("side after: with which side on, the bone's side is asked straight after it is put in position, on the same scan (also when another scan of the bone could have asked it), after the bone was named", always);

        StudyScan unsure = Scan(pack, "humerus_l", "h1", SideBasis.ReadFromScan, setUp: true);
        List<Question> noSide = StudyBuilder.Build(pack, new[] { unsure }, options, new Random(1));
        Check("side after: no side is asked of a scan whose side is not sure; the bone is still put in position",
            noSide.Count == 2 && noSide.Any(q => q.Kind == QuestionKind.OrientBone) && noSide.All(q => q.Follows == ""));
        options.Sides = false;
        Check("side after: nor when which side is off", StudyBuilder.Build(pack, new[] { set }, options, new Random(1)).All(q => q.Kind != QuestionKind.SideOfBone));

        StudyOptions mystery = new() { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) mystery.Choice(kind.Id).On = kind.Id is "side" or "mystery";
        List<Question> piece = StudyBuilder.Build(pack, new[] { other, set }, mystery, new Random(1));
        Check("side after: where the bone is not put in position, its side follows the mystery bone, on the same scan",
            piece.Count == 2 && piece[0].Kind == QuestionKind.MysteryBone && piece[1].Kind == QuestionKind.SideOfBone && piece[1].SpecimenId == piece[0].SpecimenId && piece[1].Follows == "mystery:hip_bone");

        Question lead = new() { Kind = QuestionKind.OrientBone, Key = "orient:hip_bone", SpecimenId = "p1" };
        Question sideQuestion = new() { Kind = QuestionKind.SideOfBone, Key = "side:hip_bone", SpecimenId = "p1", Choices = new[] { "Left", "Right" }, Correct = 1, Follows = "orient:hip_bone" };
        StudySession missed = new(new[] { lead, sideQuestion, new Question { Key = "x1" }, new Question { Key = "x2" }, new Question { Key = "x3" }, new Question { Key = "x4" } },
            new StudyProgress(), "2026-12-06", options: new StudyOptions());
        missed.AnswerOrient(5);
        missed.Next();
        missed.AnswerChoice(0);
        Question repeat = missed.Questions.First(q => q.Repeat);
        Check("side after: counted as a question of its own; asked again after a miss it stands by itself", missed.Asked == 2 && missed.Right == 1 && repeat.Kind == QuestionKind.SideOfBone && repeat.Follows == "");
    }

    // ---- The planner's count with the new kinds.
    private static void Counting(ContentPack pack)
    {
        StudyScan hip = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource, setUp: true, features: new[]
        {
            Feature("a1", "Iliac crest", AnnotationKind.Line), Feature("a2", "Lunate surface", AnnotationKind.Brush), Feature("a3", "Ischial spine"), Feature("a4", "Acetabular fossa", AnnotationKind.Area),
        });
        StudyScan humerus = Scan(pack, "humerus_l", "h1");
        StudyOptions options = new() { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kind.OnTheBone;
        StudyCount count = StudyPlanner.Count(pack, new[] { hip, humerus }, options);
        Dictionary<string, int> byKind = count.Kinds.ToDictionary(k => k.Kind.Id, k => k.Count);
        Check($"on the bone count: every kind has its line; each counts what it could ask: one scan set up, one line, two areas, one scan with several marks, two scans ({count.ByKind})",
            count.Kinds.Count == StudyKinds.All.Count && count.Kinds.Count(k => !k.Kind.BeyondNames) == 12 && byKind["orient"] == 1 && byKind["trace"] == 1 && byKind["paint"] == 2 && byKind["label"] == 1 && byKind["mystery"] == 2
            && count.Questions == 7 && count.ByKind == "1 put it in position · 1 trace it · 2 paint it · 1 label the bone · 2 mystery bone");
        StudyCount bare = StudyPlanner.Count(pack, new[] { humerus }, options);
        Check("on the bone count: a kind that cannot be asked says what it needs",
            bare.Kinds.First(k => k.Kind.Id == "orient").Why == "Only scans whose views are set up: none yet." && bare.Kinds.First(k => k.Kind.Id == "trace").Why.Contains("marked with a line")
            && bare.Kinds.First(k => k.Kind.Id == "paint").Why.Contains("area or with the brush") && bare.Kinds.First(k => k.Kind.Id == "label").Why.Contains("two named landmarks")
            && bare.Kinds.First(k => k.Kind.Id == "mystery").Count == 1 && bare.Questions == 1);
        StudyOptions quick = new();
        StudyCount asBefore = StudyPlanner.Count(pack, new[] { hip, humerus }, quick);
        Check("on the bone count: a new session asks what it asked before Stage 6 (none of the five)",
            asBefore.Kinds.Where(k => k.Kind.OnTheBone).All(k => !k.On) && StudyBuilder.Build(pack, new[] { hip, humerus }, quick, new Random(1)).All(q => !StudyKinds.Of(q.Kind).OnTheBone));
        List<Question> session = StudyBuilder.Build(pack, new[] { hip }, AllOn(), new Random(7));
        int At(QuestionKind kind) => session.FindIndex(q => q.Kind == kind);
        Check("on the bone order: on one bone: the mystery bone, a part and a section first; then the bone; put in position; its side; labelled; then its features one by one",
            At(QuestionKind.MysteryBone) < At(QuestionKind.NameBone) && At(QuestionKind.NameBone) < At(QuestionKind.OrientBone) && At(QuestionKind.SideOfBone) == At(QuestionKind.OrientBone) + 1
            && At(QuestionKind.SideOfBone) < At(QuestionKind.LabelBone) && session.FindLastIndex(q => q.Kind == QuestionKind.LabelBone) < session.FindIndex(q => StudyKinds.Of(q.Kind).Rank == 30));
        Check("on the bone results: Your results names how each was asked: which way up, mystery bone, label the bone; a landmark traced, painted, or as a pin",
            StudyResults.SkillOf("orient:humerus") == "which way up" && StudyResults.SkillOf("mystery:humerus") == "mystery bone" && StudyResults.SkillOf("label:humerus") == "label the bone"
            && StudyResults.SkillOf("landmark:hip_bone.iliac_crest:trace") == "trace it" && StudyResults.SkillOf("landmark:hip_bone.lunate_surface:paint") == "paint it"
            && StudyResults.SkillOf("own:humerus:a_mark:label") == "label it" && StudyTrace.Percent(0.856) == "86 %");
    }

    private static StudyOptions AllOn()
    {
        StudyOptions options = new() { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = true;
        return options;
    }
}
