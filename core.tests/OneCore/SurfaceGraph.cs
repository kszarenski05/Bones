// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;

namespace Bones.Core.Tests.OneCore;

// As it was before the work was shared out among processors (2026-11-30), kept
// unchanged so that the tests can show the shared-out work gives exactly the same.

/// <summary>
/// A model's surface as a web of points joined by triangle edges, for
/// working out features that follow the surface: the shortest way from one
/// picked point to another, and the patch of surface around a point.
/// Nothing here changes the model.
/// </summary>
public sealed class SurfaceGraph
{
    private readonly float[] _positions;      // welded points, x y z
    private readonly int[] _weld;             // for each vertex of the model as given, the welded point it is
    private readonly float[] _normals;        // one per welded point
    private readonly int[] _triangles;        // welded point numbers, three per triangle, in the model's own order
    private readonly int[] _edgeStart;        // for point i, its neighbours are _edgeTo[_edgeStart[i] .. _edgeStart[i + 1])
    private readonly int[] _edgeTo;
    private readonly float[] _edgeLength;
    private readonly Dictionary<long, List<int>> _grid = new();
    private readonly float _cell;
    private readonly float[] _min = new float[3];

    public int PointCount => _positions.Length / 3;
    /// <summary>The points (x y z each, those at one place already made one) and the triangles' corners, for cutting sections of this surface.</summary>
    internal float[] PointsForCutting => _positions;
    internal int[] TrianglesForCutting => _triangles;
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

    /// <param name="positions">x, y, z for every vertex of the model.</param>
    /// <param name="indices">Three vertex numbers per triangle.</param>
    /// <param name="normals">The model's own normals, or null to work them out from the triangles (counter-clockwise outward).</param>
    public SurfaceGraph(float[] positions, int[] indices, float[]? normals = null)
    {
        int vertexCount = positions.Length / 3;

        // Vertices at exactly the same place are one point of the surface.
        int[] weld = new int[vertexCount];
        Dictionary<(float, float, float), int> seen = new(vertexCount);
        List<float> points = new(positions.Length);
        for (int i = 0; i < vertexCount; i++)
        {
            (float, float, float) key = (positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
            if (!seen.TryGetValue(key, out int point))
            {
                point = points.Count / 3;
                seen[key] = point;
                points.Add(key.Item1); points.Add(key.Item2); points.Add(key.Item3);
            }
            weld[i] = point;
        }
        _weld = weld;
        _positions = points.ToArray();
        int pointCount = PointCount;

        _triangles = new int[indices.Length];
        for (int i = 0; i < indices.Length; i++) _triangles[i] = weld[indices[i]];

        // Normals: the model's own where given, averaged over the vertices welded together.
        double[] sum = new double[pointCount * 3];
        if (normals != null)
        {
            for (int i = 0; i < vertexCount; i++)
                for (int axis = 0; axis < 3; axis++) sum[weld[i] * 3 + axis] += normals[i * 3 + axis];
        }
        else
        {
            for (int t = 0; t < _triangles.Length; t += 3)
            {
                int a = _triangles[t] * 3, b = _triangles[t + 1] * 3, c = _triangles[t + 2] * 3;
                double ux = _positions[b] - _positions[a], uy = _positions[b + 1] - _positions[a + 1], uz = _positions[b + 2] - _positions[a + 2];
                double vx = _positions[c] - _positions[a], vy = _positions[c + 1] - _positions[a + 1], vz = _positions[c + 2] - _positions[a + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                foreach (int corner in new[] { a, b, c })
                {
                    sum[corner] += nx; sum[corner + 1] += ny; sum[corner + 2] += nz;
                }
            }
        }
        _normals = new float[pointCount * 3];
        for (int i = 0; i < pointCount; i++)
        {
            double length = Math.Sqrt(sum[i * 3] * sum[i * 3] + sum[i * 3 + 1] * sum[i * 3 + 1] + sum[i * 3 + 2] * sum[i * 3 + 2]);
            if (length > 0)
                for (int axis = 0; axis < 3; axis++) _normals[i * 3 + axis] = (float)(sum[i * 3 + axis] / length);
            else _normals[i * 3 + 2] = 1f;
        }

        // Edges, each stored from both ends, without repeats.
        HashSet<long> unique = new();
        int[] degree = new int[pointCount + 1];
        for (int t = 0; t < _triangles.Length; t += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                int a = _triangles[t + k], b = _triangles[t + (k + 1) % 3];
                if (a == b) continue;
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (unique.Add(key)) { degree[a]++; degree[b]++; }
            }
        }
        _edgeStart = new int[pointCount + 1];
        for (int i = 0; i < pointCount; i++) _edgeStart[i + 1] = _edgeStart[i] + degree[i];
        _edgeTo = new int[_edgeStart[pointCount]];
        _edgeLength = new float[_edgeTo.Length];
        int[] filled = new int[pointCount];
        foreach (long key in unique)
        {
            int a = (int)(key >> 32), b = (int)(key & 0xffffffff);
            float length = (float)Distance(a, b);
            _edgeTo[_edgeStart[a] + filled[a]] = b; _edgeLength[_edgeStart[a] + filled[a]++] = length;
            _edgeTo[_edgeStart[b] + filled[b]] = a; _edgeLength[_edgeStart[b] + filled[b]++] = length;
        }

        // A grid of boxes for finding the point nearest a picked position.
        float[] max = { float.MinValue, float.MinValue, float.MinValue };
        _min[0] = _min[1] = _min[2] = float.MaxValue;
        for (int i = 0; i < _positions.Length; i += 3)
            for (int axis = 0; axis < 3; axis++)
            {
                _min[axis] = Math.Min(_min[axis], _positions[i + axis]);
                max[axis] = Math.Max(max[axis], _positions[i + axis]);
            }
        float extent = pointCount == 0 ? 1f : Math.Max(max[0] - _min[0], Math.Max(max[1] - _min[1], max[2] - _min[2]));
        _cell = Math.Max(extent / Math.Clamp((float)Math.Cbrt(Math.Max(pointCount, 1)) * 0.8f, 2f, 200f), 1e-6f);
        for (int i = 0; i < pointCount; i++)
        {
            long key = CellKey(CellOf(_positions[i * 3], 0), CellOf(_positions[i * 3 + 1], 1), CellOf(_positions[i * 3 + 2], 2));
            if (!_grid.TryGetValue(key, out List<int>? list)) _grid[key] = list = new List<int>(4);
            list.Add(i);
        }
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
    public int NearestPoint(double x, double y, double z)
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
                if (!_grid.TryGetValue(CellKey(ix, iy, iz), out List<int>? list)) continue;
                foreach (int point in list)
                {
                    double dx = _positions[point * 3] - x, dy = _positions[point * 3 + 1] - y, dz = _positions[point * 3 + 2] - z;
                    double squared = dx * dx + dy * dy + dz * dz;
                    if (squared < bestSquared) { bestSquared = squared; best = point; }
                }
            }
            if (best >= 0 && Math.Sqrt(bestSquared) <= ring * _cell) break;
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
        for (int t = 0; t < _triangles.Length; t += 3)
        {
            if (reached.ContainsKey(_triangles[t]) && reached.ContainsKey(_triangles[t + 1]) && reached.ContainsKey(_triangles[t + 2]))
                triangles.Add(t / 3);
        }
        return triangles;
    }

    /// <summary>Every surface point within a distance of a centre point, measured along the surface. The centre is included.</summary>
    public List<int> Reach(int centre, double radius)
    {
        List<int> points = new();
        if (centre < 0 || centre >= PointCount) return points;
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
        points.AddRange(reached.Keys);
        return points;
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
