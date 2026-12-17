// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones.Ui;

/// <summary>
/// Small pictures drawn by the app for its lists and menus: bars of
/// colour, which say where a scan is from and which colour codes it
/// carries, rows of stars for a rating, and the arrows of headings. Drawn rather than typed, so
/// that they look the same whatever fonts a computer has.
/// </summary>
public static class Swatches
{
    private static readonly Dictionary<string, ImageTexture> Made = new();

    public static readonly Color Gold = Look.Star;

    public static Color ColourOf(string hex) => hex.Length > 0 && Color.HtmlIsValid(hex) ? new Color(hex) : Look.NoColour;

    /// <summary>One bar for each colour, side by side; null when there is none.</summary>
    public static ImageTexture? Bars(IReadOnlyList<string> colours, int height = 18)
    {
        if (colours.Count == 0) return null;
        List<string> shown = colours.Take(6).ToList();
        string key = $"bars:{height}:{string.Join(",", shown)}";
        if (Made.TryGetValue(key, out ImageTexture? made)) return made;
        const int bar = 6, gap = 2;
        Image image = Image.CreateEmpty(shown.Count * (bar + gap), height, false, Image.Format.Rgba8);
        image.Fill(new Color(0f, 0f, 0f, 0f));
        for (int i = 0; i < shown.Count; i++) image.FillRect(new Rect2I(i * (bar + gap), 1, bar, height - 2), ColourOf(shown[i]));
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>A square of one colour, for a menu line or a group.</summary>
    public static ImageTexture Square(string colour, int size = 16)
    {
        string key = $"square:{size}:{colour}";
        if (Made.TryGetValue(key, out ImageTexture? made)) return made;
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        image.Fill(ColourOf(colour));
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>A small round dot of one colour, as On now's rows and a measurement's row begin with.</summary>
    public static ImageTexture Dot(Color colour, int size = 10)
    {
        string key = $"dot:{size}:{colour.ToHtml()}";
        if (Made.TryGetValue(key, out ImageTexture? made)) return made;
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - r, y + 0.5f - r).Length();
                image.SetPixel(x, y, new Color(colour, Mathf.Clamp(r - d + 0.5f, 0f, 1f)));
            }
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>A rating as a row of stars: the stars given in gold, and, when asked for, the rest of the five as dim outlines' worth of grey.</summary>
    public static ImageTexture? Stars(int stars, bool withEmpty = false, int size = 14)
    {
        stars = Mathf.Clamp(stars, 0, 5);
        if (stars == 0 && !withEmpty) return null;
        string key = $"stars:{size}:{stars}:{withEmpty}";
        if (Made.TryGetValue(key, out ImageTexture? made)) return made;
        int count = withEmpty ? 5 : stars;
        Image image = Image.CreateEmpty(count * size, size, false, Image.Format.Rgba8);
        image.Fill(new Color(0f, 0f, 0f, 0f));
        Vector2[] outline = StarOutline(size * 0.5f, size * 0.5f, size * 0.48f, size * 0.2f);
        for (int star = 0; star < count; star++)
        {
            Color colour = star < stars ? Gold : Look.StarEmpty;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Nine places within each dot, so that the edges come out smooth.
                    int inside = 0;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                            if (Geometry2D.IsPointInPolygon(new Vector2(x + (sx + 0.5f) / 3f, y + (sy + 0.5f) / 3f), outline)) inside++;
                    if (inside > 0) image.SetPixel(star * size + x, y, new Color(colour.R, colour.G, colour.B, colour.A * inside / 9f));
                }
            }
        }
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The small arrow of an area's heading: pointing down while the area is expanded, to the right while it is collapsed.</summary>
    public static ImageTexture Arrow(bool open, int size = 12)
    {
        string key = $"arrow:{size}:{open}";
        if (Made.TryGetValue(key, out ImageTexture? made)) return made;
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        image.Fill(new Color(0f, 0f, 0f, 0f));
        float s = size;
        Vector2[] outline = open
            ? new[] { new Vector2(s * 0.12f, s * 0.3f), new Vector2(s * 0.88f, s * 0.3f), new Vector2(s * 0.5f, s * 0.8f) }
            : new[] { new Vector2(s * 0.3f, s * 0.12f), new Vector2(s * 0.8f, s * 0.5f), new Vector2(s * 0.3f, s * 0.88f) };
        Color colour = new(0.72f, 0.76f, 0.82f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int inside = 0;
                for (int sy = 0; sy < 3; sy++)
                    for (int sx = 0; sx < 3; sx++)
                        if (Geometry2D.IsPointInPolygon(new Vector2(x + (sx + 0.5f) / 3f, y + (sy + 0.5f) / 3f), outline)) inside++;
                if (inside > 0) image.SetPixel(x, y, new Color(colour.R, colour.G, colour.B, inside / 9f));
            }
        }
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    private static Vector2[] StarOutline(float centreX, float centreY, float outer, float inner)
    {
        Vector2[] points = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float angle = -Mathf.Pi / 2f + i * Mathf.Pi / 5f;
            float radius = i % 2 == 0 ? outer : inner;
            points[i] = new Vector2(centreX + Mathf.Cos(angle) * radius, centreY + Mathf.Sin(angle) * radius);
        }
        return points;
    }
}
