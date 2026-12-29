// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core;

/// <summary>
/// Checks a pack for mistakes before the app relies on it: repeated ids,
/// references to things that do not exist, and scans without the records the
/// project requires (where it came from, its licence, and for juvenile and
/// pathological specimens the stated age or condition).
/// </summary>
public static class PackValidator
{
    private static readonly Regex IdPattern = new("^[a-z0-9_]+$", RegexOptions.Compiled);

    public static List<PackIssue> Validate(ContentPack pack)
    {
        List<PackIssue> issues = new();
        void Error(string file, string message) => issues.Add(new PackIssue(IssueSeverity.Error, file, message));
        void Warn(string file, string message) => issues.Add(new PackIssue(IssueSeverity.Warning, file, message));

        // ---- pack.json
        if (string.IsNullOrWhiteSpace(pack.Info.Id)) Error("pack.json", "id is missing.");
        if (string.IsNullOrWhiteSpace(pack.Info.Title)) Error("pack.json", "title is missing.");
        if (pack.Info.Schema != PackLoader.SupportedSchema)
            Error("pack.json", $"schema is {pack.Info.Schema}; this app reads schema {PackLoader.SupportedSchema}.");

        // ---- groups.json
        foreach (string id in Repeated(pack.Groups.Select(g => g.Id))) Error("groups.json", $"group id '{id}' appears more than once.");
        HashSet<string> groupIds = pack.Groups.Select(g => g.Id).ToHashSet();
        foreach (BoneGroup group in pack.Groups)
        {
            if (!IdPattern.IsMatch(group.Id)) Error("groups.json", $"group id '{group.Id}' must be lower-case letters, digits and underscores.");
            if (!string.IsNullOrEmpty(group.Parent) && !groupIds.Contains(group.Parent))
                Error("groups.json", $"group '{group.Id}' has parent '{group.Parent}', which does not exist.");
            if (!pack.Strings.ContainsKey("group." + group.Id)) Error("strings", $"no name for group '{group.Id}'.");

            // A group must not be its own ancestor.
            HashSet<string> seen = new() { group.Id };
            string? parent = group.Parent;
            while (!string.IsNullOrEmpty(parent) && pack.GroupById(parent) is { } next)
            {
                if (!seen.Add(parent))
                {
                    Error("groups.json", $"group '{group.Id}' is inside itself.");
                    break;
                }
                parent = next.Parent;
            }
        }

        // ---- bones.json
        foreach (string id in Repeated(pack.Bones.Select(b => b.Id))) Error("bones.json", $"bone id '{id}' appears more than once.");
        HashSet<string> boneIds = pack.Bones.Select(b => b.Id).ToHashSet();
        foreach (Bone bone in pack.Bones)
        {
            if (!IdPattern.IsMatch(bone.Id)) Error("bones.json", $"bone id '{bone.Id}' must be lower-case letters, digits and underscores.");
            if (bone.Groups.Count == 0) Error("bones.json", $"bone '{bone.Id}' is not in any group.");
            foreach (string group in bone.Groups)
            {
                if (!groupIds.Contains(group)) Error("bones.json", $"bone '{bone.Id}' is in group '{group}', which does not exist.");
            }
            if (!pack.Strings.ContainsKey("bone." + bone.Id)) Error("strings", $"no name for bone '{bone.Id}'.");
            if (bone.Kind == BoneKind.Tooth)
            {
                if (!bone.Attributes.ContainsKey("fdi")) Error("bones.json", $"tooth '{bone.Id}' has no FDI number.");
                if (!bone.Attributes.ContainsKey("universal")) Error("bones.json", $"tooth '{bone.Id}' has no Universal number.");
            }
        }

        // ---- specimens.json
        foreach (string id in Repeated(pack.Specimens.Select(s => s.Id))) Error("specimens.json", $"specimen id '{id}' appears more than once.");
        foreach (Specimen specimen in pack.Specimens)
        {
            string name = $"specimen '{specimen.Id}'";
            if (string.IsNullOrWhiteSpace(specimen.Id)) Error("specimens.json", "a specimen has no id.");
            if (!boneIds.Contains(specimen.Bone)) Error("specimens.json", $"{name} is for bone '{specimen.Bone}', which does not exist.");
            if (string.IsNullOrWhiteSpace(specimen.Individual)) Error("specimens.json", $"{name} does not say which individual it came from.");

            if (specimen.Kind == SpecimenKind.Juvenile && string.IsNullOrWhiteSpace(specimen.Age))
                Error("specimens.json", $"{name} is juvenile but has no stated age.");
            if (specimen.Kind == SpecimenKind.Pathological && string.IsNullOrWhiteSpace(specimen.Condition))
                Error("specimens.json", $"{name} is pathological but has no stated condition.");

            SpecimenMeshes meshes = specimen.Meshes;
            if (string.IsNullOrWhiteSpace(meshes.Display) && string.IsNullOrWhiteSpace(meshes.Inspect))
                Error("specimens.json", $"{name} has no mesh file.");
            foreach (string mesh in new[] { meshes.Inspect, meshes.Display }.Concat(meshes.Lods))
            {
                if (!string.IsNullOrWhiteSpace(mesh) && !File.Exists(Path.Combine(pack.Directory, mesh)))
                    Error("specimens.json", $"{name} points to '{mesh}', which is not in the pack folder.");
            }

            Provenance from = specimen.Provenance;
            if (string.IsNullOrWhiteSpace(from.Source)) Error("specimens.json", $"{name} has no source.");
            if (string.IsNullOrWhiteSpace(from.Licence)) Error("specimens.json", $"{name} has no licence.");
            if (string.IsNullOrWhiteSpace(from.Attribution)) Error("specimens.json", $"{name} has no attribution line.");
            if (string.IsNullOrWhiteSpace(from.Method)) Error("specimens.json", $"{name} does not say how it was scanned.");
            if (string.IsNullOrWhiteSpace(from.PageUrl)) Warn("specimens.json", $"{name} has no source page address.");
            if (string.IsNullOrWhiteSpace(from.Units)) Warn("specimens.json", $"{name} does not state its units.");
            if (!string.IsNullOrWhiteSpace(specimen.Review)) Warn("specimens.json", $"{name} needs review: {specimen.Review}");
        }

        // ---- The names catalogue in bones.json (L-01): numbers, and no everyday name or synonym (English or Latin) shared by two bones.
        foreach (Bone bone in pack.Bones)
        {
            if (bone.Ta2.Length > 0 && !bone.Ta2.All(char.IsDigit)) Error("bones.json", $"bone '{bone.Id}' has TA2 number '{bone.Ta2}', which is not a number.");
            foreach (string name in bone.Synonyms.Concat(bone.LatinSynonyms).Concat(bone.Eponyms).Concat(bone.Everyday))
                if (string.IsNullOrWhiteSpace(name)) Error("bones.json", $"bone '{bone.Id}' has an empty name among its synonyms, eponyms or everyday names.");
            if (Study.SpokenName.Problem(bone.Say) is { Length: > 0 } say) Warn("bones.json", $"bone '{bone.Id}' says its name as '{bone.Say}': {say}.");
            if (bone.Ends is { } ends)
            {
                // Its two ends (PC-3): a way of the body the first points to, and two names that differ.
                if (ends.Direction == null) Error("bones.json", $"bone '{bone.Id}' has its first end toward '{ends.Toward}': it must be one of {string.Join(", ", BoneEnds.Ways)}.");
                if (string.IsNullOrWhiteSpace(ends.First) || string.IsNullOrWhiteSpace(ends.Second)) Error("bones.json", $"bone '{bone.Id}' has an end with no name.");
                else if (string.Equals(ends.First.Trim(), ends.Second.Trim(), StringComparison.OrdinalIgnoreCase)) Error("bones.json", $"bone '{bone.Id}' gives both its ends the name '{ends.First}'.");
                if (bone.Kind == BoneKind.Tooth) Warn("bones.json", $"tooth '{bone.Id}' has ends: ends are for bones.");
            }
        }
        foreach (IGrouping<string, string> shared in pack.Bones.Where(b => b.Kind == BoneKind.Bone)
                     .SelectMany(b => b.Synonyms.Concat(b.LatinSynonyms).Concat(b.Everyday).Select(n => (Name: Study.AnswerMatcher.Tidy(n).Compact, Stem: ContentPack.StemOf(b))))
                     .Where(n => n.Name.Length > 0).Distinct().GroupBy(n => n.Name, n => n.Stem).Where(g => g.Count() > 1))
            Warn("bones.json", $"the name '{shared.Key}' is given to more than one bone ({string.Join(", ", shared)}): typed, it names none of them.");

        // ---- landmarks.json: the names catalogue's landmarks (L-01), and the sets of bones that share them.
        HashSet<string> stems = pack.Bones.Select(ContentPack.StemOf).ToHashSet();
        foreach (string id in Repeated(pack.LandmarkSets.Select(s => s.Id))) Error("landmarks.json", $"set '{id}' appears more than once.");
        foreach (LandmarkSet set in pack.LandmarkSets)
        {
            if (!SetIdPattern.IsMatch(set.Id)) Error("landmarks.json", $"set id '{set.Id}' must be lower-case letters, digits and underscores (vertebra, rib).");
            else if (stems.Contains(set.Id)) Error("landmarks.json", $"set '{set.Id}' has the id of a bone: a set's id must not be one.");
            if (string.IsNullOrWhiteSpace(set.En)) Error("landmarks.json", $"set '{set.Id}' has no English name.");
            if (set.Ta2.Length > 0 && !set.Ta2.All(char.IsDigit)) Error("landmarks.json", $"set '{set.Id}' has TA2 number '{set.Ta2}', which is not a number.");
            foreach (string bone in set.Bones.Where(b => !stems.Contains(b)).Distinct())
                Error("landmarks.json", $"set '{set.Id}' names bone '{bone}', which does not exist (a set names its bones without their side: rib_2, not rib_2_l).");
            foreach (string bone in Repeated(set.Bones)) Error("landmarks.json", $"set '{set.Id}' names bone '{bone}' more than once.");
            if (set.Bones.Distinct().Count() < 2) Warn("landmarks.json", $"set '{set.Id}' has fewer than two bones: its landmarks could be the bone's own.");
        }
        Dictionary<string, LandmarkSet> sets = pack.LandmarkSets.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (string id in Repeated(pack.Landmarks.Select(l => l.Id))) Error("landmarks.json", $"landmark id '{id}' appears more than once.");
        foreach (Landmark landmark in pack.Landmarks)
        {
            bool ofSet = sets.TryGetValue(landmark.Bone, out LandmarkSet? holder);
            if (!stems.Contains(landmark.Bone) && !ofSet)
                Error("landmarks.json", $"landmark '{landmark.Id}' is on bone '{landmark.Bone}', which does not exist (a landmark names the bone without its side: humerus, not humerus_l; or a set of bones).");
            if (!LandmarkIdPattern.IsMatch(landmark.Id) || !landmark.Id.StartsWith(landmark.Bone + ".", StringComparison.Ordinal))
                Error("landmarks.json", $"landmark id '{landmark.Id}' must be its bone, a dot and its name in lower-case letters, digits and underscores ({landmark.Bone}.greater_tubercle).");
            if (landmark.Except.Count > 0 && !ofSet)
                Error("landmarks.json", $"landmark '{landmark.Id}' leaves out bones, which only a set's landmark may do.");
            else if (holder != null)
            {
                foreach (string bone in landmark.Except.Where(b => !holder.Bones.Contains(b)).Distinct())
                    Error("landmarks.json", $"landmark '{landmark.Id}' leaves out '{bone}', which is not one of the set's bones.");
                if (holder.Bones.Count > 0 && holder.Bones.All(landmark.Except.Contains))
                    Error("landmarks.json", $"landmark '{landmark.Id}' leaves out every bone of its set.");
            }
            if (string.IsNullOrWhiteSpace(landmark.En)) Error("landmarks.json", $"landmark '{landmark.Id}' has no English name.");
            if (landmark.Ta2.Length > 0 && !landmark.Ta2.All(char.IsDigit)) Error("landmarks.json", $"landmark '{landmark.Id}' has TA2 number '{landmark.Ta2}', which is not a number.");
            if (landmark.Marking.Length > 0 && !Landmark.Markings.Contains(landmark.Marking)) Error("landmarks.json", $"landmark '{landmark.Id}' is a '{landmark.Marking}', which is not a kind of marking known ({string.Join(", ", Landmark.Markings)}).");
            if (landmark.Mark.Length > 0 && !Landmark.Marks.Contains(landmark.Mark)) Error("landmarks.json", $"landmark '{landmark.Id}' is marked as a '{landmark.Mark}': point, line, area or brush.");
            foreach (string name in landmark.Synonyms.Concat(landmark.LatinSynonyms).Concat(landmark.Eponyms).Concat(landmark.Everyday))
                if (string.IsNullOrWhiteSpace(name)) Error("landmarks.json", $"landmark '{landmark.Id}' has an empty name among its synonyms, eponyms or everyday names.");
            if (Study.SpokenName.Problem(landmark.Say) is { Length: > 0 } say) Warn("landmarks.json", $"landmark '{landmark.Id}' says its name as '{landmark.Say}': {say}.");
        }
        // Two landmarks of one bone (its own, and those of the sets it is in) must not share a form of their names, or a typed answer could not tell them apart.
        HashSet<string> told = new(StringComparer.Ordinal);
        foreach (string stem in (pack.Landmarks.Count > 0 ? stems : new HashSet<string>()).OrderBy(st => st, StringComparer.Ordinal))
            foreach (IGrouping<string, string> shared in pack.LandmarksOfStem(stem)
                         .SelectMany(l => new[] { l.En, l.EnUs, l.Latin }.Concat(l.Synonyms).Concat(l.LatinSynonyms).Concat(l.Eponyms).Concat(l.Everyday)
                             .Select(n => (Name: Study.AnswerMatcher.Tidy(n).Compact, l.Id)))
                         .Where(n => n.Name.Length > 0).Distinct().GroupBy(n => n.Name, n => n.Id).Where(g => g.Count() > 1))
                if (told.Add(shared.Key + "|" + string.Join("|", shared)))
                    Error("landmarks.json", $"landmarks {string.Join(" and ", shared)} of the {stem} share the name '{shared.Key}'.");
        foreach (Joint joint in pack.Joints)
        {
            if (!boneIds.Contains(joint.BoneA)) Error("joints.json", $"joint '{joint.Id}' names bone '{joint.BoneA}', which does not exist.");
            if (!boneIds.Contains(joint.BoneB)) Error("joints.json", $"joint '{joint.Id}' names bone '{joint.BoneB}', which does not exist.");
        }

        // ---- facts.json: the collection's facts (Stage 10), each checked as author mode checks it before writing.
        issues.AddRange(FactCheck.Problems(pack, pack.Facts, own: false));

        // ---- The scans' marks against the catalogue (L-05): marks named for no landmark, landmarks marked on no scan.
        issues.AddRange(LandmarkChecklist.Warnings(pack));

        return issues;
    }

    private static readonly System.Text.RegularExpressions.Regex LandmarkIdPattern = new(@"^[a-z0-9_]+\.[a-z0-9_]+$");
    private static readonly System.Text.RegularExpressions.Regex SetIdPattern = new(@"^[a-z0-9_]+$");

    private static IEnumerable<string> Repeated(IEnumerable<string> ids) =>
        ids.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key);
}
