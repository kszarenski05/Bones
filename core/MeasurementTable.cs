// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Bones.Core;

/// <summary>
/// Every feature of a scan as rows of a table: each measurement's figures
/// (a distance's steps, a fit's diameter and how well it fits, a section's
/// area and breadths …), as numbers with their units, and each point's
/// position, in the scan's anatomical frame once its views are set up. For
/// the table of measurements and the CSV file made from it.
/// </summary>
public static class MeasurementTable
{
    /// <summary>What a figure is: a length, an area, an angle in degrees, a percentage, or a count.</summary>
    public const string Length = "length", Area = "area", Angle = "angle", Percent = "percent", Count = "count";

    /// <summary>One figure of a feature, in the model's own units (millimetres as stored) for a length or an area.</summary>
    public sealed record Figure(string What, double Value, string Unit);

    /// <summary>
    /// A feature's figures, the main one first (the one its name carries on
    /// the model). Kinds worked out from the scan's surface (an area, paint,
    /// a kept section, a shape fitted to paint) have none without it. The
    /// app may pass what it has worked out already for a section or a fit.
    /// </summary>
    public static List<Figure> FiguresOf(Annotation a, SurfaceGraph? surface,
        Func<Annotation, SectionOutline?>? outlineOf = null, Func<Annotation, FitMeasure.Fitted?>? fitOf = null)
    {
        List<Figure> figures = new();
        void Add(string what, double value, string unit)
        {
            if (double.IsFinite(value)) figures.Add(new Figure(what, value, unit));
        }
        switch (a.Kind)
        {
            case AnnotationKind.Line when a.Path.Count >= 2:
                Add("length along the surface", Measure.Length(a.Path), Length);
                Add("straight from end to end", Measure.Distance(a.Path[0], a.Path[^1]), Length);
                break;
            case AnnotationKind.Distance when a.Path.Count >= 2:
            {
                List<double> steps = Measure.Steps(a.Path);
                Add("overall", steps.Sum(), Length);
                if (steps.Count > 1)
                {
                    Add("straight from first to last", Measure.Distance(a.Path[0], a.Path[^1]), Length);
                    for (int i = 0; i < steps.Count; i++) Add($"point {i + 1} to {i + 2}", steps[i], Length);
                }
                break;
            }
            case AnnotationKind.Polygon when a.Path.Count >= 3:
                Add("area of the outline", Measure.PolygonArea(a.Path), Area);
                Add("round the outline", Measure.Length(a.Path, closed: true), Length);
                break;
            case AnnotationKind.Angle when a.Path.Count == 3:
                Add("angle", Measure.Angle(a.Path), Angle);
                Add("arm 1", Measure.Distance(a.Path[1], a.Path[0]), Length);
                Add("arm 2", Measure.Distance(a.Path[1], a.Path[2]), Length);
                break;
            case AnnotationKind.Angle when a.Path.Count == 4:
                Add("angle", Measure.Angle(a.Path), Angle);
                Add("line 1", Measure.Distance(a.Path[0], a.Path[1]), Length);
                Add("line 2", Measure.Distance(a.Path[2], a.Path[3]), Length);
                break;
            case AnnotationKind.Board:
                Add("between the plates", BoardMeasure.LengthOf(a), Length);
                break;
            case AnnotationKind.Fit when (fitOf != null ? fitOf(a) : FitMeasure.Of(a, surface, out _)) is { } fit:
                if (fit.Shape != FitMeasure.Plane)
                {
                    Add("diameter", fit.Diameter, Length);
                    Add("radius", fit.Radius, Length);
                }
                if (fit.Shape == FitMeasure.Cylinder) Add("length along its axis", fit.Length, Length);
                Add("distance of the spots from it, on average (rms)", fit.Rms, Length);
                Add("distance of the spots from it, at most", fit.Greatest, Length);
                Add(FitMeasure.FromPaint(a) ? "painted points fitted to" : "spots", fit.Spots, Count);
                break;
            case AnnotationKind.Height when HeightMeasure.Of(a) is { } height:
                Add(height.Way == HeightMeasure.Line ? "subtense" : "height above the plane", height.Height, Length);
                if (height.Way == HeightMeasure.Line)
                {
                    Add("chord", height.Chord, Length);
                    Add("foot along the chord, from its first point", height.Fraction * 100, Percent);
                }
                break;
            case AnnotationKind.Area:
            {
                // The surface it covers first, when the surface is there to work it out; then how far it reaches.
                int centre = surface?.NearestPoint(a.Start[0], a.Start[1], a.Start[2]) ?? -1;
                if (surface != null && centre >= 0) Add("surface covered", surface.AreaOf(surface.Patch(centre, a.Radius)), Area);
                Add("reach along the surface", a.Radius, Length);
                break;
            }
            case AnnotationKind.Brush when surface != null && a.PaintedOf == surface.PointCount && a.Painted.Count > 0:
                Add("surface painted", surface.AreaOf(surface.TrianglesAmong(Measure.FromRuns(a.Painted, surface.PointCount))), Area);
                break;
            case AnnotationKind.Section:
            {
                SectionOutline? outline = outlineOf != null ? outlineOf(a)
                    : surface != null && SectionPlane.FromWord(a.Section) is { } plane && SectionCutter.Of(surface).Cut(plane) is { Empty: false } cut ? cut : null;
                if (outline == null) break;
                if (outline.Pieces > 0)
                {
                    // Of the closed outlines only, where some lines are open.
                    Add("area of bone", outline.Area, Area);
                    Add("round the outside", outline.Perimeter, Length);
                    Add("greatest breadth", outline.GreatestBreadth, Length);
                    Add("least breadth", outline.LeastBreadth, Length);
                    if (outline.Hollows > 0)
                    {
                        Add("area of the hollows", outline.HollowArea, Area);
                        Add("area inside the outside line", outline.TotalArea, Area);
                    }
                    Add("pieces", outline.Pieces, Count);
                }
                Add("length of line cut", outline.LineLength, Length);
                if (outline.OpenRuns > 0) Add("lines that do not close", outline.OpenRuns, Count);
                break;
            }
        }
        return figures;
    }

    /// <summary>What a feature is, in a word or two: "distance", "fit: sphere", "height: subtense", "angle between two lines".</summary>
    /// <summary>The groups the table of measurements can be narrowed to or grouped by, in the order shown (M12-table).</summary>
    public static readonly string[] Groups = { "Lengths", "Angles", "Fitted shapes", "Areas", "Points" };

    /// <summary>
    /// The group a feature falls in: lengths (a distance, a line on the
    /// surface, a board, a height), angles, fitted shapes, areas (a polygon, a
    /// round or painted area, a kept section's area) or points.
    /// </summary>
    public static string GroupOf(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Distance or AnnotationKind.Line or AnnotationKind.Board or AnnotationKind.Height => "Lengths",
        AnnotationKind.Angle => "Angles",
        AnnotationKind.Fit => "Fitted shapes",
        AnnotationKind.Polygon or AnnotationKind.Area or AnnotationKind.Brush or AnnotationKind.Section => "Areas",
        _ => "Points",
    };

    public static string KindOf(Annotation a) => a.Kind switch
    {
        AnnotationKind.Line => "line",
        AnnotationKind.Area => "area",
        AnnotationKind.Brush => "painted area",
        AnnotationKind.Distance => "distance",
        AnnotationKind.Polygon => "polygon",
        AnnotationKind.Section => "slice",
        AnnotationKind.Angle => a.Path.Count == 4 ? "angle between two lines" : "angle",
        AnnotationKind.Board => "board",
        AnnotationKind.Fit => "fit: " + (a.Fit ?? "shape") + (FitMeasure.FromPaint(a) ? ", to paint" : ""),
        AnnotationKind.Height => a.Height == HeightMeasure.Line ? "height: subtense" : "height",
        _ => "point",
    };

    /// <summary>
    /// A position in the scan's anatomical frame, once its views are set up:
    /// how far toward the body's right, front and top from the scan's own
    /// origin. Without set-up, the scan's own x, y and z.
    /// </summary>
    public static double[] InFrame(double[] p, ModelOrientation? orientation) => orientation == null
        ? p.ToArray()
        : new[] { Dot(p, orientation.Right), Dot(p, orientation.Anterior), Dot(p, orientation.Superior) };

    /// <summary>The words for the axes of <see cref="InFrame"/>.</summary>
    public static string AxesOf(ModelOrientation? orientation) => orientation == null ? "the scan's own x, y, z" : "right, anterior, superior";

    /// <summary>
    /// The features as a CSV file: one row for each figure, and one for each
    /// point's position. Lengths in millimetres and areas in square
    /// millimetres (times <paramref name="millimetresPerUnit"/>, the scan's
    /// scale), angles in degrees. Columns: scan, feature, kind, figure,
    /// value, unit, x_mm, y_mm, z_mm, axes, scale, note.
    /// </summary>
    public static string Csv(string scan, IEnumerable<Annotation> features, SurfaceGraph? surface, ModelOrientation? orientation, double millimetresPerUnit, bool scaleConfirmed,
        Func<Annotation, SectionOutline?>? outlineOf = null, Func<Annotation, FitMeasure.Fitted?>? fitOf = null, char separator = ',')
    {
        string Field(string value) => MeasurementTable.Field(value, separator);
        string c = separator.ToString();
        StringBuilder text = new(string.Join(c, "scan", "feature", "kind", "figure", "value", "unit", "x_mm", "y_mm", "z_mm", "axes", "scale", "note") + "\n");
        string scale = scaleConfirmed ? "confirmed" : "not confirmed";
        foreach (Annotation a in features)
        {
            string name = a.Name.Trim().Length > 0 ? a.Name.Trim() : KindOf(a);
            string head = Field(scan) + c + Field(name) + c + Field(KindOf(a)) + c;
            string tail = c + Field(AxesOf(orientation)) + c + scale + c + Field(a.Note.Trim()) + "\n";
            if (a.Kind == AnnotationKind.Point)
            {
                double[] at = InFrame(a.Start, orientation);
                text.Append(head).Append("position").Append(c).Append(c).Append("mm").Append(c).Append(N(at[0] * millimetresPerUnit)).Append(c).Append(N(at[1] * millimetresPerUnit)).Append(c)
                    .Append(N(at[2] * millimetresPerUnit)).Append(tail);
                continue;
            }
            foreach (Figure figure in FiguresOf(a, surface, outlineOf, fitOf))
            {
                (double value, string unit) = figure.Unit switch
                {
                    Length => (figure.Value * millimetresPerUnit, "mm"),
                    Area => (figure.Value * millimetresPerUnit * millimetresPerUnit, "mm2"),
                    Angle => (figure.Value, "degrees"),
                    Percent => (figure.Value, "%"),
                    _ => (figure.Value, ""),
                };
                text.Append(head).Append(Field(figure.What)).Append(c).Append(N(value)).Append(c).Append(unit).Append(c).Append(c).Append(c).Append(tail);
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// A field of a CSV file (or of tab-separated text, for pasting into a
    /// spreadsheet): in quotes, its quotes doubled, when it holds the
    /// separator, a quote or a line break.
    /// </summary>
    public static string Field(string value, char separator = ',') =>
        value.IndexOfAny(new[] { separator, '"', '\n', '\r' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    /// <summary>A number as the file holds it: up to five places, a point for the decimals on every computer, and never "-0".</summary>
    private static string N(double value)
    {
        double rounded = Math.Round(value, 5);
        return (rounded == 0 ? 0 : rounded).ToString("0.#####", CultureInfo.InvariantCulture);
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}
