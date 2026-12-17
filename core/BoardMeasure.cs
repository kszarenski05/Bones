// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// Measuring as an osteometric board does: the bone lies between two
/// parallel plates, closed on it along one direction, and the reading is the
/// distance between the plates: how far the scan reaches along that
/// direction. The direction is chosen in one of several ways (its greatest
/// length, its greatest breadth, one of the scan's set-up directions, or a
/// line picked on it). A board measurement keeps the direction and the two
/// points of the scan the plates touch; its figure is worked out from them.
/// </summary>
public static class BoardMeasure
{
    /// <summary>How the direction was chosen.</summary>
    public const string Greatest = "greatest", Breadth = "breadth", Superior = "superior", Right = "right", Anterior = "anterior", Line = "line";

    public static readonly string[] Ways = { Greatest, Breadth, Superior, Right, Anterior, Line };

    /// <summary>The name a new measurement of each way is given.</summary>
    public static string Title(string way) => way switch
    {
        Greatest => "Greatest length",
        Breadth => "Greatest breadth",
        Superior => "Top to bottom",
        Right => "Side to side",
        Anterior => "Front to back",
        _ => "Board length",
    };

    /// <summary>A direction and how it was chosen, as one word: "greatest;0;0;1".</summary>
    public static string Word(string way, double[] axis) =>
        string.Join(";", new[] { way }.Concat(axis.Select(a => a.ToString("R", CultureInfo.InvariantCulture))));

    /// <summary>Read a board's word: its way and its direction (made one long). None for anything that is not sound.</summary>
    public static (string Way, double[] Axis)? FromWord(string? word)
    {
        if (string.IsNullOrWhiteSpace(word)) return null;
        string[] parts = word.Split(';');
        if (parts.Length != 4 || !Ways.Contains(parts[0])) return null;
        double[] axis = new double[3];
        for (int i = 0; i < 3; i++)
            if (!double.TryParse(parts[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out axis[i]) || !double.IsFinite(axis[i])) return null;
        double length = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
        if (length < 1e-12) return null;
        return (parts[0], new[] { axis[0] / length, axis[1] / length, axis[2] / length });
    }

    /// <summary>The reading of a board measurement: the distance between its plates, along its direction. Not a number for one that is not sound.</summary>
    public static double LengthOf(Annotation board)
    {
        if (board.Kind != AnnotationKind.Board || board.Path.Count != 2 || FromWord(board.Board) is not { } read) return double.NaN;
        double[] a = board.Path[0], b = board.Path[1];
        return Math.Abs(Dot(read.Axis, b) - Dot(read.Axis, a));
    }

    /// <summary>
    /// Where the plates are: the middles of the two plates, on the line along
    /// the direction through the middle of the two points they touch. None for
    /// a measurement that is not sound.
    /// </summary>
    public static (double[] Low, double[] High, double[] Axis)? Plates(Annotation board)
    {
        if (board.Kind != AnnotationKind.Board || board.Path.Count != 2 || FromWord(board.Board) is not { } read) return null;
        double[] a = board.Path[0], b = board.Path[1], axis = read.Axis;
        double[] middle = { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 };
        double m = Dot(axis, middle), low = Math.Min(Dot(axis, a), Dot(axis, b)), high = Math.Max(Dot(axis, a), Dot(axis, b));
        double[] At(double along) => new[] { middle[0] + axis[0] * (along - m), middle[1] + axis[1] * (along - m), middle[2] + axis[2] * (along - m) };
        return (At(low), At(high), axis);
    }

    /// <summary>
    /// Measure a scan's surface with a board along a direction. The plates
    /// touch the scan's lowest and highest points along it; the measurement
    /// keeps those two points (low first) and the direction. None when the
    /// surface has fewer than two points or the direction has no length.
    /// </summary>
    public static Annotation? Measure(SurfaceGraph surface, string way, double[] axis)
    {
        if (axis.Length != 3 || !axis.All(double.IsFinite)) return null;
        double length = Math.Sqrt(Dot(axis, axis));
        if (length < 1e-12 || surface.PointCount < 2) return null;
        double[] unit = { axis[0] / length, axis[1] / length, axis[2] / length };
        float[] points = surface.PointsForCutting;
        (int low, int high) = Extremes(points, unit);
        double[] a = surface.PositionOf(low), b = surface.PositionOf(high);
        return new Annotation
        {
            Kind = AnnotationKind.Board,
            Start = new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 },
            Stop = b,
            Path = new List<double[]> { a, b },
            // The name stands off square to the direction, clear of the line between the plates.
            Normal = Square(unit),
            Board = Word(way, unit),
            // A measurement is the person's working, not a named feature of the bone.
            Study = false,
        };
    }

    /// <summary>The direction of a scan's greatest length: between its two points farthest apart.</summary>
    public static double[]? GreatestLengthAxis(SurfaceGraph surface)
    {
        if (surface.PointCount < 2) return null;
        float[] points = surface.PointsForCutting;
        (int a, int b) = Farthest(points, null);
        return Direction(points, a, b, null);
    }

    /// <summary>The direction of a scan's greatest breadth square to a given direction (its greatest length, as a rule).</summary>
    public static double[]? GreatestBreadthAxis(SurfaceGraph surface, double[] squareTo)
    {
        if (surface.PointCount < 2 || squareTo.Length != 3) return null;
        double length = Math.Sqrt(Dot(squareTo, squareTo));
        if (length < 1e-12) return null;
        double[] unit = { squareTo[0] / length, squareTo[1] / length, squareTo[2] / length };
        float[] points = surface.PointsForCutting;
        (int a, int b) = Farthest(points, unit);
        return Direction(points, a, b, unit);
    }

    /// <summary>The lowest and highest points along a direction (one long), as point numbers.</summary>
    public static (int Low, int High) Extremes(float[] points, double[] axis)
    {
        int low = 0, high = 0;
        double lowAt = double.PositiveInfinity, highAt = double.NegativeInfinity;
        for (int i = 0, n = points.Length / 3; i < n; i++)
        {
            double at = axis[0] * points[i * 3] + axis[1] * points[i * 3 + 1] + axis[2] * points[i * 3 + 2];
            if (at < lowAt) { lowAt = at; low = i; }
            if (at > highAt) { highAt = at; high = i; }
        }
        return (low, high);
    }

    /// <summary>
    /// The two points farthest apart: over the whole space, or seen along a
    /// direction (with <paramref name="squareTo"/>, the distance square to it
    /// only). The ends along many directions spread evenly round a sphere (or
    /// a circle) are the candidates; the farthest pair among them is then
    /// improved by taking, in turn, the point farthest from each end until
    /// neither moves. Exact for the cases a board meets; within a hair of
    /// exact for any shape.
    /// </summary>
    public static (int A, int B) Farthest(float[] points, double[]? squareTo)
    {
        int n = points.Length / 3;
        if (n < 2) return (0, 0);
        HashSet<int> candidates = new();
        foreach (double[] direction in Directions(squareTo))
        {
            (int low, int high) = Extremes(points, direction);
            candidates.Add(low);
            candidates.Add(high);
        }
        int[] list = candidates.ToArray();
        int bestA = list[0], bestB = list[0];
        double best = -1;
        for (int i = 0; i < list.Length; i++)
            for (int j = i + 1; j < list.Length; j++)
            {
                double d = Apart(points, list[i], list[j], squareTo);
                if (d > best) { best = d; bestA = list[i]; bestB = list[j]; }
            }
        // Each end is then made the point farthest from the other, while that gains anything.
        for (int round = 0; round < 8; round++)
        {
            bool moved = false;
            int b = FarthestFrom(points, bestA, squareTo);
            double db = Apart(points, bestA, b, squareTo);
            if (db > best * (1 + 1e-12)) { best = db; bestB = b; moved = true; }
            int a = FarthestFrom(points, bestB, squareTo);
            double da = Apart(points, a, bestB, squareTo);
            if (da > best * (1 + 1e-12)) { best = da; bestA = a; moved = true; }
            if (!moved) break;
        }
        return (bestA, bestB);
    }

    private static int FarthestFrom(float[] points, int from, double[]? squareTo)
    {
        int best = from;
        double bestApart = -1;
        for (int i = 0, n = points.Length / 3; i < n; i++)
        {
            double d = Apart(points, from, i, squareTo);
            if (d > bestApart) { bestApart = d; best = i; }
        }
        return best;
    }

    /// <summary>The square of the distance between two points, or of its part square to a direction.</summary>
    private static double Apart(float[] points, int i, int j, double[]? squareTo)
    {
        double x = points[j * 3] - points[i * 3], y = points[j * 3 + 1] - points[i * 3 + 1], z = points[j * 3 + 2] - points[i * 3 + 2];
        if (squareTo != null)
        {
            double along = x * squareTo[0] + y * squareTo[1] + z * squareTo[2];
            x -= along * squareTo[0];
            y -= along * squareTo[1];
            z -= along * squareTo[2];
        }
        return x * x + y * y + z * z;
    }

    private static double[]? Direction(float[] points, int a, int b, double[]? squareTo)
    {
        double[] d = { points[b * 3] - points[a * 3], points[b * 3 + 1] - points[a * 3 + 1], points[b * 3 + 2] - points[a * 3 + 2] };
        if (squareTo != null)
        {
            double along = Dot(d, squareTo);
            for (int k = 0; k < 3; k++) d[k] -= along * squareTo[k];
        }
        double length = Math.Sqrt(Dot(d, d));
        return length < 1e-12 ? null : new[] { d[0] / length, d[1] / length, d[2] / length };
    }

    /// <summary>Directions spread evenly: over half a sphere (each gives both ends), or round half a circle square to a direction.</summary>
    private static IEnumerable<double[]> Directions(double[]? squareTo)
    {
        if (squareTo == null)
        {
            const int count = 120;
            double golden = Math.PI * (3 - Math.Sqrt(5));
            for (int i = 0; i < count; i++)
            {
                double z = 1 - (i + 0.5) / count;   // from the pole to the equator: half a sphere
                double r = Math.Sqrt(1 - z * z), t = golden * i;
                yield return new[] { r * Math.Cos(t), r * Math.Sin(t), z };
            }
            yield break;
        }
        // Two directions square to it, and to each other.
        double[] helper = Math.Abs(squareTo[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 };
        double[] u = Cross(squareTo, helper);
        double ul = Math.Sqrt(Dot(u, u));
        u = new[] { u[0] / ul, u[1] / ul, u[2] / ul };
        double[] v = Cross(squareTo, u);
        const int steps = 90;
        for (int i = 0; i < steps; i++)
        {
            double t = Math.PI * i / steps;
            yield return new[] { u[0] * Math.Cos(t) + v[0] * Math.Sin(t), u[1] * Math.Cos(t) + v[1] * Math.Sin(t), u[2] * Math.Cos(t) + v[2] * Math.Sin(t) };
        }
    }

    /// <summary>A direction square to one given (one long).</summary>
    public static double[] Square(double[] axis)
    {
        double[] helper = Math.Abs(axis[1]) < 0.9 ? new double[] { 0, 1, 0 } : new double[] { 1, 0, 0 };
        double[] c = Cross(axis, helper);
        double l = Math.Sqrt(Dot(c, c));
        double[] u = { c[0] / l, c[1] / l, c[2] / l };
        // Of the directions square to the axis, the one nearest the helper (upward, as a rule).
        return Cross(u, axis);
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
}
