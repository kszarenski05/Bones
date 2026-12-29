// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Bones.Core;
using Godot;

namespace Bones.Ui;

/// <summary>Everything the help holds, as read once: its topics and the tutorial's lessons, each in its groups, and what was wrong with any file.</summary>
public sealed class HelpBook
{
    public List<HelpContents.Group> TopicGroups = new(), LessonGroups = new();
    public List<HelpTopics.Topic> Topics = new();
    public List<Lessons.Lesson> Lessons = new();
    public List<string> Problems = new();

    public HelpTopics.Topic? Topic(string id) => Topics.FirstOrDefault(t => t.Id == id);
    public Lessons.Lesson? Lesson(string id) => Lessons.FirstOrDefault(l => l.Id == id);
    /// <summary>The lessons' ids, in the order they are listed.</summary>
    public List<string> LessonOrder => LessonGroups.SelectMany(g => g.Ids).ToList();
}

/// <summary>
/// The help window (page M11, agreed on 2026-12-27): the contents and a
/// search box on the left, the page on the right with its pictures beside
/// it, Back and Forward. It lists the help's topics and, beside them, the
/// tutorial's lessons, each with a button that starts it. It does not stop
/// the window behind it from being used, keeps its place when closed, and
/// works with no network: everything in it ships with the app.
/// </summary>
public partial class HelpWindow : Window
{
    /// <summary>A page of the help: "topic:turning", "lesson:first-look", or <see cref="TutorialPage"/>.</summary>
    public const string TopicPage = "topic:", LessonPage = "lesson:", TutorialPage = "tutorial";

    /// <summary>What the help holds.</summary>
    public HelpBook Book { get; }
    /// <summary>A lesson's button was pressed: start it, from the step given.</summary>
    public event Action<string, int>? LessonWanted;
    /// <summary>How far the person has come in the tutorial.</summary>
    public Func<LessonProgress> Progress { get; set; } = () => new LessonProgress();
    /// <summary>A picture of the help by its file's name, or nothing while it has not been made.</summary>
    public Func<string, Texture2D?> PictureOf { get; set; } = _ => null;
    /// <summary>The credit of the scan a picture is of, in a line.</summary>
    public Func<string, string> CreditOf { get; set; } = _ => "";

    /// <summary>The page on show.</summary>
    public string Page { get; private set; } = "";

    private readonly List<(string Page, int Scroll)> _back = new(), _forward = new();
    private readonly Dictionary<string, Button> _entries = new();
    private LineEdit _search = null!;
    private Button _backButton = null!, _forwardButton = null!, _close = null!;
    private ChoiceRow _which = null!;
    private VBoxContainer _contents = null!, _page = null!;
    private ScrollContainer _contentsScroll = null!, _pageScroll = null!;
    private Control? _large;
    private bool _dragging;
    private List<string> _found = new();

    public HelpWindow() : this(new HelpBook()) { }

    public HelpWindow(HelpBook book)
    {
        Book = book;
        Name = "HelpWindow";
        Title = "Help";
        Visible = false;
        Transient = true;
        Exclusive = false;
        Borderless = true;
        Unresizable = false;
        WrapControls = false;
        MinSize = new Vector2I(Look.Px(760), Look.Px(460));
        CloseRequested += Hide;
        WindowInput += Heard;
        Build();
        SizeChanged += FitPage;
    }

    // ---- Building ------------------------------------------------------------------------------

    private static MarginContainer Padded(Control inside, int left, int top, int right, int bottom)
    {
        MarginContainer margin = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", left);
        margin.AddThemeConstantOverride("margin_top", top);
        margin.AddThemeConstantOverride("margin_right", right);
        margin.AddThemeConstantOverride("margin_bottom", bottom);
        margin.AddChild(inside);
        return margin;
    }

    private static ColorRect Rule(bool vertical = false) =>
        new() { Color = Look.Line, CustomMinimumSize = vertical ? new Vector2(1f, 0f) : new Vector2(0f, 1f), MouseFilter = Control.MouseFilterEnum.Ignore };

    private void Build()
    {
        Panel backing = new() { Name = "Backing" };
        backing.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 10, 0, Look.FieldLine));
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backing);
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 0);
        column.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(column);

        // The heading: Help, the search box, Back and Forward, and ×; dragged, it moves the window.
        PanelContainer heading = new() { Name = "Heading", MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Move };
        heading.AddThemeStyleboxOverride("panel", Look.Nothing(16, 9, 10, 9));
        heading.TooltipText = Bones.Ui.Tips.Text("The help: every part of Bones, topic by topic, and the tutorial's lessons. Drag here to move the window; what is behind it can still be used");
        heading.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                    _dragging = press.Pressed;
                    break;
                case InputEventMouseMotion motion when _dragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                    Position += new Vector2I(Mathf.RoundToInt(motion.Relative.X), Mathf.RoundToInt(motion.Relative.Y));
                    break;
            }
        };
        column.AddChild(heading);
        HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        heading.AddChild(row);
        Label title = new() { Name = "Title", Text = "Help", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(title, 17);
        Look.MakeStrong(title);
        row.AddChild(title);
        _search = new LineEdit
        {
            Name = "Search", PlaceholderText = "Search the help", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(Look.Px(300), 0f),
            TooltipText = Bones.Ui.Tips.Text("Type a word or two: the topics and lessons that hold them all are listed on the left, those with them in the title first. Enter opens the first; Escape empties the box"),
        };
        Look.FontSize(_search, 15);
        _search.TextChanged += _ => FillContents();
        _search.TextSubmitted += _ => OpenFirstFound();
        row.AddChild(_search);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _backButton = HeadingButton("Back", "← Back", "Back to the page before this one (Alt+Left)", GoBack);
        row.AddChild(_backButton);
        _forwardButton = HeadingButton("Forward", "Forward →", "Forward again to the page you came back from (Alt+Right)", GoForward);
        row.AddChild(_forwardButton);
        _close = HeadingButton("Close", "×", "Close the help (Escape). It opens again on this page", Hide);
        _close.CustomMinimumSize = new Vector2(34f, 30f);
        row.AddChild(_close);
        column.AddChild(Rule());

        // The contents on the left, the page on the right.
        HBoxContainer body = new() { Name = "Body", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 0);
        column.AddChild(body);
        VBoxContainer left = new() { Name = "Left", CustomMinimumSize = new Vector2(ContentsWidth, 0f) };
        left.AddThemeConstantOverride("separation", 0);
        body.AddChild(left);
        _which = new ChoiceRow { Name = "Which", Fill = true };
        _which.Make(new[]
        {
            ("Topics", "The help's topics: what each part of Bones is, what it can show you, when and how to use it"),
            ("Tutorial", "The tutorial: short lessons done in Bones itself, each step ticked as you do it"),
        }, 0);
        _which.Chosen += which =>
        {
            FillContents();
            if (which == 1 && !Page.StartsWith(LessonPage)) Go(TutorialPage);
        };
        left.AddChild(Padded(_which, 12, 10, 12, 4));
        _contentsScroll = new ScrollContainer { Name = "Contents", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        left.AddChild(_contentsScroll);
        _contents = new VBoxContainer { Name = "Entries", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _contents.AddThemeConstantOverride("separation", 1);
        MarginContainer contentsMargin = Padded(_contents, 8, 2, 8, 12);
        contentsMargin.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _contentsScroll.AddChild(contentsMargin);
        body.AddChild(Rule(vertical: true));
        _pageScroll = new ScrollContainer { Name = "Page", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(_pageScroll);
        _page = new VBoxContainer { Name = "Words", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _page.AddThemeConstantOverride("separation", 0);
        MarginContainer pageMargin = Padded(_page, 26, 16, 24, 24);
        pageMargin.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _pageScroll.AddChild(pageMargin);
    }

    private static Button HeadingButton(string name, string words, string tip, Action pressed)
    {
        Button button = new() { Name = name, Text = words, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip), CustomMinimumSize = new Vector2(0f, 30f) };
        Look.FontSize(button, 14);
        button.Pressed += pressed;
        return button;
    }

    // ---- Opening it, and going from page to page ----------------------------------------------

    /// <summary>Open the help at a page; with none, at the page last on show (the first time, its first topic).</summary>
    public void Open(string page = "")
    {
        if (page.Length > 0 && Knows(page)) Go(page);
        else if (Page.Length == 0) Go(FirstPage());
        else ShowPage(keepScroll: true);
        if (Visible)
        {
            GrabFocus();
            return;
        }
        Vector2 room = GetParent()?.GetViewport()?.GetVisibleRect().Size ?? new Vector2(1600f, 900f);
        Vector2I size = new(Mathf.Min(Look.Px(1120), Mathf.RoundToInt(room.X) - 40), Mathf.Min(Look.Px(800), Mathf.RoundToInt(room.Y) - 60));
        if (Size.X < MinSize.X + 1 || Size.Y < MinSize.Y + 1 || !_placed) PopupCentered(size);
        else Popup();
        _placed = true;
    }

    private bool _placed;

    private string FirstPage() => Book.TopicGroups.SelectMany(g => g.Ids).FirstOrDefault() is { } first ? TopicPage + first : TutorialPage;

    /// <summary>Whether there is a page by this name.</summary>
    public bool Knows(string page) =>
        page == TutorialPage || (page.StartsWith(TopicPage) && Book.Topic(page[TopicPage.Length..]) != null) || (page.StartsWith(LessonPage) && Book.Lesson(page[LessonPage.Length..]) != null);

    /// <summary>Go to a page, keeping the one on show to come back to.</summary>
    public void Go(string page)
    {
        if (!Knows(page) || page == Page) return;
        if (Page.Length > 0) _back.Add((Page, _pageScroll.ScrollVertical));
        _forward.Clear();
        Page = page;
        ShowPage();
    }

    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;

    public void GoBack() => Step(_back, _forward);
    public void GoForward() => Step(_forward, _back);

    private void Step(List<(string Page, int Scroll)> from, List<(string Page, int Scroll)> to)
    {
        if (from.Count == 0) return;
        to.Add((Page, _pageScroll.ScrollVertical));
        (string page, int scroll) = from[^1];
        from.RemoveAt(from.Count - 1);
        Page = page;
        ShowPage();
        // Once the page has its height, back to where it had been read to.
        Callable.From(() => Callable.From(() => { if (Page == page) _pageScroll.ScrollVertical = scroll; }).CallDeferred()).CallDeferred();
    }

    private void Heard(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Xbutton1 }:
                GoBack();
                SetInputAsHandled();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Xbutton2 }:
                GoForward();
                SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true } key:
                if (KeyHeard(key)) SetInputAsHandled();
                break;
        }
    }

    private bool KeyHeard(InputEventKey key)
    {
        bool typing = _search.HasFocus();
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_large != null) CloseLarge();
                else if (typing && _search.Text.Length > 0)
                {
                    _search.Text = "";
                    FillContents();
                }
                else Hide();
                return true;
            case Key.Left when key.AltPressed: GoBack(); return true;
            case Key.Right when key.AltPressed: GoForward(); return true;
            case Key.F when key.IsCommandOrControlPressed():
                _search.GrabFocus();
                _search.SelectAll();
                return true;
            case Key.Pagedown: _pageScroll.ScrollVertical += Mathf.RoundToInt(_pageScroll.Size.Y * 0.9f); return true;
            case Key.Pageup: _pageScroll.ScrollVertical -= Mathf.RoundToInt(_pageScroll.Size.Y * 0.9f); return true;
            case Key.Down: _pageScroll.ScrollVertical += 60; return true;
            case Key.Up: _pageScroll.ScrollVertical -= 60; return true;
            case Key.Home when !typing: _pageScroll.ScrollVertical = 0; return true;
            case Key.End when !typing: _pageScroll.ScrollVertical = int.MaxValue; return true;
        }
        return false;
    }

    // ---- The contents --------------------------------------------------------------------------

    /// <summary>The words searched for now.</summary>
    public string Searched => _search.Text.Trim();

    /// <summary>For tests, and for whatever opens the help on a search: type in the box.</summary>
    public void Search(string words)
    {
        _search.Text = words;
        FillContents();
    }

    /// <summary>The pages a search found, in the order listed.</summary>
    public IReadOnlyList<string> Found => _found;
    /// <summary>The pages listed on the left now, in order.</summary>
    public IReadOnlyList<string> Listed => _entries.Keys.ToList();
    /// <summary>Whether the left lists the tutorial's lessons (or the topics).</summary>
    public bool ListsLessons => _which.On == 1;

    private void OpenFirstFound()
    {
        if (_found.Count > 0) Go(_found[0]);
    }

    private void FillContents()
    {
        foreach (Node old in _contents.GetChildren())
        {
            _contents.RemoveChild(old);
            old.QueueFree();
        }
        _entries.Clear();
        _found = new List<string>();
        string words = Searched;
        if (words.Length > 0)
        {
            List<HelpTopics.Topic> topics = HelpTopics.Search(Book.Topics, words);
            List<Lessons.Lesson> lessons = LessonsWith(words);
            if (topics.Count > 0) GroupHeading("Topics");
            foreach (HelpTopics.Topic topic in topics) Entry(TopicPage + topic.Id, topic.Title, topic.FoundIn.Length > 0 ? "Found in: " + topic.FoundIn : topic.Title);
            if (lessons.Count > 0) GroupHeading("Lessons");
            foreach (Lessons.Lesson lesson in lessons) LessonEntry(lesson);
            _found = _entries.Keys.ToList();
            if (_found.Count == 0) _contents.AddChild(Words($"Nothing in the help holds “{words}”. Try one word, or a shorter one.", 14, Look.Quiet));
        }
        else if (ListsLessons)
        {
            Entry(TutorialPage, "The tutorial", "Every lesson, in order, with how far you have come");
            foreach (HelpContents.Group group in Book.LessonGroups)
            {
                GroupHeading(group.Title);
                foreach (string id in group.Ids)
                    if (Book.Lesson(id) is { } lesson) LessonEntry(lesson);
            }
        }
        else
        {
            foreach (HelpContents.Group group in Book.TopicGroups)
            {
                GroupHeading(group.Title);
                foreach (string id in group.Ids)
                    if (Book.Topic(id) is { } topic) Entry(TopicPage + id, topic.Title, topic.FoundIn.Length > 0 ? "Found in: " + topic.FoundIn : topic.Title);
            }
        }
        LightEntry();
    }

    /// <summary>The lessons that hold every word searched for, those with them in the title first.</summary>
    private List<Lessons.Lesson> LessonsWith(string words)
    {
        string[] wanted = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Has(string text) => wanted.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        List<string> order = Book.LessonOrder;
        return Book.Lessons.Where(l => Has(l.Text)).OrderByDescending(l => Has(l.Title)).ThenBy(l => order.IndexOf(l.Id)).ToList();
    }

    private void GroupHeading(string words)
    {
        Label heading = new() { Text = words.ToUpperInvariant(), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(heading, 12);
        Look.MakeStrong(heading);
        heading.AddThemeColorOverride("font_color", Look.Dim);
        _contents.AddChild(Padded(heading, 8, 9, 4, 2));
    }

    private void LessonEntry(Lessons.Lesson lesson)
    {
        LessonProgress progress = Progress();
        string mark = progress.IsDone(lesson.Id) ? "✓  " : "";
        Entry(LessonPage + lesson.Id, mark + lesson.Title, $"{lesson.YouWill} ({MinutesWords(lesson)})" + (progress.IsDone(lesson.Id) ? ". Done" : progress.IsBegun(lesson.Id) ? $". Left at step {progress.LeftAt(lesson.Id) + 1}" : ""));
    }

    private void Entry(string page, string words, string tip)
    {
        Button button = new()
        {
            Name = "Entry_" + page.Replace(':', '_').Replace('-', '_'), Text = words, Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(0f, 27f), TooltipText = Bones.Ui.Tips.Text(tip),
        };
        Look.FontSize(button, 14);
        button.Pressed += () => Go(page);
        _contents.AddChild(button);
        _entries[page] = button;
    }

    /// <summary>The entry of the page on show lit, and brought into sight.</summary>
    private void LightEntry()
    {
        foreach ((string page, Button button) in _entries)
        {
            bool on = page == Page;
            button.AddThemeStyleboxOverride("normal", on ? Look.Box(Look.Selected, 5, 6) : Look.Nothing(16, 3, 6, 3));
            button.AddThemeStyleboxOverride("hover", Look.Box(on ? Look.Selected : Look.Hover, 5, 6));
            button.AddThemeStyleboxOverride("pressed", Look.Box(Look.Selected, 5, 6));
            foreach (string state in new[] { "normal", "hover", "pressed" })
                if (button.GetThemeStylebox(state) is StyleBoxFlat box) box.ContentMarginLeft = 16;
            button.AddThemeColorOverride("font_color", on ? Look.Text : Look.Quiet);
        }
        if (_entries.GetValueOrDefault(Page) is { } lit)
            Callable.From(() => { if (IsInstanceValid(lit) && lit.IsInsideTree() && _contentsScroll.IsVisibleInTree()) _contentsScroll.EnsureControlVisible(lit); }).CallDeferred();
    }

    // ---- The page ------------------------------------------------------------------------------

    /// <summary>The page is out of step with what it shows (a lesson was done, say): fill it again, keeping its place.</summary>
    public void Refresh()
    {
        if (Page.Length > 0) ShowPage(keepScroll: true);
    }

    private void ShowPage(bool keepScroll = false)
    {
        CloseLarge();
        _roomShown = PageRoom;
        int scroll = _pageScroll.ScrollVertical;
        foreach (Node old in _page.GetChildren())
        {
            _page.RemoveChild(old);
            old.QueueFree();
        }
        if (Searched.Length == 0) _which.On = Page == TutorialPage || Page.StartsWith(LessonPage) ? 1 : 0;
        if (Page.StartsWith(TopicPage) && Book.Topic(Page[TopicPage.Length..]) is { } topic) TopicWords(topic);
        else if (Page.StartsWith(LessonPage) && Book.Lesson(Page[LessonPage.Length..]) is { } lesson) LessonWords(lesson);
        else TutorialWords();
        _backButton.Disabled = !CanGoBack;
        _forwardButton.Disabled = !CanGoForward;
        FillContents();
        if (!keepScroll) _pageScroll.ScrollVertical = 0;
        else Callable.From(() => _pageScroll.ScrollVertical = scroll).CallDeferred();
    }

    /// <summary>The order a topic's parts are read in on its page (page M11): how to use it comes before when, and why.</summary>
    public static readonly string[] PartsAsShown =
    {
        "What it is", "What it can show you", "How to use it", "When to use it, and why", "Reading the result", "Limits and cautions",
    };

    /// <summary>A picture of something wide (the whole window, the planner, a strip over the view) goes across the page: beside the words it could not be read.</summary>
    private static bool GoesAcross(Texture2D image) => image.GetWidth() >= 900 || (image.GetWidth() >= 400 && image.GetWidth() > image.GetHeight() * 2.4f);

    /// <summary>The contents' column, as wide as the longest of its titles.</summary>
    private static int ContentsWidth => Look.Px(312);

    /// <summary>How wide what is on the page can be, as the window stands: what the contents, the margins and the scroll bar leave.</summary>
    private int PageRoom => Mathf.Max(Look.Px(300), Size.X - ContentsWidth - 62);

    /// <summary>The room the page on show was laid out in.</summary>
    private int _roomShown;

    /// <summary>Made wider or narrower: the pictures take their new sizes.</summary>
    private void FitPage()
    {
        if (Page.Length > 0 && Mathf.Abs(PageRoom - _roomShown) > 12) ShowPage(keepScroll: true);
    }

    private void TopicWords(HelpTopics.Topic topic)
    {
        Heading(topic.Title, 25);
        _page.AddChild(Gap(4));
        _page.AddChild(Words("Found in: " + topic.FoundIn, 14, Look.Quiet));
        _page.AddChild(Gap(6));
        List<(HelpTopics.Picture Picture, Texture2D Image)> pictures = topic.Pictures.Select(p => (p, PictureOf(p.FileName))).Where(p => p.Item2 != null).Select(p => (p.p, p.Item2!)).ToList();
        // The rest stand beside the words, one under another; in a narrow window there is no room beside them, and all go across.
        int room = PageRoom;
        bool narrow = room < Look.Px(560);
        List<(HelpTopics.Picture Picture, Texture2D Image)> across = pictures.Where(p => narrow || GoesAcross(p.Image)).ToList(), by = pictures.Except(across).ToList();
        VBoxContainer Column(string name)
        {
            VBoxContainer column = new() { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            column.AddThemeConstantOverride("separation", 0);
            return column;
        }
        VBoxContainer Beside(string name)
        {
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 28);
            _page.AddChild(row);
            VBoxContainer column = Column(name);
            row.AddChild(column);
            int wide = Mathf.Min(Look.Px(350), room / 2);
            VBoxContainer beside = new() { Name = "Pictures", CustomMinimumSize = new Vector2(wide, 0f), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
            beside.AddThemeConstantOverride("separation", 14);
            foreach ((HelpTopics.Picture picture, Texture2D image) in by) beside.AddChild(Picture(picture, image, wide - 6, Look.Px(430)));
            row.AddChild(Padded(beside, 0, 10, 0, 0));
            return column;
        }
        VBoxContainer words;
        if (by.Count > 0 && across.Count == 0) words = Beside("Topic");
        else _page.AddChild(words = Column("Topic"));
        foreach (string part in PartsAsShown)
        {
            List<string> lines = topic.LinesOf(part);
            SubHeading(words, part);
            Body(words, lines);
            if (part != "What it can show you" || across.Count == 0) continue;
            foreach ((HelpTopics.Picture picture, Texture2D image) in across)
            {
                words.AddChild(Gap(8));
                words.AddChild(Picture(picture, image, room - 6, Look.Px(520)));
            }
            // What goes across is behind: the words go on with the others beside them.
            if (by.Count > 0) words = Beside("TopicRest");
        }
        List<Lessons.Lesson> practised = Bones.Core.Lessons.LessonsOn(Book.Lessons, topic.Id);
        List<string> order = Book.LessonOrder;
        if (practised.Count > 0) Links("Practise it", practised.OrderBy(l => order.IndexOf(l.Id)).Take(4).Select(l => (l.Title, LessonPage + l.Id, l.YouWill)));
        if (topic.Related.Count > 0) Links("Related", topic.Related.Select(r => (r.Title, TopicPage + r.Id, "Go to this topic")));
    }

    private void LessonWords(Lessons.Lesson lesson)
    {
        LessonProgress progress = Progress();
        bool done = progress.IsDone(lesson.Id), begun = progress.IsBegun(lesson.Id) && progress.LeftAt(lesson.Id) > 0;
        Heading(lesson.Title, 25);
        _page.AddChild(Gap(4));
        _page.AddChild(Words($"A lesson of the tutorial · {MinutesWords(lesson)} · {lesson.Steps.Count} steps" + (done ? " · done" : begun ? $" · left at step {progress.LeftAt(lesson.Id) + 1}" : ""), 14, Look.Quiet));
        _page.AddChild(Gap(8));
        _page.AddChild(Words("You will " + lesson.YouWill, 15));
        _page.AddChild(Gap(10));
        HBoxContainer buttons = new();
        buttons.AddThemeConstantOverride("separation", 10);
        if (begun) buttons.AddChild(StartButton("CarryOn", $"Carry on from step {progress.LeftAt(lesson.Id) + 1}", "Go on with this lesson where you left it: the help closes, and the lesson's card opens at the foot of the view", lesson.Id, progress.LeftAt(lesson.Id), strong: true));
        buttons.AddChild(StartButton("StartLesson", done || begun ? "Start it again" : "Start this lesson", "Do this lesson in Bones: the help closes, and the lesson's card opens at the foot of the view. Each step ticks itself when you have done it", lesson.Id, 0, strong: !begun));
        _page.AddChild(buttons);
        _page.AddChild(Gap(8));
        for (int i = 0; i < lesson.Steps.Count; i++)
        {
            Lessons.Step step = lesson.Steps[i];
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 10);
            Label number = new() { Text = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".", CustomMinimumSize = new Vector2(Look.Px(26), 0f), HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
            Look.FontSize(number, 15);
            Look.MakeStrong(number);
            number.AddThemeColorOverride("font_color", Look.Accent);
            row.AddChild(number);
            VBoxContainer words = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            words.AddThemeConstantOverride("separation", 3);
            Label title = Words(step.Title, 15);
            Look.MakeStrong(title);
            words.AddChild(title);
            foreach (string line in step.Lines) words.AddChild(Rich(line));
            row.AddChild(words);
            _page.AddChild(Padded(row, 0, 6, 0, 6));
        }
        List<string> topics = lesson.Steps.SelectMany(s => s.More).Distinct().ToList();
        if (topics.Count > 0) Links("The help on it", topics.Where(id => Book.Topic(id) != null).Select(id => (Book.Topic(id)!.Title, TopicPage + id, "Go to this topic")));
    }

    private void TutorialWords()
    {
        LessonProgress progress = Progress();
        List<string> order = Book.LessonOrder;
        int done = order.Count(progress.IsDone);
        Heading("The tutorial", 25);
        _page.AddChild(Gap(6));
        _page.AddChild(Words("Short lessons done in Bones itself, on the scans. Each step says what to do and ticks itself when you have done it. Take them in order, or start with any one; leave a lesson whenever you like, and carry on where you left it. "
            + "A lesson tells you what it changes, and shows you how to put it back.", 15));
        _page.AddChild(Gap(10));
        HBoxContainer row = new();
        row.AddThemeConstantOverride("separation", 14);
        if (progress.NextOf(order) is { } next && Book.Lesson(next) is { } lesson)
        {
            int at = progress.LeftAt(next);
            row.AddChild(StartButton("Next", done == 0 && at == 0 ? "Start the tutorial" : (at > 0 ? "Carry on: " : "Next: ") + lesson.Title, lesson.YouWill, next, at, strong: true));
        }
        Label count = Words(done == 0 ? $"{order.Count} lessons" : done == order.Count ? $"All {order.Count} lessons done" : $"{done} of {order.Count} lessons done", 14, Look.Quiet);
        count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(count);
        _page.AddChild(row);
        foreach (HelpContents.Group group in Book.LessonGroups)
        {
            SubHeading(_page, group.Title);
            foreach (string id in group.Ids)
            {
                if (Book.Lesson(id) is not { } one) continue;
                bool isDone = progress.IsDone(id);
                int at = progress.LeftAt(id);
                HBoxContainer line = new() { Name = "Lesson_" + id.Replace('-', '_') };
                line.AddThemeConstantOverride("separation", 10);
                Label tick = new() { Text = isDone ? "✓" : "○", CustomMinimumSize = new Vector2(Look.Px(20), 0f), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Look.FontSize(tick, 15);
                tick.AddThemeColorOverride("font_color", isDone ? Look.Good : Look.Dim);
                line.AddChild(tick);
                VBoxContainer words = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                words.AddThemeConstantOverride("separation", 0);
                words.AddChild(LinkTo(one.Title, LessonPage + id, "Read this lesson", 15));
                words.AddChild(Words($"{Capital(one.YouWill)} · {MinutesWords(one)}" + (at > 0 && !isDone ? $" · left at step {at + 1}" : ""), 13, Look.Quiet));
                line.AddChild(words);
                line.AddChild(StartButton("Start", at > 0 && !isDone ? "Carry on" : isDone ? "Again" : "Start", one.YouWill, id, isDone ? 0 : at, strong: false));
                _page.AddChild(Padded(line, 0, 5, 0, 5));
            }
        }
    }

    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..].TrimEnd('.');

    private static string MinutesWords(Lessons.Lesson lesson) => lesson.Minutes == 1 ? "1 minute" : $"{lesson.Minutes} minutes";

    private Button StartButton(string name, string words, string tip, string lesson, int step, bool strong)
    {
        Button button = new() { Name = name, Text = words, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip), CustomMinimumSize = new Vector2(0f, 32f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Look.FontSize(button, 14);
        if (strong)
        {
            button.AddThemeStyleboxOverride("normal", Look.Box(Look.Chosen, 5, 8, Look.Accent));
            button.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 5, 8, Look.Accent));
        }
        button.Pressed += () => LessonWanted?.Invoke(lesson, step);
        return button;
    }

    // ---- Words, links and pictures -------------------------------------------------------------

    private static Control Gap(int height) => new() { CustomMinimumSize = new Vector2(0f, height), MouseFilter = Control.MouseFilterEnum.Ignore };

    private static Label Words(string text, int size, Color? colour = null)
    {
        Label label = new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(label, size);
        if (colour is { } c) label.AddThemeColorOverride("font_color", c);
        return label;
    }

    private void Heading(string words, int size)
    {
        Label heading = Words(words, size);
        heading.Name = "PageTitle";
        Look.MakeStrong(heading);
        _page.AddChild(heading);
    }

    private static void SubHeading(Container into, string words)
    {
        Label heading = Words(words, 16);
        Look.MakeStrong(heading);
        into.AddChild(Padded(heading, 0, 14, 0, 4));
    }

    /// <summary>Words of the page that can be chosen and copied; what was searched for is marked in them.</summary>
    private RichTextLabel Rich(string words)
    {
        RichTextLabel text = new()
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, SelectionEnabled = true, ContextMenuEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, Text = Marked(words), MouseFilter = Control.MouseFilterEnum.Pass,
        };
        Look.FontSize(text, 15, "normal_font_size");
        text.AddThemeColorOverride("default_color", new Color("#D5D2CB"));
        text.AddThemeConstantOverride("line_separation", 3);
        return text;
    }

    private string Marked(string words)
    {
        string plain = words.Replace("[", "[lb]");
        string[] wanted = Searched.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1).Select(Regex.Escape).ToArray();
        return wanted.Length == 0 ? plain : Regex.Replace(plain, $"({string.Join("|", wanted)})", "[bgcolor=#2F5B57]$1[/bgcolor]", RegexOptions.IgnoreCase);
    }

    private static readonly Regex StepLine = new(@"^(?<n>\d+)\. (?<words>.*)$");

    /// <summary>A part's lines: paragraphs, numbered steps, and lines of a list, each with its own indent. Its pictures are beside the words.</summary>
    private void Body(Container into, IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            if (line.Trim().Length == 0 || line.StartsWith("![")) continue;
            Match step = StepLine.Match(line);
            string mark = step.Success ? step.Groups["n"].Value + "." : line.StartsWith("- ") ? "•" : "";
            RichTextLabel words = Rich(step.Success ? step.Groups["words"].Value : line.StartsWith("- ") ? line[2..] : line);
            if (mark.Length == 0)
            {
                into.AddChild(Padded(words, 0, 0, 0, 7));
                continue;
            }
            HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 8);
            Label number = new() { Text = mark, CustomMinimumSize = new Vector2(Look.Px(step.Success ? 24 : 12), 0f), HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
            Look.FontSize(number, 15);
            number.AddThemeColorOverride("font_color", Look.Quiet);
            row.AddChild(number);
            row.AddChild(words);
            into.AddChild(Padded(row, 0, 0, 0, 5));
        }
    }

    private LinkButton LinkTo(string words, string page, string tip, int size)
    {
        LinkButton link = new() { Text = words, TooltipText = Bones.Ui.Tips.Text(tip), FocusMode = Control.FocusModeEnum.None, Underline = LinkButton.UnderlineMode.OnHover, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        Look.FontSize(link, size);
        link.AddThemeColorOverride("font_color", Look.Accent);
        link.Pressed += () => Go(page);
        return link;
    }

    private void Links(string words, IEnumerable<(string Title, string Page, string Tip)> links)
    {
        HFlowContainer row = new();
        row.AddThemeConstantOverride("h_separation", 14);
        row.AddThemeConstantOverride("v_separation", 4);
        Label label = new() { Text = words + ":", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(label, 14);
        label.AddThemeColorOverride("font_color", Look.Quiet);
        row.AddChild(label);
        foreach ((string title, string page, string tip) in links) row.AddChild(LinkTo(title, page, tip, 14));
        _page.AddChild(Padded(row, 0, 14, 0, 0));
    }

    /// <summary>A picture with its words and its scan's credit under it; pressed, it is shown as large as it is.</summary>
    private Control Picture(HelpTopics.Picture picture, Texture2D image, int width, int tallest)
    {
        VBoxContainer box = new() { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        box.AddThemeConstantOverride("separation", 4);
        Vector2 size = image.GetSize();
        float scale = Mathf.Min(Mathf.Min(width / size.X, tallest / size.Y), 1.25f);
        TextureButton shown = new()
        {
            Name = "Picture_" + picture.Name.Replace('-', '_'), TextureNormal = image, IgnoreTextureSize = true, StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered, FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = (size * scale).Round(), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = Bones.Ui.Tips.Text("Click to see this picture larger"),
        };
        shown.Pressed += () => ShowLarge(picture, image);
        PanelContainer frame = new() { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", Look.Box(Look.Window, 5, 3, Look.Line));
        frame.AddChild(shown);
        box.AddChild(frame);
        Label caption = Words(picture.Caption, 13, Look.Quiet);
        caption.CustomMinimumSize = new Vector2(Mathf.Min(width, Mathf.Max(size.X * scale, Look.Px(240))), 0f);
        box.AddChild(caption);
        string credit = picture.Subject == "bone" ? CreditOf(picture.Scan) : "";
        if (credit.Length > 0) box.AddChild(Words(credit, 12, Look.Dim));
        return box;
    }

    /// <summary>A picture over the whole of the help window, until it is clicked or Escape is pressed.</summary>
    private void ShowLarge(HelpTopics.Picture picture, Texture2D image)
    {
        CloseLarge();
        ColorRect shade = new() { Name = "Large", Color = new Color(Look.Window, 0.97f), MouseFilter = Control.MouseFilterEnum.Stop, TooltipText = Bones.Ui.Tips.Text("Click to close the picture (Escape)") };
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        shade.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Callable.From(CloseLarge).CallDeferred();
        };
        VBoxContainer column = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 18);
        TextureRect whole = new()
        {
            Texture = image, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = image.GetWidth() < Size.X - 40 && image.GetHeight() < Size.Y - 90 ? TextureRect.StretchModeEnum.KeepCentered : TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        column.AddChild(whole);
        Label caption = Words(picture.Caption, 14, Look.Quiet);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.MouseFilter = Control.MouseFilterEnum.Ignore;
        column.AddChild(caption);
        shade.AddChild(column);
        AddChild(shade);
        _large = shade;
    }

    private void CloseLarge()
    {
        _large?.QueueFree();
        _large = null;
    }

    /// <summary>For tests: the words on the page on show, and how many pictures it has.</summary>
    public (string Words, int Pictures) OnThePage()
    {
        List<string> words = new();
        int pictures = 0;
        void Read(Node node)
        {
            foreach (Node child in node.GetChildren())
            {
                switch (child)
                {
                    case Label label: words.Add(label.Text); break;
                    case RichTextLabel rich: words.Add(rich.GetParsedText()); break;
                    case LinkButton link: words.Add(link.Text); break;
                    case Button button: words.Add(button.Text); break;
                    case TextureButton: pictures++; break;
                }
                Read(child);
            }
        }
        Read(_page);
        return (string.Join("\n", words), pictures);
    }

    /// <summary>For tests: a button of the page on show by its name.</summary>
    public BaseButton? OnPage(string name) => _page.FindChild(name, recursive: true, owned: false) as BaseButton;
    public Button EntryOf(string page) => _entries[page];
    public Button BackButton => _backButton;
    public Button ForwardButton => _forwardButton;
    public LineEdit SearchBox => _search;
    /// <summary>For tests: what on the page runs past the window's right edge, or nothing. (A page too wide would push its own frame, and the heading's ×, out with it.)</summary>
    public string Overflowing()
    {
        float edge = Mathf.Min(_pageScroll.GetGlobalRect().End.X, Size.X) + 1f;
        if (_close.GetGlobalRect().End.X > edge) return $"the heading by {_close.GetGlobalRect().End.X - edge:0} px";
        string over = "";
        void Look(Node node)
        {
            foreach (Node child in node.GetChildren())
            {
                if (over.Length == 0 && child is Control { Visible: true } control && control.IsVisibleInTree() && control.GetGlobalRect().End.X > edge)
                    over = $"{control.GetType().Name} {control.Name} by {control.GetGlobalRect().End.X - edge:0} px";
                Look(child);
            }
        }
        Look(_page);
        return over;
    }

    /// <summary>For tests: a picture shown large.</summary>
    public bool PictureIsLarge => _large != null;
}
