// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Stage 10's second piece, its second part (10b-2; D-274 g, page S7 as
/// answered, D-275): an exam paper's second part drawn from the collection's
/// facts about the structure pinned, engine-free. Kept with a station (a
/// fixed paper's, or one drawn afresh when the paper takes them), drawn as
/// the paper is sat from the facts as they are; its right answers all to be
/// named in the one box a paper has; marked on the sheet and kept by
/// landmark and kind. The collection has no facts: every fact here is
/// written into a copy of the pack in memory, never into the pack.
/// </summary>
public static class StudyPaperFactsTests
{
    private static Fact Fact(string landmark, string kind, string what, string role = "") => new()
    {
        Id = $"{landmark}.{kind}.{StudyKeys.Word(what)}", Bone = "humerus", Landmark = landmark, Kind = kind, What = kind == FactKinds.Meets ? "" : what,
        Meets = kind == FactKinds.Meets ? what : "", Role = role, Source = "Test source", Drawn = landmark.Length > 0 ? FactDrawing.OnLandmark : FactDrawing.None,
    };

    private static StudyScan Scan(ContentPack pack, string bone, string id, params Annotation[] features) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        Features = features,
    };

    private static Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point) => new()
    {
        Id = id, Name = name, Kind = kind, Study = true,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
        Painted = kind == AnnotationKind.Brush ? new List<int> { 0, 4 } : new List<int>(), PaintedOf = kind == AnnotationKind.Brush ? 100 : 0,
    };

    private static SecondPart Tidied(SecondPart part)
    {
        part.Tidy();
        return part;
    }

    private static PaperStation FromFacts(string scan, string mark, string? kind = null, PinLook pin = PinLook.Pin) =>
        new() { Scan = scan, Mark = mark, Asks = StationAsks.TwoParts, Pin = pin, Second = new SecondPart { FromFacts = true, Kind = kind } };

    public static void Run(ContentPack shipped)
    {
        // ---- A copy of the pack with facts, in memory.
        ContentPack pack = shipped.WithOwnScans(shipped.Directory, Array.Empty<Specimen>());
        pack.Facts = new List<Fact>
        {
            Fact("humerus.greater_tubercle", FactKinds.Attaches, "Supraspinatus", FactRoles.Insertion),
            Fact("humerus.greater_tubercle", FactKinds.Attaches, "Infraspinatus", FactRoles.Insertion),
            Fact("humerus.greater_tubercle", FactKinds.Attaches, "Teres minor", FactRoles.Insertion),
            new Fact { Id = "humerus.greater_tubercle.felt.1", Bone = "humerus", Landmark = "humerus.greater_tubercle", Kind = FactKinds.Felt, Text = "Felt below the acromion.", Source = "Test source" },
            Fact("humerus.radial_groove", FactKinds.Passes, "Radial nerve"),
            Fact("humerus.radial_groove", FactKinds.Passes, "Profunda brachii artery"),
            Fact("humerus.surgical_neck", FactKinds.Breaks, "Axillary nerve"),
            Fact("humerus.head", FactKinds.Meets, "scapula"),
            Fact("humerus.deltoid_tuberosity", FactKinds.Attaches, "Deltoid", FactRoles.Insertion),
            Fact("", FactKinds.KindOfBone, "Long bone"),
            new Fact
            {
                Id = "humerus.attaches.brachialis", Bone = "humerus", Kind = FactKinds.Attaches, What = "Brachialis", Role = FactRoles.Origin, Source = "Test source",
                Drawn = FactDrawing.Painted, Scan = "hum_a", Feature = "p1",
            },
        };
        StudyScan humA = Scan(pack, "humerus_l", "hum_a",
            Mark("a1", "Greater tubercle", AnnotationKind.Area), Mark("a2", "Radial groove", AnnotationKind.Line), Mark("a3", "Lesser tubercle"),
            Mark("a4", "Coronoid fossa", AnnotationKind.Area), Mark("a5", "Head", AnnotationKind.Area), Mark("p1", "Rough patch", AnnotationKind.Brush));
        StudyScan humB = Scan(pack, "humerus_r", "hum_b", Mark("b1", "greater tubercle", AnnotationKind.Area), Mark("b2", "Surgical neck"));
        StudyScan hip = Scan(pack, "hip_bone_r", "hip_a", Mark("c1", "Acetabulum", AnnotationKind.Area));
        List<StudyScan> scans = new() { humA, humB, hip };

        Record();
        Finding(pack, humA, humB, hip);
        List<Question> questions = Fixed(pack, scans, out StudyPaper paper);
        Sitting(pack, scans, paper, questions);
        Names(questions);
        Drawing(pack, scans, humA);
        Maker(pack, scans, paper);
        Files(paper);
    }

    // ---- What Make a paper shows of them (10f): a station's part missing its facts, the kinds at a station, how many could take one.
    private static void Maker(ContentPack pack, List<StudyScan> scans, StudyPaper paper)
    {
        bool[] missing = paper.Stations.Select(s => StudyPapers.FactPartMissing(pack, scans, s)).ToArray();
        Check($"paper facts: one station at a time, a part from the facts missing its kind is known as the whole list knows it ({string.Join(" ", missing)})",
            missing.SequenceEqual(new[] { false, false, true, false, false })
            && paper.Stations.Where((s, i) => missing[i]).SequenceEqual(StudyPapers.FactPartsMissing(pack, scans, paper)));
        PaperStation bone = new() { Scan = "hum_a", Asks = StationAsks.NameTheBone };
        PaperStation lost = FromFacts("hum_a", "No such mark");
        PaperStation away = FromFacts("not_here", "Greater tubercle");
        Check("paper facts: the kinds at a station's structure (attaches at the greater tubercle, breaks at the surgical neck, none at the lesser tubercle); none for the bone, a mark or a scan not found, and none of these is missing",
            StudyPapers.FactKindsAt(pack, scans, paper.Stations[0])!.SequenceEqual(new[] { "attaches" }) && StudyPapers.FactKindsAt(pack, scans, paper.Stations[2])!.SequenceEqual(new[] { "breaks" })
            && StudyPapers.FactKindsAt(pack, scans, paper.Stations[4])!.Count == 0 && StudyPapers.FactKindsAt(pack, scans, bone) == null && StudyPapers.FactKindsAt(pack, scans, lost) == null
            && StudyPapers.FactKindsAt(pack, scans, away) == null && !StudyPapers.FactPartMissing(pack, scans, lost) && !StudyPapers.FactPartMissing(pack, scans, away));
        PaperStation passesAsked = FromFacts("hum_a", "Greater tubercle", "passes");
        PaperStation anyAsked = FromFacts("hum_a", "Lesser tubercle");
        PaperStation written = new() { Scan = "hum_a", Mark = "Lesser tubercle", Asks = StationAsks.TwoParts, Second = new SecondPart { Question = "Q?", Answers = new List<string> { "A" } } };
        Check("paper facts: a part asking a kind the facts there do not hold is missing, as is one asking the first kind where they hold none; a written part never is",
            StudyPapers.FactPartMissing(pack, scans, passesAsked) && StudyPapers.FactPartMissing(pack, scans, anyAsked) && !StudyPapers.FactPartMissing(pack, scans, written));
        StudyPaper all = new() { Id = "all", Draw = StationDraw.Afresh, Count = 0 };
        StudyPapers.PaperReach reach = StudyPapers.Reach(pack, scans, all);
        List<PaperStation> drawn = StudyPapers.Draw(pack, scans, all, new Random(5));
        int expected = drawn.Count(s => StudyPapers.FactKindsAt(pack, scans, s) is { Count: > 0 });
        ContentPack none = pack.WithOwnScans(pack.Directory, Array.Empty<Specimen>());
        none.Facts = Array.Empty<Fact>();
        Check($"paper facts: what a paper could draw counts the structures a second part could be asked about from the facts ({reach.WithFacts} of {reach.Marks} marks); none with the collection's facts empty",
            reach.All == drawn.Count && reach.WithFacts == expected && reach.WithFacts > 0 && reach.WithFacts < reach.Marks && StudyPapers.Reach(none, scans, all).WithFacts == 0);
    }

    // ---- The second part's record: from the facts, with its kind or none; written only when so.
    private static void Record()
    {
        SecondPart part = Tidied(new SecondPart { FromFacts = true, Kind = " Attaches " });
        Check("paper facts: a second part from the collection's facts keeps its kind (attaches, passes, meets, breaks); an unknown kind, or one on a written part, is none",
            part.KindId == "attaches" && part.IsSet && !part.IsWritten && StudyFacts.PaperKindIds.SequenceEqual(new[] { "attaches", "passes", "meets", "breaks" })
            && Tidied(new SecondPart { FromFacts = true, Kind = "kind_of_bone" }).Kind == null && Tidied(new SecondPart { Kind = "passes", Question = "q", Answers = new List<string> { "a" } }).Kind == null
            && Tidied(new SecondPart { FromFacts = true }).KindId == "");
        PaperStation station = FromFacts("hum_a", "Greater tubercle");
        PaperStation copied = station.Copy();
        PaperStation one = new() { Scan = "hum_a", Mark = "Greater tubercle", Asks = StationAsks.NameIt, Second = new SecondPart { FromFacts = true } };
        one.Tidy();
        Check("paper facts: a station whose second part is from the facts asks two parts; a copy keeps it; a station asking one part drops it",
            station.HasTwoParts && station.PartFromFacts && copied.PartFromFacts && copied.Second != station.Second && one.Second == null && !one.PartFromFacts);
        StudyPaper written = new() { Id = "old", Stations = new List<PaperStation> { new() { Scan = "hum_a", Mark = "Coronoid fossa", Asks = StationAsks.TwoParts, Second = new SecondPart { Question = "Q?", Answers = new List<string> { "A" } } } } };
        string oldText = written.ToText();
        Check("paper facts: a paper with no part from the facts is written as before (nothing new in its file)",
            !oldText.Contains("fromFacts") && !oldText.Contains("factParts") && !oldText.Contains("\"kind\"") && !written.Stations[0].PartFromFacts && written.Stations[0].HasTwoParts);
    }

    // ---- The collection's facts at a mark, and the kinds a second part could ask there.
    private static void Finding(ContentPack pack, StudyScan humA, StudyScan humB, StudyScan hip)
    {
        Annotation On(StudyScan scan, string id) => scan.Features.First(f => f.Id == id);
        Check("paper facts: the facts at a mark are its landmark's (either side, any spelling of its name), the felt fact among them",
            StudyFacts.FactsAt(pack, humA, On(humA, "a1")).Count == 4 && StudyFacts.FactsAt(pack, humB, On(humB, "b1")).Select(f => f.Id).SequenceEqual(StudyFacts.FactsAt(pack, humA, On(humA, "a1")).Select(f => f.Id)));
        Check("paper facts: the kinds a second part could ask at each mark, from the facts there (greater tubercle: attaches; radial groove: passes; head: meets; surgical neck: breaks)",
            StudyFacts.PaperKindsAt(pack, humA, On(humA, "a1")).SequenceEqual(new[] { "attaches" }) && StudyFacts.PaperKindsAt(pack, humA, On(humA, "a2")).SequenceEqual(new[] { "passes" })
            && StudyFacts.PaperKindsAt(pack, humA, On(humA, "a5")).SequenceEqual(new[] { "meets" }) && StudyFacts.PaperKindsAt(pack, humB, On(humB, "b2")).SequenceEqual(new[] { "breaks" }));
        Check("paper facts: a fact about the whole bone drawn on a painted area is at that area, on its scan only",
            StudyFacts.PaperKindsAt(pack, humA, On(humA, "p1")).SequenceEqual(new[] { "attaches" }) && StudyFacts.FactsAt(pack, humA, On(humA, "p1")).Single().Id == "humerus.attaches.brachialis");
        Check("paper facts: a mark with no facts of the collection's offers none (the lesser tubercle, the coronoid fossa, the acetabulum), whatever kind of bone the humerus is",
            StudyFacts.PaperKindsAt(pack, humA, On(humA, "a3")).Count == 0 && StudyFacts.PaperKindsAt(pack, humA, On(humA, "a4")).Count == 0 && StudyFacts.PaperKindsAt(pack, hip, On(hip, "c1")).Count == 0);
        ContentPack none = pack.WithOwnScans(pack.Directory, Array.Empty<Specimen>());
        none.Facts = Array.Empty<Fact>();
        Check("paper facts: with the collection's facts empty, as it ships, no mark offers a second part from them",
            StudyFacts.PaperKindsAt(none, humA, On(humA, "a1")).Count == 0 && StudyFacts.PaperPart(none, humA, On(humA, "a1"), "", null, new Random(1)) == null);
    }

    // ---- A fixed paper's stations with parts from the facts, made into questions.
    private static List<Question> Fixed(ContentPack pack, List<StudyScan> scans, out StudyPaper paper)
    {
        paper = new StudyPaper
        {
            Id = "beyond", Name = "Upper limb, beyond names", Draw = StationDraw.Fixed, Spelling = Spelling.Exact, Seconds = 60, TwoPartSeconds = 120,
            Stations = new List<PaperStation>
            {
                FromFacts("hum_a", "Greater tubercle", "attaches", PinLook.Thread),
                FromFacts("hum_a", "Radial groove"),
                FromFacts("hum_b", "Surgical neck", "attaches"),
                new() { Scan = "hum_a", Mark = "Coronoid fossa", Asks = StationAsks.TwoParts, Second = new SecondPart { Question = "Which part of which bone fits into it when the elbow is bent?", Answers = new List<string> { "Coronoid process of ulna", "coronoid process" } } },
                new() { Scan = "hum_a", Mark = "Lesser tubercle", Asks = StationAsks.NameIt },
            },
        };
        paper.Tidy();
        List<Question> questions = StudyPapers.Questions(pack, scans, paper, new Random(3), out List<PaperStation> leftOut);
        Check($"paper facts: a fixed paper's stations: two parts where the facts hold the kind asked, one where they do not ({questions.Count} questions: {string.Join(" ", questions.Select(q => q.Station + (q.StationPart == 2 ? "b" : "")))})",
            leftOut.Count == 0 && questions.Count == 8 && questions.Select(q => q.Station).SequenceEqual(new[] { 1, 1, 2, 2, 3, 4, 4, 5 })
            && questions.Count(q => q.StationPart == 2) == 3);
        Question name = questions[0], part = questions[1];
        Check($"paper facts: the second part is the facts' question, typed, saying how many ({part.Prompt}), following the name on the same scan and pin",
            part.StationPart == 2 && part.Station == 1 && part.Follows == name.Key && part.SpecimenId == "hum_a" && part.FeatureIds.SequenceEqual(new[] { "a1" })
            && part.Prompt == "What attaches here? Name all three." && part.Mode == AnswerMode.Typed && !part.Climbs && part.FromFacts && part.Paper == "beyond"
            && part.RightNames.SequenceEqual(new[] { "Supraspinatus", "Infraspinatus", "Teres minor" }) && part.Answer == "Supraspinatus, Infraspinatus, Teres minor"
            && part.Pin == PinLook.Thread && part.Hint == "");
        Check($"paper facts: it is known by its landmark and kind, as in a session ({part.Key}; {part.Thing}); both parts share the two-part station's time",
            part.Key == "fact:humerus:humerus.greater_tubercle:attaches" && part.Thing == "Greater tubercle: what attaches" && name.Seconds == 120 && part.Seconds == 120);
        Question passes = questions[3];
        Check($"paper facts: with no kind named, the first kind the facts hold ({passes.Prompt})",
            passes.StationPart == 2 && passes.Station == 2 && passes.Prompt == "What passes here? Name both." && passes.Key == "fact:humerus:humerus.radial_groove:passes");
        List<PaperStation> missing = StudyPapers.FactPartsMissing(pack, scans, paper);
        Check("paper facts: a station whose facts hold none of the kind asked (attaches at the surgical neck) asks its name only, in a one-part station's time, and is listed",
            questions[4].Station == 3 && questions[4].StationPart == 0 && questions[4].Seconds == 60 && missing.Count == 1 && missing[0].Mark == "Surgical neck");
        Check("paper facts: a written second part is asked as before, beside parts from the facts",
            questions[6].StationPart == 2 && questions[6].Key == "paper:beyond:4" && !questions[6].FromFacts && questions[6].Accepted.Count == 2 && questions[7].Station == 5);
        Check("paper facts: the minutes count a station from the facts as two parts", paper.SecondsFor(paper.Stations[0]) == 120 && paper.SecondsFor(paper.Stations[4]) == 60);
        StudyPaper noParts = paper.Copy();
        noParts.SecondParts = false;
        Check("paper facts: a paper set to ask no second parts asks none from the facts either, each station in a one-part time",
            StudyPapers.Questions(pack, scans, noParts, new Random(3), out _) is var only && only.All(q => q.StationPart == 0) && only.Count == 5 && only.All(q => q.Seconds == 60));
        Check("paper facts: the same fixed paper sat twice asks the same second parts",
            StudyPapers.Questions(pack, scans, paper, new Random(99), out _).Where(q => q.StationPart == 2).Select(q => q.Key).SequenceEqual(questions.Where(q => q.StationPart == 2).Select(q => q.Key)));
        return questions;
    }

    // ---- Sitting it: the one box judged as a list, the sheet, and what is kept.
    private static void Sitting(ContentPack pack, List<StudyScan> scans, StudyPaper paper, List<Question> questions)
    {
        StudyProgress progress = new();
        StudySession session = new(questions, progress, "2026-12-10", null, StudyPapers.SessionOptions(paper, Spelling.Exact));
        List<NameEntry> humerus = StudyNames.FeaturesOf(pack, scans[0].Bone, scans);
        session.AnswerTyped("greater tubercle", humerus, 10);
        session.Next();
        AnswerResult all = session.AnswerTyped("supraspinatus, infraspinatus and teres minor", StudyPapers.SecondPartNames(session.Current!), 30);
        Check($"paper facts: the second part's one box names all three: right ({session.LastAnswer!.Advice})",
            all.Verdict == AnswerVerdict.Right && session.LastRight && session.LastAnswer.Named.Count == 3 && session.LastAnswer.Mark == AnswerMark.Right);
        session.Next();
        session.AnswerTyped("radial groove", humerus, 8);
        session.Next();
        session.AnswerTyped("radial nerve", StudyPapers.SecondPartNames(session.Current!), 12);
        StudyAnswer missed = session.LastAnswer!;
        Check($"paper facts: one of two named is wrong, saying what was missed ({missed.Advice})",
            !session.LastRight && missed.Mark == AnswerMark.Wrong && missed.Advice == "Not quite: 1 of 2. Missed: profunda brachii artery." && missed.MissedNames.SequenceEqual(new[] { "Profunda brachii artery" }));
        session.Next();
        session.AnswerTyped("surgical neck", humerus, 5);
        session.Next();
        session.AnswerTyped("coronoid fossa", humerus, 5);
        session.Next();
        session.AnswerTyped("coronoid process", StudyPapers.SecondPartNames(session.Current!), 5);
        session.Next();
        session.AnswerTyped("lesser tubercle", humerus, 5);
        session.Next();
        PaperSheet sheet = PaperSheet.From(paper, questions, session, Spelling.Exact, "Jo Smith", new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.FromHours(-5)), new DateTimeOffset(2026, 12, 10, 9, 20, 0, TimeSpan.FromHours(-5)));
        SheetLine right = sheet.Lines[1], wrong = sheet.Lines[3];
        Check($"paper facts: the sheet marks a part from the facts as one line: its right answers, the names given, right in full with no note; the missed one saying what ({wrong.Note})",
            sheet.Lines.Count == 8 && sheet.TwoPartStations == 3 && right.Part == 2 && right.HasTwoParts && right.Mark == AnswerMark.Right && right.Counted && right.Note == ""
            && right.Right == "Supraspinatus, Infraspinatus, Teres minor" && right.Given == "supraspinatus, infraspinatus, teres minor" && right.How == "two parts"
            && !wrong.Counted && wrong.Mark == AnswerMark.Wrong && wrong.Note == "Not quite: 1 of 2. Missed: profunda brachii artery."
            && !sheet.Lines[4].HasTwoParts && sheet.Lines[4].How == "pin" && sheet.Marks == 7 && sheet.OutOf == 8);
        string csv = sheet.ToCsv();
        Check("paper facts: in the CSV, the right answers of a part from the facts are one cell, quoted",
            csv.Contains("\"Supraspinatus, Infraspinatus, Teres minor\"") && csv.Contains(",1,b,") && csv.Contains("7 of 8"));
        Check("paper facts: a part from the facts is kept in results by its landmark and kind (a counted paper); a written part is not",
            progress.Items.TryGetValue("fact:humerus:humerus.greater_tubercle:attaches", out StudyRecord? kept) && kept.Right == 1
            && progress.Items.TryGetValue("fact:humerus:humerus.radial_groove:passes", out StudyRecord? miss) && miss.Right == 0 && miss.Asked == 1
            && !progress.Items.ContainsKey("paper:beyond:4") && progress.Items.ContainsKey(questions[0].Key));

        // A slip under the paper's spelling: Exact refuses it (close, not counted); Close takes it.
        Question part = questions[1];
        StudySession exact = new(new[] { part }, new StudyProgress(), "2026-12-10", null, StudyPapers.SessionOptions(paper, Spelling.Exact));
        AnswerResult slipExact = exact.AnswerTyped("supraspinatous; infraspinatus; teres minor", StudyPapers.SecondPartNames(part));
        StudySession close = new(new[] { part }, new StudyProgress(), "2026-12-10", null, StudyPapers.SessionOptions(paper, Spelling.Close));
        AnswerResult slipClose = close.AnswerTyped("supraspinatous; infraspinatus; teres minor", StudyPapers.SecondPartNames(part));
        Check($"paper facts: a slip in one name, judged name by name with the paper's spelling: under Exact close and not counted, under Close right ({exact.LastAnswer!.Advice})",
            slipExact.Verdict == AnswerVerdict.SpeltWrong && !exact.LastRight && exact.LastAnswer.Mark == AnswerMark.Close
            && slipClose.Verdict == AnswerVerdict.RightWithSlip && close.LastRight && close.LastAnswer!.Mark == AnswerMark.Close && exact.LastAnswer.Advice.Contains("Supraspinatus"));
        StudyProgress practice = new();
        StudySession unkept = new(new[] { part }, practice, "2026-12-10", null, StudyPapers.SessionOptions(new StudyPaper { Counted = false }, Spelling.Exact));
        unkept.AnswerTyped("supraspinatus, infraspinatus, teres minor", StudyPapers.SecondPartNames(part));
        Check("paper facts: a practice paper keeps nothing, a part from the facts included", unkept.LastRight && practice.Items.Count == 0);
        Check("paper facts: a part from the facts is judged against every name of its kind (a name that does not belong is named as such)",
            StudyPapers.SecondPartNames(part).Count >= 4 && StudyPapers.SecondPartNames(part).Any(n => n.Id == "deltoid"));
    }

    // ---- The names in one box.
    private static void Names(List<Question> questions)
    {
        Question part = questions[1];
        Check("paper facts: one box's names split at commas, semicolons, new lines, and, & and +",
            StudyFacts.NamesIn(part, "supraspinatus, infraspinatus, and teres minor").SequenceEqual(new[] { "supraspinatus", "infraspinatus", "teres minor" })
            && StudyFacts.NamesIn(part, "Supraspinatus & infraspinatus;\nteres minor").SequenceEqual(new[] { "Supraspinatus", "infraspinatus", "teres minor" })
            && StudyFacts.NamesIn(part, "supraspinatus + teres minor").SequenceEqual(new[] { "supraspinatus", "teres minor" })
            && StudyFacts.NamesIn(part, " , ;").Count == 0 && StudyFacts.NamesIn(part, "teres minor").SequenceEqual(new[] { "teres minor" }));
        Question named = new() { RightIds = new[] { "head_and_neck" }, NameList = new[] { new NameEntry("head_and_neck", "Head and neck"), new NameEntry("deltoid", "Deltoid") } };
        Check("paper facts: a name that has \"and\" in it is kept whole",
            StudyFacts.NamesIn(named, "head and neck, deltoid").SequenceEqual(new[] { "head and neck", "deltoid" }));
    }

    // ---- Stations drawn, afresh or for a fixed paper, taking parts from the facts when the paper says so.
    private static void Drawing(ContentPack pack, List<StudyScan> scans, StudyScan humA)
    {
        StudyPaper off = new() { Id = "practice", Draw = StationDraw.Afresh, Count = 0 };
        StudyPaper on = new() { Id = "practice", Draw = StationDraw.Afresh, Count = 0, FactParts = true };
        List<PaperStation> without = StudyPapers.Draw(pack, scans, off, new Random(7));
        List<PaperStation> with = StudyPapers.Draw(pack, scans, on, new Random(7));
        bool sameStations = without.Select(s => s.Scan + "/" + s.Mark).SequenceEqual(with.Select(s => s.Scan + "/" + s.Mark));
        bool partsWhereFacts = with.All(s =>
        {
            if (s.Asks == StationAsks.NameTheBone) return s.Second == null;
            StudyScan scan = scans.First(x => x.Specimen.Id == s.Scan);
            List<string> kinds = StudyFacts.PaperKindsAt(pack, scan, scan.Features.First(f => string.Equals(f.Name, s.Mark, StringComparison.OrdinalIgnoreCase)));
            return kinds.Count == 0 ? s.Asks == StationAsks.NameIt && s.Second == null : s.PartFromFacts && kinds.Contains(s.Second!.KindId);
        });
        int withParts = with.Count(s => s.PartFromFacts);
        Check($"paper facts: drawn with parts from the facts, the same stations are drawn, those on a structure with facts given a part of a kind the facts hold ({withParts} of {with.Count})",
            sameStations && partsWhereFacts && withParts >= 4 && !without.Any(s => s.Asks == StationAsks.TwoParts));
        List<Question> sat = StudyPapers.Questions(pack, scans, on, new Random(7), out _);
        Check("paper facts: a paper drawn afresh with parts from the facts asks them as it is sat; off, as papers are made, it asks none",
            sat.Count(q => q.StationPart == 2) == withParts && sat.Where(q => q.StationPart == 2).All(q => q.FromFacts)
            && !StudyPapers.Questions(pack, scans, off, new Random(7), out _).Any(q => q.StationPart == 2) && !new StudyPaper().FactParts);
        Check("paper facts: the choice is among those a fixed paper's drawn stations are drawn with", StudyPapers.DrawnWith(on) != StudyPapers.DrawnWith(off));

        StudyScan two = Scan(pack, "humerus_l", "hum_c", Mark("c1", "Lesser tubercle"), Mark("c2", "Greater tubercle", AnnotationKind.Area));
        StudyPaper fixedPaper = new() { Id = "one", Draw = StationDraw.Fixed, NameBones = false, FactParts = true, Stations = new List<PaperStation> { new() { Scan = "hum_c", Mark = "Lesser tubercle" } } };
        PaperStation? another = StudyPapers.DrawAnother(pack, new List<StudyScan> { two }, fixedPaper, 0, new Random(2));
        fixedPaper.FactParts = false;
        PaperStation? plain = StudyPapers.DrawAnother(pack, new List<StudyScan> { two }, fixedPaper, 0, new Random(2));
        Check("paper facts: Draw another on a paper taking parts from the facts gives the new station its part; on one that does not, none",
            another is { Mark: "Greater tubercle", PartFromFacts: true } && another.Second!.KindId == "attaches" && plain is { Mark: "Greater tubercle", Asks: StationAsks.NameIt, Second: null });
    }

    // ---- To a file and back.
    private static void Files(StudyPaper paper)
    {
        StudyPaper taking = paper.Copy();
        taking.FactParts = true;
        string text = StudyFile.Write(Array.Empty<SavedSession>(), new[] { taking });
        StudyFile back = StudyFile.Read(text, out string problem);
        StudyPaper read = back.Papers.Single();
        Check("paper facts: a paper's parts from the facts, their kinds and its choice to take them go to a file and come back",
            problem == "" && text.Contains("\"fromFacts\": true") && text.Contains("\"kind\": \"attaches\"") && text.Contains("\"factParts\": true")
            && read.FactParts && read.Stations[0].PartFromFacts && read.Stations[0].Second!.KindId == "attaches" && read.Stations[1].PartFromFacts && read.Stations[1].Second!.Kind == null
            && read.Stations[3].HasTwoParts && !read.Stations[3].PartFromFacts && read.Stations[3].Second!.Answers.Count == 2);
    }
}
