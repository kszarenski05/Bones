// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Stage 8's core (S5, approved with the answers, D-259): exam papers
/// (L-13) with their stations drawn, turned into questions, sat and marked on
/// an answer sheet; papers kept with the saved sessions and in the pack; and
/// files of sessions and papers to give to others (L-62).
/// </summary>
public static class StudyPaperTests
{
    public static void Run(ContentPack pack)
    {
        Basics();
        Drawing(pack);
        Making(pack);
        Stations(pack);
        Sitting(pack);
        Files(pack);
        Kept(pack);
        InThePack(pack);
    }

    private static StudyScan Scan(ContentPack pack, string bone, string id, string basis = "", params Annotation[] features) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        SideBasis = basis,
        Features = features,
    };

    private static Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point) => new()
    {
        Id = id, Name = name, Kind = kind, Study = true,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
        Painted = kind == AnnotationKind.Brush ? new List<int> { 0, 4 } : new List<int>(), PaintedOf = kind == AnnotationKind.Brush ? 100 : 0,
    };

    /// <summary>Three scans: two humeri sharing a mark's name, and a hip bone whose side is sure.</summary>
    private static List<StudyScan> Scans(ContentPack pack) => new()
    {
        Scan(pack, "humerus_l", "hum_a", "", Mark("a1", "Greater tubercle", AnnotationKind.Area), Mark("a2", "Lesser tubercle"), Mark("a3", "Coronoid fossa", AnnotationKind.Area)),
        Scan(pack, "humerus_l", "hum_b", "", Mark("b1", "Greater tubercle", AnnotationKind.Area), Mark("b2", "Deltoid tuberosity", AnnotationKind.Brush)),
        Scan(pack, "hip_bone_r", "hip_a", Bones.Core.SideBasis.Confirmed, Mark("c1", "Acetabulum", AnnotationKind.Area), Mark("c2", "Iliac crest", AnnotationKind.Line), Mark("c3", "Point 3")),
    };

    private static StudyPaper Fixed() => new()
    {
        Id = "week_6",
        Name = "Week 6 practical",
        Note = "Name each pinned structure.",
        Draw = StationDraw.Fixed,
        Spelling = Spelling.Exact,
        Stations = new List<PaperStation>
        {
            new() { Scan = "hum_a", Mark = "Lesser tubercle" },
            new() { Scan = "gone", Mark = "Head of humerus" },
            new() { Scan = "hum_a", Mark = "Coronoid fossa", Asks = StationAsks.TwoParts, Pin = PinLook.Thread, MayTurn = false,
                    Second = new SecondPart { Question = "Which part of which bone fits into it when the elbow is bent?", Answers = new List<string> { "Coronoid process of ulna", "coronoid process" } } },
            new() { Scan = "hip_a", Mark = "Not on it" },
            new() { Scan = "hip_a", Asks = StationAsks.NameTheBone, Mark = "ignored" },
            new() { Scan = "hip_a", Mark = "Iliac crest" },
        },
    };

    // ---- A paper's own choices, put right and described.
    private static void Basics()
    {
        StudyPaper paper = new() { Name = "  ", Count = -3, Seconds = 2, TwoPartSeconds = 5, Stations = new List<PaperStation> { new() { Scan = " " }, new() { Scan = "hum_a", Asks = StationAsks.NameTheBone, Mark = "x", Second = new SecondPart { Question = "q", Answers = new List<string> { "a" } } } } };
        paper.Tidy();
        Check("paper: a paper with no name is called \"Exam paper\"; a count below one means every station there is; a station's time at least 10 s and a two-part station's no shorter",
            paper.Name == "Exam paper" && paper.Count == 0 && paper.Seconds == StudyPaper.LeastSeconds && paper.TwoPartSeconds == StudyPaper.LeastSeconds);
        Check("paper: a station with no scan is dropped; \"name the bone\" names no mark and has no second part",
            paper.Stations.Count == 1 && paper.Stations[0].Mark == "" && paper.Stations[0].Second == null);

        StudyPaper fixedPaper = Fixed();
        fixedPaper.Tidy();
        Equal("paper: its line in the Study panel", "6 stations · fixed · 60 s each", fixedPaper.Describe());
        Equal("paper: its line when some of its stations cannot be sat here", "4 of its 6 stations · fixed · 60 s each", fixedPaper.Describe(4));
        Equal("paper: drawn afresh, its line", "20 stations · drawn afresh each time · 60 s each", new StudyPaper { Draw = StationDraw.Afresh }.Describe());
        Equal("paper: about how long it takes (five stations of 60 s and one of 90 s)", 7, fixedPaper.Minutes());
        Check("paper: a two-part station takes 90 s, the others 60 s; the scan may be turned as the paper says, or as each station says",
            fixedPaper.SecondsFor(fixedPaper.Stations[2]) == 90 && fixedPaper.SecondsFor(fixedPaper.Stations[0]) == 60
            && fixedPaper.TurnsAt(fixedPaper.Stations[2])
            && !new StudyPaper { Turning = PaperTurning.No }.TurnsAt(fixedPaper.Stations[0])
            && !new StudyPaper { Turning = PaperTurning.EachItsOwn }.TurnsAt(fixedPaper.Stations[2])
            && new StudyPaper { Turning = PaperTurning.EachItsOwn }.TurnsAt(fixedPaper.Stations[0]));
        StudyPaper again = StudyPaper.FromText(fixedPaper.ToText());
        Check("paper: written and read back unchanged (as Bones starts: Exact spelling, a name asked for the sheet, counted, a pin on an area)",
            again.ToText() == fixedPaper.ToText() && again.Spelling == Spelling.Exact && again.AskName && again.Counted && again.OnAnArea == PinLook.Pin
            && again.Stations[2].Second!.Answers.Count == 2 && !again.ReadyMade);
        Check("paper: a second part's answers written in one box and read from it", SecondPart.AnswersFrom("Coronoid process of ulna; coronoid process\nulna").SequenceEqual(new[] { "Coronoid process of ulna", "coronoid process", "ulna" })
            && fixedPaper.Stations[2].Second!.AnswersInOneLine() == "Coronoid process of ulna; coronoid process");
    }

    // ---- Stations drawn afresh from what a paper draws on.
    private static void Drawing(ContentPack pack)
    {
        List<StudyScan> scans = Scans(pack);
        StudyPaper paper = new() { Id = "practice", Draw = StationDraw.Afresh, Count = 0, OnAnArea = PinLook.Thread };
        List<PaperStation> all = StudyPapers.Candidates(pack, scans, paper);
        Check("draw: every mark that can be asked about on each scan, and each scan's bone (a mark with the name the app gave it is not)",
            all.Count(s => s.Asks == StationAsks.NameTheBone) == 3 && all.Count(s => s.Asks == StationAsks.NameIt) == 7 && !all.Any(s => s.Mark == "Point 3"));
        Check("draw: an area and a painted mark take a thread when the paper says so; a point and a line a pin",
            all.First(s => s.Mark == "Greater tubercle").Pin == PinLook.Thread && all.First(s => s.Mark == "Deltoid tuberosity").Pin == PinLook.Thread
            && all.First(s => s.Mark == "Lesser tubercle").Pin == PinLook.Pin && all.First(s => s.Mark == "Iliac crest").Pin == PinLook.Pin);
        List<PaperStation> drawn = StudyPapers.Draw(pack, scans, paper, new Random(4));
        Check("draw: one station for each thing known: the greater tubercle on two humeri once, the humerus's name once",
            drawn.Count == 8 && drawn.Count(s => s.Mark == "Greater tubercle") == 1 && drawn.Count(s => s.Asks == StationAsks.NameTheBone) == 2
            && drawn.Select(s => StudyPapers.KeyOf(pack, scans, s)).Distinct().Count() == 8);
        bool boneFirst = true;
        foreach (PaperStation bone in drawn.Where(s => s.Asks == StationAsks.NameTheBone))
        {
            string of = scans.First(s => s.Specimen.Id == bone.Scan).Bone.Id;
            int at = drawn.IndexOf(bone);
            if (drawn.Take(at).Any(s => scans.First(x => x.Specimen.Id == s.Scan).Bone.Id == of)) boneFirst = false;
        }
        Check("draw: a bone's name is asked before the marks on it", boneFirst);
        Equal("draw: as many as the paper asks", 3, StudyPapers.Draw(pack, scans, new StudyPaper { Draw = StationDraw.Afresh, Count = 3 }, new Random(1)).Count);
        Check("draw: a paper asking no bones and no marks draws nothing",
            StudyPapers.Draw(pack, scans, new StudyPaper { Draw = StationDraw.Afresh, NameBones = false, NameMarks = false }, new Random(1)).Count == 0);
        StudyPaper upper = new() { Draw = StationDraw.Afresh, Count = 0 };
        upper.From.Regions.Add("upper_limb");
        Check("draw: only from what the paper draws on (the upper limb: the humeri)",
            StudyPapers.Draw(pack, scans, upper, new Random(2)).All(s => s.Scan.StartsWith("hum", StringComparison.Ordinal)));
    }

    // ---- Making a paper (S5-make): what it could draw, another station drawn, a mark added, the paper as it stands.
    private static void Making(ContentPack pack)
    {
        List<StudyScan> scans = Scans(pack);
        StudyPaper paper = new() { Draw = StationDraw.Fixed, Count = 0 };
        StudyPapers.PaperReach reach = StudyPapers.Reach(pack, scans, paper);
        Check("make: what a paper could draw: each thing known once, marks and bones counted apart", reach.All == 8 && reach.Marks == 6 && reach.Bones == 2);
        string before = StudyPapers.DrawnWith(paper);
        paper.OnAnArea = PinLook.Thread;
        string after = StudyPapers.DrawnWith(paper);
        paper.Seconds = 90;
        Check("make: the choices stations are drawn with change with how an area is pinned, not with the time", before != after && after == StudyPapers.DrawnWith(paper));

        StudyPaper made = new() { Draw = StationDraw.Fixed, Count = 0 };
        made.Stations = StudyPapers.Draw(pack, scans, made, new Random(5));
        int mark = made.Stations.FindIndex(s => s.Asks == StationAsks.NameIt), bone = made.Stations.FindIndex(s => s.Asks == StationAsks.NameTheBone);
        Check("make: a paper that asks everything it could has nothing left to draw", StudyPapers.DrawAnother(pack, scans, made, mark, new Random(1)) == null);
        made.Stations.RemoveAt(made.Stations.FindLastIndex(s => s.Asks == StationAsks.NameIt));
        made.Stations.RemoveAt(made.Stations.FindLastIndex(s => s.Asks == StationAsks.NameTheBone));
        mark = made.Stations.FindIndex(s => s.Asks == StationAsks.NameIt);
        bone = made.Stations.FindIndex(s => s.Asks == StationAsks.NameTheBone);
        PaperStation? another = StudyPapers.DrawAnother(pack, scans, made, mark, new Random(2));
        HashSet<string> asked = made.Stations.Select(s => StudyPapers.KeyOf(pack, scans, s)).ToHashSet();
        Check("make: Draw another gives a mark for a mark, one the paper does not ask yet", another is { Asks: StationAsks.NameIt } && !asked.Contains(StudyPapers.KeyOf(pack, scans, another)));
        PaperStation? anotherBone = StudyPapers.DrawAnother(pack, scans, made, bone, new Random(2));
        Check("make: and a bone for a bone", anotherBone is { Asks: StationAsks.NameTheBone } && !asked.Contains(StudyPapers.KeyOf(pack, scans, anotherBone)));

        StudyPaper mine = new() { Draw = StationDraw.Fixed, OnAnArea = PinLook.Thread, Stations = new List<PaperStation> { new() { Scan = "hum_a", Mark = "Lesser tubercle" } } };
        (int number, bool already) = StudyPapers.AddMark(mine, "hum_b", scans[1].Features[0]);
        (int again, bool there) = StudyPapers.AddMark(mine, "hum_a", Mark("x", " lesser tubercle "));
        Check("make: a mark added to a paper is its next station, an area pinned as the paper says; one it asks already is not added twice",
            number == 2 && !already && mine.Stations[1] is { Scan: "hum_b", Mark: "Greater tubercle", Pin: PinLook.Thread, Asks: StationAsks.NameIt } && again == 1 && there && mine.Stations.Count == 2);

        StudyPaper standing = Fixed();
        standing.Stations[2].Asks = StationAsks.NameIt;
        StudyPaper kept = standing.CopyAsItStands();
        Check("make: a paper as it stands keeps a second part written for a station that asks one part for now (put right only when it is saved)",
            kept.Stations[2].Second?.IsWritten == true && kept.Snapshot() == standing.Snapshot() && standing.Copy().Stations.Count(s => s.Second != null) == 0);
    }

    // ---- A paper's stations as questions.
    private static void Stations(ContentPack pack)
    {
        List<StudyScan> scans = Scans(pack);
        StudyPaper paper = Fixed();
        paper.BoneSide = SideAsked.WhenSure;
        paper.Turning = PaperTurning.EachItsOwn;
        List<Question> questions = StudyPapers.Questions(pack, scans, paper, new Random(3), out List<PaperStation> leftOut);
        Check("stations: a station whose scan is not here, or whose mark is not on it, is left out; the rest are numbered on",
            leftOut.Count == 2 && leftOut[0].Scan == "gone" && leftOut[1].Mark == "Not on it"
            && questions.Select(q => q.Station).Distinct().SequenceEqual(new[] { 1, 2, 3, 4 }));
        Question first = questions[0];
        Check("stations: a pinned structure: typed, \"Name the structure at pin 1.\", its key the landmark's name on the bone, its pin, 60 s",
            first.Kind == QuestionKind.NameFeature && first.Mode == AnswerMode.Typed && first.Prompt == "Name the structure at pin 1." && first.Answer == "Lesser tubercle"
            && first.Key == StudyBuilder.FeatureKey(pack, scans[0].Bone, "Lesser tubercle", StudyKeys.SkillName) && first.Pin == PinLook.Pin && first.Seconds == 60
            && first.FeatureIds.SequenceEqual(new[] { "a2" }) && first.Paper == "week_6" && first.StationPart == 0);
        Question two = questions[1], secondPart = questions[2];
        Check("stations: a two-part station gives two questions: the structure, then the paper's own question following it on the same scan",
            two.Station == 2 && secondPart.Station == 2 && secondPart.StationPart == 2 && secondPart.Follows == two.Key && secondPart.SpecimenId == two.SpecimenId
            && secondPart.Prompt == "Which part of which bone fits into it when the elbow is bent?" && secondPart.Answer == "Coronoid process of ulna"
            && secondPart.Accepted.Count == 2 && secondPart.RightId == StudyPapers.SecondPartPrefix + "2" && secondPart.Key == "paper:week_6:2");
        Check("stations: a two-part station's time is 90 s for both parts; its thread; its scan as the station says (not turned)",
            two.Seconds == 90 && secondPart.Seconds == 90 && two.Pin == PinLook.Thread && !two.MayTurn && !secondPart.MayTurn && first.MayTurn);
        Question bone = questions[3];
        Check("stations: \"name the bone\", with its side where the paper asks it and the side is sure",
            bone.Kind == QuestionKind.NameBone && bone.Prompt == "Name the bone, and its side." && bone.SideAsked && bone.SideWanted == Side.Right
            && bone.Key == StudyKeys.BoneKey(scans[2].Bone) && bone.Station == 3 && bone.Mode == AnswerMode.Typed);
        paper.SecondParts = false;
        Check("stations: a paper set not to ask second parts asks only the structure", StudyPapers.Questions(pack, scans, paper, new Random(3), out _).All(q => q.StationPart == 0));
        StudyPaper afresh = new() { Id = "practice", Draw = StationDraw.Afresh, Count = 4 };
        List<Question> drawn = StudyPapers.Questions(pack, scans, afresh, new Random(5), out List<PaperStation> none);
        Check("stations: a paper drawn afresh draws its stations as it is sat; none left out", drawn.Count == 4 && none.Count == 0 && drawn.Select(q => q.Station).SequenceEqual(new[] { 1, 2, 3, 4 }));
        StudyOptions options = StudyPapers.SessionOptions(paper, Spelling.Close);
        Check("stations: a paper is sat with answers at the end, the spelling chosen, the bell by the station's time, nothing asked again, no hints; counted",
            options.AnswersAtEnd && options.Spelling == Spelling.Close && !options.AskMissedAgain && options.Hints == HintKind.Off && options.SecondsPerQuestion == 60 && options.CountResults
            && !StudyPapers.SessionOptions(new StudyPaper { Counted = false }, Spelling.Exact).CountResults);
        Equal("stations: the study log keeps a second part's answer under the paper, the station and its part", "Week 6 practical · station 2, part 2", StudyPapers.LogName(paper, secondPart));
    }

    // ---- Sitting a paper, and its answer sheet.
    private static void Sitting(ContentPack pack)
    {
        List<StudyScan> scans = Scans(pack);
        StudyPaper paper = Fixed();
        List<Question> questions = StudyPapers.Questions(pack, scans, paper, new Random(3), out _);
        StudyProgress progress = new();
        StudySession session = new(questions, progress, "2026-12-07", null, StudyPapers.SessionOptions(paper, Spelling.Exact));
        List<NameEntry> humerus = StudyNames.FeaturesOf(pack, scans[0].Bone, scans);
        Check("sitting: nothing is marked until the end", !session.MarksAsItGoes);
        session.AnswerTyped("lesser tubercle", humerus, 12);
        session.Next();
        session.AnswerTyped("coronoid fossa", humerus, 20);
        session.Next();
        AnswerResult slip = session.AnswerTyped("coronoid proces of the ulna", StudyPapers.SecondPartNames(session.Current!), 30);
        Check("sitting: a second part is judged against its maker's answers with the paper's spelling: a slip under Exact is pointed out and not counted",
            slip.Verdict == AnswerVerdict.SpeltWrong && !session.LastRight && session.LastAnswer!.Mark == AnswerMark.Close);
        session.Next();
        session.TimeRanOut();
        session.Next();
        Check("sitting: the station not reached before the end is not answered", session.Current?.Station == 4);
        session.EndNow();
        PaperSheet sheet = PaperSheet.From(paper, questions, session, Spelling.Exact, "  Jo Smith ", new DateTimeOffset(2026, 12, 7, 10, 42, 0, TimeSpan.FromHours(-5)), new DateTimeOffset(2026, 12, 7, 11, 3, 0, TimeSpan.FromHours(-5)));
        Check("sheet: a line for each station's part, the stations never reached among them; two marks for a two-part station",
            sheet.Lines.Count == 5 && sheet.OutOf == 5 && sheet.Stations == 4 && sheet.TwoPartStations == 1 && sheet.Lines[1].HasTwoParts && sheet.Lines[2].HasTwoParts && sheet.Lines[2].Part == 2);
        Check("sheet: the marks: two right; the second part close (a slip refused under Exact); the bell's and the unreached stations no answer",
            sheet.Marks == 2 && sheet.RightCount == 2 && sheet.CloseCount == 1 && sheet.WrongCount == 2
            && sheet.Lines[3].Note == "no answer: the bell" && sheet.Lines[4].Note == "no answer" && sheet.Lines[4].Given == "");
        Check("sheet: each station headed by how it asks", sheet.Lines[0].How == "pin" && sheet.Lines[1].How == "two parts" && sheet.Lines[3].How == "the bone");
        Check("sheet: the name given, trimmed; the spelling used, said as the paper's own", sheet.Name == "Jo Smith" && sheet.SpellingWords == "Exact, the paper’s own");
        PaperSheet changed = PaperSheet.From(paper, questions, session, Spelling.Close, "", DateTimeOffset.Now, DateTimeOffset.Now);
        Equal("sheet: a spelling changed before starting is said with the paper's", "Close (the paper’s: Exact)", changed.SpellingWords);
        string csv = sheet.ToCsv();
        string[] rows = csv.TrimEnd('\n').Split('\n');
        Check("sheet: as a CSV: its heading, a line for each station's part, and the total",
            rows.Length == 7 && rows[0] == string.Join(",", PaperSheet.CsvColumns) && rows[2].Contains(",2,a,") && rows[3].Contains(",2,b,") && rows[6].Contains("2 of 5"));
        Check("sheet: a cell holding a comma is quoted", rows[3].Contains("\"coronoid proces of the ulna\"") || rows[3].Contains(",coronoid proces of the ulna,"));
        Equal("sheet: its file's name", "Week 6 practical - Jo Smith - 2026-12-07", sheet.FileStem());
        Check("sheet: a second part's answer is not kept in results; the stations' are",
            !progress.Items.ContainsKey("paper:week_6:2") && progress.Items.ContainsKey(questions[0].Key) && progress.Items.ContainsKey(questions[1].Key));

        // The record of a paper sat (D-261): kept as a paper; given its sheet's marks, the Study panel's Last paper says them.
        SessionRecord record = session.Finish("Week 6 practical", "11:03", 21);
        record.Right = sheet.Marks;
        record.Asked = sheet.OutOf;
        progress.EndSession(new SessionRecord { Day = "2026-12-07", At = "11:10", Name = "Quick 10", Asked = 4, Right = 3 });
        Check("results: a paper sat is kept as a paper; an ordinary session after it is not, and Last paper still says the paper, with its sheet's marks",
            record.Paper && !progress.Sessions[^1].Paper && progress.Sessions.Contains(record));
        Equal("results: Last paper", "2 of 5 · Week 6 practical", StudyResults.LastPaper(progress));
        Equal("results: no paper sat yet: no Last paper", "", StudyResults.LastPaper(new StudyProgress()));
        StudySettings settings = new() { SheetName = "   Jo Smith " + new string('x', 120) };
        settings.Tidy();
        Check("settings: the name for an answer sheet is trimmed and kept to 80 letters, and stays on this computer with the settings",
            settings.SheetName.StartsWith("Jo Smith x") && settings.SheetName.Length == StudySettings.LongestSheetName);
    }

    // ---- Files of sessions and papers, to give to others.
    private static void Files(ContentPack pack)
    {
        StudyPaper paper = Fixed();
        paper.From.BookmarkFolders.Add("my folder");
        paper.From.Codes.Add("red");
        SavedSession session = new() { Name = "Upper limb exam", Options = new StudyOptions { Length = 20 } };
        session.Options.Codes.Add("blue");
        string text = StudyFile.Write(new[] { session }, new[] { paper });
        Check("file: it says what it is, and holds no answers, results or settings", text.Contains("\"of\": \"bones-study\"") && !text.Contains("\"settings\"") && !text.Contains("\"items\""));
        StudyFile read = StudyFile.Read(text, out string problem);
        Check("file: read back: its session and its paper, without the person's own bookmark folders and colour codes",
            problem == "" && read.Sessions.Count == 1 && read.Papers.Count == 1 && read.Papers[0].Stations.Count == 6 && read.Papers[0].From.BookmarkFolders.Count == 0
            && read.Papers[0].From.Codes.Count == 0 && read.Sessions[0].Options.Codes.Count == 0 && read.Sessions[0].Options.Length == 20 && paper.From.Codes.Count == 1);
        StudyFile.Read("{\"bookmarks\": []}", out string notOurs);
        StudyFile.Read("not json", out string broken);
        StudyFile.Read("{\"of\": \"bones-study\", \"sessions\": []}", out string empty);
        Check("file: a file of bookmarks, a damaged file and an empty one are each said", notOurs.Contains("not a file") && broken.Contains("could not be read") && empty.Contains("no study session"));
        StudySessionsFile own = new();
        own.Add("Quick 10", new StudyOptions());
        own.AddPaper(paper);
        StudyFile kept = StudyFile.Read(own.ToText(), out string keptProblem);
        Check("file: Bones's own file of saved sessions can be read as one: its sessions and papers, never its settings", keptProblem == "" && kept.Sessions.Count == 1 && kept.Papers.Count == 1);
        Equal("file: its name from the paper's", "Week 6 practical.json", StudyFile.FileName("Week 6 practical"));
        Equal("file: a name with characters a file name cannot hold", "Spotter the hip.json", StudyFile.FileName("Spotter: the hip?"));
        List<PaperStation> missing = StudyFile.Missing(paper, Scans(pack));
        Check("file: the stations this computer cannot show are found before the paper is added or sat", missing.Count == 2 && StudyFile.Missing(new StudyPaper { Draw = StationDraw.Afresh }, Scans(pack)).Count == 0);
    }

    // ---- Papers kept with the saved sessions.
    private static void Kept(ContentPack pack)
    {
        StudySessionsFile file = new();
        StudyPaper first = file.AddPaper(Fixed());
        StudyPaper second = file.AddPaper(Fixed());
        Check("kept: a paper added is a copy under a name not yet used, with an id of its own",
            first.Name == "Week 6 practical" && second.Name == "Week 6 practical (2)" && first.Id != second.Id && first.Id.StartsWith("paper_", StringComparison.Ordinal));
        List<StudyPaper> readyMade = new() { new StudyPaper { Name = "Bones of the arm", ReadyMade = true } };
        StudyPaper copy = file.DuplicatePaper(readyMade[0], readyMade);
        Check("kept: a copy of a ready-made paper among one's own, under a name of its own", copy.Name == "Bones of the arm (2)" && !copy.ReadyMade && file.Papers.Count == 3);
        StudyPaper changed = first.Copy();
        changed.Count = 10;
        file.ReplacePaper(first.Id, changed);
        Check("kept: Change it… keeps the paper's id, place and name", file.Papers[0].Id == first.Id && file.Papers[0].Count == 10 && file.Papers[0].Name == "Week 6 practical");
        StudyPaper clash = first.Copy();
        clash.Name = "Week 6 practical (2)";
        file.ReplacePaper(first.Id, clash);
        Check("kept: Change it… with another paper's name makes it unique", file.Papers[0].Name == "Week 6 practical (2) (2)");
        clash.Name = "Week 6 practical";
        file.ReplacePaper(first.Id, clash);
        file.RenamePaper(second.Id, "Spotter");
        file.MovePaper(second.Id, -1);
        Check("kept: renamed and moved up", file.Papers[0].Name == "Spotter" && file.Papers[0].Id == second.Id);
        file.RemovePaper(copy.Id);
        string path = Path.Combine(Path.GetTempPath(), "bones-papers-" + Guid.NewGuid().ToString("N"), StudySessionsFile.FileName);
        file.Save(path);
        StudySessionsFile back = StudySessionsFile.Load(path, out string problem);
        Check("kept: saved and read back with the saved sessions", problem == "" && back.Papers.Count == 2 && back.Papers[0].Name == "Spotter" && back.Papers[1].Stations.Count == 6);
        StudySessionsFile older = StudySessionsFile.FromText("{\"schema\": 1, \"sessions\": []}");
        Check("kept: a file from before papers has none", older.Papers.Count == 0);
        (int sessions, int papers) = back.AddFrom(StudyFile.Read(StudyFile.Write(new[] { new SavedSession { Name = "Quick 10" } }, new[] { Fixed() }), out _));
        Check("kept: a file's sessions and papers added, each under a name not yet used", sessions == 1 && papers == 1 && back.Papers.Count == 3 && back.Papers[2].Name == "Week 6 practical (2)");
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    // ---- Ready-made papers in a pack, and the pack's checks on them.
    private static void InThePack(ContentPack pack)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-pack-papers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string specimen = pack.Specimens.FirstOrDefault()?.Id ?? "none";
        File.WriteAllText(Path.Combine(folder, StudySessionsFile.PackFileName),
            "{\"sessions\": [], \"papers\": [" +
            $"{{\"id\": \"arm\", \"name\": \"Bones of the arm\", \"stations\": [{{\"scan\": \"{specimen}\", \"mark\": \"Greater tubercle\"}}, {{\"scan\": \"nowhere\", \"mark\": \"x\"}}, {{\"scan\": \"{specimen}\", \"mark\": \"y\", \"asks\": \"twoParts\"}}]}}," +
            "{\"id\": \"arm\", \"name\": \"bones of the arm\", \"draw\": \"afresh\"}" +
            "]}");
        List<StudyPaper> papers = StudySessionsFile.ReadyMadePapersIn(folder, out string problem);
        Check("pack: ready-made papers are read from the pack's study-sessions.json and marked ready-made", problem == "" && papers.Count == 2 && papers.All(p => p.ReadyMade));
        ContentPack copy = new(folder, pack.Info, pack.Bones, pack.Groups, pack.Specimens, pack.Landmarks, pack.Joints, pack.Strings, pack.LandmarkSets);
        List<PackIssue> issues = StudySessionsFile.Check(copy);
        Check("pack: the checks: two papers sharing an id or a name are errors; a station on a scan not in the pack and an unwritten second part are warnings",
            issues.Any(i => i.Severity == IssueSeverity.Error && i.Message.Contains("share this id")) && issues.Any(i => i.Severity == IssueSeverity.Error && i.Message.Contains("share this name"))
            && issues.Any(i => i.Severity == IssueSeverity.Warning && i.Message.Contains("No scan \"nowhere\"")) && issues.Any(i => i.Severity == IssueSeverity.Warning && i.Message.Contains("second part")));
        Check("pack: the collection's own study-sessions.json brings no paper yet, and draws no warning", StudySessionsFile.ReadyMadePapersIn(pack.Directory, out string none).Count == 0 && none == ""
            && !StudySessionsFile.Check(pack).Any(i => i.Message.Contains("paper")));
        Directory.Delete(folder, true);
    }
}
