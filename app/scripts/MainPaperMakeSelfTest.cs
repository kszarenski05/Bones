// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of Stage 8's second sitting (S5-make, S5-files): Make a
/// paper… widened over the window, its stations drawn and changed, saved;
/// Change it… on one's own paper, Put the choices back, a paper left unsaved
/// and come back to; a paper drawn afresh; Sit it now; a mark's right-click ›
/// Add to a paper; a saved session to a file. It runs at the end of the
/// papers' self-test, in its folder; what it makes is taken away after.
/// </summary>
public partial class Main
{
    /// <summary>Wait until what the paper could draw is counted, and its stations drawn when they are due.</summary>
    private async Task MakeReady()
    {
        for (int i = 0; i < 2400 && (_makeCounting != null || _makeCountDue || _makeDrawDue); i++) await Frames(1);
        await Frames(1);
    }

    /// <summary>Wait (two minutes at most) until every station's small view is made; none are made with no window.</summary>
    private async Task MakeViewsReady()
    {
        if (DisplayServer.GetName() == "headless") return;
        ulong until = Time.GetTicksMsec() + 120000;
        while (_makeOn && Time.GetTicksMsec() < until
            && (_makeRendering || _makePaper.Stations.Select((s, n) => MakeViewKey(s, n + 1)).Any(k => !_makeViews.ContainsKey(k) && !_makeViewsFailed.Contains(k))))
            await Frames(1);
        await Frames(2);
    }

    private async Task MakePaperSelfTest(System.Action<string, bool> Check, string files, StudyPaper week)
    {
        StudyPanel panel = _studyPanel!;
        int papersBefore = _studyFile.Papers.Count;
        RefreshStudy();
        await Frames(1);

        // ---- Make a paper… (S5-make): the planner's look widened, column 1 the planner's, the paper's own three columns; a new fixed paper's stations drawn at once.
        panel.MakePaperButton.EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        StudyPapers.PaperReach? reach = _makeCounted?.Reach;
        int wanted = System.Math.Min(20, reach?.All ?? -1);
        bool opened = _makeOn && _planOpen && _planPage!.IsVisibleInTree() && _leftDock.Fills && !_centreColumn.Visible && _leftDock.Title == MakeTitle
            && _leftDock.Subtitle.Text.EndsWith("· new, not saved") && _planColumns.Count == 3 && _planColumns.All(c => !c.Visible) && _makeColumns.Count == 3 && _makeColumns.All(c => c.Visible)
            && _planPage.GetNode<Control>("Columns/What").Visible && _planWhatHeading?.Text == "1 · WHAT THE STATIONS ARE DRAWN FROM" && _planBack is { Visible: true } && _planShrink is { Visible: true };
        bool drawn = _makePaper is { Draw: StationDraw.Fixed, Count: 20 } && reach != null && wanted > 0 && _makePaper.Stations.Count == wanted && !_makeTouched
            && _makeGrid.GetChildCount() == wanted && _makeHeading.Text == $"THE {wanted} STATIONS" && _makeHeadingNote.Text == "fixed: drawn now; change any"
            && _makeCount.ButtonAt(3).Text == $"All {reach.All}" && _makeCount.On == 1 && _makeDraw.On == 0
            && _makeMarksCount.Text == _makePaper.Stations.Count(s => s.Asks != StationAsks.NameTheBone).ToString() && _makeSecondsCount.Text == "0"
            && _makeDetail.Visible && _makeDetailNumber.Text == "Station 1" && !_makeSave.Disabled && !_makeSit.Disabled && _makeName.Text == _makePaper.Name && _makeName.Text.StartsWith("Exam paper");
        await MakeViewsReady();
        bool views = DisplayServer.GetName() == "headless" ? _makeViews.Count == 0 : _makeViews.Count == _makePaper.Stations.Count;
        List<string> untipped = _makeColumns.SelectMany(c => EveryNodeUnder(c)).Where(n => n is BaseButton or LineEdit && n is Control { Visible: true }).Cast<Control>()
            .Where(c => c.IsVisibleInTree() && c.TooltipText.Length == 0).Select(c => c.GetPath().ToString()).ToList();
        bool cardsTipped = _makeGrid.GetChildren().OfType<Control>().All(c => c.TooltipText.Length > 0);
        await Snapshot("study-43-make-paper");
        Check($"make: Make a paper… widens the planner over the window with column 1 and the paper's three columns; a new fixed paper's {wanted} stations drawn at once as small views "
            + $"(opened {opened}, drawn {drawn}, views {views} [{_makeViews.Count}], {untipped.Count} without a tooltip{(untipped.Count > 0 ? ": " + untipped[0] : "")}, cards {cardsTipped})",
            opened && drawn && views && untipped.Count == 0 && cardsTipped);

        // ---- The paper's own choices: fewer stations drawn again while none is changed by hand; column 1 counted again.
        _makeCount.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        int ten = System.Math.Min(10, reach!.All);
        bool fewer = _makePaper.Count == 10 && _makePaper.Stations.Count == ten && _makeCount.On == 0 && !_makeTouched;
        // A station changed by hand: two parts, a thread, its second part written.
        int named = _makePaper.Stations.FindIndex(s => s.Asks == StationAsks.NameIt);
        ChooseMakeStation(named);
        await Frames(1);
        _makeAsks.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool unwritten = _makeSecondLine.Visible && _makeAnswersLine.Visible && _makeDetailWarning.Visible && _makeDetailWarning.Text.StartsWith("Its second part is not written yet");
        _makeSecondQuestion.Text = "Which way does it face?";
        _makeSecondQuestion.EmitSignal(LineEdit.SignalName.TextChanged, _makeSecondQuestion.Text);
        _makeSecondAnswers.Text = "forwards; anteriorly";
        _makeSecondAnswers.EmitSignal(LineEdit.SignalName.TextChanged, _makeSecondAnswers.Text);
        _makePin.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        PaperStation twoPart = _makePaper.Stations[named];
        bool written = twoPart is { Asks: StationAsks.TwoParts, Pin: PinLook.Thread, HasTwoParts: true } && twoPart.Second!.Answers.SequenceEqual(new[] { "forwards", "anteriorly" })
            && !_makeDetailWarning.Visible && _makeSecondsCount.Text == "1" && _makeTouched && _makeHeadingNote.Text == "fixed: change any";
        _makeCount.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        bool stale = _makePaper.Stations.Count == ten && _makePaper.Stations[named] == twoPart && _makeStale.Visible;
        await MakeViewsReady();
        await Snapshot("study-44-make-station");
        // Moved down, another drawn in place of the next, the last removed.
        int count = _makePaper.Stations.Count;
        _makeDown.EmitSignal(BaseButton.SignalName.Pressed);
        bool movedDown = named + 1 < count ? _makePaper.Stations[named + 1] == twoPart && _makeChosen == named + 1 && _makeDetailNumber.Text == $"Station {named + 2}" : _makeDown.Disabled;
        int other = _makePaper.Stations.FindIndex(s => s != twoPart);
        ChooseMakeStation(other);
        PaperStation was = _makePaper.Stations[other];
        _lastNotice = "";
        _makeAnother.EmitSignal(BaseButton.SignalName.Pressed);
        bool another = reach.All > count ? _makePaper.Stations[other] != was && _makePaper.Stations.Count == count : _lastNotice.StartsWith("There is nothing else to draw");
        ChooseMakeStation(_makePaper.Stations.Count - 1);
        if (_makePaper.Stations[^1] == twoPart) ChooseMakeStation(0);
        _makeRemove.EmitSignal(BaseButton.SignalName.Pressed);
        bool removed = _makePaper.Stations.Count == count - 1 && _makePaper.Stations.Contains(twoPart) && _makeGrid.GetChildCount() == count - 1;
        Check($"make: fewer stations are drawn again while none was changed by hand; a station set to two parts, its second part written, a thread round it; then other choices leave it and say so; "
            + $"moved, drawn again, removed (fewer {fewer}, unwritten {unwritten}, written {written}, stale {stale}, moved {movedDown}, another {another}, removed {removed})",
            fewer && unwritten && written && stale && movedDown && another && removed);

        // ---- A second part from the collection's facts (10f; BY answered (a), D-281): the tick in column 2 under the written one, and on a
        // two-part station Written by me or From the collection's facts, with its kind; the collection ships with no facts, so some are put in memory only.
        bool tickThere = _makeFactParts.Text == "A second part from the collection's facts, where it has one" && !_makeFactParts.ButtonPressed && _makeFactsCount.Text == "0"
            && _makeFactParts.GetParent().GetParent() == _makeSecondParts.GetParent().GetParent() && _makeFactParts.GetParent().GetIndex() == _makeSecondParts.GetParent().GetIndex() + 1;
        _makeFactParts.ButtonPressed = true;
        await MakeReady();
        bool ticked = _makePaper.FactParts && _makePaper.Stations.Contains(twoPart) && _makeFactParts.GetParent<Control>().Modulate == Colors.White;
        _makeSecondParts.ButtonPressed = false;
        await MakeReady();
        bool greyed = !_makePaper.SecondParts && _makeFactParts.GetParent<Control>().Modulate == Look.SetAside;
        _makeSecondParts.ButtonPressed = true;
        await MakeReady();
        ChooseMakeStation(_makePaper.Stations.IndexOf(twoPart));
        await Frames(1);
        bool writtenShown = _makeSecondFromLine.Visible && _makeSecondFrom.On == 0 && _makeSecondLine.Visible && _makeAnswersLine.Visible && !_makeSecondKindLine.Visible;
        _makeSecondFrom.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool fromFacts = twoPart is { PartFromFacts: true, HasTwoParts: true } && twoPart.Second!.KindId == "" && twoPart.Second.Question == "Which way does it face?"
            && !_makeSecondLine.Visible && !_makeAnswersLine.Visible && _makeSecondKindLine.Visible && _makeSecondKind.On == 0
            && _makeDetailWarning.Visible && _makeDetailWarning.Text.StartsWith("The collection has no facts of these kinds about this structure yet")
            && _makeFactsCount.Text == "1" && _makeSecondsCount.Text == "0" && _makeGrid.GetChild<Control>(_makeChosen).TooltipText.Contains("with a second part from the collection's facts");
        _makeSecondKind.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool passesAsked = twoPart.Second!.KindId == "passes" && _makeSecondKind.On == 2 && _makeDetailWarning.Text.StartsWith("The collection has no facts of this kind about this structure yet");
        await Snapshot("study-44b-make-facts");
        // A fact of the collection's at the structure pinned, in memory: what passes there is held, what attaches is not.
        IReadOnlyList<Fact> factsBefore = _pack!.Facts;
        bool held = false, notHeld = false;
        if (_makeCounted?.Scans.FirstOrDefault(x => x.Specimen.Id == twoPart.Scan) is { } onScan
            && onScan.Features.Where(StudyBuilder.CanAsk).FirstOrDefault(f => string.Equals(f.Name.Trim(), twoPart.Mark.Trim(), System.StringComparison.OrdinalIgnoreCase)) is { } pinned)
        {
            try
            {
                _pack.Facts = new List<Fact>
                {
                    new() { Id = "paper-test.passes", Bone = ContentPack.StemOf(onScan.Bone), Kind = FactKinds.Passes, What = "Test nerve", Source = "Test source", Drawn = FactDrawing.Painted, Scan = onScan.Specimen.Id, Feature = pinned.Id },
                };
                ShowPlan();
                await Frames(1);
                held = !_makeDetailWarning.Visible;
                _makeSecondKind.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(1);
                notHeld = twoPart.Second!.KindId == "attaches" && _makeDetailWarning.Visible && _makeDetailWarning.Text.StartsWith("The collection has no facts of this kind");
            }
            finally
            {
                _pack.Facts = factsBefore;
            }
        }
        _makeSecondFrom.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool backWritten = twoPart is { PartFromFacts: false, HasTwoParts: true } && _makeSecondLine.Visible && _makeSecondQuestion.Text == "Which way does it face?" && !_makeSecondKindLine.Visible
            && !_makeDetailWarning.Visible && _makeSecondsCount.Text == "1" && _makeFactsCount.Text == "0";
        _makeFactParts.ButtonPressed = false;
        await MakeReady();
        bool untick = !_makePaper.FactParts && _makePaper.Stations.Contains(twoPart);
        Check($"make: a second part from the collection's facts: the tick under the written one; on a two-part station Written by me or From the collection's facts, with its kind, "
            + $"saying when the facts there hold none of it; back to what was written (tick {tickThere}, ticked {ticked}, greyed {greyed}, written {writtenShown}, from facts {fromFacts}, passes {passesAsked}, held {held}, not held {notHeld}, back {backWritten}, untick {untick})",
            tickThere && ticked && greyed && writtenShown && fromFacts && passesAsked && held && notHeld && backWritten && untick);

        // ---- How it is sat; its name and note; Save the paper.
        _makeTurning.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        ChooseMakeStation(_makePaper.Stations.IndexOf(twoPart));
        await Frames(1);
        bool eachItsOwn = _makeMayTurnLine.Visible;
        _makeMayTurn.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        _makeSpelling.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        _makeName.Text = "Week 7 practical (test)";
        _makeName.EmitSignal(LineEdit.SignalName.TextChanged, _makeName.Text);
        _makeNote.Text = "Name each pinned structure. One station has a second part.";
        _makeNote.EmitSignal(TextEdit.SignalName.TextChanged);
        await Frames(1);
        bool sat = _makePaper is { Turning: PaperTurning.EachItsOwn, Spelling: Spelling.Close, Name: "Week 7 practical (test)" } && !twoPart.MayTurn && _leftDock.Subtitle.Text == "Week 7 practical (test) · new, not saved";
        int stations = _makePaper.Stations.Count;
        _makeSave.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        StudyPaper? saved = _studyFile.Papers.LastOrDefault();
        bool kept = _studyFile.Papers.Count == papersBefore + 1 && saved is { Name: "Week 7 practical (test)", Draw: StationDraw.Fixed, Spelling: Spelling.Close, Turning: PaperTurning.EachItsOwn }
            && saved.Stations.Count == stations && saved.Stations.Count(s => s.HasTwoParts) == 1 && saved.Note.StartsWith("Name each") && _makeKept == null;
        bool onDisk = StudySessionsFile.Load(StudySessionsPath(), out _).Papers.Any(p => p.Name == "Week 7 practical (test)" && p.Stations.Count == stations);
        RefreshStudy();
        await Frames(1);
        bool back = !_planOpen && !_makeOn && _planWhatHeading?.Text == "1 · WHAT TO STUDY" && panel.IsVisibleInTree() && !_leftDock.Fills && _centreColumn.Visible && Enumerable.Range(0, panel.PaperCount).Any(i => panel.PaperAt(i).GetNode<Label>("Lines/Name").Text == "Week 7 practical (test)");
        Check($"make: how it is sat (each station its own turning, Close spelling), its name and note; Save the paper keeps it under Exam papers and puts the window back "
            + $"(each its own {eachItsOwn}, sat {sat}, kept {kept}, on disk {onDisk}, back {back})", eachItsOwn && sat && kept && onDisk && back);

        // ---- Change it… on one's own paper; Put the choices back; left unsaved and come back to.
        string savedId = saved!.Id;
        DoPaperMenu(savedId, PaperChange);
        await MakeReady();
        bool changing = _makeOn && _makeOwnId == savedId && _leftDock.Subtitle.Text == "Week 7 practical (test) · yours" && _makePaper.Stations.Count == stations && _makeTouched
            && _makePaper.Spelling == Spelling.Close && _planBack!.Disabled;
        _makeSpelling.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool changed = _makePaper.Spelling == Spelling.Exact && _leftDock.Subtitle.Text.EndsWith("· yours, changed") && !_planBack!.Disabled;
        _planBack!.EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        bool putBack = _makePaper.Spelling == Spelling.Close && _leftDock.Subtitle.Text.EndsWith("· yours") && _planBack.Disabled && _makePaper.Stations.Count == stations;
        _makeName.Text = "Week 7 practical, changed (test)";
        _makeName.EmitSignal(LineEdit.SignalName.TextChanged, _makeName.Text);
        _planShrink!.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool leftUnsaved = !_makeOn && !_planOpen && _makeKept is { OwnId: var keptId } && keptId == savedId && _studyFile.FindPaper(savedId)?.Name == "Week 7 practical (test)";
        DoPaperMenu(savedId, PaperChange);
        await MakeReady();
        bool cameBack = _makeOn && _makePaper.Name == "Week 7 practical, changed (test)" && _makeName.Text == _makePaper.Name && _leftDock.Subtitle.Text.EndsWith("· yours, changed");
        _planBack.EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        // Sit it now: its first page, as it stands, not saved.
        _makeSit.EmitSignal(BaseButton.SignalName.Pressed);
        await PaperMadeReady();
        bool sitNow = _paperFirstOn && !_makeOn && _paperFirstWhose.Text.StartsWith("being made, not saved") && _paperFirstName.Text == "Week 7 practical (test)" && _makeKept == null;
        _paperNotNow.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Check($"make: Change it… opens one's own paper with its stations kept; Put the choices back returns to it as opened; left unsaved it is kept, and Change it… comes back to it; Sit it now opens its first page "
            + $"(changing {changing}, changed {changed}, put back {putBack}, left {leftUnsaved}, came back {cameBack}, sit now {sitNow})", changing && changed && putBack && leftUnsaved && cameBack && sitNow);

        // ---- A paper drawn afresh: no stations shown, none kept.
        panel.MakePaperButton.EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        bool fresh = _makeOn && _makeOwnId == "" && _makePaper.Name != "Week 7 practical (test)" && _makePaper.Stations.Count == wanted;
        _makeDraw.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await MakeReady();
        bool afreshShown = !_makeGrid.Visible && !_makeDetail.Visible && _makeAfresh.Visible && _makeAfresh.Text.StartsWith("A paper drawn afresh shows none") && _makeSecondsCount.Text == "none"
            && !_makeRedraw.Visible && _makeTwoSeconds.GetParent<Control>().Visible == false && !_makeSave.Disabled;
        await Snapshot("study-45-make-afresh");
        _makeSave.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        StudyPaper? afresh = _studyFile.Papers.LastOrDefault();
        bool afreshKept = afresh is { Draw: StationDraw.Afresh, Stations.Count: 0 } && afresh.Id != savedId && !_makeOn;
        Check($"make: a paper drawn afresh shows no stations and is kept with none (fresh {fresh}, shown {afreshShown}, kept {afreshKept})", fresh && afreshShown && afreshKept);

        // ---- A mark's right-click › Add to a paper (S5-files).
        bool toPaper = false, added = false, already = false, newPaper = false;
        if (ScanOnShow is { } scan && _modelPanel.AllAnnotations().FirstOrDefault(StudyBuilder.CanAsk) is { } mark)
        {
            // The mark is taken off the paper first if it was drawn onto it, so that it is added afresh.
            StudyPaper ours = _studyFile.FindPaper(savedId)!;
            ours.Stations.RemoveAll(s => s.Scan == scan.Id && string.Equals(s.Mark.Trim(), mark.Name.Trim(), System.StringComparison.OrdinalIgnoreCase));
            SaveStudyFile();
            int before = ours.Stations.Count;
            _modelPanel.OpenMenu(mark.Id, new Vector2(400f, 300f));
            await Frames(2);
            IReadOnlyList<BarLine> lines = _bar.LinesOf(_featureMenu);
            int sub = lines.ToList().FindIndex(l => l.Kind == LineKind.Sub && l.Id == BarSubToPaper);
            List<BarLine> paperLines = ToPaperLines();
            int mine = FixedPapersOfMine().FindIndex(p => p.Id == savedId);
            toPaper = sub > 0 && lines[sub].Text == "Add to a paper" && !lines[sub].Disabled && lines[sub + 1].Kind == LineKind.Gap && lines[sub + 2].Id == BarFeature + Bones.Model.ModelPanel.MenuShowHide
                && paperLines[0] is { Kind: LineKind.Heading, Text: "Your fixed papers" } && mine >= 0 && paperLines.Any(l => l.Id == BarToPaper + mine && l.Note == before.ToString())
                && paperLines[^1].Text == "A new paper…" && !paperLines.Any(l => l.Text == (afresh?.Name ?? ""));
            _bar.OpenSubOf(_featureMenu, BarSubToPaper);
            await Frames(1);
            _bar.Press(_toPaperMenu, BarToPaper + mine);
            await Frames(1);
            StudyPaper? grown = _studyFile.FindPaper(savedId);
            added = grown != null && grown.Stations.Count == before + 1 && grown.Stations[^1].Scan == scan.Id && grown.Stations[^1].Mark == mark.Name.Trim()
                && _lastNotice == $"\"{mark.Name.Trim()}\" is now station {before + 1} of \"Week 7 practical (test)\"."
                && StudySessionsFile.Load(StudySessionsPath(), out _).FindPaper(savedId)?.Stations.Count == before + 1;
            _modelPanel.OpenMenu(mark.Id, new Vector2(400f, 300f));
            await Frames(2);
            BarChosen(BarToPaper + mine);
            already = _studyFile.FindPaper(savedId)?.Stations.Count == before + 1 && _lastNotice.EndsWith($"is station {before + 1} of \"Week 7 practical (test)\" already.");
            if (_bar.IsOpen) _bar.Close();
            _modelPanel.OpenMenu(mark.Id, new Vector2(400f, 300f));
            await Frames(2);
            BarChosen(BarToNewPaper);
            await MakeReady();
            newPaper = _makeOn && _makeOwnId == "" && _makePaper.Stations.Count == 1 && _makePaper.Stations[0].Mark == mark.Name.Trim() && _makeTouched;
            _planShrink.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            newPaper &= _makeKept is { OwnId.Length: 0 } && ToPaperLines().Any(l => l.Id == BarToMaking && l.Text.EndsWith("(being made)"));
            if (_bar.IsOpen) _bar.Close();
        }
        Check($"make: a mark's right-click › Add to a paper lists your fixed papers with their stations; a mark is added to one at its end, once; A new paper… begins one from it "
            + $"(line {toPaper}, added {added}, already {already}, new paper {newPaper})", toPaper && added && already && newPaper);
        _makeKept = null;

        // ---- Save to a file… on a saved session's ⋯ (S5-files).
        SavedSession session = _studyFile.Add("Upper limb exam (test)", new StudyOptions(), "");
        session.Options.Codes.Add("code_x");
        _sessionFileSaving = session.Copy();
        string sessionFile = Path.Combine(files, "upper-limb");
        bool sessionSaved = SaveSessionFileTo(sessionFile) && File.Exists(sessionFile + ".json");
        StudyFile read = sessionSaved ? StudyFile.Read(File.ReadAllText(sessionFile + ".json"), out _) : new StudyFile();
        bool sessionClean = read.Sessions.Count == 1 && read.Papers.Count == 0 && read.Sessions[0].Name == "Upper limb exam (test)" && read.Sessions[0].Options.Codes.Count == 0
            && _lastNotice.StartsWith("Saved \"Upper limb exam (test)\" as ");
        Check($"files: Save to a file… on a saved session's ⋯ writes its choices and nothing of yours (saved {sessionSaved}, clean {sessionClean})", sessionSaved && sessionClean);

        // ---- Taken away again.
        _studyFile.Remove(session.Id);
        foreach (StudyPaper made in _studyFile.Papers.Skip(papersBefore).ToList()) _studyFile.RemovePaper(made.Id);
        SaveStudyFile();
        RefreshStudy();
        await Frames(1);
    }
}
