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
/// Checks for the facts' engine-free part (Stage 10, piece 10a; page S7 as
/// answered, D-275): the pack's facts.json read with the pack and checked by
/// the validator, the facts that hold for a bone (either side, its sets'
/// too) and for a landmark, the checks a fact must pass before author mode
/// writes it, writing that keeps the file's order, a person's own facts kept
/// in their own file with "ask me about it", and their facts carried by a
/// saved copy of a model. The collection has no facts until the team writes
/// them: every fact here is written into a copy of the pack's records or
/// into memory, never into the pack.
/// </summary>
public static class FactsTests
{
    private static Fact Attaches(string landmark, string what, string role = FactRoles.Insertion, string where = "") => new()
    {
        Bone = landmark[..landmark.IndexOf('.')], Landmark = landmark, Kind = FactKinds.Attaches, What = what, Role = role, Where = where,
        Source = "Test source", Drawn = FactDrawing.OnLandmark,
    };

    private static bool Has(IEnumerable<PackIssue> issues, IssueSeverity severity, string words) => issues.Any(i => i.Severity == severity && i.Message.Contains(words));

    /// <summary>Made-up features of the zygomatic's scan for the facts' checks (the collection's scans carry none of ours).</summary>
    private static readonly IReadOnlyList<Annotation> ZygomaticFeatures = new[]
    {
        new Annotation { Id = "f1", Kind = AnnotationKind.Point, Name = "A point" },
        new Annotation { Id = "f2", Kind = AnnotationKind.Brush, Name = "Masseter's origin" },
    };

    public static void Run(ContentPack pack)
    {
        // ---- The pack's file: there, empty, read with the pack.
        string shipped = Path.Combine(pack.Directory, FactsFile.FileName);
        Check("facts: the pack has its facts.json, with no facts in it until the team writes them, and it reads clean",
            File.Exists(shipped) && pack.Facts.Count == 0 && FactsFile.Load(shipped, own: false) is { Problem: "", Facts.Count: 0 }
            && File.ReadAllText(shipped).Replace("\r\n", "\n") == new FactsFile().ToText());

        // ---- Writing in author mode: ids, order kept, change in place, remove.
        FactsFile file = new();
        Fact supraspinatus = file.Add(Attaches("humerus.greater_tubercle", "Supraspinatus", where: "superior facet"));
        Fact femurKind = file.Add(new Fact { Bone = "femur", Kind = FactKinds.KindOfBone, What = "Long bone", Source = "Test source" });
        Fact infraspinatus = file.Add(Attaches("humerus.greater_tubercle", "Infraspinatus", where: "middle facet"));
        Fact again = file.Add(Attaches("humerus.greater_tubercle", "Supraspinatus"));
        Fact meets = file.Add(new Fact { Bone = "humerus", Kind = FactKinds.Meets, Meets = "scapula", Joint = "glenohumeral joint", Source = "Test source" });
        Fact felt = file.Add(new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Felt, Text = "Felt below the acromion.", Source = "Test source" });
        Check($"facts: a new fact's id is its bone, its landmark's name, its kind and what it names ({supraspinatus.Id}, {meets.Id}, {felt.Id}, {femurKind.Id}); one taken gets a number ({again.Id})",
            supraspinatus.Id == "humerus.greater_tubercle.attaches.supraspinatus" && meets.Id == "humerus.meets.scapula" && felt.Id == "humerus.greater_tubercle.felt.1"
            && femurKind.Id == "femur.kind_of_bone.long_bone" && again.Id == "humerus.greater_tubercle.attaches.supraspinatus_2");
        Check("facts: a new fact goes after the last fact of its bone, at the end when its bone has none; nothing else moves",
            file.Facts.Select(f => f.Id).SequenceEqual(new[] { supraspinatus.Id, infraspinatus.Id, again.Id, meets.Id, felt.Id, femurKind.Id }));
        Fact changed = supraspinatus.Copy();
        changed.Where = "superior impression";
        changed.Id = "something.else";
        bool changedOk = file.Change(supraspinatus.Id, changed);
        Check("facts: a fact changed keeps its id and its place",
            changedOk && file.Facts[0].Id == supraspinatus.Id && file.Facts[0].Where == "superior impression" && !file.Change("no.such.fact", changed));
        Check("facts: a fact removed is gone, the rest in their order", file.Remove(again.Id) && !file.Remove(again.Id)
            && file.Facts.Select(f => f.Id).SequenceEqual(new[] { supraspinatus.Id, infraspinatus.Id, meets.Id, felt.Id, femurKind.Id }));
        Check("facts: an id given that is already used is made new", file.Add(new Fact { Id = meets.Id, Bone = "humerus", Kind = FactKinds.Note, Text = "x", Source = "s" }).Id == "humerus.note.1"
            && file.Remove("humerus.note.1"));
        string text = file.ToText();
        List<Fact> back = FactsFile.Parse(text, own: false);
        Check("facts: the file holds one fact to a line, in the list's order, with only the pieces that have something in them, and reads back the same",
            text.Split('\n').Count(l => l.TrimStart().StartsWith("{\"id\": ")) == file.Facts.Count && !text.Contains("\"ask\"") && !text.Contains("\"joint\": \"\"")
            && back.Select(f => f.ToJson(false).ToJsonString()).SequenceEqual(file.Facts.Select(f => f.ToJson(false).ToJsonString())) && back.All(f => !f.Own));
        Check("facts: words in an id lose their accents and their spaces (Slug)",
            FactsFile.Slug("Flexor digitorum superficialis (humero-ulnar head)", "x") == "flexor_digitorum_superficialis_humero_ul" && FactsFile.Slug("Côte", "x") == "cote" && FactsFile.Slug("  ", "x") == "x");

        // ---- Lookups on a copy of the pack with facts in memory.
        ContentPack withFacts = pack.WithOwnScans("", Array.Empty<Specimen>());
        Fact setFact = new() { Id = "vertebra.spinous_process.attaches.trapezius", Bone = "vertebra", Landmark = "vertebra.spinous_process", Kind = FactKinds.Attaches, What = "Trapezius", Role = FactRoles.Origin, Source = "Test source" };
        Fact t5Fact = new() { Id = "t5.spinous_process.attaches.rhomboid_major", Bone = "t5", Landmark = "vertebra.spinous_process", Kind = FactKinds.Attaches, What = "Rhomboid major", Role = FactRoles.Origin, Source = "Test source" };
        Fact ribFact = new() { Id = "rib.kind_of_bone.flat_bone", Bone = "rib", Kind = FactKinds.KindOfBone, What = "Flat bone", Source = "Test source" };
        withFacts.Facts = file.Facts.Concat(new[] { setFact, t5Fact, ribFact }).ToList();
        Bone humerusLeft = pack.BoneById("humerus_l")!, humerusRight = pack.BoneById("humerus_r")!, t5 = pack.BoneById("t5")!, t6 = pack.BoneById("t6")!, atlas = pack.BoneById("c1_atlas")!;
        Landmark tubercle = pack.LandmarkById("humerus.greater_tubercle")!, spinous = pack.LandmarkById("vertebra.spinous_process")!;
        Check("facts: left and right share a bone's facts: every fact of the humerus, about it and its landmarks, in the file's order",
            withFacts.FactsOf(humerusLeft).Select(f => f.Id).SequenceEqual(new[] { supraspinatus.Id, infraspinatus.Id, meets.Id, felt.Id })
            && withFacts.FactsOf(humerusRight).Select(f => f.Id).SequenceEqual(withFacts.FactsOf(humerusLeft).Select(f => f.Id)));
        Check("facts: a landmark's facts are those about it; the bone's own (no mark chosen) those about no landmark",
            withFacts.FactsOf(tubercle).Select(f => f.Id).SequenceEqual(new[] { supraspinatus.Id, infraspinatus.Id, felt.Id })
            && withFacts.FactsAboutTheBone(humerusRight).Select(f => f.Id).SequenceEqual(new[] { meets.Id }));
        Check($"facts: a set's fact holds for each of its bones but those its landmark leaves out (the atlas has no spinous process: {spinous.Except.Contains("c1_atlas")}); one bone's fact on the set's landmark holds for that bone alone",
            spinous.Except.Contains("c1_atlas") && withFacts.FactsOf(spinous, t5).Select(f => f.Id).SequenceEqual(new[] { setFact.Id, t5Fact.Id })
            && withFacts.FactsOf(spinous, t6).Select(f => f.Id).SequenceEqual(new[] { setFact.Id }) && withFacts.FactsOf(atlas).Count == 0
            && withFacts.FactsOf(spinous).Count == 2 && withFacts.FactsOf(pack.BoneById("rib_11_l")!).Select(f => f.Id).SequenceEqual(new[] { ribFact.Id }));
        Check("facts: the copy of the pack the app's own scans make keeps its facts", withFacts.WithOwnScans("", Array.Empty<Specimen>()).Facts.Count == withFacts.Facts.Count);

        // ---- Words.
        Check($"facts: a fact in one line ({FactLookup.Line(withFacts, file.Facts[0])}; {FactLookup.Line(withFacts, meets)}; {FactLookup.Line(withFacts, felt)})",
            FactLookup.Line(withFacts, file.Facts[0]) == "Supraspinatus · insertion · superior impression" && FactLookup.Line(withFacts, meets) == "Scapula, at the glenohumeral joint"
            && FactLookup.Line(withFacts, felt) == "Felt below the acromion." && FactLookup.Line(withFacts, ribFact) == "Flat bone" && FactKinds.Heading(FactKinds.Breaks) == "If it breaks");
        Fact checkedFact = meets.Copy();
        checkedFact.CheckedBy = "A. Anatomist";
        checkedFact.CheckedOn = "2026-12-09";
        Check("facts: the line under a fact gives its source and who checked it, or that no anatomist has yet",
            FactLookup.SourceLine(meets) == "Test source · not yet checked by an anatomist" && FactLookup.SourceLine(checkedFact) == "Test source · checked by A. Anatomist, 2026-12-09");

        // ---- The checks a fact must pass (author mode checks before writing; the validator checks the pack's file).
        List<PackIssue> Of(Fact fact, bool own = false) => FactCheck.Problems(withFacts, fact, own,
            scan => scan.Id == "zygomatic_l_edelmers" ? ZygomaticFeatures : FactCheck.FeaturesOf(withFacts, scan));
        Fact Good(Action<Fact> change)
        {
            Fact fact = Attaches("humerus.greater_tubercle", "Teres minor", where: "inferior facet");
            fact.Id = "humerus.greater_tubercle.attaches.teres_minor";
            change(fact);
            return fact;
        }
        Check("facts check: a whole fact of the collection's has nothing wrong; so does one about a set's landmark on one of its bones, and a checked one",
            Of(Good(_ => { })).Count == 0 && Of(t5Fact).Count == 0 && Of(setFact).Count == 0 && Of(ribFact).Count == 0 && Of(checkedFact).Count == 0);
        Check("facts check: a bone that does not exist, or named with its side, is an error; so is no bone",
            Has(Of(Good(f => { f.Bone = "humerus_l"; f.Id = "humerus_l.x"; f.Landmark = ""; })), IssueSeverity.Error, "does not exist") && Has(Of(Good(f => f.Bone = "")), IssueSeverity.Error, "names no bone"));
        Check("facts check: a landmark not in the catalogue, or of another bone, is an error",
            Has(Of(Good(f => f.Landmark = "humerus.nowhere")), IssueSeverity.Error, "not in landmarks.json")
            && Has(Of(Good(f => f.Landmark = "femur.head")), IssueSeverity.Error, "not a landmark of the humerus")
            && Has(Of(new Fact { Id = "t5.x.attaches.y", Bone = "t5", Landmark = "rib.tubercle", Kind = FactKinds.Attaches, What = "y", Source = "s" }), IssueSeverity.Error, "not a landmark of the t5"));
        Check("facts check: an id that is not its bone, a dot and lower-case parts, or no id, is an error",
            Has(Of(Good(f => f.Id = "Humerus.Greater")), IssueSeverity.Error, "has an id") && Has(Of(Good(f => f.Id = "femur.x")), IssueSeverity.Error, "has an id")
            && Has(Of(Good(f => f.Id = "")), IssueSeverity.Error, "has no id"));
        Check("facts check: an unknown kind is an error; an attachment, a passing, a risk and a kind of bone must name what; a felt fact, how it grows and a note need their text",
            Has(Of(Good(f => f.Kind = "rumour")), IssueSeverity.Error, "not a kind of fact") && Has(Of(Good(f => f.What = " ")), IssueSeverity.Error, "not what (a muscle")
            && Has(Of(new Fact { Id = "humerus.breaks.1", Bone = "humerus", Kind = FactKinds.Breaks, Text = "x", Source = "s" }), IssueSeverity.Error, "not what is at risk")
            && Has(Of(new Fact { Id = "humerus.note.1", Bone = "humerus", Kind = FactKinds.Note, Source = "s" }), IssueSeverity.Error, "has no text"));
        Check("facts check: bones that meet must name a bone that exists, not itself; a bone met or a joint on another kind of fact is an error",
            Has(Of(new Fact { Id = "humerus.meets.1", Bone = "humerus", Kind = FactKinds.Meets, Source = "s" }), IssueSeverity.Error, "not which")
            && Has(Of(new Fact { Id = "humerus.meets.x", Bone = "humerus", Kind = FactKinds.Meets, Meets = "scapula_l", Source = "s" }), IssueSeverity.Error, "does not exist")
            && Has(Of(new Fact { Id = "humerus.meets.humerus", Bone = "humerus", Kind = FactKinds.Meets, Meets = "humerus", Source = "s" }), IssueSeverity.Error, "meets itself")
            && Has(Of(Good(f => f.Joint = "shoulder")), IssueSeverity.Error, "not a fact of the bones that meet"));
        Check("facts check: origin or insertion only on an attachment, and nothing else; what kind of bone is said of the whole bone",
            Has(Of(Good(f => f.Role = "middle")), IssueSeverity.Error, "origin, insertion, or neither")
            && Has(Of(new Fact { Id = "humerus.passes.x", Bone = "humerus", Kind = FactKinds.Passes, What = "x", Role = FactRoles.Origin, Source = "s" }), IssueSeverity.Error, "not an attachment")
            && Has(Of(new Fact { Id = "humerus.head.kind_of_bone.x", Bone = "humerus", Landmark = "humerus.head", Kind = FactKinds.KindOfBone, What = "Long bone", Source = "s" }), IssueSeverity.Error, "whole bone"));
        Check("facts check: each of the collection's facts needs its source; a person's own does not",
            Has(Of(Good(f => f.Source = "")), IssueSeverity.Error, "has no source") && Of(Good(f => f.Source = ""), own: true).Count == 0);
        Check("facts check: when checked must be a date, and say by whom",
            Has(Of(Good(f => { f.CheckedBy = "A"; f.CheckedOn = "9/12/2026"; })), IssueSeverity.Error, "not a date") && Has(Of(Good(f => f.CheckedOn = "2026-12-09")), IssueSeverity.Error, "not by whom")
            && Of(Good(f => f.CheckedBy = "A. Anatomist")).Count == 0);
        Check("facts check: drawn on its landmark needs a landmark; drawn some other way is an error",
            Has(Of(new Fact { Id = "humerus.attaches.x", Bone = "humerus", Kind = FactKinds.Attaches, What = "x", Source = "s", Drawn = FactDrawing.OnLandmark }), IssueSeverity.Error, "names no landmark")
            && Has(Of(Good(f => f.Drawn = "sketched")), IssueSeverity.Error, "not drawn"));
        // The collection's scans carry no marks of ours: the zygomatic's features here are made up for the check.
        Specimen zygomaticScan = pack.Specimens.First(s => s.Id == "zygomatic_l_edelmers");
        string brush = "f2", notPaint = "f1";
        Fact Painted(string scan, string feature) => new()
        {
            Id = "zygomatic.attaches.masseter", Bone = "zygomatic", Kind = FactKinds.Attaches, What = "Masseter", Role = FactRoles.Origin, Source = "s",
            Drawn = FactDrawing.Painted, Scan = scan, Feature = feature,
        };
        Check($"facts check: drawn on an area painted on a scan of the bone ({zygomaticScan.Id}, {brush}) is whole; a scan of another bone, or none there, is an error",
            brush.Length > 0 && Of(Painted(zygomaticScan.Id, brush)).Count == 0 && Has(Of(Painted("humerus_l_kontny", brush)), IssueSeverity.Error, "scan of another bone")
            && Has(Of(Painted("no_such_scan", brush)), IssueSeverity.Error, "not in specimens.json") && Has(Of(Painted("", brush)), IssueSeverity.Error, "names no scan")
            && Has(Of(Painted(zygomaticScan.Id, "")), IssueSeverity.Error, "names no painted feature"));
        Check("facts check: a painted feature the scan does not have, or that is not painted, is a warning (listed, not drawn); a scan named when not drawn on paint is a warning",
            notPaint.Length > 0 && Has(Of(Painted(zygomaticScan.Id, "no_such_feature")), IssueSeverity.Warning, "does not have")
            && Has(Of(Painted(zygomaticScan.Id, notPaint)), IssueSeverity.Warning, "not a painted area")
            && Has(Of(Good(f => f.Scan = zygomaticScan.Id)), IssueSeverity.Warning, "not drawn on a painted area"));
        List<Fact> twice = new() { Good(_ => { }), Good(f => f.Where = "elsewhere"), Good(f => { f.Id = "humerus.greater_tubercle.attaches.teres_minor_2"; f.What = "teres  MINOR"; }) };
        List<PackIssue> listIssues = FactCheck.Problems(withFacts, twice, own: false);
        Check("facts check: an id used twice is an error; two facts saying the same (any spelling) a warning",
            Has(listIssues, IssueSeverity.Error, "appears more than once") && Has(listIssues, IssueSeverity.Warning, "says what fact"));

        // ---- The pack's file read with the pack, in a copy of its records: the validator checks every fact.
        string folder = Path.Combine(Path.GetTempPath(), "bones-facts-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string copy = Path.Combine(folder, "pack");
            Directory.CreateDirectory(Path.Combine(copy, "strings"));
            foreach (string name in new[] { "pack.json", "bones.json", "groups.json", "landmarks.json", "joints.json", Path.Combine("strings", "en.json") })
                File.Copy(Path.Combine(pack.Directory, name), Path.Combine(copy, name));
            FactsFile written = new();
            written.Add(Attaches("humerus.greater_tubercle", "Supraspinatus"));
            written.Add(new Fact { Bone = "humerus", Kind = FactKinds.Felt, Text = "Felt along its length." });
            bool saved = written.Save(Path.Combine(copy, FactsFile.FileName));
            LoadResult loaded = PackLoader.Load(copy);
            Check("facts: the pack's facts.json is read with the pack, in its order; the validator names a fact with no source",
                saved && loaded.Pack != null && loaded.Pack.Facts.Count == 2 && loaded.Pack.Facts[0].Id == "humerus.greater_tubercle.attaches.supraspinatus"
                && loaded.Issues.Any(i => i.Severity == IssueSeverity.Error && i.File == FactsFile.FileName && i.Message.Contains("humerus.felt.1") && i.Message.Contains("has no source")));
            File.WriteAllText(Path.Combine(copy, FactsFile.FileName), "{ \"facts\": [ { \"id\": ");
            LoadResult broken = PackLoader.Load(copy);
            FactsFile brokenFile = FactsFile.Load(Path.Combine(copy, FactsFile.FileName), own: false);
            bool notWritten = !brokenFile.Save(Path.Combine(copy, FactsFile.FileName)) && File.ReadAllText(Path.Combine(copy, FactsFile.FileName)) == "{ \"facts\": [ { \"id\": ";
            Check("facts: a facts.json that cannot be read is an error and no facts; author mode will not write over it",
                broken.Pack != null && broken.Pack.Facts.Count == 0 && broken.Issues.Any(i => i.Severity == IssueSeverity.Error && i.File == FactsFile.FileName)
                && brokenFile.Problem.Length > 0 && notWritten);
            File.Delete(Path.Combine(copy, FactsFile.FileName));
            Check("facts: a pack with no facts.json has no facts and nothing wrong with them", PackLoader.Load(copy) is { Pack.Facts.Count: 0 } none && !none.Issues.Any(i => i.File == FactsFile.FileName));

            // ---- A person's own facts: their own file, "ask me about it", carried by a copy of a model they save (D-198).
            string ownPath = Path.Combine(folder, "user", FactsFile.OwnFileName);
            FactsFile own = FactsFile.Load(ownPath, own: true);
            Fact mine = own.Add(new Fact { Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Note, Text = "Remember: SIT muscles.", Ask = true });
            Fact mineQuiet = own.Add(new Fact { Bone = "humerus", Kind = FactKinds.Note, Text = "Longest bone of the arm." });
            bool ownSaved = own.Save(ownPath);
            FactsFile ownBack = FactsFile.Load(ownPath, own: true);
            Check("facts: a person's own facts are kept in their own file, each saying whether to ask about it, and read back as theirs",
                ownSaved && ownBack.Facts.Count == 2 && ownBack.Facts.All(f => f.Own) && ownBack.Facts[0].Ask && !ownBack.Facts[1].Ask
                && File.ReadAllText(ownPath).Contains("\"ask\": true") && FactCheck.Problems(withFacts, ownBack.Facts, own: true).Count == 0
                && FactLookup.Of(withFacts, ownBack.Facts, "humerus").Count == 2 && FactLookup.Of(withFacts, ownBack.Facts, tubercle, "humerus").Single().Id == mine.Id);
            File.WriteAllText(ownPath, "not json");
            FactsFile damaged = FactsFile.Load(ownPath, own: true);
            Check("facts: a person's file that cannot be read is none and a reason, copied aside, and not written over",
                damaged.Facts.Count == 0 && damaged.Problem.StartsWith("Your own facts") && File.Exists(ownPath + ".damaged") && !damaged.Save(ownPath) && File.ReadAllText(ownPath) == "not json");
            Check("facts: the collection's file never carries \"ask\", even when a fact given to it says so",
                !new FactsFile { }.Add(mine).Ask && FactsFile.Parse("{\"facts\":[{\"id\":\"humerus.note.1\",\"bone\":\"humerus\",\"kind\":\"note\",\"text\":\"x\",\"ask\":true}]}", own: false).Single().Ask == false);
            PersonalRecord record = PersonalRecord.Of("humerus_l_kontny", "humerus_l", null, null, ownBack.Facts);
            string json = record.ToJson().ToJsonString();
            Check("facts: a person's own facts about the bone go into a copy of a model they save, under their own part, each with \"ask\"",
                !record.IsEmpty && json.Contains("\"facts\":[") && json.Contains("Remember: SIT muscles.") && json.Contains("\"ask\":true") && json.Contains("\"ask\":false")
                && PersonalRecord.Of("humerus_l_kontny", "humerus_l", null, null).IsEmpty && !PersonalRecord.Of("x", "humerus_l", null, null).ToJson().ToJsonString().Contains("facts"));
            _ = mineQuiet;
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
