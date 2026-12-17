// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Import;
using Bones.Core.Pieces;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Pieces cut for practice, PC-1 (docs/PIECES-AND-SLICE-PLAN.md): the tree
/// of boxes over the triangles in a file of its own; recipes across the
/// length, the same from the same seed; the cutter: the pieces' areas add
/// up to the scan's, a divided triangle's parts to it, every corner on the
/// scanned triangle; what is joined is a piece (a C-shaped tube cut once
/// gives three); loops one inside another close one face; a separate shell
/// and a crumb go with their piece; faces close and match their mate's; a
/// sliver is drawn again; and the collection's four scans cut in three.
/// </summary>
public static class PieceTests
{
    public static void Run(string packs)
    {
        TreeOnItsOwn();
        RandomNumbers();
        StraightTube();
        CShapedTube();
        TubeInsideTube();
        ShellAndCrumb();
        Recipes();
        PackScans(packs);
    }

    private static void TreeOnItsOwn()
    {
        // A square of two triangles at z = 5, and a line straight down onto it.
        float[] p = { 0, 0, 5, 10, 0, 5, 10, 10, 5, 0, 10, 5 };
        int[] t = { 0, 1, 2, 0, 2, 3 };
        TriangleTree tree = new(p, t);
        (double along, int triangle) = tree.FirstHit(7, 2, 20, 0, 0, -1, 1e-9, -1, new int[128]);
        (double _, int none) = tree.FirstHit(20, 20, 20, 0, 0, -1, 1e-9, -1, new int[128]);
        Check("pieces: the tree of boxes over a surface's triangles is a class of its own, open to the app (PC-1), and finds the first triangle a line meets",
            Math.Abs(along - 15) < 1e-12 && triangle == 0 && none == -1 && typeof(TriangleTree).IsPublic);
    }

    private static void RandomNumbers()
    {
        PieceRandom one = new(1), again = new(1), two = new(2);
        ulong[] first = { one.NextBits(), one.NextBits(), one.NextBits() };
        Check("pieces: a recipe's own random numbers are the same from the same seed, written here so that a change shows (SplitMix64)",
            first.SequenceEqual(new[] { again.NextBits(), again.NextBits(), again.NextBits() })
            && first[0] == 0xE99FF867DBF682C9UL && first[1] == 0x382FF84CB27281E9UL && first[2] == 0x6D1DB36CCBA982D2UL
            && two.NextBits() != first[0]);
        PieceRandom spread = new(7);
        double[] numbers = Enumerable.Range(0, 2000).Select(_ => spread.Next()).ToArray();
        Check("pieces: the random numbers lie from 0 up to 1, spread across it",
            numbers.All(n => n >= 0 && n < 1) && numbers.Count(n => n < 0.5) is > 900 and < 1100);
    }

    /// <summary>A closed tube round a line of centres (its ends closed by fans), the triangles turned outward unless inward.</summary>
    internal static (float[] Points, int[] Triangles) Tube(IReadOnlyList<double[]> centres, double radius, int around, bool inward = false, Func<int, double>? radiusAt = null)
    {
        List<float> p = new();
        List<int> t = new();
        int rings = centres.Count;
        for (int i = 0; i < rings; i++)
        {
            double[] a = centres[Math.Max(0, i - 1)], b = centres[Math.Min(rings - 1, i + 1)];
            double[] along = Unit(new[] { b[0] - a[0], b[1] - a[1], b[2] - a[2] });
            double[] up = Math.Abs(along[2]) > 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 0, 1 };
            double[] n = Unit(Cross(up, along)), m = Cross(along, n);
            for (int k = 0; k < around; k++)
            {
                double angle = 2 * Math.PI * k / around;
                for (int axis = 0; axis < 3; axis++)
                    p.Add((float)(centres[i][axis] + (radiusAt?.Invoke(i) ?? radius) * (Math.Cos(angle) * n[axis] + Math.Sin(angle) * m[axis])));
            }
        }
        void Add(int a, int b, int c)
        {
            if (inward) { t.Add(a); t.Add(c); t.Add(b); }
            else { t.Add(a); t.Add(b); t.Add(c); }
        }
        for (int i = 0; i + 1 < rings; i++)
            for (int k = 0; k < around; k++)
            {
                int a = i * around + k, b = i * around + (k + 1) % around, c = (i + 1) * around + k, d = (i + 1) * around + (k + 1) % around;
                Add(a, b, d);
                Add(a, d, c);
            }
        foreach (int end in new[] { 0, rings - 1 })
        {
            int centre = p.Count / 3;
            foreach (double v in centres[end]) p.Add((float)v);
            for (int k = 0; k < around; k++)
            {
                int a = end * around + k, b = end * around + (k + 1) % around;
                if (end == 0) Add(centre, b, a); else Add(centre, a, b);
            }
        }
        return (p.ToArray(), t.ToArray());
    }

    private static (float[] Points, int[] Triangles) Together(params (float[] Points, int[] Triangles)[] shapes)
    {
        List<float> p = new();
        List<int> t = new();
        foreach ((float[] points, int[] triangles) in shapes)
        {
            int first = p.Count / 3;
            p.AddRange(points);
            t.AddRange(triangles.Select(i => i + first));
        }
        return (p.ToArray(), t.ToArray());
    }

    private static List<double[]> Line(double[] from, double[] to, int steps) =>
        Enumerable.Range(0, steps + 1).Select(i => new[] { from[0] + (to[0] - from[0]) * i / steps, from[1] + (to[1] - from[1]) * i / steps, from[2] + (to[2] - from[2]) * i / steps }).ToList();

    /// <summary>A U of tube in the xy plane: two arms along x from x = 0 to <paramref name="arm"/>, joined by a half circle round x = 0.</summary>
    private static List<double[]> UPath(double arm, double bend)
    {
        List<double[]> path = new();
        for (int i = 0; i <= 10; i++) path.Add(new[] { arm - arm * i / 10, bend, 0 });
        for (int i = 1; i < 16; i++)
        {
            double angle = Math.PI / 2 + Math.PI * i / 16;
            path.Add(new[] { bend * Math.Cos(angle), bend * Math.Sin(angle), 0 });
        }
        for (int i = 0; i <= 10; i++) path.Add(new[] { arm * i / 10, -bend, 0 });
        return path;
    }

    /// <summary>The checks every cut must pass: areas add up, each divided triangle's parts add up to it, every corner lies on its triangle at its shares, each triangle used once.</summary>
    private static (bool Areas, bool Parts, bool Shares, bool Once) Sound(PieceCutter cutter, PieceSet set, float[] points, int[] triangles)
    {
        double sum = set.Pieces.Sum(p => p.Area);
        bool areas = Math.Abs(sum - cutter.Area) <= 1e-9 * cutter.Area;
        int count = triangles.Length / 3;
        int[] wholeIn = new int[count];
        double[] dividedArea = new double[count];
        bool shares = true;
        foreach (Piece piece in set.Pieces)
        {
            foreach (int t in piece.Whole) wholeIn[t]++;
            for (int s = 0; s < piece.SmallCount; s++)
            {
                int t = piece.Divided[s];
                double[][] corner = new double[3][];
                for (int e = 0; e < 3; e++)
                {
                    corner[e] = set.Place(piece.Corners[s * 3 + e]);
                    double s0 = piece.Shares[s * 9 + e * 3], s1 = piece.Shares[s * 9 + e * 3 + 1], s2 = piece.Shares[s * 9 + e * 3 + 2];
                    double[] made = new double[3];
                    for (int axis = 0; axis < 3; axis++)
                        made[axis] = s0 * points[triangles[t * 3] * 3 + axis] + s1 * points[triangles[t * 3 + 1] * 3 + axis] + s2 * points[triangles[t * 3 + 2] * 3 + axis];
                    double off = Math.Sqrt(Enumerable.Range(0, 3).Sum(a => (made[a] - corner[e][a]) * (made[a] - corner[e][a])));
                    shares &= off < 1e-9 && Math.Abs(s0 + s1 + s2 - 1) < 1e-12 && s0 >= -1e-12 && s1 >= -1e-12 && s2 >= -1e-12;
                }
                dividedArea[t] += TriangleArea(corner[0], corner[1], corner[2]);
            }
        }
        bool parts = true, once = true;
        for (int t = 0; t < count; t++)
        {
            bool divided = dividedArea[t] > 0;
            once &= divided ? wholeIn[t] == 0 : wholeIn[t] == 1 || cutter.TriangleArea(t) == 0;
            if (divided) parts &= Math.Abs(dividedArea[t] - cutter.TriangleArea(t)) <= 1e-9 * Math.Max(cutter.TriangleArea(t), 1e-6);
        }
        return (areas, parts, shares, once);
    }

    /// <summary>Each mate's two faces on its plane: the same corners round them, the same area, facing opposite ways.</summary>
    private static bool MatesMatch(PieceSet set)
    {
        if (set.Mates.Count == 0) return false;
        foreach (PieceMate mate in set.Mates)
        {
            PieceFace? a = set.Pieces[mate.A].Faces.FirstOrDefault(f => f.Plane == mate.Plane && f.Mates.Contains(mate.B));
            PieceFace? b = set.Pieces[mate.B].Faces.FirstOrDefault(f => f.Plane == mate.Plane && f.Mates.Contains(mate.A));
            if (a == null || b == null) return false;
            List<int> aLoops = Enumerable.Range(0, a.Loops.Count).Where(i => a.Across[i] == mate.B).ToList();
            List<int> bLoops = Enumerable.Range(0, b.Loops.Count).Where(i => b.Across[i] == mate.A).ToList();
            HashSet<int> aCorners = new(aLoops.SelectMany(i => a.Runs[i])), bCorners = new(bLoops.SelectMany(i => b.Runs[i]));
            if (aCorners.Count == 0 || !aCorners.SetEquals(bCorners) || aLoops.Count != bLoops.Count) return false;
            if (Math.Abs(aLoops.Sum(i => a.Loops[i].Area) - bLoops.Sum(i => b.Loops[i].Area)) > 1e-9 * Math.Max(1, a.Outline.Area)) return false;
            if (Math.Abs(aLoops.Sum(i => a.Loops[i].Length) - bLoops.Sum(i => b.Loops[i].Length)) > 1e-9 * Math.Max(1, a.Outline.LineLength)) return false;
            if (Math.Abs(a.Facing[0] + b.Facing[0]) + Math.Abs(a.Facing[1] + b.Facing[1]) + Math.Abs(a.Facing[2] + b.Facing[2]) > 1e-12) return false;
            if (aCorners.Any(c => set.PlaneOf(c) != mate.Plane)) return false;
        }
        return true;
    }

    private static void StraightTube()
    {
        // A tube 100 long and 10 across along z, cut by two planes, one leaning.
        (float[] p, int[] t) = Tube(Line(new double[] { 0, 0, 0 }, new double[] { 0, 0, 100 }, 20), 5, 24);
        float[] before = (float[])p.Clone();
        int[] beforeT = (int[])t.Clone();
        PieceCutter cutter = new(p, t);
        PieceSet set = cutter.Cut(PieceRecipe.Of("tube", new PiecePlane(new double[] { 0, 0, 1 }, 31.7), new PiecePlane(new double[] { 0.2, 0.1, 1 }, 67.3)));
        (bool areas, bool parts, bool shares, bool once) = Sound(cutter, set, p, t);
        Check("pieces: a closed tube cut by two planes (one leaning) gives three pieces in order along it, the middle one with two cut faces",
            set.Pieces.Count == 3 && set.Pieces.Select(x => x.Cell).SequenceEqual(new[] { 0, 1, 2 })
            && set.Pieces.Select(x => x.Faces.Count).SequenceEqual(new[] { 1, 2, 1 }) && set.Pieces[0].Middle[2] < set.Pieces[1].Middle[2] && set.Pieces[1].Middle[2] < set.Pieces[2].Middle[2]);
        Check("pieces: the pieces' areas add up to the scan's", areas);
        Check("pieces: every triangle of the scan is whole in one piece, or its divided parts add up to it", parts && once && set.Pieces.Sum(x => x.SmallCount) > 0);
        Check("pieces: every corner a cut made lies on its scanned triangle, at its shares of the triangle's three corners (nothing moved or added)", shares);
        Check("pieces: every cut face of a closed tube closes, and each is the tube's cross-section (its area that of the 24-sided ring)",
            set.Pieces.All(x => x.Faces.All(f => f.Closed)) && Math.Abs(set.Pieces[0].Faces[0].Outline.Area - 0.5 * 24 * 25 * Math.Sin(2 * Math.PI / 24)) < 1e-3);
        Check("pieces: each face matches its mate's (the same corners round it, the same area, facing the other way), and the mates are the neighbours along the tube",
            MatesMatch(set) && set.Mates.Select(m => (m.Plane, m.A, m.B)).SequenceEqual(new[] { (0, 0, 1), (1, 1, 2) }) && set.MatesOf(1).OrderBy(x => x).SequenceEqual(new[] { 0, 2 }));
        Check("pieces: a mate's middle lies on its plane, inside the tube",
            set.Mates.All(m => Math.Abs(set.Recipe.Planes[m.Plane].Beyond(m.Middle[0], m.Middle[1], m.Middle[2])) < 1e-6 && Math.Sqrt(m.Middle[0] * m.Middle[0] + m.Middle[1] * m.Middle[1]) < 5));
        Check("pieces: a piece's reach holds all of it, and each face looks out of its piece through the cut",
            set.Pieces.All(x => x.Reach > 0 && x.Reach < 60) && set.Pieces[0].Faces[0].Facing[2] > 0.9 && set.Pieces[2].Faces[0].Facing[2] < -0.9);
        Check("pieces: cutting changes nothing of the scan", p.SequenceEqual(before) && t.SequenceEqual(beforeT));
        Check("pieces: planes that cross inside the scan are refused",
            Throws(() => cutter.Cut(PieceRecipe.Of("tube", new PiecePlane(new double[] { 0, 0, 1 }, 52.5), new PiecePlane(new double[] { 1, 0, 0.05 }, 2.5)))));
    }

    private static void CShapedTube()
    {
        // A U of tube, its arms 60 long, cut once across both arms: the bend, and each arm's end, are three pieces.
        (float[] p, int[] t) = Tube(UPath(60, 15), 4, 16);
        PieceCutter cutter = new(p, t);
        PieceSet set = cutter.Cut(PieceRecipe.Of("u", new PiecePlane(new double[] { 1, 0, 0 }, 31)));
        (bool areas, bool parts, bool shares, bool once) = Sound(cutter, set, p, t);
        Piece bend = set.Pieces[0];
        Check("pieces: a C-shaped tube cut once across gives three pieces, never two parts moving as one: the bend, and each arm's end on its own",
            set.Pieces.Count == 3 && bend.Cell == 0 && set.Pieces.Skip(1).All(x => x.Cell == 1)
            && set.Pieces[1].Middle[1] * set.Pieces[2].Middle[1] < 0 && areas && parts && shares && once);
        Check("pieces: the bend has one cut face of two loops, each shared with one arm's end, and both are its mates",
            bend.Faces.Count == 1 && bend.Faces[0].Loops.Count == 2 && bend.Faces[0].Mates.SequenceEqual(new[] { 1, 2 }) && bend.Faces[0].Across.OrderBy(x => x).SequenceEqual(new[] { 1, 2 })
            && set.Mates.Count == 2 && set.MatesOf(0).OrderBy(x => x).SequenceEqual(new[] { 1, 2 }) && !set.MatesOf(1).Contains(2) && MatesMatch(set));
    }

    private static void TubeInsideTube()
    {
        // A tube with a second, narrower one inside it facing inward: the outer and inner surfaces of a cortex, as a CT scan has them.
        List<double[]> line = Line(new double[] { 0, 0, 0 }, new double[] { 0, 0, 80 }, 16);
        (float[] p, int[] t) = Together(Tube(line, 6, 20), Tube(Line(new double[] { 0, 0, 5 }, new double[] { 0, 0, 75 }, 14), 3, 20, inward: true));
        PieceCutter cutter = new(p, t);
        Check("pieces: the made-up cortex is two shells before it is cut", cutter.Shells().Area.Length == 2);
        PieceSet set = cutter.Cut(PieceRecipe.Of("cortex", new PiecePlane(new double[] { 0, 0, 1 }, 41.3)));
        (bool areas, bool parts, bool shares, bool once) = Sound(cutter, set, p, t);
        Check("pieces: loops one inside another on a cut close one face, so a cortex's outer and inner surfaces are one piece on each side (two, not four)",
            set.Pieces.Count == 2 && areas && parts && shares && once);
        Check("pieces: that face is a ring: two loops, one a hollow, its area the ring's",
            set.Pieces.All(x => x.Faces.Count == 1 && x.Faces[0].Loops.Count == 2 && x.Faces[0].Outline.Hollows == 1)
            && Math.Abs(set.Pieces[0].Faces[0].Outline.Area - 0.5 * 20 * (36 - 9) * Math.Sin(2 * Math.PI / 20)) < 1e-3 && MatesMatch(set));
    }

    private static void ShellAndCrumb()
    {
        // A small closed shell lying apart from a tube, wholly beyond the cut: not touched, it goes with the piece of its stretch.
        (float[] p, int[] t) = Together(Tube(Line(new double[] { 0, 0, 0 }, new double[] { 0, 0, 100 }, 20), 5, 16),
            Tube(Line(new double[] { 9, 0, 70 }, new double[] { 9, 0, 73 }, 3), 1, 8));
        PieceCutter cutter = new(p, t);
        PieceSet set = cutter.Cut(PieceRecipe.Of("shell", new PiecePlane(new double[] { 0, 0, 1 }, 50)));
        (bool areas, bool parts, bool shares, bool once) = Sound(cutter, set, p, t);
        int small = cutter.Shells().Of[t.Length / 3 - 1];
        Check("pieces: a separate shell or fragment of the scan that the cuts do not touch goes with the piece of its stretch, not a piece of its own",
            set.Pieces.Count == 2 && set.Pieces[1].Whole.Contains(t.Length / 3 - 1) && cutter.Shells().Area[small] < cutter.Area * 0.04 && areas && parts && shares && once);

        // The same small shell, now cut by the plane: too small to be a piece, it goes with the largest piece of its stretch.
        PieceSet across = cutter.Cut(PieceRecipe.Of("shell", new PiecePlane(new double[] { 0, 0, 1 }, 71.5)));
        Check("pieces: a separate shell too small to be a piece goes with the largest piece of its stretch even where a cut passes through it",
            across.Pieces.Count == 2 && across.Pieces.All(x => x.Share > 0.04) && Sound(cutter, across, p, t) == (true, true, true, true));

        // A thin U cut through the very tips of its arms: each tip a crumb (under one in a hundred of the surface), kept with the bend it was cut from.
        (float[] u, int[] ut) = Tube(UPath(60, 15), 2, 16);
        PieceCutter uCutter = new(u, ut);
        PieceSet tips = uCutter.Cut(PieceRecipe.Of("u", new PiecePlane(new double[] { 1, 0, 0 }, 59.7)));
        PieceSet ends = uCutter.Cut(PieceRecipe.Of("u", new PiecePlane(new double[] { 1, 0, 0 }, 55)));
        Check("pieces: a crumb (under one in a hundred of the surface) stays with the piece it was cut from, and the line between them is no cut face",
            tips.Pieces.Count == 1 && tips.Pieces[0].Faces.Count == 0 && tips.Mates.Count == 0 && tips.Pieces[0].SmallCount > 0
            && Sound(uCutter, tips, u, ut) == (true, true, true, true));
        Check("pieces: a bit of one in a hundred or more is a piece of its own",
            ends.Pieces.Count == 3 && ends.Pieces.Skip(1).All(x => x.Share is >= 0.01 and < 0.04) && ends.Mates.Count == 2 && MatesMatch(ends));
    }

    private static void Recipes()
    {
        // A tube along a slanting line, so that its long axis is no axis of the coordinates.
        (float[] p, int[] t) = Tube(Line(new double[] { 10, 20, 30 }, new double[] { 70, 50, 110 }, 30), 4, 16);
        SectionCutter shape = new(p, t);
        PieceCutter cutter = new(p, t);
        PieceRecipe first = PieceRecipe.AcrossTheLength(shape, "slant", 3, 1, 1).First();
        PieceRecipe again = PieceRecipe.AcrossTheLength(shape, "slant", 3, 1, 1).First();
        PieceRecipe other = PieceRecipe.AcrossTheLength(shape, "slant", 3, 2, 1).First();
        Check("pieces: a recipe across the length is the same from the same seed, and another seed gives other planes",
            first.Planes.Select(x => x.ToWord()).SequenceEqual(again.Planes.Select(x => x.ToWord())) && first.Planes.Count == 2
            && first.Way == PieceWay.AcrossLength && first.Wanted == 3 && first.Seed == 1 && first.Draw == 1 && first.Scan == "slant"
            && !first.Planes.Select(x => x.ToWord()).SequenceEqual(other.Planes.Select(x => x.ToWord())));
        // The planes of seed 1, written here: a change to how recipes are drawn shows.
        double[][] written =
        {
            new[] { 0.59984319341136, 0.13696859933972, 0.78830688574500, 73.86928761317314 },
            new[] { 0.44793440570914, 0.18816732601847, 0.87404108919493, 106.27009826691507 },
        };
        bool same = first.Planes.Count == 2;
        for (int i = 0; i < 2 && same; i++)
        {
            double[] got = { first.Planes[i].Normal[0], first.Planes[i].Normal[1], first.Planes[i].Normal[2], first.Planes[i].At };
            same &= got.Zip(written[i]).All(w => Math.Abs(w.First - w.Second) < 1e-9);
        }
        Check("pieces: the planes of seed 1 are as written in this test (" + string.Join("; ", first.Planes.Select(x => x.ToWord())) + ")", same);
        double[] axis = shape.LongAxis();
        Check("pieces: a recipe's cuts lie square to the scan's long axis, leaning less than 15°, each one's normal toward the next",
            first.Planes.All(x => x.Normal.Zip(axis).Sum(w => w.First * w.Second) > Math.Cos(15 * Math.PI / 180) - 1e-12));

        // Every number of pieces from 2 to 8: each piece at least 4 in a hundred of the surface, the cut sound.
        bool all = true;
        for (int wanted = PieceRecipe.FewestPieces; wanted <= PieceRecipe.MostPieces; wanted++)
        {
            PieceSet? set = cutter.Draw(shape, "slant", wanted, 1, out string problem);
            all &= set != null && problem == "" && set.Pieces.Count == wanted && set.Pieces.All(x => x.Share >= PieceRecipe.LeastShare)
                && Sound(cutter, set, p, t) == (true, true, true, true) && set.Mates.Count == wanted - 1 && MatesMatch(set);
        }
        Check("pieces: a tube is cut into each number of pieces from 2 to 8, none under 4 in a hundred of the surface, every face matching its mate's", all);
        Check("pieces: a number of pieces out of 2 to 8 is refused", Throws(() => PieceRecipe.AcrossTheLength(shape, "slant", 9, 1, 1).ToList()) && Throws(() => PieceRecipe.AcrossTheLength(shape, "slant", 1, 1, 1).ToList()));

        // A draw that leaves a sliver is thrown away and the next drawn. On a tube that narrows to one end, a cut near
        // that end often leaves too little: find a seed whose first draw does, and see every draw before the one taken refused.
        (float[] cp, int[] ct) = Tube(Line(new double[] { 0, 0, 0 }, new double[] { 0, 0, 100 }, 40), 1, 16, radiusAt: i => 1 + 7.0 * i / 40);
        SectionCutter cone = new(cp, ct);
        PieceCutter coneCutter = new(cp, ct);
        bool StretchTooSmall(PieceRecipe r)
        {
            double[] area = new double[r.Planes.Count + 1];
            for (int i = 0; i < ct.Length / 3; i++)
            {
                double[] m = new double[3];
                for (int axis = 0; axis < 3; axis++) m[axis] = (cp[ct[i * 3] * 3 + axis] + cp[ct[i * 3 + 1] * 3 + axis] + cp[ct[i * 3 + 2] * 3 + axis]) / 3.0;
                area[r.Planes.Count(x => x.Beyond(m[0], m[1], m[2]) >= 0)] += coneCutter.TriangleArea(i);
            }
            return area.Any(a => a < PieceRecipe.LeastShare * coneCutter.Area);
        }
        bool redrawn = false;
        for (int seed = 1; seed <= 40 && !redrawn; seed++)
        {
            PieceSet? set = coneCutter.Draw(cone, "cone", 8, seed, out _);
            if (set == null || set.Recipe.Draw == 1) continue;
            List<PieceRecipe> earlier = PieceRecipe.AcrossTheLength(cone, "cone", 8, seed, set.Recipe.Draw - 1).ToList();
            redrawn = earlier.Count > 0 && earlier.All(r => StretchTooSmall(r) || coneCutter.Cut(r) is var c && (c.Pieces.Any(x => x.Share < PieceRecipe.LeastShare) || c.Pieces.Count != 8))
                && set.Pieces.Count == 8 && set.Pieces.All(x => x.Share >= PieceRecipe.LeastShare) && earlier.Any(r => coneCutter.Cut(r).Pieces.Any(x => x.Share < PieceRecipe.LeastShare));
        }
        Check("pieces: a draw that leaves a piece under 4 in a hundred of the surface is thrown away and the next one drawn", redrawn);
        Check("pieces: a scan that cannot be cut so says why and gives none",
            cutter.Draw(new SectionCutter(Array.Empty<float>(), Array.Empty<int>()), "none", 3, 1, out string why) == null && why.Contains("No way was found"));
    }

    private static void PackScans(string packs)
    {
        string specimens = Path.Combine(packs, "human-adult", "specimens");
        string[] ids = { "humerus_l_kontny", "hip_bone_r_uncg", "rib_2_l_uncg_imaging_lab", "zygomatic_l_edelmers" };
        List<string> cut = new();
        bool sound = true, threes = true, shared = true;
        foreach (string id in ids)
        {
            string file = Path.Combine(specimens, id, "display.glb");
            if (!File.Exists(file)) continue;
            // Read from a copy: reading a scan with a picture in it writes the picture out beside the file, and the pack is not to be touched.
            string folder = Path.Combine(Path.GetTempPath(), "bones-pieces-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                File.Copy(file, Path.Combine(folder, "display.glb"));
                ScanMesh mesh = ScanReader.Read(Path.Combine(folder, "display.glb"));
                SurfaceGraph surface = new(mesh.Positions, mesh.Indices, mesh.Normals);
                PieceCutter cutter = new(surface);
                PieceSet? set = cutter.Draw(SectionCutter.Of(surface), id, 3, 1, out _);
                if (set == null) { threes = false; continue; }
                cut.Add(id);
                threes &= set.Pieces.Count == 3 && set.Pieces.All(x => x.Share >= PieceRecipe.LeastShare);
                sound &= Sound(cutter, set, surface.PointsForCutting, surface.TrianglesForCutting) == (true, true, true, true);
                shared &= set.Mates.Count == 2 && MatesMatch(set);
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }
        Check($"pieces: the collection's four scans are each cut across the length in three, none under 4 in a hundred of its surface ({string.Join(", ", cut)})", cut.Count == 4 && threes);
        Check("pieces: on the four scans the pieces' areas add up, each divided triangle's parts add up to it and every corner lies on its scanned triangle", sound && cut.Count == 4);
        Check("pieces: on the four scans each piece's face matches its mate's", shared && cut.Count == 4);
    }

    private static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }

    private static double TriangleArea(double[] a, double[] b, double[] c)
    {
        double[] cross = Cross(new[] { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, new[] { c[0] - a[0], c[1] - a[1], c[2] - a[2] });
        return Math.Sqrt(cross[0] * cross[0] + cross[1] * cross[1] + cross[2] * cross[2]) / 2;
    }

    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

    private static double[] Unit(double[] a)
    {
        double length = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
        return new[] { a[0] / length, a[1] / length, a[2] / length };
    }
}
