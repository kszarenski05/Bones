// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Checks for Compare after a miss and My mix-ups (the study mode's Stage 9,
/// page S6 with the answers 3 and 4, D-272; L-16): a wrong bone in a
/// session is kept as a mix-up; Compare (and C) shows the scan asked about
/// beside a scan of the bone named, labelled Asked and You chose, and Next
/// question ends it; with no scan of the bone named, the whole skeleton on
/// the right with both lit; a mix-up made before is said under the verdict;
/// the Study panel's Most often mixed up and the ready-made My mix-ups; Your
/// results' My mix-ups tab with the pair on the map, Compare and Study these
/// pairs now. Run with the sessions' checks, in their own results folder.
/// </summary>
public partial class Main
{
    private async Task MixUpsSelfTest(System.Action<string, bool> Check)
    {
        if (StudySessionOn) EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        _resultsWindow?.Hide();
        await Frames(2);
        if (_pack is not { } pack || _studyPanel is not { } panel)
        {
            Check("mix-ups: a collection is open and the Study panel is built", false);
            return;
        }
        // Two bones with scans to ask about, and one with none to name.
        List<StudyScan> scans = ReadStudyScans(StudyScanSources());
        List<string> scanned = scans.Select(s => StudyKeys.BoneOf(s.Bone)).Distinct().ToList();
        string noScan = pack.Bones.Select(StudyKeys.BoneOf).FirstOrDefault(stem => !scanned.Contains(stem) && pack.Bones.First(b => StudyKeys.BoneOf(b) == stem).Kind == BoneKind.Bone) ?? "";
        if (scanned.Count < 2 || noScan.Length == 0)
        {
            Check($"mix-ups: the collection has scans of two bones to mix up ({scanned.Count})", false);
            return;
        }
        int mixUpsBefore = _studyProgress.MixUps.Count;
        StudyOptions BoneOnly()
        {
            StudyOptions options = new() { Length = 0, AskMissedAgain = false, Order = SessionOrder.Mixed };
            foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kind.Id == StudyKinds.Bone;
            options.Choice(StudyKinds.Bone).Answer = AnswerMode.EveryName;
            options.Choice(StudyKinds.Bone).Side = SideAsked.No;
            return options;
        }
        async Task Settled()
        {
            for (int i = 0; i < 300 && (_rig.IsMoving || (_side?.Right?.Rig.IsMoving ?? false)); i++) await Frames(1);
            await Frames(3);
        }

        // ---- A wrong bone: a mix-up, Compare and C.
        StartStudySession(BoneOnly(), "Mix-ups test");
        await SessionReady();
        if (_session?.Current is not { } first)
        {
            Check("mix-ups: a session of which bone is this starts", false);
            return;
        }
        string asked = first.RightId, named = scanned.First(s => s != asked);
        SessionName(named);
        await Frames(2);
        StudyAnswer? answer = _session?.LastAnswer;
        Check($"mix-ups: naming the {named} for the {asked} is a mix-up, kept with the results; Compare shows beside Next question, C its key; nothing said of one made before",
            answer is { IsMixUp: true, Right: false } && answer.BoneNamed == named && StudyMixUps.Times(_studyProgress, named, asked) == 1
            && _sessionCompare.IsVisibleInTree() && _sessionCompare.Text == "Compare" && _sessionCompare.TooltipText.Contains("side by side")
            && _sessionKeys.Text.StartsWith("C compare") && !_sessionMixUp.Visible);
        StudyKey(new InputEventKey { Keycode = Key.C, Pressed = true });
        await Frames(2);
        for (int i = 0; i < 60 * 60 && _side?.Held is { IsReady: false, Problem.Length: 0 }; i++) await Frames(1);
        await Settled();
        Specimen? namedScan = ScanOfStem(named);
        Check($"mix-ups: C (Compare) shows the scan asked about on the left, labelled Asked, and a scan of the bone named on the right, labelled You chose ('{_sideRightWords?.Text}'), turning together at one scale",
            _side is { FromMiss: true, Linked: true, Right: not null } side && side.Specimen?.Id == namedScan?.Id && _specimenOnShow?.Id == first.SpecimenId
            && _sideLeftTag!.Visible && _sideLeftTag.Text == "Asked" && _sideRightTag!.Visible && _sideRightTag.Text == "You chose"
            && _sideRightWords!.Text.StartsWith(StudyMixUps.NameOf(pack, named)) && _sessionCompare.Text == "End the comparison" && _session?.Current == first);
        await Snapshot("study-s6-compare");
        NextQuestion();
        await SessionReady();
        Check("mix-ups: Next question ends the comparison", _side == null && _session != null);
        EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);

        // ---- The same mix-up again: said under the verdict. Then a bone with no scan: both on the whole skeleton.
        StudyOptions again = BoneOnly();
        again.Regions.Add(asked);
        StartStudySession(again, "Mix-ups test again");
        await SessionReady();
        bool sameBone = _session?.Current?.RightId == asked;
        SessionName(named);
        await Frames(2);
        string madeBefore = _sessionMixUp.Visible ? _sessionMixUp.Text : "";
        Check($"mix-ups: made again, the line under the verdict says so ('{madeBefore}')",
            sameBone && madeBefore == StudyMixUps.MadeBefore(pack, named, asked, 1) && madeBefore.StartsWith("A mix-up you have made once before: "));
        EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);
        StartStudySession(again, "Mix-ups test, no scan");
        await SessionReady();
        SessionName(noScan);
        await Frames(2);
        _sessionCompare.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        if (pack.Skeleton != null)
        {
            string askedBone = _session?.Current?.BoneId ?? "";
            string namedBone = pack.Bones.First(b => StudyKeys.BoneOf(b) == noScan).Id;
            for (int i = 0; i < 60 * 60 && _side?.Figure is { HasShapes: false }; i++) await Frames(1);
            await Frames(4);
            Check($"mix-ups: with no scan of the bone named (the {noScan}), Compare shows both on the whole skeleton on the right: the bone asked about teal, the one named amber; a map, not bone",
                _side is { Figure: { } figure, FromMiss: true } && figure.HasShapes && figure.ColourNow(askedBone) == SkeletonLook.Teal && figure.ColourNow(namedBone) == SkeletonLook.Shaky
                && _sideRightWords!.Text.Contains("no scan or model yet") && !_sideLink!.Visible && _specimenOnShow != null);
            await Snapshot("study-s6-compare-map");
        }
        else Check("mix-ups: with no scan of the bone named and no whole skeleton, Compare says there is nothing to compare with", _side == null && _lastNotice.Contains("no scan or model yet"));
        EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);
        Check("mix-ups: ending the session ends the comparison", _side == null);

        // ---- The Study panel: Most often mixed up, and the ready-made session My mix-ups.
        RefreshStudy();
        await StudyCounted();
        string most = StudyMixUps.MostOften(pack, _studyProgress);
        int pairs = StudyMixUps.Pairs(_studyProgress).Count;
        int readyAt = _studyReadyMade.FindIndex(s => s.Options.Order == SessionOrder.MixUps);
        Button? readyRow = readyAt >= 0 ? panel.SessionAt(readyAt) : null;
        Check($"mix-ups: the Study panel says what is most often mixed up ('{panel.MixedUpText}'); the ready-made My mix-ups says how many pairs it asks ('{readyRow?.GetNode<Label>("Lines/Line").Text}') and is ready",
            panel.MixedUpText == most && most.Length > 0 && readyRow is { Disabled: false } && readyRow.GetNode<Label>("Lines/Line").Text == "the bones I take for each other, back to back · " + StudyMixUps.PairsInWords(pairs)
            && pairs >= 2);

        // ---- Your results' My mix-ups.
        OpenStudyResults();
        await Frames(3);
        ShowResultsTab(true);
        await Frames(3);
        List<MixUpRow> rows = StudyMixUps.Rows(pack, _studyProgress);
        TreeItem? firstRow = _mixUpsTree?.GetRoot()?.GetFirstChild();
        Check($"mix-ups: Your results has a My mix-ups tab beside Everything asked: each mix-up (you chose, for, times, last, Compare), most often first ({rows.Count}); the first chosen and lit on the map",
            _resultsTabMixUps is { ButtonPressed: true } && _resultsTabEverything is { ButtonPressed: false } && _resultsMixUps!.IsVisibleInTree() && !_resultsEverything!.Visible
            && _mixUpsTree!.GetRoot().GetChildCount() == rows.Count && firstRow != null && firstRow.GetText(0) == rows[0].ChoseName && firstRow.GetText(1) == rows[0].ForName
            && firstRow.GetText(4) == "Compare" && _mixUpChosen == (rows[0].Chose, rows[0].For)
            && MixUpsMapColour(pack.Bones.First(b => StudyKeys.BoneOf(b) == rows[0].For).Id) == SkeletonLook.Teal
            && MixUpsMapColour(pack.Bones.First(b => StudyKeys.BoneOf(b) == rows[0].Chose).Id) == SkeletonLook.Shaky
            && _resultsLegend!.Text == MixUpsLegendText && _mixUpsStudy is { Disabled: false });
        await Snapshot("study-s6-mixups");
        string onMap = pack.Bones.First(b => StudyKeys.BoneOf(b) == asked).Id;
        ChooseResultsBone(onMap);
        await Frames(2);
        int alone = _mixUpsTree!.GetRoot().GetChildCount();
        ChooseResultsBone(onMap);
        await Frames(2);
        Check($"mix-ups: a click on a bone of the map keeps its pairs alone ({alone}); again, every pair",
            alone == rows.Count(r => r.Chose == asked || r.For == asked) && _mixUpsTree.GetRoot().GetChildCount() == rows.Count);
        ShowResultsTab(false);
        await Frames(2);
        Check("mix-ups: back on Everything asked, the map shows how well each bone is known again",
            _resultsEverything!.Visible && !_resultsMixUps!.Visible && _resultsLegend!.Text != MixUpsLegendText);
        ShowResultsTab(true);
        await Frames(2);
        // Compare from the list: the two side by side, the results stepping aside.
        MixUpRow both = rows.FirstOrDefault(r => ScanOfStem(r.Chose) != null && ScanOfStem(r.For) != null) ?? rows[0];
        CompareMixUp(both.Chose, both.For);
        for (int i = 0; i < 600 && (ScanIsLoading || _side == null); i++) await Frames(1);
        for (int i = 0; i < 60 * 60 && _side?.Held is { IsReady: false, Problem.Length: 0 }; i++) await Frames(1);
        await Settled();
        Check("mix-ups: Compare on a pair shows a scan of the bone it was in the view and the bone chosen beside it, side by side; Your results steps aside",
            _resultsWindow?.Visible == false && _side != null && _sideLeftTag!.Text == "It was" && _sideRightTag!.Text == "You chose"
            && _specimenOnShow != null && StudyKeys.BoneOf(pack.BoneById(_specimenOnShow.Bone)!) == both.For);
        EndSideBySide();
        await Frames(2);

        // ---- Study these pairs now: each pair back to back.
        OpenStudyResults();
        await Frames(2);
        ShowResultsTab(true);
        await Frames(2);
        _mixUpsStudy!.EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        List<string> order = _session?.Questions.Select(q => q.RightId).ToList() ?? new List<string>();
        Check($"mix-ups: Study these pairs now starts My mix-ups: which bone is this, each pair back to back ({string.Join(", ", order)})",
            _session != null && _sessionOptions.Order == SessionOrder.MixUps && order.Count > 0 && _session.Questions.All(q => q.Kind == QuestionKind.NameBone)
            && order.Distinct().Count() == order.Count && order.All(scanned.Contains) && _resultsWindow?.Visible == false);
        EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        // Your results as the checks after these expect it: on Everything asked, no pair or bone chosen.
        ShowResultsTab(false);
        _mixUpChosen = null;
        _mixUpsBone = "";
        _resultsWindow?.Hide();
        await Frames(2);
        Check("mix-ups: none of this reached the person's own results: the test's results stay in its own folder", mixUpsBefore == 0 || _studyFolderOverride != null);
    }
}
