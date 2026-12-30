// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The study mode's Stage 8, second sitting (S5-make, approved with the
/// answers, D-259): Make a paper… on the Study panel, and Change it…
/// on one of one's own papers. The planner's look widened over the window,
/// with a paper's own choices: column 1 is the planner's own (what the
/// stations are drawn from); then the stations (how many, fixed or drawn
/// afresh, what each asks, pins, time, turning); how it is sat (the bell,
/// spelling, the answer sheet, its name and note; Save the paper, Sit it
/// now); and a fixed paper's stations as small views, each as it will start,
/// one chosen to change: what it asks, its second part and the answers to
/// accept, its pin, Draw another, Show it on the bone, Remove, ↑ ↓.
/// </summary>
public partial class Main
{
    private const string MakeTitle = "Make an exam paper";

    /// <summary>The planner shows a paper being made, not a session's choices.</summary>
    private bool _makeOn;
    /// <summary>The paper being made, as it stands (put right only when saved); its From is the planner's column 1 while it is on show.</summary>
    private StudyPaper _makePaper = new();
    /// <summary>The paper of one's own being changed (Change it…), or "" for a new one.</summary>
    private string _makeOwnId = "";
    /// <summary>The paper as it was opened: Put the choices back returns to it.</summary>
    private StudyPaper _makeStart = new();
    /// <summary>Saved, or unchanged since opened: nothing to keep when the maker is left.</summary>
    private bool _makeSaved = true;
    /// <summary>A paper left unsaved (⤡, another page, Show it on the bone, Sit it now): Make a paper…, or Change it… on the same paper, comes back to it while Bones runs.</summary>
    private (StudyPaper Paper, StudyPaper Start, string OwnId)? _makeKept;
    /// <summary>The planner's own choices while the maker borrows its page.</summary>
    private (StudyOptions Options, StudyOptions Start, string From)? _makeStash;
    private int _makeChosen = -1;
    /// <summary>The choices the stations on show were drawn with; whether any was changed by hand since.</summary>
    private string _makeDrawnWith = "";
    private bool _makeTouched;
    private sealed record MakeCounted(StudyPapers.PaperReach Reach, List<PaperStation>? Drawn, string DrawnWith, List<StudyScan> Scans);
    private Task<MakeCounted>? _makeCounting;
    private bool _makeCountDue, _makeDrawDue;
    private MakeCounted? _makeCounted;
    private int _makeCountsDone;
    private System.Random _makeRandom = new();
    /// <summary>Show it on the bone: the mark of the station shown, made visible until another scan or the maker.</summary>
    private (string Scan, string Mark)? _makeShowWanted;
    private HashSet<string>? _makeShowing;

    private readonly List<Control> _planColumns = new(), _makeColumns = new();
    private readonly List<System.Action> _makeShows = new();
    private ChoiceRow _makeCount = null!, _makeDraw = null!, _makeSide = null!, _makeArea = null!, _makeSeconds = null!, _makeTwoSeconds = null!, _makeTurning = null!, _makeSpelling = null!;
    private CheckBox _makeNameMarks = null!, _makeNameBones = null!, _makeSecondParts = null!, _makeFactParts = null!, _makeAskName = null!, _makeCountsTick = null!;
    private Label _makeMarksCount = null!, _makeBonesCount = null!, _makeSecondsCount = null!, _makeFactsCount = null!, _makeHeading = null!, _makeHeadingNote = null!, _makeStale = null!, _makeAfresh = null!, _makeSaveWhy = null!;
    private LineEdit _makeName = null!;
    private TextEdit _makeNote = null!;
    private Button _makeSave = null!, _makeSit = null!, _makeRedraw = null!;
    private GridContainer _makeGrid = null!;
    private PanelContainer _makeDetail = null!;
    private Label _makeDetailNumber = null!, _makeDetailName = null!, _makeDetailScan = null!, _makeDetailWarning = null!;
    private ChoiceRow _makeAsks = null!, _makePin = null!, _makeMayTurn = null!, _makeSecondFrom = null!, _makeSecondKind = null!;
    private LineEdit _makeSecondQuestion = null!, _makeSecondAnswers = null!;
    private Control _makeSecondLine = null!, _makeAnswersLine = null!, _makeMayTurnLine = null!, _makeSecondFromLine = null!, _makeSecondKindLine = null!;
    private Button _makeAnother = null!, _makeShowIt = null!, _makeRemove = null!, _makeUp = null!, _makeDown = null!;
    private Label _makeFoot = null!;

    // ---- Opening and leaving -----------------------------------------------------------------

    /// <summary>
    /// Make a paper… (ownId empty) or Change it… on one of one's own papers:
    /// the planner widened over the window with the paper's own choices. A
    /// paper left unsaved earlier in this sitting is shown again as it was left.
    /// </summary>
    private void OpenMakePaper(string ownId = "")
    {
        if (_pack == null || _planPage == null || StudySessionOn) return;
        LoadStudyFiles();
        StudyPaper? own = ownId.Length > 0 ? _studyFile.FindPaper(ownId) : null;
        if (ownId.Length > 0 && own == null) return;
        if (_sessionEndOn) LeaveSessionEnd();
        if (_makeOn) LeaveMake();
        else if (_planOpen) PutWindowBackFromPlan();
        BeginPlanOnce();
        if (_makeKept is { } kept && kept.OwnId == ownId)
        {
            _makePaper = kept.Paper;
            _makeStart = kept.Start;
            _makeSaved = false;
            // Kept stations are the person's: they are drawn again only when asked.
            _makeTouched = true;
            _makeDrawnWith = StudyPapers.DrawnWith(_makePaper);
        }
        else
        {
            _makePaper = own?.CopyAsItStands() ?? NewMakePaper();
            _makePaper.ReadyMade = false;
            _makeStart = _makePaper.CopyAsItStands();
            _makeSaved = true;
            // A paper's own stations are kept as they are; a new fixed paper's are drawn at once.
            _makeTouched = own != null;
            _makeDrawnWith = own != null ? StudyPapers.DrawnWith(_makePaper) : "";
        }
        _makeKept = null;
        _makeOwnId = ownId;
        _makeChosen = _makePaper.Stations.Count > 0 ? 0 : -1;
        _makeCounted = null;
        _makeStash = (_planOptions, _planStart, _planFrom);
        _planOptions = _makePaper.From;
        _planStart = _makeStart.From.Copy();
        _makeOn = true;
        ShowMakeColumns();
        WidenPlan();
        ApplyLeftPage();
        ShowPlan();
        StartMakeCount(draw: _makePaper.Draw == StationDraw.Fixed && !_makeTouched);
        WindowChanged();
    }

    /// <summary>A new paper: fixed, twenty stations from the whole collection, everything else as Bones starts, under a name not yet used.</summary>
    private StudyPaper NewMakePaper() => new()
    {
        Name = _studyFile.PaperNameFor("Exam paper", _studyReadyPapers),
        Draw = StationDraw.Fixed,
        Count = 20,
        From = new StudyOptions(),
    };

    /// <summary>The maker is left (⤡, another page, the planner, a paper sat now): the planner's own choices back, an unsaved paper kept for later in this sitting.</summary>
    private void LeaveMake()
    {
        if (!_makeOn) return;
        _makePaper.From = _planOptions;
        _makeKept = _makeSaved ? null : (_makePaper, _makeStart, _makeOwnId);
        if (_makeStash is { } stash)
        {
            _planOptions = stash.Options;
            _planStart = stash.Start;
            _planFrom = stash.From;
        }
        _makeStash = null;
        _makeOn = false;
        _makeCounting = null;
        _makeCountDue = _makeDrawDue = false;
        ShowMakeColumns();
        ForgetMakeViews();
    }

    /// <summary>The planner's columns or the maker's on show.</summary>
    private void ShowMakeColumns()
    {
        foreach (Control column in _planColumns) column.Visible = !_makeOn;
        if (_planWhatHeading != null) _planWhatHeading.Text = _makeOn ? "1 · WHAT THE STATIONS ARE DRAWN FROM" : "1 · WHAT TO STUDY";
        foreach (Control column in _makeColumns) column.Visible = _makeOn;
        if (_planShrink != null)
            _planShrink.TooltipText = Bones.Ui.Tips.Text(_makeOn
                ? "Back to the Study panel: the window as it was. A paper not saved is kept until Bones closes: Make a paper… comes back to it"
                : "Back to the Study panel: the window as it was. Your choices stay as they are until Bones closes; Save these choices as… keeps them");
        if (_planBack != null)
            _planBack.TooltipText = Bones.Ui.Tips.Text(_makeOn
                ? "Put the paper back as it was opened: every choice, its stations, its name and note"
                : "Put every choice back as it was when the planner started from these: the saved session you chose, the last session you started, or Bones's own");
    }

    /// <summary>The words beside the heading's title while a paper is being made: its name, and whose it is.</summary>
    private string MakeSubtitle() => (_makePaper.Name.Trim().Length > 0 ? _makePaper.Name.Trim() : "Exam paper")
        + (_makeOwnId.Length == 0 ? " · new, not saved" : _makeSaved ? " · yours" : " · yours, changed");

    /// <summary>Put the paper back as it was opened.</summary>
    private void MakePutBack()
    {
        _makePaper = _makeStart.CopyAsItStands();
        _planOptions = _makePaper.From;
        _makeChosen = _makePaper.Stations.Count > 0 ? 0 : -1;
        _makeTouched = _makeOwnId.Length > 0;
        _makeDrawnWith = _makeTouched ? StudyPapers.DrawnWith(_makePaper) : "";
        _makeSaved = true;
        ApplyLeftPage();
        ShowPlan();
        StartMakeCount(draw: _makePaper.Draw == StationDraw.Fixed && !_makeTouched);
    }

    private bool MakeChangedFromStart()
    {
        _makePaper.From = _planOptions;
        return _makePaper.Snapshot() != _makeStart.Snapshot();
    }

    /// <summary>A choice of the paper changed: shown, counted again, and its stations drawn again while none was changed by hand.</summary>
    private void MakeChanged(bool stations = false)
    {
        if (!_makeOn) return;
        _makePaper.From = _planOptions;
        if (stations) _makeTouched = true;
        _makeSaved = !MakeChangedFromStart();
        bool redraw = _makePaper.Draw == StationDraw.Fixed && !_makeTouched && StudyPapers.DrawnWith(_makePaper) != _makeDrawnWith;
        StartMakeCount(draw: redraw);
        ApplyLeftPage();
        ShowPlan();
    }

    // ---- Counting what it could draw, and drawing ------------------------------------------

    /// <summary>Count what the paper could draw (and draw its stations, when asked) off the main thread; the newest choices last.</summary>
    private void StartMakeCount(bool draw)
    {
        if (_pack == null || !_makeOn) return;
        _makeDrawDue |= draw;
        if (_makeCounting != null)
        {
            _makeCountDue = true;
            return;
        }
        _makeCountDue = false;
        bool drawing = _makeDrawDue;
        _makeDrawDue = false;
        ContentPack pack = _pack;
        _makePaper.From = _planOptions;
        StudyPaper paper = _makePaper.CopyAsItStands();
        paper.From = _planOptions.Copy();
        List<StudyScanSource> sources = StudyScanSources();
        IReadOnlySet<string>? inFolders = paper.From.BookmarkFolders.Count > 0 ? StudyPlanner.ScansInFolders(_bookmarks, paper.From.BookmarkFolders) : null;
        System.Random random = _sessionSeedOverride is { } seed ? new System.Random(seed + _makeCountsDone) : new System.Random();
        System.Func<List<StudyScan>, List<StudyScan>>? madeUp = _sessionScansOverride;
        _makeCounting = LongWork.StartInBackground(() =>
        {
            List<StudyScan> scans = ReadStudyScans(sources);
            if (madeUp != null) scans = madeUp(scans);
            StudyPapers.PaperReach reach = StudyPapers.Reach(pack, scans, paper, inFolders);
            List<PaperStation>? drawn = null;
            if (drawing)
            {
                drawn = StudyPapers.Draw(pack, scans, paper, random, inFolders);
            }
            return new MakeCounted(reach, drawn, StudyPapers.DrawnWith(paper), scans);
        });
    }

    /// <summary>Each frame while the maker is on: take a finished count (and the stations drawn with it); count again when due; the small views and Show it on the bone.</summary>
    private void PollMake()
    {
        PollMakeShowIt();
        if (!_makeOn) return;
        if (_makeCounting is { IsCompleted: true } task)
        {
            _makeCounting = null;
            _makeCountsDone++;
            if (task.IsCompletedSuccessfully)
            {
                _makeCounted = task.Result;
                if (task.Result.Drawn is { } drawn && _makePaper.Draw == StationDraw.Fixed && !_makeTouched)
                {
                    _makePaper.Stations = drawn;
                    _makeDrawnWith = task.Result.DrawnWith;
                    _makeChosen = drawn.Count > 0 ? 0 : -1;
                    _makeSaved = !MakeChangedFromStart();
                    ApplyLeftPage();
                }
            }
            else GD.PrintErr("What the paper could draw could not be counted: " + (task.Exception?.GetBaseException().Message ?? "the count was stopped"));
            ShowPlan();
        }
        if ((_makeCountDue || _makeDrawDue) && _makeCounting == null) StartMakeCount(draw: false);
        PollMakeViews();
    }

    /// <summary>↻ Draw them all again: the stations drawn afresh from the choices on show, as a new paper's are.</summary>
    private void MakeDrawAll()
    {
        if (_makePaper.Draw != StationDraw.Fixed) return;
        _makeTouched = false;
        _makeDrawnWith = "";
        StartMakeCount(draw: true);
        ShowPlan();
    }

    // ---- The columns --------------------------------------------------------------------------

    /// <summary>The maker's three columns beside the planner's column 1, hidden while the planner shows a session's choices.</summary>
    private void BuildMakeColumns(System.Func<string, float, VBoxContainer> column)
    {
        VBoxContainer stations = column("MakeStations", 1.05f);
        VBoxContainer sat = column("MakeSat", 0.9f);
        VBoxContainer list = column("MakeList", 1.45f);
        foreach (VBoxContainer rows in new[] { stations, sat, list })
            if (rows.GetParent()?.GetParent() is Control top) _makeColumns.Add(top);
        BuildMakeStations(stations);
        BuildMakeSat(sat);
        BuildMakeList(list);
        foreach (Control top in _makeColumns) top.Visible = false;
    }

    /// <summary>A card of the maker's: a title, and lines under it.</summary>
    private static VBoxContainer MakeCard(Container into, string name, string title, bool lit = false)
    {
        PanelContainer card = PlanCard(name, lit);
        into.AddChild(card);
        VBoxContainer lines = new() { Name = "Lines" };
        lines.AddThemeConstantOverride("separation", 6);
        card.AddChild(lines);
        if (title.Length > 0)
        {
            Label heading = new() { Name = "Title", Text = title };
            Look.FontSize(heading, 15);
            Look.MakeStrong(heading);
            lines.AddChild(heading);
        }
        return lines;
    }

    /// <summary>A row of choices for one of the paper's own: lit as the paper says, changing it when pressed.</summary>
    private ChoiceRow MakeChoice(Container into, string label, string name, (string Text, string Tip)[] choices, System.Func<StudyPaper, int> get, System.Action<StudyPaper, int> set, bool drawn = false)
    {
        ChoiceRow row = new() { Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.Name = name;
        row.Make(choices, 0);
        for (int i = 0; i < row.Count; i++)
        {
            Look.FontSize(row.ButtonAt(i), 13);
            row.ButtonAt(i).SizeFlagsStretchRatio = choices[i].Text.Length + 4;
        }
        row.Chosen += index =>
        {
            set(_makePaper, index);
            MakeChanged();
        };
        _makeShows.Add(() => row.On = get(_makePaper));
        into.AddChild(label.Length > 0 ? PlanLine(label, row) : row);
        return row;
    }

    /// <summary>A tick for one of the paper's own, with a quiet count beside it.</summary>
    private CheckBox MakeTick(Container into, string name, string text, string tip, System.Func<StudyPaper, bool> get, System.Action<StudyPaper, bool> set, out Label count)
    {
        HBoxContainer line = new() { Name = "Line_" + name };
        CheckBox tick = new()
        {
            Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text(tip),
        };
        Look.FontSize(tick, 14);
        GiveTickLook(tick);
        tick.Toggled += on =>
        {
            set(_makePaper, on);
            MakeChanged();
        };
        _makeShows.Add(() => tick.SetPressedNoSignal(get(_makePaper)));
        line.AddChild(tick);
        count = new Label { Name = "Count", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(count, 13);
        count.AddThemeColorOverride("font_color", Look.Dim);
        line.AddChild(count);
        into.AddChild(line);
        return tick;
    }

    // ---- 2 · The stations -----------------------------------------------------------------------

    private void BuildMakeStations(VBoxContainer rows)
    {
        rows.AddChild(PlanHeading("2 · THE STATIONS", first: true));
        VBoxContainer many = MakeCard(rows, "HowMany", "How many, and each time");
        _makeCount = MakeChoice(many, "stations", "Count", new[]
        {
            ("10", "Ten stations"),
            ("20", "Twenty stations (as a new paper starts)"),
            ("30", "Thirty stations"),
            ("All", "A station for everything the paper can draw from what column 1 chooses"),
        }, p => p.Count switch { 10 => 0, 20 => 1, 30 => 2, 0 => 3, _ => -1 }, (p, i) => p.Count = i switch { 0 => 10, 1 => 20, 2 => 30, _ => 0 });
        _makeDraw = MakeChoice(many, "each time", "Draw", new[]
        {
            ("Fixed", "Drawn once, then the same every time it is sat: for a class, or a test before and after. Its stations are shown on the right, to change"),
            ("Drawn afresh", "New stations from column 1 each time it is sat, for practice; none are shown here"),
        }, p => (int)p.Draw, (p, i) => p.Draw = (StationDraw)i);
        many.AddChild(PlanQuiet("About", "Fixed: drawn once, then the same every time it is sat. Drawn afresh: new stations from column 1 each time.", 12));

        VBoxContainer asks = MakeCard(rows, "Asks", "What each station asks");
        _makeNameMarks = MakeTick(asks, "NameMarks", "Name the pinned structure",
            "Stations with a numbered pin (or a thread) on a marked structure: its name is typed. The figure is how many of the paper's stations ask it (for a paper drawn afresh: how many there are to draw)",
            p => p.NameMarks, (p, on) => p.NameMarks = on, out _makeMarksCount);
        _makeNameBones = MakeTick(asks, "NameBones", "Name the bone",
            "Stations that ask the scan's bone: its name is typed, with no mark needed. The figure is how many of the paper's stations ask it (for a paper drawn afresh: how many bones there are to draw)",
            p => p.NameBones, (p, on) => p.NameBones = on, out _makeBonesCount);
        _makeSide = MakeChoice(asks, "with its side", "Side", new[]
        {
            ("No", "The bone's name is enough"),
            ("Yes, when sure", "The side must be given too, on a scan whose side its source states or an anatomist confirmed"),
        }, p => (int)p.BoneSide, (p, i) => p.BoneSide = (SideAsked)i);
        _makeSecondParts = MakeTick(asks, "SecondParts", "A second part, where one is written",
            "A station set to Two parts asks its second part after the name: the paper's own question about the pinned structure, written station by station on the right with the answers to accept, or one from the collection's facts. Off: no station asks a second part, from the facts either. The figure is how many of the paper's stations have one written",
            p => p.SecondParts, (p, on) => p.SecondParts = on, out _makeSecondsCount);
        _makeFactParts = MakeTick(asks, "FactParts", "A second part from the collection's facts, where it has one",
            "Stations drawn (now, for a fixed paper; each time it is sat, for one drawn afresh) take a second part from the collection's facts where the structure pinned has some: what attaches, passes or meets there, or what is at risk if it breaks, one of the kinds those facts hold, every name to be given. "
            + "The figure is how many of the paper's stations take one (for a paper drawn afresh: how many structures there are to draw with such facts)",
            p => p.FactParts, (p, on) => p.FactParts = on, out _makeFactsCount);
        asks.AddChild(PlanQuiet("About", "Answers are typed. A second part is the paper’s own question about the pinned structure, written station by station, or one asked from the collection’s facts.", 12));

        VBoxContainer pins = MakeCard(rows, "Pins", "Pins");
        _makeArea = MakeChoice(pins, "an area gets", "OnAnArea", new[]
        {
            ("A pin", "An area or a painted mark is pinned at its middle, as a point is"),
            ("A thread round it", "An area or a painted mark gets a numbered thread round it"),
        }, p => (int)p.OnAnArea, (p, i) => p.OnAnArea = (PinLook)i);
        pins.AddChild(PlanQuiet("About", "A pin: a numbered flag at a spot on the bone. A thread: a ring round a fossa or a surface, with its number. Any station can be changed.", 12));

        VBoxContainer time = MakeCard(rows, "Time", "Time");
        _makeSeconds = MakeChoice(time, "a station", "Seconds", new[]
        {
            ("45 s", "Three quarters of a minute a station"),
            ("60 s", "A minute a station (as a new paper starts)"),
            ("90 s", "A minute and a half a station"),
        }, p => System.Array.IndexOf(StudyPaper.StationSeconds, p.Seconds), (p, i) =>
        {
            p.Seconds = StudyPaper.StationSeconds[i];
            p.TwoPartSeconds = System.Math.Max(p.TwoPartSeconds, p.Seconds);
        });
        _makeTwoSeconds = MakeChoice(time, "with two parts", "TwoPartSeconds", new[]
        {
            ("90 s", "A station with two parts: a minute and a half for both (as a new paper starts)"),
            ("120 s", "A station with two parts: two minutes for both"),
        }, p => System.Array.IndexOf(StudyPaper.TwoPartSecondsOffered, p.TwoPartSeconds), (p, i) => p.TwoPartSeconds = System.Math.Max(StudyPaper.TwoPartSecondsOffered[i], p.Seconds));

        VBoxContainer turning = MakeCard(rows, "Turning", "The scan at a station");
        _makeTurning = MakeChoice(turning, "may be turned", "MayTurn", new[]
        {
            ("Yes", "As a bone picked up off the bench: turned and zoomed while the station is on"),
            ("No", "As a pinned prosection: the view stays as the station shows it"),
            ("Each its own", "Each station says, on the right"),
        }, p => (int)p.Turning, (p, i) => p.Turning = (PaperTurning)i);
        turning.AddChild(PlanQuiet("About", "Yes: as a bone picked up off the bench. No: as a pinned prosection; the view stays as the station shows it.", 12));
    }

    // ---- 3 · How it is sat ----------------------------------------------------------------------

    private void BuildMakeSat(VBoxContainer rows)
    {
        rows.AddChild(PlanHeading("3 · HOW IT IS SAT", first: true));
        VBoxContainer bell = MakeCard(rows, "Bell", "The bell", lit: true);
        bell.AddChild(PlanQuiet("Words", PaperBell, 12));

        VBoxContainer spelling = MakeCard(rows, "Spelling", "Spelling");
        _makeSpelling = MakeChoice(spelling, "accept", "Accept", new[]
        {
            ("Exact", "Only the name spelled right, as exams that mark spelling ask (as a new paper starts)"),
            ("Close", "A letter off in a short name, two in a longer one"),
            ("Loose", "About a quarter of the letters off, for learning the words"),
        }, p => (int)p.Spelling, (p, i) => p.Spelling = (Spelling)i);
        Label spellingWords = PlanQuiet("Words", "", 12);
        spelling.AddChild(spellingWords);
        _makeShows.Add(() => spellingWords.Text = $"The paper’s own, {StudyPapers.SpellingName(_makePaper.Spelling)} here. Whoever sits it may change it before starting; the answer sheet says which was used.");

        VBoxContainer sheet = MakeCard(rows, "Sheet", "The answer sheet");
        _makeAskName = MakeTick(sheet, "AskName", "Ask for a name to put on it",
            "Whoever sits it is asked for a name for the answer sheet, on its first page. Only on the sheet, never in results",
            p => p.AskName, (p, on) => p.AskName = on, out _);
        _makeCountsTick = MakeTick(sheet, "Counted", "Count the answers in results",
            "Ticked: its answers are kept with the results of whoever sits it, as a session's are. Unticked: a practice paper, nothing kept",
            p => p.Counted, (p, on) => p.Counted = on, out _);
        MarginContainer off = new() { Name = "Off" };
        off.AddThemeConstantOverride("margin_left", Look.Px(26));
        off.AddChild(PlanQuiet("Words", "Off: a practice paper; nothing kept.", 12));
        sheet.AddChild(off);

        VBoxContainer named = MakeCard(rows, "NameAndNote", "Its name, and a note for whoever sits it");
        _makeName = new LineEdit
        {
            Name = "PaperName", MaxLength = StudyPaper.LongestName, PlaceholderText = "The paper's name",
            TooltipText = Bones.Ui.Tips.Text("The paper's name, as the Study panel lists it and its answer sheet prints it. A name already used gets a number after it when it is saved"),
        };
        Look.FontSize(_makeName, 14);
        _makeName.TextChanged += text =>
        {
            _makePaper.Name = text;
            MakeChanged();
        };
        named.AddChild(_makeName);
        _makeNote = new TextEdit
        {
            Name = "PaperNote", WrapMode = TextEdit.LineWrappingMode.Boundary, CustomMinimumSize = new Vector2(0f, Look.Px(74)), PlaceholderText = "What it covers, what to do: shown on its first page",
            TooltipText = Bones.Ui.Tips.Text("A note from you for whoever sits it, shown on its first page before it starts"),
        };
        Look.FontSize(_makeNote, 13);
        _makeNote.TextChanged += () =>
        {
            string text = _makeNote.Text;
            if (text.Length > StudyPaper.LongestNote)
            {
                text = text[..StudyPaper.LongestNote];
                _makeNote.Text = text;
            }
            _makePaper.Note = text;
            MakeChanged();
        };
        named.AddChild(_makeNote);
        _makeShows.Add(() =>
        {
            if (_makeName.Text != _makePaper.Name) _makeName.Text = _makePaper.Name;
            if (_makeNote.Text != _makePaper.Note) _makeNote.Text = _makePaper.Note;
        });

        rows.AddChild(new Control { Name = "Room", SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _makeSaveWhy = PlanQuiet("Why", "", 12);
        _makeSaveWhy.AddThemeColorOverride("font_color", Look.Warning);
        rows.AddChild(_makeSaveWhy);
        _makeSave = new Button
        {
            Name = "Save", Text = "Save the paper", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(42)),
            TooltipText = Bones.Ui.Tips.Text("Keep the paper under Exam papers on the Study panel"),
        };
        Look.FontSize(_makeSave, 15);
        Look.MakeStrong(_makeSave);
        _makeSave.Pressed += SaveMadePaper;
        rows.AddChild(_makeSave);
        _makeSit = new Button
        {
            Name = "SitNow", Text = "Sit it now", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(34)),
            TooltipText = Bones.Ui.Tips.Text("Open its first page and sit it as it is now, without saving it: Make a paper… comes back to it afterwards"),
        };
        Look.FontSize(_makeSit, 14);
        _makeSit.Pressed += SitMadePaper;
        rows.AddChild(_makeSit);
    }

    // ---- 4 · The stations as small views ------------------------------------------------------

    private void BuildMakeList(VBoxContainer rows)
    {
        HBoxContainer head = new() { Name = "Head" };
        head.AddThemeConstantOverride("separation", 8);
        _makeHeading = PlanHeading("THE STATIONS", first: true);
        _makeHeading.Name = "Heading";
        head.AddChild(_makeHeading);
        _makeHeadingNote = PlanQuiet("Note", "", 12);
        _makeHeadingNote.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _makeHeadingNote.AutowrapMode = TextServer.AutowrapMode.Off;
        _makeHeadingNote.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(_makeHeadingNote);
        _makeRedraw = new Button
        {
            Name = "DrawAll", Text = "↻ Draw them all again", Flat = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Draw every station again from the choices on show, in place of these: any you changed, and their second parts, are gone"),
        };
        Look.FontSize(_makeRedraw, 13);
        _makeRedraw.AddThemeColorOverride("font_color", Look.Accent);
        _makeRedraw.Pressed += MakeDrawAll;
        head.AddChild(_makeRedraw);
        rows.AddChild(head);
        _makeStale = PlanQuiet("Stale", "Your choices changed since these were drawn: ↻ Draw them all again draws from them (the stations you changed would go).", 12);
        _makeStale.AddThemeColorOverride("font_color", Look.Warning);
        rows.AddChild(_makeStale);
        _makeAfresh = PlanQuiet("Afresh", "", 13);
        rows.AddChild(_makeAfresh);

        _makeGrid = new GridContainer { Name = "Stations", Columns = 4, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _makeGrid.AddThemeConstantOverride("h_separation", 8);
        _makeGrid.AddThemeConstantOverride("v_separation", 6);
        rows.AddChild(_makeGrid);

        _makeDetail = PlanCard("Station", lit: true);
        rows.AddChild(_makeDetail);
        VBoxContainer lines = new() { Name = "Lines" };
        lines.AddThemeConstantOverride("separation", 6);
        _makeDetail.AddChild(lines);
        HBoxContainer top = new() { Name = "Top" };
        top.AddThemeConstantOverride("separation", 8);
        _makeDetailNumber = new Label { Name = "Number" };
        Look.FontSize(_makeDetailNumber, 15);
        Look.MakeStrong(_makeDetailNumber);
        top.AddChild(_makeDetailNumber);
        _makeDetailName = new Label { Name = "Name", ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(_makeDetailName, 14);
        top.AddChild(_makeDetailName);
        _makeDetailScan = new Label
        {
            Name = "Scan", HorizontalAlignment = HorizontalAlignment.Right, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.6f, MouseFilter = Control.MouseFilterEnum.Stop,
        };
        Look.FontSize(_makeDetailScan, 12);
        _makeDetailScan.AddThemeColorOverride("font_color", Look.Quiet);
        top.AddChild(_makeDetailScan);
        lines.AddChild(top);

        _makeAsks = StationChoice(lines, "asks", "Asks", new[]
        {
            ("Name it", "Name the structure at the pin"),
            ("Name the bone", "Name the scan's bone; no pin"),
            ("Two parts", "Name the structure, then the paper's own question about it, written below with the answers to accept"),
        }, s => (int)s.Asks, (s, i) => s.Asks = (StationAsks)i);
        _makeSecondFrom = StationChoice(lines, "second part", "SecondFrom", new[]
        {
            ("Written by me", "The paper's own question about the pinned structure, written below with the answers to accept"),
            ("From the collection's facts", "Asked from the collection's facts about the pinned structure as the paper is sat, every name to be given; what you wrote below is kept, not asked"),
        }, s => s.Second is { FromFacts: true } ? 1 : 0, (s, i) =>
        {
            s.Second ??= new SecondPart();
            s.Second.FromFacts = i == 1;
        });
        _makeSecondFromLine = _makeSecondFrom.GetParent<Control>();
        _makeSecondQuestion = new LineEdit
        {
            Name = "SecondQuestion", MaxLength = SecondPart.LongestQuestion, PlaceholderText = "The second part's question",
            TooltipText = Bones.Ui.Tips.Text("The paper's own question about the pinned structure, asked after its name, in the same time"),
        };
        Look.FontSize(_makeSecondQuestion, 13);
        _makeSecondQuestion.TextChanged += text =>
        {
            if (MakeStation() is not { } station) return;
            station.Second ??= new SecondPart();
            station.Second.Question = text;
            MakeChanged(stations: true);
        };
        _makeSecondLine = PlanLine("question", _makeSecondQuestion);
        lines.AddChild(_makeSecondLine);
        _makeSecondAnswers = new LineEdit
        {
            Name = "SecondAnswers", PlaceholderText = "Answers to accept, separated by ;",
            TooltipText = Bones.Ui.Tips.Text($"The answers the second part accepts, separated by semicolons; the first is shown as right on the answer sheet. Judged with the paper's spelling. At most {SecondPart.MostAnswers}"),
        };
        Look.FontSize(_makeSecondAnswers, 13);
        _makeSecondAnswers.TextChanged += text =>
        {
            if (MakeStation() is not { } station) return;
            station.Second ??= new SecondPart();
            station.Second.Answers = SecondPart.AnswersFrom(text);
            MakeChanged(stations: true);
        };
        _makeAnswersLine = PlanLine("accepted", _makeSecondAnswers);
        lines.AddChild(_makeAnswersLine);
        IReadOnlyList<string> kindIds = StudyFacts.PaperKindIds;
        _makeSecondKind = StationChoice(lines, "it asks", "SecondKind", new[]
        {
            ("First held", "The first kind the facts at the structure hold, in this order: what attaches, passes or meets there, what is at risk if it breaks"),
            ("Attaches", "What attaches here? Every muscle and ligament the facts name there"),
            ("Passes", "What passes here? Every nerve and vessel the facts name there"),
            ("Meets", "What meets this surface? Every bone the facts say meets it"),
            ("At risk", "What is at risk if this breaks? Everything the facts name as at risk there"),
        }, s => s.Second is { FromFacts: true } second ? 1 + kindIds.ToList().IndexOf(second.KindId) : 0, (s, i) =>
        {
            s.Second ??= new SecondPart { FromFacts = true };
            s.Second.Kind = i == 0 ? null : kindIds[i - 1];
        });
        _makeSecondKindLine = _makeSecondKind.GetParent<Control>();
        // Five kinds share the card's width: a size smaller than the card's other choices, so that each is read whole.
        for (int i = 0; i < _makeSecondKind.Count; i++) Look.FontSize(_makeSecondKind.ButtonAt(i), 12);
        _makePin = StationChoice(lines, "pin", "Pin", new[]
        {
            ("A pin", "A numbered flag at a spot on the bone"),
            ("A thread round it", "A numbered ring round the structure, for a fossa or a surface"),
        }, s => (int)s.Pin, (s, i) => s.Pin = (PinLook)i);
        _makeMayTurn = StationChoice(lines, "may be turned", "MayTurn", new[]
        {
            ("Yes", "This station's scan may be turned and zoomed"),
            ("No", "This station's view stays as it starts, as a pinned prosection"),
        }, s => s.MayTurn ? 0 : 1, (s, i) => s.MayTurn = i == 0);
        _makeMayTurnLine = _makeMayTurn.GetParent<Control>();
        _makeDetailWarning = PlanQuiet("Warning", "", 12);
        _makeDetailWarning.AddThemeColorOverride("font_color", Look.Warning);
        lines.AddChild(_makeDetailWarning);

        HBoxContainer buttons = new() { Name = "Buttons" };
        buttons.AddThemeConstantOverride("separation", 6);
        Button Small(string name, string text, string tip, System.Action pressed)
        {
            Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
            Look.FontSize(button, 13);
            button.Pressed += pressed;
            buttons.AddChild(button);
            return button;
        }
        _makeAnother = Small("Another", "↻ Draw another", "Put another station in its place: something no other station asks, from what column 1 chooses", MakeDrawAnother);
        _makeShowIt = Small("ShowIt", "Show it on the bone", "Show this station's scan with its mark, in the view: the paper is kept as it is, and Make a paper… comes back to it", MakeShowIt);
        _makeRemove = Small("Remove", "Remove", "Take this station off the paper", MakeRemoveStation);
        buttons.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _makeUp = Small("Up", "↑", "Move this station up: it is sat earlier", () => MakeMoveStation(-1));
        _makeDown = Small("Down", "↓", "Move this station down: it is sat later", () => MakeMoveStation(1));
        lines.AddChild(buttons);

        _makeFoot = PlanQuiet("Foot", "One more from the bone: right-click a mark › Add to a paper.", 12);
        rows.AddChild(_makeFoot);
        _makeShows.Add(ShowMakeList);
        _makeShows.Add(ShowMakeCounts);
    }

    /// <summary>A row of choices for the chosen station.</summary>
    private ChoiceRow StationChoice(Container into, string label, string name, (string Text, string Tip)[] choices, System.Func<PaperStation, int> get, System.Action<PaperStation, int> set)
    {
        ChoiceRow row = new() { Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.Name = name;
        row.Make(choices, 0);
        for (int i = 0; i < row.Count; i++)
        {
            Look.FontSize(row.ButtonAt(i), 13);
            row.ButtonAt(i).SizeFlagsStretchRatio = choices[i].Text.Length + 4;
        }
        row.Chosen += index =>
        {
            if (MakeStation() is not { } station) return;
            set(station, index);
            MakeChanged(stations: true);
        };
        _makeShows.Add(() =>
        {
            if (MakeStation() is { } station) row.On = get(station);
        });
        into.AddChild(PlanLine(label, row));
        return row;
    }

    private PaperStation? MakeStation() => _makeChosen >= 0 && _makeChosen < _makePaper.Stations.Count ? _makePaper.Stations[_makeChosen] : null;

    /// <summary>A station's words: the structure pinned, or "Name the bone".</summary>
    private static string MakeStationWords(PaperStation station) => station.Asks == StationAsks.NameTheBone ? "Name the bone" : station.Mark;

    /// <summary>The figures beside What each station asks, the stations' count, All N, and the buttons' state.</summary>
    private void ShowMakeCounts()
    {
        if (!_makeOn) return;
        bool isFixed = _makePaper.Draw == StationDraw.Fixed;
        StudyPapers.PaperReach? reach = _makeCounted?.Reach;
        List<PaperStation> stations = _makePaper.Stations;
        string Figure(int n) => n.ToString(CultureInfo.InvariantCulture);
        _makeMarksCount.Text = isFixed ? Figure(stations.Count(s => s.Asks != StationAsks.NameTheBone)) : reach == null ? "" : Figure(reach.Marks);
        _makeBonesCount.Text = isFixed ? Figure(stations.Count(s => s.Asks == StationAsks.NameTheBone)) : reach == null ? "" : Figure(reach.Bones);
        _makeSecondsCount.Text = isFixed ? Figure(stations.Count(s => s.HasTwoParts && !s.PartFromFacts)) : "none";
        _makeSecondsCount.TooltipText = Bones.Ui.Tips.Text(isFixed ? "How many of its stations have a second part written" : "A paper drawn afresh has no written second parts: they are written on a fixed paper's stations");
        _makeSecondsCount.MouseFilter = Control.MouseFilterEnum.Stop;
        _makeFactsCount.Text = isFixed ? Figure(stations.Count(s => s.PartFromFacts)) : reach == null ? "" : Figure(reach.WithFacts);
        _makeFactsCount.TooltipText = Bones.Ui.Tips.Text(isFixed ? "How many of its stations have a second part from the collection's facts"
            : "How many structures there are to draw, from what column 1 chooses, with facts in the collection that a second part could be asked from");
        _makeFactsCount.MouseFilter = Control.MouseFilterEnum.Stop;
        _makeFactParts.GetParent<Control>().Modulate = _makePaper.SecondParts ? Colors.White : Look.SetAside;
        _makeCount.SetText(3, reach is { All: > 0 } ? $"All {reach.All}" : "All");
        _makeTwoSeconds.GetParent<Control>().Visible = isFixed;
        _makeSide.GetParent<Control>().Modulate = _makePaper.NameBones ? Colors.White : Look.SetAside;
        string why = isFixed && stations.Count == 0 ? (_makeCounting != null ? "Its stations are being drawn: a moment." : "It has no stations: ↻ Draw them all again, or change what column 1 chooses.")
            : !isFixed && reach is { All: 0 } ? "Nothing to draw: column 1 chooses no scan or model with a bone or a mark to ask." : "";
        _makeSaveWhy.Text = why;
        _makeSaveWhy.Visible = why.Length > 0;
        bool can = why.Length == 0 && (isFixed || reach != null);
        _makeSave.Disabled = !can;
        _makeSit.Disabled = !can;
        _makeSave.TooltipText = Bones.Ui.Tips.Text(can ? (_makeOwnId.Length > 0 ? "Keep these changes to your paper, under Exam papers on the Study panel" : "Keep the paper under Exam papers on the Study panel")
            : "Nothing to save yet: " + why);
        _makeSit.TooltipText = Bones.Ui.Tips.Text(can ? "Open its first page and sit it as it is now, without saving it: Make a paper… comes back to it afterwards" : "Nothing to sit yet: " + why);
    }

    /// <summary>The stations column: the heading, the small views, the chosen station.</summary>
    private void ShowMakeList()
    {
        if (!_makeOn || _makeGrid == null) return;
        bool isFixed = _makePaper.Draw == StationDraw.Fixed;
        List<PaperStation> stations = _makePaper.Stations;
        int count = stations.Count;
        _makeHeading.Text = isFixed ? (count == 1 ? "THE 1 STATION" : $"THE {count} STATIONS") : "THE STATIONS";
        _makeHeadingNote.Text = isFixed ? (_makeTouched ? "fixed: change any" : "fixed: drawn now; change any") : "drawn afresh";
        _makeRedraw.Visible = isFixed;
        _makeStale.Visible = isFixed && _makeTouched && _makeCounted != null && StudyPapers.DrawnWith(_makePaper) != _makeDrawnWith && _makeDrawnWith.Length > 0;
        _makeAfresh.Visible = !isFixed;
        int could = _makeCounted?.Reach.All ?? 0;
        int each = _makePaper.Count > 0 ? System.Math.Min(_makePaper.Count, could) : could;
        _makeAfresh.Text = "A paper drawn afresh shows none: its stations are drawn each time it is sat. From what column 1 chooses now, "
            + (each == could ? (could == 1 ? "the 1 there is." : $"all {could} there are.") : $"{each} of the {could} there are.");
        _makeGrid.Visible = isFixed;
        _makeFoot.Visible = isFixed;
        if (_makeChosen >= count) _makeChosen = count - 1;
        FillMakeGrid();
        PaperStation? station = isFixed ? MakeStation() : null;
        _makeDetail.Visible = station != null;
        if (station == null) return;
        _makeDetailNumber.Text = $"Station {_makeChosen + 1}";
        _makeDetailName.Text = MakeStationWords(station);
        _makeDetailScan.Text = ScanById(station.Scan) is { } scan ? PanelTitleOf(scan) : station.Scan + " (not on this computer)";
        _makeDetailScan.TooltipText = Bones.Ui.Tips.Text("The scan this station is on: " + _makeDetailScan.Text);
        bool bone = station.Asks == StationAsks.NameTheBone, two = station.Asks == StationAsks.TwoParts;
        bool hasMark = station.Mark.Trim().Length > 0;
        // A station drawn to name the bone has no mark to name or to pin.
        _makeAsks.ButtonAt(0).Disabled = !hasMark;
        _makeAsks.ButtonAt(2).Disabled = !hasMark;
        bool fromFacts = two && station.Second is { FromFacts: true };
        _makeSecondFromLine.Visible = two;
        _makeSecondLine.Visible = two && !fromFacts;
        _makeAnswersLine.Visible = two && !fromFacts;
        _makeSecondKindLine.Visible = fromFacts;
        string question = station.Second?.Question ?? "", answers = station.Second?.AnswersInOneLine() ?? "";
        if (_makeSecondQuestion.Text != question && !_makeSecondQuestion.HasFocus()) _makeSecondQuestion.Text = question;
        if (SecondPart.AnswersFrom(_makeSecondAnswers.Text).SequenceEqual(station.Second?.Answers ?? new List<string>()) == false && !_makeSecondAnswers.HasFocus()) _makeSecondAnswers.Text = answers;
        _makePin.GetParent<Control>().Visible = !bone;
        _makeMayTurnLine.Visible = _makePaper.Turning == PaperTurning.EachItsOwn;
        bool factsMissing = fromFacts && _pack != null && _makeCounted != null && StudyPapers.FactPartMissing(_pack, _makeCounted.Scans, station);
        string warning = two && !fromFacts && station.Second is not { IsWritten: true } ? "Its second part is not written yet: until it is, the station asks one part."
            : two && !_makePaper.SecondParts ? "The paper asks no second parts (column 2): this one is not asked."
            : factsMissing ? (station.Second!.KindId.Length == 0 ? "The collection has no facts of these kinds about this structure yet" : "The collection has no facts of this kind about this structure yet")
                + ": until the team writes some, the station asks its name only."
            : !hasMark && !bone ? "It has no mark to pin." : "";
        _makeDetailWarning.Text = warning;
        _makeDetailWarning.Visible = warning.Length > 0;
        _makeUp.Disabled = _makeChosen <= 0;
        _makeDown.Disabled = _makeChosen >= count - 1;
        _makeAnother.Disabled = _makeCounted == null;
        _makeShowIt.Disabled = ScanById(station.Scan) == null || StudySessionOn;
    }

    /// <summary>The small views, one card a station: its picture as it will start (when made), its number and what it asks; the chosen one lit.</summary>
    private void FillMakeGrid()
    {
        List<PaperStation> stations = _makePaper.Draw == StationDraw.Fixed ? _makePaper.Stations : new List<PaperStation>();
        while (_makeGrid.GetChildCount() > stations.Count)
        {
            Node last = _makeGrid.GetChild(_makeGrid.GetChildCount() - 1);
            _makeGrid.RemoveChild(last);
            last.QueueFree();
        }
        while (_makeGrid.GetChildCount() < stations.Count) _makeGrid.AddChild(MakeCardNode(_makeGrid.GetChildCount()));
        for (int i = 0; i < stations.Count; i++)
        {
            PaperStation station = stations[i];
            Control card = _makeGrid.GetChild<Control>(i);
            bool chosen = i == _makeChosen;
            card.GetNode<PanelContainer>("Frame").AddThemeStyleboxOverride("panel", Look.Box(Look.ViewDark, 4, 0, chosen ? Look.Accent : Look.Line, chosen ? 2 : 1));
            TextureRect picture = card.GetNode<TextureRect>("Frame/Picture");
            Texture2D? made = _makeViews.TryGetValue(MakeViewKey(station, i + 1), out ImageTexture? texture) ? texture : null;
            picture.Texture = made;
            Label wait = card.GetNode<Label>("Frame/Wait");
            wait.Visible = made == null;
            wait.Text = ScanById(station.Scan) == null ? "not here" : DisplayServer.GetName() == "headless" ? $"{i + 1}" : "…";
            Label words = card.GetNode<Label>("Words");
            words.Text = $"{i + 1} · {MakeStationWords(station)}";
            words.AddThemeColorOverride("font_color", chosen ? Look.TextOnChosen : Look.Quiet);
            string scan = ScanById(station.Scan) is { } s ? PanelTitleOf(s) : station.Scan + ", not on this computer";
            card.TooltipText = Bones.Ui.Tips.Text($"Station {i + 1}: {MakeStationWords(station)}, on {scan}" + (station.PartFromFacts ? ", with a second part from the collection's facts" : station.HasTwoParts ? ", with a second part" : "") + ". Click to change it");
        }
    }

    /// <summary>One station's card: a frame for its small view, and its words under it. A click chooses it.</summary>
    private Control MakeCardNode(int index)
    {
        VBoxContainer card = new() { Name = "Card" + index, MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        card.AddThemeConstantOverride("separation", 2);
        PanelContainer frame = new() { Name = "Frame", CustomMinimumSize = new Vector2(Look.Px(104), Look.Px(78)), MouseFilter = Control.MouseFilterEnum.Ignore };
        TextureRect picture = new()
        {
            Name = "Picture", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(Look.Px(104), Look.Px(78)), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        frame.AddChild(picture);
        Label wait = new() { Name = "Wait", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(wait, 12);
        wait.AddThemeColorOverride("font_color", Look.Dim);
        frame.AddChild(wait);
        card.AddChild(frame);
        Label words = new() { Name = "Words", ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(Look.Px(104), 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(words, 12);
        card.AddChild(words);
        card.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            int at = card.GetIndex();
            ChooseMakeStation(at);
            card.AcceptEvent();
        };
        return card;
    }

    private void ChooseMakeStation(int index)
    {
        if (index < 0 || index >= _makePaper.Stations.Count) return;
        // A second part being typed belongs to the station it was typed for: the boxes take the chosen one's words.
        _makeSecondQuestion.ReleaseFocus();
        _makeSecondAnswers.ReleaseFocus();
        _makeChosen = index;
        ShowPlan();
    }

    // ---- A station's buttons ------------------------------------------------------------------

    private void MakeDrawAnother()
    {
        if (_pack == null || _makeCounted is not { } counted || MakeStation() == null) return;
        IReadOnlySet<string>? inFolders = _planOptions.BookmarkFolders.Count > 0 ? StudyPlanner.ScansInFolders(_bookmarks, _planOptions.BookmarkFolders) : null;
        _makePaper.From = _planOptions;
        System.Random random = _sessionSeedOverride is { } seed ? new System.Random(seed + _makeChosen) : _makeRandom;
        if (StudyPapers.DrawAnother(_pack, counted.Scans, _makePaper, _makeChosen, random, inFolders) is not { } another)
        {
            Notice("There is nothing else to draw: every thing column 1 chooses is asked by a station already.");
            return;
        }
        _makePaper.Stations[_makeChosen] = another;
        MakeChanged(stations: true);
    }

    private void MakeRemoveStation()
    {
        if (MakeStation() == null) return;
        _makePaper.Stations.RemoveAt(_makeChosen);
        if (_makeChosen >= _makePaper.Stations.Count) _makeChosen = _makePaper.Stations.Count - 1;
        MakeChanged(stations: true);
    }

    private void MakeMoveStation(int by)
    {
        if (MakeStation() is not { } station) return;
        int to = _makeChosen + by;
        if (to < 0 || to >= _makePaper.Stations.Count) return;
        _makePaper.Stations.RemoveAt(_makeChosen);
        _makePaper.Stations.Insert(to, station);
        _makeChosen = to;
        MakeChanged(stations: true);
    }

    /// <summary>Show it on the bone: the maker narrowed (the paper kept), the station's scan shown with its mark, gone to and named.</summary>
    private void MakeShowIt()
    {
        if (MakeStation() is not { } station || ScanById(station.Scan) == null || StudySessionOn) return;
        string scan = station.Scan, mark = station.Asks == StationAsks.NameTheBone ? "" : station.Mark;
        ClosePlan();
        _makeShowWanted = (scan, mark);
        if (_specimenOnShow?.Id != scan || _subject == null) ShowSpecimen(scan);
    }

    /// <summary>Each frame: once the scan asked for by Show it on the bone is on show, its mark is gone to and shown, named; shown until another scan.</summary>
    private void PollMakeShowIt()
    {
        if (_makeShowing != null && (_makeOn || _annotationLayer.ShowAnyway != _makeShowing || _makeShowWanted == null && _specimenOnShow?.Id != _makeShowingScan))
        {
            if (_annotationLayer.ShowAnyway == _makeShowing) _annotationLayer.ShowAnyway = null;
            _makeShowing = null;
            DrawAnnotations();
        }
        if (_makeShowWanted is not { } wanted || _subject == null || _specimenOnShow?.Id != wanted.Scan || ScanIsLoading) return;
        _makeShowWanted = null;
        _rig.ResetView(snap: true);
        if (wanted.Mark.Length == 0) return;
        Annotation? feature = _modelPanel.AllAnnotations().Where(StudyBuilder.CanAsk).FirstOrDefault(a => string.Equals(a.Name.Trim(), wanted.Mark, System.StringComparison.OrdinalIgnoreCase));
        if (feature == null) return;
        _makeShowing = new HashSet<string> { feature.Id };
        _makeShowingScan = wanted.Scan;
        _annotationLayer.ShowAnyway = _makeShowing;
        _modelPanel.Select(feature.Id, focus: true);
        DrawAnnotations();
    }

    private string _makeShowingScan = "";

    // ---- Save the paper; Sit it now ----------------------------------------------------------

    /// <summary>The paper ready to keep or to sit: put right, its choices from column 1; a paper drawn afresh keeps no stations.</summary>
    private StudyPaper MadePaper()
    {
        _makePaper.From = _planOptions;
        StudyPaper paper = _makePaper.CopyAsItStands();
        paper.From = _planOptions.Copy();
        paper.ReadyMade = false;
        if (paper.Draw == StationDraw.Afresh) paper.Stations.Clear();
        paper.Tidy();
        return paper;
    }

    /// <summary>Save the paper: a new one joins your papers, a changed one keeps its place; under Exam papers on the Study panel, which the window goes back to.</summary>
    private void SaveMadePaper()
    {
        if (!_makeOn || _makeSave.Disabled) return;
        StudyPaper paper = MadePaper();
        if (_makeOwnId.Length > 0 && _studyFile.FindPaper(_makeOwnId) != null) _studyFile.ReplacePaper(_makeOwnId, paper, _studyReadyPapers);
        else _makeOwnId = _studyFile.AddPaper(paper, _studyReadyPapers).Id;
        _makeSaved = true;
        _makeKept = null;
        SaveStudyFile();
        ClosePlan();
        ShowStudyWords();
    }

    /// <summary>Sit it now: its first page, as it stands, not saved; the maker keeps it for later.</summary>
    private void SitMadePaper()
    {
        if (!_makeOn || _makeSit.Disabled) return;
        StudyPaper paper = MadePaper();
        paper.Id = _makeOwnId;
        OpenPaperFirst(paper, fromMaker: true);
    }

    // ---- The small views ------------------------------------------------------------------------

    /// <summary>The small view of each station as it will start: its scan seen from its starting side (turned to the mark where that would hide it), with its pin or thread, cut round it.</summary>
    private readonly Dictionary<string, ImageTexture> _makeViews = new();
    private readonly HashSet<string> _makeViewsFailed = new();
    private readonly List<HeldScan> _makeHeld = new();
    private bool _makeRendering;

    private static string MakeViewKey(PaperStation station, int number) =>
        $"{station.Scan}|{(station.Asks == StationAsks.NameTheBone ? "" : station.Mark.Trim().ToLowerInvariant())}|{station.Pin}|{number}";

    /// <summary>Each frame while a fixed paper is on show: the scans its stations need are held, and the next small view still wanting is made, one at a time.</summary>
    private void PollMakeViews()
    {
        if (!_makeOn || _makePaper.Draw != StationDraw.Fixed || _makeRendering || _pack == null || DisplayServer.GetName() == "headless") return;
        List<PaperStation> stations = _makePaper.Stations;
        for (int i = 0; i < stations.Count; i++)
        {
            PaperStation station = stations[i];
            string key = MakeViewKey(station, i + 1);
            if (_makeViews.ContainsKey(key) || _makeViewsFailed.Contains(key)) continue;
            if (ScanById(station.Scan) is not { } specimen || !System.IO.File.Exists(ScanFileOf(_pack, specimen)))
            {
                _makeViewsFailed.Add(key);
                continue;
            }
            bool onShow = _specimenOnShow?.Id == specimen.Id && _subject != null && !ScanIsLoading;
            HeldScan? held = null;
            if (!onShow)
            {
                held = _makeHeld.FirstOrDefault(h => h.Specimen.Id == specimen.Id) ?? _heldScans.FirstOrDefault(h => h.Specimen.Id == specimen.Id);
                if (held == null)
                {
                    held = HoldScan(specimen);
                    _makeHeld.Add(held);
                }
                else if (!_makeHeld.Contains(held)) _makeHeld.Add(held);
                if (held.Problem.Length > 0)
                {
                    _makeViewsFailed.Add(key);
                    continue;
                }
                // Wait for it; a painted mark waits for the scan's surface too. Meanwhile the next station's scan may be ready.
                if (!held.IsReady) continue;
            }
            _makeRendering = true;
            RenderMakeView(key, station, i + 1, held);
            return;
        }
    }

    private async void RenderMakeView(string key, PaperStation station, int number, HeldScan? held)
    {
        try
        {
            Image? image = await MakeViewImage(station, number, held);
            if (!_makeOn) return;
            if (image != null) _makeViews[key] = ImageTexture.CreateFromImage(image);
            else if (image == null && !_makeViewWaits) _makeViewsFailed.Add(key);
            FillMakeGrid();
        }
        catch (System.Exception e)
        {
            GD.PrintErr("A station's small view could not be made: " + e.Message);
            _makeViewsFailed.Add(key);
        }
        finally
        {
            _makeRendering = false;
            _makeViewWaits = false;
        }
    }

    /// <summary>Set when a small view is not made yet only because the scan's surface is still being worked out: it is tried again.</summary>
    private bool _makeViewWaits;

    /// <summary>
    /// A station's small view: its scan alone in a scene of its own, seen in
    /// the parallel view from the side the station starts from (the scan's
    /// front when it is set up, else as its file sits; turned to the mark
    /// where that side would not show it, as a station does), its pin or
    /// thread drawn on it, cut four by three round the pin (round the whole
    /// bone for "name the bone"), as the answer sheet's pictures are.
    /// </summary>
    private async Task<Image?> MakeViewImage(PaperStation station, int number, HeldScan? held)
    {
        if (_pack == null || ScanById(station.Scan) is not { } specimen) return null;
        Node3D? root = held?.Root ?? _subject;
        IEnumerable<MeshInstance3D> meshes = held != null ? held.Meshes : _meshes;
        if (root == null || !IsInstanceValid(root)) return null;
        Transform3D toScan = root.GlobalTransform.AffineInverse();
        List<MeshInstance3D> parts = meshes.Where(m => IsInstanceValid(m) && m.Mesh != null).ToList();
        if (parts.Count == 0) return null;

        Annotation? mark = null;
        SurfaceGraph? surface = held != null ? held.Surface?.ForMarks : MarkSurface;
        if (station.Asks != StationAsks.NameTheBone)
        {
            IEnumerable<Annotation> features = held == null ? _modelPanel.AllAnnotations() : held.Model is { } model ? HeldFeatures(model) : Enumerable.Empty<Annotation>();
            mark = features.Where(StudyBuilder.CanAsk).FirstOrDefault(f => string.Equals(f.Name.Trim(), station.Mark.Trim(), System.StringComparison.OrdinalIgnoreCase));
            if (mark == null) return null;
            if (mark.Kind == AnnotationKind.Brush && surface == null)
            {
                if (held != null) EnsureHeldSurface(held);
                else EnsureSurface();
                _makeViewWaits = true;
                return null;
            }
        }

        // The scan's corners, in its own coordinates.
        List<Vector3> corners = new();
        foreach (MeshInstance3D mesh in parts)
        {
            Aabb box = mesh.GetAabb();
            Transform3D toThis = toScan * mesh.GlobalTransform;
            for (int c = 0; c < 8; c++) corners.Add(toThis * box.GetEndpoint(c));
        }
        Vector3 low = corners.Aggregate(corners[0], (a, b) => a.Min(b)), high = corners.Aggregate(corners[0], (a, b) => a.Max(b));
        Vector3 centre = (low + high) * 0.5f;
        float reach = Mathf.Max((high - low).Length() * 0.5f, 0.0001f);

        // Seen from where the station starts.
        Vector3 from = (toScan.Basis * Vector3.Back).Normalized(), up = (toScan.Basis * Vector3.Up).Normalized();
        ModelContext? context = held?.Model ?? HeldModelOf(specimen);
        if (context?.Views.Orientation is { } orientation)
        {
            (double[] seenFrom, double[] upright) = AnatomicalFrame.ViewOf(orientation, BodyDirection.Anterior);
            from = V(seenFrom).Normalized();
            up = V(upright).Normalized();
        }
        (Vector3 Spot, Vector3 Way, float Radius) place = default;
        if (mark != null)
        {
            place = PaperAidPlace(mark, surface, reach);
            Vector3 outward = place.Way.LengthSquared() > 1e-12f ? place.Way : place.Spot - centre;
            if (outward.LengthSquared() > 1e-12f && outward.Normalized().Dot(from) < 0.35f)
            {
                Vector3 before = from;
                from = outward.Normalized();
                if (Mathf.Abs(up.Dot(from)) > 0.98f) up = before;
            }
        }
        if (Mathf.Abs(up.Dot(from)) > 0.98f) up = Mathf.Abs(from.Y) < 0.9f ? Vector3.Up : Vector3.Back;
        Vector3 right = up.Cross(from).Normalized();
        up = from.Cross(right).Normalized();
        float left = corners.Min(c => c.Dot(right)), rightmost = corners.Max(c => c.Dot(right)), bottom = corners.Min(c => c.Dot(up)), top = corners.Max(c => c.Dot(up));
        Vector3 middle = centre + right * ((left + rightmost) * 0.5f - centre.Dot(right)) + up * ((bottom + top) * 0.5f - centre.Dot(up));
        Vector2I size = new(480, 360);
        // Room round the bone, so that a pin near its edge keeps its flag in the picture.
        float across = Mathf.Max((top - bottom) * 1.2f, (rightmost - left) * 1.2f * 0.75f);

        Node3D copy = new() { Name = "Scan" };
        foreach (MeshInstance3D mesh in parts)
        {
            MeshInstance3D one = new() { Mesh = mesh.Mesh, MaterialOverride = mesh.MaterialOverride, Transform = toScan * mesh.GlobalTransform, CastShadow = mesh.CastShadow };
            for (int i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++) one.SetSurfaceOverrideMaterial(i, mesh.GetSurfaceOverrideMaterial(i));
            copy.AddChild(one);
        }
        Node3D lights = new() { Name = "Lights" };
        foreach (DirectionalLight3D light in _rig.Camera.GetChildren().OfType<DirectionalLight3D>()) lights.AddChild((Node)light.Duplicate());

        SubViewport view = new()
        {
            Name = "StationView", Size = size, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, GuiDisableInput = true, OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        Godot.Environment environment = (Godot.Environment)_environment.Duplicate();
        environment.BackgroundMode = Godot.Environment.BGMode.ClearColor;
        Camera3D camera = new() { Name = "Eye", Environment = environment, Projection = Camera3D.ProjectionType.Orthogonal, Size = across, Near = reach * 0.01f, Far = reach * 8f, Current = true };
        view.AddChild(copy);
        view.AddChild(camera);
        camera.AddChild(lights);
        Bones.View.PaperAid aid = new() { Name = "Aid", Size = size, Position = Vector2.Zero, Look = Bones.View.PaperAid.Looks.None };
        view.AddChild(aid);
        AddChild(view);
        camera.GlobalTransform = new Transform3D(Basis.LookingAt(-from, up), middle + from * reach * 3f);
        camera.MakeCurrent();
        Rect2 around;
        if (mark != null)
        {
            Vector3 toEye = from;
            aid.Number = number;
            aid.At = camera.UnprojectPosition(place.Spot);
            aid.Facing = place.Way.Dot(toEye) > 0.05f;
            if (station.Pin == PinLook.Thread)
            {
                aid.Look = Bones.View.PaperAid.Looks.Thread;
                Vector3 n = place.Way;
                Vector3 u = n.Cross(Mathf.Abs(n.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized(), v = n.Cross(u).Normalized();
                float r = place.Radius * 1.15f;
                List<Vector2> ring = new(36);
                for (int i = 0; i < 36; i++)
                {
                    float a = Mathf.Tau * i / 36f;
                    ring.Add(camera.UnprojectPosition(place.Spot + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r + n * reach * 0.01f));
                }
                aid.Ring = ring.ToArray();
            }
            else
            {
                aid.Look = Bones.View.PaperAid.Looks.Pin;
                Vector2 needle = camera.UnprojectPosition(place.Spot + place.Way * reach * 0.2f) - aid.At;
                Vector2 way = needle.Length() > 6f ? needle.Normalized() : new Vector2(34f, -30f).Normalized();
                // The flag turned back into the picture where it would leave it.
                Vector2 flag = aid.At + way * 45f * aid.Size1;
                float roomX = 30f * aid.Size1, roomY = 22f * aid.Size1;
                if (flag.X - roomX < 0f || flag.X + roomX > size.X) way.X = -way.X;
                if (flag.Y - roomY < 0f || flag.Y + roomY > size.Y) way.Y = -way.Y;
                aid.Way = way;
            }
            aid.QueueRedraw();
            around = new Rect2(aid.At, Vector2.Zero);
        }
        else
        {
            List<Vector2> seen = corners.Select(c => camera.UnprojectPosition(c)).ToList();
            around = new Rect2(new Vector2(seen.Min(p => p.X), seen.Min(p => p.Y)), Vector2.Zero).Expand(new Vector2(seen.Max(p => p.X), seen.Max(p => p.Y)));
        }
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (!IsInstanceValid(view)) return null;
        Image image = view.GetTexture().GetImage();
        if (mark != null)
        {
            if (aid.FlagRect.Size.X > 0f) around = around.Expand(aid.FlagRect.Position).Expand(aid.FlagRect.End);
            foreach (Vector2 point in aid.Ring) around = around.Expand(point);
        }
        RemoveChild(view);
        view.QueueFree();
        Rect2 crop = PaperCropRound(new Rect2(Vector2.Zero, size), around, mark != null);
        Rect2I region = new Rect2I(Mathf.RoundToInt(crop.Position.X), Mathf.RoundToInt(crop.Position.Y), Mathf.RoundToInt(crop.Size.X), Mathf.RoundToInt(crop.Size.Y))
            .Intersection(new Rect2I(0, 0, image.GetWidth(), image.GetHeight()));
        if (region.Size.X < 8 || region.Size.Y < 8) return null;
        Image cut = image.GetRegion(region);
        cut.Resize(208, 156, Image.Interpolation.Lanczos);
        return cut;
    }

    /// <summary>
    /// Where a station's picture is cut from a view: round its pin and flag (or
    /// its thread and tag) with the bone about it, a third of the view's width
    /// at least; or round the whole bone; four by three, inside the view.
    /// </summary>
    private static Rect2 PaperCropRound(Rect2 view, Rect2 around, bool aid)
    {
        if (!aid) around = around.Grow(Mathf.Max(around.Size.X, around.Size.Y) * 0.04f);
        float w = aid ? Mathf.Max(Mathf.Max(around.Size.X * 1.5f, view.Size.X * 0.3f), 200f) : around.Size.X, h = aid ? around.Size.Y * 1.5f : around.Size.Y;
        if (w < h / 0.75f) w = h / 0.75f;
        else h = w * 0.75f;
        if (w > view.Size.X) (w, h) = (view.Size.X, view.Size.X * 0.75f);
        if (h > view.Size.Y) (w, h) = (view.Size.Y / 0.75f, view.Size.Y);
        Vector2 from = around.GetCenter() - new Vector2(w, h) / 2f;
        return new Rect2(new Vector2(Mathf.Clamp(from.X, view.Position.X, Mathf.Max(view.Position.X, view.End.X - w)),
            Mathf.Clamp(from.Y, view.Position.Y, Mathf.Max(view.Position.Y, view.End.Y - h))), new Vector2(w, h));
    }

    /// <summary>The maker is left: its pictures are let go, and the scans it held go back among those kept ready (unless a view panel shows one).</summary>
    private void ForgetMakeViews()
    {
        _makeViews.Clear();
        _makeViewsFailed.Clear();
        foreach (HeldScan held in _makeHeld)
            if (!_panelScans.ContainsValue(held)) ReleaseHeld(held);
        _makeHeld.Clear();
    }
}

public partial class Main
{
    // ---- A mark's right-click › Add to a paper (S5-files) -------------------------------------

    /// <summary>The person's own fixed papers, as Add to a paper lists them (at most as many as the menu has room for).</summary>
    private List<StudyPaper> FixedPapersOfMine() => _studyFile.Papers.Where(p => p.Draw == StationDraw.Fixed).Take(BarToPaperMost).ToList();

    /// <summary>The line on a mark's right-click: Add to a paper ›, for a mark a station can ask about, on a scan of the collection or of the person's own.</summary>
    private BarLine? ToPaperLine(Annotation feature)
    {
        if (ScanOnShow == null || StudyHidesScan) return null;
        LoadStudyFiles();
        bool can = StudyBuilder.CanAsk(feature);
        return BarLine.Sub(BarSubToPaper, _toPaperMenu, "Add to a paper",
            can ? "Make this mark a station of an exam paper: one of your fixed papers (at its end), or a new paper made from it. A station pins it and asks its name"
                : "Only a mark that study sessions can ask about can be a station: a point, a line, an area or paint, with a name of its own and \"Ask about this in study sessions\" ticked",
            disabled: !can);
    }

    /// <summary>Add to a paper's lines: the person's fixed papers with their station counts, the paper being made, A new paper….</summary>
    private List<BarLine> ToPaperLines()
    {
        List<BarLine> lines = new() { BarLine.Heading("Your fixed papers") };
        List<StudyPaper> papers = FixedPapersOfMine();
        for (int i = 0; i < papers.Count; i++)
            lines.Add(BarLine.Item(BarToPaper + i, papers[i].Name, $"Add this mark to \"{papers[i].Name}\" as its next station ({papers[i].Stations.Count + 1}), pinned as the paper pins an area",
                note: papers[i].Stations.Count.ToString(CultureInfo.InvariantCulture)));
        if (papers.Count == 0) lines.Add(BarLine.Item(BarToPaper + BarToPaperMost - 1, "No fixed paper of yours yet", "Make a paper… on the Study panel makes one; A new paper… below makes one from this mark", disabled: true));
        if (_makeKept is { OwnId.Length: 0 } kept)
            lines.Add(BarLine.Item(BarToMaking, kept.Paper.Name + " (being made)", $"Add this mark to the paper you were making, not saved yet, as its next station ({kept.Paper.Stations.Count + 1})",
                note: kept.Paper.Stations.Count.ToString(CultureInfo.InvariantCulture)));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Item(BarToNewPaper, "A new paper…", "Make a new fixed paper whose first station is this mark: Make a paper… opens with it, to draw or add the rest"));
        return lines;
    }

    /// <summary>The mark whose right-click was opened, on the scan on show.</summary>
    private (Specimen Scan, Annotation Mark)? MarkForPaper()
    {
        if (ScanOnShow is not { } scan) return null;
        Annotation? feature = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == _modelPanel.MenuForId);
        return feature != null && StudyBuilder.CanAsk(feature) ? (scan, feature) : null;
    }

    /// <summary>The mark made a station at the end of one of the person's fixed papers (index), or of the paper being made (-1); kept at once, and said.</summary>
    private void AddMarkToPaper(int index)
    {
        if (MarkForPaper() is not { } chosen) return;
        LoadStudyFiles();
        StudyPaper? paper = index < 0 ? _makeKept is { OwnId.Length: 0 } kept ? kept.Paper : null : FixedPapersOfMine().ElementAtOrDefault(index);
        if (paper == null) return;
        (int number, bool already) = StudyPapers.AddMark(paper, chosen.Scan.Id, chosen.Mark);
        string name = chosen.Mark.Name.Trim();
        if (number == 0)
        {
            Notice($"\"{paper.Name}\" has {StudyPaper.MostStations} stations, as many as a paper can: \"{name}\" was not added.");
            return;
        }
        if (already)
        {
            Notice($"\"{name}\" on this scan is station {number} of \"{paper.Name}\" already.");
            return;
        }
        if (index >= 0)
        {
            // A change of the same paper left unsaved in Make a paper… takes the station too.
            if (_makeKept is { } changing && changing.OwnId == paper.Id) StudyPapers.AddMark(changing.Paper, chosen.Scan.Id, chosen.Mark);
            SaveStudyFile();
            ShowStudyWords();
        }
        Notice($"\"{name}\" is now station {number} of \"{paper.Name}\"" + (index < 0 ? ", the paper you are making (not saved yet)." : "."));
    }

    /// <summary>A new paper… : Make a paper… opens on a new fixed paper whose first station is this mark.</summary>
    private void AddMarkToNewPaper()
    {
        if (MarkForPaper() is not { } chosen) return;
        LoadStudyFiles();
        StudyPaper paper = NewMakePaper();
        StudyPapers.AddMark(paper, chosen.Scan.Id, chosen.Mark);
        StudyPaper start = paper.CopyAsItStands();
        // A paper begun from a mark is a new paper not saved: its start is the empty paper, so that it is kept if left.
        start.Stations.Clear();
        _makeKept = (paper, start, "");
        _leftPage = LeftStudy;
        _leftDock.Collapsed = false;
        OpenMakePaper();
    }
}
