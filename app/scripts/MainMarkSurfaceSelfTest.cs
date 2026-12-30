// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of marks on a model of large triangles (D-317): the brush
/// paints a round spot and not whole triangles; a stroke the pointer is told
/// of at a few places only is one band; an area is round and a line runs
/// without corners; and paint kept on the model's own triangles from before
/// shows as it was, and can be painted on. Everything is kept as a student's
/// own notes, in a temporary folder.
/// </summary>
public partial class Main
{
    private async Task MarkSurfaceSelfTest(System.Action<string, bool> Check, string id)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-marks-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        (string? notesWas, bool? authoringWas) = (_notesFolderOverride, _authoringOverride);
        try
        {
            (_notesFolderOverride, _authoringOverride) = (folder, false);
            SelectInList(id);
            await ScanShown();
            for (int i = 0; i < 1200 && (_specimenOnShow?.Id != id || _subject == null); i++) await Frames(1);
            _rig.ResetView(snap: true);
            await ViewSettled();
            EnsureSurface();
            await WaitForSurface();
            if (_surface is not { } own || MarkSurface is not { } fine)
            {
                Check($"marks on a generic model: the surface of '{id}' is ready", false);
                return;
            }
            Check($"marks on a generic model: beside the {own.TriangleCount:N0} triangles of '{id}' there is a finer surface for its marks ({fine.TriangleCount:N0}), of the same shape; the model on show, its figures and its maps keep their own",
                own.TriangleCount < 30_000 && fine.TriangleCount > 100_000 && ReferenceEquals(fine.OfScan, own)
                && System.Math.Abs(fine.AreaOf(Enumerable.Range(0, fine.TriangleCount)) / own.AreaOf(Enumerable.Range(0, own.TriangleCount)) - 1) < 1e-4
                && _meshes.Sum(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Sum(s => m.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Index].AsInt32Array().Length)) == own.TriangleCount * 3);

            // The bone's box in the view: the spots below are given as shares of it, down its length.
            Aabb box = SubjectBox();
            List<Vector2> corners = Enumerable.Range(0, 8).Select(k => _rig.Camera.UnprojectPosition(box.GetEndpoint(k))).ToList();
            Vector2 low = new(corners.Min(c => c.X), corners.Min(c => c.Y)), high = new(corners.Max(c => c.X), corners.Max(c => c.Y));
            bool tall = high.Y - low.Y >= high.X - low.X;
            Vector2 At(float along, float across) => tall ? new Vector2(Mathf.Lerp(low.X, high.X, 0.5f + across), Mathf.Lerp(low.Y, high.Y, along)) : new Vector2(Mathf.Lerp(low.X, high.X, along), Mathf.Lerp(low.Y, high.Y, 0.5f + across));
            float Along(float share) => 0.25f + 0.5f * share;

            // ---- One dab.
            _modelPanel.StartPicking(AnnotationKind.Brush);
            double brush = _modelPanel.BrushRadius, circle = System.Math.PI * brush * brush;
            OnBrush(At(0.5f, 0f), false);
            EndStroke();
            double dab = fine.AreaCovered(_modelPanel.LivePaint!);
            // What it would have been on the model's own triangles.
            bool hit = TryPickSurface(At(0.5f, 0f), out Vector3 spot, out _);
            double before = own.AreaCovered(own.Reach(own.NearestPoint(spot.X, spot.Y, spot.Z), brush));
            List<double> rim = PaintRim(fine, _modelPanel.LivePaint!).Select(p => Measure.Distance(p, D(spot))).ToList();
            await Frames(2);
            await Snapshot("marks-1-dab");
            Check($"marks on a generic model: one dab of the brush paints a round spot of its own size ({dab:0.0} mm² for a circle of {circle:0.0}; its rim {(rim.Count > 0 ? rim.Min() : 0):0.00} to {(rim.Count > 0 ? rim.Max() : 0):0.00} mm out, the brush {brush:0.0}), not the model's triangles ({before:0.0} mm²)",
                hit && dab > circle * 0.8 && dab < circle * 1.15 && rim.Count > 20 && rim.Max() < brush * 1.15 && rim.Min() > brush * 0.7);

            // ---- A stroke told of at six places only, as on a slow computer.
            for (int k = 0; k <= 5; k++) OnBrush(At(Along(k / 5f), k % 2 == 0 ? -0.06f : 0.06f), false);
            EndStroke();
            HashSet<int> on = new(_modelPanel.LivePaint!);
            // How many of the bone's spots between two places of the view there are, and how many of them are painted.
            (int Asked, int Painted) Between(Vector2 from, Vector2 to)
            {
                int asked = 0, painted = 0;
                for (float s = 0f; s < 1f; s += 0.02f)
                {
                    if (!TryPickSurface(from.Lerp(to, s), out Vector3 there, out _)) continue;
                    asked++;
                    if (on.Contains(fine.NearestPoint(there.X, there.Y, there.Z))) painted++;
                }
                return (asked, painted);
            }
            int asked = 0, bare = 0;
            for (int k = 0; k < 5; k++)
            {
                (int spots, int painted) = Between(At(Along(k / 5f), k % 2 == 0 ? -0.06f : 0.06f), At(Along((k + 1) / 5f), k % 2 == 0 ? 0.06f : -0.06f));
                asked += spots;
                bare += spots - painted;
            }
            await Frames(2);
            await Snapshot("marks-2-stroke");
            Check($"marks on a generic model: a stroke the pointer is told of at six places only is one band, painted all along its way ({bare} of {asked} spots along it bare)", asked > 150 && bare == 0);

            // ---- One that begins and ends beside the bone, told of there and once on it; and rubbed out again the same way.
            (Vector2 beside, Vector2 beyond) = (At(0.42f, -0.9f), At(0.42f, 0.9f));
            foreach (Vector2 at in new[] { beside, At(0.42f, 0f), beyond }) OnBrush(at, false);
            EndStroke();
            on = new HashSet<int>(_modelPanel.LivePaint!);
            (int across, int acrossPainted) = Between(beside, beyond);
            foreach (Vector2 at in new[] { beside, beyond }) OnBrush(at, true);
            EndStroke();
            on = new HashSet<int>(_modelPanel.LivePaint!);
            (int rubbed, int left) = Between(beside, beyond);
            Check($"marks on a generic model: a stroke that begins and ends beside the bone is painted from its one edge to the other ({acrossPainted} of {across} spots), and rubbed out in one sweep over it ({left} of {rubbed} left)",
                !TryPickSurface(beside, out _, out _) && !TryPickSurface(beyond, out _, out _) && across > 5 && acrossPainted == across && left == 0);
            Annotation brushed = _modelPanel.AllAnnotations().Last(a => a.Kind == AnnotationKind.Brush);
            _modelPanel.StopPainting();
            Check($"marks on a generic model: the paint is kept by the finer surface's points ({brushed.PaintedOf:N0}), and its details give the surface it covers",
                brushed.PaintedOf == fine.PointCount && fine.PaintOf(brushed)!.SetEquals(on) && _modelPanel.DetailsOf(brushed) == $"Surface painted: {Measure.ShowArea(fine.AreaCovered(on))}");

            // ---- A line and an area.
            _modelPanel.StartPicking(AnnotationKind.Line);
            OnTap(At(0.3f, -0.03f));
            OnTap(At(0.7f, 0.04f));
            await Frames(2);
            Annotation? line = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Line);
            double length = line == null ? 0 : Measure.Length(line.Path), straight = line == null ? 0 : Measure.Distance(line.Start, line.Stop);
            double edges = line == null ? 0 : own.SurfaceDistance(own.NearestPoint(line.Start[0], line.Start[1], line.Start[2]), own.NearestPoint(line.Stop[0], line.Stop[1], line.Stop[2]));
            double turn = line == null ? 180 : Enumerable.Range(1, line.Path.Count - 2).Max(i => StudyOrient.AngleBetween(Less(line.Path[i], line.Path[i - 1]), Less(line.Path[i + 1], line.Path[i])));
            Check($"marks on a generic model: a line runs over it without the corners of its triangles ({line?.Path.Count ?? 0} places, {length:0.0} mm for {straight:0.0} straight; {edges:0.0} along the model's own edges; sharpest turn {turn:0}°)",
                line != null && line.Path.Count > 20 && length >= straight * 0.999 && length < straight * 1.25 && turn < 35);

            _modelPanel.StartPicking(AnnotationKind.Area);
            OnTap(At(0.5f, 0f));
            OnTap(At(0.5f + (float)(brush * 2 / _subjectRadius) * 0.5f, 0f));
            await Frames(2);
            Annotation? area = _modelPanel.AllAnnotations().LastOrDefault(a => a.Kind == AnnotationKind.Area);
            double round = area == null ? 1 : System.Math.PI * area.Radius * area.Radius;
            double covered = area == null ? 0 : fine.AreaCovered(fine.Reach(fine.NearestPoint(area.Start[0], area.Start[1], area.Start[2]), area.Radius));
            await Snapshot("marks-3-line-and-area");
            Check($"marks on a generic model: an area is round ({covered:0.0} mm² within {area?.Radius ?? 0:0.0} mm of its centre along the surface, a circle {round:0.0})",
                area != null && covered > round * 0.75 && covered < round * 1.15 && _modelPanel.DetailsOf(area).EndsWith($"Surface covered: {Measure.ShowArea(covered)}"));

            // ---- Paint kept from before, on the model's own triangles.
            List<int> kept = own.Reach(own.NearestPoint(spot.X, spot.Y, spot.Z), _subjectRadius * 0.45);
            double was = own.AreaOf(own.TrianglesAmong(kept));
            brushed.Painted = Measure.ToRuns(kept);
            brushed.PaintedOf = own.PointCount;
            _modelPanel.Select(brushed.Id);
            _modelPanel.Recolour("#2ec4f1");
            await Frames(2);
            bool shown = _annotationLayer.GetNodeOrNull<Node3D>("f_" + brushed.Id)?.GetNodeOrNull("paint") != null;
            string details = _modelPanel.DetailsOf(brushed);
            await Snapshot("marks-4-paint-from-before");
            Check($"marks on a generic model: paint kept on the model's own triangles before there was a finer surface shows as it was, with the figure it had ({details})",
                was > 0 && shown && details == $"Surface painted: {Measure.ShowArea(was)}" && StudyHit.CanBeShown(brushed, fine));
            // One dab more, on the bone and off the paint.
            Vector2 aside = At(0.5f, 0f);
            HashSet<int> old = fine.PaintOf(brushed)!;
            for (int k = 0; k < 400; k++)
            {
                Vector2 at = At(0.1f + 0.8f * (k % 20) / 19f, -0.4f + 0.8f * (k / 20) / 19f);
                if (!TryPickSurface(at, out Vector3 there, out _) || fine.Reach(fine.NearestPoint(there.X, there.Y, there.Z), brush).Any(old.Contains)) continue;
                aside = at;
                break;
            }
            _modelPanel.ResumePainting(brushed.Id);
            OnBrush(aside, false);
            EndStroke();
            double more = fine.AreaCovered(_modelPanel.LivePaint!);
            _modelPanel.StopPainting();
            Check($"marks on a generic model: it can be painted on, and is then kept by the finer surface's points ({was:0.0} mm², {more:0.0} with one dab more)",
                brushed.PaintedOf == fine.PointCount && more > was + circle * 0.7 && more < was * 1.05 + circle * 1.3);
        }
        finally
        {
            if (_modelPanel.IsPainting) _modelPanel.StopPainting();
            if (_modelPanel.IsPicking) _modelPanel.CancelPicking();
            (_notesFolderOverride, _authoringOverride) = (notesWas, authoringWas);
            // Shown again from what is really kept for it.
            ShowTestShape();
            await Frames(2);
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }

        static double[] D(Vector3 v) => new double[] { v.X, v.Y, v.Z };
        static double[] Less(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    }

    /// <summary>The places on the rim of a stretch of painted surface, as it is drawn: those on an edge of one of its triangles only.</summary>
    private static List<double[]> PaintRim(SurfaceGraph graph, IEnumerable<int> points)
    {
        (List<float> places, _, List<int> corners) = graph.ShapeOf(points);
        Dictionary<(int, int), int> edges = new();
        for (int i = 0; i < corners.Count; i += 3)
            foreach ((int a, int b) in new[] { (corners[i], corners[i + 1]), (corners[i + 1], corners[i + 2]), (corners[i + 2], corners[i]) })
            {
                (int, int) edge = (System.Math.Min(a, b), System.Math.Max(a, b));
                edges[edge] = edges.GetValueOrDefault(edge) + 1;
            }
        return edges.Where(e => e.Value == 1).SelectMany(e => new[] { e.Key.Item1, e.Key.Item2 }).Distinct()
            .Select(p => new double[] { places[p * 3], places[p * 3 + 1], places[p * 3 + 2] }).ToList();
    }
}
