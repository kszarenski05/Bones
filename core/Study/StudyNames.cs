// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>
/// The names an answer is judged against (L-01, L-02): each bone's name as
/// the pack gives it, its US spelling, Latin, synonyms, eponyms and
/// everyday names, one entry for the left and the right bone together, each
/// tooth its own; and each bone's landmarks from the names catalogue
/// (landmarks.json), with every form of their names.
/// </summary>
public static class StudyNames
{
    /// <summary>A bone's name as it is said inside a sentence: "humerus", "rib 2", "atlas (C1)". One that begins with two capitals, or with a letter and a number, is kept: "T3 vertebra".</summary>
    public static string InSentence(string name)
    {
        string text = name.Trim();
        return text.Length > 1 && char.IsUpper(text[0]) && !char.IsUpper(text[1]) && !char.IsDigit(text[1]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;
    }

    /// <summary>The same with its article: "the humerus", "the T3 vertebra", "the atlas (C1)"; one that ends in its number has none: "rib 2".</summary>
    public static string WithThe(string name)
    {
        string text = InSentence(name);
        return text.Length == 0 || char.IsDigit(text[^1]) ? text : "the " + text;
    }

    /// <summary>Every bone and tooth of the pack, once each (a paired bone's two sides as one entry, by <see cref="StudyKeys.BoneOf"/>), in the pack's order.</summary>
    public static List<NameEntry> Bones(ContentPack pack) => Bones(pack, NameForms.Either);

    /// <summary>
    /// Every bone and tooth, once each, with the forms of its name a session
    /// counts: English (the pack's name, US spelling, synonyms, eponyms,
    /// everyday names), Latin (its Latin name and Latin synonyms; the
    /// English name stands in where there is no Latin), or either. The first
    /// form is the one shown.
    /// </summary>
    public static List<NameEntry> Bones(ContentPack pack, NameForms forms)
    {
        List<NameEntry> entries = new();
        HashSet<string> seen = new();
        foreach (Bone bone in pack.Bones)
        {
            string key = StudyKeys.BoneOf(bone);
            if (!seen.Add(key)) continue;
            entries.Add(new NameEntry(key, Forms(forms, pack.BoneName(bone), bone.Latin, new[] { bone.EnUs }.Concat(bone.Synonyms).Concat(bone.Eponyms).Concat(bone.Everyday), bone.LatinSynonyms)));
        }
        return entries;
    }

    /// <summary>A bone's name as a session shows it: Latin when Latin is chosen and there is one, otherwise the pack's English name.</summary>
    public static string Shown(ContentPack pack, Bone bone, NameForms forms) =>
        forms == NameForms.Latin && bone.Latin.Trim().Length > 0 ? bone.Latin.Trim() : pack.BoneName(bone);

    /// <summary>The names catalogue's landmarks of a bone as answers, each with every form of its name (L-01).</summary>
    public static List<NameEntry> Landmarks(ContentPack pack, Bone bone) => Landmarks(pack, bone, NameForms.Either);

    public static List<NameEntry> Landmarks(ContentPack pack, Bone bone, NameForms forms) =>
        pack.LandmarksOf(bone).Select(l => new NameEntry(l.Id, Forms(forms, l.En, l.Latin, new[] { l.EnUs }.Concat(l.Synonyms).Concat(l.Eponyms).Concat(l.Everyday), l.LatinSynonyms))).ToList();

    /// <summary>
    /// The forms of a name a session counts. Latin: the Latin name (the
    /// English one standing in where there is none) and its Latin synonyms;
    /// English: every English form; either: all of them. The first is the one shown.
    /// </summary>
    private static string[] Forms(NameForms forms, string english, string latin, IEnumerable<string> otherEnglish, IEnumerable<string>? otherLatin = null)
    {
        IEnumerable<string> latinOthers = otherLatin ?? Enumerable.Empty<string>();
        List<string> list = forms switch
        {
            NameForms.Latin => new List<string> { latin.Trim().Length > 0 ? latin : english }.Concat(latin.Trim().Length > 0 ? latinOthers : Enumerable.Empty<string>()).ToList(),
            NameForms.English => new List<string> { english }.Concat(otherEnglish).ToList(),
            _ => new List<string> { english, latin }.Concat(otherEnglish).Concat(latinOthers).ToList(),
        };
        return list.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToArray();
    }

    /// <summary>
    /// The catalogue's landmark a feature's name is a form of, on the
    /// feature's bone (tidied as answers are: "Greater Tubercle",
    /// "tuberculum majus"); empty when it is none of them, as a person's own
    /// name or one not in the catalogue yet. Mapping by hand comes with the
    /// landmark checklist (Stage 5).
    /// </summary>
    public static string LandmarkOf(ContentPack pack, Bone bone, string name)
    {
        string wanted = AnswerMatcher.Tidy(name).Compact;
        if (wanted.Length == 0) return "";
        foreach (NameEntry entry in Landmarks(pack, bone))
            if (entry.Forms.Any(f => AnswerMatcher.Tidy(f).Compact == wanted)) return entry.Id;
        return "";
    }

    /// <summary>What a feature is as an answer: its catalogue landmark's id, or "own:" with its bone and name for a name outside the catalogue.</summary>
    public static string FeatureId(ContentPack pack, Bone bone, string name)
    {
        string landmark = LandmarkOf(pack, bone, name);
        return landmark.Length > 0 ? landmark : $"own:{StudyKeys.BoneOf(bone)}:{StudyKeys.Word(name)}";
    }

    /// <summary>
    /// Every feature name a marked feature of a bone may be answered from
    /// (S1's "every feature name"): the catalogue's landmarks of the bone, in
    /// their order, then the names of features marked for study on any scan
    /// of the bone (either side) that are not in the catalogue, once each.
    /// </summary>
    public static List<NameEntry> FeaturesOf(ContentPack pack, Bone bone, IEnumerable<StudyScan> scans, NameForms forms = NameForms.Either)
    {
        List<NameEntry> entries = Landmarks(pack, bone, forms);
        HashSet<string> ids = new(entries.Select(e => e.Id));
        string stem = StudyKeys.BoneOf(bone);
        foreach (StudyScan scan in scans.Where(s => StudyKeys.BoneOf(s.Bone) == stem))
            foreach (Annotation feature in scan.Features.Where(StudyBuilder.CanAsk))
            {
                string id = FeatureId(pack, bone, feature.Name);
                if (ids.Add(id)) entries.Add(new NameEntry(id, feature.Name.Trim()));
            }
        return entries;
    }

    /// <summary>
    /// The side a typed answer must give for a bone: a tooth's always (it is
    /// part of its name); a paired bone's when the question asks for it;
    /// otherwise none.
    /// </summary>
    public static Side? SideWanted(Bone bone, bool askingSide) =>
        bone.Side is Side.Left or Side.Right && (bone.Kind == BoneKind.Tooth || askingSide) ? bone.Side : null;
}
