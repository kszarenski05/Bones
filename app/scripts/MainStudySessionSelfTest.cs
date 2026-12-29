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
/// The self-test of the study mode's Stage 3, a session. It runs after
/// everything else, as it shows one scan after another; everything it keeps
/// goes to a folder of its own, and "today" is a day of its own.
/// </summary>
public partial class Main
{
    /// <summary>Wait until the session asked for is made and its question's scan is on show (or it turned out there is nothing to ask).</summary>
    private async Task SessionReady()
    {
        for (int i = 0; i < 2400 && (_sessionBuilding != null || _sessionWaitsForScan); i++) await Frames(1);
        await Frames(2);
    }

    /// <summary>Answer the question on show, rightly or not, the way it is asked.</summary>
    private void SessionTestAnswer(bool right)
    {
        Question question = _session!.Current!;
        if (question.SideAsked) _sessionSide = right ? question.SideWanted : null;
        if (question.Kind == QuestionKind.FindFeature) AnswerSessionSpot(right ? 0 : _subjectRadius * 10);
        else if (_sessionChoices.Count > 0) _sessionChoices[right ? question.Correct : (question.Correct + 1) % _sessionChoices.Count].EmitSignal(BaseButton.SignalName.Pressed);
        else if (_sessionTree != null) SessionName(right ? question.RightId : _sessionNames.First(n => n.Id != question.RightId).Id);
        else SessionTyped(right ? question.Answer : "zzzz");
    }

    private async Task SessionSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null || _studyPanel == null || _sessionPage == null)
        {
            Check("session: a collection is open and the Study panel is built", false);
            return;
        }
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-session-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        (string? folderWas, string? dayWas) = (_studyFolderOverride, _studyDayOverride);
        try
        {
            _studyFolderOverride = folder;
            _studyDayOverride = "2026-12-05";
            _studyReadyMadeOverride = Path.Combine(PackLocator.PacksDirectory(), "human-adult");
            _studyLoaded = false;
            _studyReview = null;
            _sessionSeedOverride = 7;
            _sessionClockOverride = 1000;
            await SessionSelfTestBody(Check);
            // Compare after a miss and My mix-ups (Stage 9, page S6), in the same results folder.
            await MixUpsSelfTest(Check);
        }
        finally
        {
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            _resultsWindow?.Hide();
            _sessionSeedOverride = null;
            _sessionClockOverride = null;
            _sessionOver = null;
            _sessionOverRecord = null;
            _studyFolderOverride = folderWas;
            _studyDayOverride = dayWas;
            _studyReadyMadeOverride = null;
            _studyLoaded = false;
            _studyReview = null;
            _studyStale = true;
            StartLeftAsStarted();
            await Frames(2);
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    private async Task SessionSelfTestBody(System.Action<string, bool> Check)
    {
        ContentPack pack = _pack!;
        StudyPanel panel = _studyPanel!;
        LoadStudyFiles();
        SetLeftShown(LeftStudy, true);
        RefreshStudy();
        await StudyCounted();
        bool rightFolded = _rightDock.Collapsed;
        SavedSession quick = _studyReadyMade[0];

        // ---- A session's line on the Study panel starts it.
        bool lines = panel.SessionAt(0) is { Disabled: false } && panel.ReviewButton is { Disabled: false };
        panel.SessionAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        StudySession? session = _session;
        Question? firstQuestion = session?.Current;
        string scanName = firstQuestion == null ? "" : pack.BoneName(pack.Bones.First(b => b.Id == firstQuestion.BoneId));
        int planned = session?.Count ?? 0;
        bool started = session != null && firstQuestion != null && planned == System.Math.Min(10, StudyPlanner.Count(pack, ReadStudyScans(StudyScanSources()), quick.Options, new StudyProgress()).Available)
            && _sessionPage!.IsVisibleInTree() && !panel.IsVisibleInTree() && _leftDock.Title == "Study" && _leftDock.Subtitle.Text == "· " + quick.Name
            && _sessionCount.Text == $"Question 1 of {planned}" && _sessionScore.Text == "0 right so far" && _studyFile.Last?.ToText() == SessionOptionsFor(quick.Options).ToText()
            // ASKED IN THIS SESSION is for a session that asks from the facts (S7-ask), not this one.
            && !_sessionAsked.Visible;
        bool hidden = _rightDock.Collapsed && _titleLabel.Text.StartsWith($"Question 1 of {planned} · ") && !_titleLabel.Text.Contains(scanName[..System.Math.Min(5, scanName.Length)])
            && _specimenOnShow?.Id == firstQuestion?.SpecimenId && _statusLabel.Text == "" && _leftRail.ButtonAt(LeftSkeleton).Modulate.A < 0.5f && !_annotationLayer.LastEntries.Any();
        RailPressed(LeftSkeleton);
        await Frames(2);
        bool stays = StudyShown && _sessionPage!.IsVisibleInTree() && _session == session;
        Check($"session: a session's line on the Study panel starts it: the question is in the panel (\"{_sessionPrompt.Text}\", {_sessionCount.Text}), the scan's name, details and marks are hidden, the right edge folded, the other pages kept away "
            + $"(lines {lines}, started {started}, hidden {hidden}, stays {stays})", lines && started && hidden && stays);
        await Snapshot("study-7-question");

        // ---- Every question answered as it is asked: the second one wrongly, the rest rightly.
        int answered = 0, rightOnes = 0;
        bool marksRight = true, marksWrong = false, sawAgain = false, sawFeature = false, sawFind = false, namesBack = true, pictured = false, namedOnBone = true;
        for (int guard = 0; guard < 60 && _session is { IsOver: false } now; guard++)
        {
            await SessionReady();
            Question question = now.Current!;
            if (question.Repeat) sawAgain |= _sessionCount.Text.EndsWith("· again");
            if (question.Kind == QuestionKind.NameFeature) sawFeature |= _annotationLayer.ShowAnyway?.SetEquals(question.FeatureIds) == true && !_annotationLayer.LastEntries.Any();
            if (question.Kind == QuestionKind.FindFeature) sawFind |= _sessionNamed.Visible && _sessionNamed.Text == question.Answer && _annotationLayer.ShowAnyway == null && _titleLabel.Text.EndsWith("Find it: click on the bone");
            bool right = answered != 1;
            SessionTestAnswer(right);
            await Frames(2);
            answered++;
            if (!question.Repeat && right) rightOnes++;
            StudyAnswer? last = now.LastAnswer;
            string title = pack.BoneName(pack.Bones.First(b => b.Id == question.BoneId));
            namesBack &= now.Answered && _titleLabel.Text == _subjectLabel.Split('\n')[0] && _titleLabel.Text.Length > 0 && !_titleLabel.Text.StartsWith("Question") && title.Length > 0;
            if (right) marksRight &= last is { Right: true } && _sessionFeedback.Visible && _sessionVerdict.Text == "Right." && !_sessionHelp.Visible;
            else
            {
                marksWrong = last is { Right: false } && _sessionVerdict.Text.StartsWith("Not quite") && _sessionNext.IsVisibleInTree()
                    && (_sessionChoices.Count == 0 || (_sessionChoices[question.Correct].Text.EndsWith("✓") && _sessionChoices.Any(c => c.Text.EndsWith("· your answer"))));
                await Snapshot("study-8-answered-not-quite");
            }
            if (question.Kind is QuestionKind.NameFeature or QuestionKind.FindFeature) namedOnBone &= _annotationLayer.LastEntries.Any() && _annotationLayer.ShowAnyway?.SetEquals(question.FeatureIds) == true;
            if (!pictured && right && question.Kind == QuestionKind.NameFeature)
            {
                pictured = true;
                await Frames(3);
                await Snapshot("study-9-feature-answered");
            }
            _sessionNext.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
        }
        StudyProgress kept = StudyProgress.Load(StudyResultsPath(), out _);
        bool over = _session == null && _sessionOver != null && _sessionOverRecord is { Name: "Quick 10" } record && record.Asked == planned && record.Right == rightOnes && rightOnes == planned - 1
            && kept.Sessions.Count == 1 && kept.Sessions[0].Right == rightOnes && kept.Items.Count > 0;
        Check($"session: each question is answered the way it was planned (the marked feature drawn without its name {sawFeature}; a feature found by a click {sawFind}); "
            + $"a right answer says so and a wrong one says what it is, the scan's name back once answered and the feature named on the bone ({marksRight}, {marksWrong}, {namesBack}, {namedOnBone}); a missed one is asked again ({sawAgain}); "
            + $"at the end the results are kept ({answered} answers, {rightOnes} of {planned} right; over {over})",
            sawFeature && sawFind && marksRight && marksWrong && namesBack && namedOnBone && sawAgain && over);

        // ---- Stage 4, the end of a session: the score, the marks as counts, what was missed with Show it, today, and the three ways on.
        StudyAnswer? missedOne = _sessionOver?.MissedForTheEnd().FirstOrDefault();
        bool endShown = _sessionEndOn && _sessionEndPage!.IsVisibleInTree() && !panel.IsVisibleInTree() && !_sessionPage!.Visible && _rightDock.Collapsed && _leftDock.Subtitle.Text == "· Quick 10"
            && _sessionEndScore!.Text == $"{rightOnes} of {planned}" && _sessionEndWords!.Text == "right this session · Quick 10" && _sessionEndCounts!.Text == $"{rightOnes} right   ·   0 close   ·   1 wrong"
            && _leftRail.ButtonAt(LeftSkeleton).Modulate.A > 0.9f && !_titleLabel.Text.StartsWith("Question") && _annotationLayer.ShowAnyway == null && !_annotationLayer.LastEntries.Any();
        bool endLines = missedOne != null && _sessionEndLines.Count == 1 && _sessionEndLines[0].Group == "Missed" && _sessionEndLines[0].Answer == missedOne && _sessionEndLines[0].ShowIt.Text == "Show it"
            && EveryNodeUnder(_sessionEndPage!).OfType<Label>().Any(l => l.Text == "MISSED (1)") && EveryNodeUnder(_sessionEndPage!).OfType<Label>().Any(l => l.Name == "You" && l.Text.StartsWith("· you c"));
        bool endToday = _sessionEndToday is { } todayWords && todayWords.Text.StartsWith("Due   ") && !todayWords.Text.Contains("Goal") && todayWords.Text.EndsWith("tomorrow")
            && _sessionEndAgain is { Disabled: false } && _sessionEndNew is { Disabled: false } && _sessionEndBack is { Disabled: false } && _sessionEndKept!.Text.StartsWith("Kept on this computer");
        await Snapshot("study-14-end");
        if (missedOne != null) _sessionEndLines[0].ShowIt.EmitSignal(BaseButton.SignalName.Pressed);
        for (int wait = 0; wait < 2400 && _sessionShowWanted != null; wait++) await Frames(1);
        await Frames(30);
        bool shownIt = missedOne != null && _sessionShown == missedOne && _specimenOnShow?.Id == missedOne.Question.SpecimenId && _sessionEndLines[0].ShowIt.Text == "On show" && _sessionEndOn && _rightDock.Collapsed
            && !_titleLabel.Text.StartsWith("Question") && _titleLabel.Text.Length > 0
            && (missedOne.Question.FeatureIds.Count == 0 ? !_annotationLayer.LastEntries.Any()
                : _annotationLayer.ShowAnyway?.SetEquals(missedOne.Question.FeatureIds) == true && _labels.Entries.Any(e => !e.Minor && e.Text.StartsWith(missedOne.Question.Answer)));
        await Snapshot("study-15-end-show-it");
        Check($"session end: when a session ends the Study panel shows how it went: the score, the marks as counts, what was missed with what you did, today's due (no goal while none is set), and the three ways on; "
            + $"the right edge stays folded and the names are back; Show it opens the missed answer's scan with its mark named (shown {endShown}, lines {endLines}, today {endToday}, Show it {shownIt})",
            endShown && endLines && endToday && shownIt);

        // ---- See them all…: everything asked, in a window of its own, sorted by a click on a title.
        bool seeReady = false, resultsListed = false, resultsSorted = false;
        RefreshStudy();
        seeReady = panel.SeeAllButton is { Disabled: false } && panel.SeeAllButton.TooltipText.StartsWith("Everything you have been asked");
        panel.SeeAllButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        if (_resultsWindow is { Visible: true } && _resultsTree?.GetRoot() is { } resultsRoot)
        {
            int things = kept.Items.Count(i => i.Value.Asked > 0);
            resultsListed = resultsRoot.GetChildCount() == things && things > 0 && _resultsSummary!.Text.StartsWith($"{things} things asked · ") && resultsRoot.GetChild(0).GetText(0).Length > 0
                && resultsRoot.GetChildren().Any(item => item.GetText(5) == "today" || item.GetText(5).Length > 0) && _resultsTree.GetColumnTitle(0) == "What";
            SortStudyResults(2);
            SortStudyResults(2);
            List<int> askedColumn = _resultsTree.GetRoot().GetChildren().Select(item => int.Parse(item.GetText(2))).ToList();
            resultsSorted = _resultsTree.GetColumnTitle(2) == "Asked  ▾" && askedColumn.SequenceEqual(askedColumn.OrderByDescending(n => n)) && _resultsTree.GetRoot().GetChildCount() == things;
            await Snapshot("study-16-results");
        }
        _resultsWindow?.Hide();
        Check($"study: See them all… opens everything asked so far in a window of its own: what, how it was asked, how often and how often right, when last, when due, how well remembered; a click on a title sorts by it "
            + $"(ready {seeReady}, listed {resultsListed}, sorted {resultsSorted})", seeReady && resultsListed && resultsSorted);

        // ---- Ask the missed ones again, then Back to the collection puts the window as it was.
        _sessionEndAgain!.EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        bool againStarted = _session is { Count: 1 } againSession && againSession.Current?.Key == missedOne?.Question.Key && !_sessionEndOn && _rightDock.Collapsed && _sessionPage!.IsVisibleInTree() && !_sessionEndPage!.Visible
            && _sessionCount.Text == "Question 1 of 1";
        if (_session != null) SessionTestAnswer(true);
        await Frames(2);
        bool finishWord = _sessionNext.Text == "Finish ›";
        _sessionNext.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool cleanEnd = _session == null && _sessionEndOn && _sessionEndScore!.Text == "1 of 1" && _sessionEndLines.Count == 0 && _sessionEndAgain is { Disabled: true }
            && EveryNodeUnder(_sessionEndPage!).OfType<Label>().Any(l => l.Text == "Nothing missed.");
        bool escapeTaken = StudyKey(new InputEventKey { Pressed = true, Keycode = Key.Escape });
        await Frames(3);
        bool back = escapeTaken && !_sessionEndOn && _rightDock.Collapsed == rightFolded && panel.IsVisibleInTree() && !_sessionPage!.Visible && !_sessionEndPage!.Visible && _leftDock.Subtitle.Text == ""
            && _annotationLayer.ShowAnyway == null && !_labels.Fixed && panel.LastText.StartsWith("1 of 1") && panel.Words.Sessions.Any(s => s.Id == "last" && s.Ready)
            && StudyProgress.Load(StudyResultsPath(), out _).Sessions.Count == 2;
        Check($"session end: Ask the missed ones again starts a session of what was missed, asked the same way; with nothing missed the end says so; Escape (Back to the collection) puts the window as it was before the session "
            + $"(again {againStarted}, Finish {finishWord}, clean {cleanEnd}, back {back})", againStarted && finishWord && cleanEnd && back);

        // ---- Every bone to choose from: the outline folded, typing keeps what matches, Enter answers with the first.
        StudyOptions every = new() { Length = 0, CountResults = false };
        foreach (StudyKind kind in StudyKinds.All) every.Choice(kind.Id).On = kind.Id == StudyKinds.Bone;
        every.Choice(StudyKinds.Bone).Answer = AnswerMode.EveryName;
        StartStudySession(every, "Every bone");
        await SessionReady();
        Question listed = _session!.Current!;
        int tops = _sessionTree?.GetRoot().GetChildCount() ?? -1;
        bool folded = _sessionTree != null && tops == pack.RootGroups().Count(g => g.Id != PlanSetsRow) && _sessionTree.GetRoot().GetChildren().All(item => item.Collapsed) && _sessionWords.Text.Contains("open the outline")
            && _sessionAnswerButton.Text == "Answer" && _sessionChoices.Count == 0;
        _sessionBox!.Text = listed.Answer;
        _sessionBox.EmitSignal(LineEdit.SignalName.TextChanged, listed.Answer);
        bool filtered = FirstSessionName() == listed.RightId && _sessionTree!.GetRoot().GetChildren().All(item => !item.Collapsed) && _sessionTree.GetRoot().GetChildCount() <= tops;
        _sessionBox.EmitSignal(LineEdit.SignalName.TextSubmitted, listed.Answer);
        await Frames(2);
        bool sawList = folded && filtered && _session.LastAnswer is { Right: true } && _sessionVerdict.Text == "Right.";
        _sessionEnd.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        Check($"session: Which bone is this, answered from every bone: the skeleton's outline, folded; typing keeps what matches and opens it; Enter answers with the first (folded {folded}, filtered {filtered}, answered {sawList})", sawList);

        // ---- Typed answers, a hint, how sure, I don't know, Skip, the time running out, End the session; practice keeps nothing.
        StudyOptions typed = new() { Length = 0, AskSure = true, Hints = HintKind.FirstLetter, SecondsPerQuestion = 30, CountResults = false, Turning = Turning.Fixed };
        foreach (StudyKind kind in StudyKinds.All) typed.Choice(kind.Id).On = kind.Id == StudyKinds.Bone;
        typed.Choice(StudyKinds.Bone).Answer = AnswerMode.Typed;
        StartStudySession(typed, "Typed practice");
        await SessionReady();
        session = _session;
        // A name whose first word is long enough to carry a slip: a shorter one is left for the end.
        for (int tries = 0; tries < 4 && session!.Current!.Answer.Split(' ')[0].Length < 7; tries++)
        {
            _sessionSkip.EmitSignal(BaseButton.SignalName.Pressed);
            await SessionReady();
        }
        Question q1 = session!.Current!;
        bool box = _sessionBox != null && _sessionTree == null && _sessionChoices.Count == 0 && StudyViewFixed && _sessionHintButton.Visible && _sessionScore.Text.EndsWith("0:30");
        _sessionHintButton.EmitSignal(BaseButton.SignalName.Pressed);
        bool hinted = _sessionHintLabel.Visible && _sessionHintLabel.Text == "Hint: " + q1.Hint && q1.Hint.Length > 0 && session.HintUsed && !_sessionHintButton.Visible;
        // The right name with its third letter doubled: a slip, accepted under Close and pointed out.
        _sessionBox!.Text = q1.Answer[..3] + q1.Answer[2] + q1.Answer[3..];
        _sessionBox.EmitSignal(LineEdit.SignalName.TextSubmitted, _sessionBox.Text);
        await Frames(2);
        bool asksSure = !session.Answered && _sessionPending != null && _sessionSureBox.Visible && !_sessionFeedback.Visible && _sessionKeys.Text.StartsWith("S, T, G");
        bool keyTaken = StudyKey(new InputEventKey { Pressed = true, Keycode = Key.S });
        await Frames(2);
        StudyAnswer? slip = session.LastAnswer;
        bool slipped = keyTaken && session.Answered && slip is { Right: true, Sure: Sureness.Sure, HintUsed: true } && slip.Advice.Length > 0 && _sessionVerdict.Text == "Right, with a slip."
            && _sessionAdvice.Visible && _sessionAdvice.Text == slip.Advice && !_sessionSureBox.Visible && !StudyViewFixed;
        await Snapshot("study-10-typed-slip");
        StudyKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
        await SessionReady();
        Question q2 = session.Current!;
        _sessionGiveUp.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool gaveUp = session.LastAnswer is { GaveUp: true, Right: false } && _sessionVerdict.Text.StartsWith("It is ") && q2 != q1;
        _sessionNext.EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        Question q3 = session.Current!;
        int countBefore = session.Count;
        bool canSkip = _sessionSkip.Visible == session.Index < session.Count - 1;
        _sessionSkip.EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        bool skipped = !_sessionSkip.Visible || (session.Current != q3 && session.Questions[^1] == q3 && session.Count == countBefore);
        _sessionClockOverride += 31;
        await Frames(3);
        bool timedOut = session.LastAnswer is { TimedOut: true, Right: false } && session.Answered && _sessionVerdict.Text.StartsWith("The time ran out");
        int sessionsKept = StudyProgress.Load(StudyResultsPath(), out _).Sessions.Count;
        _sessionEnd.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool ended = _session == null && _sessionOverRecord is { Name: "Typed practice", Asked: 3, Right: 1 } && StudyProgress.Load(StudyResultsPath(), out _).Sessions.Count == sessionsKept && sessionsKept == 2
            && _sessionEndOn && _sessionEndKept!.Text == "Practice: nothing was kept." && _sessionEndWords!.Text.EndsWith("· practice")
            && _sessionEndLines.Count(l => l.Group == "Slips") == 1 && _sessionEndLines.Count(l => l.Group == "Missed") == 2 && _sessionEndCounts!.Text == "0 right   ·   1 close   ·   2 wrong"
            && EveryNodeUnder(_sessionEndPage!).OfType<Label>().Count(l => l.Name == "You" && (l.Text.StartsWith("· you typed “") || l.Text == "· you asked to be shown" || l.Text == "· the time ran out")) == 3;
        await Snapshot("study-17-end-slip");
        Check($"session: a typed answer with a slip is right and its spelling pointed out, after the hint and How sure (the key S); I don't know shows the answer; Skip leaves a question for the end; the time runs out; "
            + $"End the session keeps what was answered, and practice keeps nothing (box {box}, hint {hinted}, sure {asksSure}, slip {slipped}, gave up {gaveUp}, skip {canSkip} {skipped}, time {timedOut}, ended {ended})",
            box && hinted && asksSure && slipped && gaveUp && canSkip && skipped && timedOut && ended);

        // ---- An exam: nothing is said until the end; Escape ends it. The planner's Start starts a session too.
        OpenPlan();
        await PlanCounted();
        _planOptions = new StudyOptions { Length = 3, AnswersAtEnd = true, CountResults = false };
        foreach (StudyKind kind in StudyKinds.All) _planOptions.Choice(kind.Id).On = kind.Id == StudyKinds.Bone;
        _planOptions.Choice(StudyKinds.Bone).Answer = AnswerMode.Choices;
        PlanChanged();
        await PlanCounted();
        bool startLive = _planStartButton is { Disabled: false };
        _planStartButton.EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        session = _session;
        bool fromPlan = session is { Count: 3 } && !_planOpen && _centreColumn.Visible && _leftDock.Subtitle.Text == "· A session of your own" && _sessionChoices.Count == 4 && _sessionScore.Text == "exam: marked at the end";
        SessionTestAnswer(false);
        await SessionReady();
        bool silent = session is { Index: 1, Answered: false } && !_sessionFeedback.Visible && _titleLabel.Text.StartsWith("Question 2 of 3 · ") && session.Answers.Count == 1 && !session.Answers[0].Right;
        bool key = session != null && StudyKey(new InputEventKey { Pressed = true, Keycode = (Key)((long)Key.Key1 + session.Current!.Correct) });
        await SessionReady();
        bool byKey = key && session is { Index: 2 } && session.Answers.Count == 2 && session.Answers[1].Right;
        StudyKey(new InputEventKey { Pressed = true, Keycode = Key.Escape });
        await Frames(3);
        bool escaped = _session == null && _sessionOverRecord is { Asked: 2, Right: 1, Exam: true } && _sessionEndOn && _sessionEndWords!.Text.Contains("· an exam") && _sessionEndLines.Count == 1;
        Check($"session: the planner's Start starts a session of these choices; in an exam nothing is said after an answer and the scan stays unnamed; the keys 1 to 4 answer; Escape ends the session "
            + $"(Start {startLive}, from the planner {fromPlan}, silent {silent}, key {byKey}, Escape {escaped})", startLive && fromPlan && silent && byKey && escaped);

        // ---- The stage's second part: a close view of a part, kept close; the surface as planned; This scan › kept out of the model's menu.
        SurfaceMode surfaceWas = _surfaceMode;
        StudyOptions closeUp = new() { Length = 2, CountResults = false, Surface = SurfaceLook.Plain };
        foreach (StudyKind kind in StudyKinds.All) closeUp.Choice(kind.Id).On = kind.Id == StudyKinds.Part;
        closeUp.Choice(StudyKinds.Bone).Answer = AnswerMode.Choices;
        StartStudySession(closeUp, "Close views");
        await SessionReady();
        session = _session;
        Question? partQuestion = session?.Current;
        float partAcross = (float)(partQuestion?.Part?.Share ?? 0) * 2f * _rig.SubjectRadius;
        float partDistance = partAcross / (2f * Mathf.Tan(Mathf.DegToRad(_rig.Camera.Fov * 0.5f)));
        bool partShown = partQuestion is { Kind: QuestionKind.PartOfBone, Part: not null } && _sessionPart is { } closeView && Mathf.Abs(_rig.DistanceGoal - partDistance) < partDistance * 0.001f
            && _rig.PivotGoal.DistanceTo(closeView.Spot) < _rig.SubjectRadius * 0.001f && _sessionWords.Text.StartsWith("A close view of one part") && _sessionChoices.Count == 4 && _sessionPrompt.Text.EndsWith("part of?");
        bool plain = _surfaceMode == SurfaceMode.PlainBone && _sessionSurfaceBefore == surfaceWas && LayoutNow().GetValue("display", "surface", -1).AsInt32() == (int)surfaceWas;
        bool menuHides = ModelLines().All(l => l.Id != BarSubThisScan) && ModelLines().Any(l => l.Id == BarSubView);
        _rig.ZoomBy(6f);
        _rig.PanBy(new Vector2(240f, 60f));
        await Frames(3);
        bool keptClose = _sessionPart is { } still && _rig.DistanceGoal <= still.Farthest * 1.001f && _rig.Distance <= still.Farthest * 1.001f && _rig.IsCentred && _rig.PivotGoal.DistanceTo(still.Spot) < _rig.SubjectRadius * 0.001f;
        _rig.ZoomBy(0.5f);
        await Frames(3);
        bool closer = _rig.DistanceGoal < partDistance * 0.6f;
        await Frames(20);
        await Snapshot("study-11-part");
        if (session != null && partQuestion != null) SessionTestAnswer(true);
        await Frames(3);
        bool drewBack = session is { Answered: true } && _sessionPart == null && _rig.DistanceGoal > partDistance * 1.5f && _sessionVerdict.Text == "Right." && ModelLines().Any(l => l.Id == BarSubThisScan);
        _sessionEnd.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool surfaceBack = _session == null && _surfaceMode == surfaceWas && _sessionSurfaceBefore == null;
        Check($"session: Which bone is this part of shows a close view of one part, which can be turned and brought closer but stays on its spot and that close until answered, then draws back; "
            + $"Surface: Plain shows the scan plain for the session and the person's own surface is kept and put back; This scan › is out of the model's menu until the question is answered "
            + $"(shown {partShown}, plain {plain}, menu {menuHides}, kept close {keptClose}, closer {closer}, drew back {drewBack}, surface back {surfaceBack})",
            partShown && plain && menuHides && keptClose && closer && drewBack && surfaceBack);

        // ---- A section through the scan, seen face on and held so until answered; taken away as the question is left.
        StudyOptions cuts = new() { Length = 2, CountResults = false };
        foreach (StudyKind kind in StudyKinds.All) cuts.Choice(kind.Id).On = kind.Id == StudyKinds.Section;
        StartStudySession(cuts, "Sections");
        await SessionReady();
        session = _session;
        Question? cutQuestion = session?.Current;
        Vector3 cutFace = _section == null || _subject == null ? Vector3.Zero : (_subject.GlobalTransform.Basis * new Vector3((float)_section.Axis[0], (float)_section.Axis[1], (float)_section.Axis[2])).Normalized();
        bool cutShown = cutQuestion is { Kind: QuestionKind.SectionOfBone, Cut: not null } && _section is { KeepBeyond: false, IsSlab: false } && _sessionCut && FillsThroughTheCut && StudyViewFixed && _sessionHold != null
            && (_sectionHandle == null || !_sectionHandle.Visible) && !_sectionBox.Visible && new Basis(_rig.OrientationGoal).Z.Dot(cutFace) > 0.999f && _sessionWords.Text.StartsWith("The scan cut through, seen face on") && _sessionPrompt.Text.EndsWith("slice from?");
        Quaternion heldTurn = _sessionHold?.Turn ?? Quaternion.Identity;
        _rig.TurnBy(0.8f, 0.3f, 0f);
        _rig.ZoomBy(3f);
        await Frames(3);
        bool heldSo = _sessionHold is { } holding && _rig.Orientation == heldTurn && Mathf.Abs(_rig.Distance - holding.Distance) < holding.Distance * 0.001f;
        await Frames(20);
        await Snapshot("study-12-section");
        if (session != null && cutQuestion != null) SessionTestAnswer(true);
        await Frames(3);
        bool cutAnswered = session is { Answered: true } && !StudyViewFixed && _sessionHold == null && _section != null;
        bool anotherLeft = session is { Count: > 1 };
        _sessionNext.EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        bool nextCut = !anotherLeft || (_session?.Current is { Kind: QuestionKind.SectionOfBone } && _session.Current != cutQuestion && _sessionCut && _section != null);
        if (StudySessionOn) EndStudySession();
        await Frames(3);
        bool cutGone = _session == null && _section == null && !_sessionCut;
        Check($"session: Which bone is this slice from cuts the scan through, the face filled and seen face on with no handle, and holds the view so until answered; the cut goes as the question is left "
            + $"(shown {cutShown}, held {heldSo}, answered {cutAnswered}, the next {nextCut}, gone {cutGone})", cutShown && heldSo && cutAnswered && nextCut && cutGone);

        // ---- From any angle the view is rolled too; a click that missed is drawn beside the feature, whose name shows on the bone.
        StudyOptions finds = new() { Length = 1, CountResults = false, Start = StartView.AnyAngle };
        foreach (StudyKind kind in StudyKinds.All) finds.Choice(kind.Id).On = kind.Id == StudyKinds.Find;
        StartStudySession(finds, "Finds");
        await SessionReady();
        session = _session;
        Question? findQuestion = session?.Current;
        bool rolled = false, clickDrawn = false, namedNow = false;
        if (findQuestion is { Kind: QuestionKind.FindFeature } && _subject != null)
        {
            Vector3 anyFrom = (_subject.GlobalTransform.Basis * SessionVector(findQuestion.Start.Direction)).Normalized();
            Quaternion expected = (new Quaternion(Basis.LookingAt(-anyFrom, Mathf.Abs(anyFrom.Y) > 0.9f ? Vector3.Back : Vector3.Up)) * new Quaternion(Vector3.Back, Mathf.DegToRad((float)findQuestion.Start.Roll))).Normalized();
            Quaternion going = _rig.OrientationGoal;
            rolled = findQuestion.Start is { Way: StartView.AnyAngle, Direction.Length: 3 } && Mathf.Abs(going.Dot(expected)) > 0.99999f;
            // A click on the bone where the view shows it (the middle of the view, or near it), taken as far from the feature.
            await Frames(40);
            float[] somewhere = SessionPoints();
            _sessionSpot = (new Vector3(somewhere[0], somewhere[1], somewhere[2]), Vector3.Up);
            Vector2 middleOfView = _viewArea.GetGlobalRect().GetCenter();
            foreach (Vector2 step in new[] { Vector2.Zero, new Vector2(40f, 0f), new Vector2(-40f, 0f), new Vector2(0f, 40f), new Vector2(0f, -40f), new Vector2(80f, 40f), new Vector2(-80f, -40f) })
                if (TryPickSurface(middleOfView + step, out Vector3 clicked, out Vector3 clickedWay))
                {
                    _sessionSpot = (clicked, clickedWay);
                    break;
                }
            AnswerSessionSpot(_subjectRadius * 10);
            await Frames(60);
            clickDrawn = session!.LastAnswer is { Right: false } && _annotationLayer.LastEntries.Any(e => e.Id == SessionSpotId && e.Text == "Your click") && _sessionVerdict.Text.EndsWith("with your click beside it.");
            namedNow = _labels.Fixed && _labels.Entries.Any(e => !e.Minor && e.OnScreen && e.Text.StartsWith(findQuestion.Answer) && GetViewport().GetVisibleRect().Intersects(e.Box));
            await Snapshot("study-13-find-missed");
        }
        if (StudySessionOn) EndStudySession();
        await Frames(3);
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);
        bool namesFree = !_labels.Fixed && _sessionSpot == null;
        Check($"session: from any angle the scan is rolled about the line of sight as well; after a click that missed, the feature is turned to face the view with its name on the bone and the click drawn beside it; "
            + $"names on the bone take clicks again once the session is over (a find question {findQuestion?.Kind == QuestionKind.FindFeature}, rolled {rolled}, click {clickDrawn}, named {namedNow}, free {namesFree})",
            rolled && clickDrawn && namedNow && namesFree);

        // ---- A scan asked for from outside ends the session; choices that ask nothing say so.
        panel.SessionAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await SessionReady();
        Specimen other = pack.Specimens.First(s => s.Id != _session!.Current!.SpecimenId);
        ShowSpecimen(other.Id);
        await Frames(3);
        bool gaveWay = _session == null && !StudySessionOn && !_sessionEndOn && panel.IsVisibleInTree() && _rightDock.Collapsed == rightFolded;
        StudyOptions none = new() { LeftOut = pack.RootGroups().Select(g => g.Id).ToList() };
        StartStudySession(none, "Nothing");
        await SessionReady();
        bool nothing = _session == null && _lastNotice.StartsWith("Nothing: nothing to ask.");
        List<string> untipped = EveryNodeUnder(_sessionPage!).Concat(EveryNodeUnder(_sessionEndPage!)).Where(n => n is BaseButton or LineEdit).Cast<Control>().Where(c => c.TooltipText.Length == 0).Select(c => c.GetPath().ToString()).ToList();
        Check($"session: a scan asked for from outside ends the session so that it is seen; choices with nothing to ask start nothing and say so; every button of the question has a tooltip "
            + $"(gave way {gaveWay}, nothing {nothing}, {untipped.Count} without)", gaveWay && nothing && untipped.Count == 0);

        // ---- Stage 6, first part: a session on Climb, and the mystery bone.
        await SessionOnBoneSelfTest(Check);
        // ---- Stage 8: exam papers.
        await PaperSelfTest(Check);
    }
}
