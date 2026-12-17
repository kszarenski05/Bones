// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of M12's stage B3 (D-189): the right edge "View and
/// measurements" with its parts in order, On now, the Display part's rows,
/// Turning, Measurements and Points and notes with their lists, About this
/// scan, Set up, what left the view, and which parts are open kept with
/// the layout. Run in the model part, after the left edge's; it leaves the
/// right edge and the display as it found them.
/// </summary>
public partial class Main
{
    private async Task RightEdgeSelfTest(System.Action<string, bool> Check)
    {
        if (_subject == null) return;
        _rightDock.Collapsed = false;
        ResetDisplay();
        // Earlier tests may have scrolled the parts (Set up brought into view): start from the top, where the clicks below land.
        ScrollContainer partsScroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        partsScroll.ScrollVertical = 0;
        await Frames(2);

        // ---- The panel, its heading and its parts in order.
        List<Bones.Ui.Part> shown = _modelPanel.Parts.GetChildren().OfType<Bones.Ui.Part>().Where(p => p.Visible).ToList();
        Check($"right edge: the panel is \"View and measurements\", with no menus in its heading since M13, and its parts in order ({string.Join(", ", shown.Select(p => p.Title))})",
            _rightDock.Title == "View and measurements" && _rightDock.FindChild("MarkAndMeasure", true, false) == null
            && shown.Select(p => p.Title).SequenceEqual(new[] { "On now", "Display", "Turning", "Measurements", "Landmark checklist", "Facts", "Points and notes", "About this scan", _modelPanel.SetupName }));
        Check("right edge: today's tabs, the line at the foot of the view, the row of view buttons and the row of rulers and units are gone",
            _rightDock.FindChildren("*", "TabContainer", true, false).Count == 0 && FindChild("StateLine", true, false) == null
            && FindChild("ViewButtons", true, false) == null && FindChild("MeasuringRow", true, false) == null && FindChild("TurnButtons", true, false) is Control turns && _turningPart.IsAncestorOf(turns)
            && _viewButtons.All(b => _turningPart.IsAncestorOf(b)) && _turningPart.IsAncestorOf(_spinButton) && _displayPart.IsAncestorOf(_rulersButton));
        Check("right edge: On now, Display, Measurements, the landmark checklist and Facts open as the app first starts; Turning, Points and notes, About this scan and the set-up folded; Measurements folds like the others",
            RightParts.All(p => p.Part.Open == RightPartsOpenAtStart.Contains(p.Key)) && !_measuresPart.AlwaysOpen && _measuresPart.Heading.Icon != null
            && _turningPart.Heading.Icon != null);
        _bar.FillAll();
        List<string> viewLines = _bar.LinesOf(MenuDisplay).Select(l => l.Text).ToList();
        Check("right edge: the bar's Display names the panel and has no lines for the parts that left the view",
            viewLines.Contains("View and measurements") && !viewLines.Contains("Features and set-up") && !viewLines.Contains("Turn buttons") && !viewLines.Contains("Rulers and units") && !viewLines.Contains("View buttons"));

        // ---- On now: nothing to begin with; a change made in Display shows; a real click on it puts it back.
        bool emptyFirst = OnNowRows().Count == 0 && _onNowEmpty.IsVisibleInTree() && _onNowPart.Quiet == "";
        PressAt(Middle(_surfaceChoice.ButtonAt(1)));
        await Frames(2);
        bool plainOn = _surfaceMode == SurfaceMode.PlainBone && OnNowRows().SequenceEqual(new[] { "Plain bone" }) && _onNowPart.Quiet == "click one to put it back" && _surfaceChoice.On == 1;
        if (OnNowButtons().FirstOrDefault() is { } plainRow) PressAt(Middle(plainRow));
        await Frames(3);
        Check($"right edge: On now is empty as the app starts; Plain in the Display part puts \"Plain bone\" in it; a click on that puts the surface back (empty {emptyFirst}, plain {plainOn})",
            emptyFirst && plainOn && _surfaceMode == SurfaceMode.AsScanned && OnNowRows().Count == 0 && _surfaceChoice.On == 0);

        // ---- The Display part's rows act, and follow what other ways change.
        MenuChosen(DisplayParallel);
        await Frames(1);
        bool projectionFollows = _projectionChoice.On == 1;
        PressAt(Middle(_projectionChoice.ButtonAt(0)));
        PressAt(Middle(_reliefChoice.ButtonAt(2)));
        PressAt(Middle(_edgesButton));
        PressAt(Middle(_lightChoice.ButtonAt(2)));
        await Frames(2);
        bool rowsAct = !_rig.Parallel && _relief == Relief.Strong && _edgeShading && _lightDirection.DistanceTo(RakingLight) < 1e-3f && OnNowRows().Contains("Strong relief") && OnNowRows().Contains("Edge shading");
        SetLight(new Vector3(0.3f, 0.8f, 0.5f));
        bool lightElsewhere = _lightChoice.On == -1;
        PressAt(Middle(_lightChoice.ButtonAt(0)));
        await Frames(1);
        Check($"right edge: Projection, Relief, Edges and Light act at a click and follow the menus; a light moved elsewhere lights none of the three (menu {projectionFollows}, rows {rowsAct}, elsewhere {lightElsewhere})",
            projectionFollows && rowsAct && lightElsewhere && _lightChoice.On == 0 && _lightDirection.DistanceTo(DefaultLight) < 1e-3f);
        PressAt(Middle(_trianglesButton));
        PressAt(Middle(_rulersButton));
        PressAt(Middle(_backdropButtons[2]));
        await Frames(2);
        bool showAct = _triangles && _rulerSettings.Rulers && _backdrop == Backdrop.White && _trianglesButton.ButtonPressed && OnNowRows().Contains("White background") && !_putAllBack.Disabled;
        PressAt(Middle(_rulersButton));
        PressAt(Middle(_putAllBack));
        await Frames(2);
        Check($"right edge: the Show switches and the background act at a click; \"Put it all back\" puts the display back and is then greyed (acted {showAct})",
            showAct && !_rulerSettings.Rulers && DisplayIsAsStarted && _putAllBack.Disabled && OnNowRows().Count == 0 && !_trianglesButton.ButtonPressed && _surfaceChoice.On == 0 && _reliefChoice.On == 1);

        // The colour map's rows are checked with the colour map's own tests (RightEdgeMapKeyTest), so that no map is worked out before those.
        Check("right edge: with no colour map, the Detail and Key rows are not there", !_detailChoice.IsVisibleInTree() && !_mapKeyBar.IsVisibleInTree() && _mapChoice.On == 0);

        // A section from its row; Planes… opens every kind.
        partsScroll.ScrollVertical = 0;
        await Frames(2);
        PressAt(Middle(_sectionChoice.ButtonAt(1)));
        await SectionLaid();
        bool across = _section?.Kind == SectionKind.AcrossLength && _sectionChoice.On == 1 && OnNowRows().Any(r => r.StartsWith("Slice"));
        PressAt(Middle(_sectionChoice.ButtonAt(3)));
        await Frames(2);
        bool planesMenu = _displayMenus[0].Section.Visible;
        _displayMenus[0].Section.Hide();
        PressAt(Middle(_sectionChoice.ButtonAt(0)));
        await Frames(2);
        Check($"right edge: the Slice row lays a slice across the scan's length, \"Planes…\" opens every kind, Off removes it (across {across}, planes {planesMenu})",
            across && planesMenu && _section == null && _sectionChoice.On == 0);

        // ---- Turning: the named views, the turn buttons and Spin; the bar's Display line opens and folds it.
        bool turningFolded = !_spinButton.IsVisibleInTree() && !_viewButtons[0].IsVisibleInTree();
        BarChosen(BarTurnButtons);
        await Frames(2);
        _bar.FillAll();
        bool turningOpen = _turningPart.Open && _spinButton.IsVisibleInTree() && _viewButtons[0].IsVisibleInTree() && TurningShown && _bar.LinesOf(MenuDisplay).Single(l => l.Id == BarTurnButtons).On;
        await Snapshot("right-2-turning");
        await SpinWaysSelfTest(Check, partsScroll);
        BarChosen(BarTurnButtons);
        await Frames(2);
        Check($"right edge: Turning holds the named views, the turn buttons and Spin; Display › Turn buttons and Spin opens it and folds it (folded {turningFolded}, open {turningOpen})",
            turningFolded && turningOpen && !_turningPart.Open && !_spinButton.IsVisibleInTree());

        // ---- Measurements and Points and notes: each its list, their counts in the headings, the chosen one's details under its own list.
        List<Annotation> all = _modelPanel.AllAnnotations().ToList();
        int marks = all.Count(a => Bones.Model.ModelPanel.IsMark(a.Kind)), measures = all.Count - marks;
        Check($"right edge: points, lines and areas are listed under Points and notes, the rest under Measurements, with their numbers in the headings ({marks} and {measures})",
            _modelPanel.MarksCount == marks && _modelPanel.MeasuresCount == measures && _marksPart.Quiet == marks.ToString() && _measuresPart.Quiet == measures.ToString());
        _measuresPart.Heading.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool folded = !_measuresPart.Open && !_modelPanel.MeasuresPage.IsVisibleInTree() && _measuresPart.Size.Y < 60f;
        _measuresPart.Heading.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool stillOpen = folded && _measuresPart.Open && _modelPanel.MeasuresPage.IsVisibleInTree();
        if (all.FirstOrDefault(a => Bones.Model.ModelPanel.IsMark(a.Kind)) is { } mark && all.FirstOrDefault(a => !Bones.Model.ModelPanel.IsMark(a.Kind)) is { } measure)
        {
            _modelPanel.BeginEdit(mark.Id);
            await Frames(3);
            float withEditor = _modelPanel.Parts.GetCombinedMinimumSize().X;
            bool underMarks = _marksPart.Open && _modelPanel.EditorHome == "marks" && _modelPanel.MarksPage.IsVisibleInTree()
                && withEditor <= _rightDock.Width;
            partsScroll.EnsureControlVisible(_modelPanel.MarksPage);
            await Frames(2);
            await Snapshot("right-3-points-and-notes");
            _modelPanel.Select(measure.Id);
            await Frames(2);
            Check($"right edge: Measurements folds to its heading and opens again; choosing a point opens Points and notes with its details under it; choosing a measurement takes them back under Measurements (open {stillOpen}, under the points {underMarks}, {withEditor:0} px wide with its details)",
                stillOpen && underMarks && _modelPanel.EditorHome == "measures");
            _modelPanel.Select("");
            _marksPart.Open = false;
        }
        partsScroll.EnsureControlVisible(_measuresPart.Heading);
        await Frames(2);
        PressAt(Middle(_measuresAdd));
        await Frames(2);
        Rect2 measureAt = _bar.PanelOf(MenuMeasure).GetGlobalRect(), windowAt = GetViewport().GetVisibleRect();
        // Under the + when it fits there; a menu taller than the room below is moved up, never off the window.
        bool measureMenu = _bar.OpenMenu == MenuMeasure && _bar.PanelOf(MenuMeasure).Visible && windowAt.Grow(1f).Encloses(measureAt)
            && (measureAt.Position.Y >= _measuresAdd.GetGlobalRect().End.Y - 1f || measureAt.End.Y >= windowAt.End.Y - 12f);
        _bar.Close();
        await Frames(1);
        Check($"right edge: + in the Measurements heading opens the Measure menu under it (M13) ({measureMenu})", measureMenu);

        // ---- About this scan: the record and the scan's figures, as in its window.
        _aboutPart.Open = true;
        EnsureSurface();
        await WaitForSurface();
        PollAbout();
        _aboutTask?.Wait();
        PollAbout();
        await Frames(2);
        string aboutShown = _aboutPartText.GetParsedText();
        Check("right edge: About this scan shows the scan's record and figures, the same page as its window, with Copy",
            aboutShown.Contains("Record") && !aboutShown.Contains("Working out") && _aboutPlain.Contains("Record") && !_aboutPartCopy.Disabled && _aboutPartText.IsVisibleInTree());

        // ---- Set up: a part, brought into view by the panel; no button to remove the scan from the pack (D-185).
        _modelPanel.ShowTab(1);
        await Frames(3);
        bool setupOpen = _setupPart.Open && _modelPanel.SetupPage.IsVisibleInTree();
        bool noRemove = !_rightDock.FindChildren("*", "Button", true, false).OfType<Button>().Any(b => b.IsVisibleInTree() && b.Text.StartsWith("Remove this scan"));
        await Snapshot("right-4-about-and-setup");
        Check($"right edge: \"{_modelPanel.SetupName}\" opens into view when asked for, with no button to remove the scan (open {setupOpen})", setupOpen && noRemove);

        // ---- Which parts are open is kept with the layout; putting the window back folds them as they started.
        _turningPart.Open = true;
        ConfigFile kept = LayoutNow();
        string keptWords = kept.GetValue("right", "parts_open", "").AsString();
        PutRightPartsBack();
        bool asStarted = RightParts.All(p => p.Part.Open == RightPartsOpenAtStart.Contains(p.Key));
        ReadLayout(kept);
        bool cameBack = _turningPart.Open && _aboutPart.Open && _setupPart.Open && _onNowPart.Open;
        PutRightPartsBack();
        await Frames(2);
        Check($"right edge: which parts are open is kept with the window's layout ({keptWords}); put back, they are as the app starts (as started {asStarted}, came back {cameBack})",
            keptWords.Contains("turning") && keptWords.Contains("about") && asStarted && cameBack && !_turningPart.Open && _displayPart.Open);

        await MovingPartsSelfTest(Check, partsScroll);

        // ---- It fits: no part is wider than the panel, at A and at A+.
        float atA = _modelPanel.Parts.GetCombinedMinimumSize().X;
        SetTextSize(TextSize.Larger);
        await Frames(3);
        float atLarger = _modelPanel.Parts.GetCombinedMinimumSize().X;
        Rect2 panelAtLarger = _rightDock.GetGlobalRect();
        float windowWidth = GetViewport().GetVisibleRect().Size.X;
        SetTextSize(TextSize.AsStarted);
        await Frames(2);
        Check($"right edge: its parts need {atA:0} px at A and {atLarger:0} px at A+, within the panel's {_rightDock.Width:0}; at A+ the panel still ends inside the window ({panelAtLarger.End.X:0} of {windowWidth:0})",
            atA <= _rightDock.Width && atLarger <= _rightDock.Width + 1f && panelAtLarger.End.X <= windowWidth + 1f);
        // Left as found: the display as it starts, nothing chosen.
        ResetDisplay();
        _modelPanel.Select("");
        await Frames(2);
    }

    /// <summary>
    /// The four ways under Spin (D-212), by real clicks: each starts Spin
    /// that way and is lit; the lit one pressed while it turns stops it;
    /// another way set from More directions… lights none of them and is
    /// named beside it. Turning is open; Spin is left off, right to left.
    /// </summary>
    private async Task SpinWaysSelfTest(System.Action<string, bool> Check, ScrollContainer partsScroll)
    {
        if (_spinAcrossRow == null || _spinUpDownRow == null || _spinMoreWays == null || _spinWayNow == null)
        {
            Check("spin's ways: the buttons under Spin are made", false);
            return;
        }
        _spinButton.ButtonPressed = false;
        SpinChosen(SpinRightToLeft);
        partsScroll.EnsureControlVisible(_spinMoreWays);
        await Frames(2);
        string[] words = Enumerable.Range(0, 2).Select(i => _spinAcrossRow.ButtonAt(i).Text).Concat(Enumerable.Range(0, 2).Select(i => _spinUpDownRow.ButtonAt(i).Text)).ToArray();
        bool made = _turningPart.IsAncestorOf(_spinAcrossRow) && _spinAcrossRow.IsVisibleInTree() && _spinUpDownRow.IsVisibleInTree() && _spinMoreWays.IsVisibleInTree()
            && FindChild("TurnButtons", true, false) is Control turnButtons && turnButtons.IsAncestorOf(_spinUpDownRow)
            && words.SequenceEqual(new[] { "\u2192  Left to right", "\u2190  Right to left", "\u2193  Top to bottom", "\u2191  Bottom to top" })
            && Enumerable.Range(0, 2).All(i => _spinAcrossRow.ButtonAt(i).TooltipText.Length > 0 && _spinUpDownRow.ButtonAt(i).TooltipText.Length > 0) && _spinMoreWays.TooltipText.Length > 0;
        bool startsRightToLeft = _spinAcrossRow.On == 1 && _spinUpDownRow.On == -1 && _spinWayNow.Text == "" && !_spinButton.ButtonPressed;
        Check($"spin's ways: under Spin, in Turning, its four ways across the screen are buttons ({string.Join(", ", words)}) with More directions…; as the app starts Right to left is lit and Spin is off",
            made && startsRightToLeft);

        List<string> results = new();
        foreach ((Bones.Ui.ChoiceRow row, int index, float angle, string named) in new[]
        {
            (_spinAcrossRow, 0, 0f, "left to right"), (_spinUpDownRow, 0, 90f, "top to bottom"), (_spinUpDownRow, 1, 270f, "bottom to top"), (_spinAcrossRow, 1, 180f, "right to left"),
        })
        {
            Basis before = _rig.Camera.GlobalBasis;
            PressAt(Middle(row.ButtonAt(index)));
            await Frames(4);
            bool on = _spinButton.ButtonPressed && _spinWay == SpinWay.Across && Mathf.IsEqualApprox(_spinAngle, angle) && SpinWords() == named
                && row.On == index && (row == _spinAcrossRow ? _spinUpDownRow : _spinAcrossRow).On == -1 && OnNowRows().Contains($"Spinning {named}");
            bool turned = _rig.Camera.GlobalBasis.X.Dot(before.X) < 0.999999f || _rig.Camera.GlobalBasis.Y.Dot(before.Y) < 0.999999f;
            results.Add($"{named}: {(on ? "on" : "NOT ON")}{(turned ? "" : ", NOT TURNING")}");
        }
        Check($"spin's ways: a real click on each starts Spin that way, lit, named in On now, and the model turns ({string.Join("; ", results)})",
            results.All(r => !r.Contains("NOT")));

        // The lit one pressed while Spin turns that way stops it, and it stays the way Spin is set to.
        PressAt(Middle(_spinAcrossRow.ButtonAt(1)));
        await Frames(2);
        bool stopped = !_spinButton.ButtonPressed && _spinAngle == 180f && _spinAcrossRow.On == 1 && !OnNowRows().Any(r => r.StartsWith("Spinning"));
        PressAt(Middle(_spinUpDownRow.ButtonAt(0)));
        await Frames(2);
        bool otherStarts = _spinButton.ButtonPressed && _spinAngle == 90f;
        PressAt(Middle(_spinButton));
        await Frames(2);
        bool spinStops = !_spinButton.ButtonPressed && _spinUpDownRow.On == 0;
        Check($"spin's ways: pressing the lit way while Spin turns stops it; another way starts it again; Spin itself still stops it, the way kept (stopped {stopped}, started {otherStarts}, Spin {spinStops})",
            stopped && otherStarts && spinStops);

        // A way that is not one of the four: none lit, named beside More directions…, which opens every way.
        SpinChosen(SpinRollClockwise);
        await Frames(1);
        bool noneLit = _spinAcrossRow.On == -1 && _spinUpDownRow.On == -1 && _spinWayNow.Text == "now rolling clockwise";
        PressAt(Middle(_spinMoreWays));
        await Frames(2);
        bool menuOpen = _spinMenu is { Visible: true } menu && menu.IsItemChecked(menu.GetItemIndex(SpinRollClockwise));
        _spinMenu?.Hide();
        SpinChosen(SpinLongAxis);
        bool axisNamed = _spinWayNow.Text == "now about the scan's long axis";
        SpinChosen(SpinRightToLeft);
        await Frames(1);
        Check($"spin's ways: set to roll or to a scan's axis, none of the four is lit and the way is named beside More directions…, which opens every way (none lit {noneLit}, menu {menuOpen}, axis {axisNamed})",
            noneLit && menuOpen && axisNamed && _spinAcrossRow.On == 1 && _spinWayNow.Text == "");
        _spinButton.ButtonPressed = false;
        _rig.ResetView(snap: true);
        partsScroll.ScrollVertical = 0;
        await Frames(2);
    }

    /// <summary>
    /// The right edge's parts moved by dragging their headings (D-212), with
    /// real presses, moves and letting go: a part dragged above another goes
    /// there without opening or folding; the line shows where it would go
    /// and the part dragged is dimmed; Escape gives it up; a plain click
    /// still opens and folds; the box shown while placing stays under On
    /// now; the order is kept with the layout; putting the window back puts
    /// the order back.
    /// </summary>
    private async Task MovingPartsSelfTest(System.Action<string, bool> Check, ScrollContainer partsScroll)
    {
        PutRightPartsBack();
        partsScroll.ScrollVertical = 0;
        await Frames(3);
        string[] first = { "on_now", "display", "turning", "measurements", "checklist", "facts", "points", "about", "setup" };
        bool startsInOrder = RightPartsInOrder().SequenceEqual(first) && _onNowPart.Movable && _measuresPart.Movable
            && _turningPart.Heading.TooltipText.Contains("drag it up or down to move it") && _measuresPart.Heading.TooltipText.Contains("drag it up or down to move it");

        // Drag Turning (folded) by its heading to the upper half of Display: it goes between On now and Display.
        bool dimmed = false, lineShown = false, lineBetween = false;
        async Task Drag(Bones.Ui.Part part, Vector2 to, bool escape = false)
        {
            Vector2 from = Middle(part.Heading), last = from;
            GetViewport().PushInput(new InputEventMouseMotion { Position = from, GlobalPosition = from }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            for (int stride = 1; stride <= 8; stride++)
            {
                Vector2 here = from.Lerp(to, stride / 8f);
                GetViewport().PushInput(new InputEventMouseMotion { Position = here, GlobalPosition = here, Relative = here - last, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
                last = here;
                await Frames(1);
            }
            dimmed = part.Modulate.A < 0.9f && part.Moving;
            lineShown = _partDropLine is { Visible: true };
            if (escape) GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to }, inLocalCoords: true);
            if (escape) GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false }, inLocalCoords: true);
            await Frames(3);
        }
        Rect2 displayAt = _displayPart.GetGlobalRect();
        Vector2 intoDisplayTop = new(Middle(_displayPart.Heading).X, displayAt.Position.Y + 12f);
        float lineY = PartDropSlot(_turningPart, intoDisplayTop).LineY;
        lineBetween = Mathf.Abs(lineY - displayAt.Position.Y) < 1f;
        await Drag(_turningPart, intoDisplayTop);
        List<string> afterUp = RightPartsInOrder();
        bool movedUp = afterUp.SequenceEqual(new[] { "on_now", "turning", "display", "measurements", "checklist", "facts", "points", "about", "setup" });
        bool notToggled = !_turningPart.Open && _displayPart.Open;
        bool restored = _turningPart.Modulate.A > 0.99f && _partDropLine is { Visible: false } && _partMoving == null;
        await Snapshot("right-5-part-moved");
        Check($"right edge: a real drag of Turning's heading into the top half of Display moves it between On now and Display, without opening it; while dragged it is dimmed and a line shows where it goes ({string.Join(",", afterUp)}; dimmed {dimmed}, line {lineShown}, line at Display's top {lineBetween}, put back after {restored})",
            startsInOrder && movedUp && notToggled && dimmed && lineShown && lineBetween && restored);

        // Kept with the layout, and read back from it.
        ConfigFile kept = LayoutNow();
        string keptOrder = kept.GetValue("right", "parts_order", "").AsString();
        PutRightPartsBack();
        bool putBack = RightPartsInOrder().SequenceEqual(first);
        ReadLayout(kept);
        bool readBack = RightPartsInOrder().SequenceEqual(afterUp);
        Check($"right edge: the parts' order is kept with the window's layout ({keptOrder}) and read back from it; Put the window back puts the first order back (back {putBack}, read {readBack})",
            keptOrder == "on_now,turning,display,measurements,checklist,facts,points,about,setup" && putBack && readBack);

        // Parts new since the order was kept (the landmark checklist after Measurements, Facts after it) go after the part each follows as the app first has them; Facts opens.
        ConfigFile older = LayoutNow();
        older.SetValue("right", "parts_order", "on_now,turning,display,measurements,points,about,setup");
        older.SetValue("right", "parts_open", "on_now,display,measurements");
        ReadLayout(older);
        List<string> withNew = RightPartsInOrder();
        Check($"right edge: an order kept before a part was new puts the new part after the one it follows as the app first has them, and Facts, new since, opens ({string.Join(",", withNew)}; Facts open {_factsPart.Open})",
            withNew.SequenceEqual(new[] { "on_now", "turning", "display", "measurements", "checklist", "facts", "points", "about", "setup" }) && _factsPart.Open && !_checklistPart.Open);
        ReadLayout(kept);

        // Escape while dragging gives it up: nothing moves, and letting go folds nothing.
        await Frames(2);
        Vector2 belowMeasurements = new(Middle(_measuresPart.Heading).X, _measuresPart.GetGlobalRect().End.Y - 4f);
        await Drag(_displayPart, belowMeasurements, escape: true);
        bool gaveUp = RightPartsInOrder().SequenceEqual(afterUp) && _displayPart.Open && _partMoving == null && _partDropLine is { Visible: false } && _displayPart.Modulate.A > 0.99f;
        // A plain click on a heading still opens and folds it.
        PressAt(Middle(_turningPart.Heading));
        await Frames(2);
        bool clickOpens = _turningPart.Open;
        PressAt(Middle(_turningPart.Heading));
        await Frames(2);
        bool clickFolds = !_turningPart.Open;
        Check($"right edge: Escape while a part is dragged leaves every part where it was, and letting go folds nothing; a plain click on a heading still opens and folds it (gave up {gaveUp}, opens {clickOpens}, folds {clickFolds})",
            gaveUp && clickOpens && clickFolds);

        // Held near the foot of the panel, the parts scroll so that a part can be taken past what shows (more open than fits); Escape then.
        _aboutPart.Open = _turningPart.Open = true;
        partsScroll.ScrollVertical = 0;
        await Frames(3);
        Vector2 grip = Middle(_displayPart.Heading), nearFoot = new(grip.X, partsScroll.GetGlobalRect().End.Y - 10f);
        GetViewport().PushInput(new InputEventMouseMotion { Position = grip, GlobalPosition = grip }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = grip, GlobalPosition = grip, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseMotion { Position = nearFoot, GlobalPosition = nearFoot, Relative = nearFoot - grip, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
        int scrolledFrom = partsScroll.ScrollVertical;
        bool overflows = partsScroll.GetVScrollBar().MaxValue > partsScroll.GetGlobalRect().Size.Y + 1.0;
        for (int i = 0; i < 6; i++) PollPartMove(0.05);
        await Frames(1);
        bool scrolled = partsScroll.ScrollVertical > scrolledFrom;
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = nearFoot, GlobalPosition = nearFoot }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false }, inLocalCoords: true);
        await Frames(2);
        Check($"right edge: while a part is dragged near the foot of the panel the parts scroll on, when there is more than fits (more {overflows}, scrolled {scrolledFrom} to {partsScroll.ScrollVertical})",
            (!overflows || scrolled) && RightPartsInOrder().SequenceEqual(afterUp) && _displayPart.Open && _partMoving == null);

        // On now dragged to the foot: the box shown while placing goes with it. With Display folded, every part fits.
        PutRightPartsBack();
        _displayPart.Open = false;
        _factsPart.Open = false;
        partsScroll.ScrollVertical = 0;
        await Frames(3);
        Bones.Ui.Part lastShown = _modelPanel.Parts.GetChildren().OfType<Bones.Ui.Part>().Last(p => p.Visible);
        Rect2 lastAt = lastShown.GetGlobalRect();
        Vector2 belowAll = new(Middle(lastShown.Heading).X, Mathf.Min(lastAt.End.Y, partsScroll.GetGlobalRect().End.Y) - 3f);
        int expectedSlot = PartDropSlot(_onNowPart, belowAll).Slot;
        await Drag(_onNowPart, belowAll);
        List<string> afterDown = RightPartsInOrder();
        bool onNowLast = afterDown.IndexOf("on_now") == expectedSlot && afterDown.IndexOf("on_now") > afterDown.IndexOf("points")
            && _modelPanel.PlacingBox.GetIndex() == _onNowPart.GetIndex() + 1 && !_displayPart.Open;
        PutRightPartsBack();
        partsScroll.ScrollVertical = 0;
        await Frames(2);
        Check($"right edge: On now dragged to the foot of the panel goes after the parts there, the box shown while placing a feature still under it ({string.Join(",", afterDown)}); put back after",
            onNowLast && RightPartsInOrder().SequenceEqual(first) && _modelPanel.PlacingBox.GetIndex() == _onNowPart.GetIndex() + 1 && _displayPart.Open);
    }

    /// <summary>
    /// Run with the colour map's tests, while a curvature map is on: its Detail
    /// and Key rows in the Display part, and the key on the view only while
    /// that one cannot be seen (B3).
    /// </summary>
    private async Task RightEdgeMapKeyTest(System.Action<string, bool> Check)
    {
        bool rightWasFolded = _rightDock.Collapsed, displayWasOpen = _displayPart.Open;
        _rightDock.Collapsed = false;
        _displayPart.Open = true;
        _modelPanel.Parts.GetParent<ScrollContainer>().ScrollVertical = 0;
        await Frames(3);
        bool onPanel = _colourMap == ColourMap.Curvature && _mapChoice.On == 1 && _detailChoice.IsVisibleInTree() && _detailChoice.On == (int)_mapDetail && _mapKeyBar.IsVisibleInTree()
            && _mapKeyLook.IsVisibleInTree() && _mapKeyLow.Text.Length > 0 && _mapKeyHigh.Text.Length > 0 && !_mapLegendHolder.Visible && _mapLegend.Visible && OnNowRows().Contains("Curvature map");
        await Snapshot("right-1-display-curvature");
        _displayPart.Heading.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool onView = !_displayPart.Open && _mapLegendHolder.Visible && _mapLegend.IsVisibleInTree();
        _displayPart.Heading.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool backOnPanel = !_mapLegendHolder.Visible;
        Check($"right edge: with a curvature map on, the Display part shows its Detail and its key under its row, and the key on the view goes; with the part folded the key on the view comes back (panel {onPanel}, view {onView}, back {backOnPanel})",
            onPanel && onView && backOnPanel);
        _displayPart.Open = displayWasOpen;
        _rightDock.Collapsed = rightWasFolded;
        await Frames(2);
    }

    /// <summary>
    /// M12 stage B4: one flat list in Measurements, a chosen row unfolding,
    /// its right-click with the colours as one row, its keys, the placing box
    /// under On now with the new row first in the list, and no kind buttons.
    /// </summary>
    private async Task MeasurementsSelfTest(System.Action<string, bool> Check)
    {
        ScrollContainer partsScroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        _modelPanel.Select("");
        await Frames(2);
        // Choosing a row turns the model to it: the view is put back afterwards, for the checks that follow.
        (Quaternion Orientation, float Distance, Vector3 Pivot, bool Centred) viewBefore = (_rig.Orientation, _rig.Distance, _rig.Pivot, _rig.IsCentred);
        List<Annotation> all = _modelPanel.AllAnnotations().ToList();
        Annotation? measure = all.FirstOrDefault(a => !Bones.Model.ModelPanel.IsMark(a.Kind) && a.Kind != AnnotationKind.Section && _modelPanel.MenuFor(a.Id).Any(m => m.Id == Bones.Model.ModelPanel.MenuDelete));
        var rows = _modelPanel.ListRows("measures");
        Check($"measurements: one flat list, a row to each measurement and kept slice with its name and figure, nothing unfolded while nothing is chosen ({rows.Count} rows)",
            rows.Count == _modelPanel.MeasuresCount && rows.All(r => r.Name.Length > 0 && !r.Unfolded) && rows.Select(r => r.Id).SequenceEqual(all.Where(a => !Bones.Model.ModelPanel.IsMark(a.Kind)).Select(a => a.Id))
            && _modelPanel.ListRows("marks").Count == _modelPanel.MarksCount);
        if (measure == null)
        {
            Check("measurements: the test scan has a measurement of the person's own to try", false);
            return;
        }

        // A real click on its row chooses it and unfolds it; a click on its line again folds it.
        Control row = _modelPanel.RowOf(measure.Id)!;
        partsScroll.EnsureControlVisible(row);
        await Frames(2);
        PressAt(row.GetGlobalRect().Position + new Vector2(row.Size.X * 0.4f, 12f));
        await Frames(3);
        var chosen = _modelPanel.ListRows("measures").FirstOrDefault(r => r.Id == measure.Id);
        IReadOnlyList<string> buttons = _modelPanel.ChosenButtons;
        float wide = _modelPanel.Parts.GetCombinedMinimumSize().X;
        partsScroll.EnsureControlVisible(row);
        await Frames(2);
        await Snapshot("measure-2-chosen");
        Check($"measurements: a click on a row chooses it and unfolds it in place: its figures, its note and Go to it, Rename, Place again and ⋯ ({string.Join(", ", buttons)}); the parts still fit the panel ({wide:0} px)",
            _modelPanel.SelectedId == measure.Id && chosen.Chosen && chosen.Unfolded && _modelPanel.EditorHome == "measures"
            && buttons.Contains("Go to it") && buttons.Contains("Rename  F2") && buttons.Contains("⋯") && _modelPanel.NoteLine.StartsWith("✎") && wide <= _rightDock.Width);
        PressAt(row.GetGlobalRect().Position + new Vector2(row.Size.X * 0.4f, 12f));
        await Frames(3);
        Check("measurements: a click on the chosen row's own line folds it", _modelPanel.SelectedId.Length == 0 && _modelPanel.ListRows("measures").All(r => !r.Unfolded));

        // Its right-click: the window's menus, its name as the heading, the nine colours as one row, the keys beside their lines.
        _modelPanel.OpenMenu(measure.Id, row.GetGlobalRect().Position + new Vector2(60f, 14f));
        await Frames(2);
        IReadOnlyList<BarLine> lines = _bar.LinesOf(_featureMenu);
        BarLine? colours = lines.FirstOrDefault(l => l.Kind == LineKind.Choices);
        bool menuRight = _modelPanel.MenuIsOpen && _bar.OpenMenu == _featureMenu && lines[0].Kind == LineKind.Heading && lines[0].Text == measure.Name.Trim()
            && colours != null && colours.Choices.Count == Bones.Model.ModelPanel.Palette.Length + 1 && colours.Choices.Take(Bones.Model.ModelPanel.Palette.Length).All(c => c.Look == ChoiceLook.Swatch)
            && colours.Choices.Last() is { Text: "Other…", Look: ChoiceLook.Word } && colours.Choices.Count(c => c.On) == 1
            && lines.Any(l => l.Text == Bones.Model.ModelPanel.MenuRenameText && l.Key == "F2") && lines.Any(l => l.Text == Bones.Model.ModelPanel.MenuCopyText && l.Key == "Ctrl+C")
            && lines.Any(l => l.Text == "Delete" && l.Key == "Del") && lines.Last().Text == "Delete"
            && _bar.PanelOf(_featureMenu).GetGlobalRect().Intersects(new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size));
        await Snapshot("measure-3-right-click");
        _bar.Press(_featureMenu, BarFeatureColour + 2);
        await Frames(3);
        string recoloured = _modelPanel.AllAnnotations().First(a => a.Id == measure.Id).Colour;
        _modelPanel.Undo();
        await Frames(1);
        Check($"measurements: its right-click is one of the window's menus, its name as the heading, the colours as one row, Rename F2, Copy its figures Ctrl+C and Delete Del; a colour chosen there colours it ({recoloured})",
            menuRight && string.Equals(recoloured, Bones.Model.ModelPanel.Palette[2].Hex, System.StringComparison.OrdinalIgnoreCase));
        _modelPanel.CloseMenu();

        // Its keys: F2 renames it, Ctrl+C copies its figures, Delete deletes it (Ctrl+Z brings it back).
        _modelPanel.Select(measure.Id);
        GetViewport().GuiReleaseFocus();
        _modelPanel._UnhandledKeyInput(new InputEventKey { Keycode = Key.F2, Pressed = true });
        await Frames(2);
        bool renaming = _modelPanel.Renaming && GetViewport().GuiGetFocusOwner() is LineEdit;
        GetViewport().GuiReleaseFocus();
        await Frames(2);
        string copied = "";
        System.Action<Annotation> copy = a => copied = a.Id;
        _modelPanel.CopyWanted += copy;
        _modelPanel._UnhandledKeyInput(new InputEventKey { Keycode = Key.C, CtrlPressed = true, Pressed = true });
        _modelPanel.CopyWanted -= copy;
        _modelPanel.BeginNotes(measure.Id);
        await Frames(2);
        bool noting = _modelPanel.WritingNote;
        GetViewport().GuiReleaseFocus();
        await Frames(2);
        int before = _modelPanel.AllAnnotations().Count();
        _modelPanel._UnhandledKeyInput(new InputEventKey { Keycode = Key.Delete, Pressed = true });
        bool deleted = _modelPanel.AllAnnotations().Count() == before - 1;
        _modelPanel.Undo();
        await Frames(1);
        Check($"measurements: with one chosen, F2 opens its name for typing (and focus elsewhere ends it), Ctrl+C copies its figures, Notes… opens its note, Delete deletes it and Ctrl+Z brings it back (renaming {renaming}, note {noting})",
            renaming && !_modelPanel.Renaming && copied == measure.Id && noting && !_modelPanel.WritingNote && deleted && _modelPanel.AllAnnotations().Count() == before);
        _modelPanel.Select("");

        // Placing: the box under On now, its hint and buttons, the new row first in the list with its figure so far; Backspace takes a point back.
        int boxAt = _modelPanel.PlacingBox.GetIndex();
        bool boxHidden = !_modelPanel.PlacingBox.Visible;
        _modelPanel.StartPicking(AnnotationKind.Distance);
        await Frames(2);
        var placing = _modelPanel.ListRows("measures");
        string firstCount = _modelPanel.PlacingBox.GetNode<Label>("Box/Column/Heading/Count").Text;
        Vector3 east = new Vector3(30f, 0f, 0f).Rotated(Vector3.Up, 0.9f), west = new Vector3(30f, 0f, 0f).Rotated(Vector3.Up, 1.3f);
        _modelPanel.Picked(east, east.Normalized());
        await Frames(1);
        string secondCount = _modelPanel.PlacingBox.GetNode<Label>("Box/Column/Heading/Count").Text;
        _modelPanel.Picked(west, west.Normalized());
        await Frames(2);
        string figure = _modelPanel.ListRows("measures")[0].Value;
        bool loupeBefore = _loupeOn;
        Button magnifier = _modelPanel.PlacingBox.FindChild("Magnifier", true, false) as Button ?? new Button();
        magnifier.EmitSignal(BaseButton.SignalName.Pressed);
        bool loupeTurned = _loupeOn != loupeBefore && magnifier.ButtonPressed == _loupeOn;
        magnifier.EmitSignal(BaseButton.SignalName.Pressed);
        partsScroll.ScrollVertical = 0;
        await Frames(2);
        await Snapshot("measure-1-placing");
        GetViewport().GuiReleaseFocus();
        _modelPanel._UnhandledKeyInput(new InputEventKey { Keycode = Key.Backspace, Pressed = true });
        int afterBackspace = _modelPanel.PointsPicked;
        Check($"measurements: placing a distance shows its box under On now ({_modelPanel.PlacingBox.GetIndex()} after {_onNowPart.GetIndex()}): \"{_modelPanel.PlacingBox.GetNode<Label>("Box/Column/Heading/Title").Text}\", {firstCount} then {secondCount}, the hint, Finish, Undo point, Cancel and Magnifier (which turns the magnifier on and off)",
            boxHidden && boxAt == _onNowPart.GetIndex() + 1 && _modelPanel.PlacingBox.Visible && firstCount == "point 1 of 2" && secondCount == "point 2 of 2"
            && _modelPanel.PromptText.Length > 0 && loupeTurned && magnifier.Visible);
        Check($"measurements: while it is placed, its row stands first in Measurements with its figure so far ({placing.FirstOrDefault().Name}, {figure}); Backspace takes the last point back ({afterBackspace} left)",
            placing.Count == rows.Count + 1 && placing[0].Id.Length == 0 && placing[0].Name.StartsWith("Distance") && figure.Length > 0 && afterBackspace == 1);
        _modelPanel.CancelPicking();
        await Frames(2);
        Check("measurements: Cancel puts the box and the new row away, and adds nothing",
            !_modelPanel.PlacingBox.Visible && _modelPanel.ListRows("measures").Count == rows.Count && _modelPanel.AllAnnotations().Count() == all.Count);
        _rig.GoTo(viewBefore.Orientation, viewBefore.Distance, viewBefore.Pivot, snap: true);
        await Frames(2);
        Check("measurements: the view is back as it was before these checks", viewBefore.Centred && _rig.Orientation.IsEqualApprox(viewBefore.Orientation) && Mathf.Abs(_rig.Distance - viewBefore.Distance) < 0.01f);
    }
}
