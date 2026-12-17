// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.Ui;

/// <summary>
/// One part of a panel in the one panel style (M12): a heading row with an
/// arrow, the part's name and a few quiet words, and at its right end any
/// buttons of its own (+, ⤢, "Put it all back"); under it the part itself.
/// Pressing the heading opens or folds the part, unless it is always open (no part is at present).
/// A part that is <see cref="Movable"/> can also be dragged by its heading
/// to a new place among its neighbours (the right edge's parts, at the
/// request of 2026-12-02): whoever holds the parts is told as the
/// drag begins, goes on and ends, and does the moving.
/// </summary>
public partial class Part : VBoxContainer
{
    /// <summary>The person opened or folded the part by its heading.</summary>
    public event Action? Toggled;

    /// <summary>The person began to drag the part by its heading, to move it.</summary>
    public event Action<Part>? MoveBegun;

    /// <summary>The drag goes on: where the pointer is, in the window's coordinates (as <see cref="Control.GetGlobalRect"/>).</summary>
    public event Action<Part, Vector2>? MoveDragged;

    /// <summary>The drag ended: let go where the pointer is (true), or given up with Escape (false, the place meaningless).</summary>
    public event Action<Part, Vector2, bool>? MoveEnded;

    /// <summary>How far the pointer goes with the heading held before it is a drag rather than a click.</summary>
    public const float MoveThreshold = 8f;

    private readonly Control _content;
    private readonly bool _alwaysOpen;
    private readonly HBoxContainer _row = new() { Name = "HeadingRow" };
    private readonly Button _heading = new() { Name = "PartHeading" };
    private readonly Label _quiet = new() { Name = "Quiet", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass, VerticalAlignment = VerticalAlignment.Center };
    private string _title;
    private bool _open = true;
    // Dragging the heading: held down, moved past the threshold, and where it was pressed.
    private bool _held, _moving, _ignoreNextPress, _swallowLetGo;
    private Vector2 _heldAt;

    public Part() : this("", new Control()) { }

    /// <param name="title">The part's name: "On now", "Display".</param>
    /// <param name="content">The part itself, hidden while folded.</param>
    /// <param name="alwaysOpen">The part cannot be folded (Measurements): its heading has no arrow.</param>
    public Part(string title, Control content, bool alwaysOpen = false)
    {
        _title = title;
        _content = content;
        _alwaysOpen = alwaysOpen;
        Name = "Part";
        AddThemeConstantOverride("separation", 0);

        PanelContainer heading = new() { Name = "HeadingBacking", MouseFilter = MouseFilterEnum.Ignore };
        StyleBoxFlat line = Look.Box(Look.Panel, 0, 0);
        line.BorderColor = Look.Line;
        line.BorderWidthTop = 1;
        line.ContentMarginLeft = 4;
        line.ContentMarginRight = 6;
        heading.AddThemeStyleboxOverride("panel", line);
        AddChild(heading);
        _row.AddThemeConstantOverride("separation", 6);
        _row.CustomMinimumSize = new Vector2(0f, 30f);
        heading.AddChild(_row);

        _heading.Flat = true;
        _heading.FocusMode = FocusModeEnum.None;
        _heading.Alignment = HorizontalAlignment.Left;
        _heading.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _heading.AddThemeConstantOverride("h_separation", 6);
        _heading.AddThemeColorOverride("font_color", new Color("#C9CDD3"));
        _heading.AddThemeColorOverride("font_hover_color", Look.Text);
        _heading.AddThemeColorOverride("font_pressed_color", Look.Text);
        _heading.AddThemeColorOverride("font_disabled_color", new Color("#C9CDD3"));
        foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus" })
            _heading.AddThemeStyleboxOverride(state, Look.Nothing(4, 2, 4, 2));
        Look.FontSize(_heading, 14);
        Look.MakeStrong(_heading);
        _heading.Pressed += () =>
        {
            // Letting go at the end of a drag is not a click.
            if (_ignoreNextPress || _alwaysOpen) return;
            Open = !Open;
            Toggled?.Invoke();
        };
        _heading.GuiInput += HeadingInput;
        _row.AddChild(_heading);

        _quiet.AddThemeColorOverride("font_color", Look.Quiet);
        Look.FontSize(_quiet, 13);
        _row.AddChild(_quiet);

        _content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_content);
        ShowHeading();
    }

    /// <summary>The part's name, as its heading shows it.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            ShowHeading();
        }
    }

    /// <summary>A few quiet words beside the name: how many there are, what a click does.</summary>
    public string Quiet
    {
        get => _quiet.Text;
        set => _quiet.Text = value;
    }

    /// <summary>The words of the heading's tooltip, after what pressing it does.</summary>
    public string Tip
    {
        get => _tip;
        set
        {
            _tip = value;
            ShowHeading();
        }
    }
    private string _tip = "";

    /// <summary>Open, or folded to its heading.</summary>
    public bool Open
    {
        get => _alwaysOpen || _open;
        set
        {
            _open = value;
            _content.Visible = Open;
            ShowHeading();
        }
    }

    public bool AlwaysOpen => _alwaysOpen;

    /// <summary>The part can be dragged by its heading to a new place.</summary>
    public bool Movable
    {
        get => _movable;
        set
        {
            _movable = value;
            ShowHeading();
        }
    }
    private bool _movable;

    /// <summary>A drag of the heading is under way.</summary>
    public bool Moving => _moving;
    public Button Heading => _heading;
    public Label QuietLabel => _quiet;
    public Control Content => _content;

    /// <summary>Put a button of the part's own at the right end of its heading.</summary>
    public void AddToHeader(Control extra)
    {
        extra.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _row.AddChild(extra);
    }

    private void ShowHeading()
    {
        _heading.Text = _title;
        _heading.Icon = _alwaysOpen ? null : Swatches.Arrow(open: Open);
        string what = Tip.Length > 0 ? Tip : _title;
        string click = _alwaysOpen ? "" : Open ? ". Click to fold this part to its heading" : ". Click to open this part";
        string drag = !_movable ? "" : click.Length > 0 ? "; drag it up or down to move it" : ". Drag its heading up or down to move it";
        _heading.TooltipText = Bones.Ui.Tips.Text(what + click + drag);
        _heading.MouseDefaultCursorShape = _moving ? CursorShape.Move : _alwaysOpen ? CursorShape.Arrow : CursorShape.PointingHand;
    }

    public override void _Ready()
    {
        // Keys are only wanted while a drag is under way (Escape gives it up).
        SetProcessInput(false);
    }

    /// <summary>The heading held, moved and let go: past the threshold it is a drag that moves the part, not a click.</summary>
    private void HeadingInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                Vector2 at = _heading.GetGlobalTransform() * button.Position;
                if (button.Pressed)
                {
                    _held = _movable;
                    _moving = _swallowLetGo = false;
                    _heldAt = at;
                    return;
                }
                bool wasMoving = _moving;
                _held = _moving = false;
                if (wasMoving || _swallowLetGo)
                {
                    // The button sees this letting go after this does; it is not a click.
                    IgnoreThePress();
                    _swallowLetGo = false;
                }
                if (wasMoving)
                {
                    SetProcessInput(false);
                    ShowHeading();
                    MoveEnded?.Invoke(this, at, true);
                }
                break;
            case InputEventMouseMotion motion when _held:
                Vector2 here = _heading.GetGlobalTransform() * motion.Position;
                if (!_moving && here.DistanceTo(_heldAt) >= MoveThreshold)
                {
                    _moving = true;
                    SetProcessInput(true);
                    ShowHeading();
                    MoveBegun?.Invoke(this);
                }
                if (_moving) MoveDragged?.Invoke(this, here);
                break;
        }
    }

    /// <summary>Escape gives up a drag under way: the part goes back where it was.</summary>
    public override void _Input(InputEvent e)
    {
        if (!_moving || e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
        CancelMove();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Give up a drag under way: whoever holds the parts puts this one back. Letting go of the heading after it opens or folds nothing.</summary>
    public void CancelMove()
    {
        if (!_moving) return;
        _held = _moving = false;
        _swallowLetGo = true;
        SetProcessInput(false);
        ShowHeading();
        MoveEnded?.Invoke(this, Vector2.Zero, false);
    }

    private void IgnoreThePress()
    {
        _ignoreNextPress = true;
        Callable.From(() => _ignoreNextPress = false).CallDeferred();
    }
}
