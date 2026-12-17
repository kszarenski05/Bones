// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Bones.Core.Import;

/// <summary>
/// Reads a scan from a glTF 2.0 file: a single .glb, or a .gltf with its
/// .bin beside it. Every mesh in the file's scene is read, placed as the
/// file's own nodes place it, and joined into one scan. Points are taken
/// as stored; nothing is smoothed, welded or simplified here.
/// </summary>
public static class GltfReader
{
    private const uint GlbMagic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942;
    private const int Triangles = 4;

    public static ScanMesh Read(string path)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        byte[]? glbBinary = null;
        JsonDocument document;
        if (Path.GetExtension(path).Equals(".glb", StringComparison.OrdinalIgnoreCase))
        {
            (byte[] json, glbBinary) = ReadGlbChunks(path);
            document = Parse(json);
        }
        else
        {
            document = Parse(File.ReadAllBytes(path));
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("The file is not a glTF file that can be read.");
            if (root.TryGetProperty("asset", out JsonElement asset) && asset.TryGetProperty("version", out JsonElement version)
                && version.GetString() is { } v && !v.StartsWith("2."))
                throw new NotSupportedException($"This is glTF version {v}. Only version 2 can be read.");
            RefuseCompression(root);

            Gltf file = new(root, folder, glbBinary);
            List<Part> parts = new();
            foreach ((int mesh, double[] matrix) in file.PlacedMeshes())
                foreach (JsonElement primitive in file.Array(file.Item("meshes", mesh), "primitives"))
                {
                    if (primitive.TryGetProperty("mode", out JsonElement mode) && mode.GetInt32() != Triangles) continue;
                    if (file.ReadPart(primitive, matrix) is { } part) parts.Add(part);
                }
            if (parts.Count == 0) throw new InvalidDataException("The file contains no triangles.");
            return Join(parts, file, path);
        }
    }

    private static JsonDocument Parse(byte[] json)
    {
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            throw new InvalidDataException("The file is not a glTF file that can be read.");
        }
    }

    private static (byte[] Json, byte[]? Binary) ReadGlbChunks(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using BinaryReader reader = new(stream);
        if (stream.Length < 20 || reader.ReadUInt32() != GlbMagic) throw new InvalidDataException("The file is not a GLB file that can be read.");
        uint version = reader.ReadUInt32();
        if (version != 2) throw new NotSupportedException($"This is GLB version {version}. Only version 2 can be read.");
        long length = Math.Min(reader.ReadUInt32(), stream.Length);
        byte[]? json = null, binary = null;
        while (stream.Position + 8 <= length)
        {
            uint chunkLength = reader.ReadUInt32(), chunkType = reader.ReadUInt32();
            if (stream.Position + chunkLength > stream.Length) throw new InvalidDataException("The GLB file is cut short.");
            if (chunkType == JsonChunk && json == null) json = reader.ReadBytes((int)chunkLength);
            else if (chunkType == BinChunk && binary == null) binary = ReadLarge(stream, chunkLength);
            else stream.Seek(chunkLength, SeekOrigin.Current);
        }
        if (json == null) throw new InvalidDataException("The GLB file has no description of its contents.");
        return (json, binary);
    }

    private static byte[] ReadLarge(Stream stream, long count)
    {
        if (count > Array.MaxLength) throw new InvalidDataException("The file is too large to read.");
        byte[] bytes = new byte[count];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Compressed geometry would have to be unpacked by rules this reader does not have; say so plainly.</summary>
    private static void RefuseCompression(JsonElement root)
    {
        if (!root.TryGetProperty("extensionsRequired", out JsonElement required) || required.ValueKind != JsonValueKind.Array) return;
        foreach (JsonElement name in required.EnumerateArray())
        {
            string extension = name.GetString() ?? "";
            if (extension is "KHR_draco_mesh_compression" or "EXT_meshopt_compression" or "KHR_meshopt_compression")
                throw new NotSupportedException("This glTF file's geometry is compressed (" + extension + "), which cannot be read. Use a copy that is not compressed.");
        }
    }

    /// <summary>One primitive of the file, already placed by its node.</summary>
    private sealed class Part
    {
        public float[] Positions = Array.Empty<float>();
        public float[]? Normals, Uvs;
        public byte[]? Colors;
        public int[] Indices = Array.Empty<int>();
        /// <summary>The colour image this part's material names, or -1.</summary>
        public int Image = -1;
    }

    private static ScanMesh Join(List<Part> parts, Gltf file, string path)
    {
        int points = parts.Sum(p => p.Positions.Length / 3), corners = parts.Sum(p => p.Indices.Length);
        bool normals = parts.All(p => p.Normals != null), colors = parts.All(p => p.Colors != null);
        // A colour image is kept only when the whole scan uses the same one; a scan cannot carry two.
        int image = parts[0].Image;
        bool textured = image >= 0 && parts.All(p => p.Uvs != null && p.Image == image);
        string texturePath = textured ? file.ImagePath(image, path) : "";
        textured = texturePath.Length > 0;
        if (parts.Count == 1)
        {
            // One part is the scan as it stands; nothing needs copying.
            Part only = parts[0];
            return new ScanMesh { Positions = only.Positions, Normals = only.Normals, Uvs = textured ? only.Uvs : null, Colors = only.Colors, Indices = only.Indices, TexturePath = texturePath };
        }

        ScanMesh mesh = new()
        {
            Positions = new float[points * 3],
            Normals = normals ? new float[points * 3] : null,
            Uvs = textured ? new float[points * 2] : null,
            Colors = colors ? new byte[points * 4] : null,
            Indices = new int[corners],
            TexturePath = texturePath,
        };
        int point = 0, corner = 0;
        foreach (Part part in parts)
        {
            int count = part.Positions.Length / 3;
            Array.Copy(part.Positions, 0, mesh.Positions, point * 3, count * 3);
            if (normals) Array.Copy(part.Normals!, 0, mesh.Normals!, point * 3, count * 3);
            if (textured) Array.Copy(part.Uvs!, 0, mesh.Uvs!, point * 2, count * 2);
            if (colors) Array.Copy(part.Colors!, 0, mesh.Colors!, point * 4, count * 4);
            for (int i = 0; i < part.Indices.Length; i++) mesh.Indices[corner + i] = part.Indices[i] + point;
            point += count;
            corner += part.Indices.Length;
        }
        return mesh;
    }

    /// <summary>The parsed file with its buffers, read as they are needed.</summary>
    private sealed class Gltf
    {
        private readonly JsonElement _root;
        private readonly string _folder;
        private readonly byte[]? _glbBinary;
        private readonly Dictionary<int, byte[]> _buffers = new();

        public Gltf(JsonElement root, string folder, byte[]? glbBinary)
        {
            _root = root;
            _folder = folder;
            _glbBinary = glbBinary;
        }

        public IEnumerable<JsonElement> Array(JsonElement parent, string name) =>
            parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement array) && array.ValueKind == JsonValueKind.Array
                ? array.EnumerateArray() : Enumerable.Empty<JsonElement>();

        public JsonElement Item(string list, int index)
        {
            if (_root.TryGetProperty(list, out JsonElement array) && array.ValueKind == JsonValueKind.Array && index >= 0 && index < array.GetArrayLength())
                return array[index];
            throw new InvalidDataException($"The file refers to something it does not contain ({list} {index}).");
        }

        private static int Int(JsonElement parent, string name, int otherwise) =>
            parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : otherwise;

        // ---- Where each mesh sits ------------------------------------------------

        /// <summary>Every mesh the file's scene shows, with the matrix its node gives it (column by column, as glTF writes them).</summary>
        public List<(int Mesh, double[] Matrix)> PlacedMeshes()
        {
            List<(int, double[])> placed = new();
            int nodeCount = _root.TryGetProperty("nodes", out JsonElement nodes) && nodes.ValueKind == JsonValueKind.Array ? nodes.GetArrayLength() : 0;
            List<int> roots = new();
            if (_root.TryGetProperty("scenes", out JsonElement scenes) && scenes.ValueKind == JsonValueKind.Array && scenes.GetArrayLength() > 0)
            {
                int scene = Math.Clamp(Int(_root, "scene", 0), 0, scenes.GetArrayLength() - 1);
                roots.AddRange(Array(scenes[scene], "nodes").Select(n => n.GetInt32()));
            }
            else
            {
                // No scene given: every node that is nobody's child is shown.
                HashSet<int> children = new();
                for (int i = 0; i < nodeCount; i++)
                    foreach (JsonElement child in Array(nodes[i], "children")) children.Add(child.GetInt32());
                roots.AddRange(Enumerable.Range(0, nodeCount).Where(i => !children.Contains(i)));
            }

            HashSet<int> visiting = new();
            void Visit(int index, double[] parent)
            {
                if (index < 0 || index >= nodeCount || !visiting.Add(index)) return;   // A node cannot be its own ancestor.
                JsonElement node = nodes[index];
                // Features that were written into a model file are not part of the scan.
                if (node.TryGetProperty("name", out JsonElement nodeName) && nodeName.GetString() == GlbAnnotations.RootName)
                {
                    visiting.Remove(index);
                    return;
                }
                double[] matrix = Multiply(parent, LocalMatrix(node));
                int mesh = Int(node, "mesh", -1);
                if (mesh >= 0) placed.Add((mesh, matrix));
                foreach (JsonElement child in Array(node, "children")) Visit(child.GetInt32(), matrix);
                visiting.Remove(index);
            }
            foreach (int rootNode in roots) Visit(rootNode, Identity());

            // A file with meshes but no nodes at all: show the meshes as they are.
            if (placed.Count == 0 && nodeCount == 0 && _root.TryGetProperty("meshes", out JsonElement meshes) && meshes.ValueKind == JsonValueKind.Array)
                for (int i = 0; i < meshes.GetArrayLength(); i++) placed.Add((i, Identity()));
            return placed;
        }

        private static double[] Identity() => new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

        private static double[] Multiply(double[] a, double[] b)
        {
            double[] m = new double[16];
            for (int column = 0; column < 4; column++)
                for (int row = 0; row < 4; row++)
                {
                    double sum = 0;
                    for (int k = 0; k < 4; k++) sum += a[k * 4 + row] * b[column * 4 + k];
                    m[column * 4 + row] = sum;
                }
            return m;
        }

        private static double[] Numbers(JsonElement parent, string name, double[] otherwise)
        {
            if (!parent.TryGetProperty(name, out JsonElement array) || array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != otherwise.Length) return otherwise;
            return array.EnumerateArray().Select(n => n.GetDouble()).ToArray();
        }

        private static double[] LocalMatrix(JsonElement node)
        {
            if (node.TryGetProperty("matrix", out JsonElement given) && given.ValueKind == JsonValueKind.Array && given.GetArrayLength() == 16)
                return given.EnumerateArray().Select(n => n.GetDouble()).ToArray();
            double[] t = Numbers(node, "translation", new double[] { 0, 0, 0 });
            double[] q = Numbers(node, "rotation", new double[] { 0, 0, 0, 1 });
            double[] s = Numbers(node, "scale", new double[] { 1, 1, 1 });
            double x = q[0], y = q[1], z = q[2], w = q[3];
            return new[]
            {
                (1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y + z * w) * s[0], 2 * (x * z - y * w) * s[0], 0,
                2 * (x * y - z * w) * s[1], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z + x * w) * s[1], 0,
                2 * (x * z + y * w) * s[2], 2 * (y * z - x * w) * s[2], (1 - 2 * (x * x + y * y)) * s[2], 0,
                t[0], t[1], t[2], 1,
            };
        }

        // ---- Geometry ---------------------------------------------------------------

        public Part? ReadPart(JsonElement primitive, double[] m)
        {
            if (!primitive.TryGetProperty("attributes", out JsonElement attributes) || !attributes.TryGetProperty("POSITION", out JsonElement positionAccessor)) return null;
            float[] positions = Floats(positionAccessor.GetInt32(), 3);
            int count = positions.Length / 3;
            if (count == 0) return null;

            int[] indices = primitive.TryGetProperty("indices", out JsonElement indexAccessor) ? Indices(indexAccessor.GetInt32()) : Enumerable.Range(0, count).ToArray();
            if (indices.Length % 3 != 0) indices = indices.AsSpan(0, indices.Length - indices.Length % 3).ToArray();
            if (indices.Length == 0) return null;
            foreach (int index in indices)
                if (index < 0 || index >= count) throw new InvalidDataException("The file refers to a point that it does not contain.");

            Part part = new() { Positions = positions, Indices = indices };
            if (attributes.TryGetProperty("NORMAL", out JsonElement normalAccessor) && Floats(normalAccessor.GetInt32(), 3) is { } normals && normals.Length == positions.Length)
                part.Normals = normals;
            if (attributes.TryGetProperty("TEXCOORD_0", out JsonElement uvAccessor) && Floats(uvAccessor.GetInt32(), 2) is { } uvs && uvs.Length == count * 2)
            {
                // glTF counts image rows from the top; scans in memory count them from the bottom.
                for (int i = 1; i < uvs.Length; i += 2) uvs[i] = 1f - uvs[i];
                part.Uvs = uvs;
            }
            if (attributes.TryGetProperty("COLOR_0", out JsonElement colourAccessor)) part.Colors = Colours(colourAccessor.GetInt32(), count);
            part.Image = ImageOf(primitive);

            Place(part, m);
            return part;
        }

        /// <summary>Put a part where its node says: move its points, turn its normals, and keep its triangles facing outward.</summary>
        private static void Place(Part part, double[] m)
        {
            bool identity = true;
            double[] unit = Identity();
            for (int i = 0; i < 16; i++) identity &= Math.Abs(m[i] - unit[i]) < 1e-12;
            if (identity) return;

            float[] p = part.Positions;
            for (int i = 0; i < p.Length; i += 3)
            {
                double x = p[i], y = p[i + 1], z = p[i + 2];
                p[i] = (float)(m[0] * x + m[4] * y + m[8] * z + m[12]);
                p[i + 1] = (float)(m[1] * x + m[5] * y + m[9] * z + m[13]);
                p[i + 2] = (float)(m[2] * x + m[6] * y + m[10] * z + m[14]);
            }

            // Normals turn with the inverse transpose, so that they stay square to the surface under uneven scaling.
            double a = m[0], b = m[4], c = m[8], d = m[1], e = m[5], f = m[9], g = m[2], h = m[6], k = m[10];
            double c00 = e * k - f * h, c01 = -(d * k - f * g), c02 = d * h - e * g;
            double c10 = -(b * k - c * h), c11 = a * k - c * g, c12 = -(a * h - b * g);
            double c20 = b * f - c * e, c21 = -(a * f - c * d), c22 = a * e - b * d;
            double determinant = a * c00 + b * c01 + c * c02;
            if (Math.Abs(determinant) < 1e-300) throw new InvalidDataException("The file flattens a mesh to nothing, so it cannot be shown.");
            double sign = determinant < 0 ? -1 : 1;
            if (part.Normals is { } n)
            {
                for (int i = 0; i < n.Length; i += 3)
                {
                    double x = n[i], y = n[i + 1], z = n[i + 2];
                    double nx = sign * (c00 * x + c01 * y + c02 * z), ny = sign * (c10 * x + c11 * y + c12 * z), nz = sign * (c20 * x + c21 * y + c22 * z);
                    double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    if (length < 1e-300) continue;
                    n[i] = (float)(nx / length);
                    n[i + 1] = (float)(ny / length);
                    n[i + 2] = (float)(nz / length);
                }
            }
            // A node that turns a mesh inside out also turns its triangles the other way round; put them back.
            if (determinant < 0)
                for (int i = 0; i + 2 < part.Indices.Length; i += 3) (part.Indices[i + 1], part.Indices[i + 2]) = (part.Indices[i + 2], part.Indices[i + 1]);
        }

        // ---- Raw data ---------------------------------------------------------------

        private byte[] Buffer(int index)
        {
            if (_buffers.TryGetValue(index, out byte[]? known)) return known;
            JsonElement buffer = Item("buffers", index);
            byte[] bytes;
            if (!buffer.TryGetProperty("uri", out JsonElement uriElement) || uriElement.GetString() is not { Length: > 0 } uri)
                bytes = index == 0 && _glbBinary != null ? _glbBinary : throw new InvalidDataException("The file's data is missing.");
            else if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                bytes = FromDataUri(uri);
            else
                bytes = File.ReadAllBytes(Beside(uri));
            _buffers[index] = bytes;
            return bytes;
        }

        private static byte[] FromDataUri(string uri)
        {
            int comma = uri.IndexOf(',');
            if (comma < 0 || !uri[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The file holds data in a form that cannot be read.");
            try
            {
                return Convert.FromBase64String(uri[(comma + 1)..]);
            }
            catch (FormatException)
            {
                throw new InvalidDataException("The file holds data that is damaged.");
            }
        }

        /// <summary>A file named by the glTF file, which must sit in the glTF file's own folder or below it.</summary>
        private string Beside(string uri)
        {
            string name = Uri.UnescapeDataString(uri).Replace('\\', '/');
            string full = Path.GetFullPath(Path.Combine(_folder, name));
            string folder = Path.GetFullPath(_folder);
            if (!folder.EndsWith(Path.DirectorySeparatorChar)) folder += Path.DirectorySeparatorChar;
            if (!full.StartsWith(folder, StringComparison.Ordinal)) throw new InvalidDataException("The file points to data outside its own folder. It was not read.");
            if (!File.Exists(full)) throw new FileNotFoundException("A file this glTF file needs is missing: " + name, full);
            return full;
        }

        /// <summary>The bytes of one accessor's elements, and how they are laid out.</summary>
        private (byte[] Bytes, int Offset, int Stride, int Count, int ComponentType, bool Normalized) Layout(int accessorIndex, int components)
        {
            JsonElement accessor = Item("accessors", accessorIndex);
            if (accessor.TryGetProperty("sparse", out _)) throw new NotSupportedException("This glTF file stores its data sparsely, which cannot be read.");
            int count = Int(accessor, "count", 0), componentType = Int(accessor, "componentType", 0);
            int size = componentType switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException("The file holds numbers of a kind that cannot be read.") };
            int view = Int(accessor, "bufferView", -1);
            if (view < 0) throw new InvalidDataException("The file's data is missing.");
            JsonElement bufferView = Item("bufferViews", view);
            byte[] bytes = Buffer(Int(bufferView, "buffer", 0));
            int offset = Int(bufferView, "byteOffset", 0) + Int(accessor, "byteOffset", 0);
            int stride = Int(bufferView, "byteStride", 0);
            if (stride == 0) stride = size * components;
            if (count < 0 || offset < 0 || (count > 0 && (long)offset + (long)(count - 1) * stride + size * components > bytes.Length))
                throw new InvalidDataException("The glTF file's data is cut short.");
            bool normalized = accessor.TryGetProperty("normalized", out JsonElement n) && n.ValueKind == JsonValueKind.True;
            return (bytes, offset, stride, count, componentType, normalized);
        }

        private static int ComponentsOf(JsonElement accessor) => (accessor.TryGetProperty("type", out JsonElement type) ? type.GetString() : "") switch
        {
            "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => 0,
        };

        /// <summary>An accessor as floats, the given number to each element. Whole numbers marked "normalized" become fractions.</summary>
        private float[] Floats(int accessorIndex, int components)
        {
            if (ComponentsOf(Item("accessors", accessorIndex)) != components) throw new InvalidDataException("The file's data is not laid out as glTF requires.");
            (byte[] bytes, int offset, int stride, int count, int type, bool normalized) = Layout(accessorIndex, components);
            float[] values = new float[count * components];
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> element = bytes.AsSpan(offset + i * stride);
                for (int c = 0; c < components; c++)
                    values[i * components + c] = type switch
                    {
                        5126 => BinaryPrimitives.ReadSingleLittleEndian(element[(c * 4)..]),
                        5121 => normalized ? element[c] / 255f : element[c],
                        5120 => normalized ? Math.Max((sbyte)element[c] / 127f, -1f) : (sbyte)element[c],
                        5123 => normalized ? BinaryPrimitives.ReadUInt16LittleEndian(element[(c * 2)..]) / 65535f : BinaryPrimitives.ReadUInt16LittleEndian(element[(c * 2)..]),
                        5122 => normalized ? Math.Max(BinaryPrimitives.ReadInt16LittleEndian(element[(c * 2)..]) / 32767f, -1f) : BinaryPrimitives.ReadInt16LittleEndian(element[(c * 2)..]),
                        _ => BinaryPrimitives.ReadUInt32LittleEndian(element[(c * 4)..]),
                    };
            }
            return values;
        }

        private int[] Indices(int accessorIndex)
        {
            (byte[] bytes, int offset, int stride, int count, int type, _) = Layout(accessorIndex, 1);
            int[] values = new int[count];
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> element = bytes.AsSpan(offset + i * stride);
                uint value = type switch
                {
                    5121 => element[0],
                    5123 => BinaryPrimitives.ReadUInt16LittleEndian(element),
                    5125 => BinaryPrimitives.ReadUInt32LittleEndian(element),
                    _ => throw new InvalidDataException("The file numbers its points in a way that cannot be read."),
                };
                if (value > int.MaxValue) throw new InvalidDataException("The file refers to a point that it does not contain.");
                values[i] = (int)value;
            }
            return values;
        }

        /// <summary>Colour for each point as screen values (r, g, b, a bytes). glTF stores them in linear light.</summary>
        private byte[]? Colours(int accessorIndex, int count)
        {
            int components = ComponentsOf(Item("accessors", accessorIndex));
            if (components is not (3 or 4)) return null;
            float[] linear = Floats(accessorIndex, components);
            if (linear.Length != count * components) return null;
            byte[] colours = new byte[count * 4];
            for (int i = 0; i < count; i++)
            {
                for (int c = 0; c < 3; c++)
                {
                    double l = Math.Clamp(linear[i * components + c], 0f, 1f);
                    double s = l <= 0.0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055;
                    colours[i * 4 + c] = (byte)Math.Round(Math.Clamp(s, 0, 1) * 255.0);
                }
                colours[i * 4 + 3] = components == 4 ? (byte)Math.Round(Math.Clamp(linear[i * 4 + 3], 0f, 1f) * 255.0) : (byte)255;
            }
            return colours;
        }

        // ---- The colour image ---------------------------------------------------------

        /// <summary>The image a primitive's material uses for its base colour, or -1.</summary>
        private int ImageOf(JsonElement primitive)
        {
            int material = Int(primitive, "material", -1);
            if (material < 0 || !_root.TryGetProperty("materials", out JsonElement materials) || material >= materials.GetArrayLength()) return -1;
            if (!materials[material].TryGetProperty("pbrMetallicRoughness", out JsonElement pbr) || !pbr.TryGetProperty("baseColorTexture", out JsonElement texture)) return -1;
            int textureIndex = Int(texture, "index", -1);
            if (textureIndex < 0 || !_root.TryGetProperty("textures", out JsonElement textures) || textureIndex >= textures.GetArrayLength()) return -1;
            int image = Int(textures[textureIndex], "source", -1);
            return image >= 0 && _root.TryGetProperty("images", out JsonElement images) && image < images.GetArrayLength() ? image : -1;
        }

        /// <summary>
        /// The colour image as a file. One that sits beside the glTF file is
        /// used where it is; one held inside the file is written out, byte
        /// for byte, into a folder named after the file (as an archive is
        /// unpacked), so that it can be opened like any other.
        /// Empty if the image is of a kind that cannot be used.
        /// </summary>
        public string ImagePath(int index, string gltfPath)
        {
            JsonElement image = Item("images", index);
            byte[] bytes;
            string mime = image.TryGetProperty("mimeType", out JsonElement m) ? m.GetString() ?? "" : "";
            if (image.TryGetProperty("uri", out JsonElement uriElement) && uriElement.GetString() is { Length: > 0 } uri)
            {
                if (!uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        return Beside(uri);
                    }
                    catch (FileNotFoundException)
                    {
                        return "";
                    }
                }
                bytes = FromDataUri(uri);
                if (mime.Length == 0) mime = uri[5..Math.Max(5, uri.IndexOf(';'))];
            }
            else
            {
                int view = Int(image, "bufferView", -1);
                if (view < 0) return "";
                JsonElement bufferView = Item("bufferViews", view);
                byte[] buffer = Buffer(Int(bufferView, "buffer", 0));
                int offset = Int(bufferView, "byteOffset", 0), length = Int(bufferView, "byteLength", 0);
                if (offset < 0 || length <= 0 || (long)offset + length > buffer.Length) return "";
                bytes = buffer.AsSpan(offset, length).ToArray();
            }

            // The first bytes say what kind of picture it is; the label is not relied on.
            string extension = bytes.Length > 3 && bytes[0] == 0x89 && bytes[1] == 0x50 ? ".png"
                : bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 ? ".jpg"
                : mime == "image/png" ? ".png" : mime == "image/jpeg" ? ".jpg" : "";
            if (extension.Length == 0) return "";
            string target = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(gltfPath)) ?? "", Path.GetFileNameWithoutExtension(gltfPath), "colour" + extension);
            if (!File.Exists(target) || new FileInfo(target).Length != bytes.Length)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string temporary = target + ".writing";
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, target, overwrite: true);
            }
            return target;
        }
    }
}
