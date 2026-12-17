// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core.Study;

// The study mode's Stage 6 (S3; D-249, D-250): answers made on the bone
// itself, and Climb. Everything here is engine-free: the app turns a view,
// a line or paint into figures (an angle, a share of a line, an overlap)
// and these classes mark them.

/// <summary>
/// "Put it in position" (L-10): what is asked for, how the scan starts, and
/// how near counts. The scan starts as its answer turned about
/// <see cref="AwayAxis"/> by <see cref="AwayDegrees"/>, so that it is always
/// at least <see cref="StudyOrient.StartsAway"/> from its place.
/// </summary>
public sealed class OrientTask
{
    /// <summary>The surface to turn toward the viewer, or null for anatomical position (seen from in front, superior at the top).</summary>
    public BodyDirection? Surface { get; init; }
    /// <summary>The axis the scan is turned about to start with: a unit vector in the scan's own coordinates.</summary>
    public double[] AwayAxis { get; init; } = { 0, 0, 1 };
    /// <summary>How far it is turned to start with, in degrees.</summary>
    public double AwayDegrees { get; init; } = 120;
    /// <summary>Right within this many degrees of its place.</summary>
    public double RightWithin { get; init; } = 20;
    /// <summary>Close within this many degrees.</summary>
    public double CloseWithin { get; init; } = 40;
}

/// <summary>Marks "put it in position" by the angle between the person's view and the scan's set-up views.</summary>
public static class StudyOrient
{
    /// <summary>A scan starts at least this many degrees from its answer.</summary>
    public const double StartsAway = 60;

    /// <summary>Right and close, in degrees, for each "near enough" (S3-orient: Close 10 and 25, Normal 20 and 40, Loose 30 and 60).</summary>
    public static (double Right, double Close) Within(Nearness near) => near switch
    {
        Nearness.Close => (10, 25),
        Nearness.Loose => (30, 60),
        _ => (20, 40),
    };

    /// <summary>The task for a question: what is asked, the start, and the figures for this "near enough".</summary>
    public static OrientTask TaskFor(OrientAsk asked, Nearness near, Random random)
    {
        bool surface = asked == OrientAsk.Surface || (asked == OrientAsk.Either && random.Next(2) == 1);
        (double right, double close) = Within(near);
        return new OrientTask
        {
            Surface = surface ? AnatomicalFrame.Directions[random.Next(AnatomicalFrame.Directions.Length)] : null,
            AwayAxis = StudyViews.AnyDirection(random),
            AwayDegrees = Math.Round(StartsAway + random.NextDouble() * (180 - StartsAway), 1),
            RightWithin = right,
            CloseWithin = close,
        };
    }

    /// <summary>The view that answers a task on a scan set up as <paramref name="orientation"/>: where the viewer stands, and what is at the top.</summary>
    public static (double[] From, double[] Up) Target(OrientTask task, ModelOrientation orientation) =>
        AnatomicalFrame.ViewOf(orientation, task.Surface ?? BodyDirection.Anterior);

    /// <summary>
    /// The view a question starts from: the answer turned about the task's
    /// axis. When a surface is asked for, only where the viewer stands counts,
    /// so the turn is made about an axis square to the line of sight: the
    /// surface is then exactly as far from facing the viewer as the turn.
    /// </summary>
    public static (double[] From, double[] Up) StartView(OrientTask task, ModelOrientation orientation)
    {
        (double[] from, double[] up) = Target(task, orientation);
        double[] axis = Unit(task.AwayAxis);
        double degrees = Math.Clamp(task.AwayDegrees, StartsAway, 180);
        if (task.Surface != null)
        {
            double along = Dot(axis, from);
            double[] square = { axis[0] - along * from[0], axis[1] - along * from[1], axis[2] - along * from[2] };
            axis = Length(square) > 1e-6 ? Unit(square) : Unit(up);
        }
        return (Rotate(from, axis, degrees), Rotate(up, axis, degrees));
    }

    /// <summary>
    /// How far a view is from the task's answer, in degrees. Anatomical
    /// position: the whole turn between the two views (the roll counts).
    /// A surface: the angle between the line of sight and the surface's
    /// direction (how the view is rolled does not count).
    /// </summary>
    public static double Off(OrientTask task, ModelOrientation orientation, double[] viewFrom, double[] viewUp)
    {
        (double[] from, double[] up) = Target(task, orientation);
        return task.Surface != null ? AngleBetween(viewFrom, from) : AngleBetweenViews(viewFrom, viewUp, from, up);
    }

    public static AnswerMark Mark(double degrees, OrientTask task) =>
        !(degrees >= 0) ? AnswerMark.Wrong : degrees <= task.RightWithin ? AnswerMark.Right : degrees <= task.CloseWithin ? AnswerMark.Close : AnswerMark.Wrong;

    /// <summary>"Close: 32° from its place." (a surface: "from facing you").</summary>
    public static string Words(AnswerMark mark, double degrees, OrientTask task) =>
        $"{Word(mark)}: {Math.Round(degrees).ToString("0", CultureInfo.InvariantCulture)}° from {(task.Surface != null ? "facing you" : "its place")}.";

    /// <summary>"Right is within 20°." and, when it was not right, how near is close.</summary>
    public static string Rule(OrientTask task) =>
        $"Right is within {task.RightWithin.ToString("0", CultureInfo.InvariantCulture)}°, close within {task.CloseWithin.ToString("0", CultureInfo.InvariantCulture)}°.";

    internal static string Word(AnswerMark mark) => mark switch { AnswerMark.Right => "Right", AnswerMark.Close => "Close", _ => "Wrong" };

    /// <summary>The angle between two directions, in degrees.</summary>
    public static double AngleBetween(double[] a, double[] b)
    {
        double[] x = Unit(a), y = Unit(b);
        return Math.Acos(Math.Clamp(Dot(x, y), -1, 1)) * 180 / Math.PI;
    }

    /// <summary>
    /// The angle of the one turn that carries a view (where the viewer
    /// stands, what is at the top) onto another, in degrees: 0 when they are
    /// the same view, 180 at most.
    /// </summary>
    public static double AngleBetweenViews(double[] fromA, double[] upA, double[] fromB, double[] upB)
    {
        (double[] ax, double[] ay, double[] az) = Frame(fromA, upA);
        (double[] bx, double[] by, double[] bz) = Frame(fromB, upB);
        double trace = Dot(ax, bx) + Dot(ay, by) + Dot(az, bz);
        return Math.Acos(Math.Clamp((trace - 1) / 2, -1, 1)) * 180 / Math.PI;
    }

    /// <summary>A vector turned about an axis (a unit vector) by an angle in degrees, the right-handed way.</summary>
    public static double[] Rotate(double[] v, double[] axis, double degrees)
    {
        double angle = degrees * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle);
        double[] k = Unit(axis), cross = AnatomicalFrame.Cross(k, v);
        double along = Dot(k, v) * (1 - cos);
        return new[] { v[0] * cos + cross[0] * sin + k[0] * along, v[1] * cos + cross[1] * sin + k[1] * along, v[2] * cos + cross[2] * sin + k[2] * along };
    }

    private static (double[] X, double[] Y, double[] Z) Frame(double[] from, double[] up)
    {
        double[] z = Unit(from);
        double along = Dot(up, z);
        double[] y = { up[0] - along * z[0], up[1] - along * z[1], up[2] - along * z[2] };
        // An "up" along the line of sight says nothing: take any direction square to it.
        if (Length(y) < 1e-9) y = Math.Abs(z[2]) < 0.9 ? AnatomicalFrame.Cross(z, new double[] { 0, 0, 1 }) : AnatomicalFrame.Cross(z, new double[] { 1, 0, 0 });
        y = Unit(y);
        return (AnatomicalFrame.Cross(y, z), y, z);
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    private static double Length(double[] v) => Math.Sqrt(Dot(v, v));
    private static double[] Unit(double[] v)
    {
        double length = v.Length == 3 ? Length(v) : 0;
        return length > 0 ? new[] { v[0] / length, v[1] / length, v[2] / length } : new double[] { 0, 0, 1 };
    }
}

/// <summary>How a traced line compares with the right one.</summary>
/// <param name="Share">The share of the right line that lies within the tolerance of the person's, from 0 to 1.</param>
/// <param name="Strayed">The share of the person's line that lies further than twice the tolerance from the right one.</param>
/// <param name="ShortAtStart">The right line's first tenth is mostly not covered.</param>
/// <param name="ShortAtEnd">Its last tenth is mostly not covered.</param>
public sealed record TraceResult(double Share, double Strayed, bool ShortAtStart, bool ShortAtEnd);

/// <summary>Marks "trace it" (L-11) by how much of the right line lies near the person's.</summary>
public static class StudyTrace
{
    /// <summary>Right from this share of the right line near the person's; close from <see cref="CloseFrom"/> (S3-trace; starting points, to be tuned).</summary>
    public const double RightFrom = 0.75, CloseFrom = 0.50;

    /// <summary>
    /// Compare a traced line with the right one, both as points joined by
    /// straight pieces in the scan's coordinates. <paramref name="tolerance"/>
    /// is how near counts, in the scan's units (scaled to the bone, as "find it" is).
    /// </summary>
    public static TraceResult Judge(IReadOnlyList<double[]> right, IReadOnlyList<double[]> theirs, double tolerance)
    {
        if (right.Count == 0 || theirs.Count == 0 || !(tolerance > 0)) return new TraceResult(0, theirs.Count == 0 ? 0 : 1, true, true);
        List<double[]> along = Samples(right, tolerance / 2);
        bool[] near = along.Select(p => DistanceTo(theirs, p) <= tolerance).ToArray();
        double share = (double)near.Count(n => n) / near.Length;
        int tenth = Math.Max(1, near.Length / 10);
        bool shortAtStart = near.Take(tenth).Count(n => !n) * 2 > tenth, shortAtEnd = near.Skip(near.Length - tenth).Count(n => !n) * 2 > tenth;
        List<double[]> own = Samples(theirs, tolerance / 2);
        double strayed = (double)own.Count(p => DistanceTo(right, p) > tolerance * 2) / own.Count;
        return new TraceResult(share, strayed, shortAtStart, shortAtEnd);
    }

    public static AnswerMark Mark(double share, double rightFrom = RightFrom, double closeFrom = CloseFrom) =>
        share >= rightFrom ? AnswerMark.Right : share >= closeFrom ? AnswerMark.Close : AnswerMark.Wrong;

    /// <summary>"Right: 86 % of it lies within 6 mm of your line." <paramref name="near"/> is the tolerance as the app writes lengths.</summary>
    public static string Words(AnswerMark mark, double share, string near) =>
        $"{StudyOrient.Word(mark)}: {Percent(share)} of it lies within {near} of your line.";

    /// <summary>What to say of a line that was not right, or right with a fault: where it stopped short, or that it strays. Empty when there is nothing to say.</summary>
    public static string Advice(TraceResult result)
    {
        List<string> parts = new();
        if (result.ShortAtStart && result.ShortAtEnd) parts.Add("Yours stopped short at both ends.");
        else if (result.ShortAtStart || result.ShortAtEnd) parts.Add("Yours stopped short at one end.");
        if (result.Strayed >= 0.25) parts.Add("Part of your line is away from it.");
        return string.Join(" ", parts);
    }

    public static string Percent(double share) => Math.Round(Math.Clamp(share, 0, 1) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

    /// <summary>Points along a line of straight pieces, no further apart than <paramref name="step"/>, its ends included (at most 2,000).</summary>
    private static List<double[]> Samples(IReadOnlyList<double[]> line, double step)
    {
        List<double[]> points = new() { line[0] };
        double length = 0;
        for (int i = 0; i + 1 < line.Count; i++) length += Measure.Distance(line[i], line[i + 1]);
        if (length <= 0) return points;
        step = Math.Max(step, length / 2000);
        for (int i = 0; i + 1 < line.Count; i++)
        {
            double[] a = line[i], b = line[i + 1];
            int pieces = Math.Max(1, (int)Math.Ceiling(Measure.Distance(a, b) / step));
            for (int n = 1; n <= pieces; n++)
            {
                double t = (double)n / pieces;
                points.Add(new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t });
            }
        }
        return points;
    }

    /// <summary>How far a point is from a line of straight pieces (from its one point, when it has only one).</summary>
    public static double DistanceTo(IReadOnlyList<double[]> line, double[] point)
    {
        if (line.Count == 1) return Measure.Distance(line[0], point);
        double best = double.PositiveInfinity;
        for (int i = 0; i + 1 < line.Count; i++) best = Math.Min(best, ToPiece(point, line[i], line[i + 1]));
        return best;
    }

    private static double ToPiece(double[] p, double[] a, double[] b)
    {
        double abx = b[0] - a[0], aby = b[1] - a[1], abz = b[2] - a[2];
        double lengthSquared = abx * abx + aby * aby + abz * abz;
        double t = lengthSquared < 1e-18 ? 0 : Math.Clamp(((p[0] - a[0]) * abx + (p[1] - a[1]) * aby + (p[2] - a[2]) * abz) / lengthSquared, 0, 1);
        double x = a[0] + abx * t - p[0], y = a[1] + aby * t - p[1], z = a[2] + abz * t - p[2];
        return Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>The right line of a feature marked with a line: the points it passes through, or its start and stop.</summary>
    public static List<double[]> LineOf(Annotation feature) =>
        feature.Path.Count >= 2 ? feature.Path
        : feature.Stop.Length == 3 ? new List<double[]> { feature.Start, feature.Stop } : new List<double[]> { feature.Start };
}

/// <summary>Marks "paint it" (L-11) by the overlap of the person's paint with the right area: what both cover, out of all that either covers.</summary>
public static class StudyPaint
{
    /// <summary>Right and close, as shares of overlap, for each "near enough" (S3-paint: right from 60 %, close from 35 % at Normal; starting points, to be tuned).</summary>
    public static (double Right, double Close) From(Nearness near) => near switch
    {
        Nearness.Close => (0.70, 0.45),
        Nearness.Loose => (0.50, 0.25),
        _ => (0.60, 0.35),
    };

    /// <summary>The overlap by the count of surface points: those in both, out of those in either. 0 when neither holds any.</summary>
    public static double Overlap(IReadOnlyCollection<int> right, IReadOnlyCollection<int> theirs)
    {
        if (right.Count == 0 || theirs.Count == 0) return 0;
        HashSet<int> both = new(right);
        both.IntersectWith(theirs);
        int either = right.Count + theirs.Count - both.Count;
        return either > 0 ? (double)both.Count / either : 0;
    }

    /// <summary>
    /// The overlap weighted by area on the scan's surface, so that a finely
    /// meshed patch counts no more than a coarse one of the same size: the
    /// area of the triangles painted in both, out of the area of those painted
    /// in either. Where the paint covers no whole triangle, by the count of points.
    /// </summary>
    public static double Overlap(SurfaceGraph surface, IReadOnlyCollection<int> right, IReadOnlyCollection<int> theirs)
    {
        if (right.Count == 0 || theirs.Count == 0) return 0;
        HashSet<int> both = new(right), either = new(right);
        both.IntersectWith(theirs);
        either.UnionWith(theirs);
        double all = surface.AreaOf(surface.TrianglesAmong(either));
        if (!(all > 0)) return Overlap(right, theirs);
        return Math.Clamp(surface.AreaOf(surface.TrianglesAmong(both)) / all, 0, 1);
    }

    /// <summary>
    /// The surface points of a feature marked as an area (everything within
    /// its reach of its centre, along the surface) or with the brush (its
    /// paint, when it was made on this version of the scan). Empty when it cannot be told.
    /// </summary>
    public static HashSet<int> PointsOf(Annotation feature, SurfaceGraph surface)
    {
        if (feature.Kind == AnnotationKind.Brush)
            return feature.PaintedOf == surface.PointCount ? Measure.FromRuns(feature.Painted, surface.PointCount) : new HashSet<int>();
        if (feature.Kind != AnnotationKind.Area || feature.Start.Length != 3) return new HashSet<int>();
        double radius = feature.Radius > 0 ? feature.Radius : feature.Stop.Length == 3 ? Measure.Distance(feature.Start, feature.Stop) : 0;
        int centre = surface.NearestPoint(feature.Start[0], feature.Start[1], feature.Start[2]);
        return centre < 0 || radius <= 0 ? new HashSet<int>() : new HashSet<int>(surface.Reach(centre, radius));
    }

    public static AnswerMark Mark(double overlap, double rightFrom, double closeFrom) =>
        overlap >= rightFrom ? AnswerMark.Right : overlap >= closeFrom ? AnswerMark.Close : AnswerMark.Wrong;

    /// <summary>"Close: your paint and the right area overlap by 48 %."</summary>
    public static string Words(AnswerMark mark, double overlap) =>
        $"{StudyOrient.Word(mark)}: your paint and the right area overlap by {StudyTrace.Percent(overlap)}.";

    /// <summary>"Right from 60 %, close from 35 %."</summary>
    public static string Rule(double rightFrom, double closeFrom) =>
        $"Right from {StudyTrace.Percent(rightFrom)}, close from {StudyTrace.Percent(closeFrom)}.";
}

/// <summary>One numbered pin of a "label the bone" question.</summary>
public sealed class LabelPin
{
    /// <summary>Its number on the bone, from 1.</summary>
    public int Number { get; init; }
    /// <summary>The features of the scan that carry its name (a click on any is its place).</summary>
    public IReadOnlyList<string> FeatureIds { get; init; } = Array.Empty<string>();
    /// <summary>Its name, as marked on the scan.</summary>
    public string Name { get; init; } = "";
    /// <summary>The key its own result is kept under (its landmark's, with the skill "label"), so that a pin missed comes back by itself.</summary>
    public string Key { get; init; } = "";
    /// <summary>Its entry among the names it is answered from (<see cref="StudyNames.FeatureId"/>).</summary>
    public string RightId { get; init; } = "";
}

/// <summary>How one pin was answered.</summary>
public sealed class PinAnswer
{
    public int Number { get; init; }
    /// <summary>The name picked or typed; empty when the pin was left without one, or for a name put in its place.</summary>
    public string Given { get; init; } = "";
    public bool Right { get; init; }
    public AnswerMark Mark { get; init; }
    public string Advice { get; init; } = "";
    /// <summary>A typed name's verdict, or null.</summary>
    public AnswerVerdict? Verdict { get; init; }
    /// <summary>For a name put in its place: how far it was from the feature, as a share of the distance allowed; NaN otherwise.</summary>
    public double Off { get; init; } = double.NaN;
}

/// <summary>"Label the bone" (L-12): judging each pin, and the question as a whole.</summary>
public static class StudyLabel
{
    /// <summary>A bank holds this many names that belong to no pin.</summary>
    public const int Spare = 2;
    /// <summary>The fewest pins that make a question.</summary>
    public const int FewestPins = 2;

    /// <summary>A pin named from the bank: right when it is the pin's name.</summary>
    public static PinAnswer FromBank(LabelPin pin, string chosen)
    {
        bool right = chosen.Trim().Length > 0 && string.Equals(chosen.Trim(), pin.Name.Trim(), StringComparison.OrdinalIgnoreCase);
        return new PinAnswer
        {
            Number = pin.Number, Given = chosen.Trim(), Right = right, Mark = right ? AnswerMark.Right : AnswerMark.Wrong,
            Advice = right ? "" : chosen.Trim().Length == 0 ? "Left without a name." : "",
        };
    }

    /// <summary>A pin's name typed: judged by the one answer matcher with the session's spelling, against every name the bone's features could be given.</summary>
    public static PinAnswer Typed(LabelPin pin, string typed, IReadOnlyList<NameEntry> names, Spelling spelling)
    {
        AnswerResult result = AnswerMatcher.Judge(typed, pin.RightId, names, spelling);
        return new PinAnswer
        {
            Number = pin.Number, Given = typed.Trim(), Right = result.Accepted, Verdict = result.Verdict, Advice = result.Advice,
            Mark = result.Verdict == AnswerVerdict.Right ? AnswerMark.Right
                : result.Verdict is AnswerVerdict.RightWithSlip or AnswerVerdict.SpeltWrong ? AnswerMark.Close : AnswerMark.Wrong,
        };
    }

    /// <summary>A name put in its place on the bone: marked as "find it" is, by how far the spot was from the pin's feature.</summary>
    public static PinAnswer Placed(LabelPin pin, double distance, double modelRadius, double tolerance)
    {
        double allowed = modelRadius * tolerance;
        double off = allowed > 0 ? distance / allowed : double.PositiveInfinity;
        bool right = distance <= allowed;
        return new PinAnswer
        {
            Number = pin.Number, Right = right, Off = off, Mark = right ? AnswerMark.Right : off <= 2 ? AnswerMark.Close : AnswerMark.Wrong,
            Advice = right ? "" : off <= 2 ? "Close, but not on it." : "",
        };
    }

    /// <summary>The question as a whole: right when every pin is, close when at least half are, otherwise wrong.</summary>
    public static AnswerMark MarkOf(IReadOnlyList<PinAnswer> pins)
    {
        int right = pins.Count(p => p.Right);
        return pins.Count > 0 && right == pins.Count ? AnswerMark.Right : right * 2 >= pins.Count && right > 0 ? AnswerMark.Close : AnswerMark.Wrong;
    }

    /// <summary>"6 of 8 pins right."</summary>
    public static string Words(IReadOnlyList<PinAnswer> pins)
    {
        int right = pins.Count(p => p.Right);
        return right == pins.Count ? (pins.Count == 2 ? "Both pins right." : $"All {pins.Count} pins right.") : $"{right} of {pins.Count} pins right.";
    }

    /// <summary>"Eight pins on a humerus. Pick a pin, then its name. Two of the names belong to no pin."</summary>
    public static string Asks(Question question, string bone)
    {
        int pins = question.Pins.Count, spare = Math.Max(0, question.Bank.Count - pins);
        string first = $"{Number(pins)} pins on {Article(bone)} {bone}.";
        return question.Mode switch
        {
            AnswerMode.Typed => first + " Pick a pin, then type its name.",
            AnswerMode.Place => first.Replace(" pins on ", " names to place on ") + " Pick a name, then click its place on the bone.",
            _ => first + " Pick a pin, then its name." + (spare == 1 ? " One of the names belongs to no pin." : spare > 1 ? $" {Number(spare)} of the names belong to no pin." : ""),
        };
    }

    private static string Article(string word) => word.Length > 0 && "aeiouAEIOU".IndexOf(word[0]) >= 0 ? "an" : "a";

    private static string Number(int n) => n switch
    {
        1 => "One", 2 => "Two", 3 => "Three", 4 => "Four", 5 => "Five", 6 => "Six", 7 => "Seven", 8 => "Eight", 9 => "Nine", 10 => "Ten",
        _ => n.ToString(CultureInfo.InvariantCulture),
    };
}

/// <summary>The mystery bone (L-17): a part very close, then less close look by look, until the whole bone shows.</summary>
public static class StudyMystery
{
    /// <summary>How much of the scan each look shows, as a share of its length: the first very close, the last the whole bone.</summary>
    public static IReadOnlyList<double> Shares(int looks) =>
        looks <= 3 ? new[] { 1.0 / 6, 0.4, 1.0 } : new[] { 1.0 / 8, 0.25, 0.5, 1.0 };

    /// <summary>
    /// Right at any look counts as right (D-250); the look decides how soon it
    /// comes back: named at the first look, easy; at the last (the whole bone
    /// in view), hard; between, good.
    /// </summary>
    public static Rating RatingAt(int look, int looks) =>
        look <= 1 ? Rating.Easy : look >= looks ? Rating.Hard : Rating.Good;
}

/// <summary>
/// Climb (L-15; S3-ladder): each thing has its own rung, kept with the
/// person's results: 2 choices, 4 choices, every name, typed. Right goes up
/// one, a miss comes down one, so that what is known is asked the hard way
/// and what is new the easy way, in the same session. A feature's rungs
/// start from 4 choices.
/// </summary>
public static class StudyClimb
{
    public const int TwoChoices = 0, FourChoices = 1, EveryName = 2, Typed = 3;
    public const int Top = Typed;

    /// <summary>The rungs' names, as the strip under a question shows them.</summary>
    public static string Title(int rung) => rung switch
    {
        TwoChoices => "2 choices",
        FourChoices => "4 choices",
        EveryName => "Every name",
        _ => "Typed",
    };

    /// <summary>How a question on a rung is answered.</summary>
    public static AnswerMode ModeOf(int rung) => rung switch
    {
        TwoChoices or FourChoices => AnswerMode.Choices,
        EveryName => AnswerMode.EveryName,
        _ => AnswerMode.Typed,
    };

    /// <summary>The lowest rung of a kind: 2 choices for a bone, 4 choices for a feature.</summary>
    public static int FloorOf(QuestionKind kind) => kind == QuestionKind.NameFeature || StudyFacts.IsFactKind(kind) ? FourChoices : TwoChoices;

    /// <summary>The rungs a question can stand on, lowest first.</summary>
    public static IEnumerable<int> RungsOf(Question question) => Enumerable.Range(question.RungFloor, Top - question.RungFloor + 1);

    /// <summary>The rung after an answer: up one when right, down one after a miss, never off the ladder.</summary>
    public static int After(int rung, bool right, int floor) => Math.Clamp(rung + (right ? 1 : -1), Math.Min(floor, Top), Top);

    /// <summary>
    /// A climbing question put on a rung: answered that rung's way; on "2
    /// choices" the right answer and one of the others are offered. A rung
    /// below the question's lowest is its lowest. A question that does not climb is returned as it is.
    /// </summary>
    public static Question Place(Question question, int rung)
    {
        if (!question.Climbs) return question;
        rung = Math.Clamp(rung, Math.Min(question.RungFloor, Top), Top);
        IReadOnlyList<string> every = question.ChoicesInFull.Count > 0 ? question.ChoicesInFull : question.Choices;
        int correct = question.ChoicesInFull.Count > 0 ? question.CorrectInFull : question.Correct;
        IReadOnlyList<string> choices = every;
        int at = correct;
        if (rung == TwoChoices && every.Count > 2 && correct >= 0)
        {
            // The right one and the first of the others, in the order they stood in.
            int other = correct == 0 ? 1 : 0;
            choices = new[] { every[Math.Min(correct, other)], every[Math.Max(correct, other)] };
            at = correct < other ? 0 : 1;
        }
        return new Question(question) { Rung = rung, Mode = ModeOf(rung), Choices = choices, Correct = at, ChoicesInFull = every, CorrectInFull = correct };
    }

    /// <summary>
    /// The line under a climbing question's strip, from how it went the last
    /// time: "Climbing: you had this bone right from two last time."
    /// </summary>
    public static string Note(Question question, StudyRecord? record)
    {
        string thing = question.Kind == QuestionKind.NameFeature ? "feature" : question.FromFacts ? "fact" : question.Prompt.Contains("tooth", StringComparison.OrdinalIgnoreCase) ? "tooth" : "bone";
        if (record is not { Climbed: true }) return $"Climbing: new on the ladder, so this {thing} starts {From(question.Rung)}.";
        if (record.RungFrom < record.Rung) return $"Climbing: you had this {thing} right {From(record.RungFrom)} last time.";
        if (record.RungFrom > record.Rung) return $"Climbing: you missed this {thing} {From(record.RungFrom)} last time, so it is a rung down.";
        return record.Rung >= Top ? $"Climbing: at the top. You had this {thing} right typed last time." : $"Climbing: you missed this {thing} {From(record.Rung)} last time.";
    }

    private static string From(int rung) => rung switch
    {
        TwoChoices => "from two",
        FourChoices => "from four",
        EveryName => "from every name",
        _ => "typed",
    };
}
