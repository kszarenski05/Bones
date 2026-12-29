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
/// A scan's points written out as landmarks for other programs (V-52): a
/// plain table (CSV) and a markups file that 3D Slicer and SlicerMorph read
/// (.fcsv). Places are the scan's own coordinates times
/// <c>millimetresPerUnit</c>, so in millimetres when the scan's scale is
/// right. Only point features are landmarks; lines, areas, paint and
/// measurements are not written.
/// </summary>
public static class LandmarkExport
{
    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;
    private static string N(double value) => Math.Round(value, 4).ToString("0.####", Plain);

    /// <summary>The point features among a scan's features, in their order.</summary>
    public static List<Annotation> PointsOf(IEnumerable<Annotation> features) =>
        features.Where(a => a.Kind == AnnotationKind.Point && a.Start.Length == 3).ToList();

    /// <summary>A field of a CSV row, in quotes when it holds a comma, a quote or a line break.</summary>
    private static string Field(string text) =>
        text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";

    /// <summary>
    /// One row for each point: its number (from 1), name, place (x, y, z in
    /// millimetres), colour and note. The first line names the columns.
    /// </summary>
    public static string Csv(IReadOnlyList<Annotation> points, double millimetresPerUnit)
    {
        StringBuilder csv = new("number,name,x_mm,y_mm,z_mm,colour,note\n");
        for (int i = 0; i < points.Count; i++)
        {
            Annotation p = points[i];
            csv.Append(i + 1).Append(',').Append(Field(p.Name)).Append(',')
                .Append(N(p.Start[0] * millimetresPerUnit)).Append(',').Append(N(p.Start[1] * millimetresPerUnit)).Append(',').Append(N(p.Start[2] * millimetresPerUnit))
                .Append(',').Append(Field(p.Colour)).Append(',').Append(Field(p.Note)).Append('\n');
        }
        return csv.ToString();
    }

    /// <summary>A name or note made safe for a markups file, whose fields cannot hold a comma or a line break.</summary>
    private static string Markup(string text) => text.Replace(',', ';').Replace('\r', ' ').Replace('\n', ' ').Trim();

    /// <summary>
    /// The points as a 3D Slicer markups file (.fcsv, version 4.11): one
    /// row per point with its id, place, orientation (none), shown,
    /// chosen and locked flags, name and note. The places are the scan's own
    /// coordinates, which the file calls RAS, as Slicer does when nothing
    /// else is known.
    /// </summary>
    public static string Fcsv(IReadOnlyList<Annotation> points, double millimetresPerUnit)
    {
        StringBuilder text = new();
        text.Append("# Markups fiducial file version = 4.11\n");
        text.Append("# CoordinateSystem = RAS\n");
        text.Append("# columns = id,x,y,z,ow,ox,oy,oz,vis,sel,lock,label,desc,associatedNodeID\n");
        for (int i = 0; i < points.Count; i++)
        {
            Annotation p = points[i];
            text.Append("vtkMRMLMarkupsFiducialNode_").Append(i).Append(',')
                .Append(N(p.Start[0] * millimetresPerUnit)).Append(',').Append(N(p.Start[1] * millimetresPerUnit)).Append(',').Append(N(p.Start[2] * millimetresPerUnit))
                .Append(",0,0,0,1,1,1,0,").Append(Markup(p.Name.Length > 0 ? p.Name : $"Point {i + 1}")).Append(',').Append(Markup(p.Note)).Append(",\n");
        }
        return text.ToString();
    }
}
