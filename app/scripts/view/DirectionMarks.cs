// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Linq;
using Godot;

namespace Bones.View;

/// <summary>
/// Three short named arrows at the centre of the model view, one for each
/// direction of the body that the scan on show was set up with: which way
/// is anterior, which superior, which lateral. They turn with the model.
/// They are drawn on the view, never on the scan, and take no part in clicks.
/// </summary>
public partial class DirectionMarks : Control
{
    /// <summary>The camera and the point at the centre of the view, or null while no scan is on show.</summary>
    public Func<(Camera3D Camera, Vector3 Centre)?>? View { get; set; }

    /// <summary>True when the background behind the model is light, so that the names are written dark.</summary>
    public bool OnLight { get; set; }

    /// <summary>How long an arrow is drawn when it lies across the view, in pixels.</summary>
    public const float Reach = 64f;
    /// <summary>An arrow drawn shorter than this points at the viewer, or away: it is drawn as a ring.</summary>
    private const float EndOn = 12f;

    private Vector3[] _directions = Array.Empty<Vector3>();
    private string[] _names = Array.Empty<string>();
    private int[] _lines = Array.Empty<int>();

    /// <summary>How many arrows there are to draw: three for a scan that has been set up, none otherwise.</summary>
    public int Count => _directions.Length;

    public string NameOf(int mark) => _names[mark];

    /// <summary>
    /// The directions to mark, as vectors in the model's coordinates, with
    /// their names and which of the three lines through the model each lies
    /// along (0 front to back, 1 top to bottom, 2 side to side). None, for a
    /// scan whose views have not been set up.
    /// </summary>
    public void SetMarks(Vector3[] directions, string[] names, int[] lines)
    {
        _directions = directions.Select(d => d.Normalized()).ToArray();
        _names = names;
        _lines = lines;
        QueueRedraw();
    }

    public void Clear() => SetMarks(Array.Empty<Vector3>(), Array.Empty<string>(), Array.Empty<int>());

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        if (Visible && Count > 0) QueueRedraw();
    }

    /// <summary>Where the arrows start: the centre of the view, as this control sees it. False while there is nothing to draw them for.</summary>
    public bool Middle(out Vector2 at)
    {
        at = Vector2.Zero;
        if (View?.Invoke() is not { } view || view.Camera.IsPositionBehind(view.Centre)) return false;
        at = view.Camera.UnprojectPosition(view.Centre) - GlobalPosition;
        return true;
    }

    /// <summary>Where an arrow ends on this control just now, and how far toward the viewer it points (-1 to 1).</summary>
    public (Vector2 At, float Depth) TipOf(int mark)
    {
        if (!Middle(out Vector2 middle) || View?.Invoke() is not { } view) return (Vector2.Zero, 0f);
        Vector3 seen = view.Camera.GlobalBasis.Inverse() * _directions[mark];
        return (middle + new Vector2(seen.X, -seen.Y) * Reach, seen.Z);
    }

    public override void _Draw()
    {
        if (Count == 0 || !Middle(out Vector2 middle)) return;
        Font font = GetThemeDefaultFont();
        const int fontSize = 14;
        Color under = OnLight ? new Color(1f, 1f, 1f, 0.85f) : new Color(0.03f, 0.04f, 0.06f, 0.85f);
        Color words = OnLight ? new Color(0.06f, 0.07f, 0.09f) : new Color(0.96f, 0.97f, 0.98f);

        // Far arrows first, so that near ones are drawn over them.
        foreach (int mark in Enumerable.Range(0, Count).OrderBy(i => TipOf(i).Depth))
        {
            (Vector2 tip, float depth) = TipOf(mark);
            Color colour = ViewGizmo.AxisColours[Mathf.Clamp(_lines[mark], 0, 2)];
            Vector2 along = tip - middle;
            float length = along.Length();
            Vector2 nameAt;
            if (length < EndOn)
            {
                // Pointing at the viewer: a ring with a dot. Pointing away: a ring with a cross.
                Vector2 at = middle + along;
                DrawArc(at, 8f, 0f, Mathf.Tau, 28, under, 5f, true);
                DrawArc(at, 8f, 0f, Mathf.Tau, 28, colour, 2f, true);
                if (depth > 0f) DrawCircle(at, 3f, colour);
                else
                {
                    DrawLine(at + new Vector2(-5f, -5f), at + new Vector2(5f, 5f), colour, 2f, true);
                    DrawLine(at + new Vector2(-5f, 5f), at + new Vector2(5f, -5f), colour, 2f, true);
                }
                nameAt = at + new Vector2(0f, -22f);
            }
            else
            {
                Vector2 way = along / length, across = new(-way.Y, way.X);
                Vector2 neck = tip - way * 11f;
                DrawLine(middle, neck, under, 5f, true);
                DrawLine(middle, neck, colour, 2.5f, true);
                Vector2[] head = { tip, neck + across * 6f, neck - across * 6f };
                DrawColoredPolygon(new[] { tip + way * 2.5f, neck - way * 2f + across * 8.5f, neck - way * 2f - across * 8.5f }, under);
                DrawColoredPolygon(head, colour);
                nameAt = tip;
                // The name stands clear of the arrow's end, on the side the arrow points to.
                Vector2 size = font.GetStringSize(_names[mark], HorizontalAlignment.Left, -1, fontSize);
                nameAt += way * (9f + 0.5f * (Mathf.Abs(way.X) * size.X + Mathf.Abs(way.Y) * size.Y));
            }
            Vector2 textSize = font.GetStringSize(_names[mark], HorizontalAlignment.Left, -1, fontSize);
            Vector2 from = nameAt + new Vector2(-textSize.X * 0.5f, textSize.Y * 0.3f);
            DrawStringOutline(font, from, _names[mark], HorizontalAlignment.Left, -1, fontSize, 4, under);
            DrawString(font, from, _names[mark], HorizontalAlignment.Left, -1, fontSize, words);
        }
        DrawCircle(middle, 3.5f, under);
        DrawCircle(middle, 2f, words);
    }
}
