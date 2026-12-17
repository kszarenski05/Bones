// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core.Pieces;

/// <summary>The ways a scan can be cut into pieces for practice.</summary>
public static class PieceWay
{
    /// <summary>Flat cuts across the scan's length, each tilted a little, that never cross inside the scan (PC-1).</summary>
    public const string AcrossLength = "across";

    public static bool IsKnown(string? way) => way == AcrossLength;
}

/// <summary>
/// One flat cut through a scan: the plane square to <see cref="Normal"/>
/// (one long), <see cref="At"/> along it, in the scan's own coordinates
/// (millimetres). A point with <see cref="Beyond"/> of 0 or more lies beyond
/// it (on it counts as beyond).
/// </summary>
public sealed class PiecePlane
{
    public double[] Normal { get; }
    public double At { get; }

    public PiecePlane(double[] normal, double at)
    {
        double length = Math.Sqrt(normal[0] * normal[0] + normal[1] * normal[1] + normal[2] * normal[2]);
        if (!(length > 0) || double.IsInfinity(length)) throw new ArgumentException("A cut needs a direction.", nameof(normal));
        Normal = new[] { normal[0] / length, normal[1] / length, normal[2] / length };
        At = at / length;
    }

    /// <summary>How far beyond the plane a point lies (negative before it).</summary>
    public double Beyond(double x, double y, double z) => Normal[0] * x + Normal[1] * y + Normal[2] * z - At;

    /// <summary>"x y z at", for a record or a test.</summary>
    public string ToWord() => string.Join(" ", new[] { Normal[0], Normal[1], Normal[2], At }.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));

    public override string ToString() => ToWord();
}

/// <summary>
/// How a scan is cut into pieces: which scan, the way, how many pieces are
/// wanted, the seed the cuts were drawn from and which draw from that seed
/// gave them, and the planes they came to. The same scan, way, number and
/// seed give the same planes on every computer: they are drawn with a
/// random-number routine of the recipe's own (not the system's) and
/// worked out with nothing but adding, multiplying, dividing and square
/// roots, which every computer does alike.
/// </summary>
public sealed class PieceRecipe
{
    /// <summary>The fewest and most pieces a scan is cut into.</summary>
    public const int FewestPieces = 2, MostPieces = 8;
    /// <summary>A draw that leaves a piece with less of the scan's surface than this share is thrown away and the next drawn.</summary>
    public const double LeastShare = 0.04;
    /// <summary>How far a cut across the length may lean from square to the length: tan 15°.</summary>
    public const double MostLean = 0.2679491924311227;
    /// <summary>How far each cut may stray from its even place along the length, as a share of one piece's length.</summary>
    public const double MostStray = 0.25;
    /// <summary>The least room between two cuts anywhere in the scan's box, as a share of one piece's length.</summary>
    public const double LeastRoom = 0.1;

    public string Scan { get; }
    public string Way { get; }
    public int Wanted { get; }
    public int Seed { get; }
    /// <summary>Which draw from the seed gave these planes, counted from 1.</summary>
    public int Draw { get; }
    /// <summary>The cuts, in order along the way: each one's normal points toward the next.</summary>
    public IReadOnlyList<PiecePlane> Planes { get; }

    public PieceRecipe(string scan, string way, int wanted, int seed, int draw, IReadOnlyList<PiecePlane> planes)
    {
        Scan = scan;
        Way = way;
        Wanted = wanted;
        Seed = seed;
        Draw = draw;
        Planes = planes;
    }

    /// <summary>A recipe of given planes, for a test or for cuts placed by other means.</summary>
    public static PieceRecipe Of(string scan, params PiecePlane[] planes) => new(scan, "given", planes.Length + 1, 0, 0, planes);

    /// <summary>
    /// The recipes for cutting a scan across its length into
    /// <paramref name="wanted"/> pieces, draw by draw from the seed: planes
    /// square to the scan's long axis (<see cref="SectionCutter.LongAxis"/>)
    /// at even places along it, each strayed and tilted a little, and never
    /// crossing inside the box the scan fills along its long axis and two
    /// directions square to it (a draw whose planes would is passed over,
    /// though it counts as a draw). Whether a draw leaves a piece too small
    /// is for the cutter to tell (<see cref="PieceCutter.Draw"/>).
    /// </summary>
    public static IEnumerable<PieceRecipe> AcrossTheLength(SectionCutter shape, string scan, int wanted, int seed, int draws)
    {
        if (wanted < FewestPieces || wanted > MostPieces) throw new ArgumentOutOfRangeException(nameof(wanted));
        if (shape.PointCount == 0) yield break;
        double[] axis = shape.LongAxis();
        (double[] u, double[] v) = SectionCutter.InPlane(axis);
        (double low, double high) = shape.Extent(axis);
        (double uLow, double uHigh) = shape.Extent(u);
        (double vLow, double vHigh) = shape.Extent(v);
        double[] middle = shape.Middle;
        double middleAlong = Dot(middle, axis);
        double stretch = (high - low) / wanted;
        if (!(stretch > 0)) yield break;
        double[][] corners =
        {
            Add(Scale(u, uLow), Scale(v, vLow)), Add(Scale(u, uHigh), Scale(v, vLow)),
            Add(Scale(u, uLow), Scale(v, vHigh)), Add(Scale(u, uHigh), Scale(v, vHigh)),
        };
        PieceRandom random = new(seed);
        for (int draw = 1; draw <= draws; draw++)
        {
            PiecePlane[] planes = new PiecePlane[wanted - 1];
            for (int i = 0; i < planes.Length; i++)
            {
                double along = low + stretch * (i + 1) + (random.Next() * 2 - 1) * MostStray * stretch;
                // A lean in a direction chosen evenly round the length: a spot in a disc, found by trying spots in its square.
                double x, y;
                do { x = random.Next() * 2 - 1; y = random.Next() * 2 - 1; } while (x * x + y * y > 1);
                double[] normal = Add(axis, Add(Scale(u, x * MostLean), Scale(v, y * MostLean)));
                double[] through = Add(middle, Scale(axis, along - middleAlong));
                double length = Math.Sqrt(Dot(normal, normal));
                normal = Scale(normal, 1 / length);
                planes[i] = new PiecePlane(normal, Dot(normal, through));
            }
            if (!Apart(planes, axis, corners, LeastRoom * stretch)) continue;
            yield return new PieceRecipe(scan, PieceWay.AcrossLength, wanted, seed, draw, planes);
        }
    }

    /// <summary>
    /// True when, along every line parallel to the long axis through the
    /// scan's box, each plane is met at least <paramref name="room"/> after
    /// the one before. Where a plane is met along such a line changes evenly
    /// across the box, so the box's four long edges settle it.
    /// </summary>
    private static bool Apart(PiecePlane[] planes, double[] axis, double[][] corners, double room)
    {
        foreach (PiecePlane plane in planes)
            if (Dot(plane.Normal, axis) <= 0) return false;
        for (int i = 0; i + 1 < planes.Length; i++)
            foreach (double[] corner in corners)
            {
                double first = (planes[i].At - Dot(planes[i].Normal, corner)) / Dot(planes[i].Normal, axis);
                double second = (planes[i + 1].At - Dot(planes[i + 1].Normal, corner)) / Dot(planes[i + 1].Normal, axis);
                if (second - first < room) return false;
            }
        return true;
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    private static double[] Add(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
    private static double[] Scale(double[] a, double s) => new[] { a[0] * s, a[1] * s, a[2] * s };
}

/// <summary>
/// The recipes' own random numbers (SplitMix64): the same seed gives the
/// same numbers on every computer and in every version of the runtime.
/// </summary>
public sealed class PieceRandom
{
    private ulong _state;

    public PieceRandom(int seed) => _state = 0x9E3779B97F4A7C15UL ^ (ulong)(uint)seed;

    /// <summary>The next whole number.</summary>
    public ulong NextBits()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>The next number from 0 up to (not including) 1.</summary>
    public double Next() => (NextBits() >> 11) * (1.0 / (1UL << 53));
}
