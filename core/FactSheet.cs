// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>One line of the Facts part: a fact, or a line gathered from several ("Radial groove · radial nerve, profunda brachii artery").</summary>
public sealed class FactSheetLine
{
    /// <summary>The line as the part shows it.</summary>
    public string Text { get; init; } = "";
    /// <summary>For an attachment: origin or insertion, for the small key before it (red or blue); "" otherwise.</summary>
    public string Role { get; init; } = "";
    /// <summary>The facts it stands for: one, or several gathered by their place.</summary>
    public List<Fact> Facts { get; init; } = new();
    /// <summary>Its tooltip: each fact's source and who checked it.</summary>
    public string Tip { get; init; } = "";
}

/// <summary>The lines under one heading of the Facts part ("ATTACHES HERE").</summary>
public sealed class FactSheetGroup
{
    /// <summary>The kind of fact (<see cref="FactKinds"/>), or "" for the counts of what is on the bone.</summary>
    public string Kind { get; init; } = "";
    public string Heading { get; init; } = "";
    public List<FactSheetLine> Lines { get; init; } = new();
}

/// <summary>
/// What the Facts part of the right edge shows (Stage 10, page S7 as
/// answered, D-275; boards S7-facts and S7-bone): the facts of the mark
/// chosen, when it stands for one of the bone's landmarks or has facts drawn
/// on it; otherwise the bone's. The collection's facts first, grouped by
/// kind with the line of their sources; then the person's own, under
/// YOURS. Left and right share them. Engine-free, so that the part, the
/// study's answer and Learn this bone can share it.
/// </summary>
public sealed class FactSheet
{
    /// <summary>The landmark's name, or the bone's.</summary>
    public string Title { get; init; } = "";
    /// <summary>The line under it: the Latin, the bone and side, and what is shown ("the mark chosen", "no mark chosen: the bone's facts").</summary>
    public string About { get; init; } = "";
    /// <summary>A landmark of the core syllabus (tagged CORE).</summary>
    public bool Core { get; init; }
    /// <summary>The landmark shown, or null for the bone's facts.</summary>
    public Landmark? Landmark { get; init; }
    /// <summary>True when it shows the mark chosen; false for the bone's facts.</summary>
    public bool ForMark { get; init; }
    /// <summary>The mark chosen when it is not one of the bone's landmarks and has no facts drawn on it: a line saying the bone's facts are shown instead. "" otherwise.</summary>
    public string Aside { get; init; } = "";
    /// <summary>The collection's facts, by kind.</summary>
    public List<FactSheetGroup> Collection { get; init; } = new();
    /// <summary>The line under the collection's facts: their sources and whether an anatomist has checked them. "" with none.</summary>
    public string Sources { get; init; } = "";
    /// <summary>The person's own facts, in their file's order.</summary>
    public List<Fact> Yours { get; init; } = new();
    /// <summary>The collection's facts shown, each once.</summary>
    public List<Fact> CollectionFacts { get; init; } = new();

    /// <summary>The words beside the part's name while it is folded: "3 · 1 yours", "none yet".</summary>
    public string Summary =>
        CollectionFacts.Count == 0 && Yours.Count == 0 ? "none yet"
        : string.Join(" · ", new[] { CollectionFacts.Count > 0 ? CollectionFacts.Count.ToString() : "", Yours.Count > 0 ? $"{Yours.Count} yours" : "" }.Where(s => s.Length > 0));
}

/// <summary>Working out the Facts part's contents.</summary>
public static class FactSheets
{
    /// <summary>
    /// The facts "here" at a mark, from a list of facts: those of the landmark
    /// the mark is named as (either side, any of its names), and those about
    /// the whole bone drawn on this very painted area of this scan. A
    /// measurement stands for no landmark.
    /// </summary>
    public static List<Fact> At(ContentPack pack, IEnumerable<Fact> facts, Bone bone, string scanId, Annotation mark)
    {
        string stem = ContentPack.StemOf(bone);
        string landmark = LandmarkChecklist.LandmarkOfMark(pack, bone, mark);
        return FactLookup.Of(pack, facts, stem).Where(f =>
            (f.Landmark.Length > 0 && f.Landmark == landmark)
            || (f.Landmark.Length == 0 && f.Drawn == FactDrawing.Painted && f.Scan == scanId && f.Feature.Length > 0 && f.Feature == mark.Id)).ToList();
    }

    /// <summary>
    /// The Facts part for a scan of a bone with a mark chosen (or none): the
    /// mark's facts when it stands for a landmark of the bone or has facts
    /// drawn on it, else the bone's.
    /// </summary>
    public static FactSheet Of(ContentPack pack, IReadOnlyList<Fact> own, Bone bone, string scanId, Annotation? mark)
    {
        if (mark != null)
        {
            string landmarkId = LandmarkChecklist.LandmarkOfMark(pack, bone, mark);
            List<Fact> theirs = At(pack, pack.Facts, bone, scanId, mark);
            List<Fact> mine = At(pack, own, bone, scanId, mark);
            if (landmarkId.Length > 0 && pack.LandmarkById(landmarkId) is { } landmark)
                return ForLandmark(pack, bone, landmark, theirs, mine);
            if (theirs.Count > 0 || mine.Count > 0)
                return new FactSheet
                {
                    Title = mark.Name.Trim().Length > 0 ? mark.Name.Trim() : "The area chosen",
                    About = $"{Study.StudyNames.InSentence(pack.StandardDisplayName(bone))} · the mark chosen: facts drawn on it",
                    ForMark = true,
                    Collection = Grouped(pack, theirs),
                    CollectionFacts = theirs,
                    Sources = SourcesOf(theirs),
                    Yours = mine,
                };
            FactSheet whole = ForBone(pack, own, bone);
            if (!LandmarkChecklist.MarkingKinds.Contains(mark.Kind)) return whole;
            string name = mark.Name.Trim().Length > 0 ? $"“{mark.Name.Trim()}”" : "The mark chosen";
            return new FactSheet
            {
                Title = whole.Title, About = whole.About, Collection = whole.Collection, CollectionFacts = whole.CollectionFacts, Sources = whole.Sources, Yours = whole.Yours,
                Aside = $"{name} is not one of {Study.StudyNames.WithThe(pack.BoneName(bone))}’s landmarks in the names catalogue: the bone’s facts are shown.",
            };
        }
        return ForBone(pack, own, bone);
    }

    /// <summary>
    /// A landmark's facts in brief, as Learn this bone shows them under a
    /// step's note and a session shows them after an answer (piece 10c-3;
    /// S7-facts): the mark's sheet when the mark stands for one of the bone's
    /// landmarks (or is a painted area with facts drawn on it) and the
    /// collection or the person has a fact of it; null otherwise, and for no
    /// mark at all. The bone's own facts are never shown in their place.
    /// </summary>
    public static FactSheet? WithMark(ContentPack pack, IReadOnlyList<Fact> own, Bone bone, string scanId, Annotation? mark)
    {
        if (mark == null) return null;
        FactSheet sheet = Of(pack, own, bone, scanId, mark);
        return sheet.ForMark && (sheet.CollectionFacts.Count > 0 || sheet.Yours.Count > 0) ? sheet : null;
    }

    /// <summary>A landmark's facts (S7-facts): the collection's by kind in the part's order, then one's own.</summary>
    private static FactSheet ForLandmark(ContentPack pack, Bone bone, Landmark landmark, List<Fact> theirs, List<Fact> mine)
    {
        List<string> about = new();
        if (landmark.Latin.Length > 0) about.Add(landmark.Latin);
        about.Add(Study.StudyNames.InSentence(pack.StandardDisplayName(bone)));
        about.Add("the mark chosen");
        return new FactSheet
        {
            Title = landmark.En.Length > 0 ? landmark.En : landmark.Id,
            About = string.Join(" · ", about),
            Core = landmark.Core,
            Landmark = landmark,
            ForMark = true,
            Collection = Grouped(pack, theirs),
            CollectionFacts = theirs,
            Sources = SourcesOf(theirs),
            Yours = mine,
        };
    }

    /// <summary>
    /// The bone's facts (S7-bone): what kind of bone it is; the bones it meets;
    /// what passes along it and what is at risk where it breaks, gathered by
    /// their landmarks; how it grows; felt through the skin and notes about
    /// the whole bone; and how many attachments and landmarks have facts.
    /// One's own: those about the whole bone.
    /// </summary>
    public static FactSheet ForBone(ContentPack pack, IReadOnlyList<Fact> own, Bone bone)
    {
        string stem = ContentPack.StemOf(bone);
        List<Fact> all = FactLookup.Of(pack, pack.Facts, stem);
        List<FactSheetGroup> groups = new();
        List<Fact> shown = new();

        void Whole(string kind, string heading)
        {
            List<Fact> facts = all.Where(f => f.Kind == kind && f.Landmark.Length == 0).ToList();
            if (facts.Count == 0) return;
            groups.Add(new FactSheetGroup { Kind = kind, Heading = heading, Lines = facts.Select(f => LineOf(pack, f)).ToList() });
            shown.AddRange(facts);
        }
        // Gathered by their place: "Radial groove · radial nerve, profunda brachii artery"; those about the whole bone each on its own line.
        void ByPlace(string kind, string heading)
        {
            List<Fact> facts = all.Where(f => f.Kind == kind).ToList();
            if (facts.Count == 0) return;
            List<FactSheetLine> lines = new();
            foreach (IGrouping<string, Fact> place in facts.GroupBy(f => f.Landmark))
            {
                if (place.Key.Length == 0) lines.AddRange(place.Select(f => LineOf(pack, f)));
                else
                {
                    string where = pack.LandmarkById(place.Key)?.En is { Length: > 0 } en ? en : place.Key;
                    string names = string.Join(", ", place.Select(f => f.What.Trim().Length > 0 ? f.What.Trim() : f.Text.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
                    lines.Add(new FactSheetLine { Text = where + (names.Length > 0 ? " · " + names : ""), Facts = place.ToList(), Tip = TipOf(place) });
                }
            }
            groups.Add(new FactSheetGroup { Kind = kind, Heading = heading, Lines = lines });
            shown.AddRange(facts);
        }
        Whole(FactKinds.KindOfBone, "WHAT KIND OF BONE");
        // The bones it meets, each once, whether filed on the bone or on the surface that meets.
        List<Fact> meets = all.Where(f => f.Kind == FactKinds.Meets).ToList();
        if (meets.Count > 0)
        {
            groups.Add(new FactSheetGroup { Kind = FactKinds.Meets, Heading = "MEETS", Lines = meets.Select(f => LineOf(pack, f)).ToList() });
            shown.AddRange(meets);
        }
        ByPlace(FactKinds.Passes, "WHAT PASSES");
        ByPlace(FactKinds.Breaks, "IF IT BREAKS");
        Whole(FactKinds.Grows, "HOW IT GROWS");
        Whole(FactKinds.Felt, "FELT THROUGH THE SKIN");
        Whole(FactKinds.Note, "NOTE");

        // On this bone: how many attachments, and how many of its landmarks have facts.
        List<Fact> attaches = all.Where(f => f.Kind == FactKinds.Attaches).ToList();
        List<Landmark> landmarks = LandmarkChecklist.Listed(pack, bone);
        int withFacts = landmarks.Count(l => all.Any(f => f.Landmark == l.Id));
        if (attaches.Count > 0 || withFacts > 0)
        {
            List<FactSheetLine> counts = new();
            if (attaches.Count > 0)
            {
                int origins = attaches.Count(f => f.Role == FactRoles.Origin), insertions = attaches.Count(f => f.Role == FactRoles.Insertion);
                List<string> roles = new();
                if (origins > 0) roles.Add(Counted(origins, "origin"));
                if (insertions > 0) roles.Add(Counted(insertions, "insertion"));
                counts.Add(new FactSheetLine { Text = Counted(attaches.Count, "attachment") + (roles.Count > 0 ? $" ({string.Join(" and ", roles)})" : ""), Facts = attaches, Tip = TipOf(attaches) });
            }
            if (landmarks.Count > 0) counts.Add(new FactSheetLine { Text = $"Facts for {withFacts} of its {landmarks.Count} landmarks" });
            groups.Add(new FactSheetGroup { Kind = "", Heading = "ON THIS BONE", Lines = counts });
        }

        List<string> about = new();
        if (bone.Latin.Length > 0) about.Add(bone.Latin);
        if (bone.Side != Side.Midline) about.Add(bone.Side.ToString().ToLowerInvariant());
        about.Add("no mark chosen: the bone’s facts");
        // The source line counts every fact the part stands for: those listed and those counted.
        List<Fact> counted = shown.Concat(attaches).Distinct().ToList();
        return new FactSheet
        {
            Title = FactLookup.BoneNameOfStem(pack, stem),
            About = string.Join(" · ", about),
            Collection = groups,
            CollectionFacts = counted,
            Sources = SourcesOf(counted),
            Yours = own.Where(f => f.Landmark.Length == 0 && FactLookup.HoldsFor(pack, f, stem)).ToList(),
        };
    }

    /// <summary>A landmark's facts by kind, in <see cref="FactKinds.All"/>' order, each fact a line.</summary>
    public static List<FactSheetGroup> Grouped(ContentPack pack, IEnumerable<Fact> facts) =>
        FactKinds.All.Select(kind => new FactSheetGroup
        {
            Kind = kind,
            Heading = FactKinds.Heading(kind).ToUpperInvariant(),
            Lines = facts.Where(f => f.Kind == kind).Select(f => LineOf(pack, f)).ToList(),
        }).Where(g => g.Lines.Count > 0).ToList();

    /// <summary>A fact as a line of the part.</summary>
    public static FactSheetLine LineOf(ContentPack pack, Fact fact) => new()
    {
        Text = Capital(FactLookup.Line(pack, fact)),
        Role = fact.Kind == FactKinds.Attaches ? fact.Role : "",
        Facts = new List<Fact> { fact },
        Tip = fact.Own ? "Your own fact" + (fact.Source.Trim().Length > 0 ? ": " + fact.Source.Trim() : "") : FactLookup.SourceLine(fact),
    };

    private static string TipOf(IEnumerable<Fact> facts) => string.Join("\n", facts.Select(FactLookup.SourceLine).Distinct());

    /// <summary>
    /// The line under the collection's facts: their sources, each once, and
    /// how many an anatomist has checked ("Gray's Anatomy (1918) · not yet
    /// checked by an anatomist"). "" when there are none.
    /// </summary>
    public static string SourcesOf(IReadOnlyCollection<Fact> facts)
    {
        if (facts.Count == 0) return "";
        List<string> sources = facts.Select(f => f.Source.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        int checkedCount = facts.Count(f => f.CheckedBy.Trim().Length > 0);
        string check = checkedCount == 0 ? "not yet checked by an anatomist"
            : checkedCount == facts.Count ? (facts.Count == 1 ? "checked by an anatomist" : "all checked by an anatomist")
            : $"{checkedCount} of {facts.Count} checked by an anatomist";
        return "Written by the team in author mode, each with its source: " + (sources.Count > 0 ? string.Join("; ", sources) : "none given") + " · " + check;
    }

    private static string Counted(int count, string word) => $"{count} {word}{(count == 1 ? "" : "s")}";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
