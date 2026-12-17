// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core.Study;

namespace Bones.Core.Pieces;

/// <summary>
/// A turn in space, kept as a quaternion of length one: x, y, z, w (as
/// bookmarks keep the view's). Worked out with nothing but adding,
/// multiplying, dividing, square roots and the sine and cosine of a drawn
/// angle, so a board laid out from a seed is the same on every computer.
/// </summary>
public readonly record struct RefitTurn(double X, double Y, double Z, double W)
{
    /// <summary>No turn at all.</summary>
    public static readonly RefitTurn None = new(0, 0, 0, 1);

    /// <summary>A turn about an axis (any length but none) by an angle in radians, the right hand's way round it.</summary>
    public static RefitTurn About(double[] axis, double radians)
    {
        double length = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
        if (!(length > 0) || double.IsInfinity(length)) return None;
        double s = Math.Sin(radians / 2) / length;
        return new RefitTurn(axis[0] * s, axis[1] * s, axis[2] * s, Math.Cos(radians / 2));
    }

    /// <summary>A turn drawn evenly from every turn there is (Shoemake's way: three numbers from the random routine).</summary>
    public static RefitTurn Drawn(PieceRandom random)
    {
        double a = random.Next(), b = random.Next(), c = random.Next();
        double s = Math.Sqrt(1 - a), t = Math.Sqrt(a);
        return new RefitTurn(s * Math.Sin(2 * Math.PI * b), s * Math.Cos(2 * Math.PI * b), t * Math.Sin(2 * Math.PI * c), t * Math.Cos(2 * Math.PI * c)).Unit();
    }

    /// <summary>This turn, then <paramref name="next"/>.</summary>
    public RefitTurn Then(RefitTurn next) => new RefitTurn(
        next.W * X + next.X * W + next.Y * Z - next.Z * Y,
        next.W * Y - next.X * Z + next.Y * W + next.Z * X,
        next.W * Z + next.X * Y - next.Y * X + next.Z * W,
        next.W * W - next.X * X - next.Y * Y - next.Z * Z).Unit();

    /// <summary>The turn that undoes this one.</summary>
    public RefitTurn Back => new(-X, -Y, -Z, W);

    /// <summary>A direction or a place turned (about the origin).</summary>
    public double[] Apply(double[] v)
    {
        // t = 2 q × v; v' = v + w t + q × t
        double tx = 2 * (Y * v[2] - Z * v[1]), ty = 2 * (Z * v[0] - X * v[2]), tz = 2 * (X * v[1] - Y * v[0]);
        return new[]
        {
            v[0] + W * tx + (Y * tz - Z * ty),
            v[1] + W * ty + (Z * tx - X * tz),
            v[2] + W * tz + (X * ty - Y * tx),
        };
    }

    /// <summary>How far apart two turns are, in degrees: the angle of the one turn that takes this one to the other (0 to 180).</summary>
    public double DegreesTo(RefitTurn other)
    {
        // The angle from the length of the vector part of the turn between them: steadier than an arc cosine near no turn.
        RefitTurn between = Back.Then(other);
        double sine = Math.Sqrt(between.X * between.X + between.Y * between.Y + between.Z * between.Z);
        return 2 * Math.Atan2(sine, Math.Abs(between.W)) * 180 / Math.PI;
    }

    /// <summary>Made one long again (no turn when it cannot be).</summary>
    public RefitTurn Unit()
    {
        double length = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
        return length > 1e-12 && double.IsFinite(length) ? new RefitTurn(X / length, Y / length, Z / length, W / length) : None;
    }
}

/// <summary>
/// Where a piece lies on the board: a point <c>p</c> of the scan (in the
/// scan's own coordinates) lies at <c>Turn·p + Shift</c>. Every piece starts
/// at home (no turn, no shift), where the scan lies whole; pieces fit
/// together when they lie the same way.
/// </summary>
public sealed record RefitPose(RefitTurn Turn, double[] Shift)
{
    /// <summary>Where the scan lies whole.</summary>
    public static RefitPose Home => new(RefitTurn.None, new double[3]);

    /// <summary>Where a point of the scan lies on the board.</summary>
    public double[] Apply(double[] p)
    {
        double[] turned = Turn.Apply(p);
        return new[] { turned[0] + Shift[0], turned[1] + Shift[1], turned[2] + Shift[2] };
    }

    /// <summary>The same pose, with a shift of its own (so a change to one piece's never moves another's).</summary>
    public RefitPose Copy() => new(Turn, (double[])Shift.Clone());
}

/// <summary>
/// How a Refit puzzle is played: whether the pieces are also turned (or
/// only moved, keeping the scan's turn), and how near is near enough to
/// join (Close, Normal, Loose, as a study session's "near enough").
/// </summary>
public sealed record RefitRules(bool Turned, Nearness Near)
{
    /// <summary>
    /// For each "near enough": how far two mates' turns may differ, in
    /// degrees, and how far apart the two halves of the face they share may
    /// lie, as a share of the scan's size (Close 10° and 4 in a hundred,
    /// Normal 20° and 8, Loose 30° and 12; the degrees are a study
    /// session's "put it in position" right answers, S3-orient).
    /// </summary>
    public static (double Degrees, double Share) Within(Nearness near) => near switch
    {
        Nearness.Close => (10, 0.04),
        Nearness.Loose => (30, 0.12),
        _ => (20, 0.08),
    };

    /// <summary>The word kept for a "near enough" in refit.json: close, normal or loose.</summary>
    public static string Word(Nearness near) => near switch { Nearness.Close => "close", Nearness.Loose => "loose", _ => "normal" };

    /// <summary>A "near enough" from its word; Normal for one not known.</summary>
    public static Nearness FromWord(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "close" => Nearness.Close,
        "loose" => Nearness.Loose,
        _ => Nearness.Normal,
    };
}

/// <summary>A group of pieces that settled onto another when let go: the pieces, where they lay, where they settled, and the group (by its first piece) they settled onto.</summary>
public sealed record RefitSettled(IReadOnlyList<int> Pieces, RefitPose From, RefitPose To, int Onto);

/// <summary>What letting go of a piece (or matching two faces) did: each group that settled, in turn, and whether the puzzle is finished.</summary>
public sealed record RefitJoin(IReadOnlyList<RefitSettled> Settled, bool Finished);

/// <summary>How far apart two mates lie on the board: the angle between their turns and the distance between the two halves of the face they share (across the line of sight only, when one is given).</summary>
public readonly record struct RefitGap(double Degrees, double Distance);

/// <summary>
/// The Refit board (PC-2 of the plan for pieces and Refit): a scan's pieces
/// laid apart, each with its place and turn; which have joined (a group
/// moves as one); finished when all are one. Engine-free, so its rules are
/// tested without the window; the window (PC-5) moves pieces by the
/// pointer and the turning ball, and draws them where the board says.
///
/// <para>A piece joins a mate (a piece it was cut from: nothing else joins)
/// when their turns agree within the "near enough"'s degrees and the two
/// halves of the face they share lie within its share of the scan's size.
/// Measured <b>in space</b>, or <b>as seen</b>: across the line of sight,
/// the depth left out, so that a piece let go near its mate on the screen
/// travels along the line of sight and settles, and is never pushed in or
/// out. A piece that joins settles exactly: it takes its mate's place and
/// turn, and the two move as one from then on.</para>
/// </summary>
public sealed class RefitBoard
{
    /// <summary>Pieces are laid out at least this share of the scan's size apart: more than the loosest joining distance, so that none joins as the board starts.</summary>
    public const double RoomShare = 0.15;

    /// <summary>Mixed into the recipe's seed for laying out, so the board's numbers are not the ones the cuts were drawn with.</summary>
    public const int LayOutMix = 0x52454649;

    public PieceSet Set { get; }
    public RefitRules Rules { get; }
    public int Count => Set.Pieces.Count;
    /// <summary>The scan's middle (its surface's), in its own coordinates.</summary>
    public double[] Middle { get; }
    /// <summary>The scan's size: across a ball about its middle that holds every piece at home.</summary>
    public double Size { get; }
    /// <summary>Pieces let go after being moved (one for each time a piece is taken, moved and let go; each faces matched counts one too).</summary>
    public int Moves { get; private set; }
    /// <summary>Pieces let go after being turned.</summary>
    public int Turns { get; private set; }
    /// <summary>Hints asked for.</summary>
    public int Hints { get; private set; }

    private readonly RefitPose[] _pose;
    private readonly int[] _group;
    private bool _moved, _turned;

    public RefitBoard(PieceSet set, RefitRules rules)
    {
        if (set.Pieces.Count == 0) throw new ArgumentException("There are no pieces to lay out.", nameof(set));
        Set = set;
        Rules = rules;
        double total = set.Pieces.Sum(p => p.Area);
        double[] middle = new double[3];
        foreach (Piece piece in set.Pieces)
            for (int k = 0; k < 3; k++) middle[k] += total > 0 ? piece.Middle[k] * piece.Area / total : piece.Middle[k] / set.Pieces.Count;
        Middle = middle;
        Size = 2 * set.Pieces.Max(p => Length(Minus(p.Middle, middle)) + p.Reach);
        _pose = set.Pieces.Select(_ => RefitPose.Home).ToArray();
        _group = Enumerable.Range(0, set.Pieces.Count).ToArray();
    }

    /// <summary>Where a piece lies now.</summary>
    public RefitPose PoseOf(int piece) => _pose[piece];

    /// <summary>The group a piece is in, named by its first piece.</summary>
    public int GroupOf(int piece) => _group[piece];

    /// <summary>The pieces that move with a piece (itself included), in order.</summary>
    public IReadOnlyList<int> Together(int piece) => Enumerable.Range(0, Count).Where(i => _group[i] == _group[piece]).ToArray();

    /// <summary>How many groups there are: the pieces apart, counting each joined group once.</summary>
    public int Groups => _group.Distinct().Count();

    /// <summary>All the pieces are one.</summary>
    public bool Finished => Groups == 1;

    /// <summary>Where a piece's middle lies on the board.</summary>
    public double[] WhereIs(int piece) => _pose[piece].Apply(Set.Pieces[piece].Middle);

    /// <summary>The middle of a piece's group as it lies (its pieces' middles, by their areas): what the group turns about.</summary>
    public double[] MiddleOf(int piece)
    {
        IReadOnlyList<int> together = Together(piece);
        double area = together.Sum(i => Set.Pieces[i].Area);
        double[] middle = new double[3];
        foreach (int i in together)
        {
            double[] at = WhereIs(i);
            double weight = area > 0 ? Set.Pieces[i].Area / area : 1.0 / together.Count;
            for (int k = 0; k < 3; k++) middle[k] += at[k] * weight;
        }
        return middle;
    }

    /// <summary>A ball holding every piece as it lies, for framing the view: its middle and its radius.</summary>
    public (double[] Middle, double Radius) Spread()
    {
        double[] middle = new double[3];
        for (int i = 0; i < Count; i++)
        {
            double[] at = WhereIs(i);
            for (int k = 0; k < 3; k++) middle[k] += at[k] / Count;
        }
        double radius = Enumerable.Range(0, Count).Max(i => Length(Minus(WhereIs(i), middle)) + Set.Pieces[i].Reach);
        return (middle, radius);
    }

    /// <summary>
    /// Start the puzzle: every piece apart, the counts at nought, the pieces
    /// laid round a ring about the scan's middle, square to the line of
    /// sight, in an order and from a start drawn from the recipe's seed,
    /// none overlapping (by their reach) and at least <see cref="RoomShare"/>
    /// of the scan's size apart; turned at random when the pieces are also
    /// turned. The same set, rules, seed and view give the same board.
    /// </summary>
    public void LayOut(double[] sight, double[] up)
    {
        Moves = Turns = Hints = 0;
        _moved = _turned = false;
        for (int i = 0; i < Count; i++) _group[i] = i;
        (double[] across, double[] upward) = Square(sight, up);
        PieceRandom random = new(Set.Recipe.Seed ^ LayOutMix);
        int[] order = Enumerable.Range(0, Count).ToArray();
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = (int)(random.Next() * (i + 1));
            (order[i], order[j]) = (order[j], order[i]);
        }
        double start = random.Next() * 2 * Math.PI;
        double room = RoomShare * Size;
        double[] reach = order.Select(i => Set.Pieces[i].Reach).ToArray();
        double[] angle = new double[Count];
        double ring = 0;
        if (Count > 1)
        {
            // Each piece's share of the ring is its reach and half the room on either side.
            double whole = reach.Sum(r => r + room / 2);
            double at = start;
            for (int k = 0; k < Count; k++)
            {
                double span = 2 * Math.PI * (reach[k] + room / 2) / whole;
                angle[k] = at + span / 2;
                at += span;
            }
            for (int k = 0; k < Count; k++)
            {
                int next = (k + 1) % Count;
                double between = Math.Abs(angle[next] - angle[k]);
                if (between > Math.PI) between = 2 * Math.PI - between;
                ring = Math.Max(ring, (reach[k] + reach[next] + room) / (2 * Math.Sin(between / 2)));
            }
            // Pieces not side by side on the ring are farther apart; this makes sure of it.
            for (int tries = 0; tries < 200 && !Clear(angle, reach, ring, room); tries++) ring *= 1.05;
        }
        for (int k = 0; k < Count; k++)
        {
            int piece = order[k];
            double[] goal = new double[3];
            for (int c = 0; c < 3; c++)
                goal[c] = Middle[c] + ring * (Math.Cos(angle[k]) * across[c] + Math.Sin(angle[k]) * upward[c]);
            _pose[piece] = Placed(Set.Pieces[piece].Middle, Rules.Turned ? RefitTurn.Drawn(random) : RefitTurn.None, goal);
        }
    }

    /// <summary>Move a piece and every piece joined to it.</summary>
    public void MoveBy(int piece, double[] by)
    {
        foreach (int i in Together(piece))
            _pose[i] = new RefitPose(_pose[i].Turn, new[] { _pose[i].Shift[0] + by[0], _pose[i].Shift[1] + by[1], _pose[i].Shift[2] + by[2] });
        if (by[0] != 0 || by[1] != 0 || by[2] != 0) _moved = true;
    }

    /// <summary>Turn a piece and every piece joined to it, about their middle as they lie. Refused (false) when the pieces are only moved.</summary>
    public bool TurnBy(int piece, RefitTurn turn)
    {
        if (!Rules.Turned) return false;
        double[] about = MiddleOf(piece);
        foreach (int i in Together(piece))
        {
            double[] shift = turn.Apply(Minus(_pose[i].Shift, about));
            _pose[i] = new RefitPose(_pose[i].Turn.Then(turn), new[] { shift[0] + about[0], shift[1] + about[1], shift[2] + about[2] });
        }
        if (turn.DegreesTo(RefitTurn.None) > 0) _turned = true;
        return true;
    }

    /// <summary>
    /// Let go of a piece: a move is counted if it was moved since it was
    /// last let go, and a turn if it was turned; then, if a mate of its
    /// group lies near enough (as seen along <paramref name="sight"/>, or in
    /// space when none is given), its group settles onto the nearest, and
    /// any other group then near enough to the joined one settles onto it in
    /// turn. Null when nothing joined.
    /// </summary>
    public RefitJoin? LetGo(int piece, double[]? sight)
    {
        if (_moved) Moves++;
        if (_turned) Turns++;
        _moved = _turned = false;
        double[]? seen = sight == null ? null : Unit(sight);
        PieceMate? nearest = null;
        double best = double.MaxValue;
        foreach (PieceMate mate in Set.Mates)
        {
            bool aMoving = _group[mate.A] == _group[piece], bMoving = _group[mate.B] == _group[piece];
            if (aMoving == bMoving || !IsNear(mate, seen)) continue;
            double distance = GapOf(mate, seen).Distance;
            if (distance < best) { best = distance; nearest = mate; }
        }
        if (nearest == null) return null;
        List<RefitSettled> settled = new();
        int onto = _group[nearest.A] == _group[piece] ? nearest.B : nearest.A;
        settled.Add(SettleOnto(piece, onto));
        settled.AddRange(SettleOthers(piece, seen));
        return new RefitJoin(settled, Finished);
    }

    /// <summary>
    /// Match the faces, the easier way to refit: a cut face of one piece,
    /// then the face it was cut from. Right (the same cut, and the other
    /// piece across it), and the first piece's group travels into place on
    /// the second's, with any other group then lying in place joining too;
    /// wrong, and nothing moves (null). Either way it counts as a move.
    /// </summary>
    public RefitJoin? MatchFaces(int piece, int face, int other, int otherFace)
    {
        Moves++;
        _moved = _turned = false;
        if (_group[piece] == _group[other]) return null;
        IReadOnlyList<PieceFace> faces = Set.Pieces[piece].Faces, others = Set.Pieces[other].Faces;
        if (face < 0 || face >= faces.Count || otherFace < 0 || otherFace >= others.Count) return null;
        if (faces[face].Plane != others[otherFace].Plane || !faces[face].Mates.Contains(other)) return null;
        List<RefitSettled> settled = new() { SettleOnto(piece, other) };
        settled.AddRange(SettleOthers(piece, null));
        return new RefitJoin(settled, Finished);
    }

    /// <summary>Count a hint (the whole scan shown faintly for a few seconds; the window shows it).</summary>
    public void Hint() => Hints++;

    /// <summary>How far apart two mates lie: their turns' angle, and the distance between the two halves of their shared face (across the line of sight when one is given).</summary>
    public RefitGap GapOf(PieceMate mate, double[]? sight)
    {
        double degrees = _pose[mate.A].Turn.DegreesTo(_pose[mate.B].Turn);
        double[] apart = Minus(_pose[mate.B].Apply(mate.Middle), _pose[mate.A].Apply(mate.Middle));
        if (sight != null)
        {
            double[] s = Unit(sight);
            double depth = Dot(apart, s);
            for (int k = 0; k < 3; k++) apart[k] -= depth * s[k];
        }
        return new RefitGap(degrees, Length(apart));
    }

    /// <summary>Two mates in different groups lie near enough to join, by the rules' "near enough".</summary>
    public bool IsNear(PieceMate mate, double[]? sight)
    {
        if (_group[mate.A] == _group[mate.B]) return false;
        (double degrees, double share) = RefitRules.Within(Rules.Near);
        RefitGap gap = GapOf(mate, sight);
        return gap.Degrees <= degrees && gap.Distance <= share * Size;
    }

    /// <summary>The result as it stands, with the time the window kept (in seconds).</summary>
    public RefitResult Result(double seconds, DateTimeOffset when) => new(
        Set.Recipe.Scan, Set.Recipe.Way, Set.Recipe.Wanted, Rules.Turned, Rules.Near,
        new RefitScore { Seconds = Math.Max(0, seconds), Moves = Moves, Turns = Turns, Hints = Hints, Seed = Set.Recipe.Seed, Draw = Set.Recipe.Draw, When = when },
        Finished);

    // ---- Inside ---------------------------------------------------------------------

    private RefitSettled SettleOnto(int piece, int onto)
    {
        int[] moving = Together(piece).ToArray();
        RefitPose from = _pose[piece].Copy(), to = _pose[onto].Copy();
        int group = Math.Min(_group[piece], _group[onto]);
        int ontoGroup = _group[onto], movingGroup = _group[piece];
        foreach (int i in moving) _pose[i] = to.Copy();
        for (int i = 0; i < Count; i++)
            if (_group[i] == ontoGroup || _group[i] == movingGroup) _group[i] = group;
        return new RefitSettled(moving, from, to, ontoGroup);
    }

    /// <summary>Other groups lying near enough to a group that has just grown settle onto it, one by one, until none is left near.</summary>
    private List<RefitSettled> SettleOthers(int piece, double[]? sight)
    {
        List<RefitSettled> settled = new();
        while (true)
        {
            PieceMate? next = Set.Mates.FirstOrDefault(m =>
                (_group[m.A] == _group[piece]) != (_group[m.B] == _group[piece]) && IsNear(m, sight));
            if (next == null) return settled;
            int other = _group[next.A] == _group[piece] ? next.B : next.A;
            settled.Add(SettleOnto(other, piece));
        }
    }

    private static RefitPose Placed(double[] middle, RefitTurn turn, double[] goal)
    {
        double[] turned = turn.Apply(middle);
        return new RefitPose(turn, new[] { goal[0] - turned[0], goal[1] - turned[1], goal[2] - turned[2] });
    }

    /// <summary>Every two pieces on the ring at least their reaches and the room apart.</summary>
    private static bool Clear(double[] angle, double[] reach, double ring, double room)
    {
        for (int a = 0; a < angle.Length; a++)
            for (int b = a + 1; b < angle.Length; b++)
            {
                double dx = ring * (Math.Cos(angle[a]) - Math.Cos(angle[b])), dy = ring * (Math.Sin(angle[a]) - Math.Sin(angle[b]));
                if (Math.Sqrt(dx * dx + dy * dy) < reach[a] + reach[b] + room - 1e-9 * (1 + ring)) return false;
            }
        return true;
    }

    /// <summary>Two directions square to the line of sight and to each other: across the screen, and up it.</summary>
    private static (double[] Across, double[] Up) Square(double[] sight, double[] up)
    {
        double[] s = Unit(sight);
        double[] u = Minus(up, Scale(s, Dot(up, s)));
        if (Length(u) < 1e-9)
        {
            double[] other = Math.Abs(s[2]) < 0.9 ? new double[] { 0, 0, 1 } : new double[] { 1, 0, 0 };
            u = Minus(other, Scale(s, Dot(other, s)));
        }
        u = Unit(u);
        double[] across = Cross(s, u);
        return (across, u);
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    private static double Length(double[] a) => Math.Sqrt(Dot(a, a));
    private static double[] Minus(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    private static double[] Scale(double[] a, double s) => new[] { a[0] * s, a[1] * s, a[2] * s };
    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

    private static double[] Unit(double[] a)
    {
        double length = Length(a);
        if (!(length > 0) || double.IsInfinity(length)) throw new ArgumentException("A line of sight needs a direction.");
        return new[] { a[0] / length, a[1] / length, a[2] / length };
    }
}
