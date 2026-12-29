// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

/// <summary>
/// A tree of boxes over a surface's triangles, for finding the first one a
/// line meets: the thickness map's lines into the bone (SurfaceThickness),
/// and a piece's own triangles for a pointer's line (pieces cut for
/// practice, PC-4). The triangles are given as corner numbers into a list
/// of points (x y z each); nothing here changes them.
/// </summary>
public sealed class TriangleTree
{
    private readonly float[] _p;
    private readonly int[] _corners;
    private readonly int[] _order;           // triangle numbers, those of a leaf together
    private readonly float[] _boxes;  // six per node: low x y z, high x y z
    private readonly int[] _nodes;    // two per node: for a branch its two children; for a leaf its first place in _order and -(its count) - 1
    private const int LeafSize = 4;
    /// <summary>Below this many triangles a part of the tree is built by one thread.</summary>
    private const int SharedFrom = 20000;

    public TriangleTree(float[] positions, int[] corners, CancellationToken cancel = default)
    {
        _p = positions;
        _corners = corners;
        int count = corners.Length / 3;
        _order = new int[count];
        float[] middle = new float[count * 3];
        ParallelOptions options = LongWork.Options(cancel);
        ParallelSteps.Runs(count, options, (from, to) =>
        {
            for (int t = from; t < to; t++)
            {
                _order[t] = t;
                for (int axis = 0; axis < 3; axis++)
                    middle[t * 3 + axis] = (positions[corners[t * 3] * 3 + axis] + positions[corners[t * 3 + 1] * 3 + axis] + positions[corners[t * 3 + 2] * 3 + axis]) / 3f;
            }
        });
        // The two halves of a node are built at once, by different threads, near the top of the tree; each part
        // keeps its nodes in the order one thread would have made them (a node, then its first half, then its second).
        Part whole = Build(0, count, middle, options, depth: 0);
        _boxes = whole.Boxes.ToArray();
        _nodes = whole.Nodes.ToArray();
    }

    /// <summary>A part of the tree: its nodes numbered from 0, as one thread would make them.</summary>
    private sealed class Part
    {
        public readonly List<float> Boxes = new();
        public readonly List<int> Nodes = new();
    }

    /// <summary>Make the part for triangles _order[from .. to): its first node and those under it.</summary>
    private Part Build(int from, int to, float[] middle, ParallelOptions options, int depth)
    {
        Part part = new();
        int threads = Math.Max(1, options.MaxDegreeOfParallelism);
        if (threads == 1 || to - from < SharedFrom || (1 << depth) >= threads * 2)
        {
            BuildInto(part, from, to, middle, options.CancellationToken);
            return part;
        }
        if (!Split(part, from, to, middle, out int half)) return part;
        Part? left = null, right = null;
        Parallel.Invoke(options,
            () => left = Build(from, half, middle, options, depth + 1),
            () => right = Build(half, to, middle, options, depth + 1));
        Append(part, left!, 0);
        Append(part, right!, 1);
        return part;
    }

    /// <summary>Put a part's nodes after its parent's, numbered on from there, and make it the parent's first or second half.</summary>
    private static void Append(Part parent, Part child, int which)
    {
        int offset = parent.Nodes.Count / 2;
        parent.Nodes[which] = offset;
        parent.Boxes.AddRange(child.Boxes);
        for (int k = 0; k < child.Nodes.Count; k += 2)
        {
            int first = child.Nodes[k], second = child.Nodes[k + 1];
            // A leaf points into the triangles' order, which is shared; a branch to nodes of the part, which move.
            if (second < 0) { parent.Nodes.Add(first); parent.Nodes.Add(second); }
            else { parent.Nodes.Add(first + offset); parent.Nodes.Add(second + offset); }
        }
    }

    /// <summary>One thread: the node for triangles _order[from .. to) and those under it, appended to the part.</summary>
    private void BuildInto(Part part, int from, int to, float[] middle, CancellationToken cancel)
    {
        if ((part.Nodes.Count & 4095) == 0)
        {
            cancel.ThrowIfCancellationRequested();
            LongWork.Breathe(cancel);
        }
        int node = part.Nodes.Count / 2;
        if (!Split(part, from, to, middle, out int half)) return;
        int left = part.Nodes.Count / 2;
        BuildInto(part, from, half, middle, cancel);
        int right = part.Nodes.Count / 2;
        BuildInto(part, half, to, middle, cancel);
        part.Nodes[node * 2] = left;
        part.Nodes[node * 2 + 1] = right;
    }

    /// <summary>
    /// Add the node for triangles _order[from .. to) to the part, with its
    /// box. A leaf (few triangles, or all their middles at one place along
    /// the longest way) is filled in and false returned; otherwise the
    /// triangles are put in order of their middles along the longest way,
    /// split at the middle one (half), and true returned.
    /// </summary>
    private bool Split(Part part, int from, int to, float[] middle, out int half)
    {
        int node = part.Nodes.Count / 2;
        part.Nodes.Add(0); part.Nodes.Add(0);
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
        part.Boxes.AddRange(low);
        part.Boxes.AddRange(high);
        int spanAxis = 0;
        for (int axis = 1; axis < 3; axis++)
            if (midHigh[axis] - midLow[axis] > midHigh[spanAxis] - midLow[spanAxis]) spanAxis = axis;
        half = (from + to) / 2;
        if (to - from <= LeafSize || midHigh[spanAxis] - midLow[spanAxis] <= 0)
        {
            part.Nodes[node * 2] = from;
            part.Nodes[node * 2 + 1] = -(to - from) - 1;
            return false;
        }
        // Split at the middle of the triangles' middles along the longest way.
        Array.Sort(_order, from, to - from, Comparer<int>.Create((x, y) => middle[x * 3 + spanAxis].CompareTo(middle[y * 3 + spanAxis])));
        return true;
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
