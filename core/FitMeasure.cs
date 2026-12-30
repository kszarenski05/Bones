// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// A shape fitted to spots on a scan by least squares: a sphere (the head of
/// a femur or humerus), a circle (a rim or an opening), a plane (a flat
/// facet, or a reference to measure from) or a cylinder (a shaft, and its
/// axis). The spots are either picked one by one or are the surface points
/// of an area painted with the brush. The fit is worked out from the spots
/// each time, so only the spots (or the paint) and the kind of shape are
/// kept. How well it fits is given as the spots' average and greatest
/// distance from the shape: the bone's own departure from the ideal shape,
/// plus any slip in picking.
/// </summary>
public static class FitMeasure
{
    public const string Sphere = "sphere", Circle = "circle", Plane = "plane", Cylinder = "cylinder";

    public static readonly string[] Shapes = { Sphere, Circle, Plane, Cylinder };

    /// <summary>
    /// The fewest spots each shape needs. Five spots can lie on several
    /// cylinders at once, so a cylinder asks for six.
    /// </summary>
    public static int Fewest(string shape) => shape switch { Sphere => 4, Cylinder => 6, _ => 3 };

    public static string Title(string shape) => shape switch { Sphere => "Sphere", Circle => "Circle", Cylinder => "Cylinder", _ => "Plane" };

    /// <summary>Why spots do not settle a shape.</summary>
    public const string TooFew = "too few", OnOneLine = "on one line", InOnePlane = "in one plane", Unknown = "unknown shape", Unsettled = "not settled";

    /// <summary>The most spots a fit to paint uses; more painted points than this are thinned evenly.</summary>
    public const int MostSpots = 5000;

    /// <summary>True for a fitted shape whose spots are the surface points of paint, not spots picked one by one.</summary>
    public static bool FromPaint(Annotation annotation) =>
        annotation.Kind == AnnotationKind.Fit && annotation.Path.Count == 0 && annotation.Painted.Count > 0;

    /// <summary>
    /// The spots a fitted feature is fitted to: those picked, or the surface
    /// points of its paint, taken evenly down to <see cref="MostSpots"/>. Paint
    /// has none without the surface it was painted on (the scan's points must
    /// number what they did). <paramref name="painted"/> is how many points
    /// are painted (0 for picked spots).
    /// </summary>
    public static List<double[]> SpotsOf(Annotation annotation, SurfaceGraph? surface, out int painted)
    {
        painted = 0;
        if (!FromPaint(annotation)) return annotation.Path;
        // Paint laid on the scan's own points before there were finer ones is fitted to as it was, so that a figure already taken does not change.
        if (surface != null && annotation.PaintedOf == surface.OfScan.PointCount) surface = surface.OfScan;
        if (surface?.PaintOf(annotation) is not { } on) return new List<double[]>();
        List<int> points = on.OrderBy(p => p).ToList();
        painted = points.Count;
        int every = Math.Max(1, (points.Count + MostSpots - 1) / MostSpots);
        return points.Where((_, i) => i % every == 0).Select(surface.PositionOf).ToList();
    }

    /// <summary>The shape a fitted feature's spots or paint settle, or none, with the reason.</summary>
    public static Fitted? Of(Annotation annotation, SurfaceGraph? surface, out string problem)
    {
        problem = Unknown;
        if (annotation.Kind != AnnotationKind.Fit || annotation.Fit == null) return null;
        return Of(annotation.Fit, SpotsOf(annotation, surface, out _), out problem);
    }

    /// <summary>
    /// A fitted shape: its middle (a sphere's or circle's centre, the plane's
    /// point nearest the spots' middle, or the point of a cylinder's axis
    /// halfway between where its spots end along it), its direction (a
    /// circle's or plane's normal, a cylinder's axis; none for a sphere), its
    /// radius (none for a plane), the spots' root-mean-square and greatest
    /// distance from it, and for a cylinder how far its spots reach along
    /// the axis.
    /// </summary>
    public sealed record Fitted(string Shape, double[] Centre, double[] Normal, double Radius, double Rms, double Greatest, int Spots, double Length = 0)
    {
        public double Diameter => Radius * 2;
    }

    /// <summary>Fit a shape to spots. None when they do not settle it, with the reason.</summary>
    public static Fitted? Of(string shape, IReadOnlyList<double[]> spots, out string problem)
    {
        problem = "";
        if (!Shapes.Contains(shape)) { problem = Unknown; return null; }
        if (spots.Count < Fewest(shape) || spots.Any(p => p.Length != 3 || !p.All(double.IsFinite))) { problem = TooFew; return null; }
        (double[] middle, double[] values, double[][] axes) = Spread(spots);
        double reach = Math.Sqrt(Math.Max(values[0], 0));
        // Spread along the second direction tells a line from a plane; along the third, a plane from a solid.
        if (reach <= 0 || Math.Sqrt(Math.Max(values[1], 0)) < reach * 1e-3) { problem = OnOneLine; return null; }
        double[] normal = axes[2];
        switch (shape)
        {
            case Cylinder:
            {
                // Spots in one plane (a ring at one height, or two lines along the side) leave the axis unsettled.
                if (Math.Sqrt(Math.Max(values[2], 0)) < reach * 1e-3) { problem = InOnePlane; return null; }
                if (CylinderOf(spots, middle, axes, reach) is not { } c) { problem = Unsettled; return null; }
                List<double> along = spots.Select(p => Dot(Minus(p, c.Point), c.Axis)).ToList();
                double low = along.Min(), high = along.Max();
                double[] centre = Plus(c.Point, Scale(c.Axis, (low + high) / 2));
                List<double> off = spots.Select(p => AxisDistance(p, c.Point, c.Axis) - c.R).ToList();
                return new Fitted(Cylinder, centre, c.Axis, c.R, Rms(off), off.Max(Math.Abs), spots.Count, high - low);
            }
            case Plane:
            {
                List<double> off = spots.Select(p => Dot(Minus(p, middle), normal)).ToList();
                return new Fitted(Plane, middle, normal, 0, Rms(off), off.Max(Math.Abs), spots.Count);
            }
            case Circle:
            {
                double[] u = axes[0], v = axes[1];
                List<double[]> flat = spots.Select(p => new[] { Dot(Minus(p, middle), u), Dot(Minus(p, middle), v) }).ToList();
                if (CircleIn2D(flat) is not { } c) { problem = OnOneLine; return null; }
                double[] centre = Plus(middle, Plus(Scale(u, c.X), Scale(v, c.Y)));
                // How far each spot lies from the circle, in space: off the ring within the plane, and off the plane.
                List<double> off = spots.Select(p =>
                {
                    double[] d = Minus(p, centre);
                    double up = Dot(d, normal), across = Math.Sqrt(Math.Max(Dot(d, d) - up * up, 0)) - c.R;
                    return Math.Sqrt(up * up + across * across);
                }).ToList();
                return new Fitted(Circle, centre, normal, c.R, Rms(off), off.Max(), spots.Count);
            }
            default:
            {
                if (Math.Sqrt(Math.Max(values[2], 0)) < reach * 1e-3) { problem = InOnePlane; return null; }
                if (SphereOf(spots, middle) is not { } s) { problem = InOnePlane; return null; }
                List<double> off = spots.Select(p => Length(Minus(p, s.Centre)) - s.R).ToList();
                return new Fitted(Sphere, s.Centre, new double[] { 0, 0, 1 }, s.R, Rms(off), off.Max(Math.Abs), spots.Count);
            }
        }
    }

    /// <summary>
    /// A sphere: first the algebraic fit (x² + y² + z² + ax + by + cz + d = 0,
    /// linear), then the true distances made least by Gauss-Newton steps.
    /// </summary>
    private static (double[] Centre, double R)? SphereOf(IReadOnlyList<double[]> spots, double[] middle)
    {
        // Worked about the spots' middle, for sound numbers far from the origin.
        List<double[]> p = spots.Select(s => Minus(s, middle)).ToList();
        double[,] m = new double[4, 4];
        double[] rhs = new double[4];
        foreach (double[] q in p)
        {
            double[] row = { q[0], q[1], q[2], 1 };
            double target = -(q[0] * q[0] + q[1] * q[1] + q[2] * q[2]);
            for (int i = 0; i < 4; i++)
            {
                rhs[i] += row[i] * target;
                for (int j = 0; j < 4; j++) m[i, j] += row[i] * row[j];
            }
        }
        if (Solve(m, rhs) is not { } a) return null;
        double[] centre = { -a[0] / 2, -a[1] / 2, -a[2] / 2 };
        double r2 = Dot(centre, centre) - a[3];
        if (r2 <= 0 || !double.IsFinite(r2)) return null;
        double r = Math.Sqrt(r2);
        for (int step = 0; step < 50; step++)
        {
            double[,] jtj = new double[4, 4];
            double[] jtr = new double[4];
            foreach (double[] q in p)
            {
                double[] d = Minus(q, centre);
                double length = Length(d);
                if (length < 1e-12) continue;
                double residual = length - r;
                double[] j = { -d[0] / length, -d[1] / length, -d[2] / length, -1 };
                for (int i = 0; i < 4; i++)
                {
                    jtr[i] += j[i] * residual;
                    for (int k = 0; k < 4; k++) jtj[i, k] += j[i] * j[k];
                }
            }
            if (Solve(jtj, jtr) is not { } delta) break;
            for (int i = 0; i < 3; i++) centre[i] -= delta[i];
            r -= delta[3];
            if (Math.Abs(delta[0]) + Math.Abs(delta[1]) + Math.Abs(delta[2]) + Math.Abs(delta[3]) < 1e-12 * Math.Max(1, r)) break;
        }
        if (!(r > 0) || !double.IsFinite(r)) return null;
        return (Plus(centre, middle), Math.Abs(r));
    }

    /// <summary>A circle in the plane: the algebraic fit, then the true distances made least.</summary>
    private static (double X, double Y, double R)? CircleIn2D(IReadOnlyList<double[]> flat)
    {
        double[,] m = new double[3, 3];
        double[] rhs = new double[3];
        foreach (double[] q in flat)
        {
            double[] row = { q[0], q[1], 1 };
            double target = -(q[0] * q[0] + q[1] * q[1]);
            for (int i = 0; i < 3; i++)
            {
                rhs[i] += row[i] * target;
                for (int j = 0; j < 3; j++) m[i, j] += row[i] * row[j];
            }
        }
        if (Solve(m, rhs) is not { } a) return null;
        double x = -a[0] / 2, y = -a[1] / 2, r2 = x * x + y * y - a[2];
        if (r2 <= 0 || !double.IsFinite(r2)) return null;
        double r = Math.Sqrt(r2);
        for (int step = 0; step < 50; step++)
        {
            double[,] jtj = new double[3, 3];
            double[] jtr = new double[3];
            foreach (double[] q in flat)
            {
                double dx = q[0] - x, dy = q[1] - y, length = Math.Sqrt(dx * dx + dy * dy);
                if (length < 1e-12) continue;
                double residual = length - r;
                double[] j = { -dx / length, -dy / length, -1 };
                for (int i = 0; i < 3; i++)
                {
                    jtr[i] += j[i] * residual;
                    for (int k = 0; k < 3; k++) jtj[i, k] += j[i] * j[k];
                }
            }
            if (Solve(jtj, jtr) is not { } delta) break;
            x -= delta[0];
            y -= delta[1];
            r -= delta[2];
            if (Math.Abs(delta[0]) + Math.Abs(delta[1]) + Math.Abs(delta[2]) < 1e-12 * Math.Max(1, r)) break;
        }
        return r > 0 && double.IsFinite(r) ? (x, y, Math.Abs(r)) : null;
    }

    /// <summary>
    /// A cylinder: started along each of the three directions the spots
    /// spread (the greatest first), through the centre of the circle they make
    /// seen along it; then the axis and radius that make the spots' true
    /// distances from the cylinder least, by damped Gauss-Newton steps
    /// (Levenberg-Marquardt), until a full step would gain next to nothing.
    /// The start that ends with the least sum is kept.
    /// The axis comes back with its largest part positive, so that the same
    /// spots always give the same direction.
    /// </summary>
    private static (double[] Point, double[] Axis, double R)? CylinderOf(IReadOnlyList<double[]> spots, double[] middle, double[][] axes, double reach)
    {
        // Worked about the spots' middle, for sound numbers far from the origin.
        List<double[]> p = spots.Select(s => Minus(s, middle)).ToList();
        (double[] Point, double[] Axis, double R, double Sum)? best = null;
        foreach (double[] start in axes)
        {
            double[] u = Across(start), v = Cross(start, u);
            List<double[]> seen = p.Select(q => new[] { Dot(q, u), Dot(q, v) }).ToList();
            if (CircleIn2D(seen) is not { } c) continue;
            if (Refine(p, Plus(Scale(u, c.X), Scale(v, c.Y)), start, c.R, reach) is not { } fitted) continue;
            // A later start is kept only when it fits clearly better: spots that lie exactly on more than one cylinder keep the first.
            if (best == null || fitted.Sum + 1e-18 * reach * reach * p.Count < best.Value.Sum * 0.999) best = fitted;
        }
        if (best is not { } found) return null;
        double[] axis = found.Axis;
        int largest = Math.Abs(axis[0]) >= Math.Abs(axis[1]) && Math.Abs(axis[0]) >= Math.Abs(axis[2]) ? 0 : Math.Abs(axis[1]) >= Math.Abs(axis[2]) ? 1 : 2;
        if (axis[largest] < 0) axis = Scale(axis, -1);
        return (Plus(found.Point, middle), axis, found.R);
    }

    /// <summary>One start of the cylinder's fit, refined: the axis moved and tilted, and the radius changed, while the sum of squared distances falls.</summary>
    private static (double[] Point, double[] Axis, double R, double Sum)? Refine(List<double[]> p, double[] point, double[] axis, double r, double reach)
    {
        double SumOf(double[] at, double[] along, double radius)
        {
            double sum = 0;
            foreach (double[] q in p) { double e = AxisDistance(q, at, along) - radius; sum += e * e; }
            return sum;
        }
        axis = Unit(axis);
        point = Minus(point, Scale(axis, Dot(point, axis)));
        double current = SumOf(point, axis, r), damping = 1e-3;
        for (int step = 0; step < 200; step++)
        {
            double[] u = Across(axis), v = Cross(axis, u);
            double[,] jtj = new double[5, 5];
            double[] jtr = new double[5];
            foreach (double[] q in p)
            {
                double[] d = Minus(q, point);
                double along = Dot(d, axis);
                double[] w = Minus(d, Scale(axis, along));
                double rho = Length(w);
                if (rho < 1e-12) continue;
                double nu = Dot(w, u) / rho, nv = Dot(w, v) / rho;
                // How the distance changes as the axis moves across (u, v), tilts toward (u, v), and as the radius grows.
                double[] j = { -nu, -nv, -along * nu, -along * nv, -1 };
                double residual = rho - r;
                for (int i = 0; i < 5; i++)
                {
                    jtr[i] += j[i] * residual;
                    for (int k = 0; k < 5; k++) jtj[i, k] += j[i] * j[k];
                }
            }
            // Done when even an undamped step would bring the sum down by next to nothing (or the spots lie on the cylinder).
            if (current <= 1e-26 * reach * reach * p.Count) break;
            if (Solve(jtj, jtr) is { } full && full[0] * jtr[0] + full[1] * jtr[1] + full[2] * jtr[2] + full[3] * jtr[3] + full[4] * jtr[4] <= current * 1e-12) break;
            // A step is taken only when it brings the sum down; until one does, the step is damped further.
            bool taken = false;
            for (int attempt = 0; attempt < 30 && !taken; attempt++)
            {
                double[,] damped = (double[,])jtj.Clone();
                for (int i = 0; i < 5; i++) damped[i, i] += damping * Math.Max(jtj[i, i], 1e-12);
                if (Solve(damped, jtr) is not { } delta) { damping *= 10; continue; }
                double[] nextAxis = Unit(Minus(axis, Plus(Scale(u, delta[2]), Scale(v, delta[3]))));
                double[] nextPoint = Minus(point, Plus(Scale(u, delta[0]), Scale(v, delta[1])));
                nextPoint = Minus(nextPoint, Scale(nextAxis, Dot(nextPoint, nextAxis)));
                double nextR = r - delta[4], nextSum = SumOf(nextPoint, nextAxis, nextR);
                if (!double.IsFinite(nextSum) || nextSum > current) { damping *= 10; continue; }
                (point, axis, r, current) = (nextPoint, nextAxis, nextR, nextSum);
                damping = Math.Max(damping / 10, 1e-12);
                taken = true;
            }
            if (!taken) break;
        }
        return Sound();

        (double[] Point, double[] Axis, double R, double Sum)? Sound() =>
            r > 0 && double.IsFinite(r) && r < reach * 1e6 && point.All(double.IsFinite) && axis.All(double.IsFinite) ? (point, axis, r, current) : null;
    }

    /// <summary>How far a point lies from a line through <paramref name="point"/> along the unit <paramref name="axis"/>.</summary>
    private static double AxisDistance(double[] p, double[] point, double[] axis)
    {
        double[] d = Minus(p, point);
        double along = Dot(d, axis);
        return Math.Sqrt(Math.Max(Dot(d, d) - along * along, 0));
    }

    /// <summary>A unit direction square to a unit direction.</summary>
    private static double[] Across(double[] n) => Unit(Cross(n, Math.Abs(n[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 }));

    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

    /// <summary>
    /// The spots' middle, and how they spread: the variances along three
    /// directions at right angles, largest first, and those directions (the
    /// eigenvalues and eigenvectors of their scatter, by Jacobi rotations).
    /// </summary>
    public static (double[] Middle, double[] Values, double[][] Axes) Spread(IReadOnlyList<double[]> spots)
    {
        double[] middle = new double[3];
        foreach (double[] p in spots) for (int i = 0; i < 3; i++) middle[i] += p[i] / spots.Count;
        double[,] a = new double[3, 3];
        foreach (double[] p in spots)
        {
            double[] d = Minus(p, middle);
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) a[i, j] += d[i] * d[j] / spots.Count;
        }
        double[,] v = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 50; sweep++)
        {
            double off = Math.Abs(a[0, 1]) + Math.Abs(a[0, 2]) + Math.Abs(a[1, 2]);
            if (off < 1e-30) break;
            for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    if (theta == 0) t = 1;
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (int k = 0; k < 3; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq;
                        a[k, q] = s * akp + c * akq;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk;
                        a[q, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double vkp = v[k, p], vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq;
                        v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        int[] order = Enumerable.Range(0, 3).OrderByDescending(i => a[i, i]).ToArray();
        double[] values = order.Select(i => a[i, i]).ToArray();
        double[][] axes = order.Select(i => Unit(new[] { v[0, i], v[1, i], v[2, i] })).ToArray();
        return (middle, values, axes);
    }

    /// <summary>Gaussian elimination with partial pivoting; none for a matrix too near singular.</summary>
    private static double[]? Solve(double[,] m, double[] rhs)
    {
        int n = rhs.Length;
        double[,] a = (double[,])m.Clone();
        double[] b = (double[])rhs.Clone();
        double scale = 0;
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) scale = Math.Max(scale, Math.Abs(a[i, j]));
        if (scale == 0) return null;
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < n; row++) if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col])) pivot = row;
            if (Math.Abs(a[pivot, col]) < scale * 1e-14) return null;
            if (pivot != col)
            {
                for (int k = 0; k < n; k++) (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
                (b[col], b[pivot]) = (b[pivot], b[col]);
            }
            for (int row = col + 1; row < n; row++)
            {
                double f = a[row, col] / a[col, col];
                for (int k = col; k < n; k++) a[row, k] -= f * a[col, k];
                b[row] -= f * b[col];
            }
        }
        double[] x = new double[n];
        for (int row = n - 1; row >= 0; row--)
        {
            double sum = b[row];
            for (int k = row + 1; k < n; k++) sum -= a[row, k] * x[k];
            x[row] = sum / a[row, row];
        }
        return x.All(double.IsFinite) ? x : null;
    }

    private static double Rms(IReadOnlyList<double> values) => Math.Sqrt(values.Sum(v => v * v) / Math.Max(values.Count, 1));
    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    private static double Length(double[] a) => Math.Sqrt(Dot(a, a));
    private static double[] Minus(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    private static double[] Plus(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
    private static double[] Scale(double[] a, double s) => new[] { a[0] * s, a[1] * s, a[2] * s };
    private static double[] Unit(double[] a) { double l = Length(a); return l > 0 ? Scale(a, 1 / l) : new double[] { 0, 0, 1 }; }
}
