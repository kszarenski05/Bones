// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Godot;

namespace Bones.Ui;

/// <summary>
/// Hears the keys and the clicks before the rest of the window does, for the
/// keys a person has given to menu lines and to items of the panels: kept
/// last among the window's own parts, so that it is asked first. What it is
/// told to take is taken; everything else goes on as before.
/// </summary>
public partial class KeyCatcher : Node
{
    /// <summary>A key or a click came: true takes it, so that nothing else hears it.</summary>
    public Func<InputEvent, bool>? Seen { get; set; }

    public override void _Input(InputEvent e)
    {
        if (e is not (InputEventKey or InputEventMouseButton)) return;
        if (Seen?.Invoke(e) == true) GetViewport().SetInputAsHandled();
    }
}

/// <summary>
/// While keys are being given to the items of a panel: a small tag at the
/// corner of each item, its key or a plus sign, drawn over the window.
/// </summary>
public partial class KeyBadges : Control
{
    /// <summary>Where each item lies in the window, and its key ("" for none yet).</summary>
    public Func<IEnumerable<(Rect2 Rect, string Key)>>? Items { get; set; }

    public KeyBadges()
    {
        Name = "KeyBadges";
        MouseFilter = MouseFilterEnum.Ignore;
        TopLevel = true;
        ZIndex = 50;
    }

    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        if (Items == null) return;
        Font font = Look.Strong;
        int size = 11;
        foreach ((Rect2 rect, string key) in Items())
        {
            string words = key.Length > 0 ? key : "+";
            Vector2 text = font.GetStringSize(words, HorizontalAlignment.Left, -1, size);
            Vector2 box = new(Mathf.Max(text.X + 8f, 16f), 15f);
            Vector2 at = new(rect.End.X - box.X + 3f, rect.Position.Y - 5f);
            StyleBoxFlat look = Look.Box(key.Length > 0 ? Look.Accent : Look.Chosen, 4, 0, Look.Accent);
            DrawStyleBox(look, new Rect2(at, box));
            DrawString(font, at + new Vector2((box.X - text.X) * 0.5f, 11.5f), words, HorizontalAlignment.Left, -1, size, key.Length > 0 ? Look.Window : Look.Text);
        }
    }
}
