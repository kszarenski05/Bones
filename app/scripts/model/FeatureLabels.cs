// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones.Model;

/// <summary>
/// The names of a model's features, drawn over the 3D view: each hovers at
/// a place fixed to the model, joined to its feature by a callout line, and
/// can be dragged somewhere else. Because the place is kept in the model's
/// own coordinates, a name stays put relative to the model as it turns.
/// </summary>
public partial class FeatureLabels : Control
{
    public sealed class Entry
    {
        public string Id = "";
        public string Text = "";
        public string Tip = "";
        public Color Colour = Colors.White;
        /// <summary>The spot on the model the callout line points at, in the model's coordinates.</summary>
        public Vector3 Anchor;
        /// <summary>Where the name hovers, in the model's coordinates.</summary>
        public Vector3 At;
        /// <summary>Spots with their surface directions: the name shows while any of them faces the viewer. Empty: always shown.</summary>
        public List<(Vector3 Point, Vector3 Normal)> Facing = new();
        public bool Selected;
        /// <summary>A small figure beside a measured step: no callout line, cannot be moved.</summary>
        public bool Minor;
        public Rect2 Box;
        public Vector2 AnchorOnScreen;
        public bool OnScreen;

        /// <summary>A copy of what it says and where it hovers, for another view to place for its own eye.</summary>
        public Entry Copy() => new()
        {
            Id = Id, Text = Text, Tip = Tip, Colour = Colour, Anchor = Anchor, At = At,
            Facing = new List<(Vector3 Point, Vector3 Normal)>(Facing), Selected = Selected, Minor = Minor,
        };
    }

    /// <summary>A name was pressed without being moved.</summary>
    public event Action<string>? Chosen;
    /// <summary>A name was dragged; the second value is its new place in the model's coordinates.</summary>
    public event Action<string, Vector3>? Moved;
    /// <summary>A name was right-clicked; the second value is where, in window coordinates.</summary>
    public event Action<string, Vector2>? MenuWanted;
    public event Action<string>? EditWanted;

    private const int FontSize = 15, MinorFontSize = 13;
    private List<Entry> _entries = new();
    private Node3D? _space;
    private string _dragId = "";
    private Vector2 _grab, _pressedAt;
    private float _depth;
    private bool _dragged;

    public IReadOnlyList<Entry> Entries => _entries;
    public bool IsDragging => _dragId.Length > 0;
    /// <summary>
    /// Names shown only: they take no clicks, so that a click or drag on one
    /// goes to the view under it (another scan's, in a view panel: VP-3).
    /// </summary>
    public bool Fixed { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // Only the names themselves take the pointer (see _HasPoint); the rest of the view stays free for turning the model.
        MouseFilter = MouseFilterEnum.Pass;
    }

    /// <summary>Replace the names on show. <paramref name="space"/> is the node whose coordinates the places are in.</summary>
    public void SetEntries(List<Entry> entries, Node3D space)
    {
        // A name being dragged keeps the place under the pointer while everything is redrawn.
        if (_dragId.Length > 0 && _entries.FirstOrDefault(e => e.Id == _dragId && !e.Minor) is { } held
            && entries.FirstOrDefault(e => e.Id == _dragId && !e.Minor) is { } replacement)
            replacement.At = held.At;
        _entries = entries;
        _space = space;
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
        if (camera == null || _space == null || !IsInstanceValid(_space)) return;
        Transform3D toWorld = _space.GlobalTransform;
        Font font = GetThemeDefaultFont();
        foreach (Entry entry in _entries)
        {
            Vector3 at = toWorld * entry.At, anchor = toWorld * entry.Anchor;
            entry.OnScreen = !camera.IsPositionBehind(at) && !camera.IsPositionBehind(anchor)
                && (entry.Facing.Count == 0 || entry.Facing.Any(f => (toWorld.Basis * f.Normal).Dot(camera.Projection == Camera3D.ProjectionType.Orthogonal ? camera.GlobalBasis.Z : camera.GlobalPosition - toWorld * f.Point) > 0f));
            if (!entry.OnScreen) continue;
            Vector2 centre = camera.UnprojectPosition(at);
            Vector2 size = font.GetStringSize(entry.Text, HorizontalAlignment.Left, -1, entry.Minor ? MinorFontSize : FontSize);
            Vector2 pad = entry.Minor ? new Vector2(3f, 1f) : new Vector2(9f, 5f);
            entry.Box = new Rect2(centre - size * 0.5f - pad, size + pad * 2f);
            entry.AnchorOnScreen = camera.UnprojectPosition(anchor);
        }
    }

    public override void _Draw()
    {
        Font font = GetThemeDefaultFont();
        foreach (Entry entry in _entries.Where(e => e.OnScreen && !e.Minor))
        {
            // The callout line runs from the feature to the nearest edge of the name.
            Vector2 from = entry.AnchorOnScreen;
            Vector2 to = new(Mathf.Clamp(from.X, entry.Box.Position.X, entry.Box.End.X), Mathf.Clamp(from.Y, entry.Box.Position.Y, entry.Box.End.Y));
            if (!entry.Box.HasPoint(from))
            {
                DrawLine(from, to, new Color(0.03f, 0.04f, 0.05f, 0.75f), 4f, true);
                DrawLine(from, to, entry.Colour, 1.6f, true);
            }
            DrawCircle(from, 4.5f, new Color(0.03f, 0.04f, 0.05f, 0.85f));
            DrawCircle(from, 3f, entry.Colour);
        }
        // The small figures first, so that a name is never covered by one.
        foreach (Entry entry in _entries.Where(e => e.OnScreen).OrderBy(e => e.Minor ? 0 : 1))
        {
            int size = entry.Minor ? MinorFontSize : FontSize;
            float ascent = font.GetAscent(size);
            Vector2 pad = entry.Minor ? new Vector2(3f, 1f) : new Vector2(9f, 5f);
            Vector2 baseline = entry.Box.Position + pad + new Vector2(0f, ascent);
            DrawRect(entry.Box, new Color(0.05f, 0.06f, 0.075f, entry.Minor ? 0.7f : 0.88f));
            if (!entry.Minor)
                DrawRect(entry.Box, entry.Colour, false, entry.Selected || entry.Id == _dragId ? 2.5f : 1.2f);
            DrawString(font, baseline, entry.Text, HorizontalAlignment.Left, -1, size, entry.Minor ? entry.Colour.Lightened(0.3f) : entry.Colour.Lightened(0.55f));
        }
    }

    /// <summary>The name under a spot in the window, or null.</summary>
    public Entry? EntryAt(Vector2 point) => _entries.LastOrDefault(e => !e.Minor && e.OnScreen && e.Box.Grow(3f).HasPoint(point));

    /// <summary>Where a feature's name is drawn, or null when it is not on show.</summary>
    public Rect2? BoxOf(string id) => _entries.FirstOrDefault(e => e.Id == id && !e.Minor && e.OnScreen)?.Box;

    public override bool _HasPoint(Vector2 point) => _dragId.Length > 0 || (!Fixed && EntryAt(point) != null);

    public override string _GetTooltip(Vector2 atPosition) => EntryAt(atPosition)?.Tip ?? "";

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button:
                if (button.DoubleClick && EntryAt(button.Position) is { } twice) EditWanted?.Invoke(twice.Id);
                else Press(button.Position);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } button:
                Release(button.Position);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } button:
                if (EntryAt(button.Position) is { } menu) MenuWanted?.Invoke(menu.Id, button.Position);
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _dragId.Length > 0:
                Drag(motion.Position);
                AcceptEvent();
                break;
        }
    }

    /// <summary>Take hold of the name under a spot. Returns false when there is none.</summary>
    public bool Press(Vector2 position)
    {
        Camera3D? camera = GetViewport()?.GetCamera3D();
        if (Fixed || EntryAt(position) is not { } entry || camera == null || _space == null) return false;
        _dragId = entry.Id;
        _pressedAt = position;
        _dragged = false;
        Vector3 world = _space.GlobalTransform * entry.At;
        // The name moves in the plane it is already in, square to the line of sight.
        _depth = -(camera.GlobalTransform.AffineInverse() * world).Z;
        _grab = camera.UnprojectPosition(world) - position;
        return true;
    }

    public void Drag(Vector2 position)
    {
        Camera3D? camera = GetViewport()?.GetCamera3D();
        if (_dragId.Length == 0 || camera == null || _space == null) return;
        if (position.DistanceTo(_pressedAt) > 4f) _dragged = true;
        if (!_dragged || _entries.FirstOrDefault(e => e.Id == _dragId && !e.Minor) is not { } entry) return;
        entry.At = _space.GlobalTransform.AffineInverse() * camera.ProjectPosition(position + _grab, _depth);
        Place();
        QueueRedraw();
    }

    public void Release(Vector2 position)
    {
        if (_dragId.Length == 0) return;
        string id = _dragId;
        Entry? entry = _entries.FirstOrDefault(e => e.Id == id && !e.Minor);
        _dragId = "";
        if (_dragged && entry != null) Moved?.Invoke(id, entry.At);
        else Chosen?.Invoke(id);
        QueueRedraw();
    }
}
