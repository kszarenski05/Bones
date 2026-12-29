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
/// The study mode's planner, the rest of Stage 2 (S1's and S2's "Plan a
/// session" as approved): the Study panel widened over the window, with
/// every choice of a session in four columns: what to study (the sources,
/// the skeleton's outline with ticks and counts, study sets, bookmark
/// folders, rating, colour codes); what to ask and how to answer (the six
/// kinds, each with what it would ask or why it cannot; spelling); how it
/// is shown and how it runs; and this session (what these choices would
/// ask, counted off the main thread as they change), Save these choices
/// as… and the saved sessions. Starting a session is the stage after this
/// one: Start is here, greyed, saying so.
/// </summary>
public partial class Main
{
    private const string PlanTitle = "Plan a study session";

    private bool _planOpen, _planBegun, _planStale;
    private Control? _planPage;
    private Button? _planBack, _planShrink;
    /// <summary>The choices on show, and those they started from (Put the choices back returns to them).</summary>
    private StudyOptions _planOptions = new(), _planStart = new();
    private string _planFrom = "";
    private StudyCount? _planCount;
    private Task<StudyCount>? _planCounting;
    private bool _planCountDue;
    private int _planCountsDone;
    /// <summary>The outline's rows that stand open (a group's id; "sets" and "folders" for the two lists under it).</summary>
    private readonly HashSet<string> _planUnfolded = new();
    private readonly List<System.Action> _planShows = new();

    private LineEdit _planFind = null!;
    private VBoxContainer _planOutline = null!, _planSessions = null!;
    private Button _planCodes = null!, _planStartButton = null!, _planSave = null!, _planSettings = null!;
    private PopupMenu _planCodesMenu = null!, _planSessionMenu = null!;
    private ChoiceRow _planLength = null!;
    private Label _planLengthNote = null!, _planHeadline = null!, _planDetail = null!, _planByKind = null!;
    private readonly Dictionary<string, (CheckBox Tick, Label Count, Label About)> _planKinds = new();
    private string _planMenuSession = "";
    private ConfirmationDialog? _planNameDialog, _planRemoveDialog;
    private LineEdit _planNameBox = null!;
    private string _planRenaming = "", _planRemoving = "";
    private ImageTexture? _planSomeIcon;
    private int _planSomeIconSize;

    private const int PlanSessionUse = 1, PlanSessionUpdate = 2, PlanSessionRename = 3, PlanSessionDuplicate = 4, PlanSessionUp = 5, PlanSessionDown = 6, PlanSessionRemove = 7, PlanSessionSave = 8;
    private const string PlanSetsRow = "sets", PlanFoldersRow = "folders";

    // ---- Opening and closing ----------------------------------------------------------------

    /// <summary>Plan a session…: the Study panel widens over the window, with the choices as they were left (at first: those of the last session started, or as Bones starts).</summary>
    private void OpenPlan()
    {
        if (_pack == null || _planPage == null) return;
        LoadStudyFiles();
        // The planner shows a session's choices again: a paper being made is left, kept if it was not saved.
        if (_makeOn)
        {
            LeaveMake();
            ShowMakeColumns();
        }
        BeginPlanOnce();
        WidenPlan();
        ApplyLeftPage();
        ShowPlan();
        StartPlanCount();
        WindowChanged();
    }

    /// <summary>The planner's choices as it first opens in a sitting: those of the last session started, or as Bones starts; the outline open to the skeleton's regions.</summary>
    private void BeginPlanOnce()
    {
        if (_pack == null) return;
        if (!_planBegun)
        {
            _planBegun = true;
            if (_studyFile.Last is { } last) PlanFrom(last, "the last session you started");
            else PlanFrom(new StudyOptions(), "the choices as Bones starts");
            // The outline stands as S1 draws it: the skeleton open to its regions.
            if (_pack.RootGroups().FirstOrDefault(g => g.Id != PlanSetsRow) is { } first)
            {
                _planUnfolded.Add(first.Id);
                foreach (BoneGroup child in _pack.ChildGroups(first.Id)) _planUnfolded.Add(child.Id);
            }
        }
    }

    /// <summary>The Study panel widened over the window, as the planner (and Make a paper…) shows.</summary>
    private void WidenPlan()
    {
        if (!_planOpen)
        {
            // The table of measurements widens the other edge: it gives way.
            if (_tableInPanel) PutRightEdgeBack();
            _planOpen = true;
            _leftPage = LeftStudy;
            _leftDock.Collapsed = false;
            _centreColumn.Visible = false;
            _rightDock.Visible = false;
            _leftDock.Fills = true;
        }
    }

    /// <summary>Close the planner (⤡, another page, a scan asked for): the window as it was, the choices kept for the next time in this sitting.</summary>
    private void ClosePlan()
    {
        if (!_planOpen) return;
        PutWindowBackFromPlan();
        ApplyLeftPage();
        ShowStudyWords();
        WindowChanged();
    }

    /// <summary>The middle of the window and the right edge on show again, the left panel at its own width.</summary>
    private void PutWindowBackFromPlan()
    {
        if (!_planOpen) return;
        if (_makeOn) LeaveMake();
        _planOpen = false;
        _leftDock.Fills = false;
        _centreColumn.Visible = true;
        _rightDock.Visible = true;
        _planCodesMenu.Hide();
        _planSessionMenu.Hide();
    }

    /// <summary>Take these choices as the planner's, and as what Put the choices back returns to.</summary>
    private void PlanFrom(StudyOptions options, string from)
    {
        _planOptions = options.Copy();
        // A kind that cannot be asked yet is not planned, whatever a saved session holds; nor one whose planner line waits on its page (a piece, N1).
        foreach (string id in StudyKindsNotReady) _planOptions.Choice(id).On = false;
        foreach (StudyKind kind in StudyKinds.All.Where(k => k.NotYet || k.WaitsOnPage.Length > 0)) _planOptions.Choice(kind.Id).On = false;
        _planStart = _planOptions.Copy();
        _planFrom = from;
    }

    /// <summary>A choice changed: show it, and count again what the session would ask.</summary>
    private void PlanChanged()
    {
        _planOptions.Tidy();
        // Column 1 is a paper's own while it is being made.
        if (_makeOn)
        {
            MakeChanged();
            return;
        }
        ShowPlan();
        StartPlanCount();
    }

    /// <summary>Each frame: take a finished count; count again when the scans, the collection or the results changed while the planner is open.</summary>
    private void PollPlan()
    {
        PollMake();
        if (_planCounting is { IsCompleted: true } task)
        {
            _planCounting = null;
            if (task.IsCompletedSuccessfully) _planCount = task.Result;
            else GD.PrintErr("What the session would ask could not be counted: " + (task.Exception?.GetBaseException().Message ?? "the count was stopped"));
            _planCountsDone++;
            if (_planOpen) ShowPlanCount();
        }
        if (!_planOpen) return;
        ShowPlanMore();
        if (_planStale)
        {
            _planStale = false;
            LoadStudyFiles();
            ShowPlan();
            _planCountDue = true;
        }
        if (_planCountDue && _planCounting == null) StartPlanCount();
    }

    /// <summary>Count what these choices would ask, off the main thread; one count at a time, the newest choices counted last.</summary>
    private void StartPlanCount()
    {
        if (_pack == null || StudySessionOn) return;
        if (_makeOn)
        {
            _planCountDue = false;
            StartMakeCount(draw: false);
            return;
        }
        if (_planCounting != null)
        {
            _planCountDue = true;
            return;
        }
        _planCountDue = false;
        ContentPack pack = _pack;
        List<StudyScanSource> sources = StudyScanSources();
        StudyProgress progress = _studyProgress;
        // Counted as a session asks it.
        StudyOptions options = SessionOptionsFor(_planOptions);
        StudyContext context = new()
        {
            Day = StudyDay(), Settings = _studyFile.Settings.Copy(), OwnFacts = _ownFacts.Facts.ToList(),
            BookmarkScans = options.BookmarkFolders.Count > 0 ? StudyPlanner.ScansInFolders(_bookmarks, options.BookmarkFolders) : null,
        };
        _planCounting = LongWork.StartInBackground(() => StudyPlanner.Count(pack, ReadStudyScans(sources), options, progress, null, context));
    }

    // ---- The page ---------------------------------------------------------------------------

    /// <summary>The planner's page of the left edge, and its two buttons in the panel's heading (Put the choices back, ⤡), shown while it is open.</summary>
    private Control BuildPlanPage()
    {
        _planBack = new Button
        {
            Name = "PlanPutBack", Text = "Put the choices back", FocusMode = Control.FocusModeEnum.None, Visible = false,
            TooltipText = Bones.Ui.Tips.Text("Put every choice back as it was when the planner started from these: the saved session you chose, the last session you started, or Bones's own"),
        };
        Look.FontSize(_planBack, 14);
        _planBack.Pressed += () =>
        {
            if (_makeOn)
            {
                MakePutBack();
                return;
            }
            _planOptions = _planStart.Copy();
            PlanChanged();
        };
        _planShrink = new Button
        {
            Name = "PlanShrink", Text = "⤡", Flat = true, FocusMode = Control.FocusModeEnum.None, Visible = false, CustomMinimumSize = new Vector2(34f, 30f),
            TooltipText = Bones.Ui.Tips.Text("Back to the Study panel: the window as it was. Your choices stay as they are until Bones closes; Save these choices as… keeps them"),
        };
        _planShrink.Pressed += ClosePlan;
        if (_leftDock.FoldButton?.GetParent() is Control header)
        {
            foreach (Button button in new[] { _planBack, _planShrink })
            {
                header.AddChild(button);
                header.MoveChild(button, _leftDock.FoldButton.GetIndex());
            }
        }

        // Four columns, each scrolling on its own; the page scrolls sideways when the window is too narrow for them.
        ScrollContainer page = new() { Name = "PlanPage", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill, VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };
        HBoxContainer columns = new() { Name = "Columns", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 18);
        page.AddChild(columns);
        VBoxContainer Column(string name, float share, bool keepsTop = false)
        {
            ScrollContainer scroll = new()
            {
                Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = share,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(Look.Px(300), 0f),
            };
            if (keepsTop)
            {
                // What to ask: its heading and the Climb box stay in place over the kinds, which scroll under them; a line at the foot says when more kinds are below.
                VBoxContainer holder = new() { Name = name + "Column", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = share };
                holder.AddThemeConstantOverride("separation", 8);
                _planAskTop = new VBoxContainer { Name = name + "Top" };
                _planAskTop.AddThemeConstantOverride("separation", 8);
                holder.AddChild(_planAskTop);
                holder.AddChild(scroll);
                _planAskScroll = scroll;
                _planMore = new Button
                {
                    Name = "PlanMore", Text = "⌄ On the bone: five more kinds below", Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left,
                    TooltipText = Bones.Ui.Tips.Text("Five more kinds of question are further down this column, answered on the bone itself: put it in position, trace it, paint it, label the bone, mystery bone. Press to go to them"),
                };
                Look.FontSize(_planMore, 12);
                _planMore.AddThemeColorOverride("font_color", Look.Accent);
                _planMore.Pressed += ShowPlanOnTheBone;
                holder.AddChild(_planMore);
                columns.AddChild(holder);
            }
            else
            columns.AddChild(scroll);
            MarginContainer margin = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            margin.AddThemeConstantOverride("margin_right", 10);
            margin.AddThemeConstantOverride("margin_bottom", 8);
            scroll.AddChild(margin);
            VBoxContainer rows = new() { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            rows.AddThemeConstantOverride("separation", 8);
            margin.AddChild(rows);
            return rows;
        }
        BuildPlanWhat(Column("What", 1f));
        BuildPlanAsk(Column("Ask", 1.1f, keepsTop: true));
        VBoxContainer shownAndRuns = Column("ShownAndRuns", 1f);
        BuildPlanShown(shownAndRuns);
        BuildPlanRuns(shownAndRuns);
        BuildPlanSession(Column("Session", 1.25f));
        foreach (string name in new[] { "AskColumn", "ShownAndRuns", "Session" })
            if (columns.GetNodeOrNull<Control>(name) is { } planned) _planColumns.Add(planned);
        // Make a paper… borrows the page: column 1 stays, and the paper's own three columns take the others' place.
        BuildMakeColumns((name, share) => Column(name, share));

        _planCodesMenu = new PopupMenu { Name = "PlanCodes", HideOnCheckableItemSelection = false };
        _planCodesMenu.IdPressed += PlanCodeChosen;
        page.AddChild(_planCodesMenu);
        _planSessionMenu = new PopupMenu { Name = "PlanSessionMenu" };
        _planSessionMenu.IdPressed += PlanSessionChosen;
        page.AddChild(_planSessionMenu);
        _planPage = page;
        return page;
    }

    private static Label PlanHeading(string words, bool first = false)
    {
        Label heading = new() { Name = "Heading", Text = words };
        Look.FontSize(heading, 12);
        Look.MakeStrong(heading);
        heading.AddThemeColorOverride("font_color", Look.Dim);
        if (!first) heading.AddThemeStyleboxOverride("normal", Look.Nothing(0, 10, 0, 0));
        return heading;
    }

    private static Label PlanQuiet(string name, string words, int size = 13)
    {
        Label label = new() { Name = name, Text = words, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(label, size);
        label.AddThemeColorOverride("font_color", Look.Quiet);
        return label;
    }

    /// <summary>A line of the planner: its quiet name on the left, its control taking the rest.</summary>
    private static HBoxContainer PlanLine(string name, Control control)
    {
        HBoxContainer line = new() { Name = "Line_" + control.Name };
        line.AddThemeConstantOverride("separation", 8);
        Label label = new() { Name = "Name", Text = name, CustomMinimumSize = new Vector2(Look.Px(90), 0f), VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(label, 13);
        label.AddThemeColorOverride("font_color", Look.Quiet);
        line.AddChild(label);
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        line.AddChild(control);
        return line;
    }

    /// <summary>A row of choices for one of the options: lit as the options say, changing them when pressed.</summary>
    private ChoiceRow PlanChoice(Container into, string label, string name, (string Text, string Tip)[] choices, System.Func<StudyOptions, int> get, System.Action<StudyOptions, int> set)
    {
        ChoiceRow row = new() { Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.Name = name;
        row.Make(choices, 0);
        // The choices share the line by their words and the room round them, so that a short one beside long ones is not cut short.
        for (int i = 0; i < row.Count; i++)
        {
            Look.FontSize(row.ButtonAt(i), 13);
            row.ButtonAt(i).SizeFlagsStretchRatio = choices[i].Text.Length + 4;
        }
        row.Chosen += index =>
        {
            set(_planOptions, index);
            PlanChanged();
        };
        _planShows.Add(() => row.On = get(_planOptions));
        into.AddChild(label.Length > 0 ? PlanLine(label, row) : row);
        return row;
    }

    /// <summary>A tick for one of the options.</summary>
    private CheckBox PlanTick(Container into, string name, string text, string tip, System.Func<StudyOptions, bool> get, System.Action<StudyOptions, bool> set)
    {
        CheckBox tick = new()
        {
            Name = name, Text = text, FocusMode = Control.FocusModeEnum.None, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text(tip),
        };
        Look.FontSize(tick, 14);
        GiveTickLook(tick);
        tick.Toggled += on =>
        {
            set(_planOptions, on);
            PlanChanged();
        };
        _planShows.Add(() => tick.SetPressedNoSignal(get(_planOptions)));
        into.AddChild(tick);
        return tick;
    }

    private static PanelContainer PlanCard(string name, bool lit = false)
    {
        PanelContainer card = new() { Name = name };
        card.AddThemeStyleboxOverride("panel", Look.Box(lit ? Look.Chosen.Lerp(Look.Panel, 0.55f) : Look.Panel, 6, 10, lit ? Look.Accent : Look.Line));
        return card;
    }

    // ---- 1 · What to study ------------------------------------------------------------------

    /// <summary>Column 1's heading: what a session studies, or what a paper's stations are drawn from.</summary>
    private Label? _planWhatHeading;

    private void BuildPlanWhat(VBoxContainer rows)
    {
        _planWhatHeading = PlanHeading("1 · WHAT TO STUDY", first: true);
        rows.AddChild(_planWhatHeading);
        PlanChoice(rows, "", "Source", new[]
        {
            ("The collection", "Only what comes with Bones: its real scans and its generic models"),
            ("My own scans", "Only your own scans, from your model folders"),
            ("Both", "What comes with Bones, its real scans and its generic models, and your own scans (as Bones starts)"),
        }, o => (int)o.Source, (o, i) => o.Source = (ScanSource)i);
        _planFind = new LineEdit
        {
            Name = "PlanFind", PlaceholderText = "Find a bone or a region", ClearButtonEnabled = true,
            TooltipText = Bones.Ui.Tips.Text("Type part of a bone's or a region's name: the outline keeps only what matches, opened. Escape or the cross empties it"),
        };
        Look.FontSize(_planFind, 14);
        _planFind.TextChanged += _ => FillPlanOutline();
        _planFind.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && _planFind.Text.Length > 0)
            {
                _planFind.Text = "";
                FillPlanOutline();
                _planFind.AcceptEvent();
            }
        };
        rows.AddChild(_planFind);
        PanelContainer card = PlanCard("OutlineCard");
        // The whole skeleton beside the outline (G4-uses): a click on a bone ticks it, and the outline ticks with it.
        rows.AddChild(BuildPlanMap(card));
        rows.AddChild(BuildPlanMapLine());
        _planOutline = new VBoxContainer { Name = "Outline" };
        _planOutline.AddThemeConstantOverride("separation", 0);
        card.AddChild(_planOutline);
        _planShows.Add(FillPlanOutline);
        _planShows.Add(ShowPlanMap);

        rows.AddChild(PlanHeading("ONLY SCANS…"));
        PlanChoice(rows, "rated at least", "Rating", new[]
        {
            ("any", "Scans of any rating, and those not rated (as Bones starts)"),
            ("★★", "Only scans you rated two stars or more"),
            ("★★★", "Only scans you rated three stars or more"),
            ("★★★★", "Only scans you rated four stars or more"),
        }, o => o.LeastRating switch { 0 => 0, 2 => 1, 3 => 2, 4 => 3, _ => -1 }, (o, i) => o.LeastRating = i == 0 ? 0 : i + 1);
        _planCodes = new Button
        {
            Name = "Codes", Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, ClipText = true,
            TooltipText = Bones.Ui.Tips.Text("Only scans carrying one of the colour codes you tick here (a scan's right-click gives it a code). \"any code\" asks about every scan"),
        };
        Look.FontSize(_planCodes, 14);
        _planCodes.Pressed += OpenPlanCodes;
        rows.AddChild(PlanLine("colour codes", _planCodes));
        _planShows.Add(() =>
        {
            List<string> names = _planOptions.Codes.Select(id => _marks.Find(id)?.Name ?? "").Where(n => n.Length > 0).ToList();
            _planCodes.Text = (names.Count == 0 ? "any code" : string.Join(", ", names)) + "  ▾";
        });
        PlanTick(rows, "LeaveOutAlwaysRight", "Leave out what I always get right",
            $"Leave out anything you have been asked at least {StudyProgress.AlwaysRightAfter} times and never missed, so that the session is spent on the rest",
            o => o.LeaveOutAlwaysRight, (o, on) => o.LeaveOutAlwaysRight = on);
        PlanTick(rows, "UnconfirmedSides", "Scans whose side is unconfirmed: bone and features only",
            "Ticked (as Bones starts): a scan whose side is not stated by its source or confirmed by an anatomist is still asked about, but never for its side. Unticked: such scans of paired bones are left out altogether",
            o => o.UnconfirmedSides, (o, on) => o.UnconfirmedSides = on);
    }

    /// <summary>The scans the outline counts: every scan a session may ask about, from the sources chosen.</summary>
    private List<StudyScanSource> PlanScans() =>
        StudyScanSources().Where(s => _planOptions.Source == ScanSource.Both || (_planOptions.Source == ScanSource.Own) == s.Own).ToList();

    /// <summary>Whether a group is ticked: the nearest tick or untick at or above it decides; with nothing ticked, everything is.</summary>
    private bool PlanGroupTicked(string groupId)
    {
        HashSet<string> seen = new();
        for (string? id = groupId; !string.IsNullOrEmpty(id) && seen.Add(id); id = _pack?.GroupById(id)?.Parent)
        {
            if (_planOptions.LeftOut.Contains(id)) return false;
            if (_planOptions.Regions.Contains(id)) return true;
        }
        return _planOptions.Regions.Count == 0;
    }

    private bool PlanBoneTicked(Bone bone) => _pack != null && StudyPlanner.InOutline(_pack, bone, _planOptions.Regions, _planOptions.LeftOut);

    /// <summary>The ids a row of the outline stands for below itself: a group's groups and bones (each bone by its id and its id without its side).</summary>
    private HashSet<string> PlanBelow(string groupId)
    {
        HashSet<string> below = new();
        if (_pack == null) return below;
        void Walk(string id)
        {
            foreach (BoneGroup child in _pack.ChildGroups(id))
                if (below.Add(child.Id)) Walk(child.Id);
        }
        Walk(groupId);
        foreach (Bone bone in _pack.BonesInGroup(groupId))
        {
            below.Add(bone.Id);
            below.Add(StudyKeys.BoneOf(bone));
        }
        return below;
    }

    /// <summary>Tick or untick a row of the outline: a group (and so everything in it) or a bone (both its sides).</summary>
    private void TickPlanOutline(string id, bool isGroup, bool on)
    {
        if (_pack == null) return;
        StudyOptions options = _planOptions;
        bool anyTicksBefore = options.Regions.Count > 0;
        List<Bone> bones = isGroup ? new List<Bone>() : _pack.Bones.Where(b => StudyKeys.BoneOf(b) == id).ToList();
        HashSet<string> gone = isGroup ? PlanBelow(id) : bones.Select(b => b.Id).ToHashSet();
        gone.Add(id);
        options.Regions.RemoveAll(gone.Contains);
        options.LeftOut.RemoveAll(gone.Contains);
        List<string> roots = _pack.RootGroups().Select(g => g.Id).Where(g => g != PlanSetsRow).ToList();
        if (anyTicksBefore && options.Regions.Count == 0)
        {
            // The last tick was taken away: "nothing ticked" would mean everything, so say what is meant.
            if (on) options.Regions.Add(id);
            else
            {
                options.LeftOut.Clear();
                options.LeftOut.AddRange(roots);
            }
        }
        else
        {
            bool now = isGroup ? PlanGroupTicked(id) : bones.Count > 0 && PlanBoneTicked(bones[0]);
            if (now != on) (on ? options.Regions : options.LeftOut).Add(id);
        }
        PlanChanged();
    }

    private Texture2D PlanSomeIcon()
    {
        int size = Look.Px(17);
        if (_planSomeIcon == null || size != _planSomeIconSize)
        {
            // Not ticked itself, with something ticked inside it: the empty box with a bar across it.
            Image image = TickIcon(size, false, false, false);
            int bar = Mathf.Max(2, size / 8), inset = Mathf.Max(3, size / 4);
            for (int y = (size - bar) / 2; y < (size - bar) / 2 + bar; y++)
                for (int x = inset; x < size - inset; x++)
                    image.SetPixel(x, y, Look.Accent);
            _planSomeIcon = ImageTexture.CreateFromImage(image);
            _planSomeIconSize = size;
        }
        return _planSomeIcon;
    }

    /// <summary>One row of the outline: an indent, a tick, its name (pressed, a row with rows under it opens or closes), and a quiet count.</summary>
    private void AddPlanRow(string rowId, int depth, string name, string count, bool on, bool some, bool? unfolded, string tickTip, System.Action<bool> ticked, System.Action? pressed)
    {
        HBoxContainer row = new() { Name = "Row_" + rowId };
        row.AddThemeConstantOverride("separation", 4);
        if (depth > 0) row.AddChild(new Control { Name = "Indent", CustomMinimumSize = new Vector2(Look.Px(16) * depth, 0f), MouseFilter = Control.MouseFilterEnum.Ignore });
        CheckBox tick = new() { Name = "Tick", FocusMode = Control.FocusModeEnum.None, ButtonPressed = on, TooltipText = Bones.Ui.Tips.Text(tickTip) };
        GiveTickLook(tick);
        if (some && !on) tick.AddThemeIconOverride("unchecked", PlanSomeIcon());
        tick.Toggled += value => ticked(value);
        row.AddChild(tick);
        Button word = new()
        {
            Name = "Name", Text = (unfolded == null ? "" : unfolded.Value ? "▾ " : "› ") + name, Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left, ClipText = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text(unfolded == null ? tickTip : unfolded.Value ? $"Close \"{name}\"" : $"Open \"{name}\" to tick or untick what is in it"),
        };
        Look.FontSize(word, 14);
        foreach (string state in new[] { "normal", "pressed", "focus", "disabled" }) word.AddThemeStyleboxOverride(state, Look.Nothing(2, 2, 2, 2));
        word.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 4, 2));
        word.Pressed += pressed ?? (() => ticked(!on));
        row.AddChild(word);
        Label counted = new() { Name = "Count", Text = count, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        Look.FontSize(counted, 12);
        counted.AddThemeColorOverride("font_color", Look.Dim);
        row.AddChild(counted);
        _planOutline.AddChild(row);
    }

    private void TogglePlanFold(string rowId)
    {
        if (!_planUnfolded.Remove(rowId)) _planUnfolded.Add(rowId);
        FillPlanOutline();
    }

    /// <summary>Fill the outline: the skeleton's groups and bones with their ticks and what there is of each to ask about (in a group, the bones with a scan or a generic model; on a bone, how many of each), then the study sets and the bookmark folders.</summary>
    private void FillPlanOutline()
    {
        if (_planOutline == null) return;
        foreach (Node old in _planOutline.GetChildren())
        {
            _planOutline.RemoveChild(old);
            old.QueueFree();
        }
        if (_pack is not { } pack) return;
        List<StudyScanSource> scans = PlanScans();
        string find = _planFind.Text.Trim();
        bool finding = find.Length > 0;
        bool Has(string text) => text.Contains(find, System.StringComparison.OrdinalIgnoreCase);
        bool BoneMatches(Bone bone) => Has(pack.BoneName(bone)) || pack.EverydayNames(bone).Any(Has);
        // The bones directly in a group, the two sides of a pair as one row.
        List<(string Stem, Bone Bone)> BonesOf(string groupId) =>
            pack.BonesDirectlyIn(groupId).GroupBy(StudyKeys.BoneOf).Select(g => (g.Key, g.First())).ToList();
        bool GroupMatches(string groupId) =>
            Has(pack.GroupName(groupId)) || pack.ChildGroups(groupId).Any(c => GroupMatches(c.Id)) || BonesOf(groupId).Any(b => BoneMatches(b.Bone));
        string CountWords(int count, string groupId, bool root)
        {
            if (count == 0) return "none";
            if (root) return pack.BonesInGroup(groupId).All(b => b.Kind == BoneKind.Tooth) ? count == 1 ? "1 tooth" : $"{count} teeth" : count == 1 ? "1 bone" : $"{count} bones";
            if (count > 1) return count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            HashSet<string> inGroup = pack.BonesInGroup(groupId).Select(b => b.Id).ToHashSet();
            Bone only = scans.First(s => inGroup.Contains(s.Bone.Id)).Bone;
            string named = pack.BoneName(only);
            return "1 · " + (named.Length > 1 && char.IsUpper(named[0]) && !char.IsUpper(named[1]) ? char.ToLowerInvariant(named[0]) + named[1..] : named);
        }
        void AddGroup(BoneGroup group, int depth, bool everything)
        {
            string name = pack.GroupName(group.Id);
            bool own = Has(name);
            if (finding && !everything && !own && !GroupMatches(group.Id)) return;
            bool all = everything || own;
            List<BoneGroup> children = pack.ChildGroups(group.Id).ToList();
            List<(string Stem, Bone Bone)> bones = BonesOf(group.Id);
            HashSet<string> inGroup = pack.BonesInGroup(group.Id).Select(b => b.Id).ToHashSet();
            int count = scans.Select(s => s.Bone.Id).Where(inGroup.Contains).Distinct().Count();
            bool on = PlanGroupTicked(group.Id);
            bool some = !on && pack.BonesInGroup(group.Id).Any(PlanBoneTicked);
            bool open = finding ? !own || _planUnfolded.Contains(group.Id) : _planUnfolded.Contains(group.Id);
            string id = group.Id;
            AddPlanRow(id, depth, name, CountWords(count, id, depth == 0), on, some, children.Count + bones.Count > 0 ? open : null,
                on ? $"Leave out \"{name}\" and everything in it" : $"Study \"{name}\": everything in it",
                value => TickPlanOutline(id, isGroup: true, value), children.Count + bones.Count > 0 ? () => TogglePlanFold(id) : null);
            if (!open) return;
            foreach (BoneGroup child in children) AddGroup(child, depth + 1, all && finding);
            foreach ((string stem, Bone bone) in bones)
            {
                if (finding && !all && !BoneMatches(bone)) continue;
                string boneName = pack.BoneName(bone);
                List<Specimen> ofBone = scans.Where(s => StudyKeys.BoneOf(s.Bone) == stem).Select(s => s.Specimen).ToList();
                bool boneOn = PlanBoneTicked(bone);
                AddPlanRow("bone_" + stem, depth + 1, boneName, ModelWords.Short(ofBone), boneOn, false, null,
                    boneOn ? $"Leave out {StudyNames.WithThe(boneName)}" : $"Study {StudyNames.WithThe(boneName)}",
                    value => TickPlanOutline(stem, isGroup: false, value), null);
            }
        }
        foreach (BoneGroup root in pack.RootGroups().Where(g => g.Id != PlanSetsRow)) AddGroup(root, 0, false);

        // Study sets: the collection's groups under "sets"; their bones are studied as well as the outline's.
        List<BoneGroup> sets = pack.ChildGroups(PlanSetsRow).Where(s => !finding || Has(pack.GroupName(s.Id))).ToList();
        if (sets.Count > 0 || !finding)
        {
            List<string> every = pack.ChildGroups(PlanSetsRow).Select(s => s.Id).ToList();
            bool allOn = every.Count > 0 && every.All(_planOptions.Sets.Contains), someOn = every.Any(_planOptions.Sets.Contains);
            bool open = finding || _planUnfolded.Contains(PlanSetsRow);
            AddPlanRow(PlanSetsRow, 0, "Study sets", every.Count == 0 ? "none" : _planOptions.Sets.Count == 0 ? "" : $"{_planOptions.Sets.Count} ticked", allOn, someOn, every.Count > 0 ? open : null,
                "Study sets: groups of bones that go together (the pelvis, the molars), studied as well as what is ticked in the outline. Tick this to take them all, or open it to choose",
                value =>
                {
                    _planOptions.Sets = value ? every.ToList() : new List<string>();
                    PlanChanged();
                }, every.Count > 0 ? () => TogglePlanFold(PlanSetsRow) : null);
            if (open)
                foreach (BoneGroup set in sets)
                {
                    string id = set.Id, name = pack.GroupName(id);
                    HashSet<string> inSet = pack.BonesInGroup(id).Select(b => b.Id).ToHashSet();
                    int count = scans.Count(s => inSet.Contains(s.Bone.Id));
                    bool on = _planOptions.Sets.Contains(id);
                    string confused = set.Confusable ? ": bones easily confused, asked together so that they are told apart" : "";
                    AddPlanRow("set_" + id, 1, name, CountWords(count, id, false), on, false, null,
                        on ? $"Leave out the study set \"{name}\"{confused}" : $"Study the set \"{name}\" as well as what is ticked in the outline{confused}",
                        value =>
                        {
                            _planOptions.Sets.Remove(id);
                            if (value) _planOptions.Sets.Add(id);
                            PlanChanged();
                        }, null);
                }
        }

        // My bookmark folders: the scans bookmarked in a folder are studied as well.
        List<BookmarkFolder> folders = _bookmarks.Folders.Where(f => !finding || Has(f.Name)).ToList();
        if (folders.Count > 0 || !finding)
        {
            List<string> every = _bookmarks.Folders.Select(f => f.Id).ToList();
            bool allOn = every.Count > 0 && every.All(_planOptions.BookmarkFolders.Contains), someOn = every.Any(_planOptions.BookmarkFolders.Contains);
            bool open = finding || _planUnfolded.Contains(PlanFoldersRow);
            AddPlanRow(PlanFoldersRow, 0, "My bookmark folders", every.Count == 0 ? "none yet" : _planOptions.BookmarkFolders.Count == 0 ? "" : $"{_planOptions.BookmarkFolders.Count} ticked", allOn, someOn,
                every.Count > 0 ? open : null,
                "Your bookmark folders: the scans bookmarked in a folder you tick are studied as well as what is ticked in the outline. Folders are made on the Bookmarks panel",
                value =>
                {
                    _planOptions.BookmarkFolders = value ? every.ToList() : new List<string>();
                    PlanChanged();
                }, every.Count > 0 ? () => TogglePlanFold(PlanFoldersRow) : null);
            if (open)
                foreach (BookmarkFolder folder in folders)
                {
                    string id = folder.Id, name = folder.Name;
                    HashSet<string> kept = StudyPlanner.ScansInFolders(_bookmarks, new[] { id });
                    string held = ModelWords.Short(kept.Count(s => pack.Specimens.FirstOrDefault(p => p.Id == s) is not { Generic: true }), kept.Count(s => pack.Specimens.FirstOrDefault(p => p.Id == s) is { Generic: true }));
                    bool on = _planOptions.BookmarkFolders.Contains(id);
                    AddPlanRow("folder_" + id, 1, name, held, on, false, null,
                        on ? $"Leave out the scans bookmarked in \"{name}\"" : $"Study the scans bookmarked in \"{name}\" as well",
                        value =>
                        {
                            _planOptions.BookmarkFolders.Remove(id);
                            if (value) _planOptions.BookmarkFolders.Add(id);
                            PlanChanged();
                        }, null);
                }
        }
    }

    /// <summary>The colour codes to choose from: "any code", then each code with a tick.</summary>
    private void OpenPlanCodes()
    {
        _planCodesMenu.Clear();
        _planCodesMenu.AddCheckItem("any code", 0);
        _planCodesMenu.SetItemChecked(0, _planOptions.Codes.Count == 0);
        _planCodesMenu.SetItemTooltip(0, Bones.Ui.Tips.Text("Ask about every scan, whatever colour codes it carries"));
        if (_marks.Codes.Count == 0)
        {
            _planCodesMenu.AddItem("No colour codes yet", 1);
            _planCodesMenu.SetItemDisabled(1, true);
            _planCodesMenu.SetItemTooltip(1, Bones.Ui.Tips.Text("A scan's right-click in the Skeleton panel makes a colour code and gives it to scans"));
        }
        for (int i = 0; i < _marks.Codes.Count; i++)
        {
            ColourCode code = _marks.Codes[i];
            _planCodesMenu.AddCheckItem(code.Name, 10 + i);
            int at = _planCodesMenu.ItemCount - 1;
            _planCodesMenu.SetItemChecked(at, _planOptions.Codes.Contains(code.Id));
            _planCodesMenu.SetItemTooltip(at, Bones.Ui.Tips.Text($"Only scans carrying \"{code.Name}\" (or another code ticked here)"));
        }
        Vector2 at0 = _planCodes.GetScreenPosition() + new Vector2(0f, _planCodes.Size.Y);
        _planCodesMenu.Popup(new Rect2I((Vector2I)at0, new Vector2I(Mathf.RoundToInt(_planCodes.Size.X), 0)));
    }

    private void PlanCodeChosen(long id)
    {
        if (id == 0) _planOptions.Codes.Clear();
        else if (id >= 10 && id - 10 < _marks.Codes.Count)
        {
            string code = _marks.Codes[(int)id - 10].Id;
            if (!_planOptions.Codes.Remove(code)) _planOptions.Codes.Add(code);
        }
        PlanChanged();
        for (int i = 0; i < _planCodesMenu.ItemCount; i++)
        {
            int item = _planCodesMenu.GetItemId(i);
            if (item == 0) _planCodesMenu.SetItemChecked(i, _planOptions.Codes.Count == 0);
            else if (item >= 10 && item - 10 < _marks.Codes.Count) _planCodesMenu.SetItemChecked(i, _planOptions.Codes.Contains(_marks.Codes[item - 10].Id));
        }
    }

    // ---- 2 · What to ask, and how to answer -------------------------------------------------

    private static readonly AnswerMode[] PlanAnswerOrder = { AnswerMode.EveryName, AnswerMode.Choices, AnswerMode.Typed, AnswerMode.Climb };
    private static readonly AnswerMode[] PlanLabelOrder = { AnswerMode.Bank, AnswerMode.Typed, AnswerMode.Place };
    private static readonly int[] PlanPins = { 4, 6, 8 };

    /// <summary>
    /// Kinds of question the planner shows, as approved on S3, that a session
    /// cannot ask yet: their ticks wait, saying so, until each is built.
    /// </summary>
    private static readonly HashSet<string> StudyKindsNotReady = new();
    private const string PlanNotReady = "Not ready yet: this kind of question is being built.";

    /// <summary>The part of What to ask that stays in place over the kinds (its heading and the Climb box); the kinds' scrolling part; the line at its foot.</summary>
    private VBoxContainer _planAskTop = null!;
    private ScrollContainer _planAskScroll = null!;
    private Button _planMore = null!;
    private Label _planOnTheBone = null!;

    /// <summary>Scroll What to ask down to the kinds answered on the bone.</summary>
    private void ShowPlanOnTheBone()
    {
        if (_planOnTheBone == null || _planAskScroll == null) return;
        float top = _planOnTheBone.GlobalPosition.Y - _planAskScroll.GlobalPosition.Y + _planAskScroll.ScrollVertical;
        _planAskScroll.ScrollVertical = Mathf.Max(0, Mathf.RoundToInt(top) - 4);
    }

    /// <summary>The line at the foot of What to ask shows while the kinds answered on the bone are still below what is in view.</summary>
    private void ShowPlanMore()
    {
        if (_planMore == null || _planOnTheBone == null || !_planOpen) return;
        // Not while the heading itself is hidden (a help picture of one group of the column).
        bool below = _planOnTheBone.IsVisibleInTree() && _planOnTheBone.GlobalPosition.Y > _planAskScroll.GlobalPosition.Y + _planAskScroll.Size.Y - 4f;
        if (_planMore.Visible != below) _planMore.Visible = below;
    }

    private void BuildPlanAsk(VBoxContainer rows)
    {
        _planAskTop.AddChild(PlanHeading("2 · WHAT TO ASK, AND HOW TO ANSWER", first: true));
        // Climb for the whole session (S3): one press sets every kind answered by a name; each kind's own "answer from" can then differ.
        PanelContainer climb = PlanCard("Climb", lit: true);
        _planAskTop.AddChild(climb);
        VBoxContainer climbLines = new() { Name = "Lines" };
        climbLines.AddThemeConstantOverride("separation", 6);
        climb.AddChild(climbLines);
        PlanChoice(climbLines, "answered", "ClimbAll", new[]
        {
            ("As set for each kind", "Each kind of question is answered the way its own \"answer from\" says, below"),
            ("Climb for all", "Every kind answered by a name is set to Climb: the app picks the way for each thing, a rung at a time, by how it went the last time. Each kind below can still be set by itself"),
        }, o => o.ClimbForAll ? 1 : 0, (o, i) => o.ClimbForAll = i == 1);
        climbLines.AddChild(PlanQuiet("About", "Climb: the app picks the format for each thing, a rung at a time (2 choices, 4 choices, every name, typed). Each kind below can still be set by itself.", 12));

        // A kind whose line waits on its page (a piece: page N1, hard rule 12) has no card yet.
        foreach (StudyKind kind in StudyKinds.All.Where(k => !k.OnTheBone && !k.BeyondNames && k.WaitsOnPage.Length == 0)) BuildPlanKind(rows, kind);
        BuildPlanSpelling(rows);
        _planOnTheBone = PlanHeading("ON THE BONE");
        _planOnTheBone.Name = "OnTheBone";
        rows.AddChild(_planOnTheBone);
        foreach (StudyKind kind in StudyKinds.All.Where(k => k.OnTheBone)) BuildPlanKind(rows, kind);
        BuildPlanBeyondNames(rows);
    }

    // ---- Beyond names (Stage 10, 10e-1; S7-plan as answered, D-275) --------------------------

    /// <summary>The third group of What to ask, after the names and On the bone: the questions asked from the facts, folded as Bones starts.</summary>
    private Button _planBeyondFold = null!;
    private Label _planBeyondCount = null!;
    private VBoxContainer _planBeyondBody = null!;
    private bool _planBeyondOpen;

    /// <summary>
    /// Beyond names (S7-plan): its heading folds and unfolds the group, with
    /// NEW and how many of its kinds are ticked; Facts from (the
    /// collection's, my own, both) and its eight kinds, each with its tick,
    /// its count and how it is answered; the two the collection cannot ask
    /// yet greyed, saying why; a line on several right answers.
    /// </summary>
    private void BuildPlanBeyondNames(VBoxContainer rows)
    {
        HBoxContainer head = new() { Name = "BeyondNames" };
        head.AddThemeConstantOverride("separation", 8);
        _planBeyondFold = new Button
        {
            Name = "Fold", Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left,
            TooltipText = Bones.Ui.Tips.Text("Questions asked from the facts about the bones and their landmarks: what attaches, what passes, what meets it, what is at risk if it breaks, what kind of bone it is. Press to show or hide them"),
        };
        Look.FontSize(_planBeyondFold, 12);
        Look.MakeStrong(_planBeyondFold);
        foreach (string colour in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" }) _planBeyondFold.AddThemeColorOverride(colour, Look.Dim);
        _planBeyondFold.AddThemeStyleboxOverride("normal", Look.Nothing(0, 10, 0, 0));
        _planBeyondFold.AddThemeStyleboxOverride("hover", Look.Nothing(0, 10, 0, 0));
        _planBeyondFold.AddThemeStyleboxOverride("pressed", Look.Nothing(0, 10, 0, 0));
        _planBeyondFold.Pressed += () =>
        {
            _planBeyondOpen = !_planBeyondOpen;
            ShowPlanBeyond();
        };
        head.AddChild(_planBeyondFold);
        Label tag = new()
        {
            Name = "New", Text = "NEW", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = Control.SizeFlags.ShrinkEnd, MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("New: questions beyond names, asked from the collection's facts and your own"),
        };
        Look.FontSize(tag, 10);
        Look.MakeStrong(tag);
        tag.AddThemeColorOverride("font_color", Look.Window);
        tag.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 2));
        head.AddChild(tag);
        _planBeyondCount = new Label { Name = "Count", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkEnd };
        Look.FontSize(_planBeyondCount, 12);
        _planBeyondCount.AddThemeColorOverride("font_color", Look.Quiet);
        head.AddChild(_planBeyondCount);
        rows.AddChild(head);

        _planBeyondBody = new VBoxContainer { Name = "BeyondNamesBody", Visible = false };
        _planBeyondBody.AddThemeConstantOverride("separation", 8);
        rows.AddChild(_planBeyondBody);
        PlanChoice(_planBeyondBody, "facts from", "FactsFrom", new[]
        {
            ("The collection's", "Ask from the collection's facts: written by the team in author mode, each with its source"),
            ("My own", "Ask from your own facts: only those ticked Ask me about it"),
            ("Both", "Ask from the collection's facts and your own ticked Ask me about it (as Bones starts)"),
        }, o => (int)o.FactsFrom, (o, i) => o.FactsFrom = (FactsFrom)i);
        foreach (StudyKind kind in StudyKinds.All.Where(k => k.BeyondNames)) BuildPlanKind(_planBeyondBody, kind);
        _planBeyondBody.AddChild(PlanQuiet("Note", "Several right answers: all must be named, the question saying how many. My own: only the facts ticked \u201cAsk me about it\u201d. The collection's facts are written by the team in author mode, each with its source.", 12));
        _planShows.Add(ShowPlanBeyond);
    }

    /// <summary>Beyond names' heading as the choices stand: folded or not, and how many of its kinds are ticked.</summary>
    private void ShowPlanBeyond()
    {
        if (_planBeyondFold == null) return;
        List<StudyKind> kinds = StudyKinds.All.Where(k => k.BeyondNames).ToList();
        int ticked = kinds.Count(k => !k.NotYet && _planOptions.IsOn(k.Id));
        _planBeyondFold.Text = (_planBeyondOpen ? "⌄  " : "›  ") + "BEYOND NAMES";
        _planBeyondCount.Text = $"{kinds.Count} kinds · {(ticked == 0 ? "none" : ticked.ToString(System.Globalization.CultureInfo.InvariantCulture))} ticked";
        _planBeyondBody.Visible = _planBeyondOpen;
    }

    /// <summary>One kind's card: its tick and count, what it is (or why it asks nothing), and its own choices.</summary>
    private void BuildPlanKind(VBoxContainer rows, StudyKind kind)
    {
        {
            string id = kind.Id;
            // A kind the collection cannot ask yet (Which centre is this?, What does this scan show?) is greyed, saying why.
            bool ready = !StudyKindsNotReady.Contains(id) && !kind.NotYet;
            PanelContainer card = PlanCard("Kind_" + id);
            rows.AddChild(card);
            VBoxContainer lines = new() { Name = "Lines" };
            lines.AddThemeConstantOverride("separation", 6);
            card.AddChild(lines);
            HBoxContainer top = new() { Name = "Top" };
            lines.AddChild(top);
            CheckBox tick = new()
            {
                Name = "Tick", Text = kind.Title, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true,
                TooltipText = Bones.Ui.Tips.Text(ready ? $"Ask \"{kind.Title}\" in this session. {kind.About} The figure beside it is how many of these the scans chosen allow"
                    : kind.NotYet ? $"Not asked yet: {kind.About} {kind.NeedsText}"
                    : $"{PlanNotReady} {kind.About} The figure beside it is how many of these the scans chosen would allow"),
                Disabled = !ready,
            };
            Look.FontSize(tick, 15);
            Look.MakeStrong(tick);
            GiveTickLook(tick);
            tick.Toggled += on =>
            {
                _planOptions.Choice(id).On = on;
                PlanChanged();
            };
            top.AddChild(tick);
            Label count = new() { Name = "Count", VerticalAlignment = VerticalAlignment.Center };
            Look.FontSize(count, 13);
            count.AddThemeColorOverride("font_color", Look.Dim);
            top.AddChild(count);
            Label about = PlanQuiet("About", PlanAbout(kind));
            lines.AddChild(about);
            _planKinds[id] = (tick, count, about);
            _planShows.Add(() => tick.SetPressedNoSignal(ready && _planOptions.IsOn(id)));

            if (kind.CanClimb && kind.BeyondNames)
            {
                // Asked from the facts (S7-plan): a question may have several right answers, all to be named; what kind of bone offers its five kinds.
                bool fiveKinds = kind.Kind == QuestionKind.KindOfBone;
                PlanChoice(lines, "answer from", "Answer", new[]
                {
                    ("Every name", fiveKinds ? "A box that finds a kind of bone as you type, over the five kinds" : "A box that finds a name as you type, over every name of this kind in the facts: choose each right one, then Check"),
                    (fiveKinds ? "5 choices" : "4 choices", fiveKinds ? "The five kinds of bone to choose from: long, short, flat, irregular and sesamoid"
                        : "Names to choose from, four at the least: every right one among others like them. With several right, tick each, then Check"),
                    ("Typed", "Type the name: judged by Spelling, above, a spelling error always pointed out. With several right, Enter after each, then Check (Ctrl+Enter)"),
                    ("Climb", "The app picks the way for each fact, a rung at a time: 4 choices, every name, typed. Right goes up a rung, a miss comes down one"),
                }, o => System.Array.IndexOf(PlanAnswerOrder, o.Choice(id).Answer), (o, i) => o.Choice(id).Answer = PlanAnswerOrder[i]);
            }
            else if (kind.CanClimb)
            {
                bool bone = kind.Kind == QuestionKind.NameBone;
                PlanChoice(lines, "answer from", "Answer", new[]
                {
                    (bone ? "Every bone" : "Every name", bone ? "A box that finds a bone as you type, over every bone in a tree folded to the skeleton's outline" : "A box that finds a name as you type, over every feature name there is"),
                    ("4 choices", "Four names to choose from: the right one and three others like it"),
                    ("Typed", "Type the name: judged by Spelling, below, a spelling error always pointed out"),
                    ("Climb", bone ? "The app picks the way for each bone, a rung at a time: 2 choices, 4 choices, every bone, typed. Right goes up a rung, a miss comes down one"
                        : "The app picks the way for each feature, a rung at a time: 4 choices, every name, typed. Right goes up a rung, a miss comes down one"),
                }, o => System.Array.IndexOf(PlanAnswerOrder, o.Choice(id).Answer), (o, i) => o.Choice(id).Answer = PlanAnswerOrder[i]);
            }
            (string, string)[] nearEnough(string close, string normal, string loose) => new[] { ("Close", close), ("Normal", normal), ("Loose", loose) };
            switch (kind.Kind)
            {
                case QuestionKind.OrientBone:
                    PlanChoice(lines, "asked for", "Asked", new[]
                    {
                        ("Anatomical position", "Put the bone as it sits in a person standing and facing you"),
                        ("A surface", "Turn the bone to show one named surface: anterior, medial, palmar…"),
                        ("Either", "One or the other, question by question"),
                    }, o => (int)o.Choice(id).Asked, (o, i) => o.Choice(id).Asked = (OrientAsk)i);
                    PlanChoice(lines, "near enough", "Near", nearEnough("Right within 10° of its place, close within 25°", "Right within 20° of its place, close within 40°", "Right within 30° of its place, close within 60°"),
                        o => (int)o.Choice(id).Near, (o, i) => o.Choice(id).Near = (Nearness)i);
                    break;
                case QuestionKind.TraceFeature:
                    PlanChoice(lines, "near enough", "Near", nearEnough("Your line must run right along it", "Your line must run near it (as Bones starts)", "Your line may run in its part of the bone, for learning where things are"),
                        o => (int)o.Choice(id).Near, (o, i) => o.Choice(id).Near = (Nearness)i);
                    break;
                case QuestionKind.PaintFeature:
                    PlanChoice(lines, "near enough", "Near", nearEnough("Right when your paint and the right area overlap by 70 %, close from 45 %", "Right when your paint and the right area overlap by 60 %, close from 35 %",
                        "Right when your paint and the right area overlap by 50 %, close from 25 %"), o => (int)o.Choice(id).Near, (o, i) => o.Choice(id).Near = (Nearness)i);
                    break;
                case QuestionKind.LabelBone:
                    PlanChoice(lines, "pins", "Pins", new[]
                    {
                        ("Up to 4", "At most four numbered pins on a scan"),
                        ("Up to 6", "At most six numbered pins on a scan"),
                        ("Up to 8", "At most eight numbered pins on a scan"),
                    }, o => System.Array.IndexOf(PlanPins, o.Choice(id).Pins), (o, i) => o.Choice(id).Pins = PlanPins[i]);
                    PlanChoice(lines, "answer from", "Answer", new[]
                    {
                        ("A bank", "Each pin's name is picked from a list that holds two names too many"),
                        ("Typed", "Each pin's name is typed: judged by Spelling, above"),
                        ("Names to place", "The other way round: each name is put in its place on the bone, marked as \"find it\" is"),
                    }, o => System.Array.IndexOf(PlanLabelOrder, o.Choice(id).Answer), (o, i) => o.Choice(id).Answer = PlanLabelOrder[i]);
                    break;
                case QuestionKind.MysteryBone:
                    PlanChoice(lines, "looks", "Looks", new[]
                    {
                        ("3", "Three looks: very close, less close, the whole bone"),
                        ("4", "Four looks: very close, then drawing back three times, to the whole bone"),
                    }, o => o.Choice(id).Looks <= 3 ? 0 : 1, (o, i) => o.Choice(id).Looks = i == 0 ? 3 : 4);
                    break;
            }
            if (kind.Kind == QuestionKind.NameBone)
            {
                PlanChoice(lines, "names", "Names", new[]
                {
                    ("English", "English names are shown and count as right, with US spellings, synonyms, eponyms and everyday names"),
                    ("Latin", "Latin names are shown and count as right (the English one where a bone has no Latin)"),
                    ("Either", "English names are shown; English and Latin both count as right"),
                }, o => (int)o.Choice(id).Names, (o, i) => o.Choice(id).Names = (NameForms)i);
                PlanChoice(lines, "with its side", "Side", new[]
                {
                    ("No", "The bone's name is enough"),
                    ("Yes, when sure", "The side must be given too, on a scan whose side its source states or an anatomist confirmed"),
                }, o => (int)o.Choice(id).Side, (o, i) => o.Choice(id).Side = (SideAsked)i);
            }
            if (kind.Kind == QuestionKind.FindFeature)
                PlanChoice(lines, "near enough", "Near", new[]
                {
                    ("Close", "A click must land on the feature or right beside it"),
                    ("Normal", "A click near the feature counts (as Bones starts)"),
                    ("Loose", "A click in the feature's part of the bone counts, for learning where things are"),
                }, o => (int)o.Choice(id).Near, (o, i) => o.Choice(id).Near = (Nearness)i);
            if (kind.Kind == QuestionKind.PartOfBone)
                PlanChoice(lines, "shown", "Shown", new[]
                {
                    ("Close up", "A close view of one part of the scan"),
                    ("Very close", "A very close view: little more than the surface of one part"),
                }, o => (int)o.Choice(id).Shown, (o, i) => o.Choice(id).Shown = (PartCloseness)i);
            if (kind.Kind == QuestionKind.SectionOfBone)
                PlanChoice(lines, "cut", "Cut", new[]
                {
                    ("Across", "Cut square to the scan's length"),
                    ("Lengthwise", "Cut along the scan's length"),
                    ("Any", "Cut any way at all"),
                }, o => (int)o.Choice(id).Cut, (o, i) => o.Choice(id).Cut = (CutWay)i);
        }
    }

    /// <summary>What a kind is, as its card says it: a kind that can climb says so; one that cannot be asked yet says that first.</summary>
    private static string PlanAbout(StudyKind kind) =>
        kind.NotYet ? kind.NeedsText
        : (StudyKindsNotReady.Contains(kind.Id) ? PlanNotReady + " " : "") + kind.About + (kind.CanClimb ? " Climb: the app chooses, rung by rung." : "");

    private void BuildPlanSpelling(VBoxContainer rows)
    {
        PanelContainer spelling = PlanCard("Spelling", lit: true);
        rows.AddChild(spelling);
        VBoxContainer words = new() { Name = "Lines" };
        words.AddThemeConstantOverride("separation", 6);
        spelling.AddChild(words);
        Label title = new() { Name = "Title", Text = "Spelling, for typed answers" };
        Look.FontSize(title, 15);
        Look.MakeStrong(title);
        words.AddChild(title);
        PlanChoice(words, "accept", "Accept", new[]
        {
            ("Exact", "As an exam that marks spelling: only the name spelled right"),
            ("Close", "A letter off in a short name, two in a longer one (as Bones starts)"),
            ("Loose", "About a quarter of the letters off, for learning the words"),
        }, o => (int)o.Spelling, (o, i) => o.Spelling = (Spelling)i);
        foreach ((string name, string meaning) in new[]
        {
            ("Exact", "as an exam that marks spelling: “humerus” only"),
            ("Close", "a letter off in a short name, two in a longer one: “humerous” accepted"),
            ("Loose", "about a quarter off, for learning the words: “hyoomerus” accepted"),
        })
        {
            HBoxContainer line = new() { Name = "Means" + name };
            line.AddThemeConstantOverride("separation", 8);
            Label what = new() { Text = name, CustomMinimumSize = new Vector2(Look.Px(52), 0f), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
            Look.FontSize(what, 12);
            what.AddThemeColorOverride("font_color", Look.Dim);
            line.AddChild(what);
            line.AddChild(PlanQuiet("Meaning", meaning, 12));
            words.AddChild(line);
        }
        words.AddChild(PlanQuiet("Always", "A spelling error is always pointed out, and an accepted one comes back sooner. Never another real name: trapezium for trapezoid is wrong under all three.", 12));
    }

    // ---- 3 · How it is shown; 4 · How it runs -----------------------------------------------

    private void BuildPlanShown(VBoxContainer rows)
    {
        rows.AddChild(PlanHeading("3 · HOW IT IS SHOWN", first: true));
        PlanChoice(rows, "each scan from", "StartView", new[]
        {
            ("Its start", "Each scan as it opens, at its starting view"),
            ("A named view", "From one of its named views (anterior, superior and the rest), chosen by chance; a scan not set up starts as it opens"),
            ("Any angle", "From any angle at all"),
        }, o => (int)o.Start, (o, i) => o.Start = (StartView)i);
        PlanChoice(rows, "turning", "Turning", new[]
        {
            ("Free", "You may turn and zoom the scan while a question is asked"),
            ("Fixed view", "The scan stays as it is shown, as a photograph would"),
        }, o => (int)o.Turning, (o, i) => o.Turning = (Turning)i);
        PlanChoice(rows, "surface", "Surface", new[]
        {
            ("As scanned", "With the scan's own colours"),
            ("Plain", "Plain bone, so that ink, labels or stains on a specimen give nothing away"),
        }, o => (int)o.Surface, (o, i) => o.Surface = (SurfaceLook)i);
        PlanChoice(rows, "hints", "Hints", new[]
        {
            ("Off", "No hints"),
            ("The region", "A hint, when you ask for one, gives the region the bone is in"),
            ("First letter", "A hint, when you ask for one, gives the answer's first letter"),
        }, o => (int)o.Hints, (o, i) => o.Hints = (HintKind)i);
    }

    private void BuildPlanRuns(VBoxContainer rows)
    {
        rows.AddChild(PlanHeading("4 · HOW IT RUNS"));
        PlanChoice(rows, "order", "Order", new[]
        {
            ("Mixed", "What you have not met first, then what you miss most, mixed"),
            ("Region by region", "Region by region, in the skeleton's order"),
            ("Weak spots", "Weak spots first: what is due, then what you are least likely to remember"),
        }, o => o.Order == SessionOrder.MixUps ? -1 : (int)o.Order, (o, i) => o.Order = (SessionOrder)i);
        _planLength = PlanChoice(rows, "length", "Length", new[]
        {
            ("10", "Ten questions"),
            ("20", "Twenty questions"),
            ("All", "Every question these choices allow"),
            ("10 min", "As many questions as fit in ten minutes"),
        }, o => o.Minutes > 0 && o.Length == 0 ? (o.Minutes == 10 ? 3 : -1) : o.Length switch { 10 => 0, 20 => 1, 0 => 2, _ => -1 },
            (o, i) => (o.Length, o.Minutes) = i switch { 0 => (10, 0), 1 => (20, 0), 2 => (0, 0), _ => (0, 10) });
        _planLengthNote = PlanQuiet("LengthNote", "", 12);
        rows.AddChild(_planLengthNote);
        _planShows.Add(() =>
        {
            StudyOptions o = _planOptions;
            bool other = _planLength.On < 0;
            _planLengthNote.Visible = other;
            _planLengthNote.Text = !other ? "" : o.Minutes > 0 && o.Length == 0 ? $"{o.Minutes} minutes, as these choices were saved" : $"{o.Length} questions, as these choices were saved";
        });
        PlanChoice(rows, "per question", "PerQuestion", new[]
        {
            ("No limit", "Take as long as you like over a question"),
            ("30 s", "Half a minute a question; then it counts as missed"),
            ("60 s", "A minute a question; then it counts as missed"),
        }, o => o.SecondsPerQuestion switch { 0 => 0, 30 => 1, 60 => 2, _ => -1 }, (o, i) => o.SecondsPerQuestion = i * 30);
        PlanChoice(rows, "answers", "Answers", new[]
        {
            ("After each", "The right answer is shown after each question"),
            ("At the end (exam)", "Nothing is said until the end, as in an exam"),
        }, o => o.AnswersAtEnd ? 1 : 0, (o, i) => o.AnswersAtEnd = i == 1);
        PlanTick(rows, "AskMissedAgain", "Ask what I miss again later in the session", "A question you miss comes back once more before the session ends", o => o.AskMissedAgain, (o, on) => o.AskMissedAgain = on);
        PlanTick(rows, "AllowSkip", "Let me skip a question", "A Skip button on each question; a skipped question counts as missed", o => o.AllowSkip, (o, on) => o.AllowSkip = on);
        PlanTick(rows, "ShowNotes", "Show a feature’s note after it is answered", "After a question on a feature, its note is shown with the answer", o => o.ShowNotes, (o, on) => o.ShowNotes = on);
        PlanTick(rows, "AskSure", "Ask how sure I am after each answer", "After each answer: Sure, Think so or Guess. Off as a session starts", o => o.AskSure, (o, on) => o.AskSure = on);
        MarginContainer sure = new() { Name = "SureWords" };
        sure.AddThemeConstantOverride("margin_left", Look.Px(26));
        sure.AddChild(PlanQuiet("Words", "Sure, Think so or Guess: a right guess comes back sooner; “sure but wrong” comes first at the end.", 12));
        rows.AddChild(sure);
        PlanTick(rows, "CountResults", "Count my results (off: practice, nothing kept)", "Ticked: every answer is kept with your results and spreads what you are asked over the days. Unticked: practice, nothing kept",
            o => o.CountResults, (o, on) => o.CountResults = on);
    }

    // ---- This session; the saved sessions ---------------------------------------------------

    private void BuildPlanSession(VBoxContainer rows)
    {
        rows.AddChild(PlanHeading("THIS SESSION", first: true));
        PanelContainer card = PlanCard("ThisSession", lit: true);
        card.TooltipText = Bones.Ui.Tips.Text("What a session with these choices would ask, counted again as you choose: how many questions, from how many scans and generic models, about how long, and of which kinds");
        rows.AddChild(card);
        VBoxContainer lines = new() { Name = "Lines", MouseFilter = Control.MouseFilterEnum.Ignore };
        lines.AddThemeConstantOverride("separation", 2);
        card.AddChild(lines);
        _planHeadline = new Label { Name = "Headline", Text = "counting…", MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(_planHeadline, 24);
        Look.MakeStrong(_planHeadline);
        lines.AddChild(_planHeadline);
        _planDetail = PlanQuiet("Detail", "");
        _planDetail.MouseFilter = Control.MouseFilterEnum.Ignore;
        lines.AddChild(_planDetail);
        _planByKind = new Label { Name = "ByKind", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(_planByKind, 13);
        lines.AddChild(_planByKind);

        _planStartButton = new Button { Name = "Start", Text = "Start", FocusMode = Control.FocusModeEnum.None, Disabled = true, CustomMinimumSize = new Vector2(0f, Look.Px(42)) };
        Look.FontSize(_planStartButton, 15);
        Look.MakeStrong(_planStartButton);
        _planStartButton.Pressed += () =>
        {
            // A saved session started as it is keeps its name; changed choices are a session of your own.
            bool asSaved = _planOptions.ToText() == _planStart.ToText() && _studyReadyMade.Concat(_studyFile.Sessions).Any(s => s.Name == _planFrom);
            StartStudySession(_planOptions, asSaved ? _planFrom : "A session of your own");
        };
        rows.AddChild(_planStartButton);
        _planSave = new Button
        {
            Name = "SaveAs", Text = "Save these choices as…", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, Look.Px(34)),
            TooltipText = Bones.Ui.Tips.Text("Keep these choices under a name of yours: it joins the saved sessions here and on the Study panel, on this computer"),
        };
        Look.FontSize(_planSave, 14);
        _planSave.Pressed += () => AskPlanName("");
        rows.AddChild(_planSave);

        rows.AddChild(PlanHeading("SAVED SESSIONS"));
        _planSessions = new VBoxContainer { Name = "Sessions" };
        _planSessions.AddThemeConstantOverride("separation", 0);
        rows.AddChild(_planSessions);
        _planShows.Add(FillPlanSessions);

        HBoxContainer foot = new() { Name = "Foot" };
        _planSettings = new Button
        {
            Name = "Settings", Text = "Study settings…", Flat = true, FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = Bones.Ui.Tips.Text("Your own settings, the same for every session: how much to remember, new things per day, an exam date, a daily goal, the study log"),
        };
        Look.FontSize(_planSettings, 14);
        _planSettings.AddThemeColorOverride("font_color", Look.Accent);
        _planSettings.AddThemeColorOverride("font_hover_color", Look.Text);
        _planSettings.AddThemeColorOverride("font_pressed_color", Look.Text);
        foreach (string state in new[] { "normal", "hover", "pressed", "focus" }) _planSettings.AddThemeStyleboxOverride(state, Look.Nothing(2, 1, 2, 1));
        _planSettings.Pressed += OpenStudySettings;
        foot.AddChild(_planSettings);
        foot.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        Label every = new() { Name = "ForEvery", Text = "for every session", VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(every, 13);
        every.AddThemeColorOverride("font_color", Look.Quiet);
        foot.AddChild(every);
        rows.AddChild(foot);
        rows.AddChild(PlanQuiet("Kept", "Saved sessions are kept on this computer. Someone building the collection can add ready-made ones to it.", 12));
    }

    /// <summary>The saved sessions: the collection's ready-made ones, then the person's own; a press takes a session's choices, ⋯ opens its menu.</summary>
    private void FillPlanSessions()
    {
        foreach (Node old in _planSessions.GetChildren())
        {
            _planSessions.RemoveChild(old);
            old.QueueFree();
        }
        if (_pack == null) return;
        foreach (SavedSession session in _studyReadyMade.Concat(_studyFile.Sessions))
        {
            string id = session.Id, line = StudyPlanner.Describe(_pack, session.Options);
            HBoxContainer row = new() { Name = "Session_" + id };
            row.AddThemeConstantOverride("separation", 6);
            Button name = new()
            {
                Name = "Name", Text = session.Name, Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left, ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, Look.Px(36)),
                TooltipText = Bones.Ui.Tips.Text($"Take the choices of \"{session.Name}\" into the planner ({line})" + (session.About.Length > 0 ? ". " + session.About : "")),
            };
            Look.FontSize(name, 14);
            foreach (string state in new[] { "normal", "pressed", "focus" }) name.AddThemeStyleboxOverride(state, Look.Nothing(4, 2, 4, 2));
            name.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 4, 2));
            bool readyMade = session.ReadyMade;
            name.Pressed += () => UsePlanSession(id, readyMade);
            row.AddChild(name);
            Label whose = new() { Name = "Whose", Text = readyMade ? "ready-made" : "yours", VerticalAlignment = VerticalAlignment.Center };
            Look.FontSize(whose, 13);
            whose.AddThemeColorOverride("font_color", Look.Quiet);
            row.AddChild(whose);
            Button more = new()
            {
                Name = "More", Text = "⋯", Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f),
                TooltipText = Bones.Ui.Tips.Text(readyMade
                    ? $"The menu of \"{session.Name}\": take its choices, or make a copy of your own (a ready-made session cannot be changed)"
                    : $"The menu of \"{session.Name}\": take its choices, update it to the choices on show, rename it, copy it, move it, remove it"),
            };
            more.Pressed += () => OpenPlanSessionMenu(id, readyMade, more.GetScreenPosition() + new Vector2(0f, more.Size.Y));
            row.AddChild(more);
            _planSessions.AddChild(row);
        }
    }

    private SavedSession? PlanSession(string id, bool readyMade) => readyMade ? _studyReadyMade.FirstOrDefault(s => s.Id == id) : _studyFile.Find(id);

    private void UsePlanSession(string id, bool readyMade)
    {
        if (PlanSession(id, readyMade) is not { } session) return;
        PlanFrom(session.Options, session.Name);
        ApplyLeftPage();
        PlanChanged();
    }

    private bool _planMenuReadyMade;

    private void OpenPlanSessionMenu(string id, bool readyMade, Vector2 at)
    {
        if (PlanSession(id, readyMade) is not { } session) return;
        _planMenuSession = id;
        _planMenuReadyMade = readyMade;
        PopupMenu menu = _planSessionMenu;
        menu.Clear();
        void Line(string text, int item, string tip, bool disabled = false)
        {
            menu.AddItem(text, item);
            int index = menu.ItemCount - 1;
            menu.SetItemDisabled(index, disabled);
            menu.SetItemTooltip(index, Bones.Ui.Tips.Text(tip));
        }
        Line("Take these choices", PlanSessionUse, $"Take the choices of \"{session.Name}\" into the planner, in place of those on show");
        if (!readyMade) Line("Update to the choices on show", PlanSessionUpdate, $"Change \"{session.Name}\" to the choices on show now, keeping its name");
        if (!readyMade) Line("Rename…", PlanSessionRename, "Give this session another name");
        Line(readyMade ? "Make a copy of my own" : "Duplicate", PlanSessionDuplicate, readyMade ? "A copy of this ready-made session among your own, to change as you like" : "A copy of this session under a new name");
        Line("Save to a file…", PlanSessionSave, "Save this session's choices to a file to give to a classmate, a study group or a class: never your answers, results, bookmark folders or colour codes");
        if (!readyMade)
        {
            int place = _studyFile.Sessions.FindIndex(s => s.Id == id);
            menu.AddSeparator();
            Line("Move up", PlanSessionUp, "Move this session up your list", place <= 0);
            Line("Move down", PlanSessionDown, "Move this session down your list", place < 0 || place >= _studyFile.Sessions.Count - 1);
            menu.AddSeparator();
            Line("Remove…", PlanSessionRemove, "Remove this saved session, after asking. Your results stay");
        }
        menu.Popup(new Rect2I((Vector2I)at, Vector2I.Zero));
    }

    private void PlanSessionChosen(long item) => DoPlanSession(_planMenuSession, _planMenuReadyMade, (int)item);

    /// <summary>A line of a saved session's menu.</summary>
    private void DoPlanSession(string id, bool readyMade, int item)
    {
        if (PlanSession(id, readyMade) is not { } session) return;
        switch (item)
        {
            case PlanSessionUse:
                UsePlanSession(id, readyMade);
                return;
            case PlanSessionUpdate when !readyMade:
                _studyFile.Replace(id, _planOptions);
                PlanFrom(_planOptions, session.Name);
                break;
            case PlanSessionRename when !readyMade:
                AskPlanName(id);
                return;
            case PlanSessionDuplicate:
                _studyFile.Duplicate(session, _studyReadyMade);
                break;
            case PlanSessionSave:
                AskWhereToSaveSessionFile(session);
                return;
            case PlanSessionUp when !readyMade:
                _studyFile.Move(id, -1);
                break;
            case PlanSessionDown when !readyMade:
                _studyFile.Move(id, 1);
                break;
            case PlanSessionRemove when !readyMade:
                AskToRemovePlanSession(id);
                return;
            default:
                return;
        }
        PlanSessionsChanged();
    }

    /// <summary>The person's saved sessions changed: kept at once, and shown here and on the Study panel.</summary>
    private void PlanSessionsChanged()
    {
        SaveStudyFile();
        ApplyLeftPage();
        ShowPlan();
        ShowStudyWords();
    }

    /// <summary>Ask for a name: for the choices on show (Save these choices as…), or another for a saved session (Rename…).</summary>
    private void AskPlanName(string renaming)
    {
        if (!IsInsideTree()) return;
        if (_planNameDialog == null)
        {
            _planNameDialog = new ConfirmationDialog { Name = "PlanName", Unresizable = false, CancelButtonText = "Cancel", MinSize = new Vector2I(Look.Px(460), 0) };
            _planNameBox = new LineEdit { Name = "NameBox", MaxLength = StudySessionsFile.LongestName, PlaceholderText = "A name for these choices", TooltipText = Bones.Ui.Tips.Text("The session's name, as it will be listed. A name already used gets a number after it") };
            Look.FontSize(_planNameBox, 15);
            _planNameDialog.AddChild(_planNameBox);
            _planNameDialog.RegisterTextEnter(_planNameBox);
            _planNameDialog.Confirmed += () => TakePlanName(_planNameBox.Text);
            AddChild(_planNameDialog);
        }
        _planRenaming = renaming;
        SavedSession? session = renaming.Length > 0 ? _studyFile.Find(renaming) : null;
        _planNameDialog.Title = session != null ? $"Rename \"{session.Name}\"" : "Save these choices as";
        _planNameDialog.OkButtonText = session != null ? "Rename" : "Save";
        _planNameBox.Text = session?.Name ?? "";
        _planNameDialog.PopupCentered();
        _planNameBox.GrabFocus();
        _planNameBox.SelectAll();
    }

    /// <summary>The name given: the choices on show saved under it, or the session renamed. An empty name changes nothing.</summary>
    private void TakePlanName(string typed)
    {
        string name = typed.Trim();
        if (name.Length == 0) return;
        if (_planRenaming.Length > 0)
        {
            string wasName = _studyFile.Find(_planRenaming)?.Name ?? "";
            if (!_studyFile.Rename(_planRenaming, name, _studyReadyMade)) return;
            if (_planFrom == wasName && _studyFile.Find(_planRenaming) is { } renamed) _planFrom = renamed.Name;
        }
        else
        {
            SavedSession saved = _studyFile.Add(name, _planOptions, "", _studyReadyMade);
            PlanFrom(_planOptions, saved.Name);
        }
        PlanSessionsChanged();
    }

    private FileDialog? _sessionFileSaveDialog;
    private SavedSession? _sessionFileSaving;

    /// <summary>Save to a file… on a saved session's ⋯ (S5-files, L-62): where to write it.</summary>
    private void AskWhereToSaveSessionFile(SavedSession session)
    {
        if (!IsInsideTree()) return;
        _sessionFileSaving = session.Copy();
        if (_sessionFileSaveDialog == null)
        {
            _sessionFileSaveDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.json ; An exam paper or a study session (.json)" },
                Size = new Vector2I(900, 600),
                Title = "Save the session to a file",
            };
            _sessionFileSaveDialog.FileSelected += path => SaveSessionFileTo(path);
            AddChild(_sessionFileSaveDialog);
        }
        _sessionFileSaveDialog.CurrentFile = StudyFile.FileName(session.Name);
        _sessionFileSaveDialog.PopupCentered();
    }

    /// <summary>The session written to a file to give someone: its choices and its words, nothing of the person's own.</summary>
    private bool SaveSessionFileTo(string path)
    {
        if (_sessionFileSaving is not { } session) return false;
        if (System.IO.Path.GetExtension(path).Length == 0) path += StudyFile.Extension;
        try
        {
            System.IO.File.WriteAllText(path, StudyFile.Write(new[] { session }, System.Array.Empty<StudyPaper>()));
        }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            Notice($"Could not save \"{session.Name}\" as {path}: the folder may not be writable.");
            return false;
        }
        Notice($"Saved \"{session.Name}\" as {path}: give it to whoever is to use it; Open a file… on their Study panel brings it in.");
        return true;
    }

    private void AskToRemovePlanSession(string id)
    {
        if (!IsInsideTree() || _studyFile.Find(id) is not { } session) return;
        if (_planRemoveDialog == null)
        {
            _planRemoveDialog = new ConfirmationDialog { Name = "PlanRemove", Unresizable = false, Title = "Remove a saved session", OkButtonText = "Remove it", CancelButtonText = "Keep it", DialogAutowrap = true, MinSize = new Vector2I(Look.Px(480), 0) };
            _planRemoveDialog.Confirmed += () => RemovePlanSession(_planRemoving);
            AddChild(_planRemoveDialog);
        }
        _planRemoving = id;
        _planRemoveDialog.DialogText = $"Remove the saved session \"{session.Name}\"?\n\nIts choices will be gone; your results stay. This cannot be taken back.";
        _planRemoveDialog.PopupCentered();
    }

    private void RemovePlanSession(string id)
    {
        if (!_studyFile.Remove(id)) return;
        PlanSessionsChanged();
    }

    // ---- Showing ----------------------------------------------------------------------------

    /// <summary>Show every choice as the options have it, the outline, the saved sessions, and the count as last known.</summary>
    private void ShowPlan()
    {
        if (_planPage == null) return;
        foreach (System.Action show in _planShows) show();
        if (_makeOn)
            foreach (System.Action show in _makeShows) show();
        if (_planBack != null) _planBack.Disabled = _makeOn ? !MakeChangedFromStart() : _planOptions.ToText() == _planStart.ToText();
        ShowPlanCount();
    }

    /// <summary>What the session would ask, as last counted: each kind's figure or why it cannot be asked, and This session.</summary>
    private void ShowPlanCount()
    {
        if (_planPage == null) return;
        StudyCount? count = _planCount;
        foreach (StudyKind kind in StudyKinds.All)
        {
            // A kind with no card has nothing to fill.
            if (!_planKinds.ContainsKey(kind.Id)) continue;
            (CheckBox _, Label figure, Label about) = _planKinds[kind.Id];
            KindCount? line = count?.Kinds.FirstOrDefault(k => k.Kind.Id == kind.Id);
            figure.Text = line == null ? "" : line.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            bool none = line is { Count: 0, Why.Length: > 0 };
            about.Text = none ? (StudyKindsNotReady.Contains(kind.Id) ? PlanNotReady + " " : "") + line!.Why : PlanAbout(kind);
            about.AddThemeColorOverride("font_color", none && _planOptions.IsOn(kind.Id) ? Look.Warning : Look.Quiet);
        }
        _planLength.SetText(2, count is { Available: > 0 } ? $"All {count.Available}" : "All");
        if (count == null)
        {
            _planHeadline.Text = _pack == null ? "no collection" : "counting…";
            _planDetail.Text = "";
            _planByKind.Text = "";
        }
        else
        {
            _planHeadline.Text = count.Headline;
            _planDetail.Text = count.Detail;
            _planByKind.Text = count.ByKind;
        }
        _planByKind.Visible = _planByKind.Text.Length > 0;
        _planStartButton.Disabled = count is not { Questions: > 0 };
        _planStartButton.TooltipText = Bones.Ui.Tips.Text(count is { Questions: 0, Why.Length: > 0 } ? "As these choices are, there is nothing to ask: " + count.Why
            : "Start a session with these choices");
    }
}
