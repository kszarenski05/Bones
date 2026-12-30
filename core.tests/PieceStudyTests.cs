// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Pieces;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Pieces and Refit, PC-3 (docs/PIECES-AND-SLICE-PLAN.md 3.2, 3.5): the
/// kind "which bone is this piece from?" (off at first, kept off the
/// planner's cards until page N1, counted by the planner when on, its key,
/// its view, its options, the study log's two columns, a mix-up); the
/// bones' ends in bones.json (read, checked, the humerus's and the second
/// rib's filled); and a piece's facts (the landmarks on it from the scan's
/// marks, which end it holds from a set-up made for the test, how telling
/// it is).
/// </summary>
public static class PieceStudyTests
{
    public static void Run(ContentPack pack)
    {
        Kind(pack);
        Log(pack);
        Ends(pack);
        Facts(pack);
    }

    private static StudyScan Scan(ContentPack pack, string bone, string id) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        SideBasis = SideBasis.StatedBySource,
    };

    private static StudyOptions Only(string kind)
    {
        StudyOptions options = new() { Length = 0 };
        foreach (StudyKind k in StudyKinds.All) options.Choice(k.Id).On = k.Id == kind;
        return options;
    }

    private static void Kind(ContentPack pack)
    {
        StudyKind piece = StudyKinds.ById("piece")!;
        Check("piece question: a kind of its own, \"Which bone is this piece from?\", answered as which bone is, after a slice in the list, its line in the planner waiting on page N1",
            piece.Kind == QuestionKind.PieceOfBone && piece.Title == "Which bone is this piece from?" && piece.AnswersLike == StudyKinds.Bone && piece.Skill == "piece"
            && StudyKinds.All.Select(k => k.Id).SkipWhile(id => id != "section").Skip(1).First() == "piece" && piece.WaitsOnPage == "N1"
            && StudyKinds.All.Count(k => k.WaitsOnPage.Length > 0) == 1 && !piece.CanClimb && !piece.OnTheBone && !piece.BeyondNames && StudyKinds.Of(QuestionKind.PieceOfBone) == piece);
        StudyOptions fresh = new();
        Check("piece question: off in a new session, as part of a bone and a slice are", !fresh.Pieces && !fresh.IsOn("piece") && !piece.OnAtFirst
            && fresh.Choice("piece").PieceCut == PieceWay.AcrossLength && fresh.Choice("piece").PieceCount == 3);

        StudyScan humerus = Scan(pack, "humerus_l", "h1"), hip = Scan(pack, "hip_bone_r", "p1");
        StudyOptions pieces = Only("piece");
        pieces.Choice("piece").PieceCount = 5;
        Question question = StudyBuilder.Available(pack, new[] { humerus }, pieces, new Random(4)).Single();
        Check($"piece question: its own key by the bone without its side, the scan cut across its length into the number chosen, one piece of them, from a seed ({question.Piece?.ToWord()} piece {question.Piece?.Number})",
            question.Kind == QuestionKind.PieceOfBone && question.Key == "piece:humerus" && question.Prompt == "Which bone is this piece from?" && question.Thing == "Humerus: from a piece"
            && question.RightId == "humerus" && question.Piece is { Way: PieceWay.AcrossLength, Pieces: 5, Seed: > 0, Number: >= 0 and < 5 } && question.Part == null && question.Cut == null
            && question.Mode == AnswerMode.EveryName);
        Question again = StudyBuilder.Available(pack, new[] { humerus }, pieces, new Random(4)).Single();
        HashSet<string> seeds = Enumerable.Range(0, 20).Select(s => StudyBuilder.Available(pack, new[] { humerus }, pieces, new Random(s)).Single().Piece!.ToWord()).ToHashSet();
        HashSet<int> numbers = Enumerable.Range(0, 60).Select(s => StudyBuilder.Available(pack, new[] { humerus }, pieces, new Random(s)).Single().Piece!.Number).ToHashSet();
        Check($"piece question: the same from the same seed; another seed, other cuts, and each of the pieces asked in turn ({seeds.Count} recipes in 20, pieces {string.Join(" ", numbers.OrderBy(n => n))})",
            again.Piece!.ToWord() == question.Piece!.ToWord() && again.Piece.Number == question.Piece.Number && seeds.Count >= 19 && numbers.SetEquals(Enumerable.Range(0, 5)));
        StudyOptions typed = Only("piece");
        typed.Choice("bone").Answer = AnswerMode.Typed;
        Check("piece question: answered as \"which bone\" is set", StudyBuilder.Available(pack, new[] { hip }, typed, new Random(1)).Single() is { Mode: AnswerMode.Typed, Key: "piece:hip_bone" });

        StudyCount none = StudyPlanner.Count(pack, new[] { humerus, hip }, new StudyOptions { Length = 0 });
        StudyCount counted = StudyPlanner.Count(pack, new[] { humerus, hip }, Only("piece"));
        KindCount line = counted.Kinds.Single(k => k.Kind.Id == "piece");
        Check($"piece question: counted by the planner, one for each bone; asked only when on ({line.Count}; {counted.Questions} asked: {counted.ByKind}; none asked when off)",
            line.Count == 2 && line.On && counted.Questions == 2 && counted.ByKind == "2 a piece"
            && none.Kinds.Single(k => k.Kind.Id == "piece") is { On: false, Count: 2 } && !StudyBuilder.Available(pack, new[] { humerus }, new StudyOptions(), new Random(1)).Any(q => q.Kind == QuestionKind.PieceOfBone));

        StudyOptions saved = Only("piece");
        saved.Choice("piece").PieceCount = 7;
        StudyOptions back = StudyOptions.FromText(saved.ToText());
        StudyOptions odd = StudyOptions.FromText(saved.ToText().Replace("\"pieceCount\": 7", "\"pieceCount\": 40").Replace("\"pieceCut\": \"across\"", "\"pieceCut\": \"sideways\""));
        Check("piece question: its choices kept with a session and read back; a number of pieces out of range or an unknown way put right",
            back.Pieces && back.Choice("piece").PieceCount == 7 && odd.Choice("piece").PieceCount == PieceRecipe.MostPieces && odd.Choice("piece").PieceCut == PieceWay.AcrossLength);

        PieceView view = new() { Way = PieceWay.AcrossLength, Pieces = 4, Seed = 271828, Number = 2 };
        Check("piece question: a piece's recipe as one word and back, refusing a word that is not one",
            view.ToWord() == "across 4 271828" && PieceView.FromWord(view.ToWord(), 2) is { Way: PieceWay.AcrossLength, Pieces: 4, Seed: 271828, Number: 2 }
            && PieceView.FromWord("across 4 271828", 4) == null && PieceView.FromWord("sideways 4 1", 0) == null && PieceView.FromWord("across 9 1", 0) == null && PieceView.FromWord("across x 1", 0) == null);
        Check("piece question: its results kept as \"a piece\" of the bone; a wrong bone named is a mix-up",
            StudyResults.SkillOf("piece:humerus") == "a piece" && StudyKeys.BoneOfKey("piece:humerus") == "humerus" && StudyPlanner.ShortName(QuestionKind.PieceOfBone) == "a piece"
            && StudyMixUps.IsBoneQuestion(QuestionKind.PieceOfBone));
    }

    private static void Log(ContentPack pack)
    {
        StudyOptions pieces = Only("piece");
        Question question = StudyBuilder.Available(pack, new[] { Scan(pack, "humerus_l", "h1") }, pieces, new Random(2)).Single();
        StudyAnswer answer = new() { Question = question, Given = "Femur", Mark = AnswerMark.Wrong, Rating = Rating.Again };
        string line = StudyLog.Line(answer, "s", DateTimeOffset.UnixEpoch, true);
        string[] cells = line.Split(',');
        Check($"piece question: the study log keeps its recipe and which piece, counted from 1, in two columns of their own at the end ({string.Join(",", cells.TakeLast(2))})",
            StudyLog.Columns.TakeLast(2).SequenceEqual(new[] { "piece recipe", "piece" }) && StudyLog.Columns.Length == StudyLog.ColumnsBeforePieces + 2
            && cells.Length == StudyLog.Columns.Length && cells[2] == "piece" && cells[^2] == question.Piece!.ToWord() && cells[^1] == (question.Piece.Number + 1).ToString()
            && PieceView.FromWord(cells[^2], int.Parse(cells[^1]) - 1) is { } made && made.ToWord() == question.Piece.ToWord() && made.Number == question.Piece.Number);

        string folder = Path.Combine(Path.GetTempPath(), "bones-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            string old = string.Join(",", StudyLog.Columns.Take(StudyLog.ColumnsBeforePieces)) + "\n" + "2026-12-01T10:00:00Z,s,bone,bone:femur,femur_l,f1,Which bone is this?,Femur,Femur,right,yes,good,3.0,no,,no,no\n";
            File.WriteAllText(StudyLog.PathIn(folder), old);
            StudyLog.Write(new StudySettings { StudyLog = true }, folder, "s", new[] { answer }, DateTimeOffset.UnixEpoch, true);
            string[] lines = File.ReadAllLines(StudyLog.PathIn(folder));
            string other = Path.Combine(folder, "other");
            Directory.CreateDirectory(other);
            File.WriteAllText(StudyLog.PathIn(other), "my own heading\n1,2\n");
            StudyLog.Write(new StudySettings { StudyLog = true }, other, "s", new[] { answer }, DateTimeOffset.UnixEpoch, true);
            string[] others = File.ReadAllLines(StudyLog.PathIn(other));
            Check("piece question: a log begun before the two columns keeps its lines, its heading brought up to date as the next answer is written; a heading not the log's own is left alone",
                lines.Length == 3 && lines[0] == string.Join(",", StudyLog.Columns) && lines[1] == old.Split('\n')[1] && lines[2] == line
                && others.Length == 3 && others[0] == "my own heading" && others[1] == "1,2");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }

    private static void Ends(ContentPack pack)
    {
        Bone? humerus = pack.BoneById("humerus_l"), humerusR = pack.BoneById("humerus_r"), rib = pack.BoneById("rib_2_l"), ribR = pack.BoneById("rib_2_r");
        Check("piece ends: the collection's humerus (proximal toward superior, distal) and second rib (sternal toward anterior, vertebral) have their ends in bones.json, both sides; no other bone yet",
            humerus?.Ends is { Toward: "superior", First: "proximal", Second: "distal", Direction: BodyDirection.Superior } && humerusR?.Ends?.First == "proximal"
            && rib?.Ends is { Toward: "anterior", First: "sternal", Second: "vertebral", Direction: BodyDirection.Anterior } && ribR?.Ends?.Second == "vertebral"
            && pack.Bones.Count(b => b.Ends != null) == 4);
        Check("piece ends: the collection's bones.json with its ends draws no error or warning about ends",
            !PackValidator.Validate(pack).Any(i => AboutEnds(i.Message)));

        string folder = Path.Combine(Path.GetTempPath(), "bones-ends-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyPack(pack.Directory, folder);
            string file = Path.Combine(folder, "bones.json");
            string text = File.ReadAllText(file)
                .Replace("\"toward\": \"superior\",\n        \"first\": \"proximal\"", "\"toward\": \"medial\",\n        \"first\": \"proximal\"")
                .Replace("\"first\": \"sternal\",\n        \"second\": \"vertebral\"", "\"first\": \"sternal\",\n        \"second\": \"Sternal\"");
            File.WriteAllText(file, text);
            LoadResult loaded = PackLoader.Load(folder);
            List<PackIssue> issues = loaded.Issues.ToList();
            Check($"piece ends: the validator refuses an end toward a way that is not the body's own, and two ends of one name ({issues.Count(i => AboutEnds(i.Message))} found)",
                issues.Count(i => i.Severity == IssueSeverity.Error && i.Message.Contains("toward 'medial'")) == 2
                && issues.Count(i => i.Severity == IssueSeverity.Error && i.Message.Contains("gives both its ends the name")) == 2);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }

    private static bool AboutEnds(string message) =>
        message.Contains("first end toward") || message.Contains("an end with no name") || message.Contains("both its ends") || message.Contains("has ends");

    private static void CopyPack(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string dir in new[] { "strings" })
        {
            Directory.CreateDirectory(Path.Combine(to, dir));
            foreach (string file in Directory.GetFiles(Path.Combine(from, dir))) File.Copy(file, Path.Combine(to, dir, Path.GetFileName(file)));
        }
    }

    private static void Facts(ContentPack pack)
    {
        // A tube 100 long and 10 across along z, stood for the left humerus, cut in three across its length.
        List<double[]> centres = Enumerable.Range(0, 21).Select(i => new double[] { 0, 0, 5.0 * i }).ToList();
        (float[] points, int[] triangles) = PieceTests.Tube(centres, 5, 24);
        PieceCutter cutter = new(points, triangles);
        PieceSet set = cutter.Cut(PieceRecipe.Of("tube", new PiecePlane(new double[] { 0, 0, 1 }, 33.3), new PiecePlane(new double[] { 0, 0, 1 }, 66.7)));
        Bone humerus = pack.BoneById("humerus_l")!;
        ModelOrientation upright = new() { Right = new double[] { 1, 0, 0 }, Anterior = new double[] { 0, 1, 0 }, Superior = new double[] { 0, 0, 1 } };
        ModelOrientation upsideDown = new() { Right = new double[] { -1, 0, 0 }, Anterior = new double[] { 0, 1, 0 }, Superior = new double[] { 0, 0, -1 } };

        int ringNear90 = 18 * 24, ringNear5 = 1 * 24;
        Annotation head = new() { Id = "m1", Kind = AnnotationKind.Area, Name = "Head of humerus", Start = new double[] { 5, 0, 90 }, Stop = new double[] { 5, 0, 95 } };
        Annotation sulcus = new() { Id = "m2", Kind = AnnotationKind.Line, Name = "intertubercular sulcus", Path = new List<double[]> { new double[] { 0, 5, 20 }, new double[] { 0, 5, 30 }, new double[] { 0, 5, 45 } } };
        Annotation painted = new() { Id = "m3", Kind = AnnotationKind.Brush, Name = "Capitulum", Painted = new List<int> { ringNear5, 24 }, PaintedOf = cutter.PointCount };
        Annotation stale = new() { Id = "m4", Kind = AnnotationKind.Brush, Name = "Trochlea", Painted = new List<int> { ringNear90, 24 }, PaintedOf = cutter.PointCount + 1 };
        Annotation measure = new() { Id = "m5", Kind = AnnotationKind.Distance, Name = "Greater tubercle", Path = new List<double[]> { new double[] { 5, 0, 80 }, new double[] { 5, 0, 99 } } };
        Annotation mine = new() { Id = "m6", Kind = AnnotationKind.Point, Name = "My own spot", Start = new double[] { 5, 0, 50 } };
        Annotation tubercle = new() { Id = "m7", Kind = AnnotationKind.Point, Name = "Greater tubercle", Start = new double[] { 0, -5, 85 } };
        Annotation headAgain = new() { Id = "m8", Kind = AnnotationKind.Point, Name = "Head of humerus", Start = new double[] { -5, 0, 60 } };
        Annotation lesser = new() { Id = "m9", Kind = AnnotationKind.Point, Name = "Lesser tubercle", Start = new double[] { 0, 5, 80 } };
        Annotation[] marks = { head, sulcus, painted, stale, measure, mine, tubercle, headAgain, lesser };

        List<PieceFacts> facts = PieceFacts.Of(pack, humerus, cutter, set, marks, upright);
        string Landmarks(int piece) => string.Join(" ", facts[piece].Landmarks.Select(l => l.Landmark.Split('.')[1] + (l.Whole ? "" : "~")));
        Check($"piece facts: a piece's landmarks from the scan's marks that stand for the catalogue's: an area, a point, paint, a line across a cut on both its pieces as part (bottom: {Landmarks(0)}; middle: {Landmarks(1)}; top: {Landmarks(2)})",
            set.Pieces.Count == 3 && facts.Count == 3 && facts.All(f => f.MarksKnown)
            && Landmarks(0) == "intertubercular_sulcus~ capitulum" && Landmarks(1) == "intertubercular_sulcus~ head" && Landmarks(2) == "head greater_tubercle lesser_tubercle");
        Check("piece facts: a mark that is a measurement, a name that is no landmark's, and paint made on another surface lie on no piece; a landmark is listed once on a piece, whole when one of its marks is",
            !facts.SelectMany(f => f.Landmarks).Any(l => l.Mark is "m4" or "m5" or "m6") && facts[2].Landmarks.Single(l => l.Landmark == "humerus.head") is { Mark: "m1", Whole: true }
            && facts[1].Landmarks.Single(l => l.Landmark == "humerus.head") is { Mark: "m8", Whole: true });
        Check($"piece facts: with the scan's views set up, the top piece holds the proximal end, the bottom the distal, the middle neither ({facts[0].EndWords}; {facts[1].EndWords}; {facts[2].EndWords})",
            facts.All(f => f.EndsKnown) && facts[2].Ends.SequenceEqual(new[] { "proximal" }) && facts[0].Ends.SequenceEqual(new[] { "distal" }) && facts[1].Ends.Count == 0
            && facts[2].EndWords == "the proximal end" && facts[1].EndWords == "between the ends");
        List<PieceFacts> turned = PieceFacts.Of(pack, humerus, cutter, set, marks, upsideDown);
        Check("piece facts: set up the other way up, the ends change pieces", turned[0].Ends.SequenceEqual(new[] { "proximal" }) && turned[2].Ends.SequenceEqual(new[] { "distal" }));
        List<PieceFacts> unset = PieceFacts.Of(pack, humerus, cutter, set, marks, null);
        Bone noEnds = new() { Id = "humerus_l", Kind = BoneKind.Bone, Side = Side.Left, Groups = humerus.Groups };
        List<PieceFacts> endless = PieceFacts.Of(pack, noEnds, cutter, set, marks, upright);
        PieceSet whole = cutter.Cut(PieceRecipe.Of("tube"));
        List<PieceFacts> one = PieceFacts.Of(pack, humerus, cutter, whole, Array.Empty<Annotation>(), upright);
        Check("piece facts: which end is not known without the scan's set-up or without the bone's ends; a scan left whole holds both",
            unset.All(f => !f.EndsKnown && f.Ends.Count == 0 && f.EndWords == "") && endless.All(f => !f.EndsKnown)
            && one.Single() is { EndsKnown: true, EndWords: "both ends", MarksKnown: false } && one.Single().Ends.SequenceEqual(new[] { "proximal", "distal" }));

        // The tube's triangles are large, so paint on it is kept on a finer surface beside it (D-317).
        SurfaceGraph marked = new SurfaceGraph(points, triangles).PrepareForMarks();
        PieceCutter markedCutter = new(marked.OfScan);
        Annotation Finely(string id, double z) => new() { Id = id, Kind = AnnotationKind.Brush, Name = z < 50 ? "Capitulum" : "Trochlea", Painted = Measure.ToRuns(marked.Reach(marked.NearestPoint(5, 0, z), 4)), PaintedOf = marked.PointCount };
        List<PieceFacts> finely = PieceFacts.Of(pack, humerus, markedCutter, markedCutter.Cut(PieceRecipe.Of("tube", new PiecePlane(new double[] { 0, 0, 1 }, 33.3), new PiecePlane(new double[] { 0, 0, 1 }, 66.7))),
            new[] { Finely("m10", 8), Finely("m11", 66.7) }, upright);
        Check($"piece facts: paint kept on a finer surface than the scan's own lies on the pieces it covers ({string.Join("; ", finely.Select(f => string.Join(" ", f.Landmarks.Select(l => l.Mark + (l.Whole ? "" : "~")))))})",
            marked.PointCount > points.Length / 3 * 10 && finely[0].Landmarks.Single() is { Mark: "m10", Whole: true } && finely[1].Landmarks.Single() is { Mark: "m11", Whole: false } && finely[2].Landmarks.Single() is { Mark: "m11", Whole: false });

        List<PieceFacts> order = PieceFacts.MostTellingFirst(facts);
        Check($"piece facts: how telling a piece is, from its size, its landmarks and an end: the top piece (three landmarks and an end) first, the middle (no end) last ({string.Join(", ", facts.Select(f => f.Telling.ToString("0.###")))})",
            order.Select(f => f.Piece).SequenceEqual(new[] { 2, 0, 1 }) && facts.All(f => f.Telling is > 0 and <= 1) && facts[1].Telling < facts[0].Telling);
        Check("piece facts: what is not known is left out of the weighing: with no marks and no set-up, a piece is as telling as it is large against the largest",
            PieceFacts.TellingOf(0.2, 0.4, 0, false, false, false) == 0.5 && PieceFacts.TellingOf(0.4, 0.4, 3, true, true, true) == 1
            && Math.Abs(PieceFacts.TellingOf(0.4, 0.4, 0, true, false, true) - 0.4) < 1e-12);
        Check("piece facts: nothing of the scan or its marks is changed",
            points.SequenceEqual(PieceTests.Tube(centres, 5, 24).Points) && head.Start[2] == 90 && painted.Painted.SequenceEqual(new[] { ringNear5, 24 }));
    }
}
