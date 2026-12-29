// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Core;

/// <summary>
/// The pack's generic skeleton (D-144, D-210; D-263 to D-265): a whole
/// skeleton made from a reference model, not from bone, standing assembled,
/// one node per bone. It is a map of the skeleton and the board of its
/// puzzles: never listed, studied or measured as a scan (the one exception
/// to real bone only, and only as that). Its file says, for every bone and
/// tooth of the pack, whether it is in the model or missing (and why), what
/// in the source it was made from, where the catalogue's landmarks are on it,
/// and its credit and the changes made to the source.
/// </summary>
public sealed class GenericSkeleton
{
    public const string Folder = "skeleton", FileName = "skeleton.json", Generic = "generic";
    public const int CurrentSchema = 1;
    public const string Present = "present", Missing = "missing";
    /// <summary>The file as the pack's checks name it.</summary>
    public static readonly string Where = Folder + "/" + FileName;

    public int Schema { get; set; } = CurrentSchema;
    /// <summary>Always "generic": what it is, so that nothing takes it for a scan.</summary>
    public string Kind { get; set; } = "";
    public string About { get; set; } = "";
    /// <summary>The model, a glTF binary in the same folder.</summary>
    public string File { get; set; } = "";
    public string Units { get; set; } = "";
    public string Axes { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourcePage { get; set; } = "";
    public string Licence { get; set; } = "";
    public string LicencePage { get; set; } = "";
    /// <summary>The credit the source's licence asks for, word for word.</summary>
    public string Credit { get; set; } = "";
    /// <summary>The changes made to the source, as its licence asks that they be indicated.</summary>
    public List<string> Changes { get; set; } = new();
    public List<SkeletonBone> Bones { get; set; } = new();
    public List<SkeletonFeature> Features { get; set; } = new();
    /// <summary>How the places of the missing bones (<see cref="SkeletonBone.At"/>) were found: for the rings round them on the map.</summary>
    public string MissingAt { get; set; } = "";

    /// <summary>The folder it was read from.</summary>
    [JsonIgnore] public string Directory { get; set; } = "";
    /// <summary>Where its model is on this computer.</summary>
    [JsonIgnore] public string ModelPath => Path.Combine(Directory, File);

    /// <summary>A bone's entry, by the pack's bone id.</summary>
    public SkeletonBone? EntryOf(string boneId) => Bones.FirstOrDefault(b => b.Bone == boneId);
    /// <summary>The bones the model has no mesh of.</summary>
    public IEnumerable<SkeletonBone> MissingBones => Bones.Where(b => b.Status == Missing);
    /// <summary>The catalogue's landmarks placed on one bone of it.</summary>
    public IEnumerable<SkeletonFeature> FeaturesOf(string boneId) => Features.Where(f => f.Bone == boneId);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>The pack's generic skeleton, or null when the pack has none. A file that cannot be read is said in <paramref name="issues"/>.</summary>
    public static GenericSkeleton? Read(string packDirectory, List<PackIssue> issues)
    {
        string folder = Path.Combine(packDirectory, Folder);
        string path = Path.Combine(folder, FileName);
        if (!System.IO.File.Exists(path)) return null;
        try
        {
            GenericSkeleton? skeleton = JsonSerializer.Deserialize<GenericSkeleton>(System.IO.File.ReadAllText(path), Json);
            if (skeleton == null)
            {
                issues.Add(new PackIssue(IssueSeverity.Error, Where, "File is empty."));
                return null;
            }
            skeleton.Directory = folder;
            skeleton.Changes ??= new List<string>();
            skeleton.Bones = (skeleton.Bones ?? new List<SkeletonBone>()).Where(b => b != null).ToList();
            skeleton.Features = (skeleton.Features ?? new List<SkeletonFeature>()).Where(f => f != null).ToList();
            return skeleton;
        }
        catch (JsonException e)
        {
            issues.Add(new PackIssue(IssueSeverity.Error, Where, "Not valid: " + e.Message));
            return null;
        }
    }

    /// <summary>
    /// The names of the nodes of a glTF binary (.glb), read from its JSON
    /// part alone; null, with the problem, when it cannot be read.
    /// </summary>
    public static List<string>? NodesIn(string glbPath, out string problem)
    {
        problem = "";
        try
        {
            using FileStream file = System.IO.File.OpenRead(glbPath);
            using BinaryReader reader = new(file);
            if (file.Length < 20 || reader.ReadUInt32() != 0x46546C67)
            {
                problem = "it is not a glTF binary (.glb)";
                return null;
            }
            reader.ReadUInt32();
            reader.ReadUInt32();
            int length = (int)reader.ReadUInt32();
            if (reader.ReadUInt32() != 0x4E4F534A || length <= 0 || length > file.Length - 20)
            {
                problem = "its first part is not its JSON";
                return null;
            }
            using JsonDocument document = JsonDocument.Parse(Encoding.UTF8.GetString(reader.ReadBytes(length)));
            if (!document.RootElement.TryGetProperty("nodes", out JsonElement nodes) || nodes.ValueKind != JsonValueKind.Array) return new List<string>();
            return nodes.EnumerateArray().Select(n => n.TryGetProperty("name", out JsonElement name) ? name.GetString() ?? "" : "").ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or EndOfStreamException or ArgumentException)
        {
            problem = e.Message;
            return null;
        }
    }

    /// <summary>
    /// What is wrong with the pack's generic skeleton, for the pack's checks:
    /// not marked generic, no credit or licence, no model; a bone or tooth of
    /// the pack with no entry, or listed twice, or an entry for a bone the pack
    /// does not have; a bone in the model whose node the model lacks, or a
    /// missing one with a node or with no word of why; a landmark placed that
    /// the catalogue does not have on that bone (errors); a node of the model
    /// that no entry names (a warning).
    /// </summary>
    public static List<PackIssue> Check(ContentPack pack)
    {
        List<PackIssue> issues = new();
        if (pack.Skeleton is not { } skeleton) return issues;
        void Error(string message) => issues.Add(new PackIssue(IssueSeverity.Error, Where, message));
        void Warn(string message) => issues.Add(new PackIssue(IssueSeverity.Warning, Where, message));

        if (skeleton.Schema != CurrentSchema) Error($"schema is {skeleton.Schema}; this app reads schema {CurrentSchema}.");
        if (skeleton.Kind != Generic) Error($"kind must be \"{Generic}\": the generic skeleton is never a scan.");
        if (skeleton.Credit.Trim().Length == 0) Error("credit is missing: the source's licence asks for it.");
        if (skeleton.Licence.Trim().Length == 0) Error("licence is missing.");
        if (skeleton.Changes.Count == 0) Error("changes are missing: the source's licence asks that changes be indicated.");

        HashSet<string> boneIds = pack.Bones.Select(b => b.Id).ToHashSet();
        foreach (IGrouping<string, SkeletonBone> twice in skeleton.Bones.GroupBy(b => b.Bone).Where(g => g.Count() > 1))
            Error($"bone '{twice.Key}' is listed {twice.Count()} times.");
        foreach (SkeletonBone entry in skeleton.Bones.Where(b => !boneIds.Contains(b.Bone)))
            Error($"bone '{entry.Bone}' is not one of the pack's bones.");
        List<string> unlisted = pack.Bones.Select(b => b.Id).Where(id => skeleton.EntryOf(id) == null).ToList();
        if (unlisted.Count > 0) Error($"{unlisted.Count} of the pack's bones and teeth have no entry: {string.Join(", ", unlisted.Take(6))}{(unlisted.Count > 6 ? ", …" : "")}.");
        foreach (SkeletonBone entry in skeleton.Bones)
        {
            if (entry.Status == Present && entry.Node.Trim().Length == 0) Error($"bone '{entry.Bone}' is in the model but names no node.");
            else if (entry.Status == Missing && entry.Node.Length > 0) Error($"bone '{entry.Bone}' is missing but names a node.");
            else if (entry.Status == Missing && entry.Why.Trim().Length == 0) Error($"bone '{entry.Bone}' is missing with no word of why.");
            else if (entry.Status == Missing && entry.At is not { Length: 3 }) Error($"bone '{entry.Bone}' is missing with no place for its ring on the map (three numbers).");
            else if (entry.Status == Present && entry.At.Length > 0) Error($"bone '{entry.Bone}' is in the model but has a ring's place: only a missing bone has one.");
            else if (entry.Status is not (Present or Missing)) Error($"bone '{entry.Bone}' has status '{entry.Status}': \"{Present}\" or \"{Missing}\".");
        }

        if (skeleton.File.Trim().Length == 0 || !System.IO.File.Exists(skeleton.ModelPath)) Error($"its model '{skeleton.File}' is not there.");
        else if (NodesIn(skeleton.ModelPath, out string problem) is not { } nodes) Error($"its model '{skeleton.File}' cannot be read: {problem}.");
        else
        {
            HashSet<string> named = nodes.ToHashSet(StringComparer.Ordinal);
            foreach (SkeletonBone entry in skeleton.Bones.Where(b => b.Status == Present && b.Node.Length > 0 && !named.Contains(b.Node)))
                Error($"bone '{entry.Bone}' names node '{entry.Node}', which the model does not have.");
            HashSet<string> used = skeleton.Bones.Select(b => b.Node).ToHashSet(StringComparer.Ordinal);
            List<string> spare = nodes.Where(n => n.Length > 0 && !used.Contains(n)).ToList();
            if (spare.Count > 0) Warn($"the model has {spare.Count} nodes no bone names: {string.Join(", ", spare.Take(6))}.");
        }

        foreach (SkeletonFeature feature in skeleton.Features)
        {
            Landmark? landmark = pack.LandmarkById(feature.Landmark);
            if (landmark == null) Error($"landmark '{feature.Landmark}' is not in the catalogue.");
            else if (pack.BoneById(feature.Bone) is not { } bone || !pack.LandmarksOf(bone).Any(l => l.Id == feature.Landmark)) Error($"landmark '{feature.Landmark}' is not one of the {feature.Bone}'s.");
            if (skeleton.EntryOf(feature.Bone) is not { Status: Present }) Error($"landmark '{feature.Landmark}' is placed on '{feature.Bone}', which is not in the model.");
            if (feature.At is not { Length: 3 }) Error($"landmark '{feature.Landmark}' has no place (three numbers).");
        }
        return issues;
    }
}

/// <summary>One bone or tooth of the pack in the generic skeleton: in its model (its node), or missing and why.</summary>
public sealed class SkeletonBone
{
    public string Bone { get; set; } = "";
    public string Status { get; set; } = "";
    /// <summary>Its node in the model; empty when it is missing.</summary>
    public string Node { get; set; } = "";
    /// <summary>The source's files it was made from.</summary>
    public List<string> Source { get; set; } = new();
    /// <summary>Its Foundational Model of Anatomy id, where known.</summary>
    public string Fma { get; set; } = "";
    /// <summary>What was done to it beyond the changes made to every bone (a cut, the parts drawn as one).</summary>
    public string Note { get; set; } = "";
    /// <summary>For a missing bone: why the model has none.</summary>
    public string Why { get; set; } = "";
    /// <summary>For a missing bone: where it would sit, in the model's coordinates (metres), for the ring drawn round it on the map. Not bone.</summary>
    public double[] At { get; set; } = Array.Empty<double>();
}

/// <summary>One of the catalogue's landmarks placed on a bone of the generic skeleton: a point in the model's coordinates (metres).</summary>
public sealed class SkeletonFeature
{
    public string Landmark { get; set; } = "";
    public string Bone { get; set; } = "";
    /// <summary>"left" or "right" for one of a pair on a midline bone (the sacral horns); empty otherwise.</summary>
    public string Side { get; set; } = "";
    public double[] At { get; set; } = Array.Empty<double>();
}
