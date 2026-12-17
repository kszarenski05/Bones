// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// The generic skeleton (D-263 to D-265): the collection's, made from
/// BodyParts3D 4.0 by tools/bp3d/skeleton.py, read with the pack and
/// checked against its bones, the catalogue and its model's own nodes.
/// </summary>
public static class GenericSkeletonTests
{
    public static void Run(ContentPack pack)
    {
        TheCollections(pack);
        Checks(pack);
    }

    private static void TheCollections(ContentPack pack)
    {
        GenericSkeleton? skeleton = pack.Skeleton;
        Check("skeleton: the collection has a generic skeleton, marked generic, with its credit, licence and changes",
            skeleton is { Kind: GenericSkeleton.Generic, Licence: "CC BY 4.0" } && skeleton.Credit.StartsWith("BodyParts3D, © The Database Center for Life Science", StringComparison.Ordinal)
            && skeleton.Changes.Count >= 4 && File.Exists(skeleton.ModelPath));
        if (skeleton == null) return;
        Check("skeleton: an entry for each of the pack's 238 bones and teeth: 228 in the model, 10 missing (the ear ossicles and the third molars), each missing one saying why",
            skeleton.Bones.Count == 238 && skeleton.Bones.Count(b => b.Status == GenericSkeleton.Present) == 228
            && skeleton.MissingBones.Select(b => b.Bone).OrderBy(b => b).SequenceEqual(new[] { "incus_l", "incus_r", "malleus_l", "malleus_r", "stapes_l", "stapes_r", "tooth_18", "tooth_28", "tooth_38", "tooth_48" })
            && skeleton.MissingBones.All(b => b.Why.Length > 0 && b.Node.Length == 0));
        Check("skeleton: the coccyx is in the model, cut from the source's sacrum; the sternum's three parts are one bone; one hyoid",
            skeleton.EntryOf("coccyx") is { Status: GenericSkeleton.Present, Node: "coccyx", Fma: "FMA20229" } coccyx && coccyx.Note.Contains("sacrococcygeal joint")
            && skeleton.EntryOf("sternum")?.Source.Count == 3 && skeleton.EntryOf("hyoid")?.Source.Count == 1);
        List<string>? nodes = GenericSkeleton.NodesIn(skeleton.ModelPath, out string problem);
        Check($"skeleton: its model is read for its nodes, one for each bone in it, named by the bone ({nodes?.Count ?? 0} nodes{(problem.Length > 0 ? ", " + problem : "")})",
            nodes != null && skeleton.Bones.Where(b => b.Status == GenericSkeleton.Present).All(b => nodes.Contains(b.Node)) && nodes.Count(n => n.Length > 0) == 228);
        Check("skeleton: the catalogue's landmarks at the sacrococcygeal joint are placed on it: the bases, apices and horns of the sacrum and the coccyx",
            skeleton.FeaturesOf("coccyx").Select(f => f.Landmark).Distinct().OrderBy(l => l).SequenceEqual(new[] { "coccyx.apex", "coccyx.base", "coccyx.coccygeal_horn" })
            && skeleton.FeaturesOf("sacrum").Select(f => f.Landmark).Distinct().OrderBy(l => l).SequenceEqual(new[] { "sacrum.apex", "sacrum.base", "sacrum.sacral_horn" })
            && skeleton.Features.Where(f => f.Landmark.EndsWith("horn", StringComparison.Ordinal)).Select(f => f.Side).OrderBy(s => s).SequenceEqual(new[] { "left", "left", "right", "right" })
            && skeleton.Features.All(f => f.At.Length == 3));
        Check("skeleton: each missing bone has a place for its ring on the map (D-267): the ossicles in each middle ear, inside its temporal bone's box, the malleus outermost; a third molar behind its second molar",
            skeleton.MissingBones.All(b => b.At.Length == 3) && skeleton.Bones.Where(b => b.Status == GenericSkeleton.Present).All(b => b.At.Length == 0)
            && skeleton.EntryOf("malleus_l")!.At[0] > skeleton.EntryOf("stapes_l")!.At[0] && skeleton.EntryOf("malleus_r")!.At[0] < skeleton.EntryOf("stapes_r")!.At[0]
            && skeleton.EntryOf("malleus_l")!.At[0] > 0.03 && skeleton.EntryOf("malleus_l")!.At[0] < 0.07 && Math.Abs(skeleton.EntryOf("malleus_l")!.At[1] - 1.50) < 0.02
            && skeleton.EntryOf("tooth_28")!.At[0] > 0 && skeleton.EntryOf("tooth_18")!.At[0] < 0 && skeleton.EntryOf("tooth_28")!.At[2] < 0.135 && skeleton.EntryOf("tooth_38")!.At[1] < skeleton.EntryOf("tooth_28")!.At[1]
            && skeleton.MissingAt.Contains("Not bone", StringComparison.Ordinal));
        Check("skeleton: the pack's checks find nothing wrong with it", GenericSkeleton.Check(pack).Count == 0);
        Check("skeleton: it is not a scan: none of the pack's scans is kept in its folder",
            pack.Specimens.All(s => !s.Meshes.Display.Replace('\\', '/').StartsWith(GenericSkeleton.Folder + "/", StringComparison.Ordinal)));
    }

    /// <summary>A glTF binary holding nothing but these nodes.</summary>
    private static void WriteGlb(string path, params string[] nodes)
    {
        string json = "{\"asset\":{\"version\":\"2.0\"},\"nodes\":[" + string.Join(",", nodes.Select(n => "{\"name\":\"" + n + "\"}")) + "]}";
        while (json.Length % 4 != 0) json += " ";
        byte[] body = Encoding.UTF8.GetBytes(json);
        using BinaryWriter writer = new(File.Create(path));
        writer.Write(0x46546C67u);
        writer.Write(2u);
        writer.Write((uint)(12 + 8 + body.Length));
        writer.Write((uint)body.Length);
        writer.Write(0x4E4F534Au);
        writer.Write(body);
    }

    private static void Checks(ContentPack pack)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-skeleton-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            WriteGlb(Path.Combine(folder, "model.glb"), "frontal", "occipital", "spare_node");
            List<SkeletonBone> bones = pack.Bones.Select(b => new SkeletonBone { Bone = b.Id, Status = GenericSkeleton.Present, Node = b.Id }).ToList();
            bones.First(b => b.Bone == "malleus_l").Status = GenericSkeleton.Missing;
            bones.First(b => b.Bone == "incus_l").Status = GenericSkeleton.Missing;
            bones.First(b => b.Bone == "incus_l").Node = "";
            bones.RemoveAll(b => b.Bone == "hyoid");
            bones.First(b => b.Bone == "stapes_l").Status = GenericSkeleton.Missing;
            bones.First(b => b.Bone == "stapes_l").Node = "";
            bones.First(b => b.Bone == "stapes_l").Why = "None in the source.";
            bones.First(b => b.Bone == "nasal_l").At = new double[] { 0, 1, 0 };
            bones.Add(new SkeletonBone { Bone = "frontal", Status = GenericSkeleton.Present, Node = "frontal" });
            bones.Add(new SkeletonBone { Bone = "tail", Status = GenericSkeleton.Present, Node = "tail" });
            GenericSkeleton broken = new()
            {
                Kind = "scan", File = "model.glb", Directory = folder, Licence = "CC BY 4.0", Credit = "", Bones = bones,
                Features = new List<SkeletonFeature>
                {
                    new() { Landmark = "coccyx.apex", Bone = "sacrum", At = new double[] { 0, 0, 0 } },
                    new() { Landmark = "no.such_landmark", Bone = "coccyx", At = new double[] { 0, 0 } },
                },
            };
            ContentPack withIt = new(pack.Directory, pack.Info, pack.Bones, pack.Groups, pack.Specimens, pack.Landmarks, pack.Joints, pack.Strings, pack.LandmarkSets) { Skeleton = broken };
            List<PackIssue> issues = GenericSkeleton.Check(withIt);
            bool Has(string words, IssueSeverity severity = IssueSeverity.Error) => issues.Any(i => i.Severity == severity && i.Message.Contains(words, StringComparison.Ordinal));
            Check("skeleton checks: not marked generic, no credit, no changes are errors", Has("kind must be \"generic\"") && Has("credit is missing") && Has("changes are missing"));
            Check("skeleton checks: a bone listed twice, a bone the pack lacks, a pack bone with no entry are errors",
                Has("bone 'frontal' is listed 2 times") && Has("bone 'tail' is not one of the pack's bones") && Has("have no entry: hyoid"));
            Check("skeleton checks: a missing bone with a node, or with no word of why, is an error", Has("bone 'malleus_l' is missing but names a node") && Has("bone 'incus_l' is missing with no word of why"));
            Check("skeleton checks: a missing bone with no place for its ring, and a bone in the model with one, are errors",
                Has("bone 'stapes_l' is missing with no place for its ring") && Has("bone 'nasal_l' is in the model but has a ring's place"));
            Check("skeleton checks: a node the model lacks is an error; a node no bone names is a warning",
                Has("bone 'parietal_l' names node 'parietal_l', which the model does not have") && Has("no bone names: spare_node", IssueSeverity.Warning));
            Check("skeleton checks: a landmark of another bone, one not in the catalogue, one with no place are errors",
                Has("landmark 'coccyx.apex' is not one of the sacrum's") && Has("landmark 'no.such_landmark' is not in the catalogue") && Has("landmark 'no.such_landmark' has no place"));
            File.WriteAllText(Path.Combine(folder, "model.glb"), "not a model");
            Check("skeleton checks: a model that is not a glTF binary is an error", GenericSkeleton.Check(withIt).Any(i => i.Message.Contains("cannot be read: it is not a glTF binary")));
            Check("skeleton checks: a pack with no generic skeleton has nothing to check", GenericSkeleton.Check(new ContentPack(pack.Directory, pack.Info, pack.Bones, pack.Groups, pack.Specimens, pack.Landmarks, pack.Joints, pack.Strings, pack.LandmarkSets)).Count == 0);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
