// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bones.Publish;

/// <summary>
/// Keeps the collection's scan files as they came: run before publishing.
///
/// Bones run from the Godot editor (its authoring mode) writes a block of the
/// scan's details, and any features marked on it, into a scan's display.glb
/// when the scan is shown. The published collection holds only what came with
/// each scan, so this finds and takes out what the app added:
///
///   - in display.glb: the bones_annotations block, feature nodes and their
///     meshes, materials and data, and KHR_node_visibility;
///   - beside it: a model.json holding marks, a "not on this scan" list or
///     renamed view directions (it is moved aside, not deleted).
///
/// The bone's own mesh, colour image and their bytes are kept unchanged, which
/// is checked before a file is replaced. Every file replaced or moved is first
/// copied to build/scan-clean-backup/(date and time)/. core.tests fails while
/// any of the collection's scans holds such things.
/// </summary>
internal static class PackScans
{
    private static readonly string[] Markers = { "bones_annotations", "bones_feature", "KHR_node_visibility" };
    private static readonly Dictionary<string, string> DefaultLabels = new()
    {
        ["anterior"] = "Anterior", ["posterior"] = "Posterior", ["superior"] = "Superior", ["inferior"] = "Inferior", ["right"] = "Right", ["left"] = "Left",
    };

    /// <summary>A file of the collection that is not as it came, and what it holds.</summary>
    internal sealed record Held(string Folder, string Name, IReadOnlyList<string> What);

    /// <summary>List what the app has added to the collection's scans, and take it out if asked. 0 when nothing is left to clean.</summary>
    internal static int Run(string root, bool clean)
    {
        string backup = Path.Combine(root, "build", "scan-clean-backup", DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture));
        List<Held> found = Look(root, out int scans);
        if (scans == 0) throw new InvalidDataException("no scans were found in " + Path.Combine(root, "packs"));
        foreach (Held held in found)
        {
            Console.WriteLine($"{Slashes(root, held.Folder)}/{held.Name}: holds {string.Join(", ", held.What)}");
            if (!clean) continue;
            string file = Path.Combine(held.Folder, held.Name), kept = Path.Combine(backup, Path.GetRelativePath(root, held.Folder), held.Name);
            byte[]? cleaned = held.Name.EndsWith(".glb", StringComparison.Ordinal) ? Cleaned(File.ReadAllBytes(file)) : null;
            Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
            File.Copy(file, kept);
            if (cleaned != null)
            {
                File.WriteAllBytes(file + ".cleaning", cleaned);
                File.Move(file + ".cleaning", file, overwrite: true);
                Console.WriteLine($"    cleaned (the old file is in {Slashes(root, backup)})");
            }
            else
            {
                File.Delete(file);
                Console.WriteLine($"    moved to {Slashes(root, backup)}");
            }
        }
        if (found.Count == 0) Console.WriteLine($"The collection's {scans} scan files hold only what came with them.");
        else if (!clean) Console.WriteLine($"{found.Count} to clean: run again with --clean.");
        return found.Count > 0 && !clean ? 1 : 0;
    }

    /// <summary>
    /// Take out of a build's own copy of the packs whatever the app had added to
    /// the scans it was copied from, and say what was found. The files it was
    /// copied from are left as they are, so nothing is kept aside.
    /// </summary>
    internal static List<Held> CleanCopy(string build)
    {
        List<Held> found = Look(build, out _);
        foreach (Held held in found)
        {
            string file = Path.Combine(held.Folder, held.Name);
            if (held.Name.EndsWith(".glb", StringComparison.Ordinal))
            {
                File.WriteAllBytes(file + ".cleaning", Cleaned(File.ReadAllBytes(file)));
                File.Move(file + ".cleaning", file, overwrite: true);
            }
            else
            {
                File.Delete(file);
            }
        }
        return found;
    }

    /// <summary>Every file of the collection's scans that holds something the app added.</summary>
    internal static List<Held> Look(string root, out int scans)
    {
        List<Held> found = new();
        scans = 0;
        string packs = Path.Combine(root, "packs");
        foreach (string pack in Directory.Exists(packs) ? Directory.GetDirectories(packs).OrderBy(d => d, StringComparer.Ordinal) : Enumerable.Empty<string>())
        {
            string specimens = Path.Combine(pack, "specimens");
            if (!Directory.Exists(specimens)) continue;
            foreach (string scan in Directory.GetDirectories(specimens).OrderBy(d => d, StringComparer.Ordinal))
            {
                string glb = Path.Combine(scan, "display.glb"), settings = Path.Combine(scan, "model.json");
                if (File.Exists(glb))
                {
                    scans++;
                    string json = GlbJson(glb);
                    string[] held = Markers.Where(m => json.Contains(m, StringComparison.Ordinal)).ToArray();
                    if (held.Length > 0) found.Add(new Held(scan, "display.glb", held));
                }
                if (File.Exists(settings) && SettingsProblems(File.ReadAllText(settings)) is { Count: > 0 } problems)
                    found.Add(new Held(scan, "model.json", problems));
            }
        }
        return found;
    }

    /// <summary>What a scan's model.json holds that did not come with the scan: marks, "not on this scan", renamed view directions.</summary>
    internal static List<string> SettingsProblems(string text)
    {
        List<string> problems = new();
        if (JsonNode.Parse(text) is not JsonObject root) return problems;
        if (root["annotations"] is JsonArray { Count: > 0 } marks) problems.Add($"{marks.Count} marks");
        if (root["notOnScan"] is JsonArray { Count: > 0 }) problems.Add("a \"not on this scan\" list");
        if (root["labels"] is JsonObject labels && DefaultLabels.Any(d => labels[d.Key] is JsonValue v && v.GetValue<string>() != d.Value)) problems.Add("renamed view directions");
        return problems;
    }

    /// <summary>
    /// A scan's display.glb without what Bones added to it. Stops, and says so,
    /// if the bone's own mesh or colour would come out different.
    /// </summary>
    internal static byte[] Cleaned(byte[] file)
    {
        (JsonObject j, byte[] bin) = Read(file);
        List<string> boneBefore = BoneData(j, bin);

        if (j["extras"] is JsonObject extras) extras.Remove("bones_annotations");
        if (j.ContainsKey("extras") && j["extras"] is not JsonObject { Count: > 0 }) j.Remove("extras");

        // The nodes that are features, and the one that holds them all.
        JsonArray nodes = Array(j, "nodes");
        HashSet<int> features = Enumerable.Range(0, nodes.Count).Where(i => nodes[i]!["extras"] is JsonObject e && e.ContainsKey("bones_feature")).ToHashSet();
        HashSet<int> drop = new(features);
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i]!["name"] is JsonValue name && name.GetValue<string>() == "Bones_annotations" && nodes[i]!["mesh"] == null
                && (nodes[i]!["children"] as JsonArray ?? new JsonArray()).All(c => features.Contains((int)c!)))
                drop.Add(i);

        List<int> keep = Enumerable.Range(0, nodes.Count).Where(i => !drop.Contains(i)).ToList();
        Dictionary<int, int> newNode = Renumbered(keep);
        JsonArray keptNodes = new();
        foreach (int i in keep)
        {
            JsonObject node = (JsonObject)nodes[i]!.DeepClone();
            if (node["children"] is JsonArray children)
            {
                int[] left = children.Select(c => (int)c!).Where(newNode.ContainsKey).Select(c => newNode[c]).ToArray();
                if (left.Length > 0) node["children"] = Numbers(left);
                else node.Remove("children");
            }
            if (node["extensions"] is JsonObject extensions) extensions.Remove("KHR_node_visibility");
            if (node.ContainsKey("extensions") && node["extensions"] is not JsonObject { Count: > 0 }) node.Remove("extensions");
            keptNodes.Add(node);
        }
        j["nodes"] = keptNodes;
        foreach (JsonNode? scene in j["scenes"] as JsonArray ?? new JsonArray())
            scene!["nodes"] = Numbers((scene["nodes"] as JsonArray ?? new JsonArray()).Select(n => (int)n!).Where(newNode.ContainsKey).Select(n => newNode[n]));

        if (j["skins"] is JsonArray { Count: > 0 } || j["animations"] is JsonArray { Count: > 0 })
            throw new InvalidDataException("the file has skins or animations, which this does not handle: left as it is");

        // What the nodes that stay use, in its old order: meshes, their materials and data, and the images.
        List<int> meshes = keptNodes.Where(n => n!["mesh"] != null).Select(n => (int)n!["mesh"]!).Distinct().Order().ToList();
        Dictionary<int, int> newMesh = Renumbered(meshes);
        foreach (JsonNode? node in keptNodes)
            if (node!["mesh"] != null) node["mesh"] = newMesh[(int)node["mesh"]!];
        JsonArray keptMeshes = Kept(j, "meshes", meshes);

        List<JsonObject> primitives = keptMeshes.SelectMany(m => Array((JsonObject)m!, "primitives")).Select(p => (JsonObject)p!).ToList();
        List<int> materials = primitives.Where(p => p["material"] != null).Select(p => (int)p["material"]!).Distinct().Order().ToList();
        List<int> accessors = primitives.SelectMany(p => ((JsonObject)p["attributes"]!).Select(a => (int)a.Value!).Concat(p["indices"] != null ? new[] { (int)p["indices"]! } : System.Array.Empty<int>())).Distinct().Order().ToList();
        Dictionary<int, int> newMaterial = Renumbered(materials), newAccessor = Renumbered(accessors);
        if (j["materials"] is JsonArray)
        {
            Kept(j, "materials", materials);
            if (materials.Count == 0) j.Remove("materials");
        }
        foreach (JsonObject primitive in primitives)
        {
            if (primitive["material"] != null) primitive["material"] = newMaterial[(int)primitive["material"]!];
            JsonObject attributes = (JsonObject)primitive["attributes"]!;
            foreach (string attribute in attributes.Select(a => a.Key).ToList()) attributes[attribute] = newAccessor[(int)attributes[attribute]!];
            if (primitive["indices"] != null) primitive["indices"] = newAccessor[(int)primitive["indices"]!];
        }
        JsonArray keptAccessors = Kept(j, "accessors", accessors);

        List<JsonObject> users = keptAccessors.Concat(j["images"] as JsonArray ?? new JsonArray()).Select(n => (JsonObject)n!).Where(n => n["bufferView"] != null).ToList();
        List<int> views = users.Select(u => (int)u["bufferView"]!).Distinct().Order().ToList();
        Dictionary<int, int> newView = Renumbered(views);
        MemoryStream data = new();
        foreach (JsonNode? view in Kept(j, "bufferViews", views))
        {
            int start = view!["byteOffset"] is { } at ? (int)at : 0;
            while (data.Length % 4 != 0) data.WriteByte(0);
            view["byteOffset"] = (int)data.Length;
            data.Write(bin, start, (int)view["byteLength"]!);
        }
        while (data.Length % 4 != 0) data.WriteByte(0);
        foreach (JsonObject user in users) user["bufferView"] = newView[(int)user["bufferView"]!];
        j["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = (int)data.Length });

        foreach (string list in new[] { "extensionsUsed", "extensionsRequired" })
        {
            if (j[list] is not JsonArray names) continue;
            for (int i = names.Count - 1; i >= 0; i--)
                if (names[i]!.GetValue<string>() == "KHR_node_visibility") names.RemoveAt(i);
            if (names.Count == 0) j.Remove(list);
        }

        byte[] newBin = data.ToArray();
        if (!boneBefore.SequenceEqual(BoneData(j, newBin)))
            throw new InvalidDataException("the bone's own mesh or colour would change: left as it is");
        return Written(j, newBin);
    }

    // ---- Binary glTF ----------------------------------------------------------------------------

    /// <summary>The JSON part of a binary glTF file, or "" if the file is not one.</summary>
    internal static string GlbJson(string path)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] head = new byte[20];
        if (stream.Read(head, 0, 20) < 20 || Encoding.ASCII.GetString(head, 0, 4) != "glTF") return "";
        byte[] json = new byte[BitConverter.ToInt32(head, 12)];
        int read = 0;
        while (read < json.Length && stream.Read(json, read, json.Length - read) is var n && n > 0) read += n;
        return Encoding.UTF8.GetString(json, 0, read);
    }

    private static (JsonObject Json, byte[] Bin) Read(byte[] file)
    {
        if (file.Length < 28 || Encoding.ASCII.GetString(file, 0, 4) != "glTF") throw new InvalidDataException("not a binary glTF file");
        int json = BitConverter.ToInt32(file, 12), bin = BitConverter.ToInt32(file, 20 + json);
        JsonObject root = JsonNode.Parse(file.AsSpan(20, json)) as JsonObject ?? throw new InvalidDataException("not a binary glTF file");
        return (root, file.AsSpan(28 + json, bin).ToArray());
    }

    private static byte[] Written(JsonObject json, byte[] bin)
    {
        StringBuilder text = new();
        Write(text, json);
        while (text.Length % 4 != 0) text.Append(' ');
        byte[] head = Encoding.ASCII.GetBytes(text.ToString());
        using MemoryStream file = new(28 + head.Length + bin.Length);
        using BinaryWriter writer = new(file);
        writer.Write(Encoding.ASCII.GetBytes("glTF"));
        writer.Write(2);
        writer.Write(28 + head.Length + bin.Length);
        writer.Write(head.Length);
        writer.Write(Encoding.ASCII.GetBytes("JSON"));
        writer.Write(head);
        writer.Write(bin.Length);
        writer.Write(Encoding.ASCII.GetBytes("BIN\0"));
        writer.Write(bin);
        return file.ToArray();
    }

    /// <summary>A sum of every piece of data the bone's own parts (all but the features) use, and of every image.</summary>
    private static List<string> BoneData(JsonObject j, byte[] bin)
    {
        JsonArray views = Array(j, "bufferViews"), accessors = Array(j, "accessors"), meshes = Array(j, "meshes");
        string Sum(int index) => Convert.ToHexString(SHA256.HashData(bin.AsSpan(views[index]!["byteOffset"] is { } at ? (int)at : 0, (int)views[index]!["byteLength"]!)));
        List<string> found = new();
        foreach (JsonNode? node in Array(j, "nodes"))
        {
            if (node!["mesh"] == null || node["extras"] is JsonObject extras && extras.ContainsKey("bones_feature")) continue;
            foreach (JsonNode? primitive in (JsonArray)meshes[(int)node["mesh"]!]!["primitives"]!)
            {
                IEnumerable<(string Name, int Accessor)> parts = ((JsonObject)primitive!["attributes"]!).Select(a => (a.Key, (int)a.Value!)).OrderBy(a => a.Key, StringComparer.Ordinal);
                if (primitive["indices"] != null) parts = parts.Append(("indices", (int)primitive["indices"]!));
                foreach ((string name, int index) in parts)
                {
                    JsonNode a = accessors[index]!;
                    found.Add($"{name} {a["count"]} {a["type"]} {a["componentType"]} {a["byteOffset"]?.ToString() ?? "0"} {Sum((int)a["bufferView"]!)}");
                }
            }
        }
        foreach (JsonNode? image in j["images"] as JsonArray ?? new JsonArray())
            if (image!["bufferView"] != null) found.Add("image " + Sum((int)image["bufferView"]!));
        return found;
    }

    private static JsonArray Array(JsonObject from, string name) => from[name] as JsonArray ?? new JsonArray();

    private static JsonArray Numbers(IEnumerable<int> numbers) => new(numbers.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());

    private static Dictionary<int, int> Renumbered(IReadOnlyList<int> kept) => Enumerable.Range(0, kept.Count).ToDictionary(i => kept[i], i => i);

    /// <summary>Leave only these of a list's entries, in this order.</summary>
    private static JsonArray Kept(JsonObject j, string list, IEnumerable<int> entries)
    {
        JsonArray all = Array(j, list), kept = new();
        foreach (int i in entries) kept.Add(all[i]!.DeepClone());
        j[list] = kept;
        return kept;
    }

    // ---- JSON, written the way the collection's files are ---------------------------------------
    // No spaces, plain ASCII, and each number in the shortest form that reads back the same, so that a
    // file cleaned twice, or on another computer, comes out the same to the byte.

    private static void Write(StringBuilder to, JsonNode? node)
    {
        switch (node)
        {
            case null: to.Append("null"); break;
            case JsonObject o:
                to.Append('{');
                bool first = true;
                foreach ((string key, JsonNode? value) in o)
                {
                    if (!first) to.Append(',');
                    first = false;
                    WriteText(to, key);
                    to.Append(':');
                    Write(to, value);
                }
                to.Append('}');
                break;
            case JsonArray a:
                to.Append('[');
                for (int i = 0; i < a.Count; i++)
                {
                    if (i > 0) to.Append(',');
                    Write(to, a[i]);
                }
                to.Append(']');
                break;
            default:
                switch (node.GetValueKind())
                {
                    case JsonValueKind.String: WriteText(to, node.GetValue<string>()); break;
                    case JsonValueKind.Number: to.Append(Number(node.ToJsonString())); break;
                    case JsonValueKind.True: to.Append("true"); break;
                    case JsonValueKind.False: to.Append("false"); break;
                    default: to.Append("null"); break;
                }
                break;
        }
    }

    private static void WriteText(StringBuilder to, string text)
    {
        to.Append('"');
        foreach (char c in text)
            switch (c)
            {
                case '"': to.Append("\\\""); break;
                case '\\': to.Append("\\\\"); break;
                case '\n': to.Append("\\n"); break;
                case '\r': to.Append("\\r"); break;
                case '\t': to.Append("\\t"); break;
                case '\f': to.Append("\\f"); break;
                case '\b': to.Append("\\b"); break;
                case >= ' ' and <= '~': to.Append(c); break;
                default: to.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); break;
            }
        to.Append('"');
    }

    /// <summary>A number as it is written: a whole number as it stands; any other in its shortest form, with a power of ten only when it is very large or very small.</summary>
    internal static string Number(string raw)
    {
        if (raw.IndexOfAny(new[] { '.', 'e', 'E' }) < 0) return raw == "-0" ? "0" : raw;
        double value = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        string sign = double.IsNegative(value) ? "-" : "";
        string shortest = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        int e = shortest.IndexOf('E');
        int power = e < 0 ? 0 : int.Parse(shortest[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        string mantissa = e < 0 ? shortest : shortest[..e];
        int dot = mantissa.IndexOf('.');
        string all = mantissa.Replace(".", ""), digits = all.TrimStart('0');
        // The value is 0.digits times ten to the point.
        int point = (dot < 0 ? mantissa.Length : dot) - (all.Length - digits.Length) + power;
        digits = digits.TrimEnd('0');
        if (digits.Length == 0) return sign + "0.0";
        if (point <= -4 || point > 16)
        {
            int ten = point - 1;
            return $"{sign}{digits[0]}{(digits.Length > 1 ? "." + digits[1..] : "")}e{(ten < 0 ? '-' : '+')}{Math.Abs(ten).ToString("00", CultureInfo.InvariantCulture)}";
        }
        if (point <= 0) return sign + "0." + new string('0', -point) + digits;
        return point >= digits.Length ? sign + digits + new string('0', point - digits.Length) + ".0" : $"{sign}{digits[..point]}.{digits[point..]}";
    }

    private static string Slashes(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
