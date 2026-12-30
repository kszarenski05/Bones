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
/// A model's surface as a web of points joined by triangle edges, for
/// working out features that follow the surface: the shortest way from one
/// picked point to another, and the patch of surface around a point.
/// Nothing here changes the model.
/// </summary>
public sealed partial class SurfaceGraph
{
    private readonly float[] _positions;      // welded points, x y z
    private readonly int[] _weld;             // for each vertex of the model as given, the welded point it is
    private readonly float[] _normals;        // one per welded point
    private readonly int[] _triangles;        // welded point numbers, three per triangle, in the model's own order
    private readonly int[] _edgeStart;        // for point i, its neighbours are _edgeTo[_edgeStart[i] .. _edgeStart[i + 1])
    private readonly int[] _edgeTo;
    private readonly float[] _edgeLength;
    // A grid of boxes for finding the point nearest a picked position, kept in several parts (by the box's number) so that it can be built in parallel.
    private Dictionary<long, List<int>>[] _grids = Array.Empty<Dictionary<long, List<int>>>();
    private float _cell;
    private readonly float[] _min = new float[3];
    private const int GridParts = 64;
    private const int WeldGroups = 256;

    public int PointCount => _positions.Length / 3;
    /// <summary>The points (x y z each, those at one place already made one) and the triangles' corners of the scan's own surface, for cutting sections of it and measuring across it: a surface divided for marks has the same shape, and only more to go through.</summary>
    internal float[] PointsForCutting => OfScan._positions;
    internal int[] TrianglesForCutting => OfScan._triangles;
    public int TriangleCount => _triangles.Length / 3;

    /// <summary>How many vertices the model was given with (before those at one place were made one).</summary>
    public int VertexCount => _weld.Length;

    /// <summary>The surface point a vertex of the model, as given, belongs to.</summary>
    public int PointOfVertex(int vertex) => _weld[vertex];

    /// <summary>The points, their normals and their neighbours, for working out figures over the whole surface in this assembly.</summary>
    internal float[] Positions => _positions;
    internal float[] Normals => _normals;
    internal int[] EdgeStart => _edgeStart;
    internal int[] EdgeTo => _edgeTo;
    internal int[] Weld => _weld;

    /// <param name="positions">x, y, z for every vertex of the model.</param>
    /// <param name="indices">Three vertex numbers per triangle.</param>
    /// <param name="normals">The model's own normals, or null to work them out from the triangles (counter-clockwise outward).</param>
    /// <param name="cancel">Stops the work part-way (the scan was left).</param>
    /// <remarks>
    /// Built on the long-work threads (LongWork), in steps that each give
    /// exactly what the same step gives on one thread: the same numbering of
    /// points, the same sums for their normals, the same order of every
    /// point's neighbours (the order its edges first come in the triangles).
    /// </remarks>
    public SurfaceGraph(float[] positions, int[] indices, float[]? normals = null, CancellationToken cancel = default)
    {
        ParallelOptions options = LongWork.Options(cancel);
        int vertexCount = positions.Length / 3;

        // Vertices at exactly the same place are one point of the surface. They are grouped by their place's
        // hash, each group in the order of the vertices; within a group the first vertex at a place stands for it.
        int[] groupOf = new int[vertexCount];
        ParallelSteps.Runs(vertexCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++) groupOf[i] = (int)((uint)PlaceOf(positions, i).GetHashCode() % WeldGroups);
        });
        (int[] groupStart, int[] byGroup) = ParallelSteps.Group(groupOf, WeldGroups, options);
        int[] firstAtPlace = new int[vertexCount];
        Parallel.For(0, WeldGroups, options, g =>
        {
            Dictionary<(float, float, float), int> seen = new(groupStart[g + 1] - groupStart[g]);
            for (int k = groupStart[g]; k < groupStart[g + 1]; k++)
            {
                int vertex = byGroup[k];
                (float, float, float) place = PlaceOf(positions, vertex);
                if (!seen.TryGetValue(place, out int first)) seen[place] = first = vertex;
                firstAtPlace[vertex] = first;
            }
        });
        // The points are numbered in the order their first vertices come, as they would be found one by one.
        bool[] stands = new bool[vertexCount];
        ParallelSteps.Runs(vertexCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++) stands[i] = firstAtPlace[i] == i;
        });
        (int[] pointNumber, int pointCount) = ParallelSteps.NumberInOrder(stands, options);
        int[] weld = new int[vertexCount];
        float[] points = new float[pointCount * 3];
        ParallelSteps.Runs(vertexCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++)
            {
                int point = pointNumber[firstAtPlace[i]];
                weld[i] = point;
                if (stands[i])
                {
                    points[point * 3] = positions[i * 3];
                    points[point * 3 + 1] = positions[i * 3 + 1];
                    points[point * 3 + 2] = positions[i * 3 + 2];
                }
            }
        });
        _weld = weld;
        _positions = points;

        int[] triangles = new int[indices.Length];
        ParallelSteps.Runs(indices.Length, options, (from, to) =>
        {
            for (int i = from; i < to; i++) triangles[i] = weld[indices[i]];
        });
        _triangles = triangles;

        // Each point's places among the triangles' corners, in the triangles' order.
        (int[] cornerStart, int[] corners) = CornersOfPoints(triangles, pointCount, options);

        // Normals: the model's own where given, averaged over the vertices welded together (added in the vertices' order);
        // else worked out from the triangles round each point (added in the triangles' order).
        double[] sum = new double[pointCount * 3];
        if (normals != null)
        {
            Parallel.For(0, WeldGroups, options, g =>
            {
                for (int k = groupStart[g]; k < groupStart[g + 1]; k++)
                {
                    int vertex = byGroup[k], point = weld[vertex];
                    for (int axis = 0; axis < 3; axis++) sum[point * 3 + axis] += normals[vertex * 3 + axis];
                }
            });
        }
        else
        {
            int triangleCount = triangles.Length / 3;
            double[] facing = new double[triangleCount * 3];
            ParallelSteps.Runs(triangleCount, options, (from, to) =>
            {
                for (int t = from; t < to; t++)
                {
                    int a = triangles[t * 3] * 3, b = triangles[t * 3 + 1] * 3, c = triangles[t * 3 + 2] * 3;
                    double ux = points[b] - points[a], uy = points[b + 1] - points[a + 1], uz = points[b + 2] - points[a + 2];
                    double vx = points[c] - points[a], vy = points[c + 1] - points[a + 1], vz = points[c + 2] - points[a + 2];
                    facing[t * 3] = uy * vz - uz * vy;
                    facing[t * 3 + 1] = uz * vx - ux * vz;
                    facing[t * 3 + 2] = ux * vy - uy * vx;
                }
            });
            ParallelSteps.Runs(pointCount, options, (from, to) =>
            {
                for (int i = from; i < to; i++)
                    for (int k = cornerStart[i]; k < cornerStart[i + 1]; k++)
                    {
                        int t = corners[k] / 3;
                        sum[i * 3] += facing[t * 3]; sum[i * 3 + 1] += facing[t * 3 + 1]; sum[i * 3 + 2] += facing[t * 3 + 2];
                    }
            });
        }
        float[] pointNormals = new float[pointCount * 3];
        ParallelSteps.Runs(pointCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++)
            {
                double length = Math.Sqrt(sum[i * 3] * sum[i * 3] + sum[i * 3 + 1] * sum[i * 3 + 1] + sum[i * 3 + 2] * sum[i * 3 + 2]);
                if (length > 0)
                    for (int axis = 0; axis < 3; axis++) pointNormals[i * 3 + axis] = (float)(sum[i * 3 + axis] / length);
                else pointNormals[i * 3 + 2] = 1f;
            }
        });
        _normals = pointNormals;

        (_edgeStart, _edgeTo) = EdgesOf(triangles, pointCount, cornerStart, corners, options);
        _edgeLength = new float[_edgeTo.Length];
        FillEdgeLengths(options);
        BuildGrid(options);
    }

    /// <summary>The edges, each stored from both ends, without repeats: a point's neighbours in the order its edges first come in the triangles.</summary>
    private static (int[] Start, int[] To) EdgesOf(int[] triangles, int pointCount, int[] cornerStart, int[] corners, ParallelOptions options)
    {
        int[] degree = new int[pointCount];
        ParallelSteps.Runs(pointCount, options, (from, to) =>
        {
            long[] found = new long[64];
            for (int i = from; i < to; i++) degree[i] = NeighboursOf(i, triangles, cornerStart, corners, ref found);
        });
        int[] edgeStart = new int[pointCount + 1];
        for (int i = 0; i < pointCount; i++) edgeStart[i + 1] = edgeStart[i] + degree[i];
        int[] edgeTo = new int[edgeStart[pointCount]];
        ParallelSteps.Runs(pointCount, options, (from, to) =>
        {
            long[] found = new long[64];
            for (int i = from; i < to; i++)
            {
                int count = NeighboursOf(i, triangles, cornerStart, corners, ref found);
                for (int k = 0; k < count; k++) edgeTo[edgeStart[i] + k] = (int)(found[k] & 0xffffffff);
            }
        });
        return (edgeStart, edgeTo);
    }

    /// <summary>A surface read back from the computer (SurfaceStore): its parts as they were kept; the edges' lengths and the grid are worked out again.</summary>
    internal SurfaceGraph(float[] positions, int[] weld, float[] normals, int[] triangles, int[] edgeStart, int[] edgeTo, CancellationToken cancel = default)
    {
        ParallelOptions options = LongWork.Options(cancel);
        _positions = positions;
        _weld = weld;
        _normals = normals;
        _triangles = triangles;
        _edgeStart = edgeStart;
        _edgeTo = edgeTo;
        _edgeLength = new float[edgeTo.Length];
        FillEdgeLengths(options);
        BuildGrid(options);
    }

    private static (float, float, float) PlaceOf(float[] positions, int vertex) =>
        (positions[vertex * 3], positions[vertex * 3 + 1], positions[vertex * 3 + 2]);

    /// <summary>For each point, the places in the corner list (three per triangle) where it stands, in increasing order.</summary>
    private static (int[] Start, int[] Corners) CornersOfPoints(int[] triangles, int pointCount, ParallelOptions options)
    {
        int[] count = new int[pointCount + 1];
        ParallelSteps.Runs(triangles.Length, options, (from, to) =>
        {
            for (int s = from; s < to; s++) Interlocked.Increment(ref count[triangles[s]]);
        });
        int[] start = new int[pointCount + 1];
        for (int i = 0; i < pointCount; i++) start[i + 1] = start[i] + count[i];
        int[] next = (int[])start.Clone();
        int[] corners = new int[triangles.Length];
        ParallelSteps.Runs(triangles.Length, options, (from, to) =>
        {
            for (int s = from; s < to; s++) corners[Interlocked.Increment(ref next[triangles[s]]) - 1] = s;
        });
        // Filled in no particular order: each point's few places put in order.
        ParallelSteps.Runs(pointCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++)
                if (start[i + 1] - start[i] > 1) Array.Sort(corners, start[i], start[i + 1] - start[i]);
        });
        return (start, corners);
    }

    /// <summary>
    /// A point's neighbours, each once, in the order their edges first come
    /// in the triangles (the edge from a triangle's k-th corner to the next
    /// is that triangle's k-th edge): put in found's lower halves, the edge's
    /// place in the upper. Returns how many.
    /// </summary>
    private static int NeighboursOf(int point, int[] triangles, int[] cornerStart, int[] corners, ref long[] found)
    {
        int count = 0;
        for (int k = cornerStart[point]; k < cornerStart[point + 1]; k++)
        {
            int s = corners[k], t = s - s % 3, at = s - t;
            int after = t + (at + 1) % 3, before = t + (at + 2) % 3;
            // The edge from this corner to the next, and the one from the corner before to this.
            if (count + 2 > found.Length) Array.Resize(ref found, found.Length * 2);
            if (triangles[after] != point) found[count++] = ((long)s << 32) | (uint)triangles[after];
            if (triangles[before] != point) found[count++] = ((long)before << 32) | (uint)triangles[before];
        }
        if (count > 1) Array.Sort(found, 0, count);
        // Keep each neighbour's first edge only.
        int kept = 0;
        HashSet<int>? seen = count > 48 ? new HashSet<int>() : null;
        for (int k = 0; k < count; k++)
        {
            int other = (int)(found[k] & 0xffffffff);
            bool again = false;
            if (seen != null) again = !seen.Add(other);
            else
                for (int j = 0; j < kept && !again; j++) again = (int)(found[j] & 0xffffffff) == other;
            if (!again) found[kept++] = found[k];
        }
        return kept;
    }

    private void FillEdgeLengths(ParallelOptions options)
    {
        ParallelSteps.Runs(PointCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++)
                for (int e = _edgeStart[i]; e < _edgeStart[i + 1]; e++)
                {
                    int j = _edgeTo[e];
                    // Measured from the lower-numbered end, as when each edge was measured once for both.
                    _edgeLength[e] = (float)(i < j ? Distance(i, j) : Distance(j, i));
                }
        });
    }

    /// <summary>The grid of boxes for finding the point nearest a picked position: each box's points in increasing order.</summary>
    private void BuildGrid(ParallelOptions options)
    {
        int pointCount = PointCount;
        float[] max = { float.MinValue, float.MinValue, float.MinValue };
        _min[0] = _min[1] = _min[2] = float.MaxValue;
        object gate = new();
        ParallelSteps.Runs(pointCount, options, (from, to) =>
        {
            float[] low = { float.MaxValue, float.MaxValue, float.MaxValue }, high = { float.MinValue, float.MinValue, float.MinValue };
            for (int i = from; i < to; i++)
                for (int axis = 0; axis < 3; axis++)
                {
                    low[axis] = Math.Min(low[axis], _positions[i * 3 + axis]);
                    high[axis] = Math.Max(high[axis], _positions[i * 3 + axis]);
                }
            lock (gate)
                for (int axis = 0; axis < 3; axis++)
                {
                    _min[axis] = Math.Min(_min[axis], low[axis]);
                    max[axis] = Math.Max(max[axis], high[axis]);
                }
        });
        float extent = pointCount == 0 ? 1f : Math.Max(max[0] - _min[0], Math.Max(max[1] - _min[1], max[2] - _min[2]));
        _cell = Math.Max(extent / Math.Clamp((float)Math.Cbrt(Math.Max(pointCount, 1)) * 0.8f, 2f, 200f), 1e-6f);
        long[] keys = new long[pointCount];
        int[] partOf = new int[pointCount];
        ParallelSteps.Runs(pointCount, options, (from, to) =>
        {
            for (int i = from; i < to; i++)
            {
                keys[i] = CellKey(CellOf(_positions[i * 3], 0), CellOf(_positions[i * 3 + 1], 1), CellOf(_positions[i * 3 + 2], 2));
                partOf[i] = GridPart(keys[i]);
            }
        });
        (int[] partStart, int[] byPart) = ParallelSteps.Group(partOf, GridParts, options);
        Dictionary<long, List<int>>[] grids = new Dictionary<long, List<int>>[GridParts];
        Parallel.For(0, GridParts, options, part =>
        {
            Dictionary<long, List<int>> grid = new();
            for (int k = partStart[part]; k < partStart[part + 1]; k++)
            {
                int i = byPart[k];
                if (!grid.TryGetValue(keys[i], out List<int>? list)) grid[keys[i]] = list = new List<int>(4);
                list.Add(i);
            }
            grids[part] = grid;
        });
        _grids = grids;
    }

    private static int GridPart(long key) => (int)((ulong)(key * unchecked((long)0x9E3779B97F4A7C15)) >> 58);

    private bool TryGetCell(long key, out List<int>? list)
    {
        list = null;
        return _grids.Length > 0 && _grids[GridPart(key)].TryGetValue(key, out list);
    }

    private int CellOf(double value, int axis) => (int)Math.Floor((value - _min[axis]) / _cell);
    private static long CellKey(int x, int y, int z) => ((long)(x + 4096) << 42) | ((long)(y + 4096) << 21) | (long)(z + 4096);

    private double Distance(int a, int b)
    {
        double dx = _positions[a * 3] - _positions[b * 3], dy = _positions[a * 3 + 1] - _positions[b * 3 + 1], dz = _positions[a * 3 + 2] - _positions[b * 3 + 2];
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public double[] PositionOf(int point) => new double[] { _positions[point * 3], _positions[point * 3 + 1], _positions[point * 3 + 2] };
    public double[] NormalOf(int point) => new double[] { _normals[point * 3], _normals[point * 3 + 1], _normals[point * 3 + 2] };

    /// <summary>The surface point nearest a position, or -1 for an empty model.</summary>
    public int NearestPoint(double x, double y, double z) => NearestPoint(x, y, z, null);

    /// <summary>The surface point nearest a position of those that face a given way (null for any way), or -1 when there is none.</summary>
    private int NearestPoint(double x, double y, double z, double[]? facing)
    {
        if (PointCount == 0) return -1;
        int cx = CellOf(x, 0), cy = CellOf(y, 1), cz = CellOf(z, 2);
        int best = -1;
        double bestSquared = double.MaxValue;
        for (int ring = 0; ring < 8192; ring++)
        {
            for (int ix = cx - ring; ix <= cx + ring; ix++)
            for (int iy = cy - ring; iy <= cy + ring; iy++)
            for (int iz = cz - ring; iz <= cz + ring; iz++)
            {
                if (Math.Max(Math.Abs(ix - cx), Math.Max(Math.Abs(iy - cy), Math.Abs(iz - cz))) != ring) continue;
                if (ix < -4096 || iy < -4096 || iz < -4096 || ix > 4095 || iy > 4095 || iz > 4095) continue;
                if (!TryGetCell(CellKey(ix, iy, iz), out List<int>? list)) continue;
                foreach (int point in list!)
                {
                    if (facing != null && _normals[point * 3] * facing[0] + _normals[point * 3 + 1] * facing[1] + _normals[point * 3 + 2] * facing[2] <= 0) continue;
                    double dx = _positions[point * 3] - x, dy = _positions[point * 3 + 1] - y, dz = _positions[point * 3 + 2] - z;
                    double squared = dx * dx + dy * dy + dz * dz;
                    if (squared < bestSquared) { bestSquared = squared; best = point; }
                }
            }
            if (best >= 0 && Math.Sqrt(bestSquared) <= ring * _cell) break;
            // Nothing near faces that way: the nearest whichever way it faces.
            if (best < 0 && facing != null && ring >= 16) return NearestPoint(x, y, z);
        }
        return best;
    }

    /// <summary>
    /// The shortest way from one surface point to another along triangle
    /// edges. Returns the points passed, start to stop, or an empty list if
    /// the two are not joined by surface (for example on separate pieces).
    /// </summary>
    public List<int> ShortestPath(int from, int to)
    {
        if (from < 0 || to < 0 || from >= PointCount || to >= PointCount) return new List<int>();
        if (from == to) return new List<int> { from };

        // Search toward the goal first (A*), and give up beyond a generous detour.
        double straight = Distance(from, to);
        double limit = straight * 6 + _cell * 8;
        Dictionary<int, double> cost = new() { [from] = 0 };
        Dictionary<int, int> cameFrom = new();
        PriorityQueue<int, double> open = new();
        open.Enqueue(from, straight);
        while (open.TryDequeue(out int current, out double priority))
        {
            if (current == to) break;
            double soFar = cost[current];
            if (priority > soFar + Distance(current, to) + 1e-9) continue;   // an out-of-date entry
            for (int e = _edgeStart[current]; e < _edgeStart[current + 1]; e++)
            {
                int next = _edgeTo[e];
                double candidate = soFar + _edgeLength[e];
                if (candidate > limit) continue;
                if (cost.TryGetValue(next, out double known) && known <= candidate) continue;
                cost[next] = candidate;
                cameFrom[next] = current;
                open.Enqueue(next, candidate + Distance(next, to));
            }
        }
        if (!cameFrom.ContainsKey(to)) return new List<int>();
        List<int> path = new() { to };
        for (int at = to; at != from; ) path.Add(at = cameFrom[at]);
        path.Reverse();
        return path;
    }

    /// <summary>Length of a path of surface points.</summary>
    public double LengthOf(IReadOnlyList<int> path)
    {
        double total = 0;
        for (int i = 1; i < path.Count; i++) total += Distance(path[i - 1], path[i]);
        return total;
    }

    /// <summary>
    /// The patch of surface around a point: every triangle whose three
    /// corners lie within a distance of the centre, measured along the
    /// surface. Measuring along the surface keeps the patch on one face of a
    /// thin bone. Returns triangle numbers in the model's own order.
    /// </summary>
    public List<int> Patch(int centre, double radius)
    {
        List<int> triangles = new();
        if (centre < 0 || centre >= PointCount || radius <= 0) return triangles;
        Dictionary<int, double> reached = Within(centre, radius);
        for (int t = 0; t < _triangles.Length; t += 3)
        {
            if (reached.ContainsKey(_triangles[t]) && reached.ContainsKey(_triangles[t + 1]) && reached.ContainsKey(_triangles[t + 2]))
                triangles.Add(t / 3);
        }
        return triangles;
    }

    /// <summary>Every surface point within a distance of a centre point, measured along the surface. The centre is included.</summary>
    public List<int> Reach(int centre, double radius) =>
        centre < 0 || centre >= PointCount ? new List<int>() : Within(centre, radius).Keys.ToList();

    /// <summary>How far each point within a distance of a centre is from it: along the triangles' edges on a scan's own surface, straight over one divided for marks.</summary>
    private Dictionary<int, double> Within(int centre, double radius)
    {
        if (_ofScan != null) return WithinStraight(centre, radius);
        Dictionary<int, double> reached = new() { [centre] = 0 };
        PriorityQueue<int, double> open = new();
        open.Enqueue(centre, 0);
        while (open.TryDequeue(out int current, out double soFar))
        {
            if (soFar > reached[current] + 1e-9) continue;
            for (int e = _edgeStart[current]; e < _edgeStart[current + 1]; e++)
            {
                int next = _edgeTo[e];
                double candidate = soFar + _edgeLength[e];
                if (candidate > radius) continue;
                if (reached.TryGetValue(next, out double known) && known <= candidate) continue;
                reached[next] = candidate;
                open.Enqueue(next, candidate);
            }
        }
        return reached;
    }

    /// <summary>The triangles whose three corners are all among the given points.</summary>
    public List<int> TrianglesAmong(IEnumerable<int> points)
    {
        bool[] chosen = new bool[PointCount];
        foreach (int point in points)
            if (point >= 0 && point < chosen.Length) chosen[point] = true;
        List<int> triangles = new();
        for (int t = 0; t < _triangles.Length; t += 3)
            if (chosen[_triangles[t]] && chosen[_triangles[t + 1]] && chosen[_triangles[t + 2]]) triangles.Add(t / 3);
        return triangles;
    }

    /// <summary>The surface area of a set of triangles, in the model's units squared.</summary>
    public double AreaOf(IEnumerable<int> triangles)
    {
        double total = 0;
        foreach (int triangle in triangles)
        {
            int a = _triangles[triangle * 3] * 3, b = _triangles[triangle * 3 + 1] * 3, c = _triangles[triangle * 3 + 2] * 3;
            double ux = _positions[b] - _positions[a], uy = _positions[b + 1] - _positions[a + 1], uz = _positions[b + 2] - _positions[a + 2];
            double vx = _positions[c] - _positions[a], vy = _positions[c + 1] - _positions[a + 1], vz = _positions[c + 2] - _positions[a + 2];
            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
            total += 0.5 * Math.Sqrt(x * x + y * y + z * z);
        }
        return total;
    }

    /// <summary>The three corner points of a triangle.</summary>
    public (int A, int B, int C) CornersOf(int triangle) => (_triangles[triangle * 3], _triangles[triangle * 3 + 1], _triangles[triangle * 3 + 2]);

    /// <summary>Distance along the surface between two points, or a negative number if they are not joined.</summary>
    public double SurfaceDistance(int from, int to)
    {
        List<int> path = ShortestPath(from, to);
        return path.Count == 0 ? -1 : LengthOf(path);
    }
}
