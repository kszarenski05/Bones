// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Data;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the study mode's Stage 2: Study on the rail, its panel
/// and the Study settings window. Everything it keeps goes to a folder of
/// its own, made for the run and removed after it; "today" is a day of its
/// own. The person's saved sessions, settings and results are never read
/// or written by it.
/// </summary>
public partial class Main
{
    private async Task StudySelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null || _studyPanel == null)
        {
            Check("study: a collection is open and the Study panel is built", false);
            return;
        }
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-study-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        (string? folderWas, string? dayWas) = (_studyFolderOverride, _studyDayOverride);
        try
        {
            _studyFolderOverride = folder;
            _studyDayOverride = "2026-12-04";
            _studyReadyMadeOverride = Path.Combine(PackLocator.PacksDirectory(), "human-adult");
            _studyLoaded = false;
            _studyReview = null;
            await StudySelfTestBody(Check, folder);
        }
        finally
        {
            _studySettingsWindow?.Hide();
            _forgetDialog?.Hide();
            _planNameDialog?.Hide();
            _planRemoveDialog?.Hide();
            ClosePlan();
            _planBegun = false;
            _planCount = null;
            _planUnfolded.Clear();
            _studyFolderOverride = folderWas;
            _studyDayOverride = dayWas;
            _studyReadyMadeOverride = null;
            _studyLoaded = false;
            _studyReview = null;
            _studyStale = true;
            StartLeftAsStarted();
            await Frames(2);
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Wait until what is due has been counted again (it is counted off the main thread).</summary>
    private async Task StudyCounted()
    {
        int before = _studyCountsDone;
        _studyStale = true;
        for (int i = 0; i < 1200 && (_studyCountsDone == before || _studyCounting != null); i++) await Frames(1);
        await Frames(2);
    }

    private async Task StudySelfTestBody(System.Action<string, bool> Check, string folder)
    {
        ContentPack pack = _pack!;
        StudyPanel panel = _studyPanel!;
        const string today = "2026-12-04";
        string sessionsPath = Path.Combine(folder, StudySessionsFile.FileName), resultsPath = Path.Combine(folder, StudyResultsFileName);

        // ---- The rail's third word opens the panel in place of the Skeleton.
        SetLeftShown(LeftSkeleton, true);
        await Frames(2);
        RailButton word = _leftRail.ButtonAt(LeftStudy);
        bool tipped = word.TooltipText.StartsWith("Study (Alt+4)");
        PressAt(Middle(word));
        await Frames(2);
        await StudyCounted();
        Rect2 helpAt = _studyHelp!.GetGlobalRect(), foldAt = _leftDock.FoldButton.GetGlobalRect();
        Check($"study: Study is the rail's third word; pressed, its panel opens in place of the Skeleton, headed Study with ? and « and no ⋯ (word tip {tipped})",
            tipped && StudyShown && panel.IsVisibleInTree() && !_tree.IsVisibleInTree() && !_bookmarksPanel.IsVisibleInTree() && _leftDock.Title == "Study" && _leftDock.Subtitle.Text == ""
            && word.On && !_leftRail.ButtonAt(LeftSkeleton).On && _leftDock.MoreButton is { Visible: false } && _studyHelp.IsVisibleInTree() && helpAt.End.X <= foldAt.Position.X + 1f
            && _studyHelp is { Disabled: false, Text: "?" } && _studyHelp.TooltipText.StartsWith("What the study mode is") && LayoutNow().GetValue("left", "page", "").AsString() == "study");

        // ---- Today: what is due and new, as the core counts it; no goal while none is set.
        StudyContext context = new() { Day = today, Settings = new StudySettings() };
        StudyCount expected = StudyPlanner.Count(pack, ReadStudyScans(StudyScanSources()), ReviewOptions(), new StudyProgress(), null, context);
        string expectedWords = expected.Due + expected.New == 0 ? "nothing due" : $"{expected.Due} due · {expected.New} new";
        Check($"study: Today's Review says what is due and new, counted off the main thread as the planner counts it ({panel.ReviewCount}); pressing it starts that session",
            panel.ReviewCount == expectedWords && expected.Due == 0 && panel.ReviewButton is { Disabled: false } && panel.ReviewButton.TooltipText.StartsWith("Review: start a session")
            && panel.ReviewButton.TooltipText.Contains("20 new a day") && panel.ReviewButton.IsVisibleInTree());
        Check("study: with no daily goal set (as Bones starts) the panel shows no goal and no days in a row",
            _studyFile.Settings.DailyGoal == 0 && !panel.GoalBlock.Visible);

        // ---- Start a session: the collection's ready-made sessions, each with what it asks in a quiet line.
        List<SavedSession> readyMade = StudySessionsFile.ReadyMadeIn(_studyReadyMadeOverride ?? _packDirectory, out _);
        // My mix-ups (page S6) says how many pairs it would ask, and waits for a first mix-up.
        bool rows = panel.SessionCount == readyMade.Count && readyMade.Count >= 2
            && Enumerable.Range(0, readyMade.Count).All(i => panel.SessionAt(i).GetNode<Label>("Lines/Name") is { } name && name.Text == readyMade[i].Name && panel.SessionAt(i).Size.Y > 36f
                && (readyMade[i].Options.Order == SessionOrder.MixUps
                    ? panel.SessionAt(i).GetNode<Label>("Lines/Line").Text == "the bones I take for each other, back to back · none yet"
                        && panel.SessionAt(i) is { Disabled: true } && panel.SessionAt(i).TooltipText.StartsWith($"\"{readyMade[i].Name}\" asks the bones you take for each other")
                    // Beyond names (S7-plan's note) waits for facts of its kinds, as My mix-ups waits for a first mix-up.
                    : StudyFacts.NothingToAsk(pack, readyMade[i].Options, _ownFacts.Facts) is { Length: > 0 } nothing
                    ? panel.SessionAt(i).GetNode<Label>("Lines/Line").Text == "beyond names · no facts yet" && panel.SessionAt(i) is { Disabled: true }
                        && panel.SessionAt(i).TooltipText.StartsWith($"\"{readyMade[i].Name}\" asks the questions beyond names, from the facts. Nothing yet: ")
                    : panel.SessionAt(i).GetNode<Label>("Lines/Line").Text == StudyPlanner.Describe(pack, readyMade[i].Options)
                        && panel.SessionAt(i) is { Disabled: false } && panel.SessionAt(i).TooltipText.StartsWith("Start \"")));
        Check($"study: Start a session lists the collection's ready-made sessions with what each asks ({string.Join("; ", panel.Words.Sessions.Select(s => s.Name + ": " + s.Line))}); no \"same as last time\" before a first session",
            rows && panel.Words.Sessions.All(s => s.Id != "last") && panel.Words.Sessions[0].Line == "everything · 10 questions · answers after each"
            && panel.PlanButton is { Disabled: false, Text: "Plan a session…  ⤢" } && panel.PlanButton.TooltipText.StartsWith("Plan a session: every choice"));

        // ---- Your results, before any.
        Check("study: Your results, before any: none yet, nothing to forget; Study settings… is ready, See them all… waits for a first answer",
            panel.LastText == "none yet" && panel.MissedText == "nothing yet" && panel.ComingText == "nothing yet" && panel.MixedUpText == "nothing yet" && panel.ForgetButton.Disabled && panel.ForgetButton.TooltipText.StartsWith("Nothing to forget")
            && !panel.SettingsButton.Disabled && panel.SeeAllButton.Disabled && panel.SeeAllButton.TooltipText.StartsWith("Nothing to see yet"));
        List<string> untipped = EveryNodeUnder(panel).OfType<BaseButton>().Where(b => b.TooltipText.Length == 0).Select(b => b.Name.ToString()).ToList();
        Check($"study: every button of the panel has a tooltip ({(untipped.Count == 0 ? "all" : "none on " + string.Join(", ", untipped))})", untipped.Count == 0);
        Rect2 panelAt = _leftDock.GetGlobalRect();
        bool inside = EveryNodeUnder(panel).OfType<Control>().Where(c => c.IsVisibleInTree() && c is BaseButton or Label).All(c => c.GetGlobalRect().End.X <= panelAt.End.X + 1f && c.GetGlobalRect().Position.X >= panelAt.Position.X - 1f);
        Check("study: nothing on the panel runs past its edges", inside);
        await Snapshot("study-1-panel");

        // ---- Results kept on this computer are shown: the last session, what is missed most, what is coming up.
        Bone bone = pack.Bones.First(b => pack.Specimens.Any(s => s.Bone == b.Id));
        Bone other = pack.Bones.Last(b => pack.Specimens.Any(s => s.Bone == b.Id));
        string scan = pack.Specimens.First(s => s.Bone == bone.Id).Id;
        StudyProgress made = new();
        FsrsScheduler scheduler = new StudySettings().Scheduler();
        made.Review(StudyKeys.BoneKey(bone), Rating.Good, "2026-12-03", scan, scheduler, "", pack.BoneName(bone));
        made.Review(StudyKeys.SideKey(bone), Rating.Good, today, scan, scheduler, "", pack.BoneName(bone) + ", its side");
        made.Record(StudyKeys.BoneKey(other), false, "2026-12-03", scan, "Frontal process");
        made.Record(StudyKeys.BoneKey(other), false, today, scan, "Frontal process");
        foreach (string day in new[] { "2026-12-02", "2026-12-03" }) for (int i = 0; i < 20; i++) made.CountAnswer(day);
        for (int i = 0; i < 12; i++) made.CountAnswer(today);
        made.EndSession(new SessionRecord { Day = today, At = "10:00", Name = "Quick 10", Asked = 12, Right = 9 });
        made.Save(resultsPath);
        _studyLoaded = false;
        await StudyCounted();
        (int tomorrow, int week) = StudyResults.ComingUp(made, today);
        Check($"study: results kept on this computer are read and shown: the last session ({panel.LastText}), what is missed most ({panel.MissedText}), what is coming up ({panel.ComingText}); they can be forgotten",
            panel.LastText == "9 of 12 · today" && panel.MissedText == "Frontal process" && week > 0 && panel.ComingText == $"{tomorrow} tomorrow · {week} this week" && !panel.ForgetButton.Disabled
            && !panel.GoalBlock.Visible);

        // ---- Study settings…: a small window of its own; every change is kept at once.
        PressAt(Middle(panel.SettingsButton));
        await Frames(6);
        Window? window = _studySettingsWindow;
        bool opened = window is { Visible: true, Borderless: true } && window.FindChild("Title", true, false) is Label { Text: "Study settings" }
            && window.FindChild("Whose", true, false) is Label { Text: "yours, the same for every session" };
        if (!opened || window == null)
        {
            Check("study: Study settings… opens its window", false);
            return;
        }
        List<string> names = new[] { "RetentionRow", "NewPerDayRow", "ExamRow", "GoalRow", "LogRow" }.Select(r => (window.FindChild(r, true, false)?.FindChild("Name", true, false) as Label)?.Text ?? "?").ToList();
        Check($"study: Study settings… opens a small window of its own with S2's five lines ({string.Join(", ", names)}), as Bones starts: 90 %, 20 new a day, no exam date, the goal Off, the log off",
            names.SequenceEqual(new[] { "How much to remember", "New things per day", "Exam date", "Daily goal", "Study log" })
            && Enumerable.Range(0, 4).Select(i => _studyRetention.ButtonAt(i).Text).SequenceEqual(new[] { "80 %", "85 %", "90 %", "95 %" }) && _studyRetention.On == 2
            && _studyNewPerDay.Text == "20" && _studyExam.Text == "" && _studyExamClear.Disabled
            && Enumerable.Range(0, 4).Select(i => _studyGoal.ButtonAt(i).Text).SequenceEqual(new[] { "Off", "10", "20", "50" }) && _studyGoal.On == 0 && !_studyLogSwitch.ButtonPressed
            && _studySettingsBack.Text == "Put them back" && _studySettingsDone.Text == "Done" && !File.Exists(sessionsPath));
        ScrollContainer page = (ScrollContainer)window.FindChild("Page", true, false);
        Control logRow = (Control)window.FindChild("LogRow", true, false);
        // With Stage 7's four lines it has nine: where the Bones window is not tall enough for them all, it is as tall as that window allows and the rest is reached by scrolling.
        Control lastRow = (Control)window.FindChild("RockFarRow", true, false);
        bool allFit = !page.GetVScrollBar().Visible && lastRow.GetGlobalRect().End.Y <= page.GetGlobalRect().End.Y + 1f;
        bool restScrolls = page.GetVScrollBar().Visible && DisplayServer.GetName() != "headless" && window.Size.Y >= GetWindow().Size.Y - 41
            && logRow.GetGlobalRect().Position.Y < page.GetGlobalRect().End.Y;
        Check($"study: the settings window is as tall as its nine lines need, so none is cut off; or, where the Bones window is too short for that, as tall as it allows with the rest reached by scrolling ({window.Size.X} by {window.Size.Y}, all fit {allFit}, the rest scrolls {restScrolls}), and it is within the Bones window",
            (allFit || restScrolls)
            && (DisplayServer.GetName() == "headless" || (window.Size.Y <= GetWindow().Size.Y - 40 && window.Size.X <= GetWindow().Size.X)));
        List<string> settingsUntipped = EveryNodeUnder(window).OfType<Control>().Where(c => c is BaseButton or LineEdit && c.TooltipText.Length == 0).Select(c => c.Name.ToString()).ToList();
        Check($"study: every control of the settings window has a tooltip ({(settingsUntipped.Count == 0 ? "all" : "none on " + string.Join(", ", settingsUntipped))})", settingsUntipped.Count == 0);

        // The daily goal: with one set, the panel shows today's answers against it and the days in a row.
        _studyGoal.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        StudySessionsFile kept = StudySessionsFile.Load(sessionsPath, out string keptProblem);
        Check($"study: a daily goal of 20 is kept at once, and the panel then shows today's answers against it and the days in a row it was met ({panel.GoalText}; bar {panel.GoalShare:0.00})",
            _studyFile.Settings.DailyGoal == 20 && kept.Settings.DailyGoal == 20 && keptProblem.Length == 0 && panel.GoalBlock.IsVisibleInTree() && panel.GoalText == "12 of 20 answers · 2 days in a row"
            && Mathf.IsEqualApprox(panel.GoalShare, 0.6f) && made.Streak(today, 20) == 2);
        await Snapshot("study-2-settings-window");

        // How much to remember, new things per day.
        _studyRetention.ButtonAt(3).EmitSignal(BaseButton.SignalName.Pressed);
        Button more = (Button)window.FindChild("More", true, false), fewer = (Button)window.FindChild("Fewer", true, false);
        more.EmitSignal(BaseButton.SignalName.Pressed);
        bool up = _studyFile.Settings.NewPerDay == 25 && _studyNewPerDay.Text == "25";
        fewer.EmitSignal(BaseButton.SignalName.Pressed);
        fewer.EmitSignal(BaseButton.SignalName.Pressed);
        bool down = _studyFile.Settings.NewPerDay == 15;
        _studyNewPerDay.Text = "7";
        _studyNewPerDay.EmitSignal(LineEdit.SignalName.TextSubmitted, "7");
        bool typed = _studyFile.Settings.NewPerDay == 7;
        more.EmitSignal(BaseButton.SignalName.Pressed);
        bool toTen = _studyFile.Settings.NewPerDay == 10;
        _studyNewPerDay.Text = "many";
        _studyNewPerDay.EmitSignal(LineEdit.SignalName.TextSubmitted, "many");
        bool notANumber = _studyFile.Settings.NewPerDay == 10 && _studyNewPerDay.Text == "10";
        for (int i = 0; i < 3; i++) fewer.EmitSignal(BaseButton.SignalName.Pressed);
        bool none = _studyFile.Settings.NewPerDay == 0;
        await StudyCounted();
        bool reviewsOnly = panel.ReviewCount == "nothing due" || panel.ReviewCount.EndsWith("· 0 new");
        kept = StudySessionsFile.Load(sessionsPath, out _);
        Check($"study: how much to remember and the new things per day are kept as they change (95 %; + {up}, − {down}, typed {typed}, then + to the next five {toTen}, not a number left alone {notANumber}, down to none {none}: then Review brings in nothing new, \"{panel.ReviewCount}\")",
            System.Math.Abs(kept.Settings.Retention - 0.95) < 1e-9 && _studyRetention.On == 3 && up && down && typed && toTen && notANumber && none && kept.Settings.NewPerDay == 0 && reviewsOnly);

        // The exam date.
        _studyExam.Text = "14 Dec";
        _studyExam.EmitSignal(LineEdit.SignalName.TextSubmitted, "14 Dec");
        bool examSet = _studyFile.Settings.ExamDate == "2026-12-14" && _studyExam.Text == "Mon 14 Dec 2026" && _studyExamHint.Text.Contains("by Sun 13 Dec") && !_studyExamClear.Disabled;
        _studyExam.Text = "14/12/2026";
        _studyExam.EmitSignal(LineEdit.SignalName.TextSubmitted, "14/12/2026");
        bool examUnread = _studyFile.Settings.ExamDate == "2026-12-14" && _studyExamHint.Text.StartsWith("That is not a date Bones can read");
        await Snapshot("study-3-exam-date-not-read");
        _studyExamClear.EmitSignal(BaseButton.SignalName.Pressed);
        bool examCleared = _studyFile.Settings.ExamDate == "" && _studyExam.Text == "" && _studyExamClear.Disabled && _studyExamHint.Text.StartsWith("With a date");
        Check($"study: an exam date is taken as it is written, shown with its day of the week and what it does; one that cannot be read is said so and changes nothing; Clear empties it (set {examSet}, not read {examUnread}, cleared {examCleared})",
            examSet && examUnread && examCleared && StudySessionsFile.Load(sessionsPath, out _).Settings.ExamDate == "");

        // The study log, and everything put back.
        _studyLogSwitch.ButtonPressed = true;
        bool logOn = _studyFile.Settings.StudyLog && StudySessionsFile.Load(sessionsPath, out _).Settings.StudyLog;
        Button openFolder = (Button)window.FindChild("OpenFolder", true, false);
        _studySettingsBack.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        kept = StudySessionsFile.Load(sessionsPath, out _);
        bool back = kept.Settings is { DailyGoal: 0, NewPerDay: 20, ExamDate: "", StudyLog: false } && System.Math.Abs(kept.Settings.Retention - 0.9) < 1e-9
            && _studyRetention.On == 2 && _studyGoal.On == 0 && _studyNewPerDay.Text == "20" && !_studyLogSwitch.ButtonPressed && !panel.GoalBlock.Visible;
        _studySettingsDone.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Check($"study: the study log is off until switched on and its folder can be opened; Put them back puts every setting as Bones starts, and the panel loses its goal; Done closes the window (log {logOn}, back {back})",
            logOn && openFolder is { Disabled: false, Text: "Open the folder" } && openFolder.TooltipText.Contains(folder) && back && !window.Visible);

        // ---- A session of the person's own, and the same as last time.
        StudyOptions exam = new() { Length = 20, AnswersAtEnd = true, Minutes = 15 };
        exam.Choice(StudyKinds.Bone).Answer = AnswerMode.Typed;
        _studyFile.Add("Upper limb exam", exam);
        _studyFile.StartedWith(new StudyOptions { Length = 0 });
        SaveStudyFile();
        _studyLoaded = false;
        await StudyCounted();
        List<StudyRow> listed = panel.Words.Sessions.ToList();
        Check($"study: a session the person saved is listed after the collection's, marked yours, and the same as last time comes last ({string.Join("; ", listed.Skip(readyMade.Count).Select(s => s.Name + ": " + s.Line))})",
            listed.Count == readyMade.Count + 2 && listed[readyMade.Count].Name == "Upper limb exam" && listed[readyMade.Count].Line == "yours · " + StudyPlanner.Describe(pack, exam)
            && listed[readyMade.Count].Line.Contains("bones typed") && listed[^1] is { Id: "last", Name: "The same as last time" } && listed[^1].Line == "everything · all · answers after each"
            && panel.SessionCount == listed.Count);
        await Snapshot("study-4-own-session-and-results");

        // ---- Forget my results…: asked first; then nothing is kept. (The panel scrolls to it: Your results holds more lines since S6.)
        panel.EnsureControlVisible(panel.ForgetButton);
        await Frames(2);
        PressAt(Middle(panel.ForgetButton));
        await Frames(3);
        bool asked = _forgetDialog is { Visible: true } && _forgetDialog.DialogText.Contains("3 things met, 1 session") && _forgetDialog.DialogText.Contains("cannot be taken back")
            && _studyProgress.Items.Count == 3;
        _forgetDialog?.Hide();
        await Frames(2);
        bool keptWhenClosed = _studyProgress.Items.Count == 3 && StudyProgress.Load(resultsPath, out _).Items.Count == 3;
        ForgetResults();
        await StudyCounted();
        StudyProgress after = StudyProgress.Load(resultsPath, out string afterProblem);
        Check($"study: Forget my results… asks first and says it cannot be taken back; closed, everything is kept; agreed to, no answer is kept, here or in the file, and the saved sessions and settings stay (asked {asked}, kept {keptWhenClosed})",
            asked && keptWhenClosed && after.Items.Count == 0 && after.Sessions.Count == 0 && after.PerDay.Count == 0 && afterProblem.Length == 0 && panel.LastText == "none yet" && panel.MissedText == "nothing yet"
            && panel.ForgetButton.Disabled && StudySessionsFile.Load(sessionsPath, out _).Sessions.Count == 1 && panel.SessionCount == listed.Count);

        // ---- Display › Study, Alt+4 and the right-click's line do as the rail does; the page is kept with the layout.
        bool line = DisplayLines().Single(l => l.Id == BarStudy) is { Disabled: false, Key: "Alt+4", On: true };
        BarKey(new InputEventKey { Keycode = Key.Key4, AltPressed = true, Pressed = true });
        await Frames(2);
        bool keyFolds = !StudyShown && _leftDock.Collapsed && !word.On;
        BarKey(new InputEventKey { Keycode = Key.Key4, AltPressed = true, Pressed = true });
        await Frames(2);
        bool keyOpens = StudyShown && word.On;
        SetViewPart(ViewPartNamed("Skeleton"), true);
        await Frames(2);
        bool skeleton = SkeletonShown && !panel.IsVisibleInTree() && _studyHelp is { Visible: false } && _leftDock.MoreButton is { Visible: true };
        SetViewPart(ViewPartNamed("Study"), true);
        await Frames(2);
        bool part = StudyShown && panel.IsVisibleInTree() && ViewPartNamed("Study") >= 0;
        ConfigFile layout = LayoutNow();
        StartLeftAsStarted();
        await Frames(2);
        bool started = SkeletonShown && !panel.IsVisibleInTree();
        ReadLayout(layout);
        await Frames(2);
        bool readBack = StudyShown && panel.IsVisibleInTree() && _leftDock.Title == "Study";
        Check($"study: Display › Study, Alt+4 and the view's right-click open and fold the panel as the rail does; the Skeleton takes its place and has its ⋯ back; the page is kept with the layout (line {line}, key folds {keyFolds}, opens {keyOpens}, skeleton {skeleton}, part {part}, started {started}, read back {readBack})",
            line && keyFolds && keyOpens && skeleton && part && started && readBack);

        // ---- The planner: Plan a session…, the panel widened over the window.
        await PlanSelfTest(Check, sessionsPath);
    }
}
