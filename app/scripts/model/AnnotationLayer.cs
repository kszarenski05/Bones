// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones.Model;

/// <summary>
/// Draws a model's annotations on its surface: a small ball for a point, a
/// cord for a line, a tinted patch for an area, each with its name beside
/// it. It only draws; it never changes the model.
/// </summary>
public partial class AnnotationLayer : Node3D
{
    public static Color ColourOf(Annotation annotation) =>
        Color.FromString(annotation.Colour, new Color(1f, 0.82f, 0.25f));

    private static StandardMaterial3D Flat(Color colour, float alpha = 1f, bool overModel = false) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = new Color(colour, alpha),
        Transparency = alpha < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        // Measurements run straight through the bone, so they are drawn over it.
        NoDepthTest = overModel,
        RenderPriority = overModel ? 5 : 0,
    };

    private static Vector3 V(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);

    /// <summary>Where the names are drawn; set once by the window.</summary>
    public FeatureLabels? Labels { get; set; }
    /// <summary>Marks whose names are covered (Cover the names, L-31): each is tagged "?" until it is clicked.</summary>
    public IReadOnlySet<string>? Covered { get; set; }
    /// <summary>What a covered name is tagged with.</summary>
    public const string CoveredTag = "?";
    /// <summary>Features drawn even when they are hidden in the viewer: the one a study question asks about.</summary>
    public IReadOnlySet<string>? ShowAnyway { get; set; }
    /// <summary>The names as last drawn, for a view panel's own copy of them (VP-2): each panel places them for its own eye.</summary>
    public IReadOnlyList<FeatureLabels.Entry> LastEntries => _lastEntries;
    private List<FeatureLabels.Entry> _lastEntries = new();
    /// <summary>The brush feature being painted right now, and its painted surface points as they stand.</summary>
    public string LivePaintId { get; set; } = "";
    public IReadOnlyCollection<int>? LivePaint { get; set; }
    /// <summary>
    /// Lines drawn with a see-through band about them (how near counts, when
    /// a traced line is marked in a study session): by the line's id, half
    /// the band's width in the model's units.
    /// </summary>
    public IReadOnlyDictionary<string, float>? Bands { get; set; }

    private readonly List<(string Id, List<Vector3> Points)> _hits = new();
    /// <summary>The run of points each line, distance and polygon is drawn through, for telling whether the pointer is on it or inside it.</summary>
    private readonly List<(string Id, List<Vector3> Path, bool Closed)> _outlines = new();
    /// <summary>The stretch of surface each area and painted area covers.</summary>
    private readonly List<Region> _regions = new();

    /// <summary>A stretch of the model's surface that belongs to one feature.</summary>
    private sealed class Region
    {
        public string Id = "";
        public SurfaceGraph Graph = null!;
        /// <summary>Either the triangles covered (an area) or the surface points covered (paint).</summary>
        public List<int>? Triangles;
        public IReadOnlyCollection<int>? Points;
        private HashSet<int>? _set;

        /// <summary>The surface points covered, worked out the first time they are asked for.</summary>
        private HashSet<int> Set()
        {
            if (_set != null) return _set;
            if (Points is HashSet<int> ready) return _set = ready;
            _set = Points != null ? new HashSet<int>(Points) : new HashSet<int>();
            if (Triangles != null)
                foreach (int triangle in Triangles)
                {
                    (int a, int b, int c) = Graph.CornersOf(triangle);
                    _set.Add(a); _set.Add(b); _set.Add(c);
                }
            return _set;
        }

        public bool Covers(int surfacePoint) => Set().Contains(surfacePoint);

        /// <summary>How much surface is covered, in the model's units squared; worked out once.</summary>
        public double Size => _size ??= Graph.AreaOf(Triangles ?? Graph.TrianglesAmong(Set()));
        private double? _size;
    }
    private SurfaceGraph? _patchesFor;
    private readonly Dictionary<string, List<int>> _patches = new();
    private float _lift;

    /// <summary>What each feature kind is called in the window.</summary>
    public static string KindWord(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Line => "line",
        AnnotationKind.Area => "area",
        AnnotationKind.Brush => "painted area",
        AnnotationKind.Distance => "distance",
        AnnotationKind.Polygon => "polygon",
        AnnotationKind.Section => "slice",
        AnnotationKind.Angle => "angle",
        AnnotationKind.Board => "board",
        AnnotationKind.Fit => "fit",
        AnnotationKind.Height => "height",
        _ => "point",
    };

    /// <summary>The figure a feature carries, if any: a length for a line or a distance, an area for a polygon.</summary>
    /// <summary>True for a feature that carries figures: a line, a distance or a polygon with enough points.</summary>
    /// <param name="graph">The scan's surface: a shape fitted to paint has figures only once it is there.</param>
    public static bool HasFigures(Annotation annotation, SurfaceGraph? graph = null) => annotation.Kind switch
    {
        AnnotationKind.Distance or AnnotationKind.Line => annotation.Path.Count >= 2,
        AnnotationKind.Polygon => annotation.Path.Count >= 3,
        AnnotationKind.Angle => annotation.Path.Count is 3 or 4,
        AnnotationKind.Board => annotation.Path.Count == 2,
        AnnotationKind.Fit => FitOf(annotation, graph) != null,
        AnnotationKind.Height => HeightMeasure.Of(annotation) != null,
        AnnotationKind.Section => true,
        _ => false,
    };

    // ---- Sections kept as features: their outlines are cut from the scan's surface, once for each plane.

    private SectionCutter? _cutter;
    private SurfaceGraph? _cutterFor;
    private readonly Dictionary<string, SectionOutline> _sectionOutlines = new();

    /// <summary>The outline a kept section cuts from the scan; none while the scan's surface is not prepared, or for a plane that misses the scan.</summary>
    public SectionOutline? OutlineOf(Annotation annotation, SurfaceGraph? graph)
    {
        if (annotation.Kind != AnnotationKind.Section || graph == null || SectionPlane.FromWord(annotation.Section) is not { } plane) return null;
        if (!ReferenceEquals(graph, _cutterFor))
        {
            _cutter = SectionCutter.Of(graph);
            _cutterFor = graph;
            _sectionOutlines.Clear();
        }
        string word = plane.ToWord();
        if (!_sectionOutlines.TryGetValue(word, out SectionOutline? outline)) _sectionOutlines[word] = outline = _cutter!.Cut(plane);
        return outline.Empty ? null : outline;
    }

    /// <summary>The one figure a kept section carries beside its name: the area of bone, or the length of line where no outline closes.</summary>
    public string SectionValueOf(Annotation annotation, SurfaceGraph? graph)
    {
        if (!annotation.Figures || OutlineOf(annotation, graph) is not { } outline) return "";
        return outline.Pieces > 0 ? Measure.ShowArea(outline.Area) : Measure.Show(outline.LineLength);
    }

    public static string ValueOf(Annotation annotation, SurfaceGraph? graph = null) => !annotation.Figures ? "" : annotation.Kind switch
    {
        AnnotationKind.Distance when annotation.Path.Count >= 2 => Measure.Show(Measure.Length(annotation.Path)),
        AnnotationKind.Polygon when annotation.Path.Count >= 3 => Measure.ShowArea(Measure.PolygonArea(annotation.Path)),
        AnnotationKind.Angle when annotation.Path.Count is 3 or 4 => Measure.ShowAngle(Measure.Angle(annotation.Path)),
        AnnotationKind.Board when !double.IsNaN(BoardMeasure.LengthOf(annotation)) => Measure.Show(BoardMeasure.LengthOf(annotation)),
        AnnotationKind.Fit when FitOf(annotation, graph) is { } fit => ModelPanel.FitFigure(fit),
        AnnotationKind.Height when HeightMeasure.Of(annotation) is { } height => Measure.Show(height.Height),
        AnnotationKind.Line when annotation.Path.Count >= 2 => Measure.Show(Measure.Length(annotation.Path)),
        _ => "",
    };

    /// <summary>
    /// The shape a fitted feature's spots or paint settle, or none. A shape
    /// fitted to paint needs the scan's surface; its fit is kept until its
    /// shape, its paint or the surface changes, since it may be fitted to
    /// thousands of points.
    /// </summary>
    public static FitMeasure.Fitted? FitOf(Annotation annotation, SurfaceGraph? graph = null)
    {
        if (annotation.Kind != AnnotationKind.Fit || annotation.Fit == null) return null;
        if (!FitMeasure.FromPaint(annotation)) return FitMeasure.Of(annotation.Fit, annotation.Path, out _);
        if (graph == null || annotation.PaintedOf != graph.PointCount) return null;
        int hash = 17;
        foreach (int n in annotation.Painted) hash = unchecked(hash * 31 + n);
        string key = $"{annotation.Fit}|{annotation.PaintedOf}|{annotation.Painted.Count}|{hash}";
        lock (PaintFits)
        {
            if (PaintFits.TryGetValue(annotation.Id, out var kept) && kept.Key == key && ReferenceEquals(kept.Graph, graph)) return kept.Fit;
        }
        FitMeasure.Fitted? fit = FitMeasure.Of(annotation, graph, out _);
        lock (PaintFits) PaintFits[annotation.Id] = (key, graph, fit);
        return fit;
    }

    /// <summary>Shapes fitted to paint, by feature: what they were fitted to, and the fit.</summary>
    private static readonly Dictionary<string, (string Key, SurfaceGraph Graph, FitMeasure.Fitted? Fit)> PaintFits = new();

    /// <summary>Draw these annotations afresh.</summary>
    /// <param name="graph">The model's surface, needed for areas, paint and for lifting lines clear of the surface; may be null while it is being prepared.</param>
    /// <param name="subjectRadius">The model's size, which sets how large the marks are.</param>
    public void Show(IEnumerable<Annotation> annotations, SurfaceGraph? graph, float subjectRadius, bool names, string selectedId)
    {
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _hits.Clear();
        _outlines.Clear();
        _regions.Clear();
        if (!ReferenceEquals(graph, _patchesFor))
        {
            _patches.Clear();
            _patchesFor = graph;
        }

        List<FeatureLabels.Entry> entries = new();
        _lift = subjectRadius * 0.004f;
        float lift = _lift;
        foreach (Annotation annotation in annotations.Where(a => a.Shown || ShowAnyway?.Contains(a.Id) == true))
        {
            Color colour = ColourOf(annotation);
            bool selected = annotation.Id == selectedId;
            Vector3 start = V(annotation.Start);
            Vector3 normal = annotation.Normal.Length == 3 ? V(annotation.Normal).Normalized() : Vector3.Up;
            Vector3 anchor = start;
            List<Vector3> hits = new() { start };
            List<(Vector3 Point, Vector3 Normal)> facing = new() { (start, normal) };
            List<(Vector3 At, string Text)> figures = new();
            Node3D group = new() { Name = "f_" + annotation.Id };
            AddChild(group);

            switch (annotation.Kind)
            {
                case AnnotationKind.Point:
                    AddBall(group, start + normal * lift, subjectRadius * (selected ? 0.017f : 0.012f), Flat(colour));
                    break;

                case AnnotationKind.Line:
                {
                    List<Vector3> path = annotation.Path.Count >= 2 ? annotation.Path.Select(V).ToList()
                        : new List<Vector3> { start, annotation.Stop.Length == 3 ? V(annotation.Stop) : start };
                    // Lift each point of the cord off the surface along the surface's own direction there.
                    facing.Clear();
                    for (int i = 0; i < path.Count; i++)
                    {
                        Vector3 away = normal;
                        bool known = false;
                        if (graph != null)
                        {
                            int point = graph.NearestPoint(path[i].X, path[i].Y, path[i].Z);
                            if (point >= 0) { away = V(graph.NormalOf(point)); known = true; }
                        }
                        // The name shows while any part of the line faces the viewer; without the surface it always shows.
                        if (known && (i == 0 || i == path.Count - 1 || i % 8 == 0)) facing.Add((path[i], away));
                        path[i] += away * lift * 1.5f;
                    }
                    if (facing.Count < 2) facing.Clear();
                    AddCord(group, path, subjectRadius * (selected ? 0.006f : 0.004f), Flat(colour));
                    if (Bands != null && Bands.TryGetValue(annotation.Id, out float band) && band > 0f) AddCord(group, Thinned(path, band * 0.5f), band, Flat(colour, 0.22f));
                    AddBall(group, path[0], subjectRadius * 0.008f, Flat(colour));
                    AddBall(group, path[^1], subjectRadius * 0.008f, Flat(colour));
                    anchor = path[path.Count / 2];
                    hits = path.Where((_, i) => i % Math.Max(1, path.Count / 40) == 0).Append(path[^1]).ToList();
                    _outlines.Add((annotation.Id, path, false));
                    break;
                }

                case AnnotationKind.Area:
                    if (graph != null && annotation.Radius > 0)
                    {
                        string key = $"{annotation.Id}|{annotation.Radius}|{annotation.Start[0]}|{annotation.Start[1]}|{annotation.Start[2]}";
                        if (!_patches.TryGetValue(key, out List<int>? patch))
                        {
                            int centre = graph.NearestPoint(start.X, start.Y, start.Z);
                            _patches[key] = patch = graph.Patch(centre, annotation.Radius);
                        }
                        AddPatch(group, "patch", graph, patch, lift, colour, selected ? 0.62f : 0.45f);
                        _regions.Add(new Region { Id = annotation.Id, Graph = graph, Triangles = patch });
                    }
                    AddBall(group, start + normal * lift, subjectRadius * 0.007f, Flat(colour));
                    break;

                case AnnotationKind.Brush:
                    DrawPaint(group, annotation, graph, selected);
                    break;

                case AnnotationKind.Distance:
                case AnnotationKind.Polygon:
                {
                    List<Vector3> points = annotation.Path.Count > 0 ? annotation.Path.Select(V).ToList() : new List<Vector3> { start };
                    bool closed = annotation.Kind == AnnotationKind.Polygon && points.Count >= 3;
                    StandardMaterial3D solid = Flat(colour, 1f, overModel: true);
                    foreach (Vector3 point in points) AddBall(group, point, subjectRadius * 0.008f, solid);
                    List<Vector3> run = closed ? points.Append(points[0]).ToList() : points;
                    if (run.Count >= 2) AddCord(group, run, subjectRadius * (selected ? 0.0045f : 0.003f), solid);
                    Vector3 centroid = points.Aggregate(Vector3.Zero, (sum, p) => sum + p) / points.Count;
                    if (closed)
                    {
                        // A see-through fill, as a fan from the middle of the outline.
                        List<Vector3> vertices = new() { centroid };
                        vertices.AddRange(points);
                        List<int> indices = new();
                        for (int i = 0; i < points.Count; i++) indices.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % points.Count });
                        AddMesh(group, "fill", vertices, indices, Flat(colour, selected ? 0.34f : 0.22f, overModel: true));
                    }
                    List<double> steps = Measure.Steps(annotation.Path, closed);
                    if (steps.Count > 1 && annotation.Figures)
                        for (int i = 0; i < steps.Count; i++)
                            figures.Add(((run[i] + run[i + 1]) * 0.5f, Measure.Show(steps[i])));
                    anchor = closed ? centroid : run.Count >= 2 ? (run[(run.Count - 1) / 2] + run[(run.Count - 1) / 2 + 1]) * 0.5f : points[0];
                    hits = run.Concat(figures.Select(f => f.At)).ToList();
                    if (points.Count >= 2) _outlines.Add((annotation.Id, points, closed));
                    facing.Clear();
                    break;
                }

                case AnnotationKind.Angle when annotation.Path.Count == 4:
                {
                    // Between two lines: each drawn on its own; the name between their middles.
                    List<Vector3> points = annotation.Path.Select(V).ToList();
                    StandardMaterial3D solid = Flat(colour, 1f, overModel: true);
                    foreach (Vector3 point in points) AddBall(group, point, subjectRadius * 0.008f, solid);
                    float width = subjectRadius * (selected ? 0.0045f : 0.003f);
                    List<Vector3> first = new() { points[0], points[1] }, second = new() { points[2], points[3] };
                    AddCord(group, first, width, solid);
                    if (points[2].DistanceTo(points[3]) > 0f) AddCord(group, second, width, solid);
                    anchor = ((points[0] + points[1]) * 0.5f + (points[2] + points[3]) * 0.5f) * 0.5f;
                    hits = points.Append(anchor).ToList();
                    _outlines.Add((annotation.Id, first, false));
                    if (points[2].DistanceTo(points[3]) > 0f) _outlines.Add((annotation.Id, second, false));
                    facing.Clear();
                    break;
                }

                case AnnotationKind.Angle:
                {
                    // Two arms from the corner (the second point), and an arc between them at the corner, as a protractor shows it.
                    List<Vector3> points = annotation.Path.Count > 0 ? annotation.Path.Select(V).ToList() : new List<Vector3> { start };
                    StandardMaterial3D solid = Flat(colour, 1f, overModel: true);
                    foreach (Vector3 point in points) AddBall(group, point, subjectRadius * 0.008f, solid);
                    if (points.Count >= 2) AddCord(group, points, subjectRadius * (selected ? 0.0045f : 0.003f), solid);
                    anchor = points.Count >= 2 ? points[1] : points[0];
                    if (points.Count == 3 && ArcAt(points[1], points[0], points[2], normal) is { } arc)
                    {
                        AddCord(group, arc, subjectRadius * 0.0025f, solid);
                        anchor = arc[arc.Count / 2];
                    }
                    hits = points.ToList();
                    if (points.Count == 3) hits.Add(anchor);
                    if (points.Count >= 2) _outlines.Add((annotation.Id, points, false));
                    facing.Clear();
                    break;
                }

                case AnnotationKind.Fit:
                {
                    // The spots, and the shape fitted to them: drawn see-through and edged, plainly not bone.
                    // A shape fitted to paint has no spots of its own to draw: the paint is the brush's.
                    List<Vector3> spots = annotation.Path.Select(V).ToList();
                    StandardMaterial3D solid = Flat(colour, 1f, overModel: true);
                    foreach (Vector3 spot in spots) AddBall(group, spot, subjectRadius * 0.008f, solid);
                    hits = spots.ToList();
                    facing.Clear();
                    if (FitOf(annotation, graph) is not { } fit) break;
                    Vector3 centre = V(fit.Centre);
                    float edge = subjectRadius * (selected ? 0.0035f : 0.0022f);
                    List<List<double[]>> rings = GlbAnnotations.FitRings(fit, subjectRadius);
                    foreach (List<double[]> ring in rings) AddCord(group, ring.Select(V).ToList(), edge, solid);
                    // A click on the shape's edges finds it, as a click on its spots does.
                    foreach (List<double[]> ring in rings) hits.AddRange(ring.Where((_, i) => i % 8 == 0).Select(V));
                    if (fit.Shape == FitMeasure.Cylinder)
                    {
                        // A see-through tube between the end rings, open at its ends, and the axis through it, a little longer.
                        Vector3 axis = V(fit.Normal).Normalized();
                        MeshInstance3D tube = new()
                        {
                            Name = "fill",
                            Mesh = new CylinderMesh { TopRadius = (float)fit.Radius, BottomRadius = (float)fit.Radius, Height = (float)Math.Max(fit.Length, 1e-6), RadialSegments = 48, Rings = 1, CapTop = false, CapBottom = false },
                            MaterialOverride = Flat(colour, selected ? 0.22f : 0.14f, overModel: true),
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                            Position = centre,
                            // The mesh stands along y; turned the shortest way onto the axis (whose largest part is positive, so never straight down).
                            Basis = new Basis(new Quaternion(Vector3.Up, axis)),
                        };
                        group.AddChild(tube);
                        float reach = (float)fit.Length * 0.5f + (float)fit.Radius * 0.3f;
                        AddCord(group, new List<Vector3> { centre - axis * reach, centre + axis * reach }, subjectRadius * 0.0018f, solid);
                        _outlines.Add((annotation.Id, rings[1].Select(V).ToList(), true));
                        _outlines.Add((annotation.Id, new List<Vector3> { centre - axis * reach, centre + axis * reach }, false));
                    }
                    if (fit.Shape == FitMeasure.Sphere)
                    {
                        MeshInstance3D ball = new()
                        {
                            Name = "fill",
                            Mesh = new SphereMesh { Radius = (float)fit.Radius, Height = (float)fit.Diameter, RadialSegments = 48, Rings = 24 },
                            MaterialOverride = Flat(colour, selected ? 0.22f : 0.14f, overModel: true),
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                            Position = centre,
                        };
                        group.AddChild(ball);
                    }
                    else if (fit.Shape == FitMeasure.Plane)
                    {
                        List<Vector3> square = rings[0].Take(4).Select(V).ToList();
                        AddMesh(group, "fill", square, new List<int> { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }, Flat(colour, selected ? 0.3f : 0.18f, overModel: true));
                    }
                    if (fit.Shape != FitMeasure.Plane) AddBall(group, centre, subjectRadius * 0.006f, solid);
                    anchor = fit.Shape == FitMeasure.Sphere ? centre + normal * (float)fit.Radius : V(rings[0][0]);
                    if (fit.Shape == FitMeasure.Plane) anchor = centre;
                    hits.Add(anchor);
                    hits.Add(centre);
                    if (fit.Shape != FitMeasure.Sphere) _outlines.Add((annotation.Id, rings[0].Select(V).ToList(), true));
                    break;
                }

                case AnnotationKind.Height:
                {
                    // The point, the square from it to its foot on the plane or the line, and the plane (see-through, edged) or the chord.
                    StandardMaterial3D solid = Flat(colour, 1f, overModel: true);
                    float width = subjectRadius * (selected ? 0.0045f : 0.003f);
                    // A plane taken from another feature is kept as three points on it that nobody picked: they are not marked.
                    List<Vector3> marked = (annotation.Height == HeightMeasure.Taken ? annotation.Path.Skip(3) : annotation.Path).Select(V).ToList();
                    foreach (Vector3 mark in marked) AddBall(group, mark, subjectRadius * 0.008f, solid);
                    hits = marked.ToList();
                    facing.Clear();
                    if (HeightMeasure.Of(annotation) is not { } height)
                    {
                        // Still being picked: the chord so far, or the plane's three points joined.
                        List<Vector3> picked = annotation.Path.Select(V).ToList();
                        if (annotation.Height == HeightMeasure.Line && picked.Count >= 2) AddCord(group, picked.Take(2).ToList(), width, solid);
                        if (annotation.Height == HeightMeasure.Plane && picked.Count >= 2) AddCord(group, picked.Count >= 3 ? picked.Take(3).Append(picked[0]).ToList() : picked, subjectRadius * 0.002f, solid);
                        break;
                    }
                    Vector3 point = V(height.Point), foot = V(height.Foot);
                    if (point.DistanceTo(foot) > 0f) AddCord(group, new List<Vector3> { point, foot }, width, solid);
                    AddBall(group, foot, subjectRadius * 0.005f, solid);
                    if (height.Way == HeightMeasure.Line)
                    {
                        List<Vector3> chord = annotation.Path.Take(2).Select(V).ToList();
                        AddCord(group, chord, width, solid);
                        if (HeightMeasure.ChordCarriedOn(height, annotation.Path) is { } beyond) AddCord(group, beyond.Select(V).ToList(), subjectRadius * 0.0015f, solid);
                        _outlines.Add((annotation.Id, chord, false));
                    }
                    else
                    {
                        List<Vector3> square = HeightMeasure.Square(height, annotation.Path, subjectRadius).Select(V).ToList();
                        AddMesh(group, "fill", square.Take(4).ToList(), new List<int> { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }, Flat(colour, selected ? 0.3f : 0.18f, overModel: true));
                        AddCord(group, square, subjectRadius * 0.0022f, solid);
                        if (height.Way == HeightMeasure.Plane) AddCord(group, annotation.Path.Take(3).Append(annotation.Path[0]).Select(V).ToList(), subjectRadius * 0.0015f, solid);
                        hits.AddRange(square.Take(4));
                    }
                    anchor = (point + foot) * 0.5f;
                    hits.Add(anchor);
                    hits.Add(foot);
                    _outlines.Add((annotation.Id, new List<Vector3> { point, foot }, false));
                    break;
                }

                case AnnotationKind.Board:
                {
                    // Two plates square to the direction, closed on the scan, and the line between their middles: the reading.
                    List<Vector3> touches = annotation.Path.Select(V).ToList();
                    StandardMaterial3D solid = Flat(colour, 1f, overModel: true);
                    foreach (Vector3 touch in touches) AddBall(group, touch, subjectRadius * 0.008f, solid);
                    if (BoardMeasure.Plates(annotation) is not { } plates) break;
                    Vector3 low = V(plates.Low), high = V(plates.High), axis = V(plates.Axis).Normalized();
                    Vector3 u = V(BoardMeasure.Square(plates.Axis)).Normalized(), w = axis.Cross(u).Normalized();
                    float half = subjectRadius * 0.3f;
                    foreach (Vector3 middle in new[] { low, high })
                    {
                        Vector3[] corners = { middle - u * half - w * half, middle + u * half - w * half, middle + u * half + w * half, middle - u * half + w * half };
                        AddMesh(group, "fill", corners.ToList(), new List<int> { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }, Flat(colour, selected ? 0.3f : 0.18f));
                        AddCord(group, corners.Append(corners[0]).ToList(), subjectRadius * 0.0022f, solid);
                    }
                    AddCord(group, new List<Vector3> { low, high }, subjectRadius * (selected ? 0.0045f : 0.003f), solid);
                    anchor = (low + high) * 0.5f;
                    hits = touches.Concat(new[] { low, high, anchor }).ToList();
                    _outlines.Add((annotation.Id, new List<Vector3> { low, high }, false));
                    facing.Clear();
                    break;
                }

                case AnnotationKind.Section:
                {
                    // The line the plane cuts from the scan, drawn over the model like a measurement.
                    if (OutlineOf(annotation, graph) is not { } outline)
                    {
                        AddBall(group, start, subjectRadius * 0.008f, Flat(colour, 1f, overModel: true));
                        facing.Clear();
                        break;
                    }
                    List<Vector3> ends = new();
                    foreach (SectionLoop loop in outline.Loops)
                    {
                        int count = loop.PointCount, steps = loop.Closed ? count : count - 1;
                        for (int i = 0; i < steps; i++)
                        {
                            int j = (i + 1) % count;
                            ends.Add(new Vector3((float)loop.Points[i * 3], (float)loop.Points[i * 3 + 1], (float)loop.Points[i * 3 + 2]));
                            ends.Add(new Vector3((float)loop.Points[j * 3], (float)loop.Points[j * 3 + 1], (float)loop.Points[j * 3 + 2]));
                        }
                    }
                    AddLines(group, "section", ends, Flat(selected ? colour.Lightened(0.25f) : colour, 1f, overModel: true));
                    anchor = V(outline.Middle());
                    // The largest outline, thinned to a few dozen points, is where a click on the feature is looked for.
                    SectionLoop largest = outline.Loops[0];
                    int every = Math.Max(1, largest.PointCount / 60);
                    List<Vector3> seen = new();
                    for (int i = 0; i < largest.PointCount; i += every)
                        seen.Add(new Vector3((float)largest.Points[i * 3], (float)largest.Points[i * 3 + 1], (float)largest.Points[i * 3 + 2]));
                    hits = seen.Append(anchor).ToList();
                    if (seen.Count >= 2) _outlines.Add((annotation.Id, seen, largest.Closed && seen.Count >= 3));
                    facing.Clear();
                    break;
                }
            }
            _hits.Add((annotation.Id, hits));

            if (!names) continue;
            string name = annotation.Name.Trim(), value = annotation.Kind == AnnotationKind.Section ? SectionValueOf(annotation, graph) : ValueOf(annotation, graph);
            if (annotation.Kind == AnnotationKind.Line) value = "";   // A line's length is in its details, not on the model.
            string text = name.Length > 0 && value.Length > 0 ? $"{name}: {value}" : name + value;
            if (text.Length == 0) continue;
            string note = annotation.Note.Trim();
            bool covered = Covered?.Contains(annotation.Id) == true;
            if (covered) text = CoveredTag;
            entries.Add(new FeatureLabels.Entry
            {
                Id = annotation.Id,
                Text = text,
                Tip = covered ? "Its name is covered. Click to show it." : (note.Length > 0 ? note + "\n\n" : "") + "Drag to move this label. Double-click to edit. Right-click for more.",
                Colour = colour,
                Anchor = anchor,
                // A measurement's name starts further out, clear of the figures on its own steps.
                At = annotation.Label.Length == 3 ? V(annotation.Label)
                    : DefaultLabelPlace(anchor, normal, subjectRadius * (figures.Count > 0 ? 2.2f : 1f)),
                Facing = facing,
                Selected = selected,
            });
            foreach ((Vector3 at, string figure) in figures)
                entries.Add(new FeatureLabels.Entry { Id = annotation.Id, Text = figure, Colour = colour, Anchor = at, At = at, Minor = true });
        }
        _lastEntries = entries;
        Labels?.SetEntries(entries, this);
    }

    /// <summary>Where a name hovers until it is moved: a little way off the surface.</summary>
    public static Vector3 DefaultLabelPlace(Vector3 anchor, Vector3 normal, float subjectRadius)
    {
        // Out from the surface and a little to one side, so that the name does not sit over its own feature
        // when the feature is seen square-on. "To one side" is upward along the surface where there is an upward.
        Vector3 along = Vector3.Up - normal * normal.Dot(Vector3.Up);
        if (along.LengthSquared() < 0.01f) along = Vector3.Right - normal * normal.Dot(Vector3.Right);
        return anchor + (normal + along.Normalized()) * subjectRadius * 0.12f;
    }

    /// <summary>Redraw only the paint of one brush feature: quick enough to follow the brush.</summary>
    public void UpdatePaint(Annotation annotation, SurfaceGraph? graph, bool selected)
    {
        if (GetNodeOrNull<Node3D>("f_" + annotation.Id) is not { } group) return;
        if (group.GetNodeOrNull("paint") is { } old)
        {
            group.RemoveChild(old);
            old.QueueFree();
        }
        DrawPaint(group, annotation, graph, selected);
    }

    private void DrawPaint(Node3D group, Annotation annotation, SurfaceGraph? graph, bool selected)
    {
        if (graph == null) return;
        IReadOnlyCollection<int>? points = LivePaintId == annotation.Id && LivePaint != null ? LivePaint
            : annotation.PaintedOf == graph.PointCount ? Measure.FromRuns(annotation.Painted, graph.PointCount) : null;
        // What the paint covers is kept, so that a right-click anywhere on it finds this feature.
        _regions.RemoveAll(r => r.Id == annotation.Id);
        if (points == null || points.Count == 0) return;
        // The brush's own set changes as it paints, so a copy is kept of how it stands now.
        _regions.Add(new Region { Id = annotation.Id, Graph = graph, Points = ReferenceEquals(points, LivePaint) ? new HashSet<int>(points) : points });
        AddPatch(group, "paint", graph, graph.TrianglesAmong(points), _lift, ColourOf(annotation), selected ? 0.66f : 0.5f);
    }

    /// <summary>
    /// The shown feature nearest a spot in the window, or "": within a few
    /// pixels of one of its marks, or on the line it draws between them.
    /// </summary>
    public string FeatureNear(Vector2 screen, Camera3D camera, float within = 18f)
    {
        string best = "";
        float bestDistance = within;
        foreach ((string id, List<Vector3> points) in _hits)
            foreach (Vector3 point in points)
            {
                Vector3 world = GlobalTransform * point;
                if (camera.IsPositionBehind(world)) continue;
                float distance = camera.UnprojectPosition(world).DistanceTo(screen);
                if (distance < bestDistance) { bestDistance = distance; best = id; }
            }
        if (best.Length > 0) return best;

        // On the line itself, between its marks: a little closer is asked for than beside a mark.
        bestDistance = Math.Min(within, OnLineWithin);
        foreach ((string id, List<Vector3> path, bool closed) in _outlines)
        {
            List<Vector2>? flat = OnScreen(path, camera);
            if (flat == null) continue;
            int steps = closed ? flat.Count : flat.Count - 1;
            for (int i = 0; i < steps; i++)
            {
                float distance = DistanceToStep(screen, flat[i], flat[(i + 1) % flat.Count]);
                if (distance < bestDistance) { bestDistance = distance; best = id; }
            }
        }
        return best;
    }

    /// <summary>How close to a feature's line the pointer must be to count as on it, in pixels.</summary>
    public const float OnLineWithin = 10f;

    /// <summary>
    /// The shown feature whose region holds a spot in the window, or "": the
    /// surface an area or a painted area covers, or the inside of a polygon.
    /// Where regions overlap, the one chosen in the list wins, then the
    /// smallest by its size on the model, so that a small feature inside a
    /// large one can be reached.
    /// </summary>
    /// <param name="surfacePoint">The surface point under the spot, or -1 when the spot is not on the model or the surface is not prepared.</param>
    public string FeatureUnder(Vector2 screen, Camera3D camera, int surfacePoint, string selectedId = "")
    {
        List<(string Id, double Size)> found = new();
        if (surfacePoint >= 0)
            foreach (Region region in _regions)
                if (region.Covers(surfacePoint)) found.Add((region.Id, region.Size));
        // A polygon is drawn over the model, so it is where it is seen, whatever is behind it.
        foreach ((string id, List<Vector3> path, bool closed) in _outlines)
        {
            if (!closed || OnScreen(path, camera) is not { } flat || !Inside(screen, flat)) continue;
            found.Add((id, Measure.PolygonArea(path.Select(p => new double[] { p.X, p.Y, p.Z }).ToList())));
        }
        if (found.Any(f => f.Id == selectedId)) return selectedId;
        return found.Count > 0 ? found.OrderBy(f => f.Size).First().Id : "";
    }

    /// <summary>A run of points as seen in the window, or null if any of it is behind the viewer.</summary>
    private List<Vector2>? OnScreen(List<Vector3> path, Camera3D camera)
    {
        List<Vector2> flat = new(path.Count);
        foreach (Vector3 point in path)
        {
            Vector3 world = GlobalTransform * point;
            if (camera.IsPositionBehind(world)) return null;
            flat.Add(camera.UnprojectPosition(world));
        }
        return flat;
    }

    private static float DistanceToStep(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 along = b - a;
        float length = along.LengthSquared();
        float t = length < 1e-6f ? 0f : Mathf.Clamp((point - a).Dot(along) / length, 0f, 1f);
        return point.DistanceTo(a + along * t);
    }

    private static bool Inside(Vector2 point, List<Vector2> outline)
    {
        bool inside = false;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            Vector2 a = outline[i], b = outline[j];
            if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    /// <summary>
    /// The points of an arc at a corner, from the arm toward one end to the
    /// arm toward the other, a third of the shorter arm out: none when an arm
    /// has no length. A straight angle turns about the side the surface faces.
    /// </summary>
    public static List<Vector3>? ArcAt(Vector3 corner, Vector3 end, Vector3 otherEnd, Vector3 facing)
    {
        Vector3 toA = end - corner, toB = otherEnd - corner;
        float reach = Mathf.Min(toA.Length(), toB.Length()) / 3f;
        if (reach <= 0f || float.IsNaN(reach)) return null;
        Vector3 u = toA.Normalized(), w = toB.Normalized();
        float angle = u.AngleTo(w);
        if (angle < 1e-4f) return null;
        Vector3 axis = u.Cross(w);
        if (axis.LengthSquared() < 1e-10f)
        {
            axis = u.Cross(facing);
            if (axis.LengthSquared() < 1e-10f) axis = u.Cross(Mathf.Abs(u.Y) < 0.9f ? Vector3.Up : Vector3.Right);
        }
        axis = axis.Normalized();
        int steps = Mathf.Max(6, Mathf.CeilToInt(angle / Mathf.Pi * 36f));
        List<Vector3> arc = new(steps + 1);
        for (int i = 0; i <= steps; i++) arc.Add(corner + u.Rotated(axis, angle * i / steps) * reach);
        return arc;
    }

    private static void AddBall(Node3D parent, Vector3 at, float radius, Material material)
    {
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 20, Rings = 10 },
            Position = at,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>
    /// A run of points with those nearer than a step to the one kept before
    /// left out (its ends kept): a wide cord then runs smoothly along a line
    /// that follows the mesh's edges.
    /// </summary>
    private static List<Vector3> Thinned(List<Vector3> path, float step)
    {
        if (path.Count <= 2 || step <= 0f) return path;
        List<Vector3> kept = new() { path[0] };
        for (int i = 1; i < path.Count - 1; i++)
            if (path[i].DistanceTo(kept[^1]) >= step) kept.Add(path[i]);
        kept.Add(path[^1]);
        return kept;
    }

    /// <summary>A six-sided cord through a run of points.</summary>
    private static void AddCord(Node3D parent, List<Vector3> path, float radius, Material material)
    {
        if (path.Count < 2) return;
        const int sides = 6;
        List<Vector3> vertices = new();
        List<int> indices = new();
        Vector3 side = Vector3.Zero;
        for (int i = 0; i < path.Count; i++)
        {
            Vector3 along = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).Normalized();
            if (along == Vector3.Zero) along = Vector3.Up;
            // Carry the ring's orientation along the cord so it does not twist.
            side = i == 0 || side == Vector3.Zero
                ? along.Cross(Mathf.Abs(along.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized()
                : (side - along * side.Dot(along)).Normalized();
            if (side == Vector3.Zero) side = along.Cross(Mathf.Abs(along.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
            Vector3 other = along.Cross(side);
            for (int s = 0; s < sides; s++)
            {
                float angle = Mathf.Tau * s / sides;
                vertices.Add(path[i] + (side * Mathf.Cos(angle) + other * Mathf.Sin(angle)) * radius);
            }
            if (i == 0) continue;
            int ring = i * sides, previous = ring - sides;
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                indices.AddRange(new[] { previous + s, ring + s, ring + next, previous + s, ring + next, previous + next });
            }
        }
        AddMesh(parent, "cord", vertices, indices, material);
    }

    private static void AddPatch(Node3D parent, string name, SurfaceGraph graph, List<int> triangles, float lift, Color colour, float alpha)
    {
        if (triangles.Count == 0) return;
        Dictionary<int, int> used = new();
        List<Vector3> vertices = new();
        List<int> indices = new(triangles.Count * 3);
        int Corner(int point)
        {
            if (!used.TryGetValue(point, out int index))
            {
                index = vertices.Count;
                used[point] = index;
                vertices.Add(V(graph.PositionOf(point)) + V(graph.NormalOf(point)) * lift);
            }
            return index;
        }
        foreach (int triangle in triangles)
        {
            (int a, int b, int c) = graph.CornersOf(triangle);
            indices.Add(Corner(a)); indices.Add(Corner(b)); indices.Add(Corner(c));
        }
        AddMesh(parent, name, vertices, indices, Flat(colour, alpha));
    }

    /// <summary>Straight lines, one for each pair of points, a pixel wide.</summary>
    private static void AddLines(Node3D parent, string name, List<Vector3> ends, Material material)
    {
        if (ends.Count < 2) return;
        Godot.Collections.Array arrays = new();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = ends.ToArray();
        ArrayMesh mesh = new();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        parent.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static void AddMesh(Node3D parent, string name, List<Vector3> vertices, List<int> indices, Material material)
    {
        Godot.Collections.Array arrays = new();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        ArrayMesh mesh = new();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        MeshInstance3D instance = new() { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        // Several cords can share a parent; only the paint and the patch are looked up by name.
        if (name is "paint" or "patch" or "fill") instance.Name = name;
        parent.AddChild(instance);
    }
}
