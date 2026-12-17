// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Globalization;
using System.Text;

namespace Bones.Core.Study;

/// <summary>
/// The keys a person's results are kept under (L-03, D-211): by what is
/// known, not by the scan it was asked on, so that a bone learnt on one
/// scan counts on every scan of it, and the left and right bones share one
/// record. Each answer also records the scan it was asked on, so that the
/// next time a scan not used last time can be chosen.
/// </summary>
public static class StudyKeys
{
    /// <summary>Naming it, and finding it on the bone; tracing it, painting it, and naming it among a labelled bone's pins (Stage 6).</summary>
    public const string SkillName = "name", SkillFind = "find", SkillTrace = "trace", SkillPaint = "paint", SkillLabel = "label";

    /// <summary>The bone without its side: "humerus" for the left or the right humerus. A tooth keeps its own id; a midline bone has no side.</summary>
    public static string BoneOf(Bone bone) => ContentPack.StemOf(bone);

    /// <summary>An id without its side's ending ("_l" or "_r").</summary>
    public static string WithoutSide(string id) =>
        id.EndsWith("_l", System.StringComparison.Ordinal) || id.EndsWith("_r", System.StringComparison.Ordinal) ? id[..^2] : id;

    /// <summary>Which bone this is.</summary>
    public static string BoneKey(Bone bone) => "bone:" + BoneOf(bone);

    /// <summary>Which side of the body this bone is from.</summary>
    public static string SideKey(Bone bone) => "side:" + BoneOf(bone);

    /// <summary>Which bone a close view of one of its parts is of (S1's "part of a bone").</summary>
    public static string PartKey(Bone bone) => "part:" + BoneOf(bone);

    /// <summary>Which bone a section through it is of (S1's "a section").</summary>
    public static string SectionKey(Bone bone) => "section:" + BoneOf(bone);

    /// <summary>Which bone a piece cut from one of its scans is of (pieces and Refit, PC-3).</summary>
    public static string PieceKey(Bone bone) => "piece:" + BoneOf(bone);

    /// <summary>The bone a key is about ("humerus" for "bone:humerus" or "landmark:humerus.head:name"), or empty.</summary>
    public static string BoneOfKey(string key)
    {
        string[] parts = key.Split(':');
        if (parts.Length < 2) return "";
        return parts[0] switch
        {
            "bone" or "side" or "part" or "section" or "piece" or "orient" or "mystery" or "label" or "own" or "fact" => parts[1],
            "landmark" => parts[1].Split('.')[0],
            _ => "",
        };
    }

    /// <summary>A landmark of the names catalogue, by its id, and the skill asked.</summary>
    public static string LandmarkKey(string landmarkId, string skill) => $"landmark:{landmarkId}:{skill}";

    /// <summary>A feature whose name is not in the catalogue (a person's own mark, or one not yet mapped): by its bone and its name.</summary>
    public static string OwnKey(Bone bone, string name, string skill) => $"own:{BoneOf(bone)}:{Word(name)}:{skill}";

    /// <summary>Which way this bone is turned (orient it, Stage 6).</summary>
    public static string OrientKey(Bone bone) => "orient:" + BoneOf(bone);

    /// <summary>Which bone a part of it is of, shown very close and then less close (the mystery bone, Stage 6).</summary>
    public static string MysteryKey(Bone bone) => "mystery:" + BoneOf(bone);

    /// <summary>Labelling this bone: the question as a whole. Each pin keeps its own result under its landmark's key with <see cref="SkillLabel"/>.</summary>
    public static string LabelKey(Bone bone) => "label:" + BoneOf(bone);

    /// <summary>A fact about a structure (Stage 10).</summary>
    public static string FactKey(string factId, string skill) => $"fact:{factId}:{skill}";

    /// <summary>
    /// A question beyond names (Stage 10), kept by bone, place and kind
    /// (S7-ask): "fact:humerus:humerus.greater_tubercle:attaches"; the place
    /// is the landmark, "bone" for the whole bone, a painted area
    /// ("paint:scan:feature"), and for whose attachment it is, the place and
    /// the muscle ("humerus.deltoid_tuberosity/deltoid"). The bone is its stem,
    /// so that a landmark of a set is known apart on each of its bones.
    /// </summary>
    public static string FactsKey(string stem, string place, string kindId) => $"fact:{stem}:{place}:{kindId}";

    /// <summary>A name as part of a key: lower case, accents plain, every run of anything but letters and digits one underscore.</summary>
    public static string Word(string name)
    {
        StringBuilder word = new();
        foreach (char c in name.Trim().ToLowerInvariant().Replace("æ", "ae").Replace("œ", "oe").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) word.Append(c);
            else if (word.Length > 0 && word[^1] != '_') word.Append('_');
        }
        return word.ToString().TrimEnd('_');
    }
}
