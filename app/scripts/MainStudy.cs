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
/// The study mode's screens, Stage 2 (S1 and S2 as approved): Study as the
/// third word of the left rail, and its panel: Today (Review, with what is
/// due and new; the goal and the days in a row once a daily goal is set),
/// Start a session (the collection's ready-made sessions, the person's
/// own, the same as last time; Plan a session…), Your results; and Study
/// settings…, a small window of its own. The person's saved sessions and
/// settings (your-study-sessions.json) and their results
/// (your-study-results.json) are kept in their data folder. What is due
/// and new is counted off the main thread. A session itself, the planner
/// and the full results are the stages after this one: their lines are
/// here, greyed, saying so.
/// </summary>
public partial class Main
{
    private const string StudyResultsFileName = "your-study-results.json";

    private StudyPanel? _studyPanel;
    private Button? _studyHelp;
    private StudySessionsFile _studyFile = new();
    private List<SavedSession> _studyReadyMade = new();
    private StudyProgress _studyProgress = new();
    private bool _studyLoaded;
    /// <summary>A self-test's own folder for the study files, and its own "today"; the person's are never touched by a test.</summary>
    private string? _studyFolderOverride, _studyDayOverride;
    /// <summary>A self-test's collection is a cut-down copy: its ready-made sessions are read from the collection it was copied from.</summary>
    private string? _studyReadyMadeOverride;

    private bool _studyStale = true, _studyWasShown;
    private string _studyDayShown = "";
    private StudyCount? _studyReview;
    private Task<StudyCount>? _studyCounting;
    private int _studyCountsDone;

    private string StudyFolder() => _studyFolderOverride ?? (LayoutIsKept ? OS.GetUserDataDir() : "");
    private string StudySessionsPath() => StudyFolder() is { Length: > 0 } folder ? Path.Combine(folder, StudySessionsFile.FileName) : "";
    private string StudyResultsPath() => StudyFolder() is { Length: > 0 } folder ? Path.Combine(folder, StudyResultsFileName) : "";
    /// <summary>Today, as the results count days: by this computer's own clock.</summary>
    private string StudyDay() => _studyDayOverride ?? System.DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The Study page of the left edge, and "?" in the panel's heading while it is open.</summary>
    private Control BuildStudyPanel()
    {
        _studyPanel = new StudyPanel { Visible = false };
        _studyPanel.SettingsWanted += OpenStudySettings;
        _studyPanel.ForgetWanted += AskToForgetResults;
        _studyPanel.PlanWanted += OpenPlan;
        _studyPanel.LearnWanted += StartLearn;
        _studyPanel.SeeAllWanted += OpenStudyResults;
        _studyPanel.ReviewWanted += () => StartStudySession(ReviewOptions(), "Review");
        _studyPanel.PaperWanted += id =>
        {
            if (FindStudyPaper(id) is { } paper) OpenPaperFirst(paper);
        };
        _studyPanel.PaperMenuWanted += OpenPaperMenu;
        _studyPanel.OpenFileWanted += AskForStudyFile;
        _studyPanel.MakePaperWanted += () => OpenMakePaper();
        _studyPanel.SessionWanted += id =>
        {
            if (id == "last" && _studyFile.Last is { } last) StartStudySession(last, "The same as last time");
            else if (_studyReadyMade.Concat(_studyFile.Sessions).FirstOrDefault(s => s.Id == id) is { } session) StartStudySession(session.Options, session.Name);
        };
        // "?" sits before « in the heading, as S1 draws it: the help's page on the study mode.
        _studyHelp = new Button
        {
            Name = "StudyHelp", Text = "?", Flat = true, FocusMode = Control.FocusModeEnum.None, Visible = false, CustomMinimumSize = new Vector2(30f, 30f),
            TooltipText = Bones.Ui.Tips.Text("What the study mode is and how it chooses what to ask, in the help"),
        };
        _studyHelp.Pressed += () => OpenHelp(Bones.Ui.HelpWindow.TopicPage + "study");
        if (_leftDock.FoldButton?.GetParent() is Control header)
        {
            header.AddChild(_studyHelp);
            header.MoveChild(_studyHelp, _leftDock.FoldButton.GetIndex());
        }
        return _studyPanel;
    }

    /// <summary>Read the person's saved sessions, settings and results, and the collection's ready-made sessions, once (again after the folder or the collection changes).</summary>
    private void LoadStudyFiles()
    {
        if (_studyLoaded) return;
        _studyLoaded = true;
        _studyFile = StudySessionsFile.Load(StudySessionsPath(), out string problem);
        if (problem.Length > 0) GD.PrintErr(problem);
        _studyProgress = StudyProgress.Load(StudyResultsPath(), out problem);
        if (problem.Length > 0) GD.PrintErr(problem);
        string readyMadeIn = _studyReadyMadeOverride ?? _packDirectory;
        _studyReadyMade = readyMadeIn.Length > 0 ? StudySessionsFile.ReadyMadeIn(readyMadeIn, out problem) : new List<SavedSession>();
        if (problem.Length > 0) GD.PrintErr("Content pack: " + problem);
        _studyReadyPapers = readyMadeIn.Length > 0 ? StudySessionsFile.ReadyMadePapersIn(readyMadeIn, out problem) : new List<StudyPaper>();
        if (problem.Length > 0) GD.PrintErr("Content pack: " + problem);
    }

    /// <summary>The collection was read again, or a scan's rating, colour code or being ignored changed: what the panel says is worked out again when it is next on show.</summary>
    private void StudyScansChanged(bool packToo = false)
    {
        _studyStale = true;
        if (packToo) _studyLoaded = false;
        _planStale = true;
    }

    private void SaveStudyFile()
    {
        string path = StudySessionsPath();
        if (path.Length == 0) return;
        try
        {
            _studyFile.Save(path);
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("Your study sessions and settings could not be saved: " + e.Message);
        }
    }

    private void SaveStudyResults()
    {
        string path = StudyResultsPath();
        if (path.Length == 0) return;
        try
        {
            _studyProgress.Save(path);
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("Your study results could not be saved: " + e.Message);
        }
    }

    /// <summary>Each frame: work the panel's words out again when it comes on show, the day turns or something changed; take a finished count.</summary>
    private void PollStudy()
    {
        if (_studyPanel == null) return;
        if (_studySettingsFits > 0)
        {
            _studySettingsFits--;
            FitStudySettings();
        }
        bool shown = StudyShown && _studyPanel.Visible;
        if (_studyHelp != null) _studyHelp.Visible = _leftPage == LeftStudy && _studyPanel.Visible;
        if (shown && (!_studyWasShown || _studyStale || StudyDay() != _studyDayShown)) RefreshStudy();
        _studyWasShown = shown;
        PollPlan();
        PollSession();
        if (_studyCounting is { IsCompleted: true } task)
        {
            _studyCounting = null;
            if (task.IsCompletedSuccessfully) _studyReview = task.Result;
            else GD.PrintErr("What is due could not be counted: " + (task.Exception?.GetBaseException().Message ?? "the count was stopped"));
            _studyCountsDone++;
            ShowStudyWords();
        }
    }

    /// <summary>Work out what the Study panel says: the words that take no time at once, what is due and new off the main thread.</summary>
    private void RefreshStudy()
    {
        if (_studyPanel == null) return;
        LoadStudyFiles();
        _studyStale = false;
        _studyDayShown = StudyDay();
        StartStudyCount();
        ShowStudyWords();
        // Your results, when its window is open, follows what has been kept or forgotten.
        if (_resultsWindow is { Visible: true }) FillStudyResults();
    }

    /// <summary>What a Review session would ask today: every kind of question the scans allow, what is due first, then new things up to the daily limit.</summary>
    private static StudyOptions ReviewOptions() => new() { Review = true, Length = 0 };

    /// <summary>What the study mode needs of a scan, read from its files away from the main thread.</summary>
    private sealed record StudyScanSource(Specimen Specimen, Bone Bone, bool Own, int Rating, List<string> Codes, string ProductPath, string OwnPath);

    /// <summary>The scans a session may ask about, as they are now: every scan of a known bone that is not ignored. The paths and marks are gathered here; the files are read by whoever counts.</summary>
    private List<StudyScanSource> StudyScanSources()
    {
        List<StudyScanSource> sources = new();
        if (_pack == null) return sources;
        bool authoring = IsAuthoring();
        foreach (Specimen specimen in _pack.Specimens)
        {
            if (_pack.BoneById(specimen.Bone) is not { } bone || _marks.Ignored.Contains(specimen.Id)) continue;
            // A generic model is for finding and looking at a bone, not for study (D-300).
            if (specimen.Generic) continue;
            bool own = _pack.IsOwn(specimen);
            sources.Add(new StudyScanSource(specimen, bone, own, _marks.RatingOf(specimen.Id), _marks.CodesOn(specimen.Id).Select(c => c.Id).ToList(),
                ModelSettingsStore.PathFor(_pack.DirectoryOf(specimen), specimen),
                authoring || own ? "" : Path.Combine(NotesFolder(), specimen.Id + ".json")));
        }
        return sources;
    }

    /// <summary>Read the scans' settings and features (those that ship with a scan, then the person's own on it).</summary>
    private static List<StudyScan> ReadStudyScans(IEnumerable<StudyScanSource> sources)
    {
        List<StudyScan> scans = new();
        foreach (StudyScanSource source in sources)
        {
            ModelSettings product = ModelSettingsStore.Load(source.ProductPath, out _);
            List<Annotation> features = new(product.Annotations);
            if (source.OwnPath.Length > 0 && File.Exists(source.OwnPath)) features.AddRange(ModelSettingsStore.Load(source.OwnPath, out _).Annotations);
            scans.Add(new StudyScan
            {
                Specimen = source.Specimen,
                Bone = source.Bone,
                SideBasis = product.SideBasis,
                Features = features,
                Own = source.Own,
                Rating = source.Rating,
                Codes = source.Codes,
                SetUp = product.IsOriented,
            });
        }
        return scans;
    }

    private void StartStudyCount()
    {
        // Results change during a session, on the main thread: nothing is counted from them meanwhile (it is counted again when the session ends).
        if (StudySessionOn) return;
        if (_pack == null)
        {
            _studyReview = null;
            return;
        }
        ContentPack pack = _pack;
        List<StudyScanSource> sources = StudyScanSources();
        StudyProgress progress = _studyProgress;
        StudyContext context = new() { Day = StudyDay(), Settings = _studyFile.Settings.Copy(), OwnFacts = _ownFacts.Facts.ToList() };
        StudyOptions options = ReviewOptions();
        _studyCounting = LongWork.StartInBackground(() => StudyPlanner.Count(pack, ReadStudyScans(sources), options, progress, null, context));
    }

    /// <summary>Put the panel's words on show from what is known now.</summary>
    private void ShowStudyWords()
    {
        if (_studyPanel == null) return;
        string day = StudyDay();
        StudySettings settings = _studyFile.Settings;
        List<StudyRow> rows = new();
        if (_pack != null)
        {
            foreach (SavedSession session in _studyReadyMade.Concat(_studyFile.Sessions))
            {
                if (session.Options.Order == SessionOrder.MixUps)
                {
                    // My mix-ups (L-16): how many pairs it would ask; nothing to start before the first.
                    int pairs = StudyMixUps.Pairs(_studyProgress).Count;
                    string what = "the bones I take for each other, back to back · " + StudyMixUps.PairsInWords(pairs);
                    rows.Add(new StudyRow(session.Id, session.Name, session.ReadyMade ? what : "yours · " + what,
                        pairs > 0 ? $"Start \"{session.Name}\" at once: each pair of bones you have named for each other is asked back to back, the pairs you mix up most first"
                            : $"\"{session.Name}\" asks the bones you take for each other, back to back. Nothing yet: a bone named for another in a counted session is kept as a mix-up",
                        Ready: pairs > 0));
                    continue;
                }
                if (StudyFacts.NothingToAsk(_pack, session.Options, _ownFacts.Facts) is { Length: > 0 } nothing)
                {
                    // Beyond names (S7-plan's note): the kinds beyond names alone; nothing to start while there are no facts of its kinds, as My mix-ups before a first mix-up.
                    string noFacts = "beyond names · no facts yet";
                    rows.Add(new StudyRow(session.Id, session.Name, session.ReadyMade ? noFacts : "yours · " + noFacts,
                        $"\"{session.Name}\" asks the questions beyond names, from the facts. Nothing yet: " + nothing, Ready: false));
                    continue;
                }
                string line = StudyPlanner.Describe(_pack, session.Options);
                rows.Add(new StudyRow(session.Id, session.Name, session.ReadyMade ? line : "yours · " + line,
                    $"Start \"{session.Name}\" at once ({line})" + (session.About.Length > 0 ? ". " + session.About : ""), Ready: true));
            }
            if (_studyFile.Last is { } last)
                rows.Add(new StudyRow("last", "The same as last time", StudyPlanner.Describe(_pack, last), "Start a session with the choices of the last one you started", Ready: true));
        }
        (int tomorrow, int week) = StudyResults.ComingUp(_studyProgress, day, settings.ExamDate);
        string review = _pack == null ? "no collection"
            : _studyReview is { } count ? count.Due + count.New == 0 ? "nothing due" : $"{count.Due} due · {count.New} new"
            : _studyCounting != null ? "counting…" : "";
        _studyPanel.Show(new StudyWords
        {
            Review = review,
            ReviewTip = "Review: start a session of what is due today, the most overdue first, then things you have not met yet, up to your daily limit"
                + $" ({settings.NewPerDay} new a day; Study settings… changes it)" + (_studyReview is { Questions: 0, Why.Length: > 0 } none ? ". " + none.Why : ""),
            ReviewReady = _studyReview is { } ready && ready.Due + ready.New > 0,
            Goal = settings.DailyGoal,
            AnswersToday = _studyProgress.AnswersOn(day),
            Streak = settings.DailyGoal > 0 ? _studyProgress.Streak(day, settings.DailyGoal) : 0,
            Sessions = rows,
            PlanTip = "Plan a session: every choice (what to study, what to be asked and how, how it is shown, how it runs), with what it would ask counted as you choose, and saved to use again. It widens the panel over the window",
            PlanReady = _pack != null,
            LastSession = StudyResults.LastSession(_studyProgress, day),
            MostMissed = StudyResults.MostMissed(_studyProgress)?.What ?? "",
            MostMixedUp = _pack == null ? "" : StudyMixUps.MostOften(_pack, _studyProgress),
            ComingUp = tomorrow + week == 0 ? "" : $"{tomorrow} tomorrow · {week} this week",
            SeeAllTip = _studyProgress.Items.Values.Any(r => r.Asked > 0)
                ? "Everything you have been asked, in a window of its own: how often it was right, when it was last asked, when it is due again"
                : "Nothing to see yet: everything you are asked is listed here once an answer has been kept",
            SeeAllReady = _studyProgress.Items.Values.Any(r => r.Asked > 0),
            AnyResults = _studyProgress.Items.Count > 0 || _studyProgress.Sessions.Count > 0 || _studyProgress.PerDay.Count > 0,
            Papers = PaperRows(),
            MakePaperReady = _pack != null,
            MakePaperTip = _makeKept is { OwnId.Length: 0 }
                ? "Make an exam paper: back to the paper you were making, not saved yet. It widens the panel over the window"
                : "Make an exam paper: what its stations are drawn from, what each asks, its time, how it is sat, and a fixed paper's stations to change. It widens the panel over the window",
            OpenFileTip = "Open an exam paper or a study session from a file someone gave you: what it holds is shown before it is added",
            LastPaper = StudyResults.LastPaper(_studyProgress),
        });
    }

    // ---- Forget my results… -----------------------------------------------------------------

    private ConfirmationDialog? _forgetDialog;

    /// <summary>Forget my results…: asked first, as it cannot be taken back.</summary>
    private void AskToForgetResults()
    {
        LoadStudyFiles();
        if (_forgetDialog == null)
        {
            _forgetDialog = new ConfirmationDialog
            {
                Name = "ForgetResults", Unresizable = false, Title = "Forget my results", OkButtonText = "Forget them", CancelButtonText = "Keep them",
                DialogAutowrap = true, MinSize = new Vector2I(520, 0),
            };
            _forgetDialog.Confirmed += ForgetResults;
            AddChild(_forgetDialog);
        }
        int things = _studyProgress.Items.Count, sessions = _studyProgress.Sessions.Count;
        _forgetDialog.DialogText = $"Forget every answer kept on this computer ({(things == 1 ? "1 thing" : $"{things} things")} met, {(sessions == 1 ? "1 session" : $"{sessions} sessions")})?\n\n"
            + "Everything will count as not met yet. Your saved sessions and your study settings stay. This cannot be taken back.";
        _forgetDialog.PopupCentered();
    }

    /// <summary>Forget every answer: the results start again from nothing, on this computer too.</summary>
    private void ForgetResults()
    {
        _studyProgress = new StudyProgress();
        SaveStudyResults();
        _studyReview = null;
        RefreshStudy();
    }

    // ---- Study settings… --------------------------------------------------------------------

    private static readonly double[] RetentionChoices = { 0.80, 0.85, 0.90, 0.95 };
    private static readonly int[] GoalChoices = { 0, 10, 20, 50 };
    /// <summary>What Try it says: a name in English, then in Latin.</summary>
    private const string TryVoiceWords = "Greater tubercle. Tuberculum majus.";
    private const int NewPerDayStep = 5;

    private Window? _studySettingsWindow;
    private VBoxContainer? _studySettingsRows, _studySettingsColumn;
    /// <summary>Frames left in which the settings window is fitted to its lines, after it opens.</summary>
    private int _studySettingsFits;
    private bool _studySettingsDragging;
    private ChoiceRow _studyRetention = null!, _studyGoal = null!, _studySay = null!, _studyPace = null!, _studyRock = null!, _studyRockFar = null!;
    private OptionButton _studyVoice = null!;
    private Button _studyTry = null!;
    private Label _studyVoiceHint = null!;
    private LineEdit _studyNewPerDay = null!, _studyExam = null!;
    private Label _studyExamHint = null!;
    private CheckBox _studyLogSwitch = null!;
    private Button _studyExamClear = null!, _studyOpenFolder = null!, _studySettingsBack = null!, _studySettingsDone = null!;

    /// <summary>Study settings… on the Study panel: the person's own, the same for every session, in a small window (S2, their answer 1).</summary>
    private void OpenStudySettings()
    {
        if (!IsInsideTree()) return;
        LoadStudyFiles();
        BuildStudySettingsWindow();
        ShowStudySettings();
        if (_studySettingsWindow!.Visible)
        {
            _studySettingsWindow.GrabFocus();
            return;
        }
        _studySettingsWindow.PopupCentered(new Vector2I(Look.Px(740), Look.Px(700)));
        _studySettingsFits = 4;
    }

    /// <summary>Make the settings window as tall as its lines need (they wrap by its width, so this is known a frame after it opens), within the Bones window.</summary>
    private void FitStudySettings()
    {
        if (_studySettingsWindow is not { Visible: true } window || _studySettingsRows == null || _studySettingsColumn == null) return;
        float around = 0f;
        foreach (Node child in _studySettingsColumn.GetChildren())
            if (child is Control part && part is not ScrollContainer) around += part.GetCombinedMinimumSize().Y;
        int wanted = Mathf.CeilToInt(_studySettingsRows.GetCombinedMinimumSize().Y + around + 10f);
        // A run with no window (the self-test's) has no height to keep within.
        int most = DisplayServer.GetName() == "headless" ? int.MaxValue : Mathf.Max(window.MinSize.Y, GetWindow().Size.Y - 40);
        int height = Mathf.Clamp(wanted, window.MinSize.Y, most);
        if (height == window.Size.Y) return;
        Vector2I size = window.Size;
        window.Position += new Vector2I(0, (size.Y - height) / 2);
        window.Size = new Vector2I(size.X, height);
    }

    /// <summary>A setting changed: keep it, show it, and have the panel say what follows from it.</summary>
    private void StudySettingsChanged()
    {
        _studyFile.Settings.Tidy();
        SaveStudyFile();
        ShowStudySettings();
        _studyStale = true;
        ShowStudyWords();
    }

    /// <summary>Show the settings as they are kept.</summary>
    private void ShowStudySettings()
    {
        if (_studySettingsWindow == null) return;
        StudySettings settings = _studyFile.Settings;
        _studyRetention.On = System.Array.FindIndex(RetentionChoices, r => System.Math.Abs(r - settings.Retention) < 0.005);
        _studyGoal.On = System.Array.IndexOf(GoalChoices, settings.DailyGoal);
        string perDay = settings.NewPerDay.ToString(CultureInfo.InvariantCulture);
        if (_studyNewPerDay.Text != perDay) _studyNewPerDay.Text = perDay;
        string exam = StudySettings.ShowDate(settings.ExamDate);
        if (!_studyExam.HasFocus() || exam.Length == 0) _studyExam.Text = exam;
        _studyExam.AddThemeStyleboxOverride("normal", Look.Box(Look.Field, 5, 8, exam.Length > 0 ? Look.Accent : Look.FieldLine));
        _studyExamHint.Text = StudySettings.ExamWords(settings.ExamDate, StudyDay());
        _studyExamHint.AddThemeColorOverride("font_color", Look.Dim);
        _studyExamClear.Disabled = exam.Length == 0;
        _studyLogSwitch.SetPressedNoSignal(settings.StudyLog);
        _studySay.On = (int)settings.SayNames;
        _studyPace.On = (int)settings.VoicePace;
        _studyRock.On = (int)settings.Rock;
        _studyRockFar.On = System.Array.IndexOf(StudySettings.RockChoices, settings.RockDegrees);
        // The computer's voices, the one that speaks chosen.
        List<(string Id, string Name, string Language)> voices = Voices();
        _studyVoice.Clear();
        foreach ((string Id, string Name, string Language) voice in voices)
        {
            _studyVoice.AddItem(VoiceWords(voice));
            _studyVoice.SetItemTooltip(_studyVoice.ItemCount - 1, Bones.Ui.Tips.Text("Say names with this voice"));
        }
        if (voices.Count == 0) _studyVoice.AddItem("No voice on this computer");
        string speaking = SpokenVoice.VoiceFor(settings.Voice, voices.Select(v => (v.Id, v.Language)).ToList());
        _studyVoice.Selected = System.Math.Max(0, voices.FindIndex(v => v.Id == speaking));
        bool said = settings.SayNames != SayNames.Off && voices.Count > 0;
        _studyVoice.Disabled = !said;
        _studyTry.Disabled = !said;
        _studyVoiceHint.Text = voices.Count > 0 ? "The voices Windows has on this computer; more can be added in Windows\u2019 own settings. Latin names are said by the same voice."
            : "This computer has no voice Bones can use. One can be added in Windows\u2019 own settings (Time & language, Speech); open Bones again afterwards.";
    }

    /// <summary>What was typed as the exam's date is taken when it reads as a day; otherwise the line under it says how to write one.</summary>
    private void TakeExamDate(string typed)
    {
        string day = StudySettings.ReadDate(typed, StudyDay());
        if (typed.Trim().Length > 0 && day.Length == 0)
        {
            _studyExamHint.Text = "That is not a date Bones can read. Write it as 14 Dec 2026, or 2026-12-14.";
            _studyExamHint.AddThemeColorOverride("font_color", Look.Warning);
            return;
        }
        _studyFile.Settings.ExamDate = day;
        _studyExam.ReleaseFocus();
        StudySettingsChanged();
    }

    private void SetNewPerDay(int count)
    {
        _studyFile.Settings.NewPerDay = System.Math.Clamp(count, 0, StudySettings.MostNewPerDay);
        StudySettingsChanged();
    }

    private void BuildStudySettingsWindow()
    {
        if (_studySettingsWindow != null) return;
        Window window = new()
        {
            Name = "StudySettings", Title = "Study settings", Visible = false, Transient = true, Exclusive = false, Borderless = true, Unresizable = false, WrapControls = false,
            MinSize = new Vector2I(Look.Px(620), Look.Px(360)),
        };
        _studySettingsWindow = window;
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
        _studySettingsColumn = column;

        // Its heading: the name, whose they are, and ×; dragged, it moves the window.
        PanelContainer heading = new() { Name = "Heading", MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Move };
        heading.AddThemeStyleboxOverride("panel", Look.Nothing(16, 10, 10, 10));
        heading.TooltipText = Bones.Ui.Tips.Text("Your study settings, the same for every session, kept with your saved sessions on this computer. Drag here to move the window");
        heading.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                    _studySettingsDragging = press.Pressed;
                    break;
                case InputEventMouseMotion motion when _studySettingsDragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                    window.Position += new Vector2I(Mathf.RoundToInt(motion.Relative.X), Mathf.RoundToInt(motion.Relative.Y));
                    break;
            }
        };
        column.AddChild(heading);
        HBoxContainer headingRow = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        headingRow.AddThemeConstantOverride("separation", 10);
        heading.AddChild(headingRow);
        Label title = new() { Name = "Title", Text = "Study settings", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(title, 16);
        Look.MakeStrong(title);
        headingRow.AddChild(title);
        Label whose = new() { Name = "Whose", Text = "yours, the same for every session", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(whose, 14);
        whose.AddThemeColorOverride("font_color", Look.Quiet);
        headingRow.AddChild(whose);
        headingRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        Button close = new() { Name = "Close", Text = "×", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(34f, 30f), TooltipText = Bones.Ui.Tips.Text("Close Study settings (Escape). Every change is already kept") };
        Look.FontSize(close, 15);
        close.Pressed += () => window.Hide();
        headingRow.AddChild(close);
        column.AddChild(Rule());

        ScrollContainer scroll = new() { Name = "Page", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        MarginContainer pageMargin = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach ((string side, int px) in new[] { ("margin_left", 16), ("margin_top", 4), ("margin_right", 16), ("margin_bottom", 4) }) pageMargin.AddThemeConstantOverride(side, px);
        scroll.AddChild(pageMargin);
        VBoxContainer rows = new() { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 0);
        pageMargin.AddChild(rows);
        _studySettingsRows = rows;

        // One line of the window: its name on the left; its control and a word under it on the right; a rule beneath but under the last.
        Label Row(string name, string rowName, Control control, string hint, bool last = false, Control? under = null, bool isNew = false)
        {
            HBoxContainer row = new() { Name = rowName };
            row.AddThemeConstantOverride("separation", 14);
            Label label = new() { Name = "Name", Text = name, CustomMinimumSize = new Vector2(Look.Px(190), 0f), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
            Look.FontSize(label, 15);
            if (isNew)
            {
                // A line new with this stage says so under its name.
                VBoxContainer cell = new() { Name = "NameCell", CustomMinimumSize = label.CustomMinimumSize, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
                cell.AddThemeConstantOverride("separation", 4);
                label.CustomMinimumSize = Vector2.Zero;
                cell.AddChild(label);
                Label tag = new() { Name = "New", Text = "NEW", SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
                Look.FontSize(tag, 11);
                Look.MakeStrong(tag);
                tag.AddThemeColorOverride("font_color", Look.Window);
                tag.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 2));
                cell.AddChild(tag);
                row.AddChild(cell);
            }
            else row.AddChild(label);
            VBoxContainer right = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            right.AddThemeConstantOverride("separation", 6);
            right.AddChild(control);
            Label words = new() { Name = "Hint", Text = hint, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Look.FontSize(words, 13);
            words.AddThemeColorOverride("font_color", Look.Dim);
            right.AddChild(words);
            if (under != null) right.AddChild(under);
            row.AddChild(right);
            MarginContainer padded = new();
            foreach ((string side, int px) in new[] { ("margin_top", 10), ("margin_bottom", 12) }) padded.AddThemeConstantOverride(side, px);
            padded.AddChild(row);
            rows.AddChild(padded);
            if (!last) rows.AddChild(Rule());
            return words;
        }

        // How much to remember.
        _studyRetention = new ChoiceRow { Name = "Retention" };
        _studyRetention.Make(RetentionChoices.Select(r => ($"{r * 100:0} %",
            $"Things come back when you are about {r * 100:0} % likely to remember them" + (r == 0.9 ? " (as Bones starts)" : r < 0.9 ? ": fewer reviews, more forgotten between them" : ": more reviews, less forgotten"))).ToArray(), 2);
        _studyRetention.Chosen += i =>
        {
            _studyFile.Settings.Retention = RetentionChoices[i];
            StudySettingsChanged();
        };
        Row("How much to remember", "RetentionRow", _studyRetention, "Things come back when you are about this likely to remember them. Higher means more reviews.");

        // New things per day.
        HBoxContainer perDay = new() { Name = "NewPerDay" };
        perDay.AddThemeConstantOverride("separation", 6);
        Button fewer = new() { Name = "Fewer", Text = "−", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f), TooltipText = Bones.Ui.Tips.Text($"{NewPerDayStep} fewer new things a day, down to none (reviews only)") };
        fewer.Pressed += () => SetNewPerDay((_studyFile.Settings.NewPerDay - 1) / NewPerDayStep * NewPerDayStep);
        perDay.AddChild(fewer);
        _studyNewPerDay = new LineEdit
        {
            Name = "Count", Alignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(Look.Px(64), 30f), MaxLength = 3, SelectAllOnFocus = true,
            TooltipText = Bones.Ui.Tips.Text("How many things you have not met yet a Review session brings in each day: 20 as Bones starts; none for reviews only. Type a number and press Enter"),
        };
        Look.FontSize(_studyNewPerDay, 14);
        void TakeCount()
        {
            if (int.TryParse(_studyNewPerDay.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int typed)) SetNewPerDay(typed);
            else ShowStudySettings();
        }
        _studyNewPerDay.TextSubmitted += _ => { TakeCount(); _studyNewPerDay.ReleaseFocus(); };
        _studyNewPerDay.FocusExited += TakeCount;
        perDay.AddChild(_studyNewPerDay);
        Button more = new() { Name = "More", Text = "+", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f), TooltipText = Bones.Ui.Tips.Text($"{NewPerDayStep} more new things a day") };
        more.Pressed += () => SetNewPerDay(_studyFile.Settings.NewPerDay / NewPerDayStep * NewPerDayStep + NewPerDayStep);
        perDay.AddChild(more);
        Row("New things per day", "NewPerDayRow", perDay, "A Review session brings in this many things you have not met yet, each day.");

        // Exam date.
        HBoxContainer exam = new() { Name = "Exam" };
        exam.AddThemeConstantOverride("separation", 6);
        _studyExam = new LineEdit
        {
            Name = "Date", CustomMinimumSize = new Vector2(Look.Px(190), 30f), PlaceholderText = "none", MaxLength = 40,
            TooltipText = Bones.Ui.Tips.Text("The day of an exam, written as 14 Dec 2026 (or 2026-12-14; with no year, the next such day). Press Enter to set it. Reviews are then brought forward so that everything is met again before it"),
        };
        Look.FontSize(_studyExam, 14);
        _studyExam.TextSubmitted += TakeExamDate;
        _studyExam.FocusExited += () => { if (_studyExam.Text != StudySettings.ShowDate(_studyFile.Settings.ExamDate)) TakeExamDate(_studyExam.Text); };
        exam.AddChild(_studyExam);
        _studyExamClear = new Button { Name = "Clear", Text = "Clear", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 30f), TooltipText = Bones.Ui.Tips.Text("No exam date: reviews come when they are due, and no sooner") };
        Look.FontSize(_studyExamClear, 14);
        _studyExamClear.Pressed += () =>
        {
            _studyFile.Settings.ExamDate = "";
            _studyExam.Text = "";
            StudySettingsChanged();
        };
        exam.AddChild(_studyExamClear);
        _studyExamHint = Row("Exam date", "ExamRow", exam, "");

        // Daily goal.
        HBoxContainer goal = new() { Name = "DailyGoal" };
        goal.AddThemeConstantOverride("separation", 8);
        _studyGoal = new ChoiceRow { Name = "Goal" };
        _studyGoal.Make(GoalChoices.Select(g => (g == 0 ? "Off" : g.ToString(CultureInfo.InvariantCulture),
            g == 0 ? "No daily goal (as Bones starts): the Study panel shows no goal and no days in a row" : $"{g} answers a day: the Study panel shows today's answers against it, and the days in a row you reached it")).ToArray(), 0);
        _studyGoal.Chosen += i =>
        {
            _studyFile.Settings.DailyGoal = GoalChoices[i];
            StudySettingsChanged();
        };
        goal.AddChild(_studyGoal);
        Label answers = new() { Text = "answers", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(answers, 14);
        answers.AddThemeColorOverride("font_color", Look.Quiet);
        goal.AddChild(answers);
        Row("Daily goal", "GoalRow", goal, "Off as Bones starts: the Study panel then shows no goal and no streak. With a goal set, the panel shows today’s answers against it and the days in a row you reached it.");

        // Study log.
        _studyLogSwitch = new CheckBox
        {
            Name = "StudyLog", Text = "Write every answer to a file, for research", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Keep a line for every answer in " + StudyLog.FileName + " in your data folder, to look at how you learn or to hand to someone studying it. Off until you switch it on; nothing leaves this computer"),
        };
        Look.FontSize(_studyLogSwitch, 15);
        GiveTickLook(_studyLogSwitch);
        _studyLogSwitch.Toggled += on =>
        {
            _studyFile.Settings.StudyLog = on;
            StudySettingsChanged();
        };
        string folder = StudyFolder();
        _studyOpenFolder = LinkButton("Open the folder", folder.Length > 0 ? "Open your data folder, where the study log, your saved sessions and your results are kept: " + folder : "Your data folder is not in use in this run", () =>
        {
            if (StudyFolder() is { Length: > 0 } open && Directory.Exists(open)) OS.ShellOpen(open);
        });
        _studyOpenFolder.Name = "OpenFolder";
        _studyOpenFolder.Disabled = folder.Length == 0;
        _studyOpenFolder.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Row("Study log", "LogRow", _studyLogSwitch,
            StudyLog.FileName + " in your data folder (%APPDATA%\\Bones): each answer’s time, question, scan, answer, result, time taken, hints and how sure. Off until you switch it on; nothing leaves this computer.",
            under: _studyOpenFolder);

        // Say the names (L-71; S4, D-255).
        _studySay = new ChoiceRow { Name = "SayNames" };
        _studySay.Make(new[]
        {
            ("Off", "No speaker buttons, and nothing is said"),
            ("When I press the speaker", "A speaker button beside a name; nothing is said until you press one (as Bones starts)"),
            ("By themselves too", "The speaker buttons, and a name is also said without a press: the right answer once a question is answered, and each step of Learn this bone and of a tour"),
        }, 1);
        _studySay.Chosen += i =>
        {
            _studyFile.Settings.SayNames = (SayNames)i;
            StudySettingsChanged();
        };
        Row("Say the names", "SayRow", _studySay,
            "As Bones starts: a speaker beside a name, and nothing said until it is pressed. \u201cBy themselves too\u201d: each step of Learn this bone and of a tour, and the right answer once a question is answered, is also said without a press.", isNew: true);

        // Voice.
        VBoxContainer voice = new() { Name = "Voice" };
        voice.AddThemeConstantOverride("separation", 6);
        _studyVoice = new OptionButton
        {
            Name = "VoiceChoice", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(Look.Px(300), 30f), ClipText = true, FitToLongestItem = false,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("The voice names are said with: one of the voices this computer has. As Bones starts, the first that speaks English"),
        };
        Look.FontSize(_studyVoice, 14);
        _studyVoice.ItemSelected += index =>
        {
            List<(string Id, string Name, string Language)> voices = Voices();
            if (index < 0 || index >= voices.Count) return;
            _studyFile.Settings.Voice = voices[(int)index].Id;
            StudySettingsChanged();
        };
        voice.AddChild(_studyVoice);
        HBoxContainer pace = new() { Name = "PaceRow" };
        pace.AddThemeConstantOverride("separation", 8);
        _studyPace = new ChoiceRow { Name = "Pace" };
        _studyPace.Make(new[]
        {
            ("Slower", "The voice speaks more slowly than it usually does"),
            ("Normal", "The voice speaks at its usual pace (as Bones starts)"),
            ("Faster", "The voice speaks faster than it usually does"),
        }, 1);
        _studyPace.Chosen += i =>
        {
            _studyFile.Settings.VoicePace = (VoicePace)i;
            StudySettingsChanged();
        };
        pace.AddChild(_studyPace);
        _studyTry = new Button { Name = "TryVoice", Text = "Try it", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 30f), TooltipText = Bones.Ui.Tips.Text("Hear the chosen voice at the chosen pace say a name in English and in Latin") };
        Look.FontSize(_studyTry, 14);
        _studyTry.Pressed += () => SayNow(TryVoiceWords);
        pace.AddChild(_studyTry);
        voice.AddChild(pace);
        _studyVoiceHint = Row("Voice", "VoiceRow", voice, "", isNew: true);

        // Rock the bone (L-40; S4, D-255).
        _studyRock = new ChoiceRow { Name = "Rock" };
        _studyRock.Make(new[]
        {
            ("Off", "The bone never rocks by itself (as Bones starts). Rock can still be switched on by hand: the model\u2019s menu, View, Rock"),
            ("While I learn", "The bone rocks by itself during Learn this bone and during a tour"),
            ("While I learn and after an answer", "The bone rocks by itself during Learn this bone and a tour, and while a session shows an answer"),
        }, 0);
        _studyRock.Chosen += i =>
        {
            _studyFile.Settings.Rock = (RockWhen)i;
            StudySettingsChanged();
        };
        Row("Rock the bone", "RockRow", _studyRock,
            "Off as Bones starts. A slow turn a little to each side and back, so that the bone\u2019s depth shows on a flat screen. Switched on, it starts when the view has been still for 2 seconds and stops the moment you touch the bone.", isNew: true);

        // How far it rocks.
        _studyRockFar = new ChoiceRow { Name = "RockFar" };
        _studyRockFar.Make(StudySettings.RockChoices.Select(d => ($"{d}\u00b0", $"The bone rocks {d}\u00b0 to each side" + (d == 15 ? " (as Bones starts)" : ""))).ToArray(), 1);
        _studyRockFar.Chosen += i =>
        {
            _studyFile.Settings.RockDegrees = StudySettings.RockChoices[i];
            StudySettingsChanged();
        };
        Row("How far it rocks", "RockFarRow", _studyRockFar, "To each side. Never while a question is open, a view is held, or a bone is being put in position.", last: true, isNew: true);

        column.AddChild(Rule());
        // Its foot: Put them back, and Done.
        MarginContainer footMargin = new() { Name = "Foot" };
        foreach ((string side, int px) in new[] { ("margin_left", 16), ("margin_top", 10), ("margin_right", 16), ("margin_bottom", 12) }) footMargin.AddThemeConstantOverride(side, px);
        column.AddChild(footMargin);
        HBoxContainer foot = new();
        footMargin.AddChild(foot);
        _studySettingsBack = new Button
        {
            Name = "PutThemBack", Text = "Put them back", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 34f),
            TooltipText = Bones.Ui.Tips.Text("Put every study setting back as Bones starts: 90 % to remember, 20 new things a day, no exam date, no daily goal, the study log off, names said when the speaker is pressed, the computer's first English voice at its usual pace, Rock off and 15° to each side"),
        };
        Look.FontSize(_studySettingsBack, 14);
        _studySettingsBack.Pressed += () =>
        {
            _studyFile.Settings = new StudySettings();
            _studyExam.Text = "";
            StudySettingsChanged();
        };
        foot.AddChild(_studySettingsBack);
        foot.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _studySettingsDone = new Button { Name = "Done", Text = "Done", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(Look.Px(90), 34f), TooltipText = Bones.Ui.Tips.Text("Close Study settings. Every change is already kept") };
        Look.FontSize(_studySettingsDone, 14);
        _studySettingsDone.AddThemeStyleboxOverride("normal", Look.Box(Look.Panel, 5, 8, Look.Accent));
        _studySettingsDone.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 5, 8, Look.Accent));
        _studySettingsDone.Pressed += () => window.Hide();
        foot.AddChild(_studySettingsDone);
    }
}
