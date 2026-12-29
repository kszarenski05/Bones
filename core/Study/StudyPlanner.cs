// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>One kind's line in the live count: how many it would ask, and why none when none.</summary>
public sealed record KindCount(StudyKind Kind, bool On, int Count, string Why);

/// <summary>
/// The planner's live count (S1's "This session"): how many questions a
/// session with these choices asks, from how many scans, about how long it
/// takes, how many of each kind, and, when it would ask nothing, why.
/// </summary>
public sealed class StudyCount
{
    /// <summary>How many questions the session asks (its length, or every one there is).</summary>
    public int Questions { get; init; }
    /// <summary>Every question there is with these choices, one per thing known.</summary>
    public int Available { get; init; }
    /// <summary>How many of the questions asked are due for review, and new (a Review session).</summary>
    public int Due { get; init; }
    public int New { get; init; }
    /// <summary>The scans the questions are drawn from: the collection's real ones and the person's own. A session shorter than all there is takes its pick of them.</summary>
    public int Scans { get; init; }
    /// <summary>The generic models the questions are drawn from (D-315).</summary>
    public int Generic { get; init; }
    /// <summary>About how many minutes it takes (or the time chosen for it).</summary>
    public int Minutes { get; init; }
    /// <summary>The session runs for a time rather than a number of questions.</summary>
    public bool Timed { get; init; }
    /// <summary>Every kind, in the planner's order, whether chosen or not, with what it would ask.</summary>
    public IReadOnlyList<KindCount> Kinds { get; init; } = Array.Empty<KindCount>();
    /// <summary>Why the session would ask nothing, or empty.</summary>
    public string Why { get; init; } = "";

    /// <summary>"12 questions", or "up to 30 questions" for a timed session.</summary>
    public string Headline => (Timed ? "up to " : "") + (Questions == 1 ? "1 question" : $"{Questions} questions");

    /// <summary>"from 2 scans and 8 generic models · about 4 minutes".</summary>
    public string Detail => Questions == 0 ? Why
        : $"from {ModelWords.Of(Scans, Generic)} · " + (Timed ? $"{Minutes} minutes" : $"about {Minutes} minute{(Minutes == 1 ? "" : "s")}");

    /// <summary>"4 which bone · 4 name the feature · 4 find it", from the questions asked.</summary>
    public string ByKind { get; init; } = "";
}

/// <summary>
/// The planner's engine-free part (1d): which scans a session draws on, the
/// live count, the order of a Review session and of weak spots first, and a
/// saved session described in a line.
/// </summary>
public static class StudyPlanner
{
    /// <summary>The scans in the bookmark folders chosen.</summary>
    public static HashSet<string> ScansInFolders(BookmarkList? bookmarks, IEnumerable<string> folders)
    {
        HashSet<string> scans = new(StringComparer.Ordinal);
        if (bookmarks == null) return scans;
        foreach (string folder in folders)
            foreach (Bookmark bookmark in bookmarks.In(folder))
                if (bookmark.Scan.Length > 0) scans.Add(bookmark.Scan);
        return scans;
    }

    /// <summary>
    /// Whether a bone is ticked in the skeleton's outline: the nearest tick or
    /// untick above it decides (the bone itself, its id without its side,
    /// then its groups, nearest first; an untick wins a tie). With nothing
    /// ticked, the whole outline is.
    /// </summary>
    public static bool InOutline(ContentPack pack, Bone bone, IReadOnlyCollection<string> regions, IReadOnlyCollection<string> leftOut)
    {
        if (regions.Count == 0 && leftOut.Count == 0) return true;
        foreach (List<string> level in Above(pack, bone))
        {
            bool unticked = level.Any(leftOut.Contains), ticked = level.Any(regions.Contains);
            if (unticked) return false;
            if (ticked) return true;
        }
        return regions.Count == 0;
    }

    /// <summary>A bone's id, its id without its side, then its groups level by level upward.</summary>
    private static IEnumerable<List<string>> Above(ContentPack pack, Bone bone)
    {
        yield return new List<string> { bone.Id, StudyKeys.BoneOf(bone) };
        HashSet<string> seen = new();
        List<string> level = bone.Groups.ToList();
        while (level.Count > 0)
        {
            yield return level;
            foreach (string id in level) seen.Add(id);
            level = level.Select(g => pack.GroupById(g)?.Parent).Where(p => !string.IsNullOrEmpty(p) && !seen.Contains(p!)).Select(p => p!).Distinct().ToList();
        }
    }

    /// <summary>Whether a bone is in one of the study sets chosen.</summary>
    public static bool InSets(ContentPack pack, Bone bone, IEnumerable<string> sets) =>
        sets.Any(set => pack.BonesInGroup(set).Any(b => b.Id == bone.Id));

    /// <summary>
    /// The scans a session draws on: from the sources chosen; ticked in the
    /// outline, in a study set chosen, or in a bookmark folder chosen; rated
    /// at least as asked; carrying a colour code asked for; and, unless scans
    /// whose side is unconfirmed are allowed, with a side that can be relied on.
    /// </summary>
    public static List<StudyScan> ScansFor(ContentPack pack, IEnumerable<StudyScan> scans, StudyOptions options, IReadOnlySet<string>? bookmarkScans = null)
    {
        HashSet<string> regions = new(options.Regions), leftOut = new(options.LeftOut);
        List<StudyScan> chosen = new();
        foreach (StudyScan scan in scans)
        {
            if (options.Source == ScanSource.Collection && scan.Own) continue;
            if (options.Source == ScanSource.Own && !scan.Own) continue;
            bool picked = InOutline(pack, scan.Bone, regions, leftOut)
                || (options.Sets.Count > 0 && InSets(pack, scan.Bone, options.Sets))
                || (bookmarkScans != null && bookmarkScans.Contains(scan.Specimen.Id));
            if (!picked) continue;
            if (options.LeastRating > 0 && scan.Rating < options.LeastRating) continue;
            if (options.Codes.Count > 0 && !scan.Codes.Any(options.Codes.Contains)) continue;
            if (!options.UnconfirmedSides && scan.Bone.Side != Side.Midline && !scan.SideIsSure) continue;
            chosen.Add(scan);
        }
        return chosen;
    }

    /// <summary>
    /// The region a bone is in, for hints and the order region by region: the
    /// third level of its outline (skull, upper limb, thoracic cage …), or the
    /// deepest there is (upper teeth); a region of a single bone gives way to
    /// the one above it, so a hint never names the answer. Study sets are not regions.
    /// </summary>
    public static string RegionOf(ContentPack pack, Bone bone)
    {
        foreach (string direct in bone.Groups)
        {
            List<string> chain = new();
            for (string? at = direct; !string.IsNullOrEmpty(at) && !chain.Contains(at); at = pack.GroupById(at)?.Parent) chain.Insert(0, at);
            if (chain.Count == 0 || chain[0] == "sets") continue;
            int index = Math.Min(2, chain.Count - 1);
            while (index > 0 && pack.BonesInGroup(chain[index]).Select(StudyKeys.BoneOf).Distinct().Count() <= 1) index--;
            return chain[index];
        }
        return "";
    }

    /// <summary>The planner's short name for a kind, as the live count lists it.</summary>
    public static string ShortName(QuestionKind kind) => kind switch
    {
        QuestionKind.NameBone => "which bone",
        QuestionKind.SideOfBone => "which side",
        QuestionKind.NameFeature => "name the feature",
        QuestionKind.FindFeature => "find it",
        QuestionKind.PartOfBone => "part of a bone",
        QuestionKind.SectionOfBone => "a slice",
        QuestionKind.PieceOfBone => "a piece",
        QuestionKind.OrientBone => "put it in position",
        QuestionKind.TraceFeature => "trace it",
        QuestionKind.PaintFeature => "paint it",
        QuestionKind.LabelBone => "label the bone",
        QuestionKind.MysteryBone => "mystery bone",
        QuestionKind.AttachesHere => "what attaches",
        QuestionKind.WhoseAttachment => "whose attachment",
        QuestionKind.PassesHere => "what passes",
        QuestionKind.MeetsSurface => "what meets it",
        QuestionKind.AtRiskIfBreaks => "at risk if it breaks",
        QuestionKind.KindOfBone => "kind of bone",
        QuestionKind.WhichCentre => "which centre",
        QuestionKind.ScanShows => "what it shows",
        _ => kind.ToString(),
    };

    /// <summary>
    /// The live count for these choices: what a session would ask, and for
    /// every kind (chosen or not) what it would ask if chosen, or why it
    /// cannot. Results, when given, order a Review session and leave out
    /// what is always right.
    /// </summary>
    public static StudyCount Count(ContentPack pack, IReadOnlyList<StudyScan> scans, StudyOptions options, StudyProgress? progress = null,
        IReadOnlySet<string>? leaveOut = null, StudyContext? context = null)
    {
        context ??= new StudyContext();
        StudyOptions every = options.Copy();
        foreach (StudyKind kind in StudyKinds.All) every.Choice(kind.Id).On = true;
        List<Question> all = StudyBuilder.Pool(pack, scans, every, new Random(1), progress, leaveOut, context, out List<Question> ways);
        List<StudyScan> inScope = ScansFor(pack, scans, options, context.BookmarkScans);

        List<KindCount> kinds = new();
        foreach (StudyKind kind in StudyKinds.All)
        {
            int count = all.Count(q => q.Kind == kind.Kind);
            string none = count > 0 ? "" : kind.BeyondNames ? StudyFacts.WhyNone(pack, kind, options, context.OwnFacts, inScope) : inScope.Count == 0 ? StudyKinds.NothingChosen : kind.NeedsText;
            if (count == 0 && kind.Kind == QuestionKind.NameFeature && options.AnswerChoice(kind.Id).Answer == AnswerMode.Choices
                && inScope.Any(s => s.Features.Any(StudyBuilder.CanAsk)))
                none = "Only one feature name to choose from: answer typed or from every name, or name more features.";
            kinds.Add(new KindCount(kind, options.IsOn(kind.Id), count, none));
        }

        List<Question> asked = all.Where(q => options.Asks(q.Kind)).ToList();
        int length = options.Length > 0 ? options.Length : int.MaxValue;
        bool timed = options.Minutes > 0 && options.Length == 0;
        int due = 0, fresh = 0;
        List<Question> session;
        if (options.Review)
        {
            session = ReviewChoice(asked, progress, context, new Random(1)).Take(length).ToList();
            string exam = context.Settings.ExamDate;
            due = session.Count(q => progress?.IsDue(q.Key, context.Day, exam) == true);
            fresh = session.Count - due;
        }
        else session = Likely(asked, progress, length);

        int seconds = session.Sum(q => SecondsFor(q, options));
        int minutes = timed ? options.Minutes : session.Count == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(seconds / 60.0));
        if (timed && seconds > 0)
        {
            // A timed session asks as many as fit, at the rate these questions take.
            int fit = (int)Math.Floor(session.Count * options.Minutes * 60.0 / seconds);
            if (fit < session.Count) session = Likely(session, progress, Math.Max(1, fit));
        }

        string why = session.Count > 0 ? ""
            : inScope.Count == 0 && !StudyKinds.All.Any(k => k.Kind == QuestionKind.KindOfBone && options.IsOn(k.Id)) ? StudyKinds.NothingChosen
            : !StudyKinds.All.Any(k => options.IsOn(k.Id)) ? "No kind of question is chosen."
            : options.Review && asked.Count > 0 ? "Nothing is due, and no new things are left for today."
            : options.LeaveOutAlwaysRight && all.Count == 0 ? "Everything here is always answered right."
            : "Nothing to ask with these choices: " + string.Join(" ", kinds.Where(k => k.On && k.Count == 0).Select(k => k.Why).Distinct());

        HashSet<string> generic = scans.Where(s => s.Specimen.Generic).Select(s => s.Specimen.Id).ToHashSet(StringComparer.Ordinal);
        // A Review session is what is due, so its own questions say what it is drawn from; any other takes its pick as it starts, from everything that could ask one of the things it may ask.
        HashSet<(QuestionKind, string)> mayAsk = asked.Select(q => (q.Kind, q.Key)).ToHashSet();
        IEnumerable<Question> from = options.Review ? session : session.Count == 0 ? session : ways.Where(q => mayAsk.Contains((q.Kind, q.Key)));
        List<string> drawnFrom = from.Select(q => q.SpecimenId).Where(id => id.Length > 0).Distinct().ToList();
        return new StudyCount
        {
            Questions = session.Count,
            Available = asked.Count,
            Due = due,
            New = fresh,
            Scans = drawnFrom.Count(id => !generic.Contains(id)),
            Generic = drawnFrom.Count(generic.Contains),
            Minutes = minutes,
            Timed = timed,
            Kinds = kinds,
            Why = why,
            ByKind = string.Join(" · ", session.GroupBy(q => q.Kind).OrderBy(g => (int)g.Key).Select(g => $"{g.Count()} {ShortName(g.Key)}")),
        };
    }

    /// <summary>
    /// What a mixed session shorter than all there is to ask will most likely
    /// be made of, before its questions are picked: what is asked first (never
    /// asked, then most often missed) as it stands, and where more stand level
    /// than there is room for, each kind by its share of them.
    /// </summary>
    private static List<Question> Likely(List<Question> asked, StudyProgress? progress, int length)
    {
        if (asked.Count <= length) return asked;
        List<Question> likely = new();
        foreach (IGrouping<double, Question> level in asked.GroupBy(q => progress?.Priority(q.Key) ?? 0.0).OrderBy(g => g.Key))
        {
            int room = length - likely.Count;
            if (room <= 0) break;
            List<Question> here = level.ToList();
            if (here.Count <= room)
            {
                likely.AddRange(here);
                continue;
            }
            List<List<Question>> kinds = here.GroupBy(q => q.Kind).Select(g => g.ToList()).ToList();
            List<double> shares = kinds.Select(k => (double)room * k.Count / here.Count).ToList();
            // Whole questions: what is left over goes to the kinds with the largest part of one still owed.
            HashSet<int> oneMore = shares.Select((share, i) => (Owed: share - Math.Floor(share), i)).OrderByDescending(x => x.Owed).ThenBy(x => x.i)
                .Take(room - shares.Sum(share => (int)share)).Select(x => x.i).ToHashSet();
            for (int i = 0; i < kinds.Count; i++) likely.AddRange(kinds[i].Take((int)shares[i] + (oneMore.Contains(i) ? 1 : 0)));
        }
        return likely;
    }

    /// <summary>About how long an answer takes: the kind's own time, more when typed, never more than a limit per question.</summary>
    public static int SecondsFor(Question question, StudyOptions options)
    {
        // A labelled bone takes its pins' time: about eight seconds a pin, more when each is typed.
        int seconds = question.Pins.Count > 0 ? Math.Max(20, question.Pins.Count * (question.Mode == AnswerMode.Typed ? 12 : 8))
            : StudyKinds.Of(question.Kind).Seconds + (question.Mode == AnswerMode.Typed ? 10 : 0);
        return options.SecondsPerQuestion > 0 ? Math.Min(seconds, options.SecondsPerQuestion) : seconds;
    }

    /// <summary>
    /// A Review session's questions (L-04): what is due (with an exam date,
    /// brought forward so that it is met before the exam), most overdue first
    /// and then the least likely to be remembered; then things never met, in
    /// a mixed order, up to the day's limit of new things less those already
    /// met today.
    /// </summary>
    public static List<Question> ReviewChoice(IEnumerable<Question> questions, StudyProgress? progress, StudyContext context, Random random)
    {
        List<Question> all = questions.ToList();
        string day = context.Day, exam = context.Settings.ExamDate;
        FsrsScheduler scheduler = context.Settings.Scheduler();
        List<Question> due = progress == null || day.Length == 0 ? new List<Question>()
            : all.Where(q => progress.IsDue(q.Key, day, exam))
                .OrderBy(q => StudyProgress.Days(progress.DueOn(q.Key, exam)) ?? int.MaxValue)
                .ThenBy(q => progress.Retrievability(q.Key, day, scheduler))
                .ThenBy(q => q.Key, StringComparer.Ordinal)
                .ToList();
        List<Question> never = all.Where(q => progress == null || !progress.Met(q.Key)).ToList();
        StudyBuilder.Shuffle(never, random);
        int room = Math.Max(0, context.Settings.NewPerDay - (progress?.NewOn(day) ?? 0));
        return due.Concat(never.Take(room)).ToList();
    }

    /// <summary>
    /// Weak spots first (S1): what is due, most overdue first; then what has
    /// been met, the least likely to be remembered first (by its share right
    /// when results are not spread over days); then what has never been met.
    /// </summary>
    public static List<Question> ByWeakness(IEnumerable<Question> questions, StudyProgress? progress, StudyContext context, Random random)
    {
        List<Question> all = questions.ToList();
        StudyBuilder.Shuffle(all, random);
        if (progress == null) return all;
        string day = context.Day, exam = context.Settings.ExamDate;
        FsrsScheduler scheduler = context.Settings.Scheduler();
        return all
            .Select((q, i) => (Question: q, Tie: i, Met: progress.Met(q.Key), Due: day.Length > 0 && progress.IsDue(q.Key, day, exam)))
            .OrderBy(x => x.Met ? x.Due ? 0 : 1 : 2)
            .ThenBy(x => x.Due ? StudyProgress.Days(progress.DueOn(x.Question.Key, exam)) ?? int.MaxValue : 0)
            .ThenBy(x => day.Length > 0 && progress.Items.TryGetValue(x.Question.Key, out StudyRecord? r) && r.Stability > 0 ? progress.Retrievability(x.Question.Key, day, scheduler) : 1.0)
            .ThenBy(x => progress.Priority(x.Question.Key))
            .ThenBy(x => x.Tie)
            .Select(x => x.Question)
            .ToList();
    }

    /// <summary>
    /// A saved session in one line, as S1 lists them: "everything · 10
    /// questions · answers after each"; "upper limb · 20 questions · bones
    /// typed · results at the end · 15 min".
    /// </summary>
    public static string Describe(ContentPack pack, StudyOptions options)
    {
        List<string> parts = new();
        List<string> what = new();
        // A region is a group, a bone, or a bone by its stem (both its sides: Study it now, a session of My mix-ups' bones).
        if (options.Regions.Count > 0) what.AddRange(options.Regions.Select(id => Lower(pack.GroupById(id) != null ? pack.GroupName(id) : pack.BoneById(id) is { } b ? pack.BoneName(b)
            : pack.Bones.FirstOrDefault(x => StudyKeys.BoneOf(x) == id) is { } stem ? pack.BoneName(stem) : id)));
        what.AddRange(options.Sets.Select(id => Lower(pack.GroupName(id))));
        if (options.BookmarkFolders.Count > 0) what.Add(options.BookmarkFolders.Count == 1 ? "a bookmark folder" : $"{options.BookmarkFolders.Count} bookmark folders");
        parts.Add(options.Review ? "due, then new" : options.Order == SessionOrder.WeakFirst ? "what I miss most, first"
            : options.Order == SessionOrder.MixUps ? "the bones I take for each other, back to back"
            // The kinds beyond names alone (the ready-made "Beyond names", S7-plan): said so, with whose facts when not both.
            : StudyFacts.OnlyBeyondNames(options) ? "beyond names" + (what.Count == 0 ? "" : ": " + string.Join(", ", what))
                + (options.FactsFrom == FactsFrom.Own ? " · my own facts" : options.FactsFrom == FactsFrom.Collection ? " · the collection's facts" : "")
            : what.Count == 0 ? "everything" : string.Join(", ", what));
        if (options.Source == ScanSource.Own) parts.Add("my own scans");
        parts.Add(options.Length > 0 ? $"{options.Length} question{(options.Length == 1 ? "" : "s")}" : options.Minutes > 0 ? "as many as fit" : "all");
        List<string> typed = StudyKinds.All.Where(k => options.IsOn(k.Id) && k.AnswersLike.Length == 0 && options.Choice(k.Id).Answer == AnswerMode.Typed)
            .Select(k => k.Kind == QuestionKind.NameBone ? "bones" : k.Kind == QuestionKind.NameFeature ? "features" : ShortName(k.Kind)).ToList();
        if (typed.Count > 0) parts.Add(string.Join(" and ", typed) + " typed");
        if (StudyKinds.All.Any(k => k.CanClimb && options.IsOn(k.Id) && options.Choice(k.Id).Answer == AnswerMode.Climb)) parts.Add("Climb");
        if (options.Choice(StudyKinds.Bone).Names == NameForms.Latin && options.NameBones) parts.Add("Latin names");
        parts.Add(options.AnswersAtEnd ? "results at the end" : "answers after each");
        if (options.Minutes > 0) parts.Add($"{options.Minutes} min");
        if (!options.CountResults) parts.Add("practice");
        return string.Join(" · ", parts);
    }

    private static string Lower(string text) => StudyNames.InSentence(text);
}
