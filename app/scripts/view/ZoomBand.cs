// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.View;

/// <summary>
/// The box being dragged on the model view to say what to see closer. It
/// is drawn only while the drag lasts and takes no part in clicks.
/// </summary>
public partial class ZoomBand : Control
{
    /// <summary>The box as dragged so far, in this control's coordinates; null for none.</summary>
    public Rect2? Box
    {
        get => _box;
        set
        {
            _box = value;
            Visible = value != null;
            QueueRedraw();
        }
    }
    private Rect2? _box;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public override void _Draw()
    {
        if (_box is not { } box) return;
        DrawRect(box, new Color(0.55f, 0.75f, 1f, 0.12f));
        // Dark under light, so the edge shows on bone and on any background.
        DrawRect(box.Grow(1.5f), new Color(0.03f, 0.04f, 0.06f, 0.8f), filled: false, width: 1.5f);
        DrawRect(box, new Color(0.82f, 0.9f, 1f, 0.95f), filled: false, width: 1.5f);
    }
}
