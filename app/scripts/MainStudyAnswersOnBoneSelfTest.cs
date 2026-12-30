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
/// The self-test of the study mode's Stage 6, second part: put it in
/// position, trace it, paint it and label the bone, each asked in a session
/// of its own. The collection's scans are marked only in the app, and none
/// has its views set up: the marks and the way the scan sits are made up
/// here, on the scan's real surface, and given to the session without
/// touching any file.
/// </summary>
public partial class Main
{
    /// <param name="scan">The scan to ask about; "" for the first one of a paired bone.</param>
    private async Task SessionAnswersOnBoneSelfTest(System.Action<string, bool> Check, string scan = "")
    {
        ContentPack pack = _pack!;
        if (StudySessionOn) EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);

        // ---- A scan of a paired bone where there is one, shown so that its surface can be read.
        List<Specimen> known = pack.Specimens.Where(s => pack.BoneById(s.Bone) is { Kind: BoneKind.Bone } && !_marks.Ignored.Contains(s.Id)).ToList();
        Specimen? target = scan.Length > 0 ? known.FirstOrDefault(s => s.Id == scan) : known.FirstOrDefault(s => pack.BoneById(s.Bone)!.Side != Side.Midline) ?? known.FirstOrDefault();
        if (target == null)
        {
            Check("answers on the bone: the collection has a scan of a bone to ask about", false);
            return;
        }
        Bone bone = pack.BoneById(target.Bone)!;
        bool paired = bone.Side != Side.Midline;
        ShowSpecimen(target.Id);
        for (int i = 0; i < 3600 && (ScanIsLoading || _specimenOnShow?.Id != target.Id || _subject == null); i++) await Frames(1);
        await Frames(3);
        EnsureSurface();
        for (int i = 0; i < 60 * 120 && _surface == null; i++) await Frames(1);
        // The surface marks are laid on: that is what the answers are painted and drawn on.
        if (MarkSurface is not { } surface || _specimenOnShow?.Id != target.Id)
        {
            Check("answers on the bone: the scan's surface is ready", false);
            return;
        }

        // ---- Made-up marks on it: a line, an area and a point; and a way it sits that is not how its file lies.
        int a = surface.PointCount / 3;
        double[] at = surface.PositionOf(a);
        int b = surface.Reach(a, _subjectRadius * 0.35).OrderByDescending(p => Measure.Distance(at, surface.PositionOf(p))).First();
        List<int> path = surface.ShortestPath(a, b);
        int c = 2 * surface.PointCount / 3, d = surface.PointCount / 7;
        Annotation crest = new()
        {
            Id = "selftest-crest", Kind = AnnotationKind.Line, Name = "Selftest crest", Start = at, Stop = surface.PositionOf(b), Normal = surface.NormalOf(a),
            Path = path.Select(surface.PositionOf).ToList(),
        };
        Annotation fossa = new() { Id = "selftest-fossa", Kind = AnnotationKind.Area, Name = "Selftest fossa", Start = surface.PositionOf(c), Normal = surface.NormalOf(c), Radius = _subjectRadius * 0.12 };
        Annotation tubercle = new() { Id = "selftest-tubercle", Kind = AnnotationKind.Point, Name = "Selftest tubercle", Start = surface.PositionOf(d), Normal = surface.NormalOf(d) };
        List<Annotation> marks = new() { crest, fossa, tubercle };
        ModelOrientation sits = AnatomicalFrame.FromView(BodyDirection.Right, BodyDirection.Inferior, new double[] { 0.6, 0, 0.8 }, new double[] { 0, 1, 0 });
        bool marksMade = path.Count >= 3 && StudyPaint.PointsOf(fossa, surface).Count > 3;

        StudyProgress progressBefore = _studyProgress;
        List<string> untipped = new();
        void Tips() => untipped.AddRange(EveryNodeUnder(_sessionPage!).Where(n => n is BaseButton or LineEdit).Cast<Control>().Where(x => x.IsVisibleInTree() && x.TooltipText.Length == 0).Select(x => x.GetPath().ToString()));
        StudyOptions Only(params string[] kinds)
        {
            StudyOptions options = new() { Length = 0, AskMissedAgain = false };
            foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kinds.Contains(kind.Id);
            options.Regions = new List<string> { StudyKeys.BoneOf(bone) };
            return options;
        }
        Node3D? Drawn(string id) => _annotationLayer.GetNodeOrNull<Node3D>("f_" + id);
        InputEventKey Pressed(Key code) => new() { Pressed = true, Keycode = code };
        Label? After(string name) => _sessionAfter.FindChild(name, true, false) as Label ?? (_sessionAfter.FindChild(name, true, false) as Control)?.FindChild("Words", true, false) as Label;
        async Task Leave()
        {
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
        }

        try
        {
            _sessionMarksOverride = id => id == target.Id ? marks : null;
            _sessionOrientationOverride = id => id == target.Id ? sits : null;
            // Of this bone only the one marked here: a question on another (its other side's generic model has its views set up too) could not be answered below.
            _sessionScansOverride = scans => scans.Where(s => s.Specimen.Id == target.Id || StudyKeys.BoneOf(s.Bone) != StudyKeys.BoneOf(bone)).Select(s => s.Specimen.Id != target.Id ? s : new StudyScan
            {
                Specimen = s.Specimen, Bone = s.Bone, SideBasis = Bones.Core.SideBasis.Confirmed, Features = marks, Own = s.Own, Rating = s.Rating, Codes = s.Codes, SetUp = true,
            }).ToList();
            _studyProgress = new StudyProgress();

            // ================= Put it in position, and its side straight after.
            bool marksWere = _directionMarksShown;
            StartStudySession(Only(StudyKinds.Orient, StudyKinds.Side), "In position");
            await SessionReady();
            StudySession? session = _session;
            Question? asked = session?.Current;
            OrientTask task = asked?.Orient ?? new OrientTask();
            double Off() { Basis view = new(_rig.OrientationGoal); return StudyOrient.Off(task, sits, SessionXyz(view.Z), SessionXyz(view.Y)); }
            double startsOff = Off();
            Button? done = _sessionAnswers.FindChild("Done", true, false) as Button;
            bool starts = asked is { Kind: QuestionKind.OrientBone, Orient.Surface: null } && session!.Count == (paired ? 2 : 1) && startsOff >= StudyOrient.StartsAway - 0.5 && System.Math.Abs(startsOff - task.AwayDegrees) < 0.5
                && _sessionPrompt.Text.StartsWith("Put this ") && _sessionPrompt.Text.EndsWith(" in anatomical position") && _sessionWords.Text.StartsWith("As it sits in a person standing and facing you.")
                && done is { Disabled: false, Text: "Done" } && _sessionKeys.Text == "Enter done · Esc end" && !_sessionNamed.Visible
                && (_sessionAnswers.FindChild("NearEnough", true, false) as Label)?.Text == "Near enough: Normal. Right within 20° of its place, close within 40°."
                && (target.Generic ? _titleLabel.Text.Contains("A generic model, not bone") && _titleLabel.Text.EndsWith("hidden until you answer") : _titleLabel.Text.EndsWith("The scan’s source and side are hidden until you answer"));
            // The scan's set-up is the answer: the ball is plain, the direction marks are off whatever Display says, a named view is a plain one, and Reset comes back to the start.
            SetDirectionMarks(true);
            await Frames(2);
            bool hidden = StudyHidesViews && !_gizmo.EndsAreNamed && !_directionMarks.Visible && !StudyViewFixed;
            LookAtEnd(0);
            await Frames(2);
            double plain = Off();
            _rig.OrbitBy(new Vector2(140f, 60f));
            await Frames(2);
            double turned = Off();
            _rig.ResetView(snap: true);
            await Frames(2);
            bool kept = plain > task.RightWithin && System.Math.Abs(turned - plain) > 0.5 && System.Math.Abs(Off() - startsOff) < 0.5;
            SetDirectionMarks(marksWere);
            Tips();
            await Frames(10);
            await Snapshot("study-26-orient");
            // Turned to 30° from its place, then Enter: close.
            (double[] placeFrom, double[] placeUp) = StudyOrient.Target(task, sits);
            _rig.LookFrom(V(StudyOrient.Rotate(placeFrom, placeUp, 30)), V(placeUp));
            await Frames(2);
            bool entered = StudyKey(Pressed(Key.Enter));
            await Frames(3);
            StudyAnswer? given = session?.LastAnswer;
            bool marked = entered && session is { Answered: true } && given is { Mark: AnswerMark.Close, Right: false } && System.Math.Abs(given.Degrees - 30) < 0.6
                && _sessionVerdict.Text == "Close: 30° from its place." && _sessionAdvice.Text == "Right is within 20°. The bone has turned to its place, and the direction marks are on.";
            for (int i = 0; i < 240 && _rig.IsMoving; i++) await Frames(1);
            bool inPlace = Off() < 0.5 && !StudyHidesViews && _directionMarks.Visible && _directionMarks.Count >= 2 && _directionMarks.NameOf(0).Length > 0;
            Question? side = session != null && session.Count > 1 ? session.Questions[1] : null;
            Button? thenRight = side == null ? null : _sessionAfter.FindChild("Then" + (side.Correct + 1), true, false) as Button;
            bool then = !paired || (side is { Kind: QuestionKind.SideOfBone } && side.Follows == asked!.Key && thenRight != null && (_sessionAfter.FindChild("ThenPrompt", true, false) as Label)?.Text == "Which side is it from?"
                && (_sessionAfter.FindChild("Then", true, false) as Label)?.Text == "THEN, ON THE SAME BONE" && _sessionKeys.Text == "1–2 answer · Enter next · Esc end" && _sessionNext.Visible
                && _titleLabel.Text.EndsWith(": its side stays hidden until you answer") && !_titleLabel.Text.Contains('(') && _statusLabel.Text == "");
            Tips();
            await Frames(10);
            await Snapshot("study-27-orient-after");
            Check($"session, put it in position: the scan starts turned away ({startsOff:0}°), with Done and how near counts; until it is answered the ball is plain, the direction marks stay off, a named view is a plain one and Reset "
                + $"comes back to the start; Enter marks it by the angle (30°: close), the scan turns to its place and the direction marks come on; its side is asked in the same panel "
                + $"(marks made {marksMade}, starts {starts}, hidden {hidden}, kept {kept}, marked {marked}, in place {inPlace}, then {then})", marksMade && starts && hidden && kept && marked && inPlace && then);

            bool sideAnswered = true, sideKept = true;
            if (paired && thenRight != null)
            {
                thenRight.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(3);
                sideAnswered = session is { Index: 1, Answered: true } && session.LastAnswer is { Right: true, Question.Kind: QuestionKind.SideOfBone } && _sessionCount.Text == "Question 2 of 2 · on the same bone";
                sideKept = Off() < 0.5 && _directionMarks.Visible;
            }
            if (_session != null) NextQuestion();
            await Frames(3);
            (StudyAnswer Answer, Button ShowIt, string Group) line = _sessionEndLines.FirstOrDefault(l => l.Answer.Question.Kind == QuestionKind.OrientBone);
            bool endLine = _sessionEndOn && line.Answer != null && EveryNodeUnder(_sessionEndPage!).OfType<Label>().Any(l => l.Name == "You" && l.Text.StartsWith("· you were 30° from its place"))
                && !_directionMarks.Visible == !marksWere;
            line.ShowIt?.EmitSignal(BaseButton.SignalName.Pressed);
            for (int i = 0; i < 600 && (_sessionShowWanted != null || _rig.IsMoving); i++) await Frames(1);
            await Frames(2);
            bool shownIt = line.Answer != null && _sessionShown == line.Answer && Off() < 0.5 && _directionMarks.Visible;
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
            bool left = !_sessionEndOn && _directionMarks.Visible == marksWere && !StudyHidesViews;
            Check($"session, put it in position: its side answered from the same panel counts as the next question, the bone staying in its place; the end's line says how far it was, Show it shows it in its place with the direction "
                + $"marks on, and leaving puts the marks back as Display has them (side {sideAnswered}, kept {sideKept}, end line {endLine}, shown {shownIt}, left {left})", sideAnswered && sideKept && endLine && shownIt && left);

            // ================= A mystery bone's side, too, is asked in its panel, the side kept hidden meanwhile.
            bool mysteryThen = true;
            if (paired)
            {
                StudyOptions mysterySide = Only(StudyKinds.Mystery, StudyKinds.Side);
                mysterySide.Choice(StudyKinds.Bone).Answer = AnswerMode.Choices;
                StartStudySession(mysterySide, "Mystery, then its side");
                await SessionReady();
                session = _session;
                asked = session?.Current;
                bool mysteryFirst = asked is { Kind: QuestionKind.MysteryBone } && session!.Count == 2 && session.Questions[1] is { Kind: QuestionKind.SideOfBone } follows && follows.Follows == asked.Key;
                if (session is { Current: not null }) SessionTestAnswer(true);
                await Frames(3);
                Button? sideRight = session == null || session.Count < 2 ? null : _sessionAfter.FindChild("Then" + (session.Questions[1].Correct + 1), true, false) as Button;
                bool offered = session is { Answered: true, Index: 0 } && sideRight != null && _sessionAfter.FindChild("ThenWords", true, false) == null
                    && _titleLabel.Text.EndsWith(": its side stays hidden until you answer") && _statusLabel.Text == "" && _sessionKeys.Text == "1–2 answer · Enter next · Esc end";
                Tips();
                bool byKey = session != null && session.Count > 1 && StudyKey(Pressed(session.Questions[1].Correct == 0 ? Key.Key1 : Key.Key2));
                await Frames(3);
                bool sideDone = byKey && session is { Index: 1, Answered: true } && session.LastAnswer is { Right: true, Question.Kind: QuestionKind.SideOfBone } && _sessionAfter.GetChildCount() == 0
                    && !_titleLabel.Text.EndsWith("until you answer");
                mysteryThen = mysteryFirst && offered && sideDone;
                Check($"session, a mystery bone and then its side: once the bone is named its side is asked in the same panel, the bar keeping the side hidden; its key answers it as the next question "
                    + $"(first {mysteryFirst}, offered {offered}, side {sideDone})", mysteryThen);
                await Leave();
            }

            // ================= Trace it.
            StartStudySession(Only(StudyKinds.Trace), "Tracing");
            await SessionReady();
            session = _session;
            asked = session?.Current;
            bool traceStarts = asked is { Kind: QuestionKind.TraceFeature } && asked.FeatureIds.SequenceEqual(new[] { crest.Id }) && _sessionPrompt.Text == "Trace it on the bone:" && _sessionNamed.Visible
                && _sessionNamed.Text == "Selftest crest" && _sessionKeys.Text == "Backspace takes a point back · Enter done · Esc end" && Drawn(crest.Id) == null && Drawn(SessionLineId) == null
                && !_annotationLayer.LastEntries.Any() && _titleLabel.Text.EndsWith("Trace it: draw along the bone") && _input.PaintMode == false
                && _sessionAnswers.FindChild("PointBack", true, false) is Button { Disabled: true };
            StudyKey(Pressed(Key.Enter));
            await Frames(2);
            bool needsLine = session is { Answered: false } && _sessionWords.Text.StartsWith("Draw the line first");
            // Click by click along the first part of the right line, with one click too many taken back.
            int part = System.Math.Max(2, path.Count * 2 / 5);
            for (int i = 0; i < part; i += System.Math.Max(1, part / 6)) SessionLineClick(V(surface.PositionOf(path[i])), V(surface.NormalOf(path[i])));
            int before = SessionLine().Count;
            SessionLineClick(V(surface.PositionOf(d)), V(surface.NormalOf(d)));
            bool added = SessionLine().Count > before;
            bool back = StudyKey(Pressed(Key.Backspace));
            await Frames(2);
            bool clicks = added && back && SessionLine().Count == before && before >= 2 && Drawn(SessionLineId) != null && _sessionAnswers.FindChild("PointBack", true, false) is Button { Disabled: false }
                && (_sessionAnswers.FindChild("Points", true, false) as Label)?.Text == $"{before} points";
            // In one drag: the brush's way of the pointer draws; back to clicks, a drag turns again.
            ChoiceRow? how = _sessionAnswers.FindChild("How", true, false) as ChoiceRow;
            how?.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool dragMode = StudyDrawing && _input.PaintMode;
            int pieces = _sessionLinePieces.Count;
            int further = System.Math.Min(path.Count - 1, part + System.Math.Max(1, path.Count / 10));
            SessionLineDrag(V(surface.PositionOf(path[part])), V(surface.NormalOf(path[part])));
            SessionLineDrag(V(surface.PositionOf(path[further])), V(surface.NormalOf(path[further])));
            StudyStrokeEnded();
            bool dragged = _sessionLinePieces.Count == pieces + 1 && _sessionLinePieces[^1].Count >= 1;
            how = _sessionAnswers.FindChild("How", true, false) as ChoiceRow;
            how?.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool clickMode = !StudyDrawing && !_input.PaintMode;
            Tips();
            // For the picture: turned to where the line is being drawn.
            FaceSessionFeature(asked!);
            for (int i = 0; i < 240 && _rig.IsMoving; i++) await Frames(1);
            await Frames(10);
            await Snapshot("study-28-trace");
            double tolerance = _subjectRadius * asked!.Tolerance;
            TraceResult expected = StudyTrace.Judge(StudyTrace.LineOf(crest), SessionLine().Select(p => SessionXyz(p.At)).ToList(), tolerance);
            AnswerMark expectedMark = StudyTrace.Mark(expected.Share, asked.RightFrom, asked.CloseFrom);
            (_sessionAnswers.FindChild("Done", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            given = session?.LastAnswer;
            string near = Measure.Show(tolerance);
            bool traced = session is { Answered: true } && given != null && System.Math.Abs(given.Share - expected.Share) < 1e-9 && given.Mark == expectedMark && expected.Share > 0.05 && expected.Share < 1
                && _sessionVerdict.Text == StudyTrace.Words(expectedMark, expected.Share, near) && _sessionAdvice.Text.StartsWith("Right from 75 %, close from 50 %.")
                && _sessionAdvice.Text.Contains("stopped short") == (expected.ShortAtStart || expected.ShortAtEnd);
            bool revealed = Drawn(crest.Id) != null && Drawn(SessionLineId) != null && _annotationLayer.Bands?.ContainsKey(crest.Id) == true && _annotationLayer.LastEntries.Any(e => e.Text == "Selftest crest")
                && After("LegendRight")?.Text == "the selftest crest" && After("LegendYours")?.Text == "your line" && After("LegendNear")?.Text == $"near enough: {near} on this bone" && !_sessionAnswers.GetChildren().Any(n => !n.IsQueuedForDeletion());
            for (int i = 0; i < 240 && _rig.IsMoving; i++) await Frames(1);
            await Frames(10);
            await Snapshot("study-29-trace-after");
            Check($"session, trace it: the feature is named and nothing of it is drawn; Enter with no line asks for one; clicks add points (joined along the surface), Backspace takes one back; In one drag draws as the brush "
                + $"paints; Done marks it by the share of the right line near yours ({StudyTrace.Percent(expected.Share)}: {expectedMark}), then the right line with its band and yours are on the bone, with what the colours mean "
                + $"(starts {traceStarts}, needs a line {needsLine}, clicks {clicks}, drag mode {dragMode}, dragged {dragged}, click mode {clickMode}, traced {traced}, revealed {revealed})",
                traceStarts && needsLine && clicks && dragMode && dragged && clickMode && traced && revealed);
            await Leave();
            bool traceGone = Drawn(SessionLineId) == null && _annotationLayer.Bands == null;

            // ================= Paint it.
            StartStudySession(Only(StudyKinds.Paint), "Painting");
            await SessionReady();
            session = _session;
            asked = session?.Current;
            bool paintStarts = asked is { Kind: QuestionKind.PaintFeature } && asked.FeatureIds.SequenceEqual(new[] { fossa.Id }) && _sessionPrompt.Text == "Paint it on the bone:" && _sessionNamed.Text == "Selftest fossa"
                && _sessionWords.Text.StartsWith("Paint over all of it, and only it.") && StudyPainting && _input.PaintMode && _sessionBrush > 0 && Drawn(fossa.Id) == null
                && _sessionAnswers.FindChild("Undo", true, false) is Button { Disabled: true } && _sessionAnswers.FindChild("StartAgain", true, false) is Button { Disabled: true }
                && (_sessionAnswers.FindChild("Size", true, false) as Label)?.Text == Measure.Show(_sessionBrush) && _sessionKeys.Text == "Enter done · Esc end";
            StudyKey(Pressed(Key.Enter));
            await Frames(2);
            bool needsPaint = session is { Answered: false } && _sessionWords.Text.StartsWith("Paint it first");
            double brushWas = _sessionBrush;
            (_sessionAnswers.FindChild("Larger", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            (_sessionAnswers.FindChild("Larger", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            (_sessionAnswers.FindChild("Smaller", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool sized = System.Math.Abs(_sessionBrush - brushWas * 1.25 * 1.25 * 0.8) < brushWas * 1e-6 && (_sessionAnswers.FindChild("Size", true, false) as Label)?.Text == Measure.Show(_sessionBrush);
            Vector3 centre = V(surface.PositionOf(c)), centreWay = V(surface.NormalOf(c)), away = V(surface.PositionOf(d)), awayWay = V(surface.NormalOf(d));
            SessionPaintAt(centre, centreWay, false);
            StudyStrokeEnded();
            await Frames(2);
            HashSet<int> firstStroke = new(_sessionPaint);
            SessionPaintAt(away, awayWay, false);
            StudyStrokeEnded();
            bool two = _sessionPaint.Count > firstStroke.Count && _sessionPaintBefore.Count == 2 && Drawn(SessionPaintId) != null;
            (_sessionAnswers.FindChild("Undo", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool undone = _sessionPaint.SetEquals(firstStroke);
            // Rub out, by the choice and by Shift; Start again, and Undo brings it back.
            (_sessionAnswers.FindChild("Mode", true, false) as ChoiceRow)?.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
            SessionPaintAt(centre, centreWay, false);
            StudyStrokeEnded();
            bool rubbed = _sessionRubs && _sessionPaint.Count == 0;
            (_sessionAnswers.FindChild("Undo", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            (_sessionAnswers.FindChild("Mode", true, false) as ChoiceRow)?.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
            SessionPaintAt(centre, centreWay, true);
            StudyStrokeEnded();
            bool shiftRubs = !_sessionRubs && _sessionPaint.Count == 0;
            (_sessionAnswers.FindChild("Undo", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            (_sessionAnswers.FindChild("StartAgain", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool again = _sessionPaint.Count == 0 && Drawn(SessionPaintId) == null;
            (_sessionAnswers.FindChild("Undo", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool painted = _sessionPaint.SetEquals(firstStroke) && Drawn(SessionPaintId) != null;
            Tips();
            FaceSessionFeature(asked!);
            for (int i = 0; i < 240 && _rig.IsMoving; i++) await Frames(1);
            await Frames(10);
            await Snapshot("study-30-paint");
            double expectedOverlap = StudyPaint.Overlap(surface, StudyPaint.PointsOf(fossa, surface), firstStroke);
            AnswerMark overlapMark = StudyPaint.Mark(expectedOverlap, asked!.RightFrom, asked.CloseFrom);
            StudyKey(Pressed(Key.Enter));
            bool marking = _sessionOverlap != null && _sessionWords.Text == "Marking your paint…" && !_sessionHelp.Visible && !StudyPainting;
            for (int i = 0; i < 1200 && session is { Answered: false }; i++) await Frames(1);
            await Frames(3);
            given = session?.LastAnswer;
            bool overlapped = marking && given != null && System.Math.Abs(given.Share - expectedOverlap) < 1e-9 && given.Mark == overlapMark && expectedOverlap > 0.02 && expectedOverlap < 1
                && _sessionVerdict.Text == StudyPaint.Words(overlapMark, expectedOverlap) && _sessionAdvice.Text == "Right from 60 %, close from 35 %. The right area is under your paint, in teal.";
            bool shown = Drawn(fossa.Id) != null && Drawn(SessionPaintId) != null && !_input.PaintMode && After("LegendRight")?.Text == "the selftest fossa" && After("LegendYours")?.Text == "your paint"
                && _annotationLayer.LastEntries.Any(e => e.Text == "Selftest fossa");
            for (int i = 0; i < 240 && _rig.IsMoving; i++) await Frames(1);
            await Frames(10);
            await Snapshot("study-31-paint-after");
            Check($"session, paint it: the app's brush, sized by − and +; a stroke paints, Undo takes it back, Rub out and Shift take paint off, Start again clears it and Undo brings it back; Done compares it away from the main thread "
                + $"and marks it by overlap ({StudyTrace.Percent(expectedOverlap)}: {overlapMark}); then the right area is shown under the paint (trace gone {traceGone}, starts {paintStarts}, needs paint {needsPaint}, sized {sized}, two {two}, "
                + $"undone {undone}, rubbed {rubbed}, shift {shiftRubs}, again {again}, painted {painted}, overlapped {overlapped}, shown {shown})",
                traceGone && paintStarts && needsPaint && sized && two && undone && rubbed && shiftRubs && again && painted && overlapped && shown);
            await Leave();

            // ================= Label the bone: pins named from a bank.
            StudyOptions bank = Only(StudyKinds.Label);
            bank.Choice(StudyKinds.Label).Answer = AnswerMode.Bank;
            StartStudySession(bank, "Labelling");
            await SessionReady();
            session = _session;
            asked = session?.Current;
            List<LabelPin> pins = asked?.Pins.ToList() ?? new List<LabelPin>();
            bool labelStarts = asked is { Kind: QuestionKind.LabelBone } && pins.Count == 3 && asked.Bank.Count >= 3 && pins.All(p => asked.Bank.Contains(p.Name)) && _sessionPrompt.Text == "Label the bone"
                && _sessionWords.Text.StartsWith("Three pins on a") && _sessionWords.Text.Contains("Pick a pin, then its name.") && _sessionPin == 1 && (_sessionAnswers.FindChild("PinNow", true, false) as Label)?.Text == "Pin 1 is…"
                && Enumerable.Range(0, asked.Bank.Count).All(i => _sessionAnswers.FindChild("Bank" + i, true, false) is Button row && row.Text == asked.Bank[i])
                && pins.All(p => Drawn(SessionPinId + p.Number) != null) && _annotationLayer.LastEntries.Select(e => e.Text).OrderBy(t => t).SequenceEqual(new[] { "1", "2", "3" })
                && Drawn(crest.Id) == null && _sessionKeys.Text == "1–3 pick a pin · Enter done · Esc end" && (_sessionAnswers.FindChild("Named", true, false) as Label)?.Text == "0 of 3 named";
            Button? Bank(string name) => asked == null ? null : _sessionAnswers.FindChild("Bank" + asked.Bank.ToList().IndexOf(name), true, false) as Button;
            bool pinsOk = pins.Count == 3;
            bool firstNamed = false, moved = false, counted = false;
            if (pinsOk)
            {
                // Pin 1 its own name; pin 3 the name of pin 2, then that name moved to pin 2: pin 3 is left without.
                Bank(pins[0].Name)?.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(2);
                firstNamed = _sessionPinNames.GetValueOrDefault(1) == pins[0].Name && _sessionPin == 2 && (Bank(pins[0].Name)?.FindChild("Pin", false, false) as Label)?.Text == "1"
                    && _annotationLayer.LastEntries.Any(e => e.Text == $"1  {pins[0].Name}");
                StudyKey(Pressed(Key.Key3));
                await Frames(2);
                bool third = _sessionPin == 3;
                Bank(pins[1].Name)?.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(2);
                bool wrongly = _sessionPinNames.GetValueOrDefault(3) == pins[1].Name;
                StudyKey(Pressed(Key.Key2));
                await Frames(2);
                Bank(pins[1].Name)?.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(2);
                moved = third && wrongly && _sessionPinNames.GetValueOrDefault(2) == pins[1].Name && !_sessionPinNames.ContainsKey(3) && _sessionPin == 3;
                counted = (_sessionAnswers.FindChild("Named", true, false) as Label)?.Text == "2 of 3 named" && (_sessionAnswers.FindChild("PinNow", true, false) as Label)?.Text == "Pin 3 is…";
            }
            Tips();
            await Frames(10);
            await Snapshot("study-32-label");
            StudyKey(Pressed(Key.Enter));
            await Frames(3);
            given = session?.LastAnswer;
            bool labelled = pinsOk && session is { Answered: true } && given is { Mark: AnswerMark.Close, Right: false, Pins.Count: 3 } && given.Pins.Count(p => p.Right) == 2 && _sessionVerdict.Text == "2 of 3 pins right."
                && After("Pin1")?.Text == $"✓  1  {pins[0].Name}" && After("Pin3")?.Text == $"✗  3  {pins[2].Name}  · left without a name"
                && pins.All(p => _studyProgress.Items.ContainsKey(p.Key)) && _studyProgress.Items[pins[0].Key].Right == 1 && _studyProgress.Items[pins[2].Key].Right == 0
                && _annotationLayer.LastEntries.Any(e => e.Text == $"3  {pins[2].Name}") && pins.All(p => Drawn(SessionPinId + p.Number) != null);
            await Frames(10);
            await Snapshot("study-33-label-after");
            if (_session != null) NextQuestion();
            await Frames(3);
            bool labelEnd = pinsOk && _sessionEndOn && EveryNodeUnder(_sessionEndPage!).OfType<Label>().Any(l => l.Name == "You" && l.Text == $"· 2 of 3 pins right; missed: 3 {pins[2].Name}");
            Check($"session, label the bone from a bank: numbered pins on the scan, the bank's names in the panel; a name goes to the pin picked and the next pin is picked; a number key picks a pin; a name given again moves; "
                + $"Enter marks every pin (2 of 3: close), each keeping its own result, the one left without counted as missed; the end's line names what was missed "
                + $"(starts {labelStarts}, first {firstNamed}, moved {moved}, counted {counted}, labelled {labelled}, end {labelEnd})", labelStarts && firstNamed && moved && counted && labelled && labelEnd);
            await Leave();

            // ================= Label the bone: typed pin by pin; and names to place.
            StudyOptions typedOptions = Only(StudyKinds.Label);
            typedOptions.Choice(StudyKinds.Label).Answer = AnswerMode.Typed;
            StartStudySession(typedOptions, "Labelling, typed");
            await SessionReady();
            session = _session;
            asked = session?.Current;
            pins = asked?.Pins.ToList() ?? new List<LabelPin>();
            bool typedStarts = asked is { Kind: QuestionKind.LabelBone, Mode: AnswerMode.Typed } && _sessionBox is { Editable: true } && _sessionKeys.Text == "Enter keeps the name · Esc end"
                && _sessionWords.Text.Contains("Pick a pin, then type its name.") && _sessionAnswers.FindChild("Pin1", true, false) is Button;
            Tips();
            foreach (LabelPin pin in pins)
            {
                (_sessionAnswers.FindChild("Pin" + pin.Number, true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(1);
                _sessionBox?.EmitSignal(LineEdit.SignalName.TextSubmitted, pin.Name);
                await Frames(1);
            }
            bool typedAll = pins.Count == 3 && _sessionPinNames.Count == 3 && (_sessionAnswers.FindChild("Named", true, false) as Label)?.Text == "3 of 3 named";
            (_sessionAnswers.FindChild("Done", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            bool typedRight = session is { Answered: true } && session.LastAnswer is { Mark: AnswerMark.Right, Right: true } && _sessionVerdict.Text == "All 3 pins right.";
            await Leave();

            StudyOptions placeOptions = Only(StudyKinds.Label);
            placeOptions.Choice(StudyKinds.Label).Answer = AnswerMode.Place;
            StartStudySession(placeOptions, "Labelling, placed");
            await SessionReady();
            session = _session;
            asked = session?.Current;
            pins = asked?.Pins.ToList() ?? new List<LabelPin>();
            bool placeStarts = asked is { Kind: QuestionKind.LabelBone, Mode: AnswerMode.Place } && _sessionWords.Text.Contains("names to place on") && _sessionKeys.Text == "Click on the bone · Enter done · Esc end"
                && pins.All(p => Drawn(SessionPinId + p.Number) == null) && !_annotationLayer.LastEntries.Any();
            Tips();
            bool placed = false, placeMarked = false;
            if (pins.Count == 3)
            {
                (Vector3 At, Vector3 Way) PlaceOf(LabelPin pin) => SessionPinPlace(pin) ?? (Vector3.Zero, Vector3.Up);
                // The first name on its feature; the second far off (on the first's feature, when that is far enough); the third not placed.
                (_sessionAnswers.FindChild("Name" + pins[0].Number, true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(1);
                SessionPlaceName(PlaceOf(pins[0]).At, PlaceOf(pins[0]).Way);
                (_sessionAnswers.FindChild("Name" + pins[1].Number, true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
                await Frames(1);
                Vector3 wrongAt = new[] { PlaceOf(pins[0]).At, PlaceOf(pins[2]).At }.OrderByDescending(p => p.DistanceTo(PlaceOf(pins[1]).At)).First();
                SessionPlaceName(wrongAt, Vector3.Up);
                await Frames(2);
                placed = _sessionPinSpots.Count == 2 && Drawn(SessionPlacedId + pins[0].Number) != null && (_sessionAnswers.FindChild("Named", true, false) as Label)?.Text == "2 of 3 placed"
                    && (_sessionAnswers.FindChild("Name" + pins[0].Number, true, false)?.FindChild("Pin", false, false) as Label)?.Text == "placed";
                await Frames(10);
                await Snapshot("study-34-label-place");
                StudyKey(Pressed(Key.Enter));
                await Frames(3);
                given = session?.LastAnswer;
                placeMarked = session is { Answered: true } && given is { Right: false, Pins.Count: 3 } && given.Pins.Single(p => p.Number == pins[0].Number).Right && !given.Pins.Single(p => p.Number == pins[1].Number).Right
                    && _sessionVerdict.Text == "1 of 3 pins right." && new[] { crest.Id, fossa.Id, tubercle.Id }.All(id => Drawn(id) != null) && Drawn(SessionPlacedId + pins[1].Number) != null
                    && Drawn(SessionPlacedId + pins[0].Number) == null && After("Pin" + pins[2].Number)?.Text == $"✗  {pins[2].Name}  · not placed";
            }
            Check($"session, label the bone, the other ways: typed pin by pin (the name kept until Done, every pin right: right); names to place (a name, then a click on the bone; marked as find it is, the features named "
                + $"afterwards with a spot that missed beside them) (typed starts {typedStarts}, typed all {typedAll}, typed right {typedRight}, place starts {placeStarts}, placed {placed}, marked {placeMarked})",
                typedStarts && typedAll && typedRight && placeStarts && placed && placeMarked);
            await Leave();

            // ---- A session with nothing ticked asks nothing; every control of these questions has a tooltip.
            StudyOptions nothingTicked = new() { Length = 0, CountResults = false };
            foreach (StudyKind kind in StudyKinds.All) nothingTicked.Choice(kind.Id).On = false;
            StartStudySession(nothingTicked, "Waiting");
            await SessionReady();
            bool nothing = _session == null && _lastNotice.StartsWith("Waiting: nothing to ask.");
            Check($"session on the bone: with no kind ticked nothing is asked; every control of the four kinds answered on the bone has a tooltip (nothing {nothing}, {untipped.Distinct().Count()} without"
                + $"{(untipped.Count > 0 ? ": " + untipped[0] : "")})", nothing && untipped.Count == 0);
        }
        finally
        {
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            _sessionMarksOverride = null;
            _sessionOrientationOverride = null;
            _sessionScansOverride = null;
            _studyProgress = progressBefore;
            await Frames(2);
        }
    }
}
