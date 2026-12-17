// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using Godot;

namespace Bones.View;

/// <summary>
/// An exam paper's aid at a station (S5): a numbered pin stuck in the bone,
/// its needle out to a paper flag with the station's number; or a numbered
/// thread tied round an area, its tag at the upper right. Drawn on the view,
/// never on the scan, and takes no clicks. Faint while the spot faces away.
/// </summary>
public partial class PaperAid : Control
{
    public enum Looks { None, Pin, Thread }

    public Looks Look { get; set; }
    public int Number { get; set; }
    /// <summary>Where the pin goes into the bone, on the screen; the middle of a thread's ring.</summary>
    public Vector2 At { get; set; }
    /// <summary>The needle's way on the screen, from the bone out to the flag (a unit vector).</summary>
    public Vector2 Way { get; set; } = new Vector2(34f, -30f).Normalized();
    /// <summary>The spot faces the viewer; otherwise the aid is drawn faint, and a pin's point is not drawn.</summary>
    public bool Facing { get; set; } = true;
    /// <summary>A thread's ring, on the screen.</summary>
    public Vector2[] Ring { get; set; } = System.Array.Empty<Vector2>();
    /// <summary>How large it is drawn: 1 as the S5 boards draw it at their size.</summary>
    public float Size1 { get; set; } = 1.35f;

    public static readonly Color Ink = new("#F2F0EA"), Point = new("#E8953A"), Edge = new("#101215");

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Where the flag (or the tag) is, on the screen: for a picture of the station to be cut round it.</summary>
    public Rect2 FlagRect { get; private set; }

    public override void _Draw()
    {
        if (Look == Looks.None) return;
        float k = Size1;
        Vector2 origin = GetGlobalRect().Position;
        Color ink = Facing ? Ink : new Color(Ink, 0.45f), edge = Facing ? Edge : new Color(Edge, 0.45f);
        float w = (Number >= 10 ? 27f : 20f) * k, h = 18f * k;
        Vector2 at = At - origin;
        if (Look == Looks.Pin)
        {
            Vector2 way = Way.LengthSquared() > 1e-6f ? Way.Normalized() : new Vector2(34f, -30f).Normalized();
            Vector2 flag = at + way * 45f * k;
            DrawLine(at, flag, edge, 3.4f * k, antialiased: true);
            DrawLine(at, flag, ink, 1.6f * k, antialiased: true);
            if (Facing)
            {
                DrawCircle(at, 4.5f * k, Edge);
                DrawCircle(at, 3.4f * k, Point);
            }
            float left = way.X >= 0f ? flag.X : flag.X - w, top = way.Y < 0f ? flag.Y - h : flag.Y;
            Tag(new Rect2(left, top, w, h), ink, edge, k);
            return;
        }
        if (Ring.Length < 3) return;
        Vector2[] ring = new Vector2[Ring.Length + 1];
        for (int i = 0; i < Ring.Length; i++) ring[i] = Ring[i] - origin;
        ring[^1] = ring[0];
        DrawPolyline(ring, edge, 4.2f * k, antialiased: true);
        // The thread itself: dashes, as a twisted thread looks, laid along the ring by distance.
        float on = 7f * k, off = 3.5f * k;
        float[] along = new float[ring.Length];
        for (int i = 1; i < ring.Length; i++) along[i] = along[i - 1] + ring[i - 1].DistanceTo(ring[i]);
        float total = along[^1];
        Vector2 PointAt(float distance)
        {
            int i = 1;
            while (i < along.Length - 1 && along[i] < distance) i++;
            float piece = along[i] - along[i - 1];
            return piece <= 1e-6f ? ring[i] : ring[i - 1].Lerp(ring[i], Mathf.Clamp((distance - along[i - 1]) / piece, 0f, 1f));
        }
        // At most a few thousand dashes, however close the view is.
        float period = Mathf.Max(on + off, total / 4000f);
        if (total > 1f && float.IsFinite(total))
            for (float start = 0f; start < total; start += period)
            {
                float stop = Mathf.Min(start + on, total);
                List<Vector2> dash = new() { PointAt(start) };
                for (int i = 1; i < ring.Length; i++)
                    if (along[i] > start && along[i] < stop) dash.Add(ring[i]);
                dash.Add(PointAt(stop));
                DrawPolyline(dash.ToArray(), ink, 2f * k, antialiased: true);
            }
        // The tag, tied on at the upper right of the ring.
        Vector2 middle = Vector2.Zero;
        for (int i = 0; i < Ring.Length; i++) middle += ring[i];
        middle /= Ring.Length;
        Vector2 tie = ring[0];
        float best = float.MinValue;
        for (int i = 0; i < Ring.Length; i++)
        {
            float upRight = (ring[i] - middle).Dot(new Vector2(0.71f, -0.71f));
            if (upRight > best) (best, tie) = (upRight, ring[i]);
        }
        Vector2 end = tie + new Vector2(16f, -16f) * k;
        DrawLine(tie, end, ink, 1.6f * k, antialiased: true);
        Tag(new Rect2(end.X, end.Y - h, w, h), ink, edge, k);
    }

    /// <summary>The paper flag: white, edged dark, with the number in the middle.</summary>
    private void Tag(Rect2 place, Color ink, Color edge, float k)
    {
        FlagRect = new Rect2(place.Position + GetGlobalRect().Position, place.Size);
        StyleBoxFlat box = new() { BgColor = ink, BorderColor = edge, AntiAliasing = true };
        box.SetBorderWidthAll(Mathf.Max(1, Mathf.RoundToInt(1.1f * k)));
        box.SetCornerRadiusAll(Mathf.RoundToInt(3f * k));
        DrawStyleBox(box, place);
        Font font = Bones.Ui.Look.Strong;
        int size = Mathf.RoundToInt(12.5f * k);
        string number = Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float ascent = font.GetAscent(size), descent = font.GetDescent(size);
        Vector2 baseLine = new(place.Position.X, place.Position.Y + (place.Size.Y + ascent - descent) / 2f);
        DrawString(font, baseLine, number, HorizontalAlignment.Center, place.Size.X, size, edge);
    }
}
