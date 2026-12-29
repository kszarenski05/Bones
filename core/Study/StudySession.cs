// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Bones.Core.Study;

/// <summary>How one thing has gone when asked about, over every session so far.</summary>
public sealed class StudyRecord
{
    public int Asked { get; set; }
    public int Right { get; set; }
    /// <summary>The day it was last asked, as yyyy-mm-dd.</summary>
    public string Last { get; set; } = "";
    /// <summary>The day it was first asked, as yyyy-mm-dd (for the day's limit of new things).</summary>
    public string First { get; set; } = "";
    /// <summary>What it is, in words, as it was last asked ("Hip bone", "Hip bone: its side", "Frontal process"), for the results.</summary>
    public string Name { get; set; } = "";
    /// <summary>The scans it was asked on, the latest last (at most <see cref="StudyProgress.ScansKept"/>).</summary>
    public List<string> Scans { get; set; } = new();

    // ---- Review spread over days (L-04): its memory as FSRS keeps it; 0 while never reviewed.
    /// <summary>The days until its chance of being remembered falls to 90 %.</summary>
    public double Stability { get; set; }
    /// <summary>How hard it is, from 1 to 10.</summary>
    public double Difficulty { get; set; }
    /// <summary>The day it is due again, as yyyy-mm-dd.</summary>
    public string Due { get; set; } = "";
    /// <summary>How many times it was forgotten once known.</summary>
    public int Lapses { get; set; }

    // ---- Climb (L-15): the rung it stands on, kept while it is answered on Climb.
    /// <summary>It has been answered on Climb at least once.</summary>
    public bool Climbed { get; set; }
    /// <summary>The rung it is asked on next (<see cref="StudyClimb"/>).</summary>
    public int Rung { get; set; }
    /// <summary>The rung it was last answered on.</summary>
    public int RungFrom { get; set; }
}

/// <summary>
/// A person's results, kept on their own computer between sessions, so that
/// what they have not met or keep getting wrong is asked first.
/// </summary>
public sealed class StudyProgress
{
    /// <summary>2 since results are kept by bone and landmark rather than by scan (D-211); no one had results under 1.</summary>
    public int Schema { get; set; } = 2;

    /// <summary>How many of the scans something was asked on are kept with it.</summary>
    public const int ScansKept = 5;
    /// <summary>"Always right": asked at least this many times and never missed.</summary>
    public const int AlwaysRightAfter = 3;
    public Dictionary<string, StudyRecord> Items { get; set; } = new();
    /// <summary>How many answers were counted on each day (yyyy-mm-dd), for the daily goal and the streak (L-61).</summary>
    public Dictionary<string, int> PerDay { get; set; } = new();
    /// <summary>The sessions finished, the latest last (at most <see cref="SessionsKept"/>), for "Last session" and the results.</summary>
    public List<SessionRecord> Sessions { get; set; } = new();
    public const int SessionsKept = 500;
    /// <summary>Which bone was named for which, and how often (L-16): the person's mix-ups, never the collection's.</summary>
    public List<MixUp> MixUps { get; set; } = new();

    /// <summary>Count a mix-up: <paramref name="chose"/> named for <paramref name="asked"/> (both by their stems) on a day. Returns how many times it has now been made.</summary>
    public int MixUpMade(string chose, string asked, string day)
    {
        if (chose.Length == 0 || asked.Length == 0 || chose == asked) return 0;
        MixUps ??= new List<MixUp>();
        MixUp? mix = MixUps.FirstOrDefault(m => m.Chose == chose && m.For == asked);
        if (mix == null) MixUps.Add(mix = new MixUp { Chose = chose, For = asked, First = day });
        mix.Times++;
        if (day.Length > 0) mix.Last = day;
        if (mix.First.Length == 0) mix.First = day;
        return mix.Times;
    }

    /// <summary>Keep a finished session's record.</summary>
    public void EndSession(SessionRecord record)
    {
        Sessions ??= new List<SessionRecord>();
        Sessions.Add(record);
        if (Sessions.Count > SessionsKept) Sessions.RemoveRange(0, Sessions.Count - SessionsKept);
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Keep an answer: under its key, with the day and the scan it was asked on.</summary>
    public void Record(string key, bool right, string day, string scan = "", string name = "")
    {
        if (!Items.TryGetValue(key, out StudyRecord? record)) Items[key] = record = new StudyRecord();
        record.Asked++;
        if (name.Trim().Length > 0) record.Name = name.Trim();
        if (right) record.Right++;
        record.Last = day;
        if (string.IsNullOrEmpty(record.First)) record.First = day;
        if (scan.Length > 0)
        {
            record.Scans ??= new List<string>();
            record.Scans.Remove(scan);
            record.Scans.Add(scan);
            if (record.Scans.Count > ScansKept) record.Scans.RemoveRange(0, record.Scans.Count - ScansKept);
        }
    }

    /// <summary>
    /// Keep an answer and its rating for review spread over days (L-04):
    /// counted as <see cref="Record"/> does, and its memory moved on by FSRS,
    /// with the day it is due again. With an exam date, it is never due
    /// later than the day before the exam (while that is still to come).
    /// </summary>
    public void Review(string key, Rating rating, string day, string scan, FsrsScheduler scheduler, string exam = "", string name = "")
    {
        Items.TryGetValue(key, out StudyRecord? before);
        bool known = before is { Stability: > 0 };
        int elapsed = known && Days(before!.Last) is int last && Days(day) is int today ? today - last : 0;
        Record(key, rating != Rating.Again, day, scan, name);
        StudyRecord record = Items[key];
        (double stability, double difficulty, int interval) = scheduler.Review(known ? record.Stability : null, known ? record.Difficulty : null, elapsed, rating);
        if (known && rating == Rating.Again) record.Lapses++;
        record.Stability = stability;
        record.Difficulty = difficulty;
        if (Days(day) is int on)
        {
            int due = on + interval;
            if (Days(exam) is int examDay && examDay - 1 > on) due = Math.Min(due, examDay - 1);
            record.Due = DayText(due);
        }
        else record.Due = "";
    }

    /// <summary>The rung something stands on, on Climb: where its last answer left it, or its lowest rung when it has never climbed.</summary>
    public int RungOf(string key, int floor) =>
        Items.TryGetValue(key, out StudyRecord? record) && record.Climbed ? Math.Clamp(record.Rung, Math.Min(floor, StudyClimb.Top), StudyClimb.Top) : floor;

    /// <summary>Keep the rung an answer on Climb leaves something on (its record is made by the answer itself).</summary>
    public void Climb(string key, int from, int to)
    {
        if (!Items.TryGetValue(key, out StudyRecord? record)) Items[key] = record = new StudyRecord();
        record.Climbed = true;
        record.RungFrom = from;
        record.Rung = to;
    }

    /// <summary>Whether something has been asked at least once.</summary>
    public bool Met(string key) => Items.TryGetValue(key, out StudyRecord? record) && record.Asked > 0;

    /// <summary>Asked at least <see cref="AlwaysRightAfter"/> times and never missed (S1's "leave out what I always get right").</summary>
    public bool AlwaysRight(string key) => Items.TryGetValue(key, out StudyRecord? record) && record.Asked >= AlwaysRightAfter && record.Right == record.Asked;

    /// <summary>
    /// The day something is due, as yyyy-mm-dd: its own, or, with an exam date
    /// still to come after it was last met, no later than the day before the
    /// exam, so that everything is met again before it (L-04). Empty when never reviewed.
    /// </summary>
    public string DueOn(string key, string exam = "")
    {
        if (!Items.TryGetValue(key, out StudyRecord? record) || record.Stability <= 0 || Days(record.Due) is not int due) return "";
        if (Days(exam) is int examDay && Days(record.Last) is int last && last < examDay - 1 && due > examDay - 1) due = examDay - 1;
        return DayText(due);
    }

    /// <summary>Whether something is due for review on a day: met before and its day come (brought forward by an exam date).</summary>
    public bool IsDue(string key, string day, string exam = "") =>
        DueOn(key, exam) is { Length: > 0 } due && Days(due) is int on && Days(day) is int today && on <= today;

    /// <summary>How many things are due on a day (Due today).</summary>
    public int DueCount(string day, IEnumerable<string>? among = null, string exam = "") =>
        (among ?? Items.Keys).Count(key => IsDue(key, day, exam));

    /// <summary>The chance, as FSRS has it, of remembering something on a day; 0 for something never reviewed.</summary>
    public double Retrievability(string key, string day, FsrsScheduler scheduler) =>
        Items.TryGetValue(key, out StudyRecord? record) && record.Stability > 0 && Days(record.Last) is int last && Days(day) is int today
            ? scheduler.Retrievability(record.Stability, today - last) : 0;

    /// <summary>How many things were met for the first time on a day (against the day's limit of new things).</summary>
    public int NewOn(string day) => day.Length == 0 ? 0 : Items.Values.Count(r => r.First == day);

    // ---- The daily goal and the streak (L-61).
    /// <summary>Count one answer on a day.</summary>
    public void CountAnswer(string day)
    {
        if (Days(day) == null) return;
        PerDay[day] = PerDay.GetValueOrDefault(day) + 1;
    }

    /// <summary>How many answers were counted on a day.</summary>
    public int AnswersOn(string day) => PerDay.GetValueOrDefault(day);

    /// <summary>Whether a day was kept: its answers reached the goal (any answer at all when there is no goal).</summary>
    public bool GoalMet(string day, int goal) => AnswersOn(day) >= Math.Max(1, goal);

    /// <summary>
    /// How many days in a row the goal was met, up to a day: counting that
    /// day when it is already met, otherwise from the day before (a day still
    /// under way does not break the run).
    /// </summary>
    public int Streak(string day, int goal)
    {
        if (Days(day) is not int today) return 0;
        int at = GoalMet(day, goal) ? today : today - 1, run = 0;
        while (GoalMet(DayText(at), goal)) { run++; at--; }
        return run;
    }

    /// <summary>A day as a count of days, for working out gaps; null when it is not a day.</summary>
    public static int? Days(string day) =>
        DateOnly.TryParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateOnly date) ? date.DayNumber : null;

    public static string DayText(int dayNumber) => DateOnly.FromDayNumber(dayNumber).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The scan something was last asked on, or empty.</summary>
    public string LastScan(string key) =>
        Items.TryGetValue(key, out StudyRecord? record) && record.Scans is { Count: > 0 } scans ? scans[^1] : "";

    /// <summary>Lower is asked sooner: 0 for something never asked, otherwise 1 plus the share answered rightly.</summary>
    public double Priority(string key) =>
        Items.TryGetValue(key, out StudyRecord? record) && record.Asked > 0 ? 1.0 + (double)record.Right / record.Asked : 0.0;

    /// <summary>Read results. A missing file gives none; a damaged one is reported and gives none.</summary>
    public static StudyProgress Load(string path, out string problem)
    {
        problem = "";
        if (!File.Exists(path)) return new StudyProgress();
        try
        {
            StudyProgress progress = JsonSerializer.Deserialize<StudyProgress>(File.ReadAllText(path), Options) ?? new StudyProgress();
            progress.Items ??= new Dictionary<string, StudyRecord>();
            foreach (string key in progress.Items.Where(p => p.Value == null).Select(p => p.Key).ToList()) progress.Items.Remove(key);
            progress.PerDay ??= new Dictionary<string, int>();
            progress.Sessions ??= new List<SessionRecord>();
            progress.Sessions.RemoveAll(r => r == null);
            progress.MixUps ??= new List<MixUp>();
            progress.MixUps.RemoveAll(m => m == null || string.IsNullOrEmpty(m.Chose) || string.IsNullOrEmpty(m.For) || m.Times <= 0);
            foreach (string day in progress.PerDay.Keys.Where(d => Days(d) == null || progress.PerDay[d] < 0).ToList()) progress.PerDay.Remove(day);
            return progress;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = "The study results file could not be read: " + e.Message;
            return new StudyProgress();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string json = JsonSerializer.Serialize(this, Options).Replace("\r\n", "\n") + "\n";
        string temporary = path + ".writing";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>How an answer is marked on screen: right, close (the right thing with a slip, or nearly), or wrong (D-211).</summary>
public enum AnswerMark
{
    Right,
    /// <summary>
    /// Accepted with a spelling slip (counted right, rated hard); or the
    /// right structure refused for its spelling or its side; or a click near
    /// a feature but not on it (within twice the distance allowed). Counted
    /// as the verdict says; shown apart from plain right and wrong.
    /// </summary>
    Close,
    Wrong,
}

/// <summary>One answer given in a session, kept for the end of the session, "Show it", the study log and the review's rating.</summary>
public sealed class StudyAnswer
{
    public Question Question { get; init; } = new();
    /// <summary>What was answered, in words: the choice, the name chosen or typed; empty for a click, a skip of time or "I don't know".</summary>
    public string Given { get; init; } = "";
    /// <summary>For a choice: which one; otherwise -1.</summary>
    public int Choice { get; init; } = -1;
    public Side? SideGiven { get; init; }
    /// <summary>Counted as right.</summary>
    public bool Right { get; init; }
    public AnswerMark Mark { get; init; }
    public Rating Rating { get; init; }
    /// <summary>A typed answer's verdict (<see cref="AnswerMatcher"/>), or null.</summary>
    public AnswerVerdict? Verdict { get; init; }
    /// <summary>A line to show under the answer: the spelling, the side, or what was named instead.</summary>
    public string Advice { get; init; } = "";
    /// <summary>For a click: how far it was from the feature, as a share of the distance allowed; NaN otherwise.</summary>
    public double Off { get; init; } = double.NaN;
    /// <summary>How long the answer took, in seconds; 0 when not timed.</summary>
    public double Seconds { get; init; }
    public bool HintUsed { get; init; }
    /// <summary>How sure the person said they were, when asked (L-14).</summary>
    public Sureness? Sure { get; init; }
    /// <summary>For "put it in position": how far the view was from its place, in degrees; NaN otherwise.</summary>
    public double Degrees { get; init; } = double.NaN;
    /// <summary>For "trace it": the share of the right line near the person's; for "paint it": the overlap. From 0 to 1; NaN otherwise.</summary>
    public double Share { get; init; } = double.NaN;
    /// <summary>For "label the bone": how each pin was answered.</summary>
    public IReadOnlyList<PinAnswer> Pins { get; init; } = Array.Empty<PinAnswer>();
    /// <summary>For the mystery bone: the look it was answered at, from 1; 0 otherwise.</summary>
    public int Look { get; init; }
    public bool GaveUp { get; init; }
    public bool TimedOut { get; init; }
    /// <summary>
    /// For a wrong bone in one of the three bone questions (L-16): the bone
    /// named, by its stem; empty otherwise. Compare after a miss shows it
    /// beside the scan asked about.
    /// </summary>
    public string BoneNamed { get; init; } = "";
    /// <summary>For a wrong bone: how many times this same mix-up was made before this one (counted results only; 0 in practice).</summary>
    public int MixUpBefore { get; init; }
    /// <summary>A wrong bone was named: a mix-up (L-16).</summary>
    public bool IsMixUp => BoneNamed.Length > 0;
    /// <summary>For a question beyond names: each name given, as judged; the right ones missed; the names that do not belong (Stage 10).</summary>
    public IReadOnlyList<NamedAnswer> Named { get; init; } = Array.Empty<NamedAnswer>();
    public IReadOnlyList<string> MissedNames { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> NotBelonging { get; init; } = Array.Empty<string>();
    /// <summary>Asked again after a miss: not counted again.</summary>
    public bool Repeat => Question.Repeat;
    /// <summary>Said sure, and was wrong: listed first at the end (L-14).</summary>
    public bool SureButWrong => Sure == Sureness.Sure && !Right;
}

/// <summary>A session in progress: the questions, where the person has got to, the answers and the score.</summary>
public sealed class StudySession
{
    /// <summary>How many questions later a missed one comes back, when it is asked again.</summary>
    public const int AgainAfter = 3;

    private readonly List<Question> _questions;
    private readonly StudyProgress? _progress;
    private readonly string _day;
    private readonly FsrsScheduler _scheduler;
    private readonly StudyOptions? _options;
    private readonly StudySettings _settings;
    private readonly List<Question> _missed = new();
    private readonly List<StudyAnswer> _answers = new();

    /// <param name="options">The choices it was planned with; without them, nothing is asked again, skipped or timed (as before 1d).</param>
    /// <param name="settings">The person's study settings (how much to remember, the exam date).</param>
    public StudySession(IEnumerable<Question> questions, StudyProgress? progress = null, string day = "", FsrsScheduler? scheduler = null,
        StudyOptions? options = null, StudySettings? settings = null)
    {
        _questions = questions.ToList();
        _options = options;
        _settings = settings ?? new StudySettings();
        // Practice keeps nothing.
        _progress = options is { CountResults: false } ? null : progress;
        _day = day;
        _scheduler = scheduler ?? (settings != null ? settings.Scheduler() : new FsrsScheduler());
    }

    /// <summary>
    /// Every bone's names (<see cref="StudyNames.Bones(ContentPack, NameForms)"/>),
    /// so that a choice's words can be told as a bone for the mix-ups (L-16).
    /// Without them, a wrong choice is not counted as a mix-up; a name
    /// chosen from every name, or a typed one, still is.
    /// </summary>
    public IReadOnlyList<NameEntry>? BoneNames { get; init; }

    public IReadOnlyList<Question> Questions => _questions;
    public int Count => _questions.Count;
    /// <summary>The place of the question on show, counting from zero.</summary>
    public int Index { get; private set; }
    public Question? Current => Index < _questions.Count ? _questions[Index] : null;
    /// <summary>The question on show has been answered and the answer is on show.</summary>
    public bool Answered { get; private set; }
    public bool LastRight { get; private set; }
    /// <summary>For a multiple-choice question: the answer the person chose, or -1.</summary>
    public int LastChoice { get; private set; } = -1;
    /// <summary>Right answers, counting each question once (not those asked again).</summary>
    public int Right { get; private set; }
    /// <summary>Questions answered, counting each once.</summary>
    public int Asked { get; private set; }
    public IReadOnlyList<Question> Missed => _missed;
    /// <summary>Every answer given, in order, those to questions asked again included.</summary>
    public IReadOnlyList<StudyAnswer> Answers => _answers;
    public StudyAnswer? LastAnswer => _answers.Count > 0 ? _answers[^1] : null;
    public bool IsOver => Index >= _questions.Count;
    /// <summary>Whether answers are marked as they are given; in an exam (answers at the end) nothing is marked until the end.</summary>
    public bool MarksAsItGoes => _options?.AnswersAtEnd != true;
    /// <summary>Whether answers are kept (off: practice).</summary>
    public bool Counts => _options?.CountResults != false;
    /// <summary>The hint for the question on show has been asked for.</summary>
    public bool HintUsed { get; private set; }
    /// <summary>For a mystery bone: the look on show, from 1 (the closest).</summary>
    public int Look { get; private set; } = 1;

    /// <summary>
    /// Draw back to the next look of a mystery bone: more of the scan shows,
    /// and a right answer comes back sooner. False when it is not a mystery
    /// bone, it is answered, or the whole bone is already in view.
    /// </summary>
    public bool DrawBack()
    {
        if (Current is not { Kind: QuestionKind.MysteryBone } question || Answered || Look >= question.Looks.Count) return false;
        Look++;
        return true;
    }

    /// <summary>How much of the scan the look on show takes in, as a share of its length; 0 when the question has no looks.</summary>
    public double LookShare => Current is { Looks.Count: > 0 } question ? question.Looks[Math.Clamp(Look, 1, question.Looks.Count) - 1] : 0;

    /// <summary>The answers marked sure but wrong first (L-14), then the rest of the first answers missed, for the end of a session.</summary>
    public List<StudyAnswer> MissedForTheEnd() =>
        _answers.Where(a => !a.Repeat && !a.Right).OrderBy(a => a.SureButWrong ? 0 : 1).ToList();

    /// <summary>Show the hint for the question on show: it counts as help, so a right answer is rated hard. Empty when there is none.</summary>
    public string UseHint()
    {
        if (Current is not { } question || Answered || question.Hint.Length == 0) return "";
        HintUsed = true;
        return question.Hint;
    }

    /// <summary>Answer a multiple-choice question. A second answer to the same question changes nothing.</summary>
    public bool Answer(int choice) => AnswerChoice(choice);

    /// <summary>
    /// Answer from the choices, with the side when the question asks it
    /// (<see cref="Question.SideAsked"/>), how long it took and how sure.
    /// </summary>
    public bool AnswerChoice(int choice, Side? side = null, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered) return false;
        if (question.FromFacts) return AnswerTicked(new[] { choice }, seconds, sure).Right;
        bool nameRight = choice == question.Correct && question.Correct >= 0;
        bool sideRight = !question.SideAsked || side == question.SideWanted;
        string given = choice >= 0 && choice < question.Choices.Count ? question.Choices[choice] : "";
        Settle(question, nameRight && sideRight, new Detail
        {
            Given = given, Choice = choice, SideGiven = side, Seconds = seconds, Sure = sure,
            Mark = nameRight && sideRight ? AnswerMark.Right : nameRight ? AnswerMark.Close : AnswerMark.Wrong,
            NameRight = nameRight, SideRight = sideRight,
            Advice = nameRight && !sideRight ? (side == null ? "The right bone; the side was asked for too." : "The right bone, the wrong side.") : "",
        });
        LastChoice = choice;
        return LastRight;
    }

    /// <summary>
    /// Answer from every name (the box that filters, or the outline): the
    /// entry chosen is right when it is the right one, or shares a form of its
    /// name with it (given <paramref name="names"/>). The side as for choices.
    /// </summary>
    public bool AnswerName(string entryId, IReadOnlyList<NameEntry>? names = null, Side? side = null, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered) return false;
        if (question.FromFacts) return AnswerChosen(new[] { entryId }, seconds, sure).Right;
        NameEntry? chosen = names?.FirstOrDefault(n => n.Id == entryId);
        NameEntry? right = names?.FirstOrDefault(n => n.Id == question.RightId);
        bool nameRight = entryId == question.RightId
            || (chosen != null && right != null && chosen.Forms.Any(f => right.Forms.Any(r => AnswerMatcher.Tidy(r).Compact == AnswerMatcher.Tidy(f).Compact)));
        bool sideRight = !question.SideAsked || side == question.SideWanted;
        Settle(question, nameRight && sideRight, new Detail
        {
            Given = chosen?.Shown ?? entryId, Entry = entryId, SideGiven = side, Seconds = seconds, Sure = sure,
            Mark = nameRight && sideRight ? AnswerMark.Right : nameRight ? AnswerMark.Close : AnswerMark.Wrong,
            NameRight = nameRight, SideRight = sideRight,
            Advice = nameRight && !sideRight ? (side == null ? "The right bone; the side was asked for too." : "The right bone, the wrong side.")
                : !nameRight && chosen != null ? $"That is {StudyNames.WithThe(chosen.Shown)}." : "",
        });
        return LastRight;
    }

    /// <summary>
    /// Answer by typing: judged by the one answer matcher against
    /// <paramref name="names"/> (every name the question could be answered
    /// with, the right one among them) with the session's spelling setting.
    /// A spelling error is always pointed out (<see cref="StudyAnswer.Advice"/>).
    /// A question beyond names takes the names in the box as a list
    /// (<see cref="StudyFacts.NamesIn"/>, <see cref="AnswerList"/>).
    /// </summary>
    public AnswerResult AnswerTyped(string typed, IReadOnlyList<NameEntry> names, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered) return new AnswerResult { Verdict = AnswerVerdict.Empty };
        if (question.FromFacts)
        {
            // One box may hold several names ("supraspinatus, infraspinatus and teres minor"): a paper's second part has one.
            ListVerdict list = AnswerList(StudyFacts.NamesIn(question, typed), seconds, sure);
            NamedAnswer? one = list.Named.FirstOrDefault();
            return new AnswerResult
            {
                Verdict = list.Right ? (list.Mark == AnswerMark.Right ? AnswerVerdict.Right : AnswerVerdict.RightWithSlip) : list.Mark == AnswerMark.Close ? AnswerVerdict.SpeltWrong : AnswerVerdict.Wrong,
                SpeltAs = one?.SpeltAs ?? "", Slips = one is { SpeltAs.Length: > 0 } ? 1 : 0,
            };
        }
        AnswerResult result = AnswerMatcher.Judge(typed, question.RightId, names, _options?.Spelling ?? Spelling.Close, question.SideWanted);
        // A paired bone's side asked apart from its name: the name can be right and the side not.
        // (The matcher gives a side's verdict only when the name itself passed the spelling setting.)
        bool sideOnly = question.SideAsked && result.Verdict is AnswerVerdict.SideMissing or AnswerVerdict.WrongSide;
        bool nameRight = result.Accepted || sideOnly;
        Settle(question, result.Accepted, new Detail
        {
            Given = typed.Trim(), Entry = result.Verdict == AnswerVerdict.OtherName ? result.Other?.Id ?? "" : "",
            SideGiven = result.SideGiven, Seconds = seconds, Sure = sure, Verdict = result.Verdict, Advice = result.Advice,
            Slip = nameRight && result.Slips > 0,
            Mark = result.Verdict == AnswerVerdict.Right ? AnswerMark.Right
                : result.Verdict is AnswerVerdict.RightWithSlip or AnswerVerdict.SpeltWrong or AnswerVerdict.SideMissing or AnswerVerdict.WrongSide ? AnswerMark.Close
                : AnswerMark.Wrong,
            NameRight = nameRight, SideRight = !sideOnly,
        });
        return result;
    }

    /// <summary>
    /// Answer a find question by a click: <paramref name="distance"/> from the
    /// nearest of the features (<see cref="StudyHit.Distance"/>), in the
    /// scan's units, judged against the question's tolerance for a scan of
    /// <paramref name="modelRadius"/>. A miss within twice the distance allowed is close.
    /// </summary>
    public bool AnswerSpot(double distance, double modelRadius, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered) return false;
        double allowed = modelRadius * question.Tolerance;
        double off = allowed > 0 ? distance / allowed : double.PositiveInfinity;
        bool right = distance <= allowed;
        Settle(question, right, new Detail
        {
            Seconds = seconds, Sure = sure, Off = off,
            Mark = right ? AnswerMark.Right : off <= 2 ? AnswerMark.Close : AnswerMark.Wrong,
            NameRight = right, SideRight = true,
            Advice = right ? "" : off <= 2 ? "Close, but not on it." : "",
        });
        return right;
    }

    /// <summary>
    /// Answer "put it in position": <paramref name="degrees"/> from its place
    /// (<see cref="StudyOrient.Off"/>), judged against the question's figures
    /// for right and close.
    /// </summary>
    public AnswerMark AnswerOrient(double degrees, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered) return AnswerMark.Wrong;
        OrientTask task = question.Orient ?? new OrientTask();
        AnswerMark mark = StudyOrient.Mark(degrees, task);
        Settle(question, mark == AnswerMark.Right, new Detail
        {
            Seconds = seconds, Sure = sure, Degrees = degrees, Mark = mark, NameRight = mark == AnswerMark.Right, SideRight = true,
            Advice = StudyOrient.Words(mark, degrees, task),
        });
        return mark;
    }

    /// <summary>
    /// Answer "trace it": the share of the right line that lies near the
    /// person's (<see cref="StudyTrace.Judge"/>), against the question's
    /// figures. <paramref name="advice"/>: what the app says of the line (the figure in the scan's units, where it stopped short).
    /// </summary>
    public AnswerMark AnswerTrace(double share, string advice = "", double seconds = 0, Sureness? sure = null) =>
        AnswerShare(QuestionKind.TraceFeature, share, advice, seconds, sure);

    /// <summary>Answer "paint it": the overlap of the person's paint with the right area (<see cref="StudyPaint.Overlap(SurfaceGraph, IReadOnlyCollection{int}, IReadOnlyCollection{int})"/>), against the question's figures.</summary>
    public AnswerMark AnswerPaint(double overlap, string advice = "", double seconds = 0, Sureness? sure = null) =>
        AnswerShare(QuestionKind.PaintFeature, overlap, advice, seconds, sure);

    private AnswerMark AnswerShare(QuestionKind kind, double share, string advice, double seconds, Sureness? sure)
    {
        if (Current is not { } question || Answered) return AnswerMark.Wrong;
        bool trace = kind == QuestionKind.TraceFeature;
        double rightFrom = question.RightFrom > 0 ? question.RightFrom : trace ? StudyTrace.RightFrom : StudyPaint.From(Nearness.Normal).Right;
        double closeFrom = question.CloseFrom > 0 ? question.CloseFrom : trace ? StudyTrace.CloseFrom : StudyPaint.From(Nearness.Normal).Close;
        share = double.IsNaN(share) ? 0 : Math.Clamp(share, 0, 1);
        AnswerMark mark = share >= rightFrom ? AnswerMark.Right : share >= closeFrom ? AnswerMark.Close : AnswerMark.Wrong;
        Settle(question, mark == AnswerMark.Right, new Detail
        {
            Seconds = seconds, Sure = sure, Share = share, Mark = mark, NameRight = mark == AnswerMark.Right, SideRight = true,
            Advice = advice.Length > 0 ? advice : trace ? "" : StudyPaint.Words(mark, share),
        });
        return mark;
    }

    /// <summary>
    /// Answer "label the bone": each pin as judged (<see cref="StudyLabel"/>).
    /// The question counts once, right when every pin is; each pin keeps its
    /// own result under its own key, so that one missed comes back by itself.
    /// Pins not answered count as missed.
    /// </summary>
    public AnswerMark AnswerLabels(IReadOnlyList<PinAnswer> pins, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered) return AnswerMark.Wrong;
        List<PinAnswer> every = question.Pins.Select(pin => pins.FirstOrDefault(a => a.Number == pin.Number)
            ?? new PinAnswer { Number = pin.Number, Mark = AnswerMark.Wrong, Advice = "Left without a name." }).ToList();
        AnswerMark mark = StudyLabel.MarkOf(every);
        Settle(question, mark == AnswerMark.Right, new Detail
        {
            Seconds = seconds, Sure = sure, Mark = mark, NameRight = mark == AnswerMark.Right, SideRight = true, Pins = every,
            Advice = StudyLabel.Words(every),
        });
        return mark;
    }

    /// <summary>
    /// Answer a question beyond names by typing its names, one by one
    /// (S7-ask): right only when every right one is named and none that
    /// does not belong; each name judged as one name is, with the session's
    /// spelling setting (<see cref="StudyFacts.JudgeTyped"/>).
    /// </summary>
    public ListVerdict AnswerList(IReadOnlyList<string> typed, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered || !question.FromFacts) return new ListVerdict { Mark = AnswerMark.Wrong };
        return SettleList(question, StudyFacts.JudgeTyped(question, typed, _options?.Spelling ?? Spelling.Close), seconds, sure);
    }

    /// <summary>Answer a question beyond names from its choices: every right one ticked, and nothing else.</summary>
    public ListVerdict AnswerTicked(IReadOnlyList<int> ticked, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered || !question.FromFacts) return new ListVerdict { Mark = AnswerMark.Wrong };
        return SettleList(question, StudyFacts.JudgeTicked(question, ticked), seconds, sure);
    }

    /// <summary>Answer a question beyond names from every name: every right one chosen, and nothing else.</summary>
    public ListVerdict AnswerChosen(IReadOnlyList<string> entryIds, double seconds = 0, Sureness? sure = null)
    {
        if (Current is not { } question || Answered || !question.FromFacts) return new ListVerdict { Mark = AnswerMark.Wrong };
        return SettleList(question, StudyFacts.JudgeChosen(question, entryIds), seconds, sure);
    }

    private ListVerdict SettleList(Question question, ListVerdict verdict, double seconds, Sureness? sure)
    {
        LastChoice = -1;
        Settle(question, verdict.Right, new Detail
        {
            Given = string.Join(", ", verdict.Named.Select(n => n.Given)), Seconds = seconds, Sure = sure, Mark = verdict.Mark,
            NameRight = verdict.Right, SideRight = true, Advice = verdict.Advice,
            Slip = verdict.Right && verdict.Named.Any(n => n.Mark == AnswerMark.Close),
            Named = verdict.Named, MissedNames = verdict.Missed, NotBelonging = verdict.NotBelonging,
        });
        return verdict;
    }

    /// <summary>Answer a find question: whether the spot chosen on the bone was on the feature.</summary>
    public bool AnswerFound(bool found)
    {
        if (Current is not { } question || Answered) return false;
        LastChoice = -1;
        Settle(question, found, new Detail { Mark = found ? AnswerMark.Right : AnswerMark.Wrong, NameRight = found, SideRight = true });
        return found;
    }

    /// <summary>"I don't know": counts as a miss and shows the answer.</summary>
    public void GiveUp()
    {
        if (Current is not { } question || Answered) return;
        LastChoice = -1;
        Settle(question, false, new Detail { Mark = AnswerMark.Wrong, GaveUp = true });
    }

    /// <summary>The time for the question ran out (<see cref="StudyOptions.SecondsPerQuestion"/>): a miss.</summary>
    public void TimeRanOut()
    {
        if (Current is not { } question || Answered) return;
        LastChoice = -1;
        Settle(question, false, new Detail { Mark = AnswerMark.Wrong, TimedOut = true, Seconds = _options?.SecondsPerQuestion ?? 0, Advice = "The time ran out." });
    }

    /// <summary>Answer with a rating worked out by whoever shows the question (a typed answer's slip, a hint, the time taken, how sure: <see cref="StudyRating"/>).</summary>
    public bool AnswerRated(bool right, Rating rating)
    {
        if (Current is not { } question || Answered) return false;
        LastChoice = -1;
        Settle(question, right, new Detail { Mark = right ? AnswerMark.Right : AnswerMark.Wrong, NameRight = right, SideRight = true, Rating = rating });
        return right;
    }

    /// <summary>
    /// Skip the question on show: it moves to the end, to be answered later.
    /// False when skipping is not allowed, the question is answered, or
    /// nothing comes after it.
    /// </summary>
    public bool Skip()
    {
        if (_options is { AllowSkip: false } || Current is not { } question || Answered || Index >= _questions.Count - 1) return false;
        _questions.RemoveAt(Index);
        _questions.Add(question);
        HintUsed = false;
        Look = 1;
        return true;
    }

    /// <summary>Whether a timed session's time is up after so many minutes.</summary>
    public bool TimeIsUp(double minutes) => _options is { Minutes: > 0 } options && minutes >= options.Minutes;

    /// <summary>End the session now (its time is up, or the person ends it): what was not answered is not counted.</summary>
    public void EndNow()
    {
        if (Current != null && !Answered) _questions.RemoveRange(Index, _questions.Count - Index);
        else if (Current != null) _questions.RemoveRange(Index + 1, _questions.Count - Index - 1);
        Index = _questions.Count;
        Answered = false;
    }

    private sealed class Detail
    {
        public string Given = "";
        public int Choice = -1;
        public Side? SideGiven;
        public double Seconds;
        public Sureness? Sure;
        public AnswerVerdict? Verdict;
        public string Advice = "";
        public AnswerMark Mark;
        public double Off = double.NaN;
        public double Degrees = double.NaN, Share = double.NaN;
        public IReadOnlyList<PinAnswer> Pins = Array.Empty<PinAnswer>();
        public bool Slip, GaveUp, TimedOut;
        /// <summary>The entry chosen from every name, or named instead by a typed answer.</summary>
        public string Entry = "";
        /// <summary>The name (or the spot) was right, and the side, where it is asked apart from the name.</summary>
        public bool NameRight, SideRight;
        /// <summary>A rating given from outside.</summary>
        public Rating? Rating;
        /// <summary>For a question beyond names: the names given, as judged; the right ones missed; those that do not belong.</summary>
        public IReadOnlyList<NamedAnswer> Named = Array.Empty<NamedAnswer>();
        public IReadOnlyList<string> MissedNames = Array.Empty<string>(), NotBelonging = Array.Empty<string>();
    }

    private void Settle(Question question, bool right, Detail detail)
    {
        Answered = true;
        LastRight = right;
        bool counted = !question.Repeat;
        if (counted)
        {
            Asked++;
            if (right) Right++;
            else _missed.Add(question);
        }
        // Turning, tracing, painting and labelling take the time they take: how long says nothing of how well it is known.
        bool paced = question.Kind is not (QuestionKind.OrientBone or QuestionKind.TraceFeature or QuestionKind.PaintFeature or QuestionKind.LabelBone);
        bool slow = paced && detail.Seconds > 0 && detail.Seconds >= StudyRating.SlowSeconds(question.Mode);
        bool quick = paced && detail.Seconds > 0 && detail.Seconds <= StudyRating.QuickSeconds(question.Mode);
        Rating rating = detail.Rating ?? StudyRating.Of(right, detail.Slip || HintUsed || slow, quick, detail.Sure);
        // A mystery bone: right at any look is right; the look decides how soon it comes back (never better than a slip, a hint or a guess allows).
        bool mystery = question.Kind == QuestionKind.MysteryBone && question.Looks.Count > 0;
        if (mystery && right && detail.Rating == null && rating != Rating.Hard) rating = StudyMystery.RatingAt(Look, question.Looks.Count);
        // A wrong bone named in a bone question is a mix-up (L-16): counted with the results (not in practice, not a paper's second part, not a question asked again).
        string named = StudyMixUps.IsBoneQuestion(question.Kind) && !detail.NameRight && !detail.GaveUp && !detail.TimedOut
            ? StudyMixUps.BoneNamed(detail.Entry, detail.Given, BoneNames) : "";
        if (named == question.RightId) named = "";
        int before = 0;
        if (named.Length > 0 && _progress != null && counted && question.StationPart != 2)
            before = _progress.MixUpMade(named, question.RightId, _day) - 1;
        else if (named.Length > 0 && _progress != null) before = StudyMixUps.Times(_progress, named, question.RightId);
        _answers.Add(new StudyAnswer
        {
            Question = question, Given = detail.Given, Choice = detail.Choice, SideGiven = detail.SideGiven, Right = right, Mark = detail.Mark,
            Rating = rating, Verdict = detail.Verdict, Advice = detail.Advice, Off = detail.Off, Seconds = detail.Seconds, HintUsed = HintUsed,
            Sure = detail.Sure, GaveUp = detail.GaveUp, TimedOut = detail.TimedOut,
            Degrees = detail.Degrees, Share = detail.Share, Pins = detail.Pins, Look = mystery ? Look : 0,
            BoneNamed = named, MixUpBefore = Math.Max(0, before),
            Named = detail.Named, MissedNames = detail.MissedNames, NotBelonging = detail.NotBelonging,
        });

        // A paper's second part written by its maker is the paper's own question: marked on its sheet, not kept in results.
        // One asked from the collection's facts is known by its landmark and kind, as in a session, and kept so.
        if (counted && _progress != null && (question.StationPart != 2 || question.FromFacts))
        {
            // The side asked with a bone's name is known apart from the name: each is kept under its own key.
            bool split = question.SideAsked && question.Kind == QuestionKind.NameBone;
            Rating nameRating = split ? detail.Rating ?? StudyRating.Of(detail.NameRight, detail.Slip || HintUsed || slow, quick, detail.Sure) : rating;
            Keep(question.Key, nameRating, split ? detail.NameRight : right, question.SpecimenId, question.Thing.Length > 0 ? question.Thing : question.Answer);
            if (split) Keep("side:" + StudyKeys.WithoutSide(question.BoneId), detail.SideRight ? Rating.Good : Rating.Again, detail.SideRight, question.SpecimenId, question.Answer + ": its side");
            // A labelled bone: each pin keeps its own result (a name accepted with a slip is hard, as elsewhere).
            foreach (PinAnswer pin in detail.Pins)
            {
                if (question.Pins.FirstOrDefault(p => p.Number == pin.Number) is not { Key.Length: > 0 } asked) continue;
                Keep(asked.Key, !pin.Right ? Rating.Again : pin.Mark == AnswerMark.Close || HintUsed ? Rating.Hard : Rating.Good, pin.Right, question.SpecimenId, asked.Name + ": labelled");
            }
            // On Climb: right goes up a rung, a miss comes down one.
            if (question.Climbs && question.Rung >= 0)
                _progress.Climb(question.Key, question.Rung, StudyClimb.After(question.Rung, split ? detail.NameRight : right, question.RungFloor));
            _progress.CountAnswer(_day);
        }

        // A miss comes back a few questions later, to be learnt in the same sitting (not in an exam).
        if (!right && !question.Repeat && _options is { AskMissedAgain: true, AnswersAtEnd: false })
            _questions.Insert(Math.Min(Index + 1 + AgainAfter, _questions.Count), question.AsRepeat());

    }

    private void Keep(string key, Rating rating, bool right, string scan, string name)
    {
        // With a day, the answer also moves the thing's memory on for review spread over days (L-04).
        if (_day.Length > 0) _progress!.Review(key, rating, _day, scan, _scheduler, _settings.ExamDate, name);
        else _progress!.Record(key, right, _day, scan, name);
    }

    /// <summary>Answers marked close among the first answers (not those asked again).</summary>
    public int Close => _answers.Count(a => !a.Repeat && a.Mark == AnswerMark.Close);

    /// <summary>
    /// The session's record, for "Last session" and the results: its name,
    /// day and time, how many were asked, right and close, and how long it
    /// took. Kept with the results when they are counted (not in practice);
    /// returned either way.
    /// </summary>
    public SessionRecord Finish(string name, string at, double minutes)
    {
        SessionRecord record = new()
        {
            Day = _day, At = at, Name = name.Trim(), Asked = Asked, Right = Right, Close = Close,
            Minutes = Math.Round(Math.Max(0, minutes), 1), Review = _options?.Review == true, Exam = _options?.AnswersAtEnd == true,
            Paper = _questions.Any(q => q.Station > 0),
        };
        if (_progress != null && Asked > 0) _progress.EndSession(record);
        return record;
    }

    /// <summary>Take the question on show out of the session without counting it: it turned out that it cannot be shown.</summary>
    public void Drop()
    {
        if (Current == null || Answered) return;
        _questions.RemoveAt(Index);
        Look = 1;
    }

    /// <summary>Move to the next question. False when there are no more.</summary>
    public bool Next()
    {
        if (IsOver) return false;
        Index++;
        Answered = false;
        LastChoice = -1;
        HintUsed = false;
        Look = 1;
        return !IsOver;
    }
}

/// <summary>Judges whether a spot chosen on a bone is on a feature.</summary>
public static class StudyHit
{
    /// <summary>How near counts as on the feature, as a share of the model's size (half the diagonal of its bounds).</summary>
    public const double ToleranceShare = 0.08;

    public static double Tolerance(double modelRadius) => modelRadius * ToleranceShare;

    /// <summary>
    /// How far a spot is from a feature, in the model's units, in a straight
    /// line: zero on the feature. Infinite when it cannot be judged (painted
    /// surface without the scan's surface, or paint made on another version of the scan).
    /// </summary>
    public static double Distance(Annotation feature, double[] point, SurfaceGraph? surface = null)
    {
        switch (feature.Kind)
        {
            case AnnotationKind.Line:
            {
                List<double[]> path = feature.Path.Count >= 2 ? feature.Path
                    : feature.Stop.Length == 3 ? new List<double[]> { feature.Start, feature.Stop } : new List<double[]> { feature.Start, feature.Start };
                double best = double.PositiveInfinity;
                for (int i = 0; i + 1 < path.Count; i++) best = Math.Min(best, ToSegment(point, path[i], path[i + 1]));
                return best;
            }
            case AnnotationKind.Area:
            {
                double radius = feature.Radius > 0 ? feature.Radius : feature.Stop.Length == 3 ? Measure.Distance(feature.Start, feature.Stop) : 0;
                return Math.Max(0, Measure.Distance(point, feature.Start) - radius);
            }
            case AnnotationKind.Brush:
            {
                if (surface == null || feature.PaintedOf != surface.PointCount) return double.PositiveInfinity;
                HashSet<int> painted = Measure.FromRuns(feature.Painted, surface.PointCount);
                if (painted.Count == 0) return double.PositiveInfinity;
                int nearest = surface.NearestPoint(point[0], point[1], point[2]);
                if (nearest >= 0 && painted.Contains(nearest)) return 0;
                double best = double.PositiveInfinity;
                foreach (int index in painted) best = Math.Min(best, Measure.Distance(point, surface.PositionOf(index)));
                return best;
            }
            default:
                return Measure.Distance(point, feature.Start);
        }
    }

    /// <summary>Whether a brush feature's paint belongs to this version of the scan's surface, so that it can be shown and judged.</summary>
    public static bool CanBeShown(Annotation feature, SurfaceGraph? surface) =>
        feature.Kind != AnnotationKind.Brush || (surface != null && feature.PaintedOf == surface.PointCount && feature.Painted.Count > 0);

    /// <summary>True when the spot is on, or near enough to, any of the features.</summary>
    public static bool IsHit(IEnumerable<Annotation> features, double[] point, double modelRadius, SurfaceGraph? surface = null) =>
        features.Any(f => Distance(f, point, surface) <= Tolerance(modelRadius));

    private static double ToSegment(double[] p, double[] a, double[] b)
    {
        double abx = b[0] - a[0], aby = b[1] - a[1], abz = b[2] - a[2];
        double lengthSquared = abx * abx + aby * aby + abz * abz;
        double t = lengthSquared < 1e-18 ? 0 : ((p[0] - a[0]) * abx + (p[1] - a[1]) * aby + (p[2] - a[2]) * abz) / lengthSquared;
        t = Math.Clamp(t, 0, 1);
        double x = a[0] + abx * t - p[0], y = a[1] + aby * t - p[1], z = a[2] + abz * t - p[2];
        return Math.Sqrt(x * x + y * y + z * z);
    }
}
