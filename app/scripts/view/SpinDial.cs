// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.View;

/// <summary>
/// A dial for the way Spin turns the model: an arrow from the middle
/// pointing the way the model's front moves across the screen. Drag
/// anywhere on it to point the arrow; it snaps to whole fifteen degrees
/// while Shift is held. Angles are in degrees, 0 to the right, 90 down.
/// </summary>
public partial class SpinDial : Control
{
    private float _angle = 180f;

    /// <summary>The way the arrow points, in degrees: 0 left to right, 90 top to bottom, 180 right to left, 270 bottom to top.</summary>
    public float Angle
    {
        get => _angle;
        set
        {
            _angle = Mathf.PosMod(value, 360f);
            QueueRedraw();
        }
    }

    /// <summary>The arrow was moved by the person: its new angle.</summary>
    public event Action<float>? Changed;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(150f, 150f);
    }

    /// <summary>Point the arrow at a place on the dial, as a click or drag there does.</summary>
    public void PointAt(Vector2 local, bool snap = false)
    {
        Vector2 way = local - Size * 0.5f;
        if (way.LengthSquared() < 4f) return;
        float angle = Mathf.RadToDeg(Mathf.Atan2(way.Y, way.X));
        if (snap) angle = Mathf.Round(angle / 15f) * 15f;
        Angle = angle;
        Changed?.Invoke(Angle);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press)
        {
            PointAt(press.Position, press.ShiftPressed);
            AcceptEvent();
        }
        else if (e is InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } drag)
        {
            PointAt(drag.Position, drag.ShiftPressed);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        Vector2 middle = Size * 0.5f;
        float radius = Mathf.Min(Size.X, Size.Y) * 0.5f - 6f;
        Color ring = new(0.55f, 0.6f, 0.68f), ink = new(0.95f, 0.85f, 0.4f);
        DrawCircle(middle, radius, new Color(0.08f, 0.09f, 0.11f, 0.9f));
        DrawArc(middle, radius, 0f, Mathf.Tau, 64, ring, 1.5f, antialiased: true);
        for (int tick = 0; tick < 8; tick++)
        {
            float a = Mathf.Tau * tick / 8f;
            Vector2 way = new(Mathf.Cos(a), Mathf.Sin(a));
            DrawLine(middle + way * (radius - 7f), middle + way * radius, ring, tick % 2 == 0 ? 2f : 1f, antialiased: true);
        }
        Vector2 to = new(Mathf.Cos(Mathf.DegToRad(_angle)), Mathf.Sin(Mathf.DegToRad(_angle)));
        Vector2 tip = middle + to * (radius - 12f);
        DrawLine(middle - to * (radius * 0.35f), tip, ink, 3f, antialiased: true);
        Vector2 side = new(-to.Y, to.X);
        DrawColoredPolygon(new[] { tip + to * 4f, tip - to * 12f + side * 8f, tip - to * 12f - side * 8f }, ink);
        DrawCircle(middle, 4f, ink);
    }
}
