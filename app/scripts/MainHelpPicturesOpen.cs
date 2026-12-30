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
/// What is opened, or made, for a help picture (MainHelpPictures.cs): each
/// word of core HelpTopics.Opens, done by the app's own commands on the scan
/// shown, and all of it put back after. Marks are placed on the bone where
/// it is seen, under the names Bones gives by itself ("Point 1"): a help
/// picture never says that a spot is a landmark it may not be.
/// </summary>
public partial class Main
{
    /// <summary>The planner's column kept at its width for a picture, and how it was before.</summary>
    private (Control Column, Control.SizeFlags Flags, Vector2 Least)? _helpPinned;

    /// <summary>
    /// The spot of the bone on show nearest to a place in the outline it has
    /// on the screen: 0, 0 the outline's top left, 1, 1 its foot at the right.
    /// </summary>
    private Vector2 HelpSpot(float across, float down)
    {
        Aabb box = SubjectBox();
        List<Vector2> seen = Enumerable.Range(0, 8).Select(i => _rig.Camera.UnprojectPosition(box.GetEndpoint(i))).ToList();
        Rect2 outline = new(new Vector2(seen.Min(p => p.X), seen.Min(p => p.Y)), Vector2.Zero);
        outline = outline.Expand(new Vector2(seen.Max(p => p.X), seen.Max(p => p.Y))).Intersection(_viewArea.GetGlobalRect());
        Vector2 wanted = outline.Position + outline.Size * new Vector2(across, down);
        if (TryPickSurface(wanted, out _, out _)) return wanted;
        for (float far = 6f; far < outline.Size.Length(); far += 6f)
            for (int way = 0; way < 24; way++)
            {
                Vector2 at = wanted + Vector2.Right.Rotated(Mathf.Tau * way / 24f) * far;
                if (TryPickSurface(at, out _, out _)) return at;
            }
        return wanted;
    }

    /// <summary>Place a mark or a measurement by its line of the menu and clicks at these places of the bone.</summary>
    private async Task HelpMark(int line, bool finish, params (float Across, float Down)[] places)
    {
        BarChosen(line);
        // A line and an area follow the scan's surface, which is prepared the first time it is wanted.
        if (line is BarLineMark or BarArea) await Until(() => _surface != null, 300);
        foreach ((float across, float down) in places)
        {
            OnTap(HelpSpot(across, down));
            await Frames(2);
        }
        if (finish) _modelPanel.FinishPicking();
        await Until(() => !_modelPanel.IsPicking, 60);
        await Frames(2);
    }

    /// <summary>Turn to the slice's cut face, a little from one side, so that a picture looks into the bone.</summary>
    private async Task LookAtCutFace()
    {
        if (_section is not { } plane || _subject == null) return;
        Vector3 face = (_subject.GlobalTransform.Basis * V(plane.Axis)).Normalized() * (plane.KeepBeyond ? -1f : 1f);
        Vector3 across = face.Cross(Mathf.Abs(face.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        _rig.LookFrom((face * 0.82f + across * 0.5f + across.Cross(face) * 0.28f).Normalized(), across.Cross(face));
        await ViewSettled();
        await FillViewWithBone();
    }

    /// <summary>A session of one kind of question on the scan on show (or on every scan there is), its first question open.</summary>
    private async Task HelpSession(string kind, AnswerMode answer = AnswerMode.Choices, bool everyScan = false)
    {
        string scan = everyScan ? "" : _specimenOnShow!.Id;
        StudyOptions options = new() { Length = 4 };
        foreach (StudyKind k in StudyKinds.All) options.Choice(k.Id).On = k.Id == kind;
        options.Choice(kind).Answer = answer;
        StartStudySession(options, "Quick 10", scan);
        await SessionReady();
        await ViewSettled();
    }

    /// <summary>
    /// Marks for the checklist's first landmarks, as points anywhere the bone
    /// is seen: for pictures that show a list or a question. A picture that
    /// shows a landmark's name on the bone gives the spot where the first one is.
    /// </summary>
    private async Task HelpLandmarks(int count, Vector2? first = null)
    {
        for (int i = 0; i < count; i++) await MarkOneLandmark(i, i == 0 ? first : null);
        _modelPanel.Select("");
        RefreshChecklist();
        await Frames(3);
    }

    /// <summary>Open or make what a recipe names, the scan being shown. Returns what went wrong, or nothing.</summary>
    private async Task<string> OpenForHelpPicture(HelpTopics.Picture picture)
    {
        switch (picture.Open)
        {
            case "": return "";

            // ---- The window and finding a bone
            case "skeleton-panel": SetSkeletonShown(true); break;
            case "bookmarks-panel":
                foreach ((float turn, string name) in new[] { (0f, "From the front"), (260f, "From the side"), (520f, "From behind") })
                {
                    if (turn > 0f) _rig.OrbitBy(new Vector2(260f, 0f));
                    await ViewSettled();
                    if (AddBookmark() is { } kept) _bookmarksPanel.RenameSelected(name);
                    await Frames(3);
                }
                SetBookmarksShown(true);
                break;
            case "study-panel":
                SetStudyShown(true);
                await StudyCounted();
                break;
            case "find": FindTyped("knee"); break;
            case "map-card": ChooseOnMap("humerus_l"); break;
            case "turning-part": OpenRightPart(_turningPart); break;
            case "display-part": OpenRightPart(_displayPart); break;
            case "on-now":
                WantSection(SectionKind.AcrossLength, null);
                await Until(() => _section != null, 60);
                OpenRightPart(_onNowPart);
                break;

            // ---- Marks and measurements
            case "point": await HelpMark(BarPoint, false, (0.6f, 0.16f)); _modelPanel.Select(LastMade(), focus: false); OpenRightPart(_marksPart); break;
            case "line": await HelpMark(BarLineMark, false, (0.45f, 0.35f), (0.5f, 0.6f)); break;
            case "area": await HelpMark(BarArea, false, (0.5f, 0.12f), (0.6f, 0.15f)); break;
            case "marks":
                await HelpMark(BarPoint, false, (0.72f, 0.12f));
                await HelpMark(BarLineMark, false, (0.42f, 0.36f), (0.5f, 0.6f));
                await HelpMark(BarArea, false, (0.4f, 0.9f), (0.5f, 0.92f));
                _modelPanel.Select("");
                OpenRightPart(_marksPart);
                break;
            case "paint":
                _modelPanel.StartPicking(AnnotationKind.Brush);
                await Until(() => _surface != null, 300);
                _modelPanel.SetBrushRadius(_modelPanel.BrushRadius * 1.4);
                // A round patch of a smooth part, filled stroke beside stroke.
                for (float down = 0.6f; down <= 0.77f; down += 0.025f)
                    for (float across = 0.43f; across <= 0.72f; across += 0.03f)
                        if (new Vector2((across - 0.57f) / 0.14f, (down - 0.68f) / 0.085f).Length() <= 1f && TryPickSurface(HelpSpot(across, down), out Vector3 point, out Vector3 normal))
                            _modelPanel.PaintAt(point, normal);
                _modelPanel.StrokeEnded();
                _modelPanel.StopPainting();
                break;
            case "distance": await HelpMark(BarDistance, true, (0.2f, 0.1f), (0.7f, 0.86f)); break;
            case "polygon": await HelpMark(BarPolygon, true, (0.42f, 0.6f), (0.68f, 0.6f), (0.78f, 0.78f), (0.46f, 0.84f)); break;
            case "angle": await HelpMark(BarAngleCorner, false, (0.28f, 0.2f), (0.5f, 0.45f), (0.6f, 0.8f)); break;
            case "board":
                _modelPanel.WantBoard(BoardMeasure.Greatest);
                if (!await Until(() => OwnMarks().Any(m => m.Kind == AnnotationKind.Board), 180)) return "the board did not close";
                break;
            case "sphere": await HelpMark(BarFitShape, true, (0.58f, 0.84f), (0.72f, 0.82f), (0.55f, 0.9f), (0.68f, 0.9f), (0.8f, 0.88f), (0.62f, 0.95f), (0.74f, 0.95f)); break;
            case "circle": await HelpMark(BarFitShape + 1, true, (0.4f, 0.4f), (0.5f, 0.35f), (0.6f, 0.4f), (0.5f, 0.5f)); break;
            case "plane": await HelpMark(BarFitShape + 2, true, (0.4f, 0.2f), (0.55f, 0.2f), (0.5f, 0.3f)); break;
            case "cylinder":
                // Round the shaft and along it: some spots from the front, some from behind.
                BarChosen(BarFitShape + 3);
                foreach (float down in new[] { 0.45f, 0.5f, 0.55f }) { OnTap(HelpSpot(0.42f, down)); await Frames(1); OnTap(HelpSpot(0.58f, down)); await Frames(1); }
                Quaternion front = _rig.Orientation;
                _rig.TurnBy(Mathf.Pi, 0f, 0f);
                await ViewSettled();
                foreach (float down in new[] { 0.45f, 0.55f }) { OnTap(HelpSpot(0.5f, down)); await Frames(1); }
                _modelPanel.FinishPicking();
                _rig.TurnTo(front);
                await ViewSettled();
                if (!OwnMarks().Any(m => m.Kind == AnnotationKind.Fit)) return "the cylinder could not be fitted";
                break;
            case "height": await HelpMark(BarHeightPlane, false, (0.82f, 0.345f), (0.43f, 0.463f), (0.43f, 0.227f), (0.56f, 0.345f)); break;
            case "covered":
                await HelpMark(BarPoint, false, (0.72f, 0.12f));
                await HelpMark(BarPoint, false, (0.45f, 0.45f));
                await HelpMark(BarPoint, false, (0.4f, 0.92f));
                _modelPanel.Select("");
                SetCover(true);
                await Frames(3);
                CoverShow(CoverMarks()[0]);
                break;
            case "checklist": await HelpLandmarks(2); OpenRightPart(_checklistPart); break;
            case "marking":
                OpenRightPart(_checklistPart);
                if (_checklistLines.FirstOrDefault(l => l.State == LandmarkState.ToDo) is not { } next) return "there is no landmark to mark";
                MarkLandmark(next.Landmark.Id, flow: true);
                break;
            case "table":
                await HelpMark(BarDistance, true, (0.2f, 0.1f), (0.85f, 0.12f));
                await HelpMark(BarAngleCorner, false, (0.4f, 0.1f), (0.5f, 0.3f), (0.5f, 0.7f));
                await HelpMark(BarPoint, false, (0.45f, 0.45f));
                _modelPanel.WantBoard(BoardMeasure.Greatest);
                await Until(() => OwnMarks().Any(m => m.Kind == AnnotationKind.Board), 180);
                _modelPanel.Select("");
                BarChosen(BarTable);
                break;
            case "magnifier":
                SetLoupe(true);
                BarChosen(BarDistance);
                await Frames(2);
                OnTap(HelpSpot(0.4f, 0.4f));
                await Frames(2);
                Vector2 spot = HelpSpot(0.55f, 0.5f);
                for (int i = 0; i < 3; i++)
                {
                    PointAt(spot + new Vector2(i, 0f));
                    await Frames(2);
                }
                break;

            // ---- Slices
            case "slice": case "slice-face": case "two-ends": case "slice-outside": case "slice-box": case "kept-slice":
                WantSection(SectionKind.AcrossLength, null);
                if (!await Until(() => _section != null, 300)) return "the slice could not be laid";
                MoveSectionToShare(0.62);
                if (picture.Open is "two-ends" or "slice-outside")
                {
                    SetSlab(true);
                    SetSectionThickness((_sectionExtent.High - _sectionExtent.Low) * (picture.Open == "two-ends" ? 0.12 : 0.25));
                }
                if (picture.Open == "slice-outside") SetKeepOutside(true);
                if (picture.Open == "slice-box") SetBox(true);
                // Only a part of the bone is left to see: nearer, so that it is as large as another picture's bone.
                if (picture.Open is "two-ends" or "slice-box" or "slice") _rig.ZoomBy(picture.Open == "slice" ? 0.65f : 0.5f);
                if (picture.Open == "slice-face") await LookAtCutFace();
                await ViewSettled();
                await Until(() => _sectionFigures.Text.Length > 0, 30);
                await Frames(4);
                if (picture.Open == "kept-slice")
                {
                    KeepSectionAsFeature();
                    SetSection(null);
                }
                break;
            case "slice-facing": WantSection(SectionKind.FacingView, null); await Until(() => _section != null, 300); break;

            // ---- Comparing
            case "view-panels":
                foreach (int end in new[] { 0, 1, 4, 2 }) NewPanelFromSide(end);
                await Frames(3);
                ArrangePanels(PanelArrangement.InAGrid);
                _leftDock.Collapsed = _rightDock.Collapsed = true;
                break;
            case "side-by-side":
                _leftDock.Collapsed = _rightDock.Collapsed = true;
                await Frames(2);
                if (_pack!.Specimens.FirstOrDefault(s => s.Bone == _specimenOnShow!.Bone && s.Id != _specimenOnShow.Id) is not { } beside) return "there is no other scan of the bone";
                OpenSideBySide(beside.Id);
                if (!await Until(() => _side is { Fitted: true }, 120)) return "the other scan did not come";
                // Both the same way up, as a person would bring them before comparing: the scan lies as it was scanned, the model as the body stands.
                SetSideLinked(false);
                _rig.RollGoalBy(Mathf.Pi);
                if (_side is { Right: { } right, Held.Model.Views.Orientation: { } lies })
                {
                    (double[] from, double[] up) = AnatomicalFrame.ViewOf(lies, AnatomicalFrame.Directions[0]);
                    right.Rig.LookFrom(V(from), V(up));
                }
                await ViewSettled();
                await Frames(40);
                break;

            // ---- What is known
            case "facts":
                _modelPanel.Select("");
                ShowFactsPart();
                break;
            case "attachments": SetAttachments(true); break;

            // ---- Studying
            case "beyond-names":
                OpenPlan();
                _planBeyondOpen = true;
                ShowPlanBeyond();
                await Frames(2);
                await Until(() => _planCounting == null && !_planCountDue, 120);
                // The column scrolled to the group, as a person unfolding it sees it.
                if (_planAskScroll.FindChild("BeyondNames", true, false) is Control group)
                    _planAskScroll.ScrollVertical = Mathf.Max(0, Mathf.RoundToInt(group.GlobalPosition.Y - _planAskScroll.GlobalPosition.Y + _planAskScroll.ScrollVertical) - 4);
                // Its column kept at the width it has among the planner's four, so that it does not widen over the window when the others are hidden.
                if (AncestorsOf(_planBeyondBody, this).OfType<Control>().FirstOrDefault(c => c.GetParent() is HBoxContainer row && row.GetChildren().OfType<Control>().Count(o => o.Visible) > 1) is { } column)
                {
                    _helpPinned = (column, column.SizeFlagsHorizontal, column.CustomMinimumSize);
                    column.CustomMinimumSize = new Vector2(column.Size.X, column.CustomMinimumSize.Y);
                    column.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                }
                break;
            case "plan":
                OpenPlan();
                await Frames(2);
                await Until(() => _planCounting == null && !_planCountDue && !_planStartButton.Disabled, 120);
                break;
            case "question": await HelpSession("bone"); if (_session == null) return "the session did not start"; break;
            case "answered":
                await HelpSession("bone");
                if (_session == null) return "the session did not start";
                SessionTestAnswer(right: true);
                await Until(() => _session is not { Answered: false }, 10);
                break;
            case "find-it":
                await HelpLandmarks(2);
                await HelpSession("find");
                if (_session == null) return "the session did not start";
                break;
            case "mystery": await HelpSession("mystery"); if (_session == null) return "the session did not start"; break;
            case "learn":
                // The first step names the head of the humerus, and it is marked where it is; the others are only listed.
                await HelpLandmarks(4, HelpSpot(0.68f, 0.9f));
                _rightDock.Collapsed = true;
                await Frames(2);
                StartLearn();
                await ViewSettled();
                // A little further off, so that the head stands clear of the hints under the view.
                _rig.ZoomBy(1.35f);
                await ViewSettled();
                break;
            case "results":
                await HelpSession("bone", everyScan: true);
                for (int i = 0; i < 4 && _session is { Current: not null }; i++)
                {
                    if (!_session.Answered) SessionTestAnswer(right: i != 1);
                    await Frames(3);
                    NextQuestion();
                    await SessionReady();
                }
                if (StudySessionOn) EndStudySession();
                await Frames(3);
                if (_sessionEndOn) SessionEndBack();
                OpenStudyResults();
                break;
            case "study-settings":
                OpenStudySettings();
                await Frames(3);
                // From its first line, wherever it was left.
                foreach (ScrollContainer scroll in EveryNodeUnder(HelpWindowCalled("StudySettings")!).OfType<ScrollContainer>()) scroll.ScrollVertical = 0;
                break;
            case "paper-first": case "paper-station":
                await HelpLandmarks(3);
                StudyPaper paper = NewMakePaper();
                paper.Name = "Week 3: the arm";
                paper.Note = "The shoulder, the arm and the hand. Spelling counts.";
                paper.From.Regions.Add("upper_limb");
                paper.Count = 10;
                paper.Draw = StationDraw.Afresh;
                OpenPaperFirst(paper);
                if (!await Until(() => !_paperStart.Disabled, 180)) return "the paper has no stations";
                if (picture.Open == "paper-first") break;
                StartPaper();
                await SessionReady();
                await ViewSettled();
                break;
            case "make-paper":
                await HelpLandmarks(3);
                OpenMakePaper();
                if (!await Until(() => _makePaper.Stations.Count > 1, 180)) return "the paper has no stations";
                // Its cards' small views come one after another, where there is a window to draw them.
                if (DisplayServer.GetName() != "headless") await Until(() => EveryNodeUnder(_planPage!).OfType<TextureRect>().Count(r => r.IsVisibleInTree() && r.Texture != null) >= System.Math.Min(4, _makePaper.Stations.Count), 90);
                break;

            // ---- Windows of the app's own, and strips over the view
            case "tour":
                BookmarkFolder folder = _bookmarksPanel.NewFolder("The upper arm");
                foreach ((string name, string note) in new[] { ("From the front", "Start here. The scan lies with its elbow end up, and the round head at the foot."), ("From behind", "The deep hollow above the joint takes the point of the elbow.") })
                {
                    if (AddBookmark() is not { } stop) return "a view could not be bookmarked";
                    _bookmarksPanel.RenameSelected(name);
                    _bookmarksPanel.SetNoteFor(stop.Id, note);
                    _bookmarksPanel.Select(stop.Id);
                    _bookmarksPanel.MoveSelectedTo(folder.Id);
                    _rig.TurnBy(Mathf.Pi, 0f, 0f);
                    await ViewSettled();
                }
                StartTour(folder.Id);
                break;
            case "pictures": BarChosen(BarPicture); break;
            case "sheet": BarChosen(BarSheet); break;
            case "about": BarChosen(BarAbout); await Until(() => _aboutFigures != null, 120); break;
            case "model-folders": OpenModelFolders(); break;
            case "sources": OpenSources(); break;
            case "scale": BarChosen(BarUnits); break;
            case "rulers": OpenRulerOptions(); break;
            case "preferences": OpenPreferences(PreferencePart.OpeningScans); break;
            case "keys": OpenPreferences(PreferencePart.Keys); break;
            case "colour-codes":
                foreach (string code in new[] { "Fracture", "For the exam" })
                    if (_marks.Codes.All(c => c.Name != code)) _marks.Add(code);
                MarksChanged();
                OpenColourCodes();
                break;
            case "set-up": OpenRightPart(_setupPart); break;
            case "help": OpenHelp(HelpWindow.TopicPage + "gyro-ball"); break;
            case "tutorial":
                _lessonsDone.Forget();
                StartLesson("turning-a-bone");
                if (!await Until(() => LessonOn && !_lessonOpening, 60)) return "the lesson did not start";
                LessonGoTo(1);
                break;
            case "this-scan": _bar.OpenAt(MenuThisScan, _viewArea.GetGlobalRect().Position + new Vector2(60f, 60f)); break;
            default: return $"nothing opens \"{picture.Open}\"";
        }
        await Frames(4);
        return "";
    }

    /// <summary>The person's own marks on the scan on show: in a picture run, those made for the picture.</summary>
    private List<Annotation> OwnMarks() => _modelPanel.AllAnnotations().Where(a => _modelPanel.MayEdit(a.Id)).ToList();

    private string LastMade() => OwnMarks().LastOrDefault()?.Id ?? "";

    /// <summary>Close and take away everything a recipe opened or made, the window as it was.</summary>
    private async Task CloseAfterHelpPicture(HelpTopics.Picture picture)
    {
        if (picture.Open.Length > 0)
        {
            _bar.Close();
            foreach (Window window in EveryNodeUnder(this).OfType<Window>().Where(w => w.Visible).ToList()) window.Hide();
            LeaveLesson();
            StopTour();
            LeaveLearn();
            if (StudySessionOn) EndStudySession(toTheEnd: false);
            if (_paperFirstOn) LeavePaperFirst();
            if (_paperSheetOn) LeavePaperSheet();
            if (_sessionEndOn) SessionEndBack();
            if (_makeOn) LeaveMake();
            _makeKept = null;
            if (_helpPinned is { } pinned && IsInstanceValid(pinned.Column))
            {
                pinned.Column.SizeFlagsHorizontal = pinned.Flags;
                pinned.Column.CustomMinimumSize = pinned.Least;
            }
            _helpPinned = null;
            _planBeyondOpen = false;
            if (_planOpen) ClosePlan();
            CloseEveryViewPanel();
            if (_side != null) EndSideBySide();
            if (_tableInPanel) _tableToPanel.EmitSignal(BaseButton.SignalName.Pressed);
            EndMarking();
            _modelPanel.CancelPicking();
            _modelPanel.StopPainting();
            SetCover(false);
            SetAttachments(false);
            foreach (string made in OwnMarks().Select(m => m.Id).ToList())
            {
                _modelPanel.Select(made);
                _modelPanel.DeleteSelected();
            }
            _modelPanel.Select("");
            foreach (BookmarkFolder folder in _bookmarks.Folders.ToList()) _bookmarksPanel.DeleteFolderAndContents(folder.Id);
            _bookmarksPanel.SelectMany(_bookmarks.Bookmarks.Select(b => b.Id).ToList());
            _bookmarksPanel.DeleteSelected();
            foreach (string code in _marks.Codes.Select(c => c.Id).ToList()) _marks.Remove(code);
            FindTyped("");
            _studyProgress = new StudyProgress();
            _studyStale = true;
            _rightDock.Collapsed = false;
            PutRightPartsBack();
            StartLeftAsStarted();
        }
        ResetDisplay();
        SetLight(DefaultLight);
        SetRulersOrGrid(true, false);
        SetRulersOrGrid(false, false);
        await Frames(3);
    }
}
