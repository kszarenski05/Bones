// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.Ui;

/// <summary>
/// A section docked to the left or right edge of the window. Its inner edge
/// can be dragged to make it wider or narrower. The arrow in its heading
/// folds it away to its edge of the window, and the narrow strip left
/// there brings it back; the app's View menu, which a right-click on the
/// section also opens, hides and shows it too. A panel of the rail (the
/// left edge since D-188) has no strip: folded, only the rail is left, and
/// its heading carries a quiet line beside the title, ⋯ for its menu and «
/// at its right end.
/// </summary>
public partial class SidePanel : HBoxContainer
{
    public const float NarrowestWidth = 260f;

    /// <summary>The width or the folded state was changed by the person.</summary>
    public event Action? LayoutChanged;
    /// <summary>The section was right-clicked where nothing of its own takes the click: the View menu is wanted, at this place on the screen.</summary>
    public event Action<Vector2>? MenuWanted;
    /// <summary>The ⋯ in the heading of a panel of the rail was pressed: its menu is wanted, at this place on the screen.</summary>
    public event Action<Vector2>? MoreWanted;
    /// <summary>The section was folded or opened, by the person or by the app.</summary>
    public event Action? CollapsedChanged;

    private string _title;
    private readonly bool _onLeft, _rail;
    private Label _heading = null!;
    private Button? _more;
    private string _moreTip = "";
    /// <summary>The quiet words beside the title of a panel of the rail ("4 of 238 scanned").</summary>
    public Label Subtitle { get; } = new() { Name = "Subtitle", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Stop, VerticalAlignment = VerticalAlignment.Center };
    private readonly Control _content;
    private PanelContainer _body = null!;
    private ColorRect _grip = null!;
    private Button _strip = null!, _fold = null!;
    private HBoxContainer? _header;
    private Control? _headerExtra;

    /// <summary>The arrow in the heading that folds the section away to its edge.</summary>
    public Button FoldButton => _fold;
    /// <summary>The strip left at the edge while the section is folded away; pressing it brings the section back.</summary>
    public Button EdgeStrip => _strip;
    private float _width;
    private bool _collapsed;
    private bool _resizing;

    public SidePanel() : this("", true, new Control(), 380f) { }

    /// <param name="rail">A panel of the rail: no strip when folded, a quiet line and ⋯ in its heading, « at the heading's right end.</param>
    public SidePanel(string title, bool onLeft, Control content, float width, bool rail = false, string moreTip = "")
    {
        _title = title;
        _onLeft = onLeft;
        _content = content;
        _width = width;
        _rail = rail;
        _moreTip = moreTip;
        Look.FontSize(Subtitle, 13);
        Subtitle.AddThemeColorOverride("font_color", Look.Quiet);
    }

    /// <summary>The panel's title in its heading (a panel of the rail shows the title of the page open in it).</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            if (_heading == null) return;
            _heading.Text = value;
            _fold.TooltipText = Bones.Ui.Tips.Text(FoldTip());
        }
    }

    /// <summary>The ⋯ in the heading of a panel of the rail; null on other panels.</summary>
    public Button? MoreButton => _more;

    /// <summary>The ⋯'s tooltip, for the page open in the panel.</summary>
    public string MoreTip
    {
        get => _moreTip;
        set
        {
            _moreTip = value;
            if (_more != null) _more.TooltipText = Bones.Ui.Tips.Text(value);
        }
    }

    private string FoldTip() => _rail
        ? $"Fold \"{_title}\" to the rail at the left edge. Its word on the rail brings it back"
        : $"Fold \"{_title}\" away to the {(_onLeft ? "left" : "right")} edge of the window. The strip left at the edge brings it back; so does the bar's Display";

    /// <summary>
    /// Put something in the heading's row, at its inner end (the end away
    /// from the fold arrow): the Mark and Measure menus' titles on the right
    /// panel (D-187). The heading gives way to it when the panel is narrow.
    /// </summary>
    public void AddToHeader(Control extra)
    {
        _headerExtra = extra;
        if (_header != null) PutInHeader(extra);
    }

    private void PutInHeader(Control extra)
    {
        if (extra.GetParent() == _header) return;
        _header!.AddChild(extra);
        _header.MoveChild(extra, _onLeft ? _header.GetChildCount() - 1 : 0);
    }

    public float Width
    {
        get => _width;
        set
        {
            float widest = IsInsideTree() ? Mathf.Max(GetViewportRect().Size.X * 0.6f, NarrowestWidth) : 4000f;
            _width = Mathf.Clamp(value, NarrowestWidth, widest);
            if (_body != null) _body.CustomMinimumSize = new Vector2(_width, 0f);
        }
    }

    /// <summary>
    /// The panel takes all the room its row has, in place of its own width
    /// (the Study panel while a session is planned, widened over the window);
    /// its width is kept for when it stops.
    /// </summary>
    public bool Fills
    {
        get => _fills;
        set
        {
            _fills = value;
            SizeFlagsHorizontal = value ? SizeFlags.ExpandFill : SizeFlags.Fill;
            if (_body == null) return;
            _body.SizeFlagsHorizontal = value ? SizeFlags.ExpandFill : SizeFlags.Fill;
            _grip.Visible = !_collapsed && !value;
        }
    }

    private bool _fills;

    public bool Collapsed
    {
        get => _collapsed;
        set
        {
            _collapsed = value;
            if (_body == null) return;
            bool changed = _body.Visible == value;
            _body.Visible = !value;
            _grip.Visible = !value && !_fills;
            _strip.Visible = value && !_rail;
            if (changed) CollapsedChanged?.Invoke();
        }
    }

    public override void _Notification(int what)
    {
        // A panel that is not on the rail never shows its quiet words: they go with it, or nothing would ever free them.
        if (what == NotificationPredelete && IsInstanceValid(Subtitle) && Subtitle.GetParent() == null) Subtitle.Free();
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 0);

        _body = new PanelContainer();
        StyleBoxFlat backing = new() { BgColor = Look.Panel };
        backing.SetCornerRadiusAll(8);
        backing.SetContentMarginAll(10);
        _body.AddThemeStyleboxOverride("panel", backing);
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 6);
        _body.AddChild(column);

        HBoxContainer header = new() { Name = "Header" };
        _header = header;
        column.AddChild(header);
        Label heading = new() { Name = "Title", Text = _title, SizeFlagsHorizontal = _rail ? SizeFlags.Fill : SizeFlags.ExpandFill, ClipText = !_rail };
        _heading = heading;
        Bones.Ui.Look.FontSize(heading, 15);
        heading.AddThemeColorOverride("font_color", Look.Quiet);
        Look.MakeStrong(heading);
        header.AddChild(heading);
        if (!_onLeft) heading.HorizontalAlignment = HorizontalAlignment.Right;
        _fold = new Button
        {
            Name = "Fold",
            Text = _onLeft ? "«" : "»",
            TooltipText = Bones.Ui.Tips.Text(FoldTip()),
            CustomMinimumSize = new Vector2(34f, 30f),
            FocusMode = FocusModeEnum.None,
            Flat = true,
        };
        _fold.Pressed += () => { Collapsed = true; LayoutChanged?.Invoke(); };
        header.AddChild(_fold);
        // The arrow sits at the section's outer corner, on the side it folds toward; on a panel of the rail, at the heading's right end, after the quiet line and ⋯.
        if (_rail)
        {
            header.AddThemeConstantOverride("separation", 8);
            header.AddChild(Subtitle);
            header.MoveChild(Subtitle, 1);
            _more = new Button
            {
                Name = "More",
                Text = "⋯",
                Flat = true,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(30f, 30f),
                TooltipText = Bones.Ui.Tips.Text(_moreTip.Length > 0 ? _moreTip : $"The menu of \"{_title}\""),
            };
            _more.Pressed += () => MoreWanted?.Invoke(_more.GetScreenPosition() + new Vector2(0f, _more.Size.Y));
            header.AddChild(_more);
            header.MoveChild(_more, 2);
        }
        else if (_onLeft) header.MoveChild(_fold, 0);
        if (_headerExtra != null) PutInHeader(_headerExtra);
        heading.MouseFilter = MouseFilterEnum.Stop;
        heading.TooltipText = Bones.Ui.Tips.Text("Right-click for the window's menu: which panels are open and what is on the window (the bar's Display)");
        void OnRightClick(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) MenuWanted?.Invoke(DisplayServer.MouseGetPosition());
        }
        heading.GuiInput += OnRightClick;
        _body.GuiInput += OnRightClick;

        _content.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(_content);

        _grip = new ColorRect
        {
            Color = Look.Line,
            CustomMinimumSize = new Vector2(8f, 0f),
            MouseDefaultCursorShape = CursorShape.Hsize,
            TooltipText = Bones.Ui.Tips.Text("Drag to make this section wider or narrower"),
        };
        _grip.GuiInput += OnGripInput;

        _strip = new Button
        {
            Text = _onLeft ? "»" : "«",
            TooltipText = Bones.Ui.Tips.Text($"Show \"{_title}\" again"),
            CustomMinimumSize = new Vector2(30f, 0f),
            FocusMode = FocusModeEnum.None,
            Visible = false,
        };
        _strip.Pressed += () => { Collapsed = false; LayoutChanged?.Invoke(); };

        if (_onLeft) { AddChild(_body); AddChild(_grip); AddChild(_strip); }
        else { AddChild(_strip); AddChild(_grip); AddChild(_body); }
        Width = _width;
        Collapsed = _collapsed;
        if (_rail) _strip.Visible = false;
    }

    private void OnGripInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _resizing = button.Pressed;
                if (!button.Pressed) LayoutChanged?.Invoke();
                _grip.AcceptEvent();
                break;
            case InputEventMouseMotion motion when _resizing:
                Width = _width + (_onLeft ? motion.Relative.X : -motion.Relative.X);
                _grip.AcceptEvent();
                break;
        }
    }
}

/// <summary>
/// An area of the window that can be collapsed and expanded: the bone
/// list, the bookmarks, help text, view controls and the like. Its small
/// heading, an arrow and the area's name, stays on show; pressing it
/// collapses the area to that heading, and pressing it again expands it.
/// The app's View menu does the same. Collapsed, the area takes only the
/// room of its heading.
/// </summary>
public partial class Foldable : BoxContainer
{
    /// <summary>The person pressed the heading: the area was collapsed or expanded by hand.</summary>
    public event Action? Toggled;

    private readonly string _what;
    private readonly Control _content;
    private readonly bool _beside, _atRight;
    private Button _heading = null!;
    private bool _folded;
    private bool _ready;

    public Foldable() : this("", new Control()) { }

    /// <param name="what">What the area holds, as the bar's Display names it: "Help", "View buttons".</param>
    /// <param name="content">The area itself.</param>
    /// <param name="beside">The heading stands to the left of the area, as an arrow alone while it is expanded, in place of above it, so that it adds nothing to the window's height: for the areas over and under the model view.</param>
    /// <param name="atRight">The heading sits at the right, for an area in the right corner of the model view.</param>
    public Foldable(string what, Control content, bool beside = false, bool atRight = false)
    {
        _what = what;
        _content = content;
        _beside = beside;
        _atRight = atRight;
        Vertical = !beside;
    }

    /// <summary>Collapsed to its heading.</summary>
    public bool Folded
    {
        get => _folded;
        set
        {
            _folded = value;
            if (!_ready) return;
            _content.Visible = !value;
            ShowHeading();
        }
    }

    /// <summary>What the area holds, as the bar's Display names it.</summary>
    public string What => _what;
    /// <summary>The heading that collapses and expands the area.</summary>
    public Button Heading => _heading;
    /// <summary>The area itself, hidden while collapsed.</summary>
    public Control Content => _content;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", _beside ? 4 : 2);
        _heading = new Button
        {
            Name = "Heading",
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = _beside ? new Vector2(26f, 26f) : new Vector2(0f, 26f),
            SizeFlagsHorizontal = _atRight ? SizeFlags.ShrinkEnd : SizeFlags.ShrinkBegin,
            // Beside one row of buttons the arrow sits level with them; beside a taller area, at its top.
            SizeFlagsVertical = _beside && _content.GetCombinedMinimumSize().Y < 60f ? SizeFlags.ShrinkCenter : SizeFlags.ShrinkBegin,
            Alignment = HorizontalAlignment.Left,
        };
        Bones.Ui.Look.FontSize(_heading, 13);
        _heading.AddThemeColorOverride("font_color", Look.Quiet);
        _heading.AddThemeColorOverride("font_hover_color", Look.Text);
        _heading.AddThemeConstantOverride("h_separation", 5);
        // A dark backing of its own: some headings lie over the model view.
        foreach ((string state, float light) in new[] { ("normal", 0f), ("hover", 0.07f), ("pressed", 0.11f) })
        {
            StyleBoxFlat box = new() { BgColor = new Color(Look.ViewDark.R + light, Look.ViewDark.G + light, Look.ViewDark.B + light, 0.72f) };
            box.SetCornerRadiusAll(5);
            box.ContentMarginLeft = 7; box.ContentMarginRight = 9; box.ContentMarginTop = 2; box.ContentMarginBottom = 2;
            _heading.AddThemeStyleboxOverride(state, box);
        }
        _heading.Pressed += () => { Folded = !Folded; Toggled?.Invoke(); };
        AddChild(_heading);
        AddChild(_content);
        _ready = true;
        Folded = _folded;
    }

    private void ShowHeading()
    {
        _heading.Icon = Swatches.Arrow(open: !_folded);
        _heading.Text = _beside && !_folded ? "" : _what;
        _heading.TooltipText = Bones.Ui.Tips.Text(_folded
            ? $"Expand \"{_what}\". The bar's Display does the same"
            : $"Collapse \"{_what}\" to this heading. The bar's Display does the same");
    }
}
