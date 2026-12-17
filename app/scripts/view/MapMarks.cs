// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.View;

/// <summary>
/// The drawn aids over the whole skeleton (page G4, D-266, D-267): the dashed
/// rings where the bones the map lacks would sit, the dots and names of a
/// chosen bone's landmarks, the name of the bone pointed at. Plainly not bone,
/// and never saved anywhere. The window says what to draw each frame; this
/// only draws it, and lets the pointer through to the view.
/// </summary>
public partial class MapMarks : Control
{
    /// <summary>Called when the marks are drawn, to draw them.</summary>
    public Action<MapMarks>? Drawer { get; set; }

    public MapMarks()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TopLevel = true;
    }

    public override void _Draw() => Drawer?.Invoke(this);

    /// <summary>A dashed ring, laid by distance round the circle so that it always ends.</summary>
    public void DashedRing(Vector2 centre, float radius, Color colour, float width = 2f)
    {
        int dashes = Math.Clamp((int)(Mathf.Tau * radius / 7f), 8, 64);
        for (int i = 0; i < dashes; i++)
        {
            float from = Mathf.Tau * i / dashes, to = from + Mathf.Tau / dashes * 0.55f;
            DrawArc(centre, radius, from, to, 6, colour, width, true);
        }
    }

    /// <summary>A small dot, light with a dark rim, or in a colour of its own.</summary>
    public void Dot(Vector2 at, Color fill)
    {
        DrawCircle(at, 5.5f, new Color(0.06f, 0.07f, 0.08f));
        DrawCircle(at, 4f, fill);
    }

    /// <summary>A name on a dark backing, its top left at a point.</summary>
    public Vector2 Words(Vector2 topLeft, string text, Color colour, int size = 14)
    {
        Font font = GetThemeDefaultFont();
        Vector2 extent = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
        Rect2 box = new(topLeft, extent + new Vector2(12f, 6f));
        DrawRect(box, new Color(0.063f, 0.071f, 0.082f, 0.86f));
        DrawRect(box, new Color(0.23f, 0.25f, 0.28f), false, 1f);
        DrawString(font, topLeft + new Vector2(6f, 3f + font.GetAscent(size)), text, HorizontalAlignment.Left, -1, size, colour);
        return box.Size;
    }
}
