// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Data;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the study mode's Stage 8, exam papers (S5): the papers on
/// the Study panel and a paper's menu; a paper saved to a file and brought in
/// from one; a paper's first page; its stations, the pin and the thread, the
/// clock and the bell; its answer sheet, saved, narrowed and widened, sat
/// again. It runs at the end of the session's self-test, in its folder and
/// on its day and clock; papers are made for it there and nowhere else.
/// </summary>
public partial class Main
{
    /// <summary>Wait until the station's scan is on show.</summary>
    private async Task PaperStationReady()
    {
        for (int i = 0; i < 2400 && _sessionWaitsForScan; i++) await Frames(1);
        await Frames(2);
    }

    /// <summary>Wait until the first page's stations are made.</summary>
    private async Task PaperMadeReady()
    {
        for (int i = 0; i < 2400 && _paperMaking != null; i++) await Frames(1);
        await Frames(1);
    }

    private async Task PaperSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null || _studyPanel == null || _paperFirstPage == null || _paperPage == null || _paperSheetPage == null)
        {
            Check("papers: a collection is open and the paper's pages are built", false);
            return;
        }
        string files = Path.Combine(StudyFolder(), "paper-files");
        Directory.CreateDirectory(files);
        bool logWas = _studyFile.Settings.StudyLog;
        try
        {
            await PaperSelfTestBody(Check, files);
        }
        finally
        {
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            if (_paperFirstOn)
            {
                LeavePaperFirst();
                ApplyLeftPage();
            }
            _paperMenu?.Hide();
            _fromFileDialog?.Hide();
            _paperNameDialog?.Hide();
            _paperRemoveDialog?.Hide();
            _paperFileSaveDialog?.Hide();
            _paperSheetSavedOverride = null;
            if (_planOpen) ClosePlan();
            _makeKept = null;
            _sessionFileSaveDialog?.Hide();
            if (_bar.IsOpen) _bar.Close();
            _studyFile.Settings.StudyLog = logWas;
            await Frames(2);
        }
    }

    private async Task PaperSelfTestBody(System.Action<string, bool> Check, string files)
    {
        ContentPack pack = _pack!;
        StudyPanel panel = _studyPanel!;
        bool rightFolded = _rightDock.Collapsed;
        string lastBefore = _studyFile.Last?.ToText() ?? "";

        // ---- Papers made for the test: on a scan with two marks to ask, and a second scan's bone.
        List<StudyScan> scans = ReadStudyScans(StudyScanSources());
        StudyScan? first = scans.FirstOrDefault(s => s.Features.Where(StudyBuilder.CanAsk).Select(f => f.Name.Trim()).Distinct().Count() >= 2);
        StudyScan? second = scans.FirstOrDefault(s => s != first);
        if (first == null || second == null)
        {
            Check("papers: the collection has a scan with two marks to ask, and another scan", false);
            return;
        }
        List<string> marks = first.Features.Where(StudyBuilder.CanAsk).Select(f => f.Name.Trim()).Distinct().ToList();
        StudyPaper week = new()
        {
            Name = "Week 6 practical (test)", Note = "Name each pinned structure. One station has a second part.", Draw = StationDraw.Fixed, Spelling = Spelling.Exact,
            Stations = new List<PaperStation>
            {
                new() { Scan = first.Specimen.Id, Mark = marks[0], Asks = StationAsks.NameIt, Pin = PinLook.Pin },
                new()
                {
                    Scan = first.Specimen.Id, Mark = marks[1], Asks = StationAsks.TwoParts, Pin = PinLook.Thread,
                    Second = new SecondPart { Question = "Which way does it face?", Answers = new List<string> { "forwards", "anteriorly" } },
                },
                new() { Scan = second.Specimen.Id, Asks = StationAsks.NameTheBone },
            },
        };
        StudyPaper lacking = new()
        {
            Name = "Spotter (test)", Draw = StationDraw.Fixed,
            Stations = new List<PaperStation>
            {
                new() { Scan = first.Specimen.Id, Mark = marks[0], Asks = StationAsks.NameIt },
                new() { Scan = "no_such_scan_here", Mark = "Head", Asks = StationAsks.NameIt },
            },
        };
        StudyPaper afresh = new() { Name = "Practice practical (test)", Draw = StationDraw.Afresh, Count = 4, Counted = false };
        int papersBefore = _studyFile.Papers.Count;
        week = _studyFile.AddPaper(week);
        lacking = _studyFile.AddPaper(lacking);
        afresh = _studyFile.AddPaper(afresh);
        SaveStudyFile();
        _leftPage = LeftStudy;
        _leftDock.Collapsed = false;
        ApplyLeftPage();
        RefreshStudy();
        await Frames(2);

        // ---- The Study panel's papers (S5-papers).
        int at = papersBefore;
        string Row(int index) => panel.PaperCount > index ? panel.PaperAt(index).GetNode<Label>("Lines/Name").Text + " / " + panel.PaperAt(index).GetNode<Label>("Lines/Line").Text : "";
        bool listed = panel.PaperCount == papersBefore + 3 && Row(at).StartsWith(week.Name + " / 3 stations · fixed") && Row(at + 1).Contains("1 of its 2 stations")
            && Row(at + 2).Contains("drawn afresh each time") && panel.PaperAt(at).TooltipText.Length > 0;
        bool make = panel.MakePaperButton is { Disabled: false } m && m.TooltipText.StartsWith("Make an exam paper") && panel.OpenFileButton is { Disabled: false } o && o.TooltipText.Length > 0;
        await Snapshot("study-35-papers");
        Check($"papers: the Study panel lists the papers under their own heading, each with its line (\"{Row(at + 1)}\"); "
            + $"Make a paper… and Open a file… are there (listed {listed}, make {make})", listed && make);

        // ---- A paper's ⋯ (S5-papers): its lines, then Duplicate, Move, Rename…, Remove….
        panel.PaperMoreAt(at).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        PopupMenu menu = _paperMenu!;
        List<string> lines = Enumerable.Range(0, menu.ItemCount).Where(i => !menu.IsItemSeparator(i)).Select(i => menu.GetItemText(i)).ToList();
        bool menuLines = menu.Visible && lines.SequenceEqual(new[] { "Sit it", "Change it…", "Save to a file…", "Duplicate", "Rename…", "Move up", "Move down", "Remove…" })
            && Enumerable.Range(0, menu.ItemCount).Where(i => !menu.IsItemSeparator(i)).All(i => menu.GetItemTooltip(i).Length > 0)
            && !menu.IsItemDisabled(menu.GetItemIndex(PaperChange));
        menu.Hide();
        DoPaperMenu(week.Id, PaperDuplicate);
        StudyPaper? copy = _studyFile.Papers.LastOrDefault();
        bool duplicated = _studyFile.Papers.Count == papersBefore + 4 && copy != null && copy.Name != week.Name && copy.Stations.Count == 3;
        DoPaperMenu(copy!.Id, PaperUp);
        bool moved = _studyFile.Papers[^2].Id == copy.Id;
        AskPaperName(copy.Id);
        _paperNameBox.Text = "Renamed (test)";
        _paperNameDialog!.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _paperNameDialog.Hide();
        bool renamed = _studyFile.FindPaper(copy.Id)?.Name == "Renamed (test)";
        AskToRemovePaper(copy.Id);
        bool asked = _paperRemoveDialog is { Visible: true } && _paperRemoveDialog.DialogText.Contains("Renamed (test)");
        _paperRemoveDialog!.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _paperRemoveDialog.Hide();
        bool removed = _studyFile.FindPaper(copy.Id) == null && _studyFile.Papers.Count == papersBefore + 3;
        StudySessionsFile kept = StudySessionsFile.Load(StudySessionsPath(), out _);
        bool keptToo = kept.Papers.Count == papersBefore + 3 && kept.Papers.Any(p => p.Name == week.Name);
        Check($"papers: a paper's ⋯ has its lines with tooltips, Change it… among them; Duplicate, Move up, Rename… and Remove… (asked first) change your papers and are kept "
            + $"(menu {menuLines} [{string.Join(", ", lines)}], duplicated {duplicated}, moved {moved}, renamed {renamed}, asked {asked}, removed {removed}, kept {keptToo})",
            menuLines && duplicated && moved && renamed && asked && removed && keptToo);

        // ---- Save to a file…, then Open a file… (S5-files).
        string paperFile = Path.Combine(files, "week-6.json");
        AskWhereToSavePaperFile(week);
        _paperFileSaveDialog?.Hide();
        bool saved = SavePaperFileTo(paperFile) && File.Exists(paperFile);
        string written = saved ? File.ReadAllText(paperFile) : "";
        bool clean = written.Contains("\"of\": \"bones-study\"") && written.Contains(week.Name) && !written.Contains("Jo Smith") && !written.Contains("sheetName", System.StringComparison.OrdinalIgnoreCase);
        bool shown = ReadStudyFileFrom(paperFile) && _fromFileDialog is { Visible: true } && _fromFileDialog.Title.StartsWith("A paper from a file")
            && _fromFileDialog.OkButtonText == "Add it to my papers" && _fromFileName.Text == week.Name && !_fromFileWarning.Visible && _fromFileNow is { Visible: true, Disabled: false };
        _fromFileDialog!.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _fromFileDialog.Hide();
        bool added = _studyFile.Papers.Count == papersBefore + 4 && _studyFile.Papers[^1].Name != week.Name && _lastNotice.StartsWith("From week-6.json: 1 exam paper added");
        _studyFile.RemovePaper(_studyFile.Papers[^1].Id);
        string lackingFile = Path.Combine(files, "spotter.json");
        File.WriteAllText(lackingFile, StudyFile.Write(System.Array.Empty<SavedSession>(), new[] { lacking }));
        bool warned = ReadStudyFileFrom(lackingFile) && _fromFileWarning.Visible && _fromFileWarning.Text.Contains("left out") && _fromFileWarning.Text.Contains("1 station can be sat");
        _fromFileDialog.Hide();
        File.WriteAllText(Path.Combine(files, "not-ours.json"), "{\"bookmarks\": []}");
        bool refused = !ReadStudyFileFrom(Path.Combine(files, "not-ours.json")) && _lastNotice.StartsWith("not-ours.json: ");
        PapersChanged();
        Check($"papers: Save to a file… writes the paper's stations and nothing of yours; Open a file… shows a paper before it is added, says which stations would be left out, and refuses a file that is not one "
            + $"(saved {saved}, clean {clean}, shown {shown}, added {added}, warned {warned}, refused {refused})", saved && clean && shown && added && warned && refused);

        // ---- A paper's first page (S5-start), and Not now.
        panel.PaperAt(at + 1).EmitSignal(BaseButton.SignalName.Pressed);
        await PaperMadeReady();
        bool lackingShown = _paperFirstOn && _paperFirstPage!.IsVisibleInTree() && !panel.IsVisibleInTree() && _paperFirstStations.Text.StartsWith("1, on 1 scan. 1 left out") && !_paperStart.Disabled;
        _paperNotNow.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool notNow = !_paperFirstOn && panel.IsVisibleInTree() && _rightDock.Collapsed == rightFolded && _paper == null;
        _studyFile.Settings.SheetName = "Jo Smith";
        _studyFile.Settings.StudyLog = true;
        panel.PaperAt(at).EmitSignal(BaseButton.SignalName.Pressed);
        await PaperMadeReady();
        bool firstPage = _paperFirstOn && _paperFirstPage!.IsVisibleInTree() && _leftDock.Subtitle.Text == "· Exam paper" && _rightDock.Collapsed
            && _paperFirstName.Text == week.Name && _paperFirstWhose.Text == "yours · fixed" && _paperFirstNote.Text == week.Note
            && _paperFirstStations.Text == "3, on 2 scans; 1 has two parts" && _paperFirstTime.Text == "60 s a station, 90 s with two parts: about 4 minutes"
            && _paperFirstBell.Text == PaperBell && _paperFirstSpelling.On == 0 && _paperFirstSpellingWords.Text.StartsWith("The paper’s: Exact.") && _paperFirstSheetName.Text == "Jo Smith" && !_paperStart.Disabled;
        _paperFirstSpelling.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        bool spelling = _paperSpelling == Spelling.Close && _paperFirstSpelling.On == 1;
        await Snapshot("study-36-paper-first");
        List<string> untipped = EveryNodeUnder(_paperFirstPage!).Concat(EveryNodeUnder(_paperPage!)).Concat(EveryNodeUnder(_paperSheetPage!))
            .Where(n => n is BaseButton or LineEdit).Cast<Control>().Where(c => c.TooltipText.Length == 0).Select(c => c.GetPath().ToString()).ToList();
        Check($"papers: a paper opens on its first page with its note, its stations ({_paperFirstStations.Text}), its time, the bell, its spelling (changed to Close) and the name for the sheet; "
            + $"a paper with a station not here says so; Not now puts the panel back; every button has a tooltip (lacking {lackingShown}, not now {notNow}, first page {firstPage}, spelling {spelling}, {untipped.Count} without)",
            lackingShown && notNow && firstPage && spelling && untipped.Count == 0);

        // ---- Station 1 (S5-station): the pin, the clock, a typed answer.
        _paperStart.EmitSignal(BaseButton.SignalName.Pressed);
        await PaperStationReady();
        Question? one = _session?.Current;
        bool station1 = PaperOn && one is { Station: 1, Kind: QuestionKind.NameFeature } && _paperPage!.IsVisibleInTree() && !_sessionPage!.IsVisibleInTree() && !_paperFirstPage!.IsVisibleInTree()
            && _paperCount.Text == "Station 1 of 3" && !_paperTwoTag.Visible && _paperPrompt.Text == "Name the structure at pin 1." && _paperClockFigures.Text == "1:00"
            && _paperClockOf.Text == "left at this station, of 60 s" && _paperNext.Text == "Next station ›" && _paperSquares.GetChildCount() == 3 && _paperSoFar.Visible
            && _paperWords.Text == "Typed answers only. Spelling: Close. Nothing is marked until the answer sheet.";
        bool hidden = _titleLabel.Text.StartsWith("Station 1 of 3 · The scan’s name, source and side are hidden") && _rightDock.Collapsed && !_annotationLayer.LastEntries.Any()
            && _leftRail.ButtonAt(LeftSkeleton).Modulate.A < 0.5f;
        bool pin = _paperAid is { Visible: true, Look: Bones.View.PaperAid.Looks.Pin, Number: 1 };
        bool namesKept = _studyFile.Settings.SheetName == "Jo Smith" && (_studyFile.Last?.ToText() ?? "") == lastBefore;
        await Snapshot("study-37-paper-station");
        Check($"papers: a station shows its number, the clock ({_paperClockFigures.Text}, {_paperClockOf.Text}), what it asks and the box; the scan's name hidden, a numbered pin on the view; "
            + $"the name for the sheet kept, The same as last time left alone (station {station1}, hidden {hidden}, pin {pin}, kept {namesKept})", station1 && hidden && pin && namesKept);
        _paperBox.Text = one?.Answer ?? "";
        PaperNext();
        await PaperStationReady();

        // ---- Station 2, two parts (S5-two-part): a thread; part 1 kept, part 2 the paper's own question, the clock shared.
        Question? twoFirst = _session?.Current;
        bool part1 = twoFirst is { Station: 2, StationPart: not 2 } && _paperTwoTag.Visible && _paperPartHead.Text == "PART 1 OF 2" && _paperNext.Text == "Part 2 ›" && !_paperSoFar.Visible
            && _paperAid is { Visible: true, Look: Bones.View.PaperAid.Looks.Thread, Number: 2 } && _paperSquares.GetChild<Label>(0).Text == "1";
        _sessionClockOverride += 30;
        await Frames(2);
        bool ticking = _paperClockFigures.Text == "1:00" && _paperClockOf.Text == "left at this station, of 90 s";
        _paperBox.Text = "xx";
        PaperNext();
        await Frames(2);
        Question? twoSecond = _session?.Current;
        bool part2 = twoSecond is { Station: 2, StationPart: 2 } && _paperPart1.Visible && _paperPart1Typed.Text == "xx" && _paperPartHead.Text == "PART 2 OF 2"
            && _paperPrompt.Text == "Which way does it face?" && _paperClockFigures.Text == "1:00" && _paperNext.Text == "Next station ›"
            && _paperWords.Text.StartsWith("The paper’s own question, written by its maker.");
        await Snapshot("study-38-paper-two-part");
        // The bell: what is typed goes with it.
        _paperBox.Text = "anteriorly";
        _sessionClockOverride += 61;
        await Frames(2);
        await PaperStationReady();
        Question? three = _session?.Current;
        bool bell = three is { Station: 3, Kind: QuestionKind.NameBone } && _paperPrompt.Text == "Name the bone." && _paperAid is not { Visible: true }
            && _paperNext.Text == "Finish the paper ›" && _paperClockFigures.Text == "1:00" && _paperAnswered.Text == "2 answered";
        Check($"papers: a two-part station rings its structure with a thread; its first part is kept beside the second, which is the paper's own question in the same time; at 0:00 the bell goes on with what is typed "
            + $"(part 1 {part1}, ticking {ticking}, part 2 {part2}, bell {bell})", part1 && ticking && part2 && bell);

        // ---- Station 3 left empty at the bell: the paper ends, its answer sheet widened (S5-sheet).
        _sessionClockOverride += 61;
        await Frames(3);
        PaperSheet? sheet = _paperSheet;
        bool atSheet = _session == null && _sessionEndOn && _paperSheetOn && _paperSheetPage!.IsVisibleInTree() && !_sessionEndPage!.IsVisibleInTree() && _leftDock.Fills && !_centreColumn.Visible
            && _leftDock.Title == "Answer sheet" && _leftDock.Subtitle.Text == week.Name && _paperShrink is { Visible: true, Text: "⤡" };
        bool marked = sheet != null && sheet.OutOf == 4 && sheet.Marks == 2 && sheet.Lines[0].Mark == AnswerMark.Right && sheet.Lines[1].Given == "xx" && sheet.Lines[2].Counted
            && sheet.Lines[3].Note == "no answer: the bell" && sheet.Name == "Jo Smith" && sheet.Spelling == Spelling.Close
            && _paperSheetScore.Text == "2 of 4" && _paperSheetOf.Text == "marks · 3 stations, one of them with two parts" && _paperSheetGrid.GetChildCount() == 3
            && _paperSheetWho.Text == "Jo Smith" && _paperSheetSpelling.Text == "Spelling: Close (the paper’s: Exact)" && _paperSheetKept.Text == "Counted in your results.";
        string log = File.Exists(StudyLog.PathIn(StudyFolder())) ? File.ReadAllText(StudyLog.PathIn(StudyFolder())) : "";
        bool logged = log.Contains(week.Name + " · station 1") && log.Contains(week.Name + " · station 2, part 2");
        bool results = StudyResults.LastPaper(_studyProgress).EndsWith("· " + week.Name) && _studyProgress.Sessions.LastOrDefault()?.Paper == true;
        // Each station's picture as it started (made from the window: none with no window).
        bool pictures = DisplayServer.GetName() == "headless" ? _paperPictures.Count == 0 : _paperPictures.Keys.OrderBy(k => k).SequenceEqual(new[] { 1, 2, 3 });
        await Snapshot("study-39-paper-sheet");
        Check($"papers: the last station's bell ends the paper on its answer sheet, widened: who, the spelling used, a card a station, the marks ({_paperSheetScore.Text}); "
            + $"the study log names the paper and the station; results keep it as a paper; each station has its picture where there is a window (sheet {atSheet}, marked {marked}, logged {logged}, results {results}, pictures {pictures} [{_paperPictures.Count}])",
            atSheet && marked && logged && results && pictures);

        // ---- Save the sheet… (its CSV here; its picture needs a window), ⤡ and ⤢, a station shown, Sit it again.
        string sheetFile = Path.Combine(files, "sheet.png");
        _paperSheetSavedOverride = sheetFile;
        AskWhereToSavePaperSheet();
        for (int i = 0; i < 20 && !File.Exists(Path.ChangeExtension(sheetFile, ".csv")); i++) await Frames(1);
        await Frames(3);
        string[] csv = File.Exists(Path.ChangeExtension(sheetFile, ".csv")) ? File.ReadAllLines(Path.ChangeExtension(sheetFile, ".csv")) : System.Array.Empty<string>();
        bool csvSaved = csv.Length == 6 && csv[0].TrimStart('\uFEFF').StartsWith("paper,name,sat,spelling,station,part") && csv[1].Contains("Jo Smith") && csv[^1].Contains("2 of 4")
            && (DisplayServer.GetName() != "headless" ? File.Exists(sheetFile) && _lastNotice.StartsWith("Saved the answer sheet as ") : _lastNotice.Contains("its picture could not be made here"));
        string shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--screenshots="))?["--screenshots=".Length..] ?? "";
        if (shots.Length > 0 && File.Exists(sheetFile)) File.Copy(sheetFile, Path.Combine(shots, "study-40-paper-sheet-saved.png"), overwrite: true);
        PaperSheetWidth();
        await Frames(1);
        await Snapshot("study-41-paper-end-narrow");
        bool narrowed = !_paperSheetOn && _sessionEndPage!.IsVisibleInTree() && !_leftDock.Fills && _centreColumn.Visible && _paperShrink is { Visible: true, Text: "⤢" }
            && _sessionEndAgain is { Disabled: true } && _leftDock.Title == "Study";
        PaperSheetWidth();
        await Frames(1);
        bool widened = _paperSheetOn && _paperSheetPage!.IsVisibleInTree() && _leftDock.Fills;
        PaperSheetShow(1);
        for (int i = 0; i < 2400 && (_sessionShowWanted != null || ScanIsLoading); i++) await Frames(1);
        await Frames(2);
        bool showsIt = !_paperSheetOn && _sessionShown?.Question.Station == 1 && _specimenOnShow?.Id == first.Specimen.Id && _centreColumn.Visible && _annotationLayer.LastEntries.Any();
        await Snapshot("study-42-paper-shown");
        PaperSheetWidth();
        await Frames(1);
        PaperSitAgain();
        await PaperMadeReady();
        bool again = _paperFirstOn && !_sessionEndOn && _paperFirstPage!.IsVisibleInTree() && _paperFirstSheetName.Text == "Jo Smith" && _paperFirstSpelling.On == 0 && !_leftDock.Fills && _paper?.Name == week.Name;
        Check($"papers: Save the sheet… writes its lines as a CSV beside its picture; ⤡ narrows to the usual end and ⤢ widens again; a station's card shows it on the bone, named; Sit it again opens its first page "
            + $"(csv {csvSaved} [{csv.Length} lines], narrowed {narrowed}, widened {widened}, shows it {showsIt}, again {again})", csvSaved && narrowed && widened && showsIt && again);

        // ---- Ended early: the stations not reached are on the sheet with no answer; back to the collection.
        _paperStart.EmitSignal(BaseButton.SignalName.Pressed);
        await PaperStationReady();
        _paperBox.Text = "";
        PaperNext();
        await PaperStationReady();
        _paperEnd.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool early = _paperSheet is { OutOf: 4, Marks: 0 } early_ && early_.Lines[0].Note == "no answer" && early_.Lines[2].Note == "no answer" && _paperSheetOn;
        _paperSheetBack.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        RefreshStudy();
        await Frames(1);
        bool back = !_sessionEndOn && !_paperSheetOn && _paper == null && !_paperSitting && panel.IsVisibleInTree() && !_leftDock.Fills && _centreColumn.Visible && _rightDock.Visible
            && _rightDock.Collapsed == rightFolded && panel.LastPaperText == StudyResults.LastPaper(_studyProgress) && panel.LastPaperText == "0 of 4 · " + week.Name;
        Check($"papers: a paper ended early keeps the stations not reached on its sheet with no answer; Back to the collection puts the window back, and the panel's Last paper says how it went "
            + $"(early {early}, back {back}, \"{panel.LastPaperText}\")", early && back);

        await MakePaperSelfTest(Check, files, week);
    }
}
