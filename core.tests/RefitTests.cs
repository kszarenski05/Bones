// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Import;
using Bones.Core.Pieces;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// The Refit board, PC-2 (docs/PIECES-AND-SLICE-PLAN.md, sections 3.4 and
/// 3.6): laying out without overlap, the same from the same seed; a piece
/// joins its mate at each "near enough" and not beyond; joining as seen
/// leaves out the depth and nothing else; a group moves as one; only mates
/// join; finished when all are one; match the faces; the score; best
/// results kept and read (in a temporary folder only).
/// </summary>
public static class RefitTests
{
    public static void Run(string packs)
    {
        Turns();
        LayingOut();
        JoiningAtEachNearness();
        JoiningAsSeen();
        GroupsAndMates();
        Finishing();
        MatchingFaces();
        Scores();
        BestKept();
        OnAScan(packs);
    }

    private static readonly double[] Sight = Unit(new[] { 0.3, -1, 0.2 });

    /// <summary>A closed tube 100 long and 10 across along z, cut square across at the given heights.</summary>
    private static PieceSet TubeIn(int seed, params double[] heights)
    {
        (float[] p, int[] t) = PieceTests.Tube(Enumerable.Range(0, 21).Select(i => new double[] { 0, 0, 5.0 * i }).ToList(), 5, 24);
        PiecePlane[] planes = heights.Select(h => new PiecePlane(new double[] { 0, 0, 1 }, h)).ToArray();
        return new PieceCutter(p, t).Cut(new PieceRecipe("tube", "given", planes.Length + 1, seed, 1, planes));
    }

    private static readonly PieceSet Three = TubeIn(1, 31.7, 67.3);

    /// <summary>A board at home (the scan whole, nothing joined) with piece 0 put far away, so that 1 and 2 can be tried alone.</summary>
    private static RefitBoard AtHome(Nearness near, bool turned = true)
    {
        RefitBoard board = new(Three, new RefitRules(turned, near));
        board.MoveBy(0, new double[] { 1000, 0, 0 });
        board.LetGo(0, null);
        return board;
    }

    private static PieceMate MateOf(PieceSet set, int a, int b) => set.Mates.First(m => (m.A == a && m.B == b) || (m.A == b && m.B == a));

    /// <summary>Turn a piece (about its group's middle) and then move it so the half of its face shared with a mate lies where it did.</summary>
    private static void TurnInPlace(RefitBoard board, int piece, PieceMate mate, double degrees)
    {
        double[] before = board.PoseOf(piece).Apply(mate.Middle);
        board.TurnBy(piece, RefitTurn.About(new double[] { 1, 0.4, 0 }, degrees * Math.PI / 180));
        board.MoveBy(piece, Minus(before, board.PoseOf(piece).Apply(mate.Middle)));
    }

    /// <summary>Bring a piece to a pose by the board's own turning and moving.</summary>
    private static void BringTo(RefitBoard board, int piece, RefitPose pose)
    {
        if (board.Rules.Turned) board.TurnBy(piece, board.PoseOf(piece).Turn.Back.Then(pose.Turn));
        board.MoveBy(piece, Minus(pose.Apply(board.Set.Pieces[piece].Middle), board.WhereIs(piece)));
    }

    private static bool Same(RefitPose a, RefitPose b, double within = 1e-9) =>
        a.Turn.DegreesTo(b.Turn) <= 1e-6 && Length(Minus(a.Shift, b.Shift)) <= within;

    private static void Turns()
    {
        RefitTurn quarter = RefitTurn.About(new double[] { 0, 0, 2 }, Math.PI / 2);
        double[] x = quarter.Apply(new double[] { 1, 0, 0 });
        RefitTurn both = quarter.Then(RefitTurn.About(new double[] { 1, 0, 0 }, Math.PI / 2));
        double[] y = both.Apply(new double[] { 1, 0, 0 });
        Check("refit: a turn is a quaternion of length one: a quarter turn about z takes x to y, then a quarter about x takes it on to z; a turn and its undoing are none",
            Length(Minus(x, new double[] { 0, 1, 0 })) < 1e-12 && Length(Minus(y, new double[] { 0, 0, 1 })) < 1e-12
            && quarter.Then(quarter.Back).DegreesTo(RefitTurn.None) < 1e-6);
        Check("refit: how far apart two turns are is told in degrees, small ones exactly (0.01°, 90°, 180°)",
            Math.Abs(RefitTurn.None.DegreesTo(RefitTurn.About(new double[] { 0, 1, 0 }, 0.01 * Math.PI / 180)) - 0.01) < 1e-9
            && Math.Abs(quarter.DegreesTo(RefitTurn.None) - 90) < 1e-9
            && Math.Abs(RefitTurn.About(new double[] { 1, 1, 0 }, Math.PI).DegreesTo(RefitTurn.None) - 180) < 1e-9);
        PieceRandom random = new(5);
        RefitTurn[] drawn = Enumerable.Range(0, 400).Select(_ => RefitTurn.Drawn(random)).ToArray();
        double[] up = { 0, 0, 1 };
        int upper = drawn.Count(t => t.Apply(up)[2] > 0);
        Check("refit: turns drawn from a seed are of length one and spread evenly (about half turn up to the upper half)",
            drawn.All(t => Math.Abs(t.X * t.X + t.Y * t.Y + t.Z * t.Z + t.W * t.W - 1) < 1e-12) && upper is > 160 and < 240);
    }

    private static bool Clear(RefitBoard board)
    {
        for (int a = 0; a < board.Count; a++)
            for (int b = a + 1; b < board.Count; b++)
                if (Length(Minus(board.WhereIs(a), board.WhereIs(b))) < board.Set.Pieces[a].Reach + board.Set.Pieces[b].Reach + RefitBoard.RoomShare * board.Size - 1e-6)
                    return false;
        return true;
    }

    private static void LayingOut()
    {
        RefitBoard board = new(Three, new RefitRules(true, Nearness.Normal));
        board.Hint();
        board.MoveBy(1, new double[] { 3, 0, 0 });
        board.LetGo(1, null);
        board.LayOut(Sight, new double[] { 0, 0, 1 });
        bool square = Enumerable.Range(0, 3).All(i => Math.Abs(Dot(Minus(board.WhereIs(i), board.Middle), Sight)) < 1e-9);
        Check("refit: laid out, the three pieces of a tube lie apart round a ring about the scan's middle, square to the line of sight, none overlapping by their reach and at least 15 in a hundred of the scan's size apart",
            Clear(board) && square && board.Groups == 3 && !board.Finished && Math.Abs(board.Size - 2 * Three.Pieces.Max(p => Length(Minus(p.Middle, board.Middle)) + p.Reach)) < 1e-9);
        Check("refit: laying out starts the counts again (moves, turns and hints at nought)", board.Moves == 0 && board.Turns == 0 && board.Hints == 0);
        RefitBoard loose = new(Three, new RefitRules(true, Nearness.Loose));
        loose.LayOut(Sight, new double[] { 0, 0, 1 });
        Check("refit: laid out, no mates lie near enough to join, even at Loose, as seen or in space",
            Three.Mates.All(m => !loose.IsNear(m, Sight) && !loose.IsNear(m, null)));
        Check("refit: also turned, every piece is laid out turned at random", Enumerable.Range(0, 3).All(i => board.PoseOf(i).Turn.DegreesTo(RefitTurn.None) > 1));
        RefitBoard again = new(Three, new RefitRules(true, Nearness.Normal));
        again.LayOut(Sight, new double[] { 0, 0, 1 });
        RefitBoard other = new(TubeIn(2, 31.7, 67.3), new RefitRules(true, Nearness.Normal));
        other.LayOut(Sight, new double[] { 0, 0, 1 });
        Check("refit: the same pieces, rules, seed and view give the same board; another seed another",
            Enumerable.Range(0, 3).All(i => Same(board.PoseOf(i), again.PoseOf(i), 0)) && Enumerable.Range(0, 3).Any(i => !Same(board.PoseOf(i), other.PoseOf(i))));
        RefitBoard moved = new(Three, new RefitRules(false, Nearness.Normal));
        moved.LayOut(Sight, new double[] { 0, 0, 1 });
        Check("refit: only moved, the pieces keep the scan's turn as they are laid out (placing is all there is)",
            Enumerable.Range(0, 3).All(i => moved.PoseOf(i).Turn == RefitTurn.None) && Clear(moved));
        PieceSet eight = TubeIn(3, 12, 24, 37, 50, 61, 74, 88);
        RefitBoard many = new(eight, new RefitRules(true, Nearness.Close));
        many.LayOut(new double[] { 0, 0, -1 }, new double[] { 0, 1, 0 });
        (double[] middle, double radius) = many.Spread();
        Check($"refit: eight pieces laid out do not overlap either, and the ball holding them all is told for framing ({2 * radius:0} across, for a scan {many.Size:0} across)",
            eight.Pieces.Count == 8 && Clear(many) && Enumerable.Range(0, 8).All(i => Length(Minus(many.WhereIs(i), middle)) + eight.Pieces[i].Reach <= radius + 1e-9));
    }

    private static void JoiningAtEachNearness()
    {
        List<string> words = new();
        bool all = true;
        foreach (Nearness near in new[] { Nearness.Close, Nearness.Normal, Loose })
        {
            (double degrees, double share) = RefitRules.Within(near);
            PieceMate mate = MateOf(Three, 1, 2);

            RefitBoard within = AtHome(near);
            within.MoveBy(2, new[] { 0.95 * share * within.Size, 0, 0 });
            RefitJoin? joined = within.LetGo(2, null);
            bool movedIn = joined != null && joined.Settled.Count == 1 && joined.Settled[0].Pieces.SequenceEqual(new[] { 2 }) && joined.Settled[0].Onto == 1
                && Same(within.PoseOf(2), within.PoseOf(1)) && within.Groups == 2 && within.GroupOf(2) == within.GroupOf(1) && !joined.Finished;

            RefitBoard beyond = AtHome(near);
            beyond.MoveBy(2, new[] { 1.05 * share * beyond.Size, 0, 0 });
            bool movedOut = beyond.LetGo(2, null) == null && beyond.Groups == 3;

            RefitBoard turnedWithin = AtHome(near);
            TurnInPlace(turnedWithin, 2, mate, 0.95 * degrees);
            bool turnIn = turnedWithin.LetGo(2, null) != null && Same(turnedWithin.PoseOf(2), turnedWithin.PoseOf(1));

            RefitBoard turnedBeyond = AtHome(near);
            TurnInPlace(turnedBeyond, 2, mate, 1.05 * degrees);
            bool turnOut = turnedBeyond.LetGo(2, null) == null;

            all &= movedIn && movedOut && turnIn && turnOut;
            words.Add($"{near} {degrees}° and {share * 100:0} in a hundred" + (movedIn && movedOut && turnIn && turnOut ? "" : " FAILED"));
        }
        Check($"refit: a piece let go joins its mate when their turns and the halves of the face they share lie within the near enough, and settles exactly on it; just beyond, it does not ({string.Join("; ", words)})", all);
    }

    private const Nearness Loose = Nearness.Loose;

    private static void JoiningAsSeen()
    {
        (double degrees, double share) = RefitRules.Within(Nearness.Normal);
        PieceMate mate = MateOf(Three, 1, 2);
        double[] across = Unit(Cross(Sight, new double[] { 0, 0, 1 }));

        RefitBoard deep = AtHome(Nearness.Normal);
        deep.MoveBy(2, Scale(Sight, 5 * deep.Size));
        bool notInSpace = !deep.IsNear(mate, null);
        RefitJoin? seen = deep.LetGo(2, Sight);
        bool depthLeftOut = notInSpace && seen != null && Same(deep.PoseOf(2), deep.PoseOf(1))
            && Math.Abs(Length(Minus(seen.Settled[0].From.Shift, seen.Settled[0].To.Shift)) - 5 * deep.Size) < 1e-6;

        RefitBoard sideways = AtHome(Nearness.Normal);
        sideways.MoveBy(2, Plus(Scale(Sight, -3 * sideways.Size), Scale(across, 1.05 * share * sideways.Size)));
        bool acrossCounts = sideways.LetGo(2, Sight) == null;

        RefitBoard sidewaysIn = AtHome(Nearness.Normal);
        sidewaysIn.MoveBy(2, Plus(Scale(Sight, -3 * sidewaysIn.Size), Scale(across, 0.95 * share * sidewaysIn.Size)));
        bool acrossWithin = sidewaysIn.LetGo(2, Sight) != null && Same(sidewaysIn.PoseOf(2), sidewaysIn.PoseOf(1));

        RefitBoard turned = AtHome(Nearness.Normal);
        TurnInPlace(turned, 2, mate, 1.05 * degrees);
        turned.MoveBy(2, Scale(Sight, 2 * turned.Size));
        bool turnCounts = turned.LetGo(2, Sight) == null;

        Check("refit: as seen, a piece let go anywhere along the line of sight from its place joins and travels along it to settle (in space it would not)", depthLeftOut);
        Check("refit: as seen, nothing but the depth is left out: across the line of sight the near enough holds (in at 0.95, out at 1.05), and so does the turn", acrossCounts && acrossWithin && turnCounts);
    }

    private static void GroupsAndMates()
    {
        RefitBoard board = AtHome(Nearness.Normal);
        RefitJoin? joined = board.LetGo(2, null);
        double[] one = board.WhereIs(1), two = board.WhereIs(2);
        double apart = Length(Minus(one, two));
        double[] by = { 4, -7, 11 };
        board.MoveBy(1, by);
        bool moved = Length(Minus(board.WhereIs(1), Plus(one, by))) < 1e-9 && Length(Minus(board.WhereIs(2), Plus(two, by))) < 1e-9;
        board.TurnBy(2, RefitTurn.About(new double[] { 0.2, 1, 0.3 }, 1.1));
        bool turned = Same(board.PoseOf(1), board.PoseOf(2)) && Math.Abs(Length(Minus(board.WhereIs(1), board.WhereIs(2))) - apart) < 1e-9
            && board.PoseOf(1).Turn.DegreesTo(RefitTurn.None) > 1;
        Check("refit: two pieces joined are a group: moving either moves both, and turning either turns both about their middle, keeping them together",
            joined != null && board.Together(1).SequenceEqual(new[] { 1, 2 }) && board.Together(2).SequenceEqual(new[] { 1, 2 }) && moved && turned);

        RefitBoard mates = new(Three, new RefitRules(true, Nearness.Normal));
        mates.MoveBy(1, new double[] { 1000, 0, 0 });
        bool farAlone = mates.LetGo(1, null) == null;
        bool notMates = mates.LetGo(2, null) == null && mates.LetGo(0, null) == null && mates.Groups == 3;
        Check("refit: only mates join: the tube's two end pieces, both at home (exactly in place), do not join each other with the middle piece away",
            farAlone && notMates && !Three.MatesOf(0).Contains(2));

        RefitBoard only = AtHome(Nearness.Normal, turned: false);
        bool refused = !only.TurnBy(2, RefitTurn.About(new double[] { 1, 0, 0 }, 0.5)) && only.PoseOf(2).Turn == RefitTurn.None;
        Check("refit: only moved, a piece cannot be turned (the board refuses, and nothing changes)", refused);
    }

    private static void Finishing()
    {
        foreach (bool turned in new[] { true, false })
        {
            RefitBoard board = new(Three, new RefitRules(turned, Nearness.Normal));
            board.LayOut(Sight, new double[] { 0, 0, 1 });
            BringTo(board, 1, board.PoseOf(0));
            board.MoveBy(1, Scale(Sight, 2 * board.Size));
            RefitJoin? first = board.LetGo(1, Sight);
            BringTo(board, 2, board.PoseOf(0));
            board.MoveBy(2, Scale(Sight, -board.Size));
            board.Hint();
            RefitJoin? last = board.LetGo(2, Sight);
            DateTimeOffset when = new(2026, 12, 11, 10, 30, 0, TimeSpan.FromHours(-5));
            RefitResult result = board.Result(42.5, when);
            bool ok = first != null && !first.Finished && last != null && last.Finished && board.Finished && board.Groups == 1
                && Same(board.PoseOf(0), board.PoseOf(1)) && Same(board.PoseOf(1), board.PoseOf(2))
                && board.Moves == 2 && board.Turns == (turned ? 2 : 0) && board.Hints == 1
                && result.Finished && result.Scan == "tube" && result.Way == "given" && result.Pieces == 3 && result.Turned == turned && result.Near == Nearness.Normal
                && result.Score.Seconds == 42.5 && result.Score.Moves == 2 && result.Score.Turns == (turned ? 2 : 0) && result.Score.Hints == 1
                && result.Score.Seed == 1 && result.Score.Draw == 1 && result.Score.When == when;
            Check($"refit: {(turned ? "also turned" : "only moved")}, the tube's pieces brought one by one near their mates and let go (as seen) join until all are one, and the puzzle is finished; the result counts the moves, turns and the hint, with the time the window kept", ok);
        }
    }

    private static void MatchingFaces()
    {
        RefitBoard board = new(Three, new RefitRules(true, Nearness.Close));
        board.LayOut(Sight, new double[] { 0, 0, 1 });
        int upper = Three.Mates.First(m => m.A == 1 && m.B == 2).Plane;
        int twoFace = Three.Pieces[2].Faces.ToList().FindIndex(f => f.Plane == upper);
        int oneUpper = Three.Pieces[1].Faces.ToList().FindIndex(f => f.Plane == upper);
        int oneLower = Three.Pieces[1].Faces.ToList().FindIndex(f => f.Plane != upper);
        RefitPose oneBefore = board.PoseOf(1).Copy();
        bool wrongFace = board.MatchFaces(2, twoFace, 1, oneLower) == null && board.Groups == 3;
        bool notMates = board.MatchFaces(2, twoFace, 0, 0) == null;
        RefitJoin? right = board.MatchFaces(2, twoFace, 1, oneUpper);
        bool ok = wrongFace && notMates && right != null && right.Settled[0].Pieces.SequenceEqual(new[] { 2 })
            && Same(board.PoseOf(2), board.PoseOf(1)) && Same(board.PoseOf(1), oneBefore) && board.Moves == 3 && board.Groups == 2;
        Check("refit: match the faces: a cut face and then the face it was cut from, and the first piece travels into place on the second; a face of another cut, or of a piece not its mate, moves nothing; each try counts a move", ok);
    }

    private static void Scores()
    {
        static RefitScore S(int hints, double seconds, int moves, int turns) => new() { Hints = hints, Seconds = seconds, Moves = moves, Turns = turns };
        Check("refit: the score: fewer hints first, then less time, then fewer moves, then fewer turns; a tie is not better",
            RefitScore.Better(S(0, 100, 30, 30), S(1, 10, 1, 1)) && !RefitScore.Better(S(1, 10, 1, 1), S(0, 100, 30, 30))
            && RefitScore.Better(S(1, 20, 30, 30), S(1, 21, 1, 1)) && RefitScore.Better(S(1, 20, 5, 30), S(1, 20, 6, 1))
            && RefitScore.Better(S(1, 20, 5, 2), S(1, 20, 5, 3)) && !RefitScore.Better(S(1, 20, 5, 2), S(1, 20, 5, 2)));
    }

    private static RefitResult R(bool turned, Nearness near, int hints, double seconds, bool finished = true, int pieces = 3, int seed = 7) =>
        new("humerus_l_kontny", PieceWay.AcrossLength, pieces, turned, near,
            new RefitScore { Hints = hints, Seconds = seconds, Moves = 5, Turns = 2, Seed = seed, Draw = 3, When = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(-5)) }, finished);

    private static void BestKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-refit-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = RefitBest.PathIn(folder);
            RefitBest none = RefitBest.Load(path, out string missing);
            RefitBest best = new();
            bool unfinished = !best.Record(R(true, Nearness.Normal, 0, 10, finished: false)) && best.Puzzles.Count == 0;
            bool first = best.Record(R(true, Nearness.Normal, 1, 50));
            bool worse = !best.Record(R(true, Nearness.Normal, 1, 60));
            RefitKept? kept = best.Of("humerus_l_kontny", PieceWay.AcrossLength, 3, true, Nearness.Normal);
            bool counted = kept != null && kept.Finished == 2 && kept.Best.Seconds == 50;
            bool fewerHints = best.Record(R(true, Nearness.Normal, 0, 90, seed: 9));
            bool apart = best.Record(R(false, Nearness.Normal, 2, 80)) && best.Record(R(true, Nearness.Loose, 0, 5)) && best.Record(R(true, Nearness.Normal, 0, 5, pieces: 4));
            Check("refit: best results: an unfinished puzzle is not kept; the first finished is the best; a worse one is counted but not kept; fewer hints beat a quicker time",
                none.Puzzles.Count == 0 && missing == "" && unfinished && first && worse && counted && fewerHints
                && best.Of("humerus_l_kontny", PieceWay.AcrossLength, 3, true, Nearness.Normal)!.Best.Seconds == 90);
            Check("refit: best results are kept for each scan, way, number of pieces, turned or only moved, and near enough, apart",
                apart && best.Puzzles.Count == 4 && best.OfScan("humerus_l_kontny").Count == 4 && best.OfScan("rib").Count == 0);
            best.Save(path);
            RefitBest read = RefitBest.Load(path, out string problem);
            RefitKept? back = read.Of("humerus_l_kontny", PieceWay.AcrossLength, 3, true, Nearness.Normal);
            string text = File.ReadAllText(path);
            Check("refit: best results are written to refit.json in the person's data folder and read back the same (the count, the score, the cuts' seed and draw, when)",
                problem == "" && read.Puzzles.Count == 4 && back != null && back.Finished == 3 && back.Best.Seconds == 90 && back.Best.Hints == 0
                && back.Best.Seed == 9 && back.Best.Draw == 3 && back.Best.Moves == 5 && back.Best.Turns == 2 && back.Best.When == R(true, Nearness.Normal, 0, 0).Score.When
                && Path.GetFileName(path) == "refit.json" && text.Contains("\"near\": \"loose\"") && text.Contains("\"way\": \"across\""));
            File.WriteAllText(path, "{ \"puzzles\": [ { \"scan\": ");
            RefitBest damaged = RefitBest.Load(path, out string why);
            Check("refit: a damaged refit.json reads as none, with a reason, and is copied aside first",
                damaged.Puzzles.Count == 0 && why.Length > 0 && File.Exists(path + ".damaged"));
            File.WriteAllText(path, "{ \"puzzles\": [ { \"scan\": \"rib\", \"way\": \"across\", \"pieces\": 3, \"turned\": true, \"near\": \"odd\", \"finished\": 1, \"best\": { \"seconds\": 9, \"hints\": 1 } },"
                + " { \"scan\": \"rib\", \"way\": \"across\", \"pieces\": 3, \"turned\": true, \"near\": \"normal\", \"finished\": 2, \"best\": { \"seconds\": 4, \"hints\": 1 } },"
                + " { \"scan\": \"\", \"way\": \"across\", \"pieces\": 3 } ] }");
            RefitBest merged = RefitBest.Load(path, out _);
            RefitKept? rib = merged.Of("rib", PieceWay.AcrossLength, 3, true, Nearness.Normal);
            Check("refit: reading refit.json, a near enough not known is Normal, a puzzle written twice is kept once (the better, the counts added), and one with no scan is dropped",
                merged.Puzzles.Count == 1 && rib != null && rib.Finished == 3 && rib.Best.Seconds == 4);
            Check("refit: the tests wrote only in a temporary folder (refit.json and its damaged copy, nothing left half-written)",
                Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "refit.json", "refit.json.damaged" }));
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }

    private static void OnAScan(string packs)
    {
        string file = Path.Combine(packs, "human-adult", "specimens", "humerus_l_kontny", "display.glb");
        bool ok = false;
        string words = "not found";
        if (File.Exists(file))
        {
            // Read from a copy: reading a scan with a picture in it writes the picture out beside the file, and the pack is not to be touched.
            string folder = Path.Combine(Path.GetTempPath(), "bones-refit-scan-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                File.Copy(file, Path.Combine(folder, "display.glb"));
                ScanMesh mesh = ScanReader.Read(Path.Combine(folder, "display.glb"));
                SurfaceGraph surface = new(mesh.Positions, mesh.Indices, mesh.Normals);
                PieceSet? set = new PieceCutter(surface).Draw(SectionCutter.Of(surface), "humerus_l_kontny", 3, 1, out _);
                if (set != null)
                {
                    RefitBoard board = new(set, new RefitRules(true, Nearness.Normal));
                    double[] sight = { 0, 0, -1 };
                    board.LayOut(sight, new double[] { 0, 1, 0 });
                    bool clear = Clear(board) && set.Mates.All(m => !board.IsNear(m, sight));
                    // Put it together mate by mate, each let go a little off and well out of depth.
                    foreach (PieceMate mate in set.Mates)
                    {
                        int moving = board.GroupOf(mate.A) == board.GroupOf(0) ? mate.B : mate.A;
                        int staying = moving == mate.A ? mate.B : mate.A;
                        if (board.GroupOf(moving) == board.GroupOf(staying)) continue;
                        BringTo(board, moving, board.PoseOf(staying));
                        board.MoveBy(moving, Plus(Scale(sight, board.Size), new[] { 0.02 * board.Size, 0, 0 }));
                        board.LetGo(moving, sight);
                    }
                    ok = clear && board.Finished && set.Pieces.Count == 3;
                    words = $"{board.Size:0} mm across, laid out {board.Spread().Radius * 2:0} mm across";
                }
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }
        Check($"refit: the collection's humerus cut in three is laid out without overlap and put back together as seen ({words})", ok);
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    private static double Length(double[] a) => Math.Sqrt(Dot(a, a));
    private static double[] Minus(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    private static double[] Plus(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
    private static double[] Scale(double[] a, double s) => new[] { a[0] * s, a[1] * s, a[2] * s };
    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
    private static double[] Unit(double[] a) => Scale(a, 1 / Length(a));
}
