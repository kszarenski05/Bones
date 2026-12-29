// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The study mode's Stage 8 (L-13, L-62, L-63; S5): exam papers. A paper
/// opens on its first page (the maker's note, its stations and time, the
/// bell, its spelling, a name for the answer sheet). It is sat as a session
/// of numbered stations, each a scan with a pin or a thread on one structure,
/// on a clock that moves on by itself (the bell), typed answers only, never
/// going back, nothing marked until the end. Then its answer sheet, widened
/// over the window, to keep or to hand in as a picture and a CSV. A paper's
/// ⋯ sits it, saves it to a file, copies, renames, moves or removes it; Open
/// a file… brings in a paper or a session someone gave. The pin and the
/// thread are aids drawn on the view, never saved into a scan.
/// </summary>
public partial class Main
{
    /// <summary>The collection's ready-made papers.</summary>
    private List<StudyPaper> _studyReadyPapers = new();
    /// <summary>The paper on its first page, being sat, or whose answer sheet is on show.</summary>
    private StudyPaper? _paper;
    /// <summary>Its first page is on show; it is being sat (until its end is left); its answer sheet is on show, widened.</summary>
    private bool _paperFirstOn, _paperSitting, _paperSheetOn;
    private bool _paperRightWasFolded;
    /// <summary>The spelling the paper is sat with: the paper's, unless changed on its first page.</summary>
    private Spelling _paperSpelling = Spelling.Exact;
    private sealed record PaperMade(List<StudyScan> Scans, List<Question> Questions, List<PaperStation> LeftOut);
    /// <summary>Its stations, made off the main thread as its first page opens.</summary>
    private Task<PaperMade>? _paperMaking;
    private PaperMade? _paperMade;
    /// <summary>Its questions as they were sat (the session drops those never reached; the sheet keeps them).</summary>
    private List<Question> _paperQuestions = new();
    /// <summary>The station whose clock is running, and when it started: the two parts of a station share it.</summary>
    private int _paperStationOn;
    private double _paperStationAt;
    private int _paperStationCount;
    private System.DateTimeOffset _paperStarted;
    /// <summary>The first part's answer of a two-part station, kept to show beside the second.</summary>
    private (int Station, string Typed) _paperKept;
    private PaperSheet? _paperSheet;
    /// <summary>Each station as it started, for the answer sheet.</summary>
    private readonly Dictionary<int, Image> _paperPictures = new();
    private readonly Dictionary<int, ImageTexture> _paperPictureTextures = new();
    private int _paperPictureFor, _paperPictureFrames;
    private string? _paperSheetSavedOverride;

    // The pin or the thread of the station on show.
    private Bones.View.PaperAid? _paperAid;
    private int _paperAidFor;
    private Vector3 _paperAidSpot, _paperAidWay;
    private float _paperAidRadius;
    private PinLook _paperAidLook;

    private bool PaperOn => _paperSitting && _session != null;
    /// <summary>The paper on its first page came from Make a paper…'s Sit it now: as it stands, not saved.</summary>
    private bool _paperFromMaker;

    // ---- The Study panel's papers -----------------------------------------------------------

    /// <summary>The papers as the Study panel lists them: the collection's, then the person's own.</summary>
    private List<StudyRow> PaperRows()
    {
        List<StudyRow> rows = new();
        if (_pack == null) return rows;
        HashSet<string> here = _pack.Specimens.Where(s => !_marks.Ignored.Contains(s.Id)).Select(s => s.Id).ToHashSet();
        foreach (StudyPaper paper in _studyReadyPapers.Concat(_studyFile.Papers))
        {
            int? sat = paper.Draw == StationDraw.Fixed ? paper.Stations.Count(s => here.Contains(s.Scan)) : null;
            string line = paper.Describe(sat);
            rows.Add(new StudyRow(paper.Id, paper.Name, line,
                $"Sit \"{paper.Name}\": its first page says what it asks, how long, and the bell, before it starts ({line})" + (paper.Note.Length > 0 ? ". " + paper.Note : ""),
                Ready: _pack != null && (paper.Draw != StationDraw.Fixed || sat > 0)));
        }
        return rows;
    }

    private StudyPaper? FindStudyPaper(string id) => _studyFile.FindPaper(id) ?? _studyReadyPapers.FirstOrDefault(p => p.Id == id);

    // ---- A paper's first page ---------------------------------------------------------------

    private Control? _paperFirstPage;
    private Label _paperFirstName = null!, _paperFirstWhose = null!, _paperFirstNote = null!, _paperFirstStations = null!, _paperFirstTime = null!;
    private Label _paperFirstBell = null!, _paperFirstAnswers = null!, _paperFirstSpellingWords = null!, _paperFirstNameWords = null!, _paperFirstKeys = null!;
    private Control _paperFirstNoteBox = null!, _paperFirstNameHeading = null!;
    private ChoiceRow _paperFirstSpelling = null!;
    private LineEdit _paperFirstSheetName = null!;
    private Button _paperStart = null!, _paperNotNow = null!;

    private const string PaperBell = "When a station’s time is up, the bell moves you on, with what you have typed. Next goes on sooner. There is no going back.";

    /// <summary>A line of the first page: its quiet name, its words beside it.</summary>
    private static HBoxContainer PaperLine(string name, out Label words)
    {
        HBoxContainer line = new() { Name = "Line" + name.Replace(" ", "") };
        line.AddThemeConstantOverride("separation", 10);
        Label label = new() { Name = "Name", Text = name, CustomMinimumSize = new Vector2(Look.Px(78), 0f), VerticalAlignment = VerticalAlignment.Top, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        Look.FontSize(label, 13);
        label.AddThemeColorOverride("font_color", Look.Quiet);
        line.AddChild(label);
        words = new Label { Name = "Words", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(words, 13);
        line.AddChild(words);
        return line;
    }

    private Control BuildPaperFirstPage()
    {
        ScrollContainer page = new() { Name = "PaperFirstPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        VBoxContainer rows = new() { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 8);
        page.AddChild(rows);
        Label exam = PlanHeading("EXAM PAPER", first: true);
        exam.AddThemeColorOverride("font_color", Look.Accent);
        rows.AddChild(exam);
        _paperFirstName = new Label { Name = "PaperName", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_paperFirstName, 24);
        Look.MakeStrong(_paperFirstName);
        rows.AddChild(_paperFirstName);
        _paperFirstWhose = PlanQuiet("Whose", "", 12);
        rows.AddChild(_paperFirstWhose);

        // The maker's note, in a box of its own.
        PanelContainer note = new() { Name = "Note" };
        note.AddThemeStyleboxOverride("panel", Look.Box(Look.Field, 6, 9));
        VBoxContainer noteRows = new() { Name = "Rows" };
        noteRows.AddThemeConstantOverride("separation", 2);
        noteRows.AddChild(PlanQuiet("From", "From its maker:", 11));
        _paperFirstNote = new Label { Name = "Words", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_paperFirstNote, 13);
        noteRows.AddChild(_paperFirstNote);
        note.AddChild(noteRows);
        _paperFirstNoteBox = note;
        rows.AddChild(note);

        rows.AddChild(PaperLine("Stations", out _paperFirstStations));
        rows.AddChild(PaperLine("Time", out _paperFirstTime));
        rows.AddChild(PaperLine("The bell", out _paperFirstBell));
        rows.AddChild(PaperLine("Answers", out _paperFirstAnswers));

        rows.AddChild(Rule());
        rows.AddChild(PlanHeading("SPELLING", first: true));
        _paperFirstSpelling = new ChoiceRow { Fill = true };
        _paperFirstSpelling.Name = "Spelling";
        _paperFirstSpelling.Make(new[]
        {
            ("Exact", "Spelt exactly as one of the right names, as exams that mark spelling ask"),
            ("Close", "A slip of a letter or two is accepted, and pointed out on the answer sheet"),
            ("Loose", "Near enough is accepted, and pointed out on the answer sheet"),
        }, 0);
        _paperFirstSpelling.Chosen += index =>
        {
            _paperSpelling = index switch { 0 => Spelling.Exact, 1 => Spelling.Close, _ => Spelling.Loose };
            ShowPaperFirst();
        };
        rows.AddChild(_paperFirstSpelling);
        _paperFirstSpellingWords = PlanQuiet("SpellingWords", "", 12);
        rows.AddChild(_paperFirstSpellingWords);

        Label nameHeading = PlanHeading("YOUR NAME ON THE ANSWER SHEET");
        _paperFirstNameHeading = nameHeading;
        rows.AddChild(nameHeading);
        _paperFirstSheetName = new LineEdit
        {
            Name = "SheetName", MaxLength = StudySettings.LongestSheetName, PlaceholderText = "Your name, or leave it empty", ClearButtonEnabled = true,
            TooltipText = Bones.Ui.Tips.Text("Your name as the answer sheet shows it, for whoever reads it. Only on the sheet, never in your results; kept on this computer for your next paper"),
        };
        Look.FontSize(_paperFirstSheetName, 14);
        _paperFirstSheetName.TextSubmitted += _ => StartPaper();
        rows.AddChild(_paperFirstSheetName);
        _paperFirstNameWords = PlanQuiet("NameWords", "Only on the sheet; kept on this computer for your next paper. Leave it empty for none.", 12);
        rows.AddChild(_paperFirstNameWords);

        _paperStart = new Button
        {
            Name = "Start", Text = "Start the paper", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(42)),
            TooltipText = Bones.Ui.Tips.Text("Start the paper at its first station (Enter). The view and measurements fold away until its end"),
        };
        Look.FontSize(_paperStart, 15);
        Look.MakeStrong(_paperStart);
        _paperStart.Pressed += StartPaper;
        rows.AddChild(_paperStart);
        _paperNotNow = new Button
        {
            Name = "NotNow", Text = "Not now", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(34)),
            TooltipText = Bones.Ui.Tips.Text("Back to the Study panel without starting (Escape)"),
        };
        Look.FontSize(_paperNotNow, 14);
        _paperNotNow.Pressed += () =>
        {
            LeavePaperFirst();
            ApplyLeftPage();
            ShowStudyWords();
            WindowChanged();
        };
        rows.AddChild(_paperNotNow);
        rows.AddChild(new Control { Name = "Room", SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        rows.AddChild(Rule());
        _paperFirstKeys = PlanQuiet("Keys", "Enter start · Esc not now", 11);
        rows.AddChild(_paperFirstKeys);
        _paperFirstPage = page;
        return page;
    }

    /// <summary>
    /// Open a paper on its first page: what it asks, how long, the bell, its
    /// spelling (the person's to change) and the name for the sheet. Its
    /// stations are made meanwhile, off the main thread.
    /// </summary>
    private void OpenPaperFirst(StudyPaper paper, bool fromMaker = false)
    {
        if (_pack == null || StudySessionOn || _paperFirstPage == null) return;
        _paperFromMaker = fromMaker;
        LoadStudyFiles();
        if (_sessionEndOn) LeaveSessionEnd();
        if (_planOpen) PutWindowBackFromPlan();
        bool wasOn = _paperFirstOn;
        _paper = paper.Copy();
        _paperSpelling = paper.Spelling;
        _paperFirstOn = true;
        _paperFirstSpelling.On = (int)_paperSpelling;
        _paperFirstSheetName.Text = _studyFile.Settings.SheetName;
        // The right edge is folded from here until the end of the paper; Not now puts it back.
        if (!wasOn) _paperRightWasFolded = TakeRightFold();
        _rightDock.Collapsed = true;
        _leftPage = LeftStudy;
        _leftDock.Collapsed = false;
        StartPaperMaking();
        ApplyLeftPage();
        ShowPaperFirst();
        WindowChanged();
    }

    /// <summary>The paper's stations, made off the main thread: a fixed paper's as kept, one drawn afresh drawn now.</summary>
    private void StartPaperMaking()
    {
        if (_pack == null || _paper == null) return;
        ContentPack pack = _pack;
        StudyPaper paper = _paper.Copy();
        List<StudyScanSource> sources = StudyScanSources();
        IReadOnlySet<string>? inFolders = paper.From.BookmarkFolders.Count > 0 ? StudyPlanner.ScansInFolders(_bookmarks, paper.From.BookmarkFolders) : null;
        System.Random random = _sessionSeedOverride is { } seed ? new System.Random(seed) : new System.Random();
        System.Func<List<StudyScan>, List<StudyScan>>? madeUp = _sessionScansOverride;
        _paperMade = null;
        _paperMaking = LongWork.StartInBackground(() =>
        {
            List<StudyScan> scans = ReadStudyScans(sources);
            if (madeUp != null) scans = madeUp(scans);
            List<Question> questions = StudyPapers.Questions(pack, scans, paper, random, out List<PaperStation> leftOut, inFolders);
            return new PaperMade(scans, questions, leftOut);
        });
    }

    /// <summary>Each frame while the first page is on: take the stations when they are made.</summary>
    private void PollPaperFirst()
    {
        if (_paperMaking is not { IsCompleted: true } made) return;
        _paperMaking = null;
        if (made.IsCompletedSuccessfully) _paperMade = made.Result;
        else GD.PrintErr("The paper's stations could not be made: " + (made.Exception?.GetBaseException().Message ?? "it was stopped"));
        if (_paperFirstOn) ShowPaperFirst();
    }

    /// <summary>Put the first page's words on show from the paper and its stations as made.</summary>
    private void ShowPaperFirst()
    {
        if (_paperFirstPage == null || _paper is not { } paper) return;
        _paperFirstName.Text = paper.Name;
        _paperFirstWhose.Text = (_paperFromMaker ? "being made, not saved" : paper.ReadyMade ? "ready-made" : _studyFile.FindPaper(paper.Id) != null ? "yours" : "from a file") + " · "
            + (paper.Draw == StationDraw.Fixed ? "fixed" : "drawn afresh each time") + (paper.Counted ? "" : " · practice");
        _paperFirstNote.Text = paper.Note;
        _paperFirstNoteBox.Visible = paper.Note.Length > 0;
        _paperFirstBell.Text = PaperBell;
        _paperFirstAnswers.Text = "Typed. Marked at the end, on the answer sheet; " + (paper.Counted ? "they count in your results." : "a practice paper keeps nothing.");
        string spelling = StudyPapers.SpellingName(paper.Spelling);
        _paperFirstSpellingWords.Text = $"The paper’s: {spelling}. Yours to change before you start; the answer sheet says which was used.";
        _paperFirstNameHeading.Visible = paper.AskName;
        _paperFirstSheetName.Visible = paper.AskName;
        _paperFirstNameWords.Visible = paper.AskName;
        if (_paperMade is not { } made)
        {
            _paperFirstStations.Text = "counting…";
            _paperFirstTime.Text = $"{paper.Seconds} s a station" + (paper.SecondParts && paper.Stations.Any(s => s.HasTwoParts) ? $", {paper.TwoPartSeconds} s with two parts" : "");
            _paperStart.Disabled = true;
            _paperStart.TooltipText = Bones.Ui.Tips.Text("Its stations are being made: a moment");
            return;
        }
        List<Question> questions = made.Questions;
        int stations = questions.Select(q => q.Station).Distinct().Count();
        List<string> on = questions.Select(q => q.SpecimenId).Distinct().ToList();
        int generic = on.Count(id => ScanById(id) is { Generic: true });
        int two = questions.Count(q => q.StationPart == 2);
        string stationWords = stations == 0 ? "none can be sat on this computer" : $"{stations}, on {ModelWords.Of(on.Count - generic, generic)}"
            + (two > 0 ? $"; {two} {(two == 1 ? "has" : "have")} two parts" : "");
        if (made.LeftOut.Count > 0)
            stationWords += $". {made.LeftOut.Count} left out: {(made.LeftOut.Count == 1 ? "its scan or its mark is" : "their scans or marks are")} not on this computer";
        _paperFirstStations.Text = stationWords;
        _paperFirstStations.AddThemeColorOverride("font_color", made.LeftOut.Count > 0 || stations == 0 ? Look.Warning : Look.Text);
        double seconds = questions.GroupBy(q => q.Station).Sum(g => g.First().Seconds);
        int minutes = System.Math.Max(1, (int)System.Math.Round(seconds / 60.0, System.MidpointRounding.AwayFromZero));
        _paperFirstTime.Text = $"{paper.Seconds} s a station" + (two > 0 ? $", {paper.TwoPartSeconds} s with two parts" : "") + $": about {minutes} {(minutes == 1 ? "minute" : "minutes")}";
        _paperStart.Disabled = stations == 0;
        _paperStart.TooltipText = Bones.Ui.Tips.Text(stations == 0 ? "There is nothing to sit: none of its stations' scans and marks are on this computer"
            : "Start the paper at its first station (Enter). The view and measurements fold away until its end");
    }

    /// <summary>Leave the first page without starting: the right edge as it was.</summary>
    private void LeavePaperFirst()
    {
        if (!_paperFirstOn) return;
        _paperFirstOn = false;
        _paperMaking = null;
        _paperMade = null;
        if (!_paperSitting) _paper = null;
        PutRightBack(_paperRightWasFolded);
    }

    // ---- Sitting it -------------------------------------------------------------------------

    /// <summary>Start the paper with its stations as made, the spelling chosen and the name given (kept for the next paper).</summary>
    private void StartPaper()
    {
        if (!_paperFirstOn || _paper is not { } paper || _paperMade is not { Questions.Count: > 0 } made || StudySessionOn) return;
        _studyFile.Settings.SheetName = paper.AskName ? _paperFirstSheetName.Text : _studyFile.Settings.SheetName;
        _studyFile.Settings.Tidy();
        _paperFirstOn = false;
        _paperMaking = null;
        _paperMade = null;
        // The right edge as it was before the first page: the session folds it, and puts it back after.
        PutRightBack(_paperRightWasFolded);
        _paperSitting = true;
        _paperSheet = null;
        _paperSheetOn = false;
        _paperQuestions = made.Questions;
        _paperStationCount = made.Questions.Select(q => q.Station).Distinct().Count();
        _paperStationOn = 0;
        _paperKept = (0, "");
        _paperPictures.Clear();
        _paperPictureTextures.Clear();
        _paperPictureFor = 0;
        _paperStarted = System.DateTimeOffset.Now;
        _sessionOptions = StudyPapers.SessionOptions(paper, _paperSpelling);
        _sessionName = paper.Name;
        BeginSession(made.Scans, made.Questions.ToList());
    }

    /// <summary>A station's question is on show (its scan in place): its clock starts with its first part, its aid is made, and its picture taken once the view is still.</summary>
    private void PaperQuestionShown(Question question)
    {
        if (!PaperOn) return;
        if (question.Station != _paperStationOn)
        {
            _paperStationOn = question.Station;
            _paperStationAt = SessionClock;
            _paperPictureFor = question.Station;
            _paperPictureFrames = 0;
        }
        PreparePaperAid(question);
        if (_paperPage != null && _paperBox != null)
        {
            _paperBox.Text = "";
            _paperBox.CallDeferred(Control.MethodName.GrabFocus);
        }
    }

    /// <summary>Next station › (or Enter): the station is answered with what is typed; an empty box is no answer.</summary>
    private void PaperNext()
    {
        if (!PaperOn || _session is not { Answered: false } || _sessionWaitsForScan || _session.Current is not { } question) return;
        PaperAnswer(question, _paperBox.Text, bell: false);
    }

    /// <summary>Answer the station's part on show with what is typed, then go on: nothing is marked until the end.</summary>
    private void PaperAnswer(Question question, string typed, bool bell)
    {
        if (_session is not { Answered: false } session || _pack == null) return;
        // Answered before its picture was taken (the view still moving): it is taken as the view is now.
        if (_paperPictureFor == question.Station) TakePaperPictureWhenReady(now: true);
        typed = typed.Trim();
        if (typed.Length > 0)
        {
            List<NameEntry> names = PaperNames(question);
            session.AnswerTyped(typed, names, SessionSeconds(), null);
        }
        else if (bell) session.TimeRanOut();
        else session.GiveUp();
        _paperKept = question.StationPart == 2 ? (0, "") : (question.Station, typed);
        if (_paperBox != null) _paperBox.Text = "";
        SessionAnswered();
    }

    /// <summary>The names a station's answer is judged against: every bone, or every feature of its bone; a second part's own answers.</summary>
    private List<NameEntry> PaperNames(Question question)
    {
        if (question.StationPart == 2) return StudyPapers.SecondPartNames(question);
        ContentPack pack = _pack!;
        Bone? bone = pack.Bones.FirstOrDefault(b => b.Id == question.BoneId);
        return question.Kind == QuestionKind.NameBone || bone == null ? StudyNames.Bones(pack, question.Names) : StudyNames.FeaturesOf(pack, bone, _sessionScans, question.Names);
    }

    /// <summary>Each frame while a paper is on: its aid follows the view; the station's picture is taken; its clock runs, and the bell moves on at 0:00 with what is typed.</summary>
    private void PollPaper(StudySession session)
    {
        TakePaperPictureWhenReady();
        if (session.IsOver || session.Answered || session.Current is not { } question || _sessionWaitsForScan) return;
        int limit = question.Seconds > 0 ? question.Seconds : _sessionOptions.SecondsPerQuestion;
        if (limit <= 0) return;
        double left = limit - (SessionClock - _paperStationAt);
        if (left <= 0)
        {
            PaperAnswer(question, _paperBox.Text, bell: true);
            return;
        }
        ShowPaperClock(left, limit);
    }

    /// <summary>The paper's last station was answered, or it was ended: its answer sheet is made from every station, those never reached with no answer.</summary>
    private void PaperEnded(StudySession session, SessionRecord record, bool toTheEnd)
    {
        if (!_paperSitting || _paper is not { } paper) return;
        _paperAidFor = 0;
        UpdatePaperAid();
        if (!toTheEnd)
        {
            _paperSitting = false;
            _paper = null;
            return;
        }
        _paperSheet = PaperSheet.From(paper, _paperQuestions, session, _paperSpelling, paper.AskName ? _studyFile.Settings.SheetName : "", _paperStarted, System.DateTimeOffset.Now);
        // A paper's record is its sheet's: its marks out of every line, those not reached too ("15 of 22", as the sheet and the Study panel say it).
        record.Right = _paperSheet.Marks;
        record.Asked = _paperSheet.OutOf;
        if (session.Counts) SaveStudyResults();
    }

    // ---- A station's page -------------------------------------------------------------------

    private Control? _paperPage;
    private Label _paperCount = null!, _paperTwoTag = null!, _paperAnswered = null!, _paperClockFigures = null!, _paperClockOf = null!;
    private Label _paperPart1Prompt = null!, _paperPart1Typed = null!, _paperPartHead = null!, _paperPrompt = null!, _paperWords = null!, _paperSoFarWords = null!, _paperKeys = null!;
    private ProgressBar _paperBar = null!;
    private Bones.View.PaperRing _paperRing = null!;
    private VBoxContainer _paperPart1 = null!, _paperSoFar = null!;
    private GridContainer _paperSquares = null!;
    private LineEdit _paperBox = null!;
    private Button _paperNext = null!, _paperEnd = null!;

    private Control BuildPaperPage()
    {
        MarginContainer page = new() { Name = "PaperPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        VBoxContainer rows = new() { Name = "Rows" };
        rows.AddThemeConstantOverride("separation", 8);
        page.AddChild(rows);

        HBoxContainer top = new() { Name = "Top" };
        top.AddThemeConstantOverride("separation", 8);
        _paperCount = new Label { Name = "Count" };
        Look.FontSize(_paperCount, 15);
        Look.MakeStrong(_paperCount);
        top.AddChild(_paperCount);
        _paperTwoTag = new Label { Name = "TwoParts", Text = "TWO PARTS", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Look.FontSize(_paperTwoTag, 11);
        Look.MakeStrong(_paperTwoTag);
        _paperTwoTag.AddThemeColorOverride("font_color", Look.Window);
        _paperTwoTag.AddThemeStyleboxOverride("normal", Look.Box(new Color("#8FA3B8"), 3, 2));
        top.AddChild(_paperTwoTag);
        top.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _paperAnswered = PlanQuiet("Answered", "", 12);
        _paperAnswered.AutowrapMode = TextServer.AutowrapMode.Off;
        _paperAnswered.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        top.AddChild(_paperAnswered);
        rows.AddChild(top);
        _paperBar = new ProgressBar { Name = "Bar", ShowPercentage = false, CustomMinimumSize = new Vector2(0f, 5f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _paperBar.AddThemeStyleboxOverride("background", Look.Box(Look.Line, 2, 0));
        _paperBar.AddThemeStyleboxOverride("fill", Look.Box(Look.Accent, 2, 0));
        rows.AddChild(_paperBar);

        // The bell's clock: what is left at this station, as figures and as a ring that empties.
        HBoxContainer clock = new() { Name = "Clock" };
        clock.AddThemeConstantOverride("separation", 12);
        _paperRing = new Bones.View.PaperRing { Name = "Ring", CustomMinimumSize = new Vector2(Look.Px(48), Look.Px(48)), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        clock.AddChild(_paperRing);
        VBoxContainer figures = new() { Name = "Figures", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        figures.AddThemeConstantOverride("separation", 0);
        _paperClockFigures = new Label { Name = "Left" };
        Look.FontSize(_paperClockFigures, 26);
        Look.MakeStrong(_paperClockFigures);
        figures.AddChild(_paperClockFigures);
        _paperClockOf = PlanQuiet("Of", "", 12);
        _paperClockOf.AutowrapMode = TextServer.AutowrapMode.Off;
        figures.AddChild(_paperClockOf);
        clock.AddChild(figures);
        clock.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        Label bell = PlanQuiet("Bell", "the bell moves you on at 0:00", 11);
        bell.HorizontalAlignment = HorizontalAlignment.Right;
        bell.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        bell.CustomMinimumSize = new Vector2(Look.Px(110), 0f);
        bell.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        clock.AddChild(bell);
        rows.AddChild(clock);

        // A two-part station's first part, kept, while its second is asked.
        _paperPart1 = new VBoxContainer { Name = "Part1" };
        _paperPart1.AddThemeConstantOverride("separation", 4);
        _paperPart1.AddChild(PlanHeading("PART 1 OF 2", first: true));
        _paperPart1Prompt = new Label { Name = "Prompt", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_paperPart1Prompt, 14);
        _paperPart1.AddChild(_paperPart1Prompt);
        PanelContainer kept = new() { Name = "Kept" };
        kept.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 5, 7, Look.Line));
        HBoxContainer keptRow = new() { Name = "Row" };
        keptRow.AddThemeConstantOverride("separation", 8);
        _paperPart1Typed = new Label { Name = "Typed", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true };
        Look.FontSize(_paperPart1Typed, 14);
        keptRow.AddChild(_paperPart1Typed);
        Label keptWords = PlanQuiet("KeptWords", "kept · marked at the end", 11);
        keptWords.AutowrapMode = TextServer.AutowrapMode.Off;
        keptWords.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        keptWords.VerticalAlignment = VerticalAlignment.Center;
        keptRow.AddChild(keptWords);
        kept.AddChild(keptRow);
        _paperPart1.AddChild(kept);
        rows.AddChild(_paperPart1);
        _paperPartHead = PlanHeading("PART 2 OF 2");
        _paperPartHead.AddThemeColorOverride("font_color", Look.Accent);
        rows.AddChild(_paperPartHead);

        _paperPrompt = new Label { Name = "Prompt", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_paperPrompt, 19);
        Look.MakeStrong(_paperPrompt);
        rows.AddChild(_paperPrompt);
        _paperBox = new LineEdit
        {
            Name = "Box", PlaceholderText = "Type your answer", ClearButtonEnabled = true,
            TooltipText = Bones.Ui.Tips.Text("Type your answer. Enter or Next station › goes on; at 0:00 the bell goes on with what is typed. An empty box is no answer"),
        };
        Look.FontSize(_paperBox, 15);
        _paperBox.TextSubmitted += _ => PaperNext();
        rows.AddChild(_paperBox);
        _paperWords = PlanQuiet("Words", "", 12);
        rows.AddChild(_paperWords);
        _paperNext = new Button
        {
            Name = "Next", Text = "Next station ›", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(40)),
            TooltipText = Bones.Ui.Tips.Text("Go on with what is typed (Enter): there is no going back"),
        };
        Look.FontSize(_paperNext, 15);
        Look.MakeStrong(_paperNext);
        _paperNext.Pressed += PaperNext;
        rows.AddChild(_paperNext);

        // The answer sheet so far: a square a station, those gone past filled, nothing marked.
        _paperSoFar = new VBoxContainer { Name = "SoFar" };
        _paperSoFar.AddThemeConstantOverride("separation", 6);
        _paperSoFar.AddChild(Rule());
        _paperSoFar.AddChild(PlanHeading("YOUR SHEET SO FAR", first: true));
        _paperSquares = new GridContainer { Name = "Squares", Columns = 10 };
        _paperSquares.AddThemeConstantOverride("h_separation", 4);
        _paperSquares.AddThemeConstantOverride("v_separation", 4);
        _paperSoFar.AddChild(_paperSquares);
        _paperSoFarWords = PlanQuiet("Words", "", 12);
        _paperSoFar.AddChild(_paperSoFarWords);
        rows.AddChild(_paperSoFar);

        rows.AddChild(new Control { Name = "Room", SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        rows.AddChild(Rule());
        HBoxContainer foot = new() { Name = "Foot" };
        foot.AddThemeConstantOverride("separation", 10);
        _paperEnd = new Button
        {
            Name = "End", Text = "End the paper", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("End the paper now (Escape): its answer sheet follows, the stations not reached with no answer"),
        };
        Look.FontSize(_paperEnd, 14);
        _paperEnd.Pressed += () => EndStudySession();
        foot.AddChild(_paperEnd);
        foot.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _paperKeys = PlanQuiet("Keys", "", 11);
        _paperKeys.AutowrapMode = TextServer.AutowrapMode.Off;
        _paperKeys.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _paperKeys.VerticalAlignment = VerticalAlignment.Center;
        foot.AddChild(_paperKeys);
        rows.AddChild(foot);
        _paperPage = page;
        return page;
    }

    /// <summary>The station on show, as its page says it: its number, the clock, what it asks, the box, the sheet so far.</summary>
    private void ShowPaperStation()
    {
        if (_paperPage == null || _session is not { } session || _paper is not { } paper) return;
        Question? question = session.Current;
        int station = question?.Station ?? _paperStationOn;
        bool two = question != null && _paperQuestions.Any(q => q.Station == station && q.StationPart == 2);
        bool second = question?.StationPart == 2;
        _paperCount.Text = $"Station {System.Math.Max(1, station)} of {_paperStationCount}";
        _paperTwoTag.Visible = two;
        int passed = System.Math.Max(0, station - 1);
        HashSet<int> answered = session.Answers.Where(a => a.Given.Trim().Length > 0 && a.Question.Station < station).Select(a => a.Question.Station).ToHashSet();
        _paperAnswered.Text = $"{answered.Count} answered";
        _paperBar.MaxValue = System.Math.Max(1, _paperStationCount);
        _paperBar.Value = passed;
        string spelling = StudyPapers.SpellingName(_paperSpelling);
        _paperPart1.Visible = second;
        _paperPartHead.Visible = two;
        _paperPartHead.Text = second ? "PART 2 OF 2" : "PART 1 OF 2";
        if (second)
        {
            _paperPart1Prompt.Text = _paperQuestions.FirstOrDefault(q => q.Station == station && q.StationPart != 2)?.Prompt ?? "";
            string kept = _paperKept.Station == station ? _paperKept.Typed : "";
            _paperPart1Typed.Text = kept.Length > 0 ? kept : "no answer";
            _paperPart1Typed.AddThemeColorOverride("font_color", kept.Length > 0 ? Look.Text : Look.Quiet);
        }
        _paperPrompt.Text = _sessionWaitsForScan ? "The next station’s scan is being opened…" : question?.Prompt ?? "";
        _paperBox.Editable = !_sessionWaitsForScan && question != null;
        _paperWords.Text = second ? $"The paper’s own question, written by its maker. Spelling: {spelling}."
            : $"Typed answers only. Spelling: {spelling}. Nothing is marked until the answer sheet.";
        bool last = question != null && !_paperQuestions.Any(q => q.Station > station) && (second || !two);
        _paperNext.Text = two && !second ? "Part 2 ›" : last ? "Finish the paper ›" : "Next station ›";
        _paperNext.TooltipText = Bones.Ui.Tips.Text(two && !second ? "Go on to this station's second part with what is typed (Enter), in the same time: there is no going back"
            : last ? "Hand in the paper with what is typed (Enter): its answer sheet follows"
            : "Go on with what is typed (Enter): there is no going back");
        _paperNext.Disabled = _sessionWaitsForScan || question == null;
        _paperKeys.Text = two && !second ? "Enter part 2 · Esc end" : "Enter next station · Esc end";

        // The sheet so far, on a station of one part (S5 draws it there).
        _paperSoFar.Visible = !two;
        if (_paperSquares.GetChildCount() != _paperStationCount)
        {
            foreach (Node old in _paperSquares.GetChildren())
            {
                _paperSquares.RemoveChild(old);
                old.QueueFree();
            }
            for (int i = 1; i <= _paperStationCount; i++)
            {
                Label square = new()
                {
                    Name = $"Square{i}", Text = i.ToString(CultureInfo.InvariantCulture), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    CustomMinimumSize = new Vector2(Look.Px(24), Look.Px(24)),
                };
                Look.FontSize(square, 11);
                _paperSquares.AddChild(square);
            }
        }
        for (int i = 1; i <= _paperStationCount; i++)
        {
            Label square = (Label)_paperSquares.GetChild(i - 1);
            bool done = i < station, now = i == station;
            square.AddThemeStyleboxOverride("normal", now ? Look.Box(Colors.Transparent, 4, 0, Look.TextOnChosen, 2)
                : done ? Look.Box(new Color("#33404A"), 4, 0, new Color("#6B7680")) : Look.Box(Colors.Transparent, 4, 0, Look.FieldLine));
            square.AddThemeColorOverride("font_color", now || done ? Look.TextOnChosen : new Color("#8E959E"));
            if (now) Look.MakeStrong(square);
            else square.RemoveThemeFontOverride("font");
        }
        _paperSoFarWords.Text = passed == 0 ? "Nothing is shown of your answers until the end: there is no going back."
            : (answered.Count == passed ? (passed == 1 ? "Station 1 answered." : $"Stations 1 to {passed} answered.") : $"{passed} {(passed == 1 ? "station" : "stations")} behind you, {answered.Count} of them answered.")
              + " Nothing is shown of them until the end: there is no going back.";
        if (question != null && !_sessionWaitsForScan)
        {
            int limit = question.Seconds > 0 ? question.Seconds : _sessionOptions.SecondsPerQuestion;
            ShowPaperClock(System.Math.Max(0, limit - (SessionClock - _paperStationAt)), limit);
        }
    }

    /// <summary>The clock: what is left at this station, in figures and as the ring.</summary>
    private void ShowPaperClock(double left, int limit)
    {
        int whole = (int)System.Math.Ceiling(System.Math.Max(0, left));
        string figures = $"{whole / 60}:{whole % 60:00}";
        if (_paperClockFigures.Text != figures) _paperClockFigures.Text = figures;
        _paperClockOf.Text = $"left at this station, of {limit} s";
        float share = limit > 0 ? (float)System.Math.Clamp(left / limit, 0, 1) : 0f;
        if (Mathf.Abs(_paperRing.Share - share) > 0.002f)
        {
            _paperRing.Share = share;
            _paperRing.QueueRedraw();
        }
    }

    // ---- The pin and the thread -------------------------------------------------------------

    /// <summary>Where a station's aid goes: its spot and way on the scan, and the round an area takes, worked out once a station.</summary>
    private void PreparePaperAid(Question question)
    {
        _paperAidFor = 0;
        if (question is not { Station: > 0, Kind: QuestionKind.NameFeature } || SessionFeature(question) is not { } mark) return;
        if (mark.Kind == AnnotationKind.Brush && mark.Painted.Count > 0 || mark.Normal is not { Length: 3 }) EnsureSurface();
        (_paperAidSpot, _paperAidWay, _paperAidRadius) = PaperAidPlace(mark, _surface, _subjectRadius);
        _paperAidLook = question.Pin;
        _paperAidFor = question.Station;
    }

    /// <summary>
    /// Where a mark's pin or thread goes on its scan, in the scan's own
    /// coordinates: its spot (a line's middle; the painted point nearest the
    /// paint's middle), the way out of the bone there, and the round a thread
    /// takes (most of the paint, a stray dab far out not widening it). Shared
    /// by a station sat and its small view as a paper is made.
    /// </summary>
    private static (Vector3 Spot, Vector3 Way, float Radius) PaperAidPlace(Annotation mark, SurfaceGraph? graph, float scanRadius)
    {
        Vector3 spot = SessionVector(mark.Start), way = mark.Normal is { Length: 3 } ? SessionVector(mark.Normal) : Vector3.Zero;
        float radius = (float)mark.Radius;
        if (mark.Kind == AnnotationKind.Line && mark.Path.Count >= 2) spot = SessionVector(mark.Path[mark.Path.Count / 2]);
        if (mark.Kind == AnnotationKind.Brush && mark.Painted.Count > 0 && graph != null)
        {
            List<Vector3> points = mark.Painted.Where(p => p >= 0 && p < graph.PointCount).Select(p => SessionVector(graph.PositionOf(p))).ToList();
            if (points.Count > 0)
            {
                Vector3 middle = points.Aggregate(Vector3.Zero, (sum, p) => sum + p) / points.Count;
                spot = points.OrderBy(p => p.DistanceSquaredTo(middle)).First();
                // Round most of the paint: a stray dab far out does not widen the thread.
                List<float> reach = points.Select(p => p.DistanceTo(middle)).OrderBy(d => d).ToList();
                radius = reach[System.Math.Min(reach.Count - 1, (int)(reach.Count * 0.85f))];
                Vector3 normals = mark.Painted.Where(p => p >= 0 && p < graph.PointCount).Aggregate(Vector3.Zero, (sum, p) => sum + SessionVector(graph.NormalOf(p)));
                if (normals.LengthSquared() > 1e-12f) way = normals.Normalized();
            }
        }
        if (way.LengthSquared() < 1e-12f && graph != null && graph.NearestPoint(spot.X, spot.Y, spot.Z) is >= 0 and var point) way = SessionVector(graph.NormalOf(point));
        if (way.LengthSquared() < 1e-12f) way = Vector3.Up;
        if (radius <= 0f) radius = scanRadius * 0.06f;
        return (spot, way.Normalized(), radius);
    }

    /// <summary>The aid drawn where the station's spot is on the screen now, following the view; nothing when no station with a mark is on show.</summary>
    private void UpdatePaperAid()
    {
        if (_paperAid == null)
        {
            if (_turningMark?.GetParent() is not Node layer) return;
            _paperAid = new Bones.View.PaperAid { Name = "PaperAid", Visible = false };
            _paperAid.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            layer.AddChild(_paperAid);
            layer.MoveChild(_paperAid, _turningMark.GetIndex() + 1);
        }
        Bones.View.PaperAid aid = _paperAid;
        if (!PaperOn || _sessionWaitsForScan || _subject == null || _session?.Current is not { Station: > 0, Kind: QuestionKind.NameFeature } question || question.Station != _paperAidFor)
        {
            if (aid.Visible || aid.Look != Bones.View.PaperAid.Looks.None)
            {
                aid.Look = Bones.View.PaperAid.Looks.None;
                aid.Visible = false;
                aid.QueueRedraw();
            }
            return;
        }
        Camera3D eye = _rig.Camera;
        Transform3D toWorld = _subject.GlobalTransform;
        Vector3 at = toWorld * _paperAidSpot;
        if (eye.IsPositionBehind(at))
        {
            aid.Visible = false;
            return;
        }
        Vector3 way = (toWorld.Basis * _paperAidWay).Normalized();
        Vector3 toEye = eye.Projection == Camera3D.ProjectionType.Orthogonal ? eye.GlobalTransform.Basis.Z : (eye.GlobalPosition - at).Normalized();
        aid.Facing = way.Dot(toEye) > 0.05f;
        aid.At = eye.UnprojectPosition(at);
        aid.Number = question.Station;
        if (_paperAidLook == PinLook.Thread)
        {
            aid.Look = Bones.View.PaperAid.Looks.Thread;
            Vector3 n = _paperAidWay;
            Vector3 u = n.Cross(Mathf.Abs(n.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized(), v = n.Cross(u).Normalized();
            float r = _paperAidRadius * 1.15f;
            List<Vector2> ring = new(36);
            for (int i = 0; i < 36; i++)
            {
                float a = Mathf.Tau * i / 36f;
                Vector3 p = toWorld * (_paperAidSpot + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r + n * _subjectRadius * 0.01f);
                if (!eye.IsPositionBehind(p)) ring.Add(eye.UnprojectPosition(p));
            }
            aid.Ring = ring.ToArray();
        }
        else
        {
            aid.Look = Bones.View.PaperAid.Looks.Pin;
            Vector2 tip = eye.UnprojectPosition(toWorld * (_paperAidSpot + _paperAidWay * _subjectRadius * 0.2f));
            Vector2 needle = tip - aid.At;
            aid.Way = needle.Length() > 6f ? needle.Normalized() : new Vector2(34f, -30f).Normalized();
        }
        aid.Visible = true;
        aid.QueueRedraw();
    }

    /// <summary>The station as it started, for its card on the answer sheet: cut from the view round its pin (the whole view for the bone), once the view is still.</summary>
    private void TakePaperPictureWhenReady(bool now = false)
    {
        if (_paperPictureFor == 0 || _sessionWaitsForScan) return;
        _paperPictureFrames++;
        if (!now && (_paperPictureFrames < 3 || (_rig.IsMoving && _paperPictureFrames < 90))) return;
        int station = _paperPictureFor;
        _paperPictureFor = 0;
        if (DisplayServer.GetName() == "headless" || _viewArea == null) return;
        Image? whole = GetViewport().GetTexture()?.GetImage();
        if (whole == null || whole.IsEmpty()) return;
        Rect2 visible = GetViewport().GetVisibleRect();
        if (visible.Size.X < 1f || visible.Size.Y < 1f) return;
        Vector2 scale = new(whole.GetWidth() / visible.Size.X, whole.GetHeight() / visible.Size.Y);
        Rect2 crop = PaperPictureCrop();
        Rect2I region = new Rect2I(Mathf.RoundToInt(crop.Position.X * scale.X), Mathf.RoundToInt(crop.Position.Y * scale.Y), Mathf.RoundToInt(crop.Size.X * scale.X), Mathf.RoundToInt(crop.Size.Y * scale.Y))
            .Intersection(new Rect2I(0, 0, whole.GetWidth(), whole.GetHeight()));
        if (region.Size.X < 8 || region.Size.Y < 8) return;
        Image part = whole.GetRegion(region);
        part.Resize(232, 174, Image.Interpolation.Lanczos);
        _paperPictures[station] = part;
    }

    /// <summary>
    /// Where a station's picture is cut from the view: round its pin and flag
    /// (or its thread and tag) with the bone about it, or round the whole bone
    /// for "name the bone"; four by three, inside the view, and clear of the
    /// light and gyro balls in its corner where the pin allows.
    /// </summary>
    private Rect2 PaperPictureCrop()
    {
        Rect2 view = _viewArea.GetGlobalRect();
        Rect2 around;
        bool aid = _paperAid is { Visible: true } drawn && drawn.Look != Bones.View.PaperAid.Looks.None;
        if (aid)
        {
            Bones.View.PaperAid drawnAid = _paperAid!;
            around = new Rect2(drawnAid.At, Vector2.Zero);
            if (drawnAid.FlagRect.Size.X > 0f) around = around.Expand(drawnAid.FlagRect.Position).Expand(drawnAid.FlagRect.End);
            foreach (Vector2 point in drawnAid.Ring) around = around.Expand(point);
        }
        else if (_subject != null)
        {
            Aabb box = SubjectBox();
            List<Vector2> seen = new();
            for (int corner = 0; corner < 8; corner++)
                if (!_rig.Camera.IsPositionBehind(box.GetEndpoint(corner))) seen.Add(_rig.Camera.UnprojectPosition(box.GetEndpoint(corner)));
            around = seen.Count == 0 ? view : new Rect2(new Vector2(seen.Min(p => p.X), seen.Min(p => p.Y)), Vector2.Zero).Expand(new Vector2(seen.Max(p => p.X), seen.Max(p => p.Y)));
            around = around.Grow(Mathf.Max(around.Size.X, around.Size.Y) * 0.04f);
        }
        else around = view;
        // A pin's picture shows the bone round it: a third of the view's width at least.
        float w = aid ? Mathf.Max(Mathf.Max(around.Size.X * 1.5f, view.Size.X * 0.3f), 200f) : around.Size.X, h = aid ? around.Size.Y * 1.5f : around.Size.Y;
        if (w < h / 0.75f) w = h / 0.75f;
        else h = w * 0.75f;
        if (w > view.Size.X) (w, h) = (view.Size.X, view.Size.X * 0.75f);
        if (h > view.Size.Y) (w, h) = (view.Size.Y / 0.75f, view.Size.Y);
        Rect2 Inside(Vector2 from) => new(new Vector2(Mathf.Clamp(from.X, view.Position.X, Mathf.Max(view.Position.X, view.End.X - w)),
            Mathf.Clamp(from.Y, view.Position.Y, Mathf.Max(view.Position.Y, view.End.Y - h))), new Vector2(w, h));
        Rect2 crop = Inside(around.GetCenter() - new Vector2(w, h) / 2f);
        // Clear of the balls in the view's corner, when moving it keeps the pin in.
        if (_viewArea.GetNodeOrNull<Control>("ViewCorner/Balls") is { } balls && balls.IsVisibleInTree() && balls.GetGlobalRect().Grow(6f) is var ballsAt && crop.Intersects(ballsAt))
        {
            Rect2 left = Inside(new Vector2(ballsAt.Position.X - w, crop.Position.Y)), down = Inside(new Vector2(crop.Position.X, ballsAt.End.Y));
            if (!left.Intersects(ballsAt) && left.Encloses(around)) crop = left;
            else if (!down.Intersects(ballsAt) && down.Encloses(around)) crop = down;
            else if (!aid)
            {
                // The whole bone: cut down (still four by three) to the side of the balls or below them, whichever keeps more.
                float keptW = ballsAt.Position.X - crop.Position.X, keptH = crop.End.Y - ballsAt.End.Y;
                Rect2 bySide = keptW > 40f ? new Rect2(crop.Position.X, crop.GetCenter().Y - keptW * 0.375f, keptW, keptW * 0.75f) : new Rect2();
                Rect2 byFoot = keptH > 30f ? new Rect2(crop.GetCenter().X - keptH / 1.5f, ballsAt.End.Y, keptH / 0.75f, keptH) : new Rect2();
                Rect2 best = bySide.Area >= byFoot.Area ? bySide : byFoot;
                if (best.Area > 0f)
                {
                    (w, h) = (best.Size.X, best.Size.Y);
                    Rect2 placed = Inside(best.Position);
                    if (!placed.Intersects(ballsAt)) crop = placed;
                }
            }
        }
        return crop;
    }

    // ---- The answer sheet -------------------------------------------------------------------

    private Control? _paperSheetPage;
    private VBoxContainer _paperSheetCards = null!;
    private GridContainer _paperSheetGrid = null!;
    private Label _paperSheetWho = null!, _paperSheetLine = null!, _paperSheetSpelling = null!, _paperSheetScore = null!, _paperSheetOf = null!, _paperSheetKept = null!;
    private Label _paperSheetRight = null!, _paperSheetClose = null!, _paperSheetWrong = null!;
    private Button _paperSheetSave = null!, _paperSheetAgain = null!, _paperSheetBack = null!;
    private Button? _paperShrink;
    private readonly List<(int Station, Control Card)> _paperSheetCardList = new();
    private FileDialog? _paperSheetDialog;

    private Control BuildPaperSheetPage()
    {
        // ⤡ / ⤢ in the panel's heading: the sheet narrowed to the usual end of a session, or widened again.
        _paperShrink = new Button { Name = "PaperSheetWidth", Text = "⤡", Flat = true, FocusMode = Control.FocusModeEnum.None, Visible = false, CustomMinimumSize = new Vector2(34f, 30f) };
        _paperShrink.Pressed += PaperSheetWidth;
        if (_leftDock.FoldButton?.GetParent() is Control header)
        {
            header.AddChild(_paperShrink);
            header.MoveChild(_paperShrink, _leftDock.FoldButton.GetIndex());
        }

        ScrollContainer page = new() { Name = "PaperSheetPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        HBoxContainer body = new() { Name = "Body", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 16);
        page.AddChild(body);

        _paperSheetCards = new VBoxContainer { Name = "Sheet", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _paperSheetCards.AddThemeConstantOverride("separation", 10);
        HBoxContainer head = new() { Name = "Head" };
        head.AddThemeConstantOverride("separation", 12);
        _paperSheetWho = new Label { Name = "Who" };
        Look.FontSize(_paperSheetWho, 20);
        Look.MakeStrong(_paperSheetWho);
        head.AddChild(_paperSheetWho);
        _paperSheetLine = PlanQuiet("Line", "", 12);
        _paperSheetLine.VerticalAlignment = VerticalAlignment.Bottom;
        head.AddChild(_paperSheetLine);
        _paperSheetSpelling = new Label { Name = "Spelling", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Look.FontSize(_paperSheetSpelling, 12);
        _paperSheetSpelling.AddThemeStyleboxOverride("normal", Look.Box(Look.Field, 10, 4, Look.FieldLine));
        _paperSheetSpelling.TooltipText = Bones.Ui.Tips.Text("The spelling the paper was sat with: the paper's own, or the one chosen before it started");
        _paperSheetSpelling.MouseFilter = Control.MouseFilterEnum.Stop;
        head.AddChild(_paperSheetSpelling);
        _paperSheetCards.AddChild(head);
        _paperSheetGrid = new GridContainer { Name = "Stations", Columns = 4, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _paperSheetGrid.AddThemeConstantOverride("h_separation", 10);
        _paperSheetGrid.AddThemeConstantOverride("v_separation", 8);
        _paperSheetCards.AddChild(_paperSheetGrid);
        body.AddChild(_paperSheetCards);

        VBoxContainer side = new() { Name = "Side", CustomMinimumSize = new Vector2(Look.Px(290), 0f) };
        side.AddThemeConstantOverride("separation", 10);
        PanelContainer score = new() { Name = "Score" };
        score.AddThemeStyleboxOverride("panel", Look.Box(new Color("#1C2A2A"), 6, 11, Look.Accent));
        VBoxContainer scoreRows = new() { Name = "Rows" };
        scoreRows.AddThemeConstantOverride("separation", 4);
        _paperSheetScore = new Label { Name = "Marks" };
        Look.FontSize(_paperSheetScore, 30);
        Look.MakeStrong(_paperSheetScore);
        scoreRows.AddChild(_paperSheetScore);
        _paperSheetOf = PlanQuiet("Of", "", 12);
        scoreRows.AddChild(_paperSheetOf);
        HFlowContainer counts = new() { Name = "Counts" };
        counts.AddThemeConstantOverride("h_separation", 6);
        Label Chip(string name, Color dot)
        {
            Label chip = new() { Name = name };
            Look.FontSize(chip, 12);
            chip.AddThemeStyleboxOverride("normal", Look.Box(Look.Field, 10, 4, dot));
            counts.AddChild(chip);
            return chip;
        }
        _paperSheetRight = Chip("Right", Look.Accent);
        _paperSheetClose = Chip("Close", new Color("#D9A54A"));
        _paperSheetWrong = Chip("Wrong", new Color("#E08A7E"));
        scoreRows.AddChild(counts);
        _paperSheetKept = PlanQuiet("Kept", "", 12);
        scoreRows.AddChild(_paperSheetKept);
        score.AddChild(scoreRows);
        side.AddChild(score);
        Button Wide(string name, string text, string tip, System.Action pressed, bool strong = false)
        {
            Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(40)), TooltipText = Bones.Ui.Tips.Text(tip) };
            Look.FontSize(button, 15);
            if (strong) Look.MakeStrong(button);
            button.Pressed += pressed;
            side.AddChild(button);
            return button;
        }
        _paperSheetSave = Wide("Save", "Save the sheet…", "Save the answer sheet to hand in: a picture of it, and beside it the same lines as a CSV that a spreadsheet opens", AskWhereToSavePaperSheet, strong: true);
        _paperSheetAgain = Wide("Again", "Sit it again", "Sit this paper again from its first page: the same stations for a fixed paper, new ones for one drawn afresh", PaperSitAgain);
        _paperSheetBack = Wide("Back", "Back to the collection", "Leave the paper: the window is put as it was before it (Escape)", SessionEndBack);
        body.AddChild(side);
        _paperSheetPage = page;
        return page;
    }

    /// <summary>The window given to the answer sheet: the panel widened over it, as the planner is.</summary>
    private void WidenForPaperSheet()
    {
        if (_tableInPanel) PutRightEdgeBack();
        _leftPage = LeftStudy;
        _leftDock.Collapsed = false;
        _centreColumn.Visible = false;
        _rightDock.Visible = false;
        _leftDock.Fills = true;
    }

    private void NarrowFromPaperSheet()
    {
        _leftDock.Fills = false;
        _centreColumn.Visible = true;
        _rightDock.Visible = true;
    }

    /// <summary>The end of a paper: its answer sheet, widened (called as the end of the session is shown).</summary>
    private void ShowPaperSheetAtEnd()
    {
        if (!_paperSitting || _paperSheet == null) return;
        _paperSheetOn = true;
        WidenForPaperSheet();
        FillPaperSheet();
    }

    /// <summary>The paper's end is left: the window as it was, the paper gone.</summary>
    private void LeavePaperSheet()
    {
        if (_paperSheetOn) NarrowFromPaperSheet();
        _paperSheetOn = false;
        _paperSheet = null;
        _paperSitting = false;
        if (!_paperFirstOn) _paper = null;
        _paperPictures.Clear();
        _paperPictureTextures.Clear();
    }

    /// <summary>⤡ or ⤢: the sheet narrowed to the usual end (what was missed, with Show it), or widened again.</summary>
    private void PaperSheetWidth()
    {
        if (!_sessionEndOn || _paperSheet == null) return;
        _paperSheetOn = !_paperSheetOn;
        if (_paperSheetOn)
        {
            _sessionShown = null;
            _sessionShowWanted = null;
            LeaveQuestionView();
            _annotationLayer.ShowAnyway = null;
            WidenForPaperSheet();
            FillPaperSheet();
        }
        else NarrowFromPaperSheet();
        MarkSessionEndLines();
        ApplyLeftPage();
        UpdateStatus();
        DrawAnnotations();
        WindowChanged();
    }

    /// <summary>A station's card was clicked: the panel narrows and the station is shown on the bone, named.</summary>
    private void PaperSheetShow(int station)
    {
        if (_sessionOver is not { } over || !_sessionEndOn) return;
        StudyAnswer? answer = over.Answers.FirstOrDefault(a => a.Question.Station == station && a.Question.StationPart != 2) ?? over.Answers.FirstOrDefault(a => a.Question.Station == station);
        if (answer == null) return;
        if (_paperSheetOn)
        {
            _paperSheetOn = false;
            NarrowFromPaperSheet();
            ApplyLeftPage();
        }
        SessionShowIt(answer);
        WindowChanged();
    }

    /// <summary>Sit it again: from its first page, the end left.</summary>
    private void PaperSitAgain()
    {
        if (_paper is not { } paper) return;
        StudyPaper again = paper.Copy();
        SessionEndBack();
        OpenPaperFirst(again);
    }

    /// <summary>The mark's words and colours on the sheet.</summary>
    private static (string Words, Color Back, Color Ink) PaperMarkLook(SheetLine line) => line.Mark switch
    {
        AnswerMark.Right when line.Counted => ("✓ right", new Color("#1F3B39"), new Color("#7FD3C9")),
        AnswerMark.Close => (line.Counted ? "close ✓" : "close", new Color("#3A3222"), new Color("#E5BD6E")),
        _ => ("✗ wrong", new Color("#3A2626"), new Color("#F0A39A")),
    };

    private Texture2D? PaperPictureTexture(int station)
    {
        if (_paperPictureTextures.TryGetValue(station, out ImageTexture? made)) return made;
        if (!_paperPictures.TryGetValue(station, out Image? picture)) return null;
        ImageTexture texture = ImageTexture.CreateFromImage(picture);
        _paperPictureTextures[station] = texture;
        return texture;
    }

    /// <summary>Fill the sheet from the paper just sat: who, when, the spelling; a card a station; the marks and the buttons.</summary>
    private void FillPaperSheet()
    {
        if (_paperSheetPage == null || _paperSheet is not { } sheet) return;
        CultureInfo english = CultureInfo.InvariantCulture;
        _paperSheetWho.Text = sheet.Name.Length > 0 ? sheet.Name : sheet.Paper;
        string when = sheet.Started.ToString("ddd d MMM yyyy, HH:mm", english) + " to " + sheet.Ended.ToString("HH:mm", english);
        _paperSheetLine.Text = (sheet.Name.Length > 0 ? sheet.Paper + " · " : "") + (sheet.Fixed ? "fixed" : "drawn afresh") + $" · {sheet.Stations} {(sheet.Stations == 1 ? "station" : "stations")} · {when}";
        _paperSheetSpelling.Text = "Spelling: " + sheet.SpellingWords;
        foreach (Node old in _paperSheetGrid.GetChildren())
        {
            _paperSheetGrid.RemoveChild(old);
            old.QueueFree();
        }
        _paperSheetCardList.Clear();
        HashSet<int> reached = _sessionOver?.Answers.Select(a => a.Question.Station).ToHashSet() ?? new HashSet<int>();
        foreach (IGrouping<int, SheetLine> station in sheet.Lines.GroupBy(l => l.Station))
        {
            Control card = PaperSheetCard(station.Key, station.ToList(), reached.Contains(station.Key));
            _paperSheetGrid.AddChild(card);
            _paperSheetCardList.Add((station.Key, card));
        }
        _paperSheetScore.Text = $"{sheet.Marks} of {sheet.OutOf}";
        int two = sheet.TwoPartStations;
        _paperSheetOf.Text = $"marks · {sheet.Stations} {(sheet.Stations == 1 ? "station" : "stations")}"
            + (two == 0 ? "" : two == 1 ? ", one of them with two parts" : $", {PaperNumberWords(two)} of them with two parts");
        _paperSheetRight.Text = $"{sheet.RightCount} right";
        _paperSheetClose.Text = $"{sheet.CloseCount} close";
        _paperSheetWrong.Text = $"{sheet.WrongCount} wrong";
        _paperSheetKept.Text = sheet.Counted ? "Counted in your results." : "A practice paper: nothing was kept.";
        _paperSheetAgain.Disabled = _paper == null;
    }

    private static string PaperNumberWords(int n) => n switch
    {
        2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten",
        _ => n.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>One station's card: its picture as it started, its number and how it was pinned, then each part's right answer, the answer given, the mark and a note.</summary>
    private Control PaperSheetCard(int station, List<SheetLine> lines, bool reached)
    {
        PanelContainer card = new() { Name = $"Station{station}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Stop };
        card.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 6, 7, Look.Line));
        card.TooltipText = Bones.Ui.Tips.Text(reached ? $"Show station {station} on the bone, named: the panel narrows to the usual end of the paper" : $"Station {station} was not reached: there is nothing to show");
        if (reached)
        {
            card.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) PaperSheetShow(station);
            };
        }
        HBoxContainer row = new() { Name = "Row", MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 9);
        PanelContainer frame = new() { Name = "Picture", CustomMinimumSize = new Vector2(Look.Px(116), Look.Px(87)), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", Look.Box(new Color("#16181C"), 4, 0, Look.Line));
        TextureRect picture = new()
        {
            Name = "View", Texture = PaperPictureTexture(station), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(Look.Px(116), Look.Px(87)), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        frame.AddChild(picture);
        row.AddChild(frame);
        VBoxContainer words = new() { Name = "Words", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 2);
        HBoxContainer head = new() { Name = "Head", MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 6);
        Label number = new() { Name = "Number", Text = station.ToString(CultureInfo.InvariantCulture), HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(Look.Px(20), Look.Px(20)) };
        Look.FontSize(number, 11);
        Look.MakeStrong(number);
        number.AddThemeColorOverride("font_color", Look.Window);
        number.AddThemeStyleboxOverride("normal", Look.Box(Look.TextOnChosen, 4, 3));
        head.AddChild(number);
        Label how = PlanQuiet("How", lines[0].How, 11);
        how.AutowrapMode = TextServer.AutowrapMode.Off;
        how.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        how.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(how);
        Label Mark(SheetLine line)
        {
            (string text, Color back, Color ink) = PaperMarkLook(line);
            Label mark = new() { Name = "Mark", Text = text, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            Look.FontSize(mark, 11);
            Look.MakeStrong(mark);
            mark.AddThemeColorOverride("font_color", ink);
            mark.AddThemeStyleboxOverride("normal", Look.Box(back, 4, 3));
            return mark;
        }
        bool two = lines.Count > 1;
        if (!two) head.AddChild(Mark(lines[0]));
        words.AddChild(head);
        foreach (SheetLine line in lines)
        {
            HBoxContainer rightRow = new() { Name = "Right" + line.Part, MouseFilter = Control.MouseFilterEnum.Ignore };
            rightRow.AddThemeConstantOverride("separation", 6);
            Label right = new() { Name = "Answer", Text = (two ? (line.Part == 2 ? "b  " : "a  ") : "") + line.Right, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Look.FontSize(right, 13);
            Look.MakeStrong(right);
            rightRow.AddChild(right);
            if (two) rightRow.AddChild(Mark(line));
            words.AddChild(rightRow);
            Label you = PlanQuiet("You", "you: " + (line.Given.Length > 0 ? line.Given : "—"), 12);
            words.AddChild(you);
            if (line.Note.Length > 0)
            {
                Label note = PlanQuiet("Note", line.Note, 11);
                if (line.Mark == AnswerMark.Close) note.AddThemeColorOverride("font_color", new Color("#E5BD6E"));
                words.AddChild(note);
            }
        }
        row.AddChild(words);
        card.AddChild(row);
        return card;
    }

    // ---- Save the sheet… --------------------------------------------------------------------

    private void AskWhereToSavePaperSheet()
    {
        if (_paperSheet is not { } sheet || !IsInsideTree()) return;
        if (_paperSheetSavedOverride is { } path)
        {
            _ = SavePaperSheetTo(path);
            return;
        }
        if (_paperSheetDialog == null)
        {
            _paperSheetDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.png ; A picture of the sheet (PNG), with its CSV beside it" },
                Size = new Vector2I(900, 600),
                Title = "Save the answer sheet",
            };
            _paperSheetDialog.FileSelected += chosen => _ = SavePaperSheetTo(chosen);
            AddChild(_paperSheetDialog);
        }
        _paperSheetDialog.CurrentFile = sheet.FileStem() + ".png";
        _paperSheetDialog.PopupCentered();
    }

    /// <summary>The sheet saved as a picture (".png" added when the name has none) and, beside it, the same lines as a CSV; the person is told either way.</summary>
    private async Task<bool> SavePaperSheetTo(string path)
    {
        if (_paperSheet is not { } sheet) return false;
        if (Path.GetExtension(path).Length == 0) path += ".png";
        string csv = Path.ChangeExtension(path, ".csv");
        bool csvSaved, pictureSaved;
        try
        {
            File.WriteAllText(csv, sheet.ToCsv(), new System.Text.UTF8Encoding(true));
            csvSaved = true;
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            csvSaved = false;
        }
        _paperSheetSave.Disabled = true;
        Image? picture = await PaperSheetImage(sheet);
        _paperSheetSave.Disabled = false;
        try
        {
            pictureSaved = SavePicture(picture, path);
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            pictureSaved = false;
        }
        Notice(pictureSaved && csvSaved ? $"Saved the answer sheet as {path}, and its lines as {Path.GetFileName(csv)} beside it."
            : csvSaved ? $"Saved the answer sheet's lines as {csv}; its picture could not be made here."
            : $"Could not save the answer sheet as {path}: the folder may not be writable.");
        return csvSaved;
    }

    /// <summary>
    /// The sheet as a picture to hand in, on white as a printed page: who,
    /// the paper, when, the spelling and the marks; then each station with its
    /// picture as it started, its right answer, the answer given and the mark.
    /// Null where there is no window to draw with.
    /// </summary>
    private async Task<Image?> PaperSheetImage(PaperSheet sheet)
    {
        const int width = 1600, margin = 48, columns = 4, gap = 16, pictureW = 140, pictureH = 105, lineH = 21, big = 34, middle = 20, small = 16, smaller = 14;
        float cardW = (width - 2 * margin - (columns - 1) * gap) / (float)columns;
        float textX = pictureW + 12, textW = cardW - textX - 6;
        CultureInfo english = CultureInfo.InvariantCulture;
        List<SheetPart> parts = new();
        float y = margin;
        string who = sheet.Name.Length > 0 ? sheet.Name : sheet.Paper;
        parts.Add(new SheetPart(new Rect2(margin, y, width - 2 * margin, big * 1.4f), Words: who, FontSize: big));
        y += big * 1.5f;
        string when = sheet.Started.ToString("ddd d MMM yyyy, HH:mm", english) + " to " + sheet.Ended.ToString("HH:mm", english);
        string line = (sheet.Name.Length > 0 ? sheet.Paper + " · " : "") + (sheet.Fixed ? "fixed" : "drawn afresh") + $" · {sheet.Stations} stations · {when} · Spelling: {sheet.SpellingWords}";
        parts.Add(new SheetPart(new Rect2(margin, y, width - 2 * margin, middle * 1.4f * LinesFor(line, width - 2 * margin, middle)), Words: line, FontSize: middle));
        y += middle * 1.45f * LinesFor(line, width - 2 * margin, middle);
        string marks = $"{sheet.Marks} of {sheet.OutOf} marks · {sheet.RightCount} right · {sheet.CloseCount} close · {sheet.WrongCount} wrong · " + (sheet.Counted ? "counted in results" : "a practice paper");
        parts.Add(new SheetPart(new Rect2(margin, y, width - 2 * margin, middle * 1.4f), Words: marks, FontSize: middle));
        y += middle * 2.2f;

        List<IGrouping<int, SheetLine>> stations = sheet.Lines.GroupBy(l => l.Station).ToList();
        for (int start = 0; start < stations.Count; start += columns)
        {
            float rowHeight = pictureH;
            for (int c = 0; c < columns && start + c < stations.Count; c++)
            {
                IGrouping<int, SheetLine> station = stations[start + c];
                float x = margin + c * (cardW + gap);
                if (_paperPictures.TryGetValue(station.Key, out Image? picture))
                {
                    Image fitted = (Image)picture.Duplicate();
                    fitted.Resize(pictureW, pictureH, Image.Interpolation.Lanczos);
                    parts.Add(new SheetPart(new Rect2(x, y, pictureW, pictureH), Picture: fitted));
                }
                float ty = y;
                void Line(string words, int size)
                {
                    int count = LinesFor(words, textW, size);
                    parts.Add(new SheetPart(new Rect2(x + textX, ty, textW, count * size * 1.35f), Words: words, FontSize: size));
                    ty += count * size * 1.35f;
                }
                List<SheetLine> lines = station.ToList();
                bool two = lines.Count > 1;
                Line($"{station.Key} · {lines[0].How}" + (two ? "" : " · " + PaperMarkLook(lines[0]).Words), smaller);
                foreach (SheetLine part in lines)
                {
                    Line((two ? (part.Part == 2 ? "b  " : "a  ") : "") + part.Right + (two ? " · " + PaperMarkLook(part).Words : ""), small);
                    Line("you: " + (part.Given.Length > 0 ? part.Given : "—"), smaller);
                    if (part.Note.Length > 0) Line(part.Note, smaller - 2);
                }
                rowHeight = Mathf.Max(rowHeight, ty - y);
            }
            y += rowHeight + lineH;
        }
        int height = Mathf.CeilToInt(y + margin - lineH);
        return await ComposeSheet(new Vector2I(width, height), PictureBackground.White, parts, null);
    }

    // ---- A paper's menu ---------------------------------------------------------------------

    private PopupMenu? _paperMenu;
    private string _paperMenuId = "";
    private ConfirmationDialog? _paperNameDialog, _paperRemoveDialog;
    private LineEdit _paperNameBox = null!;
    private string _paperRenaming = "", _paperRemoving = "";
    private FileDialog? _paperFileSaveDialog;
    private StudyPaper? _paperFileSaving;
    private const int PaperSit = 1, PaperChange = 2, PaperSave = 3, PaperDuplicate = 4, PaperRename = 5, PaperUp = 6, PaperDown = 7, PaperRemove = 8, PaperCopyMine = 9;

    /// <summary>A paper's ⋯: sit it, change it, save it to a file, and the lines a saved session has.</summary>
    private void OpenPaperMenu(string id, Vector2 at)
    {
        if (FindStudyPaper(id) is not { } paper) return;
        if (_paperMenu == null)
        {
            _paperMenu = new PopupMenu { Name = "PaperMenu" };
            _paperMenu.IdPressed += item => DoPaperMenu(_paperMenuId, (int)item);
            AddChild(_paperMenu);
        }
        _paperMenuId = id;
        PopupMenu menu = _paperMenu;
        menu.Clear();
        void Line(string text, int item, string tip, bool disabled = false)
        {
            menu.AddItem(text, item);
            int index = menu.ItemCount - 1;
            menu.SetItemDisabled(index, disabled);
            menu.SetItemTooltip(index, Bones.Ui.Tips.Text(tip));
        }
        bool readyMade = paper.ReadyMade;
        menu.AddSeparator(paper.Name.ToUpperInvariant());
        Line("Sit it", PaperSit, "Open the paper's first page: what it asks, how long, the bell, its spelling; then start it (a click on the paper does the same)");
        if (readyMade) Line("Make a copy of my own", PaperCopyMine, "A copy of this ready-made paper among your own, to rename, move or save to a file");
        else Line("Change it…", PaperChange, "Change this paper: its choices and stations, widened over the window as Make a paper… is; Save the paper keeps the changes");
        Line("Save to a file…", PaperSave, "Save this paper to a file to give to a classmate, a study group or a class: its stations and its maker's note, never answers, results or anyone's name");
        if (!readyMade)
        {
            Line("Duplicate", PaperDuplicate, "A copy of this paper under a new name");
            Line("Rename…", PaperRename, "Give this paper another name");
            int place = _studyFile.Papers.FindIndex(p => p.Id == id);
            menu.AddSeparator();
            Line("Move up", PaperUp, "Move this paper up your list", place <= 0);
            Line("Move down", PaperDown, "Move this paper down your list", place < 0 || place >= _studyFile.Papers.Count - 1);
            menu.AddSeparator();
            Line("Remove…", PaperRemove, "Remove this paper, after asking. Your results stay");
        }
        menu.Popup(new Rect2I((Vector2I)at, Vector2I.Zero));
    }

    /// <summary>A line of a paper's menu.</summary>
    private void DoPaperMenu(string id, int item)
    {
        if (FindStudyPaper(id) is not { } paper) return;
        switch (item)
        {
            case PaperSit:
                OpenPaperFirst(paper);
                return;
            case PaperChange when !paper.ReadyMade:
                OpenMakePaper(id);
                return;
            case PaperCopyMine:
            case PaperDuplicate:
                _studyFile.DuplicatePaper(paper, _studyReadyPapers);
                break;
            case PaperSave:
                AskWhereToSavePaperFile(paper);
                return;
            case PaperRename when !paper.ReadyMade:
                AskPaperName(id);
                return;
            case PaperUp when !paper.ReadyMade:
                _studyFile.MovePaper(id, -1);
                break;
            case PaperDown when !paper.ReadyMade:
                _studyFile.MovePaper(id, 1);
                break;
            case PaperRemove when !paper.ReadyMade:
                AskToRemovePaper(id);
                return;
            default:
                return;
        }
        PapersChanged();
    }

    /// <summary>The person's papers changed: kept at once, and shown on the Study panel.</summary>
    private void PapersChanged()
    {
        SaveStudyFile();
        ShowStudyWords();
    }

    private void AskPaperName(string id)
    {
        if (!IsInsideTree() || _studyFile.FindPaper(id) is not { } paper) return;
        if (_paperNameDialog == null)
        {
            _paperNameDialog = new ConfirmationDialog { Name = "PaperName", Unresizable = false, CancelButtonText = "Cancel", OkButtonText = "Rename", MinSize = new Vector2I(Look.Px(460), 0) };
            _paperNameBox = new LineEdit
            {
                Name = "NameBox", MaxLength = StudyPaper.LongestName, PlaceholderText = "A name for the paper",
                TooltipText = Bones.Ui.Tips.Text("The paper's name, as it is listed and printed on its answer sheet. A name already used gets a number after it"),
            };
            Look.FontSize(_paperNameBox, 15);
            _paperNameDialog.AddChild(_paperNameBox);
            _paperNameDialog.RegisterTextEnter(_paperNameBox);
            _paperNameDialog.Confirmed += () =>
            {
                string name = _paperNameBox.Text.Trim();
                if (name.Length > 0 && _studyFile.RenamePaper(_paperRenaming, name, _studyReadyPapers)) PapersChanged();
            };
            AddChild(_paperNameDialog);
        }
        _paperRenaming = id;
        _paperNameDialog.Title = $"Rename \"{paper.Name}\"";
        _paperNameBox.Text = paper.Name;
        _paperNameDialog.PopupCentered();
        _paperNameBox.GrabFocus();
        _paperNameBox.SelectAll();
    }

    private void AskToRemovePaper(string id)
    {
        if (!IsInsideTree() || _studyFile.FindPaper(id) is not { } paper) return;
        if (_paperRemoveDialog == null)
        {
            _paperRemoveDialog = new ConfirmationDialog
            {
                Name = "PaperRemove", Unresizable = false, Title = "Remove an exam paper", OkButtonText = "Remove it", CancelButtonText = "Keep it", DialogAutowrap = true, MinSize = new Vector2I(Look.Px(480), 0),
            };
            _paperRemoveDialog.Confirmed += () =>
            {
                if (_studyFile.RemovePaper(_paperRemoving)) PapersChanged();
            };
            AddChild(_paperRemoveDialog);
        }
        _paperRemoving = id;
        _paperRemoveDialog.DialogText = $"Remove the exam paper \"{paper.Name}\"?\n\nIts stations will be gone; your results stay. This cannot be taken back.";
        _paperRemoveDialog.PopupCentered();
    }

    // ---- Files: a paper saved to one, a paper or a session brought in from one --------------------

    private void AskWhereToSavePaperFile(StudyPaper paper)
    {
        if (!IsInsideTree()) return;
        _paperFileSaving = paper.Copy();
        if (_paperFileSaveDialog == null)
        {
            _paperFileSaveDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.json ; An exam paper or a study session (.json)" },
                Size = new Vector2I(900, 600),
                Title = "Save the paper to a file",
            };
            _paperFileSaveDialog.FileSelected += path => SavePaperFileTo(path);
            AddChild(_paperFileSaveDialog);
        }
        _paperFileSaveDialog.CurrentFile = StudyFile.FileName(paper.Name);
        _paperFileSaveDialog.PopupCentered();
    }

    /// <summary>The paper written to a file to give someone: its stations and note, nothing of the person's own.</summary>
    private bool SavePaperFileTo(string path)
    {
        if (_paperFileSaving is not { } paper) return false;
        if (Path.GetExtension(path).Length == 0) path += StudyFile.Extension;
        try
        {
            File.WriteAllText(path, StudyFile.Write(System.Array.Empty<SavedSession>(), new[] { paper }));
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            Notice($"Could not save \"{paper.Name}\" as {path}: the folder may not be writable.");
            return false;
        }
        Notice($"Saved \"{paper.Name}\" as {path}: give it to whoever is to sit it; Open a file… on their Study panel brings it in.");
        return true;
    }

    private FileDialog? _studyFileOpenDialog;
    private ConfirmationDialog? _fromFileDialog;
    private Label _fromFileName = null!, _fromFileLine = null!, _fromFileNote = null!, _fromFileWarning = null!;
    private Control _fromFileNoteBox = null!;
    private Button? _fromFileNow;
    private StudyFile? _fromFile;
    private string _fromFileCalled = "";

    /// <summary>Open a file…: a paper or a session someone gave, shown before it is added.</summary>
    private void AskForStudyFile()
    {
        if (!IsInsideTree()) return;
        if (_studyFileOpenDialog == null)
        {
            _studyFileOpenDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.OpenFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.json ; An exam paper or a study session (.json)" },
                Size = new Vector2I(900, 600),
                Title = "Open a paper or a session",
            };
            _studyFileOpenDialog.FileSelected += path => ReadStudyFileFrom(path);
            AddChild(_studyFileOpenDialog);
        }
        _studyFileOpenDialog.PopupCentered();
    }

    /// <summary>Read the file and say what it holds: a paper (what of it can be sat here), a session, or several; nothing is added until asked.</summary>
    private bool ReadStudyFileFrom(string path)
    {
        string called = Path.GetFileName(path);
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            Notice($"Could not read {called}: {e.Message}");
            return false;
        }
        StudyFile file = StudyFile.Read(text, out string problem);
        if (file.Papers.Count + file.Sessions.Count == 0)
        {
            Notice($"{called}: {(problem.Length > 0 ? problem : "it holds no study session and no exam paper.")}");
            return false;
        }
        _fromFile = file;
        _fromFileCalled = called;
        ShowFromFile(problem);
        return true;
    }

    private void ShowFromFile(string problem)
    {
        if (_fromFile is not { } file || !IsInsideTree() || _pack == null) return;
        if (_fromFileDialog == null)
        {
            _fromFileDialog = new ConfirmationDialog { Name = "FromFile", Unresizable = false, CancelButtonText = "Cancel", MinSize = new Vector2I(Look.Px(560), 0) };
            VBoxContainer rows = new() { Name = "Rows" };
            rows.AddThemeConstantOverride("separation", 6);
            _fromFileName = new Label { Name = "Name", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            Look.FontSize(_fromFileName, 17);
            Look.MakeStrong(_fromFileName);
            rows.AddChild(_fromFileName);
            _fromFileLine = PlanQuiet("Line", "", 13);
            rows.AddChild(_fromFileLine);
            PanelContainer note = new() { Name = "Note" };
            note.AddThemeStyleboxOverride("panel", Look.Box(Look.Field, 6, 9));
            VBoxContainer noteRows = new() { Name = "Rows" };
            noteRows.AddChild(PlanQuiet("From", "From its maker:", 11));
            _fromFileNote = new Label { Name = "Words", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            Look.FontSize(_fromFileNote, 13);
            noteRows.AddChild(_fromFileNote);
            note.AddChild(noteRows);
            _fromFileNoteBox = note;
            rows.AddChild(note);
            _fromFileWarning = PlanQuiet("Warning", "", 13);
            _fromFileWarning.AddThemeColorOverride("font_color", Look.Warning);
            rows.AddChild(_fromFileWarning);
            _fromFileDialog.AddChild(rows);
            _fromFileNow = _fromFileDialog.AddButton("Sit it now", right: false, action: "sit");
            _fromFileNow.TooltipText = Bones.Ui.Tips.Text("Open it now without adding it to your own: a paper on its first page, a session at once");
            _fromFileDialog.CustomAction += action =>
            {
                if (action.ToString() != "sit") return;
                _fromFileDialog.Hide();
                FromFileNow();
            };
            _fromFileDialog.Confirmed += FromFileAdd;
            AddChild(_fromFileDialog);
        }
        bool onePaper = file.Papers.Count == 1 && file.Sessions.Count == 0, oneSession = file.Sessions.Count == 1 && file.Papers.Count == 0;
        Button? now = _fromFileNow;
        List<string> warnings = new();
        if (problem.Length > 0) warnings.Add(problem);
        if (onePaper)
        {
            StudyPaper paper = file.Papers[0];
            _fromFileDialog.Title = "A paper from a file · " + _fromFileCalled;
            _fromFileName.Text = paper.Name;
            _fromFileLine.Text = paper.Describe() + " · spelling " + StudyPapers.SpellingName(paper.Spelling) + (paper.Counted ? "" : " · practice");
            _fromFileNote.Text = paper.Note;
            _fromFileNoteBox.Visible = paper.Note.Length > 0;
            List<PaperStation> missing = StudyFile.Missing(paper, ReadStudyScans(StudyScanSources().Where(s => paper.Stations.Any(p => p.Scan == s.Specimen.Id))));
            if (missing.Count > 0)
            {
                int can = paper.Stations.Count - missing.Count;
                string which = string.Join(", ", missing.Select(s => _pack.Specimens.Any(x => x.Id == s.Scan) ? $"{s.Mark} on {s.Scan}" : s.Scan).Distinct().Take(4));
                warnings.Add($"{(missing.Count == 1 ? "1 station is" : $"{missing.Count} stations are")} on a scan or a mark you do not have ({which}): "
                    + $"{(missing.Count == 1 ? "it is" : "they are")} left out. {(can == 1 ? "1 station" : $"{can} stations")} can be sat.");
            }
            _fromFileDialog.OkButtonText = "Add it to my papers";
            if (now != null) { now.Text = "Sit it now"; now.Visible = true; now.Disabled = paper.Draw == StationDraw.Fixed && missing.Count >= paper.Stations.Count; }
        }
        else if (oneSession)
        {
            SavedSession session = file.Sessions[0];
            _fromFileDialog.Title = "A session from a file · " + _fromFileCalled;
            _fromFileName.Text = session.Name;
            _fromFileLine.Text = StudyPlanner.Describe(_pack, session.Options);
            _fromFileNote.Text = session.About;
            _fromFileNoteBox.Visible = session.About.Length > 0;
            _fromFileDialog.OkButtonText = "Add it to my sessions";
            if (now != null) { now.Text = "Start it now"; now.Visible = true; now.Disabled = false; }
        }
        else
        {
            _fromFileDialog.Title = "From a file · " + _fromFileCalled;
            _fromFileName.Text = string.Join(" · ", new[]
            {
                file.Papers.Count == 0 ? "" : file.Papers.Count == 1 ? "1 exam paper" : $"{file.Papers.Count} exam papers",
                file.Sessions.Count == 0 ? "" : file.Sessions.Count == 1 ? "1 study session" : $"{file.Sessions.Count} study sessions",
            }.Where(s => s.Length > 0));
            _fromFileLine.Text = string.Join(", ", file.Papers.Select(p => p.Name).Concat(file.Sessions.Select(s => s.Name)).Take(8));
            _fromFileNoteBox.Visible = false;
            _fromFileDialog.OkButtonText = "Add them";
            if (now != null) now.Visible = false;
        }
        _fromFileWarning.Text = string.Join("\n", warnings);
        _fromFileWarning.Visible = warnings.Count > 0;
        _fromFileDialog.PopupCentered();
    }

    /// <summary>Add what the file holds to the person's own, under names not already used.</summary>
    private void FromFileAdd()
    {
        if (_fromFile is not { } file) return;
        (int sessions, int papers) = _studyFile.AddFrom(file, _studyReadyMade, _studyReadyPapers);
        _fromFile = null;
        SaveStudyFile();
        ShowStudyWords();
        Notice($"From {_fromFileCalled}: " + string.Join(" and ", new[]
        {
            papers == 0 ? "" : papers == 1 ? "1 exam paper" : $"{papers} exam papers",
            sessions == 0 ? "" : sessions == 1 ? "1 study session" : $"{sessions} study sessions",
        }.Where(s => s.Length > 0)) + " added to your own on the Study panel.");
    }

    /// <summary>Sit it now (or Start it now): without adding it.</summary>
    private void FromFileNow()
    {
        if (_fromFile is not { } file) return;
        _fromFile = null;
        if (file.Papers.Count == 1) OpenPaperFirst(file.Papers[0]);
        else if (file.Sessions.Count == 1) StartStudySession(file.Sessions[0].Options, file.Sessions[0].Name);
    }
}
