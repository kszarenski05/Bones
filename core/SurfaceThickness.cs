// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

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
        TriangleTree tree = new(graph.Positions, graph.TrianglesForCutting, cancel);
        float[] p = graph.Positions, n = graph.Normals;
        int[] corners = graph.TrianglesForCutting;
        double skip = Math.Max(SurfaceCurvature.UsualEdge(graph) * 1e-3, 1e-9);
        ParallelOptions options = LongWork.Options(cancel);
        Parallel.For(0, count, options, () => new int[128], (i, _, stack) =>
        {
            if ((i & 4095) == 0) LongWork.Breathe(cancel);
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
        int step = Math.Max(1, values.Length / 200000);
        float[] found = ParallelSteps.Sample(values, step, v => float.IsFinite(v) && v >= 0, v => v, LongWork.Options());
        if (found.Length == 0) return 0;
        // The value at that place in order, found by selection rather than a full sort; the largest when it is nothing.
        double range = ParallelSteps.Nth(found, found.Length, Math.Min(found.Length - 1, (int)(found.Length * 0.95)));
        if (range > 0) return range;
        float largest = found[0];
        foreach (float value in found) largest = Math.Max(largest, value);
        return largest;
    }
}
