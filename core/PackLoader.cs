// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Core;

public sealed class LoadResult
{
    public ContentPack? Pack { get; init; }
    public IReadOnlyList<PackIssue> Issues { get; init; } = Array.Empty<PackIssue>();
    public bool HasErrors
    {
        get
        {
            foreach (PackIssue issue in Issues)
            {
                if (issue.Severity == IssueSeverity.Error) return true;
            }
            return false;
        }
    }
}

/// <summary>Reads a content pack folder from disk and checks it.</summary>
public static class PackLoader
{
    public const int SupportedSchema = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed class BonesFile { public List<Bone> Bones { get; init; } = new(); }
    private sealed class GroupsFile { public List<BoneGroup> Groups { get; init; } = new(); }
    private sealed class SpecimensFile { public List<Specimen> Specimens { get; init; } = new(); }
    private sealed class LandmarksFile { public List<LandmarkSet> Sets { get; init; } = new(); public List<Landmark> Landmarks { get; init; } = new(); }
    private sealed class JointsFile { public List<Joint> Joints { get; init; } = new(); }

    public static LoadResult Load(string directory)
    {
        List<PackIssue> issues = new();

        if (!Directory.Exists(directory))
        {
            issues.Add(new PackIssue(IssueSeverity.Error, directory, "Pack folder not found."));
            return new LoadResult { Issues = issues };
        }

        PackInfo? info = Read<PackInfo>(directory, "pack.json", required: true, issues);
        BonesFile? bones = Read<BonesFile>(directory, "bones.json", required: true, issues);
        GroupsFile? groups = Read<GroupsFile>(directory, "groups.json", required: true, issues);
        SpecimensFile? specimens = Read<SpecimensFile>(directory, "specimens.json", required: false, issues);
        LandmarksFile? landmarks = Read<LandmarksFile>(directory, "landmarks.json", required: false, issues);
        JointsFile? joints = Read<JointsFile>(directory, "joints.json", required: false, issues);

        string language = string.IsNullOrEmpty(info?.Language) ? "en" : info!.Language;
        Dictionary<string, string>? strings =
            Read<Dictionary<string, string>>(directory, Path.Combine("strings", language + ".json"), required: true, issues);

        if (info == null || bones == null || groups == null)
            return new LoadResult { Issues = issues };

        ContentPack pack = new(
            directory,
            info,
            bones.Bones,
            groups.Groups,
            specimens?.Specimens ?? new List<Specimen>(),
            landmarks?.Landmarks ?? new List<Landmark>(),
            joints?.Joints ?? new List<Joint>(),
            strings ?? new Dictionary<string, string>(),
            landmarks?.Sets ?? new List<LandmarkSet>())
        {
            Skeleton = GenericSkeleton.Read(directory, issues),
            Facts = ReadFacts(directory, issues),
        };

        issues.AddRange(PackValidator.Validate(pack));
        issues.AddRange(GenericSkeleton.Check(pack));
        issues.AddRange(Study.StudySessionsFile.Check(pack));
        return new LoadResult { Pack = pack, Issues = issues };
    }

    /// <summary>The collection's facts (facts.json; none when it is missing). A file that cannot be read is an error, and no facts.</summary>
    private static List<Fact> ReadFacts(string directory, List<PackIssue> issues)
    {
        string path = Path.Combine(directory, FactsFile.FileName);
        if (!File.Exists(path)) return new List<Fact>();
        try
        {
            return FactsFile.Parse(File.ReadAllText(path), own: false);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            issues.Add(new PackIssue(IssueSeverity.Error, FactsFile.FileName, "Not valid: " + e.Message));
            return new List<Fact>();
        }
    }

    private static T? Read<T>(string directory, string relativePath, bool required, List<PackIssue> issues) where T : class
    {
        string path = Path.Combine(directory, relativePath);
        if (!File.Exists(path))
        {
            if (required) issues.Add(new PackIssue(IssueSeverity.Error, relativePath, "Required file is missing."));
            return null;
        }

        try
        {
            T? value = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            if (value == null) issues.Add(new PackIssue(IssueSeverity.Error, relativePath, "File is empty."));
            return value;
        }
        catch (JsonException e)
        {
            issues.Add(new PackIssue(IssueSeverity.Error, relativePath, "Not valid: " + e.Message));
            return null;
        }
    }
}
