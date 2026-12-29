// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

/// <summary>
/// How curved the surface is at each point (V-04 of the viewer plan, the
/// curvature map): the mean curvature, signed so that a convex surface (a
/// crest, a tubercle, a condyle) is positive and a concave one (a fossa, a
/// groove, a notch) negative, in one over the model's units. A ball of
/// radius R gives 1/R everywhere; a flat surface 0; a saddle about 0.
///
/// At each point a smooth surface (a quadric, as the "osculating jet" of
/// geometry processing) is fitted by weighted least squares to the points
/// within a radius, reached along the surface's own edges so that a thin
/// plate's other face is not taken in; the curvature is that surface's,
/// at the point. The radius sets the scale: small for fine relief (pitting,
/// the edges of a facet), large for the broad shape (a fossa, a condyle).
/// Worked out off the main thread, in parallel. Nothing here changes a scan.
/// </summary>
public static class SurfaceCurvature
{
    /// <summary>How large a patch round each point the curvature is measured over.</summary>
    public enum Detail { Fine, Medium, Broad }

    /// <summary>The patch's radius as a share of the scan's size (the diagonal of the box round it).</summary>
    public static double ShareOf(Detail detail) => detail switch { Detail.Fine => 0.01, Detail.Broad => 0.06, _ => 0.025 };

    /// <summary>Never fewer points than this round a point: a patch with fewer holds no curvature.</summary>
    public const int FewestPoints = 8;

    /// <summary>At most this many points of a patch are gathered (the nearest along the surface), a bound on the time taken on a dense scan.</summary>
    public const int MostPoints = 6000;

    /// <summary>At most this many of them are fitted to, taken evenly from those gathered: enough for a sound fit.</summary>
    public const int MostFitted = 800;

    /// <summary>The patch's radius is never under this many times the usual distance between neighbouring points.</summary>
    public const double FewestEdges = 4;

    /// <summary>
    /// The patch's radius for a level of detail: its share of the scan's
    /// size, but never under four times the usual distance between
    /// neighbouring points, so that a coarse scan still has points enough
    /// in every patch, and the triangles' own roughness is not what is shown.
    /// </summary>
    public static double RadiusFor(SurfaceGraph graph, Detail detail)
    {
        if (graph.PointCount == 0) return 1;
        float[] p = graph.Positions;
        double[] low = { double.MaxValue, double.MaxValue, double.MaxValue }, high = { double.MinValue, double.MinValue, double.MinValue };
        object gate = new();
        ParallelSteps.Runs(graph.PointCount, LongWork.Options(), (from, to) =>
        {
            double[] runLow = { double.MaxValue, double.MaxValue, double.MaxValue }, runHigh = { double.MinValue, double.MinValue, double.MinValue };
            for (int i = from * 3; i < to * 3; i += 3)
                for (int axis = 0; axis < 3; axis++)
                {
                    runLow[axis] = Math.Min(runLow[axis], p[i + axis]);
                    runHigh[axis] = Math.Max(runHigh[axis], p[i + axis]);
                }
            lock (gate)
                for (int axis = 0; axis < 3; axis++)
                {
                    low[axis] = Math.Min(low[axis], runLow[axis]);
                    high[axis] = Math.Max(high[axis], runHigh[axis]);
                }
        });
        double size = Math.Sqrt(Square(high[0] - low[0]) + Square(high[1] - low[1]) + Square(high[2] - low[2]));
        return Math.Max(size * ShareOf(detail), FewestEdges * UsualEdge(graph));
    }

    /// <summary>The middle length of the edges joining neighbouring points (from a sample of them, on a large scan).</summary>
    public static double UsualEdge(SurfaceGraph graph)
    {
        int[] start = graph.EdgeStart, to = graph.EdgeTo;
        float[] p = graph.Positions;
        int points = graph.PointCount;
        if (points == 0 || to.Length == 0) return 0;
        int step = Math.Max(1, points / 20000);
        List<double> lengths = new();
        for (int i = 0; i < points; i += step)
            for (int e = start[i]; e < start[i + 1]; e++)
            {
                int j = to[e];
                if (j < i) continue;
                lengths.Add(Math.Sqrt(Square(p[i * 3] - p[j * 3]) + Square(p[i * 3 + 1] - p[j * 3 + 1]) + Square(p[i * 3 + 2] - p[j * 3 + 2])));
            }
        if (lengths.Count == 0) return 0;
        // The middle one, found without sorting them all.
        double[] all = lengths.ToArray();
        return ParallelSteps.Nth(all, all.Length, all.Length / 2);
    }

    /// <summary>
    /// The mean curvature at every point of the surface, convex positive,
    /// in one over the model's units, measured over a patch of the radius
    /// given. A point whose patch holds too few points, or lies in one
    /// line, gets NaN (no value).
    ///
    /// The curvature over a patch changes little within a quarter of its
    /// radius, so it is worked out at points spread that far apart over the
    /// whole surface (every point is that close to one of them, along the
    /// surface), and each point takes the values of those near it, the
    /// nearer counting more. The time taken is then much the same whatever
    /// the level of detail. The points near a point are found along the
    /// surface's edges, so a thin plate's two faces keep their own values.
    /// </summary>
    public static float[] MeanCurvature(SurfaceGraph graph, double radius, CancellationToken cancel = default)
    {
        int count = graph.PointCount;
        float[] result = new float[count];
        if (count == 0 || radius <= 0) return result;
        double spacing = radius / 4;

        // Points spread over the surface, each at least a spacing from the others along it.
        Patch near = new(count);
        bool[] covered = new bool[count];
        List<int> centres = new();
        int[] reached = new int[MostPoints];
        for (int i = 0; i < count; i++)
        {
            if (covered[i]) continue;
            if ((centres.Count & 1023) == 0) cancel.ThrowIfCancellationRequested();
            centres.Add(i);
            int found = near.Gather(graph, i, spacing, reached);
            for (int k = 0; k < found; k++) covered[reached[k]] = true;
        }

        // The curvature at each of them, in parallel.
        float[] atCentre = new float[centres.Count];
        ParallelOptions options = LongWork.Options(cancel);
        Parallel.For(0, centres.Count, options, () => new Patch(count), (c, _, patch) =>
        {
            if ((c & 255) == 0) LongWork.Breathe(cancel);
            atCentre[c] = (float)patch.CurvatureAt(graph, centres[c], radius);
            return patch;
        }, _ => { });

        // Each point: the values of the centres within one and a half spacings of it, the nearer counting more.
        // The points near each centre are gathered in parallel; each point then adds up its centres' values
        // in the centres' order, so that its sums are exactly those of adding them one centre after another.
        double spread = spacing * 1.5;
        float[] p = graph.Positions;
        int[][] nearCentre = new int[centres.Count][];
        int[] heard = new int[count + 1];
        Parallel.For(0, centres.Count, options, () => (new Patch(count), new int[MostPoints]), (c, _, work) =>
        {
            if ((c & 255) == 0) LongWork.Breathe(cancel);
            if (!float.IsFinite(atCentre[c])) { nearCentre[c] = Array.Empty<int>(); return work; }
            int found = work.Item1.Gather(graph, centres[c], spread, work.Item2);
            int[] those = new int[found];
            Array.Copy(work.Item2, those, found);
            nearCentre[c] = those;
            foreach (int q in those) Interlocked.Increment(ref heard[q]);
            return work;
        }, _ => { });
        int[] heardStart = new int[count + 1];
        for (int i = 0; i < count; i++) heardStart[i + 1] = heardStart[i] + heard[i];
        int[] next = (int[])heardStart.Clone();
        int[] heardFrom = new int[heardStart[count]];
        Parallel.For(0, centres.Count, options, c =>
        {
            foreach (int q in nearCentre[c]) heardFrom[Interlocked.Increment(ref next[q]) - 1] = c;
        });
        ParallelSteps.Runs(count, options, (from, to) =>
        {
            for (int q = from; q < to; q++)
            {
                int first = heardStart[q], last = heardStart[q + 1];
                if (last - first > 1) Array.Sort(heardFrom, first, last - first);
                double sum = 0, weight = 0;
                for (int k = first; k < last; k++)
                {
                    int c = heardFrom[k], centre = centres[c];
                    double d = Math.Sqrt(Square(p[q * 3] - p[centre * 3]) + Square(p[q * 3 + 1] - p[centre * 3 + 1]) + Square(p[q * 3 + 2] - p[centre * 3 + 2]));
                    double w = 1 - d / spread + 1e-6;
                    sum += w * atCentre[c];
                    weight += w;
                }
                result[q] = weight > 0 ? (float)(sum / weight) : float.NaN;
            }
        });
        return result;
    }

    /// <summary>
    /// The range a colour scale should span for these values: a curvature
    /// that 95 in a hundred of the points do not pass, either way, so that
    /// a few sharp corners do not leave the rest of the scan all one tone.
    /// Zero when there are no values.
    /// </summary>
    public static double RangeOf(float[] values)
    {
        int step = Math.Max(1, values.Length / 200000);
        float[] sizes = ParallelSteps.Sample(values, step, float.IsFinite, Math.Abs, LongWork.Options());
        if (sizes.Length == 0) return 0;
        // The value at that place in order, found by selection rather than a full sort; the largest when it is nothing.
        double range = ParallelSteps.Nth(sizes, sizes.Length, Math.Min(sizes.Length - 1, (int)(sizes.Length * 0.95)));
        if (range > 0) return range;
        float largest = sizes[0];
        foreach (float size in sizes) largest = Math.Max(largest, size);
        return largest;
    }

    /// <summary>The values for a run of the model's vertices as given (one part of it), from the values at the surface's points.</summary>
    public static float[] ForVertices(SurfaceGraph graph, float[] atPoints, int firstVertex, int vertexCount)
    {
        float[] values = new float[vertexCount];
        ParallelSteps.Runs(vertexCount, LongWork.Options(), (from, to) =>
        {
            for (int k = from; k < to; k++)
            {
                int vertex = firstVertex + k;
                values[k] = vertex >= 0 && vertex < graph.VertexCount ? atPoints[graph.PointOfVertex(vertex)] : float.NaN;
            }
        });
        return values;
    }

    private static double Square(double x) => x * x;

    /// <summary>The working space for one thread: which points were reached from which centre, and the points of the patch.</summary>
    private sealed class Patch
    {
        private readonly int[] _seen;
        private int _stamp;
        private readonly int[] _points = new int[MostPoints];

        public Patch(int count)
        {
            _seen = new int[count];
        }

        /// <summary>
        /// The points within a distance of a centre that can be reached from it
        /// along the surface's edges without leaving that distance, nearest
        /// first (the centre itself first), at most as many as the list holds.
        /// </summary>
        public int Gather(SurfaceGraph graph, int centre, double radius, int[] into)
        {
            float[] p = graph.Positions;
            int[] start = graph.EdgeStart, to = graph.EdgeTo;
            double cx = p[centre * 3], cy = p[centre * 3 + 1], cz = p[centre * 3 + 2];
            double reach = radius * radius;
            int most = into.Length;
            if (++_stamp == int.MaxValue)
            {
                Array.Clear(_seen);
                _stamp = 1;
            }
            int found = 0, next = 0;
            into[found++] = centre;
            _seen[centre] = _stamp;
            while (next < found && found < most)
            {
                int point = into[next++];
                for (int e = start[point]; e < start[point + 1] && found < most; e++)
                {
                    int other = to[e];
                    if (_seen[other] == _stamp) continue;
                    _seen[other] = _stamp;
                    double d2 = Square(p[other * 3] - cx) + Square(p[other * 3 + 1] - cy) + Square(p[other * 3 + 2] - cz);
                    if (d2 <= reach) into[found++] = other;
                }
            }
            return found;
        }

        public double CurvatureAt(SurfaceGraph graph, int centre, double radius)
        {
            float[] p = graph.Positions, n = graph.Normals;
            double cx = p[centre * 3], cy = p[centre * 3 + 1], cz = p[centre * 3 + 2];
            double reach = radius * radius;
            int found = Gather(graph, centre, radius, _points);
            if (found < FewestPoints) return double.NaN;

            // Each point counts less the farther it is: a bell that falls to a third at the rim. On a dense scan, an even share of the points is enough.
            double spread = 1.0 / reach;
            int stride = Math.Max(1, (found + MostFitted - 1) / MostFitted);
            double nx = 0, ny = 0, nz = 0;
            for (int k = 0; k < found; k += stride)
            {
                int q = _points[k];
                double w = Math.Exp(-spread * (Square(p[q * 3] - cx) + Square(p[q * 3 + 1] - cy) + Square(p[q * 3 + 2] - cz)));
                nx += w * n[q * 3]; ny += w * n[q * 3 + 1]; nz += w * n[q * 3 + 2];
            }
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (length < 1e-12) { nx = n[centre * 3]; ny = n[centre * 3 + 1]; nz = n[centre * 3 + 2]; length = Math.Sqrt(nx * nx + ny * ny + nz * nz); }
            if (length < 1e-12) return double.NaN;
            nx /= length; ny /= length; nz /= length;

            // Two directions along the surface, square to the outward direction and to each other.
            double ux, uy, uz;
            if (Math.Abs(nx) < 0.9) { ux = 0; uy = nz; uz = -ny; } else { ux = -nz; uy = 0; uz = nx; }
            double ul = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            ux /= ul; uy /= ul; uz /= ul;
            double vx = ny * uz - nz * uy, vy = nz * ux - nx * uz, vz = nx * uy - ny * ux;

            // Height above the plane through the centre, z = a x² + b xy + c y² + d x + e y + f, in units of the radius so the sums stay well scaled.
            Span<double> m = stackalloc double[36];
            Span<double> rhs = stackalloc double[6];
            Span<double> row = stackalloc double[6];
            double scale = 1.0 / radius;
            for (int k = 0; k < found; k += stride)
            {
                int q = _points[k];
                double dx = p[q * 3] - cx, dy = p[q * 3 + 1] - cy, dz = p[q * 3 + 2] - cz;
                double w = Math.Exp(-spread * (dx * dx + dy * dy + dz * dz));
                double x = (dx * ux + dy * uy + dz * uz) * scale, y = (dx * vx + dy * vy + dz * vz) * scale, z = (dx * nx + dy * ny + dz * nz) * scale;
                row[0] = x * x; row[1] = x * y; row[2] = y * y; row[3] = x; row[4] = y; row[5] = 1;
                for (int r = 0; r < 6; r++)
                {
                    double wr = w * row[r];
                    rhs[r] += wr * z;
                    for (int c = r; c < 6; c++) m[r * 6 + c] += wr * row[c];
                }
            }
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < r; c++) m[r * 6 + c] = m[c * 6 + r];
            if (!Solve(m, rhs)) return double.NaN;

            // The fitted surface's mean curvature at the centre, back in the model's units; the sign turned so that convex is positive.
            double a = rhs[0], b = rhs[1], cc = rhs[2], sx = rhs[3], sy = rhs[4];
            double fxx = 2 * a, fxy = b, fyy = 2 * cc;
            double g = 1 + sx * sx + sy * sy;
            double mean = ((1 + sy * sy) * fxx - 2 * sx * sy * fxy + (1 + sx * sx) * fyy) / (2 * Math.Pow(g, 1.5));
            return -mean * scale;
        }

        /// <summary>Solve m · x = rhs in place (x in rhs), by elimination with the largest pivot. False when the points settle no surface.</summary>
        private static bool Solve(Span<double> m, Span<double> rhs)
        {
            const int size = 6;
            double largest = 0;
            for (int i = 0; i < size; i++) largest = Math.Max(largest, Math.Abs(m[i * size + i]));
            if (largest <= 0) return false;
            for (int col = 0; col < size; col++)
            {
                int pivot = col;
                for (int r = col + 1; r < size; r++)
                    if (Math.Abs(m[r * size + col]) > Math.Abs(m[pivot * size + col])) pivot = r;
                if (Math.Abs(m[pivot * size + col]) < largest * 1e-12) return false;
                if (pivot != col)
                {
                    for (int c = 0; c < size; c++) (m[col * size + c], m[pivot * size + c]) = (m[pivot * size + c], m[col * size + c]);
                    (rhs[col], rhs[pivot]) = (rhs[pivot], rhs[col]);
                }
                for (int r = col + 1; r < size; r++)
                {
                    double factor = m[r * size + col] / m[col * size + col];
                    if (factor == 0) continue;
                    for (int c = col; c < size; c++) m[r * size + c] -= factor * m[col * size + c];
                    rhs[r] -= factor * rhs[col];
                }
            }
            for (int r = size - 1; r >= 0; r--)
            {
                double sum = rhs[r];
                for (int c = r + 1; c < size; c++) sum -= m[r * size + c] * rhs[c];
                rhs[r] = sum / m[r * size + r];
            }
            return true;
        }
    }
}
