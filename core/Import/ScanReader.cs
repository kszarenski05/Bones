// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Bones.Core.Import;

/// <summary>
/// Reads scan files exactly as written: Wavefront OBJ, Stanford PLY (text or
/// binary) and STL (text or binary). Polygons are split into triangles; no
/// point is moved, added or removed.
/// </summary>
public static class ScanReader
{
    public static readonly string[] SupportedExtensions = { ".obj", ".ply", ".stl", ".glb", ".gltf" };

    public static bool CanRead(string path) =>
        Array.IndexOf(SupportedExtensions, Path.GetExtension(path).ToLowerInvariant()) >= 0;

    public static ScanMesh Read(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Scan file not found.", path);
        ScanMesh mesh = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".obj" => ReadObj(path),
            ".ply" => ReadPly(path),
            ".stl" => ReadStl(path),
            ".glb" or ".gltf" => GltfReader.Read(path),
            string other => throw new NotSupportedException($"'{other}' files cannot be read. Use OBJ, PLY, STL, GLB or glTF."),
        };

        if (mesh.TriangleCount == 0) throw new InvalidDataException("The file contains no triangles.");
        int vertexCount = mesh.VertexCount;
        foreach (int index in mesh.Indices)
        {
            if (index < 0 || index >= vertexCount)
                throw new InvalidDataException("The file refers to a point that it does not contain.");
        }
        if (mesh.TexturePath.Length == 0 && mesh.Uvs != null) mesh.TexturePath = FindImageBeside(path);
        return mesh;
    }

    // ---- OBJ ---------------------------------------------------------------

    private static ScanMesh ReadObj(string path)
    {
        List<float> v = new(), vt = new(), vn = new();
        List<float> positions = new(), uvs = new(), normals = new();
        List<int> indices = new();
        // Corners are told apart by what they hold, not by their numbers in the file:
        // many scan programs write a fresh texture coordinate for every corner even
        // when its values repeat, and such corners are one and the same point.
        Dictionary<(int V, float U, float W, float Nx, float Ny, float Nz), int> corners = new();
        List<(int V, int T, int N)> face = new();
        bool everyCornerHasUv = true, everyCornerHasNormal = true;
        string materialFile = "";

        void Emit((int V, int T, int N) corner)
        {
            float u = 0f, w = 0f, nx = 0f, ny = 0f, nz = 0f;
            if (corner.T > 0) { int t = (corner.T - 1) * 2; u = vt[t]; w = vt[t + 1]; }
            else everyCornerHasUv = false;
            if (corner.N > 0) { int n = (corner.N - 1) * 3; nx = vn[n]; ny = vn[n + 1]; nz = vn[n + 2]; }
            else everyCornerHasNormal = false;

            (int, float, float, float, float, float) key = (corner.V, u, w, nx, ny, nz);
            if (!corners.TryGetValue(key, out int index))
            {
                index = positions.Count / 3;
                corners[key] = index;
                int p = (corner.V - 1) * 3;
                positions.Add(v[p]); positions.Add(v[p + 1]); positions.Add(v[p + 2]);
                uvs.Add(u); uvs.Add(w);
                normals.Add(nx); normals.Add(ny); normals.Add(nz);
            }
            indices.Add(index);
        }

        using (StreamReader reader = new(path))
        {
            string? line;
            int lineNumber = 0;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                ReadOnlySpan<char> rest = line.AsSpan();
                ReadOnlySpan<char> keyword = NextToken(ref rest);
                try
                {
                    if (keyword.SequenceEqual("v")) { v.Add(NextFloat(ref rest)); v.Add(NextFloat(ref rest)); v.Add(NextFloat(ref rest)); }
                    else if (keyword.SequenceEqual("vt")) { vt.Add(NextFloat(ref rest)); vt.Add(NextFloat(ref rest)); }
                    else if (keyword.SequenceEqual("vn")) { vn.Add(NextFloat(ref rest)); vn.Add(NextFloat(ref rest)); vn.Add(NextFloat(ref rest)); }
                    else if (keyword.SequenceEqual("f"))
                    {
                        face.Clear();
                        while (true)
                        {
                            ReadOnlySpan<char> token = NextToken(ref rest);
                            if (token.IsEmpty) break;
                            face.Add(ParseObjCorner(token, v.Count / 3, vt.Count / 2, vn.Count / 3));
                        }
                        for (int k = 1; k + 1 < face.Count; k++) { Emit(face[0]); Emit(face[k]); Emit(face[k + 1]); }
                    }
                    else if (keyword.SequenceEqual("mtllib")) materialFile = rest.Trim().ToString();
                }
                catch (Exception e) when (e is FormatException or ArgumentOutOfRangeException or IndexOutOfRangeException)
                {
                    throw new InvalidDataException($"Line {lineNumber} of the OBJ file could not be read: {line.Trim()}");
                }
            }
        }

        ScanMesh mesh = new()
        {
            Positions = positions.ToArray(),
            Uvs = vt.Count > 0 && everyCornerHasUv ? uvs.ToArray() : null,
            Normals = vn.Count > 0 && everyCornerHasNormal ? normals.ToArray() : null,
            Indices = indices.ToArray(),
        };
        if (mesh.Uvs != null) mesh.TexturePath = TextureFromMaterialFile(path, materialFile);
        return mesh;
    }

    private static (int V, int T, int N) ParseObjCorner(ReadOnlySpan<char> token, int vCount, int tCount, int nCount)
    {
        int v = 0, t = 0, n = 0;
        int firstSlash = token.IndexOf('/');
        if (firstSlash < 0)
        {
            v = int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }
        else
        {
            v = int.Parse(token[..firstSlash], NumberStyles.Integer, CultureInfo.InvariantCulture);
            ReadOnlySpan<char> after = token[(firstSlash + 1)..];
            int secondSlash = after.IndexOf('/');
            ReadOnlySpan<char> tPart = secondSlash < 0 ? after : after[..secondSlash];
            if (!tPart.IsEmpty) t = int.Parse(tPart, NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (secondSlash >= 0 && secondSlash + 1 < after.Length)
                n = int.Parse(after[(secondSlash + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        // Negative numbers count back from the most recent entry.
        if (v < 0) v = vCount + v + 1;
        if (t < 0) t = tCount + t + 1;
        if (n < 0) n = nCount + n + 1;
        if (v < 1 || v > vCount || t > tCount || n > nCount) throw new ArgumentOutOfRangeException(nameof(token));
        return (v, t, n);
    }

    private static string TextureFromMaterialFile(string objPath, string materialFile)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(objPath)) ?? "";
        string materialPath = Path.Combine(folder, materialFile);
        if (materialFile.Length == 0 || !File.Exists(materialPath)) return "";

        foreach (string raw in File.ReadLines(materialPath))
        {
            string line = raw.Trim();
            if (!line.StartsWith("map_Kd", StringComparison.OrdinalIgnoreCase)) continue;
            string value = line[6..].Trim();
            // Try the whole value first (file names may contain spaces), then its last word.
            foreach (string name in new[] { value, value.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1] })
            {
                string candidate = Path.Combine(folder, name.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(candidate)) return candidate;
                candidate = Path.Combine(folder, Path.GetFileName(name.Replace('\\', '/')));
                if (File.Exists(candidate)) return candidate;
            }
        }
        return "";
    }

    private static string FindImageBeside(string scanPath)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(scanPath)) ?? "";
        string stem = Path.GetFileNameWithoutExtension(scanPath);
        foreach (string extension in new[] { ".png", ".jpg", ".jpeg" })
        {
            string candidate = Path.Combine(folder, stem + extension);
            if (File.Exists(candidate)) return candidate;
        }
        return "";
    }

    private static ReadOnlySpan<char> NextToken(ref ReadOnlySpan<char> text)
    {
        int start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start])) start++;
        int end = start;
        while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
        ReadOnlySpan<char> token = text[start..end];
        text = text[end..];
        return token;
    }

    private static float NextFloat(ref ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> token = NextToken(ref text);
        if (token.IsEmpty) throw new FormatException();
        return float.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    // ---- PLY ---------------------------------------------------------------

    private sealed class PlyProperty
    {
        public string Name = "";
        public string Type = "";
        public bool IsList;
        public string CountType = "";
    }

    private sealed class PlyElement
    {
        public string Name = "";
        public int Count;
        public List<PlyProperty> Properties = new();
    }

    private static ScanMesh ReadPly(string path)
    {
        byte[] data = File.ReadAllBytes(path);

        // ---- Header: text lines up to "end_header".
        int headerEnd = IndexOf(data, "end_header"u8);
        if (headerEnd < 0 || data.Length < 3 || data[0] != (byte)'p' || data[1] != (byte)'l' || data[2] != (byte)'y')
            throw new InvalidDataException("This is not a PLY file.");
        int body = headerEnd + "end_header".Length;
        if (body < data.Length && data[body] == (byte)'\r') body++;
        if (body < data.Length && data[body] == (byte)'\n') body++;

        string format = "";
        string textureName = "";
        List<PlyElement> elements = new();
        foreach (string raw in Encoding.ASCII.GetString(data, 0, headerEnd).Split('\n'))
        {
            string[] words = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            switch (words[0])
            {
                case "format" when words.Length >= 2:
                    format = words[1];
                    break;
                case "comment" when words.Length >= 3 && words[1].Equals("TextureFile", StringComparison.OrdinalIgnoreCase):
                    textureName = string.Join(' ', words, 2, words.Length - 2);
                    break;
                case "element" when words.Length >= 3:
                    elements.Add(new PlyElement { Name = words[1], Count = int.Parse(words[2], CultureInfo.InvariantCulture) });
                    break;
                case "property" when elements.Count > 0 && words.Length >= 3:
                    elements[^1].Properties.Add(words[1] == "list" && words.Length >= 5
                        ? new PlyProperty { IsList = true, CountType = words[2], Type = words[3], Name = words[4] }
                        : new PlyProperty { Type = words[1], Name = words[2] });
                    break;
            }
        }

        bool ascii = format == "ascii";
        bool bigEndian = format == "binary_big_endian";
        if (!ascii && !bigEndian && format != "binary_little_endian")
            throw new InvalidDataException($"PLY format '{format}' is not supported.");

        int offset = body;
        double Next(string type) => ascii ? NextAsciiNumber(data, ref offset) : NextBinaryNumber(data, ref offset, type, bigEndian);

        ScanMesh mesh = new();
        List<int> indices = new();
        foreach (PlyElement element in elements)
        {
            if (element.Name == "vertex")
            {
                int x = Find(element, "x"), y = Find(element, "y"), z = Find(element, "z");
                if (x < 0 || y < 0 || z < 0) throw new InvalidDataException("The PLY file has no x, y, z coordinates.");
                int nx = Find(element, "nx"), ny = Find(element, "ny"), nz = Find(element, "nz");
                int r = Find(element, "red"), g = Find(element, "green"), b = Find(element, "blue"), a = Find(element, "alpha");
                int u = Find(element, "s", "u", "texture_u"), w = Find(element, "t", "v", "texture_v");
                bool hasNormals = nx >= 0 && ny >= 0 && nz >= 0;
                bool hasColor = r >= 0 && g >= 0 && b >= 0;
                bool hasUv = u >= 0 && w >= 0;
                bool colorIsFraction = hasColor && element.Properties[r].Type is "float" or "float32" or "double" or "float64";

                mesh.Positions = new float[element.Count * 3];
                if (hasNormals) mesh.Normals = new float[element.Count * 3];
                if (hasColor) mesh.Colors = new byte[element.Count * 4];
                if (hasUv) mesh.Uvs = new float[element.Count * 2];

                double[] row = new double[element.Properties.Count];
                for (int i = 0; i < element.Count; i++)
                {
                    for (int p = 0; p < element.Properties.Count; p++)
                    {
                        PlyProperty property = element.Properties[p];
                        if (property.IsList)
                        {
                            int n = (int)Next(property.CountType);
                            for (int k = 0; k < n; k++) Next(property.Type);
                        }
                        else
                        {
                            row[p] = Next(property.Type);
                        }
                    }
                    mesh.Positions[i * 3] = (float)row[x];
                    mesh.Positions[i * 3 + 1] = (float)row[y];
                    mesh.Positions[i * 3 + 2] = (float)row[z];
                    if (hasNormals)
                    {
                        mesh.Normals![i * 3] = (float)row[nx];
                        mesh.Normals[i * 3 + 1] = (float)row[ny];
                        mesh.Normals[i * 3 + 2] = (float)row[nz];
                    }
                    if (hasColor)
                    {
                        double scale = colorIsFraction ? 255.0 : 1.0;
                        mesh.Colors![i * 4] = ToByte(row[r] * scale);
                        mesh.Colors[i * 4 + 1] = ToByte(row[g] * scale);
                        mesh.Colors[i * 4 + 2] = ToByte(row[b] * scale);
                        mesh.Colors[i * 4 + 3] = a >= 0 ? ToByte(row[a] * scale) : (byte)255;
                    }
                    if (hasUv)
                    {
                        mesh.Uvs![i * 2] = (float)row[u];
                        mesh.Uvs[i * 2 + 1] = (float)row[w];
                    }
                }
            }
            else
            {
                bool isFace = element.Name == "face";
                List<int> polygon = new();
                for (int i = 0; i < element.Count; i++)
                {
                    foreach (PlyProperty property in element.Properties)
                    {
                        if (!property.IsList)
                        {
                            Next(property.Type);
                            continue;
                        }
                        int n = (int)Next(property.CountType);
                        bool corners = isFace && property.Name is "vertex_indices" or "vertex_index";
                        polygon.Clear();
                        for (int k = 0; k < n; k++)
                        {
                            int value = (int)Next(property.Type);
                            if (corners) polygon.Add(value);
                        }
                        for (int k = 1; corners && k + 1 < polygon.Count; k++)
                        {
                            indices.Add(polygon[0]);
                            indices.Add(polygon[k]);
                            indices.Add(polygon[k + 1]);
                        }
                    }
                }
            }
        }

        mesh.Indices = indices.ToArray();
        if (textureName.Length > 0 && mesh.Uvs != null)
        {
            string candidate = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? "", textureName);
            if (File.Exists(candidate)) mesh.TexturePath = candidate;
        }
        return mesh;
    }

    private static int Find(PlyElement element, params string[] names)
    {
        for (int i = 0; i < element.Properties.Count; i++)
        {
            if (!element.Properties[i].IsList && Array.IndexOf(names, element.Properties[i].Name) >= 0) return i;
        }
        return -1;
    }

    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);

    private static double NextAsciiNumber(byte[] data, ref int offset)
    {
        while (offset < data.Length && data[offset] <= (byte)' ') offset++;
        int start = offset;
        while (offset < data.Length && data[offset] > (byte)' ') offset++;
        if (start == offset) throw new InvalidDataException("The PLY file ends before all its data has been read.");
        if (!Utf8Parser.TryParse(data.AsSpan(start, offset - start), out double value, out _))
            throw new InvalidDataException("The PLY file contains something that is not a number.");
        return value;
    }

    private static double NextBinaryNumber(byte[] data, ref int offset, string type, bool bigEndian)
    {
        int size = type switch
        {
            "char" or "int8" or "uchar" or "uint8" => 1,
            "short" or "int16" or "ushort" or "uint16" => 2,
            "int" or "int32" or "uint" or "uint32" or "float" or "float32" => 4,
            "double" or "float64" => 8,
            _ => throw new InvalidDataException($"PLY data type '{type}' is not supported."),
        };
        if (offset + size > data.Length) throw new InvalidDataException("The PLY file ends before all its data has been read.");
        ReadOnlySpan<byte> s = data.AsSpan(offset, size);
        offset += size;
        return type switch
        {
            "char" or "int8" => (sbyte)s[0],
            "uchar" or "uint8" => s[0],
            "short" or "int16" => bigEndian ? BinaryPrimitives.ReadInt16BigEndian(s) : BinaryPrimitives.ReadInt16LittleEndian(s),
            "ushort" or "uint16" => bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(s) : BinaryPrimitives.ReadUInt16LittleEndian(s),
            "int" or "int32" => bigEndian ? BinaryPrimitives.ReadInt32BigEndian(s) : BinaryPrimitives.ReadInt32LittleEndian(s),
            "uint" or "uint32" => bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(s) : BinaryPrimitives.ReadUInt32LittleEndian(s),
            "float" or "float32" => bigEndian ? BinaryPrimitives.ReadSingleBigEndian(s) : BinaryPrimitives.ReadSingleLittleEndian(s),
            _ => bigEndian ? BinaryPrimitives.ReadDoubleBigEndian(s) : BinaryPrimitives.ReadDoubleLittleEndian(s),
        };
    }

    private static int IndexOf(byte[] data, ReadOnlySpan<byte> pattern)
    {
        // The header is short, so only the start of the file needs searching.
        return data.AsSpan(0, Math.Min(data.Length, 65536)).IndexOf(pattern);
    }

    // ---- STL ---------------------------------------------------------------

    private static ScanMesh ReadStl(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        List<float> corners = new();

        bool binary = false;
        if (data.Length >= 84)
        {
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(80, 4));
            binary = 84L + 50L * count == data.Length;
            if (binary)
            {
                corners.Capacity = (int)Math.Min(count * 9L, int.MaxValue / 2);
                for (int t = 0; t < count; t++)
                {
                    int at = 84 + t * 50 + 12;   // skip the stored facet normal
                    for (int k = 0; k < 9; k++)
                        corners.Add(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + k * 4, 4)));
                }
            }
        }

        if (!binary)
        {
            foreach (string raw in Encoding.ASCII.GetString(data).Split('\n'))
            {
                ReadOnlySpan<char> rest = raw.AsSpan();
                if (!NextToken(ref rest).SequenceEqual("vertex")) continue;
                corners.Add(NextFloat(ref rest));
                corners.Add(NextFloat(ref rest));
                corners.Add(NextFloat(ref rest));
            }
            if (corners.Count == 0 || corners.Count % 9 != 0)
                throw new InvalidDataException("This STL file could not be read.");
        }

        // STL repeats every point for every triangle. Join the repeats so the
        // surface is one connected sheet again.
        Dictionary<(float, float, float), int> seen = new();
        List<float> positions = new();
        int[] indices = new int[corners.Count / 3];
        for (int i = 0; i < indices.Length; i++)
        {
            (float, float, float) key = (corners[i * 3], corners[i * 3 + 1], corners[i * 3 + 2]);
            if (!seen.TryGetValue(key, out int index))
            {
                index = positions.Count / 3;
                seen[key] = index;
                positions.Add(key.Item1);
                positions.Add(key.Item2);
                positions.Add(key.Item3);
            }
            indices[i] = index;
        }
        return new ScanMesh { Positions = positions.ToArray(), Indices = indices };
    }
}
