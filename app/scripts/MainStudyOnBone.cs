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
/// The study mode's Stage 6, second part (S3's boards): the four kinds of
/// question answered on the bone itself. Put it in position: the scan
/// starts turned away, the person turns it and says Done; it is marked by
/// the angle from its place, then turns there with the direction marks on.
/// Trace it: a line drawn along the bone, click by click or in one drag.
/// Paint it: the brush, in the answer's colour. Label the bone: numbered
/// pins named from a bank or typed, or names put in their places. What the
/// person draws is an aid on the view: plainly not bone, and never saved
/// into a scan. The core (`StudyOnBone.cs`) marks; this shows and gathers.
/// </summary>
public partial class Main
{
    /// <summary>What the person draws is in the answer's colour; what is right is shown in teal.</summary>
    private const string SessionYoursColour = "#D9A54A", SessionRightColour = "#5BC0B5", SessionMissColour = "#ff7a59", SessionPlainColour = "#F2F0EA";
    private const string SessionLineId = "study-your-line", SessionPaintId = "study-your-paint", SessionPinId = "study-pin-", SessionPlacedId = "study-placed-";

    /// <summary>For the self-test: scans and marks made up for it (the collection's own scans are marked only in the app), and the way a scan sits.</summary>
    private System.Func<List<StudyScan>, List<StudyScan>>? _sessionScansOverride;
    private System.Func<string, List<Annotation>?>? _sessionMarksOverride;
    private System.Func<string, ModelOrientation?>? _sessionOrientationOverride;

    /// <summary>Put it in position: until it is answered, the scan's set-up is kept from the ball, the named views and the direction marks.</summary>
    private bool _sessionViewsHidden;
    /// <summary>Put it in position, answered: the direction marks are on, whatever Display says, until the question is left.</summary>
    private bool _sessionMarksOn;

    /// <summary>Trace it: the line so far, piece by piece (a click's piece, or a drag's), each point with the way the bone faces there, in the scan's coordinates.</summary>
    private readonly List<List<(Vector3 At, Vector3 Way)>> _sessionLinePieces = new();
    private bool _sessionLineByDrag, _sessionStroke;

    /// <summary>Paint it: the surface points painted, what they were before each stroke (for Undo), the brush's reach in the scan's units, and whether it rubs out.</summary>
    private HashSet<int> _sessionPaint = new();
    private readonly List<HashSet<int>> _sessionPaintBefore = new();
    private (Vector3 At, Vector3 Way) _sessionPaintAt;
    private double _sessionBrush;
    private bool _sessionRubs;
    /// <summary>The paint is being compared with the right area, away from the main thread.</summary>
    private Task<double>? _sessionOverlap;

    /// <summary>Label the bone: the pin picked (its number; 0 for none), the name given to each pin, and where each pin's name was put on the bone.</summary>
    private int _sessionPin;
    private readonly Dictionary<int, string> _sessionPinNames = new();
    private readonly Dictionary<int, (Vector3 At, Vector3 Way)> _sessionPinSpots = new();

    /// <summary>What the person drew for each answer of the session (their line, their paint, their pins as marked): shown again beside the right answer, and by Show it at the end.</summary>
    private readonly Dictionary<StudyAnswer, List<Annotation>> _sessionAids = new();
    /// <summary>Under the mark of an answer on the bone, above Next: what the colours on the bone mean, each pin's result, the question that follows on the same bone.</summary>
    private VBoxContainer _sessionAfter = null!;

    private static bool OnTheBone(Question? question) =>
        question is { Kind: QuestionKind.OrientBone or QuestionKind.TraceFeature or QuestionKind.PaintFeature or QuestionKind.LabelBone };

    /// <summary>A question on the bone is on show and can still be worked on.</summary>
    private bool StudyOnBoneOpen(QuestionKind kind) =>
        _session is { Answered: false, IsOver: false } session && session.Current?.Kind == kind && _sessionPending == null && !_sessionWaitsForScan && _sessionOverlap == null;

    /// <summary>The study brush is in hand: a drag on the bone paints.</summary>
    private bool StudyPainting => StudyOnBoneOpen(QuestionKind.PaintFeature);
    /// <summary>A line is being traced in one drag: a drag on the bone draws.</summary>
    private bool StudyDrawing => _sessionLineByDrag && StudyOnBoneOpen(QuestionKind.TraceFeature);
    /// <summary>The scan's set-up is hidden from the view's controls (a bone being put in position).</summary>
    private bool StudyHidesViews => _sessionViewsHidden;

    /// <summary>
    /// The bone on show, or its side, is asked and not answered yet, or its
    /// side is asked next on the same bone. The names of its directions would
    /// tell: palmar, plantar or mesial the region (a hint, which a session
    /// gives only where it was planned), medial, lateral, left or right the
    /// side. So the ball, the named views and the direction marks keep them
    /// back. (Every generic model is set up, so nearly every bone has them: D-315.)
    /// </summary>
    private bool StudyHidesDirections => (StudyHidesScan && _session?.Current is { } question && (question.SideAsked
            || question.Kind is QuestionKind.NameBone or QuestionKind.PartOfBone or QuestionKind.SectionOfBone or QuestionKind.PieceOfBone or QuestionKind.MysteryBone or QuestionKind.SideOfBone))
        || SessionThen() is { Kind: QuestionKind.SideOfBone };

    /// <summary>Whether the names are kept back on the view as it is drawn now.</summary>
    private bool _directionsKeptBack;

    /// <summary>A question is put, answered or left: the names that would tell the bone or its side go from the view, or come back to it.</summary>
    private void KeepDirectionsBack()
    {
        if (_directionsKeptBack == StudyHidesDirections) return;
        _directionsKeptBack = !_directionsKeptBack;
        RefreshViews(goHome: false);
        ApplyDirectionMarks();
    }

    /// <summary>The marks of the scan on show, as a session asks about them.</summary>
    private IEnumerable<Annotation> SessionFeatures() =>
        _sessionMarksOverride?.Invoke(_specimenOnShow?.Id ?? "") ?? _modelPanel.AllAnnotations();

    /// <summary>The way the scan on show sits, as "put it in position" is marked by: the collection's set-up (as the questions were made), else what the scan is shown with.</summary>
    private ModelOrientation? SessionOrientation() =>
        _sessionOrientationOverride?.Invoke(_specimenOnShow?.Id ?? "") ?? _modelPanel.Model?.Product.Orientation ?? _modelPanel.Model?.Views.Orientation;

    private static double[] SessionXyz(Vector3 v) => new double[] { v.X, v.Y, v.Z };

    private Bone? SessionBone(Question question) => _pack?.Bones.FirstOrDefault(b => b.Id == question.BoneId);

    /// <summary>"humerus", "hip bone": a bone's name as a sentence says it.</summary>
    private string SessionBoneInWords(Question question)
    {
        if (_pack is not { } pack || SessionBone(question) is not { } bone) return "bone";
        return StudyNames.InSentence(StudyNames.Shown(pack, bone, NameForms.English));
    }

    // ---- Starting and leaving a question on the bone ---------------------------------------

    /// <summary>The question's scan is on show: what its kind needs before it is asked.</summary>
    private void PutOnBoneQuestionOnShow(Question question)
    {
        switch (question.Kind)
        {
            case QuestionKind.OrientBone:
                ShowQuestionOrient(question);
                break;
            case QuestionKind.PaintFeature:
                // The brush starts about a twentieth of the scan across, as the app's own does.
                double rounded = System.Math.Round(_subjectRadius * 0.05, 1);
                _sessionBrush = rounded >= _subjectRadius * 0.02 ? rounded : _subjectRadius * 0.05;
                EnsureSurface();
                break;
            case QuestionKind.TraceFeature:
            case QuestionKind.LabelBone:
                EnsureSurface();
                // The first pin is picked, ready to be named.
                if (question.Kind == QuestionKind.LabelBone && question.Pins.Count > 0) _sessionPin = question.Pins[0].Number;
                break;
        }
    }

    /// <summary>
    /// Put it in position: the scan starts as its answer turned away (at
    /// least 60°), and Reset comes back to that start. Until it is answered
    /// the ball is plain, the named views rest and the direction marks are
    /// off, whatever Display says: the scan's set-up is the answer.
    /// </summary>
    private void ShowQuestionOrient(Question question)
    {
        if (question.Orient is not { } task || SessionOrientation() is not { } orientation) return;
        (double[] from, double[] up) = StudyOrient.StartView(task, orientation);
        _sessionViewsHidden = true;
        RefreshViews(goHome: false);
        ApplyDirectionMarks();
        _rig.SetHome(V(from), V(up), goThere: true);
    }

    /// <summary>The direction marks of a bone put in position: from the set-up it was marked by. With its side asked next, the mark away from the midline is left out: with the front and the top marked too, it would tell the side.</summary>
    private void ShowSessionDirections(Question question, bool sideAsked)
    {
        if (_directionMarks == null || SessionOrientation() is not { } orientation || _pack is not { } pack || SessionBone(question) is not { } bone) return;
        ModelSettings? views = _modelPanel.Model?.Views;
        DirectionLabels labels = views is { Orientation: not null } ? views.Labels : AnatomicalFrame.LabelsFor(AnatomicalFrame.DefaultTermSet(pack, bone), bone.Side);
        List<BodyDirection> marked = new() { BodyDirection.Anterior, BodyDirection.Superior, bone.Side == Side.Left ? BodyDirection.Left : BodyDirection.Right };
        if (sideAsked) marked.RemoveAt(2);
        _directionMarks.SetMarks(
            marked.Select(d => V(AnatomicalFrame.DirectionOf(orientation, d))).ToArray(),
            marked.Select(labels.Of).ToArray(),
            Enumerable.Range(0, marked.Count).ToArray());
        _sessionMarksOn = true;
        ApplyDirectionMarks();
    }

    /// <summary>A question is being left: what the person drew on it is dropped, and the view's controls are the scan's own again.</summary>
    private void LeaveOnBoneQuestion()
    {
        bool views = _sessionViewsHidden || _sessionMarksOn;
        _sessionViewsHidden = false;
        _sessionMarksOn = false;
        if (views)
        {
            RefreshViews(goHome: false);
            ApplyDirectionMarks();
        }
        _sessionLinePieces.Clear();
        _sessionLineByDrag = false;
        _sessionStroke = false;
        _sessionPaint = new HashSet<int>();
        _sessionPaintBefore.Clear();
        _sessionRubs = false;
        _sessionOverlap = null;
        _sessionPin = 0;
        _sessionPinNames.Clear();
        _sessionPinSpots.Clear();
        _annotationLayer.Bands = null;
        if (_input != null) _input.PaintMode = _modelPanel.IsPainting;
    }

    // ---- Put it in position -----------------------------------------------------------------

    /// <summary>Done: marked by the angle between the view as it is and the scan's place.</summary>
    private void SessionOrientDone()
    {
        if (!StudyOnBoneOpen(QuestionKind.OrientBone) || _session?.Current is not { Orient: { } task } || SessionOrientation() is not { } orientation) return;
        Basis view = new(_rig.OrientationGoal);
        double degrees = StudyOrient.Off(task, orientation, SessionXyz(view.Z), SessionXyz(view.Y));
        SessionAnswerWith("the way you turned it", sure => _session?.AnswerOrient(degrees, SessionSeconds(), sure));
    }

    /// <summary>A bone put in position has been answered: it turns smoothly to its place, so that the difference is seen, and the direction marks come on.</summary>
    private void SessionOrientAnswered(Question question)
    {
        _sessionViewsHidden = false;
        RefreshViews(goHome: false);
        if (question.Orient is { } task && SessionOrientation() is { } orientation)
        {
            (double[] from, double[] up) = StudyOrient.Target(task, orientation);
            _rig.LookFrom(V(from), V(up));
            ShowSessionDirections(question, SessionThen() != null);
        }
        ApplyDirectionMarks();
    }

    /// <summary>The question that follows the one just answered on the same scan (a bone's side, once it is in position), when it is answered from choices: it is asked in the same panel.</summary>
    private Question? SessionThen()
    {
        if (_session is not { Answered: true, MarksAsItGoes: true } session || session.Current is not { } question || session.Index + 1 >= session.Count) return null;
        Question next = session.Questions[session.Index + 1];
        return next.Follows.Length > 0 && next.Follows == question.Key && next.SpecimenId == question.SpecimenId && next.Mode == AnswerMode.Choices && next.Choices.Count is >= 2 and <= 4 && !next.SideAsked
            ? next : null;
    }

    /// <summary>The question that follows, answered from the panel of the one before: it is gone on to, and answered.</summary>
    private void SessionThenChoice(int choice)
    {
        if (SessionThen() is not { } next || choice < 0 || choice >= next.Choices.Count) return;
        NextQuestion();
        if (_session?.Current == next && !_sessionWaitsForScan) SessionChoice(choice);
    }

    // ---- Trace it ---------------------------------------------------------------------------

    private List<(Vector3 At, Vector3 Way)> SessionLine() => _sessionLinePieces.SelectMany(p => p).ToList();

    /// <summary>A click on the bone adds a point to the line: joined to the last along the surface, as the app's own line is laid, where the surface is ready and the two are not far apart.</summary>
    private void SessionLineClick(Vector3 point, Vector3 facing)
    {
        List<(Vector3 At, Vector3 Way)> piece = new();
        if (_sessionLinePieces.Count > 0 && MarkSurface is { } surface)
        {
            Vector3 last = _sessionLinePieces[^1][^1].At;
            float apart = last.DistanceTo(point);
            int from = surface.NearestPoint(last.X, last.Y, last.Z), to = surface.NearestPoint(point.X, point.Y, point.Z);
            if (from >= 0 && to >= 0 && from != to && apart < _subjectRadius * 0.6f)
            {
                List<double[]> path = surface.Way(from, to);
                // A way round that is much longer than the straight one is not what was meant: the two are joined straight.
                if (path.Count >= 2 && Measure.Length(path) <= apart * 2.5)
                    foreach (double[] step in path.Skip(1).Take(path.Count - 2)) piece.Add((V(step), V(surface.NormalOf(surface.NearestPoint(step[0], step[1], step[2])))));
            }
        }
        piece.Add((point, facing));
        _sessionLinePieces.Add(piece);
        SessionLineChanged();
    }

    /// <summary>The line in one drag: the pointer is over this spot of the bone.</summary>
    private void SessionLineDrag(Vector3 point, Vector3 facing)
    {
        if (!_sessionStroke)
        {
            _sessionLinePieces.Add(new List<(Vector3 At, Vector3 Way)> { (point, facing) });
            _sessionStroke = true;
            SessionLineChanged();
            return;
        }
        List<(Vector3 At, Vector3 Way)> stroke = _sessionLinePieces[^1];
        if (stroke[^1].At.DistanceTo(point) < _subjectRadius * 0.01f) return;
        stroke.Add((point, facing));
        DrawAnnotations();
    }

    /// <summary>Backspace: the last piece of the line (a click's, or a drag's) is taken back.</summary>
    private void SessionLineBack()
    {
        if (!StudyOnBoneOpen(QuestionKind.TraceFeature) || _sessionLinePieces.Count == 0) return;
        _sessionLinePieces.RemoveAt(_sessionLinePieces.Count - 1);
        _sessionStroke = false;
        SessionLineChanged();
    }

    private void SessionLineChanged()
    {
        ShowSessionWords();
        DrawAnnotations();
    }

    /// <summary>Done: marked by how much of the right line lies near the person's; "near" is scaled to the bone, as in find it.</summary>
    private void SessionTraceDone()
    {
        if (!StudyOnBoneOpen(QuestionKind.TraceFeature) || _session?.Current is not { } question) return;
        List<double[]> theirs = SessionLine().Select(p => SessionXyz(p.At)).ToList();
        if (theirs.Count < 2)
        {
            _sessionWords.Text = "Draw the line first: at least two points on the bone. Or choose “I don’t know: show me”.";
            return;
        }
        HashSet<string> ids = question.FeatureIds.ToHashSet();
        double tolerance = _subjectRadius * question.Tolerance;
        TraceResult best = SessionFeatures().Where(a => ids.Contains(a.Id)).Select(f => StudyTrace.Judge(StudyTrace.LineOf(f), theirs, tolerance))
            .OrderByDescending(r => r.Share).FirstOrDefault() ?? new TraceResult(0, 1, true, true);
        double rightFrom = question.RightFrom > 0 ? question.RightFrom : StudyTrace.RightFrom, closeFrom = question.CloseFrom > 0 ? question.CloseFrom : StudyTrace.CloseFrom;
        string words = StudyTrace.Words(StudyTrace.Mark(best.Share, rightFrom, closeFrom), best.Share, Measure.Show(tolerance));
        string fault = StudyTrace.Advice(best);
        SessionAnswerWith("your line on the bone", sure => _session?.AnswerTrace(best.Share, fault.Length > 0 ? words + " " + fault : words, SessionSeconds(), sure));
    }

    // ---- Paint it ---------------------------------------------------------------------------

    /// <summary>The brush is over this spot of the bone: paint there, or rub out (Shift rubs out too, as with the app's brush).</summary>
    private void SessionPaintAt(Vector3 point, Vector3 facing, bool shift) => SessionPaintAlong(new[] { (point, facing) }, shift);

    /// <summary>The brush passes over these spots of the bone: paint there, or rub out, and draw it once.</summary>
    private void SessionPaintAlong(IReadOnlyList<(Vector3 Point, Vector3 Normal)> spots, bool shift)
    {
        if (spots.Count == 0) return;
        if (MarkSurface is not { } surface)
        {
            EnsureSurface();
            return;
        }
        List<int> centres = spots.Select(s => surface.NearestPoint(s.Point.X, s.Point.Y, s.Point.Z)).Where(c => c >= 0).ToList();
        if (centres.Count == 0) return;
        if (!_sessionStroke)
        {
            _sessionPaintBefore.Add(new HashSet<int>(_sessionPaint));
            if (_sessionPaintBefore.Count > 40) _sessionPaintBefore.RemoveAt(0);
            _sessionStroke = true;
        }
        bool first = _sessionPaint.Count == 0;
        foreach (int centre in centres)
        {
            List<int> reach = surface.Reach(centre, _sessionBrush);
            if (shift || _sessionRubs) _sessionPaint.ExceptWith(reach);
            else _sessionPaint.UnionWith(reach);
        }
        if (first) _sessionPaintAt = spots[0];
        ShowSessionPaint(first);
    }

    /// <summary>Draw the paint as it stands: only the paint itself while the brush moves, everything when it is first there or gone.</summary>
    private void ShowSessionPaint(bool everything)
    {
        if (everything || _sessionPaint.Count == 0 || _annotationLayer.GetNodeOrNull("f_" + SessionPaintId) == null)
        {
            DrawAnnotations();
            return;
        }
        _annotationLayer.LivePaintId = SessionPaintId;
        _annotationLayer.LivePaint = _sessionPaint;
        _annotationLayer.UpdatePaint(SessionPaintAid(live: true), MarkSurface, false);
    }

    /// <summary>The person's paint as the view draws it. It carries no name on the bone (it would cover the feature's): the panel says what the colours mean.</summary>
    private Annotation SessionPaintAid(bool live) => new()
    {
        Id = SessionPaintId, Kind = AnnotationKind.Brush, Name = "", Colour = SessionYoursColour, Study = false, Figures = false,
        Start = SessionXyz(_sessionPaintAt.At), Normal = SessionXyz(_sessionPaintAt.Way),
        PaintedOf = MarkSurface?.PointCount ?? 0, Painted = live ? new List<int>() : Measure.ToRuns(_sessionPaint),
    };

    /// <summary>A stroke of the study brush, or of a line drawn in one drag, has ended.</summary>
    private void StudyStrokeEnded()
    {
        bool stroke = _sessionStroke;
        _sessionStroke = false;
        // Undo, Start again and Take a point back can be pressed now.
        if (stroke && (StudyPainting || StudyDrawing)) ShowSessionWords();
    }

    private void SessionPaintUndo()
    {
        if (!StudyPainting || _sessionPaintBefore.Count == 0) return;
        _sessionPaint = _sessionPaintBefore[^1];
        _sessionPaintBefore.RemoveAt(_sessionPaintBefore.Count - 1);
        _sessionStroke = false;
        ShowSessionWords();
        DrawAnnotations();
    }

    private void SessionPaintStartAgain()
    {
        if (!StudyPainting || _sessionPaint.Count == 0) return;
        _sessionPaintBefore.Add(_sessionPaint);
        _sessionPaint = new HashSet<int>();
        _sessionStroke = false;
        ShowSessionWords();
        DrawAnnotations();
    }

    private void SessionBrushBy(double factor)
    {
        if (!StudyPainting) return;
        _sessionBrush = System.Math.Clamp(_sessionBrush * factor, _subjectRadius * 0.005, _subjectRadius * 0.5);
        ShowSessionWords();
    }

    /// <summary>Done: the paint is compared with the right area away from the main thread (a large scan takes a moment), then marked by their overlap.</summary>
    private void SessionPaintDone()
    {
        if (!StudyPainting || _session?.Current is not { } question) return;
        if (_sessionPaint.Count == 0 || MarkSurface is not { } surface)
        {
            _sessionWords.Text = _surface == null ? "The scan’s surface is still being prepared: a moment." : "Paint it first. Or choose “I don’t know: show me”.";
            return;
        }
        HashSet<string> ids = question.FeatureIds.ToHashSet();
        List<Annotation> features = SessionFeatures().Where(a => ids.Contains(a.Id)).ToList();
        HashSet<int> theirs = new(_sessionPaint);
        _sessionOverlap = LongWork.StartInBackground(() => features.Select(f => StudyPaint.Overlap(surface, StudyPaint.PointsOf(f, surface), theirs)).DefaultIfEmpty(0).Max());
        ShowSessionWords();
        DrawAnnotations();
    }

    /// <summary>Each frame: the paint has been compared, and is answered with.</summary>
    private void PollSessionOverlap()
    {
        if (_sessionOverlap is not { IsCompleted: true } compared) return;
        _sessionOverlap = null;
        if (!compared.IsCompletedSuccessfully) GD.PrintErr("The paint could not be compared: " + (compared.Exception?.GetBaseException().Message ?? "it was stopped"));
        double overlap = compared.IsCompletedSuccessfully ? compared.Result : 0;
        if (_session is { Answered: false } && _session.Current is { Kind: QuestionKind.PaintFeature })
            SessionAnswerWith("your paint on the bone", sure => _session?.AnswerPaint(overlap, "", SessionSeconds(), sure));
    }

    // ---- Label the bone ---------------------------------------------------------------------

    /// <summary>Where a pin stands: on its feature (the middle of a line; where an area or paint was begun), with the way the bone faces there.</summary>
    private (Vector3 At, Vector3 Way)? SessionPinPlace(LabelPin pin)
    {
        if (SessionFeatures().FirstOrDefault(a => pin.FeatureIds.Contains(a.Id)) is not { } feature) return null;
        Vector3 at = feature.Kind == AnnotationKind.Line && feature.Path.Count >= 2 ? V(feature.Path[feature.Path.Count / 2]) : SessionVector(feature.Start);
        Vector3 way = feature.Normal is { Length: 3 } ? SessionVector(feature.Normal) : Vector3.Up;
        if (feature.Kind == AnnotationKind.Line && MarkSurface is { } surface && surface.NearestPoint(at.X, at.Y, at.Z) is >= 0 and int near) way = V(surface.NormalOf(near));
        return (at, way.LengthSquared() > 1e-12f ? way.Normalized() : Vector3.Up);
    }

    private void SessionPickPin(int number)
    {
        if (!StudyOnBoneOpen(QuestionKind.LabelBone) || _session?.Current is not { } question || question.Pins.All(p => p.Number != number)) return;
        _sessionPin = number;
        FaceSessionPin(question);
        ShowSessionWords();
        DrawAnnotations();
    }

    /// <summary>The pin picked is turned to, where the view would not show it (pins are numbered all round the bone).</summary>
    private void FaceSessionPin(Question question)
    {
        if (_subject == null || question.Mode == AnswerMode.Place || question.Pins.FirstOrDefault(p => p.Number == _sessionPin) is not { } pin || SessionPinPlace(pin) is not { } place) return;
        Vector3 outward = _subject.GlobalTransform.Basis * place.Way;
        if (outward.LengthSquared() > 1e-12f && outward.Normalized().Dot(new Basis(_rig.OrientationGoal).Z) < 0.35f) FaceFeature(place.At, place.Way);
    }

    /// <summary>The next pin with nothing given yet, after the one picked; the one picked stays when every pin has something.</summary>
    private void SessionNextPin(Question question, System.Func<int, bool> done)
    {
        List<int> numbers = question.Pins.Select(p => p.Number).ToList();
        int at = numbers.IndexOf(_sessionPin);
        for (int step = 1; step <= numbers.Count; step++)
        {
            int number = numbers[(at + step + numbers.Count) % numbers.Count];
            if (!done(number)) { _sessionPin = number; return; }
        }
    }

    /// <summary>A name of the bank for the pin picked: given to it (taken from the pin that had it); pressed again, taken off.</summary>
    private void SessionBankName(string name)
    {
        if (!StudyOnBoneOpen(QuestionKind.LabelBone) || _session?.Current is not { } question) return;
        if (_sessionPin == 0)
        {
            _sessionWords.Text = "Pick a pin first: click it on the bone, or press its number.";
            return;
        }
        if (_sessionPinNames.GetValueOrDefault(_sessionPin) == name) _sessionPinNames.Remove(_sessionPin);
        else
        {
            foreach (int other in _sessionPinNames.Where(p => p.Value == name).Select(p => p.Key).ToList()) _sessionPinNames.Remove(other);
            _sessionPinNames[_sessionPin] = name;
            SessionNextPin(question, _sessionPinNames.ContainsKey);
            FaceSessionPin(question);
        }
        ShowSessionWords();
        DrawAnnotations();
    }

    /// <summary>A name typed for the pin picked: kept until Done (nothing is marked before); an empty one takes the pin's name off.</summary>
    private void SessionPinTyped(string typed)
    {
        if (!StudyOnBoneOpen(QuestionKind.LabelBone) || _session?.Current is not { } question || _sessionPin == 0) return;
        if (typed.Trim().Length == 0) _sessionPinNames.Remove(_sessionPin);
        else
        {
            _sessionPinNames[_sessionPin] = typed.Trim();
            SessionNextPin(question, _sessionPinNames.ContainsKey);
            FaceSessionPin(question);
        }
        ShowSessionWords();
        DrawAnnotations();
    }

    /// <summary>Names to place: the name picked is put where the bone was clicked (again, it is moved there).</summary>
    private void SessionPlaceName(Vector3 point, Vector3 facing)
    {
        if (_session?.Current is not { } question) return;
        if (_sessionPin == 0)
        {
            _sessionWords.Text = "Pick a name first, then click its place on the bone.";
            return;
        }
        _sessionPinSpots[_sessionPin] = (point, facing);
        SessionNextPin(question, _sessionPinSpots.ContainsKey);
        ShowSessionWords();
        DrawAnnotations();
    }

    /// <summary>Done: each pin is judged (from the bank, typed, or by where its name was put); a pin left without counts as missed.</summary>
    private void SessionLabelDone()
    {
        if (!StudyOnBoneOpen(QuestionKind.LabelBone) || _session?.Current is not { } question || _pack is not { } pack) return;
        bool place = question.Mode == AnswerMode.Place;
        if (place ? _sessionPinSpots.Count == 0 : _sessionPinNames.Count == 0)
        {
            _sessionWords.Text = (place ? "Put a name in its place first." : "Name a pin first.") + " Or choose “I don’t know: show me”.";
            return;
        }
        List<PinAnswer> pins = new();
        List<NameEntry> names = question.Mode == AnswerMode.Typed && SessionBone(question) is { } bone ? StudyNames.FeaturesOf(pack, bone, _sessionScans, question.Names) : new List<NameEntry>();
        List<Annotation> marks = SessionFeatures().ToList();
        foreach (LabelPin pin in question.Pins)
        {
            if (place)
            {
                if (!_sessionPinSpots.TryGetValue(pin.Number, out (Vector3 At, Vector3 Way) spot)) continue;
                double[] at = SessionXyz(spot.At);
                List<Annotation> features = marks.Where(a => pin.FeatureIds.Contains(a.Id)).ToList();
                double distance = features.Count == 0 ? double.MaxValue : features.Min(f => StudyHit.Distance(f, at, MarkSurface));
                pins.Add(StudyLabel.Placed(pin, distance, _subjectRadius, question.Tolerance));
            }
            else if (_sessionPinNames.TryGetValue(pin.Number, out string? given))
                pins.Add(question.Mode == AnswerMode.Typed ? StudyLabel.Typed(pin, given, names, _sessionOptions.Spelling) : StudyLabel.FromBank(pin, given));
        }
        SessionAnswerWith(place ? "the places you gave the names" : "the names you gave the pins", sure => _session?.AnswerLabels(pins, SessionSeconds(), sure));
    }

    // ---- Clicks, the brush and keys ---------------------------------------------------------

    /// <summary>A click on the bone during a question answered on it: a point of the line; a pin picked; a name put in its place.</summary>
    private void StudyOnBoneTap(Question question, Vector2 screenPosition)
    {
        if (!StudyOnBoneOpen(question.Kind)) return;
        switch (question.Kind)
        {
            case QuestionKind.TraceFeature:
                if (TryPickSurface(screenPosition, out Vector3 point, out Vector3 facing)) SessionLineClick(point, facing);
                break;
            case QuestionKind.LabelBone when question.Mode == AnswerMode.Place:
                if (TryPickSurface(screenPosition, out Vector3 spot, out Vector3 way)) SessionPlaceName(spot, way);
                break;
            case QuestionKind.LabelBone:
                string id = _annotationLayer.FeatureNear(screenPosition, Eye, 26f);
                if (id.StartsWith(SessionPinId) && int.TryParse(id[SessionPinId.Length..], out int number)) SessionPickPin(number);
                break;
        }
    }

    /// <summary>The brush moved over the view while a session is on: the study brush paints, a line in one drag is drawn; nothing else is painted meanwhile.</summary>
    private bool StudyBrush(Vector2 screenPosition, bool shift)
    {
        if (_session == null) return false;
        if (StudyPainting) SessionPaintAlong(BrushSpots(screenPosition, _sessionBrush), shift);
        // A line drawn in one drag keeps to the bone between two places the pointer is told of, as a brush's stroke does.
        else if (StudyDrawing)
            foreach ((Vector3 point, Vector3 facing) in BrushSpots(screenPosition, _subjectRadius * 0.04f)) SessionLineDrag(point, facing);
        return true;
    }

    /// <summary>The keys of a question answered on the bone: Enter is Done; Backspace takes a point of the line back; a number picks a pin.</summary>
    private bool StudyOnBoneKey(InputEventKey key, Question question)
    {
        if (!StudyOnBoneOpen(question.Kind)) return false;
        if (key.Keycode is Key.Enter or Key.KpEnter)
        {
            SessionOnBoneDone();
            return true;
        }
        if (question.Kind == QuestionKind.TraceFeature && key.Keycode == Key.Backspace)
        {
            SessionLineBack();
            return true;
        }
        if (question.Kind == QuestionKind.LabelBone && question.Mode != AnswerMode.Place && key.Keycode is >= Key.Key1 and <= Key.Key9 && (int)(key.Keycode - Key.Key1) < question.Pins.Count)
        {
            SessionPickPin((int)(key.Keycode - Key.Key1) + 1);
            return true;
        }
        return false;
    }

    private void SessionOnBoneDone()
    {
        switch (_session?.Current?.Kind)
        {
            case QuestionKind.OrientBone: SessionOrientDone(); break;
            case QuestionKind.TraceFeature: SessionTraceDone(); break;
            case QuestionKind.PaintFeature: SessionPaintDone(); break;
            case QuestionKind.LabelBone: SessionLabelDone(); break;
        }
    }

    // ---- What the view draws ----------------------------------------------------------------

    private static Annotation SessionRightCopy(Annotation feature) => new()
    {
        Id = feature.Id, Kind = feature.Kind, Name = feature.Name, Colour = SessionRightColour, Start = feature.Start, Stop = feature.Stop, Normal = feature.Normal, Path = feature.Path,
        Label = feature.Label, Painted = feature.Painted, PaintedOf = feature.PaintedOf, Radius = feature.Radius, Study = feature.Study, Shown = true, Figures = false,
    };

    private Annotation SessionLineAid(List<(Vector3 At, Vector3 Way)> line) => new()
    {
        Id = SessionLineId, Kind = line.Count >= 2 ? AnnotationKind.Line : AnnotationKind.Point, Name = "", Colour = SessionYoursColour, Study = false, Figures = false,
        Start = SessionXyz(line[0].At), Stop = line.Count >= 2 ? SessionXyz(line[^1].At) : System.Array.Empty<double>(), Normal = SessionXyz(line[0].Way),
        Path = line.Count >= 2 ? line.Select(p => SessionXyz(p.At)).ToList() : new List<double[]>(),
    };

    private static Annotation SessionPinAid(string id, string name, string colour, (Vector3 At, Vector3 Way) place) => new()
    {
        Id = id, Kind = AnnotationKind.Point, Name = name, Colour = colour, Study = false, Figures = false, Start = SessionXyz(place.At), Normal = SessionXyz(place.Way),
    };

    /// <summary>
    /// What the view draws during a question answered on the bone. Before it
    /// is answered: only what the person has drawn (their line, their paint,
    /// the numbered pins or the names placed). Once answered and marked: the
    /// right line (with the band that counted as near) or area in teal, and
    /// what they drew beside it; the pins with their names, the missed ones marked.
    /// </summary>
    private (IEnumerable<Annotation> Marks, bool Names) StudyMarksOnBone(IEnumerable<Annotation> all, Question question, bool revealed, StudyAnswer? answer)
    {
        List<Annotation> marks = new();
        HashSet<string> ids = new();
        _annotationLayer.Bands = null;
        bool names = revealed;
        List<Annotation> aids = answer != null && _sessionAids.TryGetValue(answer, out List<Annotation>? kept) ? kept : new List<Annotation>();
        switch (question.Kind)
        {
            case QuestionKind.TraceFeature:
            case QuestionKind.PaintFeature:
                if (revealed)
                {
                    ids = question.FeatureIds.ToHashSet();
                    marks.AddRange(all.Where(a => ids.Contains(a.Id)).Select(SessionRightCopy));
                    if (question.Kind == QuestionKind.TraceFeature)
                        _annotationLayer.Bands = ids.ToDictionary(id => id, _ => (float)(_subjectRadius * question.Tolerance));
                    marks.AddRange(aids);
                }
                else if (question.Kind == QuestionKind.TraceFeature && SessionLine() is { Count: > 0 } line) marks.Add(SessionLineAid(line));
                else if (question.Kind == QuestionKind.PaintFeature && _sessionPaint.Count > 0) marks.Add(SessionPaintAid(live: _sessionOverlap == null));
                break;
            case QuestionKind.LabelBone:
                names = true;
                if (revealed)
                {
                    // Names put in their places: the features themselves, named, with the spots that missed beside them.
                    if (question.Mode == AnswerMode.Place)
                    {
                        ids = question.FeatureIds.ToHashSet();
                        marks.AddRange(all.Where(a => ids.Contains(a.Id)).Select(SessionRightCopy));
                    }
                    marks.AddRange(aids);
                }
                else if (question.Mode == AnswerMode.Place)
                {
                    foreach (LabelPin pin in question.Pins)
                        if (_sessionPinSpots.TryGetValue(pin.Number, out (Vector3 At, Vector3 Way) spot))
                            marks.Add(SessionPinAid(SessionPlacedId + pin.Number, pin.Name, pin.Number == _sessionPin ? SessionYoursColour : SessionPlainColour, spot));
                }
                else
                {
                    foreach (LabelPin pin in question.Pins)
                        if (SessionPinPlace(pin) is { } place)
                            marks.Add(SessionPinAid(SessionPinId + pin.Number, _sessionPinNames.TryGetValue(pin.Number, out string? given) ? $"{pin.Number}  {given}" : pin.Number.ToString(),
                                pin.Number == _sessionPin ? SessionYoursColour : SessionPlainColour, place));
                }
                break;
        }
        _annotationLayer.ShowAnyway = ids.Count > 0 ? ids : null;
        return (marks, names);
    }

    /// <summary>An answer on the bone has been given: what the person drew is kept with it, to be shown beside the right answer now and by Show it at the end.</summary>
    private void KeepSessionAids(StudyAnswer answer)
    {
        Question question = answer.Question;
        List<Annotation> aids = new();
        switch (question.Kind)
        {
            case QuestionKind.TraceFeature when SessionLine() is { Count: > 0 } line:
                aids.Add(SessionLineAid(line));
                break;
            case QuestionKind.PaintFeature when _sessionPaint.Count > 0 && _surface != null:
                aids.Add(SessionPaintAid(live: false));
                break;
            case QuestionKind.LabelBone:
                foreach (LabelPin pin in question.Pins)
                {
                    PinAnswer? judged = answer.Pins.FirstOrDefault(p => p.Number == pin.Number);
                    // Asked to be shown, or out of time: the pins are simply named, none marked as missed.
                    bool right = judged is { Right: true } || answer.GaveUp || answer.TimedOut;
                    if (question.Mode == AnswerMode.Place)
                    {
                        // A name put off its feature: the spot, beside the feature itself.
                        if (!right && _sessionPinSpots.TryGetValue(pin.Number, out (Vector3 At, Vector3 Way) spot))
                            aids.Add(SessionPinAid(SessionPlacedId + pin.Number, "Your " + pin.Name, SessionMissColour, spot));
                    }
                    else if (SessionPinPlace(pin) is { } place)
                        aids.Add(SessionPinAid(SessionPinId + pin.Number, $"{pin.Number}  {pin.Name}", right ? SessionRightColour : SessionMissColour, place));
                }
                break;
        }
        _sessionAids[answer] = aids;
    }

    /// <summary>A question on the bone has been answered and is marked as the session goes: the view shows the right answer.</summary>
    private void SessionOnBoneAnswered(Question question)
    {
        if (question.Kind == QuestionKind.OrientBone) SessionOrientAnswered(question);
        // The right line or area: where the view would not show it (drawn elsewhere, or asked to be shown), the scan is turned until it does.
        else if (question.Kind is QuestionKind.TraceFeature or QuestionKind.PaintFeature) FaceSessionFeature(question);
    }

    // ---- The panel --------------------------------------------------------------------------

    /// <summary>What the panel says under the question, for each kind answered on the bone.</summary>
    private string SessionOnBoneWords(Question question)
    {
        if (_sessionOverlap != null && _session is { Answered: false }) return "Marking your paint…";
        switch (question.Kind)
        {
            case QuestionKind.OrientBone:
                return question.Orient?.Surface != null
                    ? "Turn it with the ball, a drag or the keys until that side faces you, then say you are done."
                    : "As it sits in a person standing and facing you. Turn it with the ball, a drag or the keys, then say you are done.";
            case QuestionKind.TraceFeature:
                return _sessionLineByDrag ? "Draw along it on the bone in one drag (a second drag carries on). The ball, the keys or the middle button turn the bone."
                    : "Draw along it on the bone, click by click, turning the bone as you go.";
            case QuestionKind.PaintFeature:
                return "Paint over all of it, and only it. Turn the bone as you need; rub out what you did not mean.";
            default:
                return StudyLabel.Asks(question, SessionBoneInWords(question));
        }
    }

    private string SessionOnBoneKeys(Question question) => question.Kind switch
    {
        QuestionKind.TraceFeature => "Backspace takes a point back · Enter done · Esc end",
        QuestionKind.LabelBone when question.Mode == AnswerMode.Typed => "Enter keeps the name · Esc end",
        QuestionKind.LabelBone when question.Mode == AnswerMode.Place => "Click on the bone · Enter done · Esc end",
        QuestionKind.LabelBone => $"1–{System.Math.Min(9, question.Pins.Count)} pick a pin · Enter done · Esc end",
        _ => "Enter done · Esc end",
    };

    /// <summary>What the bar above the view says while the question is open.</summary>
    private string SessionOnBoneTitle(Question question) => question.Kind switch
    {
        QuestionKind.TraceFeature => "Trace it: draw along the bone",
        QuestionKind.PaintFeature => "Paint it: " + char.ToLowerInvariant(SessionHiddenWords(question)[0]) + SessionHiddenWords(question)[1..],
        _ when OnGenericModel(question) => $"A generic model, not bone: {(SessionBone(question) is { Side: Side.Midline } ? "how it sits" : "its side")} is hidden until you answer",
        _ => "The scan’s source and side are hidden until you answer",
    };

    /// <summary>Whether a question is asked on a generic model: it is studied as a scan is, and always said to be generic (D-315).</summary>
    private bool OnGenericModel(Question? question) =>
        question is { SpecimenId.Length: > 0 } && _pack?.Specimens.FirstOrDefault(s => s.Id == question.SpecimenId) is { Generic: true };

    /// <summary>What is kept back while a question is open, in the title's place; a generic model is said to be one all the same.</summary>
    private string SessionHiddenWords(Question? question) => OnGenericModel(question)
        ? $"A generic model, not bone: its {(question!.Kind == QuestionKind.SideOfBone ? "side" : "name")} and details are hidden until you answer"
        : "The scan’s name, source and details are hidden until you answer";

    /// <summary>
    /// A bone put in position and answered, its side asked next in the same
    /// panel: the bar above the view names the bone and its source, and its
    /// side (and the details that tell it) stay hidden. Empty otherwise.
    /// </summary>
    private string SessionSideHiddenTitle()
    {
        if (SessionThen() is not { Kind: QuestionKind.SideOfBone } next || _pack is not { } pack || SessionBone(next) is not { } bone) return "";
        // The source's name alone: a generic model's record, and a file of the person's own, are named for the bone with its side.
        string source = _specimenOnShow is not { } shown ? "" : shown.Generic ? "generic model, not bone, " + SourceOf(shown) : pack.IsOwn(shown) ? "your own scan" : shown.Provenance.Source.Split(',')[0].Trim();
        return StudyNames.Shown(pack, bone, NameForms.English) + (source.Length > 0 ? " · " + source : "") + ": its side stays hidden until you answer";
    }

    private Button SessionSmall(string name, string text, string tip, System.Action pressed, bool disabled = false)
    {
        Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, Disabled = disabled, TooltipText = Bones.Ui.Tips.Text(tip) };
        Look.FontSize(button, 14);
        button.Pressed += pressed;
        return button;
    }

    private Button SessionDoneButton(string tip)
    {
        Button done = new()
        {
            Name = "Done", Text = "Done", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(40)), TooltipText = Bones.Ui.Tips.Text(tip + " (Enter)"),
        };
        Look.FontSize(done, 15);
        Look.MakeStrong(done);
        done.Pressed += SessionOnBoneDone;
        return done;
    }

    /// <summary>The controls of a question answered on the bone, while it is open.</summary>
    private void FillSessionOnBone(Question question)
    {
        if (_sessionOverlap != null) return;
        switch (question.Kind)
        {
            case QuestionKind.OrientBone:
            {
                _sessionAnswers.AddChild(SessionDoneButton("Say the bone is in position as it is turned now: it is marked by the angle from its place"));
                if (question.Orient is { } task)
                {
                    string near = _sessionOptions.Choice(StudyKinds.Orient).Near.ToString();
                    _sessionAnswers.AddChild(PlanQuiet("NearEnough", $"Near enough: {near}. Right within {task.RightWithin:0}° of {(task.Surface != null ? "facing you" : "its place")}, close within {task.CloseWithin:0}°.", 12));
                }
                break;
            }
            case QuestionKind.TraceFeature:
            {
                ChoiceRow how = new() { Fill = true };
                how.Name = "How";
                how.Make(new[]
                {
                    ("Click by click", "Each click on the bone adds a point to your line; a drag turns the bone as always"),
                    ("In one drag", "A drag on the bone draws your line, as the brush paints; the ball, the keys, the middle button or two fingers turn the bone"),
                }, _sessionLineByDrag ? 1 : 0);
                how.Chosen += index =>
                {
                    _sessionLineByDrag = index == 1;
                    _sessionStroke = false;
                    ShowSessionWords();
                    DrawAnnotations();
                };
                _sessionAnswers.AddChild(PlanLine("draw", how));
                HBoxContainer row = new() { Name = "LineRow" };
                row.AddThemeConstantOverride("separation", 8);
                row.AddChild(SessionSmall("PointBack", "Take a point back", "Take the last point of your line back (Backspace); of a line drawn in one drag, the last drag", SessionLineBack, _sessionLinePieces.Count == 0));
                int points = SessionLine().Count;
                Label count = PlanQuiet("Points", points == 0 ? "no points yet" : points == 1 ? "1 point" : $"{points} points", 12);
                count.VerticalAlignment = VerticalAlignment.Center;
                row.AddChild(count);
                _sessionAnswers.AddChild(row);
                _sessionAnswers.AddChild(SessionDoneButton("End your line: it is marked by how much of the right line lies near it"));
                _sessionAnswers.AddChild(PlanQuiet("NearEnough", $"Near enough: {Measure.Show(_subjectRadius * question.Tolerance)} on this bone.", 12));
                break;
            }
            case QuestionKind.PaintFeature:
            {
                HBoxContainer brush = new() { Name = "BrushRow" };
                brush.AddThemeConstantOverride("separation", 8);
                Label name = new() { Name = "Name", Text = "Brush", VerticalAlignment = VerticalAlignment.Center };
                Look.FontSize(name, 13);
                name.AddThemeColorOverride("font_color", Look.Quiet);
                brush.AddChild(name);
                brush.AddChild(SessionSmall("Smaller", "−", "A smaller brush", () => SessionBrushBy(0.8)));
                Label size = new() { Name = "Size", Text = Measure.Show(_sessionBrush), VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Stop,
                    TooltipText = Bones.Ui.Tips.Text("How far the brush reaches from the pointer, along the bone’s surface") };
                Look.FontSize(size, 13);
                size.AddThemeColorOverride("font_color", Color.FromString(SessionYoursColour, Look.Warning));
                brush.AddChild(size);
                brush.AddChild(SessionSmall("Larger", "+", "A larger brush", () => SessionBrushBy(1.25)));
                brush.AddChild(new Control { Name = "Gap", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
                ChoiceRow mode = new();
                mode.Name = "Mode";
                mode.Make(new[]
                {
                    ("Paint", "A drag on the bone paints. The ball, the keys, the middle button or two fingers turn the bone"),
                    ("Rub out", "A drag on the bone takes your paint off (holding Shift does the same while painting)"),
                }, _sessionRubs ? 1 : 0);
                mode.Chosen += index => _sessionRubs = index == 1;
                brush.AddChild(mode);
                _sessionAnswers.AddChild(brush);
                HBoxContainer row = new() { Name = "PaintRow" };
                row.AddThemeConstantOverride("separation", 8);
                row.AddChild(SessionSmall("Undo", "Undo", "Take the last stroke of the brush back", SessionPaintUndo, _sessionPaintBefore.Count == 0));
                row.AddChild(SessionSmall("StartAgain", "Start again", "Take all of your paint off and begin again (Undo brings it back)", SessionPaintStartAgain, _sessionPaint.Count == 0));
                _sessionAnswers.AddChild(row);
                _sessionAnswers.AddChild(SessionDoneButton("Say your paint is done: it is marked by its overlap with the right area"));
                (double rightFrom, double closeFrom) = (question.RightFrom > 0 ? question.RightFrom : StudyPaint.From(Nearness.Normal).Right, question.CloseFrom > 0 ? question.CloseFrom : StudyPaint.From(Nearness.Normal).Close);
                _sessionAnswers.AddChild(PlanQuiet("NearEnough", "Marked by overlap: the part both cover, out of all that either covers. " + StudyPaint.Rule(rightFrom, closeFrom), 12));
                break;
            }
            case QuestionKind.LabelBone:
                FillSessionLabel(question);
                break;
        }
    }

    /// <summary>Label the bone: the pin picked and the bank of names; or a box to type the pin's name in; or the names to put in their places.</summary>
    private void FillSessionLabel(Question question)
    {
        bool place = question.Mode == AnswerMode.Place, typed = question.Mode == AnswerMode.Typed;
        LabelPin? picked = question.Pins.FirstOrDefault(p => p.Number == _sessionPin);
        Label now = new()
        {
            Name = "PinNow", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = place ? (picked != null ? $"Click the place of: {picked.Name}" : "Pick a name, then click its place on the bone.")
                : picked != null ? $"Pin {picked.Number} is…" : "Pick a pin: click it on the bone" + (typed ? "." : ", or press its number."),
        };
        Look.FontSize(now, 14);
        Look.MakeStrong(now);
        _sessionAnswers.AddChild(now);

        VBoxContainer list = new() { Name = "Bank" };
        list.AddThemeConstantOverride("separation", 5);
        Button Row(string name, string text, string chip, bool lit, string tip, System.Action pressed)
        {
            Button row = new()
            {
                Name = name, Text = text, Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, ClipText = true, CustomMinimumSize = new Vector2(0f, Look.Px(32)),
                TooltipText = Bones.Ui.Tips.Text(tip),
            };
            Look.FontSize(row, 14);
            if (lit)
            {
                StyleBoxFlat chosen = Look.Box(Look.Chosen, 5, -1, Look.Accent);
                chosen.ContentMarginLeft = 9; chosen.ContentMarginRight = 9; chosen.ContentMarginTop = 3; chosen.ContentMarginBottom = 3;
                row.AddThemeStyleboxOverride("normal", chosen);
                row.AddThemeStyleboxOverride("hover", chosen);
            }
            if (chip.Length > 0)
            {
                Label number = new() { Name = "Pin", Text = chip, MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                Look.FontSize(number, 13);
                Look.MakeStrong(number);
                number.AddThemeColorOverride("font_color", Look.Accent);
                number.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                number.OffsetRight = -10f;
                row.AddChild(number);
            }
            row.Pressed += pressed;
            return row;
        }
        if (place)
        {
            // The pins' names, in the alphabet's order: pick one, then click its place.
            foreach (LabelPin pin in question.Pins.OrderBy(p => p.Name, System.StringComparer.OrdinalIgnoreCase))
            {
                int number = pin.Number;
                bool put = _sessionPinSpots.ContainsKey(number);
                list.AddChild(Row("Name" + number, pin.Name, put ? "placed" : "", number == _sessionPin,
                    put ? $"\"{pin.Name}\" has been put on the bone: pick it and click again to move it" : $"Pick \"{pin.Name}\", then click its place on the bone", () => SessionPickPin(number)));
            }
        }
        else if (typed)
        {
            LineEdit box = new()
            {
                Name = "Box", PlaceholderText = picked != null ? $"Type the name of pin {picked.Number}" : "Pick a pin first", ClearButtonEnabled = true, Editable = picked != null,
                Text = picked != null ? _sessionPinNames.GetValueOrDefault(picked.Number, "") : "",
                TooltipText = Bones.Ui.Tips.Text("Type the name of the pin picked and press Enter: it is kept, and the next pin is picked. Nothing is marked until Done; spelling is judged as the session was planned"),
            };
            Look.FontSize(box, 15);
            box.TextSubmitted += SessionPinTyped;
            _sessionAnswers.AddChild(box);
            _sessionBox = box;
            foreach (LabelPin pin in question.Pins)
            {
                int number = pin.Number;
                string given = _sessionPinNames.GetValueOrDefault(number, "");
                list.AddChild(Row("Pin" + number, given.Length > 0 ? $"{number}   {given}" : $"{number}   —", "", number == _sessionPin,
                    given.Length > 0 ? $"Pin {number}: you typed \"{given}\". Pick it to change that" : $"Pick pin {number} to type its name", () => SessionPickPin(number)));
            }
            if (picked != null && IsInsideTree() && DisplayServer.GetName() != "headless") box.CallDeferred(Control.MethodName.GrabFocus);
        }
        else
        {
            foreach ((string name, int i) in question.Bank.Select((n, i) => (n, i)))
            {
                string entry = name;
                int on = _sessionPinNames.FirstOrDefault(p => p.Value == entry).Key;
                list.AddChild(Row("Bank" + i, entry, on > 0 ? on.ToString() : "", on > 0 && on == _sessionPin,
                    on > 0 ? $"\"{entry}\" is on pin {on}: give it to the pin picked instead, or press it again on its own pin to take it off" : $"Give the pin picked the name \"{entry}\"", () => SessionBankName(entry)));
            }
        }
        _sessionAnswers.AddChild(list);

        HBoxContainer foot = new() { Name = "LabelFoot" };
        foot.AddThemeConstantOverride("separation", 10);
        int done = place ? _sessionPinSpots.Count : _sessionPinNames.Count;
        Label count = PlanQuiet("Named", $"{done} of {question.Pins.Count} {(place ? "placed" : "named")}", 12);
        count.VerticalAlignment = VerticalAlignment.Center;
        foot.AddChild(count);
        Button finish = SessionDoneButton("Say the bone is labelled: each pin is marked, and one left without a name counts as missed");
        finish.CustomMinimumSize = new Vector2(Look.Px(96), Look.Px(38));
        foot.AddChild(finish);
        _sessionAnswers.AddChild(foot);
    }

    /// <summary>The mark of an answer on the bone, in words: the first line, and what is said under it.</summary>
    private (string Verdict, string Advice) SessionOnBoneVerdictOf(Question question, StudyAnswer answer)
    {
        bool shown = answer.GaveUp || answer.TimedOut;
        string lead = answer.TimedOut ? "The time ran out: " : "";
        switch (question.Kind)
        {
            case QuestionKind.OrientBone:
            {
                OrientTask task = question.Orient ?? new OrientTask();
                string turned = "The bone has turned to its place, and the direction marks are on.";
                if (shown) return (lead.Length > 0 ? lead + "here it is in its place." : "Here it is in its place.", "The direction marks are on.");
                string rule = answer.Mark == AnswerMark.Right ? "" : answer.Mark == AnswerMark.Close ? $"Right is within {task.RightWithin:0}°. " : StudyOrient.Rule(task) + " ";
                return (StudyOrient.Words(answer.Mark, answer.Degrees, task), rule + turned);
            }
            case QuestionKind.TraceFeature:
            {
                if (shown) return (lead.Length > 0 ? lead + "it is drawn on the bone now." : "It is drawn on the bone now.", "");
                double rightFrom = question.RightFrom > 0 ? question.RightFrom : StudyTrace.RightFrom, closeFrom = question.CloseFrom > 0 ? question.CloseFrom : StudyTrace.CloseFrom;
                string words = StudyTrace.Words(answer.Mark, answer.Share, Measure.Show(_subjectRadius * question.Tolerance));
                string fault = answer.Advice.StartsWith(words) ? answer.Advice[words.Length..].Trim() : "";
                return (words, $"Right from {StudyTrace.Percent(rightFrom)}, close from {StudyTrace.Percent(closeFrom)}." + (fault.Length > 0 ? " " + fault : ""));
            }
            case QuestionKind.PaintFeature:
            {
                if (shown) return (lead.Length > 0 ? lead + "it is shown on the bone now." : "It is shown on the bone now.", "");
                (double right, double close) = (question.RightFrom > 0 ? question.RightFrom : StudyPaint.From(Nearness.Normal).Right, question.CloseFrom > 0 ? question.CloseFrom : StudyPaint.From(Nearness.Normal).Close);
                return (StudyPaint.Words(answer.Mark, answer.Share), StudyPaint.Rule(right, close) + " The right area is under your paint, in teal.");
            }
            default:
                if (shown) return (lead.Length > 0 ? lead + "the pins are named on the bone now." : "The pins are named on the bone now.", "");
                return (StudyLabel.Words(answer.Pins), question.Mode == AnswerMode.Place ? "Each name is on its feature now; a spot that missed is marked beside it." : "Each pin has its name on the bone now. A pin missed comes back by itself.");
        }
    }

    /// <summary>
    /// Once a question on the bone is answered (or waits to be told how
    /// sure): its controls go; marked, the panel shows what the colours on
    /// the bone mean, each pin's result, and the question that follows on
    /// the same bone (its side, once it is in position).
    /// </summary>
    private void ShowSessionOnBoneAnswered(StudySession session, Question question, bool answered)
    {
        foreach (Node old in _sessionAnswers.GetChildren())
        {
            _sessionAnswers.RemoveChild(old);
            old.QueueFree();
        }
        _sessionBox = null;
        _sessionAnswers.SizeFlagsVertical = Control.SizeFlags.Fill;
        // The brush is put down: a drag turns the bone again.
        if (_input != null) _input.PaintMode = _modelPanel.IsPainting || StudyPainting || StudyDrawing;
        ClearSessionAfter();
        if (!answered || !session.MarksAsItGoes || session.LastAnswer is not { } last) return;
        Control Legend(string name, string words, Color colour, bool band = false)
        {
            HBoxContainer line = new() { Name = name };
            line.AddThemeConstantOverride("separation", 8);
            ColorRect swatch = new()
            {
                Name = "Swatch", Color = band ? new Color(colour, 0.25f) : colour, CustomMinimumSize = new Vector2(Look.Px(22), band ? Look.Px(9) : 3f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            line.AddChild(swatch);
            Label label = PlanQuiet("Words", words, 12);
            if (!band) label.AddThemeColorOverride("font_color", Look.Text);
            line.AddChild(label);
            return line;
        }
        Color rightColour = Color.FromString(SessionRightColour, Look.Accent), yours = Color.FromString(SessionYoursColour, Look.Warning);
        bool drew = _sessionAids.TryGetValue(last, out List<Annotation>? aids) && aids.Count > 0;
        switch (question.Kind)
        {
            case QuestionKind.TraceFeature:
                _sessionAfter.AddChild(Legend("LegendRight", SessionAnswerWords(question), rightColour));
                if (drew) _sessionAfter.AddChild(Legend("LegendYours", "your line", yours));
                _sessionAfter.AddChild(Legend("LegendNear", $"near enough: {Measure.Show(_subjectRadius * question.Tolerance)} on this bone", rightColour, band: true));
                break;
            case QuestionKind.PaintFeature:
                _sessionAfter.AddChild(Legend("LegendRight", SessionAnswerWords(question), rightColour));
                if (drew) _sessionAfter.AddChild(Legend("LegendYours", "your paint", yours));
                break;
            case QuestionKind.LabelBone:
            {
                VBoxContainer lines = new() { Name = "Pins" };
                lines.AddThemeConstantOverride("separation", 2);
                foreach (LabelPin pin in question.Pins)
                {
                    PinAnswer? judged = last.Pins.FirstOrDefault(p => p.Number == pin.Number);
                    bool right = judged is { Right: true }, close = judged is { Right: false, Mark: AnswerMark.Close };
                    string what = right ? (judged!.Advice.Length > 0 ? "  · " + judged.Advice : "")
                        : last.GaveUp || last.TimedOut ? ""
                        : question.Mode == AnswerMode.Place ? (judged == null || double.IsNaN(judged.Off) ? "  · not placed" : close ? "  · your spot was near it, not on it" : "  · your spot was off it")
                        : judged == null || judged.Given.Length == 0 ? "  · left without a name"
                        : $"  · you {(question.Mode == AnswerMode.Typed ? "typed" : "chose")} “{judged.Given}”" + (judged.Advice.Length > 0 ? ": " + judged.Advice : "");
                    Label line = PlanQuiet("Pin" + pin.Number, $"{(right ? "✓" : "✗")}  {(question.Mode == AnswerMode.Place ? "" : pin.Number + "  ")}{pin.Name}{what}", 13);
                    line.AddThemeColorOverride("font_color", right ? Look.Accent : close ? Look.Warning : Look.Text);
                    lines.AddChild(line);
                }
                _sessionAfter.AddChild(lines);
                break;
            }
        }
    }

    /// <summary>
    /// Its side, straight after, in the same panel (S3-orient-after): one more
    /// answer on the same scan, counted as a question of its own. Shown under
    /// the mark of a bone put in position, and of a mystery bone.
    /// </summary>
    private void AddSessionThen()
    {
        // Its side, straight after, in the same panel: one more answer on the same scan, counted as a question of its own.
        if (SessionThen() is { } next)
        {
            Label then = PlanHeading("THEN, ON THE SAME BONE");
            then.Name = "Then";
            _sessionAfter.AddChild(then);
            Label asks = new() { Name = "ThenPrompt", Text = next.Kind == QuestionKind.SideOfBone ? "Which side is it from?" : next.Prompt, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            Look.FontSize(asks, 16);
            Look.MakeStrong(asks);
            _sessionAfter.AddChild(asks);
            for (int i = 0; i < next.Choices.Count; i++)
            {
                int choice = i;
                Button button = new()
                {
                    Name = "Then" + (i + 1), Text = $"{i + 1}   {next.Choices[i]}", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, ClipText = true,
                    CustomMinimumSize = new Vector2(0f, Look.Px(38)), TooltipText = Bones.Ui.Tips.Text($"Answer \"{next.Choices[i]}\" (the key {i + 1}): it counts as the next question"),
                };
                Look.FontSize(button, 15);
                button.Pressed += () => SessionThenChoice(choice);
                _sessionAfter.AddChild(button);
            }
            if (next.Kind == QuestionKind.SideOfBone && _session?.Current?.Kind == QuestionKind.OrientBone) _sessionAfter.AddChild(PlanQuiet("ThenWords", "A bone in position is how its side is told.", 12));
        }
    }

    private void ClearSessionAfter()
    {
        foreach (Node old in _sessionAfter.GetChildren())
        {
            _sessionAfter.RemoveChild(old);
            old.QueueFree();
        }
    }

    // ---- The end of a session ---------------------------------------------------------------

    /// <summary>What the end's line says the person did, for an answer on the bone; empty for any other.</summary>
    private static string SessionOnBoneYouWords(StudyAnswer answer)
    {
        Question question = answer.Question;
        switch (question.Kind)
        {
            case QuestionKind.OrientBone when !double.IsNaN(answer.Degrees):
                return $"you were {System.Math.Round(answer.Degrees):0}° from {(question.Orient?.Surface != null ? "facing it" : "its place")}";
            case QuestionKind.TraceFeature when !double.IsNaN(answer.Share):
                return $"{StudyTrace.Percent(answer.Share)} of it lay near your line";
            case QuestionKind.PaintFeature when !double.IsNaN(answer.Share):
                return $"your paint and it overlapped by {StudyTrace.Percent(answer.Share)}";
            case QuestionKind.LabelBone when answer.Pins.Count > 0:
            {
                List<string> missed = question.Pins.Where(pin => answer.Pins.FirstOrDefault(p => p.Number == pin.Number) is not { Right: true })
                    .Select(pin => question.Mode == AnswerMode.Place ? pin.Name : $"{pin.Number} {pin.Name}").ToList();
                int right = question.Pins.Count - missed.Count;
                return $"{right} of {question.Pins.Count} {(question.Mode == AnswerMode.Place ? "names in place" : "pins right")}" + (missed.Count > 0 ? "; missed: " + string.Join(", ", missed) : "");
            }
            default:
                return "";
        }
    }

    /// <summary>Show it, for an answer on the bone: a bone put in position is shown in its place, with the direction marks on.</summary>
    private void ShowSessionEndOnBone(StudyAnswer answer)
    {
        Question question = answer.Question;
        if (question is { Kind: QuestionKind.OrientBone, Orient: { } task } && SessionOrientation() is { } orientation)
        {
            (double[] from, double[] up) = StudyOrient.Target(task, orientation);
            _rig.LookFrom(V(from), V(up));
            ShowSessionDirections(question, sideAsked: false);
        }
        else if (question.FeatureIds.Count > 0) FaceSessionFeature(question);
    }
}
