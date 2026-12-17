// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.View;

/// <summary>
/// The magnifier shown beside the pointer while a point is being placed: a
/// round window onto a second, small view of the same scene, looking at the
/// spot under the pointer closer up, with a cross on that spot. It sits
/// beside the pointer, never under it, and takes no clicks: the pointer goes
/// on placing points as before.
/// </summary>
public partial class Loupe : Control
{
    /// <summary>The magnifier's radius, in the window's own units.</summary>
    public const float Radius = 88f;

    /// <summary>How far the magnifier's rim keeps from the pointer.</summary>
    public const float Gap = 16f;

    /// <summary>How many times closer the magnifier shows the spot than the view does.</summary>
    public const float Strength = 4f;

    /// <summary>What the second view sees, drawn inside the round frame.</summary>
    public Texture2D? Picture { get; set; }

    private const int Segments = 72;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(Radius * 2f, Radius * 2f);
    }

    /// <summary>
    /// Where the magnifier's middle goes for a pointer at a spot: above and to
    /// the right of it, or the first of above-left, below-right and below-left
    /// that keeps the whole of it inside the area given (the open view), so
    /// that it never covers the spot being clicked and never runs off the view.
    /// </summary>
    public static Vector2 CentreFor(Vector2 pointer, Rect2 area, float radius = Radius, float gap = Gap)
    {
        float step = (radius + gap) * 0.70710678f;
        Vector2[] ways = { new(step, -step), new(-step, -step), new(step, step), new(-step, step) };
        foreach (Vector2 way in ways)
        {
            Vector2 centre = pointer + way;
            if (centre.X - radius >= area.Position.X && centre.X + radius <= area.End.X && centre.Y - radius >= area.Position.Y && centre.Y + radius <= area.End.Y)
                return centre;
        }
        // An area too small for it anywhere beside the pointer: the first place, kept inside the area as far as it can be.
        Vector2 kept = pointer + ways[0];
        return new Vector2(
            Mathf.Clamp(kept.X, area.Position.X + radius, Mathf.Max(area.Position.X + radius, area.End.X - radius)),
            Mathf.Clamp(kept.Y, area.Position.Y + radius, Mathf.Max(area.Position.Y + radius, area.End.Y - radius)));
    }

    public override void _Draw()
    {
        Vector2 middle = new(Radius, Radius);
        if (Picture != null)
        {
            Vector2[] points = new Vector2[Segments];
            Vector2[] uvs = new Vector2[Segments];
            for (int i = 0; i < Segments; i++)
            {
                float turn = Mathf.Tau * i / Segments;
                Vector2 way = new(Mathf.Cos(turn), Mathf.Sin(turn));
                points[i] = middle + way * Radius;
                uvs[i] = new Vector2(0.5f, 0.5f) + way * 0.5f;
            }
            DrawPolygon(points, new[] { Colors.White }, uvs, Picture);
        }

        // A dark edge with a light line inside it, so that the frame shows on any background and any bone.
        Color dark = new(0f, 0f, 0f, 0.75f), light = new(1f, 1f, 1f, 0.9f);
        DrawArc(middle, Radius - 1.5f, 0f, Mathf.Tau, Segments + 1, dark, 3f, antialiased: true);
        DrawArc(middle, Radius - 3.5f, 0f, Mathf.Tau, Segments + 1, light, 1.5f, antialiased: true);

        // The cross: four short strokes toward the spot, which itself is left clear to be seen.
        foreach (Vector2 way in new[] { Vector2.Right, Vector2.Left, Vector2.Up, Vector2.Down })
        {
            DrawLine(middle + way * 5f, middle + way * 22f, dark, 3f, antialiased: true);
            DrawLine(middle + way * 5f, middle + way * 22f, light, 1.2f, antialiased: true);
        }

        // How much closer it shows, at the foot of the frame.
        Font font = GetThemeDefaultFont();
        const int fontSize = 13;
        string strength = $"{Strength:0}×";
        Vector2 size = font.GetStringSize(strength, HorizontalAlignment.Left, -1, fontSize);
        Vector2 at = new(middle.X - size.X * 0.5f, middle.Y + Radius - 12f);
        DrawRect(new Rect2(at.X - 4f, at.Y - font.GetAscent(fontSize) - 1f, size.X + 8f, size.Y + 2f), new Color(0f, 0f, 0f, 0.55f));
        DrawString(font, at, strength, HorizontalAlignment.Left, -1, fontSize, light);
    }
}
