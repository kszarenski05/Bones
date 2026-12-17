// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.Ui;

/// <summary>
/// A speaker button beside a name (L-71): pressed, the name is said by the
/// computer's own voice. Its sign is drawn (a speaker and two waves), so
/// that it needs no letter of the font.
/// </summary>
public partial class SpeakerButton : Button
{
    public SpeakerButton()
    {
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(30f, 26f);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        AddThemeStyleboxOverride("normal", Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 5, 2, Bones.Ui.Look.FieldLine));
        AddThemeStyleboxOverride("hover", Bones.Ui.Look.Box(Bones.Ui.Look.Hover, 5, 2, Bones.Ui.Look.Accent));
        AddThemeStyleboxOverride("pressed", Bones.Ui.Look.Box(Bones.Ui.Look.Hover, 5, 2, Bones.Ui.Look.Accent));
        AddThemeStyleboxOverride("disabled", Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 5, 2, Bones.Ui.Look.FieldLine));
    }

    public override void _Draw()
    {
        Color ink = Disabled ? Bones.Ui.Look.Dim : IsHovered() ? Bones.Ui.Look.Text : Bones.Ui.Look.Quiet;
        Vector2 middle = Size * 0.5f;
        float u = Mathf.Min(Size.X, Size.Y) / 26f;
        // The speaker: a small box and its cone.
        Vector2[] body =
        {
            middle + new Vector2(-8f, -2.5f) * u, middle + new Vector2(-4.5f, -2.5f) * u, middle + new Vector2(0f, -6.5f) * u,
            middle + new Vector2(0f, 6.5f) * u, middle + new Vector2(-4.5f, 2.5f) * u, middle + new Vector2(-8f, 2.5f) * u,
        };
        DrawColoredPolygon(body, ink);
        // Two waves leaving it.
        DrawArc(middle + new Vector2(0.5f, 0f) * u, 4f * u, -0.85f, 0.85f, 10, ink, 1.6f * u, true);
        DrawArc(middle + new Vector2(0.5f, 0f) * u, 7.5f * u, -0.85f, 0.85f, 14, ink, 1.6f * u, true);
    }
}
