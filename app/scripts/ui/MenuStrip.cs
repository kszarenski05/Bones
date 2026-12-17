// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones.Ui;

/// <summary>What a line of one of the bar's menus is. Sub opens another menu beside it (one level deep).</summary>
public enum LineKind { Item, Tick, OneOf, Heading, Gap, Choices, Sub }

/// <summary>How a choice in a row of choices is drawn.</summary>
public enum ChoiceLook { Word, Star, Swatch }

/// <summary>One choice in a row of a menu: a word of a row of words (A−, A, A+), a star of a rating, a colour code's swatch.</summary>
public sealed class BarChoice
{
    public int Id;
    public string Text = "";
    public ChoiceLook Look = ChoiceLook.Word;
    public Color Colour;
    public bool On;
    public bool Disabled;
    public string Tip = "";
}

/// <summary>One line of a menu on the bar, as the app describes it each time the menu opens.</summary>
public sealed class BarLine
{
    public LineKind Kind;
    public int Id = -1;
    public string Text = "";
    /// <summary>Quiet words after the text: what you click (the Measure menu).</summary>
    public string Note = "";
    /// <summary>A small label after the text: new, own, content.</summary>
    public string Tag = "";
    /// <summary>The key that does the same, shown at the right.</summary>
    public string Key = "";
    public string Tip = "";
    /// <summary>Ticked, or the one of several chosen.</summary>
    public bool On;
    public bool Disabled;
    /// <summary>The menu stays open once the line is chosen, so that the change can be seen (ticks and rows of choices do).</summary>
    public bool KeepsOpen;
    public List<BarChoice> Choices = new();
    /// <summary>For a Sub line: the menu it opens beside it.</summary>
    public int SubMenu = -1;

    public static BarLine Heading(string text) => new() { Kind = LineKind.Heading, Text = text };
    public static BarLine Gap() => new() { Kind = LineKind.Gap };
    public static BarLine Item(int id, string text, string tip, string key = "", bool disabled = false, string note = "", string tag = "") =>
        new() { Kind = LineKind.Item, Id = id, Text = text, Tip = tip, Key = key, Disabled = disabled, Note = note, Tag = tag };
    public static BarLine Tick(int id, string text, bool on, string tip, string key = "", bool disabled = false) =>
        new() { Kind = LineKind.Tick, Id = id, Text = text, On = on, Tip = tip, Key = key, Disabled = disabled, KeepsOpen = true };
    public static BarLine OneOf(int id, string text, bool on, string tip, string key = "", bool disabled = false) =>
        new() { Kind = LineKind.OneOf, Id = id, Text = text, On = on, Tip = tip, Key = key, Disabled = disabled, KeepsOpen = true };
    /// <summary>A line that opens another menu (made with AddPopupMenu) beside it: a pointer over it or a click opens it, Right goes into it.</summary>
    public static BarLine Sub(int id, int menu, string text, string tip, bool disabled = false) =>
        new() { Kind = LineKind.Sub, Id = id, SubMenu = menu, Text = text, Tip = tip, Disabled = disabled };
    public static BarLine Row(string text, string tip, IEnumerable<BarChoice> choices, string tag = "") =>
        new() { Kind = LineKind.Choices, Text = text, Tip = tip, Choices = choices.ToList(), KeepsOpen = true, Tag = tag };
}

/// <summary>
/// The bar across the top of the window (M12-menus, D-184, D-185): the
/// app's name, its menus, and at its right the find box ("Find a
/// bone, scan or bookmark", Ctrl+F). A menu's title may also sit elsewhere
/// in the window (Mark and Measure sit in the heading of the panel on the
/// right, D-187): it opens under its own title, and moving along or Left and
/// Right go only to the menus whose titles sit beside it. Each menu is one level of lines under
/// headings, with rows of choices where a choice is one click (a rating's
/// stars, the colour codes, the text size). A menu opens on its title; while
/// one is open, the pointer over another title opens that one; a click
/// anywhere else closes it. Up and Down go through its lines, Left and Right
/// to the next menu, Enter chooses, Escape closes. The app fills each menu
/// afresh each time it opens, and is told by number what was chosen.
/// </summary>
public partial class MenuStrip : PanelContainer
{
    /// <summary>A line or a choice was chosen: its number.</summary>
    public event Action<int>? Chosen;
    /// <summary>The words in the find box changed.</summary>
    public event Action<string>? FindTyped;
    /// <summary>A line the find box found was chosen: its place in the list.</summary>
    public event Action<int>? FoundChosen;
    /// <summary>A line or a choice was right-clicked, to give it a key: its number, its words, and where in the window.</summary>
    public event Action<int, string, Vector2>? BindWanted;
    /// <summary>The key a line shows at its right: the person's own for it, when they have given it one ("" for none); null leaves the line's built-in key.</summary>
    public Func<int, string, string?>? KeyFor { get; set; }

    private sealed class Menu
    {
        public string Title = "";
        public Func<List<BarLine>> Fill = () => new();
        public Button TitleButton = null!;
        /// <summary>Where the title sits when it is not on the bar; null on the bar.</summary>
        public Container? Home;
        /// <summary>A menu with no title, opened where it is wanted (a right-click), not under a title.</summary>
        public bool Popup;
        /// <summary>Where a pop-up menu was last asked for, in the window.</summary>
        public Vector2 At;
        /// <summary>A menu with a title, opened this time at a spot (OpenAt) rather than under its title.</summary>
        public bool AtSpot;
        /// <summary>For a menu open beside a line: where the menu it opened from lies.</summary>
        public Rect2 SubOf;
        public PanelContainer Panel = null!;
        public VBoxContainer Rows = null!;
        public ScrollContainer Scroll = null!;
        public List<BarLine> Lines = new();
        public readonly Dictionary<int, Button> LineButtons = new(), ChoiceButtons = new();
        public readonly List<Button> InOrder = new();
    }

    private readonly string _appName;
    private readonly List<Menu> _menus = new();
    private HBoxContainer _titles = null!;
    private CanvasLayer _layer = null!;
    private Control _shade = null!;
    private int _open = -1;
    /// <summary>The menu open beside a line of the open one (a Sub line), or -1: one level deep.</summary>
    private int _sub = -1;
    private LineEdit _find = null!;
    private PanelContainer _findBox = null!, _foundPanel = null!;
    private VBoxContainer _foundRows = null!;
    private readonly List<Button> _found = new();
    private int _foundAt;
    private StyleBox _titleNormal = null!, _titleOpen = null!, _titleHover = null!;

    public MenuStrip() : this("") { }

    public MenuStrip(string appName)
    {
        _appName = appName;
        Name = "MenuBar";
        MouseFilter = MouseFilterEnum.Stop;
        StyleBoxFlat bar = Look.Box(Look.Bar, 0);
        bar.BorderWidthBottom = 1;
        bar.BorderColor = Look.Line;
        bar.ContentMarginLeft = 10; bar.ContentMarginRight = 10; bar.ContentMarginTop = 4; bar.ContentMarginBottom = 4;
        AddThemeStyleboxOverride("panel", bar);

        HBoxContainer row = new() { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 2);
        AddChild(row);
        Label name = new() { Name = "AppName", Text = _appName, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        name.AddThemeColorOverride("font_color", Look.Accent);
        Look.MakeStrong(name);
        Look.FontSize(name, 16);
        MarginContainer namePad = new() { MouseFilter = MouseFilterEnum.Ignore };
        namePad.AddThemeConstantOverride("margin_left", 4);
        namePad.AddThemeConstantOverride("margin_right", 12);
        namePad.AddChild(name);
        row.AddChild(namePad);
        _titles = new HBoxContainer { Name = "Titles", MouseFilter = MouseFilterEnum.Ignore };
        _titles.AddThemeConstantOverride("separation", 2);
        row.AddChild(_titles);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        row.AddChild(BuildFindBox());

        _titleNormal = Look.Nothing(10, 4, 10, 4);
        _titleOpen = Look.Box(Look.OpenTitle, 4, -1);
        _titleHover = Look.Box(Look.Hover, 4, -1);
        foreach (StyleBoxFlat box in new[] { (StyleBoxFlat)_titleOpen, (StyleBoxFlat)_titleHover })
        {
            box.ContentMarginLeft = 10; box.ContentMarginRight = 10; box.ContentMarginTop = 4; box.ContentMarginBottom = 4;
        }

        // What opens from the bar lies over everything else, on a layer of its own.
        _layer = new CanvasLayer { Name = "BarMenus", Layer = 20 };
        AddChild(_layer);
        _shade = new Control { Name = "Shade", Visible = false, MouseFilter = MouseFilterEnum.Stop };
        _shade.SetAnchorsPreset(LayoutPreset.FullRect);
        _shade.GuiInput += OnShadeInput;
        _layer.AddChild(_shade);
        _foundPanel = new PanelContainer { Name = "Found", Visible = false };
        _foundPanel.AddThemeStyleboxOverride("panel", MenuBox());
        _foundRows = new VBoxContainer();
        _foundRows.AddThemeConstantOverride("separation", 0);
        _foundPanel.AddChild(_foundRows);
        _layer.AddChild(_foundPanel);
    }

    private static StyleBoxFlat MenuBox()
    {
        StyleBoxFlat box = Look.Box(Look.Field, 6, -1, Look.FieldLine);
        box.ContentMarginTop = 4; box.ContentMarginBottom = 4;
        box.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        box.ShadowSize = 12;
        box.ShadowOffset = new Vector2(0f, 4f);
        return box;
    }

    // ---- The menus -----------------------------------------------------------------------

    /// <summary>Add a menu: its title, its tooltip, and what fills it each time it opens; its title goes on the bar, or into <paramref name="home"/> elsewhere in the window. Returns its place.</summary>
    public int AddMenu(string title, string tip, Func<List<BarLine>> fill, Container? home = null)
    {
        Menu menu = new() { Title = title, Fill = fill, Home = home };
        int index = _menus.Count;
        menu.TitleButton = new Button
        {
            Name = title,
            Text = title,
            Flat = false,
            FocusMode = FocusModeEnum.None,
            ActionMode = BaseButton.ActionModeEnum.Press,
            TooltipText = Bones.Ui.Tips.Text(tip),
        };
        Look.FontSize(menu.TitleButton, 15);
        menu.TitleButton.AddThemeStyleboxOverride("normal", _titleNormal);
        menu.TitleButton.AddThemeStyleboxOverride("hover", _titleHover);
        menu.TitleButton.AddThemeStyleboxOverride("pressed", _titleOpen);
        menu.TitleButton.AddThemeStyleboxOverride("focus", Look.Nothing());
        menu.TitleButton.AddThemeColorOverride("font_color", Look.Text);
        menu.TitleButton.AddThemeColorOverride("font_pressed_color", Look.Text);
        menu.TitleButton.Pressed += () =>
        {
            if (_open == index) Close();
            else Open(index);
        };
        (home ?? _titles).AddChild(menu.TitleButton);

        menu.Panel = new PanelContainer { Name = title + "Menu", Visible = false };
        menu.Panel.AddThemeStyleboxOverride("panel", MenuBox());
        menu.Scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        menu.Panel.AddChild(menu.Scroll);
        menu.Rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        menu.Rows.AddThemeConstantOverride("separation", 0);
        menu.Scroll.AddChild(menu.Rows);
        _layer.AddChild(menu.Panel);
        _menus.Add(menu);
        return index;
    }

    /// <summary>
    /// Add a menu that has no title anywhere: it opens where it is asked for
    /// (a right-click on a thing), with the same lines, rows of choices and
    /// keys as the bar's menus. Returns its number.
    /// </summary>
    public int AddPopupMenu(string title, Func<List<BarLine>> fill)
    {
        // Its title button has a home that is never shown, so that nothing on the bar or elsewhere opens it.
        HBoxContainer home = new() { Name = title + "Home", Visible = false };
        AddChild(home);
        int index = AddMenu(title, title, fill, home);
        _menus[index].Popup = true;
        return index;
    }

    /// <summary>Open a menu with its top left at a spot in the window (a pop-up menu always opens so; a menu of the bar may too, from a right-click); it is kept inside the window.</summary>
    public void OpenAt(int index, Vector2 at)
    {
        if (index < 0 || index >= _menus.Count) return;
        _menus[index].At = at;
        OpenMenuAt(index, spot: true);
    }

    public int MenuCount => _menus.Count;
    /// <summary>True for a menu with no title, opened where it is asked for (AddPopupMenu).</summary>
    public bool IsPopup(int menu) => _menus[menu].Popup;
    public string TitleOf(int menu) => _menus[menu].Title;
    public Button TitleButton(int menu) => _menus[menu].TitleButton;
    /// <summary>True when the menu's title is on the bar, not elsewhere in the window.</summary>
    public bool IsOnBar(int menu) => _menus[menu].Home == null;
    /// <summary>Where on the screen a menu's lines start: just under its title (for a menu of choices opened from one of its lines).</summary>
    public Vector2 UnderTitle(int menu)
    {
        Button title = _menus[menu].TitleButton;
        return title.GetScreenPosition() + new Vector2(0f, IsOnBar(menu) ? Size.Y - (title.GetGlobalRect().Position.Y - GetGlobalRect().Position.Y) : title.Size.Y);
    }
    /// <summary>The menu that is open, or -1.</summary>
    public int OpenMenu => _open;
    /// <summary>The menu open beside a line of the open one, or -1.</summary>
    public int OpenSubMenu => _sub;
    public bool IsOpen => _open >= 0;
    /// <summary>The lines of a menu as they would be now, without opening or drawing it (the find box reads every menu so).</summary>
    public List<BarLine> LinesNow(int menu) => menu >= 0 && menu < _menus.Count ? _menus[menu].Fill() : new List<BarLine>();
    /// <summary>The lines of a menu as it was last filled.</summary>
    public IReadOnlyList<BarLine> LinesOf(int menu) => _menus[menu].Lines;
    /// <summary>The panel a menu opens in.</summary>
    public Control PanelOf(int menu) => _menus[menu].Panel;
    /// <summary>The button of a line of a menu, by its number, as last filled; null if it has none.</summary>
    public Button? LineButton(int menu, int id) => _menus[menu].LineButtons.GetValueOrDefault(id);
    /// <summary>The button of a choice in a row of a menu, by its number.</summary>
    public Button? ChoiceButton(int menu, int id) => _menus[menu].ChoiceButtons.GetValueOrDefault(id);
    /// <summary>The menu with this title, or -1.</summary>
    public int MenuNamed(string title) => _menus.FindIndex(m => m.Title == title);

    /// <summary>Fill every menu as it stands now, open or not (for the tooltip check and the inventory).</summary>
    public void FillAll()
    {
        for (int i = 0; i < _menus.Count; i++) Fill(i);
    }

    /// <summary>Fill the open menu again, after a change it shows.</summary>
    public void Refill()
    {
        if (_open < 0) return;
        Control? focused = GetViewport()?.GuiGetFocusOwner();
        int inSub = _sub >= 0 && focused is Button s ? _menus[_sub].InOrder.IndexOf(s) : -1;
        int focusedAt = focused is Button b ? _menus[_open].InOrder.IndexOf(b) : -1;
        Fill(_open);
        Place(_open);
        if (_sub >= 0)
        {
            Fill(_sub);
            PlaceSub(_sub);
            if (inSub >= 0 && inSub < _menus[_sub].InOrder.Count) _menus[_sub].InOrder[inSub].GrabFocus();
        }
        if (focusedAt >= 0 && focusedAt < _menus[_open].InOrder.Count) _menus[_open].InOrder[focusedAt].GrabFocus();
    }

    /// <summary>Open a menu under its title.</summary>
    public void Open(int index) => OpenMenuAt(index, spot: false);

    private void OpenMenuAt(int index, bool spot)
    {
        if (index < 0 || index >= _menus.Count) return;
        CloseFind();
        CloseSub();
        if (_open >= 0 && _open != index) HideMenu(_open);
        _menus[index].AtSpot = spot && !_menus[index].Popup;
        _open = index;
        Fill(index);
        _menus[index].Panel.Visible = true;
        _menus[index].TitleButton.AddThemeStyleboxOverride("normal", _titleOpen);
        _menus[index].TitleButton.AddThemeStyleboxOverride("hover", _titleOpen);
        _shade.Visible = true;
        Place(index);
    }

    /// <summary>Close whatever is open from the bar.</summary>
    public void Close()
    {
        CloseSub();
        if (_open >= 0) HideMenu(_open);
        _open = -1;
        CloseFind();
        _shade.Visible = false;
    }

    private void HideMenu(int index)
    {
        Menu menu = _menus[index];
        if (GetViewport()?.GuiGetFocusOwner() is { } owner && menu.Panel.IsAncestorOf(owner)) owner.ReleaseFocus();
        menu.Panel.Visible = false;
        menu.TitleButton.AddThemeStyleboxOverride("normal", _titleNormal);
        menu.TitleButton.AddThemeStyleboxOverride("hover", _titleHover);
    }

    /// <summary>Lay an open menu under its title (under the bar, for a title on it), inside the window; a menu taller than the room below scrolls.</summary>
    private void Place(int index)
    {
        Menu menu = _menus[index];
        Vector2 window = GetViewportRect().Size;
        menu.Scroll.CustomMinimumSize = Vector2.Zero;
        menu.Panel.ResetSize();
        Vector2 wanted = menu.Panel.GetCombinedMinimumSize();
        Vector2 rows = menu.Rows.GetCombinedMinimumSize();
        bool atSpot = menu.Popup || menu.AtSpot;
        float top = atSpot ? 8f : menu.Home == null ? GetGlobalRect().End.Y : menu.TitleButton.GetGlobalRect().End.Y + 2f;
        float room = Mathf.Max(120f, window.Y - top - 8f);
        float tall = Mathf.Min(rows.Y, room - (wanted.Y - rows.Y));
        menu.Scroll.CustomMinimumSize = new Vector2(rows.X + (tall < rows.Y ? 12f : 0f), tall);
        menu.Panel.ResetSize();
        // A pop-up menu opens at the spot asked for, moved up or left as far as it must be to stay inside the window.
        if (atSpot) top = Mathf.Clamp(menu.At.Y, 8f, Mathf.Max(8f, window.Y - menu.Panel.Size.Y - 8f));
        float x = Mathf.Clamp(atSpot ? menu.At.X : menu.TitleButton.GetGlobalRect().Position.X, 4f, Mathf.Max(4f, window.X - menu.Panel.Size.X - 4f));
        menu.Panel.Position = new Vector2(x, top);
    }

    private void Fill(int index)
    {
        Menu menu = _menus[index];
        menu.Lines = menu.Fill();
        menu.LineButtons.Clear();
        menu.ChoiceButtons.Clear();
        menu.InOrder.Clear();
        foreach (Node child in menu.Rows.GetChildren())
        {
            menu.Rows.RemoveChild(child);
            child.QueueFree();
        }
        foreach (BarLine line in menu.Lines)
        {
            Control row = RowFor(menu, line);
            menu.Rows.AddChild(row);
            // A line is as wide as its words need: measured once it has the window's type.
            if (row is Button button && button.GetChildCount() > 0 && button.GetChild(0) is Control inside)
                button.CustomMinimumSize = new Vector2(inside.GetCombinedMinimumSize().X, button.CustomMinimumSize.Y);
        }
    }

    private Control RowFor(Menu menu, BarLine line)
    {
        switch (line.Kind)
        {
            case LineKind.Heading:
            {
                MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Ignore };
                pad.AddThemeConstantOverride("margin_left", 28);
                pad.AddThemeConstantOverride("margin_right", 10);
                pad.AddThemeConstantOverride("margin_top", 7);
                pad.AddThemeConstantOverride("margin_bottom", 2);
                Label heading = new() { Text = line.Text.ToUpperInvariant(), MouseFilter = MouseFilterEnum.Ignore };
                heading.AddThemeColorOverride("font_color", Look.Dim);
                Look.MakeStrong(heading);
                Look.FontSize(heading, 12);
                pad.AddChild(heading);
                return pad;
            }
            case LineKind.Gap:
            {
                MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Ignore };
                pad.AddThemeConstantOverride("margin_top", 4);
                pad.AddThemeConstantOverride("margin_bottom", 4);
                pad.AddChild(new ColorRect { Color = Look.MenuLine, CustomMinimumSize = new Vector2(0f, 1f), MouseFilter = MouseFilterEnum.Ignore });
                return pad;
            }
            case LineKind.Choices:
                return ChoicesRow(menu, line);
            default:
                return LineRow(menu, line);
        }
    }

    private static Label Words(string text, Color colour, int size, bool expand = false)
    {
        Label label = new() { Text = text, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeColorOverride("font_color", colour);
        Look.FontSize(label, size);
        if (expand) label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
    }

    private static Control TagFor(string tag)
    {
        PanelContainer pill = new() { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        StyleBoxFlat box = Look.Box(new Color(0f, 0f, 0f, 0f), 3, -1, Look.FieldLine);
        box.ContentMarginLeft = 4; box.ContentMarginRight = 4; box.ContentMarginTop = 0; box.ContentMarginBottom = 0;
        pill.AddThemeStyleboxOverride("panel", box);
        pill.AddChild(Words(tag, Look.Quiet, 11));
        return pill;
    }

    private Button LineRow(Menu menu, BarLine line)
    {
        Button button = new()
        {
            Name = "Line" + line.Id,
            FocusMode = FocusModeEnum.All,
            TooltipText = Bones.Ui.Tips.Text(line.Tip),
            Disabled = line.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, Look.Px(28)),
        };
        button.SetMeta("bones_line", line.Text);
        StyleBox plain = Look.Nothing(), lit = Look.Box(Look.Chosen, 0);
        button.AddThemeStyleboxOverride("normal", plain);
        button.AddThemeStyleboxOverride("disabled", plain);
        button.AddThemeStyleboxOverride("hover", lit);
        button.AddThemeStyleboxOverride("pressed", lit);
        button.AddThemeStyleboxOverride("hover_pressed", lit);
        button.AddThemeStyleboxOverride("focus", Look.Box(Look.Chosen with { A = 0.6f }, 0));

        HBoxContainer row = new() { MouseFilter = MouseFilterEnum.Ignore };
        row.SetAnchorsPreset(LayoutPreset.FullRect);
        row.AddThemeConstantOverride("separation", 6);
        MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsPreset(LayoutPreset.FullRect);
        pad.AddThemeConstantOverride("margin_left", 8);
        pad.AddThemeConstantOverride("margin_right", 12);
        pad.AddChild(row);
        button.AddChild(pad);

        Color ink = line.Disabled ? Look.Disabled : Look.Text;
        string mark = line.Kind == LineKind.Tick && line.On ? "✓" : line.Kind == LineKind.OneOf && line.On ? "●" : "";
        Label markLabel = Words(mark, Look.Accent, 14);
        markLabel.CustomMinimumSize = new Vector2(14f, 0f);
        markLabel.HorizontalAlignment = HorizontalAlignment.Center;
        row.AddChild(markLabel);
        row.AddChild(Words(line.Text, ink, 15));
        if (line.Tag.Length > 0) row.AddChild(TagFor(line.Tag));
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(12f, 0f) });
        if (line.Note.Length > 0) row.AddChild(Words(line.Note, Look.Dim, 13));
        string keyShown = line.Kind == LineKind.Sub ? line.Key : KeyFor?.Invoke(line.Id, line.Key) ?? line.Key;
        if (keyShown.Length > 0) row.AddChild(Words(keyShown, Look.Dim, 13));
        if (line.Kind == LineKind.Sub) row.AddChild(Words("›", line.Disabled ? Look.Disabled : Look.Quiet, 16));

        int id = line.Id;
        string words = line.Text;
        if (line.Kind != LineKind.Sub && id >= 0)
            button.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) return;
                BindWanted?.Invoke(id, words, button.GetGlobalMousePosition());
                button.AcceptEvent();
            };
        bool keepsOpen = line.KeepsOpen;
        int sub = line.Kind == LineKind.Sub ? line.SubMenu : -1;
        int owner = _menus.IndexOf(menu);
        if (sub >= 0)
        {
            button.SetMeta("bones_sub", sub);
            button.Pressed += () => OpenSub(owner, sub, button, focusFirst: true);
        }
        else button.Pressed += () => Choose(id, keepsOpen);
        button.MouseEntered += () =>
        {
            if (button.Disabled) return;
            button.GrabFocus();
            // The pointer over a line of the open menu opens its sub-menu, or puts away one open beside another line.
            if (owner != _open) return;
            if (sub >= 0) OpenSub(owner, sub, button, focusFirst: false);
            else CloseSub();
        };
        menu.LineButtons[id] = button;
        if (!line.Disabled) menu.InOrder.Add(button);
        return button;
    }

    private Control ChoicesRow(Menu menu, BarLine line)
    {
        MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Pass, TooltipText = Bones.Ui.Tips.Text(line.Tip) };
        pad.AddThemeConstantOverride("margin_left", 28);
        pad.AddThemeConstantOverride("margin_right", 10);
        pad.AddThemeConstantOverride("margin_top", 3);
        pad.AddThemeConstantOverride("margin_bottom", 3);
        HBoxContainer row = new() { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        pad.AddChild(row);
        row.AddChild(Words(line.Text, Look.Text, 15));
        if (line.Tag.Length > 0) row.AddChild(TagFor(line.Tag));
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(16f, 0f) });
        HBoxContainer choices = new() { MouseFilter = MouseFilterEnum.Ignore };
        choices.AddThemeConstantOverride("separation", line.Choices.All(c => c.Look == ChoiceLook.Word) ? 0 : 3);
        row.AddChild(choices);
        for (int i = 0; i < line.Choices.Count; i++)
        {
            BarChoice choice = line.Choices[i];
            Button button = ChoiceButton(choice, i == 0, i == line.Choices.Count - 1);
            int choiceId = choice.Id;
            string choiceWords = line.Text + ": " + (choice.Text.Length > 0 ? choice.Text : choice.Tip);
            button.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) return;
                BindWanted?.Invoke(choiceId, choiceWords, button.GetGlobalMousePosition());
                button.AcceptEvent();
            };
            int id = choice.Id;
            button.Pressed += () => Choose(id, keepOpen: true);
            choices.AddChild(button);
            menu.ChoiceButtons[id] = button;
            if (!choice.Disabled) menu.InOrder.Add(button);
        }
        return pad;
    }

    private static Button ChoiceButton(BarChoice choice, bool first, bool last)
    {
        Button button = new()
        {
            Name = "Choice" + choice.Id,
            FocusMode = FocusModeEnum.All,
            TooltipText = Bones.Ui.Tips.Text(choice.Tip),
            Disabled = choice.Disabled,
            ToggleMode = false,
        };
        button.SetMeta("bones_line", choice.Text);
        button.SetMeta("bones_on", choice.On);
        switch (choice.Look)
        {
            case ChoiceLook.Star:
            {
                button.Text = "★";
                Look.FontSize(button, 16);
                button.CustomMinimumSize = new Vector2(Look.Px(22), Look.Px(22));
                foreach (string state in new[] { "normal", "pressed", "disabled" }) button.AddThemeStyleboxOverride(state, Look.Nothing());
                button.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 4));
                button.AddThemeStyleboxOverride("focus", Look.FocusRing());
                Color ink = choice.On ? Look.Star : Look.StarEmpty;
                foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) button.AddThemeColorOverride(state, ink);
                break;
            }
            case ChoiceLook.Swatch:
            {
                int size = Look.Px(18);
                button.CustomMinimumSize = new Vector2(size, size);
                StyleBoxFlat dot = Look.Box(choice.Colour with { A = choice.On ? 1f : 0.4f }, size / 2, -1, choice.On ? Look.Text : Look.Window, choice.On ? 2 : 1);
                foreach (string state in new[] { "normal", "pressed", "disabled", "hover" }) button.AddThemeStyleboxOverride(state, dot);
                StyleBoxFlat ring = Look.Box(choice.Colour, size / 2, -1, Look.Accent, 2);
                button.AddThemeStyleboxOverride("hover", ring);
                button.AddThemeStyleboxOverride("focus", Look.FocusRing());
                break;
            }
            default:
            {
                button.Text = choice.Text;
                Look.FontSize(button, 14);
                button.CustomMinimumSize = new Vector2(Look.Px(34), Look.Px(26));
                StyleBoxFlat off = Look.Box(Look.Field, 0, -1, Look.FieldLine), on = Look.Box(Look.Chosen, 0, -1, Look.FieldLine), over = Look.Box(Look.Hover, 0, -1, Look.FieldLine);
                on.BorderWidthBottom = 2;
                on.BorderColor = Look.Accent;
                foreach (StyleBoxFlat box in new[] { off, on, over })
                {
                    box.ContentMarginLeft = 6; box.ContentMarginRight = 6;
                    // The row reads as one piece: rounded only at its two ends.
                    box.CornerRadiusTopLeft = box.CornerRadiusBottomLeft = first ? 5 : 0;
                    box.CornerRadiusTopRight = box.CornerRadiusBottomRight = last ? 5 : 0;
                    if (!last) box.BorderWidthRight = 0;
                }
                StyleBoxFlat shown = choice.On ? on : off;
                button.AddThemeStyleboxOverride("normal", shown);
                button.AddThemeStyleboxOverride("pressed", on);
                button.AddThemeStyleboxOverride("disabled", off);
                button.AddThemeStyleboxOverride("hover", choice.On ? on : over);
                button.AddThemeStyleboxOverride("focus", Look.FocusRing());
                button.AddThemeColorOverride("font_color", choice.On ? Look.TextOnChosen : Look.Quiet);
                button.AddThemeColorOverride("font_hover_color", Look.Text);
                break;
            }
        }
        return button;
    }

    private void Choose(int id, bool keepOpen)
    {
        if (!keepOpen) Close();
        Chosen?.Invoke(id);
        if (keepOpen) Callable.From(Refill).CallDeferred();
    }

    /// <summary>Open the menu of a Sub line beside it, its top level with the line; on the left of the open menu when there is no room on its right.</summary>
    private void OpenSub(int owner, int sub, Button line, bool focusFirst)
    {
        if (owner != _open || sub < 0 || sub >= _menus.Count || sub == _open) return;
        if (_sub != sub)
        {
            CloseSub();
            _sub = sub;
            Rect2 parent = _menus[owner].Panel.GetGlobalRect(), at = line.GetGlobalRect();
            _menus[sub].At = new Vector2(parent.End.X - 2f, at.Position.Y - 4f);
            _menus[sub].SubOf = parent;
            Fill(sub);
            _menus[sub].Panel.Visible = true;
            PlaceSub(sub);
        }
        if (focusFirst && _menus[sub].InOrder.Count > 0) _menus[sub].InOrder[0].GrabFocus();
    }

    /// <summary>Lay a sub-menu beside its line, moved to the open menu's left side when it would cover the open menu.</summary>
    private void PlaceSub(int sub)
    {
        Menu menu = _menus[sub];
        bool popup = menu.Popup;
        menu.Popup = true;
        Place(sub);
        menu.Popup = popup;
        Rect2 parent = menu.SubOf;
        if (menu.Panel.Position.X < parent.End.X - 3f)
            menu.Panel.Position = new Vector2(Mathf.Max(4f, parent.Position.X - menu.Panel.Size.X + 2f), menu.Panel.Position.Y);
    }

    /// <summary>Put away the sub-menu open beside a line, if any.</summary>
    public void CloseSub()
    {
        if (_sub < 0) return;
        HideMenu(_sub);
        _sub = -1;
    }

    /// <summary>For tests: open a Sub line's menu beside it, as a click on it would.</summary>
    public bool OpenSubOf(int menu, int id)
    {
        if (_open != menu || LineButton(menu, id) is not { Disabled: false } line || !line.HasMeta("bones_sub")) return false;
        OpenSub(menu, line.GetMeta("bones_sub").AsInt32(), line, focusFirst: false);
        return _sub >= 0;
    }

    /// <summary>For tests: choose a line or a choice of a menu by its number, as a click on it would.</summary>
    public bool Press(int menu, int id)
    {
        Button? button = LineButton(menu, id) ?? ChoiceButton(menu, id);
        if (button == null || button.Disabled) return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    // ---- The pointer and the keys while a menu is open --------------------------------

    /// <summary>The title under the pointer, of a menu whose title sits beside the open one's (on the bar, or in the same place elsewhere), or of any menu; -1 if none.</summary>
    private int TitleUnder(Vector2 at, bool anywhere = false)
    {
        for (int i = 0; i < _menus.Count; i++)
            if ((anywhere || Beside(i)) && _menus[i].TitleButton.IsVisibleInTree() && _menus[i].TitleButton.GetGlobalRect().HasPoint(at)) return i;
        return -1;
    }

    /// <summary>Whether a menu's title sits with the open menu's (both on the bar, or both in the same place); with nothing open, the bar's.</summary>
    private bool Beside(int menu) => !_menus[menu].Popup && (_open < 0 || !_menus[_open].Popup) && _menus[menu].Home == (_open >= 0 ? _menus[_open].Home : null);

    /// <summary>The next menu along from the open one, among those whose titles sit beside it.</summary>
    private int Along(int step)
    {
        int next = _open;
        for (int i = 0; i < _menus.Count; i++)
        {
            next = (next + step + _menus.Count) % _menus.Count;
            if (Beside(next)) return next;
        }
        return _open;
    }

    private void OnShadeInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion motion when _open >= 0:
                // Moving along the bar (or along the titles beside the open one elsewhere) with a menu open opens the menu under the pointer.
                if (TitleUnder(motion.Position) is >= 0 and var over && over != _open) Open(over);
                break;
            case InputEventMouseButton { Pressed: true } press:
                if (_open >= 0 && TitleUnder(press.Position, anywhere: true) is >= 0 and var title)
                {
                    if (title == _open) Close();
                    else Open(title);
                }
                else if (_foundPanel.Visible && _findBox.GetGlobalRect().HasPoint(press.Position))
                {
                    _find.GrabFocus();
                }
                else
                {
                    Close();
                    _find.ReleaseFocus();
                }
                break;
        }
        _shade.AcceptEvent();
    }

    public override void _Input(InputEvent e)
    {
        if (_open < 0 || e is not InputEventKey { Pressed: true } key) return;
        Control? focused = GetViewport().GuiGetFocusOwner();
        // The keys go to the sub-menu while one of its lines has the focus.
        bool inSub = _sub >= 0 && focused != null && _menus[_sub].Panel.IsAncestorOf(focused);
        Menu menu = _menus[inSub ? _sub : _open];
        int at = focused is Button button ? menu.InOrder.IndexOf(button) : -1;
        if (inSub && key.Keycode is Key.Escape or Key.Left && !(key.Keycode == Key.Left && at >= 0 && menu.ChoiceButtons.ContainsValue(menu.InOrder[at]) && at > 0 && SameRow(menu.InOrder[at - 1], menu.InOrder[at])))
        {
            // Escape or Left leaves the sub-menu for the line that opened it.
            Button? from = _menus[_open].InOrder.FirstOrDefault(b => b.HasMeta("bones_sub") && b.GetMeta("bones_sub").AsInt32() == _sub);
            CloseSub();
            from?.GrabFocus();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!inSub && key.Keycode is Key.Right or Key.Enter or Key.KpEnter && at >= 0 && menu.InOrder[at].HasMeta("bones_sub"))
        {
            // Right (or Enter) on a line with a sub-menu goes into it.
            OpenSub(_open, menu.InOrder[at].GetMeta("bones_sub").AsInt32(), menu.InOrder[at], focusFirst: true);
            GetViewport().SetInputAsHandled();
            return;
        }
        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Down or Key.Up:
                if (!inSub && _sub >= 0) CloseSub();
                if (menu.InOrder.Count > 0)
                {
                    int step = key.Keycode == Key.Down ? 1 : -1;
                    int next = at < 0 ? (step > 0 ? 0 : menu.InOrder.Count - 1) : (at + step + menu.InOrder.Count) % menu.InOrder.Count;
                    // A row of choices is one stop: Down and Up go past the rest of it.
                    while (at >= 0 && next != at && SameRow(menu.InOrder[next], menu.InOrder[at])) next = (next + step + menu.InOrder.Count) % menu.InOrder.Count;
                    menu.InOrder[next].GrabFocus();
                }
                break;
            case Key.Left or Key.Right:
                // Inside a row of choices, Left and Right go along it; elsewhere, to the next menu.
                int along = key.Keycode == Key.Right ? 1 : -1;
                if (at >= 0 && menu.ChoiceButtons.ContainsValue(menu.InOrder[at]) && at + along >= 0 && at + along < menu.InOrder.Count
                    && SameRow(menu.InOrder[at + along], menu.InOrder[at]))
                    menu.InOrder[at + along].GrabFocus();
                else if (menu.Popup || menu.AtSpot || inSub)
                {
                    // A menu opened at a spot has no menus beside it to move along to.
                }
                else
                {
                    Open(Along(along));
                    if (_menus[_open].InOrder.Count > 0) _menus[_open].InOrder[0].GrabFocus();
                }
                break;
            case Key.Enter or Key.KpEnter or Key.Space:
                // Chosen by the focused line itself.
                return;
            default:
                // Nothing else reaches the rest of the window while a menu is open.
                break;
        }
        GetViewport().SetInputAsHandled();
    }

    private static bool SameRow(Control a, Control b) => a.GetParent() == b.GetParent() && a.GetParent() is HBoxContainer;

    // ---- The find box ---------------------------------------------------------------------

    private Control BuildFindBox()
    {
        _findBox = new PanelContainer { Name = "FindBox", CustomMinimumSize = new Vector2(300f, 0f) };
        StyleBoxFlat box = Look.Box(Look.Field, 5, -1, Look.MenuLine);
        box.ContentMarginLeft = 10; box.ContentMarginRight = 10; box.ContentMarginTop = 0; box.ContentMarginBottom = 0;
        _findBox.AddThemeStyleboxOverride("panel", box);
        HBoxContainer row = new() { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        _findBox.AddChild(row);
        _find = new LineEdit
        {
            Name = "Find",
            PlaceholderText = "Find a bone, scan, bookmark or menu",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Flat = true,
            ClearButtonEnabled = true,
            TooltipText = Bones.Ui.Tips.Text("Type part of a bone's name (an everyday name works too: collar bone, shoulder blade), a scan's, a bookmark's or a menu option's (relief, rulers, tooltips), and choose from what is found. Ctrl+F comes here; Enter takes the first, Up and Down go through them, Escape leaves"),
        };
        Look.FontSize(_find, 15);
        _find.AddThemeStyleboxOverride("normal", Look.Nothing(0, 3, 0, 3));
        _find.AddThemeStyleboxOverride("focus", Look.Nothing(0, 3, 0, 3));
        _find.TextChanged += text => FindTyped?.Invoke(text);
        _find.TextSubmitted += _ =>
        {
            if (_found.Count > 0) PickFound(_foundAt);
        };
        _find.GuiInput += OnFindKeys;
        row.AddChild(_find);
        row.AddChild(Words("Ctrl+F", Look.Dim, 13));
        return _findBox;
    }

    /// <summary>The find box.</summary>
    public LineEdit FindField => _find;
    /// <summary>How many lines the find box shows found.</summary>
    public int FoundCount => _found.Count;
    /// <summary>The words of a line found.</summary>
    public string FoundText(int at) => _found[at].GetMeta("bones_line").AsString();
    public Button FoundButton(int at) => _found[at];
    /// <summary>The line found that Enter would take.</summary>
    public int FoundAt => _foundAt;
    public bool FoundShown => _foundPanel.Visible;

    /// <summary>Put the keys in the find box (Ctrl+F), with what is in it chosen so that typing replaces it.</summary>
    public void FocusFind()
    {
        if (_open >= 0) Close();
        _find.GrabFocus();
        _find.SelectAll();
        if (_find.Text.Length > 0) FindTyped?.Invoke(_find.Text);
    }

    /// <summary>Show what the find box found: each line's words, the word for its kind, and its tooltip. None hides the list.</summary>
    public void ShowFound(IReadOnlyList<(string Text, string Kind, string Tip)> lines, string nothing = "")
    {
        foreach (Node child in _foundRows.GetChildren())
        {
            _foundRows.RemoveChild(child);
            child.QueueFree();
        }
        _found.Clear();
        _foundAt = 0;
        if (lines.Count == 0 && nothing.Length == 0)
        {
            CloseFind(keepFocus: true);
            return;
        }
        if (lines.Count == 0)
        {
            MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Ignore };
            pad.AddThemeConstantOverride("margin_left", 12);
            pad.AddThemeConstantOverride("margin_right", 12);
            pad.AddThemeConstantOverride("margin_top", 4);
            pad.AddThemeConstantOverride("margin_bottom", 4);
            pad.AddChild(Words(nothing, Look.Quiet, 14));
            _foundRows.AddChild(pad);
        }
        for (int i = 0; i < lines.Count; i++)
        {
            int at = i;
            Button button = new()
            {
                Name = "Found" + i,
                FocusMode = FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text(lines[i].Tip),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, Look.Px(28)),
            };
            button.SetMeta("bones_line", lines[i].Text);
            button.AddThemeStyleboxOverride("normal", Look.Nothing());
            button.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 0));
            button.AddThemeStyleboxOverride("pressed", Look.Box(Look.Chosen, 0));
            HBoxContainer row = new() { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 8);
            MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Ignore };
            pad.SetAnchorsPreset(LayoutPreset.FullRect);
            pad.AddThemeConstantOverride("margin_left", 12);
            pad.AddThemeConstantOverride("margin_right", 12);
            pad.AddChild(row);
            button.AddChild(pad);
            Label words = Words(lines[i].Text, Look.Text, 15, expand: true);
            words.ClipText = true;
            words.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(words);
            row.AddChild(Words(lines[i].Kind, Look.Dim, 13));
            button.Pressed += () => PickFound(at);
            _foundRows.AddChild(button);
            _found.Add(button);
        }
        LightFound();
        _foundPanel.Visible = true;
        _shade.Visible = true;
        Rect2 boxAt = _findBox.GetGlobalRect();
        float width = Mathf.Max(boxAt.Size.X, 360f);
        _foundPanel.ResetSize();
        _foundPanel.CustomMinimumSize = new Vector2(width, 0f);
        _foundPanel.ResetSize();
        float x = Mathf.Min(boxAt.Position.X, GetViewportRect().Size.X - width - 4f);
        _foundPanel.Position = new Vector2(x, GetGlobalRect().End.Y);
    }

    private void LightFound()
    {
        for (int i = 0; i < _found.Count; i++)
            _found[i].AddThemeStyleboxOverride("normal", i == _foundAt ? Look.Box(Look.Chosen, 0) : Look.Nothing());
    }

    private void OnFindKeys(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key) return;
        switch (key.Keycode)
        {
            case Key.Down when _found.Count > 0:
                _foundAt = (_foundAt + 1) % _found.Count;
                LightFound();
                _find.AcceptEvent();
                break;
            case Key.Up when _found.Count > 0:
                _foundAt = (_foundAt - 1 + _found.Count) % _found.Count;
                LightFound();
                _find.AcceptEvent();
                break;
            case Key.Escape:
                CloseFind();
                _find.ReleaseFocus();
                _find.AcceptEvent();
                break;
        }
    }

    /// <summary>For tests and the keys: take a line found.</summary>
    public void PickFound(int at)
    {
        if (at < 0 || at >= _found.Count) return;
        CloseFind();
        _find.ReleaseFocus();
        FoundChosen?.Invoke(at);
    }

    private void CloseFind(bool keepFocus = false)
    {
        if (!_foundPanel.Visible) return;
        _foundPanel.Visible = false;
        if (_open < 0) _shade.Visible = false;
        if (!keepFocus && GetViewport()?.GuiGetFocusOwner() == _find) _find.ReleaseFocus();
    }
}
