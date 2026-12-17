// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core.Tests.OneCore;

// As it was before the work was shared out among processors (2026-11-30), kept
// unchanged so that the tests can show the shared-out work gives exactly the same.

/// <summary>
/// How thick the bone is at each point of its surface (V-14 of the viewer
/// plan, the thickness map): the distance from the point, straight in, to
/// the next surface of the bone, where that line leaves it. On a scan of a
/// bone's outside only, that is its other face: through the whole bone, the
/// thickness of a plate (the skull's vault, the scapula's blade, the iliac
/// fossa) or the breadth of a shaft. On a CT scan that also has the inner
/// surface of the cortex, it is the cortex's thickness.
///
/// The line goes in square to the surface (against the point's outward
/// direction) and the first triangle it meets beyond the point's own is
/// found with a tree of boxes over the triangles. It must leave there, the
/// triangle facing the way the line goes; where it meets a face turned
/// toward it instead (it has left by an opening, or the scan's directions
/// are muddled), or meets nothing (an open scan), the point has no value
/// (NaN). Each point's value is then the middle one of its own and its
/// neighbours', so that a line that slipped through a crack between
/// triangles does not show as a spot. Worked out off the main thread.
/// </summary>
public static class SurfaceThickness
{
    /// <summary>The thickness at every point, in the model's units; NaN where it cannot be told.</summary>
    public static float[] Of(SurfaceGraph graph, CancellationToken cancel = default)
    {
        int count = graph.PointCount;
        float[] raw = new float[count];
        if (count == 0 || graph.TriangleCount == 0) return raw;
        TriangleTree tree = new(graph.Positions, graph.TrianglesForCutting);
        float[] p = graph.Positions, n = graph.Normals;
        int[] corners = graph.TrianglesForCutting;
        double skip = Math.Max(SurfaceCurvature.UsualEdge(graph) * 1e-3, 1e-9);
        ParallelOptions options = new() { CancellationToken = cancel };
        Parallel.For(0, count, options, () => new int[128], (i, _, stack) =>
        {
            double ox = p[i * 3], oy = p[i * 3 + 1], oz = p[i * 3 + 2];
            double dx = -n[i * 3], dy = -n[i * 3 + 1], dz = -n[i * 3 + 2];
            (double t, int triangle) = tree.FirstHit(ox, oy, oz, dx, dy, dz, skip, i, stack);
            if (triangle < 0) { raw[i] = float.NaN; return stack; }
            // The face met must look the way the line goes: the bone's other side, seen from inside.
            int a = corners[triangle * 3], b = corners[triangle * 3 + 1], c = corners[triangle * 3 + 2];
            double facing = (n[a * 3] + n[b * 3] + n[c * 3]) * dx + (n[a * 3 + 1] + n[b * 3 + 1] + n[c * 3 + 1]) * dy + (n[a * 3 + 2] + n[b * 3 + 2] + n[c * 3 + 2]) * dz;
            raw[i] = facing > 0 ? (float)t : float.NaN;
            return stack;
        }, _ => { });

        // The middle value of each point and its neighbours, those with a value.
        float[] result = new float[count];
        int[] start = graph.EdgeStart, to = graph.EdgeTo;
        Parallel.For(0, count, options, () => new List<float>(16), (i, _, near) =>
        {
            near.Clear();
            if (float.IsFinite(raw[i])) near.Add(raw[i]);
            for (int e = start[i]; e < start[i + 1]; e++)
                if (float.IsFinite(raw[to[e]])) near.Add(raw[to[e]]);
            // Fewer than half of them with a value: the point has none either.
            int all = start[i + 1] - start[i] + 1;
            if (near.Count * 2 < all || near.Count == 0) { result[i] = float.NaN; return near; }
            near.Sort();
            result[i] = near.Count % 2 == 1 ? near[near.Count / 2] : (near[near.Count / 2 - 1] + near[near.Count / 2]) * 0.5f;
            return near;
        }, _ => { });
        return result;
    }

    /// <summary>
    /// The range a colour scale should span for these thicknesses: from
    /// nothing to a thickness that 95 in a hundred of the points do not
    /// pass, so that a few very thick places do not leave the rest one tone.
    /// Zero when there are none.
    /// </summary>
    public static double RangeOf(float[] values)
    {
        List<float> found = new();
        int step = Math.Max(1, values.Length / 200000);
        for (int i = 0; i < values.Length; i += step)
            if (float.IsFinite(values[i]) && values[i] >= 0) found.Add(values[i]);
        if (found.Count == 0) return 0;
        found.Sort();
        double range = found[Math.Min(found.Count - 1, (int)(found.Count * 0.95))];
        return range > 0 ? range : found[^1];
    }

    /// <summary>A tree of boxes over a surface's triangles, for finding the first one a line meets.</summary>
    internal sealed class TriangleTree
    {
        private readonly float[] _p;
        private readonly int[] _corners;
        private readonly int[] _order;           // triangle numbers, those of a leaf together
        private readonly List<float> _boxList = new();
        private readonly List<int> _nodeList = new();
        private readonly float[] _boxes;  // six per node: low x y z, high x y z
        private readonly int[] _nodes;    // two per node: for a branch its two children; for a leaf its first place in _order and -(its count) - 1
        private const int LeafSize = 4;

        public TriangleTree(float[] positions, int[] corners)
        {
            _p = positions;
            _corners = corners;
            int count = corners.Length / 3;
            _order = new int[count];
            float[] middle = new float[count * 3];
            for (int t = 0; t < count; t++)
            {
                _order[t] = t;
                for (int axis = 0; axis < 3; axis++)
                    middle[t * 3 + axis] = (positions[corners[t * 3] * 3 + axis] + positions[corners[t * 3 + 1] * 3 + axis] + positions[corners[t * 3 + 2] * 3 + axis]) / 3f;
            }
            Build(0, count, middle);
            _boxes = _boxList.ToArray();
            _nodes = _nodeList.ToArray();
        }

        /// <summary>Make the node for triangles _order[from .. to), and those under it. Returns its number.</summary>
        private int Build(int from, int to, float[] middle)
        {
            int node = _nodeList.Count / 2;
            _nodeList.Add(0); _nodeList.Add(0);
            float[] low = { float.MaxValue, float.MaxValue, float.MaxValue }, high = { float.MinValue, float.MinValue, float.MinValue };
            float[] midLow = { float.MaxValue, float.MaxValue, float.MaxValue }, midHigh = { float.MinValue, float.MinValue, float.MinValue };
            for (int k = from; k < to; k++)
            {
                int t = _order[k];
                for (int corner = 0; corner < 3; corner++)
                    for (int axis = 0; axis < 3; axis++)
                    {
                        float v = _p[_corners[t * 3 + corner] * 3 + axis];
                        if (v < low[axis]) low[axis] = v;
                        if (v > high[axis]) high[axis] = v;
                    }
                for (int axis = 0; axis < 3; axis++)
                {
                    midLow[axis] = Math.Min(midLow[axis], middle[t * 3 + axis]);
                    midHigh[axis] = Math.Max(midHigh[axis], middle[t * 3 + axis]);
                }
            }
            _boxList.AddRange(low);
            _boxList.AddRange(high);
            int spanAxis = 0;
            for (int axis = 1; axis < 3; axis++)
                if (midHigh[axis] - midLow[axis] > midHigh[spanAxis] - midLow[spanAxis]) spanAxis = axis;
            if (to - from <= LeafSize || midHigh[spanAxis] - midLow[spanAxis] <= 0)
            {
                _nodeList[node * 2] = from;
                _nodeList[node * 2 + 1] = -(to - from) - 1;
                return node;
            }
            // Split at the middle of the triangles' middles along the longest way.
            int half = (from + to) / 2;
            Array.Sort(_order, from, to - from, Comparer<int>.Create((x, y) => middle[x * 3 + spanAxis].CompareTo(middle[y * 3 + spanAxis])));
            int left = Build(from, half, middle);
            int right = Build(half, to, middle);
            _nodeList[node * 2] = left;
            _nodeList[node * 2 + 1] = right;
            return node;
        }

        /// <summary>
        /// The first triangle a line from a point meets, farther than a small
        /// distance and not one of the point's own triangles; with how far
        /// along the line it is. (-1, -1 for none.)
        /// </summary>
        public (double T, int Triangle) FirstHit(double ox, double oy, double oz, double dx, double dy, double dz, double skip, int fromPoint, int[] stack)
        {
            double best = double.MaxValue;
            int found = -1;
            // A way straight along an axis would divide by nothing: a hair off it instead.
            double ix = 1 / (dx == 0 ? 1e-12 : dx), iy = 1 / (dy == 0 ? 1e-12 : dy), iz = 1 / (dz == 0 ? 1e-12 : dz);
            int top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                int node = stack[--top];
                if (!Meets(node, ox, oy, oz, ix, iy, iz, best)) continue;
                int first = _nodes[node * 2], second = _nodes[node * 2 + 1];
                if (second < 0)
                {
                    int count = -second - 1;
                    for (int k = first; k < first + count; k++)
                    {
                        int t = _order[k];
                        int a = _corners[t * 3], b = _corners[t * 3 + 1], c = _corners[t * 3 + 2];
                        if (a == fromPoint || b == fromPoint || c == fromPoint) continue;
                        double along = Crossing(a, b, c, ox, oy, oz, dx, dy, dz);
                        if (along > skip && along < best)
                        {
                            best = along;
                            found = t;
                        }
                    }
                    continue;
                }
                if (top + 2 > stack.Length) continue;
                stack[top++] = first;
                stack[top++] = second;
            }
            return found < 0 ? (-1, -1) : (best, found);
        }

        private bool Meets(int node, double ox, double oy, double oz, double ix, double iy, double iz, double best)
        {
            int b = node * 6;
            double t1 = (_boxes[b] - ox) * ix, t2 = (_boxes[b + 3] - ox) * ix;
            double near = Math.Min(t1, t2), far = Math.Max(t1, t2);
            t1 = (_boxes[b + 1] - oy) * iy; t2 = (_boxes[b + 4] - oy) * iy;
            near = Math.Max(near, Math.Min(t1, t2)); far = Math.Min(far, Math.Max(t1, t2));
            t1 = (_boxes[b + 2] - oz) * iz; t2 = (_boxes[b + 5] - oz) * iz;
            near = Math.Max(near, Math.Min(t1, t2)); far = Math.Min(far, Math.Max(t1, t2));
            return far >= Math.Max(near, 0) && near <= best;
        }

        /// <summary>How far along the line it crosses the triangle, or -1 when it does not (Möller and Trumbore).</summary>
        private double Crossing(int a, int b, int c, double ox, double oy, double oz, double dx, double dy, double dz)
        {
            double ax = _p[a * 3], ay = _p[a * 3 + 1], az = _p[a * 3 + 2];
            double e1x = _p[b * 3] - ax, e1y = _p[b * 3 + 1] - ay, e1z = _p[b * 3 + 2] - az;
            double e2x = _p[c * 3] - ax, e2y = _p[c * 3 + 1] - ay, e2z = _p[c * 3 + 2] - az;
            double px = dy * e2z - dz * e2y, py = dz * e2x - dx * e2z, pz = dx * e2y - dy * e2x;
            double det = e1x * px + e1y * py + e1z * pz;
            if (Math.Abs(det) < 1e-18) return -1;
            double inv = 1 / det;
            double sx = ox - ax, sy = oy - ay, sz = oz - az;
            double u = (sx * px + sy * py + sz * pz) * inv;
            if (u < 0 || u > 1) return -1;
            double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
            double v = (dx * qx + dy * qy + dz * qz) * inv;
            if (v < 0 || u + v > 1) return -1;
            return (e2x * qx + e2y * qy + e2z * qz) * inv;
        }
    }
}
