// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>Whose facts the questions beyond names are asked from (S7-plan): the collection's, the person's own (those ticked "Ask me about it"), or both.</summary>
public enum FactsFrom
{
    Collection,
    Own,
    Both,
}

/// <summary>One name given in answer to a question with several right answers (typed, ticked, or chosen from every name), as judged.</summary>
public sealed class NamedAnswer
{
    /// <summary>The name as given (typed, or the choice's words).</summary>
    public string Given { get; init; } = "";
    /// <summary>The right answer it named (its entry's id); empty when it names none of them.</summary>
    public string RightId { get; init; } = "";
    /// <summary>Right; Close for a slip in its spelling (accepted or not, as for one name, D-213); Wrong for a name that does not belong.</summary>
    public AnswerMark Mark { get; init; }
    /// <summary>It counts: right, or right with a slip the spelling setting accepts.</summary>
    public bool Accepted { get; init; }
    /// <summary>A typed name's verdict, or null.</summary>
    public AnswerVerdict? Verdict { get; init; }
    /// <summary>The right spelling, when it was spelt otherwise.</summary>
    public string SpeltAs { get; init; } = "";
}

/// <summary>A question with several right answers, judged as a whole (D-275, answer 4 and reading j).</summary>
public sealed class ListVerdict
{
    public AnswerMark Mark { get; init; }
    /// <summary>Every right one named, none that does not belong, each spelt right or with a slip the setting accepts.</summary>
    public bool Right { get; init; }
    public IReadOnlyList<NamedAnswer> Named { get; init; } = Array.Empty<NamedAnswer>();
    /// <summary>The right answers not named, as shown.</summary>
    public IReadOnlyList<string> Missed { get; init; } = Array.Empty<string>();
    /// <summary>The names given that do not belong.</summary>
    public IReadOnlyList<string> NotBelonging { get; init; } = Array.Empty<string>();
    /// <summary>"Right: all three.", "Not quite: 2 of 3. Missed: teres minor."</summary>
    public string Advice { get; init; } = "";
    /// <summary>The first sentence of <see cref="Advice"/>, the verdict as a session shows it: "Right: all three.", "Not quite: 2 of 3.", "Nothing named: there are three."</summary>
    public string Head { get; init; } = "";
    /// <summary>The rest of <see cref="Advice"/>: what was missed, what does not belong, a spelling pointed out.</summary>
    public string Rest { get; init; } = "";
}

/// <summary>
/// The study mode's questions beyond names (Stage 10, L-21; page S7 as
/// answered, D-275): asked from the facts, the collection's or the person's
/// own, on a scan where the landmark is marked (or, for what kind of bone
/// it is, with no scan at all). A question may have several right answers:
/// it is right only when all of them are named, and it says how many.
/// Results are kept by bone, landmark and kind (<see cref="StudyKeys.FactsKey"/>).
/// </summary>
public static class StudyFacts
{
    /// <summary>The kinds of bone offered for "What kind of bone is it?", always all of them (S7-plan: 5 choices); any other kind named in a fact joins them.</summary>
    public static readonly string[] BoneKinds = { "Long bone", "Short bone", "Flat bone", "Irregular bone", "Sesamoid bone" };

    /// <summary>The fewest wrong choices beside the right ones, when there are that many to offer, so that ticking every choice is never right.</summary>
    public const int FewestWrong = 2;

    /// <summary>The facts a session draws on: the collection's, the person's own that are ticked "Ask me about it", or both.</summary>
    public static List<Fact> Drawn(ContentPack pack, FactsFrom from, IReadOnlyList<Fact>? own)
    {
        List<Fact> facts = new();
        if (from != FactsFrom.Own) facts.AddRange(pack.Facts);
        if (from != FactsFrom.Collection && own != null) facts.AddRange(own.Where(f => f.Ask));
        return facts;
    }

    /// <summary>The fact kind a question kind is asked from; empty for a kind not asked from facts.</summary>
    public static string FactKindOf(QuestionKind kind) => kind switch
    {
        QuestionKind.AttachesHere or QuestionKind.WhoseAttachment => FactKinds.Attaches,
        QuestionKind.PassesHere => FactKinds.Passes,
        QuestionKind.MeetsSurface => FactKinds.Meets,
        QuestionKind.AtRiskIfBreaks => FactKinds.Breaks,
        QuestionKind.KindOfBone => FactKinds.KindOfBone,
        _ => "",
    };

    /// <summary>A question kind asked from the facts (the planner's Beyond names, which also holds two kinds that cannot be asked yet).</summary>
    public static bool IsFactKind(QuestionKind kind) => FactKindOf(kind).Length > 0;

    /// <summary>A mark that can show where a landmark is: a point, line, area or painted area with a name of its own (marked for study or not).</summary>
    public static bool CanPoint(Annotation feature) =>
        feature.Name.Trim().Length > 0
        && !StudyBuilder.HasDefaultName(feature)
        && feature.Kind is AnnotationKind.Point or AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Brush
        && (feature.Kind != AnnotationKind.Brush || feature.Painted.Count > 0);

    /// <summary>A fact's name as an answer's id: its words, lower case ("teres_minor"); for the bone met, its stem.</summary>
    public static string AnswerId(Fact fact) => fact.Kind == FactKinds.Meets ? fact.Meets.Trim() : StudyKeys.Word(fact.What);

    /// <summary>The bones (without their side) whose facts a session may ask: those ticked in the outline or a study set, and those of the scans in scope.</summary>
    public static List<string> StemsInScope(ContentPack pack, StudyOptions options, IEnumerable<StudyScan> inScope)
    {
        HashSet<string> regions = new(options.Regions), leftOut = new(options.LeftOut);
        List<string> stems = new();
        foreach (Bone bone in pack.Bones)
        {
            if (!StudyPlanner.InOutline(pack, bone, regions, leftOut) && !(options.Sets.Count > 0 && StudyPlanner.InSets(pack, bone, options.Sets))) continue;
            string stem = ContentPack.StemOf(bone);
            if (!stems.Contains(stem)) stems.Add(stem);
        }
        foreach (StudyScan scan in inScope)
        {
            string stem = ContentPack.StemOf(scan.Bone);
            if (!stems.Contains(stem)) stems.Add(stem);
        }
        return stems;
    }

    /// <summary>
    /// Every question beyond names these choices could ask (before one is
    /// taken for each thing known): for each bone in scope, its facts grouped
    /// by landmark and kind, each group one question whose right answers are
    /// all its facts' names, asked on each scan in scope where the landmark
    /// is marked (or on the scan its painted area is on); what kind of bone
    /// it is on each scan of the bone in scope, or with no scan when there is none.
    /// </summary>
    public static List<Question> Questions(ContentPack pack, List<StudyScan> inScope, StudyOptions options, IReadOnlyList<Fact>? own, Random random)
    {
        List<Question> questions = new();
        bool anyOn = StudyKinds.All.Any(k => IsFactKind(k.Kind) && options.Asks(k.Kind));
        if (!anyOn) return questions;
        List<Fact> facts = Drawn(pack, options.FactsFrom, own);
        if (facts.Count == 0) return questions;

        foreach (string stem in StemsInScope(pack, options, inScope))
        {
            List<Fact> ofBone = FactLookup.Of(pack, facts, stem);
            if (ofBone.Count == 0) continue;
            List<StudyScan> scans = inScope.Where(s => ContentPack.StemOf(s.Bone) == stem).ToList();
            Bone? bone = scans.Select(s => s.Bone).FirstOrDefault() ?? pack.Bones.FirstOrDefault(b => ContentPack.StemOf(b) == stem);
            if (bone == null) continue;
            string region = StudyPlanner.RegionOf(pack, bone);

            foreach (QuestionKind kind in new[] { QuestionKind.AttachesHere, QuestionKind.PassesHere, QuestionKind.MeetsSurface, QuestionKind.AtRiskIfBreaks })
            {
                if (!options.Asks(kind)) continue;
                string factKind = FactKindOf(kind);
                // One question for each landmark (or each painted area of a fact about the whole bone): all its facts of this kind are its right answers.
                foreach (IGrouping<string, Fact> place in ofBone.Where(f => f.Kind == factKind && AnswerId(f).Length > 0).GroupBy(PlaceOf).Where(g => g.Key.Length > 0))
                {
                    List<Fact> group = place.ToList();
                    foreach ((StudyScan scan, List<string> features) in WhereShown(pack, scans, group[0]))
                    {
                        if (Ask(pack, kind, stem, bone, scan, features, group, facts, inScope, options, region, random) is { } question) questions.Add(question);
                    }
                }
            }

            if (options.Asks(QuestionKind.WhoseAttachment))
            {
                // One attachment's area alone: painted on a scan, or the landmark's marked area when no other attachment shares it.
                List<Fact> attaching = ofBone.Where(f => f.Kind == FactKinds.Attaches && AnswerId(f).Length > 0).ToList();
                foreach (Fact fact in attaching)
                {
                    bool painted = fact.Drawn == FactDrawing.Painted && fact.Scan.Length > 0 && fact.Feature.Length > 0;
                    bool alone = fact.Drawn == FactDrawing.OnLandmark && fact.Landmark.Length > 0
                        && attaching.Where(f => f.Landmark == fact.Landmark).Select(AnswerId).Distinct().Count() == 1;
                    if (!painted && !alone) continue;
                    foreach ((StudyScan scan, List<string> features) in WhereShown(pack, scans, fact))
                    {
                        if (Ask(pack, QuestionKind.WhoseAttachment, stem, bone, scan, features, new List<Fact> { fact }, facts, inScope, options, region, random) is { } question)
                            questions.Add(question);
                    }
                }
            }

            if (options.Asks(QuestionKind.KindOfBone))
            {
                List<Fact> kinds = ofBone.Where(f => f.Kind == FactKinds.KindOfBone && f.Landmark.Length == 0 && AnswerId(f).Length > 0).ToList();
                if (kinds.Count == 0) continue;
                // On each scan of the bone in scope; with none, with no scan (the bone named in the question).
                IEnumerable<StudyScan?> on = scans.Count > 0 ? scans : new StudyScan?[] { null };
                foreach (StudyScan? scan in on)
                {
                    if (Ask(pack, QuestionKind.KindOfBone, stem, bone, scan, new List<string>(), kinds, facts, inScope, options, region, random) is { } question) questions.Add(question);
                }
            }
        }
        return questions;
    }

    /// <summary>
    /// Why a kind beyond names would ask nothing with these choices: not
    /// askable yet; no facts of its kind from the facts chosen; no scans;
    /// only the right names to choose from; or what it needs.
    /// </summary>
    public static string WhyNone(ContentPack pack, StudyKind kind, StudyOptions options, IReadOnlyList<Fact>? own, IReadOnlyList<StudyScan> inScope)
    {
        if (kind.NotYet) return kind.NeedsText;
        string factKind = FactKindOf(kind.Kind);
        if (!Drawn(pack, options.FactsFrom, own).Any(f => f.Kind == factKind))
            return options.FactsFrom switch
            {
                FactsFrom.Collection => "The collection has no such facts yet: the team writes them in author mode.",
                FactsFrom.Own => "None of your own facts of this kind is ticked Ask me about it.",
                _ => "No such facts yet, in the collection or among your own ticked Ask me about it.",
            };
        if (kind.Kind != QuestionKind.KindOfBone && inScope.Count == 0) return "No scans in what is chosen.";
        if (options.AnswerChoice(kind.Id).Answer == AnswerMode.Choices)
        {
            StudyOptions typed = options.Copy();
            foreach (StudyKind other in StudyKinds.All) typed.Choice(other.Id).On = other.Id == kind.Id;
            typed.Choice(kind.Id).Answer = AnswerMode.Typed;
            if (Questions(pack, inScope.ToList(), typed, own, new Random(1)).Count > 0)
                return "Only the right names to choose from: answer typed or from every name, or write more facts.";
        }
        return kind.NeedsText;
    }

    /// <summary>Where a fact is "here": its landmark; for a fact about the whole bone drawn on a painted area, that area; otherwise nowhere (it cannot be pointed at).</summary>
    public static string PlaceOf(Fact fact) =>
        fact.Landmark.Length > 0 ? fact.Landmark
        : fact.Drawn == FactDrawing.Painted && fact.Scan.Length > 0 && fact.Feature.Length > 0 ? "paint:" + fact.Scan + ":" + fact.Feature
        : "";

    /// <summary>
    /// The scans a fact can be asked on, each with the features that show
    /// where: its painted area on its own scan, when that scan is in scope
    /// and has it; else every scan where its landmark is marked.
    /// </summary>
    public static List<(StudyScan Scan, List<string> Features)> WhereShown(ContentPack pack, IEnumerable<StudyScan> scans, Fact fact)
    {
        List<(StudyScan, List<string>)> found = new();
        foreach (StudyScan scan in scans)
        {
            List<string> features;
            if (fact.Drawn == FactDrawing.Painted && fact.Scan == scan.Specimen.Id
                && scan.Features.FirstOrDefault(f => f.Id == fact.Feature) is { } paint && CanPoint(paint))
                features = new List<string> { paint.Id };
            else if (fact.Landmark.Length > 0)
                features = scan.Features.Where(f => CanPoint(f) && StudyNames.LandmarkOf(pack, scan.Bone, f.Name) == fact.Landmark).Select(f => f.Id).ToList();
            else features = new List<string>();
            if (features.Count > 0) found.Add((scan, features));
        }
        return found;
    }

    /// <summary>Every name the answers to a kind may be given from: the bones for what meets a surface; the kinds of bone; otherwise every name of that kind in the facts drawn on, once each.</summary>
    public static List<NameEntry> NamesFor(ContentPack pack, QuestionKind kind, IEnumerable<Fact> facts, NameForms forms)
    {
        string factKind = FactKindOf(kind);
        if (kind == QuestionKind.MeetsSurface)
        {
            List<NameEntry> bones = StudyNames.Bones(pack, forms);
            // A set of bones met (every vertebra) is a name of its own.
            foreach (string met in facts.Where(f => f.Kind == FactKinds.Meets).Select(f => f.Meets.Trim()).Where(m => m.Length > 0).Distinct())
                if (!bones.Any(b => b.Id == met)) bones.Add(new NameEntry(met, FactLookup.BoneNameOfStem(pack, met)));
            return bones;
        }
        List<NameEntry> entries = new();
        if (kind == QuestionKind.KindOfBone)
            foreach (string name in BoneKinds) entries.Add(new NameEntry(StudyKeys.Word(name), name));
        foreach (Fact fact in facts.Where(f => f.Kind == factKind))
        {
            string id = AnswerId(fact);
            if (id.Length == 0 || entries.Any(e => e.Id == id)) continue;
            entries.Add(new NameEntry(id, Capitalised(fact.What.Trim())));
        }
        return entries;
    }

    private static Question? Ask(ContentPack pack, QuestionKind kind, string stem, Bone bone, StudyScan? scan, List<string> features, List<Fact> group,
        List<Fact> facts, List<StudyScan> inScope, StudyOptions options, string region, Random random)
    {
        StudyKind about = StudyKinds.Of(kind);
        KindChoice choice = options.AnswerChoice(about.Id);
        List<NameEntry> names = NamesFor(pack, kind, facts, choice.Names);
        // The right answers: each name once, in the file's order.
        List<string> rightIds = group.Select(AnswerId).Where(id => id.Length > 0).Distinct().ToList();
        List<NameEntry> rights = rightIds.Select(id => names.FirstOrDefault(n => n.Id == id) ?? new NameEntry(id, id)).ToList();
        if (rights.Count == 0) return null;

        // Wrong ones to choose from: the same kind's names nearest first (this bone's other places, then its region, then anywhere); the kinds of bone are offered whole.
        List<string> choices = rights.Select(r => r.Shown).ToList();
        if (kind == QuestionKind.KindOfBone)
        {
            foreach (NameEntry entry in names.Where(n => !rightIds.Contains(n.Id))) choices.Add(entry.Shown);
        }
        else
        {
            int wanted = Math.Max(StudyBuilder.ChoiceCount, rights.Count + FewestWrong);
            foreach (List<string> ring in WrongRings(pack, kind, stem, bone, facts, names, rightIds))
            {
                List<string> others = ring.Where(n => !choices.Contains(n, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                StudyBuilder.Shuffle(others, random);
                foreach (string other in others)
                {
                    if (choices.Count >= wanted) break;
                    choices.Add(other);
                }
                if (choices.Count >= wanted) break;
            }
        }
        // From choices with nothing wrong to offer there is no question to ask; typed or from every name, there is.
        bool noWrong = choices.Count <= rights.Count;
        if (noWrong && choice.Answer == AnswerMode.Choices) return null;
        bool climbs = choice.Answer == AnswerMode.Climb;
        int floor = noWrong ? StudyClimb.EveryName : StudyClimb.FourChoices;
        StudyBuilder.Shuffle(choices, random);
        List<int> rightAt = rights.Select(r => choices.FindIndex(c => string.Equals(c, r.Shown, StringComparison.OrdinalIgnoreCase))).ToList();

        string landmark = group[0].Landmark;
        string place = PlaceOf(group[0]);
        string where = kind == QuestionKind.KindOfBone ? "bone"
            : kind == QuestionKind.WhoseAttachment ? (place.Length > 0 ? place : "bone") + "/" + rightIds[0]
            : place;
        string landmarkName = landmark.Length > 0 && pack.LandmarkById(landmark) is { } known && known.En.Trim().Length > 0 ? Capitalised(known.En.Trim()) : "";
        string boneName = StudyNames.Shown(pack, bone, NameForms.English);
        string what = landmarkName.Length > 0 ? landmarkName : kind == QuestionKind.KindOfBone ? boneName : boneName + ", a painted area";
        Question question = new()
        {
            Kind = kind,
            Key = StudyKeys.FactsKey(stem, where, about.Id),
            SpecimenId = scan?.Specimen.Id ?? "",
            BoneId = scan?.Bone.Id ?? stem,
            FeatureIds = features,
            Prompt = Prompt(kind, rights.Count, group[0].Role, scan == null ? boneName : ""),
            Choices = choices,
            Correct = rightAt[0],
            Rights = rightAt,
            Answer = string.Join(", ", rights.Select(r => r.Shown)),
            Thing = what + ": " + Asked(kind),
            Note = string.Join("\n", group.Select(f => FactLookup.Line(pack, f)).Where(l => l.Trim().Length > 0)),
            Mode = climbs ? AnswerMode.Choices : choice.Answer,
            Climbs = climbs,
            RungFloor = floor,
            Names = choice.Names,
            RightId = rightIds[0],
            RightIds = rightIds,
            RightNames = rights.Select(r => r.Shown).ToList(),
            NameList = names,
            FactIds = group.Select(f => f.Id).ToList(),
            Landmark = landmark,
            Hint = rights.Count == 1 && options.Hints == HintKind.FirstLetter && rights[0].Shown.FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0'
                ? $"It starts with “{char.ToUpperInvariant(c)}”." : "",
            Region = region,
            Start = scan != null ? StudyViews.StartFor(options.Start, scan.SetUp, random) : new StartSpec(),
        };
        return climbs ? StudyClimb.Place(question, floor) : question;
    }

    /// <summary>Wrong answers to offer, nearest first: the same kind's names at this bone's other places, then on the bones of its region, then anywhere; for what meets a surface, the bones this one meets elsewhere, then its region's, then any bone.</summary>
    private static IEnumerable<List<string>> WrongRings(ContentPack pack, QuestionKind kind, string stem, Bone bone, List<Fact> facts, List<NameEntry> names, List<string> rightIds)
    {
        string factKind = FactKindOf(kind);
        string Shown(string id) => names.FirstOrDefault(n => n.Id == id)?.Shown ?? id;
        List<Fact> sameKind = facts.Where(f => f.Kind == factKind && !rightIds.Contains(AnswerId(f)) && AnswerId(f).Length > 0).ToList();
        yield return sameKind.Where(f => FactLookup.HoldsFor(pack, f, stem)).Select(f => Shown(AnswerId(f))).ToList();
        HashSet<string> regionStems = new();
        string region = StudyPlanner.RegionOf(pack, bone);
        if (region.Length > 0) foreach (Bone other in pack.BonesInGroup(region)) regionStems.Add(ContentPack.StemOf(other));
        yield return sameKind.Where(f => regionStems.Any(s => FactLookup.HoldsFor(pack, f, s))).Select(f => Shown(AnswerId(f))).ToList();
        yield return sameKind.Select(f => Shown(AnswerId(f))).ToList();
        if (kind == QuestionKind.MeetsSurface)
        {
            yield return regionStems.Where(s => s != stem && !rightIds.Contains(s)).Select(Shown).ToList();
            yield return names.Where(n => n.Id != stem && !rightIds.Contains(n.Id)).Select(n => n.Shown).ToList();
        }
    }

    /// <summary>The question in words, saying how many right answers it has.</summary>
    public static string Prompt(QuestionKind kind, int rights, string role = "", string boneNamed = "")
    {
        string asks = kind switch
        {
            QuestionKind.AttachesHere => "What attaches here?",
            QuestionKind.WhoseAttachment => role == FactRoles.Origin ? "Whose origin is this?" : role == FactRoles.Insertion ? "Whose insertion is this?" : "Whose attachment is this?",
            QuestionKind.PassesHere => "What passes here?",
            QuestionKind.MeetsSurface => "What meets this surface?",
            QuestionKind.AtRiskIfBreaks => "What is at risk if this breaks?",
            QuestionKind.KindOfBone => boneNamed.Length > 0 ? $"What kind of bone is the {Lower(boneNamed)}?" : "What kind of bone is it?",
            _ => "",
        };
        if (kind is QuestionKind.WhoseAttachment || (kind == QuestionKind.KindOfBone && rights == 1)) return asks;
        return asks + " " + HowMany(rights);
    }

    /// <summary>"Name it: there is one.", "Name both.", "Name all three."</summary>
    public static string HowMany(int count) => count switch
    {
        <= 1 => "Name it: there is one.",
        2 => "Name both.",
        _ => $"Name all {Number(count)}.",
    };

    /// <summary>What is known, as the results name it after the place: "Greater tubercle: what attaches".</summary>
    public static string Asked(QuestionKind kind) => kind switch
    {
        QuestionKind.AttachesHere => "what attaches",
        QuestionKind.WhoseAttachment => "whose attachment",
        QuestionKind.PassesHere => "what passes",
        QuestionKind.MeetsSurface => "what meets it",
        QuestionKind.AtRiskIfBreaks => "what is at risk if it breaks",
        QuestionKind.KindOfBone => "what kind of bone",
        _ => "",
    };

    // ---- An exam paper's second part from the collection's facts (D-274 g; 10b-2).

    /// <summary>
    /// The kinds an exam paper's second part may ask about the structure
    /// pinned: what attaches, passes or meets there, and what is at risk if it
    /// breaks. What kind of bone it is asks of the bone, and whose attachment
    /// of an area of its own, not of the structure named in the first part.
    /// </summary>
    public static readonly QuestionKind[] PaperKinds = { QuestionKind.AttachesHere, QuestionKind.PassesHere, QuestionKind.MeetsSurface, QuestionKind.AtRiskIfBreaks };

    /// <summary>The kinds a second part may ask, by their ids (attaches, passes, meets, breaks).</summary>
    public static IReadOnlyList<string> PaperKindIds => PaperKinds.Select(k => StudyKinds.Of(k).Id).ToList();

    /// <summary>
    /// The collection's facts "here" at a mark: those of the landmark the mark
    /// is named as (either side, any of its names), and those about the whole
    /// bone drawn on this very painted area. Never a person's own facts: a
    /// paper goes to a file and is sat by others, who share only the collection.
    /// </summary>
    public static List<Fact> FactsAt(ContentPack pack, StudyScan scan, Annotation mark)
    {
        string stem = ContentPack.StemOf(scan.Bone);
        string landmark = StudyNames.LandmarkOf(pack, scan.Bone, mark.Name);
        return FactLookup.Of(pack, pack.Facts, stem).Where(f =>
            (f.Landmark.Length > 0 && f.Landmark == landmark)
            || (f.Landmark.Length == 0 && f.Drawn == FactDrawing.Painted && f.Scan == scan.Specimen.Id && f.Feature.Length > 0 && f.Feature == mark.Id)).ToList();
    }

    /// <summary>The kinds (by id, in <see cref="PaperKinds"/>' order) a second part could ask at a mark from the collection's facts.</summary>
    public static List<string> PaperKindsAt(ContentPack pack, StudyScan scan, Annotation mark)
    {
        List<Fact> here = FactsAt(pack, scan, mark);
        return PaperKinds.Where(k => here.Any(f => f.Kind == FactKindOf(k) && AnswerId(f).Length > 0)).Select(k => StudyKinds.Of(k).Id).ToList();
    }

    /// <summary>
    /// An exam paper's second part asked from the collection's facts about the
    /// structure pinned: the question those facts of the kind ask (all their
    /// names its right answers, all to be named, the question saying how
    /// many), typed as a paper is, judged by <see cref="JudgeTyped"/> with the
    /// paper's spelling. An empty <paramref name="kindId"/> takes the first
    /// kind the facts hold. Null when they hold none of it. The caller makes
    /// it the station's second part (its number, pin, time and scan).
    /// </summary>
    public static Question? PaperPart(ContentPack pack, StudyScan scan, Annotation mark, string kindId, StudyOptions? from, Random random)
    {
        List<Fact> here = FactsAt(pack, scan, mark);
        foreach (QuestionKind kind in PaperKinds)
        {
            StudyKind about = StudyKinds.Of(kind);
            if (kindId.Length > 0 && about.Id != kindId) continue;
            List<Fact> ofKind = here.Where(f => f.Kind == FactKindOf(kind) && AnswerId(f).Length > 0).ToList();
            if (ofKind.Count == 0) continue;
            // One place: the landmark's facts, else those drawn on the painted area.
            string place = PlaceOf(ofKind.FirstOrDefault(f => f.Landmark.Length > 0) ?? ofKind[0]);
            List<Fact> group = ofKind.Where(f => PlaceOf(f) == place).ToList();
            StudyOptions typed = (from ?? new StudyOptions()).Copy();
            typed.Choice(about.Id).Answer = AnswerMode.Typed;
            typed.Hints = HintKind.Off;
            string stem = ContentPack.StemOf(scan.Bone);
            return Ask(pack, kind, stem, scan.Bone, scan, new List<string> { mark.Id }, group, pack.Facts.ToList(), new List<StudyScan> { scan }, typed,
                StudyPlanner.RegionOf(pack, scan.Bone), random);
        }
        return null;
    }

    /// <summary>
    /// The names in one typed box (a paper's second part has one): split at
    /// commas, semicolons, new lines, "and", "&amp;" and "+", so that
    /// "supraspinatus, infraspinatus and teres minor" is three names. A piece
    /// that is itself one of the names it may be answered from is kept whole,
    /// "and" and all.
    /// </summary>
    public static List<string> NamesIn(Question question, string typed)
    {
        List<string> names = new();
        foreach (string piece in (typed ?? "").Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string whole = System.Text.RegularExpressions.Regex.Replace(piece, @"^(?:and|&|\+)\s+", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            if (whole.Length == 0) continue;
            if (IsAName(question, whole)) { names.Add(whole); continue; }
            string[] parts = System.Text.RegularExpressions.Regex.Split(whole, @"\s+(?:and)\s+|\s*[&+]\s*", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                .Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
            names.AddRange(parts.Length > 0 ? parts : new[] { whole });
        }
        return names;
    }

    private static bool IsAName(Question question, string piece)
    {
        string wanted = AnswerMatcher.Tidy(piece).Compact;
        return wanted.Length > 0 && question.NameList.Any(e => e.Forms.Any(f => AnswerMatcher.Tidy(f).Compact == wanted));
    }

    // ---- Judging several right answers (D-275 j).

    /// <summary>
    /// Names typed, one by one: each judged by the one answer matcher as one
    /// name is (D-213), against the right ones not yet named. Right only when
    /// every right one is named and none that does not belong; a slip the
    /// spelling setting accepts keeps it right (marked close, as for one
    /// name); a name spelt further than the setting allows makes it close
    /// but not right. A name given twice counts once.
    /// </summary>
    public static ListVerdict JudgeTyped(Question question, IEnumerable<string> typed, Spelling spelling)
    {
        List<NamedAnswer> named = new();
        HashSet<string> taken = new();
        foreach (string text in typed.Select(t => t.Trim()).Where(t => t.Length > 0))
        {
            NamedAnswer? best = null;
            foreach (string id in question.RightIds.Where(id => !taken.Contains(id)))
            {
                AnswerResult result = AnswerMatcher.Judge(text, id, question.NameList, spelling);
                NamedAnswer here = new()
                {
                    Given = text, RightId = result.Verdict is AnswerVerdict.Right or AnswerVerdict.RightWithSlip or AnswerVerdict.SpeltWrong ? id : "",
                    Verdict = result.Verdict, Accepted = result.Accepted, SpeltAs = result.SpellingPointedOut ? result.SpeltAs : "",
                    Mark = result.Verdict == AnswerVerdict.Right ? AnswerMark.Right : result.Verdict is AnswerVerdict.RightWithSlip or AnswerVerdict.SpeltWrong ? AnswerMark.Close : AnswerMark.Wrong,
                };
                if (best == null || Better(here, best)) best = here;
                if (here.Mark == AnswerMark.Right) break;
            }
            if (best == null || best.RightId.Length == 0)
            {
                // Named before (or nothing left to name): a name given twice counts once.
                if (named.Any(n => n.RightId.Length > 0 && SameName(question, n.RightId, text, spelling))) continue;
                best = new NamedAnswer { Given = text, Mark = AnswerMark.Wrong, Verdict = best?.Verdict ?? AnswerVerdict.Wrong };
            }
            else taken.Add(best.RightId);
            named.Add(best);
        }
        return Verdict(question, named);
    }

    /// <summary>Choices ticked (by their place in <see cref="Question.Choices"/>): right only when exactly the right ones are ticked.</summary>
    public static ListVerdict JudgeTicked(Question question, IEnumerable<int> ticked)
    {
        List<NamedAnswer> named = new();
        foreach (int at in ticked.Distinct().Where(i => i >= 0 && i < question.Choices.Count).OrderBy(i => i))
        {
            int which = question.Rights.ToList().IndexOf(at);
            string id = which >= 0 && which < question.RightIds.Count ? question.RightIds[which] : "";
            named.Add(new NamedAnswer { Given = question.Choices[at], RightId = id, Accepted = id.Length > 0, Mark = id.Length > 0 ? AnswerMark.Right : AnswerMark.Wrong });
        }
        return Verdict(question, named);
    }

    /// <summary>Names chosen from every name (by their entries' ids): a name sharing a form with a right one counts as it.</summary>
    public static ListVerdict JudgeChosen(Question question, IEnumerable<string> entryIds)
    {
        List<NamedAnswer> named = new();
        HashSet<string> taken = new();
        foreach (string entryId in entryIds.Distinct())
        {
            NameEntry? chosen = question.NameList.FirstOrDefault(n => n.Id == entryId);
            string id = question.RightIds.Contains(entryId) ? entryId
                : chosen == null ? ""
                : question.RightIds.FirstOrDefault(r => question.NameList.FirstOrDefault(n => n.Id == r) is { } right
                    && chosen.Forms.Any(f => right.Forms.Any(g => AnswerMatcher.Tidy(f).Compact == AnswerMatcher.Tidy(g).Compact))) ?? "";
            if (id.Length > 0 && !taken.Add(id)) continue;
            named.Add(new NamedAnswer { Given = chosen?.Shown ?? entryId, RightId = id, Accepted = id.Length > 0, Mark = id.Length > 0 ? AnswerMark.Right : AnswerMark.Wrong });
        }
        return Verdict(question, named);
    }

    private static bool Better(NamedAnswer here, NamedAnswer best) => Rank(here) < Rank(best);

    private static int Rank(NamedAnswer answer) => answer.Verdict switch
    {
        AnswerVerdict.Right => 0,
        AnswerVerdict.RightWithSlip => 1,
        AnswerVerdict.SpeltWrong => 2,
        AnswerVerdict.OtherName => 3,
        _ => 4,
    };

    private static bool SameName(Question question, string id, string text, Spelling spelling) =>
        AnswerMatcher.Judge(text, id, question.NameList, spelling).Verdict is AnswerVerdict.Right or AnswerVerdict.RightWithSlip or AnswerVerdict.SpeltWrong;

    /// <summary>The whole answer from its names: what was missed, what does not belong, and the mark.</summary>
    public static ListVerdict Verdict(Question question, IReadOnlyList<NamedAnswer> named)
    {
        List<string> rightNames = question.RightNames.Count == question.RightIds.Count ? question.RightNames.ToList() : question.RightIds.ToList();
        HashSet<string> hit = new(named.Where(n => n.RightId.Length > 0).Select(n => n.RightId));
        List<string> missed = question.RightIds.Select((id, i) => (id, i)).Where(x => !hit.Contains(x.id)).Select(x => rightNames[x.i]).ToList();
        List<string> stray = named.Where(n => n.RightId.Length == 0).Select(n => n.Given).ToList();
        int total = question.RightIds.Count, found = total - missed.Count;
        bool whole = missed.Count == 0 && stray.Count == 0 && named.Count > 0;
        AnswerMark mark = !whole ? AnswerMark.Wrong : named.All(n => n.Mark == AnswerMark.Right) ? AnswerMark.Right : AnswerMark.Close;
        bool right = whole && named.All(n => n.Accepted);

        List<string> words = new();
        if (whole)
            words.Add(right ? (total == 1 ? "Right." : total == 2 ? "Right: both." : $"Right: all {Number(total)}.") : "The right names, not all spelt right.");
        else if (named.Count == 0) words.Add(total == 1 ? "Nothing named." : $"Nothing named: there are {Number(total)}.");
        else
        {
            words.Add(total == 1 && missed.Count == 0 ? "Not quite." : $"Not quite: {found} of {total}.");
            if (missed.Count > 0) words.Add("Missed: " + Join(missed.Select(Lower).ToList()) + ".");
            if (stray.Count > 0) words.Add(Capitalised(Join(stray)) + " " + NotHere(question.Kind, stray.Count) + ".");
        }
        foreach (NamedAnswer slip in named.Where(n => n.SpeltAs.Length > 0)) words.Add($"It is spelt “{slip.SpeltAs}”.");
        return new ListVerdict
        {
            Mark = mark, Right = right, Named = named, Missed = missed, NotBelonging = stray, Advice = string.Join(" ", words),
            Head = words.Count > 0 ? words[0] : "", Rest = string.Join(" ", words.Skip(1)),
        };
    }

    /// <summary>A question's right answers in a sentence: "supraspinatus, infraspinatus and teres minor".</summary>
    public static string RightWords(Question question)
    {
        List<string> names = (question.RightNames.Count > 0 ? question.RightNames : question.RightIds).Select(Lower).ToList();
        return Join(names);
    }

    /// <summary>
    /// Where a question's facts came from, said under its answer (S7-ask):
    /// the collection's ("From the collection's facts, written by the team:
    /// Gray's Anatomy (1918) · not yet checked by an anatomist"), one's own
    /// ("From your own facts."), or both; nothing for a question not asked
    /// from the facts.
    /// </summary>
    public static string AnsweredFrom(ContentPack pack, IReadOnlyList<Fact>? own, Question question)
    {
        if (!question.FromFacts || question.FactIds.Count == 0) return "";
        HashSet<string> ids = question.FactIds.ToHashSet();
        List<Fact> mine = (own ?? Array.Empty<Fact>()).Where(f => ids.Contains(f.Id)).ToList();
        List<Fact> theirs = pack.Facts.Where(f => ids.Contains(f.Id) && !mine.Any(m => m.Id == f.Id)).ToList();
        if (theirs.Count == 0) return mine.Count > 0 ? "From your own facts." : "";
        string sources = string.Join("; ", theirs.Select(FactLookup.SourceLine).Distinct());
        return (mine.Count > 0 ? "From the collection's facts and your own. The collection's, written by the team: " : "From the collection's facts, written by the team: ") + sources + ".";
    }

    // ---- A session of the kinds beyond names alone (S7-plan's ready-made "Beyond names"), and what a session has asked so far (S7-ask).

    /// <summary>A session that asks the kinds beyond names and nothing else (the ready-made "Beyond names"): at least one of them ticked, no other kind.</summary>
    public static bool OnlyBeyondNames(StudyOptions options)
    {
        List<StudyKind> on = StudyKinds.All.Where(k => options.IsOn(k.Id)).ToList();
        return on.Count > 0 && on.All(k => k.BeyondNames);
    }

    /// <summary>
    /// Why a session of the kinds beyond names alone would ask nothing: no
    /// fact of a kind it asks, among the collection's or one's own ticked
    /// "Ask me about it" as its Facts from takes them (as My mix-ups waits
    /// for a first mix-up); empty when it has facts to ask from, or asks
    /// other kinds too. Only the facts are looked at here: what is chosen in
    /// column 1 is the planner's to count.
    /// </summary>
    public static string NothingToAsk(ContentPack pack, StudyOptions options, IReadOnlyList<Fact>? own)
    {
        if (!OnlyBeyondNames(options)) return "";
        HashSet<string> kinds = StudyKinds.All.Where(k => k.BeyondNames && !k.NotYet && options.IsOn(k.Id)).Select(k => FactKindOf(k.Kind)).ToHashSet();
        if (Drawn(pack, options.FactsFrom, own).Any(f => kinds.Contains(f.Kind))) return "";
        return options.FactsFrom switch
        {
            FactsFrom.Collection => "the collection has no facts of the kinds it asks yet: the team writes them in author mode.",
            FactsFrom.Own => "none of your own facts of the kinds it asks is ticked “Ask me about it”.",
            _ => "the collection has no facts of the kinds it asks yet (the team writes them in author mode), and none of your own is ticked “Ask me about it”.",
        };
    }

    /// <summary>How a question is answered, in a few words: "4 choices", "every name", "typed", "on the bone".</summary>
    public static string HowAnswered(Question question) => question.Mode switch
    {
        AnswerMode.Choices => $"{question.Choices.Count} choices",
        AnswerMode.EveryName => "every name",
        AnswerMode.Typed => "typed",
        AnswerMode.OnBone => "on the bone",
        AnswerMode.Bank => "from a bank",
        AnswerMode.Place => "put in place",
        _ => "",
    };

    /// <summary>A session asks questions from the facts: the Study panel then lists ASKED IN THIS SESSION at its foot (S7-ask).</summary>
    public static bool AsksFromFacts(IEnumerable<Question> questions) => questions.Any(q => IsFactKind(q.Kind));

    /// <summary>
    /// ASKED IN THIS SESSION (S7-ask): each kind asked so far, in the order
    /// first asked, with how it was answered ("What attaches here?" ·
    /// "typed"); a kind answered more than one way (on Climb) names each way,
    /// in the order met ("4 choices, typed").
    /// </summary>
    public static List<(string Kind, string How)> AskedSoFar(IEnumerable<Question> asked)
    {
        List<(QuestionKind Kind, List<string> Ways)> kinds = new();
        foreach (Question question in asked)
        {
            int at = kinds.FindIndex(k => k.Kind == question.Kind);
            if (at < 0)
            {
                kinds.Add((question.Kind, new List<string>()));
                at = kinds.Count - 1;
            }
            string how = HowAnswered(question);
            if (how.Length > 0 && !kinds[at].Ways.Contains(how)) kinds[at].Ways.Add(how);
        }
        return kinds.Select(k => (StudyKinds.Of(k.Kind).Title, string.Join(", ", k.Ways))).ToList();
    }

    /// <summary>"does not attach here" (one), "do not attach here" (several).</summary>
    private static string NotHere(QuestionKind kind, int count)
    {
        bool one = count == 1;
        return kind switch
        {
            QuestionKind.AttachesHere or QuestionKind.WhoseAttachment => one ? "does not attach here" : "do not attach here",
            QuestionKind.PassesHere => one ? "does not pass here" : "do not pass here",
            QuestionKind.MeetsSurface => one ? "does not meet it here" : "do not meet it here",
            QuestionKind.AtRiskIfBreaks => one ? "is not at risk here" : "are not at risk here",
            QuestionKind.KindOfBone => one ? "is not its kind" : "are not its kind",
            _ => one ? "does not belong" : "do not belong",
        };
    }

    private static string Join(IReadOnlyList<string> names) =>
        names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

    public static string Number(int n) => n switch
    {
        1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six",
        7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten", 11 => "eleven", 12 => "twelve",
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static string Capitalised(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>A name inside a sentence: "teres minor", "humerus"; a name that is all capitals or starts with two (an abbreviation) kept.</summary>
    private static string Lower(string text) =>
        text.Length > 1 && char.IsUpper(text[0]) && !char.IsUpper(text[1]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;
}
