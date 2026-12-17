// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.View;

/// <summary>
/// The handle of a section plane, drawn on the model view while a section
/// is on: the plane's edge as a frame, and an arrow at its middle pointing
/// out of the cut face. Dragging the arrow moves the plane along its own
/// direction; dragging an edge of the frame tilts the plane about its
/// middle; a right-click on either opens the section's menu. For a slab a
/// second frame is drawn at its far face, joined to the first at the
/// corners; dragging it changes the slab's thickness. For a box the frame is
/// the box's cut face: dragging one of its edges moves that side of the box
/// (a box is not tilted by its edges). It is drawn on the view, never on the
/// scan, and takes clicks only on the arrow and the frames: everywhere else
/// the view behaves as it always does.
/// </summary>
public partial class SectionHandle : Control
{
    /// <summary>The camera of the model view, or null while no scan is on show.</summary>
    public Func<Camera3D?>? Camera { get; set; }

    /// <summary>True when the background behind the model is light.</summary>
    public bool OnLight { get; set; }

    /// <summary>False while something else is using clicks on the view (a feature being placed, paint, a box): the handle is then only drawn.</summary>
    public bool Interactive { get; set; } = true;

    /// <summary>The middle of the frame, in the world.</summary>
    public Vector3 Centre { get; private set; }
    /// <summary>The way the cut face looks, in the world: out of the part kept.</summary>
    public Vector3 Face { get; private set; } = Vector3.Back;
    /// <summary>Half the length of the frame's sides, in the world: along U (<see cref="Half"/>) and along V.</summary>
    public float Half { get; private set; } = 1f;
    public float HalfV { get; private set; } = 1f;
    /// <summary>How thick the slab is, in the world: the far frame lies this far behind the first. Nothing for a plane alone.</summary>
    public float Depth { get; private set; }
    /// <summary>True while the frame is a box's cut face: its edges move the box's sides.</summary>
    public bool IsBox { get; private set; }
    /// <summary>The two directions of the frame's sides, in the world.</summary>
    public Vector3 U { get; private set; } = Vector3.Right;
    public Vector3 V { get; private set; } = Vector3.Up;

    /// <summary>The arrow was dragged: move the plane this far, in the world, the way its face looks.</summary>
    public event Action<float>? Moved;
    /// <summary>An edge was dragged: the plane should now face this way (in the world), turned about its middle.</summary>
    public event Action<Vector3>? Tilted;
    public event Action? DragEnded;
    /// <summary>The far frame was dragged: the slab should now be this thick, in the world.</summary>
    public event Action<float>? DepthDragged;
    /// <summary>An edge of a box was dragged (1 to 4: +U, -U, +V, -V): move that side of the box out by this far, in the world.</summary>
    public event Action<int, float>? SideDragged;
    /// <summary>A right-click on the arrow or the frame, with its place on the screen.</summary>
    public event Action<Vector2>? MenuWanted;

    /// <summary>How long the arrow is drawn, in pixels.</summary>
    public const float Reach = 58f;
    private const float GrabArrow = 13f, GrabEdge = 8f, EndOn = 14f;

    /// <summary>What a press took hold of: nothing, the arrow, one of the frame's four edges (1 to 4: +U, -U, +V, -V), or the far frame (5).</summary>
    private int _held;
    private Vector2 _lastAt;
    private int _over;

    /// <summary>True while the arrow or an edge is being dragged.</summary>
    public bool IsDragging => _held != 0;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = Bones.Ui.Tips.Text("The slice: drag the arrow to move it, drag an edge of the frame to tilt it, right-click for more");
    }

    /// <summary>
    /// Put the handle where the plane is. With <paramref name="keepItsTurn"/>
    /// the frame keeps the way it is turned about the plane's direction, so
    /// that it does not spin while the plane is dragged or tilted.
    /// </summary>
    public void Place(Vector3 centre, Vector3 face, float half, bool keepItsTurn, float depth = 0f)
    {
        Centre = centre;
        Face = face.Normalized();
        Half = HalfV = Mathf.Max(half, 1e-6f);
        Depth = Mathf.Max(depth, 0f);
        IsBox = false;
        Vector3 u = U - Face * U.Dot(Face);
        if (!keepItsTurn || u.Length() < 0.2f)
        {
            Vector3 other = Mathf.Abs(Face.X) < 0.9f ? Vector3.Right : Vector3.Up;
            u = Face.Cross(other);
        }
        U = u.Normalized();
        V = Face.Cross(U).Normalized();
        QueueRedraw();
    }

    /// <summary>Put the handle on a box's cut face: its middle, the way it looks, its two directions and half its sides, and the box's depth behind it, all in the world.</summary>
    public void PlaceBox(Vector3 centre, Vector3 face, Vector3 u, Vector3 v, float halfU, float halfV, float depth)
    {
        Centre = centre;
        Face = face.Normalized();
        U = u.Normalized();
        V = v.Normalized();
        Half = Mathf.Max(halfU, 1e-6f);
        HalfV = Mathf.Max(halfV, 1e-6f);
        Depth = Mathf.Max(depth, 0f);
        IsBox = true;
        QueueRedraw();
    }

    public override string _GetTooltip(Vector2 atPosition) => PartAt(atPosition) switch
    {
        -1 => "The slice's arrow: drag it to move the slice along its direction. Right-click for the slice's menu",
        5 => "The slice's far end: drag it to move it nearer the cut face or further from it. Right-click for the slice's menu",
        > 0 when IsBox => "A side of the box: drag it to move that side in or out. Right-click for the slice's menu",
        > 0 => "An edge of the slice: drag it to tilt the plane about its middle. Right-click for the slice's menu",
        _ => TooltipText,
    };

    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    private bool OnScreen(Vector3 world, out Vector2 at)
    {
        at = Vector2.Zero;
        if (Camera?.Invoke() is not { } camera || camera.IsPositionBehind(world)) return false;
        at = camera.UnprojectPosition(world) - GlobalPosition;
        return true;
    }

    /// <summary>The four corners of the frame on this control, in order round it. False when any is behind the viewer.</summary>
    public bool Corners(out Vector2[] corners) => CornersAt(Centre, out corners);

    /// <summary>The four corners of the far frame (a slab's or a box's far face). False without a thickness, or when any is behind the viewer.</summary>
    public bool FarCorners(out Vector2[] corners)
    {
        if (Depth <= 0f)
        {
            corners = new Vector2[4];
            return false;
        }
        return CornersAt(Centre - Face * Depth, out corners);
    }

    private bool CornersAt(Vector3 middle, out Vector2[] corners)
    {
        corners = new Vector2[4];
        Vector3 u = U * Half, v = V * HalfV;
        Vector3[] world = { middle + u + v, middle + v - u, middle - u - v, middle + u - v };
        for (int i = 0; i < 4; i++)
            if (!OnScreen(world[i], out corners[i])) return false;
        return true;
    }

    /// <summary>Where the arrow starts and ends on this control. False while the plane's middle is not in view.</summary>
    public bool Arrow(out Vector2 from, out Vector2 to, out bool endOn)
    {
        to = Vector2.Zero;
        endOn = false;
        if (!OnScreen(Centre, out from) || Camera?.Invoke() is not { } camera) return false;
        Vector3 seen = camera.GlobalBasis.Inverse() * Face;
        Vector2 across = new(seen.X, -seen.Y);
        endOn = across.Length() * Reach < EndOn;
        to = from + across * Reach;
        return true;
    }

    /// <summary>The middle of an edge of the frame (1 to 4), in the world, and the direction from the plane's middle out to it.</summary>
    private (Vector3 Middle, Vector3 Out) Edge(int edge)
    {
        Vector3 way = edge switch { 1 => U, 2 => -U, 3 => V, _ => -V };
        return (Centre + way * (edge <= 2 ? Half : HalfV), way);
    }

    /// <summary>What lies under a spot of this control: 0 nothing, -1 the arrow, 1 to 4 an edge of the frame, 5 the far frame.</summary>
    public int PartAt(Vector2 at)
    {
        if (Arrow(out Vector2 from, out Vector2 to, out bool endOn))
        {
            if (endOn ? at.DistanceTo(from) < GrabArrow + 4f : DistanceToSegment(at, from, to) < GrabArrow) return -1;
        }
        if (Corners(out Vector2[] corners))
        {
            // Edges in the order +U, +V, -U, -V round the frame; their numbers are 1, 3, 2, 4.
            int[] names = { 3, 2, 4, 1 };
            for (int i = 0; i < 4; i++)
                if (DistanceToSegment(at, corners[i], corners[(i + 1) % 4]) < GrabEdge) return names[i];
        }
        if (FarCorners(out Vector2[] far))
        {
            for (int i = 0; i < 4; i++)
                if (DistanceToSegment(at, far[i], far[(i + 1) % 4]) < GrabEdge) return 5;
        }
        return 0;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.LengthSquared() < 1e-9f ? 0f : Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return p.DistanceTo(a + ab * t);
    }

    public override bool _HasPoint(Vector2 point) => Visible && (IsDragging || (Interactive && PartAt(point) != 0));

    /// <summary>How far, in the world along the plane's direction, a movement of the pointer carries a point of the plane. Nothing when that direction lies along the line of sight.</summary>
    private float AlongFace(Vector3 anchor, Vector2 moved) => Along(anchor, Face, moved);

    /// <summary>How far, in the world along a direction, a movement of the pointer carries a point. Nothing when that direction lies along the line of sight.</summary>
    private float Along(Vector3 anchor, Vector3 direction, Vector2 moved)
    {
        if (Camera?.Invoke() is not { } camera) return 0f;
        float step = Mathf.Max(Half, HalfV) * 0.25f;
        if (camera.IsPositionBehind(anchor) || camera.IsPositionBehind(anchor + direction * step)) return 0f;
        Vector2 seen = camera.UnprojectPosition(anchor + direction * step) - camera.UnprojectPosition(anchor);
        if (seen.Length() < 4f) return 0f;
        return moved.Dot(seen) / seen.LengthSquared() * step;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton button)
        {
            if (button.ButtonIndex == MouseButton.Left && button.Pressed && Interactive)
            {
                _held = PartAt(button.Position);
                _lastAt = button.Position;
                if (_held != 0) AcceptEvent();
            }
            else if (button.ButtonIndex == MouseButton.Left && !button.Pressed && _held != 0)
            {
                _held = 0;
                AcceptEvent();
                DragEnded?.Invoke();
            }
            else if (button.ButtonIndex == MouseButton.Right && button.Pressed && Interactive && PartAt(button.Position) != 0)
            {
                AcceptEvent();
                MenuWanted?.Invoke(DisplayServer.MouseGetPosition());
            }
        }
        else if (e is InputEventMouseMotion motion)
        {
            if (_held != 0)
            {
                Drag(motion.Position - _lastAt);
                _lastAt = motion.Position;
                AcceptEvent();
            }
            else
            {
                int over = PartAt(motion.Position);
                if (over != _over)
                {
                    _over = over;
                    MouseDefaultCursorShape = over == -1 ? CursorShape.Drag : over == 5 || (IsBox && over > 0) ? CursorShape.Hsize : over != 0 ? CursorShape.Move : CursorShape.Arrow;
                }
            }
        }
    }

    /// <summary>Carry out a movement of the pointer while the arrow, an edge or the far frame is held.</summary>
    public void Drag(Vector2 moved)
    {
        if (_held == -1)
        {
            float by = AlongFace(Centre, moved);
            if (by != 0f) Moved?.Invoke(by);
        }
        else if (_held == 5)
        {
            // The far face follows the pointer: toward the cut face is thinner.
            float by = AlongFace(Centre - Face * Depth, moved);
            if (by == 0f) return;
            Depth = Mathf.Max(Depth - by, 1e-6f);
            DepthDragged?.Invoke(Depth);
        }
        else if (_held > 0 && IsBox)
        {
            (Vector3 middle, Vector3 way) = Edge(_held);
            float by = Along(middle, way, moved);
            if (by != 0f) SideDragged?.Invoke(_held, by);
        }
        else if (_held > 0)
        {
            (Vector3 middle, Vector3 way) = Edge(_held);
            float by = AlongFace(middle, moved);
            if (by == 0f) return;
            float angle = Mathf.Clamp(by / Half, -0.5f, 0.5f);
            Vector3 newWay = (way * Mathf.Cos(angle) + Face * Mathf.Sin(angle)).Normalized();
            Vector3 newFace = (Face * Mathf.Cos(angle) - way * Mathf.Sin(angle)).Normalized();
            // The frame turns with the plane, so the edge held stays under the pointer.
            switch (_held)
            {
                case 1: U = newWay; break;
                case 2: U = -newWay; break;
                case 3: V = newWay; break;
                default: V = -newWay; break;
            }
            Face = newFace;
            Tilted?.Invoke(newFace);
        }
    }

    /// <summary>Take hold of a part as a press would, for tests: -1 the arrow, 1 to 4 an edge, 5 the far frame, 0 lets go.</summary>
    public void Hold(int part)
    {
        bool was = _held != 0;
        _held = part;
        if (was && part == 0) DragEnded?.Invoke();
    }

    public override void _Draw()
    {
        if (Camera?.Invoke() == null) return;
        Color under = OnLight ? new Color(1f, 1f, 1f, 0.8f) : new Color(0.03f, 0.04f, 0.06f, 0.8f);
        Color ink = OnLight ? new Color(0.02f, 0.36f, 0.48f) : new Color(0.45f, 0.9f, 1f);
        Color faint = new(ink.R, ink.G, ink.B, 0.6f);

        if (FarCorners(out Vector2[] far))
        {
            bool farHot = Interactive && (_held == 5 || (_held == 0 && _over == 5));
            Corners(out Vector2[] near);
            for (int i = 0; i < 4; i++)
            {
                DrawLine(far[i], far[(i + 1) % 4], farHot ? ink : faint, farHot ? 2.5f : 1.2f, true);
                // Joined to the cut face at the corners, so that the two read as one slab.
                DrawDashedLine(near[i], far[i], faint, 1f, 5f, true, true);
                Vector2 middle = (far[i] + far[(i + 1) % 4]) * 0.5f;
                DrawRect(new Rect2(middle - new Vector2(3f, 3f), new Vector2(6f, 6f)), under);
                DrawRect(new Rect2(middle - new Vector2(2f, 2f), new Vector2(4f, 4f)), farHot ? ink : faint);
            }
        }

        if (Corners(out Vector2[] corners))
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4];
                bool hot = Interactive && (_held > 0 ? PartAtIndex(i) == _held : PartAtIndex(i) == _over);
                DrawLine(a, b, hot ? ink : faint, hot ? 2.5f : 1.5f, true);
                // A small grip at the middle of each edge says it can be taken hold of.
                Vector2 middle = (a + b) * 0.5f;
                DrawRect(new Rect2(middle - new Vector2(3.5f, 3.5f), new Vector2(7f, 7f)), under);
                DrawRect(new Rect2(middle - new Vector2(2.5f, 2.5f), new Vector2(5f, 5f)), hot ? ink : faint);
            }
        }

        if (!Arrow(out Vector2 from, out Vector2 to, out bool endOn)) return;
        bool arrowHot = Interactive && (_held == -1 || (_held == 0 && _over == -1));
        float width = arrowHot ? 4f : 3f;
        if (endOn)
        {
            DrawArc(from, 9f, 0f, Mathf.Tau, 28, under, 6f, true);
            DrawArc(from, 9f, 0f, Mathf.Tau, 28, ink, 2.5f, true);
            DrawCircle(from, 3.5f, ink);
            return;
        }
        Vector2 way = (to - from).Normalized(), across = new(-way.Y, way.X);
        Vector2 neck = to - way * 13f;
        DrawLine(from, neck, under, width + 3f, true);
        DrawLine(from, neck, ink, width, true);
        DrawColoredPolygon(new[] { to + way * 3f, neck - way * 2f + across * 10f, neck - way * 2f - across * 10f }, under);
        DrawColoredPolygon(new[] { to, neck + across * 7.5f, neck - across * 7.5f }, ink);
        DrawCircle(from, 5f, under);
        DrawCircle(from, 3.5f, ink);
    }

    private static int PartAtIndex(int cornerIndex) => cornerIndex switch { 0 => 3, 1 => 2, 2 => 4, _ => 1 };
}
