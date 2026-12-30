// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones.Model;

/// <summary>
/// The attachments drawn on the bone (Stage 10, piece 10d; board S7-attach):
/// each area where a muscle or ligament attaches, tinted in its role's
/// colour (origins red, insertions blue) and hatched, so that it reads as
/// drawn and never as bone. Drawn aids only: nothing of it is part of the
/// scan or saved with it. Lies in the scan's own coordinates, as the marks'
/// layer does.
/// </summary>
public partial class AttachmentLayer : Node3D
{
    /// <summary>An origin's tint, an insertion's, and one that says neither (a ligament's).</summary>
    public static readonly Color OriginTint = new("#E2574C"), InsertionTint = new("#3D7FD9"), NotSaidTint = new("#9B7FD6");
    /// <summary>The same, lighter, for words on a dark ground.</summary>
    public static readonly Color OriginWords = new("#FFB4AC"), InsertionWords = new("#A9C8F5"), NotSaidWords = new("#D2C2F2");

    public static Color TintOf(string role) => role == FactRoles.Origin ? OriginTint : role == FactRoles.Insertion ? InsertionTint : NotSaidTint;
    public static Color WordsOf(string role) => role == FactRoles.Origin ? OriginWords : role == FactRoles.Insertion ? InsertionWords : NotSaidWords;

    /// <summary>
    /// Hatched in the window's pixels, whatever the zoom: the tint, then a
    /// stripe of it stronger, slanting. Each role's stripes are shifted, so
    /// that where an origin and an insertion share an area their stripes
    /// alternate rather than one hiding the other.
    /// </summary>
    private const string HatchCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.89, 0.34, 0.3, 1.0);
uniform float spacing = 8.0;
uniform float phase = 0.0;
void fragment() {
    float d = mod(FRAGCOORD.x + FRAGCOORD.y + phase, spacing);
    float stripe = step(spacing * 0.5, d);
    ALBEDO = tint.rgb;
    ALPHA = mix(0.30, 0.82, stripe);
}
";
    private static Shader? _hatch;
    private readonly Dictionary<string, ShaderMaterial> _materials = new();

    /// <summary>One area drawn: its mark and role, its names, and where a name's line starts (a point of the area near its middle, and the surface's direction there).</summary>
    public sealed class Drawn
    {
        public string MarkId { get; init; } = "";
        public string Role { get; init; } = "";
        public List<AttachmentOnBone> Attachments { get; init; } = new();
        public Vector3 Anchor { get; init; }
        public Vector3 Normal { get; init; }
        public int Triangles { get; init; }
    }

    private readonly List<Drawn> _areas = new();
    /// <summary>The areas drawn now.</summary>
    public IReadOnlyList<Drawn> Areas => _areas;

    /// <summary>Take every area away.</summary>
    public void Clear()
    {
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _areas.Clear();
    }

    /// <summary>The hatched material of a role, made once.</summary>
    public ShaderMaterial MaterialOf(string role)
    {
        if (_materials.TryGetValue(role, out ShaderMaterial? made)) return made;
        _hatch ??= new Shader { Code = HatchCode };
        made = new ShaderMaterial { Shader = _hatch, RenderPriority = 6 };
        made.SetShaderParameter("tint", TintOf(role));
        made.SetShaderParameter("phase", role == FactRoles.Origin ? 0f : role == FactRoles.Insertion ? 4f : 2f);
        _materials[role] = made;
        return made;
    }

    /// <summary>Draw one area: the stretch of surface the points cover, lifted off the bone a little more than the marks are, so that it lies over them.</summary>
    public void AddArea(AttachmentArea area, SurfaceGraph graph, IReadOnlyCollection<int> points, float lift)
    {
        (List<Vector3> vertices, List<Vector3> normals, List<int> indices) = ShapeOf(graph, points, lift);
        if (indices.Count == 0) return;
        Godot.Collections.Array arrays = new();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        ArrayMesh mesh = new();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        AddChild(new MeshInstance3D
        {
            Name = $"a_{area.MarkId}_{(area.Role.Length > 0 ? area.Role : "said")}", Mesh = mesh, MaterialOverride = MaterialOf(area.Role),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        (Vector3 anchor, Vector3 normal) = SpotOf(vertices, normals);
        _areas.Add(new Drawn
        {
            MarkId = area.MarkId, Role = area.Role, Attachments = area.Attachments.ToList(), Anchor = anchor, Normal = normal, Triangles = indices.Count / 3,
        });
    }

    /// <summary>
    /// Where an area's name line starts and which way the area faces, for
    /// an area not drawn now (Facts' list asks whether each faces the view,
    /// one muscle alone or not); null for an empty area.
    /// </summary>
    public static (Vector3 Anchor, Vector3 Normal)? SpotOf(SurfaceGraph graph, IReadOnlyCollection<int> points, float lift)
    {
        (List<Vector3> vertices, List<Vector3> normals, List<int> indices) = ShapeOf(graph, points, lift);
        return indices.Count == 0 ? null : SpotOf(vertices, normals);
    }

    /// <summary>The stretch of surface some points cover, lifted off it: its corners, the way the surface faces at each, and three corners for each triangle.</summary>
    private static (List<Vector3> Vertices, List<Vector3> Normals, List<int> Indices) ShapeOf(SurfaceGraph graph, IReadOnlyCollection<int> points, float lift)
    {
        (List<float> places, List<float> ways, List<int> corners) = graph.ShapeOf(points);
        List<Vector3> vertices = new(places.Count / 3), normals = new(places.Count / 3);
        for (int i = 0; i < places.Count; i += 3)
        {
            Vector3 way = new(ways[i], ways[i + 1], ways[i + 2]);
            vertices.Add(new Vector3(places[i], places[i + 1], places[i + 2]) + way * lift);
            normals.Add(way.Normalized());
        }
        return (vertices, normals, corners);
    }

    /// <summary>The name's line starts at the corner nearest the area's middle, so that it lies on the area even when the area is curved; the area faces the way of its corners' normals together.</summary>
    private static (Vector3 Anchor, Vector3 Normal) SpotOf(List<Vector3> vertices, List<Vector3> normals)
    {
        Vector3 middle = vertices.Aggregate(Vector3.Zero, (sum, v) => sum + v) / vertices.Count;
        int nearest = 0;
        for (int i = 1; i < vertices.Count; i++)
            if (vertices[i].DistanceSquaredTo(middle) < vertices[nearest].DistanceSquaredTo(middle)) nearest = i;
        Vector3 facing = normals.Aggregate(Vector3.Zero, (sum, n) => sum + n);
        return (vertices[nearest], facing.LengthSquared() > 1e-12f ? facing.Normalized() : normals[nearest]);
    }
}
