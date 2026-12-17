// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Bones.Core;

/// <summary>
/// The kinds of fact about a bone or one of its landmarks (Stage 10, page
/// S7): what attaches there, what passes, what it meets, what can be felt
/// through the skin, what is at risk if it breaks, how it grows, what kind
/// of bone it is, and a note.
/// </summary>
public static class FactKinds
{
    /// <summary>A muscle or a ligament attaches here (its origin or its insertion).</summary>
    public const string Attaches = "attaches";
    /// <summary>A nerve, a vessel or a tendon passes here.</summary>
    public const string Passes = "passes";
    /// <summary>The bone meets another bone here, at a joint.</summary>
    public const string Meets = "meets";
    /// <summary>It can be felt through the skin.</summary>
    public const string Felt = "felt";
    /// <summary>What is at risk if it breaks here.</summary>
    public const string Breaks = "breaks";
    /// <summary>How it grows: its centres of ossification and when they appear and fuse.</summary>
    public const string Grows = "grows";
    /// <summary>What kind of bone it is: long, short, flat, irregular, sesamoid.</summary>
    public const string KindOfBone = "kind_of_bone";
    /// <summary>Anything else worth knowing.</summary>
    public const string Note = "note";

    /// <summary>Every kind, in the order the Facts part lists them.</summary>
    public static readonly string[] All = { Attaches, Passes, Meets, Felt, Breaks, Grows, KindOfBone, Note };

    /// <summary>The kind as a heading in the Facts part: "Attaches here", "If it breaks".</summary>
    public static string Heading(string kind) => kind switch
    {
        Attaches => "Attaches here",
        Passes => "Passes here",
        Meets => "Meets here",
        Felt => "Felt through the skin",
        Breaks => "If it breaks",
        Grows => "How it grows",
        KindOfBone => "What kind of bone",
        Note => "Note",
        _ => kind,
    };

    /// <summary>The kinds whose fact names something (<see cref="Fact.What"/>): the muscle or ligament, what passes, what is at risk, the kind of bone. A question from these facts is answered with those names.</summary>
    public static bool NamesWhat(string kind) => kind is Attaches or Passes or Breaks or KindOfBone;

    /// <summary>The kinds whose fact is its text alone.</summary>
    public static bool IsText(string kind) => kind is Felt or Grows or Note;

    /// <summary>What <see cref="Fact.What"/> holds for a kind, as a label in the window that writes a fact.</summary>
    public static string WhatLabel(string kind) => kind switch
    {
        Attaches => "What attaches (a muscle or a ligament)",
        Passes => "What passes (a nerve, a vessel, a tendon)",
        Breaks => "What is at risk",
        KindOfBone => "What kind of bone (long, short, flat, irregular, sesamoid)",
        _ => "",
    };
}

/// <summary>Whether a muscle attaches by its origin or its insertion. Neither said is an attachment of a ligament or a capsule, or one not told apart.</summary>
public static class FactRoles
{
    public const string Origin = "origin";
    public const string Insertion = "insertion";
    public static readonly string[] All = { "", Origin, Insertion };
}

/// <summary>Where a fact is drawn on the bone (attachments on the bone, S7-attach): on its landmark's marked area wherever that landmark is marked, on an area painted on one scan, or not drawn (listed only).</summary>
public static class FactDrawing
{
    public const string None = "";
    public const string OnLandmark = "landmark";
    public const string Painted = "painted";
    public static readonly string[] All = { None, OnLandmark, Painted };
}

/// <summary>
/// A fact about a bone, or about one of its landmarks (Stage 10, L-20 and
/// L-21; page S7 as answered, D-275). The collection's facts are written by
/// the team in author mode into the pack's facts.json, each with its source
/// and, when one has, the anatomist who checked it; a person's own are kept
/// on their computer with their marks, never in the collection. Left and
/// right share a bone's facts: a fact names the bone without its side.
/// </summary>
public sealed class Fact
{
    /// <summary>Its bone (or landmark), a dot, its kind and what it names: "humerus.greater_tubercle.attaches.supraspinatus". Given when it is first written.</summary>
    public string Id { get; set; } = "";
    /// <summary>
    /// The bone without its side ("humerus"), a tooth's or a midline bone's
    /// own id, or a set of bones that share landmarks ("vertebra"), as a
    /// landmark names its bone. A fact of a set holds for each of its bones.
    /// </summary>
    public string Bone { get; set; } = "";
    /// <summary>The landmark it is about ("humerus.greater_tubercle"); empty for a fact about the whole bone.</summary>
    public string Landmark { get; set; } = "";
    /// <summary>One of <see cref="FactKinds.All"/>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>What it names: the muscle or ligament that attaches, what passes, what is at risk if it breaks, the kind of bone.</summary>
    public string What { get; set; } = "";
    /// <summary>For an attachment: origin, insertion, or neither said (<see cref="FactRoles"/>).</summary>
    public string Role { get; set; } = "";
    /// <summary>For an attachment: where on the landmark or bone ("superior facet").</summary>
    public string Where { get; set; } = "";
    /// <summary>For a fact that the bone meets another: that bone, without its side ("scapula").</summary>
    public string Meets { get; set; } = "";
    /// <summary>For a fact that the bone meets another: the joint ("glenohumeral joint"), in words or by its id in joints.json.</summary>
    public string Joint { get; set; } = "";
    /// <summary>The fact in words, of any length. The whole fact for one that is felt, how it grows and a note.</summary>
    public string Text { get; set; } = "";
    /// <summary>Where it came from (a book and its edition, a paper). Needed for each of the collection's facts.</summary>
    public string Source { get; set; } = "";
    /// <summary>The anatomist who checked it, when one has (encouraged, not required: D-141).</summary>
    public string CheckedBy { get; set; } = "";
    /// <summary>When they checked it, "2026-12-09".</summary>
    public string CheckedOn { get; set; } = "";
    /// <summary>Where it is drawn on the bone (<see cref="FactDrawing"/>).</summary>
    public string Drawn { get; set; } = "";
    /// <summary>For a fact drawn on a painted area: the scan it is painted on.</summary>
    public string Scan { get; set; } = "";
    /// <summary>For a fact drawn on a painted area: the painted feature's id on that scan.</summary>
    public string Feature { get; set; } = "";
    /// <summary>For a person's own fact: ask me about it in study sessions.</summary>
    public bool Ask { get; set; }
    /// <summary>True for a person's own fact, read from their own file. Never written.</summary>
    [JsonIgnore]
    public bool Own { get; set; }

    public Fact Copy() => (Fact)MemberwiseClone();

    /// <summary>The fact as written to its file: the pieces with something in them, always in the same order; "ask" for a person's own only.</summary>
    public JsonObject ToJson(bool own)
    {
        JsonObject data = new();
        void Put(string key, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) data[key] = value.Trim();
        }
        Put("id", Id);
        Put("bone", Bone);
        Put("landmark", Landmark);
        Put("kind", Kind);
        Put("what", What);
        Put("role", Role);
        Put("where", Where);
        Put("meets", Meets);
        Put("joint", Joint);
        Put("text", Text);
        Put("source", Source);
        Put("checkedBy", CheckedBy);
        Put("checkedOn", CheckedOn);
        Put("drawn", Drawn);
        Put("scan", Scan);
        Put("feature", Feature);
        if (own) data["ask"] = Ask;
        return data;
    }

    /// <summary>Two facts saying the same: the same bone, landmark, kind, role, bone met and name (any form of spelling).</summary>
    public bool SaysWhat(Fact other) =>
        other.Bone == Bone && other.Landmark == Landmark && other.Kind == Kind && other.Role == Role && other.Meets == Meets
        && Study.AnswerMatcher.Tidy(other.What).Compact == Study.AnswerMatcher.Tidy(What).Compact
        && (!FactKinds.IsText(Kind) || Study.AnswerMatcher.Tidy(other.Text).Compact == Study.AnswerMatcher.Tidy(Text).Compact);
}

/// <summary>Finding the facts that hold for a bone or a landmark, from the collection's or a person's own.</summary>
public static class FactLookup
{
    /// <summary>
    /// Does a fact hold for a bone (without its side)? A fact of the bone
    /// does; a fact of a set of bones does for each of the set's bones,
    /// but a fact about a landmark of the set not for a bone the landmark
    /// leaves out (rib_11 has no tubercle).
    /// </summary>
    public static bool HoldsFor(ContentPack pack, Fact fact, string stem)
    {
        if (fact.Bone == stem) return true;
        if (pack.LandmarkSetById(fact.Bone) is not { } set || !set.Bones.Contains(stem)) return false;
        return fact.Landmark.Length == 0 || pack.LandmarkById(fact.Landmark) is not { } landmark || !landmark.Except.Contains(stem);
    }

    /// <summary>Every fact that holds for a bone (without its side): about the bone and about its landmarks, in their order in the file.</summary>
    public static List<Fact> Of(ContentPack pack, IEnumerable<Fact> facts, string stem) => facts.Where(f => HoldsFor(pack, f, stem)).ToList();

    /// <summary>The facts about a landmark; on one bone when a stem is given (a landmark of a set may have facts for each of its bones: rhomboid major on the spinous processes of T2 to T5).</summary>
    public static List<Fact> Of(ContentPack pack, IEnumerable<Fact> facts, Landmark landmark, string stem = "") =>
        facts.Where(f => f.Landmark == landmark.Id && (stem.Length == 0 || HoldsFor(pack, f, stem))).ToList();

    /// <summary>The facts about the whole bone (no landmark), for the Facts part with no mark chosen (S7-bone).</summary>
    public static List<Fact> AboutTheBone(ContentPack pack, IEnumerable<Fact> facts, string stem) => facts.Where(f => f.Landmark.Length == 0 && HoldsFor(pack, f, stem)).ToList();

    /// <summary>The name of a bone given without its side: "Scapula" for "scapula"; the stem itself when no bone has it.</summary>
    public static string BoneNameOfStem(ContentPack pack, string stem) =>
        pack.Bones.FirstOrDefault(b => ContentPack.StemOf(b) == stem) is { } bone ? pack.BoneName(bone)
        : pack.LandmarkSetById(stem) is { } set ? set.En : stem;

    /// <summary>
    /// A fact in one line, as the Facts part lists it under its kind's
    /// heading: "Supraspinatus · insertion · superior facet", "Scapula, at
    /// the glenohumeral joint", "Axillary nerve: …"; the text alone for a
    /// fact that is its text.
    /// </summary>
    public static string Line(ContentPack pack, Fact fact)
    {
        string text = fact.Text.Trim();
        switch (fact.Kind)
        {
            case FactKinds.Attaches:
            {
                List<string> parts = new() { fact.What.Trim() };
                if (fact.Role.Length > 0) parts.Add(fact.Role);
                if (fact.Where.Trim().Length > 0) parts.Add(fact.Where.Trim());
                return string.Join(" · ", parts.Where(p => p.Length > 0)) + (text.Length > 0 ? ": " + text : "");
            }
            case FactKinds.Meets:
            {
                string met = fact.Meets.Length > 0 ? BoneNameOfStem(pack, fact.Meets) : "";
                string joint = pack.Joints.FirstOrDefault(j => j.Id == fact.Joint) is { } known ? pack.Text("joint." + known.Id) : fact.Joint.Trim();
                string line = met + (joint.Length > 0 ? (met.Length > 0 ? ", at the " : "") + joint : "");
                return line + (text.Length > 0 ? (line.Length > 0 ? ": " : "") + text : "");
            }
            default:
                if (FactKinds.NamesWhat(fact.Kind) && fact.What.Trim().Length > 0)
                    return fact.What.Trim() + (text.Length > 0 ? ": " + text : "");
                return text;
        }
    }

    /// <summary>The line under a fact of the collection's: its source, and who checked it or that no anatomist has yet.</summary>
    public static string SourceLine(Fact fact) =>
        (fact.Source.Trim().Length > 0 ? fact.Source.Trim() : "No source given")
        + " · " + (fact.CheckedBy.Trim().Length > 0 ? "checked by " + fact.CheckedBy.Trim() + (fact.CheckedOn.Length > 0 ? ", " + fact.CheckedOn : "") : "not yet checked by an anatomist");
}

/// <summary>The checks a fact must pass before it is written, and that the pack validator makes of every fact in the pack.</summary>
public static class FactCheck
{
    private static readonly Regex IdPattern = new(@"^[a-z0-9_]+(\.[a-z0-9_]+)+$", RegexOptions.Compiled);

    /// <summary>
    /// What is wrong with one fact: errors (it cannot be written, or the
    /// pack does not load clean) and warnings. A fact of the collection's
    /// needs its source; a person's own does not. For a fact drawn on a
    /// painted area, <paramref name="featuresOf"/> gives a scan's features
    /// (read from its settings file when not given).
    /// </summary>
    public static List<PackIssue> Problems(ContentPack pack, Fact fact, bool own, Func<Specimen, IReadOnlyList<Annotation>>? featuresOf = null)
    {
        List<PackIssue> issues = new();
        string file = own ? FactsFile.OwnFileName : FactsFile.FileName;
        string name = fact.Id.Length > 0 ? $"fact '{fact.Id}'" : "a fact";
        void Error(string message) => issues.Add(new PackIssue(IssueSeverity.Error, file, $"{name} {message}"));
        void Warn(string message) => issues.Add(new PackIssue(IssueSeverity.Warning, file, $"{name} {message}"));

        HashSet<string> stems = pack.Bones.Select(ContentPack.StemOf).ToHashSet(StringComparer.Ordinal);
        LandmarkSet? set = pack.LandmarkSetById(fact.Bone);
        bool boneKnown = stems.Contains(fact.Bone) || set != null;

        if (fact.Id.Length == 0) Error("has no id.");
        else if (!IdPattern.IsMatch(fact.Id) || !fact.Id.StartsWith(fact.Bone + ".", StringComparison.Ordinal))
            Error($"has an id that is not its bone, a dot and lower-case letters, digits and underscores in parts joined by dots ({(fact.Bone.Length > 0 ? fact.Bone : "humerus")}.greater_tubercle.attaches.supraspinatus).");
        if (fact.Bone.Length == 0) Error("names no bone.");
        else if (!boneKnown) Error($"is about bone '{fact.Bone}', which does not exist (a fact names the bone without its side: humerus, not humerus_l; or a set of bones).");

        if (fact.Landmark.Length > 0)
        {
            Landmark? landmark = pack.LandmarkById(fact.Landmark);
            if (landmark == null) Error($"is about landmark '{fact.Landmark}', which is not in landmarks.json.");
            else if (boneKnown)
            {
                bool onIt = set != null ? landmark.Bone == set.Id : pack.LandmarksOfStem(fact.Bone).Any(l => l.Id == landmark.Id);
                if (!onIt) Error($"is about landmark '{fact.Landmark}', which is not a landmark of the {fact.Bone}.");
            }
        }

        if (!FactKinds.All.Contains(fact.Kind)) Error($"is of kind '{fact.Kind}', which is not a kind of fact ({string.Join(", ", FactKinds.All)}).");
        else
        {
            if (FactKinds.NamesWhat(fact.Kind) && fact.What.Trim().Length == 0)
                Error(fact.Kind switch
                {
                    FactKinds.Attaches => "says something attaches but not what (a muscle or a ligament).",
                    FactKinds.Passes => "says something passes but not what.",
                    FactKinds.Breaks => "says what happens if it breaks but not what is at risk.",
                    _ => "says what kind of bone it is but not which kind.",
                });
            if (FactKinds.IsText(fact.Kind) && fact.Text.Trim().Length == 0) Error("has no text.");
            if (fact.Kind == FactKinds.Meets)
            {
                if (fact.Meets.Length == 0) Error("says the bone meets another but not which.");
                else if (!stems.Contains(fact.Meets)) Error($"says it meets bone '{fact.Meets}', which does not exist (the bone without its side: scapula, not scapula_l).");
                else if (fact.Meets == fact.Bone) Error("says the bone meets itself.");
            }
            else if (fact.Meets.Length > 0 || fact.Joint.Length > 0) Error("names a bone met or a joint but is not a fact of the bones that meet.");
            if (fact.Kind == FactKinds.KindOfBone && fact.Landmark.Length > 0) Error("says what kind of bone it is, which is said of the whole bone, not of a landmark.");
        }
        if (!FactRoles.All.Contains(fact.Role)) Error($"says the attachment is its '{fact.Role}': origin, insertion, or neither said.");
        else if (fact.Role.Length > 0 && fact.Kind != FactKinds.Attaches) Error($"says {fact.Role} but is not an attachment.");

        if (!own && fact.Source.Trim().Length == 0) Error("has no source: each of the collection's facts says where it came from.");
        if (fact.CheckedOn.Length > 0)
        {
            if (!DateTime.TryParseExact(fact.CheckedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                Error($"says it was checked on '{fact.CheckedOn}', which is not a date written 2026-12-09.");
            else if (fact.CheckedBy.Trim().Length == 0) Error("says when it was checked but not by whom.");
        }

        if (!FactDrawing.All.Contains(fact.Drawn)) Error($"is drawn '{fact.Drawn}': on its landmark (landmark), on a painted area (painted), or not drawn.");
        else if (fact.Drawn == FactDrawing.OnLandmark && fact.Landmark.Length == 0) Error("is drawn on its landmark but names no landmark.");
        else if (fact.Drawn == FactDrawing.Painted)
        {
            Specimen? scan = pack.Specimens.FirstOrDefault(s => s.Id == fact.Scan);
            if (fact.Scan.Length == 0) Error("is drawn on a painted area but names no scan.");
            else if (scan == null) Error($"is drawn on an area painted on scan '{fact.Scan}', which is not {(own ? "a scan here" : "in specimens.json")}.");
            else if (!own && pack.IsOwn(scan)) Error($"is drawn on an area painted on scan '{fact.Scan}', which is a person's own, not the collection's.");
            else if (pack.BoneById(scan.Bone) is not { } scanBone || !HoldsForBone(pack, fact, ContentPack.StemOf(scanBone)))
                Error($"is drawn on an area painted on scan '{fact.Scan}', which is a scan of another bone.");
            if (fact.Feature.Length == 0) Error("is drawn on a painted area but names no painted feature.");
            else if (scan != null && !own)
            {
                IReadOnlyList<Annotation> features = featuresOf?.Invoke(scan) ?? FeaturesOf(pack, scan);
                Annotation? painted = features.FirstOrDefault(a => a.Id == fact.Feature);
                if (painted == null) Warn($"is drawn on painted feature '{fact.Feature}', which scan '{fact.Scan}' does not have: it is listed, not drawn.");
                else if (painted.Kind != AnnotationKind.Brush) Warn($"is drawn on feature '{fact.Feature}' of scan '{fact.Scan}', which is not a painted area: it is listed, not drawn.");
            }
        }
        if (fact.Drawn != FactDrawing.Painted && (fact.Scan.Length > 0 || fact.Feature.Length > 0))
            Warn("names a scan or a painted feature but is not drawn on a painted area.");
        return issues;
    }

    private static bool HoldsForBone(ContentPack pack, Fact fact, string stem) => FactLookup.HoldsFor(pack, fact, stem);

    /// <summary>A scan's features as its settings file beside its mesh holds them; none when it has no file.</summary>
    public static IReadOnlyList<Annotation> FeaturesOf(ContentPack pack, Specimen scan)
    {
        string path = ModelSettingsStore.PathFor(pack.DirectoryOf(scan), scan);
        return File.Exists(path) ? ModelSettingsStore.Load(path, out _).Annotations : Array.Empty<Annotation>();
    }

    /// <summary>The checks of a whole list of facts: each fact's, ids used twice, and two facts saying the same.</summary>
    public static List<PackIssue> Problems(ContentPack pack, IReadOnlyList<Fact> facts, bool own)
    {
        string file = own ? FactsFile.OwnFileName : FactsFile.FileName;
        List<PackIssue> issues = new();
        foreach (string id in facts.Where(f => f.Id.Length > 0).GroupBy(f => f.Id).Where(g => g.Count() > 1).Select(g => g.Key))
            issues.Add(new PackIssue(IssueSeverity.Error, file, $"fact id '{id}' appears more than once."));
        Dictionary<string, IReadOnlyList<Annotation>> features = new(StringComparer.Ordinal);
        IReadOnlyList<Annotation> Features(Specimen scan) => features.TryGetValue(scan.Id, out IReadOnlyList<Annotation>? known) ? known : features[scan.Id] = FeaturesOf(pack, scan);
        foreach (Fact fact in facts) issues.AddRange(Problems(pack, fact, own, Features));
        for (int i = 0; i < facts.Count; i++)
            if (facts.Take(i).FirstOrDefault(earlier => earlier.SaysWhat(facts[i])) is { } same)
                issues.Add(new PackIssue(IssueSeverity.Warning, file, $"fact '{facts[i].Id}' says what fact '{same.Id}' says."));
        return issues;
    }
}

/// <summary>
/// A file of facts: the pack's facts.json, written by the team in author
/// mode, or a person's own (<see cref="OwnFileName"/>) in their data
/// folder. Writing keeps the file's order: a new fact goes after the last
/// fact of its bone (at the end when its bone has none), a changed one
/// stays in its place, and nothing else moves. One fact to a line, so that
/// a change shows as a change of that line. A file that could not be read
/// is never written over.
/// </summary>
public sealed class FactsFile
{
    /// <summary>The pack's file of the collection's facts, beside landmarks.json and joints.json.</summary>
    public const string FileName = "facts.json";
    /// <summary>A person's own facts, in their data folder with their marks.</summary>
    public const string OwnFileName = "your-facts.json";

    public List<Fact> Facts { get; private set; } = new();
    /// <summary>A person's own facts (each says whether to ask about it), not the collection's.</summary>
    public bool Own { get; init; }
    /// <summary>Why the file could not be read; empty when it was read or was not there. A file that could not be read is not written over.</summary>
    public string Problem { get; private set; } = "";

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions LineOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private sealed class Stored { public List<Fact> Facts { get; set; } = new(); }

    /// <summary>The facts of a text as the file holds it. Throws when it is not a file of facts.</summary>
    public static List<Fact> Parse(string text, bool own)
    {
        List<Fact> facts = (JsonSerializer.Deserialize<Stored>(text, ReadOptions)?.Facts ?? new List<Fact>()).Where(f => f != null).ToList();
        foreach (Fact fact in facts)
        {
            fact.Id ??= ""; fact.Bone ??= ""; fact.Landmark ??= ""; fact.Kind ??= ""; fact.What ??= ""; fact.Role ??= ""; fact.Where ??= "";
            fact.Meets ??= ""; fact.Joint ??= ""; fact.Text ??= ""; fact.Source ??= ""; fact.CheckedBy ??= ""; fact.CheckedOn ??= "";
            fact.Drawn ??= ""; fact.Scan ??= ""; fact.Feature ??= "";
            fact.Own = own;
            if (!own) fact.Ask = false;
        }
        return facts;
    }

    /// <summary>Read a file of facts. A missing file is none. One that cannot be read is none and its <see cref="Problem"/>, and is kept as it is (a person's own is also copied aside).</summary>
    public static FactsFile Load(string path, bool own)
    {
        FactsFile file = new() { Own = own };
        if (path.Length == 0 || !File.Exists(path)) return file;
        try
        {
            file.Facts = Parse(File.ReadAllText(path), own);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            file.Problem = (own ? "Your own facts" : "The collection's facts") + " could not be read: " + e.Message;
            if (own)
            {
                try
                {
                    File.Copy(path, path + ".damaged", overwrite: true);
                }
                catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            }
        }
        return file;
    }

    /// <summary>The file's text: one fact to a line, in the list's order.</summary>
    public string ToText()
    {
        if (Facts.Count == 0) return "{\n  \"facts\": []\n}\n";
        StringBuilder text = new("{\n  \"facts\": [\n");
        for (int i = 0; i < Facts.Count; i++)
        {
            IEnumerable<string> pairs = Facts[i].ToJson(Own).Select(p => JsonSerializer.Serialize(p.Key, LineOptions) + ": " + (p.Value?.ToJsonString(LineOptions) ?? "null"));
            text.Append("    {").Append(string.Join(", ", pairs)).Append(i < Facts.Count - 1 ? "},\n" : "}\n");
        }
        return text.Append("  ]\n}\n").ToString();
    }

    /// <summary>Write the file (through a temporary file, so that a write cut short leaves the old one). False, writing nothing, when the file could not be read.</summary>
    public bool Save(string path)
    {
        if (path.Length == 0 || Problem.Length > 0) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".writing";
        File.WriteAllText(temporary, ToText());
        File.Move(temporary, path, overwrite: true);
        return true;
    }

    public Fact? Find(string id) => Facts.FirstOrDefault(f => f.Id == id);

    /// <summary>
    /// Add a fact: given an id when it has none (<see cref="NewId"/>), put
    /// after the last fact of its bone, or at the end. Returns the fact as
    /// kept. An id already used is made new.
    /// </summary>
    public Fact Add(Fact fact)
    {
        Fact kept = fact.Copy();
        kept.Own = Own;
        if (!Own) kept.Ask = false;
        if (kept.Id.Length == 0 || Find(kept.Id) != null) kept.Id = NewId(kept);
        int last = Facts.FindLastIndex(f => f.Bone == kept.Bone);
        Facts.Insert(last >= 0 ? last + 1 : Facts.Count, kept);
        return kept;
    }

    /// <summary>Change a fact in its place, keeping its id. False when there is no fact of that id.</summary>
    public bool Change(string id, Fact changed)
    {
        int at = Facts.FindIndex(f => f.Id == id);
        if (at < 0) return false;
        Fact kept = changed.Copy();
        kept.Id = id;
        kept.Own = Own;
        if (!Own) kept.Ask = false;
        Facts[at] = kept;
        return true;
    }

    /// <summary>Remove a fact. False when there is no fact of that id.</summary>
    public bool Remove(string id) => Facts.RemoveAll(f => f.Id == id) > 0;

    /// <summary>
    /// A new id for a fact, not used in this file: its bone, the
    /// landmark's name without its bone, its kind and what it names
    /// ("humerus.greater_tubercle.attaches.supraspinatus",
    /// "humerus.meets.scapula", "humerus.felt.1"); a number is added when
    /// it is taken.
    /// </summary>
    public string NewId(Fact fact)
    {
        List<string> parts = new() { Slug(fact.Bone, "bone") };
        if (fact.Landmark.Length > 0) parts.Add(Slug(fact.Landmark.Contains('.') ? fact.Landmark[(fact.Landmark.LastIndexOf('.') + 1)..] : fact.Landmark, "landmark"));
        parts.Add(Slug(fact.Kind, "fact"));
        string named = FactKinds.NamesWhat(fact.Kind) ? Slug(fact.What, "") : fact.Kind == FactKinds.Meets ? Slug(fact.Meets, "") : "";
        string stem = string.Join(".", parts);
        HashSet<string> taken = new(Facts.Select(f => f.Id), StringComparer.Ordinal);
        if (named.Length > 0 && !taken.Contains(stem + "." + named)) return stem + "." + named;
        string start = named.Length > 0 ? stem + "." + named + "_" : stem + ".";
        for (int n = named.Length > 0 ? 2 : 1; ; n++)
            if (!taken.Contains(start + n)) return start + n;
    }

    /// <summary>Words as an id's part: lower-case letters and digits joined by underscores, accents taken off, at most 40 characters.</summary>
    public static string Slug(string words, string otherwise)
    {
        StringBuilder slug = new();
        foreach (char c in (words ?? "").ToLowerInvariant().Replace("æ", "ae").Replace("œ", "oe").Replace("ß", "ss").Normalize(NormalizationForm.FormD))
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') slug.Append(c);
            else if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            else if (slug.Length > 0 && slug[^1] != '_') slug.Append('_');
        }
        string made = slug.ToString().Trim('_');
        if (made.Length > 40) made = made[..40].TrimEnd('_');
        return made.Length > 0 ? made : otherwise;
    }
}
