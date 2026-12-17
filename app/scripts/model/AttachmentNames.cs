// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones.Model;

/// <summary>
/// The attachments' names beside the bone (board S7-attach): each name in
/// a small dark box at the side of the bone its area is on, joined to the
/// area by a thin line in its role's colour; "Supraspinatus · insertion".
/// Names of areas facing away are not shown; on each side the names keep
/// apart, top to bottom. Shown only, never chosen or dragged. Facts' Names
/// ✓ takes them off the view and back (10d-2).
/// </summary>
public partial class AttachmentNames : Control
{
    public const int FontSize = 13;
    private const float Gap = 18f, Spacing = 4f;

    /// <summary>One name: where its area is (in the world), which way the area faces, the words and its role's colours.</summary>
    public sealed class Entry
    {
        public Vector3 Anchor { get; init; }
        public Vector3 Normal { get; init; }
        public string Name { get; init; } = "";
        public string RoleWord { get; init; } = "";
        public Color Line { get; init; }
        public Color Words { get; init; }
        // Placed each frame.
        public bool OnScreen { get; set; }
        public bool Left { get; set; }
        public Vector2 AnchorOnScreen { get; set; }
        public Rect2 Box { get; set; }
    }

    private List<Entry> _entries = new();
    /// <summary>The names as last placed (for the self-test).</summary>
    public IReadOnlyList<Entry> Entries => _entries;
    /// <summary>The bone's box in the world, for which side of it a name goes.</summary>
    public Func<Aabb?>? Bone { get; set; }
    /// <summary>The view's open middle in the window, where the names stay.</summary>
    public Func<Rect2>? Room { get; set; }
    /// <summary>Facts' Names ✓: the names are drawn beside the bone; off, they are still placed (which face the view) but not drawn.</summary>
    public bool ShowNames { get; set; } = true;

    /// <summary>Whether a spot of the surface, facing the way given, faces the camera (and is in front of it).</summary>
    public static bool Faces(Camera3D camera, Vector3 anchor, Vector3 normal)
    {
        Vector3 toEye = camera.Projection == Camera3D.ProjectionType.Orthogonal ? camera.GlobalBasis.Z : camera.GlobalPosition - anchor;
        return !camera.IsPositionBehind(anchor) && normal.Dot(toEye) > 0f;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    public void Set(IEnumerable<Entry> entries)
    {
        _entries = entries.ToList();
        Place();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_entries.Count == 0) return;
        Place();
        QueueRedraw();
    }

    private void Place()
    {
        Camera3D? camera = GetViewport()?.GetCamera3D();
        if (camera == null || !Visible) return;
        Font font = GetThemeDefaultFont();
        Rect2 room = Room?.Invoke() ?? GetViewportRect();
        // The bone's extent on the screen: its box's corners seen by the camera.
        Rect2? bone = null;
        if (Bone?.Invoke() is { } box)
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = box.GetEndpoint(i);
                if (camera.IsPositionBehind(corner)) continue;
                Vector2 seen = camera.UnprojectPosition(corner);
                bone = bone is { } so ? so.Expand(seen) : new Rect2(seen, Vector2.Zero);
            }
        Rect2 boneRect = bone ?? room;
        foreach (Entry entry in _entries)
        {
            entry.OnScreen = Faces(camera, entry.Anchor, entry.Normal);
            if (!entry.OnScreen) continue;
            entry.AnchorOnScreen = camera.UnprojectPosition(entry.Anchor);
            entry.OnScreen = room.Grow(40f).HasPoint(entry.AnchorOnScreen);
            entry.Left = entry.AnchorOnScreen.X < boneRect.GetCenter().X;
        }
        float height = font.GetHeight(FontSize) + 6f;
        foreach (bool left in new[] { true, false })
        {
            List<Entry> side = _entries.Where(e => e.OnScreen && e.Left == left).OrderBy(e => e.AnchorOnScreen.Y).ToList();
            float next = room.Position.Y + 4f;
            List<float> tops = new();
            foreach (Entry entry in side)
            {
                float top = Mathf.Max(entry.AnchorOnScreen.Y - height * 0.5f, next);
                tops.Add(top);
                next = top + height + Spacing;
            }
            // Pushed past the foot of the view: the column comes up from the foot, as far as the top allows.
            for (int i = tops.Count - 1; i >= 0; i--)
            {
                float limit = i == tops.Count - 1 ? room.End.Y - 4f - height : tops[i + 1] - height - Spacing;
                tops[i] = Mathf.Max(room.Position.Y + 4f, Mathf.Min(tops[i], limit));
            }
            for (int i = 0; i < side.Count; i++)
            {
                Entry entry = side[i];
                float width = font.GetStringSize(entry.Name + " · " + entry.RoleWord, HorizontalAlignment.Left, -1, FontSize).X + 14f;
                float x = left ? boneRect.Position.X - Gap - width : boneRect.End.X + Gap;
                x = Mathf.Clamp(x, room.Position.X + 4f, Mathf.Max(room.Position.X + 4f, room.End.X - width - 4f));
                entry.Box = new Rect2(x, tops[i], width, height);
            }
        }
    }

    public override void _Draw()
    {
        if (!ShowNames) return;
        Font font = GetThemeDefaultFont();
        float ascent = font.GetAscent(FontSize);
        foreach (Entry entry in _entries.Where(e => e.OnScreen))
        {
            Vector2 from = entry.AnchorOnScreen;
            Vector2 to = new(entry.Left ? entry.Box.End.X : entry.Box.Position.X, entry.Box.GetCenter().Y);
            DrawLine(from, to, new Color(0.03f, 0.04f, 0.05f, 0.7f), 3f, true);
            DrawLine(from, to, entry.Line, 1.2f, true);
            DrawCircle(from, 3f, new Color(0.03f, 0.04f, 0.05f, 0.85f));
            DrawCircle(from, 2f, entry.Line);
        }
        foreach (Entry entry in _entries.Where(e => e.OnScreen))
        {
            DrawRect(entry.Box, new Color(0.05f, 0.06f, 0.075f, 0.86f));
            Vector2 baseline = entry.Box.Position + new Vector2(7f, 3f + ascent);
            string name = entry.Name + " ";
            DrawString(font, baseline, name, HorizontalAlignment.Left, -1, FontSize, new Color("#F2F0EA"));
            float after = font.GetStringSize(name, HorizontalAlignment.Left, -1, FontSize).X;
            DrawString(font, baseline + new Vector2(after, 0f), "· " + entry.RoleWord, HorizontalAlignment.Left, -1, FontSize, entry.Words);
        }
    }
}
