// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// View panels, step five (VP-5): the Preferences window, as mock-up M8 drew
/// it, in the look of the approved page P1-prefs (D-221; M8's question Q-R9
/// answered in D-180): the choices kept on this computer, a section at a
/// time: Opening scans, Units, Tooltips and help, Performance, Placing points
/// and Window, whose View panels lines are P1-prefs' (at most 1 to 12 open at
/// once, how a new panel turns, between runs). Display › Preferences…
/// (Ctrl+,) opens it; the view panels' limit word's Preferences… opens it at
/// Window. Each choice takes effect at once and is kept with the window's
/// layout; Put them back puts the section on show back as Bones starts; Done,
/// × or Escape closes it. Lines whose work is still to come are there, greyed,
/// saying so: how long tooltips wait, "F1 for more" (with the help window), and
/// preparing maps for the whole collection.
///
/// Also here, as P1-prefs says: Bones lowers the most view panels open at
/// once when the window falls below 30 frames a second while panels draw,
/// and says so with the limit's word.
///
/// Step six (VP-6): Window also has the look of the turning ball and the
/// light, one of page P1-ball's three (the globe as Bones starts, clean
/// rings, the view cube), chosen here and kept with the layout as the rest.
/// </summary>
public partial class Main
{
    /// <summary>The window's sections, in the order of its list.</summary>
    public enum PreferencePart { OpeningScans, Units, TooltipsAndHelp, Performance, PlacingPoints, Window, Colours, Keys }

    private static readonly string[] PreferencePartNames = { "Opening scans", "Units", "Tooltips and help", "Performance", "Placing points", "Window", "Colours", "Keys" };
    private static readonly string[] PreferencePartTips =
    {
        "How a scan opens: as you last saw it or at its starting view, and whether Bones starts on the scan you looked at last",
        "Millimetres or inches, and the warning on a scan whose scale is not confirmed",
        "Tooltips and the hints under the view",
        "How much of the processor long work may use, preparing colour maps, and the maps and surfaces kept on this computer",
        "The magnifier while points are placed",
        "The window's view panels: how many may be open at once, how a new one turns, and whether they are kept between runs; and the look of the turning ball and the light",
        "The colours offered for features, painted areas and bookmarks: change them, name them, add your own",
        "Keys of your own for menu lines and the right-hand panels' items, and the built-in keys",
    };

    /// <summary>The three looks of the turning ball and the light (P1-ball), as Preferences names them and as the layout keeps them.</summary>
    private static readonly string[] BallLookNames = { "Globe", "Clean rings", "View cube" };
    private static readonly string[] BallLookKept = { "globe", "clean rings", "view cube" };

    /// <summary>How the turning ball and the light are drawn: the globe as Bones starts (D-221).</summary>
    private BallLook _ballLook = BallLook.Globe;

    /// <summary>When Bones starts, open the scan looked at last (M8; on as Bones starts).</summary>
    /// <summary>Open on the scan looked at last; off as it comes: Bones opens on the whole skeleton.</summary>
    private bool _openLastAtStart;

    private Window? _prefsWindow;
    private PreferencePart _prefsPart = PreferencePart.OpeningScans;
    private readonly List<Button> _prefsNav = new();
    private VBoxContainer _prefsPage = null!;
    private Button _prefsBack = null!, _prefsDone = null!, _prefsClose = null!;
    private ConfirmationDialog? _prefsClearDialog;
    /// <summary>The page on show, put in step with the choices as they are now (some can be changed elsewhere while it is open: units, hints, the magnifier).</summary>
    private readonly List<System.Action> _prefsRefresh = new();
    private ulong _prefsRefreshedAt;
    private bool _prefsDragging;

    // ---- Opening it ----------------------------------------------------------------------------

    /// <summary>Open Preferences at a section (or at the one last shown), in the middle of the window.</summary>
    private void OpenPreferences(PreferencePart? part = null)
    {
        if (!IsInsideTree()) return;
        BuildPreferencesWindow();
        ShowPreferencePart(part ?? _prefsPart);
        if (_prefsWindow!.Visible)
        {
            _prefsWindow.GrabFocus();
            return;
        }
        _prefsWindow.PopupCentered(new Vector2I(Look.Px(880), Look.Px(580)));
    }

    private void BuildPreferencesWindow()
    {
        if (_prefsWindow != null) return;
        _prefsWindow = new Window
        {
            Name = "Preferences",
            Title = "Preferences",
            Visible = false,
            Transient = true,
            Exclusive = false,
            Borderless = true,
            Unresizable = false,
            WrapControls = false,
            MinSize = new Vector2I(Look.Px(760), Look.Px(480)),
        };
        _prefsWindow.CloseRequested += () => _prefsWindow.Hide();
        _prefsWindow.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _prefsWindow.Hide();
        };
        AddChild(_prefsWindow);

        Panel backing = new() { Name = "Backing" };
        backing.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 10, 0, Look.FieldLine));
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _prefsWindow.AddChild(backing);
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 0);
        column.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _prefsWindow.AddChild(column);

        // Its heading (P1-prefs): the name, "for this computer", and ×; dragged, it moves the window.
        PanelContainer heading = new() { Name = "Heading", MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Move };
        heading.AddThemeStyleboxOverride("panel", Look.Nothing(16, 10, 10, 10));
        heading.TooltipText = Bones.Ui.Tips.Text("The choices kept on this computer. Drag here to move the window");
        heading.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                    _prefsDragging = press.Pressed;
                    break;
                case InputEventMouseMotion motion when _prefsDragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                    _prefsWindow.Position += new Vector2I(Mathf.RoundToInt(motion.Relative.X), Mathf.RoundToInt(motion.Relative.Y));
                    break;
            }
        };
        column.AddChild(heading);
        HBoxContainer headingRow = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        headingRow.AddThemeConstantOverride("separation", 10);
        heading.AddChild(headingRow);
        Label title = new() { Name = "Title", Text = "Preferences", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(title, 16);
        Look.MakeStrong(title);
        headingRow.AddChild(title);
        Label forThis = new() { Name = "ForThisComputer", Text = "for this computer", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(forThis, 14);
        forThis.AddThemeColorOverride("font_color", Look.Quiet);
        headingRow.AddChild(forThis);
        headingRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _prefsClose = new Button { Name = "Close", Text = "×", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(34f, 30f), TooltipText = Bones.Ui.Tips.Text("Close Preferences (Escape). Every choice is kept as it is made") };
        Look.FontSize(_prefsClose, 15);
        _prefsClose.Pressed += () => _prefsWindow.Hide();
        headingRow.AddChild(_prefsClose);
        column.AddChild(Rule());

        // The sections on the left, the one chosen on the right.
        HBoxContainer body = new() { Name = "Body", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 0);
        column.AddChild(body);
        MarginContainer navMargin = new() { Name = "Sections", CustomMinimumSize = new Vector2(Look.Px(190), 0f) };
        foreach ((string side, int px) in new[] { ("margin_left", 10), ("margin_top", 10), ("margin_right", 10), ("margin_bottom", 10) }) navMargin.AddThemeConstantOverride(side, px);
        body.AddChild(navMargin);
        VBoxContainer nav = new();
        nav.AddThemeConstantOverride("separation", 2);
        navMargin.AddChild(nav);
        _prefsNav.Clear();
        for (int i = 0; i < PreferencePartNames.Length; i++)
        {
            PreferencePart part = (PreferencePart)i;
            Button button = new()
            {
                Name = "Section" + part,
                Text = PreferencePartNames[i],
                Alignment = HorizontalAlignment.Left,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0f, 32f),
                TooltipText = Bones.Ui.Tips.Text(PreferencePartTips[i]),
            };
            Look.FontSize(button, 15);
            button.Pressed += () => ShowPreferencePart(part);
            nav.AddChild(button);
            _prefsNav.Add(button);
        }
        body.AddChild(Rule(vertical: true));
        ScrollContainer scroll = new() { Name = "Page", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(scroll);
        MarginContainer pageMargin = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach ((string side, int px) in new[] { ("margin_left", 18), ("margin_top", 14), ("margin_right", 18), ("margin_bottom", 14) }) pageMargin.AddThemeConstantOverride(side, px);
        scroll.AddChild(pageMargin);
        _prefsPage = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _prefsPage.AddThemeConstantOverride("separation", 0);
        pageMargin.AddChild(_prefsPage);
        column.AddChild(Rule());

        // Its foot: Put them back (the section on show), and Done.
        MarginContainer footMargin = new() { Name = "Foot" };
        foreach ((string side, int px) in new[] { ("margin_left", 16), ("margin_top", 10), ("margin_right", 16), ("margin_bottom", 12) }) footMargin.AddThemeConstantOverride(side, px);
        column.AddChild(footMargin);
        HBoxContainer foot = new();
        footMargin.AddChild(foot);
        _prefsBack = new Button { Name = "PutThemBack", Text = "Put them back", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 34f) };
        Look.FontSize(_prefsBack, 14);
        _prefsBack.Pressed += () => PutPreferencesBack(_prefsPart);
        foot.AddChild(_prefsBack);
        foot.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _prefsDone = new Button { Name = "Done", Text = "Done", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(Look.Px(90), 34f), TooltipText = Bones.Ui.Tips.Text("Close Preferences. Every choice took effect as it was made, and is kept on this computer") };
        Look.FontSize(_prefsDone, 14);
        _prefsDone.AddThemeStyleboxOverride("normal", Look.Box(Look.Panel, 5, 8, Look.Accent));
        _prefsDone.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 5, 8, Look.Accent));
        _prefsDone.Pressed += () => _prefsWindow.Hide();
        foot.AddChild(_prefsDone);
    }

    /// <summary>A thin line across (or down) the window, between its parts.</summary>
    private static ColorRect Rule(bool vertical = false) =>
        new() { Color = Look.Line, CustomMinimumSize = vertical ? new Vector2(1f, 0f) : new Vector2(0f, 1f), MouseFilter = Control.MouseFilterEnum.Ignore };

    // ---- A section's page -----------------------------------------------------------------------

    /// <summary>Show a section: its button lit in the list, its lines on the right.</summary>
    private void ShowPreferencePart(PreferencePart part)
    {
        if (_prefsWindow == null) return;
        _prefsPart = part;
        for (int i = 0; i < _prefsNav.Count; i++)
        {
            bool on = i == (int)part;
            _prefsNav[i].AddThemeStyleboxOverride("normal", on ? Look.Box(Look.Selected, 5, 8) : Look.Nothing(8, 4, 8, 4));
            _prefsNav[i].AddThemeStyleboxOverride("hover", Look.Box(on ? Look.Selected : Look.Hover, 5, 8));
            _prefsNav[i].AddThemeColorOverride("font_color", on ? Look.Text : Look.Quiet);
        }
        foreach (Node old in _prefsPage.GetChildren())
        {
            _prefsPage.RemoveChild(old);
            old.QueueFree();
        }
        _prefsRefresh.Clear();
        switch (part)
        {
            case PreferencePart.OpeningScans: OpeningScansPage(); break;
            case PreferencePart.Units: UnitsPage(); break;
            case PreferencePart.TooltipsAndHelp: TooltipsPage(); break;
            case PreferencePart.Performance: PerformancePage(); break;
            case PreferencePart.PlacingPoints: PlacingPointsPage(); break;
            case PreferencePart.Colours: ColoursPage(); break;
            case PreferencePart.Keys: KeysPage(); break;
            default: WindowPage(); break;
        }
        _prefsBack.TooltipText = Bones.Ui.Tips.Text($"Put {PreferencePartNames[(int)part]}'s choices back as Bones starts: {PartAsStarted(part)}. The other sections are not touched");
    }

    /// <summary>What Put them back gives each section.</summary>
    private static string PartAsStarted(PreferencePart part) => part switch
    {
        PreferencePart.OpeningScans => "a scan opens as you last saw it, and Bones starts on the scan looked at last",
        PreferencePart.Units => "millimetres, with the warning on a scan whose scale is not confirmed",
        PreferencePart.TooltipsAndHelp => "tooltips on, each ending with \"F1 for more\", and the hints shown under the view",
        PreferencePart.Performance => $"long work may use up to {LongWork.DefaultShare * 100:0} % of the processor, and colour maps are prepared for the scan on show",
        PreferencePart.PlacingPoints => "the magnifier on while points are placed",
        PreferencePart.Colours => "the nine colours Bones starts with",
        PreferencePart.Keys => "no keys of your own, and every built-in key as Bones starts",
        _ => $"at most {ViewPanelLimitAtStart} view panels open at once, a new one turning on its own, the panels kept between runs, and the turning ball and the light as the globe, small until pointed at",
    };

    /// <summary>A section's heading, with NEW beside it where the page is new (P1-prefs).</summary>
    private void PageHeading(string words, bool isNew = false)
    {
        HBoxContainer row = new() { Name = "Heading" };
        row.AddThemeConstantOverride("separation", 8);
        Label heading = new() { Text = words, VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(heading, 17);
        Look.MakeStrong(heading);
        row.AddChild(heading);
        if (isNew)
        {
            Label tag = new() { Name = "New", Text = "NEW", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            Look.FontSize(tag, 11);
            Look.MakeStrong(tag);
            tag.AddThemeColorOverride("font_color", Look.Window);
            tag.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 2));
            row.AddChild(tag);
        }
        _prefsPage.AddChild(row);
        _prefsPage.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 10f) });
    }

    /// <summary>One line of a page: its name on the left, its control and a word under it on the right, a rule beneath.</summary>
    private void PageRow(string name, Control control, string hint, string rowName)
    {
        HBoxContainer row = new() { Name = rowName };
        row.AddThemeConstantOverride("separation", 14);
        Label label = new() { Name = "Name", Text = name, CustomMinimumSize = new Vector2(Look.Px(230), 0f), AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        Look.FontSize(label, 15);
        row.AddChild(label);
        VBoxContainer right = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 6);
        right.AddChild(control);
        if (hint.Length > 0)
        {
            Label words = new() { Name = "Hint", Text = hint, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Look.FontSize(words, 13);
            words.AddThemeColorOverride("font_color", Look.Dim);
            right.AddChild(words);
        }
        row.AddChild(right);
        MarginContainer padded = new();
        foreach ((string side, int px) in new[] { ("margin_top", 10), ("margin_bottom", 12) }) padded.AddThemeConstantOverride(side, px);
        padded.AddChild(row);
        _prefsPage.AddChild(padded);
        _prefsPage.AddChild(Rule());
    }

    /// <summary>A row of choices (as everywhere in the window), each with its tooltip; a greyed one says why in its tooltip.</summary>
    private ChoiceRow PageChoice(string name, (string Text, string Tip)[] choices, System.Func<int> on, System.Action<int> chosen, bool[]? ready = null)
    {
        // As P1-prefs draws them: the choices share the width of the line.
        ChoiceRow row = new() { Name = name, Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.Make(choices, on());
        for (int i = 0; i < row.Count; i++)
        {
            Look.FontSize(row.ButtonAt(i), 14);
            if (ready != null && i < ready.Length && !ready[i]) row.ButtonAt(i).Disabled = true;
        }
        row.Chosen += i =>
        {
            chosen(i);
            row.On = on();
            SaveLayout();
        };
        _prefsRefresh.Add(() => { if (row.On != on()) row.On = on(); });
        return row;
    }

    // ---- M8's sections, as M8 drew them (P1-prefs: "the other sections are as M8 drew them") ----------

    /// <summary>A line of an M8 page: a control, set in from the left as M8 sets in what belongs to the line above.</summary>
    private void PageLine(Control control, int indent = 0, int above = 4)
    {
        MarginContainer line = new() { Name = control.Name + "Line" };
        line.AddThemeConstantOverride("margin_left", indent);
        line.AddThemeConstantOverride("margin_top", above);
        line.AddChild(control);
        _prefsPage.AddChild(line);
    }

    /// <summary>Words on an M8 page: a line of its own (quiet when they say what the line above means).</summary>
    private void PageWords(string name, string words, bool quiet, int indent = 0, int above = 4)
    {
        Label label = new() { Name = name, Text = words, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(label, quiet ? 13 : 15);
        if (quiet) label.AddThemeColorOverride("font_color", Look.Quiet);
        PageLine(label, indent, above);
    }

    /// <summary>One of several, as M8 draws it: round buttons, one chosen; a greyed one says why in its tooltip; words under a choice say what it means.</summary>
    private VBoxContainer PageRadios(string name, (string Text, string Tip, string Under)[] choices, System.Func<int> on, System.Action<int> chosen, bool[]? ready = null, int indent = 0)
    {
        VBoxContainer radios = new() { Name = name };
        radios.AddThemeConstantOverride("separation", 2);
        ButtonGroup group = new();
        List<CheckBox> buttons = new();
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            CheckBox radio = new()
            {
                Name = "Choice" + i, Text = choices[i].Text, ButtonGroup = group, ButtonPressed = on() == i, FocusMode = Control.FocusModeEnum.None,
                Disabled = ready != null && i < ready.Length && !ready[i], TooltipText = Bones.Ui.Tips.Text(choices[i].Tip),
            };
            Look.FontSize(radio, 15);
            GiveTickLook(radio);
            radio.Toggled += pressed =>
            {
                if (!pressed) return;
                chosen(index);
                SaveLayout();
            };
            radios.AddChild(radio);
            buttons.Add(radio);
            if (choices[i].Under.Length > 0)
            {
                Label under = new() { Name = "Under" + i, Text = choices[i].Under, AutowrapMode = TextServer.AutowrapMode.WordSmart };
                Look.FontSize(under, 13);
                under.AddThemeColorOverride("font_color", Look.Quiet);
                MarginContainer inset = new();
                inset.AddThemeConstantOverride("margin_left", 30);
                inset.AddThemeConstantOverride("margin_bottom", 4);
                inset.AddChild(under);
                radios.AddChild(inset);
            }
        }
        _prefsRefresh.Add(() =>
        {
            for (int i = 0; i < buttons.Count; i++)
                if (buttons[i].ButtonPressed != (on() == i)) buttons[i].SetPressedNoSignal(on() == i);
        });
        PageLine(radios, indent);
        return radios;
    }

    /// <summary>A switch, as M8 draws it: ticked when on; greyed where its work is still to come, its tooltip saying why.</summary>
    private CheckBox PageCheck(string name, string words, string tip, System.Func<bool> on, System.Action<bool> set, bool ready = true, int indent = 0)
    {
        CheckBox tick = new() { Name = name, Text = words, ButtonPressed = on(), FocusMode = Control.FocusModeEnum.None, Disabled = !ready, TooltipText = Bones.Ui.Tips.Text(tip) };
        Look.FontSize(tick, 15);
        GiveTickLook(tick);
        tick.Toggled += pressed =>
        {
            set(pressed);
            SaveLayout();
        };
        _prefsRefresh.Add(() => { if (tick.ButtonPressed != on()) tick.SetPressedNoSignal(on()); });
        PageLine(tick, indent);
        return tick;
    }

    /// <summary>Space between one group of an M8 page and the next.</summary>
    private void PageGap(int px = 10) => _prefsPage.AddChild(new Control { CustomMinimumSize = new Vector2(0f, px), MouseFilter = Control.MouseFilterEnum.Ignore });

    // ---- Its switches and round buttons, as M8 draws them ------------------------------------------

    /// <summary>The icons of the window's switches and round buttons, made for the text size they were made at.</summary>
    private readonly Dictionary<string, ImageTexture> _prefsIcons = new();
    private int _prefsIconSize;

    /// <summary>
    /// A switch or a round button of this window drawn as M8 draws them: an
    /// empty box or ring that shows on the dark panel, the window's teal when
    /// on (a check in the box, a dot in the ring), dimmed when greyed.
    /// </summary>
    private void GiveTickLook(CheckBox box)
    {
        foreach ((string name, ImageTexture icon) in TickIcons()) box.AddThemeIconOverride(name, icon);
    }

    /// <summary>The same look for every other switch of the app: the engine's own empty box cannot be seen on the dark windows (Units and scale, Colour codes).</summary>
    private void GiveEveryTickItsLook()
    {
        Theme theme = ThemeDB.GetDefaultTheme();
        foreach ((string name, ImageTexture icon) in TickIcons()) theme.SetIcon(name, "CheckBox", icon);
    }

    /// <summary>The boxes and rings, on and off, greyed or not, drawn once for each text size.</summary>
    private Dictionary<string, ImageTexture> TickIcons()
    {
        int size = Look.Px(17);
        if (size != _prefsIconSize)
        {
            _prefsIcons.Clear();
            _prefsIconSize = size;
            foreach (bool round in new[] { false, true })
                foreach (bool on in new[] { false, true })
                    foreach (bool greyed in new[] { false, true })
                        _prefsIcons[(round ? "radio_" : "") + (on ? "checked" : "unchecked") + (greyed ? "_disabled" : "")] = ImageTexture.CreateFromImage(TickIcon(size, round, on, greyed));
        }
        return _prefsIcons;
    }

    /// <summary>One icon, drawn smooth at its size.</summary>
    private static Image TickIcon(int size, bool round, bool on, bool greyed)
    {
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        Color line = greyed ? Look.Line.Lerp(Look.Disabled, 0.55f) : Look.Quiet, fill = greyed ? Look.Disabled with { A = 0.55f } : Look.Accent, mark = Look.Panel;
        float half = size * 0.5f, outer = half - 1f, width = Mathf.Max(1.4f, size / 11f);
        static float Cover(float inside) => Mathf.Clamp(inside + 0.5f, 0f, 1f);
        // How far a spot is inside a rounded square (negative outside).
        float InSquare(float x, float y)
        {
            float corner = size * 0.2f, qx = Mathf.Abs(x) - (outer - corner), qy = Mathf.Abs(y) - (outer - corner);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).Length() + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
            return -outside;
        }
        // How far a spot is from the check's two strokes.
        static float FromSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
            return (p - (a + ab * t)).Length();
        }
        Vector2 c1 = new(size * 0.27f, size * 0.53f), c2 = new(size * 0.43f, size * 0.69f), c3 = new(size * 0.74f, size * 0.35f);
        for (int py = 0; py < size; py++)
            for (int px = 0; px < size; px++)
            {
                float x = px + 0.5f - half, y = py + 0.5f - half;
                Color colour = new(0f, 0f, 0f, 0f);
                if (round)
                {
                    float d = Mathf.Sqrt(x * x + y * y);
                    float ring = Mathf.Min(Cover(outer - d), Cover(d - (outer - width)));
                    Color ringColour = on ? fill : line;
                    colour = ringColour with { A = ringColour.A * ring };
                    if (on)
                    {
                        float dot = Cover(outer - width - Mathf.Max(1.6f, size / 7f) - d);
                        colour = colour.Blend(fill with { A = fill.A * dot });
                    }
                }
                else
                {
                    float inside = InSquare(x, y);
                    if (on)
                    {
                        colour = fill with { A = fill.A * Cover(inside) };
                        Vector2 p = new(px + 0.5f, py + 0.5f);
                        float check = Cover(Mathf.Max(1.1f, size / 9f) - Mathf.Min(FromSegment(p, c1, c2), FromSegment(p, c2, c3)));
                        colour = colour.Blend(mark with { A = check * Cover(inside) });
                    }
                    else
                    {
                        float edge = Mathf.Min(Cover(inside), Cover(width - inside));
                        colour = line with { A = line.A * edge };
                    }
                }
                image.SetPixel(px, py, colour);
            }
        return image;
    }

    private void OpeningScansPage()
    {
        PageHeading("Opening scans");
        PageRadios("ScanOpens", new[]
            {
                ("A scan opens as you last saw it", "Each scan opens as you last left it on this computer: its turn, zoom, display, colour map and slice. The model's menu › View › Open each scan as I left it is the same choice; a bookmark always shows its own view",
                    "its turn, zoom, display, colour map and slice"),
                ("A scan opens at its starting view", "Each scan opens at its starting view: the whole scan in the view, from its front once it is set up. Starting view (Home) always goes back there", ""),
            }, () => _openAsLeft ? 0 : 1, i => _openAsLeft = i == 0);
        PageCheck("OpenLastAtStart", "When the app starts, open the scan you looked at last",
            "When Bones starts, show the scan you looked at last, as you left it. Off (as it comes), Bones starts on the whole skeleton, with every group of the bone list closed",
            () => _openLastAtStart, on => _openLastAtStart = on);
    }

    private void UnitsPage()
    {
        PageHeading("Units");
        PageRadios("Units", new[]
            {
                ("Millimetres", "Every length in millimetres and every area in square millimetres: figures, rulers, grid and scale bars. The right edge's Measurements part has the same choice", ""),
                ("Inches", "Every length in inches and every area in square inches: figures, rulers, grid and scale bars. The right edge's Measurements part has the same choice", ""),
            }, () => Measure.Unit == LengthUnit.Inches ? 1 : 0, i => SetUnits(i == 1 ? LengthUnit.Inches : LengthUnit.Millimetres));
        PageCheck("ScaleWarnings", "Warn when a scan's scale has not been confirmed",
            "While a scan's units are not confirmed, the rulers take the warning colour, every figure is marked, and a button under the rulers' switches says why. Off, no scan is warned about",
            () => _scaleWarnings, SetScaleWarnings);
    }

    private void TooltipsPage()
    {
        PageHeading("Tooltips and help");
        const string later = NotReady + "how long tooltips wait before showing is still to come. Until then they show after half a second";
        PageCheck("ShowTooltips", "Show tooltips",
            "The words that show when the pointer rests on a button, a control or a menu line. Off, none shows anywhere in Bones, the short names of buttons without words included. The model's right-click, Display and Help have the same switch",
            () => _tooltipsOn, SetTooltipsShown);
        // Wait before showing, set in under Show tooltips as M8 draws it.
        HBoxContainer wait = new() { Name = "Wait" };
        wait.AddThemeConstantOverride("separation", 10);
        Label words = new() { Name = "WaitWords", Text = "Wait before showing", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(words, 15);
        words.AddThemeColorOverride("font_color", Look.Disabled);
        OptionButton choice = new() { Name = "TooltipWait", Disabled = true, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(later) };
        foreach (string item in new[] { "at once", "half a second", "one second" }) choice.AddItem(item);
        choice.Select(1);
        Look.FontSize(choice, 14);
        wait.AddChild(words);
        wait.AddChild(choice);
        PageLine(wait, indent: 26);
        PageCheck("ShowHints", "Show hints on the view",
            "The lines of help under the view: the mouse, touch, keys and menus. Display › Hints on the view is the same switch",
            () => !_helpFold.Folded, SetHintsShown);
        PageCheck("FOneForMore", "End tooltips with \"F1 for more\"",
            "Each tooltip then ends by saying that F1 opens the help on what it is about. F1 does so whether the words show or not",
            () => _helpHintOn, SetHelpHint);
        HBoxContainer again = new() { Name = "TutorialLine" };
        again.AddThemeConstantOverride("separation", 10);
        Button tutorial = new() { Name = "OpenTutorial", Text = "Tutorial…", FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text("The tutorial's lessons, with those done ticked (Help › Tutorial…)") };
        Look.FontSize(tutorial, 14);
        tutorial.Pressed += OpenTutorial;
        again.AddChild(tutorial);
        Button forget = new() { Name = "ForgetTutorial", Text = "Start the tutorial afresh", FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text("Untick every lesson of the tutorial, for someone else on this computer or to go round again. Nothing else is changed") };
        Look.FontSize(forget, 14);
        forget.Pressed += ForgetTutorial;
        again.AddChild(forget);
        PageGap(6);
        PageLine(again);
    }

    private void PerformancePage()
    {
        PageHeading("Performance");
        HBoxContainer share = new() { Name = "Share" };
        share.AddThemeConstantOverride("separation", 12);
        Label words = new() { Name = "ShareWords", Text = "Long work may use up to", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(words, 15);
        HSlider slider = new()
        {
            Name = "ShareSlider", MinValue = 10, MaxValue = 100, Step = 10, Value = System.Math.Round(LongWork.Share * 100), CustomMinimumSize = new Vector2(Look.Px(190), 24f),
            FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        Label percent = new() { Name = "SharePercent", VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(Look.Px(44), 0f), HorizontalAlignment = HorizontalAlignment.Right };
        Look.FontSize(percent, 15);
        Look.MakeStrong(percent);
        Label processor = new() { Name = "OfTheProcessor", Text = "of the processor", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(processor, 15);
        // The share, and what it gives on this computer (in the slider's tooltip).
        void Say()
        {
            percent.Text = $"{System.Math.Round(LongWork.Share * 100):0} %";
            slider.TooltipText = Bones.Ui.Tips.Text($"How much of this computer's processor long work may use: working out surfaces, colour maps, slices and figures. Now {LongWork.Threads} of its {System.Environment.ProcessorCount} processors. The window keeps its frame rate either way; less leaves more for other programs. Drag, or click along it");
        }
        Say();
        slider.ValueChanged += value =>
        {
            SetLongWorkShare(value / 100.0);
            Say();
        };
        slider.DragEnded += _ => SaveLayout();
        share.AddChild(words);
        share.AddChild(slider);
        share.AddChild(percent);
        share.AddChild(processor);
        _prefsRefresh.Add(() =>
        {
            if (!Mathf.IsEqualApprox((float)slider.Value, (float)System.Math.Round(LongWork.Share * 100))) slider.SetValueNoSignal(System.Math.Round(LongWork.Share * 100));
            Say();
        });
        PageLine(share);
        PageWords("PrepareWords", "Prepare colour maps in the background:", quiet: false, above: 8);
        PageRadios("PrepareMaps", new[]
            {
                ("for the scan on show", "Once a scan has been on show a moment, its colour maps are worked out quietly and kept, so that choosing one shows it at once. While they are prepared, \"Preparing maps…\" shows under the view; clicking it stops it for that scan", ""),
                ("never", "Colour maps are worked out only when one is chosen", ""),
                ("for the whole collection, while the app is idle", NotReady + "preparing every scan's maps while the app is idle is still to be built", ""),
            }, () => _prepareMaps ? 0 : 1, SetPrepareMaps, ready: new[] { true, true, false }, indent: 20);
        HBoxContainer kept = new() { Name = "Kept" };
        kept.AddThemeConstantOverride("separation", 14);
        Label size = new() { Name = "KeptSize", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(size, 14);
        size.AddThemeColorOverride("font_color", Look.Quiet);
        Button clear = new() { Name = "ClearKept", Text = "Clear them…", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 30f) };
        Look.FontSize(clear, 14);
        void Measured()
        {
            string folder = MapStoreFolder();
            long bytes = MapStore.SizeOf(folder);
            size.Text = folder.Length == 0 ? "Maps and surfaces kept on this computer: none in this run" : $"Maps and surfaces kept on this computer: {MapStore.SizeWords(bytes)}";
            clear.Disabled = bytes <= 0;
            clear.TooltipText = Bones.Ui.Tips.Text(bytes > 0
                ? $"Delete the colour maps and surfaces kept on this computer ({MapStore.SizeWords(bytes)}). They were worked out once and kept so that they come back at once; they are worked out again when next wanted. You are asked first"
                : "No maps or surfaces are kept on this computer yet");
        }
        Measured();
        clear.Pressed += () => AskToClearKept(Measured);
        kept.AddChild(size);
        kept.AddChild(clear);
        PageLine(kept, above: 10);
    }

    private void PlacingPointsPage()
    {
        PageHeading("Placing points");
        PageCheck("Magnifier", "Show the magnifier while placing points",
            $"While a feature, a measurement or the spots of a slice are being placed, a round window beside the pointer shows the spot under it {Bones.View.Loupe.Strength:0} times closer. M turns it on and off while placing; the Mark and Measure menus have it too",
            () => _loupeOn, SetLoupe);
    }

    private void WindowPage()
    {
        PageHeading("View panels", isNew: true);
        HBoxContainer limit = new() { Name = "Limit" };
        limit.AddThemeConstantOverride("separation", 6);
        Button fewer = new() { Name = "Fewer", Text = "−", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f) };
        LineEdit count = new() { Name = "Count", Alignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(46f, 30f), MaxLength = 2, SelectAllOnFocus = true };
        Button more = new() { Name = "More", Text = "+", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f) };
        Label range = new() { Name = "Range", Text = $"from 1 to {ViewPanelLimitMost}", VerticalAlignment = VerticalAlignment.Center };
        foreach (Control control in new Control[] { fewer, count, more, range }) Look.FontSize(control, 14);
        range.AddThemeColorOverride("font_color", Look.Quiet);
        void Say()
        {
            count.Text = _viewPanelLimit.ToString();
            fewer.Disabled = _viewPanelLimit <= 1;
            more.Disabled = _viewPanelLimit >= ViewPanelLimitMost;
            fewer.TooltipText = Bones.Ui.Tips.Text(_viewPanelLimit <= 1 ? "One is the fewest" : $"Allow one fewer view panel open at once ({_viewPanelLimit - 1}). Panels already open stay open");
            more.TooltipText = Bones.Ui.Tips.Text(_viewPanelLimit >= ViewPanelLimitMost ? $"{ViewPanelLimitMost} is the most" : $"Allow one more view panel open at once ({_viewPanelLimit + 1})");
            count.TooltipText = Bones.Ui.Tips.Text($"The most view panels open at once: {_viewPanelLimit}. Type a number from 1 to {ViewPanelLimitMost} and press Enter, or use − and +");
        }
        void Typed()
        {
            if (int.TryParse(count.Text.Trim(), out int wanted)) SetPanelLimit(wanted);
            Say();
        }
        fewer.Pressed += () => { SetPanelLimit(_viewPanelLimit - 1); Say(); };
        more.Pressed += () => { SetPanelLimit(_viewPanelLimit + 1); Say(); };
        count.TextSubmitted += _ => Typed();
        count.FocusExited += Typed;
        Say();
        _prefsRefresh.Add(() => { if (!count.HasFocus() && count.Text != _viewPanelLimit.ToString()) Say(); });
        limit.AddChild(fewer);
        limit.AddChild(count);
        limit.AddChild(more);
        limit.AddChild(range);
        PageRow("Open at once, at most", limit,
            "Each panel draws the scan again. On a slower laptop keep it low; Bones lowers it for you if the window falls below 30 frames a second, and says so.", "LimitRow");
        PageRow("A new panel", PageChoice("NewPanel", new[]
            {
                ("Turns on its own", "A new view panel turns only when you turn it"),
                ("Turns with the main view", "A new view panel turns as the main view turns, keeping the side it looks from"),
            }, () => _newPanelsLinked ? 1 : 0, i => _newPanelsLinked = i == 1),
            "How a panel starts; its link on its strip changes it at any time.", "NewPanelRow");
        PageRow("Between runs", PageChoice("BetweenRuns", new[]
            {
                ("Keep them", "The view panels open when Bones closes open again the next time it starts on that scan"),
                ("Start without", "Bones starts with no view panels open; none are kept between runs"),
            }, () => _panelsBetweenRuns ? 0 : 1, i => _panelsBetweenRuns = i == 0),
            "Kept with the window's layout; a bookmark keeps them too.", "BetweenRunsRow");

        // The three looks of page P1-ball: all three built, one chosen here (answer 6 of D-221).
        PageGap(6);
        PageHeading("The turning ball and the light", isNew: true);
        PageRow("Their look", PageChoice("BallLook", new[]
            {
                (BallLookNames[0], "A shaded ball: its three circles turn with the scan, the ends facing you are solid and those behind faint, and its ticked ring lights where you take hold of it. The light is a lit ball with the sun on it and a slim slider for how bright it is"),
                (BallLookNames[1], "Lines only, quieter: the three lines through the middle, each end a labelled pill in its colour, and a thin ticked ring. The light is a ring for where it comes from and an arc for how high, with the same in words"),
                (BallLookNames[2], "The scan's named sides as a cube, as drawing and imaging programs have: click a face, an edge or a corner to look from there; its ring rolls the scan. The light is the lit ball, as with the globe"),
            }, () => (int)_ballLook, i => SetBallLook((BallLook)i)),
            "Only the look differs; the view cube adds its edges and corners.", "BallLookRow");
        PageCheck("BallsShrink", "Small until pointed at",
            "The turning ball and the light are drawn small in the view's corner, to leave the model its room, and grow to their full size while the pointer is over them or one is being dragged. Off, they stay at full size",
            () => _ballsShrink, SetBallsShrink);
    }

    // ---- The choices -----------------------------------------------------------------------------

    /// <summary>The most view panels open at once, from 1 to 12 (P1-prefs). Panels already open stay open: past the limit, new ones are refused.</summary>
    private void SetPanelLimit(int limit)
    {
        int wanted = Mathf.Clamp(limit, 1, ViewPanelLimitMost);
        if (wanted == _viewPanelLimit) return;
        _viewPanelLimit = wanted;
        if (_panelLimitNote.Visible && _viewPanels.Count < _viewPanelLimit) _panelLimitNote.Visible = false;
        SaveLayout();
        UpdateStatus();
    }

    /// <summary>
    /// Draw the turning ball and the light in one of the three looks (P1-ball).
    /// The globe's and the view cube's light has a slider of its own for how
    /// bright it is; the clean rings' keeps − and + under its dial.
    /// </summary>
    private void SetBallLook(BallLook look)
    {
        _ballLook = look;
        _gizmo.Look = look;
        _lightBall.Look = look;
        _lightRow.Visible = look == BallLook.CleanRings;
    }

    /// <summary>Warn about a scan whose scale is not confirmed, or not: the scan on show and the other scans in panels written again if so.</summary>
    private void SetScaleWarnings(bool on)
    {
        if (_scaleWarnings == on) return;
        _scaleWarnings = on;
        if (_specimenOnShow != null && ScaleOnShow() is { } scale && UseScale(scale, _specimenOnShow.Id)) _modelPanel.RefreshFigures();
        foreach (HeldScan held in _heldScans.Where(h => h.IsReady).ToList()) DrawHeldMarks(held);
    }

    private void SetHintsShown(bool shown)
    {
        if (_helpFold.Folded != shown) return;
        _helpFold.Folded = !shown;
        WindowChanged();
    }

    /// <summary>How much of the processor long work may use (M8, R-40): 10 % to all of it.</summary>
    private static void SetLongWorkShare(double share)
    {
        double wanted = System.Math.Clamp(System.Math.Round(share, 2), 0.1, 1.0);
        if (System.Math.Abs(wanted - LongWork.Share) > 1e-6) LongWork.UseShare(wanted);
    }

    /// <summary>Prepare colour maps in the background for the scan on show, or never; the third choice is still to be built.</summary>
    private void SetPrepareMaps(int choice)
    {
        // Preparing under way stops at the next frame (PollMapPreparation); turned back on, it starts again by itself for the scan on show.
        _prepareMaps = choice == 0;
    }

    /// <summary>What to do once the maps and surfaces have been cleared: the page's figure measured again.</summary>
    private System.Action? _clearedThen;

    /// <summary>Clear them…: the maps and surfaces kept on this computer cleared once the person has said so.</summary>
    private void AskToClearKept(System.Action then)
    {
        string folder = MapStoreFolder();
        long bytes = MapStore.SizeOf(folder);
        if (folder.Length == 0 || bytes <= 0) return;
        if (_prefsClearDialog == null)
        {
            _prefsClearDialog = new ConfirmationDialog
            {
                Name = "ClearKept", Unresizable = false, Title = "Clear the maps and surfaces", OkButtonText = "Clear them", CancelButtonText = "Keep them",
                DialogAutowrap = true, MinSize = new Vector2I(520, 0),
            };
            _prefsClearDialog.Confirmed += () =>
            {
                ClearKeptMaps();
                _clearedThen?.Invoke();
            };
            AddChild(_prefsClearDialog);
        }
        _clearedThen = then;
        _prefsClearDialog.DialogText = $"Clear the colour maps and surfaces kept on this computer ({MapStore.SizeWords(bytes)})?\n\nThey are worked out again the next time they are wanted, which takes a moment for a large scan. Nothing else is touched.";
        _prefsClearDialog.PopupCentered();
    }

    /// <summary>Delete the maps and surfaces kept on this computer (they are worked out again when wanted). Returns how many files went.</summary>
    private int ClearKeptMaps() => MapStore.Clear(MapStoreFolder());

    /// <summary>Put a section's choices back as Bones starts (Put them back).</summary>
    private void PutPreferencesBack(PreferencePart part)
    {
        switch (part)
        {
            case PreferencePart.OpeningScans:
                _openAsLeft = true;
                _openLastAtStart = false;
                break;
            case PreferencePart.Units:
                if (Measure.Unit != LengthUnit.Millimetres) SetUnits(LengthUnit.Millimetres);
                SetScaleWarnings(true);
                break;
            case PreferencePart.TooltipsAndHelp:
                SetTooltipsShown(true);
                SetHintsShown(true);
                SetHelpHint(true);
                break;
            case PreferencePart.Performance:
                SetLongWorkShare(LongWork.DefaultShare);
                SetPrepareMaps(0);
                break;
            case PreferencePart.PlacingPoints:
                SetLoupe(true);
                break;
            case PreferencePart.Colours:
                SetColourList(ColourList.AtStart);
                break;
            case PreferencePart.Keys:
                _keys.Clear();
                KeysChanged();
                break;
            default:
                SetPanelLimit(ViewPanelLimitAtStart);
                _newPanelsLinked = false;
                _panelsBetweenRuns = true;
                SetBallLook(BallLook.Globe);
                _ballsShrink = true;
                break;
        }
        SaveLayout();
        ShowPreferencePart(part);
    }

    /// <summary>Each frame while Preferences is open: its page put in step with choices made elsewhere (twice a second).</summary>
    private void PollPreferences()
    {
        if (_prefsWindow is not { Visible: true }) return;
        ulong now = Time.GetTicksMsec();
        if (now - _prefsRefreshedAt < 500) return;
        _prefsRefreshedAt = now;
        RefreshPreferences();
    }

    private void RefreshPreferences()
    {
        if (_prefsWindow is not { Visible: true }) return;
        foreach (System.Action refresh in _prefsRefresh) refresh();
    }

    // ---- Kept with the layout --------------------------------------------------------------------

    /// <summary>Into the layout: the choices Preferences holds that are not kept with it already (units, hints, the magnifier and how a scan opens are).</summary>
    private void SavePreferences(ConfigFile file)
    {
        file.SetValue("panels", "limit", _viewPanelLimit);
        file.SetValue("panels", "new_turns_with_main", _newPanelsLinked);
        // A new key: the old one (on, as it then came) is left behind, so that every computer opens on the whole skeleton until the person asks otherwise.
        file.SetValue("view", "open_last_scan_at_start", _openLastAtStart);
        file.SetValue("view", "scale_warnings", _scaleWarnings);
        file.SetValue("view", "tooltips", _tooltipsOn);
        file.SetValue("view", "help_hint", _helpHintOn);
        SaveTutorial(file);
        file.SetValue("performance", "share", LongWork.Share);
        file.SetValue("performance", "prepare_maps", _prepareMaps ? "scan" : "never");
        file.SetValue("view", "ball_look", BallLookKept[(int)_ballLook]);
        file.SetValue("view", "balls_shrink", _ballsShrink);
        file.SetValue("colours", "list", ColourList.Kept());
        file.SetValue("keys", "given", KeysKept());
    }

    /// <summary>From the layout, at start (called from LoadLayout only: a test reading a layout back keeps its own settings).</summary>
    private void ReadPreferences(ConfigFile file)
    {
        _viewPanelLimit = Mathf.Clamp(file.GetValue("panels", "limit", ViewPanelLimitAtStart).AsInt32(), 1, ViewPanelLimitMost);
        _newPanelsLinked = file.GetValue("panels", "new_turns_with_main", false).AsBool();
        _openLastAtStart = file.GetValue("view", "open_last_scan_at_start", false).AsBool();
        _scaleWarnings = file.GetValue("view", "scale_warnings", true).AsBool();
        _tooltipsOn = file.GetValue("view", "tooltips", true).AsBool();
        _helpHintOn = file.GetValue("view", "help_hint", true).AsBool();
        ReadTutorial(file);
        WatchTooltips();
        SetLongWorkShare(file.GetValue("performance", "share", LongWork.DefaultShare).AsDouble());
        _prepareMaps = file.GetValue("performance", "prepare_maps", "scan").AsString() != "never";
        _ballsShrink = file.GetValue("view", "balls_shrink", true).AsBool();
        ColourList.Read(file.GetValue("colours", "list", "").AsString());
        ReadKeys(file.GetValue("keys", "given", "").AsString());
        // A look this version does not know is the globe.
        SetBallLook((BallLook)System.Math.Max(0, System.Array.IndexOf(BallLookKept, file.GetValue("view", "ball_look", BallLookKept[0]).AsString())));
    }

    // ---- The limit lowered when the window is slow (P1-prefs) --------------------------------------

    /// <summary>Lower the limit when the window is slow while panels draw: in the app; tests turn it on for themselves.</summary>
    private bool _lowerLimitWhenSlow = LayoutIsKept;
    /// <summary>Frames in which a view panel drew, over the last few seconds: when, and how long each took.</summary>
    private readonly Queue<(ulong At, double Seconds)> _panelFrames = new();
    private int _panelDrawsSeen;
    /// <summary>No frame is timed until then: just after a panel opens (it draws its scan the first time) and just after the limit was lowered.</summary>
    private ulong _panelsQuietUntil;
    /// <summary>Over how long frames are looked at; how many seconds of them must be panels' to count; a frame longer than this is a hitch (a file read, a first drawing), not counted.</summary>
    private const ulong SlowWindowMsec = 5000, QuietAfterOpeningMsec = 5000, QuietAfterLoweringMsec = 30000;
    private const double SlowCountsAfter = 3.0, HitchSeconds = 0.25, SlowFrameRate = 30.0;

    /// <summary>Each frame (from PollViewPanels): a frame in which a panel drew is timed, and the limit lowered when they have been below 30 frames a second for long enough.</summary>
    private void WatchPanelFrameRate()
    {
        int draws = 0;
        foreach (ViewPanel panel in _viewPanels) draws += panel.Draws;
        bool drew = draws != _panelDrawsSeen;
        _panelDrawsSeen = draws;
        if (!_lowerLimitWhenSlow) return;
        bool counts = drew && _viewPanels.Count > 0 && !ScanIsLoading && _heldScans.All(h => h.Reading == null)
            && GetWindow().HasFocus() && DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Minimized;
        if (NotePanelFrame(Time.GetTicksMsec(), GetProcessDeltaTime(), counts)) LowerPanelLimit();
    }

    /// <summary>Note a frame: true when, over the last five seconds, panels drew for three seconds or more at under 30 frames a second.</summary>
    private bool NotePanelFrame(ulong now, double seconds, bool counts)
    {
        while (_panelFrames.Count > 0 && now - _panelFrames.Peek().At > SlowWindowMsec) _panelFrames.Dequeue();
        if (!counts || now < _panelsQuietUntil || seconds > HitchSeconds || seconds <= 0) return false;
        _panelFrames.Enqueue((now, seconds));
        double total = 0;
        foreach ((_, double each) in _panelFrames) total += each;
        if (total < SlowCountsAfter || _panelFrames.Count / total >= SlowFrameRate) return false;
        _panelFrames.Clear();
        _panelsQuietUntil = now + QuietAfterLoweringMsec;
        return true;
    }

    /// <summary>A panel has just opened: its first drawings are not timed.</summary>
    private void QuietPanelFrames() => _panelsQuietUntil = System.Math.Max(_panelsQuietUntil, Time.GetTicksMsec() + QuietAfterOpeningMsec);

    /// <summary>The window was slow with panels drawing: the most open at once becomes one fewer than are open (never below one, never closing one), kept, and said.</summary>
    private void LowerPanelLimit()
    {
        int open = _viewPanels.Count;
        int lower = Mathf.Max(1, Mathf.Min(_viewPanelLimit, open) - 1);
        if (lower >= _viewPanelLimit) return;
        _viewPanelLimit = lower;
        SaveLayout();
        UpdateStatus();
        RefreshPreferences();
        ShowPanelLimitWords($"The window fell below 30 frames a second with {(open == 1 ? "one view panel" : $"{open} view panels")} open, so the most open at once is now {lower}. "
            + "Panels already open stay open. Preferences › Window sets it.");
    }
}
