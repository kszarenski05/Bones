// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Godot;

namespace Bones.Ui;

/// <summary>
/// A row of choices, one of them chosen, as everywhere else in the window
/// (the text size, the Skeleton panel's All, Scanned, My scans, To verify):
/// one piece, rounded at its ends, the chosen one lit with an accent line.
/// </summary>
public partial class ChoiceRow : HBoxContainer
{
    /// <summary>A choice was pressed: its place.</summary>
    public event Action<int>? Chosen;

    private readonly List<Button> _buttons = new();
    private int _on;

    public ChoiceRow()
    {
        Name = "Choices";
        AddThemeConstantOverride("separation", 0);
    }

    /// <summary>Make the row's choices: each its words and its tooltip.</summary>
    public void Make(IReadOnlyList<(string Text, string Tip)> choices, int on)
    {
        foreach (Button old in _buttons)
        {
            RemoveChild(old);
            old.QueueFree();
        }
        _buttons.Clear();
        for (int i = 0; i < choices.Count; i++)
        {
            int index = i;
            Button button = new() { Name = "Choice" + i, Text = choices[i].Text, FocusMode = FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(choices[i].Tip) };
            Look.FontSize(button, 14);
            button.Pressed += () =>
            {
                On = index;
                Chosen?.Invoke(index);
            };
            // Sharing the width, each takes room by its words, so that a long one ("Facing you") is not cut short beside a short one ("Off").
            if (Fill) button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            if (Fill) button.SizeFlagsStretchRatio = Math.Max(3, choices[i].Text.Length);
            if (Fill) button.ClipText = true;
            AddChild(button);
            _buttons.Add(button);
        }
        On = on;
    }

    /// <summary>The choices share the row's width (set before <see cref="Make"/>).</summary>
    public bool Fill { get; set; }

    public int Count => _buttons.Count;
    public Button ButtonAt(int index) => _buttons[index];

    /// <summary>Change a choice's words (a count that changes beside it).</summary>
    public void SetText(int index, string text) => _buttons[index].Text = text;

    /// <summary>The choice that is chosen.</summary>
    public int On
    {
        get => _on;
        set
        {
            // -1: none of them is chosen (the light moved with the light ball, a switch that is off).
            _on = value < 0 ? -1 : Mathf.Clamp(value, 0, Mathf.Max(0, _buttons.Count - 1));
            for (int i = 0; i < _buttons.Count; i++) Style(_buttons[i], i == _on, i == 0, i == _buttons.Count - 1);
        }
    }

    private static void Style(Button button, bool on, bool first, bool last)
    {
        StyleBoxFlat off = Look.Box(Look.Field, 0, -1, Look.FieldLine), lit = Look.Box(Look.Chosen, 0, -1, Look.FieldLine), over = Look.Box(Look.Hover, 0, -1, Look.FieldLine);
        lit.BorderWidthBottom = 2;
        lit.BorderColor = Look.Accent;
        foreach (StyleBoxFlat box in new[] { off, lit, over })
        {
            box.ContentMarginLeft = box.ContentMarginRight = button.ClipText ? 4 : 8; box.ContentMarginTop = 3; box.ContentMarginBottom = 3;
            box.CornerRadiusTopLeft = box.CornerRadiusBottomLeft = first ? 5 : 0;
            box.CornerRadiusTopRight = box.CornerRadiusBottomRight = last ? 5 : 0;
            if (!last) box.BorderWidthRight = 0;
        }
        button.AddThemeStyleboxOverride("normal", on ? lit : off);
        button.AddThemeStyleboxOverride("pressed", lit);
        button.AddThemeStyleboxOverride("hover", on ? lit : over);
        button.AddThemeStyleboxOverride("focus", Look.Nothing());
        button.AddThemeColorOverride("font_color", on ? Look.TextOnChosen : Look.Quiet);
        button.AddThemeColorOverride("font_hover_color", Look.Text);
        button.AddThemeColorOverride("font_pressed_color", Look.TextOnChosen);
    }
}
