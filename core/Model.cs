// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;

namespace Bones.Core;

// The data model for a content pack. Nothing in this project knows about the
// game engine: it is plain C#, so it can be tested on its own and would
// survive a change of engine.

public enum Side { Midline, Left, Right }

public enum BoneKind { Bone, Tooth }

/// <summary>What a scan is an example of.</summary>
public enum SpecimenKind { Reference, Juvenile, Pathological }

public sealed class PackInfo
{
    public int Schema { get; init; }
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Species { get; init; } = "";
    public string Version { get; init; } = "";
    public string Language { get; init; } = "en";
    public string Notes { get; init; } = "";
}

/// <summary>
/// An anatomical element: "the left femur", "tooth 11". A bone is a concept;
/// the scans of it are its specimens.
/// </summary>
public sealed class Bone
{
    public string Id { get; init; } = "";
    public BoneKind Kind { get; init; } = BoneKind.Bone;
    public Side Side { get; init; } = Side.Midline;
    public string Latin { get; init; } = "";
    public List<string> Groups { get; init; } = new();
    public Dictionary<string, string> Attributes { get; init; } = new();

    // ---- The names catalogue (L-01): every form of the bone's name an answer may take. Its English name is in the pack's strings.
    /// <summary>Terminologia Anatomica 2's number, when the term comes from it.</summary>
    public string Ta2 { get; init; } = "";
    /// <summary>The US English name, where it differs from the UK one in the strings.</summary>
    public string EnUs { get; init; } = "";
    public List<string> Synonyms { get; init; } = new();
    /// <summary>Other Latin names for it (Terminologia Anatomica's own term where the pack's Latin differs, its Latin synonyms and older Latin terms): right answers when Latin is asked.</summary>
    public List<string> LatinSynonyms { get; init; } = new();
    public List<string> Eponyms { get; init; } = new();
    /// <summary>Everyday names: collar bone, shoulder blade, kneecap. Also how the import wizard recognises a scan's page.</summary>
    public List<string> Everyday { get; init; } = new();
    /// <summary>How the name is said, for speaking it (L-71).</summary>
    public string Say { get; init; } = "";
    /// <summary>Where its names come from: "TA2", a textbook.</summary>
    public List<string> Sources { get; init; } = new();
    /// <summary>Its two ends, for a bone that has them (pieces and Refit, PC-3): which piece holds which end. Null for a bone with none given.</summary>
    public BoneEnds? Ends { get; init; }
}

/// <summary>
/// A bone's two ends (bones.json's <c>ends</c>, PC-3 of pieces and Refit):
/// the direction of the body its first end points to in anatomical position
/// (<see cref="Toward"/>: superior, inferior, anterior or posterior), and
/// each end's name, as "the proximal end" is said: proximal and distal for
/// a long bone, sternal and vertebral for a rib. With a scan's views set up,
/// a piece cut from it is known to hold one end, the other, or neither.
/// </summary>
public sealed class BoneEnds
{
    /// <summary>The ways an end may point: the body's own, the same on either side.</summary>
    public static readonly string[] Ways = { "superior", "inferior", "anterior", "posterior" };

    /// <summary>The direction of the body the first end points to (one of <see cref="Ways"/>).</summary>
    public string Toward { get; init; } = "";
    /// <summary>The first end's name: "proximal".</summary>
    public string First { get; init; } = "";
    /// <summary>The other end's name: "distal".</summary>
    public string Second { get; init; } = "";

    /// <summary>The direction of the body the first end points to, or null when <see cref="Toward"/> is not one of <see cref="Ways"/>.</summary>
    public BodyDirection? Direction => Toward.Trim().ToLowerInvariant() switch
    {
        "superior" => BodyDirection.Superior,
        "inferior" => BodyDirection.Inferior,
        "anterior" => BodyDirection.Anterior,
        "posterior" => BodyDirection.Posterior,
        _ => null,
    };
}

/// <summary>A region or study set. Groups form a tree; a bone may sit in several.</summary>
public sealed class BoneGroup
{
    public string Id { get; init; } = "";
    public string? Parent { get; init; }
    public int Order { get; init; }
    /// <summary>A study set of bones easily confused (L-16): carpals, cuneiforms, metacarpals and metatarsals, vertebrae, ribs, molars.</summary>
    public bool Confusable { get; init; }
}

/// <summary>One real scan of one bone, with where it came from.</summary>
public sealed class Specimen
{
    public string Id { get; init; } = "";
    public string Bone { get; init; } = "";
    public SpecimenKind Kind { get; init; } = SpecimenKind.Reference;
    /// <summary>"adult", or the age or range the source states.</summary>
    public string Age { get; init; } = "";
    /// <summary>"typical", or the diagnosis the source states.</summary>
    public string Condition { get; init; } = "";
    /// <summary>Same value for every scan known to come from one person.</summary>
    public string Individual { get; init; } = "";
    public SpecimenMeshes Meshes { get; init; } = new();
    public Provenance Provenance { get; init; } = new();
    /// <summary>
    /// Anything about this scan that an anatomist still has to confirm, such as a
    /// side the source did not state. Empty once it has been checked.
    /// </summary>
    public string Review { get; init; } = "";
    /// <summary>
    /// A generic model of the bone, not a scan of a real bone (BodyParts3D's
    /// reference models, D-300): it gives every bone a model to look at and
    /// learn from, is always said to be generic, and comes after the bone's
    /// real scans wherever its scans are listed or one is chosen.
    /// </summary>
    public bool Generic { get; init; }
}

/// <summary>Mesh files for a specimen, as paths relative to the pack folder.</summary>
public sealed class SpecimenMeshes
{
    /// <summary>Full-resolution scan, loaded when one bone is examined closely.</summary>
    public string Inspect { get; init; } = "";
    /// <summary>Reduced mesh with baked detail, for normal viewing.</summary>
    public string Display { get; init; } = "";
    /// <summary>Lower levels of detail for whole-skeleton views.</summary>
    public List<string> Lods { get; init; } = new();
}

public sealed class Provenance
{
    public string Source { get; init; } = "";
    public string PageUrl { get; init; } = "";
    public string Licence { get; init; } = "";
    public string Attribution { get; init; } = "";
    public string Method { get; init; } = "";
    public string Resolution { get; init; } = "";
    public string Units { get; init; } = "";
    public string Downloaded { get; init; } = "";
    public List<string> Repairs { get; init; } = new();
    public string Notes { get; init; } = "";
}

/// <summary>A named feature on a bone's surface.</summary>
public sealed class Landmark
{
    /// <summary>"humerus.greater_tubercle": the bone without its side (or the set of bones it is shared by), a dot, and the name in lower case with underscores.</summary>
    public string Id { get; init; } = "";
    /// <summary>
    /// The bone without its side ("humerus"), so that both sides share the
    /// landmark; a tooth's or a midline bone's own id; or the id of a set of
    /// bones that share it (<see cref="LandmarkSet"/>: "vertebra" for the
    /// spinous process of every vertebra from C2 to L5).
    /// </summary>
    public string Bone { get; init; } = "";
    /// <summary>For a landmark of a set: the set's bones that do not have it (rib_11 and rib_12 have no tubercle).</summary>
    public List<string> Except { get; init; } = new();
    /// <summary>Terminologia Anatomica 2's number, when the term comes from it.</summary>
    public string Ta2 { get; init; } = "";
    public string Latin { get; init; } = "";
    /// <summary>Other Latin names for it (Terminologia Anatomica's Latin synonyms and older Latin terms): right answers when Latin is asked.</summary>
    public List<string> LatinSynonyms { get; init; } = new();
    /// <summary>The English name as shown (UK spelling).</summary>
    public string En { get; init; } = "";
    /// <summary>The US English name, where it differs.</summary>
    public string EnUs { get; init; } = "";
    public List<string> Synonyms { get; init; } = new();
    public List<string> Eponyms { get; init; } = new();
    public List<string> Everyday { get; init; } = new();
    /// <summary>The kind of marking: foramen, fossa, process, tubercle and so on (<see cref="Landmark.Markings"/>).</summary>
    public string Marking { get; init; } = "";
    /// <summary>The kind of mark that suits it on a scan: point, line, area or brush.</summary>
    public string Mark { get; init; } = "";
    /// <summary>Its place in a walk round the bone.</summary>
    public int Order { get; init; }
    /// <summary>Asked about in study sessions. A structure not seen on dry bone is kept, not asked.</summary>
    public bool Study { get; init; } = true;
    /// <summary>Among what every student is expected to know (L-20).</summary>
    public bool Core { get; init; }
    public string Note { get; init; } = "";
    public List<string> Sources { get; init; } = new();
    /// <summary>How it is said, for speaking it (L-71).</summary>
    public string Say { get; init; } = "";

    /// <summary>The kinds of marking a landmark may be.</summary>
    public static readonly string[] Markings =
    {
        "foramen", "fossa", "process", "tubercle", "tuberosity", "condyle", "epicondyle", "facet", "notch", "groove", "sulcus", "line", "crest", "spine",
        "border", "margin", "surface", "canal", "head", "neck", "body", "shaft", "ramus", "angle", "eminence", "fissure", "meatus", "sinus", "trochanter",
        "malleolus", "protuberance", "fovea", "pit", "ridge", "arch", "lamina", "pedicle", "suture", "hiatus", "aperture", "incisure", "trochlea",
        "capitulum", "impression", "other",
    };

    /// <summary>The kinds of mark that suit a landmark on a scan.</summary>
    public static readonly string[] Marks = { "point", "line", "area", "brush" };
}

/// <summary>
/// Bones that share landmarks (the names catalogue, landmarks.json): the
/// numbered bones that Terminologia Anatomica names as one kind (every
/// vertebra from C2 to L5 has a spinous process; every rib a head; every
/// tooth a crown). A landmark held by a set is one landmark, asked and kept
/// as one, on each of its bones.
/// </summary>
public sealed class LandmarkSet
{
    /// <summary>Lower-case letters, digits and underscores, as a bone's id without its side is, and never one of them: "vertebra", "rib".</summary>
    public string Id { get; init; } = "";
    /// <summary>The kind of bone in English, as Terminologia Anatomica names it: "Vertebra", "Rib".</summary>
    public string En { get; init; } = "";
    public string Latin { get; init; } = "";
    /// <summary>Terminologia Anatomica 2's number for the kind, when it has one.</summary>
    public string Ta2 { get; init; } = "";
    /// <summary>Its bones, each without its side (rib_2, not rib_2_l; a tooth by its own id).</summary>
    public List<string> Bones { get; init; } = new();
    public string Note { get; init; } = "";
}

/// <summary>Two bones that meet.</summary>
public sealed class Joint
{
    public string Id { get; init; } = "";
    public string BoneA { get; init; } = "";
    public string BoneB { get; init; } = "";
    public string Type { get; init; } = "";
}

public enum IssueSeverity { Warning, Error }

public sealed record PackIssue(IssueSeverity Severity, string File, string Message)
{
    public override string ToString() => $"{Severity}: {File}: {Message}";
}
