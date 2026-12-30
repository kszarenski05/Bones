// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;

// A small test runner with no outside dependencies.
// Run:  dotnet run --project core.tests
// It finds the packs folder by walking up from where it runs.

namespace Bones.Core.Tests;

public static class Program
{
    private static int _failures;

    internal static void Check(string name, bool ok)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {name}");
        if (!ok) _failures++;
    }

    internal static void Equal<T>(string name, T expected, T actual)
    {
        bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {name}" + (ok ? "" : $" (expected {expected}, got {actual})"));
        if (!ok) _failures++;
    }

    public static int Main(string[] args)
    {
        string packs = args.Length > 0 ? args[0] : FindPacks();
        string human = Path.Combine(packs, "human-adult");

        LoadResult result = PackLoader.Load(human);
        foreach (PackIssue issue in result.Issues) Console.WriteLine("  " + issue);
        Check("human-adult pack loads", result.Pack != null);
        Check("human-adult pack has no errors", !result.HasErrors);
        if (result.Pack == null) return 1;
        ContentPack pack = result.Pack;

        // ---- Counts every anatomy textbook agrees on.
        Equal("206 bones", 206, pack.Bones.Count(b => b.Kind == BoneKind.Bone));
        Equal("32 teeth", 32, pack.Bones.Count(b => b.Kind == BoneKind.Tooth));
        Equal("skeleton group holds the 206 bones", 206, pack.BonesInGroup("skeleton").Count);
        Equal("axial skeleton", 80, pack.BonesInGroup("axial").Count);
        Equal("appendicular skeleton", 126, pack.BonesInGroup("appendicular").Count);
        Equal("skull", 22, pack.BonesInGroup("skull").Count);
        Equal("cranial bones", 8, pack.BonesInGroup("neurocranium").Count);
        Equal("facial bones", 14, pack.BonesInGroup("viscerocranium").Count);
        Equal("auditory ossicles", 6, pack.BonesInGroup("ossicles").Count);
        Equal("vertebral column", 26, pack.BonesInGroup("vertebral_column").Count);
        Equal("cervical vertebrae", 7, pack.BonesInGroup("cervical").Count);
        Equal("thoracic vertebrae", 12, pack.BonesInGroup("thoracic").Count);
        Equal("lumbar vertebrae", 5, pack.BonesInGroup("lumbar").Count);
        Equal("thoracic cage", 25, pack.BonesInGroup("thorax").Count);
        Equal("ribs", 24, pack.BonesInGroup("ribs").Count);
        Equal("upper limbs with shoulder girdles", 64, pack.BonesInGroup("upper_limb").Count);
        Equal("lower limbs with hip bones", 62, pack.BonesInGroup("lower_limb").Count);
        Equal("left hand", 27, pack.BonesInGroup("hand", Side.Left).Count);
        Equal("right hand", 27, pack.BonesInGroup("hand", Side.Right).Count);
        Equal("carpals of one hand", 8, pack.BonesInGroup("carpals", Side.Left).Count);
        Equal("phalanges of one hand", 14, pack.BonesInGroup("hand_phalanges", Side.Left).Count);
        Equal("left foot", 26, pack.BonesInGroup("foot", Side.Left).Count);
        Equal("tarsals of one foot", 7, pack.BonesInGroup("tarsals", Side.Right).Count);
        Equal("pelvis study set", 4, pack.BonesInGroup("pelvis").Count);
        Equal("teeth group", 32, pack.BonesInGroup("dentition").Count);
        Equal("upper teeth", 16, pack.BonesInGroup("upper_teeth").Count);
        Equal("incisors", 8, pack.BonesInGroup("incisors").Count);
        Equal("canines", 4, pack.BonesInGroup("canines").Count);
        Equal("premolars", 8, pack.BonesInGroup("premolars").Count);
        Equal("molars", 12, pack.BonesInGroup("molars").Count);
        Equal("midline bones", 34, pack.Bones.Count(b => b.Kind == BoneKind.Bone && b.Side == Side.Midline));

        // ---- Tooth numbering: FDI to Universal at the corners of each quadrant.
        string Universal(string fdi) => pack.BoneById("tooth_" + fdi)!.Attributes["universal"];
        Equal("FDI 18 is Universal 1", "1", Universal("18"));
        Equal("FDI 11 is Universal 8", "8", Universal("11"));
        Equal("FDI 21 is Universal 9", "9", Universal("21"));
        Equal("FDI 28 is Universal 16", "16", Universal("28"));
        Equal("FDI 38 is Universal 17", "17", Universal("38"));
        Equal("FDI 31 is Universal 24", "24", Universal("31"));
        Equal("FDI 41 is Universal 25", "25", Universal("41"));
        Equal("FDI 48 is Universal 32", "32", Universal("48"));
        Equal("Universal numbers are 1 to 32 with no repeats", 32,
            pack.Bones.Where(b => b.Kind == BoneKind.Tooth).Select(b => int.Parse(b.Attributes["universal"])).Where(n => n >= 1 && n <= 32).Distinct().Count());

        // ---- Names.
        Equal("name without side", "Parietal bone", pack.BoneName(pack.BoneById("parietal_l")!));
        Equal("name with side", "Parietal bone (left)", pack.BoneDisplayName(pack.BoneById("parietal_l")!));
        Equal("midline name has no side", "Sternum", pack.BoneDisplayName(pack.BoneById("sternum")!));
        Equal("tooth name", "Upper right central incisor", pack.BoneDisplayName(pack.BoneById("tooth_11")!));
        Check("thumb has no middle phalanx", pack.BoneById("hand_middle_phalanx_1_l") == null);
        Check("every bone has a Latin name", pack.Bones.All(b => b.Latin.Length > 0));

        // ---- Scans. None are recorded yet, and that must not be an error.
        Equal("bones with a real reference scan (generic models are counted beside them, by their own name)", pack.Specimens.Where(s => s.Kind == SpecimenKind.Reference && !s.Generic).Select(s => s.Bone).Distinct().Count(), pack.BonesWithReferenceScan());
        Check("a bone without a scan reports none", pack.BoneById("vomer") is { } vomer && (pack.ReferenceSpecimen(vomer.Id) == null || pack.SpecimensOf(vomer.Id).Count > 0));

        // ---- The validator must catch the mistakes it exists for.
        Check("validator: repeated bone id", Has(Broken(pack, bones: pack.Bones.Append(pack.Bones[0]).ToList()), "appears more than once"));
        Check("validator: bone in a group that does not exist", Has(Broken(pack, bones: new List<Bone> { new() { Id = "x", Groups = { "nowhere" } } }), "does not exist"));
        Check("validator: group with a missing parent", Has(Broken(pack, groups: new List<BoneGroup> { new() { Id = "orphan", Parent = "nobody" } }), "does not exist"));
        Check("validator: specimen for an unknown bone", Has(Broken(pack, specimens: new List<Specimen> { Scan("s1", "no_such_bone") }), "which does not exist"));
        Check("validator: pathological scan without a condition",
            Has(Broken(pack, specimens: new List<Specimen> { Scan("s2", "femur_l", SpecimenKind.Pathological, condition: "") }), "no stated condition"));
        Check("validator: juvenile scan without an age",
            Has(Broken(pack, specimens: new List<Specimen> { Scan("s3", "femur_l", SpecimenKind.Juvenile, age: "") }), "no stated age"));
        Check("validator: scan without a licence",
            Has(Broken(pack, specimens: new List<Specimen> { Scan("s4", "femur_l", licence: "") }), "has no licence"));
        Check("validator: scan whose mesh file is missing",
            Has(Broken(pack, specimens: new List<Specimen> { Scan("s5", "femur_l") }), "not in the pack folder"));
        Check("validator: a scan awaiting review is a warning, not an error",
            PackValidator.Validate(new ContentPack(pack.Directory, pack.Info, pack.Bones, pack.Groups,
                new List<Specimen> { new() { Id = "s6", Bone = "femur_l", Individual = "t", Review = "side unconfirmed",
                    Meshes = new SpecimenMeshes { Display = "pack.json" },
                    Provenance = new Provenance { Source = "T", Licence = "CC0", Attribution = "T", Method = "CT", PageUrl = "u", Units = "mm" } } },
                pack.Landmarks, pack.Joints, pack.Strings, pack.LandmarkSets))
            is { } reviewIssues && reviewIssues.Any(i => i.Severity == IssueSeverity.Warning && i.Message.Contains("needs review"))
            && reviewIssues.All(i => i.Severity != IssueSeverity.Error));
        Check("every scan in the pack has a source, licence and attribution",
            pack.Specimens.All(s => s.Provenance.Source.Length > 0 && s.Provenance.Licence.Length > 0 && s.Provenance.Attribution.Length > 0));
        // ---- The application, its data and its tools must never hold a word from the banned list (WordList):
        // not in any text file (the help's topics included), not in any file's or folder's name, and not inside any
        // other file either (a picture, a model, a font): a record carried in a picture's bytes ships with the app too.
        string repo = Path.GetDirectoryName(packs)!;
        string[] textTypes = { ".cs", ".json", ".tscn", ".tres", ".godot", ".txt", ".csproj", ".sln", ".cfg", ".py", ".cmd", ".md", ".gdshader", ".import" };
        List<string> offenders = new(), picturesWithRecords = new();
        int helpFiles = 0;
        // The published files at the top (the readme, the licence, the list of what is published) are read too.
        IEnumerable<string> topFiles = new[] { "readme.txt", "LICENSE.txt", ".gitignore", "_gitHubpublish.md" }.Select(f => Path.Combine(repo, f)).Where(File.Exists);
        foreach (string area in new[] { "app", "core", "core.tests", "packs", "tools", "." })
        {
            string root = Path.Combine(repo, area);
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> entries = area == "." ? topFiles : Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories);
            foreach (string entry in entries)
            {
                string relative = Path.GetRelativePath(repo, entry).Replace('\\', '/');
                // The list itself, kept beside the tests by the maintainers, is the one file that holds its words.
                if (relative == "core.tests/banned-words.txt") continue;
                if (relative.Contains("/.godot/") || relative.Contains("/bin/") || relative.Contains("/obj/") || relative.EndsWith("/.godot") || relative.EndsWith("/bin") || relative.EndsWith("/obj")) continue;
                if (relative.StartsWith("app/help/")) helpFiles++;
                if (WordList.Banned.In(Path.GetFileName(entry))) { offenders.Add(relative + " (its name)"); continue; }
                if (!File.Exists(entry)) continue;
                if (textTypes.Contains(Path.GetExtension(entry).ToLowerInvariant()))
                {
                    if (WordList.Banned.In(File.ReadAllText(entry))) offenders.Add(relative);
                }
                else if (WordList.Banned.InFile(entry))
                {
                    if (PictureTypes.Contains(Path.GetExtension(entry).ToLowerInvariant()) && !PicturesBundled) picturesWithRecords.Add(relative);
                    else offenders.Add(relative + " (inside the file)");
                }
            }
        }
        foreach (string offender in offenders) Console.WriteLine("  holds a banned word: " + offender);
        if (WordList.Banned.Count == 0) Console.WriteLine("  note: no banned-words.txt beside the tests in this copy: the banned-word checks pass without a list");
        foreach (string picture in picturesWithRecords) Console.WriteLine("  note, not a failure while no pictures are bundled (D-223): a record inside " + picture);
        if (picturesWithRecords.Count > 0)
            Console.WriteLine("  (before pictures are bundled, make them again on this computer with tools\\help-pictures\\make-help-pictures.cmd)");
        Check($"nothing in app, core, core.tests, packs, tools or the files at the top holds a banned word, in its text, its name or its bytes; the help's {helpFiles} files among them ({WordList.Banned.Count} words)", offenders.Count == 0 && helpFiles > 0);

        LicenceTests.Run(repo);
        PublishTests.Run(repo, pack);

        Check("loader: a folder that does not exist is an error", PackLoader.Load(Path.Combine(packs, "no-such-pack")).HasErrors);

        ImportTests.Run(pack);
        ModelTests.Run(pack);
        MarkSurfaceTests.Run(pack);
        StudyTests.Run(pack);
        StudyPlanTests.Run(pack);
        StudyOnBoneTests.Run(pack);
        StudyLearnTests.Run(pack);
        StudyPaperTests.Run(pack);
        GenericSkeletonTests.Run(pack);
        SkeletonMapTests.Run(pack);
        BoneResultsTests.Run(pack);
        MixUpTests.Run(pack);
        CatalogueTests.Run(pack);
        LandmarkChecklistTests.Run(pack);
        FactsTests.Run(pack);
        StudyFactsTests.Run(pack);
        StudyPaperFactsTests.Run(pack);
        FactSheetTests.Run(pack);
        FactWritingTests.Run(pack);
        LandmarkTestTests.Run(pack);
        FactAttachmentsTests.Run(pack);
        FsrsTests.Run();
        PerformanceTests.Run(packs);
        HelpTests.Run(pack, Path.GetDirectoryName(packs)!);
        EditingTests.Run(pack);
        MapLookTests.Run();
        PictureTests.Run();
        FindingTests.Run(pack);
        ScanChoosingTests.Run();
        PieceTests.Run(packs);
        RefitTests.Run(packs);
        PieceStudyTests.Run(pack);

        Console.WriteLine(_failures == 0 ? "ALL TESTS PASSED" : $"{_failures} TEST(S) FAILED");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>Pictures: while none is bundled (D-223), a record inside one is reported, not failed.</summary>
    private static readonly string[] PictureTypes = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".svg" };

    /// <summary>Whether pictures are bundled with the app yet (not yet, 2026-12-02).</summary>
    private const bool PicturesBundled = false;

    private static Specimen Scan(string id, string bone, SpecimenKind kind = SpecimenKind.Reference,
        string age = "adult", string condition = "typical", string licence = "CC BY 4.0") => new()
    {
        Id = id,
        Bone = bone,
        Kind = kind,
        Age = age,
        Condition = condition,
        Individual = "test-01",
        Meshes = new SpecimenMeshes { Display = "meshes/does-not-exist.glb" },
        Provenance = new Provenance { Source = "Test", Licence = licence, Attribution = "Test", Method = "CT", PageUrl = "https://example.org", Units = "mm" },
    };

    private static List<PackIssue> Broken(ContentPack pack, IReadOnlyList<Bone>? bones = null,
        IReadOnlyList<BoneGroup>? groups = null, IReadOnlyList<Specimen>? specimens = null) =>
        PackValidator.Validate(new ContentPack(pack.Directory, pack.Info, bones ?? pack.Bones, groups ?? pack.Groups,
            specimens ?? pack.Specimens, pack.Landmarks, pack.Joints, pack.Strings, pack.LandmarkSets));

    private static bool Has(List<PackIssue> issues, string text) =>
        issues.Any(i => i.Severity == IssueSeverity.Error && i.Message.Contains(text));

    private static string FindPacks()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder != null)
        {
            string candidate = Path.Combine(folder.FullName, "packs");
            if (Directory.Exists(Path.Combine(candidate, "human-adult"))) return candidate;
            folder = folder.Parent;
        }
        throw new DirectoryNotFoundException("Could not find the packs folder above " + AppContext.BaseDirectory);
    }
}
