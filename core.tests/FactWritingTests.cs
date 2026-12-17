// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.IO;
using System.Linq;
using Bones.Core;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for writing the collection's facts in author mode (Stage 10,
/// piece 10c-2; board S7-write): a fact added to the pack's facts file with
/// an id made by the app, put after its bone's; changed in its place with its
/// id kept; refused with no source, saying so, nothing written; a file that
/// could not be read never written over; removed; the pack shown what was
/// written; the day an anatomist's check is kept with. Every file is
/// written into a temporary folder, with a copy of the pack in memory,
/// never into the pack.
/// </summary>
public static class FactWritingTests
{
    public static void Run(ContentPack pack)
    {
        ContentPack copy = pack.WithOwnScans("", Array.Empty<Specimen>());
        copy.Facts = Array.Empty<Fact>();
        string folder = Path.Combine(Path.GetTempPath(), "bones-fact-writing-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, FactsFile.FileName);
        try
        {
            File.WriteAllText(path, "{\n  \"facts\": []\n}\n");
            Fact supraspinatus = new()
            {
                Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Attaches, What = "Supraspinatus", Role = FactRoles.Insertion,
                Where = "superior facet", Source = "Test anatomy, the humerus", Drawn = FactDrawing.OnLandmark,
            };
            string added = FactWriting.Keep(copy, path, supraspinatus);
            string text = File.ReadAllText(path);
            Check($"fact writing: a fact added to the collection is written into the pack's facts file with an id made by the app, and the pack shows it (\"{added}\")",
                added == "" && copy.Facts.Count == 1 && copy.Facts[0].Id == "humerus.greater_tubercle.attaches.supraspinatus" && !copy.Facts[0].Own
                && text.Contains("\"id\": \"humerus.greater_tubercle.attaches.supraspinatus\"") && text.Contains("Test anatomy, the humerus") && !text.Contains("\"ask\""));

            Fact noSource = new() { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Felt, Text = "The bony point furthest out at the shoulder.", Drawn = FactDrawing.OnLandmark };
            string refused = FactWriting.Keep(copy, path, noSource);
            Check($"fact writing: a fact of the collection with no source is refused, saying so, and nothing is written (\"{refused}\")",
                refused.Contains("has no source") && File.ReadAllText(path) == text && copy.Facts.Count == 1);

            noSource.Source = "Test anatomy, surface anatomy";
            Fact scapulaFact = new() { Bone = "scapula", Kind = FactKinds.KindOfBone, What = "Flat bone", Source = "Test anatomy" };
            string felt = FactWriting.Keep(copy, path, noSource), other = FactWriting.Keep(copy, path, scapulaFact);
            Fact infraspinatus = new()
            {
                Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Attaches, What = "Infraspinatus", Role = FactRoles.Insertion,
                Where = "middle facet", Source = "Test anatomy", Drawn = FactDrawing.OnLandmark, CheckedBy = "A. Anatomist", CheckedOn = "2026-12-09",
            };
            string third = FactWriting.Keep(copy, path, infraspinatus);
            Check($"fact writing: a fact is put after the last of its bone's, the others left in their places ({string.Join(", ", copy.Facts.Select(f => f.Id))})",
                felt == "" && other == "" && third == "" && copy.Facts.Select(f => f.Id).SequenceEqual(new[]
                {
                    "humerus.greater_tubercle.attaches.supraspinatus", "humerus.greater_tubercle.felt.1", "humerus.greater_tubercle.attaches.infraspinatus", "scapula.kind_of_bone.flat_bone",
                }) && FactsFile.Load(path, own: false).Facts.Count == 4);

            Fact changed = copy.Facts[0].Copy();
            changed.Where = "its upper facet";
            changed.CheckedBy = "B. Anatomist";
            changed.CheckedOn = "2026-12-10";
            string kept = FactWriting.Keep(copy, path, changed, changed.Id);
            Check($"fact writing: a fact changed keeps its place and its id, with who checked it (\"{kept}\")",
                kept == "" && copy.Facts[0].Id == "humerus.greater_tubercle.attaches.supraspinatus" && copy.Facts[0].Where == "its upper facet"
                && copy.Facts[0].CheckedBy == "B. Anatomist" && FactsFile.Load(path, own: false).Facts[0].CheckedOn == "2026-12-10" && copy.Facts.Count == 4);

            Fact badDate = copy.Facts[0].Copy();
            badDate.CheckedOn = "last week";
            string dateRefused = FactWriting.Keep(copy, path, badDate, badDate.Id);
            string gone = FactWriting.Keep(copy, path, changed, "humerus.no_such_fact");
            Check($"fact writing: a check's date that is not a date is refused, and a change to a fact no longer in the file is refused (\"{dateRefused}\"; \"{gone}\")",
                dateRefused.Length > 0 && gone.StartsWith("That fact is no longer") && copy.Facts[0].CheckedOn == "2026-12-10");

            string removed = FactWriting.Remove(copy, path, "humerus.greater_tubercle.felt.1");
            string removedAgain = FactWriting.Remove(copy, path, "humerus.greater_tubercle.felt.1");
            Check($"fact writing: a fact removed is taken out of the file and the pack; removing it again says it is gone (\"{removedAgain}\")",
                removed == "" && copy.Facts.Count == 3 && !File.ReadAllText(path).Contains("felt.1") && removedAgain.StartsWith("That fact is no longer"));

            File.WriteAllText(path, "{ \"facts\": [ { not json");
            string damaged = FactWriting.Keep(copy, path, scapulaFact), damagedRemove = FactWriting.Remove(copy, path, copy.Facts[0].Id);
            Check($"fact writing: a file that could not be read is never written over (\"{damaged}\")",
                damaged.Contains("could not be read") && damagedRemove.Contains("could not be read") && File.ReadAllText(path) == "{ \"facts\": [ { not json" && copy.Facts.Count == 3);

            Check("fact writing: a check is kept with the date typed, or today when a name is given with none; no date without a name",
                FactWriting.CheckedOn("A. Anatomist", "", new DateTime(2026, 12, 9)) == "2026-12-09" && FactWriting.CheckedOn("A. Anatomist", " 2026-11-30 ", DateTime.Today) == "2026-11-30"
                && FactWriting.CheckedOn("", "", DateTime.Today) == "" && FactWriting.Keep(copy, "", scapulaFact).Length > 0);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }
}
