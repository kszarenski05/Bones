// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Godot;

namespace Bones.Ui;

/// <summary>One line under "Start a session": a saved session's name, what it asks in a quiet line, and whether it can be started yet.</summary>
public sealed record StudyRow(string Id, string Name, string Line, string Tip, bool Ready = true);

/// <summary>Everything the Study panel shows, in words; the window works them out and hands them over.</summary>
public sealed class StudyWords
{
    /// <summary>Beside "Review": "14 due · 6 new".</summary>
    public string Review { get; init; } = "";
    public string ReviewTip { get; init; } = "";
    public bool ReviewReady { get; init; }
    /// <summary>The daily goal in answers; 0 while none is set, and the panel then shows no goal and no streak.</summary>
    public int Goal { get; init; }
    public int AnswersToday { get; init; }
    public int Streak { get; init; }
    public IReadOnlyList<StudyRow> Sessions { get; init; } = Array.Empty<StudyRow>();
    public string PlanTip { get; init; } = "";
    public bool PlanReady { get; init; }
    /// <summary>Exam papers (L-13; S5): the person's own and the collection's.</summary>
    public IReadOnlyList<StudyRow> Papers { get; init; } = Array.Empty<StudyRow>();
    public string MakePaperTip { get; init; } = "";
    public bool MakePaperReady { get; init; }
    public string OpenFileTip { get; init; } = "";
    public string LastSession { get; init; } = "";
    /// <summary>The last exam paper sat: "15 of 22 · Week 6 practical".</summary>
    public string LastPaper { get; init; } = "";
    public string MostMissed { get; init; } = "";
    /// <summary>The mix-up made most often (L-16): "humerus for femur"; empty before the first.</summary>
    public string MostMixedUp { get; init; } = "";
    public string ComingUp { get; init; } = "";
    public string SeeAllTip { get; init; } = "";
    public bool SeeAllReady { get; init; }
    /// <summary>There are results to forget.</summary>
    public bool AnyResults { get; init; }
}

/// <summary>
/// The Study panel of the left edge, as S1 and S2 draw it: Today (Review,
/// with what is due and new; the goal and the days in a row once a daily
/// goal is set), Start a session (the saved sessions, the same as last
/// time, Plan a session…) and Your results (the last session, what is
/// missed most, what is coming up; See them all…, Study settings…, Forget
/// my results…). It holds no results itself: it shows the words it is
/// given and says what was pressed.
/// </summary>
public partial class StudyPanel : ScrollContainer
{
    public event Action? ReviewWanted;
    public event Action<string>? SessionWanted;
    public event Action? PlanWanted;
    public event Action? SeeAllWanted;
    public event Action? SettingsWanted;
    public event Action? ForgetWanted;
    /// <summary>Learn this bone was pressed (L-30).</summary>
    public event Action? LearnWanted;
    /// <summary>An exam paper was pressed: its first page (L-13).</summary>
    public event Action<string>? PaperWanted;
    /// <summary>A paper's ⋯ was pressed, at this place on the screen.</summary>
    public event Action<string, Vector2>? PaperMenuWanted;
    public event Action? MakePaperWanted;
    /// <summary>Open a file… (a paper or a session from someone else, L-62).</summary>
    public event Action? OpenFileWanted;

    private readonly VBoxContainer _column = new() { Name = "Column", SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Button _review = new() { Name = "Review" };
    private readonly Label _reviewWord = new() { Name = "Word", Text = "Review" }, _reviewCount = new() { Name = "Count" };
    private readonly VBoxContainer _goal = new() { Name = "Goal" };
    private readonly Label _goalWords = new() { Name = "GoalWords" };
    private readonly GoalBar _goalBar = new() { Name = "GoalBar" };
    private readonly Label _streak = new() { Name = "Streak" };
    private readonly VBoxContainer _sessions = new() { Name = "Sessions" };
    private readonly Button _plan = new() { Name = "Plan", Text = "Plan a session…  ⤢" };
    private readonly VBoxContainer _learnHolder = new() { Name = "Learn" };
    private Button? _learn;
    private string _learnLine = "", _learnTip = "";
    private bool _learnReady;
    private readonly Label _last = new() { Name = "LastSession" }, _missed = new() { Name = "MostMissed" }, _mixedUp = new() { Name = "MostMixedUp" }, _coming = new() { Name = "ComingUp" };
    private readonly VBoxContainer _papers = new() { Name = "Papers" };
    private readonly Button _makePaper = new() { Name = "MakePaper", Text = "Make a paper…  ⤢" };
    private readonly Label _lastPaper = new() { Name = "LastPaper" };
    private Control _lastPaperRow = null!;
    private Button _openFile = null!;
    private Button _seeAll = null!, _settings = null!, _forget = null!;
    private StudyWords _words = new();

    public StudyPanel()
    {
        Name = "Study";
        SizeFlagsVertical = SizeFlags.ExpandFill;
        HorizontalScrollMode = ScrollMode.Disabled;
        _column.AddThemeConstantOverride("separation", 0);
        AddChild(_column);

        // ---- Today.
        _column.AddChild(Heading("TODAY", first: true));
        _review.FocusMode = FocusModeEnum.None;
        _review.CustomMinimumSize = new Vector2(0f, 44f);
        StyleBoxFlat lit = Look.Box(Look.Chosen, 6, -1, Look.Accent), over = Look.Box(Look.Chosen.Lightened(0.06f), 6, -1, Look.Accent), off = Look.Box(Look.Field, 6, -1, Look.FieldLine);
        _review.AddThemeStyleboxOverride("normal", lit);
        _review.AddThemeStyleboxOverride("hover", over);
        _review.AddThemeStyleboxOverride("pressed", over);
        _review.AddThemeStyleboxOverride("disabled", off);
        _review.AddThemeStyleboxOverride("focus", Look.Nothing());
        _review.Pressed += () => ReviewWanted?.Invoke();
        // Its two ends: the word at the left, what is due and new at the right.
        HBoxContainer ends = new() { MouseFilter = MouseFilterEnum.Ignore };
        ends.SetAnchorsPreset(LayoutPreset.FullRect);
        ends.OffsetLeft = 16f;
        ends.OffsetRight = -16f;
        _reviewWord.VerticalAlignment = VerticalAlignment.Center;
        _reviewWord.MouseFilter = MouseFilterEnum.Ignore;
        Look.FontSize(_reviewWord, 16);
        Look.MakeStrong(_reviewWord);
        ends.AddChild(_reviewWord);
        ends.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _reviewCount.VerticalAlignment = VerticalAlignment.Center;
        _reviewCount.MouseFilter = MouseFilterEnum.Ignore;
        Look.FontSize(_reviewCount, 14);
        ends.AddChild(_reviewCount);
        _review.AddChild(ends);
        _column.AddChild(Padded(_review, 2, 4));
        _column.AddChild(Padded(Quiet("ReviewHint", "What is due first, then new things up to your daily limit. Due today: things you are about to forget."), 0, 6));

        _goal.AddThemeConstantOverride("separation", 4);
        HBoxContainer goalRow = new();
        Label goalName = new() { Text = "Today’s goal" };
        Look.FontSize(goalName, 14);
        goalRow.AddChild(goalName);
        goalRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Look.FontSize(_goalWords, 14);
        _goalWords.AddThemeColorOverride("font_color", Look.Quiet);
        goalRow.AddChild(_goalWords);
        _goal.AddChild(goalRow);
        _goal.AddChild(_goalBar);
        Look.FontSize(_streak, 13);
        _streak.AddThemeColorOverride("font_color", Look.Quiet);
        _goal.AddChild(_streak);
        _goal.TooltipText = Bones.Ui.Tips.Text("Today’s answers against your daily goal, and the days in a row you reached it. The goal is set in Study settings…");
        _goal.MouseFilter = MouseFilterEnum.Stop;
        _column.AddChild(Padded(_goal, 2, 8, "GoalBlock"));

        // ---- Start a session.
        _column.AddChild(Rule());
        _column.AddChild(Heading("START A SESSION"));
        _sessions.AddThemeConstantOverride("separation", 0);
        _column.AddChild(_sessions);
        _plan.FocusMode = FocusModeEnum.None;
        _plan.CustomMinimumSize = new Vector2(0f, 44f);
        Look.FontSize(_plan, 16);
        Look.MakeStrong(_plan);
        _plan.AddThemeStyleboxOverride("normal", Look.Box(Look.Field, 6, -1, Look.FieldLine));
        _plan.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 6, -1, Look.FieldLine));
        _plan.AddThemeStyleboxOverride("pressed", Look.Box(Look.Selected, 6, -1, Look.FieldLine));
        _plan.AddThemeStyleboxOverride("disabled", Look.Box(Look.Field, 6, -1, Look.FieldLine));
        _plan.AddThemeStyleboxOverride("focus", Look.Nothing());
        _plan.Pressed += () => PlanWanted?.Invoke();
        _column.AddChild(Padded(_plan, 10, 4));

        // ---- Exam papers (L-13; S5, under a heading of their own: answer 1, D-259).
        _column.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 6f), MouseFilter = MouseFilterEnum.Ignore });
        _column.AddChild(Rule());
        HBoxContainer papersHead = new() { Name = "ExamPapers" };
        papersHead.AddThemeConstantOverride("separation", 8);
        Label papersHeading = Heading("EXAM PAPERS");
        papersHeading.AddThemeColorOverride("font_color", Look.Accent);
        papersHead.AddChild(papersHeading);
        papersHead.AddChild(NewTag());
        _column.AddChild(papersHead);
        _papers.AddThemeConstantOverride("separation", 0);
        _column.AddChild(_papers);
        _makePaper.FocusMode = FocusModeEnum.None;
        _makePaper.CustomMinimumSize = new Vector2(0f, 44f);
        Look.FontSize(_makePaper, 16);
        Look.MakeStrong(_makePaper);
        _makePaper.AddThemeStyleboxOverride("normal", Look.Box(Look.Field, 6, -1, Look.FieldLine));
        _makePaper.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 6, -1, Look.FieldLine));
        _makePaper.AddThemeStyleboxOverride("pressed", Look.Box(Look.Selected, 6, -1, Look.FieldLine));
        _makePaper.AddThemeStyleboxOverride("disabled", Look.Box(Look.Field, 6, -1, Look.FieldLine));
        _makePaper.AddThemeStyleboxOverride("focus", Look.Nothing());
        _makePaper.Pressed += () => MakePaperWanted?.Invoke();
        _column.AddChild(Padded(_makePaper, 8, 2));
        HBoxContainer openRow = new() { Name = "OpenRow" };
        _openFile = Link("OpenFile", "Open a file…", () => OpenFileWanted?.Invoke());
        openRow.AddChild(_openFile);
        openRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        Label openWhat = new() { Name = "OpenWhat", Text = "a paper or a session", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(openWhat, 13);
        openWhat.AddThemeColorOverride("font_color", Look.Quiet);
        openRow.AddChild(openWhat);
        _column.AddChild(Padded(openRow, 2, 6));

        // ---- Before testing: Learn this bone (L-30; S4).
        _column.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 6f), MouseFilter = MouseFilterEnum.Ignore });
        _column.AddChild(Rule());
        HBoxContainer before = new() { Name = "BeforeTesting" };
        before.AddThemeConstantOverride("separation", 8);
        before.AddChild(Heading("BEFORE TESTING"));
        Label isNew = new() { Name = "New", Text = "NEW", SizeFlagsVertical = SizeFlags.ShrinkEnd };
        Look.FontSize(isNew, 11);
        Look.MakeStrong(isNew);
        isNew.AddThemeColorOverride("font_color", Look.Window);
        isNew.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 2));
        before.AddChild(isNew);
        _column.AddChild(before);
        _learnHolder.AddThemeConstantOverride("separation", 0);
        _column.AddChild(_learnHolder);
        _column.AddChild(Padded(Quiet("LearnWords", "A walk round the scan on show, landmark by landmark. Greyed when the scan has no marked landmark."), 0, 4));
        ShowLearn("no scan on show", "Learn this bone needs a scan on show that has landmarks marked on it", false);

        // ---- Your results.
        _column.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 10f), MouseFilter = MouseFilterEnum.Ignore });
        _column.AddChild(Rule());
        _column.AddChild(Heading("YOUR RESULTS"));
        _column.AddChild(ResultRow("Last session", _last, "How the last session you counted went: how many right of how many asked, and when"));
        _lastPaperRow = ResultRow("Last paper", _lastPaper, "How the last exam paper you sat went: its marks out of how many, and its name. Its answer sheet was shown at its end");
        _lastPaperRow.Name = "LastPaperRow";
        _column.AddChild(_lastPaperRow);
        _column.AddChild(ResultRow("Most often missed", _missed, "What you have answered wrong most often. It comes back sooner, and My weak spots asks it first"));
        _column.AddChild(ResultRow("Most often mixed up", _mixedUp, "The bone you have most often named for another (you chose, for what it was). My mix-ups asks such pairs back to back; See them all… lists them all"));
        _column.AddChild(ResultRow("Coming up", _coming, "How many things fall due for review tomorrow and within the next seven days, so that the days ahead can be planned"));
        HBoxContainer links = new() { Name = "Links" };
        _seeAll = Link("SeeAll", "See them all…", () => SeeAllWanted?.Invoke());
        links.AddChild(_seeAll);
        links.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _settings = Link("Settings", "Study settings…", () => SettingsWanted?.Invoke());
        _settings.TooltipText = Bones.Ui.Tips.Text("Yours for every session: how much to remember, new things per day, an exam date, a daily goal and the study log. A small window of its own");
        links.AddChild(_settings);
        _column.AddChild(Padded(links, 4, 2));
        HBoxContainer forgetRow = new() { Name = "ForgetRow" };
        forgetRow.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _forget = Link("Forget", "Forget my results…", () => ForgetWanted?.Invoke());
        _forget.AddThemeColorOverride("font_color", Look.Quiet);
        forgetRow.AddChild(_forget);
        _column.AddChild(Padded(forgetRow, 0, 4));
        Show(_words);
    }

    /// <summary>Show these words; nothing is worked out here.</summary>
    public void Show(StudyWords words)
    {
        _words = words;
        _reviewCount.Text = words.Review;
        _review.Disabled = !words.ReviewReady;
        _review.TooltipText = Bones.Ui.Tips.Text(words.ReviewTip);
        Color ink = words.ReviewReady ? Look.TextOnChosen : Look.Disabled;
        _reviewWord.AddThemeColorOverride("font_color", ink);
        _reviewCount.AddThemeColorOverride("font_color", ink);

        _goal.GetParent<Control>().Visible = words.Goal > 0;
        _goalWords.Text = $"{words.AnswersToday} of {words.Goal} answers";
        _goalBar.Share = words.Goal > 0 ? Mathf.Clamp((float)words.AnswersToday / words.Goal, 0f, 1f) : 0f;
        _streak.Text = words.Streak == 1 ? "1 day in a row" : $"{words.Streak} days in a row";

        foreach (Node child in _sessions.GetChildren())
        {
            _sessions.RemoveChild(child);
            child.QueueFree();
        }
        foreach (StudyRow row in words.Sessions) _sessions.AddChild(SessionButton(row));

        _plan.Disabled = !words.PlanReady;
        _plan.TooltipText = Bones.Ui.Tips.Text(words.PlanTip);

        foreach (Node child in _papers.GetChildren())
        {
            _papers.RemoveChild(child);
            child.QueueFree();
        }
        foreach (StudyRow row in words.Papers) _papers.AddChild(PaperRow(row));
        _makePaper.Disabled = !words.MakePaperReady;
        _makePaper.TooltipText = Bones.Ui.Tips.Text(words.MakePaperTip.Length > 0 ? words.MakePaperTip : "Make an exam paper: its stations, what each asks, its time, its spelling");
        _openFile.TooltipText = Bones.Ui.Tips.Text(words.OpenFileTip.Length > 0 ? words.OpenFileTip : "Open an exam paper or a study session from a file someone gave you");
        _lastPaper.Text = words.LastPaper;
        _lastPaperRow.Visible = words.LastPaper.Length > 0;
        _last.Text = words.LastSession.Length > 0 ? words.LastSession : "none yet";
        _missed.Text = words.MostMissed.Length > 0 ? words.MostMissed : "nothing yet";
        _coming.Text = words.ComingUp.Length > 0 ? words.ComingUp : "nothing yet";
        _mixedUp.Text = words.MostMixedUp.Length > 0 ? words.MostMixedUp : "nothing yet";
        _seeAll.Disabled = !words.SeeAllReady;
        _seeAll.TooltipText = Bones.Ui.Tips.Text(words.SeeAllTip);
        _forget.Disabled = !words.AnyResults;
        _forget.TooltipText = Bones.Ui.Tips.Text(words.AnyResults
            ? "Forget every answer kept on this computer, so that everything counts as not met yet. Your saved sessions and study settings stay. Asked first"
            : "Nothing to forget: no answers are kept on this computer yet");
    }

    /// <summary>The words on show.</summary>
    public StudyWords Words => _words;

    public Button ReviewButton => _review;
    public Button PlanButton => _plan;
    public Button SeeAllButton => _seeAll;
    public Button SettingsButton => _settings;
    public Button ForgetButton => _forget;
    public Control GoalBlock => _goal.GetParent<Control>();
    public float GoalShare => _goalBar.Share;
    public string GoalText => _goalWords.Text + " · " + _streak.Text;
    public string ReviewCount => _reviewCount.Text;
    public string LastText => _last.Text;
    public string MissedText => _missed.Text;
    public string ComingText => _coming.Text;
    public string MixedUpText => _mixedUp.Text;
    public int SessionCount => _sessions.GetChildCount();
    public Button SessionAt(int index) => _sessions.GetChild<Button>(index);
    public int PaperCount => _papers.GetChildCount();
    /// <summary>A paper's row: its button (the paper's first page), then its ⋯.</summary>
    public Button PaperAt(int index) => _papers.GetChild(index).GetChild<Button>(0);
    public Button PaperMoreAt(int index) => _papers.GetChild(index).GetChild<Button>(1);
    public Button MakePaperButton => _makePaper;
    public Button OpenFileButton => _openFile;
    public string LastPaperText => _lastPaperRow.Visible ? _lastPaper.Text : "";

    // ---- The parts ---------------------------------------------------------------------

    /// <summary>
    /// The Learn this bone button's second line ("Humerus · 12 marked"), its
    /// tooltip, and whether it can be pressed: greyed when the scan on show
    /// has no marked landmark.
    /// </summary>
    public void ShowLearn(string line, string tip, bool ready)
    {
        if (_learn != null && line == _learnLine && tip == _learnTip && ready == _learnReady) return;
        _learnLine = line;
        _learnTip = tip;
        _learnReady = ready;
        foreach (Node child in _learnHolder.GetChildren())
        {
            _learnHolder.RemoveChild(child);
            child.QueueFree();
        }
        _learn = SessionButton(new StudyRow("learn", "Learn this bone", line, tip, ready), () => LearnWanted?.Invoke());
        _learn.Name = "LearnThisBone";
        _learnHolder.AddChild(_learn);
    }

    public Button LearnButton => _learn!;
    public string LearnLine => _learnLine;

    /// <summary>The small NEW mark beside a heading.</summary>
    private static Label NewTag()
    {
        Label isNew = new() { Name = "New", Text = "NEW", SizeFlagsVertical = SizeFlags.ShrinkEnd };
        Look.FontSize(isNew, 11);
        Look.MakeStrong(isNew);
        isNew.AddThemeColorOverride("font_color", Look.Window);
        isNew.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 2));
        return isNew;
    }

    /// <summary>An exam paper: its name and its line, as a saved session's; a ⋯ beside it opens its menu.</summary>
    private HBoxContainer PaperRow(StudyRow row)
    {
        HBoxContainer line = new() { Name = "Paper_" + row.Id };
        line.AddThemeConstantOverride("separation", 0);
        string id = row.Id;
        Button paper = SessionButton(row, () => PaperWanted?.Invoke(id));
        paper.Name = "Open";
        paper.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        line.AddChild(paper);
        Button more = new()
        {
            Name = "More", Text = "⋯", Flat = true, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 0f),
            TooltipText = Bones.Ui.Tips.Text($"More for \"{row.Name}\": sit it, save it to a file, copy, rename, move or remove it"),
        };
        Look.FontSize(more, 16);
        more.AddThemeColorOverride("font_color", Look.Quiet);
        more.Pressed += () => PaperMenuWanted?.Invoke(id, more.GetScreenPosition() + new Vector2(0f, more.Size.Y));
        line.AddChild(more);
        return line;
    }

    private static Label Heading(string words, bool first = false)
    {
        Label heading = new() { Text = words };
        Look.FontSize(heading, 12);
        Look.MakeStrong(heading);
        heading.AddThemeColorOverride("font_color", Look.Dim);
        heading.AddThemeStyleboxOverride("normal", Look.Nothing(4, first ? 4 : 12, 4, 4));
        return heading;
    }

    private static Label Quiet(string name, string words)
    {
        Label label = new() { Name = name, Text = words, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Look.FontSize(label, 13);
        label.AddThemeColorOverride("font_color", Look.Quiet);
        return label;
    }

    private static ColorRect Rule() => new() { Color = Look.Line, CustomMinimumSize = new Vector2(0f, 1f), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Padded(Control content, int top, int bottom, string name = "")
    {
        MarginContainer margin = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (name.Length > 0) margin.Name = name;
        margin.AddThemeConstantOverride("margin_left", 4);
        margin.AddThemeConstantOverride("margin_right", 4);
        margin.AddThemeConstantOverride("margin_top", top);
        margin.AddThemeConstantOverride("margin_bottom", bottom);
        margin.AddChild(content);
        return margin;
    }

    private static Control ResultRow(string name, Label value, string tip)
    {
        HBoxContainer row = new() { Name = value.Name + "Row", MouseFilter = MouseFilterEnum.Stop, TooltipText = Bones.Ui.Tips.Text(tip) };
        row.AddThemeConstantOverride("separation", 8);
        Label label = new() { Text = name };
        Look.FontSize(label, 15);
        row.AddChild(label);
        value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.ClipText = true;
        value.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        Look.FontSize(value, 14);
        value.AddThemeColorOverride("font_color", Look.Quiet);
        row.AddChild(value);
        return Padded(row, 4, 4);
    }

    private static Button Link(string name, string text, Action pressed)
    {
        Button button = new() { Name = name, Text = text, Flat = true, FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
        Look.FontSize(button, 14);
        button.AddThemeColorOverride("font_color", Look.Accent);
        button.AddThemeColorOverride("font_hover_color", Look.Text);
        button.AddThemeColorOverride("font_pressed_color", Look.Text);
        button.AddThemeColorOverride("font_disabled_color", Look.Disabled);
        foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus" }) button.AddThemeStyleboxOverride(state, Look.Nothing(2, 1, 2, 1));
        button.Pressed += pressed;
        return button;
    }

    /// <summary>A saved session: its name, and under it what it asks, in a quiet line that is cut short when the panel is narrow.</summary>
    private Button SessionButton(StudyRow row, Action? pressed = null)
    {
        Button button = new()
        {
            Name = "Session_" + row.Id,
            FocusMode = FocusModeEnum.None,
            Disabled = !row.Ready,
            TooltipText = Bones.Ui.Tips.Text(row.Tip),
            ClipContents = true,
        };
        button.AddThemeStyleboxOverride("normal", Look.Nothing());
        button.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 5));
        button.AddThemeStyleboxOverride("pressed", Look.Box(Look.Selected, 5));
        button.AddThemeStyleboxOverride("disabled", Look.Nothing());
        button.AddThemeStyleboxOverride("focus", Look.Nothing());
        VBoxContainer lines = new() { Name = "Lines", MouseFilter = MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 1);
        lines.SetAnchorsPreset(LayoutPreset.FullRect);
        lines.OffsetLeft = 4f;
        lines.OffsetRight = -4f;
        lines.OffsetTop = 6f;
        lines.OffsetBottom = -6f;
        Label name = new() { Name = "Name", Text = row.Name, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore };
        Look.FontSize(name, 15);
        Look.MakeStrong(name);
        if (!row.Ready) name.AddThemeColorOverride("font_color", Look.Disabled);
        lines.AddChild(name);
        Label line = new() { Name = "Line", Text = row.Line, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore };
        Look.FontSize(line, 13);
        line.AddThemeColorOverride("font_color", row.Ready ? Look.Quiet : Look.Disabled);
        lines.AddChild(line);
        button.AddChild(lines);
        // A Button takes no height from what is laid over it: the two lines give it.
        void Measure() => button.CustomMinimumSize = new Vector2(0f, 12f + 1f + name.GetThemeFont("font").GetHeight(name.GetThemeFontSize("font_size")) + line.GetThemeFont("font").GetHeight(line.GetThemeFontSize("font_size")));
        button.Ready += Measure;
        button.ThemeChanged += Measure;
        string id = row.Id;
        if (pressed != null) button.Pressed += pressed;
        else button.Pressed += () => SessionWanted?.Invoke(id);
        return button;
    }
}

/// <summary>The thin bar under "Today’s goal" on the Study panel: how far today's answers are toward it.</summary>
public partial class GoalBar : Control
{
    private float _share;

    public GoalBar()
    {
        CustomMinimumSize = new Vector2(0f, 6f);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public float Share
    {
        get => _share;
        set
        {
            _share = value;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        DrawStyleBox(Look.Box(Look.Field, 3, 0), new Rect2(Vector2.Zero, Size));
        if (_share > 0f) DrawStyleBox(Look.Box(Look.Accent, 3, 0), new Rect2(Vector2.Zero, new Vector2(Mathf.Max(6f, Size.X * _share), Size.Y)));
    }
}
