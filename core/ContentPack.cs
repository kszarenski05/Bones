// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// A loaded content pack and the questions the rest of the app asks of it.
/// Game modes and screens use these queries; they never name a bone themselves.
/// </summary>
public sealed class ContentPack
{
    public string Directory { get; }
    public PackInfo Info { get; }
    public IReadOnlyList<Bone> Bones { get; }
    public IReadOnlyList<BoneGroup> Groups { get; }
    public IReadOnlyList<Specimen> Specimens { get; }
    public IReadOnlyList<Landmark> Landmarks { get; }
    /// <summary>The sets of bones that share landmarks (landmarks.json's "sets"): every vertebra from C2 to L5, every rib, every tooth.</summary>
    public IReadOnlyList<LandmarkSet> LandmarkSets { get; }
    public IReadOnlyList<Joint> Joints { get; }
    public IReadOnlyDictionary<string, string> Strings { get; }
    /// <summary>The pack's generic skeleton (skeleton/skeleton.json): a map and a board, never a scan. Null when the pack has none.</summary>
    public GenericSkeleton? Skeleton { get; init; }
    /// <summary>
    /// The collection's facts about the bones and their landmarks
    /// (facts.json, Stage 10): written by the team in author mode, each with
    /// its source. Empty until the team writes some. Set again when author
    /// mode writes the file.
    /// </summary>
    public IReadOnlyList<Fact> Facts { get; set; } = Array.Empty<Fact>();

    private readonly Dictionary<string, Bone> _bonesById = new();
    private readonly Dictionary<string, BoneGroup> _groupsById = new();
    private readonly Dictionary<string, List<Specimen>> _specimensByBone = new();

    public ContentPack(
        string directory,
        PackInfo info,
        IReadOnlyList<Bone> bones,
        IReadOnlyList<BoneGroup> groups,
        IReadOnlyList<Specimen> specimens,
        IReadOnlyList<Landmark> landmarks,
        IReadOnlyList<Joint> joints,
        IReadOnlyDictionary<string, string> strings,
        IReadOnlyList<LandmarkSet>? landmarkSets = null)
    {
        Directory = directory;
        Info = info;
        Bones = bones;
        Groups = groups;
        Specimens = specimens;
        Landmarks = landmarks;
        LandmarkSets = landmarkSets ?? Array.Empty<LandmarkSet>();
        Joints = joints;
        Strings = strings;

        // First entry wins when ids repeat; the validator reports the repeats.
        foreach (Bone bone in bones) _bonesById.TryAdd(bone.Id, bone);
        foreach (BoneGroup group in groups) _groupsById.TryAdd(group.Id, group);
        foreach (Specimen specimen in specimens)
        {
            if (!_specimensByBone.TryGetValue(specimen.Bone, out List<Specimen>? list))
                _specimensByBone[specimen.Bone] = list = new List<Specimen>();
            list.Add(specimen);
        }
        // A bone's real scans come before its generic model, each in the order the pack keeps them.
        foreach (List<Specimen> list in _specimensByBone.Values)
        {
            if (!list.Any(s => s.Generic)) continue;
            List<Specimen> ordered = list.Where(s => !s.Generic).Concat(list.Where(s => s.Generic)).ToList();
            list.Clear();
            list.AddRange(ordered);
        }
    }

    /// <summary>The id a scan is filed under when nobody has said yet which bone it is.</summary>
    public const string UnknownBoneId = "unknown";
    /// <summary>Stands in for the bone of a scan that has not been matched to one. It is not one of the pack's bones.</summary>
    public static readonly Bone UnknownBone = new() { Id = UnknownBoneId, Kind = BoneKind.Bone, Side = Side.Midline };

    /// <summary>Where the person's own scans are kept on this computer; empty if they have none.</summary>
    public string OwnDirectory { get; private init; } = "";
    private HashSet<string> _own = new();

    /// <summary>True for one of the person's own scans: read from their own folders, kept apart from the pack.</summary>
    public bool IsOwn(Specimen specimen) => _own.Contains(specimen.Id);

    /// <summary>The folder a scan's files are kept under: the pack's, or the person's own store.</summary>
    public string DirectoryOf(Specimen specimen) => IsOwn(specimen) ? OwnDirectory : Directory;

    /// <summary>The scans that are the person's own.</summary>
    public IEnumerable<Specimen> OwnScans => Specimens.Where(IsOwn);

    /// <summary>
    /// The same pack with a person's own scans listed beside its own. A
    /// scan of theirs whose id is already taken by the pack is left out.
    /// </summary>
    public ContentPack WithOwnScans(string ownDirectory, IEnumerable<Specimen> ownScans)
    {
        HashSet<string> taken = new(Specimens.Where(s => !IsOwn(s)).Select(s => s.Id));
        List<Specimen> theirs = ownScans.Where(s => s.Id.Length > 0 && taken.Add(s.Id)).ToList();
        List<Specimen> all = Specimens.Where(s => !IsOwn(s)).Concat(theirs).ToList();
        return new ContentPack(Directory, Info, Bones, Groups, all, Landmarks, Joints, Strings, LandmarkSets)
        {
            OwnDirectory = ownDirectory,
            _own = new HashSet<string>(theirs.Select(s => s.Id)),
            PersonalNames = PersonalNames,
            Skeleton = Skeleton,
            Facts = Facts,
        };
    }

    /// <summary>
    /// The same pack without its generic models (D-300). For the app's
    /// self-test, whose older checks were written for a collection of real
    /// scans only; the generic models have checks of their own.
    /// </summary>
    public ContentPack WithoutGeneric() =>
        new(Directory, Info, Bones, Groups, Specimens.Where(s => !s.Generic).ToList(), Landmarks, Joints, Strings, LandmarkSets)
        {
            OwnDirectory = OwnDirectory,
            _own = _own,
            PersonalNames = PersonalNames,
            Skeleton = Skeleton,
            Facts = Facts,
        };

    public Bone? BoneById(string id) => id == UnknownBoneId ? UnknownBone : _bonesById.GetValueOrDefault(id);

    /// <summary>The bone without its side: "humerus" for the left or the right humerus. A tooth keeps its own id (its side is part of its name); a midline bone has no side to take off.</summary>
    public static string StemOf(Bone bone) =>
        bone.Kind == BoneKind.Tooth || bone.Side == Side.Midline ? bone.Id
        : bone.Id.EndsWith("_l", StringComparison.Ordinal) || bone.Id.EndsWith("_r", StringComparison.Ordinal) ? bone.Id[..^2] : bone.Id;

    /// <summary>The everyday names a bone goes by (collar bone, shoulder blade), from the pack's bones.json.</summary>
    public IReadOnlyList<string> EverydayNames(Bone bone) => bone.Everyday;

    /// <summary>
    /// The names catalogue's landmarks of a bone (either side), in their
    /// order round the bone: its own, and those of every set it is in that
    /// it does not stand apart from (a landmark's <see cref="Landmark.Except"/>).
    /// </summary>
    public List<Landmark> LandmarksOf(Bone bone) => LandmarksOfStem(StemOf(bone));

    /// <summary>The landmarks of a bone by its id without its side ("humerus", "t5", "tooth_13"), as <see cref="LandmarksOf"/>.</summary>
    public List<Landmark> LandmarksOfStem(string stem)
    {
        HashSet<string> holders = new(StringComparer.Ordinal) { stem };
        foreach (LandmarkSet set in LandmarkSets)
            if (set.Bones.Contains(stem)) holders.Add(set.Id);
        return Landmarks.Where(l => holders.Contains(l.Bone) && (l.Bone == stem || !l.Except.Contains(stem)))
            .OrderBy(l => l.Order).ThenBy(l => l.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>The sets of bones that share landmarks which a bone (without its side) is in.</summary>
    public IEnumerable<LandmarkSet> SetsOf(string stem) => LandmarkSets.Where(s => s.Bones.Contains(stem));

    public LandmarkSet? LandmarkSetById(string id) => LandmarkSets.FirstOrDefault(s => s.Id == id);

    /// <summary>The collection's facts that hold for a bone (either side; its sets' too): about the bone and about its landmarks, in the file's order.</summary>
    public List<Fact> FactsOf(Bone bone) => FactLookup.Of(this, Facts, StemOf(bone));

    /// <summary>The collection's facts about a landmark; on one bone when given (a landmark of a set may have facts for each of its bones).</summary>
    public List<Fact> FactsOf(Landmark landmark, Bone? bone = null) => FactLookup.Of(this, Facts, landmark, bone == null ? "" : StemOf(bone));

    /// <summary>The collection's facts about a whole bone, no landmark named: what the Facts part shows with no mark chosen.</summary>
    public List<Fact> FactsAboutTheBone(Bone bone) => FactLookup.AboutTheBone(this, Facts, StemOf(bone));

    public Landmark? LandmarkById(string id) => Landmarks.FirstOrDefault(l => l.Id == id);

    public BoneGroup? GroupById(string id) => _groupsById.GetValueOrDefault(id);

    /// <summary>Top-level groups, in display order.</summary>
    public IEnumerable<BoneGroup> RootGroups() =>
        Groups.Where(g => string.IsNullOrEmpty(g.Parent)).OrderBy(g => g.Order);

    public IEnumerable<BoneGroup> ChildGroups(string parentId) =>
        Groups.Where(g => g.Parent == parentId).OrderBy(g => g.Order);

    /// <summary>Bones listed directly in a group, not in its sub-groups.</summary>
    public IEnumerable<Bone> BonesDirectlyIn(string groupId) =>
        Bones.Where(b => b.Groups.Contains(groupId));

    /// <summary>Every bone in a group and all the groups beneath it, optionally one side only.</summary>
    public IReadOnlyList<Bone> BonesInGroup(string groupId, Side? side = null)
    {
        HashSet<string> wanted = new() { groupId };
        Queue<string> pending = new();
        pending.Enqueue(groupId);
        while (pending.Count > 0)
        {
            foreach (BoneGroup child in ChildGroups(pending.Dequeue()))
            {
                if (wanted.Add(child.Id)) pending.Enqueue(child.Id);
            }
        }

        return Bones
            .Where(b => b.Groups.Any(wanted.Contains))
            .Where(b => side == null || b.Side == side)
            .ToList();
    }

    /// <summary>
    /// The smallest group of the skeleton that holds every one of some
    /// bones: where a scan belongs when it is known to be one of them but
    /// not which (the cervical vertebrae, for "a cervical vertebra"; the
    /// group holding both femurs, for a femur of unknown side). Empty when
    /// no group holds them all, or none of the bones is known.
    /// </summary>
    public string NearestGroup(IEnumerable<string> boneIds)
    {
        HashSet<string> wanted = new(boneIds.Where(_bonesById.ContainsKey));
        if (wanted.Count == 0) return "";
        string best = "";
        int size = int.MaxValue;
        foreach (BoneGroup group in Groups)
        {
            IReadOnlyList<Bone> inside = BonesInGroup(group.Id);
            if (inside.Count >= size) continue;
            HashSet<string> ids = new(inside.Select(b => b.Id));
            if (!wanted.All(ids.Contains)) continue;
            best = group.Id;
            size = inside.Count;
        }
        return best;
    }

    public IReadOnlyList<Specimen> SpecimensOf(string boneId) =>
        _specimensByBone.TryGetValue(boneId, out List<Specimen>? list) ? list : Array.Empty<Specimen>();

    /// <summary>The adult, typical scan of a bone, if the pack has one yet: a real scan before a generic model.</summary>
    public Specimen? ReferenceSpecimen(string boneId) =>
        SpecimensOf(boneId).FirstOrDefault(s => s.Kind == SpecimenKind.Reference);

    /// <summary>Whether the pack has a real scan of a bone (not only a generic model).</summary>
    public bool HasRealScan(string boneId) => SpecimensOf(boneId).Any(s => !s.Generic);

    public int BonesWithReferenceScan() => Bones.Count(b => SpecimensOf(b.Id).Any(s => s.Kind == SpecimenKind.Reference && !s.Generic));

    /// <summary>How many bones the pack itself has something to look at of, a real scan or a generic model, leaving the person's own scans out (D-315).</summary>
    public int BonesWithModel() => Bones.Count(b => SpecimensOf(b.Id).Any(s => s.Kind == SpecimenKind.Reference && !IsOwn(s)));

    /// <summary>How many bones the pack itself has a real reference scan of, leaving the person's own scans out: said beside the count of them all, never in its place.</summary>
    public int BonesScannedInPack() => Bones.Count(b => SpecimensOf(b.Id).Any(s => s.Kind == SpecimenKind.Reference && !IsOwn(s) && !s.Generic));

    public string Text(string key) => Strings.TryGetValue(key, out string? value) ? value : key == "bone." + UnknownBoneId ? "Unknown bone" : key;

    /// <summary>The bone's name without its side, e.g. "Parietal bone".</summary>
    public string BoneName(Bone bone) => Text("bone." + bone.Id);

    /// <summary>
    /// Names a person has given bones for themselves (bone id to name,
    /// side included), shown in place of the standard names on their
    /// computer only. The standard names are kept: the study mode's answers
    /// and the searches use <see cref="StandardDisplayName"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> PersonalNames { get; set; } = new Dictionary<string, string>();

    /// <summary>The bone's name as shown: the person's own name for it if they have given one, otherwise the standard name with its side.</summary>
    public string BoneDisplayName(Bone bone) =>
        PersonalNames.TryGetValue(bone.Id, out string? own) && !string.IsNullOrWhiteSpace(own) ? own : StandardDisplayName(bone);

    /// <summary>The bone's standard name with its side, e.g. "Parietal bone (left)", whatever the person calls it.</summary>
    public string StandardDisplayName(Bone bone) => bone.Side switch
    {
        // Teeth already carry their side in the name.
        _ when bone.Kind == BoneKind.Tooth => BoneName(bone),
        Side.Left => $"{BoneName(bone)} ({Text("side.left")})",
        Side.Right => $"{BoneName(bone)} ({Text("side.right")})",
        _ => BoneName(bone),
    };

    public string GroupName(string groupId) => Text("group." + groupId);

    /// <summary>
    /// The same bone on the other side of the body: femur_l for femur_r, and
    /// tooth 21 for tooth 11. Null for a midline bone.
    /// </summary>
    public Bone? MirrorOf(Bone bone)
    {
        if (bone.Side == Side.Midline) return null;
        string id = bone.Id;
        if (id.EndsWith("_l")) return BoneById(id[..^2] + "_r");
        if (id.EndsWith("_r")) return BoneById(id[..^2] + "_l");
        // Teeth are numbered by quadrant: 1 and 2 are the upper pair, 3 and 4 the lower.
        if (bone.Attributes.TryGetValue("fdi", out string? fdi) && fdi.Length == 2)
        {
            char quadrant = fdi[0] switch { '1' => '2', '2' => '1', '3' => '4', '4' => '3', _ => '0' };
            if (quadrant != '0') return Bones.FirstOrDefault(b => b.Attributes.TryGetValue("fdi", out string? other) && other == $"{quadrant}{fdi[1]}");
        }
        return null;
    }
}
