// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// Figures for a whole scan, on one page: how big it is (its greatest
/// length, breadth and the size across both, as the board measures them,
/// and along the body's directions once its views are set up), its surface
/// area, its volume when it is closed, how many pieces it is in, and how
/// fine it is (triangles, points, how far apart neighbouring points are),
/// with its open edges. Every part of the scan's file counts, loose pieces
/// too. Nothing here changes the scan.
/// </summary>
public sealed class ScanFigures
{
    public int Points { get; private init; }
    /// <summary>Triangles with three different corners; a triangle collapsed to a line or a point holds no surface and is left out.</summary>
    public int Triangles { get; private init; }
    /// <summary>Triangles collapsed to a line or a point (two corners at one place), left out of the rest.</summary>
    public int Collapsed { get; private init; }
    /// <summary>Separate pieces: triangles joined through shared points make one piece.</summary>
    public int Pieces { get; private init; }
    /// <summary>Edges that border one triangle only: the rims of holes, or where the scan stops.</summary>
    public int OpenEdges { get; private init; }
    /// <summary>Edges shared by more than two triangles.</summary>
    public int CrowdedEdges { get; private init; }
    /// <summary>Edges whose two triangles face opposite ways round, so the surface has no one outside.</summary>
    public int TurnedEdges { get; private init; }
    public double Area { get; private init; }
    /// <summary>The volume inside, in the model's units cubed; NaN unless the scan is closed and its triangles all face one way.</summary>
    public double Volume { get; private init; } = double.NaN;
    /// <summary>How far apart neighbouring points are (along triangle edges): on average, least and most.</summary>
    public double MeanEdge { get; private init; }
    public double ShortestEdge { get; private init; }
    public double LongestEdge { get; private init; }
    /// <summary>The greatest length (between the two points farthest apart), the greatest breadth square to it, and the size square to both.</summary>
    public double GreatestLength { get; private init; }
    public double GreatestBreadth { get; private init; }
    public double Across { get; private init; }
    /// <summary>The size along the scan's superior, right and anterior directions; none until its views are set up.</summary>
    public (double TopToBottom, double SideToSide, double FrontToBack)? AlongBody { get; private init; }

    /// <summary>Closed: every edge joins two triangles, and there is surface.</summary>
    public bool Closed => Triangles > 0 && OpenEdges == 0 && CrowdedEdges == 0;

    /// <summary>Work out the figures for a scan's surface. Takes a moment on a large scan: call it off the main thread.</summary>
    public static ScanFigures Of(SurfaceGraph surface, ModelOrientation? orientation)
    {
        float[] p = surface.PointsForCutting;
        int[] t = surface.TrianglesForCutting;
        int pointCount = surface.PointCount;

        // Worked about the middle of the scan, for sound sums far from the origin.
        double[] low = { double.MaxValue, double.MaxValue, double.MaxValue }, high = { double.MinValue, double.MinValue, double.MinValue };
        for (int i = 0; i < pointCount; i++)
            for (int k = 0; k < 3; k++)
            {
                low[k] = Math.Min(low[k], p[i * 3 + k]);
                high[k] = Math.Max(high[k], p[i * 3 + k]);
            }
        double[] middle = pointCount == 0 ? new double[3] : new[] { (low[0] + high[0]) / 2, (low[1] + high[1]) / 2, (low[2] + high[2]) / 2 };

        // Each triangle's three edges, as (lower point, higher point) and the way round it runs.
        int triangleCount = t.Length / 3, kept = 0, collapsed = 0;
        long[] edges = new long[triangleCount * 3];
        sbyte[] ways = new sbyte[triangleCount * 3];
        int[] parent = Enumerable.Range(0, pointCount).ToArray();
        int Root(int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }
        double area = 0, volume = 0;
        int e = 0;
        for (int i = 0; i < triangleCount; i++)
        {
            int a = t[i * 3], b = t[i * 3 + 1], c = t[i * 3 + 2];
            if (a == b || b == c || a == c) { collapsed++; continue; }
            kept++;
            double ax = p[a * 3] - middle[0], ay = p[a * 3 + 1] - middle[1], az = p[a * 3 + 2] - middle[2];
            double bx = p[b * 3] - middle[0], by = p[b * 3 + 1] - middle[1], bz = p[b * 3 + 2] - middle[2];
            double cx = p[c * 3] - middle[0], cy = p[c * 3 + 1] - middle[1], cz = p[c * 3 + 2] - middle[2];
            double ux = bx - ax, uy = by - ay, uz = bz - az, vx = cx - ax, vy = cy - ay, vz = cz - az;
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            area += Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
            // The volume under each triangle, seen from the middle; summed over a closed surface it is the volume inside.
            volume += (ax * (by * cz - bz * cy) + ay * (bz * cx - bx * cz) + az * (bx * cy - by * cx)) / 6;
            foreach ((int from, int to) in new[] { (a, b), (b, c), (c, a) })
            {
                edges[e] = from < to ? ((long)from << 32) | (uint)to : ((long)to << 32) | (uint)from;
                ways[e++] = (sbyte)(from < to ? 1 : -1);
            }
            int ra = Root(a), rb = Root(b), rc = Root(c);
            if (ra != rb) parent[ra] = rb;
            rb = Root(b);
            if (rc != rb) parent[rc] = rb;
        }
        Array.Resize(ref edges, e);
        Array.Resize(ref ways, e);
        Array.Sort(edges, ways);

        int open = 0, crowded = 0, turned = 0, unique = 0;
        double sum = 0, shortest = double.PositiveInfinity, longest = 0;
        for (int i = 0; i < e;)
        {
            int j = i, way = 0;
            while (j < e && edges[j] == edges[i]) way += ways[j++];
            int shared = j - i;
            if (shared == 1) open++;
            else if (shared > 2) crowded++;
            else if (way != 0) turned++;
            int from = (int)(edges[i] >> 32), to = (int)(edges[i] & 0xffffffff);
            double dx = p[from * 3] - p[to * 3], dy = p[from * 3 + 1] - p[to * 3 + 1], dz = p[from * 3 + 2] - p[to * 3 + 2];
            double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            sum += length;
            shortest = Math.Min(shortest, length);
            longest = Math.Max(longest, length);
            unique++;
            i = j;
        }

        HashSet<int> roots = new();
        for (int i = 0; i < triangleCount; i++)
        {
            int a = t[i * 3], b = t[i * 3 + 1], c = t[i * 3 + 2];
            if (a != b && b != c && a != c) roots.Add(Root(a));
        }

        double greatest = 0, breadth = 0, across = 0;
        if (BoardMeasure.GreatestLengthAxis(surface) is { } lengthAxis)
        {
            greatest = Extent(p, lengthAxis);
            if (BoardMeasure.GreatestBreadthAxis(surface, lengthAxis) is { } breadthAxis)
            {
                breadth = Extent(p, breadthAxis);
                double[] third = Unit(Cross(lengthAxis, breadthAxis));
                across = Extent(p, third);
            }
        }

        bool closed = kept > 0 && open == 0 && crowded == 0;
        return new ScanFigures
        {
            Points = pointCount,
            Triangles = kept,
            Collapsed = collapsed,
            Pieces = roots.Count,
            OpenEdges = open,
            CrowdedEdges = crowded,
            TurnedEdges = turned,
            Area = area,
            Volume = closed && turned == 0 ? Math.Abs(volume) : double.NaN,
            MeanEdge = unique > 0 ? sum / unique : 0,
            ShortestEdge = unique > 0 ? shortest : 0,
            LongestEdge = longest,
            GreatestLength = greatest,
            GreatestBreadth = breadth,
            Across = across,
            AlongBody = orientation == null || pointCount == 0 ? null
                : (Extent(p, Unit(orientation.Superior)), Extent(p, Unit(orientation.Right)), Extent(p, Unit(orientation.Anterior))),
        };
    }

    /// <summary>
    /// The figures in words, under three headings (Size, Surface, Fineness),
    /// in the app's unit and marked when the scale is not confirmed
    /// (<see cref="Measure"/>).
    /// </summary>
    public List<(string Heading, List<string> Lines)> Lines()
    {
        List<string> size = new()
        {
            $"Greatest length: {Measure.Show(GreatestLength)}",
            $"Greatest breadth, square to its length: {Measure.Show(GreatestBreadth)}",
            $"Across both, square to its length and breadth: {Measure.Show(Across)}",
        };
        size.Add(AlongBody is { } body
            ? $"Along its set-up directions: top to bottom {Measure.Show(body.TopToBottom)}, side to side {Measure.Show(body.SideToSide)}, front to back {Measure.Show(body.FrontToBack)}"
            : "Along the body's directions: once its views are set up.");

        List<string> surface = new() { $"Area: {Measure.ShowArea(Area)}" };
        if (!double.IsNaN(Volume)) surface.Add($"Volume: {Measure.ShowVolume(Volume)}");
        else if (OpenEdges > 0) surface.Add($"Volume: not given. The scan is open ({Count(OpenEdges, "edge")} border one triangle only: holes, or where the scan stops), so it holds no volume.");
        else if (CrowdedEdges > 0) surface.Add($"Volume: not given. {Count(CrowdedEdges, "edge")} are shared by more than two triangles, so the scan has no one inside.");
        else if (TurnedEdges > 0) surface.Add($"Volume: not given. Its triangles do not all face the same way ({Count(TurnedEdges, "edge")} lie between triangles facing opposite ways).");
        else surface.Add("Volume: not given. The scan has no surface.");
        surface.Add(Pieces <= 1 ? "In one piece." : $"In {N(Pieces)} separate pieces; every piece counts in these figures.");

        List<string> fineness = new()
        {
            $"{Count(Triangles, "triangle")}, {Count(Points, "point")}",
            $"Distance between neighbouring points: {Measure.Show(MeanEdge)} on average ({Measure.Show(ShortestEdge)} to {Measure.Show(LongestEdge)})",
            Closed ? "Closed: every edge joins two triangles." : $"Open edges: {N(OpenEdges)}",
        };
        if (CrowdedEdges > 0) fineness.Add($"Edges shared by more than two triangles: {N(CrowdedEdges)}");
        if (TurnedEdges > 0) fineness.Add($"Edges between triangles facing opposite ways: {N(TurnedEdges)}");
        if (Collapsed > 0) fineness.Add($"Triangles collapsed to a line or a point, left out: {N(Collapsed)}");
        return new() { ("Size", size), ("Surface", surface), ("Fineness", fineness) };
    }

    private static string Count(int n, string word) => $"{N(n)} {word}{(n == 1 ? "" : "s")}";

    /// <summary>A whole number with its thousands marked, the same on every computer, as the app's other figures are.</summary>
    private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static double Extent(float[] p, double[] axis)
    {
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        for (int i = 0, n = p.Length / 3; i < n; i++)
        {
            double at = axis[0] * p[i * 3] + axis[1] * p[i * 3 + 1] + axis[2] * p[i * 3 + 2];
            low = Math.Min(low, at);
            high = Math.Max(high, at);
        }
        return high >= low ? high - low : 0;
    }

    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

    private static double[] Unit(double[] a)
    {
        double l = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
        return l > 0 ? new[] { a[0] / l, a[1] / l, a[2] / l } : new double[] { 0, 0, 1 };
    }
}
