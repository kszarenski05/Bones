// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Linq;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>The colour maps' look (R-30): sets of colours, which way they run, strength, tint and a typed range.</summary>
public static class MapLookTests
{
    private static (double R, double G, double B) Rgb(string colour) => (
        Convert.ToInt32(colour.Substring(1, 2), 16) / 255.0, Convert.ToInt32(colour.Substring(3, 2), 16) / 255.0, Convert.ToInt32(colour.Substring(5, 2), 16) / 255.0);

    private static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    private static double Luminance(string colour)
    {
        (double r, double g, double b) = Rgb(colour);
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }

    /// <summary>How a colour looks to eyes without red (protan) or green (deutan) cones, after Viénot, Brettel and Mollon (1999), in linear light.</summary>
    private static (double R, double G, double B) Seen(string colour, bool protan)
    {
        (double r, double g, double b) = Rgb(colour);
        (r, g, b) = (Linear(r), Linear(g), Linear(b));
        return protan
            ? (0.11238 * r + 0.88762 * g, 0.11238 * r + 0.88762 * g, 0.00401 * r - 0.00401 * g + b)
            : (0.29275 * r + 0.70725 * g, 0.29275 * r + 0.70725 * g, -0.02234 * r + 0.02234 * g + b);
    }

    private static double Apart((double R, double G, double B) a, (double R, double G, double B) b) =>
        Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B));

    public static void Run()
    {
        // ---- The sets.
        Check("map look: four ready-made sets, every colour a colour, three for each kind of map",
            MapLook.Sets.Count == 4 && MapLook.Sets.All(s => s.Curvature.Length == 3 && s.Thickness.Length == 3 && s.Curvature.Concat(s.Thickness).Append(s.NoValue).All(MapLook.IsColour))
            && MapLook.Sets.Select(s => s.Id).Distinct().Count() == 4 && MapLook.Sets.All(s => s.Name.Length > 0 && s.Tip.Length > 0));
        MapLook look = new();
        Check("map look: as the app starts, the colours are the ones the maps have always had",
            look.IsAsStarted && look.Colours(false).SequenceEqual(new[] { "#257de0", "#dcdcdc", "#ec4647" }) && look.Colours(true)[0] == "#dbe9fb" && look.Colours(true)[2] == "#123f8c"
            && look.Colours(true)[1] == MapLook.Halfway("#dbe9fb", "#123f8c") && look.NoValueColour == "#8c8c8c");
        MapColourSet safe = MapLook.SetById(MapLook.ColourBlind);
        foreach (bool protan in new[] { true, false })
        {
            string eyes = protan ? "without red cones (protan)" : "without green cones (deutan)";
            Check($"map look: the colour-blind set's hollows and bulges stay well apart to eyes {eyes}",
                Apart(Seen(safe.Curvature[0], protan), Seen(safe.Curvature[2], protan)) > 0.25 && Apart(Seen(safe.Curvature[0], protan), Seen(safe.Curvature[1], protan)) > 0.25
                && Apart(Seen(safe.Curvature[2], protan), Seen(safe.Curvature[1], protan)) > 0.25);
            Check($"map look: the colour-blind set's thin and thick stay well apart to eyes {eyes}",
                Apart(Seen(safe.Thickness[0], protan), Seen(safe.Thickness[2], protan)) > 0.5);
        }
        Check("map look: the colour-blind set is told apart by light and dark too (as in grey print)",
            Math.Abs(Luminance(safe.Curvature[0]) - Luminance(safe.Curvature[2])) > 0.15 && Luminance(safe.Curvature[1]) > 0.8
            && Luminance(safe.Thickness[0]) - Luminance(safe.Thickness[1]) > 0.4 && Luminance(safe.Thickness[1]) - Luminance(safe.Thickness[2]) > 0.1);
        Check("map look: the grey set has no colour, and its places with no value are not one of its greys",
            MapLook.SetById(MapLook.Grey).Curvature.All(c => c[1..3] == c[3..5] && c[3..5] == c[5..7]) && MapLook.SetById(MapLook.Grey).NoValue[1..3] != MapLook.SetById(MapLook.Grey).NoValue[5..7]);
        Check("map look: the one-colour set runs one way in lightness, light to dark for thickness",
            Luminance(MapLook.SetById(MapLook.OneHue).Thickness[0]) > Luminance(MapLook.SetById(MapLook.OneHue).Thickness[1]) && Luminance(MapLook.SetById(MapLook.OneHue).Thickness[1]) > Luminance(MapLook.SetById(MapLook.OneHue).Thickness[2]));
        Check("map look: an unknown set gives the standard one", MapLook.SetById("no such set").Id == MapLook.Standard);

        // ---- Which way, and the person's own.
        look.Reverse = true;
        Check("map look: reversed, the colours run the other way", look.Colours(false).SequenceEqual(new[] { "#ec4647", "#dcdcdc", "#257de0" }) && !look.IsAsStarted);
        look.Reverse = false;
        look.Set = MapLook.Own;
        Check("map look: one's own colours are used only when they are all there", look.Colours(false)[0] == "#257de0" && !look.HasOwn(false));
        look.OwnLow = "#000000";
        look.OwnHigh = "#FFFFFF";
        Check("map look: for thickness two of one's own are enough, the middle halfway between", look.HasOwn(true) && !look.HasOwn(false)
            && look.Colours(true).SequenceEqual(new[] { "#000000", "#808080", "#ffffff" }));
        look.OwnMiddle = "#ff0000";
        Check("map look: for curvature three of one's own: hollows, flat, bulges", look.Colours(false).SequenceEqual(new[] { "#000000", "#ff0000", "#ffffff" }));
        look.PutBack();
        Check("map look: put back, as the app starts, with one's own colours kept for next time", look.IsAsStarted && look.HasOwn(false) && look.Colours(false)[0] == "#257de0");
        Check("map look: halfway between two colours", MapLook.Halfway("#000000", "#ffffff") == "#808080" && MapLook.Halfway("#dbe9fb", "#123f8c") == "#7794c4");

        // ---- Where a figure falls on the colours: the shader's sum.
        bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
        Check("map look: as the values run, curvature is flat in the middle and full at each end, beyond them too",
            Near(MapLook.Position(0, -2, 2, 1, true), 0.5) && Near(MapLook.Position(1, -2, 2, 1, true), 0.75) && Near(MapLook.Position(-2, -2, 2, 1, true), 0)
            && Near(MapLook.Position(9, -2, 2, 1, true), 1) && Near(MapLook.Position(-9, -2, 2, 1, true), 0));
        Check("map look: stronger, the colours come sooner (a quarter of the way to full shows half); softer, later",
            Near(MapLook.Position(0.5, -2, 2, 2, true), 0.75) && Near(MapLook.Position(1, -2, 2, 0.5, true), 0.625) && Near(MapLook.Position(-0.5, -2, 2, 2, true), 0.25));
        Check("map look: with a range of one's own that is wider one way, flat is still the middle colour",
            Near(MapLook.Position(0, -4, 1, 1, true), 0.5) && Near(MapLook.Position(1, -4, 1, 1, true), 1) && Near(MapLook.Position(-2, -4, 1, 1, true), 0.25));
        Check("map look: thickness runs from the foot, with the strength bending it the same way",
            Near(MapLook.Position(0, 0, 4, 1, false), 0) && Near(MapLook.Position(2, 0, 4, 1, false), 0.5) && Near(MapLook.Position(1, 0, 4, 2, false), 0.5)
            && Near(MapLook.Position(5, 1, 5, 1, false), 1) && Near(MapLook.Position(0.5, 1, 5, 1, false), 0));
        Check("map look: strength beyond its limits is held to them", Near(MapLook.Position(0.5, -2, 2, 99, true), MapLook.Position(0.5, -2, 2, MapLook.MostStrength, true)));
        (double R, double G, double B) middle = MapLook.ColourAt(new[] { "#000000", "#808080", "#ffffff" }, 0.5), quarter = MapLook.ColourAt(new[] { "#000000", "#808080", "#ffffff" }, 0.25);
        Check("map look: the colour at a place on the scale is mixed from its two nearest colours", Near(middle.R, 128 / 255.0) && Near(quarter.G, 64 / 255.0));

        // ---- The range.
        MapLook typed = new();
        Check("map look: untyped, the scan's own spread sets the range", typed.Scale(false, 0.05, 1) == (-0.05, 0.05) && typed.Scale(true, 7.5, 1) == (0, 7.5));
        typed.Low = 2;
        typed.High = 4;
        Check("map look: typed radii of 2 mm for hollows and 4 mm for bulges are curvatures of one half and one quarter",
            typed.Scale(false, 0.05, 1) == (-0.5, 0.25) && typed.RangeTyped);
        Check("map look: a typed range is in millimetres, turned into the model's own units by its scale", typed.Scale(false, 0.05, 2) == (-1, 0.5) && typed.Scale(true, 7.5, 2) == (1, 2));
        Check("map look: typed thicknesses are used as they are", typed.Scale(true, 7.5, 1) == (2, 4));
        Check("map look: a typed range is checked: numbers, above nothing, the darkest above the palest, under a metre",
            MapLook.CheckRange(true, 0, 5) == "" && MapLook.CheckRange(true, 5, 5).Length > 0 && MapLook.CheckRange(true, -1, 5).Length > 0 && MapLook.CheckRange(true, 0, 2000).Length > 0
            && MapLook.CheckRange(false, 3, 3) == "" && MapLook.CheckRange(false, 0, 3).Length > 0 && MapLook.CheckRange(false, 1, double.NaN).Length > 0 && MapLook.CheckRange(false, 1, 5000).Length > 0);
        Check("map look: a length typed in either unit, with a comma or a point, with or without its unit, is read in millimetres",
            Near(MapLook.ReadLength("4.5", 1), 4.5) && Near(MapLook.ReadLength(" 0,5 mm", 1), 0.5) && Near(MapLook.ReadLength("1 in", 25.4), 25.4) && Near(MapLook.ReadLength("2\"", 25.4), 50.8)
            && double.IsNaN(MapLook.ReadLength("thick", 1)) && double.IsNaN(MapLook.ReadLength("", 1)));

        // ---- Kept with the layout.
        MapLook kept = new() { Set = MapLook.ColourBlind, Reverse = true, Strength = 2, Tint = 0.5, OwnLow = "#112233", OwnHigh = "#445566", Low = 1, High = 6 };
        MapLook read = MapLook.FromText(kept.ToText(), thickness: true);
        Check("map look: kept as one line of text and read back the same", !kept.ToText().Contains('\n') && read.ToText() == kept.ToText());
        Check("map look: a line that cannot be read gives how the app starts", MapLook.FromText("{ not a look", false).IsAsStarted && MapLook.FromText("", true).IsAsStarted && MapLook.FromText(null, true).IsAsStarted);
        MapLook wild = MapLook.FromText("{\"set\":\"plaid\",\"strength\":99,\"tint\":0,\"ownLow\":\"red\",\"low\":5,\"high\":2}", thickness: true);
        Check("map look: what is out of bounds is made sound when read: an unknown set, a strength or tint past its limits, a colour that is not one, a range that cannot be",
            wild.Set == MapLook.Standard && wild.Strength == MapLook.MostStrength && wild.Tint == MapLook.LeastTint && wild.OwnLow == "" && !wild.RangeTyped);
        Check("map look: one's own colours chosen but not all there fall back to the standard set when read",
            MapLook.FromText("{\"set\":\"own\",\"ownLow\":\"#000000\",\"ownHigh\":\"#ffffff\"}", thickness: false).Set == MapLook.Standard
            && MapLook.FromText("{\"set\":\"own\",\"ownLow\":\"#000000\",\"ownHigh\":\"#ffffff\"}", thickness: true).Set == MapLook.Own);
    }
}
