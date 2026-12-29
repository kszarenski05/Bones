// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Self-test of the study mode's Stage 7, its first part (S4; D-254,
/// D-255): Rock (the model's menu › View, how it starts and stops), Cover
/// the names (the model's menu › Mark, the strip, On now, Points and
/// notes), and the four lines more in Study settings (Say the names, Voice,
/// Rock the bone, How far it rocks). Run in the model part on the scan on
/// show; everything is put back at its end. The speaker beside a session's
/// answer is checked with the sessions (<see cref="SaySelfTest"/>).
/// </summary>
public partial class Main
{
    private async Task LearnViewerSelfTest(System.Action<string, bool> Check)
    {
        if (_subject == null || _modelPanel.Model == null) return;
        LoadStudyFiles();
        StudySettings settingsBefore = _studyFile.Settings.Copy();
        Quaternion turnBefore = _rig.Orientation;
        bool namesBefore = _modelPanel.ShowNames, spinBefore = _spinButton.ButtonPressed;
        _spinButton.ButtonPressed = false;
        await Frames(3);

        // ---- Rock: a line of the model's menu › View, beside Spin; off as the app starts.
        List<BarLine> view = ViewLines();
        int spinAt = view.FindIndex(l => l.Id == BarSpin), rockAt = view.FindIndex(l => l.Id == BarRock);
        Check($"rock: a line of the model's menu › View under Turning, after Spin and before Spin's direction…, marked new, with its tooltip; off as the app starts (\"{(rockAt >= 0 ? view[rockAt].Text : "")}\")",
            rockAt == spinAt + 1 && view[rockAt] is { Text: "Rock", On: false, Disabled: false, Tag: "new" } && view[rockAt].Tip.Length > 0 && view[rockAt + 1].Id == BarSpinWay
            && !_rockOn && !Rocking && !StateLineNow().Contains("Rocking") && _studyFile.Settings.Rock == RockWhen.Off);

        // ---- Chosen, it rocks at once: the view turns about the screen's upright and nothing else of it changes.
        _spinButton.ButtonPressed = true;
        await Frames(2);
        float distance = _rig.Distance;
        Vector3 centre = _rig.ViewCentre;
        _spinButton.ButtonPressed = false;
        await Frames(2);
        Quaternion start = _rig.Orientation;
        _spinButton.ButtonPressed = true;
        BarChosen(BarRock);
        bool spinGaveWay = _rockOn && !_spinButton.ButtonPressed;
        ulong began = Time.GetTicksMsec();
        for (int i = 0; i < 200000 && System.Math.Abs(_rocking.Offset) < 2.0 && Time.GetTicksMsec() - began < 15000; i++) await Frames(1);
        double offset = _rocking.Offset;
        float turned = Mathf.RadToDeg(start.AngleTo(_rig.Orientation));
        Vector3 upright = _rig.ViewBasis.Y, uprightAtStart = new Basis(start).Y;
        Check($"rock: chosen from the menu it starts at once, Spin giving way to it; the view turns about the screen's upright by as far as the rock has gone ({offset:0.00}° asked, {turned:0.00}° turned), its zoom and its middle untouched; On now says Rocking",
            spinGaveWay && Rocking && System.Math.Abs(offset) >= 2.0 && Mathf.Abs(turned - (float)System.Math.Abs(offset)) < 0.2f && upright.Dot(uprightAtStart) > 0.99999f
            && Mathf.IsEqualApprox(_rig.Distance, distance) && _rig.ViewCentre.DistanceTo(centre) < _subjectRadius * 0.0001f
            && ViewLines().Single(l => l.Id == BarRock).On && StateLineNow().Contains("Rocking"));

        // ---- A touch stops it where it is; it starts again only when the view has been still for two seconds.
        _rig.OrbitBy(new Vector2(40f, 0f));
        Quaternion touchedTo = _rig.Orientation;
        ulong touchedAt = Time.GetTicksMsec();
        await Frames(1);
        bool stopped = !Rocking && _rocking.Offset == 0.0 && _rig.Orientation.Equals(touchedTo) && _rockOn;
        // A drawn run on the build machine draws a frame or less a second: the wait is by the clock, and generous.
        for (int i = 0; i < 400000 && !Rocking && Time.GetTicksMsec() - touchedAt < 20000; i++) await Frames(1);
        ulong waited = Time.GetTicksMsec() - touchedAt;
        _rockHeldOverride = true;
        await Frames(2);
        bool held = !Rocking;
        _rockHeldOverride = false;
        Check($"rock: it stops the moment the view is touched, leaving the view as the touch left it, and starts again once the view has been still for {Bones.Core.Study.Rocking.StillSeconds:0} seconds (waited {waited} ms); a button held on the view stops it too",
            stopped && waited >= 1900 && waited < 20000 && held);

        // ---- Never while something asks for the bone to stay put (a box to zoom to is waited for): it glides back to where it began.
        for (int i = 0; i < 400000 && (!Rocking || System.Math.Abs(_rocking.Offset) < 1.0) && Time.GetTicksMsec() - touchedAt < 60000; i++) await Frames(1);
        Quaternion middle = touchedTo;
        bool wentAgain = Rocking && System.Math.Abs(_rocking.Offset) >= 1.0;
        SetZoomBox(true);
        bool barred = RockBarred && !RockWanted;
        ulong barredAt = Time.GetTicksMsec();
        for (int i = 0; i < 200000 && _rocking.Offset != 0.0 && Time.GetTicksMsec() - barredAt < 15000; i++) await Frames(1);
        bool cameBack = !Rocking && _rocking.Offset == 0.0 && Mathf.RadToDeg(middle.AngleTo(_rig.Orientation)) < 0.2f;
        SetZoomBox(false);
        Check($"rock: while a box to zoom to is waited for it does not rock, and what it had turned is taken back (went again {wentAgain}, barred {barred}, back {cameBack})", wentAgain && barred && cameBack);

        // ---- Spin started takes its place; On now's line puts it back; Study settings' choices rock only while learning or after an answer.
        _spinButton.ButtonPressed = true;
        await Frames(2);
        bool spinTook = !_rockOn && _spinButton.ButtonPressed;
        _spinButton.ButtonPressed = false;
        SetRock(true);
        await Frames(1);
        PutBack("Rocking");
        await Frames(2);
        bool putBack = !_rockOn && !StateLineNow().Contains("Rocking");
        _studyFile.Settings.Rock = RockWhen.LearningAndAnswers;
        bool notByItself = !RockByItself && !RockWanted;
        _studyFile.Settings.Rock = RockWhen.Off;
        RockPutBack();
        Check($"rock: Spin started takes its place; its line under On now stops it; chosen in Study settings it does not rock outside learning and a session's answers (spin {spinTook}, put back {putBack}, by itself {notByItself})",
            spinTook && putBack && notByItself);
        _rig.TurnTo(turnBefore);
        await Frames(2);

        // ---- Cover the names: a line of the model's menu › Mark, under Show names.
        List<BarLine> mark = MarkLines();
        int namesAt = mark.FindIndex(l => l.Id == BarNames), coverAt = mark.FindIndex(l => l.Id == BarCover);
        if (!_modelPanel.ShowNames) _modelPanel.SetShowNames(true);
        await Frames(2);
        List<string> marks = CoverMarks();
        Dictionary<string, string> named = _modelPanel.AllAnnotations().Where(a => marks.Contains(a.Id)).ToDictionary(a => a.Id, a => a.Name.Trim());
        Check($"cover the names: a line of the model's menu › Mark, straight after Show names, marked new, with its tooltip; off as the app starts; the scan on show has marks with names to cover ({marks.Count})",
            coverAt == namesAt + 1 && mark[coverAt] is { Text: "Cover the names", On: false, Tag: "new" } && mark[coverAt].Tip.Length > 0 && !_cover.On && marks.Count >= 2
            && _annotationLayer.Covered == null && (_coverStrip == null || !_coverStrip.Visible));
        if (marks.Count < 2)
        {
            _studyFile.Settings = settingsBefore;
            return;
        }

        // ---- On: every mark's name is a "?" on the bone and "Covered · show" in Points and notes; a strip on the view; a line under On now.
        _modelPanel.Select(marks[0]);
        await Frames(2);
        BarChosen(BarCover);
        await Frames(3);
        List<FeatureLabels.Entry> tags = _annotationLayer.LastEntries.Where(e => !e.Minor && marks.Contains(e.Id)).ToList();
        Rect2 viewRect = _viewArea.GetGlobalRect();
        bool stripUp = _coverStrip is { Visible: true, TopLevel: true } && (_coverCount.Text == CoveredNames.Words(0, marks.Count) || _coverCount.Text == CoveredNames.Words(0, marks.Count, brief: true)) && _coverShowAll is { Disabled: false, Text: "Show all" }
            && _coverAgain is { Disabled: true, Text: "Cover again" } && _coverStop.Text == "×" && new[] { _coverShowAll, _coverAgain, _coverStop }.All(b => b.TooltipText.Length > 0) && _coverStrip.TooltipText.Length > 0
            && (DisplayServer.GetName() == "headless" || viewRect.Encloses(_coverStrip.GetGlobalRect()) && _coverStrip.GetGlobalRect().Position.X - viewRect.Position.X < 40f
                && _coverStrip.GetGlobalRect().Position.Y - viewRect.Position.Y < 40f);
        bool Row(string id, string name, string value) =>
            _modelPanel.RowOf(id) is { } row
            && row.GetNode<Label>("Column/Top/Name").Text == name && (value.Length == 0 ? row.GetNode<Label>("Column/Top/Value").Text != "show" : row.GetNode<Label>("Column/Top/Value").Text == value)
            && (value.Length == 0 || row.TooltipText.StartsWith("Its name is covered"));
        bool covered = _cover.On && tags.Count == marks.Count && tags.All(e => e.Text == AnnotationLayer.CoveredTag && e.Tip.StartsWith("Its name is covered"))
            && marks.All(m => Row(m, "Covered", "show")) && _modelPanel.SelectedId == "";
        Check($"cover the names: switched on, every mark keeps its place and its name is covered (\"?\" on the bone, Covered · show in Points and notes, whose heading says so: \"{_marksPart.Quiet}\"); a covered mark is not left chosen; "
            + $"a strip on the view counts them (\"{_coverCount.Text}\") with Show all, Cover again and ×; On now has its line (strip {stripUp}, covered {covered}: {tags.Count} tags, {marks.Count(m => Row(m, "Covered", "show"))} rows of \"{string.Join("\", \"", named.Values)}\")",
            stripUp && covered && _marksPart.Quiet.EndsWith("· names covered") && StateLineNow().Contains("Names covered") && MarkLines().Single(l => l.Id == BarCover).On);

        // ---- A click on a mark, or on its "?", shows that name and no other; nothing is chosen.
        string first = marks[0], second = marks[1];
        bool shownOne = CoverShow(first);
        await Frames(3);
        FeatureLabels.Entry? firstTag = _annotationLayer.LastEntries.FirstOrDefault(e => !e.Minor && e.Id == first);
        bool tappedOnBone = false;
        if (_labels.Entries.FirstOrDefault(e => !e.Minor && e.Id == second && e.OnScreen) is { } onScreen && FeatureAt(onScreen.AnchorOnScreen) == second)
        {
            OnTap(onScreen.AnchorOnScreen);
            await Frames(3);
            tappedOnBone = !_cover.Covers(second);
            _cover.CoverAgain();
            _cover.Show(first);
            CoverChanged();
            await Frames(2);
        }
        Check($"cover the names: a click shows that mark's name, on the bone and in the list, and no other; the strip counts it (\"{_coverCount.Text}\"); a covered row cannot be clicked twice; nothing is chosen (a click on the mark itself tried: {tappedOnBone})",
            shownOne && !CoverShow(first) && firstTag?.Text.StartsWith(named[first]) == true && Row(first, named[first], "") && Row(second, "Covered", "show")
            && _annotationLayer.LastEntries.Where(e => !e.Minor && marks.Contains(e.Id) && e.Id != first).All(e => e.Text == AnnotationLayer.CoveredTag)
            && (_coverCount.Text == CoveredNames.Words(1, marks.Count) || _coverCount.Text == CoveredNames.Words(1, marks.Count, brief: true)) && !_coverAgain.Disabled && _modelPanel.SelectedId == "");
        await Snapshot("learn-1-names-covered");

        // ---- Show all, Cover again; Show names switched off takes the cover with it; On now's line puts every name back.
        _coverShowAll.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool all = _annotationLayer.LastEntries.Where(e => !e.Minor && marks.Contains(e.Id)).All(e => e.Text != AnnotationLayer.CoveredTag) && _coverShowAll.Disabled && _coverCount.Text == CoveredNames.Words(marks.Count, marks.Count) && _cover.On;
        _coverAgain.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool again = _annotationLayer.LastEntries.Where(e => !e.Minor && marks.Contains(e.Id)).All(e => e.Text == AnnotationLayer.CoveredTag) && _coverAgain.Disabled;
        _modelPanel.SetShowNames(false);
        await Frames(3);
        bool wentWithNames = !_cover.On && _annotationLayer.Covered == null && !(_coverStrip?.Visible ?? false);
        _modelPanel.SetShowNames(true);
        SetCover(true);
        await Frames(2);
        PutBack("Names covered");
        await Frames(3);
        bool back = !_cover.On && !_coverStrip!.Visible && !StateLineNow().Contains("Names covered") && marks.All(m => Row(m, named[m], ""))
            && _annotationLayer.LastEntries.Where(e => !e.Minor && marks.Contains(e.Id)).All(e => e.Text.StartsWith(named[e.Id])) && !_marksPart.Quiet.Contains("covered");
        SetCover(true);
        await Frames(2);
        _coverStop.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        Check($"cover the names: Show all shows every name, Cover again covers them all; Show names switched off takes the cover with it; its line under On now, and the strip's ×, show every name as before (all {all}, again {again}, with names {wentWithNames}, back {back})",
            all && again && wentWithNames && back && !_cover.On);
        _modelPanel.SetShowNames(namesBefore);

        // ---- Study settings: four lines more, after the study log.
        _saidOverride = new List<string>();
        OpenStudySettings();
        await Frames(4);
        List<string> rows = _studySettingsRows!.GetChildren().OfType<MarginContainer>().Select(m => m.GetChild(0).Name.ToString()).ToList();
        bool fourMore = rows.SkipWhile(r => r != "LogRow").SequenceEqual(new[] { "LogRow", "SayRow", "VoiceRow", "RockRow", "RockFarRow" })
            && new[] { "SayRow", "VoiceRow", "RockRow", "RockFarRow" }.All(r => _studySettingsRows.FindChild(r, true, false)?.FindChild("New", true, false) is Label { Text: "NEW" });
        bool asStarted = _studySay.On == 1 && _studySay.Count == 3 && _studySay.ButtonAt(1).Text == "When I press the speaker" && _studyPace.On == 1 && _studyRock.On == 0 && _studyRock.Count == 3
            && _studyRock.ButtonAt(2).Text == "While I learn and after an answer" && _studyRockFar.On == 1 && _studyRockFar.ButtonAt(1).Text == "15°"
            && Enumerable.Range(0, 3).All(i => _studySay.ButtonAt(i).TooltipText.Length > 0 && _studyRock.ButtonAt(i).TooltipText.Length > 0 && _studyPace.ButtonAt(i).TooltipText.Length > 0 && _studyRockFar.ButtonAt(i).TooltipText.Length > 0)
            && _studyVoice.TooltipText.Length > 0 && _studyTry.TooltipText.Length > 0;
        bool noVoice = Voices().Count > 0 || (_studyVoice.Disabled && _studyTry.Disabled && _studyVoice.GetItemText(0) == "No voice on this computer" && _studyVoiceHint.Text.StartsWith("This computer has no voice"));
        Check($"study settings: four lines more after the study log, each marked new (Say the names, Voice, Rock the bone, How far it rocks); as the app starts names are said when the speaker is pressed, at the usual pace, Rock is off, 15° ({string.Join(",", rows)}); "
            + $"a computer with no voice says so (four {fourMore}, as started {asStarted}, no voice {noVoice})", fourMore && asStarted && noVoice);

        // ---- Voices: English first, the chosen one kept; Try it says a name; each choice is kept; Put them back.
        _voicesOverride = new List<(string Id, string Name, string Language)> { ("fr-a", "Hortense", "fr_FR"), ("en-h", "Hazel", "en_GB"), ("en-z", "Zira (Desktop)", "en_US") };
        ShowStudySettings();
        await Frames(2);
        bool listed = _studyVoice.ItemCount == 3 && _studyVoice.GetItemText(1) == "Hazel · English (United Kingdom)" && _studyVoice.GetItemText(2) == "Zira (Desktop)" && _studyVoice.Selected == 1 && !_studyVoice.Disabled && !_studyTry.Disabled
            && _studyVoiceHint.Text.StartsWith("The voices Windows has");
        _studyTry.EmitSignal(BaseButton.SignalName.Pressed);
        bool tried = _saidOverride.LastOrDefault() == "Greater tubercle. Tuberculum majus";
        _studyVoice.EmitSignal(OptionButton.SignalName.ItemSelected, 2);
        _studySay.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        _studyPace.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        _studyRock.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        _studyRockFar.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        StudySettings chosen = _studyFile.Settings;
        bool kept = chosen is { Voice: "en-z", SayNames: SayNames.Themselves, VoicePace: VoicePace.Slower, Rock: RockWhen.Learning, RockDegrees: 20 } && _studyVoice.Selected == 2 && _studySay.On == 2 && _studyPace.On == 0
            && _studyRock.On == 1 && _studyRockFar.On == 2 && SaidByThemselves && SpeakersShown && ViewLines().Single(l => l.Id == BarRock).Tip.Contains("20°");
        _studySay.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool off = !SpeakersShown && _studyVoice.Disabled && _studyTry.Disabled;
        await Snapshot("learn-2-study-settings");
        _studySettingsBack.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool putBackAll = _studyFile.Settings is { Voice: "", SayNames: SayNames.OnPress, VoicePace: VoicePace.Normal, Rock: RockWhen.Off, RockDegrees: 15 } && _studySay.On == 1 && _studyRockFar.On == 1 && _studyVoice.Selected == 1;
        Check($"study settings: the computer's voices are listed with their language, the first English one speaking until another is chosen; Try it says a name in English and Latin; each choice is kept and shown; with Off there is no voice to choose; "
            + $"Put them back puts all five back (listed {listed}, tried {tried}, kept {kept}, off {off}, back {putBackAll})", listed && tried && kept && off && putBackAll);
        _studySettingsWindow?.Hide();
        _voicesOverride = null;
        _saidOverride = null;
        _studyFile.Settings = settingsBefore;
        SaveStudyFile();
        _spinButton.ButtonPressed = spinBefore;
        _rig.TurnTo(turnBefore);
        await Frames(2);
    }

    /// <summary>
    /// The speaker beside a session's answer and at the end's lines (L-71):
    /// none while a question is open; pressed, the right answer's name is
    /// said; with "By themselves too" it is said once as the answer shows;
    /// with Off there is none. Run after the other session checks.
    /// </summary>
    private async Task SaySelfTest(System.Action<string, bool> Check)
    {
        if (StudySessionOn) EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);
        LoadStudyFiles();
        if (_studyReadyMade.Count == 0 || _studyPanel == null) return;
        StudySettings settingsBefore = _studyFile.Settings.Copy();
        _saidOverride = new List<string>();
        _studyFile.Settings.SayNames = SayNames.OnPress;
        StartStudySession(new StudyOptions { Length = 12 }, "Say the names");
        await SessionReady();
        if (_session is not { } session || session.Current == null)
        {
            Check("say the name: a session to hear an answer in could be started", false);
            _saidOverride = null;
            _studyFile.Settings = settingsBefore;
            return;
        }
        // The first question: no speaker while it is open; answered, a speaker beside the verdict says the right answer's name when pressed, and nothing before.
        Question question = session.Current;
        bool hiddenWhileOpen = !_sessionSpeaker.IsVisibleInTree() && _saidOverride.Count == 0;
        SessionTestAnswer(true);
        await Frames(3);
        string spoken = SessionSpokenAnswer(question);
        bool beside = !session.Answered || spoken.Length == 0 || (_sessionSpeaker.IsVisibleInTree() && _sessionSpeaker.GetParent() == _sessionVerdict.GetParent() && _sessionSpeaker.TooltipText.Length > 0);
        bool silent = _saidOverride.Count == 0;
        _sessionSpeaker.EmitSignal(BaseButton.SignalName.Pressed);
        bool said = spoken.Length == 0 || _saidOverride.LastOrDefault() == SpokenVoice.Plain(spoken);
        Check($"say the name: no speaker while a question is open; once it is answered a speaker stands beside the verdict, and pressed it says the right answer's name (\"{spoken}\"); nothing is said until it is pressed "
            + $"(kind {question.Kind}, hidden {hiddenWhileOpen}, beside {beside}, silent {silent}, said {said})", session.Answered && hiddenWhileOpen && beside && silent && said);
        await Snapshot("learn-3-say-the-answer");

        // "By themselves too": the next answer's name is said once as it shows; a side or a position has no name to say.
        _studyFile.Settings.SayNames = SayNames.Themselves;
        _saidOverride.Clear();
        string byItself = "";
        bool onceEach = true;
        for (int guard = 0; guard < 6 && _session is { IsOver: false } now; guard++)
        {
            if (now.Answered) NextQuestion();
            await SessionReady();
            if (_session is not { IsOver: false, Current: { } next }) break;
            int before = _saidOverride.Count;
            SessionTestAnswer(true);
            await Frames(3);
            ShowSessionWords();
            await Frames(1);
            string name = SessionSpokenAnswer(next);
            int saidNow = _saidOverride.Count - before;
            onceEach &= !now.Answered || saidNow == (name.Length > 0 && now.MarksAsItGoes ? 1 : 0);
            if (name.Length > 0 && saidNow == 1) byItself = _saidOverride[^1];
            if (byItself.Length > 0) break;
        }
        Check($"say the name: with \"By themselves too\" the right answer's name is said once as the answer shows, without a press (\"{byItself}\")", onceEach && byItself.Length > 0);

        // Off: no speaker at all.
        _studyFile.Settings.SayNames = SayNames.Off;
        ShowSessionWords();
        await Frames(1);
        bool none = !_sessionSpeaker.Visible;
        _studyFile.Settings.SayNames = SayNames.OnPress;

        // A question with a name answered wrongly, so that the end has a line for it.
        for (int guard = 0; guard < 8 && _session is { IsOver: false } now; guard++)
        {
            if (now.Answered) NextQuestion();
            await SessionReady();
            if (_session is not { IsOver: false, Current: { } next }) break;
            SessionTestAnswer(false);
            await Frames(3);
            if (SessionSpokenAnswer(next).Length > 0 && now.LastAnswer is { Right: false }) break;
        }

        // The end's lines: a speaker beside Show it for each answer that has a name.
        EndStudySession();
        await Frames(4);
        int lines = _sessionEndLines.Count, speakers = _sessionEndRows.FindChildren("*SayIt*", "", true, false).Count;
        int withNames = _sessionEndLines.Count(l => SessionSpokenAnswer(l.Answer.Question).Length > 0);
        _saidOverride.Clear();
        if (_sessionEndRows.FindChildren("*SayIt*", "", true, false).OfType<Button>().FirstOrDefault() is { } sayIt) sayIt.EmitSignal(BaseButton.SignalName.Pressed);
        Check($"say the name: with Off there is no speaker; at the end of the session each answer that has a name has a speaker beside Show it, and pressed it says that name ({speakers} speakers on {lines} lines, {withNames} with names; \"{_saidOverride.LastOrDefault()}\")",
            none && _sessionEndOn && lines > 0 && speakers == withNames && withNames > 0 && _saidOverride.Count == 1);
        SessionEndBack();
        await Frames(2);
        _saidOverride = null;
        _studyFile.Settings = settingsBefore;
        SaveStudyFile();
    }

    /// <summary>
    /// Learn this bone and tours (L-30, L-32; S4's boards S4-learn,
    /// S4-learn-end and S4-tour): run after the session checks, on a scan
    /// of the test collection that has marks. The bookmarks it makes for
    /// the tour are taken away at its end.
    /// </summary>
    private async Task LearnAndTourSelfTest(System.Action<string, bool> Check)
    {
        if (StudySessionOn) EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(3);
        LoadStudyFiles();
        if (_pack == null) return;
        // A scan to walk round: the one on show if it has marks, else the test collection's scan with the most.
        if (LearnStepsOnShow().Count < 2)
        {
            ContentPack pack = _pack;
            string best = ReadStudyScans(StudyScanSources())
                .Select(s => (s.Specimen.Id, Steps: LearnStepsOf(pack, pack.Bones.Any(b => b.Id == s.Bone.Id) ? s.Bone : null, s.Features).Count))
                .OrderByDescending(s => s.Steps).Select(s => s.Steps > 0 ? s.Id : "").FirstOrDefault() ?? "";
            if (best.Length > 0 && best != _specimenOnShow?.Id)
            {
                SelectInList(best);
                ulong asked = Time.GetTicksMsec();
                while ((_specimenOnShow?.Id != best || ScanIsLoading || _subject == null) && Time.GetTicksMsec() - asked < 60000) await Frames(1);
                await Frames(5);
            }
        }
        List<LearnStep> steps = LearnStepsOnShow();
        if (_specimenOnShow == null || steps.Count == 0)
        {
            Check("learn this bone: a scan with a marked landmark could be shown to walk round", false);
            return;
        }
        int n = steps.Count;
        string scan = _specimenOnShow.Id, bone = LearnBoneName();
        StudySettings settingsBefore = _studyFile.Settings.Copy();
        _saidOverride = new List<string>();
        _studyFile.Settings.SayNames = SayNames.Themselves;
        _studyFile.Settings.Rock = RockWhen.Off;
        List<string> NamedOnBone() => _annotationLayer.LastEntries.Where(e => !e.Minor).Select(e => e.Id).Distinct().ToList();
        InputEventKey Key_(Key code) => new() { Pressed = true, Keycode = code };

        // ---- Where it begins: the Study panel's button under BEFORE TESTING, and a line of the model's menu › This scan.
        SetLeftShown(LeftStudy, true);
        await Frames(3);
        List<BarLine> thisScan = ThisScanLines();
        int learnAt = thisScan.FindIndex(l => l.Id == BarLearn);
        Button button = _studyPanel!.LearnButton;
        Check($"learn this bone: a button in the Study panel under BEFORE TESTING (marked new) says the bone and how many are marked (\"{_studyPanel.LearnLine}\"), and a line of the model's menu › This scan, marked new; each has its tooltip",
            button.IsVisibleInTree() && !button.Disabled && button.TooltipText.Length > 0 && button.GetNode<Label>("Lines/Name").Text == "Learn this bone" && _studyPanel.LearnLine == LearnWalk.ButtonLine(bone, n)
            && _studyPanel.FindChild("BeforeTesting", true, false)?.FindChild("New", true, false) is Label { Text: "NEW" }
            && learnAt > 0 && thisScan[learnAt] is { Text: "Learn this bone", Disabled: false, Tag: "new" } && thisScan[learnAt].Tip.Length > 0 && thisScan[learnAt + 1].Id == BarRename && !LearnOn);

        // ---- A step: the page takes the Study panel; the bone shows the landmark alone, named, and turns to it; said once where names are said by themselves.
        button.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        await ViewSettled();
        Annotation firstMark = _modelPanel.AllAnnotations().First(a => a.Id == steps[0].MarkId);
        Vector3 outward = firstMark.Normal is { Length: 3 } ? _subject!.GlobalTransform.Basis * SessionVector(firstMark.Normal) : _subject!.GlobalTransform * SessionVector(firstMark.Start) - _rig.PivotGoal;
        float facing = outward.LengthSquared() > 1e-12f ? outward.Normalized().Dot(new Basis(_rig.OrientationGoal).Z) : 1f;
        bool page = LearnOn && _learnPage!.IsVisibleInTree() && !_studyPanel.IsVisibleInTree() && _leftDock.Subtitle.Text == "· Learn this bone" && _learnBone.Text == bone
            && _learnCount.Text == $"landmark 1 of {n}" && _learnName.Text == steps[0].Name && _learnStepBox.Visible && !_learnEndBox.Visible && _learnBack.Disabled && !_learnNext.Disabled
            && _learnNext.Text == (n == 1 ? "Finish ›" : "Next ›") && _learnKind.Text == LearnWalk.KindWords(steps[0].Kind) && _learnKeys.Text.StartsWith("→ next")
            && _learnSpeaker.IsVisibleInTree() && _learnList.GetChildCount() == n && _learnList.GetChild<Button>(0).Text.EndsWith(steps[0].Name) && _learnList.GetChild<Button>(0).Text.StartsWith("1")
            && new Control[] { _learnBack, _learnNext, _learnLeave, _learnSpeaker, _learnList.GetChild<Button>(0) }.All(c => c.TooltipText.Length > 0);
        bool onBone = NamedOnBone().SequenceEqual(new[] { steps[0].MarkId }) && _labels.Fixed && _input.SideArrowsStep && _annotationLayer.LastEntries.First(e => !e.Minor).Text.StartsWith(steps[0].Name);
        bool saidOnce = _saidOverride.SequenceEqual(new[] { SpokenVoice.Plain(steps[0].Say) });
        Check($"learn this bone: pressed, the walk takes the Study panel (the bone, \"{_learnCount.Text}\", the landmark's name with a speaker, what kind of mark it is, Back and Next, the walk as a list); the bone shows that landmark alone, named, and turns to it "
            + $"(facing {facing:0.00}); with names said by themselves it is said once (page {page}, on the bone {onBone}, said {saidOnce})", page && onBone && facing > 0.9f && saidOnce);
        await Snapshot("learn-4-walk-step");

        // ---- On and back by the arrow keys; what was seen stays on the bone, faint; a row of the list goes to its landmark.
        bool steppedByKey = true, seenStay = true, byList = true;
        if (n >= 2)
        {
            bool right = LearnKey(Key_(Key.Right));
            await Frames(3);
            (IEnumerable<Annotation> Marks, string Chosen) second = LearnMarks(_modelPanel.AllAnnotations());
            List<Annotation> shown = second.Marks.ToList();
            string firstColour = _modelPanel.AllAnnotations().First(a => a.Id == steps[0].MarkId).Colour;
            steppedByKey = right && _learnAt == 1 && _learnCount.Text == $"landmark 2 of {n}" && _learnName.Text == steps[1].Name && !_learnBack.Disabled && second.Chosen == steps[1].MarkId
                && _learnList.GetChild<Button>(0).Text.StartsWith("✓") && _saidOverride.Count == 2;
            seenStay = shown.Count == 2 && shown.First(a => a.Id == steps[0].MarkId).Colour != firstColour && shown.First(a => a.Id == steps[1].MarkId).Colour == _modelPanel.AllAnnotations().First(a => a.Id == steps[1].MarkId).Colour
                && NamedOnBone().OrderBy(i => i).SequenceEqual(new[] { steps[0].MarkId, steps[1].MarkId }.OrderBy(i => i));
            bool left = LearnKey(Key_(Key.Left));
            await Frames(3);
            steppedByKey &= left && _learnAt == 0 && LearnMarks(_modelPanel.AllAnnotations()).Marks.Count() == 2;
            _learnList.GetChild<Button>(n - 1).EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            byList = _learnAt == n - 1 && _learnNext.Text == "Finish ›" && _learnName.Text == steps[n - 1].Name;
        }
        Check($"learn this bone: the Right and Left arrows go on and back; a landmark already seen stays on the bone, fainter, and is ticked in the list; a row of the list goes to its landmark (keys {steppedByKey}, seen {seenStay}, list {byList})",
            steppedByKey && seenStay && byList);

        // ---- The end: every landmark named on the bone; Test me on this bone, Go round again, Learn another bone….
        _learnAt = n - 1;
        _learnNext.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        (IEnumerable<Annotation> Marks, string Chosen) atEnd = LearnMarks(_modelPanel.AllAnnotations());
        bool end = LearnAtEnd && _learnEndBox.Visible && !_learnStepBox.Visible && _learnCount.Text == LearnWalk.CountWords(n, n) && _learnEndTitle.Text == LearnWalk.EndTitle(bone) && _learnEndLine.Text == LearnWalk.EndLine(n)
            && _learnTest.Text == "Test me on this bone" && _learnTestWords.Text == LearnWalk.TestWords(n) && _learnAgain.Text == "Go round again" && _learnAnother.Text == "Learn another bone…"
            && new[] { _learnTest, _learnAgain, _learnAnother }.All(b => b.TooltipText.Length > 0) && _learnKeys.Text.StartsWith("Enter test me")
            && Enumerable.Range(0, n).All(i => _learnList.GetChild<Button>(i).Text.StartsWith("✓"));
        bool allNamed = atEnd.Chosen == "" && atEnd.Marks.Count() == n && atEnd.Marks.All(m => m.Colour == _modelPanel.AllAnnotations().First(a => a.Id == m.Id).Colour)
            && NamedOnBone().OrderBy(i => i).SequenceEqual(steps.Select(s => s.MarkId).OrderBy(i => i));
        Check($"learn this bone: after the last landmark, the end (\"{_learnEndTitle.Text}\" \"{_learnEndLine.Text}\"): every landmark is on the bone in its own colour, named, and ticked in the list; Test me on this bone, Go round again and Learn another bone… stand under it (end {end}, named {allNamed})",
            end && allNamed);
        await Snapshot("learn-5-walk-end");

        // ---- Go round again; Rock by itself while learning, as Study settings say; Cover the names rests; Escape leaves and the marks show as before.
        _learnAgain.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool again = _learnAt == 0 && _learnStepBox.Visible;
        _studyFile.Settings.Rock = RockWhen.Learning;
        bool rocks = LearningNow && RockByItself && RockWanted;
        _studyFile.Settings.Rock = RockWhen.Off;
        bool namesBefore = _modelPanel.ShowNames;
        SetCover(true);
        await Frames(3);
        bool coverRests = _cover.On && !CoverActive && _annotationLayer.Covered == null && !(_coverStrip?.Visible ?? false);
        bool escape = LearnKey(Key_(Key.Escape));
        await Frames(3);
        bool left_ = escape && !LearnOn && _studyPanel.IsVisibleInTree() && !_learnPage!.Visible && !_input.SideArrowsStep && _annotationLayer.ShowAnyway == null && !_labels.Fixed && CoverActive && !LearnKey(Key_(Key.Right));
        SetCover(false);
        _modelPanel.SetShowNames(namesBefore);
        await Frames(2);
        Check($"learn this bone: Go round again starts at the first landmark; while it is on, Study settings' \"While I learn\" rocks the bone and Cover the names rests; Escape leaves it, the Study panel is back and the marks show as they did "
            + $"(again {again}, rocks {rocks}, cover {coverRests}, left {left_})", again && rocks && coverRests && left_);

        // ---- From the model's menu, with another page open: the Study page opens; going to another page leaves the walk.
        SetLeftShown(LeftSkeleton, true);
        await Frames(2);
        BarChosen(BarLearn);
        await Frames(3);
        bool fromMenu = LearnOn && _leftPage == LeftStudy && _learnPage!.IsVisibleInTree();
        SetLeftShown(LeftBookmarks, true);
        await Frames(3);
        bool leftByPage = !LearnOn && !_learnPage!.Visible;
        Check($"learn this bone: started from the model's menu › This scan it opens the Study page; going to another page of the left edge leaves it (menu {fromMenu}, page {leftByPage})", fromMenu && leftByPage);

        // ---- A tour: a folder of bookmarks played in order, in a strip over the view.
        _saidOverride.Clear();
        List<string> stops = new();
        List<Quaternion> turns = new();
        string[] stopNames = { "From the first side", "A quarter round", "From behind" };
        for (int i = 0; i < 3; i++)
        {
            _rig.OrbitBy(new Vector2(120f, 30f * i));
            await ViewSettled();
            if (AddBookmark() is not { } made) break;
            stops.Add(made.Id);
            turns.Add(_rig.Orientation);
        }
        BookmarkFolder folder = _bookmarks.AddFolder("Round the test bone"), empty = _bookmarks.AddFolder("An empty folder");
        _bookmarks.MoveTo(stops, folder.Id);
        for (int i = 0; i < stops.Count; i++)
        {
            _bookmarks.Rename(stops[i], stopNames[i]);
            _bookmarks.SetNote(stops[i], i == 1 ? "Its note: what to look for at this stop, in a sentence or two that may run on to a second line." : "");
        }
        _bookmarksPanel.Show(_bookmarks);
        await Frames(2);
        _bookmarksPanel.Select(empty.Id);
        await Frames(1);
        List<(int Id, string Text, bool Available)> emptyMenu = _bookmarksPanel.MenuNow();
        _bookmarksPanel.Select(folder.Id);
        await Frames(1);
        List<(int Id, string Text, bool Available)> folderMenu = _bookmarksPanel.MenuNow();
        Check($"a tour: a bookmark folder's right-click begins with Play as a tour, then Save this folder to a file… ({string.Join(", ", folderMenu.Take(3).Select(m => m.Text))}); a folder with no bookmark cannot be played or saved",
            stops.Count == 3 && folderMenu.Count > 2 && folderMenu[0] is { Text: "Play as a tour", Available: true } && folderMenu[1] is { Text: "Save this folder to a file…", Available: true }
            && folderMenu[2].Text == "Bookmark this view here"
            && emptyMenu.Count > 1 && emptyMenu[0] is { Text: "Play as a tour", Available: false } && emptyMenu[1] is { Text: "Save this folder to a file…", Available: false } && !TourOn);
        // Save this folder to a file… (S5-files): the folder's bookmarks, in order, with the folder, as bookmarks are brought in elsewhere.
        string tourFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bones-tour-" + System.Guid.NewGuid().ToString("N") + ".json");
        bool tourSaved = _bookmarksPanel.ExportFolderTo(folder.Id, tourFile) && System.IO.File.Exists(tourFile);
        BookmarkList tourBack = tourSaved ? BookmarkList.Load(tourFile, out _) : new BookmarkList();
        bool tourKept = tourBack.Folders.Count == 1 && tourBack.Folders[0].Name == folder.Name && tourBack.Bookmarks.Select(b => b.Name).SequenceEqual(stops.Select(s => _bookmarks.Find(s)?.Name ?? ""))
            && tourBack.Bookmarks.All(b => b.Folder == tourBack.Folders[0].Id) && Bones.Ui.BookmarksPanel.FolderFileName("Week 6: the hip") == "Week 6 the hip.json";
        if (System.IO.File.Exists(tourFile)) System.IO.File.Delete(tourFile);
        Check($"a tour: Save this folder to a file… writes the folder's bookmarks in order, with the folder, named after it (saved {tourSaved}, kept {tourKept}, {tourBack.Bookmarks.Count} bookmarks)",
            tourSaved && tourKept);
        if (stops.Count < 3)
        {
            _saidOverride = null;
            _studyFile.Settings = settingsBefore;
            return;
        }

        // ---- Played: the strip at the top left of the view; the first stop is gone to, named, and said once.
        _bookmarksPanel.MenuAction(folderMenu[0].Id);
        await Frames(3);
        await ViewSettled();
        Rect2 viewRect = _viewArea.GetGlobalRect();
        bool strip = TourOn && _tourStrip is { Visible: true, TopLevel: true } && _tourName.Text == "Round the test bone" && _tourCount.Text == "stop 1 of 3" && _tourBack.Disabled && !_tourNext.Disabled
            && _tourStopName.Text == stopNames[0] && !_tourNote.Visible && _tourSpeaker.Visible && _tourStops.Text == "Stops ▾" && _tourStop.Text == "×"
            && new Control[] { _tourBack, _tourNext, _tourStops, _tourStop, _tourSpeaker, _tourStrip }.All(c => c.TooltipText.Length > 0)
            && (DisplayServer.GetName() == "headless" || (viewRect.Encloses(_tourStrip.GetGlobalRect()) && _tourStrip.GetGlobalRect().Position.X - viewRect.Position.X < 40f && _tourStrip.GetGlobalRect().Position.Y - viewRect.Position.Y < 40f
                && _tourStrip.GetGlobalRect().End.X <= Mathf.Min(_gizmo.GetGlobalRect().Position.X, _lightBall.GetGlobalRect().Position.X) + 1f));
        bool wentTo = _rig.OrientationGoal.AngleTo(turns[0]) < 0.01f && _specimenOnShow?.Id == scan;
        Check($"a tour: played, a strip at the top left of the view, clear of the light and the turning ball, has the tour's name, \"{_tourCount.Text}\", Back, Next, Stops ▾ and ×, and under them the stop's name with its speaker; the first stop is gone to as its bookmark keeps it, and its name is said once "
            + $"(strip {strip}, went {wentTo}, said \"{_saidOverride.LastOrDefault()}\")", strip && wentTo && _saidOverride.SequenceEqual(new[] { stopNames[0] }));

        // ---- On by Page Down and by Next; the stop's note under its name; no further than the last stop; Stops ▾ lists them and goes to one.
        bool pageDown = TourKey(Key_(Key.Pagedown));
        await Frames(3);
        await ViewSettled();
        bool second_ = pageDown && _tour!.At == 1 && _tourCount.Text == "stop 2 of 3" && _tourStopName.Text == stopNames[1] && _tourNote.Visible && _tourNote.Text.StartsWith("Its note") && _rig.OrientationGoal.AngleTo(turns[1]) < 0.01f
            && !_tourBack.Disabled && _saidOverride.Count == 2;
        await Snapshot("learn-6-tour");
        _tourNext.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool last = _tour!.At == 2 && _tourNext.Disabled && TourKey(Key_(Key.Pagedown)) && _tour.At == 2;
        List<(int Id, string Text, bool Here)> lines = TourStopLines();
        bool listed = lines.Select(l => l.Text).SequenceEqual(new[] { "1. " + stopNames[0], "2. " + stopNames[1], "3. " + stopNames[2] }) && lines.Select(l => l.Here).SequenceEqual(new[] { false, false, true });
        bool pageUp = TourKey(Key_(Key.Pageup));
        await Frames(2);
        _tourStops.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool menuOpen = _tourMenu is { ItemCount: 3 } && _tourMenu.IsItemChecked(1) && _tourMenu.GetItemTooltip(0).Length > 0;
        _tourMenu?.Hide();
        TourGoTo(0);
        await Frames(2);
        _saidOverride.Clear();
        _tourSpeaker.EmitSignal(BaseButton.SignalName.Pressed);
        Check($"a tour: Page Down and Next go on, Page Up back, and no further than the last stop; a stop's note stands under its name; Stops ▾ lists the stops with the one on show ticked, and goes to one; the speaker says the stop's name "
            + $"(second {second_}, last {last}, listed {listed}, back {pageUp}, menu {menuOpen})", second_ && last && listed && pageUp && menuOpen && _tour.At == 0 && _saidOverride.SequenceEqual(new[] { stopNames[0] }));

        // ---- While it plays: "While I learn" rocks the bone; the covered names' strip stands under the tour's; Learn this bone takes its place; a tour takes Learn's.
        _studyFile.Settings.Rock = RockWhen.Learning;
        bool tourRocks = LearningNow && RockByItself;
        _studyFile.Settings.Rock = RockWhen.Off;
        SetCover(true);
        await Frames(4);
        bool stacked = _coverStrip is { Visible: true } && (DisplayServer.GetName() == "headless" || _coverStrip.GetGlobalRect().Position.Y >= _tourStrip!.GetGlobalRect().End.Y);
        SetCover(false);
        _modelPanel.SetShowNames(namesBefore);
        StartLearn();
        await Frames(3);
        bool learnTook = LearnOn && !TourOn && !_tourStrip!.Visible;
        StartTour(folder.Id);
        await Frames(3);
        bool tourTook = TourOn && !LearnOn;
        Check($"a tour: while it plays Study settings' \"While I learn\" rocks the bone; the strip of covered names stands under the tour's; Learn this bone started stops the tour, and a tour started leaves Learn (rocks {tourRocks}, stacked {stacked}, learn {learnTook}, tour {tourTook})",
            tourRocks && stacked && learnTook && tourTook);

        // ---- Escape stops it, the view staying as it is; a tour whose folder is removed stops too.
        Quaternion atStop = _rig.OrientationGoal;
        bool escaped = TourKey(Key_(Key.Escape));
        await Frames(2);
        bool stopped = escaped && !TourOn && !_tourStrip!.Visible && _rig.OrientationGoal.Equals(atStop) && !TourKey(Key_(Key.Pagedown));
        StartTour(folder.Id);
        await Frames(2);
        _bookmarks.RemoveFolder(folder.Id, withBookmarks: true);
        _bookmarks.RemoveFolder(empty.Id, withBookmarks: true);
        _bookmarksPanel.Show(_bookmarks);
        await Frames(3);
        Check($"a tour: Escape (and ×) stops it and the view stays as the stop left it; a tour whose folder is removed stops (stopped {stopped}, folder gone {!TourOn})", stopped && !TourOn && !_bookmarks.IsFolder(folder.Id));

        // ---- Test me on this bone: from the walk's end, Enter starts an ordinary session on this scan's landmarks, by Climb.
        SetLeftShown(LeftStudy, true);
        StartLearn();
        await Frames(3);
        _learnAt = n - 1;
        LearnGo(1);
        await Frames(2);
        bool enter = LearnAtEnd && LearnKey(Key_(Key.Enter));
        bool started = enter && !LearnOn && StudySessionOn;
        await SessionReady();
        bool asks = _session is { } session && session.Questions.Count > 0 && session.Questions.All(q => q.SpecimenId == scan && q.Kind == QuestionKind.NameFeature) && _sessionName == "Test me on this bone"
            && _sessionOptions.Choice(StudyKinds.Feature).Answer == AnswerMode.Climb && session.MarksAsItGoes;
        Check($"learn this bone: at the walk's end Enter (Test me on this bone) leaves the walk and starts an ordinary session that names this scan's landmarks, and no other scan's, by Climb ({_session?.Questions.Count ?? 0} questions; started {started}, asks {asks})",
            started && asks);
        if (StudySessionOn) EndStudySession();
        await Frames(3);
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);
        _saidOverride = null;
        _studyFile.Settings = settingsBefore;
        SaveStudyFile();
    }
}

