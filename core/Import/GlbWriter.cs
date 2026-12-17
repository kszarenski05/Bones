// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Bones.Core.Import;

/// <summary>
/// Writes a scan as a single .glb file (binary glTF 2.0), the format the
/// content packs use. Geometry is written exactly as held in memory; the
/// colour image, if any, is embedded byte for byte.
/// </summary>
public static class GlbWriter
{
    /// <summary>How rough the bone surface looks under the lights. Bone is not shiny.</summary>
    public const double Roughness = 0.75;

    public static void Write(string path, ScanMesh mesh, string meshName, byte[]? imageBytes = null, string imageMimeType = "")
    {
        if (!BitConverter.IsLittleEndian) throw new NotSupportedException("This writer needs a little-endian machine.");
        if (mesh.TriangleCount == 0) throw new InvalidDataException("The scan has no triangles to write.");

        bool textured = imageBytes != null && mesh.Uvs != null;
        bool coloured = !textured && mesh.Colors != null;

        List<object> views = new();
        List<object> accessors = new();
        List<(byte[] Bytes, int Offset)> chunks = new();
        int length = 0;

        int AddView(ReadOnlySpan<byte> bytes, int? target)
        {
            while (length % 4 != 0) length++;
            chunks.Add((bytes.ToArray(), length));
            Dictionary<string, object> view = new() { ["buffer"] = 0, ["byteOffset"] = length, ["byteLength"] = bytes.Length };
            if (target != null) view["target"] = target.Value;
            views.Add(view);
            length += bytes.Length;
            return views.Count - 1;
        }

        const int ArrayBuffer = 34962, ElementArrayBuffer = 34963;
        const int Float = 5126, UnsignedInt = 5125, UnsignedShort = 5123;

        // ---- Triangles.
        accessors.Add(new Dictionary<string, object>
        {
            ["bufferView"] = AddView(MemoryMarshal.AsBytes<int>(mesh.Indices), ElementArrayBuffer),
            ["componentType"] = UnsignedInt, ["count"] = mesh.Indices.Length, ["type"] = "SCALAR",
        });
        Dictionary<string, object> attributes = new();

        // ---- Points, with the box around them (glTF requires it).
        (float[] min, float[] max) = mesh.Bounds();
        accessors.Add(new Dictionary<string, object>
        {
            ["bufferView"] = AddView(MemoryMarshal.AsBytes<float>(mesh.Positions), ArrayBuffer),
            ["componentType"] = Float, ["count"] = mesh.VertexCount, ["type"] = "VEC3", ["min"] = min, ["max"] = max,
        });
        attributes["POSITION"] = accessors.Count - 1;

        if (mesh.Normals != null)
        {
            accessors.Add(new Dictionary<string, object>
            {
                ["bufferView"] = AddView(MemoryMarshal.AsBytes<float>(mesh.Normals), ArrayBuffer),
                ["componentType"] = Float, ["count"] = mesh.VertexCount, ["type"] = "VEC3",
            });
            attributes["NORMAL"] = accessors.Count - 1;
        }

        if (textured)
        {
            // Scan files count the image's rows from the bottom; glTF counts from the top.
            float[] uvs = new float[mesh.Uvs!.Length];
            for (int i = 0; i < uvs.Length; i += 2)
            {
                uvs[i] = mesh.Uvs[i];
                uvs[i + 1] = 1f - mesh.Uvs[i + 1];
            }
            accessors.Add(new Dictionary<string, object>
            {
                ["bufferView"] = AddView(MemoryMarshal.AsBytes<float>(uvs), ArrayBuffer),
                ["componentType"] = Float, ["count"] = mesh.VertexCount, ["type"] = "VEC2",
            });
            attributes["TEXCOORD_0"] = accessors.Count - 1;
        }

        if (coloured)
        {
            // Scan files store colours as screen (sRGB) values; glTF wants linear light.
            // Sixteen bits per channel keeps the dark tones from banding.
            ushort[] linear = new ushort[mesh.VertexCount * 4];
            ushort[] table = new ushort[256];
            for (int v = 0; v < 256; v++)
            {
                double s = v / 255.0;
                double l = s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
                table[v] = (ushort)Math.Round(l * 65535.0);
            }
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                linear[i * 4] = table[mesh.Colors![i * 4]];
                linear[i * 4 + 1] = table[mesh.Colors[i * 4 + 1]];
                linear[i * 4 + 2] = table[mesh.Colors[i * 4 + 2]];
                linear[i * 4 + 3] = 65535;
            }
            accessors.Add(new Dictionary<string, object>
            {
                ["bufferView"] = AddView(MemoryMarshal.AsBytes<ushort>(linear), ArrayBuffer),
                ["componentType"] = UnsignedShort, ["normalized"] = true, ["count"] = mesh.VertexCount, ["type"] = "VEC4",
            });
            attributes["COLOR_0"] = accessors.Count - 1;
        }

        Dictionary<string, object> primitive = new() { ["attributes"] = attributes, ["indices"] = 0, ["mode"] = 4 };
        Dictionary<string, object> document = new()
        {
            ["asset"] = new Dictionary<string, object> { ["version"] = "2.0", ["generator"] = "Bones scan importer" },
            ["scene"] = 0,
            ["scenes"] = new object[] { new Dictionary<string, object> { ["nodes"] = new[] { 0 } } },
            ["nodes"] = new object[] { new Dictionary<string, object> { ["mesh"] = 0, ["name"] = meshName } },
        };

        if (textured || coloured)
        {
            // Stated in full on purpose: a glTF material that leaves "metallicFactor"
            // out is treated as solid metal, which makes bone look like chrome.
            Dictionary<string, object> pbr = new()
            {
                ["baseColorFactor"] = new[] { 1.0, 1.0, 1.0, 1.0 },
                ["metallicFactor"] = 0.0,
                ["roughnessFactor"] = Roughness,
            };
            if (textured)
            {
                pbr["baseColorTexture"] = new Dictionary<string, object> { ["index"] = 0 };
                int imageView = AddView(imageBytes, null);
                document["images"] = new object[] { new Dictionary<string, object> { ["bufferView"] = imageView, ["mimeType"] = imageMimeType } };
                document["samplers"] = new object[] { new Dictionary<string, object> { ["magFilter"] = 9729, ["minFilter"] = 9987, ["wrapS"] = 10497, ["wrapT"] = 10497 } };
                document["textures"] = new object[] { new Dictionary<string, object> { ["sampler"] = 0, ["source"] = 0 } };
            }
            document["materials"] = new object[] { new Dictionary<string, object> { ["name"] = "scan", ["pbrMetallicRoughness"] = pbr } };
            primitive["material"] = 0;
        }

        document["meshes"] = new object[] { new Dictionary<string, object> { ["name"] = meshName, ["primitives"] = new object[] { primitive } } };
        document["accessors"] = accessors;
        document["bufferViews"] = views;
        while (length % 4 != 0) length++;
        document["buffers"] = new object[] { new Dictionary<string, object> { ["byteLength"] = length } };

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(document);
        int jsonPadded = (json.Length + 3) / 4 * 4;
        long total = 12L + 8 + jsonPadded + 8 + length;
        if (total > uint.MaxValue) throw new InvalidDataException("The scan is too large for a single .glb file.");

        string temporary = path + ".writing";
        using (FileStream stream = File.Create(temporary))
        using (BinaryWriter writer = new(stream))
        {
            writer.Write(0x46546C67u);          // "glTF"
            writer.Write(2u);
            writer.Write((uint)total);

            writer.Write((uint)jsonPadded);
            writer.Write(0x4E4F534Au);          // "JSON"
            writer.Write(json);
            for (int i = json.Length; i < jsonPadded; i++) writer.Write((byte)' ');

            writer.Write((uint)length);
            writer.Write(0x004E4942u);          // "BIN"
            int written = 0;
            foreach ((byte[] bytes, int offset) in chunks)
            {
                for (; written < offset; written++) writer.Write((byte)0);
                writer.Write(bytes);
                written += bytes.Length;
            }
            for (; written < length; written++) writer.Write((byte)0);
        }
        File.Move(temporary, path, overwrite: true);
    }
}
