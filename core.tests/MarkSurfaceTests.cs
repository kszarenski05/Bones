// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Import;
using Bones.Core.Pieces;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// The surface marks are laid on (D-317): a model of large triangles is given
/// a finer one beside it, so that the brush paints a round spot and not whole
/// triangles, an area is round and a line runs straight; a scan fine enough
/// is taken as it is; and what was painted before stays what it was.
/// </summary>
public static class MarkSurfaceTests
{
    public static void Run(ContentPack pack)
    {
        Divided();
        Spots();
        Lines();
        OldPaint();
        Users();
        Collection(pack);
    }

    /// <summary>A block 100 by 60 by 40 about the middle, of twelve triangles, each face with corners of its own (as scans come from a file).</summary>
    private static SurfaceGraph Block(double x = 100, double y = 60, double z = 40)
    {
        List<float> points = new(), normals = new();
        List<int> triangles = new();
        void Face(double[] middle, double[] across, double[] up)
        {
            int first = points.Count / 3;
            foreach ((int s, int t) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                for (int axis = 0; axis < 3; axis++)
                {
                    points.Add((float)(middle[axis] + s * across[axis] + t * up[axis]));
                    normals.Add((float)(middle[axis] / Math.Sqrt(middle.Sum(m => m * m))));
                }
            triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
        double a = x / 2, b = y / 2, c = z / 2;
        Face(new[] { 0, 0, c }, new[] { a, 0, 0 }, new[] { 0, b, 0 });
        Face(new[] { 0, 0, -c }, new[] { -a, 0, 0 }, new[] { 0, b, 0 });
        Face(new[] { a, 0, 0 }, new[] { 0, b, 0 }, new[] { 0, 0, c });
        Face(new[] { -a, 0, 0 }, new[] { 0, -b, 0 }, new[] { 0, 0, c });
        Face(new[] { 0, b, 0 }, new[] { -a, 0, 0 }, new[] { 0, 0, c });
        Face(new[] { 0, -b, 0 }, new[] { a, 0, 0 }, new[] { 0, 0, c });
        return new SurfaceGraph(points.ToArray(), triangles.ToArray(), normals.ToArray());
    }

    /// <summary>A flat sheet of squares one across, in two triangles each.</summary>
    /// <param name="beside">The side of one large square laid beside it, in two triangles; 0 for none.</param>
    private static SurfaceGraph Sheet(int side, int beside = 0)
    {
        List<float> points = new((side + 1) * (side + 1) * 3);
        List<int> triangles = new(side * side * 6);
        for (int i = 0; i < (side + 1) * (side + 1); i++) points.AddRange(new float[] { i % (side + 1), i / (side + 1), 0 });
        for (int s = 0; s < side * side; s++)
        {
            int a = s / side * (side + 1) + s % side;
            triangles.AddRange(new[] { a, a + 1, a + side + 2, a, a + side + 2, a + side + 1 });
        }
        if (beside > 0)
        {
            int first = points.Count / 3;
            foreach ((int x, int y) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) }) points.AddRange(new float[] { side + 5 + x * beside, y * beside, 0 });
            triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
        return new SurfaceGraph(points.ToArray(), triangles.ToArray());
    }

    private static double Whole(SurfaceGraph graph) => graph.AreaOf(Enumerable.Range(0, graph.TriangleCount));
    private static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;

    /// <summary>How many triangles each edge has, and the longest edge.</summary>
    private static (int Open, int Crowded, double Longest) Edges(SurfaceGraph graph)
    {
        Dictionary<(int, int), int> edges = new();
        for (int t = 0; t < graph.TriangleCount; t++)
        {
            (int a, int b, int c) = graph.CornersOf(t);
            foreach ((int u, int v) in new[] { (a, b), (b, c), (c, a) }) edges[(Math.Min(u, v), Math.Max(u, v))] = edges.GetValueOrDefault((Math.Min(u, v), Math.Max(u, v))) + 1;
        }
        return (edges.Values.Count(n => n == 1), edges.Values.Count(n => n > 2), edges.Keys.Max(e => Measure.Distance(graph.PositionOf(e.Item1), graph.PositionOf(e.Item2))));
    }

    /// <summary>Every point, normal and triangle of a surface as one number, so that a surface divided in any other way is told.</summary>
    private static ulong Stamp(SurfaceGraph graph)
    {
        ulong stamp = 14695981039346656037;
        void Add(ulong value) => stamp = unchecked((stamp ^ value) * 1099511628211);
        for (int p = 0; p < graph.PointCount; p++)
            foreach (double v in graph.PositionOf(p)) Add((ulong)BitConverter.SingleToUInt32Bits((float)v));
        for (int t = 0; t < graph.TriangleCount; t++)
        {
            (int a, int b, int c) = graph.CornersOf(t);
            Add((ulong)a); Add((ulong)b); Add((ulong)c);
        }
        return stamp;
    }

    /// <summary>The places on the rim of a shape drawn over the surface: those on an edge of one of its triangles only.</summary>
    private static List<double[]> Rim((List<float> Places, List<float> Ways, List<int> Corners) shape)
    {
        Dictionary<(int, int), int> edges = new();
        for (int i = 0; i < shape.Corners.Count; i += 3)
            foreach ((int u, int v) in new[] { (shape.Corners[i], shape.Corners[i + 1]), (shape.Corners[i + 1], shape.Corners[i + 2]), (shape.Corners[i + 2], shape.Corners[i]) })
                edges[(Math.Min(u, v), Math.Max(u, v))] = edges.GetValueOrDefault((Math.Min(u, v), Math.Max(u, v))) + 1;
        return edges.Where(e => e.Value == 1).SelectMany(e => new[] { e.Key.Item1, e.Key.Item2 }).Distinct()
            .Select(p => new double[] { shape.Places[p * 3], shape.Places[p * 3 + 1], shape.Places[p * 3 + 2] }).ToList();
    }

    private static double AreaOfShape((List<float> Places, List<float> Ways, List<int> Corners) shape)
    {
        double all = 0;
        double[] At(int corner) => new double[] { shape.Places[corner * 3], shape.Places[corner * 3 + 1], shape.Places[corner * 3 + 2] };
        for (int i = 0; i < shape.Corners.Count; i += 3)
        {
            double[] a = At(shape.Corners[i]), b = At(shape.Corners[i + 1]), c = At(shape.Corners[i + 2]);
            double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
            all += Math.Sqrt(x * x + y * y + z * z) / 2;
        }
        return all;
    }

    private static void Divided()
    {
        SurfaceGraph block = Block();
        Check("marks: before it is asked for, marks are laid on the scan's own surface", ReferenceEquals(block.ForMarks, block) && ReferenceEquals(block.OfScan, block));
        SurfaceGraph fine = block.PrepareForMarks();
        (int open, int crowded, double longest) = Edges(fine);
        Check($"marks: a block of 12 triangles is given a surface of {fine.TriangleCount:N0} for its marks, none of their edges longer than {longest:0.00}, still closed and of the same area; the block keeps its own",
            block.TriangleCount == 12 && fine.TriangleCount is > 50_000 and < 400_000 && longest < 1.0 && open == 0 && crowded == 0 && Near(Whole(fine), 24800, 0.01)
            && ReferenceEquals(block.ForMarks, fine) && ReferenceEquals(fine.OfScan, block) && ReferenceEquals(fine.ForMarks, fine) && ReferenceEquals(fine.PrepareForMarks(), fine));
        Check("marks: the scan's own points come first, under their own numbers, facing as they did; every point made lies on the block's faces",
            Enumerable.Range(0, block.PointCount).All(p => fine.PositionOf(p).SequenceEqual(block.PositionOf(p)) && fine.NormalOf(p).SequenceEqual(block.NormalOf(p)))
            && Enumerable.Range(0, fine.PointCount).All(p => fine.PositionOf(p) is var at && Near(Math.Max(Math.Abs(at[0]) / 50, Math.Max(Math.Abs(at[1]) / 30, Math.Abs(at[2]) / 20)), 1, 1e-6)));
        Check("marks: asked for again, it is the same one", ReferenceEquals(block.PrepareForMarks(), fine));

        // The same on every computer: paint is kept by the numbers of its points.
        int threads = LongWork.Threads;
        List<ulong> stamps = new();
        foreach (int count in new[] { 1, 2, 5 })
        {
            LongWork.UseThreads(count);
            stamps.Add(Stamp(Block().PrepareForMarks()));
        }
        LongWork.UseThreads(threads);
        Check($"marks: a scan is always divided in the same way, whatever the threads ({stamps[0]:x})", stamps.Distinct().Count() == 1 && stamps[0] == Stamp(fine));

        // Fine enough already: by its count, and by how small its triangles are for its size.
        SurfaceGraph many = Sheet(280), small = Sheet(150), coarse = Sheet(40);
        Check($"marks: a scan of small triangles serves as it is (one of {many.TriangleCount:N0} triangles, and one of {small.TriangleCount:N0} small ones); a sheet of {coarse.TriangleCount:N0} large ones does not",
            ReferenceEquals(many.PrepareForMarks(), many) && ReferenceEquals(small.PrepareForMarks(), small) && !ReferenceEquals(coarse.PrepareForMarks(), coarse) && Near(Whole(coarse.ForMarks), 1600, 1e-3));
        SurfaceGraph mixed = Sheet(280, 200);
        Check($"marks: where a scan of many small triangles has some as large as a brush, those are divided and the small ones left as they are ({mixed.TriangleCount:N0}, then {mixed.PrepareForMarks().TriangleCount:N0})",
            mixed.ForMarks.TriangleCount > mixed.TriangleCount + 10_000 && mixed.ForMarks.TriangleCount < mixed.TriangleCount * 2 && Enumerable.Range(0, many.TriangleCount).All(t => mixed.ForMarks.CornersOf(t) == mixed.CornersOf(t))
            && Near(Whole(mixed.ForMarks), 280 * 280 + 200 * 200, 0.05));
        SurfaceGraph nothing = new(Array.Empty<float>(), Array.Empty<int>());
        Check("marks: an empty model is handled", ReferenceEquals(nothing.PrepareForMarks(), nothing) && nothing.ShapeOf(new[] { 0 }).Corners.Count == 0);

        using System.Threading.CancellationTokenSource stop = new();
        stop.Cancel();
        bool stopped = false;
        SurfaceGraph waiting = Block();
        try { waiting.PrepareForMarks(stop.Token); }
        catch (OperationCanceledException) { stopped = true; }
        Check("marks: it can be stopped while it is worked out, and marks stay on the scan's own surface", stopped && ReferenceEquals(waiting.ForMarks, waiting));
    }

    private static void Spots()
    {
        SurfaceGraph block = Block(), fine = block.PrepareForMarks();
        double brush = 6, circle = Math.PI * brush * brush;

        // In the middle of a face, away from any corner of the scan: where the brush filled a whole triangle, or nothing.
        double[] at = { 13.3, 7.1, 20 };
        int centre = fine.NearestPoint(at[0], at[1], at[2]);
        double[] middle = fine.PositionOf(centre);
        List<int> spot = fine.Reach(centre, brush);
        double covered = fine.AreaCovered(spot), onOwn = block.AreaCovered(block.Reach(block.NearestPoint(at[0], at[1], at[2]), brush));
        Check($"marks: one dab of a brush of {brush} covers a circle of its size on a flat face ({covered:0.0} for {circle:0.0}); on the block's own triangles it covers {onOwn:0.0}",
            Near(covered, circle, circle * 0.03) && onOwn == 0 && spot.All(p => fine.PositionOf(p)[2] == 20 && Measure.Distance(fine.PositionOf(p), middle) <= brush + 1e-6));
        var shape = fine.ShapeOf(spot);
        List<double> rim = Rim(shape).Select(p => Measure.Distance(p, middle)).ToList();
        Check($"marks: as it is drawn the spot is round: its rim lies {rim.Min():0.00} to {rim.Max():0.00} from its middle, and it is as large as is said ({AreaOfShape(shape):0.0})",
            rim.Count > 40 && rim.Min() > brush * 0.93 && rim.Max() < brush * 1.05 && Near(AreaOfShape(shape), covered, covered * 0.03));
        Check("marks: each place drawn has a way to be lifted, square to the face", shape.Places.Count == shape.Ways.Count && shape.Corners.All(c => c >= 0 && c < shape.Places.Count / 3)
            && Enumerable.Range(0, shape.Ways.Count / 3).All(p => Near(shape.Ways[p * 3 + 2], 1, 1e-5) && Near(shape.Ways[p * 3], 0, 1e-5)));

        // Over an edge of the block: along the surface, so as large as it would be unfolded; and lifted clear of both faces.
        int edge = fine.NearestPoint(50, 4, 20);
        List<int> over = fine.Reach(edge, brush);
        double above = fine.AreaOf(fine.TrianglesAmong(over.Where(p => fine.PositionOf(p)[2] == 20))), beside = fine.AreaOf(fine.TrianglesAmong(over.Where(p => fine.PositionOf(p)[0] == 50)));
        double[] lift = fine.LiftOf(edge);
        Check($"marks: a dab on an edge of the block goes over it, half on each face ({above:0.0} and {beside:0.0}), as large as on a flat one ({fine.AreaCovered(over):0.0}); there it is lifted clear of both faces",
            Near(fine.AreaCovered(over), circle, circle * 0.06) && Near(above, beside, above * 0.15) && lift[0] > 0.95 && lift[2] > 0.95 && Near(lift[1], 0, 0.05));

        // A thin bone's two faces.
        SurfaceGraph plate = Block(100, 60, 0.5), finePlate = plate.PrepareForMarks();
        int top = finePlate.NearestPoint(10, 5, 0.25);
        List<int> onTop = finePlate.Reach(top, brush);
        Check($"marks: on a plate half a millimetre thick a dab stays on its own face ({finePlate.AreaCovered(onTop):0.0} for {circle:0.0})",
            onTop.All(p => finePlate.PositionOf(p)[2] > 0.2) && Near(finePlate.AreaCovered(onTop), circle, circle * 0.05));

        // A stroke: dabs half a brush apart are one band.
        HashSet<int> band = new();
        for (double x = -30; x <= 30; x += brush / 2) band.UnionWith(fine.Reach(fine.NearestPoint(x, x / 6, 20), brush));
        double long1 = Measure.Distance(new double[] { -30, -5, 0 }, new double[] { 30, 5, 0 }), wanted = 2 * brush * long1 + circle;
        Check($"marks: a stroke of dabs half a brush apart is a band as wide as the brush ({fine.AreaCovered(band):0} for {wanted:0})",
            Near(fine.AreaCovered(band), wanted, wanted * 0.04) && Rim(fine.ShapeOf(band)).Count > 100);

        // The area counts the triangles at the rim by their share, on a divided surface only.
        SurfaceGraph sheet = Sheet(150);
        List<int> some = sheet.Reach(sheet.NearestPoint(70, 70, 0), 4);
        Check("marks: on a scan fine enough the area painted is its own triangles whose three corners are painted, as it always was, and that is what is drawn",
            sheet.AreaCovered(some) == sheet.AreaOf(sheet.TrianglesAmong(some)) && sheet.ShapeOf(some).Corners.Count == sheet.TrianglesAmong(some).Count * 3
            && Near(AreaOfShape(sheet.ShapeOf(some)), sheet.AreaCovered(some), 1e-6));
        Check("marks: nothing painted covers nothing, and a point that is none is passed over",
            fine.AreaCovered(Array.Empty<int>()) == 0 && fine.ShapeOf(Array.Empty<int>()).Corners.Count == 0 && fine.AreaCovered(new[] { -1, fine.PointCount }) == 0 && fine.Reach(-1, 5).Count == 0);
    }

    private static void Lines()
    {
        SurfaceGraph block = Block(), fine = block.PrepareForMarks();
        static double Turn(List<double[]> way)
        {
            double most = 0;
            for (int i = 1; i < way.Count - 1; i++)
            {
                double[] u = way[i].Zip(way[i - 1], (p, q) => p - q).ToArray(), v = way[i + 1].Zip(way[i], (p, q) => p - q).ToArray();
                if (u.Any(x => x != 0) && v.Any(x => x != 0)) most = Math.Max(most, StudyOrient.AngleBetween(u, v));
            }
            return most;
        }
        bool On(IEnumerable<double[]> way) => way.All(p => Near(Math.Max(Math.Abs(p[0]) / 50, Math.Max(Math.Abs(p[1]) / 30, Math.Abs(p[2]) / 20)), 1, 1e-5));

        // Across one face: straight.
        int a = fine.NearestPoint(-31, -17, 20), b = fine.NearestPoint(36, 11, 20);
        List<double[]> flat = fine.Way(a, b);
        double straight = Measure.Distance(fine.PositionOf(a), fine.PositionOf(b)), along = fine.LengthOf(fine.ShortestPath(a, b));
        Check($"marks: a line across a face runs straight ({Measure.Length(flat):0.000} for {straight:0.000}; along the triangles' edges {along:0.0}), from its one end to the other, on the surface, without corners ({Turn(flat):0.0}°)",
            Near(Measure.Length(flat), straight, straight * 1e-4) && along > straight * 1.01 && flat[0].SequenceEqual(fine.PositionOf(a)) && flat[^1].SequenceEqual(fine.PositionOf(b)) && On(flat) && Turn(flat) < 3 && flat.Count > 50);

        // Over an edge, from the top to the side: the shortest way is straight once the two faces are laid flat.
        int c = fine.NearestPoint(20, -15, 20), d = fine.NearestPoint(50, 18, -6);
        double[] pc = fine.PositionOf(c), pd = fine.PositionOf(d);
        double unfolded = Math.Sqrt(Math.Pow(50 - pc[0] + (20 - pd[2]), 2) + Math.Pow(pd[1] - pc[1], 2));
        List<double[]> over = fine.Way(c, d);
        Check($"marks: a line over an edge keeps to the surface and takes the short way ({Measure.Length(over):0.00}; {unfolded:0.00} with the faces laid flat, {fine.LengthOf(fine.ShortestPath(c, d)):0.0} along the triangles' edges)",
            On(over) && Measure.Length(over) >= unfolded * 0.995 && Measure.Length(over) < unfolded * 1.03 && Measure.Length(over) <= fine.LengthOf(fine.ShortestPath(c, d)) + 1e-6);

        Check("marks: a line from a spot to itself is that spot; between places not joined there is none",
            fine.Way(a, a).Count == 1 && fine.Way(a, -1).Count == 0 && fine.Way(a, fine.PointCount).Count == 0);
        List<float> two = new();
        List<int> apart = new();
        for (int part = 0; part < 2; part++)
            for (int i = 0; i < 3; i++)
            {
                two.AddRange(new[] { i == 1 ? 50f : 0f, i == 2 ? 50f : 0f, part * 3f });
                apart.Add(part * 3 + i);
            }
        SurfaceGraph parts = new SurfaceGraph(two.ToArray(), apart.ToArray()).PrepareForMarks();
        Check("marks: nor between two parts of a model that do not touch", parts.TriangleCount > 1000 && parts.Way(parts.NearestPoint(5, 5, 0), parts.NearestPoint(5, 5, 3)).Count == 0);

        SurfaceGraph sheet = Sheet(150);
        int e = sheet.NearestPoint(20, 20, 0), f = sheet.NearestPoint(60, 40, 0);
        Check("marks: on a scan fine enough a line runs along its triangles' edges, as it always did",
            sheet.Way(e, f).Zip(sheet.ShortestPath(e, f)).All(p => p.First.SequenceEqual(sheet.PositionOf(p.Second))) && sheet.Way(e, f).Count == sheet.ShortestPath(e, f).Count);
    }

    private static void OldPaint()
    {
        // A sheet of large triangles, painted on them before there was a finer surface.
        SurfaceGraph sheet = Sheet(40);
        HashSet<int> painted = new(sheet.Reach(sheet.NearestPoint(20, 20, 0), 6.5));
        painted.UnionWith(sheet.Reach(sheet.NearestPoint(33, 9, 0), 3));
        painted.Add(sheet.NearestPoint(2, 38, 0));   // a point on its own: no triangle
        List<int> runs = Measure.ToRuns(painted);
        double before = sheet.AreaOf(sheet.TrianglesAmong(painted));
        SurfaceGraph fine = sheet.PrepareForMarks();
        HashSet<int>? now = fine.PaintOf(runs, sheet.PointCount);
        Annotation old = new() { Id = "p", Kind = AnnotationKind.Brush, Name = "From before", Start = new double[] { 20, 20, 0 }, Painted = runs, PaintedOf = sheet.PointCount };
        Check($"marks: paint kept on the scan's own triangles covers on the finer surface just what it covered ({before:0.###})",
            now != null && Near(fine.AreaOf(fine.TrianglesAmong(now)), before, 1e-4) && painted.All(now.Contains) && fine.IsPaintedOn(old) && fine.PaintOf(old)!.SetEquals(now)
            && Enumerable.Range(0, fine.PointCount).Where(now.Contains).Select(fine.PositionOf).All(p => sheet.PositionOf(sheet.NearestPoint(p[0], p[1], 0)) is var near && Measure.Distance(near, p) < 1.01));
        Check("marks: paint kept on the finer surface is read back by its own points; on another version of the scan, by neither",
            fine.PaintOf(Measure.ToRuns(now!), fine.PointCount)!.SetEquals(now!) && fine.PaintOf(runs, sheet.PointCount + 1) == null && sheet.PaintOf(Measure.ToRuns(now!), fine.PointCount) == null
            && !sheet.IsPaintedOn(new Annotation { PaintedOf = fine.PointCount }) && sheet.PaintOf(runs, sheet.PointCount)!.SetEquals(painted));

        // Its figures stay what they were: the table's, a fit's, study's.
        List<MeasurementTable.Figure> Figures(Annotation a, SurfaceGraph on) => MeasurementTable.FiguresOf(a, on, _ => null, x => FitMeasure.Of(x, on, out _));
        double table = Figures(old, fine).First().Value;
        Annotation again = new() { Id = "q", Kind = AnnotationKind.Brush, Painted = Measure.ToRuns(now!), PaintedOf = fine.PointCount };
        Annotation oldFit = new() { Id = "f", Kind = AnnotationKind.Fit, Fit = FitMeasure.Plane, Painted = runs, PaintedOf = sheet.PointCount };
        FitMeasure.SpotsOf(oldFit, fine, out int fitted);
        Annotation newFit = new() { Id = "g", Kind = AnnotationKind.Fit, Fit = FitMeasure.Plane, Painted = Measure.ToRuns(now!), PaintedOf = fine.PointCount };
        FitMeasure.SpotsOf(newFit, fine, out int fittedNow);
        Check($"marks: its figure stays what it was ({table:0.0} for {before:0.0}; {fine.AreaPainted(again):0.0} once painted on, with the half of the small triangles at its rim); a shape fitted to it keeps the points it was fitted to ({fitted}), and one fitted to new paint takes the finer ones ({fittedNow:N0})",
            table == before && fine.AreaPainted(old) == before && sheet.AreaPainted(old) == before && Near(fine.AreaPainted(again), before, before * 0.05) && fine.AreaPainted(new Annotation { Painted = runs, PaintedOf = 7 }) == 0 && fitted == painted.Count && fittedNow == now!.Count && FitMeasure.Of(newFit, fine, out _) != null);
        Check("marks: in study it is asked and marked as it was: a click on it is on it, one off it is off by the way to it",
            StudyHit.CanBeShown(old, fine) && StudyHit.Distance(old, new double[] { 21.4, 19.2, 0 }, fine) == 0 && Near(StudyHit.Distance(old, new double[] { 20, 36, 0 }, fine), 9.6, 0.8)
            && StudyPaint.PointsOf(old, fine).SetEquals(now!) && !StudyHit.CanBeShown(new Annotation { Kind = AnnotationKind.Brush, Painted = runs, PaintedOf = 7 }, fine));
    }

    private static void Users()
    {
        SurfaceGraph block = Block(), fine = block.PrepareForMarks();
        int centre = fine.NearestPoint(13, 7, 20);
        Annotation paint = new() { Id = "b", Kind = AnnotationKind.Brush, Name = "Attachment", Start = fine.PositionOf(centre), Painted = Measure.ToRuns(fine.Reach(centre, 6)), PaintedOf = fine.PointCount };
        Annotation area = new() { Id = "a", Kind = AnnotationKind.Area, Name = "Fossa", Start = fine.PositionOf(centre), Normal = new double[] { 0, 0, 1 }, Radius = 6 };
        double circle = Math.PI * 36;

        double First(Annotation a) => MeasurementTable.FiguresOf(a, fine, _ => null, _ => null).First().Value;
        Check($"marks: the table gives an area and paint the surface they cover ({First(area):0.0} and {First(paint):0.0} for a circle of {circle:0.0})", Near(First(area), circle, circle * 0.03) && First(paint) == First(area));

        // Study: their paint against the right area, by the surface both cover.
        HashSet<int> right = StudyPaint.PointsOf(area, fine), aside = new(fine.Reach(fine.NearestPoint(19, 7, 20), 6));
        // Two circles about a radius apart: what both cover, out of what either does.
        double apart = Measure.Distance(fine.PositionOf(centre), fine.PositionOf(fine.NearestPoint(19, 7, 20)));
        double lens = 2 * 36 * Math.Acos(apart / 12) - apart / 2 * Math.Sqrt(4 * 36 - apart * apart), share = lens / (2 * circle - lens);
        Check($"marks: study compares paint by the surface it covers: the same spot 100 %, one {apart:0.0} aside {StudyPaint.Overlap(fine, right, aside) * 100:0.0} % ({share * 100:0.0} % for two circles)",
            StudyPaint.Overlap(fine, right, right) == 1 && Near(StudyPaint.Overlap(fine, right, aside), share, 0.02));

        // Sections, maps and pieces read the scan's own surface.
        double[] across = { 1, 0, 0 };
        SectionOutline ownCut = SectionCutter.Of(block).Cut(across, 10), fineCut = SectionCutter.Of(fine).Cut(across, 10);
        Check("marks: a section through the finer surface is the scan's own, point for point", ownCut.Loops.Count == 1 && fineCut.Loops[0].Points.SequenceEqual(ownCut.Loops[0].Points));

        PieceCutter cutter = new(block);
        PieceSet halves = cutter.Cut(PieceRecipe.Of("block", new PiecePlane(new double[] { 1, 0, 0 }, 0)));
        Check("marks: a scan cut into pieces is cut from its own surface, and knows the finer one its paint is kept on", cutter.PointCount == block.PointCount && ReferenceEquals(cutter.Marks, fine) && halves.Pieces.Count == 2);

        // The model file: the paint as it is drawn, with its area.
        string folder = Path.Combine(Path.GetTempPath(), "bones-marks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, "display.glb");
            ScanMesh mesh = new() { Positions = new float[block.PointCount * 3], Normals = new float[block.PointCount * 3], Indices = new int[block.TriangleCount * 3] };
            for (int p = 0; p < block.PointCount; p++)
                for (int axis = 0; axis < 3; axis++) (mesh.Positions[p * 3 + axis], mesh.Normals[p * 3 + axis]) = ((float)block.PositionOf(p)[axis], (float)block.NormalOf(p)[axis]);
            for (int t = 0; t < block.TriangleCount; t++) (mesh.Indices[t * 3], mesh.Indices[t * 3 + 1], mesh.Indices[t * 3 + 2]) = block.CornersOf(t);
            GlbWriter.Write(file, mesh, "block");
            long bare = new FileInfo(file).Length;
            int written = GlbAnnotations.Write(file, new List<Annotation> { paint, area }, fine, 60);
            string data = string.Join("|", GlbAnnotations.DataIn(file));
            ScanMesh back = ScanReader.Read(file);
            Check("marks: the model file carries paint and areas as they are drawn, with the surface they cover, and the scan in it stays as it was",
                written == 2 && data.Contains("\"surface_area\":11") && new FileInfo(file).Length > bare + 5_000 && back.Indices.Length == 36);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    /// <summary>The collection's own: its scans of real bone serve as they are, its generic models are divided; and the numbers paint on them is kept by are held to.</summary>
    private static void Collection(ContentPack pack)
    {
        // Read from a copy: reading a scan with a picture in it writes the picture out beside the file, and the pack is not to be touched.
        SurfaceGraph Read(Specimen s)
        {
            string folder = Path.Combine(Path.GetTempPath(), "bones-marks-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string copy = Path.Combine(folder, "display.glb");
                File.Copy(Path.Combine(pack.Directory, s.Meshes.Display), copy);
                ScanMesh mesh = ScanReader.Read(copy);
                return new SurfaceGraph(mesh.Positions, mesh.Indices, mesh.Normals);
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (IOException) { }
            }
        }
        List<Specimen> real = pack.Specimens.Where(s => !s.Generic).ToList(), generic = pack.Specimens.Where(s => s.Generic).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        List<string> divided = new();
        foreach (Specimen s in real)
            if (Read(s) is var graph && !ReferenceEquals(graph.PrepareForMarks(), graph)) divided.Add(s.Id);
        Check($"marks: the collection's scans of real bone are fine enough as they are ({real.Count})", real.Count > 0 && divided.Count == 0);

        List<string> wrong = new();
        List<double> dabs = new();
        int least = int.MaxValue, most = 0, looked = 0;
        foreach (Specimen s in generic.Where((_, i) => i % 19 == 0))
        {
            SurfaceGraph own = Read(s), fine = own.PrepareForMarks();
            looked++;
            (least, most) = (Math.Min(least, fine.TriangleCount), Math.Max(most, fine.TriangleCount));
            if (ReferenceEquals(own, fine) || !Near(Whole(fine) / Whole(own), 1, 1e-4) || (Edges(own).Open == 0) != (Edges(fine).Open == 0)) wrong.Add(s.Id);
            // A brush as the app starts it: a twentieth of half the bone's size.
            double[] low = Enumerable.Range(0, 3).Select(axis => Enumerable.Range(0, own.PointCount).Min(p => own.PositionOf(p)[axis])).ToArray();
            double[] high = Enumerable.Range(0, 3).Select(axis => Enumerable.Range(0, own.PointCount).Max(p => own.PositionOf(p)[axis])).ToArray();
            double brush = Math.Max(0.5, Math.Round(Measure.Distance(low, high) / 2 * 0.05, 1));
            List<double> covers = Enumerable.Range(1, 20).Select(k => fine.AreaCovered(fine.Reach((int)((long)k * 7919 % fine.PointCount), brush)) / (Math.PI * brush * brush)).OrderBy(x => x).ToList();
            dabs.Add(covers[covers.Count / 2]);
        }
        Check($"marks: its generic models are divided for marks, their shape kept ({looked} looked at, {least:N0} to {most:N0} triangles{(wrong.Count > 0 ? "; not so: " + string.Join(", ", wrong) : "")}), and a dab covers a circle of the brush's size on them (the middle one {dabs.Min() * 100:0} to {dabs.Max() * 100:0} % of it)",
            looked > 8 && wrong.Count == 0 && least > 100_000 && most < 300_000 && dabs.All(x => x > 0.8 && x < 1.1));

        // Paint is kept by these numbers: whatever changes them makes paint already kept on a generic model unreadable.
        string Numbers(string id) => pack.Specimens.FirstOrDefault(s => s.Id == id) is { } s && Read(s).PrepareForMarks() is var fine ? $"{id} {fine.PointCount} {Stamp(fine):x}" : id + " is gone";
        string held = string.Join("; ", new[] { "metatarsal_1_r_bp3d", "femur_r_bp3d", "tooth_11_bp3d" }.Select(Numbers));
        Equal("marks: the finer surface of a generic model is made as it was when paint was first kept on it", HeldNumbers, held);
    }

    private const string HeldNumbers = "metatarsal_1_r_bp3d 114960 148f424439ee2679; femur_r_bp3d 118661 39f0f9306435d464; tooth_11_bp3d 118416 67597b28c718dd3b";
}
