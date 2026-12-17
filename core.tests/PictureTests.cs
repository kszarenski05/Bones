// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Linq;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>Pictures of the view and the six-view sheet (V-50, V-51): the sums behind them.</summary>
public static class PictureTests
{
    public static void Run()
    {
        // The scale bar: the longest round length that fits.
        (double shown, double pixels) = Pictures.ScaleBar(0.37, 200);
        Check($"pictures: at 0.37 mm a pixel, a bar of at most 200 pixels is 50 mm, {pixels:0} pixels long (got {shown} mm)", shown == 50 && Math.Abs(pixels - 50 / 0.37) < 1e-9);
        Check("pictures: the bar is 1, 2 or 5 times a power of ten (0.02 mm a pixel, 120 pixels: 2 mm)", Pictures.ScaleBar(0.02, 120).Shown == 2);
        Check("pictures: a bar of exactly 1 unit is kept at 1, not dropped to 0.5", Pictures.ScaleBar(0.01, 100).Shown == 1);
        Check("pictures: no scale, no bar", Pictures.ScaleBar(0, 200) == (0, 0) && Pictures.ScaleBar(double.NaN, 200) == (0, 0));
        Check("pictures: the bar's words mark an unconfirmed scale with ?", Pictures.LengthWords(50, "mm", false) == "50 mm?" && Pictures.LengthWords(0.5, "in", true) == "0.5 in");

        // Which six views, and in what order.
        BodyDirection[] left = Pictures.SixViews(Side.Left), right = Pictures.SixViews(Side.Right), middle = Pictures.SixViews(Side.Midline);
        Check("pictures: a sheet has every one of the six views once", left.Distinct().Count() == 6 && right.Distinct().Count() == 6 && middle.Distinct().Count() == 6);
        Check("pictures: each view sits above its opposite (anterior over posterior, superior over inferior)",
            left[0] == BodyDirection.Anterior && left[3] == BodyDirection.Posterior && left[2] == BodyDirection.Superior && left[5] == BodyDirection.Inferior);
        Check("pictures: a left bone's lateral side is its left, shown before its medial side", left[1] == BodyDirection.Left && left[4] == BodyDirection.Right);
        Check("pictures: a right bone's lateral side is its right", right[1] == BodyDirection.Right && right[4] == BodyDirection.Left);
        Check("pictures: a bone of the midline takes the body's right first", middle[1] == BodyDirection.Right);

        // The layout: six cells, inside the sheet, not overlapping, one scale.
        double[] widths = { 60, 40, 60, 60, 40, 58 }, heights = { 250, 250, 45, 250, 250, 44 };
        SixViewSheet sheet = Pictures.Layout(2400, 1600, left, widths, heights);
        PictureRect whole = new(0, 0, 2400, 1600);
        bool inside = sheet.Cells.All(c => c.Inside(whole)) && sheet.Labels.All(l => l.Inside(whole)) && sheet.Foot.Inside(whole);
        bool apart = true;
        PictureRect[] parts = sheet.Cells.Concat(sheet.Labels).Append(sheet.Foot).ToArray();
        for (int i = 0; i < parts.Length; i++)
            for (int j = i + 1; j < parts.Length; j++)
                if (parts[i].Overlaps(parts[j])) apart = false;
        Check("pictures: the sheet's cells, names and foot lie inside it", inside);
        Check("pictures: none of the sheet's parts overlaps another", apart);
        bool fits = Enumerable.Range(0, 6).All(i => widths[i] / sheet.UnitsPerPixel <= sheet.Cells[i].Width && heights[i] / sheet.UnitsPerPixel <= sheet.Cells[i].Height);
        Check($"pictures: at the sheet's one scale ({sheet.UnitsPerPixel:0.####} units a pixel) every view fits its cell", fits);
        bool tight = Enumerable.Range(0, 6).Any(i => heights[i] / sheet.UnitsPerPixel > sheet.Cells[i].Height * 0.85 || widths[i] / sheet.UnitsPerPixel > sheet.Cells[i].Width * 0.85);
        Check("pictures: the scale is set by the view that needs the most room (one view nearly fills its cell)", tight);
        Check("pictures: the cells are in rows of three, the second row below the first",
            sheet.Cells[0].Y == sheet.Cells[2].Y && sheet.Cells[3].Y > sheet.Cells[0].Bottom && sheet.Cells[1].X > sheet.Cells[0].Right);
        SixViewSheet laptop = Pictures.Layout(1366, 768, left, widths, heights);
        Check("pictures: a smaller sheet has a scale with more units a pixel", laptop.UnitsPerPixel > sheet.UnitsPerPixel);
        SixViewSheet longCaption = Pictures.Layout(2400, 1600, left, widths, heights, footHeight: 400);
        Check("pictures: a caption that needs more room at the foot gets it, and the views share what is left",
            longCaption.Foot.Height == 400 && longCaption.Cells.All(c => c.Bottom <= longCaption.Foot.Y) && longCaption.UnitsPerPixel > sheet.UnitsPerPixel);
        bool threw = false;
        try { Pictures.Layout(800, 600, left.Take(5).ToArray(), widths, heights); } catch (ArgumentException) { threw = true; }
        Check("pictures: a sheet of other than six views is refused", threw);

        // The caption carries the credit line as the record gives it.
        string credit = "UNCG Imaging Lab (creator: Cory Henderson), anthropology department collections, University of North Carolina at Greensboro (via Sketchfab)";
        var caption = Pictures.Caption("Hip bone (right)", "anterior view", credit, "CC BY 4.0", scaleConfirmed: true);
        Check("pictures: the caption names the bone and the view", caption[0] == "Hip bone (right) · anterior view");
        Check("pictures: the caption carries the credit line unchanged, with the licence", caption[1] == credit + " · CC BY 4.0");
        Check("pictures: a confirmed scale adds no warning", caption.Count == 2);
        var unsure = Pictures.Caption("Humerus (left)", "", "Andreas Kontny · CC BY 4.0", "CC BY 4.0", scaleConfirmed: false);
        Check("pictures: a licence already in the credit line is not written twice", unsure[1] == "Andreas Kontny · CC BY 4.0");
        Check("pictures: an unconfirmed scale is said in the caption", unsure.Count == 3 && unsure[2].Contains("not been confirmed"));
        Check("pictures: the caption holds no banned word", !caption.Concat(unsure).Any(WordList.Banned.In));

        // Sizes and file names.
        Check("pictures: a size is kept between 64 and 8000 pixels each way", Pictures.Size(10, 99999) == (64, 8000));
        Check("pictures: a file name has nothing Windows refuses", Pictures.FileName("a", "b:c/d?") == "a-b-c-d.png" && Pictures.FileName("", "") == "picture.png");
    }
}
