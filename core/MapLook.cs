// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Bones.Core;

/// <summary>A ready-made set of colours for a colour map, or the person's own.</summary>
public sealed record MapColourSet(string Id, string Name, string Tip, string[] Curvature, string[] Thickness, string NoValue);

/// <summary>
/// How a colour map looks (the rework plan's R-30): its set of colours
/// (and whether they run the other way), how strongly they show, and the
/// range of values the colours run across. One for each kind of map, kept
/// on the person's computer; the same sums decide the colours on the bone
/// and on the map's key, so the two always agree.
/// </summary>
public sealed class MapLook
{
    public const string Standard = "standard", ColourBlind = "colour-blind", OneHue = "one-hue", Grey = "grey", Own = "own";

    /// <summary>
    /// The sets, in the order they are offered. Curvature's are concave,
    /// flat and convex; thickness's are thin, halfway and thick. The set
    /// safe for colour-blind eyes runs from purple to orange (no red against
    /// green, told apart by light and dark as well as by hue); its
    /// thickness scale is the "viridis" one, made to read the same to all
    /// eyes and in grey print.
    /// </summary>
    public static readonly IReadOnlyList<MapColourSet> Sets = new[]
    {
        new MapColourSet(Standard, "Red and blue",
            "Curvature: red where the surface bulges, blue where it is hollow, grey where flat. Thickness: pale to dark blue. How the app starts",
            new[] { "#257de0", "#dcdcdc", "#ec4647" }, new[] { "#dbe9fb", "#7794c4", "#123f8c" }, "#8c8c8c"),
        new MapColourSet(ColourBlind, "Orange and purple (safe for colour-blind eyes)",
            "Curvature: orange where the surface bulges, purple where it is hollow, near white where flat. Thickness: pale yellow through green to dark purple. "
            + "Both are told apart by people with any common kind of colour blindness, and by light and dark in grey print",
            new[] { "#5e3c99", "#f7f7f7", "#e66101" }, new[] { "#fde725", "#21918c", "#440154" }, "#8c8c8c"),
        new MapColourSet(OneHue, "Shades of one colour",
            "Light to dark green only. Curvature: light where the surface bulges, dark where it is hollow. Thickness: light where thin, dark where thick. Useful in print",
            new[] { "#00441b", "#41ab5d", "#e5f5e0" }, new[] { "#e5f5e0", "#74c476", "#00441b" }, "#8c8c8c"),
        new MapColourSet(Grey, "Grey",
            "Light and dark only, no colour. Curvature: light where the surface bulges, dark where it is hollow. Thickness: light where thin, dark where thick. Places with no value are a dull yellow",
            new[] { "#1e1e1e", "#8c8c8c", "#f2f2f2" }, new[] { "#f2f2f2", "#8c8c8c", "#1e1e1e" }, "#a89a5a"),
    };

    /// <summary>The ready-made set with this id, or the standard one.</summary>
    public static MapColourSet SetById(string id) => Sets.FirstOrDefault(s => s.Id == id) ?? Sets[0];

    /// <summary>The set of colours: one of <see cref="Sets"/>, or <see cref="Own"/>.</summary>
    public string Set { get; set; } = Standard;
    /// <summary>The colours run the other way: high values take the low end's colour.</summary>
    public bool Reverse { get; set; }
    /// <summary>
    /// How quickly the colours reach full colour away from flat (for
    /// thickness, away from thin): 1 as the values run; 2 sooner, so that
    /// slight curves show; 0.5 later, so that only the strongest show.
    /// </summary>
    public double Strength { get; set; } = 1;
    /// <summary>How strongly the colours are laid over the bone: 1 the map's colours alone; less lets the bone show through.</summary>
    public double Tint { get; set; } = 1;
    /// <summary>The person's own colours, "#rrggbb": low, middle and high (for thickness the middle may be empty: halfway between).</summary>
    public string OwnLow { get; set; } = "";
    public string OwnMiddle { get; set; } = "";
    public string OwnHigh { get; set; } = "";
    /// <summary>
    /// A range typed by the person, in millimetres; 0 for the scan's own.
    /// Curvature: the radius at which the colour is full, for hollows (low)
    /// and for bulges (high). Thickness: the thickness drawn palest (low)
    /// and darkest (high).
    /// </summary>
    public double Low { get; set; }
    public double High { get; set; }

    public const double LeastStrength = 0.25, MostStrength = 4, LeastTint = 0.1;

    /// <summary>Has the person typed a range? Otherwise the scan's own values set it.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool RangeTyped => High > 0;

    public MapLook Copy() => (MapLook)MemberwiseClone();

    /// <summary>As the app starts: the standard colours, as the values run, the scan's own range.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsAsStarted => Set == Standard && !Reverse && Strength == 1 && Tint == 1 && !RangeTyped;

    /// <summary>Back to how the app starts. The person's own colours are kept, ready to use again.</summary>
    public void PutBack()
    {
        Set = Standard;
        Reverse = false;
        Strength = Tint = 1;
        Low = High = 0;
    }

    /// <summary>Is a text a colour written "#rrggbb"?</summary>
    public static bool IsColour(string? text) => ScanMarks.IsColour(text);

    /// <summary>Does the person have colours of their own to use?</summary>
    public bool HasOwn(bool thickness) => IsColour(OwnLow) && IsColour(OwnHigh) && (thickness || IsColour(OwnMiddle));

    /// <summary>
    /// The three colours drawn, low to high, after Reverse: for curvature
    /// concave, flat, convex; for thickness thin, halfway, thick. The
    /// person's own colours stand in only when they are all there; a
    /// missing middle for thickness is halfway between.
    /// </summary>
    public string[] Colours(bool thickness)
    {
        string[] three;
        if (Set == Own && HasOwn(thickness))
            three = new[] { OwnLow.ToLowerInvariant(), IsColour(OwnMiddle) ? OwnMiddle.ToLowerInvariant() : Halfway(OwnLow, OwnHigh), OwnHigh.ToLowerInvariant() };
        else
        {
            MapColourSet set = SetById(Set == Own ? Standard : Set);
            three = (string[])(thickness ? set.Thickness : set.Curvature).Clone();
        }
        if (Reverse) Array.Reverse(three);
        return three;
    }

    /// <summary>The colour where there is no value.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string NoValueColour => SetById(Set == Own ? Standard : Set).NoValue;

    /// <summary>The colour halfway between two, "#rrggbb".</summary>
    public static string Halfway(string a, string b)
    {
        int Part(string colour, int at) => int.Parse(colour.Substring(1 + at * 2, 2), NumberStyles.HexNumber);
        return "#" + string.Concat(Enumerable.Range(0, 3).Select(i => ((Part(a, i) + Part(b, i) + 1) / 2).ToString("x2")));
    }

    /// <summary>
    /// The low and high values the colours run across, in the map's own
    /// figures and the model's units: the scan's own (from its spread of
    /// values) unless the person has typed a range, which is in millimetres
    /// and is turned into the model's units by its scale (millimetres for
    /// each model unit). Curvature's are the inverse of the radii typed,
    /// hollows below zero.
    /// </summary>
    public (double Low, double High) Scale(bool thickness, double scanRange, double millimetresPerUnit)
    {
        double scale = millimetresPerUnit > 0 ? millimetresPerUnit : 1;
        if (!RangeTyped) return thickness ? (0, scanRange) : (-scanRange, scanRange);
        if (thickness) return (Low / scale, High / scale);
        double concave = Low > 0 ? Low : High;
        return (-1.0 / (concave / scale), 1.0 / (High / scale));
    }

    /// <summary>
    /// Where a figure falls on the scale of colours, from 0 (the low
    /// colour) through 0.5 (the middle) to 1 (the high colour), with the
    /// strength applied: exactly the sum the map's shader does. Curvature
    /// keeps flat at the middle colour whatever the range: hollows run from
    /// the low end to flat, bulges from flat to the high end.
    /// </summary>
    public static double Position(double figure, double low, double high, double strength, bool curvature)
    {
        double power = 1.0 / Math.Clamp(strength, LeastStrength, MostStrength);
        if (curvature)
        {
            double x = figure >= 0 ? figure / Math.Max(high, 1e-12) : figure / Math.Max(-low, 1e-12);
            x = Math.Clamp(x, -1, 1);
            x = Math.Sign(x) * Math.Pow(Math.Abs(x), power);
            return x * 0.5 + 0.5;
        }
        double t = Math.Clamp((figure - low) / Math.Max(high - low, 1e-12), 0, 1);
        return Math.Pow(t, power);
    }

    /// <summary>The colour drawn at a place on the scale (0 to 1), as the shader mixes it from the three colours.</summary>
    public static (double R, double G, double B) ColourAt(string[] three, double position)
    {
        (double R, double G, double B) Rgb(string colour) => (
            int.Parse(colour.Substring(1, 2), NumberStyles.HexNumber) / 255.0,
            int.Parse(colour.Substring(3, 2), NumberStyles.HexNumber) / 255.0,
            int.Parse(colour.Substring(5, 2), NumberStyles.HexNumber) / 255.0);
        (double R, double G, double B) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) =>
            (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
        double p = Math.Clamp(position, 0, 1);
        return p < 0.5 ? Mix(Rgb(three[0]), Rgb(three[1]), p * 2) : Mix(Rgb(three[1]), Rgb(three[2]), p * 2 - 1);
    }

    /// <summary>
    /// Why a typed range cannot be used, or empty when it can: both ends
    /// above nothing, at most a metre; for thickness the darkest above the
    /// palest.
    /// </summary>
    public static string CheckRange(bool thickness, double low, double high)
    {
        if (!double.IsFinite(low) || !double.IsFinite(high)) return "Type a number for each end.";
        if (thickness)
        {
            if (low < 0) return "A thickness cannot be below nothing.";
            if (high <= low) return "The thickness drawn darkest must be more than the one drawn palest.";
            if (high > 1000) return "That is more than a metre; no bone is that thick.";
            return "";
        }
        if (low <= 0 || high <= 0) return "A radius must be more than nothing.";
        if (low > 1000 || high > 1000) return "That is more than a metre; a radius that large is as good as flat.";
        return "";
    }

    /// <summary>Make anything out of bounds sound: strength and tint inside their limits, colours that are not colours dropped, a range that cannot be used forgotten.</summary>
    public void Tidy(bool thickness)
    {
        if (Set != Own && Sets.All(s => s.Id != Set)) Set = Standard;
        Strength = double.IsFinite(Strength) ? Math.Clamp(Strength, LeastStrength, MostStrength) : 1;
        Tint = double.IsFinite(Tint) ? Math.Clamp(Tint, LeastTint, 1) : 1;
        if (!IsColour(OwnLow)) OwnLow = "";
        if (!IsColour(OwnMiddle)) OwnMiddle = "";
        if (!IsColour(OwnHigh)) OwnHigh = "";
        if (Set == Own && !HasOwn(thickness)) Set = Standard;
        if (High <= 0 || CheckRange(thickness, thickness ? Low : (Low > 0 ? Low : High), High).Length > 0) Low = High = 0;
    }

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    /// <summary>As one line of text, as it is kept in the layout file.</summary>
    public string ToText() => JsonSerializer.Serialize(this, Options);

    /// <summary>From its line of text; anything that cannot be read gives how the app starts.</summary>
    public static MapLook FromText(string? text, bool thickness)
    {
        MapLook look;
        try
        {
            look = string.IsNullOrWhiteSpace(text) ? new MapLook() : JsonSerializer.Deserialize<MapLook>(text, Options) ?? new MapLook();
        }
        catch (JsonException)
        {
            look = new MapLook();
        }
        look.Tidy(thickness);
        return look;
    }

    /// <summary>A length typed by the person in a unit ("4.5", "4,5", "4.5 mm"), in millimetres; NaN when it is not a number.</summary>
    public static double ReadLength(string text, double millimetresPerUnit)
    {
        string plain = (text ?? "").Trim().Replace(',', '.');
        foreach (string unit in new[] { "mm", "in", "\"" }) if (plain.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) plain = plain[..^unit.Length].TrimEnd();
        return double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value * millimetresPerUnit : double.NaN;
    }
}
