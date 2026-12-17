// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// The right edge, "View and measurements" (M12, stage B3, D-189): one panel
/// of parts, each with its heading: On now (each thing that is not as the
/// app starts; a click puts it back), Display (how the scan is drawn, in
/// rows of one-click choices, with the colour map's key under its row),
/// Turning (the named views, the turn buttons and Spin), Measurements
/// (the rest of the height while open), Points and notes, About this scan, and Set up (or, for a
/// scan that is not one's own while not building content, Views). The Mark
/// and Measure menus keep their titles in the panel's heading (D-187).
/// Which parts are open is kept with the window's layout. Each part can be
/// dragged by its heading to a new place among the others (the
/// request of 2026-12-02, D-212); the order is kept with the layout too, and
/// Put the window back puts it back as the app first starts.
/// </summary>
public partial class Main
{
    private Bones.Ui.Part _onNowPart = null!, _displayPart = null!, _turningPart = null!, _measuresPart = null!, _marksPart = null!, _aboutPart = null!, _setupPart = null!;
    private VBoxContainer _onNowList = null!;
    private Label _onNowEmpty = null!;
    private Bones.Ui.ChoiceRow _surfaceChoice = null!, _reliefChoice = null!, _lightChoice = null!, _mapChoice = null!, _detailChoice = null!, _sectionChoice = null!, _projectionChoice = null!, _unitsChoice = null!;
    private Button _edgesButton = null!, _trianglesButton = null!, _insideButton = null!, _scaleBarButton = null!, _directionsButton = null!, _putAllBack = null!;
    private readonly Button[] _backdropButtons = new Button[4];
    private Control _detailRow = null!, _keyRow = null!;
    private Bones.Ui.MapKeyBar _mapKeyBar = null!;
    private Label _mapKeyLow = null!, _mapKeyMiddle = null!, _mapKeyHigh = null!, _mapKeyHere = null!;
    private Button _mapKeyLook = null!;
    private RichTextLabel _aboutPartText = null!;
    private Button _aboutPartCopy = null!;
    private Control _mapLegendHolder = null!;
    private Button _measuresAdd = null!, _marksAdd = null!;
    private bool _fillingRightEdge;
    // A part dragged by its heading: which, where the pointer is, and the line that shows where it would go.
    private Bones.Ui.Part? _partMoving;
    private Vector2 _partMoveAt;
    private ColorRect? _partDropLine;

    /// <summary>The parts of the right edge, by the word they are kept under in the layout, in the order they first come in.</summary>
    private IEnumerable<(string Key, Bones.Ui.Part Part)> RightParts => new[]
    {
        ("on_now", _onNowPart), ("display", _displayPart), ("turning", _turningPart), ("measurements", _measuresPart),
        ("checklist", _checklistPart), ("facts", _factsPart), ("points", _marksPart), ("about", _aboutPart), ("setup", _setupPart),
    };

    /// <summary>The parts open as the app first starts (M12, S2-checklist, S7-facts): On now, Display, Measurements, the landmark checklist and Facts; Turning, Points and notes, About this scan and Set up folded.</summary>
    private static readonly HashSet<string> RightPartsOpenAtStart = new() { "on_now", "display", "measurements", "checklist", "facts" };

    /// <summary>The parts' order as the app first starts (M12).</summary>
    private static readonly string[] RightPartsOrderAtStart = { "on_now", "display", "turning", "measurements", "checklist", "facts", "points", "about", "setup" };

    /// <summary>Build the right edge's parts into the panel, once the panel and its pages are made.</summary>
    private void BuildRightEdge()
    {
        VBoxContainer parts = _modelPanel.Parts;

        // ---- On now
        VBoxContainer onNow = new() { Name = "OnNow" };
        onNow.AddThemeConstantOverride("separation", 0);
        _onNowEmpty = new Label { Text = "Everything is as the app starts.", MouseFilter = Control.MouseFilterEnum.Ignore };
        _onNowEmpty.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_onNowEmpty, 14);
        onNow.AddChild(Padded(_onNowEmpty, 14, 4));
        _onNowList = new VBoxContainer { Name = "OnNowList" };
        _onNowList.AddThemeConstantOverride("separation", 0);
        onNow.AddChild(_onNowList);
        _onNowPart = NewRightPart("On now", onNow, "What is not as the app starts: how the scan is drawn, a slice, a colour map, Spin, a chosen turning point. Click one to put it back");
        _onNowPart.Name = "OnNowPart";
        parts.AddChild(_onNowPart);
        // While a feature is placed: what is placed, its hint and its buttons (M12-placing).
        parts.AddChild(_modelPanel.PlacingBox);

        // ---- Display
        _displayPart = NewRightPart("Display", BuildDisplayRows(), "How the scan is drawn: its surface, relief, light, colour map, slice, projection, what is shown over it, the background and the units");
        _displayPart.Name = "DisplayPart";
        _putAllBack = LinkButton("Put it all back", "Put the display back as it started: perspective, as scanned, a dark background and soft relief; no triangles, tint, edge shading, scale bar or direction marks; no colour map; any slice removed",
            () => ResetDisplay());
        _putAllBack.Name = "PutItAllBack";
        _displayPart.AddToHeader(_putAllBack);
        parts.AddChild(_displayPart);

        // ---- Turning: the named views, the turn buttons and Spin
        VBoxContainer turning = new() { Name = "Turning" };
        turning.AddThemeConstantOverride("separation", 8);
        GridContainer views = new() { Name = "NamedViews", Columns = 3 };
        views.AddThemeConstantOverride("h_separation", 4);
        views.AddThemeConstantOverride("v_separation", 4);
        BuildViewButtons(views);
        turning.AddChild(views);
        Button resetView = new() { Text = "Reset the view  (Home)", CustomMinimumSize = new Vector2(0f, 34f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Put the view back as it started: orientation, zoom and centre (Home)") };
        Bones.Ui.Look.FontSize(resetView, 14);
        resetView.Pressed += () => _rig.ResetView();
        turning.AddChild(resetView);
        turning.AddChild(BuildTurnButtons());
        _turningPart = NewRightPart("Turning", Padded(turning, 12, 6), "The scan's six named views, a button to put the view back, quarter and half turns, and Spin");
        _turningPart.Name = "TurningPart";
        _turningPart.Quiet = "named views, Spin, turn buttons";
        parts.AddChild(_turningPart);

        // ---- Measurements: the rest of the height while open; folded to its heading like the other parts
        _measuresPart = NewRightPart("Measurements", Padded(_modelPanel.MeasuresPage, 12, 6),
            "The scan's measurements and kept slices, one to a row: click one to choose it and see its figures; + adds one (the Measure menu); ⤢ opens the full table");
        _measuresPart.Name = "MeasurementsPart";
        _measuresPart.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _measuresPart.Toggled += FitMeasuresPart;
        _modelPanel.MeasuresPage.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _measuresPart.Content.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _measuresAdd = HeaderButton("+", "Add a measurement: the Measure menu, each kind saying what you click", () => OpenRightMenu(MenuMeasure, _measuresAdd));
        _measuresPart.AddToHeader(_measuresAdd);
        _measuresPart.AddToHeader(HeaderButton("⤢", "The full table of measurements: every feature and measurement of the scan, beside the view, to sort, copy or save (the model's menu › Measure › Table of measurements…)", OpenMeasurementTable));
        parts.AddChild(_measuresPart);

        // ---- The landmark checklist (L-05, S2-checklist)
        BuildChecklistPart(parts);

        // ---- Facts (Stage 10, S7-facts and S7-bone)
        BuildFactsPart(parts);

        // ---- Points and notes
        _marksPart = NewRightPart("Points and notes", Padded(_modelPanel.MarksPage, 12, 6), "The scan's points, lines, round areas and painted areas, with their names and notes");
        _marksPart.Name = "PointsPart";
        _marksAdd = HeaderButton("+", "Add a point, a line, an area or a painted area: the Mark menu", () => OpenRightMenu(MenuMark, _marksAdd));
        _marksPart.AddToHeader(_marksAdd);
        parts.AddChild(_marksPart);

        // ---- About this scan
        VBoxContainer about = new() { Name = "About" };
        about.AddThemeConstantOverride("separation", 6);
        _aboutPartText = new RichTextLabel
        {
            Name = "AboutPartText",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            SelectionEnabled = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Text = "No scan is on show.",
        };
        Bones.Ui.Look.FontSize(_aboutPartText, 14, "normal_font_size");
        Bones.Ui.Look.FontSize(_aboutPartText, 14, "bold_font_size");
        about.AddChild(_aboutPartText);
        HBoxContainer aboutButtons = new();
        aboutButtons.AddThemeConstantOverride("separation", 12);
        _aboutPartCopy = LinkButton("Copy", "Put all of this on the clipboard as text, to paste into notes or a lab book", () => DisplayServer.ClipboardSet(_aboutPlain));
        aboutButtons.AddChild(_aboutPartCopy);
        aboutButtons.AddChild(LinkButton("Open in a window", "The same page in a window of its own, larger (the model's menu › This scan › About this scan… opens it too)", OpenAboutScan));
        about.AddChild(aboutButtons);
        _aboutPart = NewRightPart("About this scan", Padded(about, 12, 6), "The scan's record (where it came from, its licence) and its whole figures: size, surface area, volume, pieces and how fine it is");
        _aboutPart.Name = "AboutPart";
        _aboutPart.Toggled += () => { if (_aboutPart.Open && _specimenOnShow != null && _surface == null) EnsureSurface(); };
        parts.AddChild(_aboutPart);

        // ---- Set up (or Views)
        _setupPart = NewRightPart("Set up", Padded(_modelPanel.SetupPage, 12, 6), "The names of the scan's views and the way it sits and, for whoever may change the scan, its side of the body and its bone");
        _setupPart.Name = "SetUpPart";
        parts.AddChild(_setupPart);

        foreach ((_, Bones.Ui.Part part) in RightParts) part.Open = RightPartsOpenAtStart.Contains(KeyOf(part));
        // Each part can be dragged by its heading to a new place; a line shows where it would go.
        _partDropLine = new ColorRect { Name = "PartDropLine", Color = Bones.Ui.Look.Accent, TopLevel = true, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 50 };
        _modelPanel.AddChild(_partDropLine);
        foreach ((_, Bones.Ui.Part part) in RightParts)
        {
            part.Movable = true;
            part.MoveBegun += PartMoveBegun;
            part.MoveDragged += PartMoveDragged;
            part.MoveEnded += PartMoveEnded;
        }
        _modelPanel.PagesChanged += RefreshRightPages;
        _modelPanel.UncoverWanted += id => CoverShow(id);
        _modelPanel.PageWanted += ShowRightPage;
        RefreshRightPages();
        RefreshRightEdge();
        BuildAboutWindow();
    }

    private string KeyOf(Bones.Ui.Part part) => RightParts.First(p => p.Part == part).Key;

    // ---- Moving a part by dragging its heading -------------------------------------------------

    /// <summary>The parts' keys in the order they are in now, from the top.</summary>
    private List<string> RightPartsInOrder() => _modelPanel.Parts.GetChildren().OfType<Bones.Ui.Part>().Select(KeyOf).ToList();

    /// <summary>
    /// Put the parts in an order, by their keys: keys not known are passed
    /// over, and any part not named comes after, in the order the app first
    /// has. The box shown while a feature is placed stays under On now.
    /// </summary>
    private void SetRightPartsOrder(IEnumerable<string> keys)
    {
        if (_onNowPart == null || RightParts.Any(p => p.Part == null)) return;
        VBoxContainer parts = _modelPanel.Parts;
        List<string> order = keys.Where(k => RightParts.Any(p => p.Key == k)).Distinct().ToList();
        // A part not named (one new since the order was kept) goes after the part it follows as the app first has them.
        for (int i = 0; i < RightPartsOrderAtStart.Length; i++)
        {
            string key = RightPartsOrderAtStart[i];
            if (order.Contains(key)) continue;
            int after = i > 0 ? order.IndexOf(RightPartsOrderAtStart[i - 1]) : -1;
            order.Insert(after >= 0 ? after + 1 : order.Count, key);
        }
        int index = 0;
        foreach (string key in order)
        {
            Bones.Ui.Part part = RightParts.First(p => p.Key == key).Part;
            parts.MoveChild(part, index++);
            if (part == _onNowPart) parts.MoveChild(_modelPanel.PlacingBox, index++);
        }
    }

    /// <summary>
    /// Where a part let go at a point would go: its place among the other
    /// parts (counted in the order they are in, without it), and the height
    /// on the window of the line that shows it. A part goes before the first
    /// shown part whose middle is below the pointer, or after the last.
    /// </summary>
    private (int Slot, float LineY) PartDropSlot(Bones.Ui.Part moving, Vector2 at)
    {
        List<Bones.Ui.Part> others = _modelPanel.Parts.GetChildren().OfType<Bones.Ui.Part>().Where(p => p != moving).ToList();
        Bones.Ui.Part? lastShown = null;
        for (int i = 0; i < others.Count; i++)
        {
            if (!others[i].Visible) continue;
            Rect2 rect = others[i].GetGlobalRect();
            if (at.Y < rect.Position.Y + rect.Size.Y * 0.5f) return (i, rect.Position.Y);
            lastShown = others[i];
        }
        if (lastShown == null) return (others.Count, moving.GetGlobalRect().Position.Y);
        return (others.IndexOf(lastShown) + 1, lastShown.GetGlobalRect().End.Y);
    }

    private void PartMoveBegun(Bones.Ui.Part part)
    {
        _partMoving = part;
        // The part dragged is dimmed where it is until it is let go.
        part.Modulate = new Color(1f, 1f, 1f, 0.45f);
    }

    private void PartMoveDragged(Bones.Ui.Part part, Vector2 at)
    {
        if (_partMoving != part) return;
        _partMoveAt = at;
        ShowPartDropLine();
    }

    /// <summary>The line between two parts where the one dragged would go, kept inside the part of the panel that shows.</summary>
    private void ShowPartDropLine()
    {
        if (_partMoving == null || _partDropLine == null) return;
        ScrollContainer scroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        Rect2 room = scroll.GetGlobalRect();
        float y = Mathf.Clamp(PartDropSlot(_partMoving, _partMoveAt).LineY - 1.5f, room.Position.Y, room.End.Y - 3f);
        _partDropLine.Position = new Vector2(room.Position.X + 4f, y);
        _partDropLine.Size = new Vector2(Mathf.Max(0f, room.Size.X - 8f), 3f);
        _partDropLine.Visible = true;
    }

    private void PartMoveEnded(Bones.Ui.Part part, Vector2 at, bool dropped)
    {
        part.Modulate = Colors.White;
        if (_partDropLine != null) _partDropLine.Visible = false;
        _partMoving = null;
        if (!dropped) return;
        MovePartTo(part, PartDropSlot(part, at).Slot);
    }

    /// <summary>Move a part to a place among the others (counted without it), and keep the order with the layout.</summary>
    private void MovePartTo(Bones.Ui.Part part, int slot)
    {
        List<string> before = RightPartsInOrder();
        string key = KeyOf(part);
        List<string> order = before.Where(k => k != key).ToList();
        order.Insert(Mathf.Clamp(slot, 0, order.Count), key);
        if (order.SequenceEqual(before)) return;
        SetRightPartsOrder(order);
        SaveLayout();
    }

    /// <summary>Each frame while a part is dragged: near the top or the foot of the panel the parts scroll, so that a part can be taken past what shows.</summary>
    private void PollPartMove(double delta)
    {
        if (_partMoving == null) return;
        if (!_partMoving.IsVisibleInTree())
        {
            _partMoving.CancelMove();
            return;
        }
        ScrollContainer scroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        Rect2 room = scroll.GetGlobalRect();
        const float edge = 40f;
        int step = Mathf.Max(1, Mathf.RoundToInt((float)delta * 600f));
        int was = scroll.ScrollVertical;
        if (_partMoveAt.Y < room.Position.Y + edge) scroll.ScrollVertical = was - step;
        else if (_partMoveAt.Y > room.End.Y - edge) scroll.ScrollVertical = was + step;
        if (scroll.ScrollVertical != was) ShowPartDropLine();
    }

    /// <summary>Measurements takes the rest of the panel's height while it is open, and only its heading's while folded.</summary>
    private void FitMeasuresPart()
    {
        if (_measuresPart == null) return;
        _measuresPart.SizeFlagsVertical = _measuresPart.Open ? Control.SizeFlags.ExpandFill : Control.SizeFlags.ShrinkBegin;
    }

    private Bones.Ui.Part NewRightPart(string title, Control content, string tip)
    {
        Bones.Ui.Part part = new(title, content) { Tip = tip };
        part.Toggled += () =>
        {
            SaveLayout();
            if (part == _displayPart) PollPanelKey();
        };
        return part;
    }

    private static MarginContainer Padded(Control content, int sides, int topAndBottom)
    {
        MarginContainer margin = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_left", sides);
        margin.AddThemeConstantOverride("margin_right", sides);
        margin.AddThemeConstantOverride("margin_top", topAndBottom);
        margin.AddThemeConstantOverride("margin_bottom", topAndBottom + 2);
        margin.AddChild(content);
        return margin;
    }

    /// <summary>A small button in a part's heading: + or ⤢.</summary>
    private static Button HeaderButton(string text, string tip, System.Action pressed)
    {
        Button button = new() { Text = text, Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(26f, 26f), TooltipText = Bones.Ui.Tips.Text(tip) };
        Bones.Ui.Look.FontSize(button, 16);
        button.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        button.AddThemeColorOverride("font_hover_color", Bones.Ui.Look.Text);
        button.Pressed += pressed;
        return button;
    }

    /// <summary>Words that act, in the accent colour: "Put it all back", "Colours and range…".</summary>
    private static Button LinkButton(string text, string tip, System.Action pressed)
    {
        Button button = new() { Text = text, Flat = true, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip), MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        Bones.Ui.Look.FontSize(button, 14);
        button.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
        button.AddThemeColorOverride("font_hover_color", Bones.Ui.Look.Text);
        button.AddThemeColorOverride("font_pressed_color", Bones.Ui.Look.Text);
        button.AddThemeColorOverride("font_disabled_color", Bones.Ui.Look.Disabled);
        foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus" }) button.AddThemeStyleboxOverride(state, Bones.Ui.Look.Nothing(2, 1, 2, 1));
        button.Pressed += pressed;
        return button;
    }

    /// <summary>A switch in the look of a row of choices: lit with the accent line while on.</summary>
    private static Button Switch(string text, string tip, System.Action<bool> toggled)
    {
        Button button = new() { Text = text, ToggleMode = true, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip), ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Bones.Ui.Look.FontSize(button, 14);
        StyleBoxFlat off = Bones.Ui.Look.Box(Bones.Ui.Look.Field, 5, -1, Bones.Ui.Look.FieldLine), lit = Bones.Ui.Look.Box(Bones.Ui.Look.Chosen, 5, -1, Bones.Ui.Look.FieldLine), over = Bones.Ui.Look.Box(Bones.Ui.Look.Hover, 5, -1, Bones.Ui.Look.FieldLine);
        lit.BorderWidthBottom = 2;
        lit.BorderColor = Bones.Ui.Look.Accent;
        foreach (StyleBoxFlat box in new[] { off, lit, over })
        {
            box.ContentMarginLeft = 6; box.ContentMarginRight = 6; box.ContentMarginTop = 3; box.ContentMarginBottom = 3;
        }
        button.AddThemeStyleboxOverride("normal", off);
        button.AddThemeStyleboxOverride("hover", over);
        button.AddThemeStyleboxOverride("pressed", lit);
        button.AddThemeStyleboxOverride("hover_pressed", lit);
        button.AddThemeStyleboxOverride("focus", Bones.Ui.Look.Nothing());
        button.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        button.AddThemeColorOverride("font_hover_color", Bones.Ui.Look.Text);
        button.AddThemeColorOverride("font_pressed_color", Bones.Ui.Look.TextOnChosen);
        button.AddThemeColorOverride("font_hover_pressed_color", Bones.Ui.Look.TextOnChosen);
        button.Toggled += on => toggled(on);
        return button;
    }

    private Bones.Ui.ChoiceRow Choices(string name, (string Text, string Tip)[] choices, System.Action<int> chosen)
    {
        Bones.Ui.ChoiceRow row = new() { Name = name, Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.Make(choices, 0);
        row.Chosen += index =>
        {
            if (_fillingRightEdge) return;
            chosen(index);
            RefreshRightEdge();
        };
        return row;
    }

    // ---- Display -----------------------------------------------------------------------

    private Control BuildDisplayRows()
    {
        GridContainer grid = new() { Name = "DisplayRows", Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 6);

        Control Row(string label, Control what, string tip)
        {
            Label name = new() { Text = label, CustomMinimumSize = new Vector2(84f, 0f), MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = Bones.Ui.Tips.Text(tip), VerticalAlignment = VerticalAlignment.Center };
            name.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
            Bones.Ui.Look.FontSize(name, 14);
            grid.AddChild(name);
            what.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            grid.AddChild(what);
            return name;
        }

        _surfaceChoice = Choices("Surface", new[]
        {
            ("As scanned", "The scan's own colour, where it has one"),
            ("Plain", "One plain tone with the scan's colour left off, so that only the shape shows"),
            ("See-through", "The bone as a faint shell, to see canals, openings and hollows through it. Features stay solid"),
        }, index => SetSurfaceMode((SurfaceMode)index));
        Row("Surface", _surfaceChoice, "How the scan's surface is drawn");

        HBoxContainer relief = new();
        relief.AddThemeConstantOverride("separation", 6);
        _reliefChoice = Choices("Relief", new[]
        {
            ("Off", "No darkening of hollows: the light alone shapes the bone"),
            ("Soft", "Hollows and creases a little darker. How the app starts"),
            ("Strong", "Hollows, pits and creases much darker, to bring out muscle markings, sutures and pitting"),
        }, index => SetRelief((Relief)index));
        relief.AddChild(_reliefChoice);
        _edgesButton = Switch("Edges", "Edge shading: a dark line behind every edge and step in the surface, worked out from depth alone, so it shows on scans with no colour and under any light",
            on => { if (!_fillingRightEdge) SetEdgeShading(on); });
        _edgesButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _edgesButton.ClipText = false;
        _edgesButton.CustomMinimumSize = new Vector2(58f, 0f);
        relief.AddChild(_edgesButton);
        Row("Relief", relief, "How much hollows and creases are darkened, and edge shading");

        _lightChoice = Choices("Light", new[]
        {
            ("Studio", "From above and to one side: the light the app starts with"),
            ("Headlight", "From where you look: the side facing you is never in shadow"),
            ("Raking", "Low across the surface: brings out texture, ridges and pitting"),
        }, index => SetLight(index switch { 1 => HeadLight, 2 => RakingLight, _ => DefaultLight }));
        Row("Light", _lightChoice, "Where the main light comes from. The light ball beside the gyro ball moves it anywhere; then none of these is lit");

        _mapChoice = Choices("ColourMap", new[]
        {
            ("None", "No colour map: the bone as the surface choice draws it"),
            ("Curvature", "Tint the bone by how it curves at each point: red where it bulges, blue where it is hollow"),
            ("Thickness", "Tint the bone by how thick it is at each point: pale where thin, dark where thick"),
        }, index => SetColourMap((ColourMap)index));
        Row("Colour map", _mapChoice, "Tint the bone by a figure worked out at every point of its surface, with its key under this row");

        _detailChoice = Choices("Detail", new[]
        {
            ("Fine", "Curvature over a small patch round each point: small bumps and pits show"),
            ("Medium", "Curvature over a middling patch round each point. How the map starts"),
            ("Broad", "Curvature over a large patch round each point: the bone's broad shape, without its small marks"),
        }, index => SetMapDetail((SurfaceCurvature.Detail)index));
        _detailRow = Row("Detail", _detailChoice, "How large a patch round each point the curvature is worked out over");

        VBoxContainer key = new() { Name = "MapKey" };
        key.AddThemeConstantOverride("separation", 2);
        _mapKeyBar = new Bones.Ui.MapKeyBar
        {
            Name = "MapKeyBar",
            CustomMinimumSize = new Vector2(0f, 10f),
            ColourAt = t => _mapLegend.ColourAt(t),
            TooltipText = Bones.Ui.Tips.Text("The colour map's key: the colours from the low end of its scale at the left to the high end at the right, as the bone is drawn with them. \"Colours and range…\" changes them"),
        };
        key.AddChild(_mapKeyBar);
        HBoxContainer ends = new();
        _mapKeyLow = KeyWords(HorizontalAlignment.Left);
        _mapKeyMiddle = KeyWords(HorizontalAlignment.Center);
        _mapKeyHigh = KeyWords(HorizontalAlignment.Right);
        _mapKeyMiddle.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _mapKeyMiddle.ClipText = false;
        _mapKeyMiddle.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        foreach (Label words in new[] { _mapKeyLow, _mapKeyMiddle, _mapKeyHigh })
        {
            words.MouseFilter = Control.MouseFilterEnum.Stop;
            words.TooltipText = Bones.Ui.Tips.Text("The colour map's key: what each colour means");
            ends.AddChild(words);
        }
        key.AddChild(ends);
        HBoxContainer here = new();
        _mapKeyHere = KeyWords(HorizontalAlignment.Left);
        _mapKeyHere.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
        here.AddChild(_mapKeyHere);
        _mapKeyLook = LinkButton("Colours and range…", "The key's choices: the colours, how strongly the scale bends, the range, and the map's own lines", () => OpenColourMapLegendMenu(_mapKeyLook.GetScreenPosition() + new Vector2(0f, _mapKeyLook.Size.Y)));
        Bones.Ui.Look.FontSize(_mapKeyLook, 13);
        here.AddChild(_mapKeyLook);
        key.AddChild(here);
        _keyRow = Row("Key", key, "The colour map's key: what each colour means, and the value at the point under the pointer");

        _sectionChoice = Choices("Slice", new[]
        {
            ("Off", "No slice"),
            ("Across", "A plane square to the direction the scan is longest in, worked out from its shape. Needs no set-up"),
            ("Facing you", "A plane flat to the screen as the model is turned now, cutting away what is nearest you"),
            ("Planes…", "Every kind of slice and its choices: transverse, sagittal and coronal, by three points, two ends (kept between or outside) or a box, moving it, keeping it"),
        }, SectionRowChosen);
        Row("Slice", _sectionChoice, "Look inside: a plane through the scan with the part on one side of it left undrawn, the cut filled, and the figures of its outline");

        _projectionChoice = Choices("Projection", new[]
        {
            ("Perspective", "As the eye sees: nearer parts look larger. The rulers are true at the centre of the view only"),
            ("Parallel", "Nothing gets smaller with distance: shapes and sizes compare honestly, and the rulers, grid and scale are true over the whole view (O)"),
        }, index => SetParallel(index == 1));
        Row("Projection", _projectionChoice, "Perspective, as the eye sees, or the parallel view (O goes between them)");

        VBoxContainer show = new();
        show.AddThemeConstantOverride("separation", 4);
        GridContainer switches = new() { Columns = 3 };
        switches.AddThemeConstantOverride("h_separation", 4);
        switches.AddThemeConstantOverride("v_separation", 4);
        _trianglesButton = Switch("Triangles", "Draw the edges of the scan's triangles over it: how fine the scan really is, so that detail which is not there is not read into it (W)", on => { if (!_fillingRightEdge) SetTriangles(on); });
        _insideButton = Switch("Inside tint", "Where a scan is open (one side of a bone, a broken edge, a hole), show its inside in a flat violet that no bone has, so that an opening is not mistaken for bone", on => { if (!_fillingRightEdge) SetInsideTint(on); });
        _scaleBarButton = Switch("Scale bar", "A bar of a round length at the foot of the view, for judging size and for pictures. In perspective it is true at the centre of the view; in the parallel view, everywhere", on => { if (!_fillingRightEdge) SetScaleBar(on); });
        _directionsButton = Switch("Directions", "Three short arrows at the centre of the view that name this scan's directions: anterior, superior and lateral, or the names its views were given. They show once the scan's views have been set up",
            on => { if (!_fillingRightEdge) SetDirectionMarks(on); });
        _rulersButton = Switch("Rulers", "Show rulers along the top and left of the model view, in the units chosen below. The scale is the one at the centre of the view; parts nearer to you look a little larger. For exact figures, measure a distance",
            on => { _rulerSettings.Rulers = on; SaveLayout(); RefreshStateLine(); });
        _gridButton = Switch("Grid", "Show a grid behind the model, with a line at every ruler mark and the numbered marks drawn heavier. It is at the scale of the centre of the view, like the rulers",
            on => { _rulerSettings.Grid = on; SaveLayout(); RefreshStateLine(); });
        foreach (Button button in new[] { _trianglesButton, _insideButton, _scaleBarButton, _directionsButton, _rulersButton, _gridButton }) switches.AddChild(button);
        show.AddChild(switches);
        _rulerOptionsButton = LinkButton("Rulers and grid options…", "Open the window of choices for the rulers and the grid: the grid's colours, how strongly it is drawn, the spacing of the marks, the rulers' colour and the size of their numbers. "
            + "Its window is the only place these are set", OpenRulerOptions);
        _rulerOptionsButton.Name = "RulerOptionsButton";
        _rulerOptionsButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Bones.Ui.Look.FontSize(_rulerOptionsButton, 13);
        show.AddChild(_rulerOptionsButton);
        Row("Show", show, "What is drawn over the scan to help read it");

        HBoxContainer background = new();
        background.AddThemeConstantOverride("separation", 6);
        (string Name, Color Colour, string Tip)[] backdrops =
        {
            ("Dark", Bones.Ui.Look.ViewDark, "The background the app starts with"),
            ("Mid grey", new Color("#6B6F76"), "A neutral grey"),
            ("White", new Color("#F2F2F2"), "White, for pictures that go on paper"),
            ("Black", Colors.Black, "Black, for pictures that go on a screen"),
        };
        for (int i = 0; i < backdrops.Length; i++)
        {
            int which = i;
            Button swatch = new() { Name = "Background" + i, CustomMinimumSize = new Vector2(28f, 24f), FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text($"{backdrops[i].Name} background: {backdrops[i].Tip}") };
            swatch.SetMeta("colour", backdrops[i].Colour);
            swatch.Pressed += () => { SetBackdrop((Backdrop)which); RefreshRightEdge(); };
            background.AddChild(swatch);
            _backdropButtons[i] = swatch;
        }
        background.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        Label units = new() { Text = "Units", VerticalAlignment = VerticalAlignment.Center };
        units.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(units, 14);
        background.AddChild(units);
        _unitsChoice = Choices("Units", new[]
        {
            ("mm", "Show lengths, areas and the rulers in millimetres. Scans and features are stored in millimetres either way"),
            ("in", "Show lengths, areas and the rulers in inches. Scans and features are stored in millimetres either way"),
        }, index => SetUnits(index == 1 ? LengthUnit.Inches : LengthUnit.Millimetres));
        _unitsChoice.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _unitsChoice.CustomMinimumSize = new Vector2(92f, 0f);
        background.AddChild(_unitsChoice);
        Row("Background", background, "The colour behind the scan, and the unit lengths are shown in");

        return Padded(grid, 12, 6);
    }

    private static Label KeyWords(HorizontalAlignment align)
    {
        Label words = new() { HorizontalAlignment = align, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
        words.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(words, 12);
        return words;
    }

    private void SectionRowChosen(int index)
    {
        switch (index)
        {
            case 0: SetSection(null); break;
            case 1: DisplayChosen(SectionAcross); break;
            case 2: DisplayChosen(SectionFacing); break;
            default:
                // Every kind of section: the section menu, under the row.
                if (_displayMenus.Count == 0 || !IsInsideTree()) break;
                DisplayMenus set = _displayMenus[0];
                FillSectionMenu(set);
                Button planes = _sectionChoice.ButtonAt(3);
                set.Section.Position = (Vector2I)(planes.GetScreenPosition() + new Vector2(0f, planes.Size.Y));
                set.Section.ResetSize();
                set.Section.Popup();
                break;
        }
    }

    /// <summary>Open the Mark or the Measure menu (the model's menu's own), under a part's + (M13: no longer in the panel's heading).</summary>
    private void OpenRightMenu(int menu, Control? from = null)
    {
        if (_subject == null) return;
        _bar.OpenAt(menu, from != null ? from.GetGlobalRect().Position + new Vector2(0f, from.Size.Y + 2f) : GetViewport().GetMousePosition());
    }

    // ---- Keeping it in step ----------------------------------------------------------------

    /// <summary>Bring the Display part's choices, the units and the light in step with what is on show; and On now.</summary>
    private void RefreshRightEdge()
    {
        if (_surfaceChoice == null) return;
        _fillingRightEdge = true;
        bool scan = _subject != null;
        _surfaceChoice.On = (int)_surfaceMode;
        _reliefChoice.On = (int)_relief;
        _edgesButton.SetPressedNoSignal(_edgeShading);
        RefreshLightRow();
        _mapChoice.On = (int)_colourMap;
        _detailChoice.On = (int)_mapDetail;
        _detailRow.Visible = _detailChoice.Visible = _colourMap == ColourMap.Curvature;
        _keyRow.Visible = _keyRow.GetParent<GridContainer>().GetChild<Control>(_keyRow.GetIndex() + 1).Visible = _colourMap != ColourMap.None;
        _sectionChoice.On = _section == null ? 0 : _section.Kind == SectionKind.AcrossLength ? 1 : _section.Kind == SectionKind.FacingView ? 2 : 3;
        _projectionChoice.On = _rig.Parallel ? 1 : 0;
        _trianglesButton.SetPressedNoSignal(_triangles);
        _insideButton.SetPressedNoSignal(_insideTint);
        _scaleBarButton.SetPressedNoSignal(_scaleBarShown);
        _directionsButton.SetPressedNoSignal(_directionMarksShown);
        _rulersButton.SetPressedNoSignal(_rulerSettings.Rulers);
        _gridButton.SetPressedNoSignal(_rulerSettings.Grid);
        for (int i = 0; i < _backdropButtons.Length; i++)
        {
            Color colour = _backdropButtons[i].GetMeta("colour").AsColor();
            bool on = (int)_backdrop == i;
            StyleBoxFlat box = Bones.Ui.Look.Box(colour, 4, 0, on ? Bones.Ui.Look.Accent : Bones.Ui.Look.FieldLine, on ? 2 : 1);
            foreach (string state in new[] { "normal", "hover", "pressed" }) _backdropButtons[i].AddThemeStyleboxOverride(state, box);
        }
        _unitsChoice.On = Measure.Unit == LengthUnit.Inches ? 1 : 0;
        foreach (Button button in _sectionChoice.GetChildren().OfType<Button>()) button.Disabled = !scan;
        foreach (Button button in _mapChoice.GetChildren().OfType<Button>()) button.Disabled = !scan;
        _putAllBack.Disabled = DisplayIsAsStarted;
        _fillingRightEdge = false;
        PollPanelKey();
    }

    /// <summary>The light's row: the choice it matches, or none while the light ball has moved it elsewhere.</summary>
    private void RefreshLightRow()
    {
        if (_lightChoice == null) return;
        _lightChoice.On = _lightDirection.DistanceTo(DefaultLight) < 1e-3f ? 0 : _lightDirection.DistanceTo(HeadLight) < 1e-3f ? 1 : _lightDirection.DistanceTo(RakingLight) < 1e-3f ? 2 : -1;
    }

    /// <summary>On now: a row for each thing that is not as the app starts. Called wherever the line at the foot of the view was filled.</summary>
    private void FillOnNow()
    {
        if (_onNowList == null) return;
        foreach (Node child in _onNowList.GetChildren())
        {
            _onNowList.RemoveChild(child);
            child.QueueFree();
        }
        List<string> parts = StateLineNow();
        // Not a setting but work under way: maps for the scan on show being prepared in the background.
        if (_preparingShown) parts.Add(PreparingWords);
        foreach (string part in parts)
        {
            string tip = part.StartsWith("Slice") ? "A slice is on. Click to remove it; the Display part's Slice row has the rest"
                : part == PreparingWords ? "This scan's colour maps (curvature at each level of detail, and thickness) are being worked out in the background and kept on this computer, so that each shows at once when you choose it. Click to stop for this scan"
                : part == "Turning about a chosen point" ? "The model turns about a spot you chose (the mark on the view). Click, or press F, to bring the scan's middle back to the centre and turn about it"
                : part.StartsWith("Spinning") ? "Spin is on. Click to stop it; the buttons under Spin, in Turning, change its direction"
                : part == "Rocking" ? "Rock is on: the model turns a little to each side and back while the view is left alone. Click to stop it"
                : part == "Names covered" ? "Cover the names is on: each mark's name is covered until you click it. Click to show every name as before"
                : part == "Attachments" ? "Show attachments is on: the muscles' origins and insertions are drawn on the bone, from the facts. Click to take them off"
                : $"{part} is on. Click to put it back as the app starts";
            HBoxContainer row = new() { Name = "OnNowRow" };
            row.AddThemeConstantOverride("separation", 0);
            Button word = new()
            {
                Text = part,
                Flat = true,
                Alignment = HorizontalAlignment.Left,
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                ClipText = true,
                Icon = Bones.Ui.Swatches.Dot(Bones.Ui.Look.Accent),
                TooltipText = Bones.Ui.Tips.Text(tip),
            };
            word.AddThemeConstantOverride("h_separation", 8);
            Bones.Ui.Look.FontSize(word, 14);
            word.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
            word.AddThemeStyleboxOverride("normal", Bones.Ui.Look.Nothing(14, 3, 4, 3));
            word.AddThemeStyleboxOverride("hover", Bones.Ui.Look.Box(Bones.Ui.Look.Hover, 0, -1));
            word.Pressed += () => Later(() => PutBack(part));
            row.AddChild(word);
            Button cross = new() { Text = "×", Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 0f), TooltipText = Bones.Ui.Tips.Text(tip) };
            cross.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
            Bones.Ui.Look.FontSize(cross, 15);
            cross.Pressed += () => Later(() => PutBack(part));
            row.AddChild(cross);
            _onNowList.AddChild(row);
        }
        _onNowEmpty.GetParent<Control>().Visible = parts.Count == 0;
        _onNowPart.Quiet = parts.Count > 0 ? "click one to put it back" : "";
    }

    /// <summary>The words of On now's rows, as they stand. For tests.</summary>
    private List<string> OnNowRows() => _onNowList.GetChildren().OfType<HBoxContainer>()
        .Where(row => !row.IsQueuedForDeletion()).Select(row => row.GetChild<Button>(0).Text).ToList();

    /// <summary>The parts' names and counts from the panel: the counts beside Measurements and Points and notes; Set up or Views, or neither.</summary>
    private void RefreshRightPages()
    {
        if (_measuresPart == null) return;
        bool scan = _modelPanel.Model != null;
        _measuresPart.Quiet = scan ? _modelPanel.MeasuresCount.ToString() : "";
        _marksPart.Quiet = scan ? _modelPanel.MarksCount + (CoverActive ? " \u00b7 names covered" : "") : "";
        _setupPart.Visible = _modelPanel.SetupName.Length > 0;
        if (_modelPanel.SetupName.Length > 0) _setupPart.Title = _modelPanel.SetupName;
        _setupPart.Tip = _modelPanel.SetupName == "Views"
            ? "Your own names for the scan's views and the way it sits, kept on this computer; the scan's own are not changed"
            : "The names of the scan's views and the way it sits and, for whoever may change the scan, its side of the body and its bone";
    }

    /// <summary>Bring a part into view, open: the one a feature is in, or Set up.</summary>
    private void ShowRightPage(int page)
    {
        Bones.Ui.Part part = page switch { Bones.Model.ModelPanel.PageSetup => _setupPart, Bones.Model.ModelPanel.PageMarks => _marksPart, _ => _measuresPart };
        if (!part.Visible) return;
        _rightDock.Collapsed = false;
        if (!part.Open)
        {
            part.Open = true;
            FitMeasuresPart();
            SaveLayout();
        }
        // Once laid out, the part's heading goes to the top of the panel, so that as much of it as fits is seen.
        Later(() =>
        {
            if (!part.IsInsideTree()) return;
            ScrollContainer scroll = _modelPanel.Parts.GetParent<ScrollContainer>();
            scroll.ScrollVertical = Mathf.RoundToInt(part.Position.Y);
        });
    }

    /// <summary>
    /// The colour map's key in the Display part, while a map is on; the key on
    /// the view stands in for it while it cannot be seen (the panel folded, or
    /// full screen, or the Display part folded).
    /// </summary>
    private void PollPanelKey()
    {
        if (_mapKeyBar == null || _mapLegend == null) return;
        bool onPanel = _colourMap != ColourMap.None && !_rightDock.Collapsed && _displayPart.Open && !_fullScreen;
        if (_mapLegendHolder != null) _mapLegendHolder.Visible = !onPanel;
        if (_colourMap == ColourMap.None) return;
        string waiting = _mapLegend.Waiting;
        // Each end's name over what it stands for, so that each stays short beside the middle's.
        _mapKeyLow.Text = waiting.Length > 0 ? "" : $"{_mapLegend.BottomName}\n{_mapLegend.BottomNote}".Trim();
        _mapKeyMiddle.Text = waiting.Length > 0 ? "" : _mapLegend.MiddleName;
        _mapKeyHigh.Text = waiting.Length > 0 ? "" : $"{_mapLegend.TopName}\n{_mapLegend.TopNote}".Trim();
        _mapKeyLow.TooltipText = Bones.Ui.Tips.Text($"The left end of the key: {_mapLegend.BottomName} {_mapLegend.BottomNote}".Trim());
        _mapKeyHigh.TooltipText = Bones.Ui.Tips.Text($"The right end of the key: {_mapLegend.TopName} {_mapLegend.TopNote}".Trim());
        _mapKeyHere.Text = waiting.Length > 0 ? waiting : _mapLegend.Here.Length > 0 ? "Here: " + _mapLegend.Here : "Point at the bone for its value";
        _mapKeyBar.Waiting = waiting.Length > 0;
        _mapKeyBar.QueueRedraw();
    }

    // ---- Kept with the layout ---------------------------------------------------------------

    private void LoadRightParts(ConfigFile file)
    {
        if (_onNowPart == null) return;
        string open = file.GetValue("right", "parts_open", string.Join(",", RightPartsOpenAtStart)).AsString();
        HashSet<string> keys = open.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries).ToHashSet();
        foreach ((string key, Bones.Ui.Part part) in RightParts) part.Open = keys.Contains(key);
        FitMeasuresPart();
        string order = file.GetValue("right", "parts_order", string.Join(",", RightPartsOrderAtStart)).AsString();
        string[] orderKeys = order.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
        // Facts is new since an order kept before it: it opens, as it does when the app first starts (S7-facts).
        if (!orderKeys.Contains("facts")) _factsPart.Open = true;
        SetRightPartsOrder(orderKeys);
    }

    private void SaveRightParts(ConfigFile file)
    {
        if (_onNowPart == null) return;
        file.SetValue("right", "parts_open", string.Join(",", RightParts.Where(p => p.Part != null && (p.Part.Open || p.Part.AlwaysOpen)).Select(p => p.Key)));
        if (RightParts.All(p => p.Part != null)) file.SetValue("right", "parts_order", string.Join(",", RightPartsInOrder()));
    }

    /// <summary>The parts as the app first starts: in their first order, On now, Display and Measurements open, the rest folded.</summary>
    private void PutRightPartsBack()
    {
        if (_onNowPart == null) return;
        if (_partMoving != null) _partMoving.CancelMove();
        SetRightPartsOrder(RightPartsOrderAtStart);
        foreach ((string key, Bones.Ui.Part part) in RightParts) part.Open = RightPartsOpenAtStart.Contains(key);
        FitMeasuresPart();
    }

    /// <summary>The Turning part: open (and the right edge with it), or folded. The bar's Display › Turn buttons and Spin.</summary>
    private bool TurningShown => _turningPart != null && _turningPart.Open && !_rightDock.Collapsed;

    private void SetTurningShown(bool shown)
    {
        if (shown) _rightDock.Collapsed = false;
        _turningPart.Open = shown;
        SaveLayout();
    }
}
