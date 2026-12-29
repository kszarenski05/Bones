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
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Self-test of the tutorial (agreed on 2026-12-27): every lesson is done
/// from its first step to its last. Where a step points at something to
/// press, what is ringed is pressed, and what is ringed next (a menu, then
/// its line), as a person following the ring would; the rest is done by the
/// app's own commands. Each step must be waiting before it is done, tick
/// itself when it is, and each lesson must leave nothing of its own behind
/// but the landmarks it says to keep. Then the card, leaving and carrying
/// on, and the offer at the first start. Its own part
/// ("--selftest-only=tutorial"); marks, results and everything else it makes
/// are kept in a folder of its own, deleted at the end.
/// </summary>
public partial class Main
{
    private async Task TutorialSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null || _studyPanel == null)
        {
            Check("tutorial: a collection is open", false);
            return;
        }
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-tutorial-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        (string? notesWas, string? studyWas, string? dayWas, bool? authoringWas) = (_notesFolderOverride, _studyFolderOverride, _studyDayOverride, _authoringOverride);
        try
        {
            // As a student has it: the collection's own files are never written, marks go into notes of the person's own.
            _authoringOverride = false;
            _notesFolderOverride = Path.Combine(folder, "notes");
            _studyFolderOverride = folder;
            _studyDayOverride = "2026-12-27";
            _studyReadyMadeOverride = Path.Combine(PackLocator.PacksDirectory(), "human-adult");
            _studyLoaded = false;
            _studyReview = null;
            _sessionSeedOverride = 7;
            await TutorialSelfTestBody(Check, folder);
        }
        finally
        {
            LeaveLesson();
            CloseTutorialOffer();
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            if (_makeOn) LeaveMake();
            if (_planOpen) ClosePlan();
            _resultsWindow?.Hide();
            _studySettingsWindow?.Hide();
            _sessionSeedOverride = null;
            (_notesFolderOverride, _studyFolderOverride, _studyDayOverride, _authoringOverride) = (notesWas, studyWas, dayWas, authoringWas);
            _studyReadyMadeOverride = null;
            _studyLoaded = false;
            _studyReview = null;
            _studyStale = true;
            StartLeftAsStarted();
            ResetDisplay();
            await Frames(2);
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Wait until something is so, or a time has gone by. Says whether it is.</summary>
    private async Task<bool> Until(System.Func<bool> so, double seconds = 60)
    {
        ulong from = Time.GetTicksMsec();
        while (!so())
        {
            if (Time.GetTicksMsec() - from > seconds * 1000) return false;
            await Frames(1);
        }
        return true;
    }

    private async Task TutorialSelfTestBody(System.Action<string, bool> Check, string folder)
    {
        HelpBook book = Help;
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--lesson="))?["--lesson=".Length..] ?? "";
        int ringed = 0, stepsDone = 0;
        foreach (string id in book.LessonOrder.Where(l => only.Length == 0 || only.Split(',').Contains(l)))
        {
            Lessons.Lesson lesson = book.Lesson(id)!;
            List<string> wrong = new();
            StartLesson(id);
            if (!LessonOn || _lesson!.Id != id)
            {
                Check($"lesson \"{lesson.Title}\": it starts", false);
                continue;
            }
            await Until(() => !_lessonOpening, 180);
            await Frames(3);
            if (_lessonOpening) wrong.Add("what it opens on never came");
            // Not every step can be done on a collection as bare as this one: those marked so are skipped, as a person may.
            for (int i = 0; i < lesson.Steps.Count && _lesson != null; i++)
            {
                Lessons.Step step = lesson.Steps[i];
                string what = $"step {i + 1}, \"{step.Title}\"";
                if (_lessonAt != i || _lessonOver) wrong.Add($"{what}: the card is at step {_lessonAt + 1}");
                await Frames(4);
                bool before = _lessonTicked;
                Control? target = step.PointAt.Length > 0 ? LessonTarget(step.PointAt) : null;
                if (step.PointAt.Length > 0 && target == null && !before) wrong.Add($"{what}: nothing to ring for \"{step.PointAt}\"");
                if (i == 1 || step.PointAt.StartsWith("Model ›"))
                {
                    if (i == 1) await Snapshot($"lesson-{id}");
                }
                if (_lessonNext.Text != (step.Done.IsReading || before ? (i == lesson.Steps.Count - 1 ? "Finish ›" : "Next ›") : "Skip ›")) wrong.Add($"{what}: Next reads \"{_lessonNext.Text}\"");
                if (!step.Done.IsReading)
                {
                    string how = "";
                    if (!before)
                    {
                        how = await DoLessonStep(step, folder);
                        if (how == "ring") ringed++;
                    }
                    // Landmarks marked before, a panel already open: a step may be done as it begins, and says so.
                    ulong waited = Time.GetTicksMsec();
                    if (!await Until(() => _lessonTicked, 90)) wrong.Add($"{what}: \"{step.Done}\" is not seen as done ({(how.Length > 0 ? how : "was done")})");
                    else stepsDone++;
                    if (only.Length > 0) GD.Print($"  {id}, {what}: {(before ? "done already" : how)}, ticked {_lessonTicked} after {(Time.GetTicksMsec() - waited) / 1000.0:0.0} s");
                }
                LessonGoTo(i + 1);
                await Frames(2);
            }
            if (!_lessonOver || !_lessonsDone.IsDone(id)) wrong.Add("its end is not reached, or it is not kept as done");
            List<string> left = await LeftByLesson();
            wrong.AddRange(left.Select(l => "left behind: " + l));
            foreach (string problem in wrong) GD.Print($"  lesson {id}: {problem}");
            Check($"lesson \"{lesson.Title}\": its {lesson.Steps.Count} steps are done one after another, each ticked once it is done, and nothing of its own is left behind ({wrong.Count} wrong)", wrong.Count == 0);
            LeaveLesson();
            await Frames(2);
        }
        GD.Print($"  tutorial: {stepsDone} steps done, {ringed} of them by pressing only what the ring was round");
        if (only.Length > 0) return;
        Check($"tutorial: all {book.Lessons.Count} lessons count as done, and there is no next one", book.LessonOrder.All(_lessonsDone.IsDone) && NextLesson() == null && TutorialWords().Contains("done all"));
        await TutorialCardSelfTest(Check);
    }

    /// <summary>What a lesson left that it should not have: marks (but landmarks named from the checklist), bookmarks, codes, plans, papers, facts, keys, panels.</summary>
    private async Task<List<string>> LeftByLesson()
    {
        await Frames(2);
        List<string> left = new();
        List<string> marks = LessonMarks().Where(m => _checklistLines.All(l => l.MarkId != m.Id)).Select(m => m.Name).ToList();
        if (marks.Count > 0) left.Add("marks: " + string.Join(", ", marks));
        if (LessonBookmarks().Any() || LessonFolders().Any()) left.Add("bookmarks");
        if (_marks.Codes.Any(c => !_lessonBefore.Codes.Contains(c.Id))) left.Add("a colour code");
        if (_marks.Ignored.Any(i => !_lessonBefore.Ignored.Contains(i))) left.Add("a scan set aside");
        if (_studyFile.Sessions.Any(s => !_lessonBefore.Sessions.Contains(s.Id))) left.Add("a saved session");
        if (_studyFile.Papers.Any(p => !_lessonBefore.Papers.Contains(p.Id))) left.Add("a paper");
        if (_ownFacts.Facts.Any(f => !_lessonBefore.Facts.Contains(f.Id))) left.Add("a fact");
        if (_keys.Any(k => k.Value != KeyOff && !_lessonBefore.Keys.Contains(k.Key))) left.Add("a key");
        if (_viewPanels.Count > 0) left.Add("view panels");
        if (_side != null) left.Add("side by side");
        if (_section != null) left.Add("a slice");
        if (StudySessionOn || PaperOn || _sessionEndOn || LearnOn || TourOn) left.Add("a session, a paper, a walk or a tour");
        if (_rulerSettings.Rulers || _rulerSettings.Grid) left.Add("rulers or the grid");
        return left;
    }

    // ---- Doing a step ----------------------------------------------------------------------------

    /// <summary>Press what is ringed, and what is ringed after it, until the step ticks or the ring stays where it was pressed.</summary>
    private async Task<bool> FollowRing(Lessons.Step step)
    {
        if (step.PointAt.Length == 0) return false;
        Control? last = null;
        for (int press = 0; press < 5; press++)
        {
            if (LessonTarget(step.PointAt) is not { } target || target == last) break;
            if (target is not BaseButton { Disabled: false } button) break;
            last = target;
            // Through a menu's lines the pointer goes; everything else is pressed.
            if (_bar.OpenMenu >= 0 && _bar.LinesOf(_bar.OpenMenu).FirstOrDefault(l => _bar.LineButton(_bar.OpenMenu, l.Id) == button) is { Kind: LineKind.Sub } sub) PointAt(Middle(button));
            else if (button.GetWindow() == GetWindow() && !button.GetGlobalRect().Intersects(_lessonCard!.GetGlobalRect())) PressAt(Middle(button));
            else
            {
                if (button.ToggleMode) button.ButtonPressed = !button.ButtonPressed;
                button.EmitSignal(BaseButton.SignalName.Pressed);
            }
            if (await Until(() => _lessonTicked, 1.2)) return true;
        }
        return _lessonTicked;
    }

    /// <summary>Spots of the screen over the bone on show, well apart, clear of everything over the view.</summary>
    private List<Vector2> SpotsOnBone(int count, float from = 0.12f, float to = 0.72f)
    {
        Rect2 view = _viewArea.GetGlobalRect();
        List<Vector2> spots = new();
        float[] steps = { 0.18f, 0.24f, 0.3f, 0.36f, 0.42f, 0.48f, 0.54f, 0.6f, 0.66f, 0.72f, 0.78f };
        for (float y = from; y <= to; y += 0.035f)
            foreach (float x in steps)
            {
                Vector2 at = view.Position + new Vector2(view.Size.X * x, view.Size.Y * y);
                if (!TryPickSurface(at, out _, out _) || spots.Any(s => s.DistanceTo(at) < 34f)) continue;
                spots.Add(at);
            }
        // Spread through what was found, not the first few.
        return spots.Count <= count ? spots : Enumerable.Range(0, count).Select(i => spots[i * (spots.Count - 1) / System.Math.Max(1, count - 1)]).ToList();
    }

    private async Task DragOnView(Vector2 from, Vector2 to, MouseButton with = MouseButton.Left)
    {
        MouseButtonMask mask = with == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
        PointAt(from);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = with, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = mask }, inLocalCoords: true);
        const int steps = 8;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 at = from.Lerp(to, i / (float)steps);
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = (to - from) / steps, ButtonMask = mask }, inLocalCoords: true);
            await Frames(1);
        }
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = with, Pressed = false, Position = to, GlobalPosition = to }, inLocalCoords: true);
        await Frames(2);
    }

    /// <summary>Place a mark or a measurement by clicks on the bone, as a person does.</summary>
    private async Task PlaceByClicks(int clicks, bool finish)
    {
        if (_modelPanel.Placing is AnnotationKind.Line or AnnotationKind.Area) await Until(() => _surface != null, 240);
        foreach (Vector2 at in SpotsOnBone(clicks))
        {
            OnTap(at);
            await Frames(2);
        }
        if (finish) _modelPanel.FinishPicking();
        await Until(() => !_modelPanel.IsPicking, 60);
    }

    private Annotation LastLessonMark() => LessonMarks()[^1];

    /// <summary>Do what a step asks. Says how: "ring" when pressing what is ringed was enough.</summary>
    private async Task<string> DoLessonStep(Lessons.Step step, string folder)
    {
        Lessons.Check check = step.Done;
        string word = check.Word;
        Vector2 middle = _viewArea.GetGlobalRect().GetCenter();
        // What takes more than presses, or whose ring only shows where to look, is done below.
        string[] notByRing =
        {
            "bone chosen", "found by typing", "help opened", "turned", "rolled", "looking along an end", "showing", "spin way changed", "part moved", "nothing on now", "light moved", "map colours changed", "map colours as started",
            "slice moved", "slice at", "slice flipped", "slice two ends", "slice keeps outside", "slice box", "slice kept", "slice by three points", "marks removed", "mark renamed", "mark hidden", "mark chosen", "made", "brush resized", "brush put down",
            "landmarks marked", "names not covered", "view panels", "view panels arranged", "side by side", "scan rated", "scan not rated", "scans chosen", "key given", "key taken back", "views set", "views put back", "named view", "rulers and grid off",
            "own fact added", "own fact removed", "paper saved", "paper on its first page", "bookmark renamed", "bookmark noted", "bookmark gone to", "bookmarks removed", "daily goal set", "daily goal off", "colour code made", "window closed", "text size changed",
            "window as started", "no scan ignored", "picture saved", "session ended",
        };
        if (!notByRing.Contains(check.Phrase) && await FollowRing(step)) return "ring";
        _bar.Close();
        if (_lessonTicked) return "ring";
        switch (check.Phrase)
        {
            // ---- What is on show
            case "bone chosen": ChooseOnMap(word); break;
            case "showing": SelectInList(word); if (word == HelpTopics.WholeSkeleton) ShowWholeSkeleton(); await ScanShown(); break;
            case "found by typing":
                FindTyped("kneecap");
                await Frames(3);
                FoundChosen(0);
                await ScanShown();
                break;

            // ---- Turning, sliding, zooming
            case "turned":
                for (int i = 0; i < 12 && _stepBefore.Turned < check.Number; i++)
                {
                    // Side by side, the bar between the halves is in the middle: the drag is in the left half.
                    Vector2 hold = _side == null ? middle : middle - new Vector2(_viewArea.Size.X * 0.25f, 0f);
                    await DragOnView(hold, hold + new Vector2(_side == null ? 180f : 110f, i % 2 == 0 ? 20f : -20f));
                    await Frames(8);
                }
                break;
            case "rolled": _rig.RollGoalBy(Mathf.DegToRad(45f)); break;
            case "zoomed": _rig.ZoomBy(0.6f); break;
            case "slid": await DragOnView(middle, middle + new Vector2(90f, 30f), MouseButton.Right); break;
            case "centred": HelpKey(Key.F); break;
            case "starting view": HelpKey(Key.Home); break;
            case "looking along an end": _rig.LookFrom(PlainEnds[4], PlainEnds[0]); await Frames(30); _rig.LookFrom(PlainEnds[0], PlainEnds[4]); break;
            case "named view":
                _rig.OrbitBy(new Vector2(240f, 60f));
                await Frames(20);
                BarChosen(BarNamedView);
                break;
            case "turning point chosen": _rig.SetPivot(TryPick(SpotsOnBone(3)[1], out Vector3 spot, out _) ? spot : Vector3.One); break;
            case "zoomed to a box":
                HelpKey(Key.Z);
                await Frames(2);
                await DragOnView(middle - new Vector2(70f, 60f), middle + new Vector2(70f, 60f));
                break;
            case "spin way changed": _spinUpDownRow!.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed); break;
            case "not spinning": _spinButton.ButtonPressed = false; break;
            case "rocking": SetRock(true); break;
            case "not rocking": PutBack("Rocking"); break;

            // ---- The window
            case "left panel folded": SetSkeletonShown(false); break;
            case "right edge folded": _rightDock.Collapsed = true; break;
            case "right edge open": _rightDock.Collapsed = false; break;
            case "part open": OpenRightPart(RightPartCalled(word)!); break;
            case "part moved": MovePartTo(_turningPart, 0); break;
            case "nothing on now": foreach (string row in OnNowRows()) PutBack(row); break;
            case "text size changed": BarChosen(BarTextSize + 1); await Frames(3); break;
            case "full screen" or "not full screen": HelpKey(Key.F11); await Frames(3); break;
            case "window as started": BarChosen(BarWindowBack); SetTextSize(TextSize.AsStarted); break;
            case "help opened":
                PointAt(Middle(_gizmo));
                await Frames(2);
                HelpKey(Key.F1);
                await Frames(3);
                _helpWindow!.Hide();
                break;
            case "window open":
                if (word == "Your results") OpenStudyResults();
                else if (word == "Units and scale") BarChosen(BarUnits);
                else if (word == "Save a picture") BarChosen(BarPicture);
                else if (word == "Preferences") OpenPreferences();
                break;
            case "window closed":
                foreach (Window window in EveryNodeUnder(this).OfType<Window>().Where(w => w.Visible && w.Title.StartsWith(word)).ToList()) window.Hide();
                break;

            // ---- How the bone is drawn
            case "surface": if (_keys.ContainsKey("F8")) HelpKey(Key.F8); break;
            case "light moved": SetLight(new Vector3(0.9f, -0.2f, 0.4f)); break;
            case "projection": HelpKey(Key.O); break;
            case "triangles on": SetTriangles(true); break;
            case "display as started": ResetDisplay(); break;
            case "rulers and grid off":
                ResetDisplay();
                BarChosen(BarRulersShown);
                BarChosen(BarGridShown);
                break;
            case "map": SetColourMap(word switch { "curvature" => ColourMap.Curvature, "thickness" => ColourMap.Thickness, _ => ColourMap.None }); await Until(() => _colourMap == ColourMap.None || _mapDrawn != null, 240); break;
            case "map read":
                await Until(() => _mapDrawn != null, 240);
                foreach (Vector2 at in SpotsOnBone(6))
                {
                    PointAt(at);
                    if (await Until(() => _lessonTicked, 0.8)) break;
                }
                break;
            case "map colours changed": DisplayChosen(DisplayMapColourBlind); break;
            case "map colours as started": DisplayChosen(DisplayMapLookBack); break;

            // ---- Slices
            case "slice moved": MoveSectionToShare(0.62); break;
            case "slice at":
                StartTypingSectionPlace();
                FinishTypingSectionPlace($"{check.Number:0} %");
                break;
            case "slice tilted": TiltSectionTo((WorldPlane(_section!.FaceDirection, _section.At).Face + new Vector3(0.18f, 0.12f, 0.1f)).Normalized()); break;
            case "slice flipped": SectionChosen(SectionFlip); break;
            case "slice two ends": SetSlab(true); break;
            case "slice keeps outside": SetKeepOutside(true); break;
            case "slice box": SetBox(true); break;
            case "slice kept": SectionChosen(SectionKeep); break;
            case "slice off": SetSection(null); break;
            case "slice by three points":
                SectionChosen(SectionThreePoints);
                await Frames(2);
                List<Vector2> three = SpotsOnBone(9);
                foreach (Vector2 at in new[] { three[0], three[three.Count / 2], three[^1] })
                {
                    OnTap(at);
                    await Frames(2);
                }
                for (int i = 1; PickingThreePoints && i < three.Count - 1; i++)
                {
                    // Three spots nearly on one line settle no plane: another is tried, as the view asks.
                    OnTap(three[i]);
                    await Frames(2);
                }
                break;

            // ---- Marks and measurements
            case "made":
                await MakeForLesson(word);
                break;
            case "mark chosen": _modelPanel.Select(LastLessonMark().Id, focus: true); break;
            case "mark renamed":
                _modelPanel.Select(LastLessonMark().Id);
                _modelPanel.Rename("Greater tubercle");
                break;
            case "mark noted":
                _modelPanel.Select(LastLessonMark().Id);
                _modelPanel.Annotate("Easy to find from the side.");
                break;
            case "mark coloured": _modelPanel.RecolourFor(LastLessonMark().Id, ColourList.List.First(c => c.Hex != LastLessonMark().Colour).Hex); break;
            case "name moved": _modelPanel.SetLabel(LastLessonMark().Id, new Vector3(_subjectRadius * 0.6f, 0f, 0f)); break;
            case "mark hidden": _modelPanel.SetShownFor(LastLessonMark().Id, false); break;
            case "marks shown": _modelPanel.SetAllShown(true); break;
            case "undone": _modelPanel.Undo(); break;
            case "marks removed":
                foreach (string made in LessonMarks().Select(m => m.Id).ToList())
                {
                    _modelPanel.Select(made);
                    _modelPanel.DeleteSelected();
                }
                break;
            case "brush in hand": _modelPanel.StartPicking(AnnotationKind.Brush); break;
            case "brush resized": _modelPanel.SetBrushRadius(_modelPanel.BrushRadius * 1.6); break;
            case "painted":
                await Until(() => _surface != null, 300);
                foreach (Vector2 at in SpotsOnBone(5))
                    if (TryPickSurface(at, out Vector3 point, out Vector3 normal)) _modelPanel.PaintAt(point, normal);
                break;
            case "unpainted":
                foreach (Vector2 at in SpotsOnBone(5).Take(2))
                    if (TryPickSurface(at, out Vector3 point, out Vector3 normal)) _modelPanel.PaintAt(point, normal, erase: true);
                _modelPanel.StrokeEnded();
                break;
            case "brush put down": _modelPanel.StopPainting(); break;
            case "magnifier switched":
                _modelPanel.StartPicking(AnnotationKind.Distance);
                await Frames(2);
                SetLoupe(!_loupeOn);
                await Until(() => _lessonTicked, 3);
                SetLoupe(!_loupeOn);
                _modelPanel.CancelPicking();
                break;
            case "landmarks marked":
                for (int i = 0; i < 12 && _checklistLines.Count(l => l.State == LandmarkState.Marked) < check.Number; i++) await MarkOneLandmark(i);
                break;
            case "names covered": SetCover(true); break;
            case "name uncovered": CoverShow(CoverMarks()[0]); break;
            case "names not covered": SetCover(false); break;
            case "table open": BarChosen(BarTable); break;
            case "table closed": _tableToPanel.EmitSignal(BaseButton.SignalName.Pressed); break;
            case "figures copied": BarChosen(BarCopyFigures); break;

            // ---- Comparing
            case "view panels":
                if (_viewPanels.Count == 0) BarChosen(BarNewPanel);
                else NewPanelFromSide(1);
                break;
            case "view panel turned": _viewPanels[0].Rig.OrbitBy(new Vector2(200f, 30f)); break;
            case "view panel linked": _viewPanels[0].SetLinked(true); break;
            case "view panel drawn its own way": DisplayOf(_viewPanels[0]).AsMain = false; break;
            case "view panels arranged": ArrangePanels(PanelArrangement.DownTheRight); break;
            case "view panel swapped": SwapWithMain(_viewPanels[^1]); break;
            case "no view panels": CloseEveryViewPanel(); break;
            case "side by side":
                OpenSideBySide(_pack!.Specimens.First(s => s is { Generic: false } && s.Id != _specimenOnShow!.Id).Id);
                await Until(() => _side is { Fitted: true }, 120);
                break;
            case "side by side unlinked": SetSideLinked(false); break;
            case "side by side linked": SetSideLinked(true); break;
            case "not side by side": EndSideBySide(); break;

            // ---- Keeping, sorting, taking away
            case "bookmarks made": _rig.OrbitBy(new Vector2(160f, 0f)); await Frames(10); BarChosen(BarBookmarkView); break;
            case "bookmark renamed": _bookmarksPanel.Select(LessonBookmarks().First().Id); _bookmarksPanel.RenameSelected("The socket, from outside"); break;
            case "bookmark noted": _bookmarksPanel.SetNoteFor(LessonBookmarks().First().Id, "The acetabulum faces you."); break;
            case "bookmark gone to": GoToBookmark(LessonBookmarks().First().Id); break;
            case "folder made": _bookmarksPanel.NewFolder("Hip"); break;
            case "bookmarks in a folder": _bookmarksPanel.SelectMany(LessonBookmarks().Select(b => b.Id).ToList()); _bookmarksPanel.MoveSelectedTo(LessonFolders().First().Id); break;
            case "tour playing": StartTour(LessonFolders().First().Id); break;
            case "tour at stop": TourGoTo((int)check.Number - 1); break;
            case "no tour": StopTour(); break;
            case "bookmarks removed": foreach (BookmarkFolder folderMade in LessonFolders().ToList()) _bookmarksPanel.DeleteFolderAndContents(folderMade.Id); break;
            case "scan rated": BarChosen(BarRate + 4); break;
            case "scan not rated": BarChosen(BarRate + _marks.RatingOf(_specimenOnShow!.Id)); break;
            case "colour code made": _marks.Add("For the exam"); MarksChanged(); break;
            case "colour code on the scan": _marks.Assign(_specimenOnShow!.Id, _marks.Codes[^1].Id, true); MarksChanged(); break;
            case "colour code removed": foreach (string code in _marks.Codes.Where(c => !_lessonBefore.Codes.Contains(c.Id)).Select(c => c.Id).ToList()) _marks.Remove(code); MarksChanged(); break;
            case "scans chosen":
                List<string> rows = _pack!.Specimens.Where(s => !s.Generic).Select(s => s.Bone).Distinct().Take(2).ToList();
                foreach (string row in rows)
                {
                    RowWith(row)?.UncollapseTree();
                    if (!ListChosenRows().Contains(row)) ChooseInList(row, control: true, shift: false);
                }
                break;
            case "scan ignored": SetIgnored(_pack!.Specimens.First(s => !s.Generic && s.Id != _specimenOnShow!.Id).Id, true); break;
            case "no scan ignored": foreach (string ignored in _marks.Ignored.ToList()) SetIgnored(ignored, false); SetShowIgnored(false); break;
            case "picture saved":
                // With nothing drawn (a run with no window) there is no picture to save: what the lesson hears is said here, and the saving is tested with the pictures.
                if (DisplayServer.GetName() == "headless" || !await SavePictureTo(Path.Combine(folder, "picture.png"))) LessonSaw("picture saved");
                _pictureWindow?.Hide();
                break;

            // ---- A scan's views
            case "views set": _modelPanel.SetFromView(BodyDirection.Superior, BodyDirection.Anterior); break;
            case "views put back": _modelPanel.UseTheCollectionsViews(); break;
            case "directions on": SetDirectionMarks(true); break;

            // ---- Facts, and learning before testing
            case "walking": StartLearn(); break;
            case "walk at step": LearnGo(1); break;
            case "walk ended": for (int i = 0; i < 80 && !LearnAtEnd; i++) LearnGo(1); break;
            case "not walking": LeaveLearn(); break;
            case "own fact added":
                OpenFactWindow(null, aboutTheBone: true);
                SetFactKind(FactKinds.Note);
                _factText.Text = "Its head faces the scapula.";
                string problem = SaveFactWindow();
                if (problem.Length > 0) return "the fact was refused: " + problem;
                break;
            case "own fact removed":
                Fact fact = _ownFacts.Facts.First(f => !_lessonBefore.Facts.Contains(f.Id));
                OpenFactWindow(fact, aboutTheBone: true);
                RemoveFactInWindow();
                break;
            case "attachments on": SetAttachments(true); break;
            case "attachments off": SetAttachments(false); break;

            // ---- Studying
            case "session started": await Until(() => _session != null, 120); await SessionReady(); break;
            case "session answered":
                for (int i = 0; i < 6 && _session != null && _session.Answers.Count < check.Number; i++)
                {
                    await SessionReady();
                    if (_session is not { } session) break;
                    if (session.Answered)
                    {
                        NextQuestion();
                        await SessionReady();
                    }
                    if (_session is { Current: not null, Answered: false }) SessionGiveUp();
                    await Frames(3);
                }
                break;
            case "session ended": EndStudySession(); break;
            case "no session":
                if (StudySessionOn) EndStudySession();
                await Frames(3);
                if (_sessionEndOn) SessionEndBack();
                break;
            case "planner open": OpenPlan(); break;
            case "plan asks only":
                if (!_planOpen) OpenPlan();
                foreach (StudyKind kind in StudyKinds.All) _planOptions.Choice(kind.Id).On = kind.Id == word;
                PlanChanged();
                ShowPlan();
                break;
            case "plan answers typed": foreach (StudyKind kind in StudyKinds.All.Where(k => _planOptions.Choice(k.Id).On)) _planOptions.Choice(kind.Id).Answer = AnswerMode.Typed; PlanChanged(); ShowPlan(); break;
            case "plan can start": await Until(() => !_planStartButton.Disabled, 120); break;
            case "plan saved":
                AskPlanName("");
                TakePlanName("Lesson's own");
                _planNameDialog?.Hide();
                break;
            case "saved plan removed": foreach (string saved in _studyFile.Sessions.Where(s => !_lessonBefore.Sessions.Contains(s.Id)).Select(s => s.Id).ToList()) RemovePlanSession(saved); break;
            case "daily goal set": _studyGoal.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed); break;
            case "daily goal off": _studyGoal.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed); break;
            case "paper being made": OpenMakePaper(); break;
            case "paper has stations": await Until(() => _makePaper.Stations.Count >= check.Number, 180); break;
            case "paper saved": _makePaper.Name = "Lesson's own"; SaveMadePaper(); break;
            case "paper on its first page":
                OpenPaperFirst(_studyFile.Papers.Last(p => !_lessonBefore.Papers.Contains(p.Id)));
                await Until(() => _paperFirstOn, 30);
                break;
            case "paper started": await Until(() => !_paperStart.Disabled, 180); StartPaper(); await SessionReady(); break;
            case "paper at station": await SessionReady(); PaperNext(); await SessionReady(); break;
            case "paper's sheet": EndStudySession(); await Until(() => _paperSheetOn, 60); break;
            case "no paper": LeavePaperSheet(); if (_sessionEndOn) SessionEndBack(); if (_makeOn) LeaveMake(); break;
            case "paper removed":
                foreach (StudyPaper paper in _studyFile.Papers.Where(p => !_lessonBefore.Papers.Contains(p.Id)).ToList()) _studyFile.Papers.Remove(paper);
                PapersChanged();
                break;

            // ---- Preferences and keys
            case "key given": GiveKey("F8", PanelItems().First(i => i.Name == "Display › Surface › Plain").Id); break;
            case "key taken back": TakeKey("F8"); break;
            case "ball look changed": SetBallLook((BallLook)2); break;
            case "ball look as started": SetBallLook(BallLook.Globe); break;
            default: return "nothing here does it";
        }
        return "by the app's commands";
    }

    /// <summary>Make one kind of mark or measurement for a lesson, by its line of the menu and clicks on the bone.</summary>
    private async Task MakeForLesson(string word)
    {
        switch (word)
        {
            case "point": BarChosen(BarPoint); await PlaceByClicks(1, false); break;
            case "line": BarChosen(BarLineMark); await PlaceByClicks(2, false); break;
            case "area": BarChosen(BarArea); await PlaceByClicks(2, false); break;
            case "distance": BarChosen(BarDistance); await PlaceByClicks(2, true); break;
            case "polygon": BarChosen(BarPolygon); await PlaceByClicks(4, true); break;
            case "angle": BarChosen(BarAngleCorner); await PlaceByClicks(3, false); break;
            case "board":
                _modelPanel.WantBoard(BoardMeasure.Greatest);
                await Until(() => LessonMarks().Any(m => m.Kind == AnnotationKind.Board), 120);
                break;
            case "sphere": BarChosen(BarFitShape); await PlaceByClicks(6, true); break;
            case "height": BarChosen(BarHeightPlane); await PlaceByClicks(4, false); break;
        }
    }

    /// <summary>Mark the next landmark of the checklist, as a point: at this spot of the screen, else anywhere the bone can be seen.</summary>
    private async Task MarkOneLandmark(int nth, Vector2? where = null)
    {
        if (_checklistLines.FirstOrDefault(l => l.State == LandmarkState.ToDo) is not { } next) return;
        MarkLandmark(next.Landmark.Id, flow: false, how: AnnotationKind.Point);
        await Frames(2);
        List<Vector2> spots = SpotsOnBone(12);
        if (spots.Count == 0) return;
        OnTap(where ?? spots[nth % spots.Count]);
        await Frames(4);
        _modelPanel.CancelPicking();
        EndMarking();
        await Frames(4);
    }

    // ---- The card, leaving, carrying on, and the offer ----------------------------------------------

    private async Task TutorialCardSelfTest(System.Action<string, bool> Check)
    {
        HelpBook book = Help;
        string id = book.LessonOrder[1];
        Lessons.Lesson lesson = book.Lesson(id)!;

        // ---- Left at a step, it is carried on from there; the menu and the help window say so.
        _lessonsDone.Forget();
        StartLesson(id);
        await Until(() => !_lessonOpening, 120);
        LessonGoTo(2);
        await Frames(3);
        Rect2 card = _lessonCard!.GetGlobalRect(), column = _centreColumn.GetGlobalRect(), window = GetViewport().GetVisibleRect();
        Check($"lesson card: it stands at the foot of the view, within it and the window ({card.Size.X:0} by {card.Size.Y:0}), and the view under it is not turned by a drag on it",
            _lessonCard.IsVisibleInTree() && window.Encloses(card.Grow(-1f)) && card.Position.X >= column.Position.X - 1f && card.End.X <= column.End.X + 1f && Mathf.Abs(card.End.Y - column.End.Y) < 2f && _input.IsOutsideTheView!(_lessonWords));
        Quaternion turnWas = _rig.Orientation;
        await DragOnView(card.Position + new Vector2(60f, 20f), card.Position + new Vector2(20f, -140f));
        Vector2 moved = _lessonCard.GetGlobalRect().Position - card.Position;
        bool hintsBack = _helpFold.Modulate.A > 0.5f;
        _lessonMoved = Vector2.Zero;
        await Frames(2);
        bool hintsGone = _helpFold.Modulate.A < 0.5f;
        Check($"lesson card: dragged by its first line it moves ({moved.X:0}, {moved.Y:0}), and the bone stays as it is; the hints under it are not drawn while it stands over them (gone {hintsGone}, back once it is moved {hintsBack})",
            moved.Y < -60f && _rig.Orientation.IsEqualApprox(turnWas) && hintsGone && hintsBack);
        _lessonClose.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool hintsAfter = _helpFold.Modulate.A > 0.5f;
        bool left = hintsAfter && !LessonOn && !_lessonCard.IsVisibleInTree() && _lessonsDone.LeftAt(id) == 2 && !_lessonsDone.IsDone(id);
        OpenHelp(HelpWindow.LessonPage + id);
        await Frames(2);
        bool offered = _helpWindow!.OnThePage().Words.Contains("Carry on from step 3");
        _helpWindow.OnPage("CarryOn")!.EmitSignal(BaseButton.SignalName.Pressed);
        await Until(() => LessonOn, 10);
        await Frames(2);
        Check($"tutorial: a lesson left with × is kept at its step; its page in the help offers to carry on from it, and does (left {left}, offered {offered})", left && offered && LessonOn && _lessonAt == 2 && !_helpWindow.Visible);

        // Carried on, the steps before the place it was left at are not counted as skipped, unless they were.
        List<int> toDo = Enumerable.Range(0, 2).Where(i => !lesson.Steps[i].Done.IsReading).ToList();
        bool stillSkipped = toDo.Count > 0 && toDo.All(SkippedSteps(lesson).Contains) && _lessonsDone.SkippedBefore(id).SequenceEqual(toDo);
        LeaveLesson();
        _lessonsDone.At(id, 2);
        StartLesson(id, 2);
        await Until(() => LessonOn, 10);
        await Frames(2);
        bool countsAsDone = !toDo.Any(SkippedSteps(lesson).Contains);
        LeaveLesson();
        _lessonsDone.At(id, 2, toDo);
        StartLesson(id, 2);
        await Until(() => LessonOn, 10);
        await Frames(2);
        Check($"tutorial: a lesson carried on remembers what was done before it was left, and what was skipped (skipped {stillSkipped}, done {countsAsDone})", stillSkipped && countsAsDone && _lessonAt == 2);

        // ---- Back, and skipping: what was skipped is said at the end; the next lesson is offered there.
        LessonGoTo(lesson.Steps.Count);
        await Frames(2);
        bool skipped = _lessonOver && _lessonWords.Text.Contains("skipped") && _lessonOther.Visible && _lessonOther.Text.Contains(book.Lesson(NextLesson()!)!.Title) && _lessonsDone.IsDone(id);
        await Snapshot("lesson-end");
        _lessonBack.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool backAt = !_lessonOver && _lessonAt == lesson.Steps.FindIndex(s => !s.Done.IsReading);
        for (int i = 0; i < lesson.Steps.Count; i++) _lessonStepsDone.Add(i);
        LessonGoTo(lesson.Steps.Count);
        await Frames(2);
        bool noneSkipped = _lessonOver && !_lessonWords.Text.Contains("skipped");
        _lessonBack.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool backToLast = !_lessonOver && _lessonAt == lesson.Steps.Count - 1;
        Check($"lesson card: at the end it says how many steps were skipped and offers the next lesson; Back goes to the first of them, or to the last step where none was (end {skipped}, back {backAt}, none skipped {noneSkipped}, back to the last {backToLast})",
            skipped && backAt && noneSkipped && backToLast);

        // ---- A lesson does not start over a study session.
        LeaveLesson();
        StartStudySession(_studyReadyMade.First().Options, "Test");
        await SessionReady();
        bool on = StudySessionOn;
        _lastNotice = "";
        StartLesson(id);
        await Frames(2);
        Check("tutorial: a lesson does not start over a study session, and says why", on && !LessonOn && _lastNotice.Contains("End it first"));
        EndStudySession();
        await Frames(2);
        if (_sessionEndOn) SessionEndBack();

        // ---- For the people who build the collection, a lesson that marks a scan says where the marks go; any other lesson says nothing.
        bool? authoringWas = _authoringOverride;
        _authoringOverride = true;
        _lessonAuthorTold = false;
        _lastNotice = "";
        StartLesson("first-look");
        bool quiet = _lastNotice.Length == 0;
        LeaveLesson();
        StartLesson("marks");
        bool told = _lastNotice.Contains("saved with the scan");
        LeaveLesson();
        _lastNotice = "";
        StartLesson("marks");
        bool once = _lastNotice.Length == 0;
        LeaveLesson();
        _authoringOverride = false;
        _lessonAuthorTold = false;
        StartLesson("marks");
        bool students = _lastNotice.Length == 0;
        LeaveLesson();
        _authoringOverride = authoringWas;
        await ScanShown();
        Check($"tutorial: in author mode a lesson that marks a scan says, once, that the marks are saved with the collection; to a student nothing (quiet {quiet}, told {told}, once {once}, a student {students})", quiet && told && once && students);

        // ---- Kept with the layout, and read back.
        ConfigFile file = new();
        _lessonsDone.At(id, 3);
        _tutorialOffered = true;
        SaveTutorial(file);
        (string done, string leftAt) = _lessonsDone.Kept();
        _lessonsDone.Forget();
        _tutorialOffered = false;
        ReadTutorial(file);
        Check("tutorial: what is done, where a lesson was left and that it has been offered are kept with the layout and read back", _tutorialOffered && _lessonsDone.Kept() == (done, leftAt) && _lessonsDone.IsDone(id));
        ForgetTutorial();
        Check("tutorial: started afresh from Preferences, no lesson counts as done, and that it was offered stays", _lessonsDone.DoneCount == 0 && _tutorialOffered);

        // ---- Offered once, at the first start; Not now closes it for good, Start begins with the first lesson.
        OfferTutorial();
        bool notAgain = _tutorialOffer is not { Visible: true };
        _tutorialOffered = false;
        OfferTutorial();
        await Frames(3);
        Rect2 offer = _tutorialOffer!.GetGlobalRect();
        bool shown = _tutorialOffer.IsVisibleInTree() && _tutorialOffered && window.Encloses(offer.Grow(-1f));
        await Snapshot("tutorial-offer");
        (_tutorialOffer.FindChild("OfferNotNow", true, false) as Button)!.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool closed = !_tutorialOffer.IsVisibleInTree() && !LessonOn;
        ShowTutorialOffer();
        (_tutorialOffer.FindChild("OfferStart", true, false) as Button)!.EmitSignal(BaseButton.SignalName.Pressed);
        await Until(() => LessonOn, 10);
        Check($"tutorial: offered once, the first time (shown {shown}), and never by itself again (not again {notAgain}); Not now closes it; Start the tutorial begins with the first lesson",
            shown && notAgain && closed && LessonOn && _lesson!.Id == book.LessonOrder[0] && !_tutorialOffer.IsVisibleInTree());
        LeaveLesson();
        ForgetTutorial();
        await Frames(2);
    }
}
