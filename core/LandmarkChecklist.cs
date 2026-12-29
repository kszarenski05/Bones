// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bones.Core;

/// <summary>Where a landmark stands on one scan.</summary>
public enum LandmarkState { ToDo, Marked, NotOnScan }

/// <summary>One line of a scan's landmark checklist: the landmark, where it stands, and the mark that stands for it when it is marked.</summary>
public sealed record ChecklistLine(Landmark Landmark, LandmarkState State, string MarkId);

/// <summary>
/// The landmark checklist (L-05): on a scan, the bone's landmarks from the
/// names catalogue, in their order round the bone, each marked, not on this
/// scan, or still to do; and how far the marking has come on the bone's
/// every scan and over a region. A mark stands for a landmark when its name
/// is one of the landmark's names on that bone (any form: English, Latin, a
/// synonym, the name without the bone's); only points, lines, round areas
/// and painted areas mark a landmark, never a measurement.
/// </summary>
public static class LandmarkChecklist
{
    /// <summary>The kinds of feature that mark a landmark's place.</summary>
    public static readonly AnnotationKind[] MarkingKinds = { AnnotationKind.Point, AnnotationKind.Line, AnnotationKind.Area, AnnotationKind.Brush };

    /// <summary>The landmarks a bone's checklist lists: those asked in study sessions (seen on a single dry bone), in their order round it.</summary>
    public static List<Landmark> Listed(ContentPack pack, Bone bone) => pack.LandmarksOf(bone).Where(l => l.Study).ToList();

    /// <summary>The catalogue's landmark of the bone a mark stands for, by its name; "" when it is a measurement or its name is no landmark's.</summary>
    public static string LandmarkOfMark(ContentPack pack, Bone bone, Annotation mark) =>
        MarkingKinds.Contains(mark.Kind) ? Study.StudyNames.LandmarkOf(pack, bone, mark.Name) : "";

    /// <summary>
    /// A scan's checklist: each listed landmark, marked when a mark stands
    /// for it (the first such mark), not on this scan when so recorded and
    /// not marked after all, otherwise to do.
    /// </summary>
    public static List<ChecklistLine> Lines(ContentPack pack, Bone bone, IEnumerable<Annotation> marks, IEnumerable<string>? notOnScan)
    {
        Dictionary<string, string> markOf = new(StringComparer.Ordinal);
        foreach (Annotation mark in marks)
            if (LandmarkOfMark(pack, bone, mark) is { Length: > 0 } id && !markOf.ContainsKey(id)) markOf[id] = mark.Id;
        HashSet<string> absent = new(notOnScan ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        return Listed(pack, bone).Select(l =>
            markOf.TryGetValue(l.Id, out string? markId) ? new ChecklistLine(l, LandmarkState.Marked, markId)
            : absent.Contains(l.Id) ? new ChecklistLine(l, LandmarkState.NotOnScan, "")
            : new ChecklistLine(l, LandmarkState.ToDo, "")).ToList();
    }

    /// <summary>"3 of 16 · 1 not on this scan": the landmarks marked of those listed, and those not on this scan when there are any.</summary>
    public static string Summary(IReadOnlyCollection<ChecklistLine> lines)
    {
        int marked = lines.Count(l => l.State == LandmarkState.Marked), absent = lines.Count(l => l.State == LandmarkState.NotOnScan);
        return $"{marked} of {lines.Count}" + (absent > 0 ? $" · {absent} not on this scan" : "");
    }

    /// <summary>The first landmark still to do, after the given one when there is one (and round to the start), leaving out those passed over.</summary>
    public static ChecklistLine? NextToDo(IReadOnlyList<ChecklistLine> lines, string after = "", ICollection<string>? passedOver = null)
    {
        int start = after.Length > 0 ? lines.ToList().FindIndex(l => l.Landmark.Id == after) + 1 : 0;
        for (int i = 0; i < lines.Count; i++)
        {
            ChecklistLine line = lines[(start + i) % lines.Count];
            if (line.State == LandmarkState.ToDo && line.Landmark.Id != after && (passedOver == null || !passedOver.Contains(line.Landmark.Id))) return line;
        }
        return null;
    }

    /// <summary>
    /// How far a bone's every scan has come: of the landmarks its checklist
    /// lists, those marked on at least one of its scans (the marks of each
    /// given scan, either side).
    /// </summary>
    public static (int Marked, int Listed) EveryScan(ContentPack pack, Bone bone, IEnumerable<IEnumerable<Annotation>> marksOfEachScan)
    {
        List<Landmark> listed = Listed(pack, bone);
        HashSet<string> marked = new(StringComparer.Ordinal);
        foreach (IEnumerable<Annotation> marks in marksOfEachScan)
            foreach (Annotation mark in marks)
                if (LandmarkOfMark(pack, bone, mark) is { Length: > 0 } id) marked.Add(id);
        return (listed.Count(l => marked.Contains(l.Id)), listed.Count);
    }

    /// <summary>
    /// How far a region has come: over its kinds of bone (the left and right
    /// humerus are one), the landmarks listed and those marked on at least
    /// one scan of the kind. <paramref name="marksOfScansOf"/> gives the
    /// marks of each scan of a bone.
    /// </summary>
    public static (int Marked, int Listed) Region(ContentPack pack, IEnumerable<Bone> bones, Func<Bone, IEnumerable<IEnumerable<Annotation>>> marksOfScansOf)
    {
        int marked = 0, listed = 0;
        foreach (IGrouping<string, Bone> kind in bones.GroupBy(ContentPack.StemOf))
        {
            (int kindMarked, int kindListed) = EveryScan(pack, kind.First(), kind.SelectMany(marksOfScansOf));
            marked += kindMarked;
            listed += kindListed;
        }
        return (marked, listed);
    }

    /// <summary>The marks of a scan named for no landmark of its bone (points, lines, round areas and painted areas only).</summary>
    public static List<Annotation> NamedOutside(ContentPack pack, Bone bone, IEnumerable<Annotation> marks) =>
        marks.Where(m => MarkingKinds.Contains(m.Kind) && LandmarkOfMark(pack, bone, m).Length == 0).ToList();

    /// <summary>
    /// The pack validator's warnings about marking (L-05), from each of the
    /// pack's scans' settings beside its mesh: a scan's marks named outside
    /// the catalogue, and a scanned bone's landmarks marked on none of its scans.
    /// </summary>
    public static List<PackIssue> Warnings(ContentPack pack)
    {
        List<PackIssue> issues = new();
        Dictionary<string, List<List<Annotation>>> byStem = new(StringComparer.Ordinal);
        Dictionary<string, Bone> boneOfStem = new(StringComparer.Ordinal);
        foreach (Specimen scan in pack.Specimens.Where(s => !pack.IsOwn(s)))
        {
            if (pack.BoneById(scan.Bone) is not { } bone) continue;
            // A scan with no settings beside its mesh has no marks.
            string path = ModelSettingsStore.PathFor(pack.DirectoryOf(scan), scan);
            List<Annotation> marks = File.Exists(path) ? ModelSettingsStore.Load(path, out _).Annotations : new List<Annotation>();
            // A generic model counts as a scan does once landmarks are marked on it; one with none asks for nothing here.
            if (scan.Generic && marks.Count == 0) continue;
            List<string> outside = NamedOutside(pack, bone, marks).Select(m => m.Name.Trim().Length > 0 ? m.Name.Trim() : m.Id).ToList();
            if (outside.Count > 0)
                issues.Add(new PackIssue(IssueSeverity.Warning, "model.json",
                    $"{scan.Id}: {outside.Count} mark{(outside.Count == 1 ? " is" : "s are")} named for no landmark of the {ContentPack.StemOf(bone)} ({string.Join(", ", outside.Take(6))}{(outside.Count > 6 ? ", …" : "")}): give each a landmark's name, or keep it as a note of your own."));
            string stem = ContentPack.StemOf(bone);
            if (!byStem.TryGetValue(stem, out List<List<Annotation>>? list)) byStem[stem] = list = new();
            list.Add(marks);
            boneOfStem.TryAdd(stem, bone);
        }
        foreach ((string stem, List<List<Annotation>> scans) in byStem.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            (int marked, int listed) = EveryScan(pack, boneOfStem[stem], scans);
            if (listed > marked)
                issues.Add(new PackIssue(IssueSeverity.Warning, "model.json",
                    $"{stem}: {listed - marked} of its {listed} landmarks {(listed - marked == 1 ? "is" : "are")} marked on none of its scans (the landmark checklist lists them)."));
        }
        return issues;
    }
}
