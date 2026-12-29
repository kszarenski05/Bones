// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the Preferences window (VP-5): opened from the bar and
/// with Ctrl+, at the section last shown; its look as P1-prefs draws it (the
/// heading, the six sections, Put them back and Done) with a tooltip on every
/// control of every section; each section's choices taking effect at once and
/// staying in step with the same choices elsewhere; the lines still to come
/// greyed, saying so; the maps and surfaces kept, measured and cleared once
/// asked; the view panels' limit (− and +, typed, kept within 1 to 12,
/// panels open never closed), how a new panel turns, Between runs; Put them
/// back for one section only; the choices kept with the layout through its
/// file; the limit word's Preferences… opening it at Window; and the limit
/// lowered for a slow window, and said. Run from the view panels' part, with
/// a scan on show; leaves every choice as it found it and no panel open.
/// </summary>
public partial class Main
{
    private async Task PreferencesSelfTest(System.Action<string, bool> Check)
    {
        CloseEveryViewPanel();
        await Frames(2);
        if (_subject == null || _specimenOnShow == null)
        {
            Check("preferences: a scan is on show", false);
            return;
        }
        // Everything Preferences can change, to put back after.
        (bool openAsLeft, bool openLast, LengthUnit unit, bool warnings, bool hintsFolded, double share, int threads, bool prepare, bool loupe, int limit, bool linked, bool between)
            was = (_openAsLeft, _openLastAtStart, Measure.Unit, _scaleWarnings, _helpFold.Folded, LongWork.Share, LongWork.Threads, _prepareMaps, _loupeOn, _viewPanelLimit, _newPanelsLinked, _panelsBetweenRuns);
        string? mapsBefore = _mapStoreOverride;
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-preferences-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            await PreferencesSelfTestBody(Check, folder);
        }
        finally
        {
            _prefsWindow?.Hide();
            _prefsClearDialog?.Hide();
            _openAsLeft = was.openAsLeft;
            _openLastAtStart = was.openLast;
            if (Measure.Unit != was.unit) SetUnits(was.unit);
            SetScaleWarnings(was.warnings);
            SetHintsShown(!was.hintsFolded);
            LongWork.UseShare(was.share);
            if (LongWork.Threads != was.threads) LongWork.UseThreads(was.threads);
            _prepareMaps = was.prepare;
            if (_loupeOn != was.loupe) SetLoupe(was.loupe);
            _viewPanelLimit = was.limit;
            _newPanelsLinked = was.linked;
            _panelsBetweenRuns = was.between;
            _mapStoreOverride = mapsBefore;
            _panelFrames.Clear();
            _panelsQuietUntil = 0;
            _panelLimitNote.Visible = false;
            CloseEveryViewPanel();
            UpdateStatus();
            try { Directory.Delete(folder, recursive: true); } catch (System.Exception) { }
        }
    }

    private async Task PreferencesSelfTestBody(System.Action<string, bool> Check, string folder)
    {
        // A section's control by its name, as the page shows it now.
        T? Find<T>(string name) where T : Node => _prefsPage.FindChild(name, true, false) as T;
        // One of several: a row of choices (P1-prefs' lines) or round buttons (M8's).
        void Choose(string name, int choice)
        {
            switch (_prefsPage.FindChild(name, true, false))
            {
                case ChoiceRow choices when !choices.ButtonAt(choice).Disabled:
                    choices.ButtonAt(choice).EmitSignal(BaseButton.SignalName.Pressed);
                    break;
                case Node radios when radios is not ChoiceRow && radios.FindChild("Choice" + choice, false, false) is CheckBox { Disabled: false } radio:
                    radio.ButtonPressed = true;
                    break;
            }
        }
        int OnOf(string name) => _prefsPage.FindChild(name, true, false) switch
        {
            ChoiceRow choices => choices.On,
            Node radios => radios.GetChildren().OfType<CheckBox>().ToList().FindIndex(r => r.ButtonPressed),
            _ => -2,
        };
        void Tick(string name, bool on)
        {
            if (Find<CheckBox>(name) is { Disabled: false } box && box.ButtonPressed != on) box.ButtonPressed = on;
        }
        void Press(string name)
        {
            if (Find<Button>(name) is { Disabled: false } button) button.EmitSignal(BaseButton.SignalName.Pressed);
        }

        // ---- Opened from the bar (Display › Preferences…, Ctrl+,), at the section last shown.
        _prefsPart = PreferencePart.OpeningScans;
        _bar.FillAll();
        BarLine line = _bar.LinesOf(MenuDisplay).Single(l => l.Id == BarPreferences);
        _UnhandledKeyInput(new InputEventKey { Keycode = Key.Comma, Pressed = true, CtrlPressed = true });
        await Frames(3);
        bool byKey = _prefsWindow is { Visible: true } && _prefsPart == PreferencePart.OpeningScans;
        _prefsWindow?.Hide();
        BarChosen(BarPreferences);
        await Frames(3);
        if (_prefsWindow == null)
        {
            Check("preferences: the window opens", false);
            return;
        }
        List<string> navWords = _prefsNav.Select(b => b.Text).ToList();
        Label? title = _prefsWindow.FindChild("Title", true, false) as Label, forThis = _prefsWindow.FindChild("ForThisComputer", true, false) as Label;
        Check("preferences: Display › Preferences… (Ctrl+,) opens it, no longer greyed: its heading 'Preferences, for this computer' and ×, the six sections of M8, then Colours and Keys, in order, with the one shown lit, Put them back and Done (P1-prefs)",
            line is { Disabled: false, Key: "Ctrl+," } && !line.Tip.StartsWith(NotReady) && byKey && _prefsWindow.Visible && _prefsWindow.Borderless
            && title?.Text == "Preferences" && forThis?.Text == "for this computer" && _prefsClose.Text == "×"
            && navWords.SequenceEqual(new[] { "Opening scans", "Units", "Tooltips and help", "Performance", "Placing points", "Window", "Colours", "Keys" })
            && _prefsBack.Text == "Put them back" && _prefsDone.Text == "Done" && _prefsPage.GetChildCount() > 2);
        await Snapshot("preferences-1-opening-scans");

        // Every control of every section has its tooltip.
        List<string> bare = new();
        int controls = 0;
        foreach (PreferencePart part in System.Enum.GetValues<PreferencePart>())
        {
            ShowPreferencePart(part);
            await Frames(1);
            List<Control> acted = EveryNodeUnder(_prefsWindow).OfType<Control>().Where(ActedOn).ToList();
            controls += acted.Count;
            bare.AddRange(acted.Where(c => string.IsNullOrWhiteSpace(c.TooltipText)).Select(c => $"{part}: {Named(c)}"));
        }
        foreach (string missing in bare) GD.Print("  no tooltip: " + missing);
        Check($"preferences: every one of the {controls} controls on its six pages has a tooltip", bare.Count == 0 && controls > 40);

        // ---- Opening scans: a scan opens as last seen or at its starting view (the same choice as the model's menu › View), and the start.
        ShowPreferencePart(PreferencePart.OpeningScans);
        await Frames(1);
        _openAsLeft = true;
        RefreshPreferences();
        Choose("ScanOpens", 1);
        _bar.FillAll();
        bool startingView = !_openAsLeft && _bar.LinesOf(MenuView).Single(l => l.Id == BarOpenAsLeft) is { On: false };
        BarChosen(BarOpenAsLeft);
        RefreshPreferences();
        bool followsMenu = _openAsLeft && OnOf("ScanOpens") == 0;
        Tick("OpenLastAtStart", false);
        bool startOff = !_openLastAtStart;
        Tick("OpenLastAtStart", true);
        Check("preferences, opening scans: At its starting view and As you last saw it set how a scan opens, the model's menu › View › Open each scan as I left it ticked alike either way; Open the scan you looked at last switches the start",
            startingView && followsMenu && startOff && _openLastAtStart);

        // ---- Units: millimetres or inches (the right edge's choice follows), and the scale warning.
        ShowPreferencePart(PreferencePart.Units);
        await Frames(1);
        Choose("Units", 1);
        bool inches = Measure.Unit == LengthUnit.Inches && _unitsChoice.On == 1;
        SetUnits(LengthUnit.Millimetres);
        RefreshPreferences();
        bool followsEdge = OnOf("Units") == 0;
        Tick("ScaleWarnings", true);
        bool warnOn = _scaleWarnings;
        Tick("ScaleWarnings", false);
        Check("preferences, units: Inches and Millimetres set the unit everywhere (the right edge's choice with them, and the page with the right edge's); the scale warning switches",
            inches && followsEdge && Measure.Unit == LengthUnit.Millimetres && warnOn && !_scaleWarnings);

        // ---- Tooltips and help: the hints under the view work; the lines still to come are greyed, saying so.
        ShowPreferencePart(PreferencePart.TooltipsAndHelp);
        await Frames(1);
        _helpFold.Folded = false;
        RefreshPreferences();
        Tick("ShowHints", false);
        _bar.FillAll();
        bool hintsOff = _helpFold.Folded && _bar.LinesOf(MenuDisplay).Single(l => l.Id == BarHints) is { On: false };
        Tick("ShowHints", true);
        Tick("ShowTooltips", false);
        _bar.FillAll();
        bool tipsOff = !_tooltipsOn && _bar.LinesOf(MenuDisplay).Single(l => l.Id == BarTooltips) is { On: false } && _bar.LinesOf(MenuHelp).Single(l => l.Id == BarTooltips) is { On: false, Disabled: false };
        BarChosen(BarTooltips);
        bool tipsBack = _tooltipsOn && Find<CheckBox>("ShowTooltips") is { Disabled: false };
        Check("preferences, tooltips and help: Show tooltips turns every tooltip off and on (Display › Tooltips and Help › Tooltips alike)", tipsOff && tipsBack);
        bool hintAsStarted = _helpHintOn && Find<CheckBox>("FOneForMore") is { Disabled: false, ButtonPressed: true };
        Tick("FOneForMore", false);
        bool hintOff = !_helpHintOn;
        PutPreferencesBack(PreferencePart.TooltipsAndHelp);
        bool hintBack = _helpHintOn && Find<CheckBox>("FOneForMore") is { ButtonPressed: true };
        Check($"preferences, tooltips and help: End tooltips with \"F1 for more\" is ticked as Bones starts, is unticked and put back, and the section leads to the tutorial (ticked {hintAsStarted}, off {hintOff}, back {hintBack})",
            hintAsStarted && hintOff && hintBack && Find<Button>("OpenTutorial") is { Disabled: false } && Find<Button>("ForgetTutorial") is { Disabled: false });
        bool later = Find<OptionButton>("TooltipWait") is { Disabled: true, Selected: 1 } wait && wait.TooltipText.StartsWith(NotReady);
        Check("preferences, tooltips and help: Show hints on the view folds and unfolds the hints under the view (Display › Hints on the view alike); how long tooltips wait is greyed, saying why",
            hintsOff && !_helpFold.Folded && later);
        await Snapshot("preferences-2-tooltips");

        // ---- Performance: the share of the processor, preparing colour maps, and the maps and surfaces kept.
        _mapStoreOverride = folder;
        File.WriteAllBytes(Path.Combine(folder, MapStore.FileName("x", "thickness", 10, 16)), new byte[300 * 1024]);
        File.WriteAllBytes(Path.Combine(folder, SurfaceStore.FileName("x", 10, 16)), new byte[200 * 1024]);
        ShowPreferencePart(PreferencePart.Performance);
        await Frames(1);
        if (Find<HSlider>("ShareSlider") is { } slider) slider.Value = 50;
        bool half = System.Math.Abs(LongWork.Share - 0.5) < 1e-6 && LongWork.Threads == LongWork.ThreadsFor(0.5, System.Environment.ProcessorCount)
            && Find<Label>("SharePercent")?.Text == "50 %" && Find<Label>("OfTheProcessor")?.Text == "of the processor"
            && Find<HSlider>("ShareSlider")?.TooltipText.Contains($"Now {LongWork.Threads} of its {System.Environment.ProcessorCount} processors") == true;
        _prepareMaps = true;
        RefreshPreferences();
        Choose("PrepareMaps", 1);
        bool never = !_prepareMaps;
        Choose("PrepareMaps", 0);
        bool forScan = _prepareMaps;
        // Not in the self-test (as everywhere in it): preparing would write into the test's folder while it waits.
        _prepareMaps = false;
        bool wholeLater = Find<Node>("PrepareMaps")?.FindChild("Choice2", false, false) is CheckBox { Disabled: true } whole && whole.TooltipText.StartsWith(NotReady)
            && OnOf("PrepareMaps") == 0;
        Check($"preferences, performance: long work's share set by its slider ({LongWork.Threads} of {System.Environment.ProcessorCount} processors at 50 %); colour maps prepared for the scan on show or never; the whole collection greyed, saying why",
            half && never && forScan && wholeLater);
        string sizeBefore = Find<Label>("KeptSize")?.Text ?? "";
        Press("ClearKept");
        await Frames(2);
        bool asked = _prefsClearDialog is { Visible: true } && _prefsClearDialog.DialogText.Contains("500 KB") && File.Exists(Path.Combine(folder, MapStore.FileName("x", "thickness", 10, 16)));
        _prefsClearDialog?.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _prefsClearDialog?.Hide();
        await Frames(2);
        Check($"preferences, performance: the maps and surfaces kept are measured ('{sizeBefore}'); Clear them… asks first, then clears them, the page saying none are left",
            sizeBefore == "Maps and surfaces kept on this computer: 500 KB" && asked && !Directory.EnumerateFiles(folder).Any() && Find<Label>("KeptSize")?.Text == "Maps and surfaces kept on this computer: nothing"
            && Find<Button>("ClearKept") is { Disabled: true });
        await Snapshot("preferences-3-performance");

        // ---- Placing points: the magnifier, the same switch as M and the Mark and Measure menus.
        ShowPreferencePart(PreferencePart.PlacingPoints);
        await Frames(1);
        SetLoupe(true);
        RefreshPreferences();
        Tick("Magnifier", false);
        bool magnifierOff = !_loupeOn;
        SetLoupe(true);
        RefreshPreferences();
        Check("preferences, placing points: the magnifier while placing points switches, and the page follows M and the menus",
            magnifierOff && _loupeOn && Find<CheckBox>("Magnifier") is { ButtonPressed: true });

        // ---- Window: the view panels (P1-prefs).
        ShowPreferencePart(PreferencePart.Window);
        await Frames(1);
        _viewPanelLimit = ViewPanelLimitAtStart;
        RefreshPreferences();
        LineEdit? count = Find<LineEdit>("Count");
        bool heading = _prefsPage.FindChild("Heading", true, false) is HBoxContainer row && row.GetChildren().OfType<Label>().Select(l => l.Text).SequenceEqual(new[] { "View panels", "NEW" });
        Press("More");
        bool five = _viewPanelLimit == 5 && count?.Text == "5";
        Press("Fewer");
        Press("Fewer");
        bool three = _viewPanelLimit == 3;
        if (count != null)
        {
            count.Text = "15";
            count.EmitSignal(LineEdit.SignalName.TextSubmitted, count.Text);
        }
        bool most = _viewPanelLimit == ViewPanelLimitMost && Find<Button>("More") is { Disabled: true };
        if (count != null)
        {
            count.Text = "0";
            count.EmitSignal(LineEdit.SignalName.TextSubmitted, count.Text);
        }
        bool fewest = _viewPanelLimit == 1 && Find<Button>("Fewer") is { Disabled: true } && count?.Text == "1";
        Check("preferences, window: View panels (NEW) as P1-prefs: − and + change the most open at once, a number typed is kept within 1 to 12, − and + greyed at the ends",
            heading && five && three && most && fewest);
        SetPanelLimit(ViewPanelLimitAtStart);
        RefreshPreferences();
        await Snapshot("preferences-4-window");

        // Panels already open stay open below the limit; a new one is refused.
        SetPanelLimit(ViewPanelLimitAtStart);
        NewPanelThisView();
        NewPanelThisView();
        await Frames(2);
        SetPanelLimit(1);
        bool kept = _viewPanels.Count == 2;
        bool refused = NewPanelThisView() == null && _panelLimitNote.Visible;
        _panelLimitNote.Visible = false;
        CloseEveryViewPanel();
        SetPanelLimit(ViewPanelLimitAtStart);
        Choose("NewPanel", 1);
        ViewPanel? linkedPanel = NewPanelThisView();
        bool startsLinked = _newPanelsLinked && linkedPanel is { Linked: true };
        Choose("NewPanel", 0);
        ViewPanel? ownPanel = NewPanelThisView();
        bool startsOwn = !_newPanelsLinked && ownPanel is { Linked: false };
        Choose("BetweenRuns", 1);
        bool without = !_panelsBetweenRuns && LayoutNow().GetValue("panels", "kept", "x").AsString() == "";
        Choose("BetweenRuns", 0);
        bool keeps = _panelsBetweenRuns && LayoutNow().GetValue("panels", "kept", "").AsString().Length > 0;
        Check("preferences, window: below the limit the panels open stay open and a new one is refused with the limit's word; a new panel turns with the main view or on its own as chosen; Between runs › Start without keeps none, Keep them keeps them",
            kept && refused && startsLinked && startsOwn && without && keeps);
        CloseEveryViewPanel();

        // ---- Put them back: the section on show only.
        _viewPanelLimit = 7;
        _newPanelsLinked = true;
        _panelsBetweenRuns = false;
        SetLoupe(false);
        ShowPreferencePart(PreferencePart.Window);
        _prefsBack.EmitSignal(BaseButton.SignalName.Pressed);
        bool windowBack = _viewPanelLimit == ViewPanelLimitAtStart && !_newPanelsLinked && _panelsBetweenRuns && !_loupeOn && _prefsBack.TooltipText.Contains("Window");
        SetLoupe(true);
        Check("preferences: Put them back puts the slice on show back as Bones starts (Window: 4, on its own, kept), and only it (the magnifier, on another page, stays off)", windowBack);

        // ---- Kept with the layout, through its file.
        (int limit, bool linked, bool openLast, bool warnings, double share, bool prepare) chosen = (7, true, false, true, 0.5, false);
        _viewPanelLimit = chosen.limit;
        _newPanelsLinked = chosen.linked;
        _openLastAtStart = chosen.openLast;
        _scaleWarnings = chosen.warnings;
        SetLongWorkShare(chosen.share);
        _prepareMaps = chosen.prepare;
        string layoutFile = Path.Combine(folder, "layout.cfg");
        LayoutNow().Save(layoutFile);
        _viewPanelLimit = 3;
        _newPanelsLinked = false;
        _openLastAtStart = true;
        _scaleWarnings = false;
        SetLongWorkShare(0.9);
        _prepareMaps = true;
        ConfigFile readBack = new();
        bool read = readBack.Load(layoutFile) == Error.Ok;
        ReadPreferences(readBack);
        Check("preferences: their choices are kept with the window's layout and read back from its file at start: the limit, how a new panel turns, the start, the scale warning, the share and preparing maps",
            read && _viewPanelLimit == 7 && _newPanelsLinked && !_openLastAtStart && _scaleWarnings && System.Math.Abs(LongWork.Share - 0.5) < 1e-6 && !_prepareMaps);
        _scaleWarnings = false;
        _viewPanelLimit = ViewPanelLimitAtStart;
        _newPanelsLinked = false;
        _openLastAtStart = true;
        SetLongWorkShare(LongWork.DefaultShare);

        // ---- Done, ×, Escape close it; the limit's word opens it at Window.
        _prefsDone.EmitSignal(BaseButton.SignalName.Pressed);
        bool done = !_prefsWindow.Visible;
        OpenPreferences(PreferencePart.Units);
        _prefsClose.EmitSignal(BaseButton.SignalName.Pressed);
        bool closed = !_prefsWindow.Visible;
        OpenPreferences();
        bool atUnits = _prefsWindow.Visible && _prefsPart == PreferencePart.Units;
        _prefsWindow.EmitSignal(Window.SignalName.WindowInput, new InputEventKey { Keycode = Key.Escape, Pressed = true });
        closed = closed && atUnits && !_prefsWindow.Visible;
        ShowPanelLimit("");
        bool buttonReady = !_panelLimitPreferences.Disabled && !_panelLimitPreferences.TooltipText.StartsWith(NotReady);
        _panelLimitPreferences.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool atWindow = _prefsWindow.Visible && _prefsPart == PreferencePart.Window && !_panelLimitNote.Visible;
        _prefsWindow.Hide();
        Check("preferences: Done, × and Escape close it, and it opens again at the slice last shown; the limit's word's Preferences… is ready and opens it at Window, the word put away", done && closed && buttonReady && atWindow);

        // ---- The limit lowered when the window falls below 30 frames a second while panels draw (P1-prefs).
        // Timed with made-up frames (the self-test's own frames never lower it: that is the app's, as its layout is kept).
        _panelFrames.Clear();
        _panelsQuietUntil = 0;
        ulong at = 1_000_000;
        bool Frame(double seconds, bool counts = true)
        {
            at += (ulong)System.Math.Round(seconds * 1000);
            return NotePanelFrame(at, seconds, counts);
        }
        bool fastNever = Enumerable.Range(0, 300).Select(_ => Frame(1.0 / 40)).All(lowered => !lowered);
        _panelFrames.Clear();
        bool hitchesNever = Enumerable.Range(0, 30).Select(_ => Frame(0.4)).All(lowered => !lowered);
        bool idleNever = Enumerable.Range(0, 200).Select(_ => Frame(1.0 / 20, counts: false)).All(lowered => !lowered);
        _panelFrames.Clear();
        int slowAt = Enumerable.Range(0, 200).Select(_ => Frame(1.0 / 20)).ToList().FindIndex(lowered => lowered);
        bool quietAfter = Enumerable.Range(0, 200).Select(_ => Frame(1.0 / 20)).All(lowered => !lowered);
        Check($"preferences, the limit when slow: only frames in which panels drew are timed; at 40 a second, in hitches over a quarter of a second, or with no panel drawing, nothing; at 20 a second for three seconds the limit is to be lowered (frame {slowAt + 1}), and not again for a while",
            fastNever && hitchesNever && idleNever && slowAt >= 55 && slowAt <= 65 && quietAfter);
        _viewPanelLimit = ViewPanelLimitAtStart;
        NewPanelThisView();
        NewPanelThisView();
        NewPanelThisView();
        await Frames(2);
        LowerPanelLimit();
        await Frames(1);
        bool lowered = _viewPanelLimit == 2 && _viewPanels.Count == 3 && _panelLimitNote.Visible && _panelLimitWords.Text.StartsWith("The window fell below 30 frames a second with 3 view panels open, so the most open at once is now 2.")
            && LayoutNow().GetValue("panels", "limit", 0).AsInt32() == 2 && _statusLabel.Text.Contains("3 view panels · more than the 2 allowed now");
        await Snapshot("preferences-5-limit-lowered");
        bool refusedNow = NewPanelThisView() == null && _panelLimitWords.Text.StartsWith("3 view panels are open, more than the 2 Preferences allows now. Close one, or change the limit");
        Check("preferences, the limit when slow: lowered to one fewer than are open, none closed, said with the limit's word and kept with the layout; the line under the scan's name says more are open than allowed now; a new panel refused, saying so", lowered && refusedNow);
        _panelLimitNote.Visible = false;
        CloseEveryViewPanel();
        await Frames(2);
    }
}
