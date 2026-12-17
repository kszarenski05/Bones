// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for the landmark checklist's engine-free part (L-05, Stage 5): a
/// scan's lines from its marks and its "not on this scan", the summary, the
/// next landmark to mark, the counts over a bone's every scan and over a
/// region, the marks named for no landmark, the pack validator's warnings,
/// and "not on this scan" kept in a scan's settings.
/// </summary>
public static class LandmarkChecklistTests
{
    private static Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point) =>
        new() { Id = id, Name = name, Kind = kind, Start = new double[] { 0, 0, 0 } };

    public static void Run(ContentPack pack)
    {
        Bone humerus = pack.BoneById("humerus_l")!, humerusRight = pack.BoneById("humerus_r")!, radius = pack.BoneById("radius_l")!;
        List<Landmark> listed = LandmarkChecklist.Listed(pack, humerus);
        Check($"checklist: a bone's checklist lists its catalogue landmarks asked in study, in their order round it ({listed.Count} on the humerus)",
            listed.Count > 10 && listed.All(l => l.Study) && listed.Select(l => l.Id).SequenceEqual(pack.LandmarksOf(humerus).Where(l => l.Study).Select(l => l.Id))
            && listed[0].Id == "humerus.head");
        Bone frontal = pack.BoneById("frontal")!;
        Check("checklist: a landmark not asked (not seen on a single dry bone: the frontal sinus) is not listed",
            pack.LandmarkById("frontal.sinus") is { Study: false } && !LandmarkChecklist.Listed(pack, frontal).Any(l => l.Id == "frontal.sinus")
            && LandmarkChecklist.Listed(pack, frontal).Count == pack.LandmarksOf(frontal).Count(l => l.Study));

        List<Annotation> marks = new()
        {
            Mark("a1", "Head"),
            Mark("a2", "greater tuberosity", AnnotationKind.Area),
            Mark("a3", "Bicipital groove", AnnotationKind.Line),
            Mark("a4", "Head", AnnotationKind.Distance),
            Mark("a5", "test"),
            Mark("a6", "Painted area 1", AnnotationKind.Brush),
            Mark("a7", "Head of humerus", AnnotationKind.Area),
        };
        List<ChecklistLine> lines = LandmarkChecklist.Lines(pack, humerus, marks, new[] { "humerus.radial_groove", "humerus.head", "humerus.not_a_landmark" });
        ChecklistLine Of(string id) => lines.Single(l => l.Landmark.Id == id);
        Check("checklist: a mark named by any form of a landmark's name marks it (Head, greater tuberosity, Bicipital groove), the first such mark standing for it; a measurement never does",
            Of("humerus.head") is { State: LandmarkState.Marked, MarkId: "a1" } && Of("humerus.greater_tubercle") is { State: LandmarkState.Marked, MarkId: "a2" }
            && Of("humerus.intertubercular_sulcus") is { State: LandmarkState.Marked, MarkId: "a3" } && lines.All(l => l.MarkId != "a4"));
        Check("checklist: not on this scan is so unless it is marked after all; the rest are to do; one line for each listed landmark",
            Of("humerus.radial_groove").State == LandmarkState.NotOnScan && Of("humerus.lesser_tubercle").State == LandmarkState.ToDo && lines.Count == listed.Count
            && lines.Count(l => l.State == LandmarkState.Marked) == 3);
        Check($"checklist: the summary counts what is marked of what is listed, and what is not on this scan ({LandmarkChecklist.Summary(lines)})",
            LandmarkChecklist.Summary(lines) == $"3 of {listed.Count} · 1 not on this scan"
            && LandmarkChecklist.Summary(LandmarkChecklist.Lines(pack, humerus, Array.Empty<Annotation>(), null)) == $"0 of {listed.Count}");

        ChecklistLine? first = LandmarkChecklist.NextToDo(lines);
        ChecklistLine? afterFirst = first == null ? null : LandmarkChecklist.NextToDo(lines, first.Landmark.Id);
        ChecklistLine? passing = first == null ? null : LandmarkChecklist.NextToDo(lines, "", new[] { first.Landmark.Id });
        string lastToDo = lines.Last(l => l.State == LandmarkState.ToDo).Landmark.Id;
        Check("checklist: the next to mark is the first still to do; after one, the next after it, round to the start; those passed over are left out; none when all are done",
            first != null && first.State == LandmarkState.ToDo && lines.IndexOf(first) == lines.FindIndex(l => l.State == LandmarkState.ToDo)
            && afterFirst != null && lines.IndexOf(afterFirst) > lines.IndexOf(first) && passing?.Landmark.Id == afterFirst.Landmark.Id
            && LandmarkChecklist.NextToDo(lines, lastToDo)?.Landmark.Id == first.Landmark.Id
            && LandmarkChecklist.NextToDo(lines.Select(l => l with { State = LandmarkState.Marked }).ToList()) == null);

        (int everyMarked, int everyListed) = LandmarkChecklist.EveryScan(pack, humerus, new[] { marks.Take(2), new[] { Mark("b1", "Capitulum"), Mark("b2", "head") } });
        Check($"checklist: a bone's every scan counts each landmark marked on any of them once ({everyMarked} of {everyListed})",
            everyMarked == 3 && everyListed == listed.Count);
        (int regionMarked, int regionListed) = LandmarkChecklist.Region(pack, new[] { humerus, humerusRight, radius },
            bone => bone == humerus ? new[] { marks.Take(1) } : bone == humerusRight ? new[] { (IEnumerable<Annotation>)new[] { Mark("c1", "Trochlea") } } : new[] { new[] { Mark("d1", "Radial tuberosity") } });
        Check($"checklist: a region counts each kind of bone once, left and right together ({regionMarked} of {regionListed})",
            regionMarked == 3 && regionListed == listed.Count + LandmarkChecklist.Listed(pack, radius).Count);

        Bone t5 = pack.BoneById("t5")!;
        Check("checklist: a landmark shared by a set of bones is on each of its checklists (the spinous process on T5), marked by its name there",
            LandmarkChecklist.Lines(pack, t5, new[] { Mark("e1", "Spinous process") }, null).Single(l => l.Landmark.Id == "vertebra.spinous_process").State == LandmarkState.Marked
            && LandmarkChecklist.Listed(pack, pack.BoneById("c1_atlas")!).All(l => l.Id != "vertebra.spinous_process"));
        Check("checklist: the marks named for no landmark are the points, lines, areas and painted areas whose names are none of the bone's",
            LandmarkChecklist.NamedOutside(pack, humerus, marks).Select(m => m.Id).SequenceEqual(new[] { "a5", "a6" }));

        // The pack validator's warnings, from the pack's own scans.
        List<PackIssue> warnings = LandmarkChecklist.Warnings(pack);
        Check($"checklist: the pack validator warns of a scanned bone's landmarks marked on none of its scans; the collection's scans carry no marks of ours, so none is named for no landmark ({warnings.Count}: {string.Join(" | ", warnings.Select(w => w.Message.Length > 70 ? w.Message[..70] : w.Message))})",
            warnings.All(w => w.Severity == IssueSeverity.Warning && w.File == "model.json")
            && !warnings.Any(w => w.Message.Contains("named for no landmark"))
            && warnings.Any(w => w.Message.StartsWith("humerus: ") && w.Message.Contains($"of its {listed.Count} landmarks"))
            && PackValidator.Validate(pack).Count(i => i.File == "model.json") == warnings.Count);

        // "Not on this scan" kept in a scan's settings: written only when there is any, read back, carried by a copy.
        string folder = Path.Combine(Path.GetTempPath(), "bones-checklist-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "model.json");
            ModelSettingsStore.Save(path, new ModelSettings { Annotations = { Mark("a1", "Head") } });
            bool noneWritten = !File.ReadAllText(path).Contains("notOnScan");
            ModelSettingsStore.Save(path, new ModelSettings { NotOnScan = new() { "humerus.radial_groove" } });
            ModelSettings read = ModelSettingsStore.Load(path, out string problem);
            ModelSettings copy = new();
            ModelSettingsStore.CopyInto(read, copy);
            Check("checklist: not on this scan is kept in a scan's settings (notOnScan), left out of the file while there is none, read back and copied",
                noneWritten && problem.Length == 0 && read.NotOnScan?.SequenceEqual(new[] { "humerus.radial_groove" }) == true
                && copy.NotOnScan?.SequenceEqual(new[] { "humerus.radial_groove" }) == true && ModelSettingsStore.Load(Path.Combine(folder, "none.json"), out _).NotOnScan == null);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
