// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.View;

/// <summary>
/// A small mark on the view where the model turns about, shown only while
/// that is a spot the person chose (Turn about this point, zoom to a box, a
/// feature) rather than the scan's middle. It is drawn on the view, never on
/// the scan, and takes no clicks.
/// </summary>
public partial class TurningPointMark : Control
{
    /// <summary>Where the turning point is on the screen.</summary>
    public Vector2 At { get; set; }

    /// <summary>Dark ink on a light background, light on a dark one.</summary>
    public bool OnLight { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Color ink = OnLight ? new Color(0.1f, 0.12f, 0.16f, 0.9f) : new Color(1f, 0.85f, 0.35f, 0.95f);
        Color under = OnLight ? new Color(1f, 1f, 1f, 0.6f) : new Color(0f, 0f, 0f, 0.6f);
        Vector2 at = At - GetGlobalRect().Position;
        DrawArc(at, 9f, 0f, Mathf.Tau, 32, under, 4f, antialiased: true);
        DrawArc(at, 9f, 0f, Mathf.Tau, 32, ink, 1.5f, antialiased: true);
        foreach (Vector2 way in new[] { Vector2.Right, Vector2.Left, Vector2.Up, Vector2.Down })
        {
            DrawLine(at + way * 12f, at + way * 17f, under, 3.5f, antialiased: true);
            DrawLine(at + way * 12f, at + way * 17f, ink, 1.5f, antialiased: true);
        }
        DrawCircle(at, 2f, ink);
    }
}
