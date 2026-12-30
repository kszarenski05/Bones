// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;
using Side = Bones.Core.Side;

namespace Bones;

/// <summary>
/// The study mode's Stage 3, a session (S1's and S2's question boards): the
/// question in the Study panel, the scan in the view with its name, source
/// and marks hidden until it is answered, the right edge folded. Answers
/// are chosen from four, found in every name, typed, or clicked on the
/// bone; then, when the session asks, how sure; then the mark, in words,
/// with spelling advice and the feature's note; Next, a hint, Skip, I
/// don't know, time limits, exam mode, End the session. A close view of a
/// part stays close, and a section is seen face on, until answered; the
/// surface is as the session was planned. The core (`StudySession`) marks
/// and keeps everything; this shows it.
/// </summary>
public partial class Main
{
    private StudySession? _session;
    /// <summary>The session just ended, for the end of a session (Stage 4).</summary>
    private StudySession? _sessionOver;
    private SessionRecord? _sessionOverRecord;
    private StudyOptions _sessionOptions = new();
    private string _sessionName = "";
    private List<StudyScan> _sessionScans = new();
    private Task<(List<StudyScan> Scans, List<Question> Questions)>? _sessionBuilding;
    private bool _sessionWaitsForScan, _sessionShowing, _sessionRightWasFolded;
    /// <summary>The answer chosen, waiting to be told how sure: called with it, it answers.</summary>
    private System.Action<Sureness?>? _sessionPending;
    private string _sessionPendingWords = "";
    private double _sessionStartedAt, _sessionQuestionAt;
    /// <summary>For the self-test: the clock in seconds, and the seed the questions are drawn with.</summary>
    private double? _sessionClockOverride;
    private int? _sessionSeedOverride;
    private string _sessionHint = "";
    private string _sessionPickedId = "";
    private Side? _sessionSide;
    private List<NameEntry> _sessionNames = new();
    /// <summary>The surface as the person had it, while a session shows its own (How it is shown › surface); put back at the end.</summary>
    private SurfaceMode? _sessionSurfaceBefore;
    /// <summary>Where the person clicked to answer a find question, in the scan's coordinates, with the way the bone faces there.</summary>
    private (Vector3 At, Vector3 Way)? _sessionSpot;
    /// <summary>The view a question is held to until it is answered: a fixed view, or a section seen face on.</summary>
    private (Quaternion Turn, float Distance, Vector3 Pivot)? _sessionHold;
    /// <summary>A close view of a part: the spot it looks at and how far off the eye may go, until it is answered.</summary>
    private (Vector3 Spot, float Farthest)? _sessionPart;
    /// <summary>The question on show laid a section through the scan: taken away as the question is left.</summary>
    private bool _sessionCut;
    private float[] _sessionPoints = System.Array.Empty<float>();
    private Node3D? _sessionPointsFor;
    private const string SessionSpotId = "study-your-click";

    private Control? _sessionPage;
    private Label _sessionCount = null!, _sessionScore = null!, _sessionPrompt = null!, _sessionNamed = null!, _sessionWords = null!, _sessionHintLabel = null!;
    /// <summary>The facts of the landmark a question was about, shown after it is answered (10c-3).</summary>
    private VBoxContainer _sessionFacts = null!;
    private Label _sessionVerdict = null!, _sessionAdvice = null!, _sessionNote = null!, _sessionKeys = null!, _sessionSureWords = null!;
    /// <summary>Under the verdict, after a wrong bone: a mix-up made before (L-16).</summary>
    private Label _sessionMixUp = null!;
    /// <summary>Compare after a miss (L-16, page S6): the scan asked about beside a scan of the bone named.</summary>
    private Button _sessionCompare = null!;
    private ProgressBar _sessionBar = null!;
    private Bones.Ui.SpeakerButton _sessionSpeaker = null!;
    /// <summary>The answer whose name was last said by itself, so that it is said once.</summary>
    private StudyAnswer? _sessionSaidFor;
    private VBoxContainer _sessionAnswers = null!, _sessionSureBox = null!, _sessionFeedback = null!;
    private HBoxContainer _sessionHelp = null!;
    private Button _sessionNext = null!, _sessionHintButton = null!, _sessionSkip = null!, _sessionGiveUp = null!, _sessionEnd = null!, _sessionAnswerButton = null!;
    private LineEdit? _sessionBox;
    /// <summary>ASKED IN THIS SESSION (S7-ask), its lines, and what they say now (so that they are made again only when it changes).</summary>
    private VBoxContainer _sessionAsked = null!, _sessionAskedLines = null!;
    private string? _sessionAskedShown;
    private Tree? _sessionTree;
    private ChoiceRow? _sessionSideRow;
    private readonly List<Button> _sessionChoices = new();
    /// <summary>
    /// A question from the facts with several right answers (S7-ask): the
    /// names given so far (typed, or the entries chosen from every name) and
    /// the choices ticked, kept while the question is on; the list of them on
    /// the page and Check.
    /// </summary>
    private readonly List<string> _sessionList = new();
    private readonly SortedSet<int> _sessionTicks = new();
    private VBoxContainer? _sessionListBox;
    private Button? _sessionCheck;
    /// <summary>Where a question's facts came from, under its answer (S7-ask).</summary>
    private Label _sessionFrom = null!;
    /// <summary>A question with no scan (what kind of bone, for a bone with none in what is chosen): the whole skeleton, small, the bone lit.</summary>
    private Bones.View.SkeletonFigure _sessionFigure = null!;
    /// <summary>The scan on show is hidden (kept, not put away) while a question with no scan is asked.</summary>
    private bool _sessionSubjectHidden;
    /// <summary>On Climb: the strip of rungs under the question and its line; for a mystery bone, which look is on show.</summary>
    private HBoxContainer _sessionRungs = null!;
    private Label _sessionClimbNote = null!, _sessionLook = null!;
    /// <summary>On Climb: where each thing stood when the session began, so that a question's line says how it went the last time.</summary>
    private Dictionary<string, StudyRecord> _sessionClimbBefore = new();

    /// <summary>A session is on (being prepared counts).</summary>
    private bool StudySessionOn => _session != null || _sessionBuilding != null;
    /// <summary>The scan on show is a question's: its name, source, details and marks are hidden until it is answered (in an exam, until the end).</summary>
    private bool StudyHidesScan => _session is { IsOver: false } session && (!session.Answered || !session.MarksAsItGoes);
    /// <summary>The view stays as the question shows it (How it is shown › turning: Fixed view; a section, seen face on), until it is answered. A question answered on the bone is always free to turn: turning is how it is answered.</summary>
    private bool StudyViewFixed => StudyHidesScan && !OnTheBone(_session?.Current)
        && (_sessionOptions.Turning == Turning.Fixed || _session?.Current is { Kind: QuestionKind.SectionOfBone } || _session?.Current is { Station: > 0, MayTurn: false });
    private double SessionClock => _sessionClockOverride ?? Time.GetTicksMsec() / 1000.0;

    // ---- Starting and ending ----------------------------------------------------------------

    /// <summary>The choices as a session asks them: a tidied copy, so that the planner's own are left alone.</summary>
    private static StudyOptions SessionOptionsFor(StudyOptions options)
    {
        StudyOptions asked = options.Copy();
        asked.Tidy();
        // A kind that cannot be asked yet is left out, whatever a saved session holds; and one whose screen waits on its page (a piece, N1).
        foreach (string id in StudyKindsNotReady) asked.Choice(id).On = false;
        foreach (StudyKind kind in StudyKinds.All.Where(k => k.NotYet || k.WaitsOnPage.Length > 0)) asked.Choice(kind.Id).On = false;
        return asked;
    }

    /// <summary>Start a session with these choices: its questions are made off the main thread, then the first is shown.</summary>
    private void StartStudySession(StudyOptions options, string name, string onlyScan = "", System.Func<List<Question>, List<Question>>? keep = null)
    {
        if (_pack == null || StudySessionOn) return;
        // An exam paper's first page is left: this session is not the paper.
        if (_paperFirstOn) LeavePaperFirst();
        _paperSitting = false;
        // A landmark being marked from the checklist is given up: the session shows its own scans.
        if (_checklistMarking.Length > 0) { StopMarkingNow(); EndMarking(); }
        LoadStudyFiles();
        ContentPack pack = _pack;
        _sessionOptions = SessionOptionsFor(options);
        _sessionName = name;
        StudyOptions asked = _sessionOptions.Copy();
        List<StudyScanSource> sources = StudyScanSources();
        StudyProgress progress = _studyProgress;
        StudyContext context = new()
        {
            Day = StudyDay(), Settings = _studyFile.Settings.Copy(), OwnFacts = _ownFacts.Facts.ToList(),
            BookmarkScans = asked.BookmarkFolders.Count > 0 ? StudyPlanner.ScansInFolders(_bookmarks, asked.BookmarkFolders) : null,
        };
        System.Random random = _sessionSeedOverride is { } seed ? new System.Random(seed) : new System.Random();
        System.Func<List<StudyScan>, List<StudyScan>>? madeUp = _sessionScansOverride;
        _sessionBuilding = LongWork.StartInBackground(() =>
        {
            List<StudyScan> scans = ReadStudyScans(sources);
            if (madeUp != null) scans = madeUp(scans);
            // Test me on this bone: the one scan alone.
            if (onlyScan.Length > 0) scans = scans.Where(s => s.Specimen.Id == onlyScan).ToList();
            List<Question> questions = StudyBuilder.Build(pack, scans, asked, random, progress, null, context);
            // Test me on this landmark: the questions about that landmark alone.
            if (keep != null) questions = keep(questions);
            return (scans, questions);
        });
    }

    /// <summary>Each frame while a session is on: take the questions when they are made; show a question once its scan is on show; run the clocks.</summary>
    private void PollSession()
    {
        PollPaperFirst();
        if (_sessionBuilding is { IsCompleted: true } built && _studyCounting == null && _planCounting == null)
        {
            _sessionBuilding = null;
            if (!built.IsCompletedSuccessfully || built.Result.Questions.Count == 0)
            {
                if (!built.IsCompletedSuccessfully) GD.PrintErr("The session could not be made: " + (built.Exception?.GetBaseException().Message ?? "it was stopped"));
                Notice($"{_sessionName}: nothing to ask. Plan a session… says why.");
                return;
            }
            BeginSession(built.Result.Scans, built.Result.Questions);
        }
        PollSessionEnd();
        UpdatePaperAid();
        if (_session is not { } session) return;
        if (_sessionWaitsForScan)
        {
            if (session.Current is { } question && _subject != null && _specimenOnShow?.Id == question.SpecimenId && !ScanIsLoading)
            {
                _sessionWaitsForScan = false;
                PutQuestionOnShow(question);
            }
            return;
        }
        // The right edge names the bone, its landmarks and where it is from: opened while a question hides them, it folds again and says why.
        if (!session.IsOver && StudyHidesScan && !_rightDock.Collapsed)
        {
            _rightDock.Collapsed = true;
            Notice("The panel at the right names the bone and its landmarks: it stays folded until you answer.");
        }
        // Until it is answered, a fixed view (and a section seen face on) stays as the question shows it, and a close view of a part stays close, whatever asks otherwise.
        if (!session.IsOver && StudyHidesScan)
        {
            if (StudyViewFixed && _sessionHold is { } hold) _rig.GoTo(hold.Turn, hold.Distance, hold.Pivot, snap: true);
            else if (_sessionPart is { } part && !session.Answered) _rig.KeepWithin(part.Spot, part.Farthest);
        }
        PollSessionOverlap();
        // An exam paper: the station's clock and the bell.
        if (PaperOn)
        {
            PollPaper(session);
            return;
        }
        if (session.IsOver || session.Answered || _sessionPending != null) return;
        int limit = _sessionOptions.SecondsPerQuestion;
        if (limit > 0)
        {
            double left = limit - (SessionClock - _sessionQuestionAt);
            if (left <= 0)
            {
                session.TimeRanOut();
                SessionAnswered();
                return;
            }
            string clock = $"{(int)left / 60}:{(int)left % 60:00}";
            if (!_sessionScore.Text.EndsWith(clock)) ShowSessionScore(clock);
        }
    }

    private void BeginSession(List<StudyScan> scans, List<Question> questions)
    {
        _sessionScans = scans;
        // How the scan on show was left is kept now: from here on the views are the questions'.
        if (_subject != null) RememberViewOnShow();
        // The same as last time is a session's choices: an exam paper is sat from its own line.
        if (!_paperSitting) _studyFile.StartedWith(_sessionOptions);
        SaveStudyFile();
        ClosePlan();
        if (_viewPanels.Count > 0) CloseEveryViewPanel();
        if (_side != null) EndSideBySide(refit: false);
        _sessionOver = null;
        _sessionOverRecord = null;
        _sessionAids.Clear();
        _sessionClimbBefore = questions.Where(q => q.Climbs).Select(q => q.Key).Distinct().Where(_studyProgress.Items.ContainsKey)
            .ToDictionary(key => key, key => new StudyRecord { Climbed = _studyProgress.Items[key].Climbed, Rung = _studyProgress.Items[key].Rung, RungFrom = _studyProgress.Items[key].RungFrom });
        // Every bone's names, so that a wrong bone chosen is kept as a mix-up (L-16).
        _session = new StudySession(questions, _studyProgress, StudyDay(), null, _sessionOptions, _studyFile.Settings)
        {
            BoneNames = _pack == null ? null : StudyNames.Bones(_pack, NameForms.Either),
        };
        _sessionStartedAt = SessionClock;
        _sessionAskedShown = null;
        // The surface as the session was planned (As scanned, or Plain: the scan's colour left off); the person's own is put back at the end.
        _sessionSurfaceBefore = _surfaceMode;
        SurfaceMode planned = _sessionOptions.Surface == SurfaceLook.Plain ? SurfaceMode.PlainBone : SurfaceMode.AsScanned;
        if (_surfaceMode != planned)
        {
            _surfaceMode = planned;
            ApplySurfaceMode();
            RefreshDisplayMenus();
        }
        // The view and its measurements are folded during the questions, and put back after.
        // Started from the end of a session (Ask the missed ones again), the right edge is still folded for that one: what to put back is what was kept then.
        if (_sessionEndOn) _sessionEndOn = false;
        else _sessionRightWasFolded = TakeRightFold();
        _sessionShown = null;
        _sessionShowWanted = null;
        _rightDock.Collapsed = true;
        _leftPage = LeftStudy;
        _leftDock.Collapsed = false;
        ApplyLeftPage();
        ShowQuestion();
        WindowChanged();
    }

    /// <summary>End the session: what was answered is kept, the window put back, and the Study panel says how it went.</summary>
    /// <param name="toTheEnd">Show the end of the session (the score, what was missed) in the Study panel; false when another scan was asked for, which is then simply shown.</param>
    private void EndStudySession(bool toTheEnd = true)
    {
        if (_sessionBuilding != null && _session == null)
        {
            _sessionBuilding = null;
            return;
        }
        if (_session is not { } session) return;
        if (!session.IsOver) session.EndNow();
        if (_side != null) EndSideBySide(refit: false);
        string at = System.DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        SessionRecord record = session.Finish(_sessionName, at, (SessionClock - _sessionStartedAt) / 60.0);
        if (session.Counts && session.Asked > 0) SaveStudyResults();
        _sessionOver = session;
        _sessionOverRecord = record;
        Question? left = session.Current ?? session.LastAnswer?.Question;
        _session = null;
        _sessionPending = null;
        _sessionWaitsForScan = false;
        _annotationLayer.ShowAnyway = null;
        LeaveQuestionView();
        // A question with no scan hid the scan on show: it is seen again.
        ShowSessionSubjectAgain();
        // A close view or a cut was the question's: the scan left on show is fitted in again.
        if (left is { Kind: QuestionKind.PartOfBone or QuestionKind.SectionOfBone or QuestionKind.MysteryBone } && _subject != null) _rig.Fit();
        if (_sessionSurfaceBefore is { } before)
        {
            _sessionSurfaceBefore = null;
            if (_surfaceMode != before)
            {
                _surfaceMode = before;
                ApplySurfaceMode();
                RefreshDisplayMenus();
            }
        }
        _studyStale = true;
        _planStale = true;
        // The end of the session takes the Study panel, the right edge still folded, until it is left; with nothing answered, or another scan asked for, the window is put back at once.
        bool end = toTheEnd && record.Asked > 0 && _sessionEndPage != null;
        // An exam paper's end is its answer sheet.
        PaperEnded(session, record, end);
        if (end) ShowSessionEnd();
        else
        {
            _sessionEndOn = false;
            PutRightBack(_sessionRightWasFolded);
            ApplyLeftPage();
        }
        UpdateStatus();
        DrawAnnotations();
        RefreshStudy();
        if (!end)
            Notice(record.Asked == 0 ? $"{_sessionName}: ended before a question was answered."
                : $"{_sessionName}: {record.Right} of {record.Asked} right" + (session.Counts ? "." : " (practice: nothing kept)."));
        WindowChanged();
    }

    /// <summary>A scan was asked for that is not the question's (the find box, a menu): the session ends, so that the scan is seen.</summary>
    private void StudyScanAsked(string specimenId)
    {
        if (_sessionShowing) return;
        // At the end of a session: the end is left, so that the scan is seen with its own marks.
        if (_sessionEndOn && !StudySessionOn)
        {
            LeaveSessionEnd();
            ApplyLeftPage();
            return;
        }
        if (!StudySessionOn) return;
        if (_session?.Current?.SpecimenId == specimenId) return;
        // An exam paper ends with its answer sheet, so that nothing answered is lost.
        EndStudySession(toTheEnd: PaperOn);
    }

    // ---- A question -------------------------------------------------------------------------

    /// <summary>Show the question the session is at: its scan first, when another is on show; none left ends the session.</summary>
    private void ShowQuestion()
    {
        if (_session is not { } session) return;
        if (session.Current is not { } question || session.TimeIsUp((SessionClock - _sessionStartedAt) / 60.0))
        {
            EndStudySession();
            return;
        }
        _sessionPending = null;
        _sessionHint = "";
        _sessionPickedId = "";
        _sessionSide = null;
        _sessionList.Clear();
        _sessionTicks.Clear();
        // Opened to look at the bone just answered, the right edge folds for the next.
        _rightDock.Collapsed = true;
        ShowSessionSubjectAgain();
        LeaveQuestionView();
        if (question.SpecimenId.Length == 0)
        {
            PutNoScanQuestionOnShow(question);
            return;
        }
        if (_specimenOnShow?.Id != question.SpecimenId || _subject == null)
        {
            _sessionWaitsForScan = true;
            ShowSessionWords();
            _sessionShowing = true;
            try { ShowSpecimen(question.SpecimenId); }
            finally { _sessionShowing = false; }
            return;
        }
        PutQuestionOnShow(question);
    }

    /// <summary>The question's scan is on show: turn it as the question starts, hide its name and marks, and ask.</summary>
    private void PutQuestionOnShow(Question question)
    {
        // Before anything is put on the view: the marks a session puts there stay after it.
        KeepDirectionsBack();
        // A bone's side asked straight after another question on the same scan: the scan stays as that question left it.
        bool follows = question.Follows.Length > 0 && _session?.Answers.LastOrDefault() is { } before && before.Question.Key == question.Follows && before.Question.SpecimenId == question.SpecimenId;
        // Each other question starts from the scan fitted in, whatever the one before left.
        if (!follows) _rig.ResetView(snap: true);
        if (follows)
        {
            // After a bone put in position (and marked): it stays in its place, with the direction marks on.
            if (_session is { MarksAsItGoes: true } && _session.Answers.LastOrDefault() is { Question: { Kind: QuestionKind.OrientBone } led })
                ShowSessionDirections(led, sideAsked: question.Kind == QuestionKind.SideOfBone);
        }
        else if (OnTheBone(question)) PutOnBoneQuestionOnShow(question);
        else if (question is { Kind: QuestionKind.PartOfBone, Part: { } part }) ShowQuestionPart(part, part.Share, snap: true);
        else if (question is { Kind: QuestionKind.MysteryBone, Part: { } piece } && _session is { } asking) ShowQuestionPart(piece, asking.LookShare, snap: true);
        else if (question is { Kind: QuestionKind.SectionOfBone, Cut: { } cut }) ShowQuestionCut(cut);
        else
        {
            switch (question.Start.Way)
            {
                case StartView.NamedView when question.Start.Named is { } named:
                    LookAtEnd((int)named, plain: false);
                    break;
                case StartView.AnyAngle when question.Start.Direction.Length == 3:
                    Vector3 from = ((_subject?.GlobalTransform.Basis ?? Basis.Identity) * SessionVector(question.Start.Direction)).Normalized();
                    _rig.LookFrom(from, Mathf.Abs(from.Y) > 0.9f ? Vector3.Back : Vector3.Up);
                    break;
            }
            // The marked feature is what is asked about: where the view would not show it, the scan is turned until it does (a question from the facts: the place lit).
            if (question.Kind == QuestionKind.NameFeature || question is { FromFacts: true, FeatureIds.Count: > 0 }) FaceSessionFeature(question);
            // From any angle: rolled about the line of sight too, so that no way up is the usual one.
            if (question.Start.Way == StartView.AnyAngle) _rig.RollGoalBy(Mathf.DegToRad((float)question.Start.Roll));
        }
        _sessionHold = StudyViewFixed ? (_rig.OrientationGoal, _rig.DistanceGoal, _rig.PivotGoal) : null;
        Select(null);
        _sessionQuestionAt = SessionClock;
        PaperQuestionShown(question);
        ShowSessionWords();
        UpdateStatus();
        DrawAnnotations();
    }

    /// <summary>
    /// A question with no scan (What kind of bone is the femur?, for a bone
    /// with none in what is chosen): the view is left empty, the bone named
    /// in the question and lit on a small figure of the whole skeleton in the
    /// Study panel.
    /// </summary>
    private void PutNoScanQuestionOnShow(Question question)
    {
        // The scan on show is hidden rather than put away, so that the next question on it, or the end of the session, finds it as it was.
        if (_subject != null && _subject.Visible)
        {
            _subject.Visible = false;
            _sessionSubjectHidden = true;
        }
        _sessionWaitsForScan = false;
        _sessionHold = null;
        _sessionPart = null;
        Select(null);
        _sessionQuestionAt = SessionClock;
        ShowSessionWords();
        UpdateStatus();
        DrawAnnotations();
    }

    /// <summary>The scan hidden for a question with no scan is shown again (the next question, the end of the session, another scan coming).</summary>
    private void ShowSessionSubjectAgain()
    {
        if (!_sessionSubjectHidden) return;
        _sessionSubjectHidden = false;
        if (_subject != null && GodotObject.IsInstanceValid(_subject)) _subject.Visible = true;
    }

    /// <summary>
    /// What the small figure is framed on for a question with no scan: the
    /// bones of the nearest group round the bone asked about that holds four
    /// or more of them, on its side (the left wrist's carpals for the
    /// pisiform), so that a small bone is seen among its neighbours.
    /// </summary>
    private IReadOnlyCollection<string> SessionFigureFrame(Question question)
    {
        if (_pack is not { } pack || pack.Bones.FirstOrDefault(b => ContentPack.StemOf(b) == question.BoneId) is not { } bone) return System.Array.Empty<string>();
        HashSet<string> seen = new();
        List<string> level = bone.Groups.ToList();
        while (level.Count > 0)
        {
            foreach (string group in level)
            {
                List<string> near = pack.BonesInGroup(group, bone.Side == Side.Midline ? null : bone.Side).Select(b => b.Id).ToList();
                if (near.Count >= 4) return near;
            }
            foreach (string id in level) seen.Add(id);
            level = level.Select(g => pack.GroupById(g)?.Parent).Where(p => !string.IsNullOrEmpty(p) && !seen.Contains(p!)).Select(p => p!).Distinct().ToList();
        }
        return new[] { bone.Id };
    }

    /// <summary>The small figure's colours for a question with no scan: the bone asked about (both its sides) teal.</summary>
    private Color SessionFigureColour(string bone) =>
        _session?.Current is { SpecimenId.Length: 0 } question && _pack?.BoneById(bone) is { } known && ContentPack.StemOf(known) == question.BoneId
            ? Bones.View.SkeletonLook.Teal : Bones.View.SkeletonLook.Grey;

    private static Vector3 SessionVector(double[] xyz) => xyz.Length == 3 ? new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2]) : Vector3.Zero;

    /// <summary>The scan on show's points, x y z in a row, in its own coordinates: read once for each scan a question needs them on.</summary>
    private float[] SessionPoints()
    {
        if (_subject == null) return System.Array.Empty<float>();
        if (_sessionPointsFor == _subject) return _sessionPoints;
        List<float> points = new();
        Transform3D toSubjectFromWorld = _subject.GlobalTransform.AffineInverse();
        foreach (MeshInstance3D instance in _meshes)
        {
            if (!IsInstanceValid(instance) || instance.Mesh == null) continue;
            Transform3D toSubject = toSubjectFromWorld * instance.GlobalTransform;
            for (int surface = 0; surface < instance.Mesh.GetSurfaceCount(); surface++)
                foreach (Vector3 point in instance.Mesh.SurfaceGetArrays(surface)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                {
                    Vector3 p = toSubject * point;
                    points.Add(p.X); points.Add(p.Y); points.Add(p.Z);
                }
        }
        _sessionPoints = points.ToArray();
        _sessionPointsFor = _subject;
        return _sessionPoints;
    }

    /// <summary>
    /// Which bone is this part of: a close view of the outermost spot of the
    /// scan from the question's side, with a third (close up) or a sixth
    /// (very close) of the scan's length across the view. It may be turned
    /// and brought closer, but stays on the spot and that close until answered.
    /// </summary>
    /// <param name="share">How much of the scan's length is across the view: the part's own, or a mystery bone's look.</param>
    private void ShowQuestionPart(PartView part, double share, bool snap)
    {
        float[] xyz = SessionPoints();
        if (_subject == null || xyz.Length < 3 || part.Direction.Length != 3) return;
        Vector3 low = new(float.MaxValue, float.MaxValue, float.MaxValue), high = -low;
        for (int i = 0; i + 2 < xyz.Length; i += 3)
        {
            Vector3 p = new(xyz[i], xyz[i + 1], xyz[i + 2]);
            low = low.Min(p);
            high = high.Max(p);
        }
        Vector3 middle = (low + high) * 0.5f;
        int spot = StudyViews.SpotOn(xyz, new double[] { middle.X, middle.Y, middle.Z }, part.Direction);
        if (spot < 0) return;
        Transform3D toWorld = _subject.GlobalTransform;
        Vector3 at = toWorld * new Vector3(xyz[spot * 3], xyz[spot * 3 + 1], xyz[spot * 3 + 2]);
        Vector3 from = (toWorld.Basis * SessionVector(part.Direction)).Normalized();
        float across = Mathf.Max((float)share * 2f * _rig.SubjectRadius, _rig.SubjectRadius * 0.05f);
        // The whole bone in view (a mystery bone's last look): about its middle, as a scan fitted in, seen from the same side.
        Vector3 spotOrMiddle = share >= 1 ? toWorld * middle : at;
        _rig.ShowSpot(spotOrMiddle, from, Mathf.Abs(from.Y) > 0.9f ? Vector3.Back : Vector3.Up, share >= 1 ? _rig.SubjectRadius * 2.2f : across, snap: snap);
        _sessionPart = (spotOrMiddle, _rig.DistanceGoal);
    }

    /// <summary>A mystery bone: draw back to the next look (Space), which shows more of the scan; named there, it comes back sooner than named closer.</summary>
    private void SessionDrawBack()
    {
        if (_session is not { Answered: false } session || _sessionPending != null || _sessionWaitsForScan) return;
        if (session.Current is not { Kind: QuestionKind.MysteryBone, Part: { } part } || !session.DrawBack()) return;
        ShowQuestionPart(part, session.LookShare, snap: false);
        ShowSessionWords();
    }

    /// <summary>
    /// Which bone is this section from: the scan cut through as the question
    /// says (across its length, lengthwise, or any way), the cut face filled
    /// and seen face on, fitted to the view; the view stays so until answered.
    /// </summary>
    private void ShowQuestionCut(SectionCut cut)
    {
        float[] xyz = SessionPoints();
        if (_subject == null || xyz.Length < 9) return;
        (double[] middle, double[][] axes, _) = PrincipalAxes.Of(xyz, System.Math.Max(1, xyz.Length / 3 / 60000));
        if (StudyViews.PlaneFor(cut, axes, direction => StudyViews.Extent(xyz, direction)) is not { } placed) return;
        // What lies before the plane is kept, so the cut face is seen from the plane's own side.
        SectionPlane plane = placed with { KeepBeyond = false };
        // Set first: the cut face is filled and has no handle while it is a question's.
        _sessionCut = true;
        SetSection(plane);
        // The cut face: the scan's points beside the plane, where they lie in it.
        Vector3 axis = SessionVector(plane.Axis).Normalized();
        Vector3 centre = SessionVector(middle);
        centre -= axis * (centre.Dot(axis) - (float)plane.At);
        float reach = 0f;
        foreach (float band in new[] { 0.02f, 0.06f, 0.15f })
        {
            Vector3 sum = Vector3.Zero;
            int count = 0;
            float within = _rig.SubjectRadius * band;
            for (int i = 0; i + 2 < xyz.Length; i += 3)
            {
                Vector3 p = new(xyz[i], xyz[i + 1], xyz[i + 2]);
                float off = p.Dot(axis) - (float)plane.At;
                if (Mathf.Abs(off) > within) continue;
                sum += p - axis * off;
                count++;
            }
            if (count < 3) continue;
            centre = sum / count;
            for (int i = 0; i + 2 < xyz.Length; i += 3)
            {
                Vector3 p = new(xyz[i], xyz[i + 1], xyz[i + 2]);
                float off = p.Dot(axis) - (float)plane.At;
                if (Mathf.Abs(off) <= within) reach = Mathf.Max(reach, (p - axis * off).DistanceTo(centre));
            }
            break;
        }
        if (reach <= 0f) reach = _rig.SubjectRadius * 0.5f;
        Transform3D toWorld = _subject.GlobalTransform;
        // Upright by the scan's own length where that lies in the cut, else by its breadth.
        Vector3 length = SessionVector(axes[0]), breadth = SessionVector(axes[1]);
        Vector3 up = Mathf.Abs(length.Dot(axis)) < 0.7f ? length : breadth;
        float across = Mathf.Clamp(reach * 3.2f * toWorld.Basis.Scale.X, _rig.SubjectRadius * 0.1f, _rig.SubjectRadius * 2.2f);
        _rig.ShowSpot(toWorld * centre, (toWorld.Basis * axis).Normalized(), (toWorld.Basis * up).Normalized(), across, snap: true);
    }

    /// <summary>The question on show is being left (the next one, or the end): its cut is taken away, and nothing of it is held any longer.</summary>
    private void LeaveQuestionView()
    {
        if (_sessionCut)
        {
            _sessionCut = false;
            if (_section != null) SetSection(null);
        }
        _sessionHold = null;
        _sessionPart = null;
        _sessionSpot = null;
        LeaveOnBoneQuestion();
        KeepDirectionsBack();
    }

    /// <summary>The feature a question is about, as marked on the scan on show.</summary>
    private Annotation? SessionFeature(Question question) =>
        SessionFeatures().FirstOrDefault(a => question.FeatureIds.Contains(a.Id));

    /// <summary>Turn the scan so that the question's feature faces the viewer, when the view it is going to would not show it.</summary>
    private void FaceSessionFeature(Question question)
    {
        if (_subject == null || SessionFeature(question) is not { } feature) return;
        Transform3D toWorld = _subject.GlobalTransform;
        Vector3 at = SessionVector(feature.Start), way = feature.Normal is { Length: 3 } ? SessionVector(feature.Normal) : Vector3.Zero;
        Vector3 outward = way.LengthSquared() > 1e-12f ? toWorld.Basis * way : toWorld * at - _rig.PivotGoal;
        if (outward.LengthSquared() < 1e-12f) return;
        Vector3 towardViewer = new Basis(_rig.OrientationGoal).Z;
        if (outward.Normalized().Dot(towardViewer) < 0.35f) FaceFeature(at, way);
    }

    /// <summary>What the view draws of the scan's marks during a session: none; the marked feature without its name; once answered, the feature with its name, and beside it the spot of a click that missed.</summary>
    private (IEnumerable<Annotation> Marks, bool Names) StudyMarks(IEnumerable<Annotation> all)
    {
        if (_sessionMarksOverride != null) all = SessionFeatures();
        if (_session == null)
        {
            // An answer made on the bone: the right line or area, what was drawn beside it, the pins as they were marked.
            if (_sessionShown is { } onBone && OnTheBone(onBone.Question) && _sessionShowWanted == null && _specimenOnShow?.Id == onBone.Question.SpecimenId)
                return StudyMarksOnBone(all, onBone.Question, revealed: true, onBone);
            _annotationLayer.Bands = null;
            // The end of a session: only the mark of the answer on show (Show it), with its name.
            if (_sessionShown is { Question: { FeatureIds.Count: > 0 } shownQuestion } && _sessionShowWanted == null && _specimenOnShow?.Id == shownQuestion.SpecimenId)
            {
                HashSet<string> shownIds = shownQuestion.FeatureIds.ToHashSet();
                _annotationLayer.ShowAnyway = shownIds;
                return (all.Where(a => shownIds.Contains(a.Id)), true);
            }
            _annotationLayer.ShowAnyway = null;
            return (Enumerable.Empty<Annotation>(), false);
        }
        Question? question = _session?.Current;
        // An exam paper's station: its pin or thread is drawn on the view; the scan's own marks stay hidden.
        if (PaperOn)
        {
            _annotationLayer.Bands = null;
            _annotationLayer.ShowAnyway = null;
            return (Enumerable.Empty<Annotation>(), false);
        }
        bool revealed = _session is { Answered: true, MarksAsItGoes: true };
        if (question != null && OnTheBone(question) && !_sessionWaitsForScan) return StudyMarksOnBone(all, question, revealed, revealed ? _session?.LastAnswer : null);
        _annotationLayer.Bands = null;
        // A question from the facts lights its place (the landmark's marks, or the painted area), named once answered.
        bool feature = question is { Kind: QuestionKind.NameFeature } || (revealed && question is { Kind: QuestionKind.FindFeature }) || question is { FromFacts: true, FeatureIds.Count: > 0 };
        if (question == null || !feature || _sessionWaitsForScan)
        {
            _annotationLayer.ShowAnyway = null;
            return (Enumerable.Empty<Annotation>(), false);
        }
        HashSet<string> ids = question.FeatureIds.ToHashSet();
        _annotationLayer.ShowAnyway = ids;
        IEnumerable<Annotation> marks = all.Where(a => ids.Contains(a.Id));
        // A click that missed is drawn beside the feature: an aid on the view, never part of the scan's marks.
        if (revealed && question.Kind == QuestionKind.FindFeature && _sessionSpot is { } spot && _session?.LastAnswer is { Right: false, GaveUp: false, TimedOut: false })
            marks = marks.Append(new Annotation
            {
                Id = SessionSpotId, Kind = AnnotationKind.Point, Name = "Your click", Colour = "#ff7a59", Study = false,
                Start = new double[] { spot.At.X, spot.At.Y, spot.At.Z }, Normal = new double[] { spot.Way.X, spot.Way.Y, spot.Way.Z },
            });
        return (marks, revealed);
    }

    /// <summary>A click on the bone while a question is on: it answers a find question; otherwise it does nothing (nothing is chosen on the bone).</summary>
    private bool StudyTap(Vector2 screenPosition)
    {
        if (_session is not { } session) return false;
        if (session.Current is { } onBone && OnTheBone(onBone))
        {
            StudyOnBoneTap(onBone, screenPosition);
            return true;
        }
        if (session.Current is not { Kind: QuestionKind.FindFeature } question || session.Answered || _sessionPending != null || _sessionWaitsForScan) return true;
        if (!TryPickSurface(screenPosition, out Vector3 point, out Vector3 facing)) return true;
        _sessionSpot = (point, facing);
        EnsureSurface();
        HashSet<string> ids = question.FeatureIds.ToHashSet();
        double[] spot = { point.X, point.Y, point.Z };
        List<Annotation> features = SessionFeatures().Where(a => ids.Contains(a.Id)).ToList();
        double distance = features.Count == 0 ? double.MaxValue : features.Min(f => StudyHit.Distance(f, spot, MarkSurface));
        AnswerSessionSpot(distance);
        return true;
    }

    /// <summary>A find question answered by a spot so far from the feature (in the scan's units).</summary>
    private void AnswerSessionSpot(double distance)
    {
        double radius = _subjectRadius;
        SessionAnswerWith("your click on the bone", sure => _session?.AnswerSpot(distance, radius, SessionSeconds(), sure));
    }

    private double SessionSeconds() => System.Math.Max(0, SessionClock - _sessionQuestionAt);

    /// <summary>An answer was chosen: when the session asks how sure, it waits for that; otherwise it is answered at once.</summary>
    private void SessionAnswerWith(string words, System.Action<Sureness?> answer)
    {
        if (_session is not { Answered: false } || _sessionPending != null) return;
        if (_sessionOptions.AskSure)
        {
            _sessionPending = answer;
            _sessionPendingWords = words;
            if (_sessionBox != null) _sessionBox.Editable = false;
            _sessionBox?.ReleaseFocus();
            ShowSessionWords();
            return;
        }
        answer(null);
        SessionAnswered();
    }

    private void SessionSure(Sureness sure)
    {
        if (_sessionPending is not { } answer) return;
        _sessionPending = null;
        answer(sure);
        SessionAnswered();
    }

    /// <summary>The question on show has been answered (or given up, or its time ran out): keep it, then show the mark, or in an exam go straight on.</summary>
    private void SessionAnswered()
    {
        if (_session is not { } session) return;
        // Answered while the paint was still being compared (asked to be shown; the time ran out): the comparison is dropped.
        _sessionOverlap = null;
        // What was drawn on the bone is kept with its answer, in an exam too: Show it shows it at the end.
        if (session.LastAnswer is { } drawn && OnTheBone(drawn.Question)) KeepSessionAids(drawn);
        if (session.Counts) SaveStudyResults();
        if (session.LastAnswer is { } last)
            StudyLog.Write(_studyFile.Settings, StudyFolder(), PaperOn && _paper != null ? StudyPapers.LogName(_paper, last.Question) : _sessionName, new[] { last }, System.DateTimeOffset.Now, session.Counts);
        if (!session.MarksAsItGoes)
        {
            NextQuestion();
            return;
        }
        // Answered: the view is the person's again. A close view or a cut draws back to the whole scan; a feature is turned to where it is seen.
        _sessionHold = null;
        _sessionPart = null;
        KeepDirectionsBack();
        if (session.Current is { } question)
        {
            if (question.Kind is QuestionKind.PartOfBone or QuestionKind.SectionOfBone or QuestionKind.MysteryBone) _rig.Fit();
            else if (question.Kind is QuestionKind.NameFeature or QuestionKind.FindFeature || question is { FromFacts: true, FeatureIds.Count: > 0 }) FaceSessionFeature(question);
            else if (OnTheBone(question)) SessionOnBoneAnswered(question);
            // Its side told, the bone in position gets the mark that was kept back.
            else if (question.Kind == QuestionKind.SideOfBone && _sessionMarksOn) ShowSessionDirections(question, sideAsked: false);
        }
        ShowSessionWords();
        UpdateStatus();
        DrawAnnotations();
    }

    private void NextQuestion()
    {
        if (_session is not { Answered: true } session) return;
        // Next question ends a comparison opened after a miss.
        if (_side is { FromMiss: true }) EndSideBySide(refit: false);
        session.Next();
        ShowQuestion();
    }

    private void SessionChoice(int choice)
    {
        if (_session?.Current is not { } question || choice < 0 || choice >= question.Choices.Count) return;
        if (question.SideAsked && _sessionSide == null)
        {
            _sessionWords.Text = "Say which side first: Left or Right.";
            return;
        }
        Side? side = _sessionSide;
        SessionAnswerWith(question.Choices[choice], sure => _session?.AnswerChoice(choice, side, SessionSeconds(), sure));
    }

    private void SessionName(string entryId)
    {
        if (_session?.Current is not { } question || entryId.Length == 0) return;
        if (question.SideAsked && _sessionSide == null)
        {
            _sessionWords.Text = "Say which side first: Left or Right.";
            return;
        }
        Side? side = _sessionSide;
        List<NameEntry> names = _sessionNames;
        string shown = names.FirstOrDefault(n => n.Id == entryId)?.Forms.FirstOrDefault() ?? entryId;
        SessionAnswerWith(shown, sure => _session?.AnswerName(entryId, names, side, SessionSeconds(), sure));
    }

    private void SessionTyped(string typed)
    {
        if (_session?.Current == null || typed.Trim().Length == 0) return;
        List<NameEntry> names = _sessionNames;
        SessionAnswerWith(typed.Trim(), sure => _session?.AnswerTyped(typed, names, SessionSeconds(), sure));
    }

    private void SessionGiveUp()
    {
        if (_session is not { Answered: false } session) return;
        _sessionPending = null;
        session.GiveUp();
        SessionAnswered();
    }

    private void SessionSkip()
    {
        if (_session is not { Answered: false } session || _sessionPending != null) return;
        if (session.Skip()) ShowQuestion();
    }

    private void SessionHint()
    {
        if (_session is not { Answered: false } session) return;
        _sessionHint = session.UseHint();
        ShowSessionWords();
    }

    /// <summary>The keys of a session: 1 to 4 answer, S T G say how sure, Enter goes on, Escape ends.</summary>
    private bool StudyKey(InputEventKey key)
    {
        // At the end of a session Escape goes back to the collection.
        if (_session == null && _sessionEndOn && key is { Pressed: true, Echo: false, Keycode: Key.Escape, AltPressed: false, CtrlPressed: false, MetaPressed: false }
            && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            SessionEndBack();
            return true;
        }
        // An exam paper's first page: Enter starts it, Escape leaves it.
        if (_session == null && _paperFirstOn && StudyShown && key is { Pressed: true, Echo: false, AltPressed: false, CtrlPressed: false, MetaPressed: false })
        {
            if (key.Keycode is Key.Enter or Key.KpEnter && GetViewport().GuiGetFocusOwner() is not LineEdit) { StartPaper(); return true; }
            if (key.Keycode == Key.Escape) { _paperNotNow.EmitSignal(BaseButton.SignalName.Pressed); return true; }
        }
        // A question from the facts with several right answers: Ctrl+Enter checks the names given (S7-ask).
        if (_session is { Answered: false, Current: { } listed } && SessionAsksList(listed) && _sessionPending == null && !_sessionWaitsForScan && !PaperOn
            && key is { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter } && (key.CtrlPressed || key.MetaPressed))
        {
            SessionCheckList();
            return true;
        }
        if (_session is not { } session || !key.Pressed || key.Echo || key.AltPressed || key.CtrlPressed || key.MetaPressed) return false;
        bool typing = GetViewport().GuiGetFocusOwner() is LineEdit { Editable: true };
        if (key.Keycode == Key.Escape)
        {
            EndStudySession();
            return true;
        }
        if (_sessionWaitsForScan) return false;
        // An exam paper: Enter goes on with what is typed, wherever the keys go.
        if (PaperOn)
        {
            if (key.Keycode is Key.Enter or Key.KpEnter && !typing)
            {
                PaperNext();
                return true;
            }
            return false;
        }
        if (key.Keycode is Key.Enter or Key.KpEnter && session.Answered)
        {
            NextQuestion();
            return true;
        }
        if (typing) return false;
        if (session.Answered && key.Keycode == Key.C && SessionCanCompare())
        {
            SessionCompare();
            return true;
        }
        if (_sessionPending != null)
        {
            Sureness? sure = key.Keycode switch { Key.S => Sureness.Sure, Key.T => Sureness.ThinkSo, Key.G => Sureness.Guess, _ => null };
            if (sure is { } said) SessionSure(said);
            return sure != null;
        }
        // The question that follows on the same bone, asked in the panel of the one just answered.
        if (session.Answered && key.Keycode is >= Key.Key1 and <= Key.Key4 && SessionThen() is { } then && (int)(key.Keycode - Key.Key1) < then.Choices.Count)
        {
            SessionThenChoice((int)(key.Keycode - Key.Key1));
            return true;
        }
        if (!session.Answered && session.Current is { } onBone && OnTheBone(onBone)) return StudyOnBoneKey(key, onBone);
        if (!session.Answered && key.Keycode == Key.Space && session.Current is { Kind: QuestionKind.MysteryBone })
        {
            SessionDrawBack();
            return true;
        }
        // Several right answers from choices: a number ticks or unticks its choice, Enter checks.
        if (!session.Answered && session.Current is { } ticking && SessionAsksList(ticking) && ticking.Mode == AnswerMode.Choices)
        {
            if (key.Keycode is >= Key.Key1 and <= Key.Key9 && (int)(key.Keycode - Key.Key1) < _sessionChoices.Count)
            {
                Button tick = _sessionChoices[(int)(key.Keycode - Key.Key1)];
                tick.ButtonPressed = !tick.ButtonPressed;
                return true;
            }
            if (key.Keycode is Key.Enter or Key.KpEnter)
            {
                SessionCheckList();
                return true;
            }
            return false;
        }
        // A number answers with its choice (four as a rule; the five kinds of bone, five).
        if (!session.Answered && key.Keycode is >= Key.Key1 and <= Key.Key9 && (int)(key.Keycode - Key.Key1) < _sessionChoices.Count)
        {
            SessionChoice((int)(key.Keycode - Key.Key1));
            return true;
        }
        return false;
    }

    // ---- The page ---------------------------------------------------------------------------

    private Control BuildSessionPage()
    {
        MarginContainer page = new() { Name = "SessionPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        VBoxContainer rows = new() { Name = "Rows" };
        rows.AddThemeConstantOverride("separation", 8);
        page.AddChild(rows);
        HBoxContainer top = new() { Name = "Top" };
        _sessionCount = new Label { Name = "Count", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(_sessionCount, 15);
        Look.MakeStrong(_sessionCount);
        top.AddChild(_sessionCount);
        _sessionScore = PlanQuiet("Score", "");
        _sessionScore.AutowrapMode = TextServer.AutowrapMode.Off;
        _sessionScore.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        top.AddChild(_sessionScore);
        rows.AddChild(top);
        _sessionBar = new ProgressBar { Name = "Bar", ShowPercentage = false, CustomMinimumSize = new Vector2(0f, 5f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _sessionBar.AddThemeStyleboxOverride("background", Look.Box(Look.Line, 2, 0));
        _sessionBar.AddThemeStyleboxOverride("fill", Look.Box(Look.Accent, 2, 0));
        rows.AddChild(_sessionBar);
        _sessionPrompt = new Label { Name = "Prompt", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_sessionPrompt, 20);
        Look.MakeStrong(_sessionPrompt);
        _sessionPrompt.AddThemeStyleboxOverride("normal", Look.Nothing(0, 8, 0, 0));
        rows.AddChild(_sessionPrompt);
        _sessionNamed = new Label { Name = "Named", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_sessionNamed, 20);
        _sessionNamed.AddThemeColorOverride("font_color", Look.Accent);
        rows.AddChild(_sessionNamed);
        // A question with no scan: the whole skeleton, small, the bone asked about lit (a map, not bone).
        _sessionFigure = AddFigure(new Bones.View.SkeletonFigure
        {
            Name = "NoScanFigure", Visible = false, CustomMinimumSize = new Vector2(0f, Look.Px(260)),
            TooltipText = Bones.Ui.Tips.Text("The whole skeleton (a map, not bone): the bone the question names in teal. There is no scan or model of it in what is chosen. A drag turns it, the wheel zooms about the pointer"),
        });
        _sessionFigure.ColourOf = SessionFigureColour;
        rows.AddChild(_sessionFigure);
        // On Climb: the strip of rungs under the question, and how the thing went the last time.
        _sessionRungs = new HBoxContainer { Name = "Rungs", Visible = false };
        _sessionRungs.AddThemeConstantOverride("separation", 4);
        rows.AddChild(_sessionRungs);
        _sessionClimbNote = PlanQuiet("ClimbNote", "", 12);
        _sessionClimbNote.Visible = false;
        rows.AddChild(_sessionClimbNote);
        // A mystery bone: which look is on show.
        _sessionLook = new Label { Name = "Look", Visible = false };
        Look.FontSize(_sessionLook, 14);
        Look.MakeStrong(_sessionLook);
        _sessionLook.AddThemeColorOverride("font_color", Look.Accent);
        rows.AddChild(_sessionLook);
        _sessionWords = PlanQuiet("Words", "");
        rows.AddChild(_sessionWords);
        _sessionHintLabel = PlanQuiet("Hint", "");
        _sessionHintLabel.AddThemeColorOverride("font_color", Look.Text);
        rows.AddChild(_sessionHintLabel);
        _sessionAnswers = new VBoxContainer { Name = "Answers" };
        _sessionAnswers.AddThemeConstantOverride("separation", 6);
        rows.AddChild(_sessionAnswers);

        // How sure, after answering and before the mark (when the planner asks it).
        _sessionSureBox = new VBoxContainer { Name = "Sure" };
        Label sureTitle = new() { Name = "Title", Text = "How sure are you?" };
        Look.FontSize(sureTitle, 15);
        Look.MakeStrong(sureTitle);
        _sessionSureBox.AddChild(sureTitle);
        HBoxContainer sureRow = new() { Name = "Row" };
        sureRow.AddThemeConstantOverride("separation", 6);
        foreach ((string text, string letter, Sureness sure, string tip) in new[]
        {
            ("Sure", "S", Sureness.Sure, "You are sure of your answer. Right, it comes back later; wrong, it is listed first at the end"),
            ("Think so", "T", Sureness.ThinkSo, "You think so, without being sure"),
            ("Guess", "G", Sureness.Guess, "A guess: even right, it comes back sooner"),
        })
        {
            Button button = new()
            {
                Name = text.Replace(" ", ""), Text = $"{text}   {letter}", FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, Look.Px(36)),
                TooltipText = Bones.Ui.Tips.Text(tip + $" (the key {letter})"),
            };
            Look.FontSize(button, 14);
            Sureness said = sure;
            button.Pressed += () => SessionSure(said);
            sureRow.AddChild(button);
        }
        _sessionSureBox.AddChild(sureRow);
        _sessionSureWords = PlanQuiet("Words", "Your answer is marked once you say. A right guess comes back sooner; sure but wrong is listed first at the end.", 12);
        _sessionSureBox.AddChild(_sessionSureWords);
        rows.AddChild(_sessionSureBox);

        // The mark, in words; the spelling's advice; the feature's note; Next.
        _sessionFeedback = new VBoxContainer { Name = "Feedback" };
        _sessionVerdict = new Label { Name = "Verdict", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_sessionVerdict, 15);
        Look.MakeStrong(_sessionVerdict);
        // The right answer's name can be heard: a speaker beside the verdict (L-71), never before the question is answered.
        HBoxContainer verdictRow = new() { Name = "VerdictRow" };
        verdictRow.AddThemeConstantOverride("separation", 8);
        _sessionVerdict.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        verdictRow.AddChild(_sessionVerdict);
        _sessionSpeaker = NewSpeaker("SayAnswer", () => _session?.Current is { } asked ? SessionSpokenAnswer(asked) : "");
        verdictRow.AddChild(_sessionSpeaker);
        _sessionFeedback.AddChild(verdictRow);
        _sessionAdvice = PlanQuiet("Advice", "");
        _sessionFeedback.AddChild(_sessionAdvice);
        _sessionMixUp = PlanQuiet("MixUp", "");
        _sessionMixUp.AddThemeColorOverride("font_color", Look.Warning);
        _sessionFeedback.AddChild(_sessionMixUp);
        _sessionNote = PlanQuiet("Note", "");
        _sessionFeedback.AddChild(_sessionNote);
        // The landmark's facts after its question is answered (10c-3; S7-facts).
        _sessionFacts = new VBoxContainer { Name = "Facts", Visible = false };
        _sessionFacts.AddThemeConstantOverride("separation", 2);
        _sessionFeedback.AddChild(_sessionFacts);
        // Where a question's facts came from, under its lines (S7-ask).
        _sessionFrom = PlanQuiet("From", "", 12);
        _sessionFeedback.AddChild(_sessionFrom);
        _sessionAfter = new VBoxContainer { Name = "After" };
        _sessionAfter.AddThemeConstantOverride("separation", 6);
        _sessionFeedback.AddChild(_sessionAfter);
        _sessionNext = new Button
        {
            Name = "Next", Text = "Next question ›", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(40)),
            TooltipText = Bones.Ui.Tips.Text("Go on to the next question (Enter)"),
        };
        Look.FontSize(_sessionNext, 15);
        Look.MakeStrong(_sessionNext);
        _sessionNext.Pressed += NextQuestion;
        _sessionCompare = new Button
        {
            Name = "Compare", Text = "Compare", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(34)), Visible = false,
            TooltipText = Bones.Ui.Tips.Text("The scan or model asked about beside one of the bone you chose, side by side: turning together, at the same scale, with their marks (the key C). Next question ends it"),
        };
        Look.FontSize(_sessionCompare, 14);
        _sessionCompare.Pressed += SessionCompare;
        _sessionFeedback.AddChild(_sessionCompare);
        _sessionFeedback.AddChild(_sessionNext);
        rows.AddChild(_sessionFeedback);

        _sessionHelp = new HBoxContainer { Name = "Help" };
        _sessionHelp.AddThemeConstantOverride("separation", 6);
        Button Small(string name, string text, string tip, System.Action pressed)
        {
            Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
            Look.FontSize(button, 14);
            button.Pressed += pressed;
            return button;
        }
        _sessionGiveUp = Small("GiveUp", "I don’t know: show me", "Show the answer: it counts as missed, and comes back sooner", SessionGiveUp);
        _sessionHintButton = Small("HintButton", "Hint", "A hint, as the session was planned (the region, or the first letter): a right answer after it counts as hard", SessionHint);
        _sessionSkip = Small("Skip", "Skip", "Leave this question for the end of the session", SessionSkip);
        _sessionHelp.AddChild(_sessionGiveUp);
        _sessionHelp.AddChild(_sessionHintButton);
        _sessionHelp.AddChild(_sessionSkip);
        rows.AddChild(_sessionHelp);

        // ASKED IN THIS SESSION (S7-ask): each kind asked so far, with how it is answered; in a session that asks questions from the facts.
        _sessionAsked = new VBoxContainer { Name = "Asked", Visible = false };
        _sessionAsked.AddThemeConstantOverride("separation", 2);
        _sessionAsked.AddChild(PlanHeading("ASKED IN THIS SESSION"));
        _sessionAskedLines = new VBoxContainer { Name = "Lines" };
        _sessionAskedLines.AddThemeConstantOverride("separation", 2);
        _sessionAsked.AddChild(_sessionAskedLines);
        rows.AddChild(_sessionAsked);

        rows.AddChild(Rule());
        HBoxContainer foot = new() { Name = "Foot" };
        foot.AddThemeConstantOverride("separation", 10);
        _sessionEnd = Small("End", "End the session", "End the session now (Escape): what you have answered is kept, what is left is not counted", () => EndStudySession());
        foot.AddChild(_sessionEnd);
        _sessionKeys = PlanQuiet("Keys", "", 12);
        _sessionKeys.VerticalAlignment = VerticalAlignment.Center;
        foot.AddChild(_sessionKeys);
        rows.AddChild(foot);
        _sessionPage = page;
        return page;
    }

    private void ShowSessionScore(string clock = "")
    {
        if (_session is not { } session) return;
        string score = session.MarksAsItGoes ? $"{session.Right} right so far" : "exam: marked at the end";
        _sessionScore.Text = clock.Length > 0 ? $"{score} · {clock}" : score;
    }

    /// <summary>
    /// The right answer's name as a voice is to say it, or nothing for a
    /// question whose answer is not a name (a side, a position, a bone's
    /// labels): a bone's name in the collection's own way where it gives
    /// one, a landmark's likewise, otherwise the answer's words.
    /// </summary>
    private string SessionSpokenAnswer(Question question)
    {
        if (question.Kind is QuestionKind.SideOfBone or QuestionKind.OrientBone or QuestionKind.LabelBone || question.Answer.Trim().Length == 0) return "";
        if (_pack != null && question.RightId.Length > 0 && _pack.LandmarkById(question.RightId.StartsWith("landmark:") ? question.RightId["landmark:".Length..] : question.RightId) is { } landmark
            && (question.Answer == landmark.En || question.Answer == landmark.Latin))
            return SpokenName.Of(landmark, question.Answer == landmark.En ? NameForms.English : NameForms.Latin).Text;
        if (_pack?.Bones.FirstOrDefault(b => b.Id == question.BoneId) is { } bone && question.Answer == _pack.BoneName(bone) && bone.Say.Length > 0)
            return SpokenName.Of(question.Answer, bone.Say).Text;
        return SpokenVoice.Plain(question.Answer);
    }

    /// <summary>Show the session as it stands: the question, its answers, how sure, the mark.</summary>
    private void ShowSessionWords()
    {
        if (PaperOn)
        {
            ShowPaperStation();
            return;
        }
        if (_sessionPage == null || _session is not { } session || session.Current is not { } question) return;
        bool answered = session.Answered, pending = _sessionPending != null, waiting = _sessionWaitsForScan;
        int number = System.Math.Min(session.Index + 1, session.Count);
        _sessionCount.Text = $"Question {number} of {session.Count}" + (question.Repeat ? " · again" : question.Follows.Length > 0 ? " · on the same bone" : "");
        ShowSessionScore();
        _sessionBar.MaxValue = System.Math.Max(1, session.Count);
        _sessionBar.Value = session.Index + (answered ? 1 : 0);
        bool find = question.Kind == QuestionKind.FindFeature, onBone = OnTheBone(question);
        bool trace = question.Kind == QuestionKind.TraceFeature, paint = question.Kind == QuestionKind.PaintFeature;
        _sessionPrompt.Text = find ? "Find it on the bone:" : trace ? "Trace it on the bone:" : paint ? "Paint it on the bone:" : question.Prompt;
        _sessionNamed.Text = find || trace || paint ? question.Answer : "";
        _sessionNamed.Visible = find || trace || paint;
        // The question's own way of being answered: on Climb it is its rung's, not the planner's.
        AnswerMode mode = question.Mode;
        bool everyName = !find && mode == AnswerMode.EveryName && question.RightId.Length > 0, typed = !find && mode == AnswerMode.Typed && question.RightId.Length > 0;
        bool ofBone = question.Kind is QuestionKind.NameBone or QuestionKind.PartOfBone or QuestionKind.SectionOfBone or QuestionKind.MysteryBone;
        bool mystery = question.Kind == QuestionKind.MysteryBone && question.Looks.Count > 0;
        ShowSessionRungs(session, question);
        _sessionLook.Visible = mystery && !waiting;
        if (mystery) _sessionLook.Text = $"Look {System.Math.Min(session.LastAnswer is { } given && answered && given.Look > 0 ? given.Look : session.Look, question.Looks.Count)} of {question.Looks.Count}";
        string shown = question.Kind == QuestionKind.PartOfBone ? "A close view of one part: it stays this close until you answer. "
            : mystery ? (session.Look >= question.Looks.Count ? "The whole bone is in view. "
                : session.Look <= 1 ? "A part of the bone, very close: draw back for the next look. " : "More of the bone: draw back for the next look. ")
            : question.Kind == QuestionKind.SectionOfBone ? "The scan cut through, seen face on, until you answer. "
            : StudyViewFixed ? "The view is fixed for this question. " : ofBone ? "Turn it and zoom as you like. " : "";
        _sessionWords.Text = waiting ? (OnGenericModel(question) ? "Opening the model…" : "Opening the scan…")
            : question.FromFacts ? SessionFactWords(question)
            : onBone ? SessionOnBoneWords(question)
            : find ? "Turn the bone to it, then click on it. A click near enough counts."
            : typed ? shown + "Type its name, then Enter." + (question.SideWanted != null ? " Give its side too." : "")
            : everyName ? (ofBone ? shown + "Type a name, or open the outline." : "Type part of its name, or choose it from the list.")
            : shown.Length > 0 ? shown.TrimEnd() : "Turn it and zoom as you like.";
        bool noScan = question.SpecimenId.Length == 0 && _pack?.Skeleton != null && !waiting;
        _sessionFigure.Visible = noScan;
        if (noScan)
        {
            _sessionFigure.FramedOn = SessionFigureFrame(question);
            _sessionFigure.Recolour();
        }
        _sessionHintLabel.Text = _sessionHint.Length > 0 ? "Hint: " + _sessionHint : "";
        _sessionHintLabel.Visible = _sessionHint.Length > 0 && !answered;

        ClearSessionAfter();
        if (!answered && !pending) FillSessionAnswers(question, everyName, typed, find, waiting);
        else MarkSessionAnswers(session, question, answered);
        if (answered && session.MarksAsItGoes) AddSessionThen();

        _sessionSureBox.Visible = pending;
        _sessionFeedback.Visible = answered && session.MarksAsItGoes;
        if (_sessionFeedback.Visible && session.LastAnswer is { } last)
        {
            bool close = last.Mark == AnswerMark.Close;
            _sessionVerdict.Text = last.Right ? (last.Advice.Length > 0 ? "Right, with a slip." : "Right.")
                : last.TimedOut ? $"The time ran out: it is {SessionAnswerWords(question)}."
                : last.GaveUp ? $"It is {SessionAnswerWords(question)}."
                : find ? (_sessionSpot != null ? "Not quite: it is marked on the bone now, with your click beside it." : "Not quite: it is marked on the bone now.")
                : $"Not quite: it is {SessionAnswerWords(question)}.";
            _sessionVerdict.AddThemeColorOverride("font_color", last.Right && !close ? Look.Accent : close ? Look.Warning : Look.Text);
            _sessionAdvice.Text = last.TimedOut ? "" : last.Advice;
            // An answer on the bone: its figure first (the angle, the share, the overlap, the pins), then the rule it was marked by.
            if (onBone) (_sessionVerdict.Text, _sessionAdvice.Text) = SessionOnBoneVerdictOf(question, last);
            // A question from the facts: how many were named of how many, what was missed and what does not belong (S7-ask).
            else if (question.FromFacts) (_sessionVerdict.Text, _sessionAdvice.Text) = SessionFactVerdictOf(question, last);
            _sessionAdvice.Visible = _sessionAdvice.Text.Length > 0;
            _sessionAdvice.AddThemeColorOverride("font_color", close ? Look.Warning : Look.Quiet);
            // A wrong bone: a mix-up made before is said under the verdict, and Compare shows the two side by side (L-16).
            _sessionMixUp.Text = last.IsMixUp && _pack != null ? StudyMixUps.MadeBefore(_pack, last.BoneNamed, question.RightId, last.MixUpBefore) : "";
            _sessionMixUp.Visible = _sessionMixUp.Text.Length > 0;
            bool compare = SessionCanCompare();
            _sessionCompare.Visible = compare;
            if (compare) _sessionCompare.Text = _side is { FromMiss: true } ? "End the comparison" : "Compare";
            // A question from the facts: its facts' lines are its note, always shown, with where they came from.
            _sessionNote.Text = question.FromFacts ? question.Note : _sessionOptions.ShowNotes && question.Note.Length > 0 ? $"Its note: “{question.Note}”" : "";
            _sessionNote.Visible = _sessionNote.Text.Length > 0;
            _sessionFrom.Text = _pack != null ? StudyFacts.AnsweredFrom(_pack, _ownFacts.Facts, question) : "";
            _sessionFrom.Visible = _sessionFrom.Text.Length > 0;
            ShowSessionFacts(question);
            // Its name can be heard, and with "By themselves too" is said once as the answer shows.
            string spoken = SessionSpokenAnswer(question);
            _sessionSpeaker.Visible = SpeakersShown && spoken.Length > 0;
            if (!ReferenceEquals(_sessionSaidFor, last))
            {
                _sessionSaidFor = last;
                if (spoken.Length > 0) SayByItself(spoken);
            }
            _sessionNext.Text = session.Index >= session.Count - 1 ? "Finish ›" : "Next question ›";
        }
        _sessionHelp.Visible = !answered && !pending && !waiting && _sessionOverlap == null;
        _sessionHintButton.Visible = question.Hint.Length > 0 && _sessionHint.Length == 0;
        _sessionSkip.Visible = _sessionOptions.AllowSkip && session.Index < session.Count - 1;
        ShowSessionAsked(session);
        _sessionKeys.Text = pending ? "S, T, G say how sure · Esc end"
            : answered ? (SessionThen() is { } then ? $"1–{then.Choices.Count} answer · Enter next · Esc end" : SessionCanCompare() ? "C compare · Enter next · Esc end" : "Enter next · Esc end")
            : onBone ? SessionOnBoneKeys(question)
            : SessionAsksList(question) ? (question.Mode == AnswerMode.Choices ? $"1–{System.Math.Min(9, question.Choices.Count)} tick · Enter check · Esc end" : "Enter adds · Ctrl+Enter checks · Esc end")
            : typed || everyName ? (mystery ? "Enter answers · Space draws back · Esc end" : "Enter answers · Esc end") : find ? "Click on the bone · Esc end"
            : mystery ? $"1–{question.Choices.Count} answer · Space draws back · Esc end" : question.Choices.Count == 2 ? "1–2 answer · Esc end"
            : $"1–{System.Math.Clamp(question.Choices.Count, 4, 9)} answer · Esc end";
    }

    /// <summary>
    /// ASKED IN THIS SESSION at the foot of the Study panel (S7-ask): in a
    /// session that asks questions from the facts, each kind asked so far,
    /// the question on show included, in the order first asked, with how it
    /// is answered ("What attaches here? · typed"); hidden in other sessions.
    /// </summary>
    private void ShowSessionAsked(StudySession session)
    {
        bool shown = StudyFacts.AsksFromFacts(session.Questions);
        _sessionAsked.Visible = shown;
        if (!shown) return;
        List<(string Kind, string How)> asked = StudyFacts.AskedSoFar(session.Questions.Take(System.Math.Min(session.Index + 1, session.Count)));
        string key = string.Join("\n", asked.Select(a => a.Kind + "\t" + a.How));
        if (key == _sessionAskedShown) return;
        _sessionAskedShown = key;
        foreach (Node child in _sessionAskedLines.GetChildren())
        {
            _sessionAskedLines.RemoveChild(child);
            child.QueueFree();
        }
        for (int i = 0; i < asked.Count; i++)
        {
            HBoxContainer line = new() { Name = "Asked" + i };
            line.AddThemeConstantOverride("separation", 0);
            Label kind = new() { Name = "Kind", Text = asked[i].Kind };
            Look.FontSize(kind, 13);
            line.AddChild(kind);
            Label how = new()
            {
                Name = "How", Text = asked[i].How.Length > 0 ? " · " + asked[i].How : "", AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            Look.FontSize(how, 13);
            how.AddThemeColorOverride("font_color", Look.Quiet);
            line.AddChild(how);
            _sessionAskedLines.AddChild(line);
        }
    }

    /// <summary>
    /// On Climb: the strip of rungs under the question (those passed ticked,
    /// the one the question stands on lit) and a line on how this thing went
    /// the last time. Hidden for a question that does not climb.
    /// </summary>
    private void ShowSessionRungs(StudySession session, Question question)
    {
        bool climbs = question.Climbs && question.Rung >= 0 && !_sessionWaitsForScan;
        _sessionRungs.Visible = climbs;
        _sessionClimbNote.Visible = climbs && !session.Answered;
        if (!climbs) return;
        foreach (Node old in _sessionRungs.GetChildren())
        {
            _sessionRungs.RemoveChild(old);
            old.QueueFree();
        }
        foreach (int rung in StudyClimb.RungsOf(question))
        {
            bool here = rung == question.Rung, passed = rung < question.Rung;
            Label chip = new()
            {
                Name = "Rung" + rung, Text = StudyClimb.Title(rung) + (passed ? " ✓" : ""), HorizontalAlignment = HorizontalAlignment.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Stop, ClipText = true,
                TooltipText = Bones.Ui.Tips.Text(here ? $"Climb: this question is asked on the rung \"{StudyClimb.Title(rung)}\". Right, the next time it is a rung up; missed, a rung down"
                    : passed ? $"Climb: the rung \"{StudyClimb.Title(rung)}\" is behind this one" : $"Climb: the rung \"{StudyClimb.Title(rung)}\" is still ahead"),
            };
            Look.FontSize(chip, 12);
            chip.AddThemeColorOverride("font_color", here ? Look.Text : passed ? Look.Accent : Look.Dim);
            chip.AddThemeStyleboxOverride("normal", Look.Box(here ? Look.Chosen : Look.Panel, 4, 4, here ? Look.Accent : Look.Line));
            _sessionRungs.AddChild(chip);
        }
        _sessionClimbNote.Text = question.Repeat ? "Climbing: missed a moment ago, so it is asked a rung down."
            : StudyClimb.Note(question, _sessionClimbBefore.GetValueOrDefault(question.Key));
    }

    private static string SessionAnswerWords(Question question) =>
        question.Answer.Length > 1 && char.IsUpper(question.Answer[0]) ? StudyNames.WithThe(question.Answer) : question.Answer;

    /// <summary>The controls a question is answered with: four choices; every name in a list that typing filters; a box to type in; or none, for a click on the bone.</summary>
    private void FillSessionAnswers(Question question, bool everyName, bool typed, bool find, bool waiting)
    {
        foreach (Node old in _sessionAnswers.GetChildren())
        {
            _sessionAnswers.RemoveChild(old);
            old.QueueFree();
        }
        _sessionChoices.Clear();
        _sessionAnswers.SizeFlagsVertical = Control.SizeFlags.Fill;
        _sessionBox = null;
        _sessionTree = null;
        _sessionSideRow = null;
        _sessionListBox = null;
        _sessionCheck = null;
        if (OnTheBone(question))
        {
            if (!waiting) FillSessionOnBone(question);
            return;
        }
        if (find || waiting || _pack is not { } pack) return;
        Bone? bone = pack.Bones.FirstOrDefault(b => b.Id == question.BoneId);
        bool ofBone = StudyKinds.Of(question.Kind)?.AnswersLike.Length > 0 || question.Kind == QuestionKind.NameBone;
        if (everyName || typed)
            _sessionNames = question.FromFacts ? question.NameList.ToList()
                : ofBone || bone == null ? StudyNames.Bones(pack, question.Names) : StudyNames.FeaturesOf(pack, bone, _sessionScans, question.Names);
        // Several right answers, all to be named (S7-ask): each added to a list, then Check.
        if (SessionAsksList(question))
        {
            FillSessionList(question);
            return;
        }
        if (question.SideAsked && !typed)
        {
            _sessionSideRow = new ChoiceRow { Fill = true };
            _sessionSideRow.Name = "Side";
            _sessionSideRow.Make(new[] { ("Left", "It is from the left side of the body"), ("Right", "It is from the right side of the body") }, 0);
            _sessionSideRow.On = -1;
            _sessionSideRow.Chosen += index => _sessionSide = index == 0 ? Side.Left : Side.Right;
            _sessionAnswers.AddChild(PlanLine("its side", _sessionSideRow));
        }
        if (typed || everyName)
        {
            _sessionBox = new LineEdit
            {
                Name = "Box", PlaceholderText = typed ? "Type the name" : "Type to find a name", ClearButtonEnabled = true,
                TooltipText = Bones.Ui.Tips.Text(typed ? "Type the name and press Enter. Spelling is judged as the session was planned, and a slip is always pointed out"
                    : "Type part of a name: the list keeps what matches. Enter answers with the first; the arrows choose another"),
            };
            Look.FontSize(_sessionBox, 15);
            _sessionAnswers.AddChild(_sessionBox);
            if (typed) _sessionBox.TextSubmitted += SessionTyped;
            else
            {
                _sessionTree = new Tree
                {
                    Name = "Names", HideRoot = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, Look.Px(220)), FocusMode = Control.FocusModeEnum.None,
                    TooltipText = Bones.Ui.Tips.Text("Every name to choose from: a click on a region opens it, a click on a name chooses it"),
                };
                _sessionAnswers.AddChild(_sessionTree);
                // The list takes what height the panel has left.
                _sessionAnswers.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
                bool outline = ofBone;
                _sessionBox.TextChanged += _ => FillSessionNames(outline);
                _sessionBox.TextSubmitted += _ => SessionName(_sessionPickedId.Length > 0 ? _sessionPickedId : FirstSessionName());
                _sessionTree.ItemSelected += () =>
                {
                    TreeItem? item = _sessionTree?.GetSelected();
                    string id = item?.GetMetadata(0).AsString() ?? "";
                    if (id.Length == 0 && item != null) item.Collapsed = !item.Collapsed;
                    _sessionPickedId = id;
                    ShowSessionAnswerButton();
                };
                FillSessionNames(outline);
            }
            _sessionAnswerButton = new Button
            {
                Name = "Answer", Text = "Answer", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(38)),
                TooltipText = Bones.Ui.Tips.Text("Answer with the name typed or chosen (Enter)"),
            };
            Look.FontSize(_sessionAnswerButton, 15);
            _sessionAnswerButton.Pressed += () =>
            {
                if (_sessionTree == null) SessionTyped(_sessionBox?.Text ?? "");
                else SessionName(_sessionPickedId.Length > 0 ? _sessionPickedId : FirstSessionName());
            };
            _sessionAnswers.AddChild(_sessionAnswerButton);
            AddSessionDrawBack(question);
            ShowSessionAnswerButton();
            if (IsInsideTree() && DisplayServer.GetName() != "headless") _sessionBox.CallDeferred(Control.MethodName.GrabFocus);
            return;
        }
        for (int i = 0; i < question.Choices.Count; i++)
        {
            int choice = i;
            Button button = new()
            {
                Name = "Choice" + (i + 1), Text = $"{i + 1}   {question.Choices[i]}", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, ClipText = true,
                CustomMinimumSize = new Vector2(0f, Look.Px(40)), TooltipText = Bones.Ui.Tips.Text($"Answer \"{question.Choices[i]}\" (the key {i + 1})"),
            };
            Look.FontSize(button, 15);
            button.Pressed += () => SessionChoice(choice);
            _sessionAnswers.AddChild(button);
            _sessionChoices.Add(button);
        }
        AddSessionDrawBack(question);
    }

    /// <summary>A mystery bone's button under its answers: Draw back, until the whole bone is in view.</summary>
    private void AddSessionDrawBack(Question question)
    {
        if (question.Kind != QuestionKind.MysteryBone || question.Looks.Count == 0 || _session is not { } session) return;
        bool more = session.Look < question.Looks.Count;
        Button back = new()
        {
            Name = "DrawBack", Text = "Draw back: the next look", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(36)), Disabled = !more,
            TooltipText = Bones.Ui.Tips.Text(more ? "Show more of the bone (Space). Named at this look it comes back later than named after drawing back"
                : "The whole bone is in view: there is no further look"),
        };
        Look.FontSize(back, 14);
        back.Pressed += SessionDrawBack;
        _sessionAnswers.AddChild(back);
        _sessionAnswers.AddChild(PlanQuiet("DrawBackWords", "The sooner you name it, the better it counts. A wrong answer ends it.", 12));
    }

    private void ShowSessionAnswerButton()
    {
        if (_sessionAnswerButton == null || !GodotObject.IsInstanceValid(_sessionAnswerButton)) return;
        string chosen = _sessionNames.FirstOrDefault(n => n.Id == _sessionPickedId)?.Forms.FirstOrDefault() ?? "";
        _sessionAnswerButton.Text = _sessionTree != null && chosen.Length > 0 ? "Answer: " + chosen : "Answer";
    }

    /// <summary>The first name the list shows that matches what is typed, or nothing when nothing is typed.</summary>
    private string FirstSessionName()
    {
        string typed = _sessionBox?.Text.Trim() ?? "";
        if (typed.Length == 0) return "";
        return SessionMatches(typed).FirstOrDefault()?.Id ?? "";
    }

    private List<NameEntry> SessionMatches(string typed) =>
        _sessionNames.Where(n => n.Forms.Any(f => f.Contains(typed, System.StringComparison.OrdinalIgnoreCase)))
            .OrderBy(n => n.Forms.Any(f => f.StartsWith(typed, System.StringComparison.OrdinalIgnoreCase)) ? 0 : 1).ThenBy(n => n.Forms.FirstOrDefault() ?? "", System.StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Fill the list of names: the skeleton's outline, folded, for bones (only what matches while typing, the outline kept); a plain list for a bone's features.</summary>
    private void FillSessionNames(bool outline)
    {
        if (_sessionTree is not { } tree || _pack is not { } pack) return;
        tree.Clear();
        TreeItem root = tree.CreateItem();
        string typed = _sessionBox?.Text.Trim() ?? "";
        _sessionPickedId = "";
        HashSet<string>? matching = typed.Length > 0 ? SessionMatches(typed).Select(n => n.Id).ToHashSet() : null;
        void Leaf(TreeItem under, NameEntry entry)
        {
            TreeItem item = tree.CreateItem(under);
            item.SetText(0, entry.Forms.FirstOrDefault() ?? entry.Id);
            item.SetMetadata(0, entry.Id);
        }
        if (!outline)
        {
            foreach (NameEntry entry in matching == null ? _sessionNames.OrderBy(n => n.Forms.FirstOrDefault() ?? "", System.StringComparer.OrdinalIgnoreCase).ToList() : SessionMatches(typed)) Leaf(root, entry);
        }
        else
        {
            Dictionary<string, NameEntry> byId = _sessionNames.ToDictionary(n => n.Id, n => n);
            bool Any(string groupId) => pack.BonesInGroup(groupId).Any(b => matching == null || matching.Contains(StudyKeys.BoneOf(b)));
            void Group(TreeItem under, BoneGroup group)
            {
                if (!Any(group.Id)) return;
                TreeItem item = tree.CreateItem(under);
                int count = pack.BonesInGroup(group.Id).Count(b => matching == null || matching.Contains(StudyKeys.BoneOf(b)));
                item.SetText(0, $"{pack.GroupName(group.Id)}   {count}");
                item.SetMetadata(0, "");
                item.SetCustomColor(0, Look.Quiet);
                item.Collapsed = matching == null;
                foreach (BoneGroup child in pack.ChildGroups(group.Id)) Group(item, child);
                foreach (string stem in pack.BonesDirectlyIn(group.Id).Select(StudyKeys.BoneOf).Distinct())
                    if (byId.TryGetValue(stem, out NameEntry? entry) && (matching == null || matching.Contains(stem))) Leaf(item, entry);
            }
            foreach (BoneGroup top in pack.RootGroups().Where(g => g.Id != PlanSetsRow)) Group(root, top);
        }
        ShowSessionAnswerButton();
    }

    /// <summary>Once answered (or waiting to be told how sure): the answers stay as they were, greyed, with yours and, once marked, the right one said.</summary>
    private void MarkSessionAnswers(StudySession session, Question question, bool answered)
    {
        bool marked = answered && session.MarksAsItGoes;
        if (OnTheBone(question))
        {
            ShowSessionOnBoneAnswered(session, question, answered);
            if (!answered && _sessionPendingWords.Length > 0) _sessionWords.Text = $"Your answer: {_sessionPendingWords}.";
            return;
        }
        foreach (Node node in _sessionAnswers.GetChildren())
            if (node is BaseButton button) button.Disabled = true;
        if (_sessionBox != null)
        {
            _sessionBox.Editable = false;
            _sessionBox.ReleaseFocus();
        }
        for (int i = 0; i < _sessionChoices.Count; i++)
        {
            Button choice = _sessionChoices[i];
            choice.Disabled = true;
            string words = $"{i + 1}   {question.Choices[i]}";
            bool yours = answered ? session.LastChoice == i : question.Choices[i] == _sessionPendingWords;
            if (marked && i == question.Correct) words += "   ✓";
            if (yours) words += "   · your answer";
            choice.Text = words;
            if (marked && i == question.Correct) choice.AddThemeColorOverride("font_disabled_color", Look.Accent);
            else if (yours) choice.AddThemeColorOverride("font_disabled_color", Look.Text);
        }
        if (_sessionChoices.Count == 0 && !answered && _sessionPendingWords.Length > 0) _sessionWords.Text = $"Your answer: {_sessionPendingWords}.";
        if (question.FromFacts) MarkSessionFactAnswers(session, question, answered);
    }

    // ---- Questions from the facts (Stage 10, 10e-1; S7-ask as answered, D-275 answer 4) -----

    /// <summary>A question asked from the facts with more than one right answer: answered as a list, each name added, then Check.</summary>
    private static bool SessionAsksList(Question question) =>
        question.FromFacts && question.RightIds.Count > 1 && question.Mode is AnswerMode.Choices or AnswerMode.EveryName or AnswerMode.Typed;

    /// <summary>
    /// The answers of a question with several right ones: from choices, a
    /// tick for each; from every name, the box and the list, each name chosen
    /// added; typed, the box, each name added with Enter. The names given so
    /// far under them, each with ×, then Check (Ctrl+Enter).
    /// </summary>
    private void FillSessionList(Question question)
    {
        AnswerMode mode = question.Mode;
        if (mode == AnswerMode.Choices)
        {
            for (int i = 0; i < question.Choices.Count; i++)
            {
                int choice = i;
                CheckBox tick = new()
                {
                    Name = "Choice" + (i + 1), Text = i < 9 ? $"{i + 1}   {question.Choices[i]}" : question.Choices[i], FocusMode = Control.FocusModeEnum.None, ClipText = true,
                    CustomMinimumSize = new Vector2(0f, Look.Px(36)), ButtonPressed = _sessionTicks.Contains(i),
                    TooltipText = Bones.Ui.Tips.Text($"Tick \"{question.Choices[i]}\" if it is one of them" + (i < 9 ? $" (the key {i + 1})" : "") + "; Check once every right one is ticked"),
                };
                Look.FontSize(tick, 15);
                GiveTickLook(tick);
                tick.Toggled += on =>
                {
                    if (on) _sessionTicks.Add(choice);
                    else _sessionTicks.Remove(choice);
                    ShowSessionCheck();
                };
                _sessionAnswers.AddChild(tick);
                _sessionChoices.Add(tick);
            }
        }
        else
        {
            bool typed = mode == AnswerMode.Typed;
            _sessionBox = new LineEdit
            {
                Name = "Box", PlaceholderText = typed ? "Type a name, then Enter" : "Type to find a name", ClearButtonEnabled = true,
                TooltipText = Bones.Ui.Tips.Text(typed ? "Type one name and press Enter to add it; then the next. Ctrl+Enter checks them all. Spelling is judged as the session was planned, and a slip is always pointed out"
                    : "Type part of a name: the list keeps what matches. Enter adds the first; a click on a name adds it. Ctrl+Enter checks them all"),
            };
            Look.FontSize(_sessionBox, 15);
            _sessionAnswers.AddChild(_sessionBox);
            _sessionBox.TextSubmitted += SessionListSubmitted;
            _sessionBox.TextChanged += _ => ShowSessionCheck();
            if (!typed)
            {
                _sessionTree = new Tree
                {
                    Name = "Names", HideRoot = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, Look.Px(180)), FocusMode = Control.FocusModeEnum.None,
                    TooltipText = Bones.Ui.Tips.Text("Every name to choose from: a click on a name adds it to your answer"),
                };
                _sessionAnswers.AddChild(_sessionTree);
                _sessionAnswers.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
                _sessionBox.TextChanged += _ => FillSessionNames(false);
                _sessionTree.ItemSelected += () =>
                {
                    string id = _sessionTree?.GetSelected()?.GetMetadata(0).AsString() ?? "";
                    if (id.Length > 0) Callable.From(() => SessionListAdd(id)).CallDeferred();
                };
                FillSessionNames(false);
            }
            _sessionListBox = new VBoxContainer { Name = "YourNames" };
            _sessionListBox.AddThemeConstantOverride("separation", 2);
            _sessionAnswers.AddChild(_sessionListBox);
            FillSessionListNames(question);
            if (IsInsideTree() && DisplayServer.GetName() != "headless") _sessionBox.CallDeferred(Control.MethodName.GrabFocus);
        }
        _sessionCheck = new Button
        {
            Name = "Check", Text = "Check", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(38)),
            TooltipText = Bones.Ui.Tips.Text("Answer with the names given (Ctrl+Enter): right only when every right one is named and none that does not belong"),
        };
        Look.FontSize(_sessionCheck, 15);
        _sessionCheck.Pressed += SessionCheckList;
        _sessionAnswers.AddChild(_sessionCheck);
        ShowSessionCheck();
    }

    /// <summary>The names given so far, under the box: each with × to take it out.</summary>
    private void FillSessionListNames(Question question)
    {
        if (_sessionListBox is not { } box) return;
        foreach (Node old in box.GetChildren())
        {
            box.RemoveChild(old);
            old.QueueFree();
        }
        if (_sessionList.Count == 0) return;
        Label title = new() { Name = "Title", Text = $"Your answer so far · {_sessionList.Count} of {question.RightIds.Count}" };
        Look.FontSize(title, 12);
        title.AddThemeColorOverride("font_color", Look.Quiet);
        box.AddChild(title);
        for (int i = 0; i < _sessionList.Count; i++)
        {
            string given = _sessionList[i];
            HBoxContainer row = new() { Name = "Given" + i };
            Label words = new() { Name = "Words", Text = SessionListShown(question, given), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
            Look.FontSize(words, 14);
            row.AddChild(words);
            Button remove = new()
            {
                Name = "Remove", Text = "×", Flat = true, FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text($"Take \"{words.Text}\" out of your answer"),
            };
            Look.FontSize(remove, 14);
            remove.Pressed += () => SessionListRemove(given);
            row.AddChild(remove);
            box.AddChild(row);
        }
    }

    /// <summary>A name given as the list shows it: typed, as typed; chosen from every name, the entry's name.</summary>
    private string SessionListShown(Question question, string given) =>
        question.Mode == AnswerMode.EveryName ? _sessionNames.FirstOrDefault(n => n.Id == given)?.Shown ?? given : given;

    /// <summary>Enter in the box: the name typed (or the first that matches, from every name) is added; Ctrl+Enter adds it and checks them all.</summary>
    private void SessionListSubmitted(string text)
    {
        bool check = Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta);
        if (_session?.Current is not { } question || !SessionAsksList(question)) return;
        if (question.Mode == AnswerMode.EveryName)
        {
            string id = _sessionPickedId.Length > 0 ? _sessionPickedId : FirstSessionName();
            if (id.Length > 0) SessionListAdd(id);
        }
        else SessionListAdd(text);
        if (check) SessionCheckList();
    }

    /// <summary>Add a name to the answer of a question with several right ones: typed (several in one go split at commas and "and"), or an entry's id.</summary>
    private void SessionListAdd(string given)
    {
        if (_session is not { Answered: false, Current: { } question } || !SessionAsksList(question) || _sessionPending != null) return;
        IEnumerable<string> names = question.Mode == AnswerMode.Typed ? StudyFacts.NamesIn(question, given) : new[] { given.Trim() };
        foreach (string name in names.Where(n => n.Length > 0))
            if (!_sessionList.Contains(name, System.StringComparer.OrdinalIgnoreCase)) _sessionList.Add(name);
        if (_sessionBox != null)
        {
            _sessionBox.Text = "";
            if (IsInsideTree() && DisplayServer.GetName() != "headless") _sessionBox.GrabFocus();
        }
        if (_sessionTree != null) FillSessionNames(false);
        FillSessionListNames(question);
        ShowSessionCheck();
    }

    private void SessionListRemove(string given)
    {
        if (_session is not { Answered: false, Current: { } question } || _sessionPending != null) return;
        _sessionList.Remove(given);
        FillSessionListNames(question);
        ShowSessionCheck();
    }

    /// <summary>Check: how many are given, and whether there is anything to check yet.</summary>
    private void ShowSessionCheck()
    {
        if (_sessionCheck == null || !GodotObject.IsInstanceValid(_sessionCheck) || _session?.Current is not { } question) return;
        int given = question.Mode == AnswerMode.Choices ? _sessionTicks.Count : _sessionList.Count;
        bool boxed = question.Mode == AnswerMode.Typed && (_sessionBox?.Text.Trim().Length ?? 0) > 0;
        _sessionCheck.Disabled = given == 0 && !boxed;
        string what = question.Mode == AnswerMode.Choices ? "ticked" : "named";
        _sessionCheck.Text = given == 0 ? "Check" : $"Check: {given} {what} of {question.RightIds.Count}";
    }

    /// <summary>Check the names given: ticked, chosen or typed (with what is still in the box), judged all together.</summary>
    private void SessionCheckList()
    {
        if (_session is not { Answered: false, Current: { } question } || !SessionAsksList(question) || _sessionPending != null) return;
        switch (question.Mode)
        {
            case AnswerMode.Choices:
            {
                List<int> ticks = _sessionTicks.ToList();
                if (ticks.Count == 0) return;
                SessionAnswerWith(string.Join(", ", ticks.Select(i => question.Choices[i])), sure => _session?.AnswerTicked(ticks, SessionSeconds(), sure));
                break;
            }
            case AnswerMode.EveryName:
            {
                List<string> ids = _sessionList.ToList();
                if (ids.Count == 0) return;
                SessionAnswerWith(string.Join(", ", ids.Select(id => SessionListShown(question, id))), sure => _session?.AnswerChosen(ids, SessionSeconds(), sure));
                break;
            }
            default:
            {
                List<string> typed = _sessionList.ToList();
                if (_sessionBox?.Text.Trim() is { Length: > 0 } left) typed.AddRange(StudyFacts.NamesIn(question, left).Where(n => !typed.Contains(n, System.StringComparer.OrdinalIgnoreCase)));
                if (typed.Count == 0) return;
                SessionAnswerWith(string.Join(", ", typed), sure => _session?.AnswerList(typed, SessionSeconds(), sure));
                break;
            }
        }
    }

    /// <summary>The line under a question from the facts: what is lit (or that there is no scan), and how it is answered.</summary>
    private string SessionFactWords(Question question)
    {
        string what = question.SpecimenId.Length == 0 ? "No scan or model of it in what is chosen: the question names the bone. "
            : question.FeatureIds.Count > 0 ? "The place lit on the bone. " : "";
        string how = SessionAsksList(question)
            ? question.Mode switch
            {
                AnswerMode.Choices => "Tick every right one, then Check.",
                AnswerMode.EveryName => "Choose each from the list (Enter takes the first that matches), then Check (Ctrl+Enter).",
                _ => "Type each name, then Enter; Check (Ctrl+Enter) when all are in.",
            }
            : question.Mode switch
            {
                AnswerMode.EveryName => "Type part of its name, or choose it from the list.",
                AnswerMode.Typed => "Type its name, then Enter.",
                _ => "",
            };
        return (what + how).Trim();
    }

    /// <summary>
    /// A question from the facts, marked: how many were named of how many
    /// ("Right: all three.", "Not quite: 2 of 3."), then what was missed,
    /// what does not belong, a spelling pointed out, and that a miss is
    /// asked again; given up or out of time, the right answers.
    /// </summary>
    private (string Verdict, string Advice) SessionFactVerdictOf(Question question, StudyAnswer last)
    {
        int count = question.RightIds.Count;
        string rights = StudyFacts.RightWords(question);
        string them = count == 1 ? "It is " + SessionFactName(question, rights) : "They are " + rights;
        if (last.GaveUp) return (them + ".", "");
        if (last.TimedOut) return ($"The time ran out. {them}.", "");
        ListVerdict verdict = StudyFacts.Verdict(question, last.Named);
        // One right answer, missed: said as for a name, with a spelling pointed out.
        if (count == 1 && !last.Right)
            return ($"Not quite: {char.ToLowerInvariant(them[0])}{them[1..]}.", string.Join(" ", last.Named.Where(n => n.SpeltAs.Length > 0).Select(n => $"It is spelt “{n.SpeltAs}”.")));
        string advice = verdict.Rest;
        bool partly = !last.Right && last.Named.Any(n => n.RightId.Length > 0);
        if (partly) advice = (advice + (_sessionOptions.AskMissedAgain ? " Counted wrong: it is asked again later, as a miss is." : " Counted wrong.")).Trim();
        return (verdict.Head, advice);
    }

    /// <summary>One right answer in a sentence: "the deltoid", "the scapula"; a kind of bone as it is ("long bone" becomes "a long bone").</summary>
    private static string SessionFactName(Question question, string name) =>
        question.Kind == QuestionKind.KindOfBone ? "a " + name : "the " + name;

    /// <summary>
    /// A question from the facts once answered (or waiting for how sure):
    /// the choices ticked marked, every right one with ✓; typed or chosen, a
    /// box of the names given, each ✓ right, ~ right but misspelt, or ✗ not
    /// one of them.
    /// </summary>
    private void MarkSessionFactAnswers(StudySession session, Question question, bool answered)
    {
        bool marked = answered && session.MarksAsItGoes;
        StudyAnswer? last = answered ? session.LastAnswer : null;
        if (question.Mode == AnswerMode.Choices && _sessionChoices.Count > 0)
        {
            if (_sessionCheck != null && GodotObject.IsInstanceValid(_sessionCheck)) _sessionCheck.Visible = false;
            for (int i = 0; i < _sessionChoices.Count && i < question.Choices.Count; i++)
            {
                Button choice = _sessionChoices[i];
                bool right = question.Rights.Contains(i);
                bool yours = last != null ? last.Named.Any(n => n.Given == question.Choices[i]) : _sessionTicks.Contains(i) || question.Choices[i] == _sessionPendingWords;
                string words = (i < 9 ? $"{i + 1}   " : "") + question.Choices[i];
                if (marked && right) words += "   ✓";
                if (yours) words += SessionAsksList(question) ? "   · ticked" : "   · your answer";
                choice.Text = words;
                if (choice is CheckBox box) box.SetPressedNoSignal(yours);
                if (marked && right) choice.AddThemeColorOverride("font_disabled_color", Look.Accent);
                else if (marked && yours) choice.AddThemeColorOverride("font_disabled_color", Look.Warning);
                else if (yours) choice.AddThemeColorOverride("font_disabled_color", Look.Text);
            }
            return;
        }
        if (_sessionAnswers.GetNodeOrNull("YourAnswer") is Node before)
        {
            _sessionAnswers.RemoveChild(before);
            before.QueueFree();
        }
        if (last == null && _sessionPendingWords.Length == 0) return;
        // The box, the list and Check give way to the answer given; given up or out of time, there is none to show.
        if (last is { GaveUp: true } or { TimedOut: true } && last.Named.Count == 0)
        {
            foreach (Node node in _sessionAnswers.GetChildren())
                if (node is Control control && node != _sessionBox) control.Visible = false;
            return;
        }
        foreach (Node node in _sessionAnswers.GetChildren())
            if (node is Control control) control.Visible = false;
        _sessionAnswers.SizeFlagsVertical = Control.SizeFlags.Fill;
        bool allRight = marked && last is { Right: true };
        PanelContainer panel = new() { Name = "YourAnswer" };
        panel.AddThemeStyleboxOverride("panel", Look.Box(allRight ? Look.Chosen.Lerp(Look.Panel, 0.55f) : Look.Panel, 6, 10, allRight ? Look.Accent : Look.Line));
        VBoxContainer lines = new() { Name = "Lines" };
        lines.AddThemeConstantOverride("separation", 2);
        panel.AddChild(lines);
        Label title = new() { Name = "Title", Text = question.Mode == AnswerMode.Typed ? "You typed:" : "You chose:" };
        Look.FontSize(title, 14);
        lines.AddChild(title);
        IEnumerable<(string Words, AnswerMark? Mark)> given = last != null && last.Named.Count > 0
            ? last.Named.Select(n => (n.Given + (n.SpeltAs.Length > 0 ? $"  (spelt “{n.SpeltAs}”)" : ""), marked ? n.Mark : (AnswerMark?)null))
            : (last?.Given ?? _sessionPendingWords).Split(", ", System.StringSplitOptions.RemoveEmptyEntries).Select(w => (w, (AnswerMark?)null));
        int row = 0;
        foreach ((string words, AnswerMark? mark) in given)
        {
            Label line = new()
            {
                Name = "Given" + row++, AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = (mark switch { AnswerMark.Right => "✓  ", AnswerMark.Close => "~  ", AnswerMark.Wrong => "✗  ", _ => "·  " }) + words,
            };
            Look.FontSize(line, 14);
            line.AddThemeColorOverride("font_color", mark switch { AnswerMark.Right => Look.Accent, AnswerMark.Close or AnswerMark.Wrong => Look.Warning, _ => Look.Text });
            lines.AddChild(line);
        }
        if (row == 0)
        {
            Label nothing = new() { Name = "Given0", Text = "Nothing." };
            Look.FontSize(nothing, 14);
            lines.AddChild(nothing);
        }
        _sessionAnswers.AddChild(panel);
    }
}
