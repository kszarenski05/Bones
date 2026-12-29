// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The tutorial (agreed on 2026-12-27): short lessons done in Bones itself,
/// on the scans. Help › Tutorial… lists them (the help window, ui/HelpWindow.cs);
/// a lesson runs in a card at the foot of the view, a step at a time: what
/// to do, a ring round what to press, and a tick that comes by itself when
/// it has been done (MainTutorialChecks.cs). Back and Next go between the
/// steps, Skip leaves one undone, × leaves the lesson, which is carried on
/// where it was left. The lessons are files that ship with the app
/// (help/lessons); how far a person has come is kept with the window's
/// layout. The first time Bones is started the tutorial is offered, once.
/// </summary>
public partial class Main
{
    /// <summary>The lessons done, and where one was left. Kept with the layout.</summary>
    private LessonProgress _lessonsDone = new();
    /// <summary>The tutorial has been offered on this computer: never offered again by itself.</summary>
    private bool _tutorialOffered;

    private Lessons.Lesson? _lesson;
    private int _lessonAt;
    /// <summary>The step on show has been done (once ticked, it stays ticked).</summary>
    private bool _lessonTicked;
    /// <summary>The lesson's last step is behind: the card says so and offers the next lesson.</summary>
    private bool _lessonOver;
    /// <summary>What the lesson opens on has been asked for and is not on show yet.</summary>
    private bool _lessonOpening;
    private readonly HashSet<int> _lessonStepsDone = new();

    private CanvasLayer? _tutorialLayer;
    private PanelContainer? _lessonCard, _tutorialOffer;
    private Label _lessonName = null!, _lessonCount = null!, _lessonStepTitle = null!, _lessonWords = null!, _lessonState = null!;
    private Button _lessonBack = null!, _lessonNext = null!, _lessonClose = null!, _lessonOther = null!, _lessonAll = null!;
    private HFlowContainer _lessonMore = null!;
    private LessonRing? _lessonRing;
    /// <summary>How far the card has been dragged from its place, for this sitting.</summary>
    private Vector2 _lessonMoved;
    private bool _lessonDragging;
    private double _lessonLookAt;

    private bool LessonOn => _lesson != null;

    // ---- Starting, going on, leaving --------------------------------------------------------

    /// <summary>Help › Tutorial…: the list of lessons, in the help window.</summary>
    private void OpenTutorial() => OpenHelp(HelpWindow.TutorialPage);

    /// <summary>Start a lesson at a step: what it opens on is shown, what it starts with is put in order, and its card opens.</summary>
    private void StartLesson(string id, int step = 0)
    {
        if (Help.Lesson(id) is not { } lesson || lesson.Steps.Count == 0) return;
        if (StudySessionOn || PaperOn || _paperFirstOn || _sessionEndOn || _paperSheetOn)
        {
            Notice("A study session or an exam paper is on. End it first (Escape), then start the lesson.");
            return;
        }
        _helpWindow?.Hide();
        CloseTutorialOffer();
        LeaveLearn();
        StopTour();
        if (_planOpen) ClosePlan();
        _bar.Close();
        _lesson = lesson;
        _lessonAt = System.Math.Clamp(step, 0, lesson.Steps.Count - 1);
        _lessonOver = false;
        _lessonStepsDone.Clear();
        // Carried on from where it was left: what was done before then stays done, and what was skipped stays skipped.
        if (_lessonAt > 0) _lessonStepsDone.UnionWith(Enumerable.Range(0, _lessonAt).Except(_lessonsDone.SkippedBefore(id)));
        _lessonOpening = true;
        PutInOrderFor(lesson);
        EnsureLessonCard();
        _lessonCard!.Visible = true;
        LessonBegins();
        ShowLessonStep();
        if (IsAuthoring() && LessonWritesOnItsScan(lesson) && !_lessonAuthorTold)
        {
            _lessonAuthorTold = true;
            Notice("Bones is running for the people who build the collection. What this lesson marks on the collection's scan is saved with the scan, and so with the collection, until you remove it. "
                + "To practise without touching the collection, do the lesson in the Bones you exported.");
        }
    }

    /// <summary>Said once in a sitting, in author mode only: what a lesson marks is saved with the collection's scan.</summary>
    private bool _lessonAuthorTold;

    /// <summary>The lesson has the reader put something on its scan: a mark, a landmark, a bookmark, a kept slice, a fact, or its views.</summary>
    private static bool LessonWritesOnItsScan(Lessons.Lesson lesson) => lesson.Steps.Any(s =>
        s.Done.Phrase is "made" or "painted" or "landmarks marked" or "bookmarks made" or "slice kept" or "own fact added" or "views set" or "slice by three points");

    /// <summary>What a lesson starts with: the scan it opens on, and the parts of the window it needs, open.</summary>
    private void PutInOrderFor(Lessons.Lesson lesson)
    {
        if (lesson.OpensOn == HelpTopics.WholeSkeleton)
        {
            if (!_mapOnShow) ShowWholeSkeleton();
        }
        else if (lesson.OpensOn != Lessons.OpensOnNothing && _specimenOnShow?.Id != lesson.OpensOn) SelectInList(lesson.OpensOn);
        foreach (string word in lesson.StartsWith)
            switch (word)
            {
                case "display": ResetDisplay(); break;
                case "right-edge": _rightDock.Collapsed = false; break;
                case "display-part": OpenRightPart(_displayPart); break;
                case "turning": OpenRightPart(_turningPart); break;
                case "measurements": OpenRightPart(_measuresPart); break;
                case "points": OpenRightPart(_marksPart); break;
                case "checklist": OpenRightPart(_checklistPart); break;
                case "facts": OpenRightPart(_factsPart); break;
                case "skeleton-panel": SetSkeletonShown(true); break;
                case "bookmarks-panel": SetBookmarksShown(true); break;
                case "study-panel": SetStudyShown(true); break;
                case "panels-folded":
                    _leftDock.Collapsed = true;
                    _rightDock.Collapsed = true;
                    break;
            }
        WindowChanged();
    }

    /// <summary>Open the right edge on one of its parts, brought into sight.</summary>
    private void OpenRightPart(Part part)
    {
        _rightDock.Collapsed = false;
        part.Open = true;
        BringIntoSight(part);
    }

    /// <summary>Scroll whatever holds a control so that it can be seen, once it has its place.</summary>
    private void BringIntoSight(Control control) => Callable.From(() => Callable.From(() =>
    {
        if (!IsInstanceValid(control) || !control.IsVisibleInTree()) return;
        foreach (ScrollContainer scroll in AncestorsOf(control, this).OfType<ScrollContainer>()) scroll.EnsureControlVisible(control);
    }).CallDeferred()).CallDeferred();

    /// <summary>Go to a step of the lesson; past the last one, to its end.</summary>
    private void LessonGoTo(int step)
    {
        if (_lesson is not { } lesson) return;
        if (step >= lesson.Steps.Count)
        {
            _lessonOver = true;
            _lessonsDone.Finish(lesson.Id);
            SaveLayout();
            _helpWindow?.Refresh();
            ShowLessonStep();
            return;
        }
        _lessonAt = System.Math.Max(0, step);
        _lessonOver = false;
        LessonStepBegins();
        ShowLessonStep();
    }

    /// <summary>‹ Back: the step before this one; from the lesson's end, the first step that was skipped, or the last step where none was.</summary>
    private void LessonGoBack()
    {
        if (_lesson is not { } lesson) return;
        if (!_lessonOver) LessonGoTo(_lessonAt - 1);
        else LessonGoTo(SkippedSteps(lesson) is { Count: > 0 } skipped ? skipped[0] : lesson.Steps.Count - 1);
    }

    /// <summary>The steps with something to do that have not been done, in this sitting or before the lesson was carried on.</summary>
    private List<int> SkippedSteps(Lessons.Lesson lesson) =>
        Enumerable.Range(0, lesson.Steps.Count).Where(i => !lesson.Steps[i].Done.IsReading && !_lessonStepsDone.Contains(i)).ToList();

    /// <summary>Leave the lesson: its card goes, and it is carried on from this step another time.</summary>
    private void LeaveLesson()
    {
        if (_lesson == null) return;
        _lesson = null;
        if (_lessonCard != null) _lessonCard.Visible = false;
        if (_lessonRing != null) _lessonRing.Target = null;
        SaveLayout();
        _helpWindow?.Refresh();
    }

    // ---- Each frame -------------------------------------------------------------------------

    /// <summary>Each frame a lesson is on: whether its step has been done, what is ringed, and the card in its place.</summary>
    private void PollTutorial(double delta)
    {
        // The hints at the foot of the view are not drawn while a card stands over them: half a line at each side of it says nothing.
        bool overHints = (_tutorialOffer is { Visible: true } || LessonOn) && _lessonMoved.Length() < 1f;
        if (_helpFold.Modulate.A > 0.5f == overHints) _helpFold.Modulate = overHints ? Colors.Transparent : Colors.White;
        if (_tutorialOffer is { Visible: true } offer) PlaceTutorialCard(offer);
        if (_lesson is not { } lesson || _lessonCard is not { } card) return;
        PlaceTutorialCard(card);
        if (_lessonOver) return;
        if (_lessonOpening)
        {
            // The scan it opens on is still being read: the lesson's step begins once it is there.
            bool there = lesson.OpensOn == Lessons.OpensOnNothing || (lesson.OpensOn == HelpTopics.WholeSkeleton ? _mapOnShow : _specimenOnShow?.Id == lesson.OpensOn && _subject != null) && !ScanIsLoading;
            if (!there) return;
            _lessonOpening = false;
            LessonStepBegins();
        }
        FollowLesson();
        _lessonLookAt -= delta;
        if (_lessonLookAt > 0) return;
        _lessonLookAt = 0.12;
        Lessons.Step step = lesson.Steps[_lessonAt];
        if (!_lessonTicked && !step.Done.IsReading && LessonStepIsDone(step.Done))
        {
            _lessonTicked = true;
            _lessonStepsDone.Add(_lessonAt);
            ShowLessonState();
        }
        _lessonRing!.Target = _lessonTicked || step.PointAt.Length == 0 ? null : LessonTarget(step.PointAt);
    }

    // ---- The card ---------------------------------------------------------------------------

    /// <summary>The tutorial's own layer, over the window and under its windows: the card can then be seen over the planner too.</summary>
    private CanvasLayer TutorialLayer()
    {
        if (_tutorialLayer != null) return _tutorialLayer;
        _tutorialLayer = new CanvasLayer { Name = "Tutorial", Layer = 5 };
        AddChild(_tutorialLayer);
        // The ring is over everything, the open menus and the app's own windows too: what it rings may be in one. It takes no clicks.
        CanvasLayer over = new() { Name = "TutorialRing", Layer = 1100 };
        AddChild(over);
        _lessonRing = new LessonRing();
        over.AddChild(_lessonRing);
        return _tutorialLayer;
    }

    private PanelContainer TutorialCard(string name, string tip)
    {
        PanelContainer card = new() { Name = name, Visible = false, MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = Bones.Ui.Tips.Text(tip) };
        StyleBoxFlat box = Look.Box(Look.Panel, 8, -1, Look.Accent);
        box.ContentMarginLeft = box.ContentMarginRight = 14;
        box.ContentMarginTop = 9;
        box.ContentMarginBottom = 11;
        box.ShadowColor = new Color(0f, 0f, 0f, 0.5f);
        box.ShadowSize = 8;
        card.AddThemeStyleboxOverride("panel", box);
        return card;
    }

    private static Label CardWords(string name, int size, Color? colour = null)
    {
        Label label = new() { Name = name, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(label, size);
        if (colour is { } c) label.AddThemeColorOverride("font_color", c);
        return label;
    }

    private void EnsureLessonCard()
    {
        if (_lessonCard != null) return;
        CanvasLayer layer = TutorialLayer();
        _lessonCard = TutorialCard("LessonCard", "A lesson of the tutorial. Drag it by its first line to another place; × leaves it, to be carried on another time (Help › Tutorial…)");
        VBoxContainer rows = new() { Name = "Rows", MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 5);
        _lessonCard.AddChild(rows);

        // Its first line: LESSON, the lesson's name and the step, then Back, Next and ×. Dragged, it moves the card.
        HBoxContainer first = new() { Name = "First", MouseFilter = Control.MouseFilterEnum.Pass, MouseDefaultCursorShape = Control.CursorShape.Move };
        first.AddThemeConstantOverride("separation", 9);
        _lessonCard.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                    _lessonDragging = press.Pressed && press.Position.Y < 46f;
                    break;
                case InputEventMouseMotion motion when _lessonDragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                    _lessonMoved += motion.Relative;
                    break;
            }
        };
        Label tag = new() { Name = "Tag", Text = "LESSON", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Look.FontSize(tag, 11);
        Look.MakeStrong(tag);
        tag.AddThemeColorOverride("font_color", Look.Window);
        tag.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 3));
        first.AddChild(tag);
        _lessonName = new Label { Name = "LessonName", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(_lessonName, 14);
        _lessonName.AddThemeColorOverride("font_color", Look.Quiet);
        first.AddChild(_lessonName);
        _lessonCount = new Label { Name = "LessonCount", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(_lessonCount, 13);
        _lessonCount.AddThemeColorOverride("font_color", Look.Quiet);
        first.AddChild(_lessonCount);
        _lessonBack = BannerButton("LessonBack", "‹ Back", "Back to the step before this one", LessonGoBack);
        first.AddChild(_lessonBack);
        _lessonNext = BannerButton("LessonNext", "Next ›", "On to the next step", () => LessonGoTo(_lessonAt + 1));
        first.AddChild(_lessonNext);
        _lessonClose = BannerButton("LessonClose", "×", "Leave the lesson. Help › Tutorial… carries it on from this step", LeaveLesson);
        first.AddChild(_lessonClose);
        rows.AddChild(first);

        _lessonStepTitle = CardWords("LessonStep", 17);
        Look.MakeStrong(_lessonStepTitle);
        rows.AddChild(_lessonStepTitle);
        _lessonWords = CardWords("LessonWords", 15);
        rows.AddChild(_lessonWords);

        // Its foot: whether the step is done, the help's topics on it, and at the lesson's end where to go next.
        HFlowContainer foot = new() { Name = "Foot", MouseFilter = Control.MouseFilterEnum.Ignore };
        foot.AddThemeConstantOverride("h_separation", 14);
        foot.AddThemeConstantOverride("v_separation", 4);
        _lessonState = new Label { Name = "LessonState", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(_lessonState, 14);
        foot.AddChild(_lessonState);
        _lessonOther = BannerButton("LessonOther", "Next lesson", "Go on to the next lesson", StartNextLesson);
        foot.AddChild(_lessonOther);
        _lessonAll = BannerButton("LessonAll", "All lessons…", "The tutorial's lessons, with those done ticked", () => { LeaveLesson(); OpenTutorial(); });
        foot.AddChild(_lessonAll);
        _lessonMore = new HFlowContainer { Name = "LessonMore", MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _lessonMore.AddThemeConstantOverride("h_separation", 10);
        foot.AddChild(_lessonMore);
        rows.AddChild(foot);
        layer.AddChild(_lessonCard);
    }

    private void ShowLessonStep()
    {
        if (_lesson is not { } lesson || _lessonCard == null) return;
        _lessonName.Text = lesson.Title;
        foreach (Node old in _lessonMore.GetChildren())
        {
            _lessonMore.RemoveChild(old);
            old.QueueFree();
        }
        if (_lessonOver)
        {
            List<string> order = Help.LessonOrder;
            int done = order.Count(_lessonsDone.IsDone);
            _lessonCount.Text = "";
            _lessonStepTitle.Text = "✓  Lesson done";
            int skipped = SkippedSteps(lesson).Count;
            _lessonWords.Text = (done >= order.Count ? $"That was the last: you have done all {order.Count} lessons. " : $"{done} of {order.Count} lessons done. ")
                + (skipped > 0 ? $"You skipped {skipped} {(skipped == 1 ? "step: ‹ Back goes to it" : "steps: ‹ Back goes to the first of them")}. " : "")
                + "Press F1 with the pointer on anything, at any time, to read about it.";
            string? next = NextLesson();
            _lessonOther.Visible = next != null;
            if (next != null) _lessonOther.Text = $"Next: {Help.Lesson(next)!.Title} ›";
            _lessonAll.Visible = true;
        }
        else
        {
            Lessons.Step step = lesson.Steps[_lessonAt];
            _lessonCount.Text = $"step {_lessonAt + 1} of {lesson.Steps.Count}";
            _lessonStepTitle.Text = step.Title;
            _lessonWords.Text = step.Text;
            _lessonOther.Visible = _lessonAll.Visible = false;
            foreach (string id in step.More)
            {
                if (Help.Topic(id) is not { } topic) continue;
                Godot.LinkButton link = new() { Name = "More_" + id.Replace('-', '_'), Text = "More: " + topic.Title, FocusMode = Control.FocusModeEnum.None, Underline = Godot.LinkButton.UnderlineMode.OnHover, TooltipText = Bones.Ui.Tips.Text("Read about it in the help: the lesson stays where it is") };
                Look.FontSize(link, 14);
                link.AddThemeColorOverride("font_color", Look.Accent);
                link.Pressed += () => OpenHelp(HelpWindow.TopicPage + id);
                _lessonMore.AddChild(link);
            }
            _lessonsDone.At(lesson.Id, _lessonAt, SkippedSteps(lesson));
        }
        ShowLessonState();
        // What is ringed is brought into sight as its step begins.
        if (!_lessonOver && lesson.Steps[_lessonAt].PointAt is { Length: > 0 } at && LessonTarget(at) is { } target) BringIntoSight(target);
        Callable.From(() => { if (_lessonCard != null) _lessonCard.ResetSize(); }).CallDeferred();
    }

    /// <summary>The step's tick, and what Next says.</summary>
    private void ShowLessonState()
    {
        if (_lesson is not { } lesson) return;
        bool reading = !_lessonOver && lesson.Steps[_lessonAt].Done.IsReading, last = _lessonAt == lesson.Steps.Count - 1;
        _lessonState.Text = _lessonOver ? "" : reading ? "" : _lessonTicked ? "✓  Done" : "○  To do";
        _lessonState.Visible = _lessonState.Text.Length > 0;
        _lessonState.AddThemeColorOverride("font_color", _lessonTicked ? Look.Good : Look.Dim);
        _lessonBack.Disabled = !_lessonOver && _lessonAt == 0;
        _lessonNext.Visible = !_lessonOver;
        bool ready = _lessonTicked || reading;
        _lessonNext.Text = ready ? (last ? "Finish ›" : "Next ›") : "Skip ›";
        _lessonNext.TooltipText = Bones.Ui.Tips.Text(ready ? (last ? "The end of the lesson" : "On to the next step") : "Go on without doing this step. ‹ Back comes back to it");
        if (ready) _lessonNext.AddThemeStyleboxOverride("normal", Look.Box(Look.Chosen, 5, 7, Look.Accent));
        else _lessonNext.RemoveThemeStyleboxOverride("normal");
    }

    /// <summary>The lesson after this one that is not done yet; after the last, the first not done; none when all are.</summary>
    private string? NextLesson()
    {
        List<string> order = Help.LessonOrder;
        int here = _lesson == null ? -1 : order.IndexOf(_lesson.Id);
        return order.Skip(here + 1).Concat(order.Take(here + 1)).FirstOrDefault(id => !_lessonsDone.IsDone(id));
    }

    private void StartNextLesson()
    {
        if (NextLesson() is { } next) Later(() => StartLesson(next, _lessonsDone.LeftAt(next)));
    }

    /// <summary>
    /// Keep a card of the tutorial at the foot of the model view, over the
    /// hints there; over a page that has the whole window (the planner, say),
    /// at its foot on the right. Dragged, it keeps the place it was given.
    /// </summary>
    private void PlaceTutorialCard(PanelContainer card)
    {
        Vector2 window = GetViewport().GetVisibleRect().Size;
        bool overView = _centreColumn.IsVisibleInTree() && _centreColumn.Size.X > 320f;
        Rect2 room = overView ? _centreColumn.GetGlobalRect() : new Rect2(window.X - 724f, 60f, 700f, window.Y - 76f);
        float width = Mathf.Min(room.Size.X, 760f);
        Vector2 size = new(width, Mathf.Max(card.GetCombinedMinimumSize().Y, 150f));
        if (!card.Size.IsEqualApprox(size)) card.Size = size;
        Vector2 at = new Vector2(room.Position.X + (room.Size.X - width) * 0.5f, room.End.Y - size.Y) + _lessonMoved;
        at = at.Clamp(Vector2.Zero, (window - size).Max(Vector2.Zero));
        if (!card.Position.IsEqualApprox(at)) card.Position = at;
    }

    // ---- What is ringed ---------------------------------------------------------------------

    /// <summary>
    /// The control a step points at, as the window stands: "Menu Display › Full
    /// screen" a line of the bar's menus (its title while the menu is shut),
    /// "Model › Mark › Point" of the model's menu (⋯ Model, then the line that
    /// leads on), "Display › Surface › Plain" an item of the right edge's parts
    /// (the part's heading while it is folded), "Rail › Study" a word of the
    /// rail, "Left panel" the panel open at the left edge, "#GyroBall" a
    /// control by its name, "#Preferences/Done" one by its name and what it is
    /// in. Nothing when it is not there.
    /// </summary>
    private Control? LessonTarget(string path)
    {
        if (path.StartsWith('#')) return NamedControl(path[1..]);
        string[] steps = path.Split('›').Select(s => s.Trim()).ToArray();
        if (steps.Length == 0) return null;
        if (steps[0].StartsWith("Menu "))
        {
            int menu = _bar.MenuNamed(steps[0][5..]);
            if (menu < 0) return null;
            return _bar.OpenMenu != menu ? _bar.TitleButton(menu) : LineWith(menu, steps, 1);
        }
        if (steps[0] == "Model")
        {
            if (_bar.OpenMenu != MenuModel) return _modelMenuButton!.IsVisibleInTree() ? _modelMenuButton : null;
            return LineWith(MenuModel, steps, 1);
        }
        if (steps[0] == "Rail") return steps.Length > 1 ? EveryNodeUnder(_leftRail).OfType<Control>().FirstOrDefault(c => c.Name == steps[1] && c.IsVisibleInTree()) : null;
        if (steps[0] == "Left panel") return _leftDock.IsVisibleInTree() ? _leftDock : null;
        Part? part = RightPartCalled(steps[0]);
        if (part == null) return null;
        if (_rightDock.Collapsed) return _rightDock;
        if (!part.Open || steps.Length == 1) return part.Heading;
        // The rows are named without spaces in the window's own names ("Colour map" is ColourMap).
        string wanted = steps[^1], row = steps.Length > 2 ? steps[1].Replace(" ", "") : "";
        foreach ((_, string name, BaseButton button) in PanelItems())
        {
            string[] of = name.Split('›').Select(s => s.Trim()).ToArray();
            if (of[0] != part.Title || !of[^1].StartsWith(wanted) || (row.Length > 0 && (of.Length < 3 || of[1] != row))) continue;
            return button;
        }
        // A button of the part's own heading: +, ⤢.
        return EveryNodeUnder(part).OfType<Button>().FirstOrDefault(b => b.Text == wanted && b.IsVisibleInTree());
    }

    /// <summary>The line of an open menu a path goes by; in a menu opened beside it, the line that comes after.</summary>
    private Control? LineWith(int menu, string[] steps, int from)
    {
        if (from >= steps.Length) return null;
        if (_bar.LinesOf(menu).FirstOrDefault(l => l.Text.StartsWith(steps[from])) is not { } line) return null;
        if (line.Kind == LineKind.Sub && _bar.OpenSubMenu == line.SubMenu && from + 1 < steps.Length) return LineWith(line.SubMenu, steps, from + 1);
        if (line.Kind == LineKind.Choices) return line.Choices.Select(c => _bar.ChoiceButton(menu, c.Id)).FirstOrDefault(b => b != null);
        return _bar.LineButton(menu, line.Id);
    }

    /// <summary>
    /// A control by its name, wherever it is to be seen: in the window, or in a
    /// window of the app's own. Where a name is used more than once, what it is
    /// in goes before it: "Preferences/Done", "ViewPanels/Link" (a control's
    /// name, or a window's title).
    /// </summary>
    private Control? NamedControl(string path)
    {
        string[] names = path.Split('/');
        return EveryNodeUnder(this).OfType<Control>().FirstOrDefault(c => c.Name == names[^1] && c.IsVisibleInTree()
            && names[..^1].All(of => AncestorsOf(c, this).Any(a => a.Name == of || a is Window { } w && w.Title.StartsWith(of, System.StringComparison.OrdinalIgnoreCase))));
    }

    // ---- Offered once, at the first start ---------------------------------------------------

    /// <summary>The first time Bones is started on a computer: a small card offers the tutorial. It never comes back by itself.</summary>
    private void OfferTutorial()
    {
        if (_tutorialOffered || Help.Lessons.Count == 0) return;
        _tutorialOffered = true;
        SaveLayout();
        ShowTutorialOffer();
    }

    private void ShowTutorialOffer()
    {
        if (_tutorialOffer == null)
        {
            _tutorialOffer = TutorialCard("TutorialOffer", "The tutorial, offered once. Help › Tutorial… has it at any time");
            VBoxContainer rows = new() { Name = "Rows", MouseFilter = Control.MouseFilterEnum.Ignore };
            rows.AddThemeConstantOverride("separation", 7);
            _tutorialOffer.AddChild(rows);
            Label title = CardWords("OfferTitle", 19);
            title.Text = "New to Bones?";
            Look.MakeStrong(title);
            rows.AddChild(title);
            Label words = CardWords("OfferWords", 15);
            words.Text = $"The tutorial shows you round in {Help.Lessons.Count} short lessons, done here on the scans. Each step ticks itself as you do it. The first takes about {Help.Lesson(Help.LessonOrder[0])?.Minutes ?? 5} minutes, and you can stop at any point.";
            rows.AddChild(words);
            HFlowContainer buttons = new() { Name = "OfferButtons", MouseFilter = Control.MouseFilterEnum.Ignore };
            buttons.AddThemeConstantOverride("h_separation", 10);
            Button start = BannerButton("OfferStart", "Start the tutorial", "Begin with the first lesson", () => Later(() => StartLesson(Help.LessonOrder[0])));
            start.AddThemeStyleboxOverride("normal", Look.Box(Look.Chosen, 5, 8, Look.Accent));
            Look.FontSize(start, 15);
            buttons.AddChild(start);
            Button notNow = BannerButton("OfferNotNow", "Not now", "Close this. The tutorial stays in Help › Tutorial…", CloseTutorialOffer);
            Look.FontSize(notNow, 15);
            buttons.AddChild(notNow);
            Label where = new() { Name = "OfferWhere", Text = "Help › Tutorial… has it whenever you want it.", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            Look.FontSize(where, 13);
            where.AddThemeColorOverride("font_color", Look.Quiet);
            buttons.AddChild(where);
            rows.AddChild(buttons);
            TutorialLayer().AddChild(_tutorialOffer);
        }
        _tutorialOffer.Visible = true;
        PlaceTutorialCard(_tutorialOffer);
    }

    private void CloseTutorialOffer()
    {
        if (_tutorialOffer != null) _tutorialOffer.Visible = false;
    }

    // ---- Kept with the layout ---------------------------------------------------------------

    /// <summary>How far the person has come, for the Help menu's line.</summary>
    private string TutorialWords()
    {
        List<string> order = Help.LessonOrder;
        int done = order.Count(_lessonsDone.IsDone);
        return done == 0 ? $"{order.Count} lessons, in any order" : done >= order.Count ? $"You have done all {order.Count} lessons" : $"You have done {done} of {order.Count}";
    }

    /// <summary>Preferences › Start the tutorial afresh: every lesson counts as not done.</summary>
    private void ForgetTutorial()
    {
        _lessonsDone.Forget();
        SaveLayout();
        _helpWindow?.Refresh();
        Notice("Every lesson of the tutorial is unticked. Help › Tutorial… starts it.");
    }

    private void SaveTutorial(ConfigFile file)
    {
        (string done, string left) = _lessonsDone.Kept();
        file.SetValue("tutorial", "offered", _tutorialOffered);
        file.SetValue("tutorial", "done", done);
        file.SetValue("tutorial", "left", left);
    }

    private void ReadTutorial(ConfigFile file)
    {
        _tutorialOffered = file.GetValue("tutorial", "offered", false).AsBool();
        _lessonsDone = LessonProgress.From(file.GetValue("tutorial", "done", "").AsString(), file.GetValue("tutorial", "left", "").AsString());
    }
}

/// <summary>
/// The ring round what a lesson's step points at: drawn over the window,
/// following the control wherever it goes, and letting every click through.
/// </summary>
public partial class LessonRing : Control
{
    /// <summary>What is ringed, or nothing.</summary>
    public Control? Target { get; set; }
    private double _time;

    public LessonRing()
    {
        Name = "LessonRing";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Where the ring is drawn now, in the window; nothing while there is nothing to ring.</summary>
    public Rect2? Ringed()
    {
        if (Target is not { } target || !IsInstanceValid(target) || !target.IsVisibleInTree()) return null;
        Rect2 rect = target.GetGlobalRect();
        // A control in one of the app's own windows is ringed where that window stands.
        if (target.GetWindow() is { } window && window != GetWindow()) rect.Position += window.Position;
        // Within what it is scrolled in, so that a ring is not drawn round what cannot be seen.
        for (Node? at = target.GetParent(); at is Control above; at = above.GetParent())
            if (above is ScrollContainer) rect = rect.Intersection(above.GetGlobalRect());
        return rect.Size.X < 2f || rect.Size.Y < 2f ? null : rect.Grow(3f);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Ringed() is not { } rect) return;
        float pulse = 0.5f + 0.5f * Mathf.Sin((float)_time * 4.2f);
        StyleBoxFlat glow = Look.Box(new Color(0f, 0f, 0f, 0f), 8, 0, Look.Accent with { A = 0.16f + 0.18f * pulse }, 5);
        glow.DrawCenter = false;
        DrawStyleBox(glow, rect.Grow(3f));
        StyleBoxFlat ring = Look.Box(new Color(0f, 0f, 0f, 0f), 6, 0, Look.Accent with { A = 0.75f + 0.25f * pulse }, 2);
        ring.DrawCenter = false;
        DrawStyleBox(ring, rect);
    }
}
