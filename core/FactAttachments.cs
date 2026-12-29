// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>Which of the attachments on the bone are shown (Facts' Both, Origins, Insertions; S7-attach).</summary>
public static class AttachmentShow
{
    public const string Both = "both";
    public const string Origins = "origins";
    public const string Insertions = "insertions";
    public static readonly string[] All = { Both, Origins, Insertions };
}

/// <summary>
/// One attachment of the bone, from the collection's facts or the person's
/// own (a fact of the kind "attaches here"), and where it is drawn on the
/// scan on show: on the marks of its landmark, or on the area painted for it;
/// or, when neither is on this scan, why it is listed only.
/// </summary>
public sealed class AttachmentOnBone
{
    public Fact Fact { get; init; } = new();
    /// <summary>The muscle or ligament, as the fact names it, with a capital.</summary>
    public string Name { get; init; } = "";
    /// <summary>Origin, insertion, or "" when the fact does not say (a ligament's).</summary>
    public string Role { get; init; } = "";
    /// <summary>One of the person's own facts, not the collection's.</summary>
    public bool Own { get; init; }
    /// <summary>Its landmark's id, or "" for one painted about the whole bone.</summary>
    public string Landmark { get; init; } = "";
    /// <summary>Its landmark's name ("Greater tubercle"), or "".</summary>
    public string Place { get; init; } = "";
    /// <summary>The marks of the scan on show it is drawn on: its landmark's (each of them), or the painted area it was painted on.</summary>
    public List<string> MarkIds { get; init; } = new();
    /// <summary>Why it is not drawn on this scan, in words; "" when it is.</summary>
    public string NotDrawn { get; init; } = "";

    public bool Drawn => MarkIds.Count > 0;
    /// <summary>"origin", "insertion", or "attachment" when the fact does not say.</summary>
    public string RoleWord => Role == FactRoles.Origin ? "origin" : Role == FactRoles.Insertion ? "insertion" : "attachment";
    /// <summary>Its name beside the bone: "Supraspinatus · insertion".</summary>
    public string Label => $"{Name} · {RoleWord}";
}

/// <summary>An area of the scan on show with attachments drawn on it: one mark, one role (each role its colour), the names it carries.</summary>
public sealed class AttachmentArea
{
    public string MarkId { get; init; } = "";
    public string Role { get; init; } = "";
    public List<AttachmentOnBone> Attachments { get; init; } = new();
}

/// <summary>
/// The attachments on the bone for the scan on show (Stage 10, piece 10d;
/// page S7 as answered, D-275 answer 3a; board S7-attach): every attachment
/// of the bone from the collection's facts and the person's own; those drawn
/// on this scan, with the areas they are drawn on; those listed only; and
/// the counts the strip over the view gives. Drawn aids, worked out each
/// time: nothing of it is ever saved into the scan.
/// </summary>
public sealed class AttachmentPlan
{
    /// <summary>Every attachment of the bone: the collection's in the file's order, then one's own.</summary>
    public List<AttachmentOnBone> All { get; init; } = new();
    /// <summary>Those drawn on the scan on show and shown (by Both, Origins or Insertions, and one muscle alone).</summary>
    public List<AttachmentOnBone> Drawn { get; init; } = new();
    /// <summary>Those drawn on the scan on show by Both, Origins or Insertions, whichever muscle is alone: the rows of Facts' list (S7-attach), one to click for that muscle alone.</summary>
    public List<AttachmentOnBone> Shown { get; init; } = new();
    /// <summary>The areas they are drawn on, one for each mark and role, in the order first met.</summary>
    public List<AttachmentArea> Areas { get; init; } = new();
    /// <summary>Which are shown: <see cref="AttachmentShow"/>.</summary>
    public string Show { get; init; } = AttachmentShow.Both;
    /// <summary>One muscle shown alone (a click on its row in Facts), or "".</summary>
    public string Alone { get; init; } = "";
    /// <summary>The bone's name in the singular, lower case ("humerus").</summary>
    public string BoneName { get; init; } = "";

    public int Origins => Drawn.Count(a => a.Role == FactRoles.Origin);
    public int Insertions => Drawn.Count(a => a.Role == FactRoles.Insertion);
    /// <summary>Drawn with neither origin nor insertion said.</summary>
    public int NotSaid => Drawn.Count(a => a.Role.Length == 0);
    /// <summary>Not drawn on this scan: listed only.</summary>
    public List<AttachmentOnBone> Listed => All.Where(a => !a.Drawn).ToList();

    /// <summary>Where those drawn come from: "from the collection", "yours", "from the collection and yours"; "" when none is drawn.</summary>
    public string From
    {
        get
        {
            bool theirs = Drawn.Any(a => !a.Own), mine = Drawn.Any(a => a.Own);
            return theirs && mine ? "from the collection and yours" : theirs ? "from the collection" : mine ? "yours" : "";
        }
    }

    /// <summary>
    /// What the strip says when nothing is drawn: why. "" when something is.
    /// </summary>
    public string WhyNone
    {
        get
        {
            if (Drawn.Count > 0) return "";
            if (All.Count == 0)
                return $"The collection has no attachments for the {BoneName} yet (the team writes them in author mode), and you have none of your own.";
            List<AttachmentOnBone> drawable = All.Where(a => a.Drawn).ToList();
            if (drawable.Count > 0)
                return Alone.Length > 0 ? $"{Capital(Alone)} is not drawn on this scan." : Show == AttachmentShow.Origins ? "No origin is drawn on this scan: Insertions or Both shows the rest."
                    : Show == AttachmentShow.Insertions ? "No insertion is drawn on this scan: Origins or Both shows the rest." : "None is drawn on this scan.";
            return All.Count == 1 ? $"The {BoneName}’s one attachment is not drawn on this scan: {All[0].NotDrawn}"
                : $"None of the {BoneName}’s {All.Count} attachments is drawn on this scan: their landmarks are not marked here, or they are listed only.";
        }
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

/// <summary>Working out the attachments on the bone (S7-attach).</summary>
public static class FactAttachments
{
    /// <summary>
    /// The attachments on a scan of a bone: the collection's facts and the
    /// person's own of the kind "attaches here" about the bone (either side),
    /// each drawn where its fact says: on its landmark's marked area wherever
    /// that landmark is marked on this scan (every mark standing for it: a
    /// point, a line, an area or paint), or on the area painted for it when
    /// that is this scan's; otherwise listed only, saying why.
    /// </summary>
    /// <param name="marks">The scan's marks and measurements, shown or hidden.</param>
    /// <param name="show">Both, Origins or Insertions (<see cref="AttachmentShow"/>).</param>
    /// <param name="alone">One muscle shown alone, by its name; "" for all.</param>
    public static AttachmentPlan Of(ContentPack pack, IReadOnlyList<Fact> own, Bone bone, string scanId, IReadOnlyList<Annotation> marks,
        string show = AttachmentShow.Both, string alone = "")
    {
        string stem = ContentPack.StemOf(bone);
        List<AttachmentOnBone> all = new();
        IEnumerable<Fact> theirs = FactLookup.Of(pack, pack.Facts, stem).Where(f => f.Kind == FactKinds.Attaches);
        IEnumerable<Fact> mine = FactLookup.Of(pack, own, stem).Where(f => f.Kind == FactKinds.Attaches);
        foreach ((Fact fact, bool isOwn) in theirs.Select(f => (f, false)).Concat(mine.Select(f => (f, true))))
        {
            if (fact.What.Trim().Length == 0) continue;
            string place = fact.Landmark.Length > 0 && pack.LandmarkById(fact.Landmark) is { } landmark ? (landmark.En.Length > 0 ? landmark.En : landmark.Id) : "";
            List<string> on = new();
            string why = "";
            if (fact.Drawn == FactDrawing.OnLandmark && fact.Landmark.Length > 0)
            {
                on = marks.Where(m => LandmarkChecklist.MarkingKinds.Contains(m.Kind) && LandmarkChecklist.LandmarkOfMark(pack, bone, m) == fact.Landmark).Select(m => m.Id).ToList();
                if (on.Count == 0) why = $"its landmark, the {(place.Length > 0 ? place : fact.Landmark).ToLowerInvariant()}, is not marked on this scan.";
            }
            else if (fact.Drawn == FactDrawing.Painted)
            {
                if (fact.Scan != scanId) why = "it is painted on another scan.";
                else if (marks.FirstOrDefault(m => m.Id == fact.Feature && m.Kind == AnnotationKind.Brush) is { } painted) on.Add(painted.Id);
                else why = "the area painted for it is no longer on this scan.";
            }
            else why = "it is listed only, not drawn.";
            all.Add(new AttachmentOnBone
            {
                Fact = fact, Name = Capital(fact.What.Trim()), Role = fact.Role, Own = isOwn,
                Landmark = fact.Landmark, Place = place, MarkIds = on, NotDrawn = why,
            });
        }

        string wanted = AttachmentShow.All.Contains(show) ? show : AttachmentShow.Both;
        // One's own saying what one of the collection's says is drawn and counted once, as the collection's.
        List<AttachmentOnBone> shown = all.Where(a => a.Drawn && Shows(a, wanted, "")
            && !(a.Own && all.Any(c => !c.Own && c.Drawn && c.Fact.SaysWhat(a.Fact)))).ToList();
        List<AttachmentOnBone> drawn = shown.Where(a => Shows(a, wanted, alone)).ToList();
        List<AttachmentArea> areas = new();
        foreach (AttachmentOnBone attachment in drawn)
            foreach (string markId in attachment.MarkIds)
            {
                AttachmentArea? area = areas.FirstOrDefault(a => a.MarkId == markId && a.Role == attachment.Role);
                if (area == null) areas.Add(area = new AttachmentArea { MarkId = markId, Role = attachment.Role });
                // One name once on an area, though the collection and one's own both file it.
                if (area.Attachments.All(a => !a.Name.Equals(attachment.Name, StringComparison.OrdinalIgnoreCase))) area.Attachments.Add(attachment);
            }
        return new AttachmentPlan
        {
            All = all, Drawn = drawn, Shown = shown, Areas = areas, Show = wanted, Alone = alone,
            BoneName = Study.StudyNames.InSentence(FactLookup.BoneNameOfStem(pack, stem)),
        };
    }

    /// <summary>Whether an attachment is shown by Both, Origins or Insertions, and by one muscle alone.</summary>
    public static bool Shows(AttachmentOnBone attachment, string show, string alone) =>
        (alone.Length == 0 || attachment.Name.Equals(alone.Trim(), StringComparison.OrdinalIgnoreCase))
        && (show == AttachmentShow.Origins ? attachment.Role == FactRoles.Origin
            : show == AttachmentShow.Insertions ? attachment.Role == FactRoles.Insertion : true);

    /// <summary>The strip's counts, as words: "5 origins", "7 insertions", "1 not said".</summary>
    public static List<(string Role, string Words)> Counts(AttachmentPlan plan)
    {
        List<(string, string)> counts = new();
        if (plan.Origins > 0) counts.Add((FactRoles.Origin, Counted(plan.Origins, "origin")));
        if (plan.Insertions > 0) counts.Add((FactRoles.Insertion, Counted(plan.Insertions, "insertion")));
        if (plan.NotSaid > 0) counts.Add(("", $"{plan.NotSaid} not said"));
        return counts;
    }

    private static string Counted(int count, string word) => $"{count} {word}{(count == 1 ? "" : "s")}";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>
    /// Facts' list of the attachments on the bone, with no mark chosen
    /// (piece 10d-2; board S7-attach): those shown by Both, Origins or
    /// Insertions whose areas face the view, by role, each a row; those on
    /// the far side counted, in words; those not drawn on this scan, with
    /// why. <paramref name="facing"/> says whether an attachment's area (any
    /// of them) faces the view; <paramref name="seenFrom"/> is
    /// <see cref="AttachmentListing.Front"/> or <see cref="AttachmentListing.Behind"/>
    /// when the view looks at the scan's front or back (a scan whose views
    /// are set up), "" otherwise.
    /// </summary>
    public static AttachmentListing Listing(AttachmentPlan plan, Func<AttachmentOnBone, bool> facing, string seenFrom = "")
    {
        string here = seenFrom == AttachmentListing.Front ? "SEEN FROM THE FRONT" : seenFrom == AttachmentListing.Behind ? "SEEN FROM BEHIND" : "SEEN FROM HERE";
        string far = seenFrom == AttachmentListing.Front ? "SEEN FROM BEHIND" : seenFrom == AttachmentListing.Behind ? "SEEN FROM THE FRONT" : "ON THE FAR SIDE";
        List<AttachmentOnBone> near = plan.Shown.Where(facing).ToList();
        List<AttachmentOnBone> away = plan.Shown.Where(a => !facing(a)).ToList();
        List<AttachmentListGroup> groups = new();
        foreach ((string role, string word) in new[] { (FactRoles.Origin, "ORIGINS"), (FactRoles.Insertion, "INSERTIONS"), ("", "ORIGIN OR INSERTION NOT SAID") })
        {
            List<AttachmentOnBone> rows = near.Where(a => a.Role == role).ToList();
            if (rows.Count > 0) groups.Add(new AttachmentListGroup { Role = role, Heading = $"{word} · {rows.Count} {here}", Rows = rows });
        }
        List<string> awayWords = new();
        foreach ((string role, string one, string many) in new[] { (FactRoles.Origin, "origin", "origins"), (FactRoles.Insertion, "insertion", "insertions"), ("", "origin or insertion not said", "origin or insertion not said") })
        {
            List<string> names = away.Where(a => a.Role == role).Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count == 0) continue;
            int count = away.Count(a => a.Role == role);
            awayWords.Add(string.Join(", ", names.Select((n, i) => i == 0 && awayWords.Count == 0 ? n : Lower(n))) + $" ({(count == 1 ? one : many)})");
        }
        List<AttachmentOnBone> listed = plan.Listed.Where(a => Shows(a, plan.Show, "")).ToList();
        return new AttachmentListing
        {
            Groups = groups,
            AwayHeading = away.Count > 0 ? $"{far} · {away.Count}" : "",
            AwayWords = awayWords.Count > 0 ? string.Join("; ", awayWords) : "",
            Away = away,
            ListedHeading = listed.Count > 0 ? $"NOT DRAWN ON THIS SCAN · {listed.Count}" : "",
            ListedLines = listed.Select(a => $"{a.Label}: {a.NotDrawn}").ToList(),
            None = plan.Shown.Count == 0 ? (plan.Alone.Length > 0 || plan.WhyNone.Length == 0 ? NoneShown(plan) : plan.WhyNone) : "",
        };
    }

    /// <summary>Why Facts' list has no rows when the strip has some reason of its own to give none (one muscle alone that the choice hides).</summary>
    private static string NoneShown(AttachmentPlan plan) =>
        plan.Show == AttachmentShow.Origins ? "No origin is drawn on this scan: Insertions or Both shows the rest."
        : plan.Show == AttachmentShow.Insertions ? "No insertion is drawn on this scan: Origins or Both shows the rest." : "None is drawn on this scan.";

    /// <summary>A row's words in Facts' list: "Pronator teres · its humeral head", " · yours" after one's own.</summary>
    public static string RowWords(AttachmentOnBone attachment) =>
        attachment.Name + (attachment.Fact.Where.Trim().Length > 0 ? " · " + attachment.Fact.Where.Trim() : "") + (attachment.Own ? " · yours" : "");

    /// <summary>A name inside a list of names: its first letter small, unless the name begins with two capitals (an abbreviation).</summary>
    private static string Lower(string name) =>
        name.Length >= 2 && char.IsUpper(name[0]) && !char.IsUpper(name[1]) ? char.ToLowerInvariant(name[0]) + name[1..] : name;
}

/// <summary>One heading of Facts' list of the attachments: its role's rows ("ORIGINS · 5 SEEN FROM THE FRONT").</summary>
public sealed class AttachmentListGroup
{
    public string Role { get; init; } = "";
    public string Heading { get; init; } = "";
    public List<AttachmentOnBone> Rows { get; init; } = new();
}

/// <summary>Facts' list of the attachments on the bone (board S7-attach), worked out by <see cref="FactAttachments.Listing"/>.</summary>
public sealed class AttachmentListing
{
    /// <summary>The view looks at the scan's front, or its back.</summary>
    public const string Front = "front", Behind = "behind";
    /// <summary>Those facing the view, by role (origins, insertions, neither said), each group with rows.</summary>
    public List<AttachmentListGroup> Groups { get; init; } = new();
    /// <summary>"SEEN FROM BEHIND · 4" (or "ON THE FAR SIDE · 4"); "" with none.</summary>
    public string AwayHeading { get; init; } = "";
    /// <summary>"Infraspinatus, teres minor (insertions); triceps (origins)"; "" with none.</summary>
    public string AwayWords { get; init; } = "";
    public List<AttachmentOnBone> Away { get; init; } = new();
    /// <summary>"NOT DRAWN ON THIS SCAN · 1"; "" with none.</summary>
    public string ListedHeading { get; init; } = "";
    /// <summary>"Teres minor · insertion: its landmark, the greater tubercle, is not marked on this scan."</summary>
    public List<string> ListedLines { get; init; } = new();
    /// <summary>With nothing shown: why; "" otherwise.</summary>
    public string None { get; init; } = "";
}
