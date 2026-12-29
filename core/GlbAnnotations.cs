// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bones.Core;

/// <summary>
/// Writes a model's features into its .glb file, so that any program that
/// reads glTF can show them and read them. Each feature becomes a named
/// part of the model with simple geometry of its own (a marker, a line, an
/// outline, a patch of surface) and carries its name, note, colour and
/// measurements as data. The scan itself is not touched: its bytes stay
/// exactly as they were, and the features are added after them, so they
/// can be taken out or written again at any time.
/// </summary>
public static class GlbAnnotations
{
    /// <summary>The name of the part that holds every feature.</summary>
    public const string RootName = "Bones_annotations";
    /// <summary>The key, in the file's own data and in each feature's, under which this is recorded.</summary>
    public const string Key = "bones_annotations", FeatureKey = "bones_feature";

    private const uint GlbMagic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942;
    private const int Triangles = 4, LineStrip = 3;

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    /// <summary>The glTF extension that marks a part as hidden (KHR_node_visibility): listed as used, never as required, so a program that does not know it shows the part.</summary>
    public const string VisibilityExtension = "KHR_node_visibility";

    /// <summary>
    /// Write these features into a .glb, replacing any written before.
    /// Areas and painted areas need the scan's surface to be drawn; without
    /// it they are written as data only. Every feature is written, hidden
    /// ones too (marked hidden, for the programs that know how). With a
    /// <paramref name="model"/> record, what Bones knows about the scan is
    /// written with them, even when there are no features (D-090); the
    /// features' figures are then in true millimetres. Features in
    /// <paramref name="ownFeatures"/> are marked as the person's own.
    /// Returns how many features were written. With
    /// <paramref name="outputPath"/> the result goes to another file and
    /// the first is left as it is.
    /// </summary>
    public static int Write(string glbPath, IReadOnlyList<Annotation> annotations, SurfaceGraph? surface, double modelRadius, string? outputPath = null,
        ModelRecord? model = null, IReadOnlyCollection<Annotation>? ownFeatures = null)
    {
        (JsonObject root, byte[] binary) = ReadGlb(glbPath, withBinary: true);
        binary = Strip(root, binary);
        if (annotations.Count > 0 || model != null)
        {
            binary = Append(root, binary, annotations, surface, Math.Max(modelRadius, 1e-6), model, ownFeatures);
            root["extras"]![Key]!["stamp"] = StampOf(annotations, model, ownFeatures);
        }
        WriteGlb(outputPath ?? glbPath, root, binary);
        return annotations.Count;
    }

    /// <summary>
    /// A short mark that changes whenever the features do, or what is known
    /// of the scan, for telling whether a file is up to date. Empty when
    /// there is nothing to write.
    /// </summary>
    public static string StampOf(IReadOnlyList<Annotation> annotations, ModelRecord? model = null, IReadOnlyCollection<Annotation>? ownFeatures = null)
    {
        if (annotations.Count == 0 && model == null) return "";
        ModelSettings holder = new();
        holder.Annotations.AddRange(annotations);
        string text = ModelSettingsStore.ToText(holder);
        if (model != null) text += "\n" + model.ToJson(annotations.Count).ToJsonString(Compact) + "\n" + (model.Personal?.ToJson().ToJsonString(Compact) ?? "");
        if (ownFeatures is { Count: > 0 }) text += "\n" + string.Join(",", annotations.Select(a => ownFeatures.Contains(a) ? "1" : "0"));
        ulong hash = 14695981039346656037UL;
        foreach (byte b in Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }
        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    /// <summary>What Bones knows about the scan, as written in a .glb (D-090), as text; empty if the file has no record.</summary>
    public static string ModelIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        return root["extras"]?[Key]?["model"] is JsonObject model ? model.ToJsonString(Compact) : "";
    }

    /// <summary>The person's own marks and notes written in a .glb, as text; empty if there are none.</summary>
    public static string PersonalIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        return root["extras"]?[Key]?["personal"] is JsonObject personal ? personal.ToJsonString(Compact) : "";
    }

    /// <summary>The names of the features written into a .glb as hidden, in order.</summary>
    public static List<string> HiddenIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        List<string> names = new();
        if (root["nodes"] is not JsonArray nodes) return names;
        foreach (JsonObject node in nodes.OfType<JsonObject>())
            if (node["extras"]?[FeatureKey] is JsonObject && node["extensions"]?[VisibilityExtension]?["visible"]?.GetValue<bool>() == false)
                names.Add(node["name"]?.GetValue<string>() ?? "");
        return names;
    }

    /// <summary>The glTF extensions a .glb lists as used, and those it lists as required.</summary>
    public static (List<string> Used, List<string> Required) ExtensionsIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        static List<string> Of(JsonNode? list) => list is JsonArray array ? array.Select(n => n?.GetValue<string>() ?? "").ToList() : new List<string>();
        return (Of(root["extensionsUsed"]), Of(root["extensionsRequired"]));
    }

    /// <summary>The mark of the features last written into a .glb; empty if it holds none. Reads only the file's description, not the scan.</summary>
    public static string StampIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        return root["extras"]?[Key]?["stamp"]?.GetValue<string>() ?? "";
    }

    /// <summary>The names of the features written into a .glb, in order; empty if there are none.</summary>
    public static List<string> NamesIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        List<string> names = new();
        if (root["nodes"] is not JsonArray nodes) return names;
        JsonObject? holder = nodes.OfType<JsonObject>().FirstOrDefault(n => n["name"]?.GetValue<string>() == RootName);
        if (holder?["children"] is not JsonArray children) return names;
        foreach (JsonNode? child in children)
            if (child != null && nodes[child.GetValue<int>()] is JsonObject node) names.Add(node["name"]?.GetValue<string>() ?? "");
        return names;
    }

    /// <summary>The data written with each feature in a .glb, as text (one JSON object per feature), in order.</summary>
    public static List<string> DataIn(string glbPath)
    {
        (JsonObject root, _) = ReadGlb(glbPath, withBinary: false);
        List<string> data = new();
        if (root["nodes"] is not JsonArray nodes) return data;
        foreach (JsonObject node in nodes.OfType<JsonObject>())
            if (node["extras"]?[FeatureKey] is JsonObject feature) data.Add(feature.ToJsonString(Compact));
        return data;
    }

    // ---- Reading and writing the container -----------------------------------------

    private static (JsonObject Root, byte[] Binary) ReadGlb(string path, bool withBinary)
    {
        using FileStream stream = File.OpenRead(path);
        using BinaryReader reader = new(stream);
        if (stream.Length < 20 || reader.ReadUInt32() != GlbMagic || reader.ReadUInt32() != 2) throw new InvalidDataException("The model file is not a GLB file that can be read.");
        long length = Math.Min(reader.ReadUInt32(), stream.Length);
        byte[]? json = null, binary = null;
        while (stream.Position + 8 <= length)
        {
            uint chunkLength = reader.ReadUInt32(), chunkType = reader.ReadUInt32();
            if (stream.Position + chunkLength > stream.Length) throw new InvalidDataException("The model file is cut short.");
            if (chunkType == JsonChunk && json == null) json = reader.ReadBytes((int)chunkLength);
            else if (chunkType == BinChunk && binary == null && withBinary)
            {
                binary = new byte[chunkLength];
                stream.ReadExactly(binary);
            }
            else stream.Seek(chunkLength, SeekOrigin.Current);
        }
        if (json == null || JsonNode.Parse(json) is not JsonObject root) throw new InvalidDataException("The model file has no description of its contents.");
        return (root, binary ?? Array.Empty<byte>());
    }

    private static void WriteGlb(string path, JsonObject root, byte[] binary)
    {
        byte[] json = Encoding.UTF8.GetBytes(root.ToJsonString(Compact));
        int jsonPadding = (4 - json.Length % 4) % 4, binaryPadding = (4 - binary.Length % 4) % 4;
        string temporary = path + ".writing";
        using (FileStream stream = File.Create(temporary))
        using (BinaryWriter writer = new(stream))
        {
            long total = 12 + 8 + json.Length + jsonPadding + (binary.Length > 0 ? 8 + binary.Length + binaryPadding : 0);
            writer.Write(GlbMagic);
            writer.Write(2u);
            writer.Write((uint)total);
            writer.Write((uint)(json.Length + jsonPadding));
            writer.Write(JsonChunk);
            writer.Write(json);
            for (int i = 0; i < jsonPadding; i++) writer.Write((byte)' ');
            if (binary.Length > 0)
            {
                writer.Write((uint)(binary.Length + binaryPadding));
                writer.Write(BinChunk);
                writer.Write(binary);
                for (int i = 0; i < binaryPadding; i++) writer.Write((byte)0);
            }
        }
        File.Move(temporary, path, overwrite: true);
    }

    // ---- Taking earlier features out -------------------------------------------------

    /// <summary>Remove features written before, leaving the file as it was before any were added. Returns the binary data cut back to the scan's own.</summary>
    private static byte[] Strip(JsonObject root, byte[] binary)
    {
        if (root["extras"] is not JsonObject extras || extras[Key] is not JsonObject marks) return binary;
        int Count(string name) => marks[name]?.GetValue<int>() ?? 0;

        foreach (string list in new[] { "nodes", "meshes", "accessors", "bufferViews", "materials" })
        {
            if (root[list] is not JsonArray array) continue;
            int keep = Math.Clamp(Count(list), 0, array.Count);
            while (array.Count > keep) array.RemoveAt(array.Count - 1);
            if (array.Count == 0) root.Remove(list);   // glTF does not allow an empty list.
        }
        int firstFeatureNode = Count("nodes");
        if (root["scenes"] is JsonArray scenes)
            foreach (JsonObject scene in scenes.OfType<JsonObject>())
                if (scene["nodes"] is JsonArray shown)
                    for (int i = shown.Count - 1; i >= 0; i--)
                        if (shown[i]!.GetValue<int>() >= firstFeatureNode) shown.RemoveAt(i);

        // An extension listed only for the features is taken off the list again.
        if (marks["added_extensions"] is JsonArray added && root["extensionsUsed"] is JsonArray used)
        {
            foreach (string name in added.Select(n => n?.GetValue<string>() ?? ""))
                for (int i = used.Count - 1; i >= 0; i--)
                    if (used[i]?.GetValue<string>() == name) used.RemoveAt(i);
            if (used.Count == 0) root.Remove("extensionsUsed");
        }

        int binaryLength = Math.Clamp(Count("binLength"), 0, binary.Length);
        if (binaryLength < binary.Length) binary = binary.AsSpan(0, binaryLength).ToArray();
        if (root["buffers"] is JsonArray buffers && buffers.Count > 0 && buffers[0] is JsonObject buffer) buffer["byteLength"] = binary.Length;

        extras.Remove(Key);
        if (extras.Count == 0) root.Remove("extras");
        return binary;
    }

    // ---- Adding the features ---------------------------------------------------------

    private sealed class Shape
    {
        public int Mode = Triangles;
        public List<float> Points = new();
        public List<int>? Corners;
        public bool SeeThrough;
    }

    private static byte[] Append(JsonObject root, byte[] binary, IReadOnlyList<Annotation> annotations, SurfaceGraph? surface, double radius,
        ModelRecord? model, IReadOnlyCollection<Annotation>? ownFeatures)
    {
        JsonArray List(string name)
        {
            if (root[name] is JsonArray existing) return existing;
            JsonArray made = new();
            root[name] = made;
            return made;
        }
        JsonArray nodes = List("nodes"), meshes = List("meshes"), accessors = List("accessors"), views = List("bufferViews"), materials = List("materials");
        if (root["buffers"] is not JsonArray buffers || buffers.Count == 0 || buffers[0] is not JsonObject buffer)
            throw new InvalidDataException("The model file holds no data to add to.");

        JsonObject extras = root["extras"] as JsonObject ?? new JsonObject();
        root["extras"] = extras;
        JsonObject marks = new()
        {
            ["version"] = 2,
            ["units"] = "millimetres",
            ["nodes"] = nodes.Count,
            ["meshes"] = meshes.Count,
            ["accessors"] = accessors.Count,
            ["bufferViews"] = views.Count,
            ["materials"] = materials.Count,
            ["binLength"] = binary.Length,
        };
        extras[Key] = marks;
        int hidden = annotations.Count(a => !a.Shown);
        if (model != null)
        {
            marks["model"] = model.ToJson(annotations.Count, hidden);
            if (model.Personal != null) marks["personal"] = model.Personal.ToJson();
        }
        if (annotations.Count == 0)
        {
            // Only the record: no lists are left empty, which glTF does not allow.
            foreach (string list in new[] { "nodes", "meshes", "accessors", "bufferViews", "materials" })
                if (root[list] is JsonArray { Count: 0 }) root.Remove(list);
            return binary;
        }
        double factor = model?.Factor ?? 1.0;

        // Hidden features are marked hidden for the programs that know how (and shown by those that do not).
        if (hidden > 0)
        {
            if (root["extensionsUsed"] is not JsonArray used) root["extensionsUsed"] = used = new JsonArray();
            if (!used.Any(n => n?.GetValue<string>() == VisibilityExtension))
            {
                used.Add(VisibilityExtension);
                marks["added_extensions"] = new JsonArray(VisibilityExtension);
            }
        }

        using MemoryStream data = new();
        data.Write(binary);
        void Align() { while (data.Length % 4 != 0) data.WriteByte(0); }

        int AddPoints(List<float> points)
        {
            Align();
            int offset = (int)data.Length;
            float[] min = { float.MaxValue, float.MaxValue, float.MaxValue }, max = { float.MinValue, float.MinValue, float.MinValue };
            using (BinaryWriter writer = new(data, Encoding.UTF8, leaveOpen: true))
                for (int i = 0; i < points.Count; i++)
                {
                    writer.Write(points[i]);
                    min[i % 3] = Math.Min(min[i % 3], points[i]);
                    max[i % 3] = Math.Max(max[i % 3], points[i]);
                }
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = points.Count * 4, ["target"] = 34962 });
            accessors.Add(new JsonObject
            {
                ["bufferView"] = views.Count - 1, ["componentType"] = 5126, ["count"] = points.Count / 3, ["type"] = "VEC3",
                ["min"] = new JsonArray(min[0], min[1], min[2]), ["max"] = new JsonArray(max[0], max[1], max[2]),
            });
            return accessors.Count - 1;
        }

        int AddCorners(List<int> corners)
        {
            Align();
            int offset = (int)data.Length;
            using (BinaryWriter writer = new(data, Encoding.UTF8, leaveOpen: true))
                foreach (int corner in corners) writer.Write((uint)corner);
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = corners.Count * 4, ["target"] = 34963 });
            accessors.Add(new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = 5125, ["count"] = corners.Count, ["type"] = "SCALAR" });
            return accessors.Count - 1;
        }

        Dictionary<string, int> materialFor = new();
        int Material(string hex, bool seeThrough)
        {
            string key = hex.ToLowerInvariant() + (seeThrough ? "/t" : "");
            if (materialFor.TryGetValue(key, out int known)) return known;
            (double r, double g, double b) = Linear(hex);
            JsonObject material = new()
            {
                ["name"] = "Feature " + hex.ToLowerInvariant() + (seeThrough ? " (area)" : ""),
                ["pbrMetallicRoughness"] = new JsonObject { ["baseColorFactor"] = new JsonArray(R(r), R(g), R(b), seeThrough ? 0.6 : 1.0), ["metallicFactor"] = 0.0, ["roughnessFactor"] = 1.0 },
                // A little glow of its own colour, so a feature shows in a viewer whatever its lighting.
                ["emissiveFactor"] = new JsonArray(R(r * 0.5), R(g * 0.5), R(b * 0.5)),
                ["doubleSided"] = true,
            };
            if (seeThrough) material["alphaMode"] = "BLEND";
            materials.Add(material);
            return materialFor[key] = materials.Count - 1;
        }

        JsonArray children = new();
        foreach (Annotation annotation in annotations)
        {
            List<Shape> shapes = ShapesOf(annotation, surface, radius);
            JsonObject feature = DataOf(annotation, surface, factor);
            if (ownFeatures != null && ownFeatures.Contains(annotation)) feature["own"] = true;
            JsonObject node = new() { ["name"] = NameOf(annotation), ["extras"] = new JsonObject { [FeatureKey] = feature } };
            if (!annotation.Shown) node["extensions"] = new JsonObject { [VisibilityExtension] = new JsonObject { ["visible"] = false } };
            if (shapes.Count > 0)
            {
                JsonArray primitives = new();
                foreach (Shape shape in shapes)
                {
                    JsonObject primitive = new() { ["attributes"] = new JsonObject { ["POSITION"] = AddPoints(shape.Points) }, ["mode"] = shape.Mode, ["material"] = Material(annotation.Colour, shape.SeeThrough) };
                    if (shape.Corners != null) primitive["indices"] = AddCorners(shape.Corners);
                    primitives.Add(primitive);
                }
                meshes.Add(new JsonObject { ["name"] = NameOf(annotation), ["primitives"] = primitives });
                node["mesh"] = meshes.Count - 1;
            }
            nodes.Add(node);
            children.Add(nodes.Count - 1);
        }
        nodes.Add(new JsonObject { ["name"] = RootName, ["children"] = children });
        int holder = nodes.Count - 1;

        // The part that holds the features is shown beside the scan in the file's scene.
        JsonArray scenes = List("scenes");
        if (scenes.Count == 0) scenes.Add(new JsonObject { ["nodes"] = new JsonArray() });
        int sceneIndex = Math.Clamp(root["scene"]?.GetValue<int>() ?? 0, 0, scenes.Count - 1);
        if (scenes[sceneIndex] is JsonObject scene)
        {
            if (scene["nodes"] is not JsonArray shown) scene["nodes"] = shown = new JsonArray();
            shown.Add(holder);
        }

        Align();
        buffer["byteLength"] = (int)data.Length;
        return data.ToArray();
    }

    /// <summary>A number rounded for the file; a rounded nothing is written 0, never -0.</summary>
    private static double R(double value)
    {
        double rounded = Math.Round(value, 5);
        return rounded == 0 ? 0 : rounded;
    }

    private static string NameOf(Annotation annotation) =>
        annotation.Name.Trim().Length > 0 ? annotation.Name.Trim() : KindWord(annotation.Kind);

    private static string KindWord(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Line => "line",
        AnnotationKind.Area => "area",
        AnnotationKind.Brush => "painted area",
        AnnotationKind.Distance => "distance",
        AnnotationKind.Polygon => "polygon",
        AnnotationKind.Section => "section",
        AnnotationKind.Angle => "angle",
        AnnotationKind.Board => "board",
        AnnotationKind.Fit => "fit",
        AnnotationKind.Height => "height",
        _ => "point",
    };

    /// <summary>The outline a kept section cuts from the scan, or none without the scan's surface or a sound plane.</summary>
    private static SectionOutline? OutlineOf(Annotation annotation, SurfaceGraph? surface)
    {
        if (annotation.Kind != AnnotationKind.Section || surface == null || SectionPlane.FromWord(annotation.Section) is not { } plane) return null;
        SectionOutline outline = SectionCutter.Of(surface).Cut(plane);
        return outline.Empty ? null : outline;
    }

    /// <summary>"#rrggbb" as it is seen on a screen, turned into the linear values glTF materials use.</summary>
    private static (double R, double G, double B) Linear(string hex)
    {
        double Channel(int at)
        {
            if (hex.Length != 7 || hex[0] != '#' || !int.TryParse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value)) return 0.8;
            double s = value / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return (Channel(1), Channel(3), Channel(5));
    }

    /// <summary>What a program is told about a feature: everything it would need to draw or list it itself.</summary>
    private static JsonObject DataOf(Annotation annotation, SurfaceGraph? surface, double factor)
    {
        JsonArray Point(double[] p) => new(R(p[0]), R(p[1]), R(p[2]));
        // Sizes in true millimetres: the stored model's, times the scale's factor (1 unless its units were corrected after import).
        double L(double length) => R(length * factor);
        double A(double area) => R(area * factor * factor);
        JsonObject data = new()
        {
            ["id"] = annotation.Id,
            ["kind"] = KindWord(annotation.Kind),
            ["name"] = annotation.Name.Trim(),
            ["note"] = annotation.Note.Trim(),
            ["colour"] = annotation.Colour,
            ["units"] = "millimetres",
            ["shown"] = annotation.Shown,
            ["position"] = Point(annotation.Start),
        };
        if (!annotation.Study) data["in_study"] = false;
        if (!annotation.Figures) data["figures_shown"] = false;
        if (annotation.Path.Count > 0) data["points"] = new JsonArray(annotation.Path.Select(p => (JsonNode)Point(p)).ToArray());
        switch (annotation.Kind)
        {
            case AnnotationKind.Line when annotation.Path.Count >= 2:
                data["length_along_surface"] = L(Measure.Length(annotation.Path));
                break;
            case AnnotationKind.Distance when annotation.Path.Count >= 2:
                data["length"] = L(Measure.Length(annotation.Path));
                data["steps"] = new JsonArray(Measure.Steps(annotation.Path).Select(s => (JsonNode)L(s)).ToArray());
                break;
            case AnnotationKind.Angle when annotation.Path.Count == 3 && !double.IsNaN(Measure.Angle(annotation.Path)):
                // The corner is the second point; the arms run from it to the first and to the third.
                data["angle_degrees"] = R(Measure.Angle(annotation.Path));
                data["arms"] = new JsonArray((JsonNode)L(Measure.Distance(annotation.Path[1], annotation.Path[0])), (JsonNode)L(Measure.Distance(annotation.Path[1], annotation.Path[2])));
                break;
            case AnnotationKind.Angle when annotation.Path.Count == 4 && !double.IsNaN(Measure.Angle(annotation.Path)):
                // Between two lines: the first point to the second, and the third to the fourth.
                data["angle_degrees"] = R(Measure.Angle(annotation.Path));
                data["between"] = "two lines";
                data["lines"] = new JsonArray((JsonNode)L(Measure.Distance(annotation.Path[0], annotation.Path[1])), (JsonNode)L(Measure.Distance(annotation.Path[2], annotation.Path[3])));
                break;
            case AnnotationKind.Board when BoardMeasure.FromWord(annotation.Board) is { } board && !double.IsNaN(BoardMeasure.LengthOf(annotation)):
                // As on an osteometric board: the distance between two parallel plates closed on the scan along the direction.
                data["length"] = L(BoardMeasure.LengthOf(annotation));
                data["direction"] = Point(board.Axis);
                data["measured"] = board.Way;
                break;
            case AnnotationKind.Fit when annotation.Fit != null:
            {
                // A shape fitted by least squares to spots picked or to painted surface, and how far the spots lie from it.
                data["shape"] = annotation.Fit;
                data["fitted_to"] = FitMeasure.FromPaint(annotation) ? "painted surface" : "picked spots";
                if (FitMeasure.Of(annotation, surface, out _) is not { } fit) break;
                data["centre"] = Point(fit.Centre);
                if (fit.Shape == FitMeasure.Cylinder) data["axis"] = Point(fit.Normal);
                else if (fit.Shape != FitMeasure.Sphere) data["normal"] = Point(fit.Normal);
                if (fit.Shape != FitMeasure.Plane) { data["diameter"] = L(fit.Diameter); data["radius"] = L(fit.Radius); }
                // How far the spots reach along a cylinder's axis: as long as it is drawn.
                if (fit.Shape == FitMeasure.Cylinder) data["length"] = L(fit.Length);
                data["spots"] = fit.Spots;
                data["rms_deviation"] = L(fit.Rms);
                data["greatest_deviation"] = L(fit.Greatest);
                break;
            }
            case AnnotationKind.Height when HeightMeasure.Of(annotation) is { } height:
                // The shortest distance from the last point to a plane or a line (a subtense), square to it.
                data["height"] = L(height.Height);
                data["foot"] = Point(height.Foot);
                data["from"] = height.Way switch { HeightMeasure.Line => "line", HeightMeasure.Taken => "plane taken from another feature", _ => "plane through three points" };
                if (height.Way == HeightMeasure.Line)
                {
                    data["chord"] = L(height.Chord);
                    // Where the foot falls along the chord: 0 at its first point, 1 at its second.
                    data["fraction"] = R(height.Fraction);
                }
                else data["plane_normal"] = Point(height.Direction);
                break;
            case AnnotationKind.Polygon when annotation.Path.Count >= 3:
                data["area"] = A(Measure.PolygonArea(annotation.Path));
                data["perimeter"] = L(Measure.Length(annotation.Path, closed: true));
                break;
            case AnnotationKind.Area:
                data["reach_along_surface"] = L(annotation.Radius);
                if (surface != null) data["surface_area"] = A(surface.AreaOf(PatchOf(annotation, surface)));
                break;
            case AnnotationKind.Brush:
                if (surface != null && annotation.PaintedOf == surface.PointCount) data["surface_area"] = A(surface.AreaOf(PatchOf(annotation, surface)));
                break;
            case AnnotationKind.Section when SectionPlane.FromWord(annotation.Section) is { } plane:
                // The plane: every point p of it has direction . p = distance.
                data["plane_direction"] = Point(plane.Axis);
                data["plane_distance"] = R(plane.At);
                data["plane_kind"] = plane.Kind;
                if (OutlineOf(annotation, surface) is { } outline)
                {
                    data["outline_closed"] = outline.Closed;
                    data["line_cut"] = L(outline.LineLength);
                    if (outline.OpenRuns > 0) data["open_lines"] = outline.OpenRuns;
                    if (outline.Pieces > 0)
                    {
                        // Of the closed outlines only, where some lines are open.
                        data["pieces"] = outline.Pieces;
                        data["perimeter"] = L(outline.Perimeter);
                        data["area"] = A(outline.Area);
                        data["greatest_breadth"] = L(outline.GreatestBreadth);
                        data["least_breadth"] = L(outline.LeastBreadth);
                        if (outline.Hollows > 0)
                        {
                            data["hollows"] = outline.Hollows;
                            data["hollow_area"] = A(outline.HollowArea);
                            data["total_area"] = A(outline.TotalArea);
                        }
                    }
                }
                break;
        }
        return data;
    }

    /// <summary>
    /// A fitted shape as runs of points: a circle's ring; a sphere's three
    /// great circles; a plane's square; a cylinder's two end rings, where its
    /// spots end along the axis, then four lines along its side. Every run
    /// but those four lines is closed (its last point is its first).
    /// </summary>
    public static List<List<double[]>> FitRings(FitMeasure.Fitted fit, double modelRadius)
    {
        List<List<double[]>> rings = new();
        double[] n = fit.Normal;
        double[] helper = Math.Abs(n[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 };
        double[] u = Unit(Cross(n, helper)), v = Cross(n, u);
        List<double[]> Ring(double[] a, double[] b, double r, double shift = 0)
        {
            List<double[]> ring = new();
            double[] middle = { fit.Centre[0] + n[0] * shift, fit.Centre[1] + n[1] * shift, fit.Centre[2] + n[2] * shift };
            for (int i = 0; i <= 64; i++)
            {
                double t = Math.PI * 2 * i / 64, c = Math.Cos(t) * r, s = Math.Sin(t) * r;
                ring.Add(new[] { middle[0] + a[0] * c + b[0] * s, middle[1] + a[1] * c + b[1] * s, middle[2] + a[2] * c + b[2] * s });
            }
            return ring;
        }
        switch (fit.Shape)
        {
            case FitMeasure.Circle:
                rings.Add(Ring(u, v, fit.Radius));
                break;
            case FitMeasure.Cylinder:
            {
                double halfLength = fit.Length / 2;
                List<double[]> low = Ring(u, v, fit.Radius, -halfLength), high = Ring(u, v, fit.Radius, halfLength);
                rings.Add(low);
                rings.Add(high);
                for (int i = 0; i < 64; i += 16) rings.Add(new List<double[]> { low[i], high[i] });
                break;
            }
            case FitMeasure.Sphere:
                double[] x = { 1, 0, 0 }, y = { 0, 1, 0 }, z = { 0, 0, 1 };
                rings.Add(Ring(x, y, fit.Radius));
                rings.Add(Ring(y, z, fit.Radius));
                rings.Add(Ring(z, x, fit.Radius));
                break;
            default:
                double half = Math.Max(modelRadius * 0.15, 1e-6);
                double[] Corner(double a, double b) => new[] { fit.Centre[0] + u[0] * a + v[0] * b, fit.Centre[1] + u[1] * a + v[1] * b, fit.Centre[2] + u[2] * a + v[2] * b };
                rings.Add(new List<double[]> { Corner(-half, -half), Corner(half, -half), Corner(half, half), Corner(-half, half), Corner(-half, -half) });
                break;
        }
        return rings;
    }

    private static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };

    private static double[] Unit(double[] a)
    {
        double l = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
        return l > 0 ? new[] { a[0] / l, a[1] / l, a[2] / l } : new double[] { 0, 0, 1 };
    }

    private static List<int> PatchOf(Annotation annotation, SurfaceGraph surface)
    {
        if (annotation.Kind == AnnotationKind.Area)
        {
            int centre = surface.NearestPoint(annotation.Start[0], annotation.Start[1], annotation.Start[2]);
            return centre < 0 ? new List<int>() : surface.Patch(centre, annotation.Radius);
        }
        return annotation.PaintedOf == surface.PointCount ? surface.TrianglesAmong(Measure.FromRuns(annotation.Painted, surface.PointCount)) : new List<int>();
    }

    private static List<Shape> ShapesOf(Annotation annotation, SurfaceGraph? surface, double radius)
    {
        List<Shape> shapes = new();
        double marker = radius * 0.012;
        switch (annotation.Kind)
        {
            case AnnotationKind.Point:
                shapes.Add(Marker(annotation.Start, marker));
                break;
            case AnnotationKind.Line:
                if (annotation.Path.Count >= 2) shapes.Add(Run(annotation.Path, LineStrip));
                else shapes.Add(Marker(annotation.Start, marker));
                break;
            case AnnotationKind.Angle when annotation.Path.Count == 4:
                // Two lines, each a run of its own.
                shapes.Add(Run(annotation.Path.Take(2).ToList(), LineStrip));
                shapes.Add(Run(annotation.Path.Skip(2).ToList(), LineStrip));
                foreach (double[] point in annotation.Path) shapes.Add(Marker(point, marker * 0.8));
                break;
            case AnnotationKind.Distance:
            case AnnotationKind.Polygon:
            case AnnotationKind.Angle:
                if (annotation.Path.Count >= 2) shapes.Add(Run(annotation.Kind == AnnotationKind.Polygon && annotation.Path.Count >= 3 ? annotation.Path.Append(annotation.Path[0]).ToList() : annotation.Path, LineStrip));
                foreach (double[] point in annotation.Path) shapes.Add(Marker(point, marker * 0.8));
                break;
            case AnnotationKind.Board:
                // The line between the middles of the two plates, and the two points they touch.
                if (BoardMeasure.Plates(annotation) is { } plates) shapes.Add(Run(new List<double[]> { plates.Low, plates.High }, LineStrip));
                foreach (double[] point in annotation.Path) shapes.Add(Marker(point, marker * 0.8));
                break;
            case AnnotationKind.Fit:
                foreach (double[] point in annotation.Path) shapes.Add(Marker(point, marker * 0.8));
                if (FitMeasure.Of(annotation, surface, out _) is { } fitted)
                    foreach (List<double[]> ring in FitRings(fitted, radius)) shapes.Add(Run(ring, LineStrip));
                else if (annotation.Path.Count == 0) shapes.Add(Marker(annotation.Start, marker));
                break;
            case AnnotationKind.Height:
                // The point, the square from it to the plane or line, and the plane's square or the line.
                if (HeightMeasure.Of(annotation) is { } measured)
                {
                    shapes.Add(Run(new List<double[]> { measured.Point, measured.Foot }, LineStrip));
                    if (measured.Way == HeightMeasure.Line)
                    {
                        shapes.Add(Run(annotation.Path.Take(2).ToList(), LineStrip));
                        if (HeightMeasure.ChordCarriedOn(measured, annotation.Path) is { } beyond) shapes.Add(Run(beyond, LineStrip));
                    }
                    else shapes.Add(Run(HeightMeasure.Square(measured, annotation.Path, radius), LineStrip));
                }
                foreach (double[] point in annotation.Height == HeightMeasure.Taken ? annotation.Path.Skip(3) : annotation.Path) shapes.Add(Marker(point, marker * 0.8));
                break;
            case AnnotationKind.Area:
            case AnnotationKind.Brush:
                if (surface != null && Patch(PatchOf(annotation, surface), surface, radius * 0.002) is { } patch) shapes.Add(patch);
                else if (annotation.Kind == AnnotationKind.Area) shapes.Add(Marker(annotation.Start, marker));
                break;
            case AnnotationKind.Section:
                // The outline's own lines, each as a run; a closed one comes back to its first point.
                if (OutlineOf(annotation, surface) is { } outline)
                {
                    foreach (SectionLoop loop in outline.Loops)
                    {
                        if (loop.PointCount < 2) continue;
                        List<double[]> run = new(loop.PointCount + 1);
                        for (int i = 0; i < loop.PointCount; i++) run.Add(new[] { loop.Points[i * 3], loop.Points[i * 3 + 1], loop.Points[i * 3 + 2] });
                        if (loop.Closed) run.Add(run[0]);
                        shapes.Add(Run(run, LineStrip));
                    }
                }
                else shapes.Add(Marker(annotation.Start, marker));
                break;
        }
        return shapes;
    }

    private static Shape Run(List<double[]> points, int mode)
    {
        Shape shape = new() { Mode = mode };
        foreach (double[] p in points) shape.Points.AddRange(new[] { (float)p[0], (float)p[1], (float)p[2] });
        return shape;
    }

    /// <summary>A small eight-faced marker around a point.</summary>
    private static Shape Marker(double[] at, double size)
    {
        Shape shape = new() { Corners = new List<int> { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 } };
        (double x, double y, double z)[] offsets = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        foreach ((double x, double y, double z) in offsets)
            shape.Points.AddRange(new[] { (float)(at[0] + x * size), (float)(at[1] + y * size), (float)(at[2] + z * size) });
        return shape;
    }

    /// <summary>The scan's own triangles under an area, lifted a hair off the surface so that they show over it.</summary>
    private static Shape? Patch(List<int> triangles, SurfaceGraph surface, double lift)
    {
        if (triangles.Count == 0) return null;
        Shape shape = new() { Corners = new List<int>(triangles.Count * 3), SeeThrough = true };
        Dictionary<int, int> placed = new();
        int Place(int point)
        {
            if (placed.TryGetValue(point, out int at)) return at;
            double[] p = surface.PositionOf(point), n = surface.NormalOf(point);
            shape.Points.AddRange(new[] { (float)(p[0] + n[0] * lift), (float)(p[1] + n[1] * lift), (float)(p[2] + n[2] * lift) });
            return placed[point] = placed.Count;
        }
        foreach (int triangle in triangles)
        {
            (int a, int b, int c) = surface.CornersOf(triangle);
            shape.Corners.Add(Place(a));
            shape.Corners.Add(Place(b));
            shape.Corners.Add(Place(c));
        }
        return shape;
    }
}
