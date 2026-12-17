// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;

namespace Bones.Core.Study;

/// <summary>How a question's scan is first shown (S1's "each scan from").</summary>
public sealed class StartSpec
{
    public StartView Way { get; init; } = StartView.Start;
    /// <summary>For a named view: the direction the view looks from (anterior …).</summary>
    public BodyDirection? Named { get; init; }
    /// <summary>For any angle: a unit vector in the scan's own coordinates, from its middle toward the viewer.</summary>
    public double[] Direction { get; init; } = Array.Empty<double>();
    /// <summary>For any angle: how far the view is rolled about that direction, in degrees.</summary>
    public double Roll { get; init; }
}

/// <summary>
/// A close view of one part of a scan (S1's "which bone is this part of?"):
/// the view looks from <see cref="Direction"/> (a unit vector in the scan's
/// own coordinates, from its middle toward the viewer) at the outermost spot
/// of the scan that way (<see cref="StudyViews.SpotOn"/>), showing a disc
/// <see cref="Share"/> of the scan's length across.
/// </summary>
public sealed class PartView
{
    public double[] Direction { get; init; } = Array.Empty<double>();
    /// <summary>The part of the scan in view, as a share of its length (the diagonal of its bounds).</summary>
    public double Share { get; init; }
    public PartCloseness Closeness { get; init; }
}

/// <summary>
/// A section through a scan for S1's "which bone is this section from?":
/// which way it is cut and where, as a share of the scan's extent that way.
/// The plane itself is made from the scan's shape by <see cref="StudyViews.PlaneFor"/>.
/// </summary>
public sealed class SectionCut
{
    public CutWay Way { get; init; }
    /// <summary>For lengthwise: 1 for the scan's breadth axis, 2 for its depth axis. For any: unused.</summary>
    public int Axis { get; init; }
    /// <summary>For any: the plane's direction, a unit vector in the scan's own coordinates.</summary>
    public double[] Direction { get; init; } = Array.Empty<double>();
    /// <summary>Where the cut lies along its direction, from 0 at one end of the scan to 1 at the other.</summary>
    public double At { get; init; } = 0.5;
}

/// <summary>
/// A piece of a scan for "which bone is this piece from?" (pieces and
/// Refit, PC-3): the recipe it is cut by (the way, how many pieces, the
/// seed) and which piece is shown. The planes themselves are drawn from the
/// scan's shape by <see cref="Bones.Core.Pieces.PieceCutter.Draw"/>, the same on every
/// computer for the same scan, way, number and seed, so this is all a
/// question, a study log's line or "Show it" needs to make the same piece
/// again.
/// </summary>
public sealed class PieceView
{
    /// <summary>The way the scan is cut (<see cref="Bones.Core.Pieces.PieceWay"/>).</summary>
    public string Way { get; init; } = Bones.Core.Pieces.PieceWay.AcrossLength;
    /// <summary>How many pieces the scan is cut into (2 to 8).</summary>
    public int Pieces { get; init; } = StudyViews.PiecesAtFirst;
    /// <summary>The seed the cuts are drawn from.</summary>
    public int Seed { get; init; }
    /// <summary>
    /// Which piece is shown, counted from 0 in the cut's own order (along the
    /// way the scan was cut): always below <see cref="Pieces"/>, so that it
    /// names a piece however the cut falls (a bone that curves back across a
    /// cut can give more pieces than wanted, never fewer).
    /// </summary>
    public int Number { get; init; }

    /// <summary>The recipe as one word for a record: "across 3 12345" (the way, how many pieces, the seed).</summary>
    public string ToWord() => $"{Way} {Pieces.ToString(System.Globalization.CultureInfo.InvariantCulture)} {Seed.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>A piece from a recipe's word (<see cref="ToWord"/>) and its number counted from 0; null when the word is not one.</summary>
    public static PieceView? FromWord(string word, int number)
    {
        string[] parts = (word ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !Bones.Core.Pieces.PieceWay.IsKnown(parts[0])
            || !int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int pieces)
            || !int.TryParse(parts[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int seed)
            || pieces < Bones.Core.Pieces.PieceRecipe.FewestPieces || pieces > Bones.Core.Pieces.PieceRecipe.MostPieces || number < 0 || number >= pieces) return null;
        return new PieceView { Way = parts[0], Pieces = pieces, Seed = seed, Number = number };
    }
}

/// <summary>The views a study question is shown from, chosen at random but kept engine-free, so that they are the same on any machine for the same seed.</summary>
public static class StudyViews
{
    /// <summary>How much of a scan a close view shows: "close up" a third of its length, "very close" a sixth.</summary>
    public static double ShareOf(PartCloseness closeness) => closeness == PartCloseness.VeryClose ? 1.0 / 6 : 1.0 / 3;

    /// <summary>How near a click must be to a feature, as a share of the scan's size: close, normal (as before, <see cref="StudyHit.ToleranceShare"/>) or loose.</summary>
    public static double ToleranceOf(Nearness near) => near switch
    {
        Nearness.Close => 0.05,
        Nearness.Loose => 0.12,
        _ => StudyHit.ToleranceShare,
    };

    /// <summary>A direction picked evenly from all round.</summary>
    public static double[] AnyDirection(Random random)
    {
        double z = random.NextDouble() * 2 - 1;
        double angle = random.NextDouble() * Math.PI * 2;
        double r = Math.Sqrt(Math.Max(0, 1 - z * z));
        return new[] { r * Math.Cos(angle), r * Math.Sin(angle), z };
    }

    /// <summary>How a scan is first shown. A named view needs the scan's set-up; without it the scan starts as it opens.</summary>
    public static StartSpec StartFor(StartView way, bool setUp, Random random) => way switch
    {
        StartView.NamedView when setUp => new StartSpec { Way = way, Named = (BodyDirection)random.Next(6) },
        StartView.AnyAngle => new StartSpec { Way = way, Direction = AnyDirection(random), Roll = Math.Round(random.NextDouble() * 360, 1) % 360 },
        _ => new StartSpec { Way = StartView.Start },
    };

    public static PartView PartFor(PartCloseness closeness, Random random) =>
        new() { Direction = AnyDirection(random), Share = ShareOf(closeness), Closeness = closeness };

    /// <summary>
    /// Where to cut: across the length anywhere from a quarter to three
    /// quarters along it; lengthwise or any way, through the middle part (from
    /// two fifths to three fifths), so that the cut face is large enough to tell.
    /// </summary>
    /// <summary>How many pieces a scan is cut into for a piece question until the person says otherwise (PC-3; page N1 shows the choice).</summary>
    public const int PiecesAtFirst = 3;

    /// <summary>
    /// A piece for "which bone is this piece from?": the scan cut the way and
    /// into as many pieces as chosen, from a seed drawn here (1 or more), and
    /// one of the pieces drawn evenly.
    /// </summary>
    public static PieceView PieceFor(KindChoice choice, Random random)
    {
        int pieces = Math.Clamp(choice.PieceCount, Bones.Core.Pieces.PieceRecipe.FewestPieces, Bones.Core.Pieces.PieceRecipe.MostPieces);
        string way = Bones.Core.Pieces.PieceWay.IsKnown(choice.PieceCut) ? choice.PieceCut : Bones.Core.Pieces.PieceWay.AcrossLength;
        int seed = random.Next(1, int.MaxValue);
        return new PieceView { Way = way, Pieces = pieces, Seed = seed, Number = random.Next(pieces) };
    }

    public static SectionCut CutFor(CutWay way, Random random) => way switch
    {
        CutWay.Lengthwise => new SectionCut { Way = way, Axis = 1 + random.Next(2), At = Math.Round(0.4 + random.NextDouble() * 0.2, 3) },
        CutWay.Any => new SectionCut { Way = way, Direction = AnyDirection(random), At = Math.Round(0.4 + random.NextDouble() * 0.2, 3) },
        _ => new SectionCut { Way = CutWay.Across, At = Math.Round(0.25 + random.NextDouble() * 0.5, 3) },
    };

    /// <summary>
    /// The section plane for a cut, from the scan's principal axes (its length
    /// first, <see cref="PrincipalAxes.Of"/>) and a way of measuring how far
    /// the scan reaches along a direction (low and high, in the scan's units).
    /// Across: square to the length (<see cref="SectionKind.AcrossLength"/>).
    /// Lengthwise: square to the breadth or the depth, so the length lies in
    /// the cut. Any: the cut's own direction. None when the scan has no extent.
    /// </summary>
    public static SectionPlane? PlaneFor(SectionCut cut, double[][] axes, Func<double[], (double Low, double High)> extent)
    {
        double[] axis = cut.Way switch
        {
            CutWay.Lengthwise => axes[Math.Clamp(cut.Axis, 1, 2)],
            CutWay.Any when cut.Direction.Length == 3 => cut.Direction,
            _ => axes[0],
        };
        string kind = cut.Way == CutWay.Across ? SectionKind.AcrossLength : SectionKind.Free;
        if (SectionPlane.Of(kind, axis, 0) is not { } unplaced) return null;
        (double low, double high) = extent(unplaced.Axis);
        if (!(high > low)) return null;
        return unplaced.MovedTo(low + (high - low) * Math.Clamp(cut.At, 0, 1));
    }

    /// <summary>The scan's reach along a direction, from its points (x, y, z in a row): the least and greatest of each point's distance along it.</summary>
    public static (double Low, double High) Extent(float[] xyz, double[] direction)
    {
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        for (int i = 0; i + 2 < xyz.Length; i += 3)
        {
            double along = xyz[i] * direction[0] + xyz[i + 1] * direction[1] + xyz[i + 2] * direction[2];
            if (along < low) low = along;
            if (along > high) high = along;
        }
        return (low, high);
    }

    /// <summary>
    /// The spot a close view looks at: of the scan's points, the one furthest
    /// out in the view's direction from the scan's middle, which is on the
    /// outside and faces the viewer. -1 when the scan has no points.
    /// </summary>
    public static int SpotOn(float[] xyz, double[] middle, double[] direction)
    {
        int best = -1;
        double most = double.NegativeInfinity;
        for (int i = 0; i + 2 < xyz.Length; i += 3)
        {
            double along = (xyz[i] - middle[0]) * direction[0] + (xyz[i + 1] - middle[1]) * direction[1] + (xyz[i + 2] - middle[2]) * direction[2];
            if (along > most) { most = along; best = i / 3; }
        }
        return best;
    }
}
