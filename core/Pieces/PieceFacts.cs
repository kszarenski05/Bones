// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Pieces;

/// <summary>A landmark of the names catalogue lying on a piece, from the scan's marks: the mark standing for it, and whether all of that mark lies on this piece or only part of it.</summary>
public sealed record PieceLandmark(string Landmark, string Mark, bool Whole);

/// <summary>
/// What is known of one piece cut from a scan (pieces and Refit, PC-3;
/// docs/PIECES-AND-SLICE-PLAN.md 3.2): which landmarks of the catalogue lie
/// on it, from the scan's own marks; which end of the bone it holds, from
/// the scan's set-up and the bone's ends in bones.json; and how telling it
/// is, for easier or harder pieces. Nothing here changes the scan or its
/// marks.
/// </summary>
public sealed class PieceFacts
{
    /// <summary>How many of the bone's landmarks on a piece make it as telling as landmarks can (three: a head, a neck and a tubercle).</summary>
    public const int LandmarksForFull = 3;
    /// <summary>The weights of what makes a piece telling: its size, its landmarks and an end of the bone.</summary>
    public const double ShareWeight = 2, LandmarksWeight = 2, EndWeight = 1;

    /// <summary>The piece's number in its set (<see cref="Piece.Number"/>).</summary>
    public int Piece { get; init; }
    /// <summary>Its share of the scan's surface.</summary>
    public double Share { get; init; }
    /// <summary>The catalogue's landmarks lying on it, each once, in the order of the scan's marks.</summary>
    public IReadOnlyList<PieceLandmark> Landmarks { get; init; } = Array.Empty<PieceLandmark>();
    /// <summary>Whether the scan has any mark standing for a landmark at all: without one, a piece with none says nothing.</summary>
    public bool MarksKnown { get; init; }
    /// <summary>Whether which end it holds is known: the bone has its ends in bones.json and the scan's views are set up.</summary>
    public bool EndsKnown { get; init; }
    /// <summary>The ends of the bone it holds, by name ("proximal"): none for a piece from between them, both for a piece holding the whole length. Empty when not known.</summary>
    public IReadOnlyList<string> Ends { get; init; } = Array.Empty<string>();
    /// <summary>How telling it is, from 0 to 1 (<see cref="TellingOf"/>).</summary>
    public double Telling { get; init; }

    /// <summary>Which end it holds, in words: "the proximal end", "between the ends", "both ends"; empty when not known.</summary>
    public string EndWords => !EndsKnown ? "" : Ends.Count switch
    {
        0 => "between the ends",
        1 => $"the {Ends[0]} end",
        _ => "both ends",
    };

    /// <summary>
    /// How telling a piece is, from 0 to 1: its size against the largest
    /// piece's, how many of the bone's landmarks lie on it (up to
    /// <see cref="LandmarksForFull"/>), and whether it holds an end of the
    /// bone, weighed <see cref="ShareWeight"/>, <see cref="LandmarksWeight"/>
    /// and <see cref="EndWeight"/>. What is not known (no marks on the scan;
    /// no ends or no set-up) is left out of the weighing, not counted as
    /// nothing.
    /// </summary>
    public static double TellingOf(double share, double largestShare, int landmarks, bool marksKnown, bool holdsAnEnd, bool endsKnown)
    {
        double sum = ShareWeight * (largestShare > 0 ? Math.Clamp(share / largestShare, 0, 1) : 0), weights = ShareWeight;
        if (marksKnown)
        {
            sum += LandmarksWeight * Math.Min(1.0, landmarks / (double)LandmarksForFull);
            weights += LandmarksWeight;
        }
        if (endsKnown)
        {
            sum += holdsAnEnd ? EndWeight : 0;
            weights += EndWeight;
        }
        return sum / weights;
    }

    /// <summary>The pieces, the most telling first (the larger first when as telling): easier pieces before harder ones.</summary>
    public static List<PieceFacts> MostTellingFirst(IEnumerable<PieceFacts> pieces) =>
        pieces.OrderByDescending(p => Math.Round(p.Telling, 9)).ThenByDescending(p => p.Share).ThenBy(p => p.Piece).ToList();

    /// <summary>
    /// What is known of every piece of a set: the landmarks on each from the
    /// scan's marks that stand for a catalogue landmark of the bone (points,
    /// lines, round areas and paint; never a measurement), a mark lying on a
    /// piece where its points do (a point, a line's points, an area's middle
    /// and edge, paint's painted points: each on the piece holding the
    /// scan's point nearest it, or, for paint, that point itself); the ends,
    /// when the bone has them and the scan's views are set up
    /// (<paramref name="orientation"/>): the piece holding the scan's point
    /// farthest toward the first end's direction holds the first end, the
    /// one holding the point farthest the other way the second; and how
    /// telling each is.
    /// </summary>
    public static List<PieceFacts> Of(ContentPack pack, Bone bone, PieceCutter cutter, PieceSet set, IEnumerable<Annotation> marks, ModelOrientation? orientation)
    {
        int[] pieceOf = PieceOfPoint(cutter, set);
        List<int> placed = Enumerable.Range(0, pieceOf.Length).Where(p => pieceOf[p] >= 0).ToList();

        // ---- The landmarks on each piece.
        List<PieceLandmark>[] onPiece = set.Pieces.Select(_ => new List<PieceLandmark>()).ToArray();
        bool marksKnown = false;
        foreach (Annotation mark in marks)
        {
            string landmark = LandmarkChecklist.LandmarkOfMark(pack, bone, mark);
            if (landmark.Length == 0) continue;
            marksKnown = true;
            HashSet<int> pieces = PiecesOfMark(mark, cutter, pieceOf, placed);
            foreach (int piece in pieces)
            {
                List<PieceLandmark> list = onPiece[piece];
                int already = list.FindIndex(l => l.Landmark == landmark);
                PieceLandmark entry = new(landmark, mark.Id, pieces.Count == 1);
                if (already < 0) list.Add(entry);
                else if (entry.Whole && !list[already].Whole) list[already] = entry;
            }
        }

        // ---- Which end each holds.
        bool endsKnown = false;
        int firstEnd = -1, secondEnd = -1;
        if (bone.Ends is { Direction: { } toward } && orientation != null && placed.Count > 0)
        {
            double[] way = AnatomicalFrame.DirectionOf(orientation, toward);
            double most = double.NegativeInfinity, least = double.PositiveInfinity;
            foreach (int point in placed)
            {
                double[] at = cutter.PointAt(point);
                double along = at[0] * way[0] + at[1] * way[1] + at[2] * way[2];
                if (along > most) { most = along; firstEnd = pieceOf[point]; }
                if (along < least) { least = along; secondEnd = pieceOf[point]; }
            }
            endsKnown = true;
        }

        double largest = set.Pieces.Count == 0 ? 0 : set.Pieces.Max(p => p.Share);
        List<PieceFacts> facts = new();
        for (int i = 0; i < set.Pieces.Count; i++)
        {
            List<string> ends = new();
            if (endsKnown && i == firstEnd) ends.Add(bone.Ends!.First.Trim());
            if (endsKnown && i == secondEnd) ends.Add(bone.Ends!.Second.Trim());
            facts.Add(new PieceFacts
            {
                Piece = set.Pieces[i].Number,
                Share = set.Pieces[i].Share,
                Landmarks = onPiece[i],
                MarksKnown = marksKnown,
                EndsKnown = endsKnown,
                Ends = ends,
                Telling = TellingOf(set.Pieces[i].Share, largest, onPiece[i].Count, marksKnown, ends.Count > 0, endsKnown),
            });
        }
        return facts;
    }

    /// <summary>For each of the scan's points, the piece (its place in the set's list) that holds it: through a whole triangle or as a corner of a divided one; -1 for a point no triangle uses. A point lying on a cut goes to the first piece found holding it.</summary>
    internal static int[] PieceOfPoint(PieceCutter cutter, PieceSet set)
    {
        int[] pieceOf = Enumerable.Repeat(-1, cutter.PointCount).ToArray();
        for (int i = 0; i < set.Pieces.Count; i++)
        {
            Piece piece = set.Pieces[i];
            foreach (int triangle in piece.Whole)
            {
                (int a, int b, int c) = cutter.CornersOf(triangle);
                if (pieceOf[a] < 0) pieceOf[a] = i;
                if (pieceOf[b] < 0) pieceOf[b] = i;
                if (pieceOf[c] < 0) pieceOf[c] = i;
            }
            foreach (int corner in piece.Corners)
                if (corner < set.PointCount && pieceOf[corner] < 0) pieceOf[corner] = i;
        }
        return pieceOf;
    }

    /// <summary>The pieces a mark lies on: where its points are (paint by its painted points, when it was painted on this surface; the rest by the scan's point nearest each of its places).</summary>
    private static HashSet<int> PiecesOfMark(Annotation mark, PieceCutter cutter, int[] pieceOf, List<int> placed)
    {
        HashSet<int> pieces = new();
        if (mark.Kind == AnnotationKind.Brush)
        {
            // Paint is kept against the points of the surface it was painted on: the cutter's own, or finer ones (SurfaceGraph.ForMarks), each on the piece of the scan's point nearest it.
            if (mark.PaintedOf != cutter.PointCount)
            {
                if (cutter.Marks?.PaintOf(mark) is not { } fine) return pieces;
                foreach (double[] at in fine.Select(cutter.Marks.PositionOf))
                    if (cutter.Marks.OfScan.NearestPoint(at[0], at[1], at[2]) is >= 0 and int near && pieceOf[near] >= 0) pieces.Add(pieceOf[near]);
                return pieces;
            }
            for (int r = 0; r + 1 < mark.Painted.Count; r += 2)
                for (int p = mark.Painted[r]; p < mark.Painted[r] + mark.Painted[r + 1] && p < pieceOf.Length; p++)
                    if (p >= 0 && pieceOf[p] >= 0) pieces.Add(pieceOf[p]);
            return pieces;
        }
        List<double[]> places = new();
        if (mark.Kind == AnnotationKind.Line && mark.Path.Count > 0) places.AddRange(mark.Path);
        else
        {
            places.Add(mark.Start);
            if (mark.Kind is AnnotationKind.Line or AnnotationKind.Area && mark.Stop.Length == 3) places.Add(mark.Stop);
        }
        foreach (double[] place in places.Where(p => p.Length == 3))
            if (Nearest(place, cutter, placed) is >= 0 and int point) pieces.Add(pieceOf[point]);
        return pieces;
    }

    /// <summary>The scan's point nearest a place, among those a piece holds; -1 when there is none.</summary>
    private static int Nearest(double[] place, PieceCutter cutter, List<int> placed)
    {
        int best = -1;
        double bestSquare = double.PositiveInfinity;
        foreach (int point in placed)
        {
            double[] at = cutter.PointAt(point);
            double dx = at[0] - place[0], dy = at[1] - place[1], dz = at[2] - place[2];
            double square = dx * dx + dy * dy + dz * dz;
            if (square < bestSquare) { bestSquare = square; best = point; }
        }
        return best;
    }
}
