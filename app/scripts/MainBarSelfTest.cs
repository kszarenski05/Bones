// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Library;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of M12's stage B1 and of B5's menus: the look (Studio dark,
/// the type, the text size), the bar across the top with the application's
/// four menus and the model's menu with its sub-menus as M13 has them
/// (D-194), and the find box. Run in the model part, with a scan on show; it leaves the
/// window as it found it.
/// </summary>
public partial class Main
{
    /// <summary>Each menu's headings and lines, in order, as approved on M13 (D-194): the bar's four, and the model's menu's four sub-menus (the scan's own view names aside); View's last line is R-50's, placed there at answer of 2 December (D-196); View's first lines are the view panels', as approved on P1-menu (D-221), then Compare's, as approved on S6-pick (D-272); Scans' first line and This scan's second are the whole skeleton's, as approved on G4-where (D-267).</summary>
    private static readonly Dictionary<string, string[]> BarAsApproved = new()
    {
        ["Scans"] = new[] { "The whole skeleton", "-", "Next scan in the list", "Previous scan in the list", "Find the scan on show", "# The collection", "Model folders…", "Colour codes…", "-", "Show ignored scans" },
        ["Bookmarks"] = new[] { "Bookmark this view", "Next bookmark", "Previous bookmark", "Bookmarks 1 to 9", "-", "Find…" },
        ["Display"] = new[] { "# Panels", "Skeleton", "Bookmarks", "Study", "View and measurements", "Fold every panel", "# On the window", "Details under the title", "Gyro and light balls",
            "Turn buttons and Spin", "Hints on the view", "Explanations in the panels", "Tooltips", "# Look and feel", "Studio dark", "Text", "Full screen", "Put the window back as it started", "Preferences…" },
        ["Help"] = new[] { "Tutorial…", "Help topics…", "Help on this item", "Keys and mouse", "Tooltips", "-", "Sources and licences…", "Licence and usage…", "About Bones" },
        ["Mark"] = new[] { "# Add", "Point", "Line", "Area", "Brush: paint the bone", "Note on the bone", "Landmark checklist", "Facts…", "# While placing", "Magnifier", "Finish", "Undo the last point", "Cancel",
            "# On the model", "Show names", "Cover the names", "Show attachments", "Show every feature", "Hide every feature" },
        ["Measure"] = new[] { "# Lengths", "Distance", "Board: length and breadth", "Height from a plane", "Height from a line", "# Angles", "Angle at a corner", "Angle between two lines",
            "# Fitted shapes", "Sphere", "Circle", "Plane", "Cylinder", "# Areas", "Polygon: an area", "-", "Table of measurements…", "Figures on the view", "Copy every figure",
            "Copy the slice's figures", "Save as CSV…", "-", "Millimetres", "Inches", "Confirm the scale…", "Unconfirm the units", "Reset the units" },
        ["View"] = new[] { "# View panels", "New view panel: this view", "New view panel from another side", "Arrange the view panels", "Close every view panel",
            "# Compare", "Side by side with…", "End side by side", "# Move round the scan", "Fit the scan in the view", "Zoom to a box", "Centre the scan", "Starting view", "# Named views", "*", "*", "*", "*", "*", "*",
            "# Turning", "Spin", "Rock", "Spin's direction…", "Reset orientation", "-", "Open each scan as I left it" },
        ["This scan"] = new[] { "About this scan…", "Show it on the whole skeleton", "Units and scale…", "Rating", "Colour code", "Learn this bone", "Rename…", "Details and notes…", "Assign to a bone…", "-", "Save a picture of the view…",
            "Copy a picture of the view", "Six views on one sheet…", "Save a copy with features…", "Save the points as landmarks…", "Save the slice's outline…", "-", "Ignore it", "Remove…" },
    };
    /// <summary>A menu's lines as words for comparing: headings start "# ", gaps are "-".</summary>
    private List<string> BarWords(int menu) => _bar.LinesOf(menu)
        .Where(l => !(l.Id == BarImport))
        .Select(l => l.Kind switch { LineKind.Heading => "# " + l.Text, LineKind.Gap => "-", _ => l.Text }).ToList();

    private void PressAt(Vector2 at)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, inLocalCoords: true);
    }

    private static Vector2 Middle(Control control) => control.GetGlobalRect().GetCenter();

    /// <summary>A real right-click (press and release, not moving) at a spot of the window.</summary>
    private void RightClickAt(Vector2 at)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Right }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = at, GlobalPosition = at }, inLocalCoords: true);
    }

    private async Task BarSelfTest(System.Action<string, bool> Check)
    {
        Vector2 window = GetViewport().GetVisibleRect().Size;
        Specimen? scan = _specimenOnShow;
        Check("look: the window's type (Inter) and its licence are in the app, and the look is on", Look.TypeIsShipped && Look.IsApplied);
        Check("look: words take the window's type, titles the heavier one", _statusLabel.GetThemeFont("font") == Look.Regular && _titleLabel.GetThemeFont("font") == Look.Strong
            && _tree.GetThemeFont("font") == Look.Regular);
        Check("look: the bar, the panels and the menus take the palette of Studio dark",
            _bar.GetThemeStylebox("panel") is StyleBoxFlat { BgColor: var barColour } && barColour == Look.Bar
            && _bar.PanelOf(MenuModel).GetThemeStylebox("panel") is StyleBoxFlat { BgColor: var menuColour } && menuColour == Look.Field
            && _tree.GetThemeColor("font_color") == Look.Text);
        Check($"look: at A, the size the app starts with, words written as 16 pixels are drawn at 14 ({_tree.GetThemeFontSize("font_size")}) and the title at 18 ({_titleLabel.GetThemeFontSize("font_size")})",
            Look.Step == TextSize.AsStarted && _tree.GetThemeFontSize("font_size") == 14 && _titleLabel.GetThemeFontSize("font_size") == 18);

        // ---- Where the bar is.
        Rect2 bar = _bar.GetGlobalRect();
        Check($"bar: across the whole top of the window ({bar.Position.X:0}, {bar.Position.Y:0}, {bar.Size.X:0} × {bar.Size.Y:0}), above both side panels and the view",
            bar.Position.Y < 1f && bar.Position.X < 1f && bar.Size.X > window.X - 2f && bar.Size.Y is > 24f and < 50f
            && _leftDock.GetGlobalRect().Position.Y >= bar.End.Y && _rightDock.GetGlobalRect().Position.Y >= bar.End.Y && _titleLabel.GetGlobalRect().Position.Y >= bar.End.Y);
        Check("bar: the app's name at its left, the find box at its right", _bar.FindChild("AppName", true, false) is Label { Text: "Bones" } name && name.GetGlobalRect().Position.X < _bar.TitleButton(0).GetGlobalRect().Position.X
            && Middle(_bar.FindField).X > window.X * 0.7f && _bar.FindField.PlaceholderText == "Find a bone, scan, bookmark or menu");

        // ---- Every menu as approved (M13, D-194).
        _bar.FillAll();
        List<string> unlike = new();
        foreach ((string title, string[] wanted) in BarAsApproved)
        {
            List<string> got = BarWords(_bar.MenuNamed(title));
            if (got.Count != wanted.Length || got.Where((w, i) => wanted[i] != "*" && wanted[i] != w).Any()) unlike.Add($"{title}: {string.Join(" | ", got)}");
        }
        foreach (string line in unlike) GD.Print("  menu not as approved: " + line);
        Check("menus: the bar's four menus and the model's four sub-menus have M13's headings and lines, in order", unlike.Count == 0);
        string[] onBar = Enumerable.Range(0, _bar.MenuCount).Where(m => _bar.IsOnBar(m) && !_bar.IsPopup(m)).Select(_bar.TitleOf).ToArray();
        Check($"bar: the bar holds the application only: Scans, Bookmarks, Display and Help (D-194); the right panel's heading has no menus, its title and » only (bar: {string.Join(", ", onBar)})",
            onBar.SequenceEqual(new[] { "Scans", "Bookmarks", "Display", "Help" }) && Enumerable.Range(0, _bar.MenuCount).All(m => !_rightDock.IsAncestorOf(_bar.TitleButton(m)))
            && new[] { MenuModel, MenuMark, MenuMeasure, MenuView, MenuThisScan, MenuSectionHere }.All(_bar.IsPopup));
        Check("bar: Import a scan… is in the Scans menu while building content, and only then; the bone list has no button for it (D-111)",
            _bar.LinesOf(MenuScans).Any(l => l.Id == BarImport) == AuthoringEnabled() && !_leftDock.FindChildren("*", "Button", true, false).OfType<Button>().Any(b => b.Text == "Import a scan…"));
        Check("menus: a line whose action is still to come is greyed, and its tooltip says so",
            new[] { (MenuThisScan, BarRename), (MenuThisScan, BarDetails) }.All(x => _bar.LinesOf(x.Item1).Single(l => l.Id == x.Item2) is { Disabled: true } line && line.Tip.StartsWith(NotReady)));
        Check("menus: the keys are shown beside their lines",
            _bar.LinesOf(MenuView).Single(l => l.Id == BarStart).Key == "Home" && _bar.LinesOf(MenuBookmarks).Single(l => l.Id == BarFind).Key == "Ctrl+F"
            && _bar.LinesOf(MenuDisplay).Single(l => l.Id == BarSkeleton).Key == "Alt+1" && _bar.LinesOf(MenuModel).Single(l => l.Id == BarUndo).Key == "Ctrl+Z");
        Check("menus: the Measure menu says beside each kind what you click", _bar.LinesOf(MenuMeasure).Where(l => l.Kind == LineKind.Item && l.Id < BarTable).All(l => l.Note.Length > 0));
        Check("menus: the named views are the scan's own", Enumerable.Range(0, 6).All(i => _bar.LinesOf(MenuView).Single(l => l.Id == BarNamedView + i).Text == (_viewButtons[i].Disabled ? ViewNamesBeforeSetUp[i] : _viewButtons[i].Text)));
        List<string> modelWords = BarWords(MenuModel);
        Check($"model's menu: off the bone, the scan's name as its heading, then Mark ›, Measure ›, View ›, This scan ›, then Rulers and Grid, then Undo and Redo ({string.Join(" | ", modelWords)})",
            modelWords.SequenceEqual(new[] { "# " + _titleLabel.Text.Trim(), "Mark", "Measure", "View", "This scan", "-", "Rulers", "Grid", "Tooltips", "-", "Undo", "Redo" })
            && new[] { (BarSubMark, MenuMark), (BarSubMeasure, MenuMeasure), (BarSubView, MenuView), (BarSubThisScan, MenuThisScan) }.All(x => _bar.LinesOf(MenuModel).Single(l => l.Id == x.Item1) is { Kind: LineKind.Sub } sub && sub.SubMenu == x.Item2));

        // The rulers and the grid from the model's menu (19:12): on and off only, their options untouched, the right edge's switches following.
        bool rulersBefore = _rulerSettings.Rulers, gridBefore = _rulerSettings.Grid;
        double stepBefore = _rulerSettings.MajorStep;
        int divisionsBefore = _rulerSettings.Divisions, gridColourBefore = _rulerSettings.GridColour;
        BarChosen(BarRulersShown);
        BarChosen(BarGridShown);
        _bar.FillAll();
        bool switchedOn = _rulerSettings.Rulers == !rulersBefore && _rulerSettings.Grid == !gridBefore
            && _rulersButton.ButtonPressed == _rulerSettings.Rulers && _gridButton.ButtonPressed == _rulerSettings.Grid
            && _bar.LinesOf(MenuModel).Single(l => l.Id == BarRulersShown).On == _rulerSettings.Rulers
            && _bar.LinesOf(MenuModel).Single(l => l.Id == BarGridShown).On == _rulerSettings.Grid;
        BarChosen(BarRulersShown);
        BarChosen(BarGridShown);
        Check("model's menu: Rulers and Grid switch them on and off, the right edge's switches following; their options untouched",
            switchedOn && _rulerSettings.Rulers == rulersBefore && _rulerSettings.Grid == gridBefore
            && _rulerSettings.MajorStep == stepBefore && _rulerSettings.Divisions == divisionsBefore && _rulerSettings.GridColour == gridColourBefore);

        // ---- Opening, moving along the bar, closing: with real clicks.
        PressAt(Middle(_bar.TitleButton(MenuScans)));
        await Frames(2);
        Control scanPanel = _bar.PanelOf(MenuScans);
        Rect2 scanAt = scanPanel.GetGlobalRect();
        bool opened = _bar.OpenMenu == MenuScans && scanPanel.Visible && scanAt.Position.Y >= bar.End.Y - 1f && scanAt.End.Y <= window.Y + 1f && scanAt.End.X <= window.X + 1f
            && Mathf.Abs(scanAt.Position.X - _bar.TitleButton(MenuScans).GetGlobalRect().Position.X) < 2f;
        await Snapshot("bar-1-scans-menu");
        Vector2 overDisplay = Middle(_bar.TitleButton(MenuDisplay));
        GetViewport().PushInput(new InputEventMouseMotion { Position = overDisplay, GlobalPosition = overDisplay }, inLocalCoords: true);
        await Frames(2);
        bool moved = _bar.OpenMenu == MenuDisplay && !scanPanel.Visible && _bar.PanelOf(MenuDisplay).Visible;
        await Snapshot("bar-2-display-menu");
        float distanceBefore = _rig.Distance;
        Vector2 onView = new(_viewArea.GetGlobalRect().GetCenter().X, _viewArea.GetGlobalRect().GetCenter().Y);
        PressAt(onView);
        await Frames(2);
        bool closed = !_bar.IsOpen && !_bar.PanelOf(MenuDisplay).Visible && Mathf.Abs(_rig.Distance - distanceBefore) < 1e-4f && _selected == null;
        Check($"bar: a menu opens under its title, inside the window; with it open, the pointer on another title opens that one; a click elsewhere closes it and does nothing else (opened {opened}, moved {moved}, closed {closed})",
            opened && moved && closed);
        _bar.Open(MenuScans);
        await Frames(1);
        _bar._Input(new InputEventKey { Keycode = Key.Down, Pressed = true });
        await Frames(1);
        bool firstLit = GetViewport().GuiGetFocusOwner() is Button { Disabled: false } lit && _bar.PanelOf(MenuScans).IsAncestorOf(lit);
        _bar._Input(new InputEventKey { Keycode = Key.Right, Pressed = true });
        await Frames(1);
        bool nextMenu = _bar.OpenMenu == MenuBookmarks;
        _bar._Input(new InputEventKey { Keycode = Key.Right, Pressed = true });
        _bar._Input(new InputEventKey { Keycode = Key.Right, Pressed = true });
        _bar._Input(new InputEventKey { Keycode = Key.Right, Pressed = true });
        await Frames(1);
        bool round = _bar.OpenMenu == MenuScans;
        _bar._Input(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        await Frames(1);
        Check($"bar: the keys go through an open menu: Down to its first line, Right to the next menu on the bar, round the four and back to Scans (never into the model's menus), Escape closes (first {firstLit}, next {nextMenu}, round {round})",
            firstLit && nextMenu && round && !_bar.IsOpen);

        // ---- The model's menu (M13): a real right-click on the bone, its sub-menus by the pointer and the keys, ⋯ Model.
        // A spot on the bare bone, near the middle of the view (no feature there).
        Vector2 onBone = onView;
        for (float r = 0f; r < 160f; r += 12f)
        {
            Vector2 at = onView + new Vector2(r, r * 0.5f);
            if (FeatureAt(at).Length == 0 && TryPick(at, out _, out _)) { onBone = at; break; }
        }
        RightClickAt(onBone);
        await Frames(3);
        GD.Print($"  model's menu after a right-click at {onBone}: open {_bar.OpenMenu}, spot {_menuPoint}");
        Rect2 modelAt = _bar.PanelOf(MenuModel).GetGlobalRect();
        // At the pointer, moved up or left only as far as it must be to stay inside the window (the menu is longer than the room under some spots).
        Vector2 modelWanted = new(Mathf.Clamp(onBone.X, 4f, Mathf.Max(4f, window.X - modelAt.Size.X - 4f)), Mathf.Clamp(onBone.Y, 8f, Mathf.Max(8f, window.Y - modelAt.Size.Y - 8f)));
        bool modelOpen = _bar.OpenMenu == MenuModel && _bar.PanelOf(MenuModel).Visible && modelAt.Position.DistanceTo(modelWanted) < 12f
            && modelAt.End.Y <= window.Y + 1f && modelAt.End.X <= window.X + 1f;
        List<string> spotWords = BarWords(MenuModel);
        bool spotLines = _menuPoint != null && spotWords.Take(9).SequenceEqual(new[] { "# " + _titleLabel.Text.Trim(), "# This spot", "Turn about this point", "Zoom in here", "Slice through here", "# Add here", "Point", "Note on the bone", "Distance from here" }.Take(9))
            && _bar.LinesOf(MenuModel).Single(l => l.Id == BarSubSection).SubMenu == MenuSectionHere;
        Check($"model's menu: a right-click on the bone opens it at the pointer, inside the window, with this spot (turn about it, zoom in, a slice through it) and what can be added there first (open {modelOpen}, lines {spotLines}: {string.Join(" | ", spotWords.Take(10))})",
            modelOpen && spotLines);
        Button markLine = _bar.LineButton(MenuModel, BarSubMark)!;
        GetViewport().PushInput(new InputEventMouseMotion { Position = Middle(markLine), GlobalPosition = Middle(markLine) }, inLocalCoords: true);
        await Frames(2);
        Rect2 markAt = _bar.PanelOf(MenuMark).GetGlobalRect();
        modelAt = _bar.PanelOf(MenuModel).GetGlobalRect();
        bool markBeside = _bar.OpenSubMenu == MenuMark && _bar.OpenMenu == MenuModel && _bar.PanelOf(MenuMark).Visible && _bar.PanelOf(MenuModel).Visible
            && (markAt.Position.X >= modelAt.End.X - 3f || markAt.End.X <= modelAt.Position.X + 3f) && markAt.End.Y <= window.Y + 1f && markAt.End.X <= window.X + 1f && markAt.Position.X >= 0f;
        await Snapshot("bar-5-model-menu-mark");
        Button measureLine = _bar.LineButton(MenuModel, BarSubMeasure)!;
        GetViewport().PushInput(new InputEventMouseMotion { Position = Middle(measureLine), GlobalPosition = Middle(measureLine) }, inLocalCoords: true);
        await Frames(2);
        bool toMeasure = _bar.OpenSubMenu == MenuMeasure && !_bar.PanelOf(MenuMark).Visible && _bar.PanelOf(MenuMeasure).Visible;
        await Snapshot("bar-6-model-menu-measure");
        Button undoLine = _bar.LineButton(MenuModel, BarUndo)!;
        GetViewport().PushInput(new InputEventMouseMotion { Position = Middle(undoLine), GlobalPosition = Middle(undoLine) }, inLocalCoords: true);
        await Frames(2);
        bool subAway = _bar.OpenSubMenu < 0 && _bar.OpenMenu == MenuModel;
        Check($"model's menu: the pointer on Mark opens the Mark menu beside it, inside the window and clear of the model's menu; on Measure, Measure in its place; on a plain line, the sub-menu goes (Mark {markBeside}, Measure {toMeasure}, away {subAway})",
            markBeside && toMeasure && subAway);
        measureLine.GrabFocus();
        _bar._Input(new InputEventKey { Keycode = Key.Right, Pressed = true });
        await Frames(1);
        bool keyInto = _bar.OpenSubMenu == MenuMeasure && GetViewport().GuiGetFocusOwner() is Control f1 && _bar.PanelOf(MenuMeasure).IsAncestorOf(f1);
        _bar._Input(new InputEventKey { Keycode = Key.Down, Pressed = true });
        await Frames(1);
        bool keyDown = GetViewport().GuiGetFocusOwner() is Control f2 && _bar.PanelOf(MenuMeasure).IsAncestorOf(f2);
        _bar._Input(new InputEventKey { Keycode = Key.Left, Pressed = true });
        await Frames(1);
        bool keyBack = _bar.OpenSubMenu < 0 && _bar.OpenMenu == MenuModel && GetViewport().GuiGetFocusOwner() == _bar.LineButton(MenuModel, BarSubMeasure);
        _bar._Input(new InputEventKey { Keycode = Key.Right, Pressed = true });
        await Frames(1);
        _bar._Input(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        await Frames(1);
        bool escapeSub = _bar.OpenSubMenu < 0 && _bar.OpenMenu == MenuModel;
        _bar._Input(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        await Frames(1);
        Check($"model's menu: Right goes into a sub-menu, Up and Down go through it, Left comes back to its line; Escape leaves the sub-menu, then the menu (into {keyInto}, down {keyDown}, back {keyBack}, escape {escapeSub})",
            keyInto && keyDown && keyBack && escapeSub && !_bar.IsOpen);
        if (_modelMenuButton != null)
        {
            Check("model's menu: ⋯ Model sits on the scan's title line, with a tooltip", _modelMenuButton.Visible && _modelMenuButton.Text == "⋯ Model" && _modelMenuButton.TooltipText.Length > 0
                && Mathf.Abs(Middle(_modelMenuButton).Y - Middle(_titleLabel).Y) < 16f);
            PressAt(Middle(_modelMenuButton));
            await Frames(2);
            bool fromButton = _bar.OpenMenu == MenuModel && _menuPoint == null && _bar.PanelOf(MenuModel).GetGlobalRect().Position.Y >= _modelMenuButton.GetGlobalRect().End.Y - 1f
                && BarWords(MenuModel).SequenceEqual(modelWords);
            _bar.Close();
            Check("model's menu: ⋯ Model opens it under the button, as off the bone", fromButton);
        }
        // ---- Adding at the spot: Distance from here starts with that spot, and while placing the menu puts finishing first; Point marks it; Zoom in here.
        if (_modelPanel.CanAddFeatures && TryPick(onBone, out Vector3 spotHere, out _))
        {
            int featuresBefore = _modelPanel.AllAnnotations().Count();
            OpenModelMenu(onBone, spotHere);
            _bar.Close();
            BarChosen(BarDistanceHere);
            await Frames(2);
            bool distanceStarted = _modelPanel.IsPicking && _modelPanel.PlacingHeading == "Placing a distance · point 2 of 2";
            OpenModelMenu(onView);
            await Frames(2);
            List<string> placingWords = BarWords(MenuModel);
            bool placingLines = placingWords.SequenceEqual(new[] { "# Placing a distance · point 2 of 2", "Finish", "Undo the last point", "Cancel", "Magnifier", "-", "Mark", "Measure", "View", "This scan", "-", "Rulers", "Grid", "Tooltips" })
                && new[] { BarSubMark, BarSubMeasure, BarSubThisScan }.All(id => _bar.LinesOf(MenuModel).Single(l => l.Id == id).Disabled) && !_bar.LinesOf(MenuModel).Single(l => l.Id == BarSubView).Disabled;
            await Snapshot("bar-7-model-menu-placing");
            _bar.Press(MenuModel, BarCancel);
            await Frames(3);
            bool cancelled = !_modelPanel.IsPicking && _modelPanel.AllAnnotations().Count() == featuresBefore && !_bar.IsOpen;
            Check($"model's menu: Distance from here starts a distance at the spot; while placing, the menu has what is placed as its heading, Finish, Undo the last point, Cancel and the magnifier first, and only View open beside; Cancel keeps nothing (started {distanceStarted}, lines {placingLines}: {string.Join(" | ", placingWords)}, cancelled {cancelled})",
                distanceStarted && placingLines && cancelled);
            OpenModelMenu(onBone, spotHere);
            _bar.Close();
            BarChosen(BarPointHere);
            await Frames(2);
            Annotation? added = _modelPanel.AllAnnotations().Count() == featuresBefore + 1 ? _modelPanel.AllAnnotations().Last() : null;
            bool pointAdded = added is { Kind: AnnotationKind.Point } && !_modelPanel.IsPicking && _subject != null && (_subject.GlobalTransform * new Vector3((float)added.Start[0], (float)added.Start[1], (float)added.Start[2])).DistanceTo(spotHere) < 0.5f;
            BarChosen(BarUndo);
            await Frames(2);
            Check($"model's menu: Point under Add here marks the spot at once; Undo on the menu takes it back (added {pointAdded})", pointAdded && _modelPanel.AllAnnotations().Count() == featuresBefore);
            float distanceAway = _rig.Distance;
            OpenModelMenu(onBone, spotHere);
            _bar.Close();
            BarChosen(BarZoomHere);
            await ViewSettled();
            bool zoomedIn = _rig.Distance < distanceAway * 0.8f && _rig.Pivot.DistanceTo(spotHere) < 0.05f;
            _rig.TurnAboutTheMiddle();
            _rig.ResetView();
            await ViewSettled();
            Check($"model's menu: Zoom in here brings the spot to the middle and comes closer ({distanceAway:0.0} to closer: {zoomedIn})", zoomedIn);
        }

        // ---- A long press with one finger opens what a right-click opens: on the bare bone, the model's menu.
        for (float r = 0f; r < 200f; r += 10f)
        {
            Vector2 at = onView + new Vector2(-r, r * 0.4f);
            if (FeatureAt(at).Length == 0 && TryPick(at, out _, out _)) { onBone = at; break; }
        }
        GetViewport().PushInput(new InputEventScreenTouch { Index = 0, Pressed = true, Position = onBone }, inLocalCoords: true);
        await Frames(1);
        bool early = _input.CheckLongPress(Time.GetTicksMsec());
        bool fired = _input.CheckLongPress(Time.GetTicksMsec() + Bones.View.ViewInput.LongPressMs + 50);
        await Frames(2);
        bool longPressMenu = _bar.OpenMenu == MenuModel;
        if (!longPressMenu) GD.Print($"  long press at {onBone}: open {_bar.OpenMenu}, feature there '{FeatureAt(onBone)}'");
        _bar.Close();
        GetViewport().PushInput(new InputEventScreenTouch { Index = 0, Pressed = false, Position = onBone }, inLocalCoords: true);
        await Frames(2);
        Check($"model's menu: a long press on the view opens it, and not before its time (early {early}, fired {fired}, open {longPressMenu})", !early && fired && longPressMenu && !_bar.IsOpen);

        // A right-click on a side panel opens the window's menu (Display), not the model's.
        bool rightWasFolded = _rightDock.Collapsed;
        _rightDock.Collapsed = false;
        await Frames(2);
        RightClickAt(_rightDock.GetGlobalRect().Position + new Vector2(70f, 14f));
        await Frames(2);
        bool windowMenu = _bar.OpenMenu == MenuDisplay;
        _bar.Close();
        _rightDock.Collapsed = rightWasFolded;
        Check("menus: a right-click on a side panel opens the window's menu (Display), at the pointer", windowMenu);

        // ---- This scan's rows: the rating and the colour codes, one click each.
        if (scan != null)
        {
            int ratedBefore = _marks.RatingOf(scan.Id);
            OpenModelMenu(onView);
            await Frames(1);
            bool subOpened = _bar.OpenSubOf(MenuModel, BarSubThisScan);
            await Frames(1);
            bool starPressed = _bar.Press(MenuThisScan, BarRate + 3);
            await Frames(3);
            bool rated = _marks.RatingOf(scan.Id) == 3 && _bar.IsOpen && _bar.OpenSubMenu == MenuThisScan && _bar.ChoiceButton(MenuThisScan, BarRate + 3)!.GetMeta("bones_on").AsBool() && !_bar.ChoiceButton(MenuThisScan, BarRate + 4)!.GetMeta("bones_on").AsBool();
            _bar.Press(MenuThisScan, BarRate + 3);
            await Frames(3);
            Check($"model's menu: a star under This scan rates the scan on show, and the menu stays open showing it; the same star again takes the rating away (sub {subOpened}, pressed {starPressed}, rated {rated})",
                subOpened && starPressed && rated && _marks.RatingOf(scan.Id) == 0);
            RateScan(scan.Id, ratedBefore);
            _bar.Close();
        }

        // ---- Display: the panels, the parts of the window, the text size.
        bool listShownBefore = SkeletonShown, rightBefore = !_rightDock.Collapsed;
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.Key1, AltPressed = true, Pressed = true });
        await Frames(2);
        bool skeletonOff = !SkeletonShown && !_tree.IsVisibleInTree();
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.Key1, AltPressed = true, Pressed = true });
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.Key3, AltPressed = true, Pressed = true });
        await Frames(2);
        bool rightOff = _rightDock.Collapsed && SkeletonShown;
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.Key3, AltPressed = true, Pressed = true });
        BarChosen(BarFoldAll);
        await Frames(2);
        bool allFolded = _leftDock.Collapsed && _rightDock.Collapsed && _bar.IsVisibleInTree();
        BarChosen(BarSkeleton);
        BarChosen(BarRight);
        await Frames(2);
        Check($"bar: Display's panels: Alt+1 folds and opens the bone list, Alt+3 the panel on the right, Fold every panel both (list off {skeletonOff}, right off {rightOff}, all folded {allFolded})",
            listShownBefore && rightBefore && skeletonOff && rightOff && allFolded && SkeletonShown && !_rightDock.Collapsed);
        BarChosen(BarBalls);
        await Frames(2);
        bool ballsOff = !_gizmo.IsVisibleInTree() && !_lightBall.IsVisibleInTree() && LayoutNow().GetValue("view", "balls_hidden", false).AsBool();
        BarChosen(BarBalls);
        await Frames(2);
        Check("bar: Display's Gyro and light balls takes both balls off the view and puts them back, and is kept with the layout", ballsOff && _gizmo.IsVisibleInTree() && _lightBall.IsVisibleInTree());

        _bar.Open(MenuDisplay);
        await Frames(1);
        _bar.Press(MenuDisplay, BarTextSize + TextSize.Larger);
        await Frames(3);
        Label plain = new() { Text = "Words" };
        _leftDock.AddChild(plain);
        await Frames(1);
        bool larger = Look.Step == TextSize.Larger && _titleLabel.GetThemeFontSize("font_size") == 20 && _tree.GetThemeFontSize("font_size") == 16 && plain.GetThemeFontSize("font_size") == 16
            && _bar.IsOpen && LayoutNow().GetValue("window", "text_size", 0).AsInt32() == TextSize.Larger;
        await Frames(2);
        await Snapshot("bar-3-text-larger");
        Rect2 rightAtLarger = _rightDock.GetGlobalRect(), barAtLarger = _bar.GetGlobalRect();
        bool fitsAtLarger = rightAtLarger.End.X <= window.X + 1f && barAtLarger.End.X <= window.X + 1f && _bar.FindField.GetGlobalRect().End.X <= window.X + 1f;
        Check($"bar: at A+ the window still fits its width: the right panel ends at {rightAtLarger.End.X:0} and the bar at {barAtLarger.End.X:0} of {window.X:0}", fitsAtLarger);
        _bar.Press(MenuDisplay, BarTextSize + TextSize.Smaller);
        await Frames(3);
        bool smaller = _titleLabel.GetThemeFontSize("font_size") == 16 && _tree.GetThemeFontSize("font_size") == 13 && plain.GetThemeFontSize("font_size") == 13
            && Look.Sized(GetTree().Root).All(s => s.Drawn == TextSize.Scaled(s.Written, TextSize.Smaller));
        _bar.Close();
        BarChosen(BarWindowBack);
        await Frames(2);
        bool keptOverReset = Look.Step == TextSize.Smaller;
        SetTextSize(TextSize.AsStarted);
        await Frames(2);
        plain.QueueFree();
        Check($"bar: Display's text size: A+ draws the words as written, A− a step under A, every part follows, it is kept with this computer's layout and Put the window back leaves it (larger {larger}, smaller {smaller}, kept {keptOverReset})",
            larger && smaller && keptOverReset && _titleLabel.GetThemeFontSize("font_size") == 18);

        // ---- Mark and Measure: the lines start what the buttons on the right start.
        if (_modelPanel.CanAddFeatures)
        {
            BarChosen(BarPoint);
            await Frames(2);
            bool pointing = _modelPanel.IsPicking && _toolHint.Visible && MarkLines().Single(l => l.Id == BarCancel) is { Disabled: false };
            BarChosen(BarCancel);
            await Frames(2);
            BarChosen(BarAngleLines);
            await Frames(2);
            bool angle = _modelPanel.IsPicking && _modelPanel.PromptText.Length > 0;
            BarChosen(BarCancel);
            BarChosen(BarBoard);
            await Frames(2);
            bool boardChoices = _modelPanel.BoardMenuIsOpen;
            _modelPanel.CloseBoardMenu();
            Check($"bar: Mark › Point and Measure › Angle between two lines start placing as the buttons do, Cancel stops it, and Board opens the board's choices (point {pointing}, angle {angle}, board {boardChoices})",
                pointing && angle && boardChoices && !_modelPanel.IsPicking);
        }

        // ---- The find box.
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.F, CtrlPressed = true, Pressed = true });
        await Frames(1);
        bool keysThere = GetViewport().GuiGetFocusOwner() == _bar.FindField;
        _bar.FindField.Text = "collar bone";
        _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, "collar bone");
        await Frames(2);
        bool clavicles = _bar.FoundShown && _bar.FoundCount == 2 && Enumerable.Range(0, 2).All(i => _bar.FoundText(i).StartsWith("Clavicle"));
        string onShowName = scan != null ? ScanListName(scan) : "";
        bool foundOnShow = true;
        if (scan != null)
        {
            _bar.FindField.Text = onShowName;
            _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, onShowName);
            await Frames(2);
            await Snapshot("bar-4-find");
            foundOnShow = _bar.FoundCount >= 1 && _found[0].Id == scan.Id && _found[0].Kind == FoundKind.Scan;
        }
        _bar.FindField.Text = "zzzz";
        _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, "zzzz");
        await Frames(1);
        bool nothing = _bar.FoundShown && _bar.FoundCount == 0;
        _bar.FindField.Text = "";
        _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, "");
        _bar.Close();
        _bar.FindField.ReleaseFocus();
        await Frames(1);
        Check($"bar: Ctrl+F puts the keys in the find box; an everyday name finds the bone; the scan on show is found by its name, first; nothing found says so (keys {keysThere}, collar bone {clavicles}, scan {foundOnShow}, nothing {nothing})",
            keysThere && clavicles && foundOnShow && nothing && !_bar.FoundShown);

        // ---- Help's windows and the sources page.
        BarChosen(BarKeys);
        await Frames(2);
        bool keys = _keysWindow is { Visible: true } && _keysWindow.GetChildren().OfType<Label>().Any(l => l.Text.Contains("Ctrl+F finds"));
        _keysWindow?.Hide();
        BarChosen(BarAboutBones);
        await Frames(2);
        string about = _aboutBones?.GetNode<Label>("Words").Text ?? "";
        bool aboutShown = _aboutBones is { Visible: true } && about.Contains(ProjectSettings.GetSetting("application/config/version", "").AsString())
            && about.Contains("Original authors\n" + Authorship.OriginalAuthors) && about.Contains("Licence and usage") && !about.Contains("Inter");
        _aboutBones?.Hide();
        BarChosen(BarSources);
        await Frames(2);
        bool typeOnSources = _sourcesWindow.HeadingOf("type") != null && _sourcesWindow.Links.Contains(SourcesWindow.TypePage) && _sourcesWindow.Links.Contains(SourcesWindow.TypeLicencePage);
        _sourcesWindow.Hide();
        await Frames(1);
        Check($"bar: Help › Keys and mouse and About Bones open their windows, About naming the original authors (the type's line is on the sources page, not About); the sources page names the type and its licence (keys {keys}, about {aboutShown}, sources {typeOnSources})",
            keys && aboutShown && typeOnSources);
        Check("bar: the help lines under the view say where the menus are now", KeysAndMouse.Contains("Menus: right-click the view (or ⋯ Model) for the scan's")
            && KeysAndMouse.Contains("right-click the view for the model's menu") && !KeysAndMouse.Contains("menu button") && !KeysAndMouse.Contains("right panel"));
        Label helpLines = _helpFold.Content.GetChildren().OfType<Label>().First();
        float widest = KeysAndMouse.Split('\n').Max(line => Look.Regular.GetStringSize(line, HorizontalAlignment.Left, -1, Look.Px(14)).X);
        Check($"bar: at A each line of help under the view is one line in the window's type ({widest:0} of {helpLines.Size.X:0} px)", widest <= helpLines.Size.X);
    }

    /// <summary>Choosing what the find box found: a scan is shown and chosen in the list; a bone with no scan opens the whole skeleton with it chosen (G4-where), or, with no whole skeleton, is chosen and shows nothing. It changes what is on show, so it runs last.</summary>
    private async Task BarFindPickTest(System.Action<string, bool> Check)
    {
        if (_pack == null) return;
        Specimen? listed = _pack.Specimens.FirstOrDefault(Listed);
        bool scanChosen = true;
        if (listed != null)
        {
            string name = ScanListName(listed);
            _bar.FocusFind();
            _bar.FindField.Text = name;
            _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, name);
            await Frames(2);
            _bar.FindField.EmitSignal(LineEdit.SignalName.TextSubmitted, name);
            for (int i = 0; i < 600 && _specimenOnShow?.Id != listed.Id; i++) await Frames(1);
            await Frames(2);
            scanChosen = _specimenOnShow?.Id == listed.Id && !_bar.FoundShown && _tree.GetSelected() != null && GetViewport().GuiGetFocusOwner() != _bar.FindField;
        }
        Bone? bare = _pack.Bones.FirstOrDefault(b => !_pack.SpecimensOf(b.Id).Any(Listed) && b.Everyday.Count > 0);
        bool boneChosen = bare != null;
        if (bare != null)
        {
            string everyday = _pack.EverydayNames(bare)[0];
            _bar.FindField.Text = everyday;
            _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, everyday);
            await Frames(2);
            int at = _found.FindIndex(f => f.Id == bare.Id);
            _bar.PickFound(at);
            await Frames(3);
            bool listChosen = at >= 0 && _tree.GetSelected()?.GetMetadata(0).AsString() == bare.Id && _specimenOnShow == null;
            // With the whole skeleton in the collection (G4-where): the map opens with the bone chosen, its card beside it.
            boneChosen = listChosen && (_pack.Skeleton == null || (_mapOnShow && _mapChosen == bare.Id && _mapCard is { Visible: true }));
        }
        Check($"bar: choosing what the find box found shows a scan and chooses it in the bone list; a bone with no scan, found by an everyday name, opens the whole skeleton with it chosen and its row chosen (scan {scanChosen}, bone {boneChosen}, map {_mapOnShow})",
            scanChosen && boneChosen);
        _bar.FindField.Text = "";
        // What follows (the sessions) starts from a scan on show, as it did before the map.
        if (_mapOnShow && listed != null)
        {
            SelectInList(listed.Id);
            for (int i = 0; i < 600 && _specimenOnShow?.Id != listed.Id; i++) await Frames(1);
            await Frames(2);
        }
    }
}
