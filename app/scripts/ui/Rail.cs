// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Godot;

namespace Bones.Ui;

/// <summary>What a rail button's small drawing shows: a list (Skeleton), a ribbon (Bookmarks).</summary>
public enum RailIcon { List, Ribbon, Question }

/// <summary>
/// The rail at the left edge of the window (M12, D-185, D-188): a narrow
/// strip with one word for each panel, its drawing above it. Pressing a
/// word opens its panel, one panel at a time; pressing the word of the
/// panel that is open folds it to the rail. The rail stays when every
/// panel is folded.
/// </summary>
public partial class Rail : PanelContainer
{
    /// <summary>A word was pressed: its place.</summary>
    public event Action<int>? Pressed;

    private readonly VBoxContainer _column = new() { Name = "Words" };
    private readonly List<RailButton> _buttons = new();

    public Rail()
    {
        Name = "Rail";
        MouseFilter = MouseFilterEnum.Stop;
        StyleBoxFlat backing = Look.Box(Look.Bar, 8);
        backing.ContentMarginLeft = 4; backing.ContentMarginRight = 4; backing.ContentMarginTop = 8; backing.ContentMarginBottom = 8;
        AddThemeStyleboxOverride("panel", backing);
        _column.AddThemeConstantOverride("separation", 4);
        AddChild(_column);
    }

    /// <summary>Add a word to the rail, with its drawing and its tooltip. Returns its place.</summary>
    public int Add(string word, RailIcon icon, string tip)
    {
        int index = _buttons.Count;
        RailButton button = new(word, icon) { TooltipText = Bones.Ui.Tips.Text(tip) };
        button.Pressed += () => Pressed?.Invoke(index);
        _column.AddChild(button);
        _buttons.Add(button);
        return index;
    }

    /// <summary>Light the word of the panel that is open; -1 lights none (every panel folded).</summary>
    public void SetOn(int index)
    {
        for (int i = 0; i < _buttons.Count; i++) _buttons[i].On = i == index;
    }

    public int Count => _buttons.Count;
    public RailButton ButtonAt(int index) => _buttons[index];
}
