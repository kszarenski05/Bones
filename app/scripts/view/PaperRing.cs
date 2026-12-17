// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.View;

/// <summary>
/// The bell's clock at an exam paper's station (S5): a ring that empties as
/// the station's time runs out. Takes no clicks.
/// </summary>
public partial class PaperRing : Control
{
    /// <summary>What is left of the station's time, from 1 (all of it) to 0.</summary>
    public float Share { get; set; } = 1f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 middle = Size / 2f;
        float width = Mathf.Max(3f, Mathf.Min(Size.X, Size.Y) * 0.104f);
        float radius = Mathf.Min(Size.X, Size.Y) / 2f - width / 2f - 1f;
        if (radius <= 1f) return;
        DrawArc(middle, radius, 0f, Mathf.Tau, 64, Bones.Ui.Look.Line, width, antialiased: true);
        float share = Mathf.Clamp(Share, 0f, 1f);
        if (share <= 0.001f) return;
        float start = -Mathf.Pi / 2f;
        DrawArc(middle, radius, start, start + Mathf.Tau * share, Mathf.Max(4, Mathf.RoundToInt(64 * share)), Bones.Ui.Look.Accent, width, antialiased: true);
    }
}
