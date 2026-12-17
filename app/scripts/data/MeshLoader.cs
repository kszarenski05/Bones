// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.Data;

/// <summary>Loads a scan from a .glb file on disk while the app is running.</summary>
public static class MeshLoader
{
    /// <summary>Set on a loaded scan that carries no colour of its own.</summary>
    public const string NoColourMark = "bones_no_colour";

    public static Node3D? LoadGlb(string absolutePath, out string problem)
    {
        problem = "";
        if (!System.IO.File.Exists(absolutePath))
        {
            problem = "File not found: " + absolutePath;
            return null;
        }

        GltfDocument document = new();
        GltfState state = new();
        // Flag 64 turns off the engine's mesh compression, which would otherwise round
        // every point to one of 65,536 steps across the bone. Scans are shown exactly as stored.
        const uint KeepFullPrecision = 64;
        Error error = document.AppendFromFile(absolutePath, state, KeepFullPrecision);
        if (error != Error.Ok)
        {
            problem = $"Could not read {absolutePath} ({error}).";
            return null;
        }

        if (document.GenerateScene(state) is Node3D scene)
        {
            // Features written into the file for other programs are not part of the scan: the
            // app draws its own from the model's settings. Take them out, and do not count their materials.
            int featureMaterials = 0;
            if (scene.FindChild(Bones.Core.GlbAnnotations.RootName, recursive: true, owned: false) is { } features)
            {
                features.GetParent()?.RemoveChild(features);
                features.Free();
                if (state.Json.TryGetValue("extras", out Variant extras) && extras.VariantType == Variant.Type.Dictionary
                    && extras.AsGodotDictionary().TryGetValue(Bones.Core.GlbAnnotations.Key, out Variant marks) && marks.VariantType == Variant.Type.Dictionary
                    && marks.AsGodotDictionary().TryGetValue("materials", out Variant before))
                    featureMaterials = state.GetMaterials().Count - before.AsInt32();
            }
            if (state.GetMaterials().Count - featureMaterials <= 0) scene.SetMeta(NoColourMark, true);
            return scene;
        }
        problem = "The file loaded but contains no 3D scene: " + absolutePath;
        return null;
    }

    /// <summary>
    /// Give every mesh of a loaded scan a surface that clicks can land on,
    /// matching the real geometry exactly. For a dense scan this is the
    /// slowest part of getting it ready, which is why it can be done on
    /// another thread, before the scan is put on show. A mesh that already
    /// has one is left alone.
    /// </summary>
    public static void AddSurfacesToClick(Node node)
    {
        if (node is MeshInstance3D { Mesh: not null } mesh && !HasSurfaceToClick(mesh) && mesh.Mesh.CreateTrimeshShape() is { } shape)
        {
            StaticBody3D body = new() { Name = mesh.Name + "_col" };
            body.AddChild(new CollisionShape3D { Name = "CollisionShape3D", Shape = shape });
            mesh.AddChild(body);
        }
        foreach (Node child in node.GetChildren())
        {
            if (child is not StaticBody3D) AddSurfacesToClick(child);
        }
    }

    /// <summary>A part of a mesh's surface, as triangles (three points each), to be made clickable.</summary>
    public sealed class SurfacePiece
    {
        public MeshInstance3D Mesh = null!;
        public Vector3[] Faces = System.Array.Empty<Vector3>();
    }

    /// <summary>
    /// Cut the surface of a loaded scan into pieces of a few thousand
    /// triangles, neighbours kept together. Building the whole of a dense
    /// scan's click surface at once holds the window up for a second or
    /// more; a piece takes a few thousandths, so they can be built a few
    /// to a frame once the scan is on show. Safe on another thread.
    /// </summary>
    public static void CutSurfacesToClick(Node node, System.Collections.Generic.Queue<SurfacePiece> pieces, int trianglesInAPiece = 6000)
    {
        if (node is MeshInstance3D { Mesh: not null } mesh && !HasSurfaceToClick(mesh))
        {
            // The body the pieces will hang from is there from the start, so the scan counts as having its click surface in hand.
            mesh.AddChild(new StaticBody3D { Name = mesh.Name + "_col" });
            Vector3[] faces = mesh.Mesh.GetFaces();
            int triangles = faces.Length / 3;
            if (triangles > 0)
            {
                // Order the triangles along the mesh's longest side, so each piece is a slab of neighbours.
                Vector3 low = faces[0], high = faces[0];
                foreach (Vector3 point in faces)
                {
                    low = new Vector3(Mathf.Min(low.X, point.X), Mathf.Min(low.Y, point.Y), Mathf.Min(low.Z, point.Z));
                    high = new Vector3(Mathf.Max(high.X, point.X), Mathf.Max(high.Y, point.Y), Mathf.Max(high.Z, point.Z));
                }
                Vector3 size = high - low;
                int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
                float[] keys = new float[triangles];
                int[] order = new int[triangles];
                for (int t = 0; t < triangles; t++)
                {
                    keys[t] = faces[t * 3][axis] + faces[t * 3 + 1][axis] + faces[t * 3 + 2][axis];
                    order[t] = t;
                }
                System.Array.Sort(keys, order);
                for (int start = 0; start < triangles; start += trianglesInAPiece)
                {
                    int count = System.Math.Min(trianglesInAPiece, triangles - start);
                    Vector3[] part = new Vector3[count * 3];
                    for (int i = 0; i < count; i++)
                    {
                        int from = order[start + i] * 3;
                        part[i * 3] = faces[from];
                        part[i * 3 + 1] = faces[from + 1];
                        part[i * 3 + 2] = faces[from + 2];
                    }
                    pieces.Enqueue(new SurfacePiece { Mesh = mesh, Faces = part });
                }
            }
        }
        foreach (Node child in node.GetChildren())
        {
            if (child is not StaticBody3D) CutSurfacesToClick(child, pieces, trianglesInAPiece);
        }
    }

    /// <summary>Make one piece of a scan's surface clickable. On the main thread.</summary>
    public static void AddPiece(SurfacePiece piece)
    {
        if (!GodotObject.IsInstanceValid(piece.Mesh)) return;
        StaticBody3D? body = null;
        foreach (Node child in piece.Mesh.GetChildren())
            if (child is StaticBody3D found) { body = found; break; }
        if (body == null)
        {
            body = new StaticBody3D { Name = piece.Mesh.Name + "_col" };
            piece.Mesh.AddChild(body);
        }
        body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = piece.Faces } });
    }

    public static bool HasSurfaceToClick(MeshInstance3D mesh)
    {
        foreach (Node child in mesh.GetChildren())
            if (child is StaticBody3D) return true;
        return false;
    }
}
