// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Self-test of the help (page M11): its files read with nothing wrong, the
/// Help menu's lines, the window (contents, search, pages, back and forward,
/// links, the lessons' list), F1 on what is under the pointer, "F1 for more",
/// and that every control and every line of every menu leads to a topic.
/// Its own part ("--selftest-only=help"); it needs no window to run in.
/// </summary>
public partial class Main
{
    private void HelpKey(Key key, bool alt = false, bool ctrl = false)
    {
        foreach (bool pressed in new[] { true, false })
            GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, AltPressed = alt, CtrlPressed = ctrl }, inLocalCoords: true);
    }

    private void PointAt(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);

    private async Task HelpSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null)
        {
            Check("help: a collection is open", false);
            return;
        }
        string humerus = _pack.Specimens.First(s => s is { Generic: false, Bone: "humerus_l" }).Id;
        SelectInList(humerus);
        await ScanShown();
        await Frames(3);

        // ---- What it holds.
        HelpBook book = Help;
        foreach (string problem in book.Problems) GD.Print("  help: " + problem);
        Check($"help: the {book.Topics.Count} topics and {book.Lessons.Count} lessons are read from the app's own files, as the app a student has reads them, with nothing wrong in any",
            book.Problems.Count == 0 && book.Topics.Count > 50 && book.Lessons.Count > 20 && book.TopicGroups.Sum(g => g.Ids.Count) == book.Topics.Count && book.LessonOrder.Count == book.Lessons.Count);

        // ---- The Help menu: the tutorial first, then the topics and help on this item, all in use.
        _bar.FillAll();
        List<BarLine> lines = _bar.LinesOf(MenuHelp).ToList();
        Check("help: the Help menu begins with Tutorial…, Help topics… and Help on this item (F1), none greyed, the tutorial's line saying how far you have come",
            lines[0] is { Id: BarTutorial, Text: "Tutorial…", Disabled: false } first && first.Tip.Contains($"{book.Lessons.Count} lessons") && lines[1] is { Id: BarHelpTopics, Disabled: false }
            && lines[2] is { Id: BarHelpHere, Key: "F1", Disabled: false } && lines.Concat(_bar.LinesOf(MenuDisplay)).All(l => !l.Tip.StartsWith(NotReady)));

        // ---- The window: chosen from the menu it opens on its first topic, over the window and not in its way.
        BarChosen(BarHelpTopics);
        await Frames(3);
        HelpWindow help = _helpWindow!;
        string firstTopic = book.TopicGroups[0].Ids[0];
        (string words, _) = help.OnThePage();
        Check($"help window: Help topics… opens it on its first topic, its contents listing every topic in {book.TopicGroups.Count} groups; it does not stop the window behind it",
            help.Visible && !help.Exclusive && help.Page == HelpWindow.TopicPage + firstTopic && words.Contains(book.Topic(firstTopic)!.Title) && help.Listed.Count == book.Topics.Count && !help.ListsLessons
            && help.Size.X >= help.MinSize.X && help.Size.Y >= help.MinSize.Y && help.Position.X >= 0 && help.Position.Y >= 0);
        await Snapshot("help-1-window");

        // ---- Every page shows its title, where it is found and its parts, in M11's order, within the page's width; its links lead somewhere.
        List<string> wrong = new();
        foreach (HelpTopics.Topic topic in book.Topics)
        {
            help.Go(HelpWindow.TopicPage + topic.Id);
            await Frames(2);
            string page = help.OnThePage().Words;
            int last = -1;
            foreach (string part in HelpWindow.PartsAsShown)
            {
                int at = page.IndexOf(part, last + 1, System.StringComparison.Ordinal);
                if (at < last) wrong.Add($"{topic.Id}: \"{part}\" is not there, or out of order");
                last = at;
            }
            if (!page.Contains(topic.Title) || !page.Contains("Found in: " + topic.FoundIn)) wrong.Add($"{topic.Id}: its title or where it is found is missing");
            if (!topic.Related.All(r => page.Contains(r.Title))) wrong.Add($"{topic.Id}: a related topic is missing");
            if (topic.Id != "adding-to-collection" && !page.Contains("Practise it")) wrong.Add($"{topic.Id}: no lesson to practise it");
            if (help.Overflowing() is { Length: > 0 } over) wrong.Add($"{topic.Id}: runs past the page: {over}");
        }
        foreach (Lessons.Lesson lesson in book.Lessons)
        {
            help.Go(HelpWindow.LessonPage + lesson.Id);
            await Frames(2);
            string page = help.OnThePage().Words;
            if (!page.Contains(lesson.Title) || !lesson.Steps.All(s => page.Contains(s.Title)) || !page.Contains("Start this lesson")) wrong.Add($"lesson {lesson.Id}: a step or its button is missing");
            if (!help.ListsLessons) wrong.Add($"lesson {lesson.Id}: the contents do not list the lessons");
            if (help.Overflowing() is { Length: > 0 } over) wrong.Add($"lesson {lesson.Id}: runs past the page: {over}");
        }
        foreach (string what in wrong) GD.Print("  help page: " + what);
        Check($"help window: every topic's page has its title, where it is found, its parts in the page's order, its related topics and a lesson to practise it; every lesson's page its steps and its button; nothing runs past the page ({wrong.Count} wrong)", wrong.Count == 0);

        // ---- Back and forward go the way that was come.
        help.Go(HelpWindow.TopicPage + "turning");
        help.Go(HelpWindow.TopicPage + "slices");
        help.Go(HelpWindow.TopicPage + "brush");
        help.GoBack();
        bool back = help.Page == HelpWindow.TopicPage + "slices" && help.CanGoForward;
        help.GoBack();
        back &= help.Page == HelpWindow.TopicPage + "turning";
        help.GoForward();
        help.GoForward();
        bool forward = help.Page == HelpWindow.TopicPage + "brush" && !help.CanGoForward;
        help.GoBack();
        help.Go(HelpWindow.TopicPage + "marks");
        Check("help window: Back goes to the pages before, in turn, and Forward to those come back from; a new page after going back leaves nothing to go forward to", back && forward && !help.CanGoForward);

        // ---- Searching: topics and lessons with every word, those with them in the title first; Enter opens the first; what was searched for is marked.
        help.Search("thickness");
        await Frames(2);
        bool found = help.Found.Count > 2 && help.Found[0] == HelpWindow.TopicPage + "thickness-map" && help.Found.Any(p => p.StartsWith(HelpWindow.LessonPage));
        await Snapshot("help-2-search");
        help.Search("zzzz");
        await Frames(1);
        bool none = help.Found.Count == 0;
        help.Search("");
        await Frames(1);
        Check("help window: a search lists the topics and the lessons that hold every word, by title first, and says so when nothing does; emptied, the contents are back", found && none && help.Listed.Count >= book.Topics.Count);

        // ---- The tutorial's page: every lesson with how long it takes, one button to go on with the next.
        BarChosen(BarTutorial);
        await Frames(3);
        string tutorial = help.OnThePage().Words;
        Check($"help window: Tutorial… lists the {book.Lessons.Count} lessons in their groups, with a button to start and one for the next",
            help.Page == HelpWindow.TutorialPage && help.ListsLessons && book.Lessons.All(l => tutorial.Contains(l.Title)) && book.LessonGroups.All(g => tutorial.Contains(g.Title)) && tutorial.Contains("Start the tutorial") && help.Overflowing().Length == 0);
        await Snapshot("help-3-tutorial");

        // ---- Small and large: at its least size nothing runs past the page either, nor on a wide screen; sized while a page is open, the page is laid out again.
        Vector2I sizeWas = help.Size;
        List<string> tight = new();
        string[] everyPage = book.Topics.Select(t => HelpWindow.TopicPage + t.Id).Concat(book.Lessons.Select(l => HelpWindow.LessonPage + l.Id)).Append(HelpWindow.TutorialPage).ToArray();
        foreach (Vector2I size in new[] { help.MinSize, new Vector2I(help.MinSize.X + 160, help.MinSize.Y + 60), new Vector2I(1400, 780) })
        {
            help.Size = size;
            await Frames(2);
            foreach (string page in everyPage)
            {
                help.Go(page);
                await Frames(2);
                if (help.Overflowing() is { Length: > 0 } over) tight.Add($"{page} at {size.X}: {over}");
            }
        }
        help.Go(HelpWindow.TopicPage + "turning");
        await Frames(2);
        help.Size = help.MinSize;
        await Frames(3);
        if (help.Overflowing() is { Length: > 0 } after) tight.Add($"made smaller on a page: {after}");
        foreach (string problem in tight.Take(8)) GD.Print("  help window: " + problem);
        await Snapshot("help-4-small");
        help.Size = sizeWas;
        help.Hide();
        await Frames(2);
        Check($"help window: at its least size, a little larger and very wide, every page still fits, and one open while the window is sized is laid out again ({tight.Count} do not); closed, it keeps its page", tight.Count == 0 && !help.Visible && help.Page.Length > 0);

        // ---- Every control and every menu's line leads to a topic there is.
        await HelpLeadsSelfTest(Check, book);

        // ---- F1, on what is under the pointer.
        SelectInList(humerus);
        await ScanShown();
        _rightDock.Collapsed = false;
        _displayPart.Open = true;
        SetStudyShown(true);
        await Frames(3);
        async Task<string> Asked(Vector2 at)
        {
            help.Hide();
            PointAt(at);
            await Frames(2);
            HelpKey(Key.F1);
            await Frames(3);
            return help.Visible ? help.Page : "";
        }
        string onBall = await Asked(Middle(_gizmo)), onEdges = await Asked(Middle(_edgesButton)), onReview = await Asked(Middle(_studyPanel!.ReviewButton)), onTitle = await Asked(Middle(_bar.TitleButton(MenuBookmarks)));
        Vector2 middle = _viewArea.GetGlobalRect().GetCenter();
        string onBone = await Asked(middle);
        Check($"F1: opens the help on what is under the pointer: the gyro ball ({onBall}), Edges on the Display part ({onEdges}), Review on the Study panel ({onReview}), a title of the bar ({onTitle}), the bone ({onBone})",
            onBall == HelpWindow.TopicPage + "gyro-ball" && onEdges == HelpWindow.TopicPage + "relief-light" && onReview == HelpWindow.TopicPage + "study" && onTitle == HelpWindow.TopicPage + "bookmarks" && onBone == HelpWindow.TopicPage + "turning");
        help.Hide();
        _bar.OpenAt(MenuMark, middle);
        await Frames(3);
        Button? brush = _bar.LineButton(MenuMark, BarBrush);
        string onLine = brush == null ? "no line" : await Asked(Middle(brush));
        Check($"F1: on a line of an open menu, the line's own topic, the menu closing ({onLine})", onLine == HelpWindow.TopicPage + "brush" && _bar.OpenMenu < 0);
        help.Hide();

        // ---- Its key is given to something else: F1 does that, and Help › Help on this item still opens the help.
        _keys["F1"] = "none";
        HelpKey(Key.F1);
        await Frames(3);
        bool given = !help.Visible;
        _keys.Remove("F1");
        BarChosen(BarHelpHere);
        await Frames(3);
        Check("F1: given to something else it no longer opens the help; Help on this item in the menu still does", given && help.Visible);
        help.Hide();

        // ---- "?" on the Study panel.
        _studyHelp!.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Check("help: ? in the Study panel's heading opens the help on studying", help.Visible && help.Page == HelpWindow.TopicPage + "study");
        help.Hide();

        // ---- "F1 for more" at the end of a tooltip, and off again.
        async Task<bool> Hinted()
        {
            PopupPanel tooltip = new() { ThemeTypeVariation = "TooltipPanel", Visible = false };
            tooltip.AddChild(new Label { Text = "The gyro ball" });
            _gizmo.AddChild(tooltip);
            await Frames(1);
            bool hinted = tooltip.GetChildren().OfType<Label>().First().GetNodeOrNull<Label>("HelpHint") is { Text: HelpHintWords };
            tooltip.QueueFree();
            await Frames(1);
            return hinted;
        }
        bool wasOn = _helpHintOn, on = await Hinted();
        SetHelpHint(false);
        bool off = !await Hinted();
        SetHelpHint(wasOn);
        Check("help: a tooltip ends with \"F1 for more\" while Preferences has it ticked, and does not when it is unticked", wasOn && on && off);
        StartLeftAsStarted();
        await Frames(2);
        await HelpRecipesSelfTest(Check, book);
    }

    /// <summary>
    /// Every picture's recipe, followed as the picture mode follows it, short of
    /// taking the picture: its scan shown, what it opens opened, its subject
    /// found and nothing else showing, and everything put back after.
    /// </summary>
    private async Task HelpRecipesSelfTest(System.Action<string, bool> Check, HelpBook book)
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bones-selftest-recipes-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        (string? notesWas, string? studyWas, bool? authoringWas, int? seedWas) = (_notesFolderOverride, _studyFolderOverride, _authoringOverride, _sessionSeedOverride);
        List<string> failed = new();
        int tried = 0;
        // The pictures are made with the whole collection, the generic models among it, as a student has it.
        bool genericWasHidden = _genericHiddenForChecks;
        try
        {
            (_notesFolderOverride, _studyFolderOverride, _authoringOverride, _sessionSeedOverride) = (System.IO.Path.Combine(folder, "notes"), folder, false, 11);
            _studyLoaded = false;
            _genericHiddenForChecks = false;
            LoadPack();
            FillBoneListNow();
            await Frames(2);
            string[] onlyPictures = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--helppicture="))?["--helppicture=".Length..].Split(',') ?? System.Array.Empty<string>();
            foreach (HelpTopics.Topic topic in book.Topics)
                foreach (HelpTopics.Picture recipe in topic.Pictures)
                {
                    if (onlyPictures.Length > 0 && !onlyPictures.Contains(recipe.Name)) continue;
                    tried++;
                    ulong began = Time.GetTicksMsec();
                    string problem = await SetUpForHelpPicture(recipe);
                    if (problem.Length == 0 && recipe.Subject == "window") problem = recipe.Control == WholeWindow || HelpWindowCalled(recipe.Control) != null ? "" : $"the window \"{recipe.Control}\" is not open";
                    else if (problem.Length == 0 && !HelpRecipeHidesTheRest(recipe, out string what)) problem = what;
                    if (problem.Length > 0) failed.Add($"{topic.Id}/{recipe.Name}: {problem}");
                    await CloseAfterHelpPicture(recipe);
                    if (OwnMarks().Count > 0 || _bookmarks.Bookmarks.Count > 0 || StudySessionOn || _planOpen || LessonOn || _section != null || _viewPanels.Count > 0 || _side != null || EveryNodeUnder(this).OfType<Window>().Any(w => w.Visible && w is not PopupPanel))
                        failed.Add($"{topic.Id}/{recipe.Name}: something of it is left behind");
                    if (onlyPictures.Length > 0 || Time.GetTicksMsec() - began > 8000) GD.Print($"  help picture {topic.Id}/{recipe.Name}: took {(Time.GetTicksMsec() - began) / 1000.0:0} s{(problem.Length > 0 ? ", " + problem : "")}");
                }
        }
        finally
        {
            (_notesFolderOverride, _studyFolderOverride, _authoringOverride, _sessionSeedOverride) = (notesWas, studyWas, authoringWas, seedWas);
            _studyLoaded = false;
            _genericHiddenForChecks = genericWasHidden;
            LoadPack();
            FillBoneListNow();
            await Frames(2);
            try { System.IO.Directory.Delete(folder, recursive: true); } catch (System.IO.IOException) { }
        }
        foreach (string problem in failed) GD.Print("  help picture " + problem);
        Check($"help pictures: each of the {tried} recipes shows its scan, opens what it names, finds its subject with nothing else showing, and leaves nothing behind ({failed.Count} do not)", failed.Count == 0 && tried > 0);
    }

    /// <summary>Every control of the window that can be pointed at and says something, and every line of every menu, has a topic, and the topic exists.</summary>
    private async Task HelpLeadsSelfTest(System.Action<string, bool> Check, HelpBook book)
    {
        List<string> lost = new();
        HashSet<string> led = new();
        void Leads(string what, string topic)
        {
            if (topic.Length == 0) lost.Add(what + ": no topic");
            else if (book.Topic(topic) == null) lost.Add($"{what}: \"{topic}\", which does not exist");
            else led.Add(topic);
        }
        _bar.FillAll();
        int menuLines = 0;
        for (int menu = 0; menu < _bar.MenuCount; menu++)
            foreach (BarLine line in _bar.LinesOf(menu))
            {
                if (line.Kind is LineKind.Heading or LineKind.Gap) continue;
                foreach (int id in line.Kind == LineKind.Choices ? line.Choices.Select(c => c.Id) : new[] { line.Id })
                {
                    menuLines++;
                    Leads($"{_bar.TitleOf(menu)} › {line.Text} ({id})", HelpTopicOfLine(id));
                }
            }
        // The window as it stands on each page of the left edge and with each part of the right edge open, and the app's own windows.
        foreach ((_, Part part) in RightParts) if (part != null) part.Open = true;
        int controls = 0;
        foreach (int left in new[] { LeftSkeleton, LeftBookmarks, LeftStudy })
        {
            SetLeftShown(left, true);
            await Frames(2);
        }
        OpenPreferences();
        OpenStudySettings();
        await Frames(2);
        foreach (Control control in EveryNodeUnder(this).OfType<Control>().Where(c => c is BaseButton or Range or LineEdit or TextEdit or Tree or ItemList || c.TooltipText.Length > 0).ToList())
        {
            if (control.GetWindow() is { } own && own is HelpWindow or AcceptDialog or FileDialog) continue;
            // What the engine makes inside its own controls (a scroll bar, a file dialog's buttons) belongs to what it sits in.
            controls++;
            Leads($"{control.GetPath().ToString().Replace("/root/Main/", "")} \"{control.TooltipText.Split('\n')[0]}\"", HelpTopicOf(control));
        }
        foreach (Window window in EveryNodeUnder(this).OfType<Window>().Where(w => w is not (HelpWindow or FileDialog) && !w.Name.ToString().StartsWith("@") && w.GetParent() is not (OptionButton or FileDialog or ColorPicker or LineEdit or TextEdit or RichTextLabel)).ToList())
            Leads("window " + window.Name, window is PopupMenu menu ? HelpTopicOf(menu, -1) : HelpTopicOf(window));
        _prefsWindow?.Hide();
        _studySettingsWindow?.Hide();
        foreach (string what in lost.Distinct().Take(60)) GD.Print("  F1: " + what);
        Check($"F1: every line of every menu ({menuLines}) and every control of the window ({controls}) leads to a topic that exists ({lost.Count} do not)", lost.Count == 0 && menuLines > 150 && controls > 200);
        // The other way: a topic that nothing in the window leads to is found only by its contents. Two are meant to be.
        string[] byContentsOnly = { "make-your-own-scan", "adding-to-collection" };
        List<string> unreached = book.Topics.Select(t => t.Id).Where(id => !led.Contains(id) && !byContentsOnly.Contains(id)).ToList();
        GD.Print("  topics nothing on show just now led to: " + string.Join(", ", unreached));
        PutRightPartsBack();
        await Frames(2);
    }
}
