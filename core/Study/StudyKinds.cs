// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>The kinds of question a study session can ask. Each is described in <see cref="StudyKinds"/>, which the planner reads, so that a new kind joins the planner without changing it.</summary>
public enum QuestionKind
{
    /// <summary>A scan is shown with its name hidden: which bone is it?</summary>
    NameBone,
    /// <summary>A scan of a paired bone is shown: which side of the body is it from?</summary>
    SideOfBone,
    /// <summary>One feature is marked on the scan: what is it called?</summary>
    NameFeature,
    /// <summary>A feature's name is given: where is it on the scan?</summary>
    FindFeature,
    /// <summary>A close view of one part of a scan: which bone is it part of?</summary>
    PartOfBone,
    /// <summary>The scan cut through and seen face on: which bone is the section from?</summary>
    SectionOfBone,
    /// <summary>One piece of a scan cut for practice (pieces and Refit, PC-3), at its real size, turned any way: which bone is it from? Its planner line waits on page N1.</summary>
    PieceOfBone,
    /// <summary>The scan is shown turned away: turn it to anatomical position, or to show a named surface.</summary>
    OrientBone,
    /// <summary>A feature marked with a line is named: draw a line along it.</summary>
    TraceFeature,
    /// <summary>A feature marked as an area or with the brush is named: paint over it.</summary>
    PaintFeature,
    /// <summary>Several numbered pins on one scan: name each, or put each name in its place.</summary>
    LabelBone,
    /// <summary>A part of a scan very close, then less close look by look: which bone is it part of?</summary>
    MysteryBone,

    // ---- Beyond names (Stage 10, L-21; page S7 as answered, D-275): asked from the facts.
    /// <summary>A landmark lit: name every muscle or ligament attaching to it.</summary>
    AttachesHere,
    /// <summary>One attachment's area alone: whose origin, insertion or attachment is it?</summary>
    WhoseAttachment,
    /// <summary>A foramen, canal, notch or groove lit: name what passes.</summary>
    PassesHere,
    /// <summary>A joint's surface lit: name the bone it meets.</summary>
    MeetsSurface,
    /// <summary>A part of the bone lit: name what is at risk if it breaks there.</summary>
    AtRiskIfBreaks,
    /// <summary>Long, short, flat, irregular or sesamoid?</summary>
    KindOfBone,
    /// <summary>A juvenile scan: which centre of ossification is this? Not asked until the collection has juvenile scans.</summary>
    WhichCentre,
    /// <summary>What condition does this scan show, from its recorded condition? Not asked until a scan has one recorded.</summary>
    ScanShows,
}

/// <summary>How a question is answered.</summary>
public enum AnswerMode
{
    /// <summary>From every name there is: a box that filters as one types, over a list (for a bone, the skeleton's outline).</summary>
    EveryName,
    /// <summary>From four choices.</summary>
    Choices,
    /// <summary>Typed, and judged by the answer matcher with the person's spelling setting.</summary>
    Typed,
    /// <summary>On the bone itself: a click, a turn, a line or paint.</summary>
    OnBone,
    /// <summary>
    /// Climb: the app picks the way for each thing, a rung at a time (2
    /// choices, 4 choices, every name, typed), by how it went the last time
    /// (<see cref="StudyClimb"/>). A choice of the planner; a question itself
    /// is answered by the way of the rung it stands on.
    /// </summary>
    Climb,
    /// <summary>For labelling a bone: each pin's name is picked from a bank that holds two names too many.</summary>
    Bank,
    /// <summary>For labelling a bone: each name is put in its place on the bone, marked as "find it" is.</summary>
    Place,
}

/// <summary>What "put it in position" asks for.</summary>
public enum OrientAsk
{
    /// <summary>Anatomical position: as the bone sits in a person standing and facing you.</summary>
    Position,
    /// <summary>One named surface turned to face you (anterior, medial, palmar …).</summary>
    Surface,
    /// <summary>Either, question by question.</summary>
    Either,
}

/// <summary>Which forms of a name are shown and count as right.</summary>
public enum NameForms
{
    /// <summary>The English name, with its US spelling, synonyms, eponyms and everyday names.</summary>
    English,
    /// <summary>The Latin name (the English one where there is no Latin).</summary>
    Latin,
    /// <summary>Either: English shown, both counted.</summary>
    Either,
}

/// <summary>Whether a "which bone" answer must give the side too.</summary>
public enum SideAsked
{
    No,
    /// <summary>Only on a scan whose side the source states or an anatomist confirmed.</summary>
    WhenSure,
}

/// <summary>How near a click must be to a feature to count, for "find it".</summary>
public enum Nearness { Close, Normal, Loose }

/// <summary>How close a view of a part is.</summary>
public enum PartCloseness { CloseUp, VeryClose }

/// <summary>Which way a section is cut.</summary>
public enum CutWay
{
    /// <summary>Square to the scan's length (the way its points spread most).</summary>
    Across,
    /// <summary>Along the scan's length.</summary>
    Lengthwise,
    /// <summary>Any way at all.</summary>
    Any,
}

/// <summary>What a kind of question needs of a scan before it can be asked on it.</summary>
[Flags]
public enum KindNeeds
{
    /// <summary>Only the scan.</summary>
    Scan = 0,
    /// <summary>A side the source states or an anatomist confirmed, on a paired bone.</summary>
    ReliableSide = 1,
    /// <summary>Marks on the bone with names, marked for study.</summary>
    NamedMarks = 2,
    /// <summary>The scan's views set up (its anatomical position known).</summary>
    SetUpViews = 4,
    /// <summary>A named feature marked with a line.</summary>
    LineMarks = 8,
    /// <summary>A named feature marked as an area or with the brush.</summary>
    AreaMarks = 16,
    /// <summary>Two named features or more on one scan.</summary>
    SeveralMarks = 32,
    /// <summary>Facts of the kind asked, from the collection's or the person's own as chosen (Stage 10).</summary>
    Facts = 64,
    /// <summary>A juvenile scan, its centres of ossification known.</summary>
    JuvenileScan = 128,
    /// <summary>A scan with its condition recorded.</summary>
    RecordedCondition = 256,
}

/// <summary>One kind of question, as the planner shows it: what it asks, what it needs, and the ways it can be answered.</summary>
public sealed class StudyKind
{
    /// <summary>Its id in saved sessions ("bone", "side", "feature", "find", "part", "section", "piece", "orient", "trace", "paint", "label", "mystery"; beyond names: "attaches", "whose", "passes", "meets", "breaks", "kind_of_bone", "centre", "shows").</summary>
    public string Id { get; init; } = "";
    public QuestionKind Kind { get; init; }
    /// <summary>The question as the planner names it.</summary>
    public string Title { get; init; } = "";
    /// <summary>One line on what it is.</summary>
    public string About { get; init; } = "";
    /// <summary>The skill its results are kept under (<see cref="StudyKeys"/>).</summary>
    public string Skill { get; init; } = "";
    public KindNeeds Needs { get; init; }
    /// <summary>What it needs, in words, said when there is nothing to ask.</summary>
    public string NeedsText { get; init; } = "";
    /// <summary>The ways it can be answered; the first is how it starts.</summary>
    public IReadOnlyList<AnswerMode> Modes { get; init; } = Array.Empty<AnswerMode>();
    /// <summary>Whether a new session asks it.</summary>
    public bool OnAtFirst { get; init; } = true;
    /// <summary>The kind whose answer settings it follows (how a bone is answered), or empty for its own.</summary>
    public string AnswersLike { get; init; } = "";
    /// <summary>Roughly how many seconds an answer takes, for the planner's estimate.</summary>
    public int Seconds { get; init; } = 15;
    /// <summary>Its place on one bone: lower is asked first, so that no question gives a later one away.</summary>
    public int Rank { get; init; }
    /// <summary>Answered on the bone itself (S3): listed under the planner's heading "On the bone", and never on Climb.</summary>
    public bool OnTheBone { get; init; }
    /// <summary>Asked from the facts (S7-plan's Beyond names, after Names and On the bone): its questions may have several right answers, all to be named.</summary>
    public bool BeyondNames { get; init; }
    /// <summary>Not asked yet whatever is chosen: the collection has nothing to ask it from (greyed in the planner, saying why).</summary>
    public bool NotYet { get; init; }
    /// <summary>
    /// The page its line in the planner waits on (hard rule 12), or empty:
    /// until that page is approved the planner shows no card for it and a
    /// session started from the window never asks it, though the core
    /// builds and counts its questions when it is turned on (a test does).
    /// </summary>
    public string WaitsOnPage { get; init; } = "";
    /// <summary>Whether it can be answered on Climb (it is answered by a name, in its own ways).</summary>
    public bool CanClimb => Modes.Contains(AnswerMode.Climb);
}

/// <summary>
/// Every kind of question, in the planner's order (D-213, 1d): an open list.
/// The planner, the live count, saved sessions and the session itself read
/// it, so a later kind joins by being added here and in
/// <see cref="StudyBuilder"/>. S3's five kinds answered on the bone (D-249,
/// D-250) follow S1's six.
/// </summary>
public static class StudyKinds
{
    public const string Bone = "bone", Side = "side", Feature = "feature", Find = "find", Part = "part", Section = "section", Piece = "piece";
    public const string Orient = "orient", Trace = "trace", Paint = "paint", Label = "label", Mystery = "mystery";
    public const string Attaches = "attaches", Whose = "whose", Passes = "passes", Meets = "meets", Breaks = "breaks", KindOfBone = "kind_of_bone";
    public const string Centre = "centre", Shows = "shows";

    /// <summary>Said where a choice leaves nothing to be asked about: a real scan and a generic model count alike (D-315).</summary>
    public const string NothingChosen = "No scan or model in what is chosen.";

    public static readonly IReadOnlyList<StudyKind> All = new[]
    {
        new StudyKind
        {
            Id = Bone, Kind = QuestionKind.NameBone, Title = "Which bone is this?", Skill = StudyKeys.SkillName,
            About = "Every bone: type to filter, or browse a tree collapsed to the skeleton's outline.",
            NeedsText = NothingChosen, Seconds = 20, Rank = 10,
            Modes = new[] { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Side, Kind = QuestionKind.SideOfBone, Title = "Which side is it from?", Skill = "side",
            About = "Left or right, on a paired bone.", Needs = KindNeeds.ReliableSide,
            NeedsText = "Only scans whose side the source states or an anatomist confirmed: none yet.", Seconds = 8, Rank = 20,
            Modes = new[] { AnswerMode.Choices },
        },
        new StudyKind
        {
            Id = Feature, Kind = QuestionKind.NameFeature, Title = "What is the marked feature?", Skill = StudyKeys.SkillName,
            About = "One feature is marked on the bone.", Needs = KindNeeds.NamedMarks,
            NeedsText = "No named features marked for study in what is chosen.", Seconds = 15, Rank = 30,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Find, Kind = QuestionKind.FindFeature, Title = "Find a feature on the bone", Skill = StudyKeys.SkillFind,
            About = "A feature's name is given; click on it.", Needs = KindNeeds.NamedMarks,
            NeedsText = "No named features marked for study in what is chosen.", Seconds = 25, Rank = 30,
            Modes = new[] { AnswerMode.OnBone },
        },
        new StudyKind
        {
            Id = Part, Kind = QuestionKind.PartOfBone, Title = "Which bone is this part of?", Skill = "part",
            About = "A close view of one part of a scan.", OnAtFirst = false, AnswersLike = Bone,
            NeedsText = NothingChosen, Seconds = 25, Rank = 0,
            Modes = new[] { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed },
        },
        new StudyKind
        {
            Id = Section, Kind = QuestionKind.SectionOfBone, Title = "Which bone is this slice from?", Skill = "section",
            About = "The scan cut through, seen face on.", OnAtFirst = false, AnswersLike = Bone,
            NeedsText = NothingChosen, Seconds = 25, Rank = 0,
            Modes = new[] { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed },
        },
        new StudyKind
        {
            // Pieces and Refit, PC-3 (docs/PIECES-AND-SLICE-PLAN.md 3.5): answered as "which bone" is; its planner line is page N1's to draw.
            Id = Piece, Kind = QuestionKind.PieceOfBone, Title = "Which bone is this piece from?", Skill = "piece",
            About = "One piece of a scan cut for practice, at its real size, turned any way.", OnAtFirst = false, AnswersLike = Bone,
            NeedsText = NothingChosen, Seconds = 25, Rank = 0, WaitsOnPage = "N1",
            Modes = new[] { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed },
        },

        // ---- Answered on the bone (S3; D-249, D-250). Off in a new session.
        new StudyKind
        {
            Id = Orient, Kind = QuestionKind.OrientBone, Title = "Put it in position", Skill = "orient", OnTheBone = true,
            About = "Turn the scan the way it sits in the body.", Needs = KindNeeds.SetUpViews, OnAtFirst = false,
            NeedsText = "Only scans whose views are set up: none yet.", Seconds = 30, Rank = 15,
            Modes = new[] { AnswerMode.OnBone },
        },
        new StudyKind
        {
            Id = Trace, Kind = QuestionKind.TraceFeature, Title = "Trace it on the bone", Skill = StudyKeys.SkillTrace, OnTheBone = true,
            About = "Crests, borders, grooves: draw a line along it.", Needs = KindNeeds.LineMarks, OnAtFirst = false,
            NeedsText = "No named landmarks marked with a line in what is chosen.", Seconds = 40, Rank = 30,
            Modes = new[] { AnswerMode.OnBone },
        },
        new StudyKind
        {
            Id = Paint, Kind = QuestionKind.PaintFeature, Title = "Paint it on the bone", Skill = StudyKeys.SkillPaint, OnTheBone = true,
            About = "Fossae, tubercles, surfaces: paint over it with the brush.", Needs = KindNeeds.AreaMarks, OnAtFirst = false,
            NeedsText = "No named landmarks marked as an area or with the brush in what is chosen.", Seconds = 45, Rank = 30,
            Modes = new[] { AnswerMode.OnBone },
        },
        new StudyKind
        {
            Id = Label, Kind = QuestionKind.LabelBone, Title = "Label the bone", Skill = StudyKeys.SkillLabel, OnTheBone = true,
            About = "Several landmarks of one scan in one question.", Needs = KindNeeds.SeveralMarks, OnAtFirst = false,
            NeedsText = "No scan with two named landmarks or more in what is chosen.", Seconds = 60, Rank = 25,
            Modes = new[] { AnswerMode.Bank, AnswerMode.Typed, AnswerMode.Place },
        },
        new StudyKind
        {
            Id = Mystery, Kind = QuestionKind.MysteryBone, Title = "Mystery bone", Skill = "mystery", OnTheBone = true,
            About = "A part very close, then less close, look by look: the sooner you name the bone, the better.", OnAtFirst = false, AnswersLike = Bone,
            NeedsText = NothingChosen, Seconds = 30, Rank = 0,
            Modes = new[] { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed },
        },

        // ---- Beyond names (Stage 10; S7, D-275): asked from the facts, off in a new session. A question may have several right answers, all to be named.
        new StudyKind
        {
            Id = Attaches, Kind = QuestionKind.AttachesHere, Title = "What attaches here?", Skill = "attaches", BeyondNames = true,
            About = "A landmark lit: name every muscle attaching to it.", Needs = KindNeeds.Facts | KindNeeds.NamedMarks, OnAtFirst = false,
            NeedsText = "No landmark with facts of what attaches to it is marked on a scan in what is chosen.", Seconds = 30, Rank = 40,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Whose, Kind = QuestionKind.WhoseAttachment, Title = "Whose attachment is this?", Skill = "whose", BeyondNames = true,
            About = "One attachment's area: name the muscle, its origin or its insertion.", Needs = KindNeeds.Facts | KindNeeds.NamedMarks, OnAtFirst = false,
            NeedsText = "No attachment with an area of its own (painted, or its landmark's alone) on a scan in what is chosen.", Seconds = 20, Rank = 40,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Passes, Kind = QuestionKind.PassesHere, Title = "What passes here?", Skill = "passes", BeyondNames = true,
            About = "A foramen, canal, notch or groove lit: name what passes.", Needs = KindNeeds.Facts | KindNeeds.NamedMarks, OnAtFirst = false,
            NeedsText = "No landmark with facts of what passes is marked on a scan in what is chosen.", Seconds = 25, Rank = 40,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Meets, Kind = QuestionKind.MeetsSurface, Title = "What meets this surface?", Skill = "meets", BeyondNames = true,
            About = "A joint's surface lit: name the bone it meets.", Needs = KindNeeds.Facts | KindNeeds.NamedMarks, OnAtFirst = false,
            NeedsText = "No landmark with facts of the bones it meets is marked on a scan in what is chosen.", Seconds = 20, Rank = 40,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Breaks, Kind = QuestionKind.AtRiskIfBreaks, Title = "What is at risk if this breaks?", Skill = "breaks", BeyondNames = true,
            About = "A part of the bone lit: name the nerve or vessel at risk.", Needs = KindNeeds.Facts | KindNeeds.NamedMarks, OnAtFirst = false,
            NeedsText = "No landmark with facts of what is at risk if it breaks is marked on a scan in what is chosen.", Seconds = 25, Rank = 40,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = KindOfBone, Kind = QuestionKind.KindOfBone, Title = "What kind of bone is it?", Skill = "kind_of_bone", BeyondNames = true,
            About = "Long, short, flat, irregular or sesamoid. Needs no scan.", Needs = KindNeeds.Facts, OnAtFirst = false,
            NeedsText = "No bone in what is chosen has a fact of what kind of bone it is.", Seconds = 10, Rank = 5,
            Modes = new[] { AnswerMode.Choices, AnswerMode.EveryName, AnswerMode.Typed, AnswerMode.Climb },
        },
        new StudyKind
        {
            Id = Centre, Kind = QuestionKind.WhichCentre, Title = "Which centre is this?", Skill = "centre", BeyondNames = true, NotYet = true,
            About = "A juvenile scan: which centre of ossification is this?", Needs = KindNeeds.JuvenileScan, OnAtFirst = false,
            NeedsText = "A juvenile scan: none in the collection yet.", Seconds = 20, Rank = 40,
            Modes = new[] { AnswerMode.Choices },
        },
        new StudyKind
        {
            Id = Shows, Kind = QuestionKind.ScanShows, Title = "What does this scan show?", Skill = "shows", BeyondNames = true, NotYet = true,
            About = "A scan's recorded condition: name it.", Needs = KindNeeds.RecordedCondition, OnAtFirst = false,
            NeedsText = "A recorded condition: none recorded yet.", Seconds = 20, Rank = 40,
            Modes = new[] { AnswerMode.Choices },
        },
    };

    public static StudyKind? ById(string id) => All.FirstOrDefault(k => k.Id == id);

    public static StudyKind Of(QuestionKind kind) => All.First(k => k.Kind == kind);

    /// <summary>The id of a question kind.</summary>
    public static string IdOf(QuestionKind kind) => Of(kind).Id;
}
