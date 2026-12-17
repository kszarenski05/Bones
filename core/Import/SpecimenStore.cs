// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Bones.Core.Import;

/// <summary>Reads the pack's list of scans (specimens.json) and adds records to it.</summary>
public static class SpecimenStore
{
    public const string FileName = "specimens.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed class SpecimensFile
    {
        public List<Specimen> Specimens { get; set; } = new();
    }

    public static List<Specimen> Read(string packDirectory)
    {
        string path = Path.Combine(packDirectory, FileName);
        if (!File.Exists(path)) return new List<Specimen>();
        return JsonSerializer.Deserialize<SpecimensFile>(File.ReadAllText(path), Options)?.Specimens ?? new List<Specimen>();
    }

    /// <summary>
    /// Add one scan's record. The records already in the file are carried
    /// over as they are, including anything this version does not know about.
    /// </summary>
    public static void Append(string packDirectory, Specimen specimen)
    {
        string path = Path.Combine(packDirectory, FileName);
        JsonNodeOptions nodeOptions = new() { PropertyNameCaseInsensitive = false };
        JsonDocumentOptions documentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        JsonObject root = File.Exists(path)
            ? JsonNode.Parse(File.ReadAllText(path), nodeOptions, documentOptions) as JsonObject
                ?? throw new InvalidDataException(FileName + " is not in the expected form.")
            : new JsonObject();
        if (root["specimens"] is not JsonArray list)
        {
            if (root["specimens"] != null) throw new InvalidDataException(FileName + " is not in the expected form.");
            root["specimens"] = list = new JsonArray();
        }

        JsonObject record = JsonSerializer.SerializeToNode(specimen, Options)!.AsObject();
        // Leave out mesh entries that are not there yet, the way the hand-written records do.
        if (record["meshes"] is JsonObject meshes)
        {
            if (meshes["inspect"]?.GetValue<string>() == "") meshes.Remove("inspect");
            if (meshes["lods"] is JsonArray { Count: 0 }) meshes.Remove("lods");
        }
        // Only a generic model says so; a real scan's record stays as the hand-written ones are.
        if (record["generic"]?.GetValue<bool>() == false) record.Remove("generic");
        list.Add(record);

        string json = root.ToJsonString(Options).Replace("\r\n", "\n") + "\n";
        // Write beside the real file first, then swap, so a failure cannot leave half a file.
        string temporary = path + ".writing";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// File a scan under a different bone (used when its side of the body is
    /// corrected). Every other part of every record is left as it is.
    /// Returns false if there is no record with that id.
    /// </summary>
    public static bool SetBone(string packDirectory, string specimenId, string boneId)
    {
        string path = Path.Combine(packDirectory, FileName);
        if (!File.Exists(path)) return false;
        JsonDocumentOptions documentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        if (JsonNode.Parse(File.ReadAllText(path), null, documentOptions) is not JsonObject root || root["specimens"] is not JsonArray list) return false;
        JsonObject? record = list.OfType<JsonObject>().FirstOrDefault(r => r["id"]?.GetValue<string>() == specimenId);
        if (record == null) return false;
        record["bone"] = boneId;

        string json = root.ToJsonString(Options).Replace("\r\n", "\n") + "\n";
        string temporary = path + ".writing";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
        return true;
    }

    /// <summary>
    /// Give one record a new id and a new source line (one of the person's
    /// own scans renamed). Paths to its files that lie in its own folder
    /// (specimens/old-id/...) are moved to the new id's folder; every other
    /// part of every record is left as it is. Returns false, changing
    /// nothing, if there is no record with the old id, or one already has
    /// the new id.
    /// </summary>
    public static bool Rename(string directory, string oldId, string newId, string newSource)
    {
        string path = Path.Combine(directory, FileName);
        if (oldId.Length == 0 || newId.Length == 0 || !File.Exists(path)) return false;
        JsonDocumentOptions documentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        if (JsonNode.Parse(File.ReadAllText(path), null, documentOptions) is not JsonObject root || root["specimens"] is not JsonArray list) return false;
        List<JsonObject> records = list.OfType<JsonObject>().ToList();
        JsonObject? record = records.FirstOrDefault(r => r["id"]?.GetValue<string>() == oldId);
        if (record == null || (oldId != newId && records.Any(r => r["id"]?.GetValue<string>() == newId))) return false;
        record["id"] = newId;
        if (record["provenance"] is JsonObject provenance) provenance["source"] = newSource;
        else record["provenance"] = new JsonObject { ["source"] = newSource };
        string oldFolder = $"specimens/{oldId}/", newFolder = $"specimens/{newId}/";
        string Moved(string text) => text.Replace('\\', '/').StartsWith(oldFolder) ? newFolder + text.Replace('\\', '/')[oldFolder.Length..] : text;
        if (oldId != newId && record["meshes"] is JsonObject meshes)
        {
            foreach (string key in new[] { "inspect", "display" })
                if (meshes[key] is JsonValue value && value.TryGetValue(out string? text)) meshes[key] = Moved(text);
            if (meshes["lods"] is JsonArray lods)
                for (int i = 0; i < lods.Count; i++)
                    if (lods[i] is JsonValue value && value.TryGetValue(out string? text)) lods[i] = Moved(text);
        }

        string json = root.ToJsonString(Options).Replace("\r\n", "\n") + "\n";
        string temporary = path + ".writing";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
        return true;
    }

    /// <summary>
    /// Take a scan out of the pack: its record goes from the list, and its
    /// own folder (display file, settings and features) is deleted. Every
    /// other record is left as it is, and nothing under downloads/ is
    /// touched, so the scan can be imported again from its original file.
    /// Returns false if there is no record with that id.
    /// </summary>
    public static bool Remove(string packDirectory, string specimenId)
    {
        string path = Path.Combine(packDirectory, FileName);
        if (specimenId.Length == 0 || !File.Exists(path)) return false;
        JsonDocumentOptions documentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        if (JsonNode.Parse(File.ReadAllText(path), null, documentOptions) is not JsonObject root || root["specimens"] is not JsonArray list) return false;
        JsonObject? record = list.OfType<JsonObject>().FirstOrDefault(r => r["id"]?.GetValue<string>() == specimenId);
        if (record == null) return false;
        list.Remove(record);

        string json = root.ToJsonString(Options).Replace("\r\n", "\n") + "\n";
        string temporary = path + ".writing";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);

        // Only the scan's own folder goes, and only if it is where scans are kept: specimens/<id>.
        string scans = Path.GetFullPath(Path.Combine(packDirectory, "specimens"));
        string folder = Path.GetFullPath(Path.Combine(scans, specimenId));
        if (Path.GetDirectoryName(folder) == scans && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        return true;
    }
}
