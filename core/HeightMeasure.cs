// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// The height of a point above a plane, or its distance from a line, as a
/// coordinate calliper or a subtense gauge takes it: the depth of a fossa
/// below the plane of its rim, the height of a process above a facet, a
/// subtense from a chord. The distance is the shortest one, square to the
/// plane or the line; which side the point is on does not count.
/// The feature keeps its points (<see cref="Annotation.Path"/>), the last
/// being the point measured, and how the reference was given
/// (<see cref="Annotation.Height"/>): a plane through the first three points,
/// a line through the first two, or a plane taken from another feature (a
/// fitted plane or circle, or a kept section) and kept as three points on it.
/// </summary>
public static class HeightMeasure
{
    /// <summary>The plane through three picked points; the line through two (a subtense); a plane taken from another feature.</summary>
    public const string Plane = "plane", Line = "line", Taken = "taken";

    public static readonly string[] Ways = { Plane, Line, Taken };

    /// <summary>How many points a height of each way keeps, the point measured included.</summary>
    public static int Points(string way) => way == Line ? 3 : 4;

    /// <summary>
    /// A height as measured: how far the point is from the reference, the
    /// point and the foot of the square from it on the reference, the
    /// reference's direction (a plane's normal, a line's direction from its
    /// first point to its second), and for a line its length (the chord) and
    /// where the foot falls along it (0 at its first point, 1 at its second;
    /// outside that when the foot is beyond its ends).
    /// </summary>
    public sealed record Measured(string Way, double Height, double[] Point, double[] Foot, double[] Direction, double Chord, double Fraction);

    /// <summary>A height feature as measured, or none when its points do not make one.</summary>
    public static Measured? Of(Annotation annotation) =>
        annotation.Kind == AnnotationKind.Height && annotation.Height != null ? Of(annotation.Height, annotation.Path, out _) : null;

    /// <summary>A height from its points, or none, with the reason (<see cref="SectionPlane.SameSpot"/> or <see cref="SectionPlane.OnOneLine"/>).</summary>
    public static Measured? Of(string way, IReadOnlyList<double[]> path, out string problem)
    {
        problem = "";
        if (!Ways.Contains(way) || path.Count != Points(way) || path.Any(p => p.Length != 3 || !p.All(double.IsFinite)))
        {
            problem = SectionPlane.SameSpot;
            return null;
        }
        double[] point = path[^1];
        if (way == Line)
        {
            double[] a = path[0], d = Minus(path[1], a);
            double chord = Length(d);
            if (chord <= 0) { problem = SectionPlane.SameSpot; return null; }
            double[] along = Scale(d, 1 / chord);
            double t = Dot(Minus(point, a), along);
            double[] foot = Plus(a, Scale(along, t));
            return new Measured(way, Length(Minus(point, foot)), point, foot, along, chord, t / chord);
        }
        if (SectionPlane.Through(path[0], path[1], path[2], null, out problem) is not { } plane) return null;
        double[] normal = plane.Axis;
        double off = Dot(point, normal) - plane.At;
        return new Measured(way, Math.Abs(off), point, Minus(point, Scale(normal, off)), normal, 0, double.NaN);
    }

    /// <summary>
    /// Three points on a plane, for keeping a plane taken from another
    /// feature as a height's first three points: its middle, and a step of
    /// <paramref name="size"/> from it along two directions in the plane at
    /// right angles.
    /// </summary>
    public static List<double[]> PointsOn(double[] middle, double[] normal, double size)
    {
        double[] n = Unit(normal);
        double[] u = Unit(Cross(n, Math.Abs(n[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 })), v = Cross(n, u);
        size = Math.Max(size, 1e-6);
        return new List<double[]> { middle.ToArray(), Plus(middle, Scale(u, size)), Plus(middle, Scale(v, size)) };
    }

    /// <summary>
    /// The plane drawn for a height: a square in the plane, closed (its last
    /// corner is its first). For a plane through three picked points it is
    /// centred among them and reaches past them and the foot; for a plane
    /// taken from another feature it is centred on the foot, a little of the
    /// scan's size across, since that feature shows its own plane.
    /// </summary>
    public static List<double[]> Square(Measured measured, IReadOnlyList<double[]> path, double modelRadius)
    {
        double[] centre;
        double half;
        if (measured.Way == Taken)
        {
            centre = measured.Foot;
            half = Math.Max(modelRadius * 0.15, 1e-6);
        }
        else
        {
            centre = Scale(Plus(Plus(path[0], path[1]), path[2]), 1.0 / 3);
            // The picked points lie in the plane; so does the foot.
            double reach = new[] { path[0], path[1], path[2], measured.Foot }.Max(p => Length(Minus(p, centre)));
            half = Math.Max(reach * 1.15, 1e-6);
        }
        double[] n = measured.Direction;
        double[] u = Unit(Cross(n, Math.Abs(n[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 })), v = Cross(n, u);
        double[] Corner(double a, double b) => Plus(centre, Plus(Scale(u, a), Scale(v, b)));
        return new List<double[]> { Corner(-half, -half), Corner(half, -half), Corner(half, half), Corner(-half, half), Corner(-half, -half) };
    }

    /// <summary>A subtense's chord carried on to the foot when the foot falls beyond its ends: from the nearer end to the foot. None when the foot is on the chord.</summary>
    public static List<double[]>? ChordCarriedOn(Measured measured, IReadOnlyList<double[]> path)
    {
        if (measured.Way != Line || (measured.Fraction >= 0 && measured.Fraction <= 1)) return null;
        return new List<double[]> { measured.Fraction < 0 ? path[0] : path[1], measured.Foot };
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    private static double Length(double[] a) => Math.Sqrt(Dot(a, a));
    private static double[] Minus(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    private static double[] Plus(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
    private static double[] Scale(double[] a, double s) => new[] { a[0] * s, a[1] * s, a[2] * s };
    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
    private static double[] Unit(double[] a) { double l = Length(a); return l > 0 ? Scale(a, 1 / l) : new double[] { 0, 0, 1 }; }
}
