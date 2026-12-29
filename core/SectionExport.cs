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
/// A section's outline written out for other programs: its points as a
/// table (CSV), or a drawing of it at true size (SVG, in millimetres, so
/// that printed at 100 % a millimetre of bone is a millimetre on paper).
/// Lengths are written in millimetres: a scan's own units times
/// <c>millimetresPerUnit</c>.
/// </summary>
public static class SectionExport
{
    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    private static string N(double value) => Math.Round(value, 4).ToString("0.####", Plain);

    /// <summary>What a loop is: the outside of a piece of bone, a hollow in it, or an open run where the scan does not close.</summary>
    public static string KindOf(SectionLoop loop) => !loop.Closed ? "open" : loop.Depth % 2 == 0 ? "outside" : "hollow";

    /// <summary>
    /// One row for each point of each line, in order round it: the line's
    /// number (from 1), what it is (outside, hollow, open), the point's
    /// number (from 1), its place in the scan's own coordinates, and its
    /// place across and up in the plane as the drawing (<see cref="Svg"/>)
    /// shows it, seen from the side the cut face looks toward, all in
    /// millimetres. A closed line
    /// does not repeat its first point.
    /// </summary>
    public static string Csv(SectionOutline outline, SectionPlane plane, double millimetresPerUnit)
    {
        (double[] u, double[] v) = SectionCutter.InPlane(plane.FaceDirection);
        StringBuilder text = new("line,kind,point,x_mm,y_mm,z_mm,across_mm,up_mm\n");
        int line = 0;
        foreach (SectionLoop loop in outline.Loops)
        {
            line++;
            string kind = KindOf(loop);
            for (int i = 0; i < loop.PointCount; i++)
            {
                double x = loop.Points[i * 3], y = loop.Points[i * 3 + 1], z = loop.Points[i * 3 + 2];
                text.Append(line).Append(',').Append(kind).Append(',').Append(i + 1).Append(',')
                    .Append(N(x * millimetresPerUnit)).Append(',').Append(N(y * millimetresPerUnit)).Append(',').Append(N(z * millimetresPerUnit)).Append(',')
                    .Append(N((x * u[0] + y * u[1] + z * u[2]) * millimetresPerUnit)).Append(',')
                    .Append(N((x * v[0] + y * v[1] + z * v[2]) * millimetresPerUnit)).Append('\n');
            }
        }
        return text.ToString();
    }

    /// <summary>The margin round the drawing, the height of a line of the caption, the scale bar's length, and the least width of the page, in millimetres.</summary>
    public const double Margin = 8, CaptionLine = 4.5, ScaleBar = 10, LeastWidth = 120;

    /// <summary>About how wide a letter of the caption is, for its size: lines are broken to fit the page.</summary>
    private const double LetterWidth = 0.56;

    /// <summary>A line of text broken at spaces into lines of at most this many letters (a word longer than that keeps a line of its own).</summary>
    public static List<string> Wrap(string text, int letters)
    {
        List<string> lines = new();
        StringBuilder line = new();
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > letters)
            {
                lines.Add(line.ToString());
                line.Clear();
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(word);
        }
        if (line.Length > 0 || lines.Count == 0) lines.Add(line.ToString());
        return lines;
    }

    /// <summary>
    /// A drawing of the outline at true size: bone filled (hollows left
    /// clear), each closed line drawn round it, open runs dashed in orange,
    /// a 10 mm scale bar, and the caption's lines beneath. The plane is seen
    /// from the side its cut face looks toward.
    /// </summary>
    public static string Svg(SectionOutline outline, SectionPlane plane, double millimetresPerUnit, IReadOnlyList<string> caption)
    {
        // Seen from the side the cut face looks toward: across to the right, up the page.
        double[] face = plane.FaceDirection;
        (double[] u, double[] v) = SectionCutter.InPlane(face);
        List<(SectionLoop Loop, double[] Xy)> flat = new();
        double left = double.PositiveInfinity, right = double.NegativeInfinity, top = double.PositiveInfinity, bottom = double.NegativeInfinity;
        foreach (SectionLoop loop in outline.Loops)
        {
            double[] xy = new double[loop.PointCount * 2];
            for (int i = 0; i < loop.PointCount; i++)
            {
                double x = loop.Points[i * 3], y = loop.Points[i * 3 + 1], z = loop.Points[i * 3 + 2];
                xy[i * 2] = (x * u[0] + y * u[1] + z * u[2]) * millimetresPerUnit;
                xy[i * 2 + 1] = -(x * v[0] + y * v[1] + z * v[2]) * millimetresPerUnit;
                left = Math.Min(left, xy[i * 2]); right = Math.Max(right, xy[i * 2]);
                top = Math.Min(top, xy[i * 2 + 1]); bottom = Math.Max(bottom, xy[i * 2 + 1]);
            }
            flat.Add((loop, xy));
        }
        if (left > right) left = right = top = bottom = 0;
        double drawingWidth = right - left, drawingHeight = bottom - top;
        double width = Math.Max(drawingWidth + 2 * Margin, LeastWidth);
        // The caption is broken to fit the page: its first line is a little larger.
        List<(string Text, bool First)> captionLines = new();
        for (int i = 0; i < caption.Count; i++)
        {
            double size = i == 0 ? 3.5 : 3;
            foreach (string part in Wrap(caption[i], Math.Max(20, (int)((width - 2 * Margin) / (size * LetterWidth))))) captionLines.Add((part, i == 0));
        }
        double captionTop = Margin + drawingHeight + 6 + 6;
        double height = captionTop + CaptionLine * captionLines.Count + Margin;
        double Sx(double x) => x - left + Margin;
        double Sy(double y) => y - top + Margin;

        StringBuilder svg = new();
        svg.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(N(width)).Append("mm\" height=\"").Append(N(height))
            .Append("mm\" viewBox=\"0 0 ").Append(N(width)).Append(' ').Append(N(height)).Append("\">\n");
        svg.Append("<title>").Append(Escape(caption.Count > 0 ? caption[0] : "Slice outline")).Append("</title>\n");
        svg.Append("<rect width=\"100%\" height=\"100%\" fill=\"#ffffff\"/>\n");

        StringBuilder closed = new();
        foreach ((SectionLoop loop, double[] xy) in flat.Where(f => f.Loop.Closed && f.Loop.PointCount >= 3))
        {
            closed.Append('M');
            for (int i = 0; i < xy.Length; i += 2) closed.Append(' ').Append(N(Sx(xy[i]))).Append(',').Append(N(Sy(xy[i + 1])));
            closed.Append(" Z ");
        }
        if (closed.Length > 0)
            svg.Append("<path id=\"bone\" d=\"").Append(closed.ToString().TrimEnd())
                .Append("\" fill=\"#e4dfd2\" fill-rule=\"evenodd\" stroke=\"#202020\" stroke-width=\"0.25\" stroke-linejoin=\"round\"/>\n");
        foreach ((SectionLoop loop, double[] xy) in flat.Where(f => !f.Loop.Closed && f.Loop.PointCount >= 2))
        {
            svg.Append("<polyline class=\"open\" points=\"");
            for (int i = 0; i < xy.Length; i += 2) svg.Append(i == 0 ? "" : " ").Append(N(Sx(xy[i]))).Append(',').Append(N(Sy(xy[i + 1])));
            svg.Append("\" fill=\"none\" stroke=\"#e0701a\" stroke-width=\"0.35\" stroke-dasharray=\"1.2 0.8\"/>\n");
        }

        // A 10 mm bar, so that a copy printed at another size can still be measured.
        double barY = Margin + drawingHeight + 6;
        svg.Append("<g id=\"scale\" stroke=\"#202020\" stroke-width=\"0.3\">")
            .Append("<line x1=\"").Append(N(Margin)).Append("\" y1=\"").Append(N(barY)).Append("\" x2=\"").Append(N(Margin + ScaleBar)).Append("\" y2=\"").Append(N(barY)).Append("\"/>")
            .Append("<line x1=\"").Append(N(Margin)).Append("\" y1=\"").Append(N(barY - 1)).Append("\" x2=\"").Append(N(Margin)).Append("\" y2=\"").Append(N(barY + 1)).Append("\"/>")
            .Append("<line x1=\"").Append(N(Margin + ScaleBar)).Append("\" y1=\"").Append(N(barY - 1)).Append("\" x2=\"").Append(N(Margin + ScaleBar)).Append("\" y2=\"").Append(N(barY + 1)).Append("\"/>")
            .Append("</g>\n");
        svg.Append("<text x=\"").Append(N(Margin + ScaleBar + 2)).Append("\" y=\"").Append(N(barY + 1)).Append("\" font-family=\"sans-serif\" font-size=\"3\" fill=\"#202020\">10 mm</text>\n");

        for (int i = 0; i < captionLines.Count; i++)
            svg.Append("<text x=\"").Append(N(Margin)).Append("\" y=\"").Append(N(captionTop + CaptionLine * i + 3)).Append("\" font-family=\"sans-serif\" font-size=\"")
                .Append(captionLines[i].First ? "3.5" : "3").Append("\" fill=\"#202020\">").Append(Escape(captionLines[i].Text)).Append("</text>\n");
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    /// <summary>
    /// The outline as a drawing for CAD programs (DXF, the plain-text R12
    /// kind nearly every one reads), in millimetres, at true size, seen as
    /// the SVG is (across to the right, up the page) but with y running up,
    /// as DXF has it. Each closed line is a closed POLYLINE on the layer
    /// BONE_OUTSIDE or BONE_HOLLOW, each open run an open one on
    /// BONE_OPEN; a 10 mm bar on SCALE; the caption as TEXT on CAPTION,
    /// under the drawing. The origin is the drawing's lower left corner.
    /// </summary>
    public static string Dxf(SectionOutline outline, SectionPlane plane, double millimetresPerUnit, IReadOnlyList<string> caption)
    {
        double[] face = plane.FaceDirection;
        (double[] u, double[] v) = SectionCutter.InPlane(face);
        List<(SectionLoop Loop, double[] Xy)> flat = new();
        double left = double.PositiveInfinity, bottom = double.PositiveInfinity;
        foreach (SectionLoop loop in outline.Loops)
        {
            double[] xy = new double[loop.PointCount * 2];
            for (int i = 0; i < loop.PointCount; i++)
            {
                double x = loop.Points[i * 3], y = loop.Points[i * 3 + 1], z = loop.Points[i * 3 + 2];
                xy[i * 2] = (x * u[0] + y * u[1] + z * u[2]) * millimetresPerUnit;
                xy[i * 2 + 1] = (x * v[0] + y * v[1] + z * v[2]) * millimetresPerUnit;
                left = Math.Min(left, xy[i * 2]);
                bottom = Math.Min(bottom, xy[i * 2 + 1]);
            }
            flat.Add((loop, xy));
        }
        if (double.IsInfinity(left)) left = bottom = 0;

        StringBuilder dxf = new();
        void Pair(int code, string value) => dxf.Append(code).Append('\n').Append(value).Append('\n');
        void Number(int code, double value) => Pair(code, N(value));
        // The header: the R12 kind, and millimetres as the drawing's unit.
        Pair(0, "SECTION"); Pair(2, "HEADER");
        Pair(9, "$ACADVER"); Pair(1, "AC1009");
        Pair(9, "$INSUNITS"); Pair(70, "4");
        Pair(0, "ENDSEC");
        Pair(0, "SECTION"); Pair(2, "ENTITIES");
        foreach ((SectionLoop loop, double[] xy) in flat)
        {
            if (loop.PointCount < 2) continue;
            bool closed = loop.Closed && loop.PointCount >= 3;
            string layer = !closed ? "BONE_OPEN" : loop.Depth % 2 == 0 ? "BONE_OUTSIDE" : "BONE_HOLLOW";
            Pair(0, "POLYLINE"); Pair(8, layer); Pair(66, "1"); Pair(70, closed ? "1" : "0");
            Number(10, 0); Number(20, 0); Number(30, 0);
            for (int i = 0; i < xy.Length; i += 2)
            {
                Pair(0, "VERTEX"); Pair(8, layer);
                Number(10, xy[i] - left); Number(20, xy[i + 1] - bottom); Number(30, 0);
            }
            Pair(0, "SEQEND"); Pair(8, layer);
        }
        // A 10 mm bar under the drawing, then the caption under it.
        void Line(double x1, double y1, double x2, double y2)
        {
            Pair(0, "LINE"); Pair(8, "SCALE");
            Number(10, x1); Number(20, y1); Number(30, 0); Number(11, x2); Number(21, y2); Number(31, 0);
        }
        Line(0, -6, ScaleBar, -6);
        Line(0, -7, 0, -5);
        Line(ScaleBar, -7, ScaleBar, -5);
        void Text(double x, double y, double size, string words)
        {
            Pair(0, "TEXT"); Pair(8, "CAPTION");
            Number(10, x); Number(20, y); Number(30, 0); Number(40, size); Pair(1, Plainly(words));
        }
        Text(ScaleBar + 2, -7, 2.5, "10 mm");
        for (int i = 0; i < caption.Count; i++) Text(0, -14 - CaptionLine * i, i == 0 ? 3.5 : 3, caption[i]);
        Pair(0, "ENDSEC");
        Pair(0, "EOF");
        return dxf.ToString();
    }

    /// <summary>Words fit for a DXF text: on one line, and in the plain letters the R12 kind holds (others become "?").</summary>
    private static string Plainly(string words)
    {
        StringBuilder plain = new();
        foreach (char c in words.Replace('\r', ' ').Replace('\n', ' '))
            plain.Append(c switch { '·' => '-', '–' or '—' => '-', '‘' or '’' => '\'', '“' or '”' => '"', '…' => '.', _ => c < 127 ? c : '?' });
        return plain.ToString();
    }

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
