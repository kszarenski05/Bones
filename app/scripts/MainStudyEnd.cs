// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The study mode's Stage 4: the end of a session (S1's and S2's end
/// boards) and See them all…. When a session ends the Study panel shows
/// how it went: the score, the marks as counts, what was sure but wrong
/// first, then the rest missed, then what was right with a slip, each
/// with Show it; today's goal (when one is set) and what is due; Ask the
/// missed ones again, A new session…, Back to the collection. The right
/// edge stays folded until the end is left. See them all… opens every
/// thing asked so far in a window of its own.
/// </summary>
public partial class Main
{
    /// <summary>The end of a session is on show in the Study panel.</summary>
    private bool _sessionEndOn;
    private Control? _sessionEndPage;
    private VBoxContainer _sessionEndRows = null!;
    private Button? _sessionEndAgain, _sessionEndNew, _sessionEndBack;
    private Label? _sessionEndScore, _sessionEndWords, _sessionEndCounts, _sessionEndToday, _sessionEndKept;
    private readonly List<(StudyAnswer Answer, Button ShowIt, string Group)> _sessionEndLines = new();
    /// <summary>An answer asked to be shown, waiting for its scan; and the one on show.</summary>
    private StudyAnswer? _sessionShowWanted, _sessionShown;

    private Control BuildSessionEndPage()
    {
        ScrollContainer page = new() { Name = "SessionEndPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _sessionEndRows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _sessionEndRows.AddThemeConstantOverride("separation", 6);
        page.AddChild(_sessionEndRows);
        _sessionEndPage = page;
        return page;
    }

    /// <summary>The session's first answers (not those asked again), which are what the end counts.</summary>
    private static List<StudyAnswer> FirstAnswers(StudySession over) => over.Answers.Where(a => !a.Repeat).ToList();

    /// <summary>Show the end of the session just over in the Study panel.</summary>
    private void ShowSessionEnd()
    {
        if (_sessionEndPage == null || _sessionOver == null) return;
        _sessionEndOn = true;
        _sessionShown = null;
        _sessionShowWanted = null;
        _leftPage = LeftStudy;
        _leftDock.Collapsed = false;
        FillSessionEnd();
        // An exam paper's end: its answer sheet, widened over the window.
        ShowPaperSheetAtEnd();
        ApplyLeftPage();
    }

    /// <summary>Leave the end of a session: the window is put as it was before the session (the right edge; whatever Show it laid on the scan).</summary>
    private void LeaveSessionEnd()
    {
        if (!_sessionEndOn) return;
        LeavePaperSheet();
        _sessionEndOn = false;
        _sessionShown = null;
        _sessionShowWanted = null;
        LeaveQuestionView();
        _annotationLayer.ShowAnyway = null;
        _rightDock.Collapsed = _sessionRightWasFolded;
        UpdateStatus();
        DrawAnnotations();
        _studyStale = true;
    }

    /// <summary>Back to the collection: the end is left and the Study panel is itself again.</summary>
    private void SessionEndBack()
    {
        LeaveSessionEnd();
        ApplyLeftPage();
        RefreshStudy();
        WindowChanged();
    }

    /// <summary>A new session…: the end is left and the planner opened.</summary>
    private void SessionEndNew()
    {
        SessionEndBack();
        OpenPlan();
    }

    /// <summary>Ask the missed ones again: a session of what was missed, with the same choices.</summary>
    private void SessionEndAgain()
    {
        if (_sessionOver is not { } over || StudySessionOn || _paperSitting) return;
        List<Question> missed = over.MissedForTheEnd().Select(a => a.Question).GroupBy(q => q.Key).Select(g => g.First()).ToList();
        if (missed.Count == 0) return;
        _sessionShown = null;
        _sessionShowWanted = null;
        LeaveQuestionView();
        BeginSession(_sessionScans, missed);
    }

    /// <summary>Show it: open the answer's scan as the question showed it, with the mark drawn and named.</summary>
    private void SessionShowIt(StudyAnswer answer)
    {
        if (!_sessionEndOn) return;
        LeaveQuestionView();
        _sessionShown = answer;
        _sessionShowWanted = answer;
        MarkSessionEndLines();
        if (_specimenOnShow?.Id != answer.Question.SpecimenId || _subject == null)
        {
            _sessionShowing = true;
            try { ShowSpecimen(answer.Question.SpecimenId); }
            finally { _sessionShowing = false; }
        }
    }

    /// <summary>Each frame while the end is on show: once the scan asked for is on show, put the answer on it.</summary>
    private void PollSessionEnd()
    {
        if (!_sessionEndOn || _sessionShowWanted is not { } answer) return;
        Question question = answer.Question;
        if (_subject == null || _specimenOnShow?.Id != question.SpecimenId || ScanIsLoading) return;
        _sessionShowWanted = null;
        _rig.ResetView(snap: true);
        if (question is { Kind: QuestionKind.PartOfBone or QuestionKind.MysteryBone, Part: { } part })
        {
            // A mystery bone: at the look it was answered at (its closest, when no answer was given).
            double share = question.Kind == QuestionKind.MysteryBone && question.Looks.Count > 0 ? question.Looks[System.Math.Clamp(answer.Look, 1, question.Looks.Count) - 1] : part.Share;
            ShowQuestionPart(part, share, snap: true);
            // Seen as it was asked, and free: it can be drawn back at once.
            _sessionPart = null;
        }
        else if (question is { Kind: QuestionKind.SectionOfBone, Cut: { } cut }) ShowQuestionCut(cut);
        else if (OnTheBone(question)) ShowSessionEndOnBone(answer);
        else if (question.FeatureIds.Count > 0) FaceSessionFeature(question);
        Select(null);
        UpdateStatus();
        DrawAnnotations();
    }

    /// <summary>What the end's line says of an answer that was not right, or was right with a slip: what the person did.</summary>
    private static string SessionYouWords(StudyAnswer answer)
    {
        Question question = answer.Question;
        // An exam paper's station left empty: at the bell, or by going on.
        if (question.Station > 0 && answer.Given.Trim().Length == 0) return answer.TimedOut ? "no answer: the bell" : "no answer";
        if (answer.TimedOut) return "the time ran out";
        if (answer.GaveUp) return "you asked to be shown";
        if (question.Kind == QuestionKind.FindFeature) return answer.Mark == AnswerMark.Close ? "you clicked near it, not on it" : "you clicked off it";
        if (SessionOnBoneYouWords(answer) is { Length: > 0 } onBone) return onBone;
        string given = answer.Given.Trim();
        if (given.Length == 0) return "no answer";
        string side = question.SideAsked && answer.SideGiven is { } said ? (said == Bones.Core.Side.Left ? ", left" : ", right") : "";
        string look = question.Kind == QuestionKind.MysteryBone && answer.Look > 0 ? $" at look {answer.Look}" : "";
        return question.Mode == AnswerMode.Typed ? $"you typed “{given}”{look}" : $"you chose {given}{side}{look}";
    }

    /// <summary>The right answer as the end's line gives it: for a find question, the bone it is on.</summary>
    private string SessionEndAnswer(Question question)
    {
        if (question.Kind is not (QuestionKind.FindFeature or QuestionKind.TraceFeature or QuestionKind.PaintFeature)) return question.Answer;
        Bone? bone = _pack?.Bones.FirstOrDefault(b => b.Id == question.BoneId);
        string name = bone == null || _pack == null ? "" : StudyNames.Shown(_pack, bone, NameForms.English);
        return name.Length == 0 ? "on the bone" : "on the " + char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>Fill the end's page from the session just over.</summary>
    private void FillSessionEnd()
    {
        if (_sessionEndPage == null || _sessionOver is not { } over || _sessionOverRecord is not { } record) return;
        foreach (Node old in _sessionEndRows.GetChildren())
        {
            _sessionEndRows.RemoveChild(old);
            old.QueueFree();
        }
        _sessionEndLines.Clear();
        List<StudyAnswer> first = FirstAnswers(over);

        // The score, large; then what it is of.
        HBoxContainer top = new() { Name = "Top" };
        top.AddThemeConstantOverride("separation", 10);
        _sessionEndScore = new Label { Name = "Score", Text = $"{record.Right} of {record.Asked}" };
        Look.FontSize(_sessionEndScore, 30);
        Look.MakeStrong(_sessionEndScore);
        _sessionEndScore.AddThemeColorOverride("font_color", Look.Accent);
        top.AddChild(_sessionEndScore);
        _sessionEndWords = PlanQuiet("Words", "right this session · " + _sessionName + (record.Exam ? " · an exam" : "") + (over.Counts ? "" : " · practice"), 14);
        _sessionEndWords.VerticalAlignment = VerticalAlignment.Bottom;
        top.AddChild(_sessionEndWords);
        _sessionEndRows.AddChild(top);

        // The marks as counts: right, close (a slip, or nearly), wrong.
        int right = first.Count(a => a.Mark == AnswerMark.Right && a.Right), close = first.Count(a => a.Mark == AnswerMark.Close), wrong = first.Count - right - close;
        _sessionEndCounts = PlanQuiet("Counts", $"{right} right   ·   {close} close   ·   {wrong} wrong", 14);
        _sessionEndCounts.AddThemeColorOverride("font_color", Look.Text);
        _sessionEndCounts.TooltipText = Bones.Ui.Tips.Text("How the first answers were marked: right; close (right with a spelling slip, or the right thing refused for its spelling or side, or a click near the feature); wrong. Questions asked again are not counted");
        _sessionEndCounts.MouseFilter = Control.MouseFilterEnum.Stop;
        _sessionEndRows.AddChild(_sessionEndCounts);

        // Sure but wrong first (when how sure was asked), then the rest missed, then right with a slip.
        List<StudyAnswer> missed = over.MissedForTheEnd();
        List<StudyAnswer> sureWrong = missed.Where(a => a.SureButWrong).ToList(), rest = missed.Where(a => !a.SureButWrong).ToList();
        List<StudyAnswer> slips = first.Where(a => a.Right && a.Mark == AnswerMark.Close).ToList();
        AddSessionEndGroup("SURE BUT WRONG", "SureWrong", sureWrong, tag: "SURE");
        AddSessionEndGroup("MISSED", "Missed", rest, tag: "");
        AddSessionEndGroup("RIGHT, WITH A SLIP", "Slips", slips, tag: "");
        if (missed.Count == 0 && slips.Count == 0)
        {
            Label clean = PlanQuiet("Clean", "Nothing missed.", 14);
            clean.AddThemeColorOverride("font_color", Look.Text);
            _sessionEndRows.AddChild(clean);
        }

        // Today: the goal (only when a daily goal is set) and what is due.
        string day = StudyDay();
        StudySettings settings = _studyFile.Settings;
        List<string> today = new();
        if (settings.DailyGoal > 0)
        {
            int answers = _studyProgress.AnswersOn(day), streak = _studyProgress.Streak(day, settings.DailyGoal);
            today.Add($"Goal   {answers} of {settings.DailyGoal}" + (answers >= settings.DailyGoal ? ": met" : "") + (streak > 0 ? $" · {streak} {(streak == 1 ? "day" : "days")} in a row" : ""));
        }
        if (_studyProgress.Items.Count > 0)
        {
            int due = _studyProgress.DueCount(day, null, settings.ExamDate);
            (int tomorrow, _) = StudyResults.ComingUp(_studyProgress, day, settings.ExamDate);
            today.Add($"Due   {(due == 0 ? "none left today" : $"{due} left today")} · {tomorrow} tomorrow");
        }
        if (today.Count > 0)
        {
            _sessionEndRows.AddChild(PlanHeading("TODAY"));
            _sessionEndToday = PlanQuiet("Today", string.Join("\n", today), 14);
            _sessionEndToday.AddThemeColorOverride("font_color", Look.Text);
            _sessionEndRows.AddChild(_sessionEndToday);
        }
        else _sessionEndToday = null;

        _sessionEndRows.AddChild(Rule());
        Button Wide(string name, string text, string tip, System.Action pressed, bool strong = false)
        {
            Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(38)), TooltipText = Bones.Ui.Tips.Text(tip) };
            Look.FontSize(button, 15);
            if (strong) Look.MakeStrong(button);
            button.Pressed += pressed;
            _sessionEndRows.AddChild(button);
            return button;
        }
        _sessionEndAgain = Wide("Again", "Ask the missed ones again", missed.Count > 0 ? $"A session of the {(missed.Count == 1 ? "one question" : $"{missed.Count} questions")} missed, asked the same way" : "Nothing was missed, so there is nothing to ask again", SessionEndAgain, strong: true);
        _sessionEndAgain.Disabled = missed.Count == 0 || _paperSitting;
        // An exam paper is sat again whole, from its answer sheet.
        if (_paperSitting) _sessionEndAgain.TooltipText = Bones.Ui.Tips.Text("A paper is sat again whole: ⤢ in the heading opens its answer sheet, with Sit it again");
        _sessionEndNew = Wide("New", "A new session…", "Plan another session: the planner opens, with the choices of this one", SessionEndNew);
        _sessionEndBack = Wide("Back", "Back to the collection", "Leave the session: the window is put as it was before it (Escape)", SessionEndBack);
        _sessionEndKept = PlanQuiet("Kept", over.Counts ? "Kept on this computer: next time, what you missed comes up sooner." : "Practice: nothing was kept.", 12);
        _sessionEndRows.AddChild(_sessionEndKept);
        MarkSessionEndLines();
    }

    /// <summary>One group of the end's lines under its heading with its count; nothing when it is empty.</summary>
    private void AddSessionEndGroup(string heading, string name, List<StudyAnswer> answers, string tag)
    {
        if (answers.Count == 0) return;
        Label title = PlanHeading($"{heading} ({answers.Count})");
        title.Name = name;
        _sessionEndRows.AddChild(title);
        int number = 0;
        foreach (StudyAnswer answer in answers)
        {
            Question question = answer.Question;
            VBoxContainer line = new() { Name = $"{name}{++number}" };
            line.AddThemeConstantOverride("separation", 0);
            HBoxContainer first = new() { Name = "First" };
            first.AddThemeConstantOverride("separation", 6);
            Label prompt = PlanQuiet("Prompt", question.Kind == QuestionKind.FindFeature ? "Find it: " + question.Answer : question.Prompt);
            first.AddChild(prompt);
            if (tag.Length > 0)
            {
                Label mark = new() { Name = "Tag", Text = tag, VerticalAlignment = VerticalAlignment.Center };
                Look.FontSize(mark, 11);
                Look.MakeStrong(mark);
                mark.AddThemeColorOverride("font_color", Look.Warning);
                first.AddChild(mark);
            }
            Button show = new()
            {
                Name = "ShowIt", Text = "Show it", FocusMode = Control.FocusModeEnum.None, ToggleMode = false, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TooltipText = Bones.Ui.Tips.Text("Open that scan at the answer, as the question showed it, with the mark drawn and named"),
            };
            Look.FontSize(show, 13);
            StudyAnswer shown = answer;
            show.Pressed += () => SessionShowIt(shown);
            first.AddChild(show);
            // Its name can be heard (L-71): the session is over, so no name is hidden any more.
            string spoken = SessionSpokenAnswer(question);
            if (SpeakersShown && spoken.Length > 0) first.AddChild(NewSpeaker("SayIt", () => spoken));
            line.AddChild(first);
            Label what = new() { Name = "Answer", Text = SessionEndAnswer(question), AutowrapMode = TextServer.AutowrapMode.WordSmart };
            Look.FontSize(what, 15);
            Look.MakeStrong(what);
            line.AddChild(what);
            // A typed answer that was refused says why (another structure's name, the spelling, the side); a slip accepted is plain from what was typed.
            string advice = answer.Right || answer.TimedOut || answer.GaveUp || question.Mode != AnswerMode.Typed ? "" : answer.Advice;
            Label you = PlanQuiet("You", "· " + SessionYouWords(answer) + (advice.Length > 0 ? "  " + advice : ""));
            line.AddChild(you);
            _sessionEndRows.AddChild(line);
            _sessionEndLines.Add((answer, show, name));
        }
    }

    /// <summary>The line whose answer is on show says so on its button.</summary>
    private void MarkSessionEndLines()
    {
        foreach ((StudyAnswer answer, Button show, _) in _sessionEndLines)
        {
            if (!GodotObject.IsInstanceValid(show)) continue;
            bool on = answer == _sessionShown;
            show.Text = on ? "On show" : "Show it";
            show.AddThemeColorOverride("font_color", on ? Look.Accent : Look.Text);
        }
    }

    // ---- See them all… ----------------------------------------------------------------------

    private Window? _resultsWindow;
    private Tree? _resultsTree;
    private Label? _resultsSummary;
    private bool _resultsDragging;
    private int _resultsSort = -1;
    private bool _resultsDescending;
    private List<ResultRow> _resultsRows = new();
    private static readonly string[] ResultsColumns = { "What", "Asked as", "Asked", "Right", "Last asked", "Due", "Remembered" };

    /// <summary>See them all…: everything asked so far, in a window of its own.</summary>
    private void OpenStudyResults()
    {
        if (!IsInsideTree()) return;
        LoadStudyFiles();
        BuildStudyResultsWindow();
        FillStudyResults();
        if (_resultsWindow!.Visible)
        {
            _resultsWindow.GrabFocus();
            return;
        }
        // Wider with the whole skeleton at its left (G4-uses).
        _resultsWindow.PopupCentered(new Vector2I(Look.Px(_pack?.Skeleton != null ? 1080 : 900), Look.Px(_pack?.Skeleton != null ? 620 : 560)));
    }

    private void BuildStudyResultsWindow()
    {
        if (_resultsWindow != null) return;
        Window window = new()
        {
            Name = "StudyResults", Title = "Your results", Visible = false, Transient = true, Exclusive = false, Borderless = true, Unresizable = false, WrapControls = false,
            MinSize = new Vector2I(Look.Px(620), Look.Px(320)),
        };
        _resultsWindow = window;
        window.CloseRequested += () => window.Hide();
        window.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) window.Hide();
        };
        AddChild(window);
        Panel backing = new() { Name = "Backing" };
        backing.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 10, 0, Look.FieldLine));
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        window.AddChild(backing);
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 0);
        column.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        window.AddChild(column);

        PanelContainer heading = new() { Name = "Heading", MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Move };
        heading.AddThemeStyleboxOverride("panel", Look.Nothing(16, 10, 10, 10));
        heading.TooltipText = Bones.Ui.Tips.Text("Everything you have been asked, kept on this computer. Drag here to move the window");
        heading.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                    _resultsDragging = press.Pressed;
                    break;
                case InputEventMouseMotion motion when _resultsDragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                    window.Position += new Vector2I(Mathf.RoundToInt(motion.Relative.X), Mathf.RoundToInt(motion.Relative.Y));
                    break;
            }
        };
        column.AddChild(heading);
        HBoxContainer headingRow = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        headingRow.AddThemeConstantOverride("separation", 10);
        heading.AddChild(headingRow);
        Label title = new() { Name = "Title", Text = "Your results", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(title, 16);
        Look.MakeStrong(title);
        headingRow.AddChild(title);
        _resultsSummary = new Label { Name = "Summary", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(_resultsSummary, 14);
        _resultsSummary.AddThemeColorOverride("font_color", Look.Quiet);
        headingRow.AddChild(_resultsSummary);
        headingRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        Button close = new() { Name = "Close", Text = "×", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(34f, 30f), TooltipText = Bones.Ui.Tips.Text("Close Your results (Escape)") };
        Look.FontSize(close, 15);
        close.Pressed += () => window.Hide();
        headingRow.AddChild(close);
        column.AddChild(Rule());

        MarginContainer margin = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        foreach ((string side, int px) in new[] { ("margin_left", 12), ("margin_top", 6), ("margin_right", 12), ("margin_bottom", 12) }) margin.AddThemeConstantOverride(side, px);
        column.AddChild(margin);
        // The whole skeleton coloured by how well each bone is known, at the left; the table at the right (G4-uses).
        HBoxContainer body = new() { Name = "Body" };
        body.AddThemeConstantOverride("separation", 14);
        margin.AddChild(body);
        body.AddChild(BuildResultsMap());
        VBoxContainer right = new() { Name = "Right", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 6);
        body.AddChild(right);
        // Two tabs (page S6): everything asked, and My mix-ups.
        right.AddChild(BuildResultsTabs());
        VBoxContainer everything = new() { Name = "EverythingAsked", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        everything.AddThemeConstantOverride("separation", 6);
        right.AddChild(everything);
        _resultsEverything = everything;
        right.AddChild(BuildMixUpsPage());
        everything.AddChild(BuildResultsBoneRow());
        Tree tree = new()
        {
            Name = "Table", Columns = ResultsColumns.Length, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Each thing you have been asked: how often, how often right, when last, when it is due again, and how likely you are to remember it today. What is due comes first; a click on a column's title sorts by it, a second click the other way"),
        };
        Look.FontSize(tree, 14);
        for (int i = 0; i < ResultsColumns.Length; i++)
        {
            tree.SetColumnTitle(i, ResultsColumns[i]);
            tree.SetColumnTitleAlignment(i, i is 2 or 3 or 6 ? HorizontalAlignment.Center : HorizontalAlignment.Left);
            tree.SetColumnExpand(i, i == 0);
            tree.SetColumnClipContent(i, true);
            if (i > 0) tree.SetColumnCustomMinimumWidth(i, Look.Px(i == 1 ? 120 : i is 4 or 5 ? 116 : i == 6 ? 140 : 96));
        }
        tree.ColumnTitleClicked += (column, button) =>
        {
            if (button != (int)MouseButton.Left) return;
            SortStudyResults((int)column);
        };
        everything.AddChild(tree);
        _resultsTree = tree;
    }

    /// <summary>Sort the results by a column: a second time the other way.</summary>
    private void SortStudyResults(int column)
    {
        _resultsDescending = _resultsSort == column && !_resultsDescending;
        _resultsSort = column;
        ShowStudyResultRows();
    }

    private void FillStudyResults()
    {
        string day = StudyDay();
        StudySettings settings = _studyFile.Settings;
        _resultsRows = StudyResults.Table(_studyProgress, day, settings.Scheduler(), settings.ExamDate);
        if (_resultsSummary != null)
        {
            int due = _studyProgress.DueCount(day, null, settings.ExamDate), asked = _resultsRows.Sum(r => r.Asked), right = _resultsRows.Sum(r => r.Right);
            _resultsSummary.Text = _resultsRows.Count == 0 ? "nothing asked yet"
                : $"{_resultsRows.Count} {(_resultsRows.Count == 1 ? "thing" : "things")} asked · {right} of {asked} answers right · {(due == 0 ? "none due today" : $"{due} due today")}";
        }
        FillResultsMap();
        ShowStudyResultRows();
        FillMixUps();
    }

    private void ShowStudyResultRows()
    {
        if (_resultsTree is not { } tree) return;
        string day = StudyDay();
        // A bone chosen on the map: its questions' history alone (G4-uses).
        IEnumerable<ResultRow> rows = _resultsBoneKeys != null ? _resultsRows.Where(r => _resultsBoneKeys.Contains(r.Key)) : _resultsRows;
        if (_resultsSort >= 0)
        {
            System.Func<ResultRow, System.IComparable> by = _resultsSort switch
            {
                0 => r => r.What.ToLowerInvariant(),
                1 => r => r.Skill,
                2 => r => r.Asked,
                3 => r => (double)r.Right / System.Math.Max(1, r.Asked),
                4 => r => StudyProgress.Days(r.Last) ?? int.MinValue,
                5 => r => StudyProgress.Days(r.Due) ?? int.MaxValue,
                _ => r => r.Remembered,
            };
            rows = _resultsDescending ? rows.OrderByDescending(by) : rows.OrderBy(by);
        }
        tree.Clear();
        TreeItem root = tree.CreateItem();
        for (int i = 0; i < ResultsColumns.Length; i++)
            tree.SetColumnTitle(i, ResultsColumns[i] + (i == _resultsSort ? (_resultsDescending ? "  ▾" : "  ▴") : ""));
        foreach (ResultRow row in rows)
        {
            TreeItem item = tree.CreateItem(root);
            bool due = day.Length > 0 && StudyProgress.Days(row.Due) is int on && StudyProgress.Days(day) is int now && on <= now;
            item.SetText(0, row.What);
            item.SetText(1, row.Skill);
            item.SetText(2, row.Asked.ToString(CultureInfo.InvariantCulture));
            item.SetText(3, row.Right.ToString(CultureInfo.InvariantCulture));
            item.SetText(4, row.Last.Length > 0 ? StudyResults.When(row.Last, day) : "");
            item.SetText(5, row.Due.Length == 0 ? "" : due ? "today" : StudyResults.When(row.Due, day));
            item.SetText(6, row.Remembered > 0 ? $"{row.Remembered * 100:0} %" : "");
            foreach (int column in new[] { 2, 3, 6 }) item.SetTextAlignment(column, HorizontalAlignment.Center);
            item.SetMetadata(0, row.Key);
            if (due) item.SetCustomColor(5, Look.Warning);
            if (row.Right < row.Asked && row.Right * 2 < row.Asked) item.SetCustomColor(3, Look.Warning);
            foreach (int column in new[] { 1, 4 }) item.SetCustomColor(column, Look.Quiet);
        }
    }
}
