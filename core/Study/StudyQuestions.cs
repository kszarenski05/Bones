// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core.Study;

/// <summary>One scan as a study session sees it: the scan, its bone, how its side was settled, its features, and what the person has marked it with.</summary>
public sealed class StudyScan
{
    public Specimen Specimen { get; init; } = new();
    public Bone Bone { get; init; } = new();
    /// <summary>How the side of the body was settled; see <see cref="Bones.Core.SideBasis"/>.</summary>
    public string SideBasis { get; init; } = "";
    /// <summary>Every feature marked on the scan: those that ship with it, then the person's own.</summary>
    public IReadOnlyList<Annotation> Features { get; init; } = Array.Empty<Annotation>();
    /// <summary>One of the person's own scans (from their model folders), not the collection's.</summary>
    public bool Own { get; init; }
    /// <summary>The person's rating of it, one to five stars; 0 for none.</summary>
    public int Rating { get; init; }
    /// <summary>The ids of the colour codes the person put on it.</summary>
    public IReadOnlyList<string> Codes { get; init; } = Array.Empty<string>();
    /// <summary>Its anatomical set-up is done, so its named views (anterior …) can be shown.</summary>
    public bool SetUp { get; init; }
    /// <summary>What its six directions are called, as its set-up has them; null for the bone's usual names (<see cref="AnatomicalFrame.DefaultTermSet"/>).</summary>
    public DirectionLabels? Labels { get; init; }

    /// <summary>Its side can be relied on (stated by the source, confirmed by an anatomist, or a bone with no side).</summary>
    public bool SideIsSure => Bone.Side == Side.Midline || SideBasis is Bones.Core.SideBasis.StatedBySource or Bones.Core.SideBasis.Confirmed;
}

/// <summary>What a session needs to know beyond the pack, the scans and the choices: the day, the person's settings, and the scans in the bookmark folders chosen.</summary>
public sealed class StudyContext
{
    /// <summary>Today, as yyyy-mm-dd; empty when results are not spread over days.</summary>
    public string Day { get; init; } = "";
    public StudySettings Settings { get; init; } = new();
    /// <summary>The scans in the bookmark folders the planner ticked (<see cref="StudyPlanner.ScansInFolders"/>).</summary>
    public IReadOnlySet<string>? BookmarkScans { get; init; }
    /// <summary>The person's own facts (Stage 10): those ticked "Ask me about it" are asked when the planner's Facts from takes the person's own.</summary>
    public IReadOnlyList<Fact>? OwnFacts { get; init; }
}

/// <summary>One question, ready to be shown.</summary>
public sealed class Question
{
    public QuestionKind Kind { get; init; }
    /// <summary>
    /// Names what is being asked about, the same from one session to the
    /// next and from one scan to another (<see cref="StudyKeys"/>): results
    /// are kept by what is known, not where it was asked.
    /// </summary>
    public string Key { get; init; } = "";
    public string SpecimenId { get; init; } = "";
    public string BoneId { get; init; } = "";
    /// <summary>The feature asked about. For a find question: every feature on the scan that carries the name.</summary>
    public IReadOnlyList<string> FeatureIds { get; init; } = Array.Empty<string>();
    public string Prompt { get; init; } = "";
    /// <summary>Four answers to choose from (for a bone or a feature also when it is answered another way, so that a box can fall back to them). Empty for a find question.</summary>
    public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();
    /// <summary>Which of the choices is right; -1 for a find question.</summary>
    public int Correct { get; init; } = -1;
    /// <summary>The right answer in words.</summary>
    public string Answer { get; init; } = "";
    /// <summary>The feature's note, shown once the question has been answered.</summary>
    public string Note { get; init; } = "";
    /// <summary>What is known, in words, for the results ("Hip bone", "Hip bone: its side", "Hip bone: from a part").</summary>
    public string Thing { get; init; } = "";

    // ---- How it is answered (1d).
    public AnswerMode Mode { get; init; } = AnswerMode.Choices;
    /// <summary>The forms of names shown and counted.</summary>
    public NameForms Names { get; init; } = NameForms.Either;
    /// <summary>The right answer's entry among the names it is answered from (<see cref="StudyNames"/>): a bone without its side, a tooth, a landmark, or a feature of the person's own.</summary>
    public string RightId { get; init; } = "";
    /// <summary>The side a typed answer must name (always for a tooth; for a paired bone when the side is asked), or null.</summary>
    public Side? SideWanted { get; init; }
    /// <summary>The side must be given as well as the name chosen (a paired bone, its side asked and sure).</summary>
    public bool SideAsked { get; init; }
    /// <summary>For a find question: how near a click must be, as a share of the scan's size.</summary>
    public double Tolerance { get; init; } = StudyHit.ToleranceShare;
    /// <summary>The hint the person may ask for, or empty when there is none.</summary>
    public string Hint { get; init; } = "";
    /// <summary>The region the bone is in (a group's id), for the order region by region.</summary>
    public string Region { get; init; } = "";

    // ---- How it is shown.
    public StartSpec Start { get; init; } = new();
    /// <summary>For a part of a bone: the close view.</summary>
    public PartView? Part { get; init; }
    /// <summary>For a section: where the scan is cut.</summary>
    public SectionCut? Cut { get; init; }
    /// <summary>For a piece (PC-3): the recipe the scan is cut by and which piece is shown.</summary>
    public PieceView? Piece { get; init; }

    // ---- Answers on the bone, and Climb (Stage 6; S3).
    /// <summary>For "put it in position": what is asked for, the start and how near counts.</summary>
    public OrientTask? Orient { get; init; }
    /// <summary>For "trace it" and "paint it": right from this share (of the right line near the person's; of overlap), and close from <see cref="CloseFrom"/>.</summary>
    public double RightFrom { get; init; }
    public double CloseFrom { get; init; }
    /// <summary>For "label the bone": the numbered pins.</summary>
    public IReadOnlyList<LabelPin> Pins { get; init; } = Array.Empty<LabelPin>();
    /// <summary>For "label the bone" answered from a bank: the names offered, in the alphabet's order, with those that belong to no pin among them.</summary>
    public IReadOnlyList<string> Bank { get; init; } = Array.Empty<string>();
    /// <summary>For the mystery bone: how much of the scan each look shows (<see cref="StudyMystery.Shares"/>), the first very close.</summary>
    public IReadOnlyList<double> Looks { get; init; } = Array.Empty<double>();
    /// <summary>It is answered on Climb: the way it is answered follows its rung.</summary>
    public bool Climbs { get; init; }
    /// <summary>On Climb: the rung it stands on (<see cref="StudyClimb"/>); -1 when it does not climb.</summary>
    public int Rung { get; init; } = -1;
    /// <summary>On Climb: its lowest rung.</summary>
    public int RungFloor { get; init; }
    /// <summary>On Climb: every choice there is, kept while the rung offers fewer.</summary>
    public IReadOnlyList<string> ChoicesInFull { get; init; } = Array.Empty<string>();
    public int CorrectInFull { get; init; } = -1;
    /// <summary>
    /// The key of the question it follows straight after, on the same scan
    /// (a bone's side, asked once the bone has been put in position): the scan
    /// stays as it is. Empty when it stands by itself.
    /// </summary>
    public string Follows { get; init; } = "";

    /// <summary>Asked again later in the session after a miss: answered for learning, not counted again.</summary>
    public bool Repeat { get; init; }

    // ---- A station of an exam paper (Stage 8; S5, L-13).
    /// <summary>The station's number on its paper, from 1; 0 when it is not a paper's.</summary>
    public int Station { get; init; }
    /// <summary>How the station shows its structure: a numbered pin or a thread round it.</summary>
    public PinLook Pin { get; init; }
    /// <summary>The station's time, in seconds (a two-part station's both parts share it); 0 for the session's own.</summary>
    public int Seconds { get; init; }
    /// <summary>The station's scan may be turned (a bone picked up off the bench); false for a pinned prosection.</summary>
    public bool MayTurn { get; init; } = true;
    /// <summary>The paper's id.</summary>
    public string Paper { get; init; } = "";
    /// <summary>2 for a station's second part (the paper's own question); 0 otherwise. A second part is marked on the sheet, not kept in results.</summary>
    public int StationPart { get; init; }
    /// <summary>For a second part: the answers its maker accepts.</summary>
    public IReadOnlyList<string> Accepted { get; init; } = Array.Empty<string>();

    // ---- Beyond names (Stage 10; S7, D-275): asked from the facts, with one right answer or several, all to be named.
    /// <summary>Every right answer's entry in <see cref="NameList"/>, in the facts' order (<see cref="RightId"/> is the first). Empty for a question not asked from the facts.</summary>
    public IReadOnlyList<string> RightIds { get; init; } = Array.Empty<string>();
    /// <summary>The right answers as shown, in the order of <see cref="RightIds"/>.</summary>
    public IReadOnlyList<string> RightNames { get; init; } = Array.Empty<string>();
    /// <summary>Where the right answers stand among <see cref="Choices"/>, in the order of <see cref="RightIds"/> (<see cref="Correct"/> is the first).</summary>
    public IReadOnlyList<int> Rights { get; init; } = Array.Empty<int>();
    /// <summary>Every name the answers may be given from (typed or from every name): the facts' names of the kind, the bones for what meets a surface.</summary>
    public IReadOnlyList<NameEntry> NameList { get; init; } = Array.Empty<NameEntry>();
    /// <summary>The facts it is asked from, by their ids: their lines and sources are shown once it is answered.</summary>
    public IReadOnlyList<string> FactIds { get; init; } = Array.Empty<string>();
    /// <summary>The landmark it is about, when it is about one.</summary>
    public string Landmark { get; init; } = "";
    /// <summary>Asked from the facts: answered as a list, right only when every right answer is named.</summary>
    public bool FromFacts => RightIds.Count > 0;

    public Question() { }

    /// <summary>A copy, to change a few things of in its initialiser.</summary>
    public Question(Question other)
    {
        Kind = other.Kind; Key = other.Key; SpecimenId = other.SpecimenId; BoneId = other.BoneId; FeatureIds = other.FeatureIds; Prompt = other.Prompt;
        Choices = other.Choices; Correct = other.Correct; Answer = other.Answer; Note = other.Note; Thing = other.Thing; Mode = other.Mode; Names = other.Names;
        RightId = other.RightId; SideWanted = other.SideWanted; SideAsked = other.SideAsked; Tolerance = other.Tolerance; Hint = other.Hint; Region = other.Region;
        Start = other.Start; Part = other.Part; Cut = other.Cut;
        Orient = other.Orient; RightFrom = other.RightFrom; CloseFrom = other.CloseFrom; Pins = other.Pins; Bank = other.Bank; Looks = other.Looks;
        Climbs = other.Climbs; Rung = other.Rung; RungFloor = other.RungFloor; ChoicesInFull = other.ChoicesInFull; CorrectInFull = other.CorrectInFull;
        Follows = other.Follows; Repeat = other.Repeat;
        Station = other.Station; Pin = other.Pin; Seconds = other.Seconds; MayTurn = other.MayTurn; Paper = other.Paper; StationPart = other.StationPart; Accepted = other.Accepted;
        RightIds = other.RightIds; RightNames = other.RightNames; Rights = other.Rights; NameList = other.NameList; FactIds = other.FactIds; Landmark = other.Landmark;
    }

    /// <summary>
    /// The same question, to ask again later in the session: by itself (not
    /// following another), and on Climb a rung down, since it was missed.
    /// </summary>
    public Question AsRepeat()
    {
        Question again = new(this) { Repeat = true, Follows = "" };
        return Climbs ? StudyClimb.Place(again, StudyClimb.After(Rung, false, RungFloor)) : again;
    }
}

/// <summary>Makes a session's questions from what the pack holds. Nothing is asked that the pack cannot show.</summary>
public static class StudyBuilder
{
    /// <summary>How many answers a multiple-choice question offers, when there are that many to offer.</summary>
    public const int ChoiceCount = 4;

    /// <summary>
    /// Whether a feature can be asked about: it is marked for study, has a
    /// name, and is a mark on the bone and not a measurement.
    /// </summary>
    public static bool CanAsk(Annotation feature) =>
        feature.Study
        && feature.Name.Trim().Length > 0
        && !HasDefaultName(feature)
        && feature.Kind is AnnotationKind.Point or AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Brush
        && (feature.Kind != AnnotationKind.Brush || feature.Painted.Count > 0);

    /// <summary>
    /// True when a feature still has the name the app gave it as it was
    /// placed ("Point 3", "Area 1", "Painted area 2"): such a name says
    /// nothing of the anatomy, so there is nothing to ask about it.
    /// </summary>
    public static bool HasDefaultName(Annotation feature) =>
        Regex.IsMatch(feature.Name.Trim(), @"^(point|line|area|painted area|polygon|distance|angle|board|fit|height|section|slice)\s+\d+$", RegexOptions.IgnoreCase);

    /// <summary>The scans that fall inside a region; an empty id means everything.</summary>
    public static List<StudyScan> ScansIn(ContentPack pack, IEnumerable<StudyScan> scans, string groupId)
    {
        if (groupId.Length == 0) return scans.ToList();
        HashSet<string> wanted = new(pack.BonesInGroup(groupId).Select(b => b.Id));
        return scans.Where(s => wanted.Contains(s.Bone.Id)).ToList();
    }

    /// <summary>Every question that could be asked with these choices, in no particular order.</summary>
    /// <param name="leaveOut">Keys of questions that have turned out not to be showable, such as one resting on a scan file that will not load.</param>
    /// <param name="bookmarkScans">The scans in the bookmark folders chosen.</param>
    /// <param name="ownFacts">The person's own facts, for the questions beyond names.</param>
    public static List<Question> Available(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyOptions options, Random random, IReadOnlySet<string>? leaveOut = null, IReadOnlySet<string>? bookmarkScans = null,
        IReadOnlyList<Fact>? ownFacts = null)
    {
        List<StudyScan> inScope = StudyPlanner.ScansFor(pack, scans, options, bookmarkScans);
        List<Question> questions = new();
        foreach (StudyScan scan in inScope)
        {
            string region = StudyPlanner.RegionOf(pack, scan.Bone);
            if (options.NameBones) questions.Add(NameBone(pack, scan, options, QuestionKind.NameBone, region, random));
            if (options.Sides && SideCanBeAsked(scan)) questions.Add(SideOfBone(pack, scan, options, region, random));

            List<Annotation> askable = scan.Features.Where(CanAsk).ToList();
            if (options.NameFeatures)
            {
                foreach (Annotation feature in askable)
                {
                    if (NameFeature(pack, scan, feature, inScope, scans, options, region, random) is { } question) questions.Add(question);
                }
            }
            if (options.FindFeatures)
            {
                KindChoice find = options.AnswerChoice(StudyKinds.Find);
                // Features that share a name on one scan make one question; a click on any of them is right.
                foreach (IGrouping<string, Annotation> named in askable.GroupBy(f => f.Name.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    Annotation first = named.First();
                    questions.Add(new Question
                    {
                        Kind = QuestionKind.FindFeature,
                        Key = FeatureKey(pack, scan.Bone, first.Name, StudyKeys.SkillFind),
                        SpecimenId = scan.Specimen.Id,
                        BoneId = scan.Bone.Id,
                        FeatureIds = named.Select(f => f.Id).ToList(),
                        Prompt = "Find: " + first.Name.Trim(),
                        Answer = first.Name.Trim(),
                        Thing = first.Name.Trim() + ": where it is",
                        Note = first.Note.Trim(),
                        Mode = AnswerMode.OnBone,
                        RightId = StudyNames.FeatureId(pack, scan.Bone, first.Name),
                        Tolerance = StudyViews.ToleranceOf(find.Near),
                        Region = region,
                        Start = StudyViews.StartFor(options.Start, scan.SetUp, random),
                    });
                }
            }
            if (options.PartsOfBones) questions.Add(NameBone(pack, scan, options, QuestionKind.PartOfBone, region, random));
            if (options.Sections) questions.Add(NameBone(pack, scan, options, QuestionKind.SectionOfBone, region, random));
            if (options.Pieces) questions.Add(NameBone(pack, scan, options, QuestionKind.PieceOfBone, region, random));

            // ---- Answered on the bone (Stage 6).
            if (options.Orients && scan.SetUp) questions.Add(OrientBone(pack, scan, options, region, random));
            if (options.Traces)
            {
                KindChoice trace = options.Choice(StudyKinds.Trace);
                foreach (IGrouping<string, Annotation> named in askable.Where(f => f.Kind == AnnotationKind.Line).GroupBy(f => f.Name.Trim(), StringComparer.OrdinalIgnoreCase))
                    questions.Add(OnFeature(pack, scan, named, QuestionKind.TraceFeature, StudyKeys.SkillTrace, "Trace it on the bone: ", ": traced", region, StudyViews.ToleranceOf(trace.Near), StudyTrace.RightFrom, StudyTrace.CloseFrom));
            }
            if (options.Paints)
            {
                (double rightFrom, double closeFrom) = StudyPaint.From(options.Choice(StudyKinds.Paint).Near);
                foreach (IGrouping<string, Annotation> named in askable.Where(f => f.Kind is AnnotationKind.Area or AnnotationKind.Brush).GroupBy(f => f.Name.Trim(), StringComparer.OrdinalIgnoreCase))
                    questions.Add(OnFeature(pack, scan, named, QuestionKind.PaintFeature, StudyKeys.SkillPaint, "Paint it on the bone: ", ": painted", region, StudyHit.ToleranceShare, rightFrom, closeFrom));
            }
            if (options.Labels && LabelBone(pack, scan, askable, scans, options, region, random) is { } label) questions.Add(label);
            if (options.Mysteries) questions.Add(NameBone(pack, scan, options, QuestionKind.MysteryBone, region, random));
        }
        // ---- Beyond names (Stage 10): from the facts, on the scans in scope (what kind of bone it is, with no scan when the bone has none).
        questions.AddRange(StudyFacts.Questions(pack, inScope, options, ownFacts, random));
        if (leaveOut is { Count: > 0 }) questions.RemoveAll(q => leaveOut.Contains(q.Key));
        return questions;
    }

    /// <summary>How many questions of each kind there are to ask: one for each thing known, however many scans could ask it.</summary>
    public static Dictionary<QuestionKind, int> Count(ContentPack pack, IReadOnlyList<StudyScan> scans, string groupId, IReadOnlySet<string>? leaveOut = null, IReadOnlyList<Fact>? ownFacts = null)
    {
        StudyOptions everything = new() { GroupId = groupId, Length = 0 };
        Dictionary<QuestionKind, int> counts = Enum.GetValues<QuestionKind>().ToDictionary(k => k, _ => 0);
        foreach (Question question in OnePerKey(Available(pack, scans, everything, new Random(1), leaveOut, null, ownFacts), null, new Random(1))) counts[question.Kind]++;
        return counts;
    }

    /// <summary>
    /// One question for each thing known (each key): where several scans
    /// could ask it, one the person was not asked it on last time is
    /// chosen, at random among them, so that the bone is learnt rather than
    /// one specimen's marks (L-03). A thing never asked before is asked on a
    /// real scan where there is one; from then on a generic model takes its
    /// turn with the rest (D-315).
    /// </summary>
    /// <param name="generic">Whether a question is asked on a generic model; null when there are none.</param>
    public static List<Question> OnePerKey(IEnumerable<Question> questions, StudyProgress? progress, Random random, Func<Question, bool>? generic = null)
    {
        List<Question> chosen = new();
        foreach (IGrouping<string, Question> same in questions.GroupBy(q => q.Key))
        {
            List<Question> ways = same.ToList();
            string last = progress?.LastScan(same.Key) ?? "";
            List<Question> fresh = (last.Length > 0 || generic == null ? ways.Where(q => q.SpecimenId != last) : ways.Where(q => !generic(q))).ToList();
            List<Question> from = fresh.Count > 0 ? fresh : ways;
            chosen.Add(from[random.Next(from.Count)]);
        }
        return chosen;
    }

    /// <summary>
    /// A session's questions, in the order the choices ask (<see cref="SessionOrder"/>;
    /// a Review session: what is due, then new things up to the day's limit).
    /// Mixed: what has never been asked comes first, then what has most often
    /// been answered wrongly; the ones chosen are then mixed. On any one bone
    /// a part or section is asked before the bone, the bone before its side,
    /// and those before its features, so that no question gives away a later one.
    /// </summary>
    public static List<Question> Build(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyOptions options, Random random, StudyProgress? progress = null,
        IReadOnlySet<string>? leaveOut = null, StudyContext? context = null)
    {
        context ??= new StudyContext();
        List<Question> all = Pool(pack, scans, options, random, progress, leaveOut, context);
        int length = options.Length > 0 ? options.Length : int.MaxValue;
        List<Question> chosen;
        if (options.Review) chosen = StudyPlanner.ReviewChoice(all, progress, context, random).Take(length).ToList();
        else if (options.Order == SessionOrder.WeakFirst) chosen = StudyPlanner.ByWeakness(all, progress, context, random).Take(length).ToList();
        else if (options.Order == SessionOrder.MixUps)
        {
            // Each pair back to back: nothing moves them apart afterwards.
            return StudyMixUps.Order(pack, all, progress).Take(length).ToList();
        }
        else
        {
            chosen = all
                .Select(q => (Question: q, Priority: progress?.Priority(q.Key) ?? 0.0, Tie: random.Next()))
                .OrderBy(x => x.Priority).ThenBy(x => x.Tie)
                .Select(x => x.Question)
                .Take(length)
                .ToList();
            Shuffle(chosen, random);
            if (options.Order == SessionOrder.ByRegion)
            {
                Dictionary<string, int> place = pack.Groups.Select((g, i) => (g.Id, i)).ToDictionary(x => x.Id, x => x.i);
                chosen = chosen.OrderBy(q => place.GetValueOrDefault(q.Region, int.MaxValue)).ToList();
            }
        }
        KeepOrderOnEachBone(pack, chosen);
        SideStraightAfter(chosen);
        return chosen;
    }

    /// <summary>Every question a session with these choices could ask, one per thing known, less what is always right when that is left out.</summary>
    public static List<Question> Pool(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyOptions options, Random random, StudyProgress? progress, IReadOnlySet<string>? leaveOut, StudyContext context) =>
        Pool(pack, scans, options, random, progress, leaveOut, context, out _);

    /// <summary>The same, with every way there is to ask those things: a thing known has one for each scan or model it can be asked on.</summary>
    public static List<Question> Pool(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyOptions options, Random random, StudyProgress? progress, IReadOnlySet<string>? leaveOut, StudyContext context, out List<Question> every)
    {
        every = Available(pack, scans, options, random, leaveOut, context.BookmarkScans, context.OwnFacts);
        HashSet<string> generic = scans.Where(s => s.Specimen.Generic).Select(s => s.Specimen.Id).ToHashSet(StringComparer.Ordinal);
        List<Question> all = OnePerKey(every, progress, random, q => generic.Contains(q.SpecimenId));
        if (options.LeaveOutAlwaysRight && progress != null) all.RemoveAll(q => progress.AlwaysRight(q.Key));
        SideOnTheSameScan(all, every);
        // On Climb, each thing is asked the way of the rung it stands on (its lowest when it has never climbed).
        for (int i = 0; i < all.Count; i++)
            if (all[i].Climbs) all[i] = StudyClimb.Place(all[i], progress?.RungOf(all[i].Key, all[i].RungFloor) ?? all[i].RungFloor);
        return all;
    }

    /// <summary>
    /// A bone put in position, or named as a mystery bone, is asked its side
    /// on the same scan (S3-orient-after): where the side question chosen for
    /// the bone is on another scan, and this scan can ask it too, this scan's is taken.
    /// </summary>
    private static void SideOnTheSameScan(List<Question> all, List<Question> every)
    {
        // The bone put in position comes first; where that is not asked, the mystery bone.
        HashSet<string> settled = new();
        foreach (Question lead in all.Where(q => q.Kind is QuestionKind.OrientBone or QuestionKind.MysteryBone).OrderBy(q => q.Kind == QuestionKind.OrientBone ? 0 : 1).ToList())
        {
            string side = "side:" + StudyKeys.BoneOfKey(lead.Key);
            if (!settled.Add(side)) continue;
            int at = all.FindIndex(q => q.Kind == QuestionKind.SideOfBone && q.Key == side);
            if (at < 0 || all[at].SpecimenId == lead.SpecimenId) continue;
            if (every.FirstOrDefault(q => q.Kind == QuestionKind.SideOfBone && q.Key == side && q.SpecimenId == lead.SpecimenId) is { } here) all[at] = here;
        }
    }

    /// <summary>
    /// A bone's side is asked straight after the bone was put in position on
    /// the same scan (or, where that is not asked, after it was named as a
    /// mystery bone): the side question is moved to follow it and says so
    /// (<see cref="Question.Follows"/>), so that the scan stays as it is.
    /// </summary>
    public static void SideStraightAfter(List<Question> chosen)
    {
        foreach (QuestionKind kind in new[] { QuestionKind.OrientBone, QuestionKind.MysteryBone })
        {
            foreach (Question lead in chosen.Where(q => q.Kind == kind && !q.Repeat).ToList())
            {
                int from = chosen.FindIndex(q => q.Kind == QuestionKind.SideOfBone && q.Follows.Length == 0 && !q.Repeat
                    && q.SpecimenId == lead.SpecimenId && q.Key == "side:" + StudyKeys.BoneOfKey(lead.Key));
                if (from < 0) continue;
                Question side = new(chosen[from]) { Follows = lead.Key };
                chosen.RemoveAt(from);
                chosen.Insert(chosen.IndexOf(lead) + 1, side);
            }
        }
    }

    /// <summary>Among the questions on one bone (either side, any scan), the ones that could give another away are put first, keeping the places the bone's questions hold.</summary>
    public static void KeepOrderOnEachBone(ContentPack pack, List<Question> chosen)
    {
        string StemOf(Question q) => pack.BoneById(q.BoneId) is { } bone ? StudyKeys.BoneOf(bone) : q.BoneId;
        foreach (IGrouping<string, int> places in Enumerable.Range(0, chosen.Count).GroupBy(i => StemOf(chosen[i])).ToList())
        {
            List<int> where = places.ToList();
            List<Question> inOrder = where.Select(i => chosen[i]).OrderBy(q => StudyKinds.Of(q.Kind).Rank).ToList();
            for (int n = 0; n < where.Count; n++) chosen[where[n]] = inOrder[n];
        }
    }

    /// <summary>
    /// A feature's key: its catalogue landmark's when its name is one of that
    /// landmark's names on its bone, so that it is the same thing known on
    /// every scan and side; otherwise by its bone and its own name.
    /// </summary>
    public static string FeatureKey(ContentPack pack, Bone bone, string name, string skill)
    {
        string landmark = StudyNames.LandmarkOf(pack, bone, name);
        return landmark.Length > 0 ? StudyKeys.LandmarkKey(landmark, skill) : StudyKeys.OwnKey(bone, name, skill);
    }

    /// <summary>
    /// A side is asked about only for a paired bone whose side is stated by
    /// the source or confirmed by an anatomist. Teeth carry their side in their name.
    /// </summary>
    public static bool SideCanBeAsked(StudyScan scan) =>
        scan.Bone.Kind == BoneKind.Bone
        && scan.Bone.Side != Side.Midline
        && scan.SideBasis is Bones.Core.SideBasis.StatedBySource or Bones.Core.SideBasis.Confirmed;

    /// <summary>Which bone this is, or which bone a part or a section of it is of: answered as the planner chose for "which bone".</summary>
    private static Question NameBone(ContentPack pack, StudyScan scan, StudyOptions options, QuestionKind kind, string region, Random random)
    {
        KindChoice choice = options.AnswerChoice(StudyKinds.IdOf(kind));
        string right = StudyNames.Shown(pack, scan.Bone, choice.Names);
        List<string> choices = new() { right };
        foreach (List<Bone> ring in RingsAround(pack, scan.Bone))
        {
            List<string> names = ring.Select(b => StudyNames.Shown(pack, b, choice.Names)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => !choices.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            Shuffle(names, random);
            foreach (string name in names)
            {
                if (choices.Count >= ChoiceCount) break;
                choices.Add(name);
            }
            if (choices.Count >= ChoiceCount) break;
        }
        Shuffle(choices, random);

        bool paired = scan.Bone.Kind == BoneKind.Bone && scan.Bone.Side != Side.Midline;
        bool sideAsked = kind == QuestionKind.NameBone && choice.Side == SideAsked.WhenSure && paired && SideCanBeAsked(scan);
        bool tooth = scan.Bone.Kind == BoneKind.Tooth;
        string which = tooth ? "Which tooth is this" : "Which bone is this";
        string prompt = kind switch
        {
            QuestionKind.PartOfBone or QuestionKind.MysteryBone => which + " part of?",
            QuestionKind.SectionOfBone => which + " slice from?",
            QuestionKind.PieceOfBone => which + " piece from?",
            _ => sideAsked ? which + ", and which side is it from?" : which + "?",
        };
        KindChoice own = options.Choice(StudyKinds.IdOf(kind));
        // On Climb the rung decides the way; a mystery bone, answered on the bone's looks, does not climb: it is answered from choices.
        bool climbs = choice.Answer == AnswerMode.Climb && kind != QuestionKind.MysteryBone;
        Question question = new()
        {
            Kind = kind,
            Key = kind switch
            {
                QuestionKind.PartOfBone => StudyKeys.PartKey(scan.Bone),
                QuestionKind.SectionOfBone => StudyKeys.SectionKey(scan.Bone),
                QuestionKind.PieceOfBone => StudyKeys.PieceKey(scan.Bone),
                QuestionKind.MysteryBone => StudyKeys.MysteryKey(scan.Bone),
                _ => StudyKeys.BoneKey(scan.Bone),
            },
            SpecimenId = scan.Specimen.Id,
            BoneId = scan.Bone.Id,
            Prompt = prompt,
            Choices = choices,
            Correct = choices.IndexOf(right),
            Answer = right,
            Thing = kind switch
            {
                QuestionKind.PartOfBone => right + ": from a part",
                QuestionKind.SectionOfBone => right + ": from a slice",
                QuestionKind.PieceOfBone => right + ": from a piece",
                QuestionKind.MysteryBone => right + ": as a mystery bone",
                _ => right,
            },
            Mode = choice.Answer == AnswerMode.Climb ? AnswerMode.Choices : choice.Answer,
            Climbs = climbs,
            RungFloor = StudyClimb.FloorOf(kind),
            Names = choice.Names,
            RightId = StudyKeys.BoneOf(scan.Bone),
            SideWanted = StudyNames.SideWanted(scan.Bone, sideAsked),
            SideAsked = sideAsked,
            Hint = HintFor(pack, options.Hints, right, region),
            Region = region,
            Start = kind == QuestionKind.NameBone ? StudyViews.StartFor(options.Start, scan.SetUp, random) : new StartSpec(),
            Part = kind == QuestionKind.PartOfBone ? StudyViews.PartFor(own.Shown, random)
                : kind == QuestionKind.MysteryBone ? StudyViews.PartFor(PartCloseness.VeryClose, random) : null,
            Cut = kind == QuestionKind.SectionOfBone ? StudyViews.CutFor(own.Cut, random) : null,
            Piece = kind == QuestionKind.PieceOfBone ? StudyViews.PieceFor(own, random) : null,
            Looks = kind == QuestionKind.MysteryBone ? StudyMystery.Shares(own.Looks) : Array.Empty<double>(),
        };
        return climbs ? StudyClimb.Place(question, question.RungFloor) : question;
    }

    /// <summary>The bone's name as it is said inside a sentence: "humerus", "hip bone".</summary>
    private static string InWords(ContentPack pack, Bone bone) => StudyNames.InSentence(StudyNames.Shown(pack, bone, NameForms.English));

    /// <summary>
    /// "Put it in position" (L-10): the bone is named and its side is not. One
    /// thing known for each bone, whichever form is asked.
    /// </summary>
    private static Question OrientBone(ContentPack pack, StudyScan scan, StudyOptions options, string region, Random random)
    {
        KindChoice choice = options.Choice(StudyKinds.Orient);
        OrientTask task = StudyOrient.TaskFor(choice.Asked, choice.Near, random);
        string bone = InWords(pack, scan.Bone), name = StudyNames.Shown(pack, scan.Bone, NameForms.English);
        string prompt = $"Put this {bone} in anatomical position", answer = "Anatomical position";
        if (task.Surface is { } surface)
        {
            DirectionLabels labels = scan.Labels ?? AnatomicalFrame.LabelsFor(AnatomicalFrame.DefaultTermSet(pack, scan.Bone), scan.Bone.Side);
            string word = labels.Of(surface).Trim().ToLowerInvariant();
            // A midline bone's sides are its right and its left: "its right side", not "its right surface".
            string what = word is "right" or "left" ? word + " side" : word + " surface";
            prompt = $"Turn this {bone} to show its {what}";
            answer = "Its " + what;
        }
        return new Question
        {
            Kind = QuestionKind.OrientBone,
            Key = StudyKeys.OrientKey(scan.Bone),
            SpecimenId = scan.Specimen.Id,
            BoneId = scan.Bone.Id,
            Prompt = prompt,
            Answer = answer,
            Thing = name + ": in position",
            Mode = AnswerMode.OnBone,
            RightId = StudyKeys.BoneOf(scan.Bone),
            Orient = task,
            Region = region,
        };
    }

    /// <summary>A feature answered on the bone by a line or by paint: features that share a name on one scan make one question.</summary>
    private static Question OnFeature(ContentPack pack, StudyScan scan, IGrouping<string, Annotation> named, QuestionKind kind, string skill, string asks, string thing,
        string region, double tolerance, double rightFrom, double closeFrom)
    {
        Annotation first = named.First();
        string name = first.Name.Trim();
        return new Question
        {
            Kind = kind,
            Key = FeatureKey(pack, scan.Bone, name, skill),
            SpecimenId = scan.Specimen.Id,
            BoneId = scan.Bone.Id,
            FeatureIds = named.Select(f => f.Id).ToList(),
            Prompt = asks + name,
            Answer = name,
            Thing = name + thing,
            Note = first.Note.Trim(),
            Mode = AnswerMode.OnBone,
            RightId = StudyNames.FeatureId(pack, scan.Bone, name),
            Tolerance = tolerance,
            RightFrom = rightFrom,
            CloseFrom = closeFrom,
            Region = region,
        };
    }

    /// <summary>
    /// "Label the bone" (L-12): up to so many numbered pins on one scan, one
    /// for each name marked on it, chosen and numbered at random; and a bank
    /// of their names with two that belong to no pin (other landmarks of the
    /// bone, then names marked on other scans). None when the scan has fewer
    /// than two names to ask.
    /// </summary>
    private static Question? LabelBone(ContentPack pack, StudyScan scan, List<Annotation> askable, IReadOnlyList<StudyScan> everywhere, StudyOptions options, string region, Random random)
    {
        KindChoice choice = options.Choice(StudyKinds.Label);
        List<IGrouping<string, Annotation>> names = askable.GroupBy(f => f.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count < StudyLabel.FewestPins) return null;
        Shuffle(names, random);
        List<LabelPin> pins = names.Take(Math.Max(StudyLabel.FewestPins, choice.Pins)).Select((named, i) => new LabelPin
        {
            Number = i + 1,
            FeatureIds = named.Select(f => f.Id).ToList(),
            Name = named.First().Name.Trim(),
            Key = FeatureKey(pack, scan.Bone, named.First().Name, StudyKeys.SkillLabel),
            RightId = StudyNames.FeatureId(pack, scan.Bone, named.First().Name),
        }).ToList();

        // Names that belong to no pin: the bone's other landmarks first, then what is marked on other scans. Never a name marked on this scan.
        HashSet<string> taken = new(names.Select(n => n.Key), StringComparer.OrdinalIgnoreCase);
        List<string> spare = new();
        IEnumerable<List<string>> rings = new[]
        {
            pack.LandmarksOf(scan.Bone).Where(l => l.Study && l.En.Trim().Length > 0).Select(l => l.En.Trim()).ToList(),
            everywhere.Where(s => s.Bone.Id == scan.Bone.Id).SelectMany(s => s.Features).Where(CanAsk).Select(f => f.Name.Trim()).ToList(),
            everywhere.SelectMany(s => s.Features).Where(CanAsk).Select(f => f.Name.Trim()).ToList(),
        };
        foreach (List<string> ring in rings)
        {
            List<string> others = ring.Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !taken.Contains(n) && StudyNames.LandmarkOf(pack, scan.Bone, n) is var landmark
                && (landmark.Length == 0 || !pins.Any(p => p.Key == StudyKeys.LandmarkKey(landmark, StudyKeys.SkillLabel)))).ToList();
            Shuffle(others, random);
            foreach (string other in others)
            {
                if (spare.Count >= StudyLabel.Spare) break;
                spare.Add(other);
                taken.Add(other);
            }
            if (spare.Count >= StudyLabel.Spare) break;
        }
        string bone = StudyNames.Shown(pack, scan.Bone, NameForms.English);
        return new Question
        {
            Kind = QuestionKind.LabelBone,
            Key = StudyKeys.LabelKey(scan.Bone),
            SpecimenId = scan.Specimen.Id,
            BoneId = scan.Bone.Id,
            FeatureIds = pins.SelectMany(p => p.FeatureIds).ToList(),
            Prompt = "Label the bone",
            Answer = string.Join(", ", pins.Select(p => $"{p.Number} {p.Name}")),
            Thing = bone + ": labelled",
            Mode = choice.Answer,
            Names = options.Choice(StudyKinds.Feature).Names,
            RightId = StudyKeys.BoneOf(scan.Bone),
            Tolerance = StudyViews.ToleranceOf(options.Choice(StudyKinds.Find).Near),
            Pins = pins,
            Bank = pins.Select(p => p.Name).Concat(spare).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
            Region = region,
        };
    }

    /// <summary>The hint for an answer: the region its bone is in, or its first letter; empty when hints are off.</summary>
    private static string HintFor(ContentPack pack, HintKind hints, string answer, string region) => hints switch
    {
        HintKind.Region when region.Length > 0 => "In the region: " + pack.GroupName(region),
        HintKind.FirstLetter when answer.FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0' => $"It starts with “{char.ToUpperInvariant(c)}”.",
        _ => "",
    };

    /// <summary>
    /// Other bones to offer as wrong answers, nearest first: those in the
    /// same region, then each wider region in turn, then everything of the
    /// same kind, so that the choices are ones a student could confuse.
    /// </summary>
    private static IEnumerable<List<Bone>> RingsAround(ContentPack pack, Bone bone)
    {
        HashSet<string> seen = new();
        List<string> level = bone.Groups.ToList();
        while (level.Count > 0)
        {
            List<Bone> ring = level.SelectMany(g => pack.BonesInGroup(g)).Where(b => b.Kind == bone.Kind).Distinct().ToList();
            yield return ring;
            foreach (string id in level) seen.Add(id);
            level = level.Select(g => pack.GroupById(g)?.Parent).Where(p => !string.IsNullOrEmpty(p) && !seen.Contains(p!)).Select(p => p!).Distinct().ToList();
        }
        yield return pack.Bones.Where(b => b.Kind == bone.Kind).ToList();
        yield return pack.Bones.ToList();
    }

    private static Question SideOfBone(ContentPack pack, StudyScan scan, StudyOptions options, string region, Random random)
    {
        string left = Capitalised(pack.Text("side.left")), right = Capitalised(pack.Text("side.right"));
        return new Question
        {
            Kind = QuestionKind.SideOfBone,
            Key = StudyKeys.SideKey(scan.Bone),
            SpecimenId = scan.Specimen.Id,
            BoneId = scan.Bone.Id,
            Prompt = pack.BoneName(scan.Bone) + ": which side of the body is it from?",
            Thing = pack.BoneName(scan.Bone) + ": its side",
            Choices = new[] { left, right },
            Correct = scan.Bone.Side == Side.Left ? 0 : 1,
            Answer = scan.Bone.Side == Side.Left ? left : right,
            Mode = AnswerMode.Choices,
            RightId = scan.Bone.Side == Side.Left ? "left" : "right",
            Region = region,
            Start = StudyViews.StartFor(options.Start, scan.SetUp, random),
        };
    }

    private static Question? NameFeature(ContentPack pack, StudyScan scan, Annotation feature, List<StudyScan> inScope, IReadOnlyList<StudyScan> everywhere, StudyOptions options, string region, Random random)
    {
        KindChoice choice = options.AnswerChoice(StudyKinds.Feature);
        string right = feature.Name.Trim();
        List<string> choices = new() { right };
        IEnumerable<IEnumerable<StudyScan>> rings = new IEnumerable<StudyScan>[]
        {
            new[] { scan },
            inScope.Where(s => s.Bone.Id == scan.Bone.Id),
            inScope,
            everywhere,
        };
        foreach (IEnumerable<StudyScan> ring in rings)
        {
            List<string> names = ring.SelectMany(s => s.Features).Where(CanAsk).Select(f => f.Name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => !choices.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            Shuffle(names, random);
            foreach (string name in names)
            {
                if (choices.Count >= ChoiceCount) break;
                choices.Add(name);
            }
            if (choices.Count >= ChoiceCount) break;
        }
        // Answered from choices, with nothing else to choose from there is no question to ask; typed or from every name, there is.
        if (choices.Count < 2 && choice.Answer == AnswerMode.Choices) return null;
        // On Climb a feature's rungs start from 4 choices; with nothing else to choose from, from every name.
        bool climbs = choice.Answer == AnswerMode.Climb;
        int floor = choices.Count < 2 ? StudyClimb.EveryName : StudyClimb.FourChoices;
        Shuffle(choices, random);
        string landmark = StudyNames.LandmarkOf(pack, scan.Bone, right);
        string marking = landmark.Length > 0 ? pack.LandmarkById(landmark)?.Marking ?? "" : "";
        Question question = new()
        {
            Kind = QuestionKind.NameFeature,
            Key = FeatureKey(pack, scan.Bone, right, StudyKeys.SkillName),
            SpecimenId = scan.Specimen.Id,
            BoneId = scan.Bone.Id,
            FeatureIds = new[] { feature.Id },
            Prompt = "What is the marked feature?",
            Choices = choices,
            Correct = choices.IndexOf(right),
            Answer = right,
            Thing = right,
            Note = feature.Note.Trim(),
            Mode = climbs ? AnswerMode.Choices : choice.Answer,
            Climbs = climbs,
            RungFloor = floor,
            Names = choice.Names,
            RightId = StudyNames.FeatureId(pack, scan.Bone, right),
            Hint = options.Hints switch
            {
                HintKind.Region when marking.Length > 0 => $"It is a {marking}.",
                HintKind.FirstLetter => HintFor(pack, HintKind.FirstLetter, right, ""),
                _ => "",
            },
            Region = region,
            Start = StudyViews.StartFor(options.Start, scan.SetUp, random),
        };
        return climbs ? StudyClimb.Place(question, floor) : question;
    }

    private static string Capitalised(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    internal static void Shuffle<T>(List<T> list, Random random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
