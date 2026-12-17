// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the list built on 2026-12-10: the saved mark on the title
/// line, the switch for tooltips, the turning ball and the light small until
/// pointed at, the one list of colours and Other…, menu options in the find
/// box, a slice with two ends kept between or outside them, and the units'
/// confirmation taken back. Run from the view panels' part, with a scan on
/// show; leaves everything as it found it.
/// </summary>
public partial class Main
{
    private async Task PriorityListSelfTest(System.Action<string, bool> Check)
    {
        if (_subject == null || _specimenOnShow == null)
        {
            Check("priority list: a scan is on show", false);
            return;
        }

        // ---- Saved, or modified.
        double embedWas = _embedAt;
        _embedAt = -1;
        _embedProblem = "";
        PollSaved();
        bool saved = _savedMark.Visible && _savedMark.Text == "✓ Saved" && _savedMark.TooltipText.Contains("saved");
        _embedAt = Now + 1000;
        PollSaved();
        bool modified = _savedMark.Text.StartsWith("✗ Modified") && _savedMark.Text.Contains("Save now") && _savedMark.TooltipText.Contains("click to save now");
        _embedProblem = "the disk is full";
        PollSaved();
        bool failed = _savedMark.Text.StartsWith("✗ Not saved") && _savedMark.TooltipText.Contains("the disk is full");
        _embedProblem = "";
        _embedAt = embedWas;
        PollSaved();
        Check("saved mark: on the scan's title line, ✓ Saved while everything is on disk, ✗ Modified with Save now while the scan's file waits to be written, ✗ Not saved with the reason when a write failed",
            saved && modified && failed);

        // ---- Tooltips, all on or all off.
        bool tipsWere = _tooltipsOn;
        int keptBack = _tooltipsKeptBack;
        SetTooltipsShown(false);
        PopupPanel tip = new() { ThemeTypeVariation = "TooltipPanel" };
        tip.AddChild(new Label { Text = "a tooltip" });
        AddChild(tip);
        bool caught = _tooltipsKeptBack == keptBack + 1;
        tip.QueueFree();
        SetTooltipsShown(true);
        PopupPanel shown = new() { ThemeTypeVariation = "TooltipPanel" };
        AddChild(shown);
        bool letBe = _tooltipsKeptBack == keptBack + 1;
        shown.QueueFree();
        SetTooltipsShown(tipsWere);
        await Frames(2);
        Check("tooltips: off, the engine's tooltip is kept from showing as it is made; on, it is let be; every control keeps its words either way",
            caught && letBe && _savedMark.TooltipText.Length > 0);

        // ---- The turning ball and the light, small until pointed at.
        bool shrinkWas = _ballsShrink, hereWas = _ballsShrinkHere;
        Vector2 full = _ballsRow.GetCombinedMinimumSize();
        _ballsShrink = _ballsShrinkHere = true;
        _ballsPointerOverride = new Vector2(-500f, -500f);
        for (int i = 0; i < 120 && _ballsScale > BallsSmall + 0.001f; i++) await Frames(1);
        await Frames(2);
        bool small = Mathf.Abs(_ballsScale - BallsSmall) < 0.01f && Mathf.Abs(_ballsHolder.Size.X - Mathf.Ceil(full.X * BallsSmall)) <= 2f && _ballsRow.GetGlobalRect().Size.X < full.X * 0.5f;
        _ballsPointerOverride = _ballsHolder.GetGlobalRect().GetCenter();
        for (int i = 0; i < 120 && _ballsScale < 0.999f; i++) await Frames(1);
        await Frames(2);
        bool large = _ballsScale > 0.999f && Mathf.Abs(_ballsRow.GetGlobalRect().Size.X - full.X) <= 2f;
        _ballsShrink = shrinkWas;
        _ballsShrinkHere = hereWas;
        _ballsPointerOverride = null;
        for (int i = 0; i < 60 && _ballsScale < 0.999f; i++) await Frames(1);
        Check($"balls: with the pointer elsewhere the turning ball and the light are drawn at {BallsSmall * 100:0} % of their size and take that room; pointed at, they grow to their full size",
            small && large);

        // ---- One list of colours.
        (string Name, string Hex)[] coloursWere = ColourList.List;
        ColourList.Set(new[] { ("Teal", "#11AA99"), ("", "#102030"), ("Twice", "#11aa99"), ("Bad", "nothing") });
        bool listed = ModelPanel.Palette.Length == 2 && BookmarksPanel.Palette.Length == 2 && ModelPanel.Palette[0] == ("Teal", "#11aa99") && ModelPanel.Palette[1].Name == "#102030";
        string kept = ColourList.Kept();
        ColourList.Set(ColourList.AtStart);
        ColourList.Read(kept);
        bool readBack = ColourList.List.Length == 2 && ColourList.List[0] == ("Teal", "#11aa99");
        ColourList.Read("");
        bool atStart = ColourList.List.SequenceEqual(ColourList.AtStart);
        ColourList.Set(coloursWere);
        Check("colours: features and bookmarks offer the one list, which keeps each colour once, drops what cannot be read, is kept as a line and read back, and is the starting nine when nothing is kept",
            listed && readBack && atStart && ColourList.AskOther != null);

        // ---- Menu options in the find box.
        FindTyped("tooltips");
        Found? option = _found.FirstOrDefault(f => f.Kind == FoundKind.Menu && f.Name == "Display › Tooltips");
        bool onBefore = _tooltipsOn;
        if (option != null) FoundChosen(_found.IndexOf(option));
        await Frames(3);
        bool toggled = _tooltipsOn != onBefore;
        SetTooltipsShown(onBefore);
        FindTyped("unconfirm units");
        bool measureLine = _found.Any(f => f.Kind == FoundKind.Menu && f.Name == "Model › Measure › Unconfirm the units");
        FindTyped("strong");
        bool displayLine = _found.Any(f => f.Kind == FoundKind.Menu && f.Name.StartsWith("Scan display › Relief") && f.Name.EndsWith("Strong"));
        FindTyped("");
        Check("find: menu options are found by name, each with its path (Display › Tooltips, Model › Measure › Unconfirm the units, Scan display › Relief › Strong), and choosing one does what its menu line does",
            option != null && toggled && measureLine && displayLine);

        // ---- A slice with two ends, kept between them or outside them.
        SectionPlane? sectionWas = _section;
        SetSection(null);
        SectionChosen(SectionAcross);
        for (int i = 0; i < 60 && (_section == null || _cutter == null); i++) await Frames(1);
        if (_section != null && _cutter != null)
        {
            await Frames(2);
            SetSlab(true);
            await Frames(2);
            bool twoEnds = _section is { IsSlab: true, KeepsOutside: false } && StateLineNow().Any(l => l.EndsWith(", two ends"));
            SetKeepOutside(true);
            await Frames(2);
            Vector4 use = _cutUseTold;
            bool outside = _section is { IsSlab: true, KeepsOutside: true } && Mathf.IsEqualApprox(use.X, 2f) && StateLineNow().Any(l => l.EndsWith(", two ends, outside kept"))
                && SectionPlane.FromWord(SectionWord()) is { KeepsOutside: true };
            SetKeepOutside(false);
            await Frames(2);
            use = _cutUseTold;
            bool between = _section is { KeepsOutside: false } && Mathf.IsEqualApprox(use.X, 1f);
            Check($"slice: Two ends gives it a second end; Keep outside the ends leaves the stretch between them undrawn (the shaders are told, the state line and the bookmark's word say so); Keep between the ends puts it back ({twoEnds} {outside} {between}; {string.Join(" | ", StateLineNow())}; {use})",
                twoEnds && outside && between);
        }
        else Check("slice: the scan on show can be cut", false);
        SetSection(sectionWas);
        await Frames(2);

        // ---- Keys of a person's own.
        Dictionary<string, string> keysWere = new(_keys);
        Relief reliefWas = _relief;
        bool tipsBefore = _tooltipsOn, fullWas = _fullScreen;
        _keys.Clear();
        (string Id, string Name, BaseButton Button) strong = PanelItems().FirstOrDefault(i => i.Id.StartsWith("panel:display/Relief/") && i.Id.EndsWith("/Strong"));
        bool listed2 = strong.Button != null && strong.Name == "Display › Relief › Strong" && PanelItems().Select(i => i.Id).Distinct().Count() == PanelItems().Count
            && PanelItems().All(i => i.Button.Name != "Shown");
        SetRelief(Relief.Soft);
        GiveKey("F7", strong.Id ?? "");
        bool taken7 = KeyOrClickSeen(new InputEventKey { Keycode = Key.F7, Pressed = true });
        await Frames(3);
        bool panelKey = taken7 && _relief == Relief.Strong && KeyOf(strong.Id ?? "") == "F7";
        SetRelief(reliefWas);
        string tipsLine = "bar:" + BarTooltips;
        GiveKey("Ctrl+K", tipsLine);
        bool takenK = KeyOrClickSeen(new InputEventKey { Keycode = Key.K, CtrlPressed = true, Pressed = true });
        await Frames(3);
        bool menuKey = takenK && _tooltipsOn != tipsBefore && KeyShownFor(tipsLine, "") == "Ctrl+K" && KeyItemOf(tipsLine) is { Name: "Display › Tooltips" };
        SetTooltipsShown(tipsBefore);
        // A key given to something else moves; an item has one key of the person's own.
        GiveKey("Ctrl+K", strong.Id ?? "");
        bool moved = KeyOf(tipsLine).Length == 0 && KeyOf(strong.Id ?? "") == "Ctrl+K" && !_keys.ContainsKey("F7");
        // A built-in key turned off is heard and does nothing; its menu line shows no key.
        _keys["F11"] = KeyOff;
        bool off = KeyOrClickSeen(new InputEventKey { Keycode = Key.F11, Pressed = true }) && _fullScreen == fullWas && KeyShownFor("bar:" + BarFullScreen, "F11") == "" ;
        _keys.Remove("F11");
        bool onAgain = KeyShownFor("bar:" + BarFullScreen, "F11") == null && !KeyOrClickSeen(new InputEventKey { Keycode = Key.F11, Pressed = true, Echo = true });
        // A key picked first is given to the next item chosen.
        _armedKey = "F8";
        bool armed = GiveArmedKeyTo(tipsLine) && _keys.GetValueOrDefault("F8") == tipsLine && _armedKey.Length == 0 && _lastNotice.Contains("F8") && !GiveArmedKeyTo(tipsLine);
        string keptKeys = KeysKept();
        _keys.Clear();
        ReadKeys(keptKeys);
        bool keptBack2 = _keys.GetValueOrDefault("F8") == tipsLine && _keys.GetValueOrDefault("Ctrl+K") == strong.Id && _keys.Count == 2;
        bool written = ChordOf(new InputEventKey { Keycode = Key.Escape, Pressed = true }).Length == 0 && ChordOf(new InputEventKey { Keycode = Key.Up, ShiftPressed = true, AltPressed = true, Pressed = true }) == "Alt+Shift+Up"
            && BuiltInChord("Ctrl+,") == "Ctrl+Comma" && BuiltInChord("Page Down") == "PageDown" && BuiltInChord("Del") == "Delete" && BuiltInChord("Ctrl+1–9").Length == 0;
        // The Keys page lists them, and the right-hand panels' Keys button puts the tags on.
        OpenPreferences(PreferencePart.Keys);
        await Frames(2);
        int rows = _prefsPage.FindChildren("KeyRow", "HBoxContainer", true, false).Count;
        bool page = _prefsNav.Any(b => b.Text == "Keys") && rows >= 2 + 3 && _prefsPage.FindChild("PickKey", true, false) is Button;
        _prefsWindow!.Hide();
        SetBindingItems(true);
        await Frames(2);
        bool tags = _keyBadges is { Visible: true } && _keyBanner is { Visible: true } && _keysButton!.Text == "Keys ✓" && BadgesNow().Any(b => b.Key == "Ctrl+K") && BadgesNow().Any(b => b.Key.Length == 0);
        bool escaped = KeyOrClickSeen(new InputEventKey { Keycode = Key.Escape, Pressed = true }) && !_bindingItems && !_keyBadges!.Visible;
        _keys.Clear();
        foreach ((string chord, string id) in keysWere) _keys[chord] = id;
        Check("keys: an item of the right-hand panels and a menu line each take a key of the person's own, and the key does what a click does; a key given again moves; a built-in key can be turned off and on; "
            + "a key picked first goes to the next item chosen; keys are kept as a line and read back; Preferences › Keys lists them; the panels' Keys button puts + or the key on every item, and Escape ends it",
            listed2 && panelKey && menuKey && moved && off && onAgain && armed && keptBack2 && written && page && tags && escaped);
        if (!(listed2 && panelKey && menuKey && moved && off && onAgain && armed && keptBack2 && written && page && tags && escaped))
            GD.Print($"keys, in parts: listed {listed2} panel {panelKey} menu {menuKey} moved {moved} off {off} on {onAgain} armed {armed} kept {keptBack2} written {written} page {page} ({rows} rows) tags {tags} escaped {escaped}; chords '{ChordOf(new InputEventKey { Keycode = Key.Up, ShiftPressed = true, AltPressed = true, Pressed = true })}' '{OS.GetKeycodeString(Key.Pagedown)}' '{OS.GetKeycodeString(Key.Comma)}' '{OS.GetKeycodeString(Key.Delete)}' '{BuiltInChord("Ctrl+,")}' '{BuiltInChord("Page Down")}' '{BuiltInChord("Del")}' '{BuiltInChord("Ctrl+1–9")}'; strong '{strong.Id}' '{strong.Name}'; items: {string.Join(", ", PanelItems().Where(i => i.Id.Contains("elief")).Select(i => i.Id))}");

        // ---- 2026-12-11: the left button adds, the right button takes back; Ctrl and the wheel size the brush.
        HashSet<string> featuresWere = _modelPanel.AllAnnotations().Select(f => f.Id).ToHashSet();
        float reach = _subjectRadius / ModelToWorld;
        Vector3 spotA = new(reach * 0.2f, 0f, 0f), spotB = new(0f, reach * 0.2f, 0f), facing = Vector3.Up;
        _modelPanel.StartPicking(AnnotationKind.Distance);
        _modelPanel.Picked(spotA, facing);
        _modelPanel.Picked(spotB, facing);
        bool two = _modelPanel.SpotsPicked == 2;
        bool backOne = TakeBackOnRightClick() && _modelPanel.SpotsPicked == 1, backTwo = TakeBackOnRightClick() && _modelPanel.SpotsPicked == 0;
        bool nothingLeft = !TakeBackOnRightClick() && _modelPanel.IsPicking;
        _modelPanel.CancelPicking();
        _modelPanel.StartPicking(AnnotationKind.Line);
        _modelPanel.Picked(spotA, facing);
        bool lineBack = _modelPanel.SpotsPicked == 1 && TakeBackOnRightClick() && _modelPanel.SpotsPicked == 0 && _modelPanel.IsPicking;
        _modelPanel.CancelPicking();
        bool idle = !TakeBackOnRightClick();
        Check("adding: a right-click takes back the last point of a measurement being picked, then the one before, and the first click of a line; with nothing to take back, and with nothing being added, it is a right-click like any other",
            two && backOne && backTwo && nothingLeft && lineBack && idle);

        _modelPanel.StartPicking(AnnotationKind.Brush);
        await Frames(3);
        bool brushInHand = _modelPanel.IsPainting && _input.PaintMode && _input.HasBrush;
        double sizeWas = _modelPanel.BrushRadius;
        OnBrushSize(Bones.View.ViewInput.BrushStep);
        bool larger = _modelPanel.BrushRadius > sizeWas * 1.1;
        OnBrushSize(1f / Bones.View.ViewInput.BrushStep);
        bool smaller = Mathf.Abs((float)(_modelPanel.BrushRadius - sizeWas)) < sizeWas * 0.01;
        int unpaints = 0, paints = 0, strokes = 0, rightTaps = 0;
        System.Action<Vector2, bool> onPaint = (_, erase) => { if (erase) unpaints++; else paints++; };
        System.Action onEnd = () => strokes++;
        System.Action<Vector2> onRightTap = _ => rightTaps++;
        _input.Paint += onPaint;
        _input.PaintEnd += onEnd;
        _input.RightTap += onRightTap;
        Vector2 onView = _viewArea.GetGlobalRect().GetCenter();
        _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = onView, ButtonMask = MouseButtonMask.Right });
        _input._UnhandledInput(new InputEventMouseMotion { Position = onView + new Vector2(6f, 0f), Relative = new Vector2(6f, 0f), ButtonMask = MouseButtonMask.Right });
        _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = onView + new Vector2(6f, 0f) });
        bool rightUnpaints = unpaints == 2 && paints == 0 && strokes == 1 && rightTaps == 0;
        _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = onView, ButtonMask = MouseButtonMask.Left });
        _input._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = onView });
        bool leftPaints = paints == 1 && strokes == 2;
        _input.Paint -= onPaint;
        _input.PaintEnd -= onEnd;
        _input.RightTap -= onRightTap;
        _modelPanel.StopPainting();
        await Frames(2);
        bool brushDown = !_input.HasBrush;
        foreach (string made in _modelPanel.AllAnnotations().Select(f => f.Id).Where(id => !featuresWere.Contains(id)).ToList())
        {
            _modelPanel.Select(made);
            _modelPanel.DeleteSelected();
        }
        Check($"brush: with a brush in hand a drag with the right button unpaints (as Shift does) and opens no menu, the left button paints as before, and Ctrl with the wheel makes the brush larger and smaller; with the brush put down the right button is its old self ({brushInHand} {larger} {smaller} {rightUnpaints}: {unpaints} {paints} {strokes} {rightTaps}; {leftPaints} {brushDown})",
            brushInHand && larger && smaller && rightUnpaints && leftPaints && brushDown);
    }
}
