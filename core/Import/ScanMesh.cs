// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;

namespace Bones.Core.Import;

/// <summary>
/// A scan as read from a file: points, triangles, and whatever colour data
/// the file carries. Triangles are counter-clockwise when seen from outside.
/// </summary>
public sealed class ScanMesh
{
    /// <summary>x, y, z for each vertex.</summary>
    public float[] Positions = Array.Empty<float>();
    /// <summary>x, y, z for each vertex, or null if the file has no normals.</summary>
    public float[]? Normals;
    /// <summary>u, v for each vertex with v pointing up (the OBJ convention), or null.</summary>
    public float[]? Uvs;
    /// <summary>r, g, b, a for each vertex, or null.</summary>
    public byte[]? Colors;
    /// <summary>Three vertex numbers per triangle.</summary>
    public int[] Indices = Array.Empty<int>();
    /// <summary>Full path of the colour image the file points to, or empty.</summary>
    public string TexturePath = "";

    public int VertexCount => Positions.Length / 3;
    public int TriangleCount => Indices.Length / 3;

    /// <summary>Smallest and largest corner of the box around the scan.</summary>
    public (float[] Min, float[] Max) Bounds()
    {
        float[] min = { float.MaxValue, float.MaxValue, float.MaxValue };
        float[] max = { float.MinValue, float.MinValue, float.MinValue };
        for (int i = 0; i < Positions.Length; i += 3)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                float value = Positions[i + axis];
                if (value < min[axis]) min[axis] = value;
                if (value > max[axis]) max[axis] = value;
            }
        }
        return (min, max);
    }

    /// <summary>The longest side of the box around the scan, in the file's own units.</summary>
    public float LargestDimension()
    {
        if (VertexCount == 0) return 0f;
        (float[] min, float[] max) = Bounds();
        return Math.Max(max[0] - min[0], Math.Max(max[1] - min[1], max[2] - min[2]));
    }
}
