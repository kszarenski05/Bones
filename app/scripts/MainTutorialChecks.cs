// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// How a lesson knows that a step has been done: each way of core
/// Lessons.Checks, looked for in the window as it stands. Most ask how
/// things are now (the surface is plain); some what has changed since the
/// step began (turned so far, a mark renamed); some what has been made
/// since the lesson began (a point, a bookmark), so that a step stays done
/// if it is come back to. A few things leave no trace to look at (a picture
/// saved): the place that does them says so, through LessonSaw.
/// </summary>
public partial class Main
{
    /// <summary>What there was before the lesson: what it has you make is told from what was yours.</summary>
    private sealed class LessonStart
    {
        /// <summary>The marks and measurements of each scan, as each was first seen in the lesson.</summary>
        public readonly Dictionary<string, HashSet<string>> Marks = new();
        public HashSet<string> Bookmarks = new(), Folders = new(), Codes = new(), Ignored = new(), Facts = new(), Sessions = new(), Papers = new(), Keys = new();
    }

    /// <summary>How things stood when the step began, and what has been added up since.</summary>
    private sealed class StepStart
    {
        public Quaternion Seen = Quaternion.Identity;
        public float Turned, Rolled, Distance = 1f;
        public (string Way, float Angle, int Sign, int Axis) Spin;
        public string Parts = "";
        public int TextStep;
        public Vector3 Light;
        public string MapLook = "";
        public SectionPlane? Slice;
        public Dictionary<string, (string Name, string Note, string Colour, bool Shown, string Label)> Marks = new();
        public string Redo = "";
        public bool CouldRedo, Loupe;
        public double Brush;
        public int Paint, PaintMost;
        public Dictionary<string, (string Name, string Note)> Bookmarks = new();
        public Dictionary<ViewPanel, Quaternion> Panels = new();
        public BallLook Ball;
    }

    private LessonStart _lessonBefore = new();
    private StepStart _stepBefore = new();
    /// <summary>What has been said to have happened since the step began.</summary>
    private readonly HashSet<string> _lessonHeard = new();

    /// <summary>Something a lesson may be waiting for has happened, that leaves nothing to look at afterwards.</summary>
    private void LessonSaw(string what)
    {
        if (LessonOn) _lessonHeard.Add(what);
    }

    /// <summary>A lesson begins: what there is already is the person's own.</summary>
    private void LessonBegins()
    {
        LoadStudyFiles();
        _lessonBefore = new LessonStart
        {
            Bookmarks = _bookmarks.Bookmarks.Select(b => b.Id).ToHashSet(),
            Folders = _bookmarks.Folders.Select(f => f.Id).ToHashSet(),
            Codes = _marks.Codes.Select(c => c.Id).ToHashSet(),
            Ignored = _marks.Ignored.ToHashSet(),
            Facts = _ownFacts.Facts.Select(f => f.Id).ToHashSet(),
            Sessions = _studyFile.Sessions.Select(s => s.Id).ToHashSet(),
            Papers = _studyFile.Papers.Select(p => p.Id).ToHashSet(),
            Keys = _keys.Where(k => k.Value != KeyOff).Select(k => k.Key).ToHashSet(),
        };
        LessonStepBegins();
    }

    /// <summary>A step begins: how things stand now.</summary>
    private void LessonStepBegins()
    {
        _lessonHeard.Clear();
        _lessonTicked = false;
        _lessonLookAt = 0;
        SeeLessonMarks();
        _stepBefore = new StepStart
        {
            Seen = _rig.Orientation,
            Distance = _rig.DistanceGoal,
            Spin = (_spinWay.ToString(), _spinAngle, _spinSign, _spinAxis),
            Parts = RightPartsOrder(),
            TextStep = Look.Step,
            Light = _lightDirection,
            MapLook = MapLookWords(),
            Slice = _section,
            Marks = _modelPanel.AllAnnotations().ToDictionary(a => a.Id, WordsOfMark),
            Redo = _modelPanel.RedoWhat,
            CouldRedo = _modelPanel.CanRedo,
            Loupe = _loupeOn,
            Brush = _modelPanel.BrushRadius,
            Paint = _modelPanel.LivePaint?.Count ?? 0,
            PaintMost = _modelPanel.LivePaint?.Count ?? 0,
            Bookmarks = _bookmarks.Bookmarks.ToDictionary(b => b.Id, b => (b.Name, b.Note)),
            Panels = _viewPanels.ToDictionary(p => p, p => p.Rig.Orientation),
            Ball = _ballLook,
        };
        // A step come back to that was done stays done.
        if (_lessonStepsDone.Contains(_lessonAt)) _lessonTicked = true;
    }

    private static (string, string, string, bool, string) WordsOfMark(Annotation mark) =>
        (mark.Name, mark.Note, mark.Colour, mark.Shown, mark.Label == null ? "" : string.Join(",", mark.Label));

    /// <summary>The marks of a scan seen for the first time in the lesson were there before it.</summary>
    private void SeeLessonMarks()
    {
        if (_specimenOnShow is { } scan && _modelPanel.Model?.Specimen.Id == scan.Id && !_lessonBefore.Marks.ContainsKey(scan.Id))
            _lessonBefore.Marks[scan.Id] = _modelPanel.AllAnnotations().Select(a => a.Id).ToHashSet();
    }

    private string RightPartsOrder() => string.Join(",", _modelPanel.Parts.GetChildren().OfType<Part>().Select(p => p.Title));

    private string MapLookWords() => System.Text.Json.JsonSerializer.Serialize(_colourMap == ColourMap.Thickness ? _thicknessLook : _curvatureLook);

    /// <summary>Each frame: add up what is turned and rolled by hand, and how much paint there has been.</summary>
    private void FollowLesson()
    {
        SeeLessonMarks();
        Quaternion now = _rig.Orientation;
        if (!now.IsEqualApprox(_stepBefore.Seen))
        {
            if (!_spinButton.ButtonPressed && !_rockOn)
            {
                // In the eye's own axes: across and up and down is a turn, about the line of sight a roll.
                Quaternion by = (_stepBefore.Seen.Inverse() * now).Normalized();
                if (by.W < 0f) by = new Quaternion(-by.X, -by.Y, -by.Z, -by.W);
                float angle = by.GetAngle();
                if (angle > 1e-5f)
                {
                    Vector3 way = by.GetAxis() * Mathf.RadToDeg(angle);
                    _stepBefore.Turned += way.Length();
                    _stepBefore.Rolled += Mathf.Abs(way.Z);
                }
            }
            _stepBefore.Seen = now;
        }
        if (_modelPanel.IsPainting) _stepBefore.PaintMost = System.Math.Max(_stepBefore.PaintMost, _modelPanel.LivePaint?.Count ?? 0);
    }

    // ---- What has been made in the lesson ------------------------------------------------------

    private List<Annotation> LessonMarks()
    {
        if (_specimenOnShow is not { } scan || !_lessonBefore.Marks.TryGetValue(scan.Id, out HashSet<string>? before)) return new List<Annotation>();
        return _modelPanel.AllAnnotations().Where(a => !before.Contains(a.Id)).ToList();
    }

    private static bool IsMarkOf(Annotation mark, string word) => word switch
    {
        "point" => mark.Kind == AnnotationKind.Point,
        "line" => mark.Kind == AnnotationKind.Line,
        "area" => mark.Kind == AnnotationKind.Area,
        "paint" => mark.Kind == AnnotationKind.Brush && mark.Painted.Count > 0,
        "distance" => mark.Kind == AnnotationKind.Distance,
        "polygon" => mark.Kind == AnnotationKind.Polygon,
        "angle" => mark.Kind == AnnotationKind.Angle,
        "board" => mark.Kind == AnnotationKind.Board,
        "height" => mark.Kind == AnnotationKind.Height,
        "slice" => mark.Kind == AnnotationKind.Section,
        "sphere" or "circle" or "plane" or "cylinder" => mark.Kind == AnnotationKind.Fit && mark.Fit == word,
        _ => false,
    };

    private IEnumerable<Bookmark> LessonBookmarks() => _bookmarks.Bookmarks.Where(b => !_lessonBefore.Bookmarks.Contains(b.Id));
    private IEnumerable<BookmarkFolder> LessonFolders() => _bookmarks.Folders.Where(f => !_lessonBefore.Folders.Contains(f.Id));

    // ---- Is it done? ---------------------------------------------------------------------------

    private static bool SameWord(string a, string b) => string.Equals(a.Trim(), b.Trim(), System.StringComparison.OrdinalIgnoreCase);

    /// <summary>A bone by its own id, or by its name without a side ("femur" for either femur).</summary>
    private static bool IsBoneCalled(string id, string wanted) => id == wanted || (id.Length > 0 && StudyKeys.WithoutSide(id) == wanted);

    /// <summary>A part of the right edge by its title. The last is called Views on a scan of the collection and Set up on a person's own: either name finds it.</summary>
    private Part? RightPartCalled(string title) =>
        title == "Views" ? _setupPart : RightParts.Select(p => p.Part).FirstOrDefault(p => p != null && SameWord(p.Title, title));

    private bool WindowCalledIsOpen(string title) =>
        EveryNodeUnder(this).OfType<Window>().Any(w => w.Visible && w is not PopupMenu && w.Title.StartsWith(title, System.StringComparison.OrdinalIgnoreCase));

    /// <summary>The eye looks straight along one of the ends of the turning ball, within 2°.</summary>
    private bool LooksAlongAnEnd()
    {
        Vector3 from = _rig.ViewBasis.Z.Normalized();
        for (int end = 0; end < 6; end++)
        {
            Vector3 way = OrientationOnShow() is { } orientation ? V(AnatomicalFrame.ViewOf(orientation, AnatomicalFrame.Directions[end]).From) : PlainEnds[end];
            if (from.Dot(way.Normalized()) > 0.99939f) return true;
        }
        return false;
    }

    private double SliceShare() => _section is { } plane && _sectionExtent.High > _sectionExtent.Low ? (plane.At - _sectionExtent.Low) / (_sectionExtent.High - _sectionExtent.Low) * 100 : -1;

    /// <summary>Whether a step's check is met by the window as it stands.</summary>
    private bool LessonStepIsDone(Lessons.Check check)
    {
        StepStart before = _stepBefore;
        string word = check.Word;
        switch (check.Phrase)
        {
            case "read": return true;

            // ---- What is on show
            case "showing": return word == HelpTopics.WholeSkeleton ? _mapOnShow : _specimenOnShow?.Id == word && _subject != null && !ScanIsLoading;
            case "bone chosen": return _mapOnShow && IsBoneCalled(_mapChosen, word);
            case "found by typing": return _lessonHeard.Contains("found by typing");

            // ---- Turning, sliding, zooming
            case "turned": return before.Turned >= check.Number;
            case "rolled": return before.Rolled >= check.Number;
            case "zoomed": return _rig.DistanceGoal / before.Distance is > 1.25f or < 0.8f;
            case "slid": return !_rig.IsCentred;
            case "centred": return _rig.IsCentred && _rig.TurnsAboutTheMiddle;
            case "starting view": return _rig.IsAtHome;
            case "looking along an end": return before.Turned >= 45f && !_rig.IsMoving && LooksAlongAnEnd();
            case "named view": return before.Turned >= 20f && !_rig.IsMoving && NamedViewOnShow().Length > 0;
            case "turning point chosen": return !_rig.TurnsAboutTheMiddle;
            case "zoomed to a box": return _lessonHeard.Contains("zoomed to a box");
            case "spinning": return _spinButton.ButtonPressed;
            case "not spinning": return !_spinButton.ButtonPressed;
            case "spin way changed": return _spinButton.ButtonPressed && before.Spin != (_spinWay.ToString(), _spinAngle, _spinSign, _spinAxis);
            case "rocking": return _rockOn;
            case "not rocking": return !_rockOn;

            // ---- The window
            case "left panel": return word switch { "skeleton" => SkeletonShown, "bookmarks" => BookmarksShown, "study" => StudyShown, _ => false };
            case "left panel folded": return _leftDock.Collapsed;
            case "right edge open": return !_rightDock.Collapsed;
            case "right edge folded": return _rightDock.Collapsed;
            case "part open": return !_rightDock.Collapsed && RightPartCalled(word) is { Open: true } && !_tableInPanel;
            case "part moved": return RightPartsOrder() != before.Parts;
            case "nothing on now": return _onNowEmpty.GetParent<Control>().Visible;
            case "text size changed": return Look.Step != before.TextStep;
            case "full screen": return _fullScreen;
            case "not full screen": return !_fullScreen;
            case "window as started": return _lessonHeard.Contains("window as started");
            case "window open": return WindowCalledIsOpen(word);
            case "window closed": return !WindowCalledIsOpen(word);
            case "help opened": return _lessonHeard.Contains("help opened");

            // ---- How the bone is drawn
            case "surface": return _surfaceMode == word switch { "plain" => SurfaceMode.PlainBone, "see-through" => SurfaceMode.SeeThrough, _ => SurfaceMode.AsScanned };
            case "relief": return _relief == word switch { "off" => Relief.Off, "strong" => Relief.Strong, _ => Relief.Soft };
            case "edges on": return _edgeShading;
            case "light": return _lightChoice.On == word switch { "headlight" => 1, "raking" => 2, _ => 0 };
            case "light moved": return _lightDirection.Normalized().Dot(before.Light.Normalized()) < 0.985f;
            case "triangles on": return _triangles;
            case "projection": return _rig.Parallel == (word == "parallel");
            case "background": return _backdrop == word switch { "grey" => Backdrop.Mid, "white" => Backdrop.White, "black" => Backdrop.Black, _ => Backdrop.Dark };
            case "scale bar on": return _scaleBarShown;
            case "directions on": return _directionMarksShown;
            case "rulers on": return _rulerSettings.Rulers;
            case "grid on": return _rulerSettings.Grid;
            case "rulers and grid off": return !_rulerSettings.Rulers && !_rulerSettings.Grid;
            case "units": return (Measure.Unit == LengthUnit.Inches) == (word == "inches");
            case "display as started": return DisplayIsAsStarted;
            case "map": return word == "none" ? _colourMap == ColourMap.None : _colourMap == (word == "thickness" ? ColourMap.Thickness : ColourMap.Curvature) && _mapDrawn != null;
            case "map read": return _colourMap != ColourMap.None && _mapLegend.Here.Length > 0;
            case "map detail": return _mapDetail == word switch { "fine" => SurfaceCurvature.Detail.Fine, "broad" => SurfaceCurvature.Detail.Broad, _ => SurfaceCurvature.Detail.Medium };
            case "map colours changed": return MapLookWords() != before.MapLook;
            case "map colours as started": return _curvatureLook.IsAsStarted && _thicknessLook.IsAsStarted;

            // ---- Slices
            case "slice on": return _section != null;
            case "slice off": return _section == null;
            case "slice moved": return _section is { } moved && before.Slice is { } from && System.Math.Abs(moved.At - from.At) > (_sectionExtent.High - _sectionExtent.Low) * 0.015;
            case "slice at": return System.Math.Abs(SliceShare() - check.Number) < 1.0;
            case "slice flipped": return _section is { } turned && before.Slice is { } was && Enumerable.Range(0, 3).Sum(i => turned.FaceDirection[i] * was.FaceDirection[i]) < 0;
            case "slice tilted": return _section is { Kind: SectionKind.Free };
            case "slice two ends": return _section is { IsSlab: true, IsBox: false };
            case "slice keeps outside": return _section is { KeepsOutside: true };
            case "slice box": return _section is { IsBox: true };
            case "slice by three points": return _section is { Kind: SectionKind.ThreePoints };
            case "slice kept": return LessonMarks().Any(m => IsMarkOf(m, "slice"));

            // ---- Marks and measurements
            case "made": return LessonMarks().Any(m => IsMarkOf(m, word));
            case "mark chosen": return _modelPanel.SelectedId.Length > 0;
            case "mark renamed": return MarkChanged((now, was) => now.Name.Trim().Length > 0 && now.Name != was.Name) && !_modelPanel.Renaming;
            case "mark noted": return MarkChanged((now, was) => now.Note.Trim().Length > 0 && now.Note != was.Note);
            case "mark coloured": return MarkChanged((now, was) => now.Colour != was.Colour);
            case "name moved": return MarkChanged((now, was) => now.Label != was.Label);
            case "mark hidden": return LessonMarks().Any(m => !m.Shown) || MarkChanged((now, was) => was.Shown && !now.Shown);
            case "marks shown": return LessonMarks().All(m => m.Shown);
            case "undone": return _modelPanel.CanRedo && (!before.CouldRedo || _modelPanel.RedoWhat != before.Redo);
            case "marks removed": return LessonMarks().Count == 0 && !PlacingSomething;
            case "brush in hand": return _modelPanel.IsPainting;
            case "brush put down": return !_modelPanel.IsPainting;
            case "brush resized": return System.Math.Abs(_modelPanel.BrushRadius / System.Math.Max(before.Brush, 1e-6) - 1) > 0.05;
            case "painted": return _modelPanel.IsPainting && (_modelPanel.LivePaint?.Count ?? 0) > before.Paint;
            case "unpainted": return _modelPanel.IsPainting && (_modelPanel.LivePaint?.Count ?? 0) < before.PaintMost;
            case "magnifier switched": return _loupeOn != before.Loupe;
            case "landmarks marked": return _checklistLines.Count(l => l.State == LandmarkState.Marked) >= check.Number;
            case "names covered": return _cover.On;
            case "name uncovered": return _cover.On && _coverShownCount > 0;
            case "names not covered": return !_cover.On;
            case "table open": return _tableInPanel || _tableWindow is { Visible: true };
            case "table closed": return !_tableInPanel && _tableWindow is not { Visible: true };
            case "figures copied": return _lessonHeard.Contains("figures copied");

            // ---- Comparing
            case "view panels": return _viewPanels.Count >= check.Number;
            case "no view panels": return _viewPanels.Count == 0;
            case "view panel turned": return _viewPanels.Any(p => before.Panels.TryGetValue(p, out Quaternion then) && Mathf.Abs(p.Rig.Orientation.Normalized().Dot(then.Normalized())) < 0.99f);
            case "view panel linked": return _viewPanels.Any(p => p.Linked);
            case "view panels arranged": return _lessonHeard.Contains("view panels arranged");
            case "view panel drawn its own way": return _viewPanels.Any(p => !DisplayOf(p).AsMain);
            case "view panel swapped": return _lessonHeard.Contains("view panel swapped");
            case "side by side": return _side != null;
            case "not side by side": return _side == null;
            case "side by side unlinked": return _side is { Linked: false };
            case "side by side linked": return _side is { Linked: true };

            // ---- Keeping, sorting, taking away
            case "bookmarks made": return LessonBookmarks().Count() >= check.Number;
            case "bookmark renamed": return _bookmarks.Bookmarks.Any(b => before.Bookmarks.TryGetValue(b.Id, out (string Name, string Note) then) && then.Name != b.Name);
            case "bookmark noted": return _bookmarks.Bookmarks.Any(b => b.Note.Trim().Length > 0 && (!before.Bookmarks.TryGetValue(b.Id, out (string Name, string Note) then) || then.Note != b.Note));
            case "bookmark gone to": return _lessonHeard.Contains("bookmark gone to");
            case "folder made": return LessonFolders().Any();
            case "bookmarks in a folder": return _bookmarks.Folders.Any(f => LessonBookmarks().Count(b => b.Folder == f.Id) >= check.Number);
            case "bookmarks removed": return !LessonBookmarks().Any() && !LessonFolders().Any();
            case "tour playing": return TourOn;
            case "tour at stop": return _tour is { } tour && tour.At + 1 >= check.Number;
            case "no tour": return !TourOn;
            case "scan rated": return _specimenOnShow is { } rated && _marks.RatingOf(rated.Id) > 0;
            case "scan not rated": return _specimenOnShow is { } unrated && _marks.RatingOf(unrated.Id) == 0;
            case "colour code made": return _marks.Codes.Any(c => !_lessonBefore.Codes.Contains(c.Id));
            case "colour code on the scan": return _specimenOnShow is { } coded && _marks.CodesOn(coded.Id).Count > 0;
            case "colour code removed": return _marks.Codes.All(c => _lessonBefore.Codes.Contains(c.Id));
            case "scans chosen": return ListChosenScans().Count >= check.Number;
            case "scan ignored": return _marks.Ignored.Any(id => !_lessonBefore.Ignored.Contains(id));
            case "no scan ignored": return _marks.Ignored.All(_lessonBefore.Ignored.Contains);
            case "picture saved": return _lessonHeard.Contains("picture saved");

            // ---- A scan's views
            case "views set": return _modelPanel.Model?.Views.Orientation != null;
            case "views put back": return _modelPanel.Model is { OwnViews: false };

            // ---- Facts, and learning before testing
            case "own fact added": return _ownFacts.Facts.Any(f => !_lessonBefore.Facts.Contains(f.Id));
            case "own fact removed": return _ownFacts.Facts.All(f => _lessonBefore.Facts.Contains(f.Id));
            case "attachments on": return _attachmentsOn;
            case "attachments off": return !_attachmentsOn;
            case "walking": return LearnOn;
            case "walk at step": return LearnOn && _learnAt + 1 >= check.Number;
            case "walk ended": return LearnOn && LearnAtEnd;
            case "not walking": return !LearnOn;

            // ---- Studying
            case "session started": return _session != null && !PaperOn;
            case "session answered": return !PaperOn && ((_session?.Answers.Count ?? 0) >= check.Number || (_sessionOver?.Answers.Count ?? 0) >= check.Number);
            case "session ended": return _sessionEndOn;
            case "no session": return !StudySessionOn && !_sessionEndOn;
            case "planner open": return _planOpen && !_makeOn;
            case "plan asks only": return _planOpen && _planOptions.Choice(word).On && StudyKinds.All.All(k => k.Id == word || !_planOptions.Choice(k.Id).On);
            case "plan answers typed": return _planOpen && StudyKinds.All.Any(k => _planOptions.Choice(k.Id) is { On: true, Answer: AnswerMode.Typed });
            case "plan can start": return _planOpen && !_planStartButton.Disabled;
            case "plan saved": return _studyFile.Sessions.Any(s => !_lessonBefore.Sessions.Contains(s.Id));
            case "saved plan removed": return _studyFile.Sessions.All(s => _lessonBefore.Sessions.Contains(s.Id));
            case "daily goal set": return _studyFile.Settings.DailyGoal > 0;
            case "daily goal off": return _studyFile.Settings.DailyGoal == 0;
            case "paper being made": return _makeOn;
            case "paper has stations": return _makeOn && _makePaper.Stations.Count >= check.Number;
            case "paper saved": return _studyFile.Papers.Any(p => !_lessonBefore.Papers.Contains(p.Id));
            case "paper on its first page": return _paperFirstOn;
            case "paper started": return PaperOn;
            case "paper at station": return PaperOn && _paperStationOn >= check.Number;
            case "paper's sheet": return _paperSheetOn;
            case "no paper": return !PaperOn && !_paperFirstOn && !_paperSheetOn && !_makeOn;
            case "paper removed": return _studyFile.Papers.All(p => _lessonBefore.Papers.Contains(p.Id));

            // ---- Preferences and keys
            case "key given": return _keys.Any(k => k.Value != KeyOff && !_lessonBefore.Keys.Contains(k.Key));
            case "key taken back": return _keys.All(k => k.Value == KeyOff || _lessonBefore.Keys.Contains(k.Key));
            case "ball look changed": return _ballLook != before.Ball;
            case "ball look as started": return _ballLook == BallLook.Globe;
        }
        GD.PushWarning($"A lesson waits for \"{check}\", which nothing looks for.");
        return false;
    }

    /// <summary>Whether a mark that was there as the step began, or has been made since, differs from how it was.</summary>
    private bool MarkChanged(System.Func<(string Name, string Note, string Colour, bool Shown, string Label), (string Name, string Note, string Colour, bool Shown, string Label), bool> differs)
    {
        foreach (Annotation mark in _modelPanel.AllAnnotations())
            if (_stepBefore.Marks.TryGetValue(mark.Id, out (string Name, string Note, string Colour, bool Shown, string Label) was) && differs(WordsOfMark(mark), was)) return true;
        return false;
    }
}
