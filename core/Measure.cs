// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core;

/// <summary>The units lengths and areas are shown in. Scans are always stored in millimetres.</summary>
public enum LengthUnit { Millimetres, Inches }

/// <summary>Distances, areas and scales, all in the model's own units (millimetres for scans).</summary>
public static class Measure
{
    public const double MillimetresPerInch = 25.4;

    /// <summary>The unit figures are shown in, for the whole app. Changing it changes no stored number.</summary>
    public static LengthUnit Unit { get; set; } = LengthUnit.Millimetres;

    /// <summary>How many millimetres one of the shown units is.</summary>
    public static double MillimetresPer(LengthUnit unit) => unit == LengthUnit.Inches ? MillimetresPerInch : 1.0;

    /// <summary>The short name of a unit, as written after a figure.</summary>
    public static string NameOf(LengthUnit unit) => unit == LengthUnit.Inches ? "in" : "mm";

    /// <summary>
    /// What a length measured on the model on show is multiplied by to give
    /// true millimetres: 1 unless that model's units were corrected after it
    /// was brought in. Set when a model is shown.
    /// </summary>
    public static double ModelScale { get; set; } = 1.0;

    /// <summary>True while the model on show has no confirmed scale and the person has not put the warning away: every figure shown is then marked.</summary>
    public static bool ScaleUnconfirmed { get; set; }

    /// <summary>What is written after a figure whose scale is not confirmed.</summary>
    public const string UnconfirmedMark = " (?)";

    private static string Marked(string figure) => ScaleUnconfirmed ? figure + UnconfirmedMark : figure;

    /// <summary>A length measured on the model on show, for showing in the app's unit.</summary>
    public static string Show(double length) => Marked(Show(length * ModelScale, Unit));

    public static string Show(double millimetres, LengthUnit unit) =>
        unit == LengthUnit.Inches ? Inches(millimetres / MillimetresPerInch) : Millimetres(millimetres);

    /// <summary>An area measured on the model on show, for showing in the app's unit.</summary>
    public static string ShowArea(double area) => Marked(ShowArea(area * ModelScale * ModelScale, Unit));

    public static string ShowArea(double squareMillimetres, LengthUnit unit) =>
        unit == LengthUnit.Inches ? SquareInches(squareMillimetres / (MillimetresPerInch * MillimetresPerInch)) : SquareMillimetres(squareMillimetres);

    /// <summary>A volume measured on the model on show, for showing in the app's unit.</summary>
    public static string ShowVolume(double volume) => Marked(ShowVolume(volume * ModelScale * ModelScale * ModelScale, Unit));

    public static string ShowVolume(double cubicMillimetres, LengthUnit unit) =>
        unit == LengthUnit.Inches ? CubicInches(cubicMillimetres / (MillimetresPerInch * MillimetresPerInch * MillimetresPerInch)) : CubicMillimetres(cubicMillimetres);

    /// <summary>A volume for showing: "3.20 mm³", "456 mm³", "152,340 mm³ (152.3 cm³)": a bone's volume is often given in cubic centimetres (millilitres).</summary>
    public static string CubicMillimetres(double value) =>
        value >= 1000 ? value.ToString("N0", CultureInfo.InvariantCulture) + " mm\u00b3 (" + (value / 1000).ToString(value >= 100000 ? "0" : "0.0", CultureInfo.InvariantCulture) + " cm\u00b3)"
        : (value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture)
        : value >= 10 ? value.ToString("0.0", CultureInfo.InvariantCulture)
        : value.ToString("0.00", CultureInfo.InvariantCulture)) + " mm\u00b3";

    /// <summary>A volume in cubic inches for showing: "0.0050 in³", "0.310 in³", "9.30 in³".</summary>
    public static string CubicInches(double value) =>
        (value >= 1 ? value.ToString("0.00", CultureInfo.InvariantCulture)
        : value >= 0.1 ? value.ToString("0.000", CultureInfo.InvariantCulture)
        : value.ToString("0.0000", CultureInfo.InvariantCulture)) + " in\u00b3";

    /// <summary>A length in inches for showing: "0.017 in", "4.84 in", "12.3 in". Finer than a fortieth of a millimetre throughout.</summary>
    public static string Inches(double value) =>
        (value >= 10 ? value.ToString("0.00", CultureInfo.InvariantCulture)
        : value.ToString("0.000", CultureInfo.InvariantCulture)) + " in";

    /// <summary>An area in square inches for showing: "0.0050 in²", "0.310 in²", "1.94 in²".</summary>
    public static string SquareInches(double value) =>
        (value >= 1 ? value.ToString("0.00", CultureInfo.InvariantCulture)
        : value >= 0.1 ? value.ToString("0.000", CultureInfo.InvariantCulture)
        : value.ToString("0.0000", CultureInfo.InvariantCulture)) + " in\u00b2";

    public static double Distance(double[] a, double[] b) =>
        Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

    /// <summary>The straight-line length of each step along a run of points.</summary>
    public static List<double> Steps(IReadOnlyList<double[]> points, bool closed = false)
    {
        List<double> steps = new();
        for (int i = 1; i < points.Count; i++) steps.Add(Distance(points[i - 1], points[i]));
        if (closed && points.Count >= 3) steps.Add(Distance(points[^1], points[0]));
        return steps;
    }

    /// <summary>The whole length along a run of points: every step added up.</summary>
    public static double Length(IReadOnlyList<double[]> points, bool closed = false) => Steps(points, closed).Sum();

    /// <summary>
    /// The area enclosed by a run of points joined by straight lines. For
    /// points that do not lie in one plane this is the area of the flat
    /// outline seen square-on (its largest projection), not surface area.
    /// </summary>
    public static double PolygonArea(IReadOnlyList<double[]> points)
    {
        if (points.Count < 3) return 0;
        double x = 0, y = 0, z = 0;
        for (int i = 0; i < points.Count; i++)
        {
            double[] a = points[i], b = points[(i + 1) % points.Count];
            x += a[1] * b[2] - a[2] * b[1];
            y += a[2] * b[0] - a[0] * b[2];
            z += a[0] * b[1] - a[1] * b[0];
        }
        return 0.5 * Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>
    /// An angle in degrees (0 to 180), in three dimensions. Of three points:
    /// the angle at the middle one (the corner), between the arms from it to
    /// the first and to the third. Of four: the angle between two lines,
    /// the first running from the first point to the second and the other
    /// from the third to the fourth; the lines need not meet. Not a number
    /// when an arm or a line has no length, or for any other count of points.
    /// </summary>
    public static double Angle(IReadOnlyList<double[]> points)
    {
        if (points.Count is not (3 or 4) || points.Any(p => p.Length != 3)) return double.NaN;
        double[] a, b;
        if (points.Count == 3)
        {
            a = new[] { points[0][0] - points[1][0], points[0][1] - points[1][1], points[0][2] - points[1][2] };
            b = new[] { points[2][0] - points[1][0], points[2][1] - points[1][1], points[2][2] - points[1][2] };
        }
        else
        {
            a = new[] { points[1][0] - points[0][0], points[1][1] - points[0][1], points[1][2] - points[0][2] };
            b = new[] { points[3][0] - points[2][0], points[3][1] - points[2][1], points[3][2] - points[2][2] };
        }
        double la = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]), lb = Math.Sqrt(b[0] * b[0] + b[1] * b[1] + b[2] * b[2]);
        if (la <= 0 || lb <= 0 || double.IsNaN(la) || double.IsNaN(lb)) return double.NaN;
        // From the cross and dot products together: sound near 0 and 180 degrees, where the dot product alone is not.
        double cx = a[1] * b[2] - a[2] * b[1], cy = a[2] * b[0] - a[0] * b[2], cz = a[0] * b[1] - a[1] * b[0];
        return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), a[0] * b[0] + a[1] * b[1] + a[2] * b[2]) * 180 / Math.PI;
    }

    /// <summary>An angle for showing: "126.4°". An angle does not depend on the scan's scale, so it never carries the mark for a scale not confirmed.</summary>
    public static string ShowAngle(double degrees) =>
        double.IsNaN(degrees) ? "–" : degrees.ToString("0.0", CultureInfo.InvariantCulture) + "\u00b0";

    /// <summary>A length for showing: "0.42 mm", "12.3 mm", "153 mm".</summary>
    public static string Millimetres(double value) =>
        (value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture)
        : value >= 10 ? value.ToString("0.0", CultureInfo.InvariantCulture)
        : value.ToString("0.00", CultureInfo.InvariantCulture)) + " mm";

    /// <summary>An area for showing: "3.20 mm²", "45.1 mm²", "1,250 mm²".</summary>
    public static string SquareMillimetres(double value) =>
        (value >= 100 ? value.ToString("N0", CultureInfo.InvariantCulture)
        : value >= 10 ? value.ToString("0.0", CultureInfo.InvariantCulture)
        : value.ToString("0.00", CultureInfo.InvariantCulture)) + " mm\u00b2";

    /// <summary>
    /// The spacing of a ruler's numbered marks: the smallest of 1, 2, 5, 10,
    /// 20, 50… (and 0.1, 0.2, 0.5 below one) that keeps them at least a
    /// given number of pixels apart.
    /// </summary>
    public static double RulerStep(double unitsPerPixel, double minimumPixels)
    {
        if (!(unitsPerPixel > 0) || !(minimumPixels > 0)) return 1;
        double wanted = unitsPerPixel * minimumPixels;
        double power = Math.Pow(10, Math.Floor(Math.Log10(wanted)));
        foreach (double multiple in new[] { 1.0, 2.0, 5.0, 10.0 })
            if (power * multiple >= wanted - 1e-12) return power * multiple;
        return power * 10;
    }

    /// <summary>Surface points as runs: first point, how many, first point, how many…</summary>
    public static List<int> ToRuns(IEnumerable<int> points)
    {
        List<int> runs = new();
        int first = -1, count = 0;
        foreach (int point in points.Distinct().OrderBy(p => p))
        {
            if (count > 0 && point == first + count) { count++; continue; }
            if (count > 0) { runs.Add(first); runs.Add(count); }
            first = point;
            count = 1;
        }
        if (count > 0) { runs.Add(first); runs.Add(count); }
        return runs;
    }

    /// <summary>The surface points a list of runs stands for. Runs that are damaged or out of range are left out.</summary>
    public static HashSet<int> FromRuns(IReadOnlyList<int> runs, int pointCount)
    {
        HashSet<int> points = new();
        for (int i = 0; i + 1 < runs.Count; i += 2)
        {
            int first = runs[i], count = runs[i + 1];
            if (first < 0 || count <= 0) continue;
            for (int point = first; point < first + count && point < pointCount; point++) points.Add(point);
        }
        return points;
    }
}
