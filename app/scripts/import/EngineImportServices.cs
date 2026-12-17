// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.IO;
using Bones.Core.Import;
using Godot;

namespace Bones.Import;

/// <summary>
/// The two import jobs that use the engine: choosing fewer triangles for a
/// very dense scan, and reading and scaling colour images.
/// </summary>
public sealed class EngineImportServices : IImportServices
{
    public int[] Reduce(ScanMesh mesh, int targetTriangles)
    {
        Vector3[] points = new Vector3[mesh.VertexCount];
        for (int i = 0; i < points.Length; i++)
            points[i] = new Vector3(mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]);

        Godot.Collections.Array arrays = new();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Index] = mesh.Indices;

        using SurfaceTool tool = new();
        tool.CreateFromArrays(arrays);
        // The reducer picks which of the scan's own points to keep; it never makes
        // new ones. The error limit is left wide open so the triangle count decides
        // when it stops; how far the result strays is measured afterwards.
        // The engine marks this call as outdated because it looks at point positions
        // only. That is what is wanted here: every kept point keeps its own normal,
        // colour and place on the colour image, carried over unchanged by the caller.
#pragma warning disable CS0618
        return tool.GenerateLod(1.0f, targetTriangles * 3);
#pragma warning restore CS0618
    }

    public PreparedTexture PrepareTexture(string path, int maxSide)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("The colour image could not be found: " + path, path);
        Image? image = Image.LoadFromFile(path);
        if (image == null || image.IsEmpty())
            throw new InvalidDataException("The colour image could not be read: " + Path.GetFileName(path) + ". PNG and JPEG images work best.");

        int width = image.GetWidth(), height = image.GetHeight();
        string extension = Path.GetExtension(path).ToLowerInvariant();
        bool usableAsIs = extension is ".png" or ".jpg" or ".jpeg";
        if (Math.Max(width, height) <= maxSide)
        {
            if (usableAsIs)
                return new PreparedTexture(File.ReadAllBytes(path), extension == ".png" ? "image/png" : "image/jpeg", width, height, "Used as it is, unchanged.");
            return new PreparedTexture(image.SavePngToBuffer(), "image/png", width, height,
                $"Converted from {extension.TrimStart('.').ToUpperInvariant()} to PNG without loss.");
        }

        double scale = (double)maxSide / Math.Max(width, height);
        int newWidth = Math.Max(1, (int)Math.Round(width * scale)), newHeight = Math.Max(1, (int)Math.Round(height * scale));
        if (image.IsCompressed()) image.Decompress();
        image.Resize(newWidth, newHeight, Image.Interpolation.Lanczos);
        bool hasTransparency = image.DetectAlpha() != Image.AlphaMode.None;
        byte[] bytes = hasTransparency ? image.SavePngToBuffer() : image.SaveJpgToBuffer(0.92f);
        return new PreparedTexture(bytes, hasTransparency ? "image/png" : "image/jpeg", newWidth, newHeight,
            $"Scaled down from {width} x {height} to fit the {maxSide}-pixel limit.");
    }
}
