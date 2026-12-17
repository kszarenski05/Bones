// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Core.Study;

/// <summary>Which scans a session draws on.</summary>
public enum ScanSource
{
    /// <summary>The collection's scans, which ship with the app.</summary>
    Collection,
    /// <summary>The person's own scans, from their model folders.</summary>
    Own,
    Both,
}

/// <summary>How each scan is first shown.</summary>
public enum StartView
{
    /// <summary>As the scan opens (its starting view).</summary>
    Start,
    /// <summary>From one of its named views (anterior, superior …), chosen at random; a scan not set up starts as it opens.</summary>
    NamedView,
    /// <summary>From any angle at all.</summary>
    AnyAngle,
}

/// <summary>Whether the person may turn the scan during a question.</summary>
public enum Turning { Free, Fixed }

/// <summary>How the scan's surface is drawn during a question.</summary>
public enum SurfaceLook
{
    /// <summary>With the scan's own colours, as scanned.</summary>
    AsScanned,
    /// <summary>Plain bone, so that ink, labels or stains on a specimen give nothing away.</summary>
    Plain,
}

/// <summary>What a hint gives, when the person asks for one.</summary>
public enum HintKind
{
    Off,
    /// <summary>The region the bone is in ("Lower limb").</summary>
    Region,
    /// <summary>The first letter of the answer.</summary>
    FirstLetter,
}

/// <summary>The order questions come in.</summary>
public enum SessionOrder
{
    /// <summary>Mixed: what has not been met first, then what is most often missed, the chosen ones mixed.</summary>
    Mixed,
    /// <summary>Region by region, in the skeleton's order.</summary>
    ByRegion,
    /// <summary>Weak spots first: what is due, then what is least likely to be remembered.</summary>
    WeakFirst,
    /// <summary>
    /// My mix-ups (L-16): the bones the person takes for each other, each
    /// pair asked back to back, most often first. The ready-made session's
    /// order; not one of the planner's choices.
    /// </summary>
    MixUps,
}

/// <summary>A kind of question as chosen in the planner: on or off, and how it is answered. Each kind reads only what applies to it.</summary>
public sealed class KindChoice
{
    public bool On { get; set; }
    public AnswerMode Answer { get; set; }
    /// <summary>For names: English, Latin or either.</summary>
    public NameForms Names { get; set; } = NameForms.English;
    /// <summary>For "which bone": whether the side is part of the answer.</summary>
    public SideAsked Side { get; set; } = SideAsked.No;
    /// <summary>For "find it": how near a click must be.</summary>
    public Nearness Near { get; set; } = Nearness.Normal;
    /// <summary>For "part of a bone": how close the view is.</summary>
    public PartCloseness Shown { get; set; } = PartCloseness.CloseUp;
    /// <summary>For "a section": which way it is cut.</summary>
    public CutWay Cut { get; set; } = CutWay.Across;
    /// <summary>For "put it in position": anatomical position, a named surface, or either.</summary>
    public OrientAsk Asked { get; set; } = OrientAsk.Position;
    /// <summary>For "label the bone": the most pins on one scan (4, 6 or 8).</summary>
    public int Pins { get; set; } = 8;
    /// <summary>For the mystery bone: how many looks, from very close to the whole bone (3 or 4).</summary>
    public int Looks { get; set; } = 4;
    /// <summary>For a piece (PC-3): the way the scan is cut (<see cref="Bones.Core.Pieces.PieceWay"/>: across its length; any way comes later).</summary>
    public string PieceCut { get; set; } = Bones.Core.Pieces.PieceWay.AcrossLength;
    /// <summary>For a piece (PC-3): how many pieces the scan is cut into (2 to 8).</summary>
    public int PieceCount { get; set; } = StudyViews.PiecesAtFirst;
    /// <summary>How the kind was answered before "Climb for all" was pressed, so that "As set for each kind" can put it back.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AnswerMode? Before { get; set; }

    public KindChoice Copy() => (KindChoice)MemberwiseClone();
}

/// <summary>
/// Every choice of the planner (S1's "Plan a session", D-205 and D-208):
/// what to study, what to ask and how each kind is answered, how it is
/// shown, how it runs; and the session-level choices of the study plan
/// (spelling, how sure, a Review session). Saved with a session's name in
/// <see cref="StudySessionsFile"/>. Choices that belong to the person rather
/// than a session (how much to remember, new per day, the exam date, the
/// daily goal, the study log) are <see cref="StudySettings"/>.
/// </summary>
public sealed class StudyOptions
{
    // ---- 1. What to study.
    public ScanSource Source { get; set; } = ScanSource.Both;
    /// <summary>Groups or bones ticked in the skeleton's outline. Empty: the whole skeleton (and the teeth).</summary>
    public List<string> Regions { get; set; } = new();
    /// <summary>Groups or bones unticked inside a ticked one, at any level (the nearest tick decides).</summary>
    public List<string> LeftOut { get; set; } = new();
    /// <summary>Study sets ticked (the pack's groups under "sets"): their bones are studied as well as the outline's.</summary>
    public List<string> Sets { get; set; } = new();
    /// <summary>The person's bookmark folders ticked: their scans are studied as well as the outline's.</summary>
    public List<string> BookmarkFolders { get; set; } = new();
    /// <summary>Only scans rated at least this many stars; 0 for any.</summary>
    public int LeastRating { get; set; }
    /// <summary>Only scans with any of these colour codes on them; empty for any.</summary>
    public List<string> Codes { get; set; } = new();
    /// <summary>Leave out what I always get right (asked at least <see cref="StudyProgress.AlwaysRightAfter"/> times, never missed).</summary>
    public bool LeaveOutAlwaysRight { get; set; }
    /// <summary>Scans whose side is unconfirmed are used for the bone and its features (never its side); off, they are left out.</summary>
    public bool UnconfirmedSides { get; set; } = true;

    // ---- 2. What to ask, and how to answer.
    /// <summary>Each kind's choice, by the kind's id (<see cref="StudyKinds"/>). Kinds not here start as <see cref="StudyKind.OnAtFirst"/>.</summary>
    public Dictionary<string, KindChoice> Kinds { get; set; } = new();
    /// <summary>How far a typed answer may be from the right spelling (D-210); a slip is always pointed out.</summary>
    public Spelling Spelling { get; set; } = Spelling.Close;
    /// <summary>Ask how sure after each answer: Sure, Think so, Guess (L-14; off at first).</summary>
    public bool AskSure { get; set; }
    /// <summary>Whose facts the questions beyond names are asked from (S7-plan): both, as a session starts.</summary>
    public FactsFrom FactsFrom { get; set; } = FactsFrom.Both;

    // ---- 3. How it is shown.
    public StartView Start { get; set; } = StartView.Start;
    public Turning Turning { get; set; } = Turning.Free;
    public SurfaceLook Surface { get; set; } = SurfaceLook.AsScanned;
    public HintKind Hints { get; set; } = HintKind.Off;

    // ---- 4. How it runs.
    public SessionOrder Order { get; set; } = SessionOrder.Mixed;
    /// <summary>How many questions to ask; zero asks every one there is (or as many as <see cref="Minutes"/> allows).</summary>
    public int Length { get; set; } = 10;
    /// <summary>A time for the whole session in minutes; zero for none.</summary>
    public int Minutes { get; set; }
    /// <summary>A time limit per question in seconds; zero for none. When it runs out the question counts as missed.</summary>
    public int SecondsPerQuestion { get; set; }
    /// <summary>Answers at the end (an exam): nothing is marked until the session is over.</summary>
    public bool AnswersAtEnd { get; set; }
    /// <summary>A question missed is asked again later in the same session (not in an exam).</summary>
    public bool AskMissedAgain { get; set; } = true;
    public bool AllowSkip { get; set; } = true;
    /// <summary>A feature's note is shown once its question has been answered.</summary>
    public bool ShowNotes { get; set; } = true;
    /// <summary>Off: practice, nothing kept.</summary>
    public bool CountResults { get; set; } = true;
    /// <summary>A Review session (L-04): what is due first, then new things up to the day's limit.</summary>
    public bool Review { get; set; }

    /// <summary>The choice for a kind, filled from its defaults when not chosen yet. A kind that answers like another (a part, a section) takes that kind's answer, names and side.</summary>
    public KindChoice Choice(string kindId)
    {
        if (!Kinds.TryGetValue(kindId, out KindChoice? choice) || choice == null) Kinds[kindId] = choice = DefaultChoice(kindId);
        return choice;
    }

    /// <summary>How a kind is answered, with its answer settings taken from the kind it answers like.</summary>
    public KindChoice AnswerChoice(string kindId)
    {
        KindChoice own = Choice(kindId);
        if (StudyKinds.ById(kindId) is { AnswersLike.Length: > 0 } kind)
        {
            KindChoice like = Choice(kind.AnswersLike);
            KindChoice merged = own.Copy();
            merged.Answer = like.Answer;
            merged.Names = like.Names;
            merged.Side = like.Side;
            return merged;
        }
        return own;
    }

    /// <summary>A kind's choice as a new session has it.</summary>
    public static KindChoice DefaultChoice(string kindId)
    {
        StudyKind? kind = StudyKinds.ById(kindId);
        return new KindChoice
        {
            On = kind?.OnAtFirst ?? false,
            Answer = kind?.Modes.FirstOrDefault() ?? AnswerMode.Choices,
        };
    }

    public bool IsOn(string kindId) => Choice(kindId).On;

    // ---- Climb for the whole session (S3, D-250): one press sets every kind answered by a name to Climb; each can then be set by itself.
    /// <summary>Whether every kind that can climb is answered on Climb ("Climb for all"); otherwise the kinds are as set for each.</summary>
    [JsonIgnore]
    public bool ClimbForAll
    {
        get => StudyKinds.All.Where(k => k.CanClimb).All(k => Choice(k.Id).Answer == AnswerMode.Climb);
        set
        {
            foreach (StudyKind kind in StudyKinds.All.Where(k => k.CanClimb))
            {
                KindChoice choice = Choice(kind.Id);
                if (value)
                {
                    if (choice.Answer != AnswerMode.Climb) choice.Before = choice.Answer;
                    choice.Answer = AnswerMode.Climb;
                }
                else if (choice.Answer == AnswerMode.Climb)
                {
                    // Back to how each was answered before; a kind that was never set otherwise, to its first way.
                    choice.Answer = choice.Before is { } before && before != AnswerMode.Climb && kind.Modes.Contains(before) ? before : kind.Modes[0];
                    choice.Before = null;
                }
            }
        }
    }

    public bool Asks(QuestionKind kind) => IsOn(StudyKinds.IdOf(kind));

    // ---- Shorthands for the four first kinds and a single region (kept out of saved files).
    [JsonIgnore] public bool NameBones { get => IsOn(StudyKinds.Bone); set => Choice(StudyKinds.Bone).On = value; }
    [JsonIgnore] public bool Sides { get => IsOn(StudyKinds.Side); set => Choice(StudyKinds.Side).On = value; }
    [JsonIgnore] public bool NameFeatures { get => IsOn(StudyKinds.Feature); set => Choice(StudyKinds.Feature).On = value; }
    [JsonIgnore] public bool FindFeatures { get => IsOn(StudyKinds.Find); set => Choice(StudyKinds.Find).On = value; }
    [JsonIgnore] public bool PartsOfBones { get => IsOn(StudyKinds.Part); set => Choice(StudyKinds.Part).On = value; }
    [JsonIgnore] public bool Sections { get => IsOn(StudyKinds.Section); set => Choice(StudyKinds.Section).On = value; }
    [JsonIgnore] public bool Pieces { get => IsOn(StudyKinds.Piece); set => Choice(StudyKinds.Piece).On = value; }
    [JsonIgnore] public bool Orients { get => IsOn(StudyKinds.Orient); set => Choice(StudyKinds.Orient).On = value; }
    [JsonIgnore] public bool Traces { get => IsOn(StudyKinds.Trace); set => Choice(StudyKinds.Trace).On = value; }
    [JsonIgnore] public bool Paints { get => IsOn(StudyKinds.Paint); set => Choice(StudyKinds.Paint).On = value; }
    [JsonIgnore] public bool Labels { get => IsOn(StudyKinds.Label); set => Choice(StudyKinds.Label).On = value; }
    [JsonIgnore] public bool Mysteries { get => IsOn(StudyKinds.Mystery); set => Choice(StudyKinds.Mystery).On = value; }

    /// <summary>One region to study: a group's or bone's id, or empty for everything.</summary>
    [JsonIgnore]
    public string GroupId
    {
        get => Regions.Count == 1 ? Regions[0] : "";
        set => Regions = value.Length == 0 ? new List<string>() : new List<string> { value };
    }

    // ---- Kept and read.
    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>A copy that shares nothing with this one.</summary>
    public StudyOptions Copy() => FromText(ToText());

    public string ToText()
    {
        Tidy();
        return JsonSerializer.Serialize(this, Json).Replace("\r\n", "\n");
    }

    public static StudyOptions FromText(string text)
    {
        StudyOptions options = JsonSerializer.Deserialize<StudyOptions>(text, Json) ?? new StudyOptions();
        options.Tidy();
        return options;
    }

    /// <summary>Put right what a file may hold amiss: empty lists, numbers out of range, every known kind present. Kinds not known to this version are kept as they are.</summary>
    public void Tidy()
    {
        Regions = Clean(Regions);
        LeftOut = Clean(LeftOut);
        Sets = Clean(Sets);
        BookmarkFolders = Clean(BookmarkFolders);
        Codes = Clean(Codes);
        Kinds ??= new Dictionary<string, KindChoice>();
        foreach (string id in Kinds.Where(k => k.Value == null).Select(k => k.Key).ToList()) Kinds.Remove(id);
        // Saved with "Climb for all" before a kind that can climb was added (the kinds beyond names, Stage 10): the kind joins it, so that the session stays on Climb for all.
        List<StudyKind> climbing = StudyKinds.All.Where(k => k.CanClimb).ToList();
        bool allClimbed = climbing.Any(k => Kinds.ContainsKey(k.Id)) && climbing.Where(k => Kinds.ContainsKey(k.Id)).All(k => Kinds[k.Id].Answer == AnswerMode.Climb);
        if (allClimbed)
            foreach (StudyKind kind in climbing.Where(k => !Kinds.ContainsKey(k.Id))) Choice(kind.Id).Answer = AnswerMode.Climb;
        if (!Enum.IsDefined(FactsFrom)) FactsFrom = FactsFrom.Both;
        foreach (StudyKind kind in StudyKinds.All)
        {
            KindChoice choice = Choice(kind.Id);
            if (!kind.Modes.Contains(choice.Answer)) choice.Answer = kind.Modes[0];
            if (choice.Before is { } before && !kind.Modes.Contains(before)) choice.Before = null;
            choice.Pins = choice.Pins <= 4 ? 4 : choice.Pins <= 6 ? 6 : 8;
            choice.Looks = choice.Looks <= 3 ? 3 : 4;
            if (!Bones.Core.Pieces.PieceWay.IsKnown(choice.PieceCut)) choice.PieceCut = Bones.Core.Pieces.PieceWay.AcrossLength;
            choice.PieceCount = Math.Clamp(choice.PieceCount, Bones.Core.Pieces.PieceRecipe.FewestPieces, Bones.Core.Pieces.PieceRecipe.MostPieces);
        }
        LeastRating = Math.Clamp(LeastRating, 0, ScanMarks.MostStars);
        Length = Math.Max(0, Length);
        Minutes = Math.Clamp(Minutes, 0, 24 * 60);
        SecondsPerQuestion = Math.Clamp(SecondsPerQuestion, 0, 60 * 60);
    }

    private static List<string> Clean(List<string>? list) =>
        (list ?? new List<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.Ordinal).ToList();
}

/// <summary>Whether names are said aloud (L-71).</summary>
public enum SayNames
{
    /// <summary>No speaker buttons, nothing said.</summary>
    Off,
    /// <summary>A speaker button beside a name; nothing is said until one is pressed.</summary>
    OnPress,
    /// <summary>The speaker buttons, and a name is also said by itself: each step of Learn this bone and of a tour, and the right answer once a question is answered.</summary>
    Themselves,
}

/// <summary>How fast the voice speaks.</summary>
public enum VoicePace { Slower, Normal, Faster }

/// <summary>When the bone rocks by itself (L-40).</summary>
public enum RockWhen
{
    Off,
    /// <summary>While Learn this bone or a tour is on.</summary>
    Learning,
    /// <summary>While learning, and while an answer is shown in a session.</summary>
    LearningAndAnswers,
}

/// <summary>
/// The person's own study settings, the same for every session, kept on
/// their computer with their saved sessions (L-04, L-61, L-63, L-71, L-40).
/// </summary>
public sealed class StudySettings
{
    /// <summary>How likely they want to be to remember a thing when it comes back: 90 % unless they choose otherwise.</summary>
    public double Retention { get; set; } = 0.9;
    /// <summary>How many things never met a Review session brings in on one day.</summary>
    public int NewPerDay { get; set; } = 20;
    /// <summary>An exam's day, as yyyy-mm-dd, or empty: reviews are brought forward so that everything is met again before it.</summary>
    public string ExamDate { get; set; } = "";
    /// <summary>Answers a day to count as a day kept, for the streak; zero for no goal (any answer keeps the day).</summary>
    public int DailyGoal { get; set; }
    /// <summary>Write every answer to a study log on this computer (L-63). Off until the person switches it on.</summary>
    public bool StudyLog { get; set; }
    /// <summary>Whether names are said aloud (L-71): a speaker beside a name and nothing said until it is pressed, as Bones starts (S4, D-255).</summary>
    public SayNames SayNames { get; set; } = SayNames.OnPress;
    /// <summary>The voice names are said with, as the computer names it; empty for the computer's own first voice.</summary>
    public string Voice { get; set; } = "";
    /// <summary>How fast the voice speaks.</summary>
    public VoicePace VoicePace { get; set; } = VoicePace.Normal;
    /// <summary>When the bone rocks by itself (L-40): never, as Bones starts (S4, D-255).</summary>
    public RockWhen Rock { get; set; } = RockWhen.Off;
    /// <summary>How far the bone rocks to each side, in degrees: 10, 15 or 20.</summary>
    public int RockDegrees { get; set; } = 15;
    /// <summary>The name last put on an exam paper's answer sheet, offered again with the next paper (L-13); kept on this computer only.</summary>
    public string SheetName { get; set; } = "";

    /// <summary>How far the bone can rock to each side, in degrees.</summary>
    public static readonly int[] RockChoices = { 10, 15, 20 };
    public const int LongestVoice = 200, LongestSheetName = 80;

    public const double LeastRetention = 0.7, MostRetention = 0.99;
    public const int MostNewPerDay = 999, MostGoal = 9999;

    public void Tidy()
    {
        Retention = double.IsNaN(Retention) ? 0.9 : Math.Round(Math.Clamp(Retention, LeastRetention, MostRetention), 2);
        NewPerDay = Math.Clamp(NewPerDay, 0, MostNewPerDay);
        DailyGoal = Math.Clamp(DailyGoal, 0, MostGoal);
        ExamDate = StudyProgress.Days(ExamDate?.Trim() ?? "") is int day ? StudyProgress.DayText(day) : "";
        if (!Enum.IsDefined(SayNames)) SayNames = SayNames.OnPress;
        if (!Enum.IsDefined(VoicePace)) VoicePace = VoicePace.Normal;
        if (!Enum.IsDefined(Rock)) Rock = RockWhen.Off;
        Voice = (Voice ?? "").Trim();
        if (Voice.Length > LongestVoice) Voice = Voice[..LongestVoice];
        SheetName = (SheetName ?? "").Trim();
        if (SheetName.Length > LongestSheetName) SheetName = SheetName[..LongestSheetName].TrimEnd();
        RockDegrees = RockChoices.OrderBy(c => Math.Abs(c - RockDegrees)).ThenBy(c => c).First();
    }

    /// <summary>The scheduler these settings ask for.</summary>
    public FsrsScheduler Scheduler() => new(Retention);

    private static readonly string[] DatesWithYear = { "yyyy-M-d", "d MMM yyyy", "d MMMM yyyy", "MMM d yyyy", "MMMM d yyyy", "MMM d, yyyy", "MMMM d, yyyy" };
    private static readonly string[] DatesWithoutYear = { "d MMM", "d MMMM", "MMM d", "MMMM d" };

    /// <summary>
    /// A day as a person types it ("14 Dec 2026", "Mon 14 Dec 2026",
    /// "December 14, 2026", "2026-12-14"), as yyyy-mm-dd; empty when it
    /// cannot be read. With no year, the next such day from today on. A date
    /// in figures alone (14/12/2026) is not read: which is the day and which
    /// the month differs from country to country.
    /// </summary>
    public static string ReadDate(string? typed, string today)
    {
        string text = string.Join(' ', (typed ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        // A day of the week in front says nothing the date does not.
        int space = text.IndexOf(' ');
        if (space > 0)
        {
            string first = text[..space].TrimEnd(',', '.');
            if (first.Length >= 3 && CultureInfo.InvariantCulture.DateTimeFormat.DayNames.Any(d => d.StartsWith(first, StringComparison.OrdinalIgnoreCase))) text = text[(space + 1)..];
        }
        if (text.Length == 0) return "";
        const DateTimeStyles Loose = DateTimeStyles.AllowWhiteSpaces;
        if (DateOnly.TryParseExact(text, DatesWithYear, CultureInfo.InvariantCulture, Loose, out DateOnly date)) return StudyProgress.DayText(date.DayNumber);
        if (StudyProgress.Days(today) is not int now) return "";
        int year = DateOnly.FromDayNumber(now).Year;
        foreach (int tried in new[] { year, year + 1 })
        {
            foreach (string form in DatesWithoutYear)
            {
                if (DateOnly.TryParseExact(text + " " + tried.ToString(CultureInfo.InvariantCulture), form + " yyyy", CultureInfo.InvariantCulture, Loose, out date) && date.DayNumber >= now)
                    return StudyProgress.DayText(date.DayNumber);
            }
        }
        return "";
    }

    /// <summary>A day as the settings show it: "Mon 14 Dec 2026"; empty when it is not a day.</summary>
    public static string ShowDate(string day) =>
        StudyProgress.Days(day) is int on ? DateOnly.FromDayNumber(on).ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture) : "";

    /// <summary>What an exam date does, in a line under it: reviews brought forward to the day before; that it has passed; or what a date would do.</summary>
    public static string ExamWords(string exam, string today)
    {
        if (StudyProgress.Days(exam) is not int on) return "With a date, reviews are brought forward so that everything is met again before it. Leave it empty if there is none.";
        if (StudyProgress.Days(today) is int now && on <= now)
            return on == now ? "That is today: reviews go on as they were. Clear it, or set the next one." : "That day has passed: reviews go on as they were. Clear it, or set the next one.";
        return $"Reviews are brought forward so that everything is met again by {DateOnly.FromDayNumber(on - 1).ToString("ddd d MMM", CultureInfo.InvariantCulture)}. Leave it empty if there is none.";
    }

    public StudySettings Copy() => (StudySettings)MemberwiseClone();
}
