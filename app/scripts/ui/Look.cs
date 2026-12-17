// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using Bones.Core;
using Godot;

namespace Bones.Ui;

/// <summary>
/// The window's look, "Studio dark" (D-180, approved with M12 in D-185):
/// every colour of the window's own parts in one palette, the type (Inter,
/// under the SIL Open Font Licence, shipped in app/fonts with its licence),
/// the theme built from them in code, and the text size (Display › Text,
/// A−, A, A+, kept per computer). The colours are those of
/// docs/mockups/README.md, "Look of the boards". What is drawn over the
/// model to help read it (the gyro ball, rulers, colour maps and so on) has
/// colours of its own, with the parts that draw it.
/// </summary>
public static class Look
{
    // ---- The palette -------------------------------------------------------------------

    /// <summary>Behind everything: the window itself.</summary>
    public static readonly Color Window = new("#101215");
    /// <summary>The panels at the sides, and windows of the app's own.</summary>
    public static readonly Color Panel = new("#1C1F24");
    /// <summary>The bar across the top, and rails.</summary>
    public static readonly Color Bar = new("#16191D");
    /// <summary>Lines between parts.</summary>
    public static readonly Color Line = new("#2B3037");
    /// <summary>A line between the lines of a menu.</summary>
    public static readonly Color MenuLine = new("#343A42");
    /// <summary>Menus, boxes to type in and buttons.</summary>
    public static readonly Color Field = new("#22262C");
    /// <summary>The edge of menus, boxes and buttons.</summary>
    public static readonly Color FieldLine = new("#3A4048");
    /// <summary>A line or button under the pointer.</summary>
    public static readonly Color Hover = new("#2A3036");
    /// <summary>The bar's title of the menu that is open.</summary>
    public static readonly Color OpenTitle = new("#2E3A40");
    /// <summary>A chosen row in a list.</summary>
    public static readonly Color Selected = new("#253036");
    /// <summary>A chosen choice among several, and the line of a menu under the pointer.</summary>
    public static readonly Color Chosen = new("#1F3B39");
    /// <summary>The words of the window.</summary>
    public static readonly Color Text = new("#E7E4DD");
    /// <summary>Words on a chosen choice.</summary>
    public static readonly Color TextOnChosen = new("#F2F0EA");
    /// <summary>Quieter words: details, captions, a panel's headings.</summary>
    public static readonly Color Quiet = new("#A2A8B0");
    /// <summary>Quieter still: keys in menus, the headings of a menu, words waiting to be typed over.</summary>
    public static readonly Color Dim = new("#8E959E");
    /// <summary>Words of what cannot be chosen now.</summary>
    public static readonly Color Disabled = new("#7D848D");
    /// <summary>The one colour that marks: ticks, the chosen, the app's name, things to follow.</summary>
    public static readonly Color Accent = new("#5BC0B5");
    /// <summary>A caution: something to check before going on.</summary>
    public static readonly Color Warning = new("#E0A84A");
    /// <summary>A hint: what a tool in use is waiting for.</summary>
    public static readonly Color Hint = new("#F0C674");
    /// <summary>Something settled and in order.</summary>
    public static readonly Color Good = new("#81C784");
    /// <summary>A filled star of a rating.</summary>
    public static readonly Color Star = new("#E0A84A");
    /// <summary>An empty star of a rating.</summary>
    public static readonly Color StarEmpty = new("#5A6068");
    /// <summary>A tooltip's backing and edge.</summary>
    public static readonly Color TipBacking = new("#2B3037"), TipLine = new("#454C55");
    /// <summary>A colour code or swatch with no colour of its own.</summary>
    public static readonly Color NoColour = new(0.54f, 0.58f, 0.64f);
    /// <summary>The model view's dark background, as the app starts (the model's display; the window does not change it).</summary>
    public static readonly Color ViewDark = new(0.075f, 0.082f, 0.095f);
    /// <summary>Behind words over the model view, so that they stay readable with a bone behind them.</summary>
    public static readonly Color OverView = new(0.075f, 0.082f, 0.095f, 0.8f), OverViewStrong = new(0.075f, 0.082f, 0.095f, 0.86f);
    /// <summary>A row of a list set aside (ignored scans, a bookmark whose scan is gone): the words faded.</summary>
    public static readonly Color SetAside = new(1f, 1f, 1f, 0.45f);
    /// <summary>A faint backing that marks a row as a heading or a folder in a list.</summary>
    public static readonly Color RowTint = new(1f, 1f, 1f, 0.05f);
    /// <summary>Over the window behind a window of the app's own that must be answered first.</summary>
    public static readonly Color Shade = new(0f, 0f, 0f, 0.6f);
    /// <summary>A faded part's strength, for words and pictures that are there but not the point.</summary>
    public const float Faded = 0.72f;

    // ---- The type ------------------------------------------------------------------------

    public const string RegularFile = "res://fonts/Inter-Regular.ttf", StrongFile = "res://fonts/Inter-SemiBold.ttf", LicenceFile = "res://fonts/Inter-LICENSE.txt";
    /// <summary>The type's name and licence, as the sources page and About Bones give them.</summary>
    public const string TypeCredit = "Inter, by Rasmus Andersson and the Inter Project Authors, under the SIL Open Font Licence 1.1";

    private static FontFile? _regular, _strong;
    /// <summary>The window's type.</summary>
    public static Font Regular => _regular ??= LoadFont(RegularFile);
    /// <summary>The window's type, heavier: titles, headings, the app's name.</summary>
    public static Font Strong => _strong ??= LoadFont(StrongFile);

    private static FontFile LoadFont(string file)
    {
        FontFile font = ResourceLoader.Exists(file) ? GD.Load<FontFile>(file) : new FontFile();
        return font;
    }

    /// <summary>Whether the type is in the app (the self-test checks that it and its licence are).</summary>
    public static bool TypeIsShipped => ResourceLoader.Exists(RegularFile) && ResourceLoader.Exists(StrongFile) && FileAccess.FileExists(LicenceFile);

    /// <summary>Give a control the heavier type.</summary>
    public static void MakeStrong(Control control) => control.AddThemeFontOverride("font", Strong);

    // ---- Text size --------------------------------------------------------------------

    /// <summary>The window's text size now: one of <see cref="TextSize"/>'s steps.</summary>
    public static int Step { get; private set; } = TextSize.AsStarted;

    /// <summary>A size written in the app, at the text size now.</summary>
    public static int Px(int written) => TextSize.Scaled(written, Step);

    private const string SizeMeta = "bones_text_px_";

    /// <summary>
    /// Give a control a text size, written as it is at A+: it is drawn at
    /// the text size now, and follows the text size when it is changed.
    /// </summary>
    public static void FontSize(Control control, int written, string name = "font_size")
    {
        control.SetMeta(SizeMeta + name, written);
        control.AddThemeFontSizeOverride(name, Px(written));
    }

    /// <summary>The same for a window of its own (a menu, say).</summary>
    public static void FontSize(Window window, int written, string name = "font_size")
    {
        window.SetMeta(SizeMeta + name, written);
        window.AddThemeFontSizeOverride(name, Px(written));
    }

    private static readonly string[] SizeNames = { "font_size", "normal_font_size", "bold_font_size", "title_font_size" };

    /// <summary>
    /// Change the text size: the theme's own size and every size given
    /// through <see cref="FontSize(Control, int, string)"/> under the root
    /// window follow. Returns false when it was already so.
    /// </summary>
    public static bool SetStep(Window root, int step)
    {
        step = TextSize.Valid(step);
        if (step == Step) return false;
        Step = step;
        // Every part that has no size of its own follows the theme's.
        ThemeDB.GetDefaultTheme().DefaultFontSize = Px(BodyWritten);
        Resize(root);
        return true;
    }

    private static void Resize(Node node)
    {
        foreach (string name in SizeNames)
        {
            if (!node.HasMeta(SizeMeta + name)) continue;
            int written = node.GetMeta(SizeMeta + name).AsInt32();
            if (node is Control control) control.AddThemeFontSizeOverride(name, Px(written));
            else if (node is Window window) window.AddThemeFontSizeOverride(name, Px(written));
        }
        foreach (Node child in node.GetChildren(includeInternal: true)) Resize(child);
    }

    /// <summary>The size of body text as written (A+); at A it is 14 pixels.</summary>
    public const int BodyWritten = 16;

    // ---- The theme ----------------------------------------------------------------------

    /// <summary>A flat box of a colour, with rounded corners and room inside.</summary>
    public static StyleBoxFlat Box(Color colour, int radius = 5, int margin = -1, Color? edge = null, int edgeWidth = 1)
    {
        StyleBoxFlat box = new() { BgColor = colour };
        box.SetCornerRadiusAll(radius);
        if (margin >= 0) box.SetContentMarginAll(margin);
        if (edge is { } line)
        {
            box.BorderColor = line;
            box.SetBorderWidthAll(edgeWidth);
        }
        return box;
    }

    /// <summary>A box with nothing drawn, for the room it leaves.</summary>
    public static StyleBoxEmpty Nothing(int left = 0, int top = 0, int right = 0, int bottom = 0) =>
        new() { ContentMarginLeft = left, ContentMarginTop = top, ContentMarginRight = right, ContentMarginBottom = bottom };

    /// <summary>A box that marks what has the keys: an edge in the accent colour, nothing inside.</summary>
    public static StyleBoxFlat FocusRing()
    {
        StyleBoxFlat ring = Box(new Color(0f, 0f, 0f, 0f), 5, -1, Accent);
        ring.DrawCenter = false;
        return ring;
    }

    /// <summary>The theme of the whole window, Studio dark, at the text size now.</summary>
    public static Theme MakeTheme()
    {
        Theme theme = new() { DefaultFont = Regular, DefaultFontSize = Px(BodyWritten) };

        void Colours(string type, params (string Name, Color Colour)[] colours)
        {
            foreach ((string name, Color colour) in colours) theme.SetColor(name, type, colour);
        }

        // Panels and windows.
        theme.SetStylebox("panel", "Panel", Box(Panel, 0));
        theme.SetStylebox("panel", "PanelContainer", Box(Panel, 0));
        theme.SetStylebox("panel", "PopupPanel", Box(Field, 6, 6, FieldLine));
        theme.SetStylebox("embedded_border", "Window", Box(Bar, 6, -1, FieldLine));
        theme.SetStylebox("embedded_unfocused_border", "Window", Box(Bar, 6, -1, Line));
        Colours("Window", ("title_color", Text), ("title_outline_modulate", Window));
        theme.SetStylebox("panel", "AcceptDialog", Box(Panel, 0, 10));
        Colours("Label", ("font_color", Text));
        Colours("RichTextLabel", ("default_color", Text));
        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = Line, Thickness = 1 });
        theme.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = Line, Thickness = 1, Vertical = true });

        // Buttons of every kind.
        StyleBoxFlat normal = Box(Field, 5, -1, FieldLine), hover = Box(Hover, 5, -1, FieldLine), pressed = Box(Chosen, 5, -1, Accent), disabled = Box(Field with { A = 0.6f }, 5, -1, Line);
        foreach (StyleBoxFlat box in new[] { normal, hover, pressed, disabled })
        {
            box.ContentMarginLeft = 9; box.ContentMarginRight = 9; box.ContentMarginTop = 3; box.ContentMarginBottom = 3;
        }
        foreach (string type in new[] { "Button", "OptionButton", "MenuButton", "ColorPickerButton" })
        {
            theme.SetStylebox("normal", type, normal);
            theme.SetStylebox("hover", type, hover);
            theme.SetStylebox("pressed", type, pressed);
            theme.SetStylebox("hover_pressed", type, pressed);
            theme.SetStylebox("disabled", type, disabled);
            theme.SetStylebox("focus", type, FocusRing());
            Colours(type, ("font_color", Text), ("font_hover_color", Text), ("font_pressed_color", TextOnChosen), ("font_hover_pressed_color", TextOnChosen),
                ("font_focus_color", Text), ("font_disabled_color", Disabled), ("icon_normal_color", Text), ("icon_disabled_color", Disabled));
        }
        foreach (string type in new[] { "CheckBox", "CheckButton" })
        {
            Colours(type, ("font_color", Text), ("font_hover_color", Text), ("font_pressed_color", Text), ("font_hover_pressed_color", Text), ("font_focus_color", Text), ("font_disabled_color", Disabled));
            theme.SetStylebox("hover", type, Box(Hover, 5));
            theme.SetStylebox("focus", type, FocusRing());
        }

        // Boxes to type in.
        StyleBoxFlat field = Box(Field, 5, -1, MenuLine), fieldFocus = Box(Field, 5, -1, Accent), fieldOff = Box(Field with { A = 0.6f }, 5, -1, Line);
        foreach (StyleBoxFlat box in new[] { field, fieldFocus, fieldOff })
        {
            box.ContentMarginLeft = 9; box.ContentMarginRight = 9; box.ContentMarginTop = 4; box.ContentMarginBottom = 4;
        }
        foreach (string type in new[] { "LineEdit", "TextEdit" })
        {
            theme.SetStylebox("normal", type, field);
            theme.SetStylebox("focus", type, fieldFocus);
            theme.SetStylebox("read_only", type, fieldOff);
            Colours(type, ("font_color", Text), ("font_placeholder_color", Dim), ("font_uneditable_color", Quiet), ("caret_color", Accent),
                ("selection_color", Chosen), ("font_selected_color", TextOnChosen), ("clear_button_color", Quiet), ("clear_button_color_pressed", Accent));
        }

        // Lists.
        theme.SetStylebox("panel", "Tree", Box(Panel, 4, 4));
        theme.SetStylebox("focus", "Tree", Nothing());
        theme.SetStylebox("selected", "Tree", Box(Selected, 3));
        theme.SetStylebox("selected_focus", "Tree", Box(Selected, 3));
        theme.SetStylebox("cursor", "Tree", Nothing());
        theme.SetStylebox("cursor_unfocused", "Tree", Nothing());
        theme.SetStylebox("hovered", "Tree", Box(Hover, 3));
        theme.SetStylebox("title_button_normal", "Tree", Box(new Color("#191C20"), 0, 4));
        theme.SetStylebox("title_button_hover", "Tree", Box(Hover, 0, 4));
        theme.SetStylebox("title_button_pressed", "Tree", Box(Selected, 0, 4));
        Colours("Tree", ("font_color", Text), ("font_selected_color", TextOnChosen), ("font_disabled_color", Disabled), ("title_button_color", Quiet), ("guide_color", Line),
            ("relationship_line_color", Line), ("parent_hl_line_color", Line), ("children_hl_line_color", Line), ("drop_position_color", Accent), ("custom_button_font_highlight", Accent));
        theme.SetStylebox("panel", "ItemList", Box(Panel, 4, 4));
        theme.SetStylebox("selected", "ItemList", Box(Selected, 3));
        theme.SetStylebox("selected_focus", "ItemList", Box(Selected, 3));
        theme.SetStylebox("hovered", "ItemList", Box(Hover, 3));
        theme.SetStylebox("focus", "ItemList", Nothing());
        Colours("ItemList", ("font_color", Text), ("font_selected_color", TextOnChosen), ("font_hovered_color", Text), ("guide_color", Line));

        // Menus that open from a right-click, and their lines.
        StyleBoxFlat menu = Box(Field, 6, -1, FieldLine);
        menu.ContentMarginTop = 4; menu.ContentMarginBottom = 4; menu.ContentMarginLeft = 2; menu.ContentMarginRight = 2;
        menu.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        menu.ShadowSize = 10;
        theme.SetStylebox("panel", "PopupMenu", menu);
        theme.SetStylebox("hover", "PopupMenu", Box(Chosen, 3));
        theme.SetStylebox("separator", "PopupMenu", new StyleBoxLine { Color = MenuLine, Thickness = 1, GrowBegin = -4, GrowEnd = -4 });
        theme.SetStylebox("labeled_separator_left", "PopupMenu", new StyleBoxLine { Color = MenuLine, Thickness = 1 });
        theme.SetStylebox("labeled_separator_right", "PopupMenu", new StyleBoxLine { Color = MenuLine, Thickness = 1 });
        Colours("PopupMenu", ("font_color", Text), ("font_hover_color", TextOnChosen), ("font_disabled_color", Disabled), ("font_accelerator_color", Dim), ("font_separator_color", Dim));

        // Tabs.
        StyleBoxFlat tabOn = Box(Panel, 0, -1);
        tabOn.BorderWidthBottom = 2;
        tabOn.BorderColor = Accent;
        StyleBoxFlat tabOff = Box(Bar, 0, -1), tabHover = Box(Hover, 0, -1);
        foreach (StyleBoxFlat box in new[] { tabOn, tabOff, tabHover })
        {
            box.ContentMarginLeft = 12; box.ContentMarginRight = 12; box.ContentMarginTop = 5; box.ContentMarginBottom = 5;
        }
        foreach (string type in new[] { "TabBar", "TabContainer" })
        {
            theme.SetStylebox("tab_selected", type, tabOn);
            theme.SetStylebox("tab_unselected", type, tabOff);
            theme.SetStylebox("tab_hovered", type, tabHover);
            theme.SetStylebox("tab_focus", type, FocusRing());
            Colours(type, ("font_selected_color", Text), ("font_unselected_color", Quiet), ("font_hovered_color", Text), ("font_disabled_color", Disabled));
        }
        theme.SetStylebox("panel", "TabContainer", Box(Panel, 0));

        // Tooltips.
        theme.SetStylebox("panel", "TooltipPanel", Box(TipBacking, 6, 8, TipLine));
        Colours("TooltipLabel", ("font_color", Text));

        // Sliders, bars and scroll bars.
        StyleBoxFlat groove = Box(Line, 3);
        groove.ContentMarginTop = 2; groove.ContentMarginBottom = 2;
        theme.SetStylebox("slider", "HSlider", groove);
        theme.SetStylebox("grabber_area", "HSlider", Box(Accent with { A = 0.7f }, 3));
        theme.SetStylebox("grabber_area_highlight", "HSlider", Box(Accent, 3));
        theme.SetStylebox("background", "ProgressBar", Box(Field, 4, -1, Line));
        theme.SetStylebox("fill", "ProgressBar", Box(Accent with { A = 0.8f }, 4));
        Colours("ProgressBar", ("font_color", Text));
        foreach (string type in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", type, Box(new Color(0f, 0f, 0f, 0f), 4, 2));
            theme.SetStylebox("grabber", type, Box(FieldLine, 4));
            theme.SetStylebox("grabber_highlight", type, Box(Quiet with { A = 0.7f }, 4));
            theme.SetStylebox("grabber_pressed", type, Box(Quiet, 4));
        }
        return theme;
    }

    /// <summary>
    /// Put the look on the window at a text size. It goes into the engine's
    /// own default theme, which every part of the window and every window of
    /// the app's own falls back to wherever it sits in the scene (a theme set
    /// on the root window would not reach the parts under the app's layers).
    /// </summary>
    public static void Apply(Window root, int step)
    {
        Step = TextSize.Valid(step);
        Theme theme = ThemeDB.GetDefaultTheme();
        // A window's frame reaches out past its content to hold its title: keep the engine's reach.
        (float Left, float Top, float Right, float Bottom) reach = (8f, 32f, 8f, 8f);
        if (theme.GetStylebox("embedded_border", "Window") is StyleBoxFlat frame)
            reach = (frame.ExpandMarginLeft, frame.ExpandMarginTop, frame.ExpandMarginRight, frame.ExpandMarginBottom);
        theme.MergeWith(MakeTheme());
        foreach (string name in new[] { "embedded_border", "embedded_unfocused_border" })
            if (theme.GetStylebox(name, "Window") is StyleBoxFlat ours)
            {
                ours.ExpandMarginLeft = reach.Left; ours.ExpandMarginTop = reach.Top; ours.ExpandMarginRight = reach.Right; ours.ExpandMarginBottom = reach.Bottom;
            }
        theme.DefaultFont = Regular;
        theme.DefaultFontSize = Px(BodyWritten);
        Resize(root);
    }

    /// <summary>Whether the look is on: the window's type is the default (the self-test checks it).</summary>
    public static bool IsApplied => ThemeDB.GetDefaultTheme().DefaultFont == Regular;

    /// <summary>For tests: every node under one that has a text size given through <see cref="FontSize(Control, int, string)"/>, with the size written and the size drawn.</summary>
    public static IEnumerable<(Node Node, int Written, int Drawn)> Sized(Node under)
    {
        foreach (Node child in under.GetChildren(includeInternal: true))
        {
            if (child.HasMeta(SizeMeta + "font_size"))
            {
                int written = child.GetMeta(SizeMeta + "font_size").AsInt32();
                int drawn = child is Control c ? c.GetThemeFontSize("font_size") : child is Window w ? w.GetThemeFontSize("font_size") : 0;
                yield return (child, written, drawn);
            }
            foreach ((Node, int, int) inner in Sized(child)) yield return inner;
        }
    }
}
