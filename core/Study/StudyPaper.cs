// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Core.Study;

/// <summary>How a station shows the structure it asks about (L-13): a numbered pin at a spot, or a numbered thread round an area.</summary>
public enum PinLook
{
    Pin,
    Thread,
}

/// <summary>What a station of an exam paper asks.</summary>
public enum StationAsks
{
    /// <summary>"Name the structure at pin n": the pinned mark's name, typed.</summary>
    NameIt,
    /// <summary>"Name the bone": the scan's bone, typed (with its side, when the paper asks it and the side is sure). Needs no mark.</summary>
    NameTheBone,
    /// <summary>Name it, then a question about it: a second part written by the paper's maker (D-259), or asked from the collection's facts (D-274 g).</summary>
    TwoParts,
}

/// <summary>A paper's stations: drawn once and kept, the same every time it is sat; or drawn afresh each time.</summary>
public enum StationDraw
{
    Fixed,
    Afresh,
}

/// <summary>Whether a station's scan may be turned: yes (a bone picked up off the bench), no (a pinned prosection), or as each station says.</summary>
public enum PaperTurning
{
    Yes,
    No,
    EachItsOwn,
}

/// <summary>
/// The second part of a two-part station: the paper's own question about the
/// pinned structure, and the answers it accepts, written by the paper's maker
/// (D-259); typed answers are judged by the one answer matcher with the
/// paper's spelling. Or (Stage 10, D-274 g) a question asked from the
/// collection's facts about the structure pinned (what attaches, passes or
/// meets there, what is at risk if it breaks): drawn when the paper is sat,
/// so that it follows the facts as the team writes them, its right answers
/// all to be named (D-275, answer 4).
/// </summary>
public sealed class SecondPart
{
    public const int LongestQuestion = 200, LongestAnswer = 120, MostAnswers = 8;

    public string Question { get; set; } = "";
    /// <summary>The answers accepted; the first is the one shown as right.</summary>
    public List<string> Answers { get; set; } = new();
    /// <summary>Asked from the collection's facts about the structure pinned, not written (a question and answers written are kept but not asked).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FromFacts { get; set; }
    /// <summary>From the facts: the kind it asks (attaches, passes, meets, breaks); none for the first of them the facts hold.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Kind { get; set; }

    /// <summary>It has a question and at least one answer.</summary>
    [JsonIgnore] public bool IsWritten => Question.Trim().Length > 0 && Answers.Any(a => a.Trim().Length > 0);
    /// <summary>It can be asked: from the facts, or written.</summary>
    [JsonIgnore] public bool IsSet => FromFacts || IsWritten;
    /// <summary>The kind asked from the facts, or empty for the first they hold.</summary>
    [JsonIgnore] public string KindId => FromFacts ? Kind ?? "" : "";

    public SecondPart Copy() => new() { Question = Question, Answers = Answers.ToList(), FromFacts = FromFacts, Kind = Kind };

    public void Tidy()
    {
        Question = StudyPaper.Shorten((Question ?? "").Trim(), LongestQuestion);
        Answers = (Answers ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => StudyPaper.Shorten(a.Trim(), LongestAnswer))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MostAnswers).ToList();
        string kind = (Kind ?? "").Trim().ToLowerInvariant();
        Kind = FromFacts && StudyFacts.PaperKindIds.Contains(kind) ? kind : null;
    }

    /// <summary>The answers as written in one box: separated by semicolons.</summary>
    public string AnswersInOneLine() => string.Join("; ", Answers);

    /// <summary>The answers from one box, separated by semicolons (or new lines).</summary>
    public static List<string> AnswersFrom(string text) =>
        (text ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}

/// <summary>One station of a fixed paper: a scan, the mark it pins (none for "name the bone"), what it asks and how its pin looks.</summary>
public sealed class PaperStation
{
    /// <summary>The scan, by its id (the collection's, or one of the person's own).</summary>
    public string Scan { get; set; } = "";
    /// <summary>The mark pinned, by its name on the scan; empty for "name the bone".</summary>
    public string Mark { get; set; } = "";
    public StationAsks Asks { get; set; } = StationAsks.NameIt;
    public PinLook Pin { get; set; } = PinLook.Pin;
    /// <summary>When the paper's stations each say: whether this one's scan may be turned.</summary>
    public bool MayTurn { get; set; } = true;
    /// <summary>For a two-part station: its second part.</summary>
    public SecondPart? Second { get; set; }

    public PaperStation Copy() => new() { Scan = Scan, Mark = Mark, Asks = Asks, Pin = Pin, MayTurn = MayTurn, Second = Second?.Copy() };

    /// <summary>It asks two parts and its second part is written, or asked from the collection's facts.</summary>
    [JsonIgnore] public bool HasTwoParts => Asks == StationAsks.TwoParts && Second is { IsSet: true };
    /// <summary>Its second part is asked from the collection's facts (D-274 g).</summary>
    [JsonIgnore] public bool PartFromFacts => Asks == StationAsks.TwoParts && Second is { FromFacts: true };

    public void Tidy()
    {
        Scan = (Scan ?? "").Trim();
        Mark = Asks == StationAsks.NameTheBone ? "" : (Mark ?? "").Trim();
        Second?.Tidy();
        if (Asks != StationAsks.TwoParts) Second = null;
    }
}

/// <summary>
/// An exam paper (L-13; page S5, approved with the answers, D-259): a
/// practical exam on the scans, as in the lab. Numbered stations, each a scan
/// with a pin (or a thread round an area) on one structure; a bell that moves
/// on when a station's time is up (Next goes on sooner, never back); typed
/// answers only, with the paper's spelling; nothing marked until the answer
/// sheet at the end. Fixed (the same stations every time, for a class or a
/// before-and-after test) or drawn afresh each time from what it draws on.
/// The person's own papers are kept with their saved sessions; ready-made ones
/// come with the collection; any can go to a file and come from one (L-62).
/// </summary>
public sealed class StudyPaper
{
    public const int LongestName = 80, LongestNote = 600, MostStations = 200;
    public const int LeastSeconds = 10, MostSeconds = 600;
    /// <summary>The station counts offered as Bones starts, besides "all".</summary>
    public static readonly int[] Counts = { 10, 20, 30 };
    public static readonly int[] StationSeconds = { 45, 60, 90 };
    public static readonly int[] TwoPartSecondsOffered = { 90, 120 };

    /// <summary>Lower case letters, digits and underscores, unique among the papers of its file.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>A note from its maker for whoever sits it.</summary>
    public string Note { get; set; } = "";
    /// <summary>What its stations are drawn from: the planner's "what to study" (the collection or one's own scans, regions, sets, ratings).</summary>
    public StudyOptions From { get; set; } = new();
    /// <summary>How many stations; 0 for every one there is.</summary>
    public int Count { get; set; } = 20;
    public StationDraw Draw { get; set; } = StationDraw.Fixed;
    /// <summary>Stations may ask the name of a pinned structure.</summary>
    public bool NameMarks { get; set; } = true;
    /// <summary>Stations may ask the name of the bone.</summary>
    public bool NameBones { get; set; } = true;
    /// <summary>"Name the bone" asks its side too, where the side is sure.</summary>
    public SideAsked BoneSide { get; set; } = SideAsked.No;
    /// <summary>Stations with a second part (written, or from the collection's facts) ask it.</summary>
    public bool SecondParts { get; set; } = true;
    /// <summary>
    /// Stations drawn (afresh each time, or once for a fixed paper) take a
    /// second part from the collection's facts where the structure pinned has
    /// some (D-274 g): one of the kinds those facts hold, chosen at random.
    /// Off as a paper is made and in papers made before it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FactParts { get; set; }
    /// <summary>How an area or a painted mark is pinned when stations are drawn: a pin at its middle, or a thread round it.</summary>
    public PinLook OnAnArea { get; set; } = PinLook.Pin;
    /// <summary>A station's time, in seconds.</summary>
    public int Seconds { get; set; } = 60;
    /// <summary>A two-part station's time, in seconds.</summary>
    public int TwoPartSeconds { get; set; } = 90;
    public PaperTurning Turning { get; set; } = PaperTurning.Yes;
    /// <summary>The paper's spelling; whoever sits it may change it before starting, and the answer sheet says which was used.</summary>
    public Spelling Spelling { get; set; } = Spelling.Exact;
    /// <summary>Ask for a name to put on the answer sheet.</summary>
    public bool AskName { get; set; } = true;
    /// <summary>Its answers count in results; off, it is a practice paper and keeps nothing.</summary>
    public bool Counted { get; set; } = true;
    /// <summary>A fixed paper's stations, in order.</summary>
    public List<PaperStation> Stations { get; set; } = new();
    /// <summary>Comes with the collection, so it can be sat and copied but not changed or removed.</summary>
    [JsonIgnore] public bool ReadyMade { get; set; }

    internal static string Shorten(string text, int most) => text.Length > most ? text[..most].TrimEnd() : text;

    public string ToText()
    {
        Tidy();
        return JsonSerializer.Serialize(this, StudyOptions.Json).Replace("\r\n", "\n");
    }

    public static StudyPaper FromText(string text)
    {
        StudyPaper paper = JsonSerializer.Deserialize<StudyPaper>(text, StudyOptions.Json) ?? new StudyPaper();
        paper.Tidy();
        return paper;
    }

    /// <summary>A copy that shares nothing with this one.</summary>
    public StudyPaper Copy()
    {
        StudyPaper copy = FromText(ToText());
        copy.ReadyMade = ReadyMade;
        return copy;
    }

    /// <summary>
    /// The paper as it stands, written out without being put right first: to
    /// tell whether it has changed while it is being made, when a second part
    /// written for a station that asks one part for now must not be lost.
    /// </summary>
    public string Snapshot() => JsonSerializer.Serialize(this, StudyOptions.Json);

    /// <summary>A copy as it stands, not put right: kept while it is being made.</summary>
    public StudyPaper CopyAsItStands()
    {
        StudyPaper copy = JsonSerializer.Deserialize<StudyPaper>(Snapshot(), StudyOptions.Json) ?? new StudyPaper();
        copy.ReadyMade = ReadyMade;
        return copy;
    }

    /// <summary>Put right what a file may hold amiss: a missing name, numbers out of range, stations with no scan.</summary>
    public void Tidy()
    {
        Name = Shorten((Name ?? "").Trim(), LongestName);
        if (Name.Length == 0) Name = "Exam paper";
        Note = Shorten((Note ?? "").Trim(), LongestNote);
        From ??= new StudyOptions();
        From.Tidy();
        Count = Count <= 0 ? 0 : Math.Min(Count, MostStations);
        Seconds = Math.Clamp(Seconds, LeastSeconds, MostSeconds);
        TwoPartSeconds = Math.Clamp(TwoPartSeconds, Seconds, MostSeconds);
        Stations = (Stations ?? new List<PaperStation>()).Where(s => s != null && !string.IsNullOrWhiteSpace(s.Scan)).Take(MostStations).ToList();
        foreach (PaperStation station in Stations) station.Tidy();
    }

    /// <summary>A station's time: longer when it asks two parts.</summary>
    public int SecondsFor(PaperStation station) => station.HasTwoParts && SecondParts ? TwoPartSeconds : Seconds;

    /// <summary>Whether a station's scan may be turned.</summary>
    public bool TurnsAt(PaperStation station) => Turning switch
    {
        PaperTurning.Yes => true,
        PaperTurning.No => false,
        _ => station.MayTurn,
    };

    /// <summary>How many stations it has, or asks for when drawn afresh (0: all there are).</summary>
    public int StationCount => Draw == StationDraw.Fixed ? Stations.Count : Count;

    /// <summary>About how long it takes, in whole minutes (at least 1).</summary>
    public int Minutes()
    {
        double seconds = Draw == StationDraw.Fixed ? Stations.Sum(SecondsFor) : Count * (double)Seconds;
        return Math.Max(1, (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Its line in the Study panel: "20 stations · fixed · 60 s each";
    /// <paramref name="here"/> stations sat on this computer when fewer than it has ("11 of its 12 stations").
    /// </summary>
    public string Describe(int? here = null)
    {
        int count = StationCount;
        string stations = Draw == StationDraw.Afresh && count == 0 ? "every station there is"
            : here is { } n && n < count ? $"{n} of its {count} stations"
            : count == 1 ? "1 station" : $"{count} stations";
        string draw = Draw == StationDraw.Fixed ? "fixed" : "drawn afresh each time";
        return $"{stations} · {draw} · {Seconds} s each";
    }
}

/// <summary>Exam papers: their stations drawn, turned into questions, sat as a session, and marked on an answer sheet.</summary>
public static class StudyPapers
{
    /// <summary>The right answer's id for a station's second part (its number after it).</summary>
    public const string SecondPartPrefix = "second:";

    /// <summary>How an area or a painted mark is pinned, as the paper says; a point or a line takes a pin.</summary>
    public static PinLook PinFor(Annotation mark, PinLook onAnArea) =>
        mark.Kind is AnnotationKind.Area or AnnotationKind.Brush ? onAnArea : PinLook.Pin;

    /// <summary>
    /// Every station a paper could draw from what it draws on: each mark that
    /// can be asked about on each scan in scope, and each scan's bone, as the
    /// paper allows. A mark on two scans gives a station on each.
    /// </summary>
    public static List<PaperStation> Candidates(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyPaper paper, IReadOnlySet<string>? bookmarkScans = null)
    {
        List<PaperStation> list = new();
        foreach (StudyScan scan in StudyPlanner.ScansFor(pack, scans, paper.From, bookmarkScans))
        {
            if (paper.NameBones) list.Add(new PaperStation { Scan = scan.Specimen.Id, Asks = StationAsks.NameTheBone });
            if (!paper.NameMarks) continue;
            foreach (IGrouping<string, Annotation> named in scan.Features.Where(StudyBuilder.CanAsk).GroupBy(f => f.Name.Trim(), StringComparer.OrdinalIgnoreCase))
                list.Add(new PaperStation { Scan = scan.Specimen.Id, Mark = named.First().Name.Trim(), Asks = StationAsks.NameIt, Pin = PinFor(named.First(), paper.OnAnArea) });
        }
        return list;
    }

    /// <summary>
    /// What a station asks about, as results know it: a mark's name on its bone,
    /// or the bone. The same thing on two scans is one key.
    /// </summary>
    public static string KeyOf(ContentPack pack, IReadOnlyList<StudyScan> scans, PaperStation station)
    {
        if (scans.FirstOrDefault(s => s.Specimen.Id == station.Scan) is not { } scan) return "scan:" + station.Scan + ":" + station.Mark;
        return station.Asks == StationAsks.NameTheBone ? StudyKeys.BoneKey(scan.Bone) : StudyBuilder.FeatureKey(pack, scan.Bone, station.Mark, StudyKeys.SkillName);
    }

    /// <summary>
    /// Draw a paper's stations: one for each thing known (a mark's name on a
    /// bone counts once, whichever scan shows it), as many as the paper asks,
    /// in a mixed order, a bone's "name the bone" before the marks of that bone.
    /// </summary>
    public static List<PaperStation> Draw(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyPaper paper, Random random, IReadOnlySet<string>? bookmarkScans = null)
    {
        List<PaperStation> one = Candidates(pack, scans, paper, bookmarkScans)
            .GroupBy(c => KeyOf(pack, scans, c))
            .Select(g => g.ElementAt(random.Next(g.Count())))
            .ToList();
        StudyBuilder.Shuffle(one, random);
        int count = paper.Count > 0 ? Math.Min(paper.Count, one.Count) : one.Count;
        List<PaperStation> chosen = one.Take(count).ToList();
        // A bone's name is asked before the marks on it: a mark's name can give the bone away.
        Dictionary<string, string> boneOf = scans.ToDictionary(s => s.Specimen.Id, s => StudyKeys.WithoutSide(s.Bone.Id), StringComparer.Ordinal);
        List<PaperStation> ordered = new();
        foreach (PaperStation station in chosen)
        {
            if (station.Asks != StationAsks.NameTheBone) { ordered.Add(station); continue; }
            string bone = boneOf.GetValueOrDefault(station.Scan, "");
            int first = ordered.FindIndex(s => boneOf.GetValueOrDefault(s.Scan, "") == bone);
            if (first < 0) ordered.Add(station);
            else ordered.Insert(first, station);
        }
        if (paper.FactParts)
            foreach (PaperStation station in ordered) WithFactPart(pack, scans, station, random);
        return ordered;
    }

    /// <summary>The mark a station pins on its scan, by its name, when it can be asked about.</summary>
    private static Annotation? MarkOf(StudyScan scan, string name) =>
        scan.Features.Where(StudyBuilder.CanAsk).FirstOrDefault(f => string.Equals(f.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A station just drawn given a second part from the collection's facts,
    /// when the structure it pins has some: of one of the kinds they hold,
    /// chosen at random. "Name the bone" and a structure with no such facts
    /// ask one part, as before.
    /// </summary>
    private static void WithFactPart(ContentPack pack, IReadOnlyList<StudyScan> scans, PaperStation station, Random random)
    {
        if (station.Asks == StationAsks.NameTheBone) return;
        if (scans.FirstOrDefault(s => s.Specimen.Id == station.Scan) is not { } scan || MarkOf(scan, station.Mark) is not { } mark) return;
        List<string> kinds = StudyFacts.PaperKindsAt(pack, scan, mark);
        if (kinds.Count == 0) return;
        station.Asks = StationAsks.TwoParts;
        station.Second = new SecondPart { FromFacts = true, Kind = kinds[random.Next(kinds.Count)] };
    }

    /// <summary>
    /// A fixed paper's stations whose second part is asked from the
    /// collection's facts but whose structure has none of its kind now (the
    /// facts changed, or the station came in a file): they ask the name only,
    /// until the team writes such facts.
    /// </summary>
    public static List<PaperStation> FactPartsMissing(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyPaper paper) =>
        paper.Stations.Where(s => FactPartMissing(pack, scans, s)).ToList();

    /// <summary>
    /// One station whose second part is asked from the collection's facts but
    /// whose structure has none of its kind now (see <see cref="FactPartsMissing"/>):
    /// false for any other station, and for one whose scan or mark is not found.
    /// </summary>
    public static bool FactPartMissing(ContentPack pack, IReadOnlyList<StudyScan> scans, PaperStation station) =>
        station.PartFromFacts && FactKindsAt(pack, scans, station) is { } kinds
        && !(station.Second!.KindId.Length == 0 ? kinds.Count > 0 : kinds.Contains(station.Second.KindId));

    /// <summary>
    /// The kinds (by id) a second part from the collection's facts could ask at
    /// a station's structure (<see cref="StudyFacts.PaperKindsAt"/>); null for
    /// "name the bone", or when its scan or its mark is not found.
    /// </summary>
    public static List<string>? FactKindsAt(ContentPack pack, IReadOnlyList<StudyScan> scans, PaperStation station) =>
        station.Asks != StationAsks.NameTheBone && scans.FirstOrDefault(x => x.Specimen.Id == station.Scan) is { } scan && MarkOf(scan, station.Mark) is { } mark
            ? StudyFacts.PaperKindsAt(pack, scan, mark) : null;

    /// <summary>
    /// A paper's questions, station by station, numbered from 1: a fixed
    /// paper's stations as kept, or a paper drawn afresh drawn now. A station
    /// whose scan is not on this computer, or whose mark is not on the scan,
    /// is left out (and listed in <paramref name="leftOut"/>), and the rest are
    /// numbered on. A two-part station gives two questions, the second following
    /// the first on the same scan and sharing its time. A second part from the
    /// collection's facts is drawn now, from the facts as they are; when they
    /// hold none of its kind at the structure, the station asks its name only,
    /// in a one-part station's time (<see cref="FactPartsMissing"/>).
    /// </summary>
    public static List<Question> Questions(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyPaper paper, Random random, out List<PaperStation> leftOut,
        IReadOnlySet<string>? bookmarkScans = null)
    {
        leftOut = new List<PaperStation>();
        List<PaperStation> stations = paper.Draw == StationDraw.Fixed ? paper.Stations : Draw(pack, scans, paper, random, bookmarkScans);
        List<Question> questions = new();
        KindChoice feature = paper.From.AnswerChoice(StudyKinds.Feature);
        KindChoice bone = paper.From.AnswerChoice(StudyKinds.Bone);
        int number = 0;
        foreach (PaperStation station in stations)
        {
            StudyScan? scan = scans.FirstOrDefault(s => s.Specimen.Id == station.Scan);
            Annotation? mark = scan == null || station.Asks == StationAsks.NameTheBone ? null : MarkOf(scan, station.Mark);
            if (scan == null || (station.Asks != StationAsks.NameTheBone && mark == null))
            {
                leftOut.Add(station);
                continue;
            }
            number++;
            string region = StudyPlanner.RegionOf(pack, scan.Bone);
            int seconds = paper.SecondsFor(station);
            bool turns = paper.TurnsAt(station);
            if (station.Asks == StationAsks.NameTheBone)
            {
                bool paired = scan.Bone.Kind == BoneKind.Bone && scan.Bone.Side != Side.Midline;
                bool sideAsked = paper.BoneSide == SideAsked.WhenSure && paired && StudyBuilder.SideCanBeAsked(scan);
                string right = StudyNames.Shown(pack, scan.Bone, bone.Names);
                questions.Add(new Question
                {
                    Kind = QuestionKind.NameBone,
                    Key = StudyKeys.BoneKey(scan.Bone),
                    SpecimenId = scan.Specimen.Id,
                    BoneId = scan.Bone.Id,
                    Prompt = sideAsked ? "Name the bone, and its side." : "Name the bone.",
                    Answer = right,
                    Thing = right,
                    Mode = AnswerMode.Typed,
                    Names = bone.Names,
                    RightId = StudyKeys.BoneOf(scan.Bone),
                    SideWanted = StudyNames.SideWanted(scan.Bone, sideAsked),
                    SideAsked = sideAsked,
                    Region = region,
                    Station = number, Pin = station.Pin, Seconds = seconds, MayTurn = turns, Paper = paper.Id,
                });
                continue;
            }
            string name = mark!.Name.Trim();
            Question? fromFacts = paper.SecondParts && station.PartFromFacts ? StudyFacts.PaperPart(pack, scan, mark, station.Second!.KindId, paper.From, random) : null;
            bool written = paper.SecondParts && station.HasTwoParts && !station.PartFromFacts;
            if (station.PartFromFacts) seconds = fromFacts != null ? paper.TwoPartSeconds : paper.Seconds;
            Question first = new()
            {
                Kind = QuestionKind.NameFeature,
                Key = StudyBuilder.FeatureKey(pack, scan.Bone, name, StudyKeys.SkillName),
                SpecimenId = scan.Specimen.Id,
                BoneId = scan.Bone.Id,
                FeatureIds = scan.Features.Where(f => string.Equals(f.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)).Select(f => f.Id).Take(1).ToList(),
                Prompt = $"Name the structure at pin {number}.",
                Answer = name,
                Thing = name,
                Note = mark.Note.Trim(),
                Mode = AnswerMode.Typed,
                Names = feature.Names,
                RightId = StudyNames.FeatureId(pack, scan.Bone, name),
                Region = region,
                Station = number, Pin = station.Pin, Seconds = seconds, MayTurn = turns, Paper = paper.Id,
            };
            questions.Add(first);
            if (fromFacts != null)
            {
                // The facts' question, on the station's scan with its pin, following the name and sharing its time; kept by its landmark and kind.
                questions.Add(new Question(fromFacts)
                {
                    SpecimenId = first.SpecimenId,
                    BoneId = first.BoneId,
                    FeatureIds = first.FeatureIds,
                    Start = first.Start,
                    Region = region,
                    Follows = first.Key,
                    StationPart = 2,
                    Station = number, Pin = station.Pin, Seconds = seconds, MayTurn = turns, Paper = paper.Id,
                });
            }
            else if (written)
            {
                SecondPart second = station.Second!;
                List<string> accepted = second.Answers.Where(a => a.Trim().Length > 0).ToList();
                questions.Add(new Question(first)
                {
                    Key = $"paper:{paper.Id}:{number}",
                    Prompt = second.Question.Trim(),
                    Answer = accepted[0],
                    Thing = name + ": " + second.Question.Trim(),
                    Note = "",
                    RightId = SecondPartPrefix + number,
                    Follows = first.Key,
                    StationPart = 2,
                    Accepted = accepted,
                });
            }
        }
        return questions;
    }

    /// <summary>What a paper could draw from what it draws on: each thing known once, and how many of those are marks and how many bones.</summary>
    /// <summary>
    /// What a paper could draw from what column 1 chooses: everything, the
    /// marks, the bones, and the marks whose structure has facts in the
    /// collection a second part could be asked from (<see cref="FactKindsAt"/>).
    /// </summary>
    public sealed record PaperReach(int All, int Marks, int Bones, int WithFacts = 0);

    public static PaperReach Reach(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyPaper paper, IReadOnlySet<string>? bookmarkScans = null)
    {
        List<PaperStation> one = Candidates(pack, scans, paper, bookmarkScans).GroupBy(c => KeyOf(pack, scans, c)).Select(g => g.First()).ToList();
        int withFacts = pack.Facts.Count == 0 ? 0 : one.Count(s => FactKindsAt(pack, scans, s) is { Count: > 0 });
        return new PaperReach(one.Count, one.Count(s => s.Asks != StationAsks.NameTheBone), one.Count(s => s.Asks == StationAsks.NameTheBone), withFacts);
    }

    /// <summary>
    /// The choices a fixed paper's stations are drawn with: what they are drawn
    /// from, how many, what they may ask and how an area is pinned. Stations
    /// drawn with other choices no longer show them.
    /// </summary>
    public static string DrawnWith(StudyPaper paper) =>
        string.Join("|", (paper.From ?? new StudyOptions()).ToText(), paper.Count.ToString(CultureInfo.InvariantCulture), paper.NameMarks, paper.NameBones, paper.OnAnArea, paper.FactParts);

    /// <summary>
    /// Another station in place of one of a fixed paper's (Draw another):
    /// something none of its other stations asks, and not what this one asked;
    /// a mark for a mark and a bone for a bone where there is one, else
    /// anything left. Null when there is nothing left to draw.
    /// </summary>
    public static PaperStation? DrawAnother(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyPaper paper, int index, Random random, IReadOnlySet<string>? bookmarkScans = null)
    {
        if (index < 0 || index >= paper.Stations.Count) return null;
        PaperStation was = paper.Stations[index];
        HashSet<string> asked = paper.Stations.Where((_, i) => i != index).Select(s => KeyOf(pack, scans, s)).ToHashSet();
        string own = KeyOf(pack, scans, was);
        List<PaperStation> left = Candidates(pack, scans, paper, bookmarkScans).Where(c => KeyOf(pack, scans, c) is var key && key != own && !asked.Contains(key)).ToList();
        if (left.Count == 0) return null;
        bool bone = was.Asks == StationAsks.NameTheBone;
        List<PaperStation> alike = left.Where(c => (c.Asks == StationAsks.NameTheBone) == bone).ToList();
        List<PaperStation> from = alike.Count > 0 ? alike : left;
        PaperStation chosen = from[random.Next(from.Count)].Copy();
        chosen.MayTurn = was.MayTurn;
        if (paper.FactParts) WithFactPart(pack, scans, chosen, random);
        return chosen;
    }

    /// <summary>
    /// A mark made a station of a fixed paper, at its end (a mark's
    /// right-click › Add to a paper), pinned as the paper pins an area.
    /// Returns its number; or, when a station already asks that mark on that
    /// scan, that station's number and true; 0 when the paper is full.
    /// </summary>
    public static (int Number, bool Already) AddMark(StudyPaper paper, string scan, Annotation mark)
    {
        string name = mark.Name.Trim();
        int at = paper.Stations.FindIndex(s => s.Scan == scan && s.Asks != StationAsks.NameTheBone && string.Equals(s.Mark.Trim(), name, StringComparison.OrdinalIgnoreCase));
        if (at >= 0) return (at + 1, true);
        if (paper.Stations.Count >= StudyPaper.MostStations) return (0, false);
        paper.Stations.Add(new PaperStation { Scan = scan, Mark = name, Asks = StationAsks.NameIt, Pin = PinFor(mark, paper.OnAnArea) });
        return (paper.Stations.Count, false);
    }

    /// <summary>The names a second part is judged against: its accepted answers, as one entry; for one from the facts, every name of its kind.</summary>
    public static List<NameEntry> SecondPartNames(Question question) =>
        question.FromFacts ? question.NameList.ToList() : new() { new NameEntry(question.RightId, question.Accepted.ToArray()) };

    /// <summary>
    /// The choices a paper is sat with: answers at the end, typed with the
    /// spelling chosen, a station's time by the clock (the bell), nothing asked
    /// again, no hints; counted unless it is a practice paper.
    /// </summary>
    public static StudyOptions SessionOptions(StudyPaper paper, Spelling spelling)
    {
        StudyOptions options = new()
        {
            AnswersAtEnd = true,
            Spelling = spelling,
            CountResults = paper.Counted,
            AskMissedAgain = false,
            AllowSkip = true,
            Hints = HintKind.Off,
            AskSure = false,
            SecondsPerQuestion = paper.Seconds,
            ShowNotes = false,
            Length = 0,
        };
        options.Tidy();
        return options;
    }

    /// <summary>The name the study log keeps a paper's answer under: the paper and the station.</summary>
    public static string LogName(StudyPaper paper, Question question) =>
        question.Station > 0 ? $"{paper.Name} · station {question.Station}" + (question.StationPart == 2 ? ", part 2" : "") : paper.Name;

    /// <summary>The spelling's name, as a sheet says it.</summary>
    public static string SpellingName(Spelling spelling) => spelling switch
    {
        Spelling.Exact => "Exact",
        Spelling.Close => "Close",
        _ => "Loose",
    };
}

/// <summary>One line of an answer sheet: a station's part, the right answer, the answer given and its mark.</summary>
public sealed class SheetLine
{
    public int Station { get; init; }
    /// <summary>1, or 2 for a second part.</summary>
    public int Part { get; init; } = 1;
    public bool HasTwoParts { get; init; }
    public string Asked { get; init; } = "";
    public string Right { get; init; } = "";
    /// <summary>What was typed; empty for no answer.</summary>
    public string Given { get; init; } = "";
    public AnswerMark Mark { get; init; } = AnswerMark.Wrong;
    /// <summary>Counted as right (a slip under Close or Loose is counted and marked close).</summary>
    public bool Counted { get; init; }
    /// <summary>A line under it: the spelling, another name it was known by, no answer at the bell.</summary>
    public string Note { get; init; } = "";
    public string Scan { get; init; } = "";
    public PinLook Pin { get; init; }
    /// <summary>"pin", "thread", "the bone" or "two parts", as the sheet heads the station.</summary>
    public string How { get; init; } = "";
}

/// <summary>
/// An exam paper's answer sheet (L-13): every station with the right answer,
/// the answer given and its mark; the score; the spelling used; the name
/// given; when it was sat. Saved to hand in as a picture (made by the app) and
/// as the same lines in a CSV (D-259).
/// </summary>
public sealed class PaperSheet
{
    public string Paper { get; init; } = "";
    public string Name { get; init; } = "";
    public Spelling Spelling { get; init; }
    /// <summary>The paper's own spelling, when the sitter changed it.</summary>
    public Spelling PaperSpelling { get; init; }
    public bool Fixed { get; init; }
    public bool Counted { get; init; }
    public DateTimeOffset Started { get; init; }
    public DateTimeOffset Ended { get; init; }
    public IReadOnlyList<SheetLine> Lines { get; init; } = Array.Empty<SheetLine>();

    /// <summary>Marks given: the lines counted right.</summary>
    public int Marks => Lines.Count(l => l.Counted);
    /// <summary>Marks there were: a line for each station, two for a two-part station.</summary>
    public int OutOf => Lines.Count;
    public int Stations => Lines.Select(l => l.Station).Distinct().Count();
    public int TwoPartStations => Lines.Count(l => l.Part == 2);
    public int RightCount => Lines.Count(l => l.Mark == AnswerMark.Right);
    public int CloseCount => Lines.Count(l => l.Mark == AnswerMark.Close);
    public int WrongCount => Lines.Count(l => l.Mark == AnswerMark.Wrong);

    /// <summary>The spelling used, as the sheet says it: "Exact, the paper’s own", or "Close (the paper’s: Exact)".</summary>
    public string SpellingWords => Spelling == PaperSpelling
        ? $"{StudyPapers.SpellingName(Spelling)}, the paper’s own"
        : $"{StudyPapers.SpellingName(Spelling)} (the paper’s: {StudyPapers.SpellingName(PaperSpelling)})";

    /// <summary>
    /// The sheet of a paper sat: each of its questions (as <see cref="StudyPapers.Questions"/>
    /// gave them) becomes a line with its answer; one never reached (the paper
    /// ended early) is a line with no answer.
    /// </summary>
    public static PaperSheet From(StudyPaper paper, IReadOnlyList<Question> questions, StudySession session, Spelling spelling, string name, DateTimeOffset started, DateTimeOffset ended)
    {
        Dictionary<Question, StudyAnswer> answered = new(ReferenceEqualityComparer.Instance);
        foreach (StudyAnswer answer in session.Answers) answered.TryAdd(answer.Question, answer);
        HashSet<int> twoParts = questions.Where(q => q.StationPart == 2).Select(q => q.Station).ToHashSet();
        List<SheetLine> lines = new();
        foreach (Question question in questions)
        {
            answered.TryGetValue(question, out StudyAnswer? answer);
            string given = answer?.Given ?? "";
            AnswerMark mark = answer?.Mark ?? AnswerMark.Wrong;
            // A list answer right in full needs no note ("Right: all three."); one missed says what ("Not quite: 2 of 3. Missed: teres minor.").
            string note = given.Length == 0 ? (answer?.TimedOut == true ? "no answer: the bell" : "no answer")
                : question.FromFacts && answer is { Right: true, Mark: AnswerMark.Right } ? ""
                : answer?.Advice.Length > 0 ? answer.Advice
                : "";
            bool two = twoParts.Contains(question.Station);
            lines.Add(new SheetLine
            {
                Station = question.Station,
                Part = question.StationPart == 2 ? 2 : 1,
                HasTwoParts = two,
                Asked = question.Prompt,
                Right = question.Answer,
                Given = given,
                Mark = given.Length == 0 ? AnswerMark.Wrong : mark,
                Counted = answer?.Right == true && given.Length > 0,
                Note = note,
                Scan = question.SpecimenId,
                Pin = question.Pin,
                How = two ? "two parts" : question.Kind == QuestionKind.NameBone ? "the bone" : question.Pin == PinLook.Thread ? "thread" : "pin",
            });
        }
        return new PaperSheet
        {
            Paper = paper.Name, Name = name.Trim(), Spelling = spelling, PaperSpelling = paper.Spelling, Fixed = paper.Draw == StationDraw.Fixed,
            Counted = paper.Counted, Started = started, Ended = ended, Lines = lines,
        };
    }

    public static readonly string[] CsvColumns =
    {
        "paper", "name", "sat", "spelling", "station", "part", "question", "right answer", "answer", "mark", "counted", "note",
    };

    /// <summary>The sheet as a CSV file a spreadsheet opens: one line per station's part, quoted as the study log is.</summary>
    public string ToCsv()
    {
        StringBuilder text = new();
        text.Append(string.Join(",", CsvColumns)).Append('\n');
        string sat = Started.ToString("yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture);
        foreach (SheetLine line in Lines)
        {
            string[] cells =
            {
                Paper, Name, sat, StudyPapers.SpellingName(Spelling), line.Station.ToString(CultureInfo.InvariantCulture),
                line.HasTwoParts ? (line.Part == 2 ? "b" : "a") : "", line.Asked, line.Right, line.Given,
                line.Mark.ToString().ToLowerInvariant(), line.Counted ? "yes" : "no", line.Note,
            };
            text.Append(string.Join(",", cells.Select(StudyLog.Cell))).Append('\n');
        }
        text.Append(string.Join(",", new[] { Paper, Name, sat, StudyPapers.SpellingName(Spelling), "", "", "Total", "", "", "", $"{Marks} of {OutOf}", "" }.Select(StudyLog.Cell))).Append('\n');
        return text.ToString();
    }

    /// <summary>A file name for the saved sheet, from the paper and the name: letters, digits, spaces, dots, dashes and underscores only.</summary>
    public string FileStem()
    {
        string stem = (Name.Length > 0 ? $"{Paper} - {Name}" : Paper) + " - " + Started.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        StringBuilder safe = new();
        foreach (char c in stem) safe.Append(char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' ? c : ' ');
        return string.Join(" ", safe.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

/// <summary>
/// A file of study sessions and exam papers to give to someone (L-62): a
/// classmate, a study group or a class. It holds the choices and stations
/// only: never answers, results, study settings or anyone's name; bookmark
/// folders and colour codes, being the person's own, are left out. No server:
/// the file goes by mail, a shared drive or a stick.
/// </summary>
public sealed class StudyFile
{
    public const string Kind = "bones-study";
    public const int CurrentSchema = 1;
    public const string Extension = ".json";

    /// <summary>Says what the file is: always "bones-study".</summary>
    public string Of { get; set; } = Kind;
    public int Schema { get; set; } = CurrentSchema;
    public List<SavedSession> Sessions { get; set; } = new();
    public List<StudyPaper> Papers { get; set; } = new();

    /// <summary>The file's text for these sessions and papers: copies, with the person's own folders and codes left out.</summary>
    public static string Write(IEnumerable<SavedSession> sessions, IEnumerable<StudyPaper> papers)
    {
        StudyFile file = new()
        {
            Sessions = sessions.Select(s => s.Copy()).ToList(),
            Papers = papers.Select(p => p.Copy()).ToList(),
        };
        foreach (SavedSession session in file.Sessions) Strip(session.Options);
        foreach (StudyPaper paper in file.Papers) Strip(paper.From);
        return JsonSerializer.Serialize(file, StudyOptions.Json).Replace("\r\n", "\n") + "\n";
    }

    private static void Strip(StudyOptions options)
    {
        options.BookmarkFolders.Clear();
        options.Codes.Clear();
    }

    /// <summary>
    /// Read a file of sessions and papers. A file of bookmarks, or anything
    /// else, gives none and says so. A file of saved sessions as Bones keeps
    /// them on a computer (your-study-sessions.json) is read too: its sessions
    /// and papers, never its settings.
    /// </summary>
    public static StudyFile Read(string text, out string problem)
    {
        problem = "";
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                problem = "This is not a file of study sessions or exam papers.";
                return new StudyFile();
            }
            bool isOurs = document.RootElement.EnumerateObject().Any(p =>
                (p.NameEquals("of") && p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() == Kind)
                || p.NameEquals("sessions") || p.NameEquals("papers"));
            if (!isOurs)
            {
                problem = "This is not a file of study sessions or exam papers.";
                return new StudyFile();
            }
            StudyFile file = JsonSerializer.Deserialize<StudyFile>(text, StudyOptions.Json) ?? new StudyFile();
            file.Sessions = (file.Sessions ?? new List<SavedSession>()).Where(s => s != null).ToList();
            file.Papers = (file.Papers ?? new List<StudyPaper>()).Where(p => p != null).ToList();
            foreach (SavedSession session in file.Sessions) { session.Options ??= new StudyOptions(); session.Options.Tidy(); session.ReadyMade = false; }
            foreach (StudyPaper paper in file.Papers) { paper.Tidy(); paper.ReadyMade = false; }
            if (file.Schema > CurrentSchema) problem = "This file was written by a later version of Bones: what this one knows of it is read.";
            if (file.Sessions.Count == 0 && file.Papers.Count == 0 && problem.Length == 0) problem = "This file holds no study session and no exam paper.";
            return file;
        }
        catch (JsonException e)
        {
            problem = "The file could not be read: " + e.Message;
            return new StudyFile();
        }
    }

    /// <summary>A file name for these, from the first's name: letters, digits, spaces, dots, dashes and underscores only.</summary>
    public static string FileName(string name)
    {
        StringBuilder safe = new();
        foreach (char c in name.Trim()) safe.Append(char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' ? c : ' ');
        string stem = string.Join(" ", safe.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return (stem.Length > 0 ? stem : "study") + Extension;
    }

    /// <summary>
    /// The stations of a paper from a file that this computer cannot show:
    /// their scans are not here, or their marks are not on them. Said before the
    /// paper is added or sat.
    /// </summary>
    public static List<PaperStation> Missing(StudyPaper paper, IReadOnlyList<StudyScan> scans) =>
        paper.Draw != StationDraw.Fixed ? new List<PaperStation>()
            : paper.Stations.Where(s =>
            {
                StudyScan? scan = scans.FirstOrDefault(x => x.Specimen.Id == s.Scan);
                return scan == null || (s.Asks != StationAsks.NameTheBone
                    && !scan.Features.Where(StudyBuilder.CanAsk).Any(f => string.Equals(f.Name.Trim(), s.Mark, StringComparison.OrdinalIgnoreCase)));
            }).ToList();
}
