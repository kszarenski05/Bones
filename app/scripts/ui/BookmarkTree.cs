// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.Ui;

/// <summary>
/// The list in the bookmarks section: a tree whose rows can be dragged to
/// another place or into a folder, and whose rows can show a picture when
/// the pointer rests on them. What may be dragged and where it may be
/// dropped is decided by the section that owns it.
/// </summary>
public partial class BookmarkTree : Tree
{
    /// <summary>A drag began at a spot: what is being dragged (empty for nothing) and a few words to show beside the pointer.</summary>
    public Func<Vector2, (string Data, string Words)>? DragBegan { get; set; }
    /// <summary>May what is being dragged be dropped at this spot?</summary>
    public Func<Vector2, string, bool>? MayDrop { get; set; }
    /// <summary>It was dropped at this spot.</summary>
    public Action<Vector2, string>? Dropped { get; set; }
    /// <summary>What to show when the pointer rests at a spot; null for the row's plain words.</summary>
    public Func<Vector2, Control?>? TipAt { get; set; }

    /// <summary>True from the moment a drag begins until the next press.</summary>
    public bool Dragging { get; set; }

    /// <summary>
    /// The list forgets that rows may be dropped on a row and between rows
    /// each time a drag ends, so it is told again whenever a drag begins,
    /// is asked about, or lands. Without this the mark that shows where a
    /// dragged row will land is drawn only during the first drag after the
    /// app starts.
    /// </summary>
    private void AllowDropsOnAndBetweenRows() => DropModeFlags = (int)(DropModeFlagsEnum.OnItem | DropModeFlagsEnum.Inbetween);

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (DragBegan?.Invoke(atPosition) is not { Data.Length: > 0 } drag) return default;
        AllowDropsOnAndBetweenRows();
        Dragging = true;
        Label words = new() { Text = drag.Words };
        Bones.Ui.Look.FontSize(words, 14);
        SetDragPreview(words);
        return drag.Data;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data)
    {
        AllowDropsOnAndBetweenRows();
        return data.VariantType == Variant.Type.String && (MayDrop?.Invoke(atPosition, data.AsString()) ?? false);
    }

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        AllowDropsOnAndBetweenRows();
        if (data.VariantType == Variant.Type.String) Dropped?.Invoke(atPosition, data.AsString());
    }

    public override Control? _MakeCustomTooltip(string forText) => TipAt?.Invoke(GetLocalMousePosition());
}
