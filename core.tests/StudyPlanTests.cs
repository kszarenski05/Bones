// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for the study mode's Stage 1d and 1f (S1's core): every planner
/// choice, which scans a session draws on, the kinds as an open list, the
/// answer modes, a part and a section, the live count, a Review session and
/// weak spots first, saved and ready-made sessions, marks of right, close and
/// wrong; how sure, the daily goal and streak, the study log and the name to speak.
/// </summary>
public static class StudyPlanTests
{
    public static void Run(ContentPack pack)
    {
        Kinds();
        Options(pack);
        Scope(pack);
        Questions(pack);
        Views();
        Counting(pack);
        Answering(pack);
        Reviewing(pack);
        Saved(pack);
        Extras(pack);
        Results(pack);
        GenericModels(pack);
    }

    private static StudyScan Scan(ContentPack pack, string bone, string id, string basis = "", bool own = false, int rating = 0, string[]? codes = null, bool setUp = false, params Annotation[] features) => new()
    {
        Specimen = new Specimen { Id = id, Bone = bone },
        Bone = pack.BoneById(bone)!,
        SideBasis = basis,
        Features = features,
        Own = own,
        Rating = rating,
        Codes = codes ?? Array.Empty<string>(),
        SetUp = setUp,
    };

    private static Annotation Feature(string id, string name, AnnotationKind kind = AnnotationKind.Point, string note = "") => new()
    {
        Id = id, Name = name, Kind = kind, Study = true, Note = note,
        Start = new double[] { 0, 0, 0 }, Stop = kind is AnnotationKind.Line or AnnotationKind.Area ? new double[] { 1, 0, 0 } : Array.Empty<double>(),
    };

    private static StudyOptions Only(string kind, int length = 0)
    {
        StudyOptions options = new() { Length = length };
        foreach (StudyKind k in StudyKinds.All) options.Choice(k.Id).On = k.Id == kind;
        return options;
    }

    // ---- The kinds as an open list.
    private static void Kinds()
    {
        Check("plan kinds: S1's six kinds first, in the planner's order (S3's five follow), ids unique, each with its question kind",
            StudyKinds.All.Take(6).Select(k => k.Id).SequenceEqual(new[] { "bone", "side", "feature", "find", "part", "section" })
            && StudyKinds.All.Select(k => k.Kind).Distinct().Count() == StudyKinds.All.Count && StudyKinds.All.Select(k => k.Id).Distinct().Count() == StudyKinds.All.Count
            && Enum.GetValues<QuestionKind>().All(q => StudyKinds.Of(q).Kind == q));
        Check("plan kinds: a part of a bone and a section start off (as S1 drew them), the four others on; a piece (PC-3, after them) starts off too",
            StudyKinds.All.Where(k => !k.OnAtFirst && !k.OnTheBone && !k.BeyondNames).Select(k => k.Id).SequenceEqual(new[] { "part", "section", "piece" }));
        Check("plan kinds: each says what it needs; a side needs a sure side, a feature named marks",
            StudyKinds.ById("side")!.Needs == KindNeeds.ReliableSide && StudyKinds.ById("feature")!.Needs == KindNeeds.NamedMarks
            && StudyKinds.ById("find")!.Needs == KindNeeds.NamedMarks && StudyKinds.ById("bone")!.Needs == KindNeeds.Scan
            && StudyKinds.All.All(k => k.NeedsText.Length > 0 && k.Title.EndsWith("?") || k.Id == "find" || k.OnTheBone));
        Check("plan kinds: which bone is answered from every bone, 4 choices or typed, every bone first (D-205); a feature 4 choices first (S1-feature)",
            StudyKinds.ById("bone")!.Modes.Take(3).SequenceEqual(new[] { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed })
            && StudyKinds.ById("feature")!.Modes[0] == AnswerMode.Choices && StudyKinds.ById("find")!.Modes.Single() == AnswerMode.OnBone);
        Check("plan kinds: a part or a section is answered as which bone is",
            StudyKinds.ById("part")!.AnswersLike == "bone" && StudyKinds.ById("section")!.AnswersLike == "bone");
        Check("plan kinds: on one bone a part or a section is asked first, then the bone, its side, its features",
            StudyKinds.Of(QuestionKind.PartOfBone).Rank < StudyKinds.Of(QuestionKind.NameBone).Rank
            && StudyKinds.Of(QuestionKind.NameBone).Rank < StudyKinds.Of(QuestionKind.SideOfBone).Rank
            && StudyKinds.Of(QuestionKind.SideOfBone).Rank < StudyKinds.Of(QuestionKind.NameFeature).Rank);
    }

    // ---- Every planner choice, kept and read.
    private static void Options(ContentPack pack)
    {
        StudyOptions fresh = new();
        Check("plan options: a new session asks the four first kinds, ten questions, mixed, answers after each, results counted, spelling close",
            fresh.NameBones && fresh.Sides && fresh.NameFeatures && fresh.FindFeatures && !fresh.PartsOfBones && !fresh.Sections
            && fresh.Length == 10 && fresh.Order == SessionOrder.Mixed && !fresh.AnswersAtEnd && fresh.CountResults && fresh.AskMissedAgain && fresh.AllowSkip
            && fresh.ShowNotes && fresh.Spelling == Spelling.Close && !fresh.AskSure && fresh.Source == ScanSource.Both && fresh.UnconfirmedSides && !fresh.Review);

        StudyOptions every = new()
        {
            Source = ScanSource.Own, Regions = { "upper_limb" }, LeftOut = { "hand" }, Sets = { "molars" }, BookmarkFolders = { "f1" }, LeastRating = 3, Codes = { "c1" },
            LeaveOutAlwaysRight = true, UnconfirmedSides = false, Spelling = Spelling.Exact, AskSure = true, Start = StartView.AnyAngle, Turning = Turning.Fixed,
            Surface = SurfaceLook.Plain, Hints = HintKind.FirstLetter, Order = SessionOrder.ByRegion, Length = 0, Minutes = 10, SecondsPerQuestion = 30,
            AnswersAtEnd = true, AskMissedAgain = false, AllowSkip = false, ShowNotes = false, CountResults = false, Review = true,
        };
        every.Choice("bone").Answer = AnswerMode.Typed;
        every.Choice("bone").Names = NameForms.Latin;
        every.Choice("bone").Side = SideAsked.WhenSure;
        every.Choice("find").Near = Nearness.Loose;
        every.Choice("part").On = true;
        every.Choice("part").Shown = PartCloseness.VeryClose;
        every.Choice("section").Cut = CutWay.Lengthwise;
        string text = every.ToText();
        StudyOptions back = StudyOptions.FromText(text);
        Check("plan options: every choice is kept in a file and read back the same", back.ToText() == text);
        Check("plan options: the file names its choices in words (camelCase), not numbers",
            text.Contains("\"source\": \"own\"") && text.Contains("\"order\": \"byRegion\"") && text.Contains("\"answer\": \"typed\"") && text.Contains("\"names\": \"latin\"")
            && text.Contains("\"cut\": \"lengthwise\"") && text.Contains("\"spelling\": \"exact\"") && !text.Contains("nameBones") && !text.Contains("groupId"));
        StudyOptions odd = StudyOptions.FromText("""{ "length": -3, "leastRating": 9, "minutes": 99999, "regions": ["", " skull ", "skull"], "kinds": { "orient": { "on": true }, "find": { "on": true, "answer": "typed" } } }""");
        Check("plan options: a file's odd values are put right; a kind this version does not know is kept as it is",
            odd.Length == 0 && odd.LeastRating == 5 && odd.Minutes == 24 * 60 && odd.Regions.SequenceEqual(new[] { "skull" })
            && odd.Kinds.ContainsKey("orient") && odd.Choice("find").Answer == AnswerMode.OnBone && StudyKinds.All.All(k => odd.Kinds.ContainsKey(k.Id)));
        StudyOptions copy = every.Copy();
        copy.Choice("bone").Answer = AnswerMode.Choices;
        copy.Regions.Add("skull");
        Check("plan options: a copy shares nothing", every.Choice("bone").Answer == AnswerMode.Typed && !every.Regions.Contains("skull"));
        Check("plan options: a part answers as which bone is, with its own closeness",
            every.AnswerChoice("part").Answer == AnswerMode.Typed && every.AnswerChoice("part").Names == NameForms.Latin && every.AnswerChoice("part").Shown == PartCloseness.VeryClose
            && every.Choice("part").Answer == AnswerMode.EveryName);
        StudyOptions one = new() { GroupId = "skull" };
        Check("plan options: one region is a shorthand for the outline ticked there", one.Regions.SequenceEqual(new[] { "skull" }) && one.GroupId == "skull" && new StudyOptions().GroupId == "");

        StudySettings settings = new() { Retention = 1.5, NewPerDay = -2, ExamDate = "2027-5-1", DailyGoal = 20 };
        settings.Tidy();
        StudySettings good = new() { ExamDate = " 2027-05-01 " };
        good.Tidy();
        Check("plan settings: how much to remember is kept between 70 % and 99 %, new per day not below none, an exam date only when it is a day",
            settings.Retention == 0.99 && settings.NewPerDay == 0 && settings.ExamDate == "" && good.ExamDate == "2027-05-01" && good.Retention == 0.9 && good.NewPerDay == 20
            && !good.StudyLog && good.Scheduler().DesiredRetention == 0.9);

        const string today = "2026-12-04";
        Check("plan settings: an exam date is read as people write it, with or without the day of the week",
            StudySettings.ReadDate("14 Dec 2026", today) == "2026-12-14" && StudySettings.ReadDate("Mon 14 Dec 2026", today) == "2026-12-14"
            && StudySettings.ReadDate("  monday,  14 december 2026 ", today) == "2026-12-14" && StudySettings.ReadDate("December 14, 2026", today) == "2026-12-14"
            && StudySettings.ReadDate("Dec 14 2026", today) == "2026-12-14" && StudySettings.ReadDate("2026-12-14", today) == "2026-12-14" && StudySettings.ReadDate("2027-5-1", today) == "2027-05-01");
        Check("plan settings: with no year, an exam date is the next such day from today on",
            StudySettings.ReadDate("14 Dec", today) == "2026-12-14" && StudySettings.ReadDate("4 Dec", today) == "2026-12-04" && StudySettings.ReadDate("3 Dec", today) == "2027-12-03"
            && StudySettings.ReadDate("May 1", today) == "2027-05-01" && StudySettings.ReadDate("29 Feb", today) == "" && StudySettings.ReadDate("14 Dec", "") == "");
        Check("plan settings: what is not a date is not read, nor a date in figures alone",
            StudySettings.ReadDate("", today) == "" && StudySettings.ReadDate(null, today) == "" && StudySettings.ReadDate("soon", today) == "" && StudySettings.ReadDate("14/12/2026", today) == ""
            && StudySettings.ReadDate("31 Feb 2027", today) == "" && StudySettings.ReadDate("Mon", today) == "");
        Check("plan settings: an exam date is shown with its day of the week, and what it does is said under it",
            StudySettings.ShowDate("2026-12-14") == "Mon 14 Dec 2026" && StudySettings.ShowDate("") == "" && StudySettings.ShowDate("soon") == ""
            && StudySettings.ExamWords("2026-12-14", today) == "Reviews are brought forward so that everything is met again by Sun 13 Dec. Leave it empty if there is none."
            && StudySettings.ExamWords("", today).StartsWith("With a date, reviews are brought forward") && StudySettings.ExamWords("2026-12-04", today).StartsWith("That is today")
            && StudySettings.ExamWords("2026-11-30", today).StartsWith("That day has passed"));
    }

    // ---- Which scans a session draws on.
    private static void Scope(ContentPack pack)
    {
        StudyScan humerus = Scan(pack, "humerus_l", "h1", SideBasis.StatedBySource, rating: 4, codes: new[] { "c1" });
        StudyScan scaphoid = Scan(pack, "scaphoid_r", "s1", SideBasis.ReadFromScan, own: true, rating: 2);
        StudyScan metacarpal = Scan(pack, "metacarpal_2_l", "m1", SideBasis.Confirmed);
        StudyScan zygomatic = Scan(pack, "zygomatic_l", "z1", "", own: true, codes: new[] { "c2" });
        StudyScan molar = Scan(pack, "tooth_16", "t1", SideBasis.StatedBySource);
        StudyScan sternum = Scan(pack, "sternum", "st1", SideBasis.NotApplicable);
        StudyScan[] all = { humerus, scaphoid, metacarpal, zygomatic, molar, sternum };
        List<string> Ids(StudyOptions options, IReadOnlySet<string>? bookmarks = null) => StudyPlanner.ScansFor(pack, all, options, bookmarks).Select(s => s.Specimen.Id).ToList();

        Check("plan scope: with nothing ticked, the whole skeleton and the teeth", Ids(new StudyOptions()).Count == 6);
        Check("plan scope: the collection's scans, or my own, or both",
            Ids(new StudyOptions { Source = ScanSource.Collection }).SequenceEqual(new[] { "h1", "m1", "t1", "st1" })
            && Ids(new StudyOptions { Source = ScanSource.Own }).SequenceEqual(new[] { "s1", "z1" }));
        Check("plan scope: the outline ticked at every level, the nearest tick deciding (upper limb in, the hand out, the carpals back in)",
            Ids(new StudyOptions { Regions = { "upper_limb", "carpals" }, LeftOut = { "hand" } }).SequenceEqual(new[] { "h1", "s1" }));
        Check("plan scope: a single bone ticked, by its id or by both sides at once",
            Ids(new StudyOptions { Regions = { "humerus_l" } }).SequenceEqual(new[] { "h1" }) && Ids(new StudyOptions { Regions = { "zygomatic" } }).SequenceEqual(new[] { "z1" }));
        Check("plan scope: the outline unticked at its top, a study set ticked: the set's bones only",
            Ids(new StudyOptions { LeftOut = { "skeleton", "dentition" }, Sets = { "molars" } }).SequenceEqual(new[] { "t1" }));
        BookmarkList bookmarks = new()
        {
            Folders = { new BookmarkFolder { Id = "f1", Name = "Exam" }, new BookmarkFolder { Id = "f2", Name = "Other" } },
            Bookmarks = { new Bookmark { Id = "b1", Scan = "z1", Folder = "f1" }, new Bookmark { Id = "b2", Scan = "m1", Folder = "f2" }, new Bookmark { Id = "b3", Scan = "z1", Folder = "f1" } },
        };
        HashSet<string> inFolders = StudyPlanner.ScansInFolders(bookmarks, new[] { "f1" });
        Check("plan scope: a bookmark folder ticked adds its scans",
            inFolders.SetEquals(new[] { "z1" }) && Ids(new StudyOptions { LeftOut = { "skeleton", "dentition" }, BookmarkFolders = { "f1" } }, inFolders).SequenceEqual(new[] { "z1" })
            && StudyPlanner.ScansInFolders(null, new[] { "f1" }).Count == 0);
        Check("plan scope: only scans rated at least so many stars; only scans with a colour code asked for",
            Ids(new StudyOptions { LeastRating = 3 }).SequenceEqual(new[] { "h1" }) && Ids(new StudyOptions { Codes = { "c2", "c9" } }).SequenceEqual(new[] { "z1" }));
        Check("plan scope: scans whose side is unconfirmed left out when asked (a midline bone has none to confirm)",
            Ids(new StudyOptions { UnconfirmedSides = false }).SequenceEqual(new[] { "h1", "m1", "t1", "st1" }));

        Check("plan regions: the region a bone is in, for hints and the order region by region",
            StudyPlanner.RegionOf(pack, pack.BoneById("hip_bone_r")!) == "lower_limb" && StudyPlanner.RegionOf(pack, pack.BoneById("zygomatic_l")!) == "skull"
            && StudyPlanner.RegionOf(pack, pack.BoneById("humerus_l")!) == "upper_limb" && StudyPlanner.RegionOf(pack, pack.BoneById("rib_2_l")!) == "thorax"
            && StudyPlanner.RegionOf(pack, pack.BoneById("tooth_16")!) == "upper_teeth");
        Check("plan regions: a region of one bone gives way to the one above, so a hint never names the answer (the hyoid)",
            StudyPlanner.RegionOf(pack, pack.BoneById("hyoid")!) == "axial");
    }

    // ---- The questions: answer modes, names, the side, hints, a part and a section.
    private static void Questions(ContentPack pack)
    {
        StudyScan hip = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource, setUp: true);
        StudyScan humerus = Scan(pack, "humerus_l", "h1", SideBasis.ReadFromScan);
        Random random = new(11);

        Question bone = StudyBuilder.Available(pack, new[] { hip }, Only("bone"), random).Single();
        Check("plan questions: which bone, as a new session asks it: from every bone, its entry the bone without its side, four choices kept as well",
            bone.Mode == AnswerMode.EveryName && bone.RightId == "hip_bone" && bone.Choices.Count == 4 && bone.Choices[bone.Correct] == "Hip bone"
            && !bone.SideAsked && bone.SideWanted == null && bone.Region == "lower_limb" && bone.Hint == "");
        string[] everyName = pack.Bones.Select(b => pack.BoneName(b)).Distinct().ToArray();
        Check($"names: inside a sentence a bone's name is lower-cased, but for one that begins with its number (T3 vertebra); with its article, but for one that ends in its number (rib 2); every one of the pack's {everyName.Length}",
            StudyNames.InSentence("Hip bone") == "hip bone" && StudyNames.InSentence("Atlas (C1)") == "atlas (C1)" && StudyNames.InSentence("T3 vertebra") == "T3 vertebra" && StudyNames.InSentence("Rib 2") == "rib 2"
            && StudyNames.WithThe("Hip bone") == "the hip bone" && StudyNames.WithThe("Atlas (C1)") == "the atlas (C1)" && StudyNames.WithThe("T3 vertebra") == "the T3 vertebra" && StudyNames.WithThe("Rib 2") == "rib 2" && StudyNames.WithThe("") == ""
            && everyName.All(n => char.IsLower(StudyNames.InSentence(n)[0]) != char.IsDigit(n[1]) && StudyNames.InSentence(n)[1..] == n[1..])
            && everyName.Count(n => !StudyNames.WithThe(n).StartsWith("the ")) == 12);
        Check("plan questions: the bone's entry is among every bone's names", StudyNames.Bones(pack, NameForms.English).Any(e => e.Id == bone.RightId && e.Shown == "Hip bone"));

        StudyOptions latin = Only("bone");
        latin.Choice("bone").Names = NameForms.Latin;
        latin.Choice("bone").Answer = AnswerMode.Choices;
        Question inLatin = StudyBuilder.Available(pack, new[] { hip }, latin, random).Single();
        Check("plan questions: Latin names chosen: the answer and the choices in Latin",
            inLatin.Answer == "Os coxae" && inLatin.Choices[inLatin.Correct] == "Os coxae" && inLatin.Mode == AnswerMode.Choices
            && inLatin.Choices.All(c => pack.Bones.Any(b => b.Latin == c)));
        Check("plan names: Latin forms only (the Latin name first, then its Latin synonyms), English forms only, or either",
            StudyNames.Bones(pack, NameForms.Latin).First(e => e.Id == "hip_bone").Forms.SequenceEqual(new[] { "Os coxae", "Os pelvicum" })
            && StudyNames.Bones(pack, NameForms.English).First(e => e.Id == "hip_bone").Forms[0] == "Hip bone"
            && StudyNames.Bones(pack, NameForms.English).First(e => e.Id == "hip_bone").Forms.Contains("innominate bone")
            && StudyNames.Bones(pack, NameForms.Either).First(e => e.Id == "hip_bone").Forms.Take(2).SequenceEqual(new[] { "Hip bone", "Os coxae" }));

        StudyOptions withSide = Only("bone");
        withSide.Choice("bone").Side = SideAsked.WhenSure;
        Question sure = StudyBuilder.Available(pack, new[] { hip }, withSide, random).Single();
        Question unsure = StudyBuilder.Available(pack, new[] { humerus }, withSide, random).Single();
        Check("plan questions: the side as part of the answer only on a scan whose side is sure",
            sure.SideAsked && sure.SideWanted == Side.Right && sure.Prompt.Contains("which side") && !unsure.SideAsked && unsure.SideWanted == null && unsure.Prompt == "Which bone is this?");
        Question tooth = StudyBuilder.Available(pack, new[] { Scan(pack, "tooth_16", "t1") }, Only("bone"), random).Single();
        Check("plan questions: a tooth's side is part of its name: wanted when typed, never asked apart",
            tooth.RightId == "tooth_16" && tooth.SideWanted == Side.Right && !tooth.SideAsked);

        StudyOptions hints = Only("bone");
        hints.Hints = HintKind.Region;
        StudyOptions letters = Only("bone");
        letters.Hints = HintKind.FirstLetter;
        Check("plan hints: the region, or the first letter",
            StudyBuilder.Available(pack, new[] { hip }, hints, random).Single().Hint == "In the region: Lower limb"
            && StudyBuilder.Available(pack, new[] { hip }, letters, random).Single().Hint == "It starts with “H”.");

        StudyOptions start = Only("bone");
        start.Start = StartView.NamedView;
        Question named = StudyBuilder.Available(pack, new[] { hip }, start, random).Single();
        Question notSetUp = StudyBuilder.Available(pack, new[] { humerus }, start, random).Single();
        start.Start = StartView.AnyAngle;
        Question any = StudyBuilder.Available(pack, new[] { humerus }, start, random).Single();
        Check("plan questions: each scan from a named view (set up) or as it opens (not set up), or from any angle",
            named.Start.Way == StartView.NamedView && named.Start.Named != null && notSetUp.Start.Way == StartView.Start
            && any.Start.Way == StartView.AnyAngle && Math.Abs(Length(any.Start.Direction) - 1) < 1e-9 && any.Start.Roll is >= 0 and < 360);

        StudyOptions near = Only("find");
        near.Choice("find").Near = Nearness.Close;
        StudyScan marked = Scan(pack, "zygomatic_l", "z1", "", features: new[] { Feature("a1", "Frontal process"), Feature("a2", "Temporal process") });
        Check("plan questions: how near a click must be, as chosen", StudyBuilder.Available(pack, new[] { marked }, near, random).All(q => q.Tolerance == 0.05 && q.Mode == AnswerMode.OnBone)
            && StudyViews.ToleranceOf(Nearness.Normal) == StudyHit.ToleranceShare && StudyViews.ToleranceOf(Nearness.Loose) > StudyHit.ToleranceShare);

        StudyOptions typedFeature = Only("feature");
        typedFeature.Choice("feature").Answer = AnswerMode.Typed;
        StudyScan lonely = Scan(pack, "zygomatic_l", "z2", "", features: new[] { Feature("a1", "Infraorbital foramen") });
        Question single = StudyBuilder.Available(pack, new[] { lonely }, typedFeature, random).Single();
        Check("plan questions: one feature alone can be asked when it is typed or chosen from every name (not from choices)",
            single.Mode == AnswerMode.Typed && single.RightId == "own:zygomatic:infraorbital_foramen" && StudyBuilder.Available(pack, new[] { lonely }, Only("feature"), random).Count == 0);
        List<NameEntry> features = StudyNames.FeaturesOf(pack, pack.BoneById("zygomatic_r")!, new[] { marked, lonely, humerus });
        List<string> catalogue = pack.LandmarksOf(pack.BoneById("zygomatic_r")!).Select(l => l.Id).ToList();
        Check($"plan names: every feature name of a bone: the catalogue's landmarks of it in their order ({catalogue.Count}), then its marks on any scan of it, either side, that are not in the catalogue, once each (a mark named as a landmark is that landmark)",
            catalogue.Count > 0 && catalogue.Contains("zygomatic.frontal_process") && catalogue.Contains("zygomatic.temporal_process")
            && features.Select(f => f.Id).SequenceEqual(catalogue.Append("own:zygomatic:infraorbital_foramen")));

        StudyOptions parts = Only("part");
        parts.Choice("part").Shown = PartCloseness.VeryClose;
        parts.Choice("bone").Answer = AnswerMode.Typed;
        Question part = StudyBuilder.Available(pack, new[] { hip }, parts, random).Single();
        Check("plan questions: which bone this part is of: its own key, a close view, answered as which bone is",
            part.Kind == QuestionKind.PartOfBone && part.Key == "part:hip_bone" && part.Part is { Closeness: PartCloseness.VeryClose } view && Math.Abs(view.Share - 1.0 / 6) < 1e-12
            && Math.Abs(Length(view.Direction) - 1) < 1e-9 && part.Mode == AnswerMode.Typed && part.RightId == "hip_bone" && part.Prompt == "Which bone is this part of?");
        StudyOptions sections = Only("section");
        sections.Choice("section").Cut = CutWay.Any;
        Question section = StudyBuilder.Available(pack, new[] { hip }, sections, random).Single();
        Check("plan questions: which bone a section is from: its own key, the cut chosen",
            section.Kind == QuestionKind.SectionOfBone && section.Key == "section:hip_bone" && section.Cut is { Way: CutWay.Any } cut && cut.At is >= 0.4 and <= 0.6
            && Math.Abs(Length(cut.Direction) - 1) < 1e-9 && section.Prompt == "Which bone is this slice from?");

        StudyOptions both = new() { Length = 0 };
        both.PartsOfBones = true;
        both.Sections = true;
        StudyScan hip2 = Scan(pack, "hip_bone_l", "p2", SideBasis.StatedBySource);
        bool partsFirst = Enumerable.Range(0, 10).All(seed =>
        {
            List<Question> session = StudyBuilder.Build(pack, new[] { hip, hip2 }, both, new Random(seed));
            int lastPart = session.FindLastIndex(q => q.Kind is QuestionKind.PartOfBone or QuestionKind.SectionOfBone);
            int firstOther = session.FindIndex(q => q.Kind is not (QuestionKind.PartOfBone or QuestionKind.SectionOfBone));
            return session.Count == 4 && lastPart < firstOther;
        });
        Check("plan questions: on one bone, whatever the scan or side, a part and a section come before the whole bone is shown", partsFirst);
    }

    private static double Length(double[] v) => v.Length == 3 ? Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]) : 0;

    // ---- Views: where a part is looked at, and a section's plane.
    private static void Views()
    {
        // A box 10 long, 4 broad and 1 deep, its points on a grid, turned so that its length runs along y.
        List<float> points = new();
        for (int i = 0; i <= 20; i++)
            for (int j = 0; j <= 8; j++)
                for (int k = 0; k <= 2; k++)
                    points.AddRange(new[] { j * 0.5f - 2f, i * 0.5f - 5f, k * 0.5f - 0.5f });
        float[] xyz = points.ToArray();
        (double[] middle, double[][] axes, _) = PrincipalAxes.Of(xyz);
        (double, double) Extent(double[] d) => StudyViews.Extent(xyz, d);

        SectionPlane? across = StudyViews.PlaneFor(new SectionCut { Way = CutWay.Across, At = 0.25 }, axes, Extent);
        Check("plan views: a section across the length: square to the scan's long axis, a quarter along it",
            across != null && across.Kind == SectionKind.AcrossLength && Math.Abs(Math.Abs(across.Axis[1]) - 1) < 1e-6
            && Math.Abs(Math.Abs(across.At) - 2.5) < 1e-6);
        SectionPlane? lengthwise = StudyViews.PlaneFor(new SectionCut { Way = CutWay.Lengthwise, Axis = 2, At = 0.5 }, axes, Extent);
        Check("plan views: a section lengthwise: the length lies in the cut (square to the depth here), through the middle",
            lengthwise != null && Math.Abs(Math.Abs(lengthwise.Axis[2]) - 1) < 1e-6 && Math.Abs(lengthwise.At) < 1e-6 && lengthwise.Kind == SectionKind.Free);
        SectionPlane? anyWay = StudyViews.PlaneFor(new SectionCut { Way = CutWay.Any, Direction = new[] { 1.0, 0, 0 }, At = 1 }, axes, Extent);
        Check("plan views: a section any way: its own direction, at the far end when asked", anyWay != null && Math.Abs(anyWay.Axis[0] - 1) < 1e-9 && Math.Abs(anyWay.At - 2) < 1e-6);
        Check("plan views: no section through a scan with no extent", StudyViews.PlaneFor(new SectionCut(), axes, _ => (0, 0)) == null);
        Random random = new(5);
        bool cutsInRange = Enumerable.Range(0, 200).All(_ =>
            StudyViews.CutFor(CutWay.Across, random) is { At: >= 0.25 and <= 0.75 } a && a.Way == CutWay.Across
            && StudyViews.CutFor(CutWay.Lengthwise, random) is { At: >= 0.4 and <= 0.6, Axis: 1 or 2 });
        Check("plan views: cuts are chosen where the face is large enough to tell", cutsInRange);

        int spot = StudyViews.SpotOn(xyz, middle, new[] { 0.0, 1, 0 });
        Check("plan views: a close view looks at the scan's outermost spot that way", spot >= 0 && Math.Abs(xyz[spot * 3 + 1] - 5) < 1e-6 && StudyViews.SpotOn(Array.Empty<float>(), middle, new[] { 1.0, 0, 0 }) == -1);
        Check("plan views: close up shows a third of the scan, very close a sixth",
            Math.Abs(StudyViews.ShareOf(PartCloseness.CloseUp) - 1.0 / 3) < 1e-12 && StudyViews.ShareOf(PartCloseness.VeryClose) < StudyViews.ShareOf(PartCloseness.CloseUp));
        double[] sum = new double[3];
        for (int n = 0; n < 4000; n++)
        {
            double[] d = StudyViews.AnyDirection(random);
            for (int c = 0; c < 3; c++) sum[c] += d[c];
        }
        Check("plan views: any direction is picked evenly from all round", Length(sum) / 4000 < 0.05);
    }

    // ---- The live count.
    private static void Counting(ContentPack pack)
    {
        StudyScan zygomatic = Scan(pack, "zygomatic_l", "z1", "", features: new[] { Feature("a1", "Frontal process"), Feature("a2", "Temporal process"), Feature("a3", "Orbital margin", AnnotationKind.Line) });
        StudyScan humerus = Scan(pack, "humerus_l", "h1", SideBasis.ReadFromScan, features: new[] { Feature("b1", "Deltoid tuberosity", AnnotationKind.Area) });
        StudyScan hip = Scan(pack, "hip_bone_r", "p1", "");
        StudyScan rib = Scan(pack, "rib_2_l", "r1", "");
        StudyScan[] four = { zygomatic, humerus, hip, rib };

        StudyCount all = StudyPlanner.Count(pack, four, new StudyOptions { Length = 0 });
        KindCount Kind(StudyCount count, string id) => count.Kinds.Single(k => k.Kind.Id == id);
        Check($"plan count: every question there is, one per thing known: 4 which bone, 4 names, 4 finds ({all.Questions}: {all.ByKind})",
            all.Questions == 12 && all.Available == 12 && all.Scans == 4 && all.ByKind == "4 which bone · 4 name the feature · 4 find it" && all.Headline == "12 questions");
        Check("plan count: which side, with no scan whose side is sure, says why it asks nothing",
            Kind(all, "side").Count == 0 && Kind(all, "side").On && Kind(all, "side").Why.StartsWith("Only scans whose side the source states"));
        Check("plan count: the kinds not chosen are counted too (a part, a section: 4 each), so the planner can show them",
            !Kind(all, "part").On && Kind(all, "part").Count == 4 && Kind(all, "section").Count == 4);
        Check($"plan count: about how long, from each kind's time ({all.Minutes} minutes)", all.Minutes == (int)Math.Ceiling((4 * 20 + 4 * 15 + 4 * 25) / 60.0) && all.Detail == "from 4 scans · about 4 minutes");
        StudyCount ten = StudyPlanner.Count(pack, four, new StudyOptions());
        Check("plan count: a session's length caps the count", ten.Questions == 10 && ten.Available == 12);
        StudyOptions limited = new() { Length = 0, SecondsPerQuestion = 10 };
        Check("plan count: a limit per question shortens the estimate", StudyPlanner.Count(pack, four, limited).Minutes == 2);
        StudyCount timed = StudyPlanner.Count(pack, four, new StudyOptions { Length = 0, Minutes = 2 });
        Check($"plan count: a timed session asks as many as fit in its time ({timed.Headline}, {timed.Detail})",
            timed.Timed && timed.Minutes == 2 && timed.Questions == 6 && timed.Headline == "up to 6 questions" && timed.Detail.EndsWith("2 minutes"));
        StudyCount none = StudyPlanner.Count(pack, four, new StudyOptions { Regions = { "foot" } });
        Check("plan count: a choice that would ask nothing says so", none.Questions == 0 && none.Why == StudyKinds.NothingChosen && none.Detail == none.Why);
        StudyOptions nothing = new();
        foreach (StudyKind k in StudyKinds.All) nothing.Choice(k.Id).On = false;
        Check("plan count: no kind chosen says so", StudyPlanner.Count(pack, four, nothing).Why == "No kind of question is chosen.");
        StudyScan oneName = Scan(pack, "sternum", "s1", "", features: new[] { Feature("c1", "Jugular notch") });
        Check("plan count: a lone feature name from choices says why, and what to do",
            Kind(StudyPlanner.Count(pack, new[] { oneName }, Only("feature")), "feature").Why.StartsWith("Only one feature name to choose from"));

        StudyProgress progress = new();
        foreach (string key in new[] { "bone:zygomatic", "bone:humerus", "bone:hip_bone" })
            for (int n = 0; n < 3; n++) progress.Record(key, true, "2026-12-01");
        progress.Record("bone:rib_2", true, "2026-12-01");
        StudyOptions leaveOut = Only("bone");
        leaveOut.LeaveOutAlwaysRight = true;
        Check("plan count: what I always get right left out when asked (three times right, never missed)",
            StudyPlanner.Count(pack, four, leaveOut, progress).Questions == 1 && progress.AlwaysRight("bone:humerus") && !progress.AlwaysRight("bone:rib_2"));
        progress.Record("bone:humerus", false, "2026-12-02");
        Check("plan count: one miss and it is no longer always right", StudyPlanner.Count(pack, four, leaveOut, progress).Questions == 2);
    }

    // ---- Answering, marks, ratings, repeats, skips and time.
    private static void Answering(ContentPack pack)
    {
        StudyScan hip = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource);
        StudyOptions options = Only("bone");
        options.Choice("bone").Side = SideAsked.WhenSure;
        Question q = StudyBuilder.Available(pack, new[] { hip }, options, new Random(1)).Single();
        List<NameEntry> bones = StudyNames.Bones(pack, NameForms.Either);

        StudyProgress progress = new();
        StudySession session = new(new[] { q }, progress, "2026-12-02", options: options);
        Check("plan answer: from every bone, the right one with the right side: right",
            session.AnswerName("hip_bone", bones, Side.Right, 12) && session.LastAnswer!.Mark == AnswerMark.Right && session.LastAnswer.Rating == Rating.Good
            && progress.Items["bone:hip_bone"].Right == 1 && progress.Items["side:hip_bone"].Right == 1 && progress.AnswersOn("2026-12-02") == 1);

        progress = new StudyProgress();
        session = new StudySession(new[] { q }, progress, "2026-12-02", options: options);
        session.AnswerName("hip_bone", bones, Side.Left);
        Check("plan answer: the right bone and the wrong side: close, not counted right; the name kept as known, the side as missed",
            !session.LastRight && session.LastAnswer!.Mark == AnswerMark.Close && session.LastAnswer.Advice == "The right bone, the wrong side."
            && progress.Items["bone:hip_bone"].Right == 1 && progress.Items["side:hip_bone"].Right == 0 && session.Missed.Count == 1);

        session = new StudySession(new[] { q }, null, options: options);
        session.AnswerName("femur", bones, Side.Right);
        Check("plan answer: another bone chosen: wrong, naming what was chosen", !session.LastRight && session.LastAnswer!.Mark == AnswerMark.Wrong && session.LastAnswer.Advice == "That is the femur.");
        NameEntry twin = new("other_entry", "Innominate bone");
        session = new StudySession(new[] { q }, null, options: options);
        Check("plan answer: an entry that shares a form of the right name's counts", session.AnswerName("other_entry", bones.Append(twin).ToList(), Side.Right));

        StudyOptions typed = Only("bone");
        typed.Choice("bone").Answer = AnswerMode.Typed;
        Question t = StudyBuilder.Available(pack, new[] { hip }, typed, new Random(1)).Single();
        progress = new StudyProgress();
        session = new StudySession(new[] { t }, progress, "2026-12-02", options: typed);
        AnswerResult slip = session.AnswerTyped("innominat bone", bones, 6);
        Check("plan answer: typed with a slip, spelling close: accepted, marked close, the spelling pointed out, rated hard",
            slip.Verdict == AnswerVerdict.RightWithSlip && session.LastRight && session.LastAnswer!.Mark == AnswerMark.Close && session.LastAnswer.Rating == Rating.Hard
            && session.LastAnswer.Advice == "Right; it is spelt “innominate bone”." && session.Right == 1);
        typed.Spelling = Spelling.Exact;
        session = new StudySession(new[] { t }, null, options: typed);
        Check("plan answer: the same slip under exact spelling: refused, close, the spelling pointed out",
            session.AnswerTyped("innominat bone", bones).Verdict == AnswerVerdict.SpeltWrong && !session.LastRight && session.LastAnswer!.Mark == AnswerMark.Close);
        typed.Spelling = Spelling.Close;
        typed.Choice("bone").Side = SideAsked.WhenSure;
        Question typedSide = StudyBuilder.Available(pack, new[] { hip }, typed, new Random(1)).Single();
        progress = new StudyProgress();
        session = new StudySession(new[] { typedSide }, progress, "2026-12-02", options: typed);
        session.AnswerTyped("hip bone", bones);
        Check("plan answer: typed without the side asked for: close; the name kept as known, the side as missed",
            session.LastAnswer!.Verdict == AnswerVerdict.SideMissing && !session.LastRight && progress.Items["bone:hip_bone"].Right == 1 && progress.Items["side:hip_bone"].Right == 0);
        session = new StudySession(new[] { typedSide }, null, options: typed);
        Check("plan answer: typed with its side in any place: right", session.AnswerTyped("R hip bone", bones).Verdict == AnswerVerdict.Right && session.LastRight);

        Question find = new() { Kind = QuestionKind.FindFeature, Key = "own:hip_bone:acetabulum:find", SpecimenId = "p1", BoneId = "hip_bone_r", Mode = AnswerMode.OnBone, Tolerance = 0.08 };
        session = new StudySession(new[] { find, find, find }, null, options: new StudyOptions { AskMissedAgain = false });
        bool onIt = session.AnswerSpot(7.9, 100);
        session.Next();
        bool near = session.AnswerSpot(15, 100);
        AnswerMark nearMark = session.LastAnswer!.Mark;
        session.Next();
        session.AnswerSpot(17, 100);
        Check("plan answer: a click on a feature: within the distance right, within twice it close, beyond it wrong",
            onIt && !near && nearMark == AnswerMark.Close && session.LastAnswer!.Mark == AnswerMark.Wrong && session.Answers[1].Advice == "Close, but not on it.");

        Question choice = StudyBuilder.Available(pack, new[] { hip }, Only("side"), new Random(1)).Single();
        StudyOptions sureOn = Only("side");
        sureOn.AskSure = true;
        session = new StudySession(new[] { choice, choice, choice, choice }, null, options: new StudyOptions { AskMissedAgain = false, AskSure = true });
        session.AnswerChoice(choice.Correct, seconds: 3, sure: Sureness.Sure);
        Rating quickSure = session.LastAnswer!.Rating;
        session.Next();
        session.AnswerChoice(choice.Correct, seconds: 3, sure: Sureness.ThinkSo);
        Rating thinkSo = session.LastAnswer!.Rating;
        session.Next();
        session.AnswerChoice(choice.Correct, seconds: 3, sure: Sureness.Guess);
        Rating guess = session.LastAnswer!.Rating;
        session.Next();
        session.AnswerChoice(1 - choice.Correct, seconds: 3, sure: Sureness.Sure);
        Check("plan answer: how sure: quick and sure is easy, think so good, a right guess hard; sure but wrong is listed first at the end",
            quickSure == Rating.Easy && thinkSo == Rating.Good && guess == Rating.Hard && session.LastAnswer!.SureButWrong && session.MissedForTheEnd().First().SureButWrong);
        session = new StudySession(new[] { choice, choice }, null, options: new StudyOptions { AskMissedAgain = false });
        session.AnswerChoice(choice.Correct, seconds: 3);
        Rating quick = session.LastAnswer!.Rating;
        session.Next();
        session.AnswerChoice(choice.Correct, seconds: 40);
        Check("plan answer: how sure not asked: quick is easy; a long pause is hard", quick == Rating.Easy && session.LastAnswer!.Rating == Rating.Hard);

        StudyOptions hinted = Only("bone");
        hinted.Hints = HintKind.FirstLetter;
        hinted.Choice("bone").Answer = AnswerMode.Choices;
        Question h = StudyBuilder.Available(pack, new[] { hip }, hinted, new Random(1)).Single();
        session = new StudySession(new[] { h }, null, options: hinted);
        string hint = session.UseHint();
        session.AnswerChoice(h.Correct, seconds: 2);
        Check("plan answer: a hint asked for: right after it is rated hard", hint == "It starts with “H”." && session.LastAnswer!.HintUsed && session.LastAnswer.Rating == Rating.Hard);

        // A miss comes back three questions later, once, and is not counted again.
        Question[] five = Enumerable.Range(0, 5).Select(i => new Question { Kind = QuestionKind.SideOfBone, Key = "side:k" + i, SpecimenId = "s" + i, Choices = new[] { "Left", "Right" }, Correct = 0 }).ToArray();
        progress = new StudyProgress();
        session = new StudySession(five, progress, "2026-12-02", options: new StudyOptions());
        session.Answer(1);
        Check("plan run: a miss is asked again three questions later", session.Count == 6 && session.Questions[4].Repeat && session.Questions[4].Key == "side:k0");
        while (!session.IsOver) { session.Answer(session.Current!.Repeat ? 1 : 0); session.Next(); }
        Check("plan run: the repeat is answered but not counted again, and not asked a third time",
            session.Count == 6 && session.Asked == 5 && session.Right == 4 && session.Missed.Count == 1 && progress.Items["side:k0"].Asked == 1 && session.Answers.Count == 6);
        session = new StudySession(five, null, options: new StudyOptions { AnswersAtEnd = true });
        session.Answer(1);
        Check("plan run: an exam asks nothing again and marks nothing as it goes", session.Count == 5 && !session.MarksAsItGoes);
        progress = new StudyProgress();
        session = new StudySession(five, progress, "2026-12-02", options: new StudyOptions { CountResults = false });
        session.Answer(0);
        Check("plan run: practice keeps nothing", progress.Items.Count == 0 && progress.AnswersOn("2026-12-02") == 0 && !session.Counts && session.Right == 1);

        session = new StudySession(five, null, options: new StudyOptions());
        Check("plan run: a skipped question moves to the end", session.Skip() && session.Current!.Key == "side:k1" && session.Questions[^1].Key == "side:k0" && session.Count == 5);
        session = new StudySession(five.Take(1), null, options: new StudyOptions());
        Check("plan run: the last question left cannot be skipped", !session.Skip());
        session = new StudySession(five, null, options: new StudyOptions { AllowSkip = false });
        Check("plan run: no skipping when the planner says so", !session.Skip());

        session = new StudySession(five, null, options: new StudyOptions { SecondsPerQuestion = 30, AskMissedAgain = false });
        session.TimeRanOut();
        Check("plan run: the time for a question running out is a miss", session.Answered && !session.LastRight && session.LastAnswer!.TimedOut && session.LastAnswer.Seconds == 30);
        session = new StudySession(five, null, options: new StudyOptions { Minutes = 10 });
        session.Answer(0);
        session.Next();
        Check("plan run: a timed session's time is up at its minutes", !session.TimeIsUp(9.9) && session.TimeIsUp(10));
        session.EndNow();
        Check("plan run: ending now counts what was answered and drops the rest", session.IsOver && session.Count == 1 && session.Asked == 1 && session.Right == 1);
    }

    // ---- A Review session, weak spots first, and an exam date.
    private static void Reviewing(ContentPack pack)
    {
        FsrsScheduler scheduler = new();
        StudyProgress progress = new();
        progress.Review("bone:a", Rating.Good, "2026-11-20", "", scheduler);
        progress.Review("bone:b", Rating.Again, "2026-11-30", "", scheduler);
        progress.Review("bone:c", Rating.Easy, "2026-12-01", "", scheduler);
        Question Q(string key) => new() { Kind = QuestionKind.NameBone, Key = key, SpecimenId = key };
        Question[] pool = { Q("bone:a"), Q("bone:b"), Q("bone:c"), Q("bone:n1"), Q("bone:n2"), Q("bone:n3") };
        StudyContext today = new() { Day = "2026-12-02", Settings = new StudySettings { NewPerDay = 2 } };
        List<Question> review = StudyPlanner.ReviewChoice(pool, progress, today, new Random(1));
        Check($"plan review: what is due first, most overdue first, then new up to the day's limit ({string.Join(" ", review.Select(r => r.Key))})",
            review.Count == 4 && review[0].Key == "bone:a" && review[1].Key == "bone:b" && review.Skip(2).All(r => r.Key.StartsWith("bone:n")));
        progress.Record("bone:x", true, "2026-12-02");
        Check("plan review: things first met today count against the day's limit",
            StudyPlanner.ReviewChoice(pool, progress, today, new Random(1)).Count == 3 && progress.NewOn("2026-12-02") == 1);

        StudyProgress exam = new();
        exam.Review("bone:a", Rating.Easy, "2026-12-01", "", scheduler);
        string own = exam.Items["bone:a"].Due;
        Check($"plan review: an exam date brings a review forward to the day before it ({own} → {exam.DueOn("bone:a", "2026-12-05")})",
            StudyProgress.Days(own) > StudyProgress.Days("2026-12-04") && exam.DueOn("bone:a", "2026-12-05") == "2026-12-04"
            && !exam.IsDue("bone:a", "2026-12-03", "2026-12-05") && exam.IsDue("bone:a", "2026-12-04", "2026-12-05") && exam.DueCount("2026-12-04", exam: "2026-12-05") == 1);
        Check("plan review: an exam that is past brings nothing forward", exam.DueOn("bone:a", "2026-11-30") == own);
        StudyProgress capped = new();
        capped.Review("bone:a", Rating.Easy, "2026-12-01", "", scheduler, "2026-12-05");
        Check("plan review: with an exam date, a review is never set later than the day before the exam", capped.Items["bone:a"].Due == "2026-12-04");

        StudyProgress weak = new();
        weak.Review("bone:due", Rating.Good, "2026-11-20", "", scheduler);
        weak.Review("bone:shaky", Rating.Hard, "2026-11-30", "", scheduler);
        weak.Review("bone:firm", Rating.Easy, "2026-12-01", "", scheduler);
        Question[] mixed = { Q("bone:never"), Q("bone:firm"), Q("bone:shaky"), Q("bone:due") };
        List<Question> ordered = StudyPlanner.ByWeakness(mixed, weak, today, new Random(3));
        Check($"plan order: weak spots first: what is due, then the least likely remembered, then what has never been met ({string.Join(" ", ordered.Select(o => o.Key))})",
            ordered.Select(o => o.Key).SequenceEqual(new[] { "bone:due", "bone:shaky", "bone:firm", "bone:never" }));

        StudyScan hip = Scan(pack, "hip_bone_r", "p1", "");
        StudyScan humerus = Scan(pack, "humerus_l", "h1", "");
        StudyScan zygomatic = Scan(pack, "zygomatic_l", "z1", "");
        StudyOptions byRegion = Only("bone");
        byRegion.Order = SessionOrder.ByRegion;
        bool regions = Enumerable.Range(0, 10).All(seed => StudyBuilder.Build(pack, new[] { hip, humerus, zygomatic }, byRegion, new Random(seed)).Select(b => b.Region).SequenceEqual(new[] { "skull", "upper_limb", "lower_limb" }));
        Check("plan order: region by region, in the skeleton's order", regions);
        StudyOptions reviewSession = Only("bone");
        reviewSession.Review = true;
        StudyProgress some = new();
        some.Review("bone:humerus", Rating.Good, "2026-11-20", "h1", scheduler);
        some.Review("bone:hip_bone", Rating.Easy, "2026-12-01", "p1", scheduler);
        List<Question> due = StudyBuilder.Build(pack, new[] { hip, humerus, zygomatic }, reviewSession, new Random(1), some, null, new StudyContext { Day = "2026-12-02", Settings = new StudySettings { NewPerDay = 0 } });
        StudyCount dueCount = StudyPlanner.Count(pack, new[] { hip, humerus, zygomatic }, reviewSession, some, null, new StudyContext { Day = "2026-12-02", Settings = new StudySettings { NewPerDay = 1 } });
        Check("plan review: a Review session asks what is due; the count says how many due and how many new",
            due.Select(d => d.Key).SequenceEqual(new[] { "bone:humerus" }) && dueCount.Questions == 2 && dueCount.Due == 1 && dueCount.New == 1);
    }

    // ---- Saved and ready-made sessions.
    private static void Saved(ContentPack pack)
    {
        List<SavedSession> readyMade = StudySessionsFile.ReadyMadeIn(pack.Directory, out string problem);
        Check("plan saved: the collection's ready-made sessions: Quick 10, My weak spots, My mix-ups (L-16) and Beyond names (S7-plan)",
            problem == "" && readyMade.Select(s => s.Name).SequenceEqual(new[] { "Quick 10", "My weak spots", "My mix-ups", "Beyond names" }) && readyMade.All(s => s.ReadyMade)
            && readyMade[0].Options.Length == 10 && readyMade[1].Options.Order == SessionOrder.WeakFirst && readyMade[1].Options.Length == 15
            && readyMade[2].Options.Order == SessionOrder.MixUps);
        Check("plan saved: each described in a line, as S1 lists them",
            StudyPlanner.Describe(pack, readyMade[0].Options) == "everything · 10 questions · answers after each"
            && StudyPlanner.Describe(pack, readyMade[1].Options) == "what I miss most, first · 15 questions · answers after each");
        StudyOptions exam = new() { Regions = { "upper_limb" }, Length = 20, AnswersAtEnd = true, Minutes = 15 };
        exam.Choice("bone").Answer = AnswerMode.Typed;
        Check("plan saved: a session of one's own described", StudyPlanner.Describe(pack, exam) == "upper limb · 20 questions · bones typed · results at the end · 15 min");
        Check("plan saved: the pack's sessions pass its checks", StudySessionsFile.Check(pack).Count == 0 && !PackLoader.Load(pack.Directory).Issues.Any(i => i.File.StartsWith(StudySessionsFile.PackFileName)));

        StudySessionsFile mine = new();
        SavedSession upper = mine.Add("Upper limb exam", exam);
        SavedSession again = mine.Add("upper limb exam", new StudyOptions());
        SavedSession quick = mine.Add("Quick 10", new StudyOptions(), readyMade: readyMade);
        Check("plan saved: choices saved under a name, made unique (against the ready-made ones too), with an id from it",
            upper.Id == "upper_limb_exam" && again.Name == "upper limb exam (2)" && again.Id == "upper_limb_exam_2" && quick.Name == "Quick 10 (2)" && mine.Sessions.Count == 3);
        exam.Length = 5;
        Check("plan saved: what is saved is a copy", upper.Options.Length == 20);
        Check("plan saved: renamed, moved, replaced, removed",
            mine.Rename(again.Id, "Hands") && again.Name == "Hands" && mine.Move(again.Id, -1) && mine.Sessions[0] == again && mine.Replace(upper.Id, new StudyOptions { Length = 7 })
            && upper.Options.Length == 7 && mine.Remove(quick.Id) && mine.Sessions.Count == 2 && !mine.Remove("nothing"));
        SavedSession copied = mine.Duplicate(readyMade[1], readyMade);
        Check("plan saved: a ready-made session copied as one's own", copied.Name == "My weak spots (2)" && !copied.ReadyMade && copied.Options.Order == SessionOrder.WeakFirst);
        mine.StartedWith(exam);
        mine.Settings = new StudySettings { Retention = 0.85, NewPerDay = 10, ExamDate = "2027-01-15", DailyGoal = 30, StudyLog = true };

        string folder = Path.Combine(Path.GetTempPath(), "bones-study-plan-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(folder, StudySessionsFile.FileName);
            mine.Save(path);
            StudySessionsFile back = StudySessionsFile.Load(path, out string loadProblem);
            Check("plan saved: kept in the person's file and read back: the sessions, the last choices and the settings",
                loadProblem == "" && back.Sessions.Select(s => s.Name).SequenceEqual(mine.Sessions.Select(s => s.Name)) && back.Last?.Length == 5
                && back.Settings.Retention == 0.85 && back.Settings.ExamDate == "2027-01-15" && back.Settings.StudyLog && back.ToText() == mine.ToText()
                && !File.Exists(path + ".writing"));
            File.WriteAllText(path, "{ not json");
            StudySessionsFile damaged = StudySessionsFile.Load(path, out string damage);
            Check("plan saved: a damaged file gives none, says so, and is copied aside", damaged.Sessions.Count == 0 && damage.Length > 0 && File.Exists(path + ".damaged"));
            Check("plan saved: no file gives none", StudySessionsFile.Load(Path.Combine(folder, "none.json"), out string missing).Sessions.Count == 0 && missing == "");
            StudySessionsFile classmate = StudySessionsFile.FromText("""{ "sessions": [ { "name": "Hands", "options": { "regions": ["hand"] } }, { "name": "Teeth" } ] }""");
            StudySessionsFile receiving = new();
            receiving.Add("Hands", new StudyOptions());
            Check("plan saved: a classmate's sessions added, each under a name not yet used",
                receiving.AddFrom(classmate) == 2 && receiving.Sessions.Select(s => s.Name).SequenceEqual(new[] { "Hands", "Hands (2)", "Teeth" })
                && receiving.Sessions[1].Options.Regions.SequenceEqual(new[] { "hand" }));

            // A pack with a bad study-sessions.json: its checks find each fault.
            string bad = Path.Combine(folder, "pack");
            Directory.CreateDirectory(Path.Combine(bad, "strings"));
            foreach (string file in new[] { "pack.json", "bones.json", "groups.json", "specimens.json", "landmarks.json", "joints.json", "facts.json", Path.Combine("strings", "en.json") })
                if (File.Exists(Path.Combine(pack.Directory, file))) File.Copy(Path.Combine(pack.Directory, file), Path.Combine(bad, file));
            File.WriteAllText(Path.Combine(bad, StudySessionsFile.PackFileName), """
                { "sessions": [
                  { "id": "Bad Id", "name": "One" },
                  { "id": "two", "name": "one" },
                  { "id": "two", "name": "" },
                  { "id": "four", "name": "Four", "options": { "regions": ["no_such_group"], "sets": ["skull"], "bookmarkFolders": ["f1"], "kinds": { "puzzle": { "on": true } } } }
                ] }
                """);
            List<string> issues = PackLoader.Load(bad).Issues.Where(i => i.File.StartsWith(StudySessionsFile.PackFileName)).Select(i => i.Severity + " " + i.Message).ToList();
            Check($"plan saved: a pack's ready-made sessions are checked ({issues.Count} found)",
                issues.Count(i => i.StartsWith("Error")) == 4 && issues.Any(i => i.Contains("lower case")) && issues.Any(i => i.Contains("share this id"))
                && issues.Any(i => i.Contains("share this name")) && issues.Any(i => i.Contains("needs a name"))
                && issues.Any(i => i.Contains("no_such_group")) && issues.Any(i => i.Contains("No study set \"skull\"")) && issues.Any(i => i.Contains("a person's own"))
                && issues.Any(i => i.Contains("\"puzzle\"")));
            File.WriteAllText(Path.Combine(bad, StudySessionsFile.PackFileName), "[");
            Check("plan saved: a pack's sessions file that cannot be read is an error", PackLoader.Load(bad).Issues.Any(i => i.File == StudySessionsFile.PackFileName && i.Severity == IssueSeverity.Error));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    // ---- How sure, the daily goal and streak, the study log, the name to speak.
    private static void Extras(ContentPack pack)
    {
        Check("plan extras: the rating with how sure: wrong is again whatever; a right guess hard; think so good; sure and quick easy; sure and slow good",
            StudyRating.Of(false, false, true, Sureness.Sure) == Rating.Again && StudyRating.Of(true, false, true, Sureness.Guess) == Rating.Hard
            && StudyRating.Of(true, false, true, Sureness.ThinkSo) == Rating.Good && StudyRating.Of(true, false, true, Sureness.Sure) == Rating.Easy
            && StudyRating.Of(true, false, false, Sureness.Sure) == Rating.Good && StudyRating.Of(true, true, true, Sureness.Sure) == Rating.Hard
            && StudyRating.Of(true, false, true, (Sureness?)null) == Rating.Easy);

        StudyProgress progress = new();
        foreach (string day in new[] { "2026-11-28", "2026-11-29", "2026-11-30", "2026-12-01" })
            for (int n = 0; n < 20; n++) progress.CountAnswer(day);
        for (int n = 0; n < 5; n++) progress.CountAnswer("2026-11-29b");
        Check("plan goal: the streak counts the days in a row the goal was met, a day still under way not breaking it",
            progress.Streak("2026-12-01", 20) == 4 && progress.Streak("2026-12-02", 20) == 4 && progress.Streak("2026-12-03", 20) == 0
            && progress.Streak("2026-12-01", 25) == 0 && progress.AnswersOn("2026-11-29b") == 0);
        for (int n = 0; n < 3; n++) progress.CountAnswer("2026-12-02");
        Check("plan goal: with no goal any answer keeps the day; with one, only reaching it",
            progress.Streak("2026-12-02", 0) == 5 && progress.Streak("2026-12-02", 20) == 4 && progress.GoalMet("2026-12-02", 3) && !progress.GoalMet("2026-12-02", 4));
        string json = Path.Combine(Path.GetTempPath(), "bones-progress-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            progress.Save(json);
            Check("plan goal: the days are kept with the results", StudyProgress.Load(json, out _).AnswersOn("2026-11-30") == 20);
        }
        finally { File.Delete(json); }

        Question question = new() { Kind = QuestionKind.NameBone, Key = "bone:hip_bone", SpecimenId = "p1", BoneId = "hip_bone_r", Prompt = "Which bone is this, and which side is it from?", Answer = "Hip bone", SideAsked = true, SideWanted = Side.Right };
        StudyAnswer answer = new() { Question = question, Given = "Hip bone, \"right\"", SideGiven = Side.Right, Right = true, Mark = AnswerMark.Right, Rating = Rating.Easy, Seconds = 4.2, Sure = Sureness.Sure };
        StudyAnswer formula = new() { Question = question, Given = "=1+1", Mark = AnswerMark.Wrong, Rating = Rating.Again, GaveUp = true };
        string line = StudyLog.Line(answer, "Quick 10", new DateTimeOffset(2026, 12, 2, 16, 45, 0, TimeSpan.FromHours(-5)), true);
        Check($"plan log: one answer as a line of the log ({line})",
            line == "2026-12-02T16:45:00-05:00,Quick 10,bone,bone:hip_bone,hip_bone_r,p1,\"Which bone is this, and which side is it from?\",\"Hip bone, \"\"right\"\" (right)\",Hip bone (right),right,yes,easy,4.2,no,sure,no,no,,"
            && StudyLog.Line(formula, "x", DateTimeOffset.UnixEpoch, true).Contains(",'=1+1,"));
        string folder = Path.Combine(Path.GetTempPath(), "bones-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            StudySettings off = new();
            Check("plan log: off until switched on: nothing written", StudyLog.Write(off, folder, "s", new[] { answer }, DateTimeOffset.Now, true) == 0 && !Directory.Exists(folder));
            StudySettings on = new() { StudyLog = true };
            StudyLog.Write(on, folder, "s", new[] { answer }, DateTimeOffset.Now, true);
            StudyLog.Write(on, folder, "s", new[] { answer, formula }, DateTimeOffset.Now, false);
            string[] lines = File.ReadAllLines(StudyLog.PathIn(folder));
            Check("plan log: switched on, a heading once and a line for each answer, in the person's data folder",
                lines.Length == 4 && lines[0] == string.Join(",", StudyLog.Columns) && lines.Skip(1).All(l => l.Split(',').Length >= StudyLog.Columns.Length)
                && lines[3].Contains(",no,again,") && StudyLog.PathIn(folder) == Path.Combine(folder, "study-log.csv"));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }

        SpokenName plain = SpokenName.Of("Humerus", "");
        SpokenName respelt = SpokenName.Of("Humerus", "HYOO-mer-us");
        SpokenName ipa = SpokenName.Of("Humerus", "/ˈhjuːmərəs/");
        Check("plan say: the name itself, a respelling for the voice, or IPA between slashes",
            plain.Text == "Humerus" && !plain.HasIpa && respelt.Text == "HYOO-mer-us" && !respelt.HasIpa && ipa.HasIpa && ipa.Ipa == "ˈhjuːmərəs" && ipa.Text == "Humerus"
            && SpokenName.Of("Femur", "[ˈfiːmə]").Ipa == "ˈfiːmə");
        Check("plan say: IPA spoken through SSML, the text made safe",
            ipa.Ssml() == "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"en-GB\"><phoneme alphabet=\"ipa\" ph=\"ˈhjuːmərəs\">Humerus</phoneme></speak>"
            && SpokenName.Of("A & B", "").Ssml().Contains(">A &amp; B<"));
        Check("plan say: a bone's own name to speak; in Latin, the Latin",
            SpokenName.Of(pack, pack.BoneById("hip_bone_l")!).Text == "Hip bone" && SpokenName.Of(pack, pack.BoneById("hip_bone_l")!, NameForms.Latin).Text == "Os coxae");
        Check("plan say: a say field's faults are found (IPA not closed, markup), and a good one passes",
            SpokenName.Problem("/ˈhjuː") != "" && SpokenName.Problem("<b>x</b>") != "" && SpokenName.Problem("[x/") != "" && SpokenName.Problem("/ˈhjuːmərəs/") == ""
            && SpokenName.Problem("HYOO-mer-us") == "" && SpokenName.Problem("") == "");
    }

    // ---- The results in words (Stage 2's engine-free part): names kept, sessions kept, the panel's lines.
    private static void Results(ContentPack pack)
    {
        StudyScan hip = Scan(pack, "hip_bone_r", "p1", SideBasis.StatedBySource);
        StudyOptions withSide = new() { Length = 0, AskMissedAgain = false };
        withSide.Choice("bone").Side = SideAsked.WhenSure;
        withSide.Choice("bone").Answer = AnswerMode.Choices;
        withSide.PartsOfBones = true;
        List<Question> questions = StudyBuilder.Build(pack, new[] { hip }, withSide, new Random(2));
        StudyProgress progress = new();
        StudySession session = new(questions, progress, "2026-12-02", options: withSide);
        while (!session.IsOver)
        {
            Question q = session.Current!;
            if (q.Kind == QuestionKind.PartOfBone) session.GiveUp();
            else if (q.Kind == QuestionKind.NameBone) session.AnswerChoice(q.Correct, Side.Left);
            else session.AnswerChoice(q.Correct);
            session.Next();
        }
        Check("plan results: each thing known keeps its name in words, as asked",
            progress.Items["bone:hip_bone"].Name == "Hip bone" && progress.Items["side:hip_bone"].Name == "Hip bone: its side" && progress.Items["part:hip_bone"].Name == "Hip bone: from a part");
        SessionRecord record = session.Finish("Quick 10", "17:40", 3.26);
        Check($"plan results: a finished session is kept: asked, right, close, minutes ({record.Right} of {record.Asked}, {record.Close} close)",
            record.Asked == 3 && record.Right == 1 && record.Close == 1 && record.Minutes == 3.3 && record.Name == "Quick 10" && record.Day == "2026-12-02" && progress.Sessions.Single() == record
            && StudyResults.LastSession(progress, "2026-12-02") == "1 of 3 · today" && StudyResults.LastSession(new StudyProgress(), "2026-12-02") == "");
        StudyProgress practice = new();
        StudySession notCounted = new(questions, practice, "2026-12-02", options: new StudyOptions { CountResults = false });
        notCounted.Answer(0);
        notCounted.Finish("x", "17:41", 1);
        Check("plan results: practice keeps no session", practice.Sessions.Count == 0);
        Check("plan results: a day in words",
            StudyResults.When("2026-12-02", "2026-12-02") == "today" && StudyResults.When("2026-12-01", "2026-12-02") == "yesterday" && StudyResults.When("2026-11-29", "2026-12-02") == "3 days ago"
            && StudyResults.When("2026-11-23", "2026-12-02") == "Mon 23 Nov" && StudyResults.When("2025-12-01", "2026-12-02") == "Mon 1 Dec 2025" && StudyResults.When("no", "2026-12-02") == "");

        StudyProgress some = new();
        for (int n = 0; n < 3; n++) some.Record("own:zygomatic:frontal_process:name", n == 0, "2026-12-01", "z1", "Frontal process");
        for (int n = 0; n < 3; n++) some.Record("bone:humerus", n > 0, "2026-12-02");
        some.Record("landmark:humerus.greater_tubercle:find", false, "2026-12-02");
        Check("plan results: what is most often missed, in words", StudyResults.MostMissed(some) is ("own:zygomatic:frontal_process:name", "Frontal process") && StudyResults.MostMissed(new StudyProgress()) == null);
        Check("plan results: things not met yet", StudyResults.NotMet(some, new[] { "bone:humerus", "bone:femur", "bone:femur", "side:femur" }) == 2);
        Check("plan results: a thing's name made from its key when none was kept, and its skill",
            StudyResults.What("landmark:humerus.greater_tubercle:find", some.Items["landmark:humerus.greater_tubercle:find"]) == "Greater tubercle"
            && StudyResults.What("side:hip_bone", new StudyRecord()) == "Hip bone: its side" && StudyResults.What("bone:humerus", new StudyRecord()) == "Humerus"
            && StudyResults.SkillOf("landmark:humerus.greater_tubercle:find") == "find it" && StudyResults.SkillOf("own:zygomatic:frontal_process:name") == "name it"
            && StudyResults.SkillOf("bone:humerus") == "which bone" && StudyResults.SkillOf("section:femur") == "a slice");

        FsrsScheduler scheduler = new();
        StudyProgress days = new();
        days.Review("bone:a", Rating.Good, "2026-11-20", "", scheduler, "", "A");
        days.Review("bone:b", Rating.Again, "2026-12-02", "", scheduler, "", "B");
        days.Review("bone:c", Rating.Good, "2026-12-01", "", scheduler, "", "C");
        days.Review("bone:d", Rating.Easy, "2026-11-30", "", scheduler, "", "D");
        (int tomorrow, int week) = StudyResults.ComingUp(days, "2026-12-02");
        Check($"plan results: what is coming up: tomorrow, and this week ({tomorrow}, {week})", tomorrow == 2 && week == 3);
        List<ResultRow> table = StudyResults.Table(days, "2026-12-02", scheduler);
        Check($"plan results: every thing known, weakest first ({string.Join(" ", table.Select(t => t.What))})",
            table.Select(t => t.What).SequenceEqual(new[] { "A", "C", "B", "D" }) && table[0].Skill == "which bone" && table[0].Remembered is > 0 and < 1);

        ScanMarks marks = new() { Ignored = { "z1" } };
        marks.Rate("h1", 4);
        ColourCode code = marks.Add("Exam");
        marks.Assign("h1", code.Id, true);
        Specimen h1 = new() { Id = "h1", Bone = "humerus_l" }, z1 = new() { Id = "z1", Bone = "zygomatic_l" }, x1 = new() { Id = "x1", Bone = "no_such_bone" };
        ContentPack small = new(pack.Directory, pack.Info, pack.Bones, pack.Groups, new[] { h1, z1, x1 }, pack.Landmarks, pack.Joints, pack.Strings, pack.LandmarkSets);
        ModelSettings oriented = new() { SideBasis = SideBasis.StatedBySource, Orientation = new ModelOrientation() };
        List<StudyScan> scans = StudyScans.From(small, marks, s => s.Id == "h1" ? oriented : null, s => s.Id == "h1" ? new[] { new Annotation { Id = "f", Name = "Head", Study = true } } : Array.Empty<Annotation>());
        Check("plan results: the scans a session draws on: known bones, not ignored, with their rating, codes, side basis, set-up and features",
            scans.Count == 1 && scans[0].Specimen.Id == "h1" && scans[0].Rating == 4 && scans[0].Codes.SequenceEqual(new[] { code.Id }) && scans[0].SideBasis == SideBasis.StatedBySource
            && scans[0].SetUp && scans[0].Features.Count == 1 && !scans[0].Own);
    }

    // ---- The collection's generic models (D-315): never left out, never passed off as scans.
    private static void GenericModels(ContentPack pack)
    {
        // The real collection, as the app reads it: every scan and every generic model, with its own model.json.
        List<StudyScan> scans = new();
        foreach (Specimen specimen in pack.Specimens)
        {
            if (pack.BoneById(specimen.Bone) is not { } bone) continue;
            ModelSettings settings = ModelSettingsStore.Load(ModelSettingsStore.PathFor(pack.Directory, specimen), out _);
            scans.Add(new StudyScan { Specimen = specimen, Bone = bone, SideBasis = settings.SideBasis, Features = settings.Annotations, SetUp = settings.IsOriented });
        }
        int modelled = pack.BonesWithModel(), generic = scans.Count(s => s.Specimen.Generic);
        List<Question> bones = StudyBuilder.Build(pack, scans, Only(StudyKinds.Bone), new Random(3));
        HashSet<string> asked = bones.Select(q => q.SpecimenId).ToHashSet();
        Check($"generic models in study: every bone and tooth there is anything of is asked about ({bones.Count} of the {modelled} with a scan or a generic model, from {scans.Count} of them)",
            generic > 220 && bones.Count > 100 && bones.Count == pack.Bones.Where(b => pack.SpecimensOf(b.Id).Count > 0).Select(StudyKeys.BoneKey).Distinct().Count());
        List<string> realFirst = pack.Bones.Where(b => pack.HasRealScan(b.Id)).Select(StudyKeys.BoneKey).Distinct().ToList();
        HashSet<string> genericIds = pack.Specimens.Where(s => s.Generic).Select(s => s.Id).ToHashSet();
        Check($"generic models in study: a bone never asked before is asked on its real scan where it has one ({realFirst.Count} bones), whatever the dice say",
            realFirst.Count == 4 && Enumerable.Range(1, 12).All(seed => StudyBuilder.Build(pack, scans, Only(StudyKinds.Bone), new Random(seed)).Where(q => realFirst.Contains(q.Key)).All(q => !genericIds.Contains(q.SpecimenId))));

        StudyProgress progress = new();
        StudyScan humerus = scans.Single(s => s.Specimen.Id == "humerus_l_kontny");
        string key = StudyKeys.BoneKey(humerus.Bone);
        progress.Record(key, true, "2026-12-01", humerus.Specimen.Id);
        List<string> turns = new();
        for (int turn = 0; turn < 40; turn++)
        {
            Question next = StudyBuilder.Build(pack, scans, Only(StudyKinds.Bone), new Random(turn), progress).Single(q => q.Key == key);
            turns.Add(next.SpecimenId);
            progress.Record(key, true, "2026-12-02", next.SpecimenId);
        }
        Check($"generic models in study: from the second time on they take their turn with the real scan, never the same one twice running ({string.Join(", ", turns.Distinct())})",
            genericIds.Contains(turns[0]) && turns.Distinct().Count() == pack.Specimens.Count(s => pack.BoneById(s.Bone) is { } b && StudyKeys.BoneKey(b) == key) && turns.Contains(humerus.Specimen.Id)
            && turns.Zip(turns.Skip(1)).All(two => two.First != two.Second));

        StudyOptions side = Only(StudyKinds.Side);
        List<Question> sides = StudyBuilder.Build(pack, scans, side, new Random(3));
        Check($"generic models in study: which side is asked on them, as the source states each one's side ({sides.Count} bones)", sides.Count > 80 && sides.Count(q => genericIds.Contains(q.SpecimenId)) > 80);

        StudyOptions arm = Only(StudyKinds.Bone);
        arm.Regions.Add("humerus");
        arm.Regions.Add("femur");
        StudyCount count = StudyPlanner.Count(pack, scans, arm);
        Check($"generic models in study: the count says what a session is drawn from, each by its own name (\"{count.Detail}\")",
            count.Questions == 2 && count.Scans == 1 && count.Generic == 4 && count.Detail.StartsWith("from 1 scan and 4 generic models · "));
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        StudyCount quick = StudyPlanner.Count(pack, scans, new StudyOptions());
        long took = watch.ElapsedMilliseconds;
        int Of(string id) => quick.Kinds.Single(k => k.Kind.Id == id).Count;
        double bonesShare = 10.0 * Of(StudyKinds.Bone) / (Of(StudyKinds.Bone) + Of(StudyKinds.Side));
        Check($"generic models in study: a session shorter than all there is says everything it takes its pick of, and its likely mix, each kind by its share (\"{quick.Headline}\", \"{quick.Detail}\", \"{quick.ByKind}\")",
            quick.Questions == 10 && quick.Scans == 4 && quick.Generic == generic
            && quick.ByKind == $"{Math.Round(bonesShare)} which bone · {10 - Math.Round(bonesShare)} which side");
        Check($"generic models in study: counting them all is quick ({took} ms)", took < 2000);
        StudyCount teeth = StudyPlanner.Count(pack, scans, new StudyOptions { Length = 0, Regions = { "dentition" } });
        Check($"generic models in study: the teeth, of which there is no real scan, can be studied (\"{teeth.Headline}\", \"{teeth.Detail}\")",
            teeth.Questions > 0 && teeth.Scans == 0 && teeth.Generic > 10 && teeth.Detail.Contains("generic models"));
    }
}
