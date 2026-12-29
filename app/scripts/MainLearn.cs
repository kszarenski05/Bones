// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Learn this bone (L-30; page S4's boards S4-learn and S4-learn-end,
/// D-255): before any testing, a walk round the marked landmarks of the
/// scan on show, a step at a time. Each step turns the bone to the
/// landmark, shows it named (the ones already seen stay, faint) and gives
/// its name with a speaker, its Latin and its note, with Back and Next and
/// the walk as a list. At its end every landmark is named on the bone and
/// Test me on this bone starts a session on them, by Climb. Started from
/// the Study panel (BEFORE TESTING) and from the model's menu › This scan.
/// Nothing is asked and nothing is kept.
/// </summary>
public partial class Main
{
    /// <summary>The walk's steps while Learn this bone is on; null otherwise.</summary>
    private List<LearnStep>? _learnSteps;
    /// <summary>The step on show, from 0; the count of steps at the walk's end.</summary>
    private int _learnAt;
    private readonly HashSet<int> _learnSeen = new();
    private string _learnScan = "", _learnBoneName = "", _learnSaidFor = "", _learnButtonKey = "";
    private Control? _learnPage;
    private Label _learnBone = null!, _learnCount = null!, _learnName = null!, _learnLatin = null!, _learnNote = null!, _learnKind = null!,
        _learnEndTitle = null!, _learnEndLine = null!, _learnTestWords = null!, _learnKeys = null!;
    private VBoxContainer _learnFacts = null!;
    private VBoxContainer _learnStepBox = null!, _learnEndBox = null!, _learnList = null!;
    private Button _learnBack = null!, _learnNext = null!, _learnTest = null!, _learnAgain = null!, _learnAnother = null!, _learnLeave = null!;
    private SpeakerButton _learnSpeaker = null!;
    private PopupMenu? _learnMenu;
    private Task<List<(string Id, string Words)>>? _learnOthers;
    private List<(string Id, string Words)> _learnOtherScans = new();

    /// <summary>Learn this bone is on.</summary>
    private bool LearnOn => _learnSteps != null;
    private bool LearnAtEnd => _learnSteps is { } steps && _learnAt >= steps.Count;

    /// <summary>The bone the scan on show is of, or null for a scan of yours that is no bone yet.</summary>
    private Bone? BoneOnShow => _pack != null && _specimenOnShow != null ? _pack.Bones.FirstOrDefault(b => b.Id == _specimenOnShow.Bone) : null;

    /// <summary>The steps a walk round the scan on show would have: none when no scan is on show or it has no marked landmark.</summary>
    private List<LearnStep> LearnStepsOnShow()
    {
        if (_pack == null || _specimenOnShow == null || _subject == null || _modelPanel.Model == null) return new List<LearnStep>();
        return LearnStepsOf(_pack, BoneOnShow, _modelPanel.AllAnnotations());
    }

    private static List<LearnStep> LearnStepsOf(ContentPack pack, Bone? bone, IEnumerable<Annotation> marks) =>
        bone != null ? LearnWalk.Steps(pack, bone, marks)
        // A scan that is no bone yet has no catalogue: its own named marks, in the order they were made.
        : marks.Where(LearnWalk.Shows).Select(m => new LearnStep(m.Id, m.Name.Trim(), "", m.Note.Trim(), m.Kind, SpokenVoice.Plain(m.Name))).ToList();

    private string LearnBoneName() =>
        _pack != null && BoneOnShow is { } bone ? _pack.BoneName(bone) : _specimenOnShow != null ? ScanTitle(_specimenOnShow) : "";

    /// <summary>Learn this bone can start: a scan on show with a marked landmark, and no session or planner in the way.</summary>
    private bool LearnReady => !StudySessionOn && !_sessionEndOn && !_planOpen && LearnStepsOnShow().Count > 0;

    private void StartLearn()
    {
        if (StudySessionOn || _sessionEndOn || _planOpen || _pack == null || _specimenOnShow == null) return;
        List<LearnStep> steps = LearnStepsOnShow();
        if (steps.Count == 0)
        {
            Notice("Learn this bone: this scan has no marked landmark yet. Mark some from the model's menu, Mark, Landmark checklist.");
            return;
        }
        StopTour();
        // A landmark being marked from the checklist is given up: the walk shows its own marks.
        if (_checklistMarking.Length > 0) { StopMarkingNow(); EndMarking(); }
        _modelPanel.Select("");
        // The walk lives in the Study panel: it is opened on Study first, since leaving that page leaves the walk.
        SetLeftShown(LeftStudy, true);
        _learnSteps = steps;
        _learnScan = _specimenOnShow.Id;
        _learnBoneName = LearnBoneName();
        _learnAt = 0;
        _learnSeen.Clear();
        _learnSaidFor = "";
        _input.SideArrowsStep = true;
        ApplyLeftPage();
        ShowLearnStep(turn: true);
    }

    /// <summary>Leave the walk: the scan's marks show again as they did. Nothing was kept.</summary>
    private void LeaveLearn()
    {
        if (!LearnOn) return;
        _learnSteps = null;
        _learnSeen.Clear();
        _annotationLayer.ShowAnyway = null;
        _input.SideArrowsStep = false;
        ApplyLeftPage();
        DrawAnnotations();
        RefreshRightPages();
    }

    /// <summary>Go on or back by a step; past the last step is the walk's end, and back from the end is the last step.</summary>
    private void LearnGo(int by)
    {
        if (_learnSteps is not { } steps) return;
        int to = Mathf.Clamp(_learnAt + by, 0, steps.Count);
        if (to == _learnAt) return;
        _learnAt = to;
        ShowLearnStep(turn: true);
    }

    private void LearnGoTo(int step)
    {
        if (_learnSteps is not { } steps || step < 0 || step >= steps.Count) return;
        _learnAt = step;
        ShowLearnStep(turn: true);
    }

    /// <summary>Test me on this bone: an ordinary session on this scan's landmarks, answered by Climb. The walk is left first.</summary>
    private void LearnTest()
    {
        if (!LearnOn) return;
        string scan = _learnScan;
        LeaveLearn();
        StartStudySession(LearnWalk.TestOptions(), "Test me on this bone", onlyScan: scan);
    }

    /// <summary>Each frame: the walk is left when another scan is shown or a session starts; the Study panel's button follows the scan on show; the list of other bones opens when it is ready.</summary>
    private void PollLearn()
    {
        if (LearnOn && (_specimenOnShow?.Id != _learnScan || _subject == null || StudySessionOn)) LeaveLearn();
        if (_studyPanel != null && _studyPanel.IsVisibleInTree())
        {
            // What the button says depends on the scan on show and its marks: looked at again only when those change.
            string key = $"{_specimenOnShow?.Id}|{_subject != null}|{StudySessionOn}|{string.Join(",", _modelPanel.AllAnnotations().Where(LearnWalk.Shows).Select(a => a.Id + "=" + a.Name))}";
            if (key != _learnButtonKey)
            {
                _learnButtonKey = key;
                ShowLearnButton();
            }
        }
        if (_learnOthers is { IsCompleted: true } others)
        {
            _learnOthers = null;
            if (others.IsCompletedSuccessfully) OpenLearnOthers(others.Result);
        }
    }

    private void ShowLearnButton()
    {
        int steps = LearnStepsOnShow().Count;
        string name = _specimenOnShow != null && _subject != null ? LearnBoneName() : "";
        _studyPanel!.ShowLearn(LearnWalk.ButtonLine(name, steps),
            steps > 0 ? "Before any testing: a walk round this scan's marked landmarks, one at a time. The bone turns to each and shows it, with its name, its Latin and its note. Nothing is asked and nothing is kept in your results (also the model's menu, This scan)"
            : name.Length > 0 ? "This scan has no marked landmark to walk round yet. Landmarks are marked from the model's menu, Mark, Landmark checklist"
            : "Learn this bone needs a scan on show that has landmarks marked on it",
            steps > 0);
    }

    // ---- The page -----------------------------------------------------------------------------

    private Control BuildLearnPage()
    {
        MarginContainer page = new() { Name = "LearnPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        VBoxContainer rows = new() { Name = "Rows" };
        rows.AddThemeConstantOverride("separation", 6);
        page.AddChild(rows);
        Button Plain(string name, string text, string tip, System.Action pressed, bool strong = false)
        {
            Button button = new() { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(34)), TooltipText = Bones.Ui.Tips.Text(tip) };
            Look.FontSize(button, 14);
            if (strong) Look.MakeStrong(button);
            button.Pressed += pressed;
            return button;
        }

        _learnBone = new Label { Name = "Bone", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_learnBone, 20);
        Look.MakeStrong(_learnBone);
        rows.AddChild(_learnBone);
        _learnCount = PlanQuiet("Count", "");
        rows.AddChild(_learnCount);

        // A step: the landmark's name with its speaker, its Latin, its note, Back and Next.
        _learnStepBox = new VBoxContainer { Name = "Step" };
        _learnStepBox.AddThemeConstantOverride("separation", 6);
        HBoxContainer nameRow = new() { Name = "NameRow" };
        nameRow.AddThemeConstantOverride("separation", 8);
        _learnName = new Label { Name = "Name", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(_learnName, 20);
        Look.MakeStrong(_learnName);
        _learnName.AddThemeColorOverride("font_color", Look.Accent);
        _learnName.AddThemeStyleboxOverride("normal", Look.Nothing(0, 8, 0, 0));
        nameRow.AddChild(_learnName);
        _learnSpeaker = NewSpeaker("SayStep", () => _learnSteps is { } steps && _learnAt < steps.Count ? steps[_learnAt].Say : "");
        _learnSpeaker.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        nameRow.AddChild(_learnSpeaker);
        _learnStepBox.AddChild(nameRow);
        _learnLatin = new Label { Name = "Latin", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_learnLatin, 15);
        _learnLatin.AddThemeColorOverride("font_color", Look.Quiet);
        _learnStepBox.AddChild(_learnLatin);
        _learnNote = new Label { Name = "Note", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_learnNote, 14);
        _learnStepBox.AddChild(_learnNote);
        // The landmark's facts under its note (10c-3; S7-facts).
        _learnFacts = new VBoxContainer { Name = "Facts", Visible = false };
        _learnFacts.AddThemeConstantOverride("separation", 2);
        _learnStepBox.AddChild(_learnFacts);
        _learnKind = PlanQuiet("Kind", "");
        _learnStepBox.AddChild(_learnKind);
        HBoxContainer steps = new() { Name = "BackNext" };
        steps.AddThemeConstantOverride("separation", 8);
        _learnBack = Plain("Back", "‹ Back", "Back to the landmark before this one (the Left arrow)", () => LearnGo(-1));
        _learnBack.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        steps.AddChild(_learnBack);
        _learnNext = Plain("Next", "Next ›", "On to the next landmark; after the last one, to the walk's end (the Right arrow)", () => LearnGo(1), strong: true);
        _learnNext.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _learnNext.AddThemeStyleboxOverride("normal", Look.Box(Look.Selected, 6, -1, Look.Accent));
        steps.AddChild(_learnNext);
        _learnStepBox.AddChild(steps);
        rows.AddChild(_learnStepBox);

        // The end: every landmark named on the bone; Test me on this bone.
        _learnEndBox = new VBoxContainer { Name = "End", Visible = false };
        _learnEndBox.AddThemeConstantOverride("separation", 6);
        _learnEndTitle = new Label { Name = "Title", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_learnEndTitle, 17);
        Look.MakeStrong(_learnEndTitle);
        _learnEndTitle.AddThemeStyleboxOverride("normal", Look.Nothing(0, 8, 0, 0));
        _learnEndBox.AddChild(_learnEndTitle);
        _learnEndLine = new Label { Name = "Line", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(_learnEndLine, 14);
        _learnEndBox.AddChild(_learnEndLine);
        _learnTest = Plain("TestMe", "Test me on this bone", "Start a session on this scan's landmarks, answered by Climb: each starts with 2 choices and climbs to typed as you get it right. It is an ordinary session: it ends on the usual page and its answers count (Enter)", LearnTest, strong: true);
        _learnTest.CustomMinimumSize = new Vector2(0f, Look.Px(42));
        Look.FontSize(_learnTest, 16);
        _learnTest.AddThemeStyleboxOverride("normal", Look.Box(Look.Selected, 6, -1, Look.Accent));
        _learnEndBox.AddChild(_learnTest);
        _learnTestWords = PlanQuiet("TestWords", "");
        _learnEndBox.AddChild(_learnTestWords);
        HBoxContainer more = new() { Name = "More" };
        more.AddThemeConstantOverride("separation", 8);
        _learnAgain = Plain("Again", "Go round again", "Start the walk again from its first landmark. Going round a bone changes no result", () => LearnGoTo(0));
        more.AddChild(_learnAgain);
        _learnAnother = Plain("Another", "Learn another bone…", "Choose another scan that has marked landmarks and walk round it", LearnAnother);
        more.AddChild(_learnAnother);
        _learnEndBox.AddChild(more);
        rows.AddChild(_learnEndBox);

        // The walk as a list: a tick on what has been seen; a click goes to a landmark.
        rows.AddChild(PlanHeading("ROUND THE BONE"));
        ScrollContainer scroll = new() { Name = "List", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0f, 90f) };
        _learnList = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _learnList.AddThemeConstantOverride("separation", 0);
        scroll.AddChild(_learnList);
        rows.AddChild(scroll);

        HBoxContainer foot = new() { Name = "Foot" };
        foot.AddThemeConstantOverride("separation", 10);
        _learnLeave = Plain("Leave", "Leave", "Leave the walk (Escape): the scan's marks show again as they did. Nothing was kept", LeaveLearn);
        foot.AddChild(_learnLeave);
        _learnKeys = PlanQuiet("Keys", "", 12);
        _learnKeys.VerticalAlignment = VerticalAlignment.Center;
        foot.AddChild(_learnKeys);
        rows.AddChild(foot);
        _learnPage = page;
        return page;
    }

    /// <summary>Show the step the walk is at (or its end): the page's words, the list, the marks on the bone; turn the bone to the landmark; say its name where names are said by themselves.</summary>
    private void ShowLearnStep(bool turn)
    {
        if (_learnSteps is not { } steps || _learnPage == null) return;
        bool end = LearnAtEnd;
        if (!end) _learnSeen.Add(_learnAt);
        _learnBone.Text = _learnBoneName;
        _learnCount.Text = LearnWalk.CountWords(_learnAt, steps.Count);
        _learnStepBox.Visible = !end;
        _learnEndBox.Visible = end;
        if (!end)
        {
            LearnStep step = steps[_learnAt];
            _learnName.Text = step.Name;
            _learnSpeaker.Visible = SpeakersShown;
            _learnLatin.Text = step.Latin;
            _learnLatin.Visible = step.Latin.Length > 0 && step.Latin != step.Name;
            _learnNote.Text = step.Note;
            _learnNote.Visible = step.Note.Length > 0;
            FillFactsBrief(_learnFacts, LearnFactsOf(step));
            _learnKind.Text = LearnWalk.KindWords(step.Kind);
            _learnBack.Disabled = _learnAt == 0;
            _learnNext.Text = _learnAt == steps.Count - 1 ? "Finish ›" : "Next ›";
            _learnKeys.Text = "→ next · ← back · Esc leave";
        }
        else
        {
            _learnEndTitle.Text = LearnWalk.EndTitle(_learnBoneName);
            _learnEndLine.Text = LearnWalk.EndLine(steps.Count);
            _learnTestWords.Text = LearnWalk.TestWords(steps.Count);
            _learnKeys.Text = "Enter test me · ← back · Esc leave";
        }
        foreach (Node child in _learnList.GetChildren())
        {
            _learnList.RemoveChild(child);
            child.QueueFree();
        }
        for (int i = 0; i < steps.Count; i++)
        {
            int at = i;
            bool here = !end && i == _learnAt, seen = end || (_learnSeen.Contains(i) && !here);
            Button row = new()
            {
                Name = "Step" + i, Text = $"{(seen ? "✓" : (i + 1).ToString())}   {steps[i].Name}", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None,
                ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(0f, Look.Px(28)),
                TooltipText = Bones.Ui.Tips.Text(here ? "The landmark on show" : "Go to this landmark"),
            };
            Look.FontSize(row, 14);
            if (here) Look.MakeStrong(row);
            row.AddThemeColorOverride("font_color", here ? Look.Text : Look.Quiet);
            row.AddThemeStyleboxOverride("normal", here ? Look.Box(Look.Selected, 5) : Look.Nothing());
            row.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 5));
            row.AddThemeStyleboxOverride("pressed", Look.Box(Look.Selected, 5));
            row.AddThemeStyleboxOverride("focus", Look.Nothing());
            row.Pressed += () => LearnGoTo(at);
            _learnList.AddChild(row);
        }
        DrawAnnotations();
        if (end) return;
        if (turn) LearnFace(steps[_learnAt]);
        // Said once as the step shows, where names are said by themselves.
        string saidFor = $"{_learnScan}|{_learnAt}";
        if (saidFor != _learnSaidFor)
        {
            _learnSaidFor = saidFor;
            SayByItself(steps[_learnAt].Say);
        }
    }

    /// <summary>Turn the bone so that a step's landmark faces the eye.</summary>
    private void LearnFace(LearnStep step)
    {
        if (_subject == null || _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == step.MarkId) is not { } mark) return;
        FaceFeature(SessionVector(mark.Start), mark.Normal is { Length: 3 } ? SessionVector(mark.Normal) : Vector3.Zero);
    }

    /// <summary>
    /// What the view draws during a walk: the landmark of the step, named,
    /// and the ones already seen, fainter; at the end, all of them. A mark
    /// hidden in the viewer is shown all the same; the scan's other marks
    /// and measurements rest.
    /// </summary>
    private (IEnumerable<Annotation> Marks, string Chosen) LearnMarks(IEnumerable<Annotation> all)
    {
        List<LearnStep> steps = _learnSteps!;
        bool end = LearnAtEnd;
        Dictionary<string, LearnStep> shown = new();
        for (int i = 0; i < steps.Count; i++)
            if (end || i == _learnAt || _learnSeen.Contains(i)) shown[steps[i].MarkId] = steps[i];
        string here = end ? "" : steps[_learnAt].MarkId;
        _annotationLayer.ShowAnyway = shown.Keys.ToHashSet();
        List<Annotation> marks = new();
        foreach (Annotation mark in all)
        {
            if (!shown.TryGetValue(mark.Id, out LearnStep? step)) continue;
            marks.Add(new Annotation
            {
                Id = mark.Id, Kind = mark.Kind, Name = step.Name, Colour = end || mark.Id == here ? mark.Colour : LearnFaint(mark.Colour), Start = mark.Start, Stop = mark.Stop, Normal = mark.Normal, Path = mark.Path,
                Label = mark.Label, Painted = mark.Painted, PaintedOf = mark.PaintedOf, Radius = mark.Radius, Study = mark.Study, Shown = true, Figures = false,
            });
        }
        return (marks, here);
    }

    /// <summary>A mark's colour made faint: most of the way to a middle grey, so that it reads as "seen" on any background.</summary>
    private static string LearnFaint(string colour)
    {
        Color from;
        try { from = new Color(colour); }
        catch (System.Exception) { return colour; }
        Color faint = from.Lerp(new Color(0.42f, 0.44f, 0.46f), 0.62f);
        return "#" + faint.ToHtml(false);
    }

    /// <summary>The walk's keys: the Right and Left arrows go on and back, Escape leaves, Enter at the end starts Test me on this bone.</summary>
    private bool LearnKey(InputEventKey key)
    {
        if (!LearnOn || StudySessionOn || !key.Pressed || key.Echo || key.AltPressed || key.CtrlPressed || key.MetaPressed || key.ShiftPressed) return false;
        if (GetViewport().GuiGetFocusOwner() is LineEdit { Editable: true }) return false;
        switch (key.Keycode)
        {
            case Key.Right: LearnGo(1); return true;
            case Key.Left: LearnGo(-1); return true;
            case Key.Escape: LeaveLearn(); return true;
            case Key.Enter or Key.KpEnter when LearnAtEnd: LearnTest(); return true;
        }
        return false;
    }

    // ---- Learn another bone… ------------------------------------------------------------------

    /// <summary>Learn another bone…: the scans that have marked landmarks are looked up away from the main thread, then listed to choose from.</summary>
    private void LearnAnother()
    {
        if (_pack == null || _learnOthers != null) return;
        ContentPack pack = _pack;
        List<StudyScanSource> sources = StudyScanSources();
        string onShow = _learnScan;
        System.Func<Specimen, string> title = ScanTitle;
        _learnOthers = LongWork.StartInBackground(() =>
            ReadStudyScans(sources).Where(s => s.Specimen.Id != onShow)
                .Select(s => (Scan: s, Steps: LearnStepsOf(pack, pack.Bones.Any(b => b.Id == s.Bone.Id) ? s.Bone : null, s.Features).Count))
                .Where(s => s.Steps > 0)
                .Select(s => (s.Scan.Specimen.Id, $"{title(s.Scan.Specimen)} · {s.Steps} marked")).ToList());
    }

    private void OpenLearnOthers(List<(string Id, string Words)> scans)
    {
        _learnOtherScans = scans;
        if (scans.Count == 0)
        {
            Notice("Learn another bone: no other scan has a marked landmark yet. Landmarks are marked from the model's menu, Mark, Landmark checklist.");
            return;
        }
        if (_learnMenu == null)
        {
            _learnMenu = new PopupMenu { Name = "LearnMenu" };
            _learnMenu.IdPressed += id => LearnOther((int)id);
            AddChild(_learnMenu);
        }
        _learnMenu.Clear(false);
        for (int i = 0; i < scans.Count; i++)
        {
            _learnMenu.AddItem(scans[i].Words, i);
            _learnMenu.SetItemTooltip(i, Bones.Ui.Tips.Text("Show this scan and walk round its marked landmarks"));
        }
        Vector2 at = _learnAnother.IsVisibleInTree() ? _learnAnother.GetGlobalRect().Position + new Vector2(0f, _learnAnother.Size.Y) : PointerOnScreen;
        _learnMenu.Position = new Vector2I((int)at.X, (int)at.Y);
        _learnMenu.ResetSize();
        _learnMenu.Popup();
    }

    /// <summary>Another scan chosen to learn: it is shown, and the walk starts on it once it is on show.</summary>
    private void LearnOther(int index)
    {
        if (index < 0 || index >= _learnOtherScans.Count) return;
        string scan = _learnOtherScans[index].Id;
        LeaveLearn();
        SelectInList(scan, StartLearn);
    }
}
