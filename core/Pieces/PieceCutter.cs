// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Bones.Core.Pieces;

/// <summary>
/// A scan cut into pieces for practice: the pieces, which of them were cut
/// from each other (mates), and the places of the points the cuts made.
/// Nothing here changes the scan.
/// </summary>
public sealed class PieceSet
{
    public PieceRecipe Recipe { get; }
    /// <summary>The pieces, in order along the way the scan was cut; within one stretch, in the order of their first triangle in the scan.</summary>
    public IReadOnlyList<Piece> Pieces { get; }
    /// <summary>Every pair of pieces that share a cut face, one entry per plane and pair.</summary>
    public IReadOnlyList<PieceMate> Mates { get; }
    /// <summary>The area of the scan's whole surface, in its units squared.</summary>
    public double Area { get; }
    /// <summary>How many of the scan's own points there are: a corner numbered below this is one of them, at or above it a point the cuts made.</summary>
    public int PointCount { get; }

    private readonly float[] _points;
    private readonly double[] _made;
    private readonly int[] _madeOn;

    internal PieceSet(PieceRecipe recipe, List<Piece> pieces, List<PieceMate> mates, double area, float[] points, double[] made, int[] madeOn)
    {
        Recipe = recipe;
        Pieces = pieces;
        Mates = mates;
        Area = area;
        _points = points;
        PointCount = points.Length / 3;
        _made = made;
        _madeOn = madeOn;
    }

    /// <summary>How many points the cuts made (each on one of the planes, where it crosses an edge).</summary>
    public int MadeCount => _made.Length / 3;

    /// <summary>Where a corner lies: one of the scan's points, or one the cuts made.</summary>
    public double[] Place(int corner) => corner < PointCount
        ? new double[] { _points[corner * 3], _points[corner * 3 + 1], _points[corner * 3 + 2] }
        : new[] { _made[(corner - PointCount) * 3], _made[(corner - PointCount) * 3 + 1], _made[(corner - PointCount) * 3 + 2] };

    /// <summary>The plane a corner the cuts made lies on; -1 for one of the scan's own points.</summary>
    public int PlaneOf(int corner) => corner < PointCount ? -1 : _madeOn[corner - PointCount];

    /// <summary>The mates of a piece: the pieces it was cut from.</summary>
    public IEnumerable<int> MatesOf(int piece) => Mates.Where(m => m.A == piece || m.B == piece).Select(m => m.A == piece ? m.B : m.A).Distinct();
}

/// <summary>
/// One piece: the scan's own triangles that lie wholly in it, and the small
/// triangles where a cut divided one of the scan's triangles, each corner
/// of those written as that triangle's number and its three shares of the
/// triangle's corners, so that a divided triangle takes its colour and
/// shading from the scan's own vertices. Nothing is moved, smoothed or
/// added: every point of a piece lies on the scanned surface.
/// </summary>
public sealed class Piece
{
    public int Number { get; internal set; }
    /// <summary>How many of the planes it lies beyond: its stretch along the way the scan was cut.</summary>
    public int Cell { get; internal set; }
    /// <summary>Which planes it lies beyond, one bit for each.</summary>
    public int Sides { get; internal set; }
    /// <summary>The scan's own triangles that lie wholly in this piece, in the scan's order.</summary>
    public int[] Whole { get; internal set; } = Array.Empty<int>();
    /// <summary>For each small triangle: the scan's triangle it is part of.</summary>
    public int[] Divided { get; internal set; } = Array.Empty<int>();
    /// <summary>For each small triangle, nine numbers: each of its three corners' shares of its scan triangle's three corners.</summary>
    public double[] Shares { get; internal set; } = Array.Empty<double>();
    /// <summary>For each small triangle, its three corners (see <see cref="PieceSet.Place"/>).</summary>
    public int[] Corners { get; internal set; } = Array.Empty<int>();
    public int SmallCount => Divided.Length;
    /// <summary>The area of its surface (the scan's), in the scan's units squared; the cut faces are not counted.</summary>
    public double Area { get; internal set; }
    /// <summary>Its share of the scan's surface.</summary>
    public double Share { get; internal set; }
    /// <summary>The middle of its surface.</summary>
    public double[] Middle { get; internal set; } = new double[3];
    /// <summary>How far its farthest point lies from its middle.</summary>
    public double Reach { get; internal set; }
    /// <summary>Its cut faces, one for each plane it was cut by.</summary>
    public IReadOnlyList<PieceFace> Faces { get; internal set; } = Array.Empty<PieceFace>();
}

/// <summary>
/// A piece's cut face on one plane: the lines its edges make along the
/// plane, joined end to end into loops (as a section's outline is), with
/// the figures of the area they close. The face is drawn as a cap, flat and
/// hatched, plainly not bone. A loop that does not close (a scan open
/// there) leaves that part of the face open.
/// </summary>
public sealed class PieceFace
{
    public int Plane { get; internal set; }
    /// <summary>The way the face looks: out of the piece, through the cut.</summary>
    public double[] Facing { get; internal set; } = new double[3];
    /// <summary>Its loops, as points in the scan's coordinates.</summary>
    public IReadOnlyList<SectionLoop> Loops { get; internal set; } = Array.Empty<SectionLoop>();
    /// <summary>For each loop, the corners it runs through (a closed loop does not repeat its first).</summary>
    public IReadOnlyList<int[]> Runs { get; internal set; } = Array.Empty<int[]>();
    /// <summary>The figures of the face, as a section's: its area of bone, its hollows, whether every loop closes.</summary>
    public SectionOutline Outline { get; internal set; } = new();
    /// <summary>For each loop, the piece across the plane from it (-1 for none: the scan's surface goes on only on this side).</summary>
    public IReadOnlyList<int> Across { get; internal set; } = Array.Empty<int>();
    /// <summary>The pieces on the other side of the plane that share this face.</summary>
    public IReadOnlyList<int> Mates { get; internal set; } = Array.Empty<int>();
    /// <summary>Two directions in the plane, square to each other, for laying the loops flat (as <see cref="SectionMask.Flat"/> does).</summary>
    public double[] U { get; internal set; } = new double[3];
    public double[] V { get; internal set; } = new double[3];
    public bool Closed => Outline.Closed;
}

/// <summary>Two pieces cut from each other along one plane: <see cref="A"/> before it, <see cref="B"/> beyond it, and the middle and area of the face they share.</summary>
public sealed record PieceMate(int Plane, int A, int B, double[] Middle, double Area);

/// <summary>
/// Cuts a scan's surface into pieces along planes that do not cross inside
/// it (PC-1 of the plan for pieces and Refit). Made once for a scan, from
/// the surface prepared for marking (<see cref="SurfaceGraph"/>, whose
/// triangles are in the scan's own order), then asked for as many recipes
/// as wanted.
///
/// A triangle wholly on one side of every plane goes whole to its stretch.
/// A triangle a plane crosses is divided along the cut, plane by plane, into
/// small triangles; each point a cut makes lies on an edge, and the triangles
/// on either side of that edge share it. What is joined is a piece: within a
/// stretch, triangles sharing an edge are one part, so a curved bone cut
/// once can leave two pieces on one side of a plane. Parts whose loops on a
/// cut lie one inside the other (the inner and outer surfaces of a cortex,
/// in a CT scan) close one face and are one piece. A part the cuts do not
/// touch at all (a separate shell or fragment of the scan, lying wholly in
/// one stretch) goes with the largest piece of its stretch.
/// </summary>
public sealed class PieceCutter
{
    private readonly float[] _points;    // the scan's points, those at one place made one, x y z
    private readonly int[] _triangles;   // three points per triangle, in the scan's own order
    private readonly double[] _area;     // each triangle's area
    private readonly double _total;

    public int PointCount => _points.Length / 3;
    public int TriangleCount => _triangles.Length / 3;
    /// <summary>The area of the scan's whole surface.</summary>
    public double Area => _total;

    /// <summary>The surface the scan's marks are laid on, when the cutter was made from the scan's surface.</summary>
    public SurfaceGraph? Marks { get; }

    public PieceCutter(SurfaceGraph surface) : this(surface.PointsForCutting, surface.TrianglesForCutting) => Marks = surface.ForMarks;

    /// <param name="points">x y z of each point, those at one place already made one.</param>
    /// <param name="triangles">Three point numbers per triangle.</param>
    public PieceCutter(float[] points, int[] triangles)
    {
        _points = points;
        _triangles = triangles;
        int count = triangles.Length / 3;
        _area = new double[count];
        double total = 0;
        for (int t = 0; t < count; t++)
        {
            _area[t] = AreaOf(Point(triangles[t * 3]), Point(triangles[t * 3 + 1]), Point(triangles[t * 3 + 2]));
            total += _area[t];
        }
        _total = total;
    }

    /// <summary>The area of one of the scan's triangles.</summary>
    public double TriangleArea(int triangle) => _area[triangle];

    /// <summary>One of the scan's triangles' three points, as numbers of the scan's points (PC-3: which piece a scan's point lies on).</summary>
    public (int A, int B, int C) CornersOf(int triangle) => (_triangles[triangle * 3], _triangles[triangle * 3 + 1], _triangles[triangle * 3 + 2]);

    /// <summary>Where one of the scan's points lies.</summary>
    public double[] PointAt(int point) => new double[] { _points[point * 3], _points[point * 3 + 1], _points[point * 3 + 2] };

    /// <summary>
    /// The first draw from the seed that cuts the scan across its length into
    /// pieces none of which holds less than <see cref="PieceRecipe.LeastShare"/>
    /// of the surface, preferring one that gives just the number wanted (a
    /// bone that curves back across a cut can give more); none, with why,
    /// when no draw does. A draw is first tried on the triangles' middles
    /// alone, which is quick, and cut only when that leaves no stretch too
    /// small.
    /// </summary>
    public PieceSet? Draw(SectionCutter shape, string scan, int wanted, int seed, out string problem, CancellationToken cancel = default)
    {
        problem = "";
        PieceSet? another = null;
        int cuts = 0;
        foreach (PieceRecipe recipe in PieceRecipe.AcrossTheLength(shape, scan, wanted, seed, MostDraws))
        {
            cancel.ThrowIfCancellationRequested();
            if (!StretchesBigEnough(recipe.Planes)) continue;
            PieceSet set = Cut(recipe, cancel);
            cuts++;
            if (set.Pieces.All(p => p.Share >= PieceRecipe.LeastShare))
            {
                if (set.Pieces.Count == wanted) return set;
                another ??= set;
            }
            if (cuts >= MostCuts) break;
        }
        if (another != null) return another;
        problem = $"No way was found to cut it into {wanted} pieces each with at least {PieceRecipe.LeastShare * 100:0} in a hundred of its surface.";
        return null;
    }

    /// <summary>A bit cut off that holds less than this share of the scan's surface is a crumb, kept with the piece it was cut from.</summary>
    public const double CrumbShare = 0.01;

    /// <summary>How many draws from a seed are tried, and how many of them cut, before giving up.</summary>
    public const int MostDraws = 400, MostCuts = 24;

    /// <summary>True when every stretch between the planes holds at least the least share of the surface, each triangle counted where its middle lies.</summary>
    private bool StretchesBigEnough(IReadOnlyList<PiecePlane> planes)
    {
        double[] area = new double[planes.Count + 1];
        int count = TriangleCount;
        for (int t = 0; t < count; t++)
        {
            int a = _triangles[t * 3] * 3, b = _triangles[t * 3 + 1] * 3, c = _triangles[t * 3 + 2] * 3;
            double x = (_points[a] + _points[b] + _points[c]) / 3.0, y = (_points[a + 1] + _points[b + 1] + _points[c + 1]) / 3.0, z = (_points[a + 2] + _points[b + 2] + _points[c + 2]) / 3.0;
            int cell = 0;
            foreach (PiecePlane plane in planes) if (plane.Beyond(x, y, z) >= 0) cell++;
            area[cell] += _area[t];
        }
        return area.All(a => a >= PieceRecipe.LeastShare * _total);
    }

    /// <summary>A corner of a small triangle: a point (the scan's, or one a cut made) and its three shares of the scan triangle's corners.</summary>
    private readonly record struct Corner(int Point, double S0, double S1, double S2);

    /// <summary>
    /// Cut the scan by the recipe's planes, which must not cross inside it
    /// (a recipe across the length never does; planes that do are refused).
    /// </summary>
    public PieceSet Cut(PieceRecipe recipe, CancellationToken cancel = default)
    {
        IReadOnlyList<PiecePlane> planes = recipe.Planes;
        int planeCount = planes.Count;
        if (planeCount > 30) throw new ArgumentException("Too many planes.", nameof(recipe));
        int points = PointCount, count = TriangleCount;

        // Each point's sides: a bit for each plane it lies beyond.
        int[] sides = new int[points];
        for (int i = 0; i < points; i++)
        {
            int bits = 0;
            for (int k = 0; k < planeCount; k++)
                if (planes[k].Beyond(_points[i * 3], _points[i * 3 + 1], _points[i * 3 + 2]) >= 0) bits |= 1 << k;
            sides[i] = bits;
        }

        // The points the cuts make: one where a plane crosses an edge, shared by the triangles on either side of it.
        List<double> made = new();
        List<int> madeOn = new();
        Dictionary<(int Plane, int Low, int High), int> madeAt = new();
        double[] Place(int corner) => corner < points
            ? new double[] { _points[corner * 3], _points[corner * 3 + 1], _points[corner * 3 + 2] }
            : new[] { made[(corner - points) * 3], made[(corner - points) * 3 + 1], made[(corner - points) * 3 + 2] };
        double BeyondOf(int k, int corner)
        {
            double[] p = Place(corner);
            return planes[k].Beyond(p[0], p[1], p[2]);
        }
        int MadeOn(int corner) => corner < points ? -1 : madeOn[corner - points];

        // The small triangles: their scan triangle, corners, shares and sides.
        List<int> smallOf = new();
        List<Corner> smallCorners = new();
        List<int> smallSides = new();
        bool[] divided = new bool[count];

        List<(Corner A, Corner B, Corner C, int Sides)> now = new(), next = new();
        for (int t = 0; t < count; t++)
        {
            if ((t & 65535) == 0) cancel.ThrowIfCancellationRequested();
            int a = _triangles[t * 3], b = _triangles[t * 3 + 1], c = _triangles[t * 3 + 2];
            if (sides[a] == sides[b] && sides[b] == sides[c]) continue;
            divided[t] = true;
            now.Clear();
            now.Add((new Corner(a, 1, 0, 0), new Corner(b, 0, 1, 0), new Corner(c, 0, 0, 1), sides[a] & sides[b] & sides[c]));
            int differ = (sides[a] ^ sides[b]) | (sides[b] ^ sides[c]);
            for (int k = 0; k < planeCount; k++)
            {
                if ((differ & (1 << k)) == 0) continue;
                next.Clear();
                foreach ((Corner A, Corner B, Corner C, int Sides) small in now)
                {
                    Corner[] corner = { small.A, small.B, small.C };
                    double[] d = { BeyondOf(k, small.A.Point), BeyondOf(k, small.B.Point), BeyondOf(k, small.C.Point) };
                    bool[] up = { d[0] >= 0, d[1] >= 0, d[2] >= 0 };
                    if (up[0] == up[1] && up[1] == up[2])
                    {
                        next.Add((small.A, small.B, small.C, up[0] ? small.Sides | (1 << k) : small.Sides));
                        continue;
                    }
                    // The corner alone on its side, and the two after it in the triangle's own turn.
                    int alone = up[0] != up[1] && up[0] != up[2] ? 0 : up[1] != up[0] && up[1] != up[2] ? 1 : 2;
                    int first = (alone + 1) % 3, second = (alone + 2) % 3;
                    Corner one = MakeOn(k, corner[alone], corner[first], d[alone], d[first]);
                    Corner two = MakeOn(k, corner[alone], corner[second], d[alone], d[second]);
                    int aloneSides = up[alone] ? small.Sides | (1 << k) : small.Sides;
                    int otherSides = up[alone] ? small.Sides : small.Sides | (1 << k);
                    next.Add((corner[alone], one, two, aloneSides));
                    next.Add((one, corner[first], corner[second], otherSides));
                    next.Add((one, corner[second], two, otherSides));
                }
                (now, next) = (next, now);
            }
            foreach ((Corner A, Corner B, Corner C, int Sides) small in now)
            {
                smallOf.Add(t);
                smallCorners.Add(small.A); smallCorners.Add(small.B); smallCorners.Add(small.C);
                smallSides.Add(small.Sides);
            }
        }

        Corner MakeOn(int k, Corner from, Corner to, double dFrom, double dTo)
        {
            // An edge already cut by another plane is one of that plane's lines: two planes would cross there.
            int onFrom = MadeOn(from.Point), onTo = MadeOn(to.Point);
            if (onFrom >= 0 && onFrom == onTo) throw new ArgumentException("The planes cross inside the scan.", nameof(recipe));
            double share = dFrom / (dFrom - dTo);
            int low = Math.Min(from.Point, to.Point), high = Math.Max(from.Point, to.Point);
            if (!madeAt.TryGetValue((k, low, high), out int point))
            {
                // Worked out from the lower-numbered end, so that the triangles on both sides of the edge find one place.
                double[] p = Place(low), q = Place(high);
                double dLow = low == from.Point ? dFrom : dTo, dHigh = low == from.Point ? dTo : dFrom;
                double s = dLow / (dLow - dHigh);
                point = points + madeOn.Count;
                for (int axis = 0; axis < 3; axis++) made.Add(p[axis] + (q[axis] - p[axis]) * s);
                madeOn.Add(k);
                madeAt[(k, low, high)] = point;
            }
            return new Corner(point, from.S0 + (to.S0 - from.S0) * share, from.S1 + (to.S1 - from.S1) * share, from.S2 + (to.S2 - from.S2) * share);
        }

        int smallCount = smallOf.Count;
        // Every triangle of the cut surface: the scan's whole ones by their own number, the small ones after them.
        int all = count + smallCount;
        int Corner3(int triangle, int which) => triangle < count ? _triangles[triangle * 3 + which] : smallCorners[(triangle - count) * 3 + which].Point;
        int SidesOf(int triangle) => triangle < count ? sides[_triangles[triangle * 3]] : smallSides[triangle - count];
        bool InUse(int triangle) => triangle >= count || !divided[triangle];

        // Parts: triangles sharing an edge on one side of every plane.
        int[] parent = new int[all];
        for (int i = 0; i < all; i++) parent[i] = i;
        int Find(int i)
        {
            while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
            return i;
        }
        void Join(int i, int j)
        {
            i = Find(i); j = Find(j);
            if (i == j) return;
            // The lower number stands for both, so that the parts come out the same however they were joined.
            if (i < j) parent[j] = i; else parent[i] = j;
        }
        Dictionary<(int Low, int High, int Sides), int> edgeAt = new(Math.Min(all * 3 / 2 + 16, 1 << 24));
        List<int> collapsed = new();
        for (int tri = 0; tri < all; tri++)
        {
            if ((tri & 65535) == 0) cancel.ThrowIfCancellationRequested();
            if (!InUse(tri)) continue;
            int s = SidesOf(tri);
            for (int e = 0; e < 3; e++)
            {
                int p = Corner3(tri, e), q = Corner3(tri, (e + 1) % 3);
                if (p == q) continue;
                (int, int, int) key = (Math.Min(p, q), Math.Max(p, q), s);
                if (edgeAt.TryGetValue(key, out int other)) Join(tri, other);
                else edgeAt[key] = tri;
            }
            int c0 = Corner3(tri, 0);
            if (c0 == Corner3(tri, 1) && c0 == Corner3(tri, 2)) collapsed.Add(tri);
        }
        // A triangle with all its corners at one place has no edge: it goes with another that has its point, on its side.
        if (collapsed.Count > 0)
        {
            Dictionary<(int Point, int Sides), int> wanted = new();
            foreach (int tri in collapsed) wanted.TryAdd((Corner3(tri, 0), SidesOf(tri)), -1);
            for (int tri = 0; tri < all; tri++)
            {
                if (!InUse(tri)) continue;
                int s = SidesOf(tri);
                for (int e = 0; e < 3; e++)
                {
                    int p = Corner3(tri, e);
                    if (p == Corner3(tri, (e + 1) % 3) && p == Corner3(tri, (e + 2) % 3)) continue;
                    if (wanted.TryGetValue((p, s), out int first) && first < 0) wanted[(p, s)] = tri;
                }
            }
            foreach (int tri in collapsed)
                if (wanted[(Corner3(tri, 0), SidesOf(tri))] is int with and >= 0) Join(tri, with);
        }

        // The cut lines: edges whose two ends were made by one plane, each found once on either side of it.
        List<(int Plane, int Side, int P, int Q, int Triangle)> cutEdges = new();
        for (int s = 0; s < smallCount; s++)
        {
            int tri = count + s;
            for (int e = 0; e < 3; e++)
            {
                int p = smallCorners[s * 3 + e].Point, q = smallCorners[s * 3 + (e + 1) % 3].Point;
                int k = MadeOn(p);
                if (k < 0 || k != MadeOn(q) || p == q) continue;
                cutEdges.Add((k, (smallSides[s] >> k) & 1, p, q, tri));
            }
        }

        // The loops on each side of each plane, with the part of the triangles they bound.
        List<FoundLoop> loops = new();
        foreach (IGrouping<(int Plane, int Side), (int Plane, int Side, int P, int Q, int Triangle)> group in cutEdges.GroupBy(e => (e.Plane, e.Side)).OrderBy(g => g.Key.Plane).ThenBy(g => g.Key.Side))
        {
            List<(int Plane, int Side, int P, int Q, int Triangle)> lines = group.ToList();
            foreach (FoundLoop loop in JoinEnds(lines, Place))
            {
                loop.Plane = group.Key.Plane;
                loop.Side = group.Key.Side;
                // Parts that touch only at a corner of one loop are one piece.
                foreach (int tri in loop.Triangles) Join(loop.Triangles[0], tri);
                loops.Add(loop);
            }
        }

        // Loops lying one inside another on one side of a plane close one face: their parts are one piece.
        foreach (IGrouping<(int Plane, int Side), FoundLoop> group in loops.GroupBy(l => (l.Plane, l.Side)))
        {
            List<FoundLoop> those = group.ToList();
            if (those.Count < 2) continue;
            double[] normal = planes[group.Key.Plane].Normal;
            SectionCutter.OutlineOf(those.Select(l => l.Loop).ToList(), normal);
            (double[] u, double[] v) = SectionCutter.InPlane(normal);
            List<double[]> flat = those.Select(l => Flatten(l.Loop, u, v)).ToList();
            for (int i = 0; i < those.Count; i++)
            {
                SectionLoop inner = those[i].Loop;
                if (!inner.Closed || inner.Depth % 2 == 0) continue;
                int around = -1;
                for (int j = 0; j < those.Count; j++)
                {
                    SectionLoop outer = those[j].Loop;
                    if (j == i || !outer.Closed || outer.Depth != inner.Depth - 1 || outer.Area <= inner.Area) continue;
                    if (!SectionMask.Inside(new[] { flat[j] }, flat[i][0], flat[i][1])) continue;
                    if (around < 0 || outer.Area < those[around].Loop.Area) around = j;
                }
                if (around >= 0) Join(those[i].Triangles[0], those[around].Triangles[0]);
            }
        }

        // Parts the cuts do not touch, and parts of a separate shell or fragment of the scan too small to be a piece,
        // go with the largest part of their stretch that the cuts touch (one of a shell large enough, where there is one).
        (int[] shellOf, double[] shellArea) = Shells();
        Dictionary<int, double> partArea = new();
        Dictionary<int, int> partSides = new();
        Dictionary<int, bool> partLarge = new();
        HashSet<int> partsCut = new();
        for (int tri = 0; tri < all; tri++)
        {
            if (!InUse(tri)) continue;
            int root = Find(tri);
            partArea[root] = partArea.GetValueOrDefault(root) + TriangleAreaOf(tri);
            partSides[root] = SidesOf(tri);
            partLarge[root] = shellArea[shellOf[tri < count ? tri : smallOf[tri - count]]] >= PieceRecipe.LeastShare * _total;
        }
        foreach (FoundLoop loop in loops) partsCut.Add(Find(loop.Triangles[0]));
        Dictionary<int, int> largestCut = new();
        foreach (int root in partArea.Keys.OrderBy(r => r))
        {
            if (!partsCut.Contains(root)) continue;
            int s = partSides[root];
            if (!largestCut.TryGetValue(s, out int best) || (partLarge[root], partArea[root]).CompareTo((partLarge[best], partArea[best])) > 0) largestCut[s] = root;
        }
        foreach (int root in partArea.Keys.OrderBy(r => r).ToList())
        {
            if (partsCut.Contains(root) && partLarge[root]) continue;
            if (largestCut.TryGetValue(partSides[root], out int into) && into != root && partLarge[into]) Join(root, into);
            else if (!partsCut.Contains(root) && largestCut.TryGetValue(partSides[root], out into)) Join(root, into);
        }

        // A crumb (a bit cut off that holds less than CrumbShare of the surface: the tip of a bump the plane passes
        // through, a strut of the scan's inner surface) stays with the piece it was cut from: the one it shares most
        // of its cut lines with. It is not a piece of its own, and the cut runs round it.
        Dictionary<(int Plane, int Low, int High), int[]> lineSides = new();
        foreach ((int Plane, int Side, int P, int Q, int Triangle) edge in cutEdges)
        {
            (int, int, int) key = (edge.Plane, Math.Min(edge.P, edge.Q), Math.Max(edge.P, edge.Q));
            if (!lineSides.TryGetValue(key, out int[]? both)) lineSides[key] = both = new[] { -1, -1 };
            both[edge.Side] = edge.Triangle;
        }
        List<((int Plane, int Low, int High) Key, int[] Both)> lineList = lineSides.Select(l => (l.Key, l.Value)).Where(l => l.Value[0] >= 0 && l.Value[1] >= 0).ToList();
        Dictionary<int, List<int>> linesOf = new();
        for (int l = 0; l < lineList.Count; l++)
            foreach (int tri in lineList[l].Both)
            {
                int root = Find(tri);
                if (!linesOf.TryGetValue(root, out List<int>? list)) linesOf[root] = list = new List<int>();
                list.Add(l);
            }
        Dictionary<int, double> rootArea = new();
        for (int tri = 0; tri < all; tri++)
            if (InUse(tri)) rootArea[Find(tri)] = rootArea.GetValueOrDefault(Find(tri)) + TriangleAreaOf(tri);
        foreach (int crumb in rootArea.Where(r => r.Value < CrumbShare * _total).OrderBy(r => r.Value).ThenBy(r => r.Key).Select(r => r.Key).ToList())
        {
            int self = Find(crumb);
            if (!linesOf.TryGetValue(self, out List<int>? mine)) continue;
            Dictionary<int, double> sharedWith = new();
            foreach (int l in mine)
            {
                int here = Find(lineList[l].Both[0]), there = Find(lineList[l].Both[1]);
                if (here == there || (here != self && there != self)) continue;
                int other = here == self ? there : here;
                double[] p = Place(lineList[l].Key.Low), q = Place(lineList[l].Key.High);
                double length = Math.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2]));
                sharedWith[other] = sharedWith.GetValueOrDefault(other) + length;
            }
            if (sharedWith.Count == 0) continue;
            int into = sharedWith.OrderByDescending(o => o.Value).ThenBy(o => o.Key).First().Key;
            Join(self, into);
            int joined = Find(self);
            List<int> merged = new(mine);
            if (linesOf.TryGetValue(into, out List<int>? theirs)) merged.AddRange(theirs);
            linesOf.Remove(self);
            linesOf.Remove(into);
            linesOf[joined] = merged;
        }

        double TriangleAreaOf(int tri)
        {
            if (tri < count) return _area[tri];
            int s = tri - count;
            return AreaOf(Place(smallCorners[s * 3].Point), Place(smallCorners[s * 3 + 1].Point), Place(smallCorners[s * 3 + 2].Point));
        }

        // The pieces, in order along the way, then by their first triangle in the scan.
        Dictionary<int, List<int>> members = new();
        for (int tri = 0; tri < all; tri++)
        {
            if (!InUse(tri)) continue;
            int root = Find(tri);
            if (!members.TryGetValue(root, out List<int>? list)) members[root] = list = new List<int>();
            list.Add(tri);
        }
        int ScanTriangle(int tri) => tri < count ? tri : smallOf[tri - count];
        int MainSides(List<int> tris)
        {
            Dictionary<int, double> bySides = new();
            foreach (int tri in tris) bySides[SidesOf(tri)] = bySides.GetValueOrDefault(SidesOf(tri)) + TriangleAreaOf(tri);
            return bySides.OrderByDescending(b => b.Value).ThenBy(b => b.Key).First().Key;
        }
        List<int> roots = members.Keys
            .OrderBy(r => BitCount(MainSides(members[r])))
            .ThenBy(r => members[r].Min(ScanTriangle))
            .ToList();
        Dictionary<int, int> numberOf = new();
        List<Piece> pieces = new();
        foreach (int root in roots)
        {
            List<int> tris = members[root];
            List<int> whole = new(), of = new(), corners = new();
            List<double> shares = new();
            double area = 0, mx = 0, my = 0, mz = 0;
            foreach (int tri in tris)
            {
                double[] a = Place(Corner3(tri, 0)), b = Place(Corner3(tri, 1)), c = Place(Corner3(tri, 2));
                double triArea = TriangleAreaOf(tri);
                area += triArea;
                mx += (a[0] + b[0] + c[0]) / 3 * triArea; my += (a[1] + b[1] + c[1]) / 3 * triArea; mz += (a[2] + b[2] + c[2]) / 3 * triArea;
                if (tri < count) { whole.Add(tri); continue; }
                int s = tri - count;
                of.Add(smallOf[s]);
                for (int e = 0; e < 3; e++)
                {
                    Corner corner = smallCorners[s * 3 + e];
                    corners.Add(corner.Point);
                    shares.Add(corner.S0); shares.Add(corner.S1); shares.Add(corner.S2);
                }
            }
            double[] middle = area > 0 ? new[] { mx / area, my / area, mz / area } : Place(Corner3(tris[0], 0));
            double reach = 0;
            foreach (int tri in tris)
                for (int e = 0; e < 3; e++)
                {
                    double[] p = Place(Corner3(tri, e));
                    double dx = p[0] - middle[0], dy = p[1] - middle[1], dz = p[2] - middle[2];
                    reach = Math.Max(reach, Math.Sqrt(dx * dx + dy * dy + dz * dz));
                }
            // Its stretch: the one most of it lies in (a crumb kept with it may lie across a plane).
            int sidesOf = MainSides(tris);
            numberOf[root] = pieces.Count;
            pieces.Add(new Piece
            {
                Number = pieces.Count,
                Cell = BitCount(sidesOf),
                Sides = sidesOf,
                Whole = whole.ToArray(),
                Divided = of.ToArray(),
                Shares = shares.ToArray(),
                Corners = corners.ToArray(),
                Area = area,
                Share = _total > 0 ? area / _total : 0,
                Middle = middle,
                Reach = reach,
            });
        }

        // Which piece lies on the other side of each cut line.
        Dictionary<(int Plane, int Low, int High), int[]> across = new();
        foreach ((int Plane, int Side, int P, int Q, int Triangle) edge in cutEdges)
        {
            (int, int, int) key = (edge.Plane, Math.Min(edge.P, edge.Q), Math.Max(edge.P, edge.Q));
            if (!across.TryGetValue(key, out int[]? both)) across[key] = both = new[] { -1, -1 };
            both[edge.Side] = numberOf[Find(edge.Triangle)];
        }
        int OtherSide(FoundLoop loop)
        {
            (int, int, int) key = (loop.Plane, Math.Min(loop.Run[0], loop.Run[1]), Math.Max(loop.Run[0], loop.Run[1]));
            return across.TryGetValue(key, out int[]? both) ? both[1 - loop.Side] : -1;
        }

        // Each piece's faces, and the mates.
        List<PieceMate> mates = new();
        // A loop with the same piece on both sides (a crumb kept with the piece it was cut from) is no cut face.
        foreach (IGrouping<int, FoundLoop> byPiece in loops.Where(l => OtherSide(l) != numberOf[Find(l.Triangles[0])]).GroupBy(l => numberOf[Find(l.Triangles[0])]).OrderBy(g => g.Key))
        {
            Piece piece = pieces[byPiece.Key];
            List<PieceFace> faces = new();
            foreach (IGrouping<(int Plane, int Side), FoundLoop> onPlane in byPiece.GroupBy(l => (l.Plane, l.Side)).OrderBy(g => g.Key.Plane).ThenBy(g => g.Key.Side))
            {
                List<FoundLoop> those = onPlane.ToList();
                double[] normal = planes[onPlane.Key.Plane].Normal;
                (double[] u, double[] v) = SectionCutter.InPlane(normal);
                SectionOutline outline = SectionCutter.OutlineOf(those.Select(l => l.Loop).ToList(), normal);
                List<int> facing = those.Select(OtherSide).Where(o => o >= 0).Distinct().OrderBy(o => o).ToList();
                faces.Add(new PieceFace
                {
                    Plane = onPlane.Key.Plane,
                    Facing = onPlane.Key.Side == 1 ? new[] { -normal[0], -normal[1], -normal[2] } : new[] { normal[0], normal[1], normal[2] },
                    Loops = those.Select(l => l.Loop).ToList(),
                    Runs = those.Select(l => l.Run).ToList(),
                    Across = those.Select(OtherSide).ToList(),
                    Outline = outline,
                    Mates = facing,
                    U = u,
                    V = v,
                });
                if (onPlane.Key.Side != 0) continue;
                foreach (int other in facing)
                {
                    SectionOutline shared = SectionCutter.OutlineOf(those.Where(l => OtherSide(l) == other).Select(l => l.Loop).ToList(), normal);
                    mates.Add(new PieceMate(onPlane.Key.Plane, piece.Number, other, shared.Middle(), shared.Area));
                }
            }
            piece.Faces = faces;
        }
        mates = mates.OrderBy(m => m.Plane).ThenBy(m => m.A).ThenBy(m => m.B).ToList();

        return new PieceSet(recipe, pieces, mates, _total, _points, made.ToArray(), madeOn.ToArray());
    }

    private int[]? _shellOf;
    private double[]? _shellArea;

    /// <summary>
    /// The scan's separate shells and fragments, before any cut: for each
    /// triangle, the one it is part of (triangles sharing an edge are of one),
    /// and the area of each. Worked out once for the scan.
    /// </summary>
    public (int[] Of, double[] Area) Shells()
    {
        if (_shellOf != null && _shellArea != null) return (_shellOf, _shellArea);
        int count = TriangleCount;
        int[] parent = new int[count];
        for (int i = 0; i < count; i++) parent[i] = i;
        int Find(int i)
        {
            while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
            return i;
        }
        Dictionary<(int, int), int> edgeAt = new(Math.Min(count * 3 / 2 + 16, 1 << 24));
        List<int> collapsed = new();
        for (int t = 0; t < count; t++)
        {
            int a = _triangles[t * 3], b = _triangles[t * 3 + 1], c = _triangles[t * 3 + 2];
            if (a == b && b == c) { collapsed.Add(t); continue; }
            foreach ((int p, int q) in new[] { (a, b), (b, c), (c, a) })
            {
                if (p == q) continue;
                (int, int) key = (Math.Min(p, q), Math.Max(p, q));
                if (edgeAt.TryGetValue(key, out int other))
                {
                    int x = Find(t), y = Find(other);
                    if (x != y) { if (x < y) parent[y] = x; else parent[x] = y; }
                }
                else edgeAt[key] = t;
            }
        }
        if (collapsed.Count > 0)
        {
            Dictionary<int, int> withPoint = new();
            HashSet<int> alone = new(collapsed);
            foreach (int t in collapsed) withPoint.TryAdd(_triangles[t * 3], -1);
            for (int t = 0; t < count; t++)
            {
                if (alone.Contains(t)) continue;
                for (int e = 0; e < 3; e++)
                    if (withPoint.TryGetValue(_triangles[t * 3 + e], out int first) && first < 0) withPoint[_triangles[t * 3 + e]] = t;
            }
            foreach (int t in collapsed)
                if (withPoint[_triangles[t * 3]] is int with and >= 0)
                {
                    int x = Find(t), y = Find(with);
                    if (x != y) { if (x < y) parent[y] = x; else parent[x] = y; }
                }
        }
        Dictionary<int, int> number = new();
        int[] of = new int[count];
        List<double> area = new();
        for (int t = 0; t < count; t++)
        {
            int root = Find(t);
            if (!number.TryGetValue(root, out int n)) { number[root] = n = area.Count; area.Add(0); }
            of[t] = n;
            area[n] += _area[t];
        }
        _shellArea = area.ToArray();
        _shellOf = of;
        return (of, _shellArea);
    }

    /// <summary>A loop found on one side of a plane: its points, the corners it runs through and the triangles its lines belong to.</summary>
    private sealed class FoundLoop
    {
        public int Plane, Side;
        public SectionLoop Loop = new();
        public int[] Run = Array.Empty<int>();
        public List<int> Triangles = new();
    }

    /// <summary>Join cut lines end to end into loops, as a section's outline is joined: open runs first, from every end that meets no other line (or more than one).</summary>
    private static List<FoundLoop> JoinEnds(List<(int Plane, int Side, int P, int Q, int Triangle)> lines, Func<int, double[]> place)
    {
        Dictionary<int, List<int>> at = new();
        for (int l = 0; l < lines.Count; l++)
        {
            if (!at.TryGetValue(lines[l].P, out List<int>? p)) at[lines[l].P] = p = new List<int>(2);
            p.Add(l);
            if (!at.TryGetValue(lines[l].Q, out List<int>? q)) at[lines[l].Q] = q = new List<int>(2);
            q.Add(l);
        }
        bool[] used = new bool[lines.Count];
        List<FoundLoop> found = new();

        FoundLoop Walk(int start, int firstLine)
        {
            List<int> run = new() { start };
            List<int> triangles = new();
            int node = start, line = firstLine;
            while (true)
            {
                used[line] = true;
                triangles.Add(lines[line].Triangle);
                node = lines[line].P == node ? lines[line].Q : lines[line].P;
                run.Add(node);
                if (node == start) break;
                if (at[node].Count != 2) break;
                int next = at[node][0] == line ? at[node][1] : at[node][0];
                if (used[next]) break;
                line = next;
            }
            bool closed = run.Count > 3 && run[0] == run[^1];
            int take = closed ? run.Count - 1 : run.Count;
            double[] points = new double[take * 3];
            for (int i = 0; i < take; i++)
            {
                double[] p = place(run[i]);
                points[i * 3] = p[0]; points[i * 3 + 1] = p[1]; points[i * 3 + 2] = p[2];
            }
            return new FoundLoop { Loop = new SectionLoop { Points = points, Closed = closed }, Run = run.Take(take).ToArray(), Triangles = triangles };
        }

        foreach (int node in at.Keys.OrderBy(n => n))
        {
            if (at[node].Count == 2) continue;
            foreach (int line in at[node])
                if (!used[line]) found.Add(Walk(node, line));
        }
        for (int l = 0; l < lines.Count; l++)
            if (!used[l]) found.Add(Walk(lines[l].P, l));
        return found;
    }

    private static double[] Flatten(SectionLoop loop, double[] u, double[] v)
    {
        double[] xy = new double[loop.PointCount * 2];
        for (int i = 0; i < loop.PointCount; i++)
        {
            double x = loop.Points[i * 3], y = loop.Points[i * 3 + 1], z = loop.Points[i * 3 + 2];
            xy[i * 2] = x * u[0] + y * u[1] + z * u[2];
            xy[i * 2 + 1] = x * v[0] + y * v[1] + z * v[2];
        }
        return xy;
    }

    private double[] Point(int i) => new double[] { _points[i * 3], _points[i * 3 + 1], _points[i * 3 + 2] };

    internal static double AreaOf(double[] a, double[] b, double[] c)
    {
        double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2];
        double vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
        return Math.Sqrt(x * x + y * y + z * z) / 2;
    }

    private static int BitCount(int bits) => System.Numerics.BitOperations.PopCount((uint)bits);
}
