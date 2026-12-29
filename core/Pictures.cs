// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Bones.Core;

/// <summary>What is behind the bone in a picture made of the view (V-50, V-51).</summary>
public enum PictureBackground { View, White, Black, Clear }

/// <summary>A rectangle in a picture's pixels, from its top left corner.</summary>
public readonly record struct PictureRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool Inside(PictureRect other) => X >= other.X - 1e-9 && Y >= other.Y - 1e-9 && Right <= other.Right + 1e-9 && Bottom <= other.Bottom + 1e-9;
    public bool Overlaps(PictureRect other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}

/// <summary>Where each part of a six-view sheet goes, and the one scale all six share.</summary>
public sealed class SixViewSheet
{
    /// <summary>The six views, row by row: the first row's three over the second row's, opposite sides one above the other.</summary>
    public BodyDirection[] Views { get; init; } = Array.Empty<BodyDirection>();
    /// <summary>Where each view's picture goes (the same order as <see cref="Views"/>).</summary>
    public PictureRect[] Cells { get; init; } = Array.Empty<PictureRect>();
    /// <summary>Where each view's name goes, under its picture.</summary>
    public PictureRect[] Labels { get; init; } = Array.Empty<PictureRect>();
    /// <summary>The strip at the foot of the sheet for the scale bar and the caption.</summary>
    public PictureRect Foot { get; init; }
    /// <summary>The model's units for each pixel, the same in all six views.</summary>
    public double UnitsPerPixel { get; init; }
    /// <summary>The margin round the sheet's edge, in pixels.</summary>
    public double Margin { get; init; }
}

/// <summary>
/// The sums for pictures of the view and the six-view sheet, kept apart from
/// the drawing so that they can be checked: the scale bar's round length,
/// which six views go on a sheet and where, and the caption's lines (which
/// carry the scan's credit line, as the pack's licences ask wherever a
/// picture of a scan is used).
/// </summary>
public static class Pictures
{
    /// <summary>The largest picture made, each way, in pixels.</summary>
    public const int Largest = 8000;
    /// <summary>The smallest picture made, each way, in pixels.</summary>
    public const int Smallest = 64;

    /// <summary>
    /// The scale bar: the longest round length (1, 2 or 5 times a power of
    /// ten, in the unit shown) no longer than <paramref name="longestPixels"/>.
    /// Gives the length in the unit shown and its length in pixels; zero when
    /// the scale is unknown.
    /// </summary>
    public static (double Shown, double Pixels) ScaleBar(double shownPerPixel, double longestPixels)
    {
        if (!(shownPerPixel > 0) || !(longestPixels > 0) || double.IsInfinity(shownPerPixel)) return (0, 0);
        double most = longestPixels * shownPerPixel;
        double power = Math.Pow(10, Math.Floor(Math.Log10(most) + 1e-9));
        double lead = most / power;
        double shown = (lead >= 5 - 1e-9 ? 5 : lead >= 2 - 1e-9 ? 2 : 1) * power;
        return (shown, shown / shownPerPixel);
    }

    /// <summary>A length in the unit shown, written as on the scale bar.</summary>
    public static string LengthWords(double shown, string unit, bool confirmed) =>
        shown.ToString(shown >= 1 ? "0.##" : "0.#####", CultureInfo.InvariantCulture) + " " + unit + (confirmed ? "" : "?");

    /// <summary>
    /// The six views of a sheet, row by row: anterior, the lateral side and
    /// superior over posterior, the medial side and inferior, so that each
    /// view sits above its opposite. A bone of the midline takes the body's
    /// right as its first side.
    /// </summary>
    public static BodyDirection[] SixViews(Side side)
    {
        BodyDirection lateral = side == Side.Left ? BodyDirection.Left : BodyDirection.Right;
        BodyDirection medial = lateral == BodyDirection.Left ? BodyDirection.Right : BodyDirection.Left;
        return new[] { BodyDirection.Anterior, lateral, BodyDirection.Superior, BodyDirection.Posterior, medial, BodyDirection.Inferior };
    }

    /// <summary>A size a person asked for, kept within what can be made.</summary>
    public static (int Width, int Height) Size(int width, int height) =>
        (Math.Clamp(width, Smallest, Largest), Math.Clamp(height, Smallest, Largest));

    /// <summary>
    /// Lay out a six-view sheet of the given size. <paramref name="widths"/>
    /// and <paramref name="heights"/> are each view's extent across and up the
    /// picture, in the model's units, in the order of <paramref name="views"/>.
    /// All six share one scale: the largest at which every view fits its cell
    /// with a little room round it. <paramref name="footHeight"/>, when given,
    /// is the room the scale bar and the caption need at the foot (a long
    /// credit line takes more than one line); the views share what is left.
    /// </summary>
    public static SixViewSheet Layout(int sheetWidth, int sheetHeight, BodyDirection[] views, IReadOnlyList<double> widths, IReadOnlyList<double> heights, double footHeight = 0)
    {
        if (views.Length != 6 || widths.Count != 6 || heights.Count != 6) throw new ArgumentException("A sheet has six views.");
        double margin = Math.Round(Math.Min(sheetWidth, sheetHeight) * 0.04);
        double gap = Math.Round(margin * 0.5);
        double label = Math.Max(18, Math.Round(sheetHeight * 0.035));
        double foot = Math.Max(Math.Max(54, Math.Round(sheetHeight * 0.11)), Math.Min(footHeight, sheetHeight * 0.4));
        double cellWidth = (sheetWidth - 2 * margin - 2 * gap) / 3;
        double cellHeight = (sheetHeight - 2 * margin - foot - gap - 2 * label) / 2;
        // Room round each view inside its cell, so that no two views touch.
        const double room = 0.9;
        double unitsPerPixel = 0;
        for (int i = 0; i < 6; i++)
            unitsPerPixel = Math.Max(unitsPerPixel, Math.Max(widths[i] / (cellWidth * room), heights[i] / (cellHeight * room)));
        if (!(unitsPerPixel > 0)) unitsPerPixel = 1;
        PictureRect[] cells = new PictureRect[6], labels = new PictureRect[6];
        for (int i = 0; i < 6; i++)
        {
            int column = i % 3, row = i / 3;
            double x = margin + column * (cellWidth + gap);
            double y = margin + row * (cellHeight + label + gap);
            cells[i] = new PictureRect(x, y, cellWidth, cellHeight);
            labels[i] = new PictureRect(x, y + cellHeight, cellWidth, label);
        }
        return new SixViewSheet
        {
            Views = views,
            Cells = cells,
            Labels = labels,
            Foot = new PictureRect(margin, sheetHeight - margin - foot, sheetWidth - 2 * margin, foot),
            UnitsPerPixel = unitsPerPixel,
            Margin = margin,
        };
    }

    /// <summary>
    /// The caption's lines: what is shown (the bone as the person names it,
    /// and the view or views), then the scan's credit line and licence as its
    /// record gives them, unchanged, then a word on the scale when nobody has
    /// confirmed it. A line with nothing to say is left out.
    /// </summary>
    public static List<string> Caption(string boneName, string viewWords, string credit, string licence, bool scaleConfirmed)
    {
        List<string> lines = new();
        string first = string.IsNullOrWhiteSpace(viewWords) ? boneName.Trim() : $"{boneName.Trim()} · {viewWords.Trim()}";
        if (first.Length > 0) lines.Add(first);
        string source = credit.Trim();
        if (licence.Trim().Length > 0 && !source.Contains(licence.Trim(), StringComparison.OrdinalIgnoreCase))
            source = source.Length > 0 ? $"{source} · {licence.Trim()}" : licence.Trim();
        if (source.Length > 0) lines.Add(source);
        if (!scaleConfirmed) lines.Add("The scan's scale has not been confirmed: lengths marked ? may be wrong.");
        return lines;
    }

    /// <summary>A file name for a picture, from the scan's id and what is shown, with nothing Windows refuses in it.</summary>
    public static string FileName(string scanId, string what)
    {
        string name = $"{scanId} {what}".Trim();
        char[] refused = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
        foreach (char c in refused) name = name.Replace(c, '-');
        name = name.Replace(' ', '-').TrimEnd('.', '-');
        return (name.Length > 0 ? name : "picture") + ".png";
    }
}
