// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

/// <summary>
/// The surface marks are laid on (D-317). Paint, round areas and lines are
/// only as fine as the triangles under them. A scan of real bone has
/// triangles too small to see; a generic model has some larger than the
/// brush, and the brush then filled whole triangles. Such a surface is given
/// a second one beside it: the same shape, every long edge halved until none
/// is long. Marks are laid on that one, and measured on it straight rather
/// than along the triangles' edges, so that a brush paints a round spot and a
/// line runs without corners. The model on show gets no more triangles, and
/// its figures, maps and slices still read its own surface.
/// </summary>
public sealed partial class SurfaceGraph
{
    /// <summary>A scan of so many triangles is fine enough unless some are as large as a brush; one of so many more is taken as it is, whatever their sizes, for dividing it would cost more time and memory than it is worth.</summary>
    private const int Many = 150_000, TooMany = 600_000;
    /// <summary>About how many triangles a surface of large ones is divided into at most (a bone with much surface for its size, such as the ethmoid, the most of all).</summary>
    private const int MostForMarks = 220_000;

    private SurfaceGraph? _forMarks;
    private readonly SurfaceGraph? _ofScan;
    /// <summary>Of a divided surface: which of the scan's triangles each of its own is a part of; where each point stands among the triangles' corners; its longest edge.</summary>
    private readonly int[] _partOf = Array.Empty<int>(), _cornerStart = Array.Empty<int>(), _corners = Array.Empty<int>();
    private readonly double _longest;
    /// <summary>Of a divided surface: the way to lift something laid on it at each point (<see cref="LiftOf"/>), x y z.</summary>
    private readonly float[] _lifts = Array.Empty<float>();

    /// <summary>The surface marks are laid on: a finer one where this one's triangles are too large for them (<see cref="PrepareForMarks"/>), else this one.</summary>
    public SurfaceGraph ForMarks => _forMarks ?? this;

    /// <summary>The scan's own surface: the one this was divided from, or this one.</summary>
    public SurfaceGraph OfScan => _ofScan ?? this;

    /// <summary>
    /// Work out the surface marks are laid on, where this one is too coarse
    /// for them. Paint is kept by the numbers of its points, so the same scan
    /// must always be divided in the same way, on every computer: a change to
    /// how it is done here makes paint kept before it unreadable.
    /// </summary>
    public SurfaceGraph PrepareForMarks(CancellationToken cancel = default)
    {
        if (_forMarks == null && _ofScan == null && LongestForMarks() is > 0 and double longest)
        {
            SurfaceGraph divided = new(this, longest, cancel);
            // Nothing was long enough to halve: this one serves.
            if (divided.TriangleCount > TriangleCount) _forMarks = divided;
        }
        return ForMarks;
    }

    /// <summary>
    /// The longest an edge may be for marks to be laid well, or 0 when this
    /// surface is fine enough: a brush starts at a twentieth of the scan's
    /// size, and wants its triangles several times smaller than itself. Added
    /// up one by one, in order, so that it comes out the same everywhere.
    /// </summary>
    private double LongestForMarks()
    {
        if (TriangleCount == 0 || TriangleCount >= TooMany) return 0;
        double[] low = { double.MaxValue, double.MaxValue, double.MaxValue }, high = { double.MinValue, double.MinValue, double.MinValue };
        for (int i = 0; i < _positions.Length; i++)
        {
            low[i % 3] = Math.Min(low[i % 3], _positions[i]);
            high[i % 3] = Math.Max(high[i % 3], _positions[i]);
        }
        double size = Math.Sqrt(Enumerable.Range(0, 3).Sum(axis => (high[axis] - low[axis]) * (high[axis] - low[axis]))) / 2;
        double tooLong = size / (TriangleCount < Many ? 60 : 20), all = 0, large = 0;
        for (int t = 0; t < TriangleCount; t++)
        {
            (int a, int b, int c) = CornersOf(t);
            double area = AreaOf(new[] { t });
            all += area;
            if (Math.Max(Distance(a, b), Math.Max(Distance(b, c), Distance(c, a))) > tooLong) large += area;
        }
        if (!(size > 0) || !double.IsFinite(all) || large <= all * 0.05) return 0;
        // Halving leaves edges from half as long as this to as long: on the generic models a triangle then takes about an eighth of its square.
        return Math.Max(size / 140, Math.Sqrt(all / (MostForMarks * 0.13)));
    }

    /// <summary>A surface divided for marks: the scan's own points first, under their own numbers, then the middles of the edges halved, in the order they were come to.</summary>
    private SurfaceGraph(SurfaceGraph scan, double longest, CancellationToken cancel)
    {
        ParallelOptions options = LongWork.Options(cancel);
        _ofScan = scan;
        _longest = longest;
        List<float> points = new(scan._positions), normals = new(scan._normals);
        int[] triangles = scan._triangles, partOf = Enumerable.Range(0, scan.TriangleCount).ToArray();
        double square = longest * longest;
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            // An edge is halved for its length alone, so the triangles on its two sides always agree, and the surface stays whole.
            Dictionary<long, int> middles = new();
            List<int> next = new(triangles.Length * 2), nextPartOf = new(partOf.Length * 2);
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2], part = partOf[t / 3];
                int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                void Add(int p, int q, int r)
                {
                    next.Add(p); next.Add(q); next.Add(r);
                    nextPartOf.Add(part);
                }
                // Two edges halved, meeting at q: the corner there, and the rest cut the shorter way across.
                void Two(int p, int q, int r, int pq, int qr)
                {
                    Add(pq, q, qr);
                    if (Squared(pq, r) <= Squared(p, qr)) { Add(p, pq, r); Add(pq, qr, r); }
                    else { Add(p, pq, qr); Add(p, qr, r); }
                }
                switch (ab >= 0, bc >= 0, ca >= 0)
                {
                    case (false, false, false): Add(a, b, c); break;
                    case (true, false, false): Add(a, ab, c); Add(ab, b, c); break;
                    case (false, true, false): Add(b, bc, a); Add(bc, c, a); break;
                    case (false, false, true): Add(c, ca, b); Add(ca, a, b); break;
                    case (true, true, false): Two(a, b, c, ab, bc); break;
                    case (false, true, true): Two(b, c, a, bc, ca); break;
                    case (true, false, true): Two(c, a, b, ca, ab); break;
                    default: Add(a, ab, ca); Add(ab, b, bc); Add(ca, bc, c); Add(ab, bc, ca); break;
                }
            }
            if (middles.Count == 0) break;
            triangles = next.ToArray();
            partOf = nextPartOf.ToArray();

            double Squared(int p, int q)
            {
                double x = (double)points[p * 3] - points[q * 3], y = (double)points[p * 3 + 1] - points[q * 3 + 1], z = (double)points[p * 3 + 2] - points[q * 3 + 2];
                return x * x + y * y + z * z;
            }
            int Middle(int p, int q)
            {
                if (!(Squared(p, q) > square)) return -1;
                long key = ((long)Math.Min(p, q) << 32) | (uint)Math.Max(p, q);
                if (middles.TryGetValue(key, out int there)) return there;
                int middle = middles[key] = points.Count / 3;
                double x = (double)normals[p * 3] + normals[q * 3], y = (double)normals[p * 3 + 1] + normals[q * 3 + 1], z = (double)normals[p * 3 + 2] + normals[q * 3 + 2];
                double length = Math.Sqrt(x * x + y * y + z * z);
                for (int axis = 0; axis < 3; axis++)
                {
                    points.Add((float)(((double)points[p * 3 + axis] + points[q * 3 + axis]) / 2));
                    normals.Add(length > 1e-6 ? (float)((axis == 0 ? x : axis == 1 ? y : z) / length) : normals[p * 3 + axis]);
                }
                return middle;
            }
        }
        _positions = points.ToArray();
        _normals = normals.ToArray();
        _weld = scan._weld;
        _triangles = triangles;
        _partOf = partOf;
        (_cornerStart, _corners) = CornersOfPoints(_triangles, PointCount, options);
        _lifts = LiftsOver(options);
        (_edgeStart, _edgeTo) = EdgesOf(_triangles, PointCount, _cornerStart, _corners, options);
        _edgeLength = new float[_edgeTo.Length];
        FillEdgeLengths(options);
        BuildGrid(options);
    }

    /// <summary>
    /// The points of this surface that paint covers, or null when it was made
    /// on another version of the scan. Paint laid on the scan's own triangles
    /// (before D-317) covers here just what it covered there.
    /// </summary>
    public HashSet<int>? PaintOf(IReadOnlyList<int> painted, int paintedOf)
    {
        if (paintedOf == PointCount) return Measure.FromRuns(painted, PointCount);
        if (_ofScan == null || paintedOf != _ofScan.PointCount) return null;
        HashSet<int> points = Measure.FromRuns(painted, paintedOf);
        HashSet<int> whole = new(_ofScan.TrianglesAmong(points));
        for (int t = 0; t < _partOf.Length; t++)
            if (whole.Contains(_partOf[t]))
                for (int corner = 0; corner < 3; corner++) points.Add(_triangles[t * 3 + corner]);
        return points;
    }

    /// <summary>The points of this surface that a feature's paint covers, or null when it was made on another version of the scan.</summary>
    public HashSet<int>? PaintOf(Annotation feature) => PaintOf(feature.Painted, feature.PaintedOf);

    /// <summary>Whether a feature's paint was made on this version of the scan, on its own points or on these.</summary>
    public bool IsPaintedOn(Annotation feature) => feature.PaintedOf == PointCount || feature.PaintedOf == OfScan.PointCount;

    /// <summary>
    /// The area of the stretch of surface a set of points covers: the
    /// triangles whose three corners are all among them; and on a divided
    /// surface the triangles at its edge too, by a quarter for one corner and
    /// three quarters for two, as if cut half-way between the points on it and
    /// those off it.
    /// </summary>
    public double AreaCovered(IEnumerable<int> points)
    {
        if (_ofScan == null) return AreaOf(TrianglesAmong(points));
        bool[] on = Among(points);
        double total = 0;
        int[] one = new int[1];
        for (int t = 0; t < TriangleCount; t++)
        {
            (int a, int b, int c) = CornersOf(t);
            int corners = (on[a] ? 1 : 0) + (on[b] ? 1 : 0) + (on[c] ? 1 : 0);
            if (corners == 0) continue;
            one[0] = t;
            total += AreaOf(one) * (corners == 3 ? 1 : corners == 2 ? 0.75 : 0.25);
        }
        return total;
    }

    /// <summary>
    /// The area a feature's paint covers, 0 when it was made on another
    /// version of the scan. Paint laid on the scan's own triangles (before
    /// D-317) is measured by them, so that a figure already taken stays what it was.
    /// </summary>
    public double AreaPainted(Annotation feature)
    {
        if (_ofScan != null && feature.PaintedOf == _ofScan.PointCount) return _ofScan.AreaPainted(feature);
        return PaintOf(feature) is { } points ? AreaCovered(points) : 0;
    }

    /// <summary>
    /// The way to lift something laid on the surface at a point, so that it
    /// lies just above it: a scan's own normal there; on a divided surface,
    /// whose faces are flat and may meet at sharp creases, the way between
    /// the faces round the point, long enough to clear every one of them.
    /// </summary>
    public double[] LiftOf(int point) =>
        _ofScan == null ? NormalOf(point) : new double[] { _lifts[point * 3], _lifts[point * 3 + 1], _lifts[point * 3 + 2] };

    private float[] LiftsOver(ParallelOptions options)
    {
        // Each triangle's direction, out of the bone: an engine stores triangles the other way round, which the scan's own normals tell.
        double[] faces = new double[_triangles.Length];
        ParallelSteps.Runs(TriangleCount, options, (from, to) =>
        {
            for (int t = from; t < to; t++)
            {
                (int a, int b, int c) = CornersOf(t);
                double ux = (double)_positions[b * 3] - _positions[a * 3], uy = (double)_positions[b * 3 + 1] - _positions[a * 3 + 1], uz = (double)_positions[b * 3 + 2] - _positions[a * 3 + 2];
                double vx = (double)_positions[c * 3] - _positions[a * 3], vy = (double)_positions[c * 3 + 1] - _positions[a * 3 + 1], vz = (double)_positions[c * 3 + 2] - _positions[a * 3 + 2];
                double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, length = Math.Sqrt(x * x + y * y + z * z);
                if (!(length > 0)) continue;
                faces[t * 3] = x / length; faces[t * 3 + 1] = y / length; faces[t * 3 + 2] = z / length;
            }
        });
        double alike = 0;
        for (int s = 0; s < _triangles.Length; s++)
            for (int axis = 0; axis < 3; axis++) alike += faces[s - s % 3 + axis] * _normals[_triangles[s] * 3 + axis];
        int turn = alike < 0 ? -1 : 1;

        float[] lifts = new float[_positions.Length];
        ParallelSteps.Runs(PointCount, options, (from, to) =>
        {
            for (int point = from; point < to; point++)
            {
                double x = 0, y = 0, z = 0, least = 1;
                for (int k = _cornerStart[point]; k < _cornerStart[point + 1]; k++)
                {
                    int face = _corners[k] / 3 * 3;
                    x += faces[face] * turn; y += faces[face + 1] * turn; z += faces[face + 2] * turn;
                }
                double length = Math.Sqrt(x * x + y * y + z * z);
                if (length > 1e-6)
                {
                    x /= length; y /= length; z /= length;
                    for (int k = _cornerStart[point]; k < _cornerStart[point + 1]; k++)
                    {
                        int face = _corners[k] / 3 * 3;
                        if (faces[face] != 0 || faces[face + 1] != 0 || faces[face + 2] != 0) least = Math.Min(least, (faces[face] * x + faces[face + 1] * y + faces[face + 2] * z) * turn);
                    }
                }
                else (x, y, z) = (_normals[point * 3], _normals[point * 3 + 1], _normals[point * 3 + 2]);
                double by = 1 / Math.Max(least, 0.3);
                lifts[point * 3] = (float)(x * by); lifts[point * 3 + 1] = (float)(y * by); lifts[point * 3 + 2] = (float)(z * by);
            }
        });
        return lifts;
    }

    private bool[] Among(IEnumerable<int> points)
    {
        bool[] on = new bool[PointCount];
        foreach (int point in points)
            if (point >= 0 && point < on.Length) on[point] = true;
        return on;
    }

    /// <summary>
    /// The stretch of surface a set of points covers, as a shape to draw: its
    /// places (x y z), the way to lift each (<see cref="LiftOf"/>), and three
    /// places for each triangle. On a scan's own surface it is the triangles
    /// whose corners are all among the points; on a divided one those at its
    /// edge too, cut between the points on it and those off it, nearer the one
    /// or the other by how much of the surface round about is covered, so that
    /// the edge runs smoothly; every point on it stays on it, and every one
    /// off it off.
    /// </summary>
    public (List<float> Places, List<float> Ways, List<int> Corners) ShapeOf(IEnumerable<int> points)
    {
        const double edge = 0.45, least = 0.55, most = 0.35;
        bool[] on = Among(points);
        bool smooth = _ofScan != null;
        float[] lifts = smooth ? _lifts : _normals;
        List<float> places = new(), ways = new();
        List<int> corners = new();
        // Which place each point is, one more than its number (0 while it is none): quicker than looking it up, for this is drawn again at every move of a brush.
        int[] whole = new int[PointCount];
        Dictionary<long, int> cuts = new();
        Dictionary<int, double> round = new(), wider = new();

        int Whole(int point)
        {
            if (whole[point] > 0) return whole[point] - 1;
            for (int axis = 0; axis < 3; axis++)
            {
                places.Add(_positions[point * 3 + axis]);
                ways.Add(lifts[point * 3 + axis]);
            }
            whole[point] = places.Count / 3;
            return whole[point] - 1;
        }
        // How much of the surface about a point is covered: the point itself for a half, its neighbours for the other; then that once more.
        double Round(int point)
        {
            if (round.TryGetValue(point, out double known)) return known;
            int all = _edgeStart[point + 1] - _edgeStart[point], covered = 0;
            for (int e = _edgeStart[point]; e < _edgeStart[point + 1]; e++) if (on[_edgeTo[e]]) covered++;
            return round[point] = (on[point] ? 0.5 : 0) + (all > 0 ? 0.5 * covered / all : on[point] ? 0.5 : 0);
        }
        double Wider(int point)
        {
            if (wider.TryGetValue(point, out double known)) return known;
            double sum = 0;
            int all = _edgeStart[point + 1] - _edgeStart[point];
            for (int e = _edgeStart[point]; e < _edgeStart[point + 1]; e++) sum += Round(_edgeTo[e]);
            double share = 0.5 * Round(point) + (all > 0 ? 0.5 * sum / all : 0.5 * Round(point));
            return wider[point] = on[point] ? Math.Max(share, least) : Math.Min(share, most);
        }
        int Cut(int inside, int outside)
        {
            long key = ((long)inside << 32) | (uint)outside;
            if (cuts.TryGetValue(key, out int there)) return there;
            double from = Wider(inside), share = (from - edge) / (from - Wider(outside));
            for (int axis = 0; axis < 3; axis++)
            {
                places.Add((float)(_positions[inside * 3 + axis] + (_positions[outside * 3 + axis] - (double)_positions[inside * 3 + axis]) * share));
                ways.Add((float)(lifts[inside * 3 + axis] + (lifts[outside * 3 + axis] - (double)lifts[inside * 3 + axis]) * share));
            }
            return cuts[key] = places.Count / 3 - 1;
        }
        void Add(int a, int b, int c) { corners.Add(a); corners.Add(b); corners.Add(c); }
        void One(int inside, int next, int last) => Add(Whole(inside), Cut(inside, next), Cut(inside, last));
        void Two(int first, int second, int outside)
        {
            int far = Cut(second, outside);
            Add(Whole(first), Whole(second), far);
            Add(Whole(first), far, Cut(first, outside));
        }

        for (int t = 0; t < TriangleCount; t++)
        {
            int a = _triangles[t * 3], b = _triangles[t * 3 + 1], c = _triangles[t * 3 + 2];
            switch (on[a], on[b], on[c])
            {
                case (true, true, true): Add(Whole(a), Whole(b), Whole(c)); break;
                case var _ when !smooth: break;
                case (true, false, false): One(a, b, c); break;
                case (false, true, false): One(b, c, a); break;
                case (false, false, true): One(c, a, b); break;
                case (true, true, false): Two(a, b, c); break;
                case (false, true, true): Two(b, c, a); break;
                case (true, false, true): Two(c, a, b); break;
            }
        }
        return (places, ways, corners);
    }

    /// <summary>
    /// The way from one surface point to another, as places on the surface
    /// from start to stop: along the triangles' edges on a scan's own surface,
    /// straight over a divided one. Empty when the two are not joined.
    /// </summary>
    public List<double[]> Way(int from, int to)
    {
        if (_ofScan == null || from < 0 || to < 0 || from >= PointCount || to >= PointCount || from == to)
            return ShortestPath(from, to).Select(PositionOf).ToList();
        // As ShortestPath searches, but each point is measured straight from the last bend while the surface faces much the same way.
        double limit = Distance(from, to) * 6 + _cell * 8;
        Dictionary<int, double> cost = new() { [from] = 0 };
        Dictionary<int, int> bend = new() { [from] = from };
        PriorityQueue<int, double> open = new();
        open.Enqueue(from, Distance(from, to));
        while (open.TryDequeue(out int current, out double priority))
        {
            if (current == to) break;
            double soFar = cost[current];
            if (priority > soFar + Distance(current, to) + 1e-9) continue;   // an out-of-date entry
            foreach ((int next, double far, int by) in Onward(current, soFar, bend[current], cost, LineBend))
            {
                if (far > limit || (cost.TryGetValue(next, out double known) && known <= far + 1e-9)) continue;
                cost[next] = far;
                bend[next] = by;
                open.Enqueue(next, far + Distance(next, to));
            }
        }
        if (!bend.ContainsKey(to)) return new List<double[]>();
        List<int> bends = new() { to };
        while (bends[^1] != from) bends.Add(bend[bends[^1]]);
        bends.Reverse();

        // From bend to bend it runs straight: laid down onto the surface at short steps, then eased, so that the bends do not show.
        double step = _longest * 0.7;
        List<double[]> way = new() { PositionOf(from) }, facing = new() { NormalOf(from) };
        for (int i = 1; i < bends.Count; i++)
        {
            double[] a = PositionOf(bends[i - 1]), b = PositionOf(bends[i]), na = NormalOf(bends[i - 1]), nb = NormalOf(bends[i]);
            int steps = Math.Max(1, (int)Math.Ceiling(Measure.Distance(a, b) / step));
            for (int k = 1; k <= steps; k++)
            {
                double share = (double)k / steps;
                double[] way1 = Between(na, nb, share);
                way.Add(k == steps ? b : Onto(Between(a, b, share), way1));
                facing.Add(way1);
            }
        }
        for (int ease = 0; ease < 12; ease++)
            for (int i = 1 + ease % 2; i < way.Count - 1; i += 2) way[i] = Onto(Between(way[i - 1], way[i + 1], 0.5), facing[i]);
        return way;
    }

    /// <summary>How alike two points must face for the way between them to be measured straight (the cosine of the angle): widely for a brush's spot, narrowly for a line, which is laid along it.</summary>
    private const double SpotBend = 0.5, LineBend = 0.9;

    /// <summary>
    /// Each neighbour of a point, how far it is, and the point its distance
    /// is measured from: straight from the last bend while the surface there
    /// and here face much the same way, else along the edge, with a bend here.
    /// So a spot on a flat face is round, and none reaches through a thin bone.
    /// </summary>
    private IEnumerable<(int Next, double Far, int By)> Onward(int current, double soFar, int bend, Dictionary<int, double> cost, double alike)
    {
        double toBend = cost[bend];
        for (int e = _edgeStart[current]; e < _edgeStart[current + 1]; e++)
        {
            int next = _edgeTo[e];
            double facing = (double)_normals[bend * 3] * _normals[next * 3] + (double)_normals[bend * 3 + 1] * _normals[next * 3 + 1] + (double)_normals[bend * 3 + 2] * _normals[next * 3 + 2];
            if (facing >= alike) yield return (next, toBend + Distance(bend, next), bend);
            else yield return (next, soFar + _edgeLength[e], current);
        }
    }

    /// <summary>Every point of a divided surface within a distance of a point, measured straight over it.</summary>
    private Dictionary<int, double> WithinStraight(int centre, double radius)
    {
        Dictionary<int, double> reached = new() { [centre] = 0 };
        Dictionary<int, int> bend = new() { [centre] = centre };
        PriorityQueue<int, double> open = new();
        open.Enqueue(centre, 0);
        while (open.TryDequeue(out int current, out double soFar))
        {
            if (soFar > reached[current] + 1e-9) continue;
            foreach ((int next, double far, int by) in Onward(current, soFar, bend[current], reached, SpotBend))
            {
                if (far > radius || (reached.TryGetValue(next, out double known) && known <= far + 1e-9)) continue;
                reached[next] = far;
                bend[next] = by;
                open.Enqueue(next, far);
            }
        }
        return reached;
    }

    /// <summary>The place on the surface nearest a place just off it, on the side that faces a given way (a thin bone's other face may be nearer).</summary>
    private double[] Onto(double[] at, double[] facing)
    {
        int point = NearestPoint(at[0], at[1], at[2], facing);
        if (point < 0) return at;
        double[] best = PositionOf(point);
        double least = Measure.Distance(best, at);
        for (int k = _cornerStart[point]; k < _cornerStart[point + 1]; k++)
        {
            (int a, int b, int c) = CornersOf(_corners[k] / 3);
            double[] on = NearestOnTriangle(at, PositionOf(a), PositionOf(b), PositionOf(c));
            double away = Measure.Distance(on, at);
            if (away < least) { least = away; best = on; }
        }
        return best;
    }

    private static double[] Between(double[] a, double[] b, double share) =>
        new[] { a[0] + (b[0] - a[0]) * share, a[1] + (b[1] - a[1]) * share, a[2] + (b[2] - a[2]) * share };

    /// <summary>The place in a triangle nearest a point.</summary>
    internal static double[] NearestOnTriangle(double[] p, double[] a, double[] b, double[] c)
    {
        static double Dot(double[] u, double[] v) => u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
        static double[] Minus(double[] u, double[] v) => new[] { u[0] - v[0], u[1] - v[1], u[2] - v[2] };
        double[] ab = Minus(b, a), ac = Minus(c, a), ap = Minus(p, a);
        double d1 = Dot(ab, ap), d2 = Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        double[] bp = Minus(p, b);
        double d3 = Dot(ab, bp), d4 = Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return b;
        double vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return Between(a, b, d1 - d3 > 0 ? d1 / (d1 - d3) : 0);
        double[] cp = Minus(p, c);
        double d5 = Dot(ab, cp), d6 = Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return c;
        double vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return Between(a, c, d2 - d6 > 0 ? d2 / (d2 - d6) : 0);
        double va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return Between(b, c, d4 - d3 + (d5 - d6) > 0 ? (d4 - d3) / (d4 - d3 + (d5 - d6)) : 0);
        double all = va + vb + vc;
        if (!(all > 0)) return a;
        double v = vb / all, w = vc / all;
        return new[] { a[0] + ab[0] * v + ac[0] * w, a[1] + ab[1] * v + ac[1] * w, a[2] + ab[2] * v + ac[2] * w };
    }
}
