// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.Ui;

/// <summary>
/// The colour map's key drawn as a bar across the right edge's Display part:
/// the colours from the low end of the scale at the left to the high end at
/// the right, as the bone is drawn with them.
/// </summary>
public partial class MapKeyBar : Control
{
    /// <summary>The colour at a place on the scale, from -1 (the low end) to 1 (the high end).</summary>
    public Func<float, Color>? ColourAt { get; set; }
    /// <summary>The map is still being worked out: the bar is drawn grey.</summary>
    public bool Waiting { get; set; }

    public override void _Draw()
    {
        float width = Size.X, height = Size.Y;
        if (width < 2f || height < 2f) return;
        int steps = Mathf.Max(2, (int)width);
        for (int i = 0; i < steps; i++)
        {
            float t = i / (float)(steps - 1) * 2f - 1f;
            Color colour = Waiting || ColourAt == null ? Look.FieldLine : ColourAt(t);
            DrawRect(new Rect2(i * width / steps, 0f, width / steps + 1f, height), colour);
        }
        // Rounded ends, in the panel's colour.
        StyleBoxFlat frame = new() { DrawCenter = false, BorderColor = Look.Panel, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3 };
        frame.SetBorderWidthAll(1);
        DrawStyleBox(frame, new Rect2(Vector2.Zero, Size));
    }
}
