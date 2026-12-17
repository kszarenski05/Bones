// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for the names catalogue (L-01, D-215): the new fields of
/// bones.json and the landmarks of landmarks.json read from a pack's files,
/// the validator's rules for them, everyday names coming from the pack, and
/// a feature's name mapped to its landmark so that a study result is kept
/// under the landmark on every scan and side.
/// </summary>
public static class CatalogueTests
{
    public static void Run(ContentPack pack)
    {
        ReadFromFiles(pack);
        Validating(pack);
        Mapping(pack);
        SharedBySets(pack);
    }

    private static readonly Landmark GreaterTubercle = new()
    {
        Id = "humerus.greater_tubercle", Bone = "humerus", Ta2 = "1173", Latin = "Tuberculum majus", En = "Greater tubercle",
        Marking = "tubercle", Mark = "area", Order = 3, Core = true, Sources = new() { "TA2" }, Say = "GRAY-ter TOO-ber-kul",
    };

    private static readonly Landmark LesserTubercle = new()
    {
        Id = "humerus.lesser_tubercle", Bone = "humerus", Latin = "Tuberculum minus", En = "Lesser tubercle", Marking = "tubercle", Mark = "area", Order = 4,
    };

    private static ContentPack With(ContentPack pack, IEnumerable<Landmark> landmarks, IEnumerable<Bone>? bones = null) =>
        new(pack.Directory, pack.Info, (bones ?? pack.Bones).ToList(), pack.Groups, pack.Specimens, landmarks.ToList(), pack.Joints, pack.Strings);

    /// <summary>A copy of the pack's own files in a temporary folder, with a landmarks.json and a bone given every new field.</summary>
    private static void ReadFromFiles(ContentPack pack)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-catalogue-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "pack.json", "groups.json" }) File.Copy(Path.Combine(pack.Directory, file), Path.Combine(folder, file));
            CopyFolder(Path.Combine(pack.Directory, "strings"), Path.Combine(folder, "strings"));
            // The humerus of the pack's own file, its catalogue fields taken off both sides, then the left given every one.
            System.Text.Json.Nodes.JsonNode bonesFile = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(pack.Directory, "bones.json")))!;
            foreach (System.Text.Json.Nodes.JsonNode? node in bonesFile["bones"]!.AsArray())
            {
                System.Text.Json.Nodes.JsonObject bone = node!.AsObject();
                string id = bone["id"]!.GetValue<string>();
                if (id != "humerus_l" && id != "humerus_r") continue;
                foreach (string field in new[] { "ta2", "enUs", "synonyms", "latinSynonyms", "eponyms", "say", "sources" }) bone.Remove(field);
                if (id != "humerus_l") continue;
                bone["ta2"] = "1170";
                bone["enUs"] = "Humerus";
                bone["synonyms"] = new System.Text.Json.Nodes.JsonArray("Arm bone");
                bone["latinSynonyms"] = new System.Text.Json.Nodes.JsonArray("Os brachii");
                bone["eponyms"] = new System.Text.Json.Nodes.JsonArray();
                bone["say"] = "HYOO-mer-us";
                bone["sources"] = new System.Text.Json.Nodes.JsonArray("TA2");
            }
            File.WriteAllText(Path.Combine(folder, "bones.json"), bonesFile.ToJsonString());
            File.WriteAllText(Path.Combine(folder, "landmarks.json"), """
                {
                  "landmarks": [
                    { "id": "humerus.greater_tubercle", "bone": "humerus", "ta2": "1173", "latin": "Tuberculum majus", "en": "Greater tubercle",
                      "synonyms": [], "eponyms": [], "everyday": [], "marking": "tubercle", "mark": "area", "order": 3, "study": true, "core": true,
                      "note": "Where supraspinatus, infraspinatus and teres minor attach.", "sources": ["TA2"], "say": "GRAY-ter TOO-ber-kul" },
                    { "id": "humerus.intertubercular_sulcus", "bone": "humerus", "latin": "Sulcus intertubercularis", "en": "Intertubercular sulcus",
                      "enUs": "Intertubercular groove", "synonyms": ["Bicipital groove"], "marking": "sulcus", "mark": "line", "order": 5, "study": false }
                  ]
                }
                """);
            LoadResult result = PackLoader.Load(folder);
            ContentPack? read = result.Pack;
            Landmark? greater = read?.LandmarkById("humerus.greater_tubercle");
            Landmark? sulcus = read?.LandmarkById("humerus.intertubercular_sulcus");
            Bone? humerus = read?.BoneById("humerus_l");
            Check($"catalogue: landmarks.json is read with every field (id, bone, TA2, Latin, English, US English, synonyms, marking, mark, order, study, core, note, sources, how it is said){(result.HasErrors ? ": " + string.Join("; ", result.Issues.Select(i => i.Message)) : "")}",
                !result.HasErrors && greater != null && sulcus != null && greater.Bone == "humerus" && greater.Ta2 == "1173" && greater.Latin == "Tuberculum majus"
                && greater.En == "Greater tubercle" && greater.Marking == "tubercle" && greater.Mark == "area" && greater.Order == 3 && greater.Study && greater.Core
                && greater.Note.StartsWith("Where supraspinatus") && greater.Sources.SequenceEqual(new[] { "TA2" }) && greater.Say == "GRAY-ter TOO-ber-kul"
                && sulcus.EnUs == "Intertubercular groove" && sulcus.Synonyms.SequenceEqual(new[] { "Bicipital groove" }) && !sulcus.Study && !sulcus.Core);
            Check("catalogue: bones.json's new fields are read (TA2 number, US English, synonyms, Latin synonyms, eponyms, how it is said, sources); a bone without them has none",
                humerus != null && humerus.Ta2 == "1170" && humerus.EnUs == "Humerus" && humerus.Synonyms.SequenceEqual(new[] { "Arm bone" })
                && humerus.LatinSynonyms.SequenceEqual(new[] { "Os brachii" }) && humerus.Say == "HYOO-mer-us"
                && humerus.Sources.SequenceEqual(new[] { "TA2" }) && read!.BoneById("humerus_r")!.Synonyms.Count == 0 && read.BoneById("humerus_r")!.LatinSynonyms.Count == 0
                && read.BoneById("humerus_r")!.Ta2 == "");
            Check("catalogue: a bone's landmarks are those of the bone without its side, in their order round it, for either side",
                read != null && read.LandmarksOf(read.BoneById("humerus_l")!).Select(l => l.Id).SequenceEqual(new[] { "humerus.greater_tubercle", "humerus.intertubercular_sulcus" })
                && read.LandmarksOf(read.BoneById("humerus_r")!).Count == 2 && read.LandmarksOf(read.BoneById("femur_l")!).Count == 0);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    }

    private static void Validating(ContentPack pack)
    {
        static List<string> Problems(ContentPack checkedPack, IssueSeverity severity, string file) =>
            PackValidator.Validate(checkedPack).Where(i => i.Severity == severity && i.File == file).Select(i => i.Message).ToList();

        Check("catalogue: the pack's own bones.json and landmarks.json pass the catalogue's rules",
            Problems(pack, IssueSeverity.Error, "landmarks.json").Count == 0 && Problems(pack, IssueSeverity.Error, "bones.json").Count == 0);
        List<string> landmarkWarnings = Problems(pack, IssueSeverity.Warning, "landmarks.json");
        Check($"catalogue: the pack's own landmarks.json draws no warning either (a set of fewer than two bones, a name hard to say){(landmarkWarnings.Count > 0 ? ": " + string.Join("; ", landmarkWarnings) : "")}",
            landmarkWarnings.Count == 0);
        Check("catalogue: a good landmark passes", Problems(With(pack, new[] { GreaterTubercle, LesserTubercle }), IssueSeverity.Error, "landmarks.json").Count == 0);
        BonesOwnNames(pack);

        (Landmark Bad, string Says)[] bad =
        {
            (new Landmark { Id = "humerus_l.greater_tubercle", Bone = "humerus_l", En = "Greater tubercle" }, "without its side"),
            (new Landmark { Id = "greater_tubercle", Bone = "humerus", En = "Greater tubercle" }, "must be its bone, a dot"),
            (new Landmark { Id = "femur.greater_tubercle", Bone = "humerus", En = "Greater tubercle" }, "must be its bone, a dot"),
            (new Landmark { Id = "humerus.greater_tubercle", Bone = "humerus", En = " " }, "no English name"),
            (new Landmark { Id = "humerus.greater_tubercle", Bone = "humerus", En = "Greater tubercle", Ta2 = "A12" }, "not a number"),
            (new Landmark { Id = "humerus.greater_tubercle", Bone = "humerus", En = "Greater tubercle", Marking = "lump" }, "not a kind of marking"),
            (new Landmark { Id = "humerus.greater_tubercle", Bone = "humerus", En = "Greater tubercle", Mark = "dot" }, "point, line, area or brush"),
            (new Landmark { Id = "humerus.greater_tubercle", Bone = "humerus", En = "Greater tubercle", Synonyms = new() { "" } }, "an empty name"),
        };
        List<string> missed = new();
        foreach ((Landmark landmark, string says) in bad)
            if (!Problems(With(pack, new[] { landmark }), IssueSeverity.Error, "landmarks.json").Any(m => m.Contains(says))) missed.Add($"{landmark.Id} ({says})");
        Check($"catalogue: the validator refuses a landmark on a bone with its side, a badly formed id, no English name, a TA2 number that is not one, an unknown marking or mark, an empty name{(missed.Count > 0 ? "; missed: " + string.Join(", ", missed) : "")}",
            missed.Count == 0);
        Landmark twin = new() { Id = "humerus.big_tubercle", Bone = "humerus", En = "Big tubercle", Synonyms = new() { "Greater Tubercle" } };
        Check("catalogue: two landmarks of one bone may not share a form of their names (tidied as answers are)",
            Problems(With(pack, new[] { GreaterTubercle, twin }), IssueSeverity.Error, "landmarks.json").Any(m => m.Contains("share the name 'greatertubercle'")));
        Check("catalogue: two landmarks with one name on different bones are fine (the greater tubercle of the humerus and of a rib, say)",
            Problems(With(pack, new[] { GreaterTubercle, new Landmark { Id = "femur.greater_tubercle", Bone = "femur", En = "Greater tubercle" } }), IssueSeverity.Error, "landmarks.json").Count == 0);
        List<Bone> bones = pack.Bones.Select(b => b.Id == "femur_l" ? Copy(b, everyday: new() { "collar bone" }) : b).ToList();
        Check("catalogue: an everyday name given to two different bones is warned about (typed, it would name neither)",
            Problems(With(pack, Array.Empty<Landmark>(), bones), IssueSeverity.Warning, "bones.json").Any(m => m.Contains("'collar'") && m.Contains("clavicle") && m.Contains("femur")));
    }

    /// <summary>The bones' own names from TA2 in the pack's bones.json (D-253): numbers, English and Latin synonyms, and no name given to two bones.</summary>
    private static void BonesOwnNames(ContentPack pack)
    {
        List<string> warnings = PackValidator.Validate(pack).Where(i => i.Severity == IssueSeverity.Warning && i.File == "bones.json").Select(i => i.Message).ToList();
        Check($"catalogue: the pack's own bones.json draws no warning (a name given to two bones, a name hard to say){(warnings.Count > 0 ? ": " + string.Join("; ", warnings) : "")}",
            warnings.Count == 0);
        Bone humerus = pack.BoneById("humerus_l")!, other = pack.BoneById("humerus_r")!, atlas = pack.BoneById("c1_atlas")!, c7 = pack.BoneById("c7")!, c5 = pack.BoneById("c5")!;
        Bone canine = pack.BoneById("tooth_13")!, rib = pack.BoneById("rib_1_l")!;
        Check("catalogue: a bone has TA2's number for its own term, the same on both sides, with TA2 among its sources; a numbered bone TA2 names by itself has one too, one it does not has none",
            humerus.Ta2 == "1180" && other.Ta2 == "1180" && humerus.Sources.Contains("TA2") && atlas.Ta2 == "1038" && c7.Ta2 == "1057" && rib.Ta2 == "1107"
            && c5.Ta2 == "" && c5.Sources.Count == 0 && pack.Bones.Count(b => b.Ta2.Length > 0 && b.Kind == BoneKind.Bone) == 91);
        Check("catalogue: a tooth has its number only: one name of TA2 covers several teeth",
            canine.Ta2 == "907" && canine.Synonyms.Count == 0 && canine.LatinSynonyms.Count == 0 && pack.Bones.Count(b => b.Kind == BoneKind.Tooth && b.Ta2.Length > 0) == 8);
        Check("catalogue: the other names TA2 gives a bone are its synonyms, English and Latin apart, the same on both sides; none repeats its name or an everyday name",
            humerus.Synonyms.SequenceEqual(new[] { "Humeral bone" }) && humerus.LatinSynonyms.SequenceEqual(new[] { "Os humeri", "Os brachii" })
            && other.Synonyms.SequenceEqual(humerus.Synonyms) && other.LatinSynonyms.SequenceEqual(humerus.LatinSynonyms)
            && atlas.Synonyms.SequenceEqual(new[] { "Atlas", "Vertebra C1" }) && c7.Synonyms.Contains("Vertebra prominens") && c7.LatinSynonyms.Contains("Vertebra prominens")
            && pack.BoneById("femur_l")!.Synonyms.SequenceEqual(new[] { "Femoral bone" }) && pack.BoneById("femur_l")!.LatinSynonyms.SequenceEqual(new[] { "Os femoris" })
            && pack.Bones.All(b => b.Synonyms.All(s => AnswerMatcher.Tidy(s).Compact != AnswerMatcher.Tidy(pack.BoneName(b)).Compact
                                                       && b.Everyday.All(e => AnswerMatcher.Tidy(e).Compact != AnswerMatcher.Tidy(s).Compact))));
        Check("catalogue: a bone's English synonym is a right answer when English or either is asked, its Latin synonym when Latin or either is; neither in the other",
            AnswerMatcher.Judge("humeral bone", "humerus", StudyNames.Bones(pack, NameForms.English), Spelling.Exact).Accepted
            && AnswerMatcher.Judge("humeral bone", "humerus", StudyNames.Bones(pack, NameForms.Either), Spelling.Exact).Accepted
            && !AnswerMatcher.Judge("humeral bone", "humerus", StudyNames.Bones(pack, NameForms.Latin), Spelling.Exact).Accepted
            && AnswerMatcher.Judge("os brachii", "humerus", StudyNames.Bones(pack, NameForms.Latin), Spelling.Exact).Accepted
            && AnswerMatcher.Judge("os brachii", "humerus", StudyNames.Bones(pack, NameForms.Either), Spelling.Exact).Accepted
            && !AnswerMatcher.Judge("os brachii", "humerus", StudyNames.Bones(pack, NameForms.English), Spelling.Exact).Accepted
            && AnswerMatcher.Judge("atlas", "c1_atlas", StudyNames.Bones(pack, NameForms.English), Spelling.Exact).Accepted
            && AnswerMatcher.Judge("astragalus", "talus", StudyNames.Bones(pack, NameForms.English), Spelling.Exact).Accepted
            && StudyNames.Bones(pack, NameForms.Latin).First(e => e.Id == "humerus").Forms[0] == "Humerus");
        List<Bone> twice = pack.Bones.Select(b => b.Id == "femur_l" ? CopyWithLatin(b, new() { "Os brachii" }) : b).ToList();
        Check("catalogue: a Latin synonym given to two different bones is warned about, as an English one is",
            PackValidator.Validate(With(pack, Array.Empty<Landmark>(), twice)).Any(i => i.Severity == IssueSeverity.Warning && i.File == "bones.json"
                && i.Message.Contains("'osbrachii'") && i.Message.Contains("humerus") && i.Message.Contains("femur")));
    }

    private static Bone CopyWithLatin(Bone b, List<string> latinSynonyms) => new()
    {
        Id = b.Id, Kind = b.Kind, Side = b.Side, Latin = b.Latin, Groups = b.Groups, Attributes = b.Attributes, Everyday = b.Everyday, Ta2 = b.Ta2,
        Synonyms = b.Synonyms, LatinSynonyms = latinSynonyms, Sources = b.Sources,
    };

    private static Bone Copy(Bone b, List<string> everyday) => new()
    {
        Id = b.Id, Kind = b.Kind, Side = b.Side, Latin = b.Latin, Groups = b.Groups, Attributes = b.Attributes, Everyday = everyday,
    };

    private static void Mapping(ContentPack pack)
    {
        ContentPack withLandmarks = With(pack, new[] { GreaterTubercle, LesserTubercle });
        Bone left = withLandmarks.BoneById("humerus_l")!, right = withLandmarks.BoneById("humerus_r")!;
        Check("catalogue: a feature's name maps to its landmark when it is one of the landmark's names, tidied as answers are (case, Latin); otherwise to none",
            StudyNames.LandmarkOf(withLandmarks, left, "Greater Tubercle") == "humerus.greater_tubercle"
            && StudyNames.LandmarkOf(withLandmarks, right, "tuberculum majus") == "humerus.greater_tubercle"
            && StudyNames.LandmarkOf(withLandmarks, left, "Deltoid tuberosity") == "" && StudyNames.LandmarkOf(withLandmarks, left, "  ") == ""
            && StudyNames.LandmarkOf(withLandmarks, withLandmarks.BoneById("femur_l")!, "Greater tubercle") == "");
        Check("catalogue: a bone's landmarks as answers, with every form of their names",
            StudyNames.Landmarks(withLandmarks, left).Select(e => e.Id).SequenceEqual(new[] { "humerus.greater_tubercle", "humerus.lesser_tubercle" })
            && AnswerMatcher.Judge("tuberculum minus", "humerus.lesser_tubercle", StudyNames.Landmarks(withLandmarks, left), Spelling.Close).Accepted
            && AnswerMatcher.Judge("lesser tubercle", "humerus.greater_tubercle", StudyNames.Landmarks(withLandmarks, left), Spelling.Loose).Verdict == AnswerVerdict.OtherName);

        static Annotation Feature(string id, string name) => new() { Id = id, Name = name, Kind = AnnotationKind.Point, Study = true, Start = new double[] { 0, 0, 0 } };
        StudyScan[] scans =
        {
            new() { Specimen = new Specimen { Id = "h_left", Bone = "humerus_l" }, Bone = left, Features = new[] { Feature("a1", "Greater tubercle"), Feature("a2", "Deltoid tuberosity") } },
            new() { Specimen = new Specimen { Id = "h_right", Bone = "humerus_r" }, Bone = right, Features = new[] { Feature("b1", "Tuberculum majus"), Feature("b2", "Deltoid tuberosity") } },
        };
        List<Question> session = StudyBuilder.Build(withLandmarks, scans, new StudyOptions { Length = 0, Sides = false, NameBones = false }, new Random(2));
        Check($"catalogue: a feature named as a landmark is asked and kept as that landmark on either side, whatever form of its name it carries; one not in the catalogue as the person's own ({string.Join(", ", session.Select(q => q.Key))})",
            session.Count == 4 && session.Any(q => q.Key == "landmark:humerus.greater_tubercle:name") && session.Any(q => q.Key == "landmark:humerus.greater_tubercle:find")
            && session.Any(q => q.Key == "own:humerus:deltoid_tuberosity:name") && session.Any(q => q.Key == "own:humerus:deltoid_tuberosity:find"));
    }

    // ---- Landmarks shared by numbered bones: sets (D-246) ---------------------------------------

    private static ContentPack WithSets(ContentPack pack, IEnumerable<LandmarkSet> sets, IEnumerable<Landmark> landmarks) =>
        new(pack.Directory, pack.Info, pack.Bones, pack.Groups, pack.Specimens, landmarks.ToList(), pack.Joints, pack.Strings, sets.ToList());

    private static readonly LandmarkSet Vertebrae = new()
    {
        Id = "vertebra", En = "Vertebra", Latin = "Vertebra", Ta2 = "1011",
        Bones = new() { "c2_axis", "c3", "c4", "c5", "c6", "c7", "t1", "t2", "t3", "t4", "t5", "t6", "t7", "t8", "t9", "t10", "t11", "t12", "l1", "l2", "l3", "l4", "l5" },
    };

    private static readonly LandmarkSet Ribs = new()
    {
        Id = "rib", En = "Rib", Latin = "Costa", Ta2 = "1118",
        Bones = new() { "rib_1", "rib_2", "rib_3", "rib_4", "rib_5", "rib_6", "rib_7", "rib_8", "rib_9", "rib_10", "rib_11", "rib_12" },
    };

    private static readonly Landmark Spinous = new()
    {
        Id = "vertebra.spinous_process", Bone = "vertebra", Ta2 = "1023", Latin = "Processus spinosus", En = "Spinous process", LatinSynonyms = new() { "Processus spinalis" },
        Marking = "process", Mark = "area", Order = 120,
    };

    private static readonly Landmark Tubercle = new()
    {
        Id = "rib.tubercle_of_rib", Bone = "rib", Ta2 = "1125", Latin = "Tuberculum costae", En = "Tubercle of rib", Synonyms = new() { "Tubercle" },
        Marking = "tubercle", Mark = "area", Order = 60, Except = new() { "rib_11", "rib_12" },
    };

    private static void SharedBySets(ContentPack pack)
    {
        static List<string> Errors(ContentPack checkedPack) =>
            PackValidator.Validate(checkedPack).Where(i => i.Severity == IssueSeverity.Error && i.File == "landmarks.json").Select(i => i.Message).ToList();

        // Read from the files: a set, a landmark held by it, one left out of two of its bones, and Latin synonyms.
        string folder = Path.Combine(Path.GetTempPath(), "bones-catalogue-sets-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "pack.json", "groups.json", "bones.json" }) File.Copy(Path.Combine(pack.Directory, file), Path.Combine(folder, file));
            CopyFolder(Path.Combine(pack.Directory, "strings"), Path.Combine(folder, "strings"));
            File.WriteAllText(Path.Combine(folder, "landmarks.json"), """
                {
                  "sets": [
                    { "id": "rib", "en": "Rib", "latin": "Costa", "ta2": "1118", "bones": ["rib_1", "rib_2", "rib_3", "rib_4", "rib_5", "rib_6", "rib_7", "rib_8", "rib_9", "rib_10", "rib_11", "rib_12"],
                      "note": "Every rib." }
                  ],
                  "landmarks": [
                    { "id": "rib.head_of_rib", "bone": "rib", "ta2": "1119", "latin": "Caput costae", "latinSynonyms": ["Capitulum costae"], "en": "Head of rib", "order": 10 },
                    { "id": "rib.tubercle_of_rib", "bone": "rib", "ta2": "1125", "latin": "Tuberculum costae", "en": "Tubercle of rib", "order": 60, "except": ["rib_11", "rib_12"] },
                    { "id": "rib_2.tuberosity_for_serratus_anterior", "bone": "rib_2", "ta2": "1112", "latin": "Tuberositas musculi serrati anterioris", "en": "Tuberosity for serratus anterior", "order": 200 }
                  ]
                }
                """);
            LoadResult result = PackLoader.Load(folder);
            ContentPack? read = result.Pack;
            LandmarkSet? ribs = read?.LandmarkSetById("rib");
            Landmark? head = read?.LandmarkById("rib.head_of_rib");
            Check($"catalogue sets: landmarks.json's sets are read (id, English, Latin, TA2, bones, note), and a landmark's Latin synonyms and the bones it leaves out{(result.HasErrors ? ": " + string.Join("; ", result.Issues.Select(i => i.ToString())) : "")}",
                !result.HasErrors && ribs != null && ribs.En == "Rib" && ribs.Latin == "Costa" && ribs.Ta2 == "1118" && ribs.Bones.Count == 12 && ribs.Note == "Every rib."
                && head != null && head.LatinSynonyms.SequenceEqual(new[] { "Capitulum costae" })
                && read!.LandmarkById("rib.tubercle_of_rib")!.Except.SequenceEqual(new[] { "rib_11", "rib_12" }));
            Check("catalogue sets: a bone's landmarks are its own and its sets', in their order, less those it is left out of; either side",
                read != null
                && read.LandmarksOf(read.BoneById("rib_2_l")!).Select(l => l.Id).SequenceEqual(new[] { "rib.head_of_rib", "rib.tubercle_of_rib", "rib_2.tuberosity_for_serratus_anterior" })
                && read.LandmarksOf(read.BoneById("rib_2_r")!).Count == 3
                && read.LandmarksOf(read.BoneById("rib_12_l")!).Select(l => l.Id).SequenceEqual(new[] { "rib.head_of_rib" })
                && read.LandmarksOf(read.BoneById("rib_5_r")!).Select(l => l.Id).SequenceEqual(new[] { "rib.head_of_rib", "rib.tubercle_of_rib" })
                && read.LandmarksOf(read.BoneById("humerus_l")!).Count == 0 && read.SetsOf("rib_7").Single().Id == "rib" && !read.SetsOf("humerus").Any());
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }

        ContentPack good = WithSets(pack, new[] { Vertebrae, Ribs }, new[] { Spinous, Tubercle });
        Check($"catalogue sets: good sets and their landmarks pass ({string.Join("; ", Errors(good))})", Errors(good).Count == 0);
        Check("catalogue sets: a pack made without sets has none, and its landmarks are as before",
            With(pack, new[] { GreaterTubercle }).LandmarkSets.Count == 0 && With(pack, new[] { GreaterTubercle }).LandmarksOf(pack.BoneById("humerus_l")!).Count == 1);

        (LandmarkSet[] Sets, Landmark[] Landmarks, string Says)[] bad =
        {
            (new[] { new LandmarkSet { Id = "humerus", En = "Humerus", Bones = new() { "t1", "t2" } } }, Array.Empty<Landmark>(), "has the id of a bone"),
            (new[] { new LandmarkSet { Id = "Rib set", En = "Rib", Bones = new() { "rib_1", "rib_2" } } }, Array.Empty<Landmark>(), "must be lower-case letters"),
            (new[] { new LandmarkSet { Id = "rib", En = "Rib", Bones = new() { "rib_1_l", "rib_2" } } }, Array.Empty<Landmark>(), "names bone 'rib_1_l', which does not exist"),
            (new[] { new LandmarkSet { Id = "rib", En = "Rib", Bones = new() { "rib_1", "rib_1", "rib_2" } } }, Array.Empty<Landmark>(), "more than once"),
            (new[] { Ribs, Ribs }, Array.Empty<Landmark>(), "set 'rib' appears more than once"),
            (new[] { new LandmarkSet { Id = "rib", En = " ", Bones = new() { "rib_1", "rib_2" } } }, Array.Empty<Landmark>(), "has no English name"),
            (new[] { Ribs }, new[] { new Landmark { Id = "vertebra.spinous_process", Bone = "vertebra", En = "Spinous process" } }, "which does not exist"),
            (new[] { Ribs }, new[] { new Landmark { Id = "humerus.head", Bone = "humerus", En = "Head", Except = new() { "humerus" } } }, "only a set's landmark may do"),
            (new[] { Ribs }, new[] { new Landmark { Id = "rib.tubercle", Bone = "rib", En = "Tubercle", Except = new() { "t5" } } }, "not one of the set's bones"),
            (new[] { Ribs }, new[] { new Landmark { Id = "rib.tubercle", Bone = "rib", En = "Tubercle", Except = Ribs.Bones } }, "leaves out every bone"),
            (new[] { Vertebrae }, new[] { new Landmark { Id = "vertebra.spinous_process", Bone = "vertebra", En = "Spinous process", LatinSynonyms = new() { " " } } }, "an empty name"),
            (new[] { Vertebrae }, new[] { Spinous, new Landmark { Id = "t5.spine", Bone = "t5", En = "Spine", LatinSynonyms = new() { "processus spinalis" } } }, "share the name 'processusspinalis'"),
        };
        List<string> missed = new();
        foreach ((LandmarkSet[] sets, Landmark[] landmarks, string says) in bad)
            if (!Errors(WithSets(pack, sets, landmarks)).Any(m => m.Contains(says))) missed.Add(says);
        Check($"catalogue sets: the validator refuses a set with a bone's id, a badly formed id, a bone with its side or unknown, a bone twice, a set twice, no English name; a landmark on no bone or set, leaving out bones of no set, of another set or all of them, an empty Latin synonym, and a name shared between a set's landmark and a bone's own{(missed.Count > 0 ? "; missed: " + string.Join(", ", missed) : "")}",
            missed.Count == 0);
        Check("catalogue sets: a name shared by a set's landmark and a bone's own is told once, not once for each bone of the set",
            Errors(WithSets(pack, new[] { Vertebrae }, new[] { Spinous, new Landmark { Id = "vertebra.spine", Bone = "vertebra", En = "Spine", Synonyms = new() { "Spinous process" } } })).Count(m => m.Contains("share the name")) == 1);
        Check("catalogue sets: a set of one bone is warned about",
            PackValidator.Validate(WithSets(pack, new[] { new LandmarkSet { Id = "first_rib", En = "First rib", Bones = new() { "rib_1" } } }, Array.Empty<Landmark>()))
                .Any(i => i.Severity == IssueSeverity.Warning && i.Message.Contains("fewer than two bones")));

        // Asked and kept as one landmark on every bone of the set; Latin synonyms right when Latin is asked.
        ContentPack shared = WithSets(pack, new[] { Vertebrae, Ribs }, new[] { Spinous, Tubercle });
        Bone t5 = shared.BoneById("t5")!, l3 = shared.BoneById("l3")!, atlas = shared.BoneById("c1_atlas")!;
        Check("catalogue sets: a feature named as a set's landmark maps to it on every bone of the set, and to nothing on a bone outside it",
            StudyNames.LandmarkOf(shared, t5, "Spinous Process") == "vertebra.spinous_process" && StudyNames.LandmarkOf(shared, l3, "processus spinosus") == "vertebra.spinous_process"
            && StudyNames.LandmarkOf(shared, atlas, "Spinous process") == "" && StudyNames.LandmarkOf(shared, shared.BoneById("rib_11_l")!, "Tubercle of rib") == ""
            && StudyNames.LandmarkOf(shared, shared.BoneById("rib_4_r")!, "tubercle") == "rib.tubercle_of_rib");
        Check("catalogue sets: Latin synonyms are right answers when Latin or either is asked, and not when English is",
            AnswerMatcher.Judge("processus spinalis", "vertebra.spinous_process", StudyNames.Landmarks(shared, t5, NameForms.Latin), Spelling.Exact).Accepted
            && AnswerMatcher.Judge("processus spinalis", "vertebra.spinous_process", StudyNames.Landmarks(shared, t5, NameForms.Either), Spelling.Exact).Accepted
            && !AnswerMatcher.Judge("processus spinalis", "vertebra.spinous_process", StudyNames.Landmarks(shared, t5, NameForms.English), Spelling.Exact).Accepted
            && StudyNames.Landmarks(shared, t5, NameForms.Latin).Single().Forms[0] == "Processus spinosus");

        static Annotation Feature(string id, string name) => new() { Id = id, Name = name, Kind = AnnotationKind.Point, Study = true, Start = new double[] { 0, 0, 0 } };
        StudyScan[] scans =
        {
            new() { Specimen = new Specimen { Id = "v_t5", Bone = "t5" }, Bone = t5, Features = new[] { Feature("a1", "Spinous process") } },
            new() { Specimen = new Specimen { Id = "v_l3", Bone = "l3" }, Bone = l3, Features = new[] { Feature("b1", "processus spinosus") } },
        };
        List<Question> session = StudyBuilder.Build(shared, scans, new StudyOptions { Length = 0, Sides = false, NameBones = false }, new Random(3));
        Check($"catalogue sets: the spinous process marked on T5 and on L3 is asked and kept as one landmark ({string.Join(", ", session.Select(q => q.Key).Distinct())})",
            session.Count > 0 && session.All(q => q.Key.StartsWith("landmark:vertebra.spinous_process:", StringComparison.Ordinal)));
    }
}
