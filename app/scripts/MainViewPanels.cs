// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// View panels (P1, approved 2026-12-02, D-220, D-221; built in steps VP-1
/// to VP-6): the scan on show again, in panels of their own over the model
/// view, each seen from its own place, "the same as opening the same model
/// many times". This part (VP-1) makes, places, arranges and closes them:
/// the model's menu › View › View panels (New view panel: this view,
/// Ctrl+Alt+N; from another side; Arrange the view panels; Close every view
/// panel), a panel's own menu (⋯ on its strip, or a right-click in it), the
/// limit (4 as Bones starts; a new one at the limit is refused with a word,
/// never by closing one of the person's), and the panels closing when
/// another scan opens in the main view (answer 2).
///
/// VP-2 makes them fully working: each panel draws the scan's marks and
/// measurements again and places their names for its own eye; a click, a
/// tap, a double-click and a paint stroke in a panel are read by the
/// window's own handling with the panel's eye (<see cref="Eye"/>), so a
/// point, a distance, paint or a section's spots are placed in any panel
/// into the scan's one set of features (merged and saved as now, Undo
/// shared); a right-click on a feature in a panel opens that feature's
/// menu, and anywhere else the panel's own menu (P1-menu); the panel's menu
/// › Show marks and measurements shows or hides them in that panel.
///
/// BN (answer 1, D-227): a right-click on the bone in a panel
/// opens the panel's own menu headed by This spot and Add here, as the
/// model's menu is headed in the main view, acting in that panel: it turns
/// about the spot or zooms in to it, and the point, the distance, the
/// section through the spot are placed where the panel sees the bone.
///
/// VP-3 (MainViewPanelScans.cs): a panel may show another scan, to compare
/// two specimens: Open into existing view, on a scan's or a bookmark's
/// right-click. VP-3c (MainViewPanelDisplay.cs): each panel's own Display.
/// VP-4 (MainViewPanelsKept.cs): the panels kept between runs with the
/// window's layout and with a bookmark; a panel's menu › Bookmark this
/// panel's view and Picture of this panel….
/// </summary>
public partial class Main
{
    // The lines' numbers: a block of their own among the bar's.
    private const int BarPanelFirst = 20240, BarPanelLast = 20299;
    private const int BarNewPanel = 20240, BarSubPanelSide = 20241, BarSubArrange = 20242, BarClosePanels = 20243,
        BarPanelSide = 20250, BarPanelSixAll = 20256, BarArrange = 20260,
        BarPanelRename = 20270, BarSubPanelLook = 20271, BarPanelFit = 20272, BarPanelLink = 20273, BarPanelMarks = 20274, BarPanelDisplay = 20275,
        BarPanelSwap = 20276, BarPanelDuplicate = 20277, BarPanelBookmark = 20278, BarPanelPicture = 20279,
        BarPanelLook = 20280, BarPanelFront = 20290, BarPanelClose = 20291, BarPanelScale = 20293;

    /// <summary>View panels showing another scan kept at the main view's scale (Same scale as the main view, page S6).</summary>
    private readonly HashSet<ViewPanel> _panelsAtMainScale = new();

    /// <summary>The menus with no title for view panels: the sides a new one can look from, arranging them, a panel's own menu and its sides.</summary>
    private int _panelSidesMenu = -1, _arrangeMenu = -1, _panelMenu = -1, _panelLookMenu = -1;

    /// <summary>How many view panels may be open at once as Bones starts; Preferences › Window sets it from 1 to 12 (P1-prefs, VP-5).</summary>
    private const int ViewPanelLimitAtStart = 4, ViewPanelLimitMost = 12;
    private int _viewPanelLimit = ViewPanelLimitAtStart;
    /// <summary>Whether a new panel turns with the main view as it opens (P1-prefs: "Turns on its own" as Bones starts).</summary>
    private bool _newPanelsLinked;

    private readonly List<ViewPanel> _viewPanels = new();
    /// <summary>Holds the panels: laid over the model view, so that they stay inside it.</summary>
    private Control _viewPanelLayer = null!;
    private PanelContainer _panelLimitNote = null!;
    private Label _panelLimitWords = null!;
    private Button _panelLimitPreferences = null!;
    private ViewPanel? _panelInUse, _panelForMenu;
    /// <summary>The panel whose menu was opened by a right-click on the bone: This spot and Add here head its menu and act in it (D-227). Null: the spot, if any, is the main view's.</summary>
    private ViewPanel? _spotPanel;
    /// <summary>The scan the panels were opened on: when another opens in the main view, they close.</summary>
    private string _panelsFor = "";
    private int _panelsMade;
    private Vector2 _panelLayerSize;

    /// <summary>While a view panel's click, tap or stroke is read: the panel's eye, which the spot is seen with (VP-2). Null: the main view's.</summary>
    private Camera3D? _panelEye;
    /// <summary>The eye a spot of the view is seen with: the main view's, or a view panel's while one of its clicks is read.</summary>
    private Camera3D Eye => _panelEye != null && IsInstanceValid(_panelEye) ? _panelEye : _rig.Camera;

    /// <summary>Read something done in a view panel with the window's own handling, seeing its spots with the panel's eye.</summary>
    private void InPanel(ViewPanel panel, System.Action action)
    {
        Camera3D? before = _panelEye;
        _panelEye = panel.Rig.Camera;
        try { action(); }
        finally { _panelEye = before; }
    }

    private T InPanel<T>(ViewPanel panel, System.Func<T> read)
    {
        Camera3D? before = _panelEye;
        _panelEye = panel.Rig.Camera;
        try { return read(); }
        finally { _panelEye = before; }
    }

    public enum PanelArrangement { AlongTheBottom, DownTheRight, InAGrid, Cascade }
    private static readonly string[] ArrangementNames = { "Along the bottom", "Down the right", "In a grid", "Cascade" };
    private static readonly string[] ArrangementTips =
    {
        "Side by side along the foot of the model view",
        "One above the other down the right of the model view, under the turning ball",
        "Filling the model view in rows and columns",
        "Stepped from the top left, each a little below and beside the one before",
    };

    /// <summary>The six sides in the order the menus give them: the front, behind, the right, the left, above, below (in the scan's own numbering of its six views).</summary>
    private static readonly int[] PanelSideOrder = { 0, 1, 4, 5, 2, 3 };
    /// <summary>A scan not yet set up has no anatomical sides: its panels are named by the screen, from the main view as it is (P1-menu).</summary>
    private static readonly string[] ScreenSideNames = { "From the front", "From behind", "From above", "From below", "From the right", "From the left" };

    private void BuildViewPanels(CanvasLayer layer)
    {
        _viewPanelLayer = new Control { Name = "ViewPanels", MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true };
        layer.AddChild(_viewPanelLayer);

        // P1-many: at the limit, a word over the view, never a panel of the person's closed.
        _panelLimitNote = new PanelContainer { Name = "ViewPanelLimit", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _panelLimitNote.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 6, 10, Look.Warning, 1));
        HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        _panelLimitNote.AddChild(row);
        _panelLimitWords = new Label { Name = "Words", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(360f, 0f), VerticalAlignment = VerticalAlignment.Center };
        Look.FontSize(_panelLimitWords, 14);
        row.AddChild(_panelLimitWords);
        _panelLimitPreferences = new Button
        {
            Name = "LimitPreferences",
            Text = "Preferences…",
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = Bones.Ui.Tips.Text("Open Preferences › Window, where the most view panels open at once is set, from 1 to 12"),
        };
        Look.FontSize(_panelLimitPreferences, 13);
        // VP-5: the Preferences window, at its Window section.
        _panelLimitPreferences.Pressed += () =>
        {
            _panelLimitNote.Visible = false;
            OpenPreferences(PreferencePart.Window);
        };
        row.AddChild(_panelLimitPreferences);
        Button close = new()
        {
            Name = "CloseLimitNote",
            Text = "×",
            Flat = true,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = Bones.Ui.Tips.Text("Close this message"),
        };
        close.Pressed += () => _panelLimitNote.Visible = false;
        row.AddChild(close);
        _viewPanelLayer.AddChild(_panelLimitNote);
    }

    /// <summary>Each frame: the panels' holder over the model view, the panels kept inside it, and closed when another scan opens.</summary>
    private void PollViewPanels()
    {
        if (_viewPanelLayer == null) return;
        Rect2 area = _viewArea.GetGlobalRect();
        _viewPanelLayer.Position = area.Position;
        _viewPanelLayer.Size = area.Size;
        if (_viewPanels.Count > 0 && PanelsKey() != _panelsFor)
        {
            CloseEveryViewPanel();
            return;
        }
        bool resized = area.Size != _panelLayerSize;
        if (resized)
        {
            _panelLayerSize = area.Size;
            foreach (ViewPanel panel in _viewPanels) panel.KeepInside();
        }
        // Panels kept between runs open once their scan is on show; the layout keeps those open as they change (VP-4).
        PollKeptPanels(resized);
        // The limit lowered when the window is slow while panels draw (P1-prefs, VP-5).
        WatchPanelFrameRate();
        if (_panelLimitNote.Visible)
            _panelLimitNote.Position = new Vector2(Mathf.Max((area.Size.X - _panelLimitNote.Size.X) * 0.5f, 0f), 12f);
        // With the brush in hand, a drag in a panel paints, as in the main view; in a panel of another scan it turns it (VP-3a).
        foreach (ViewPanel panel in _viewPanels)
        {
            panel.Input.PaintMode = _input.PaintMode && !_panelScans.ContainsKey(panel);
            panel.Input.HasBrush = _input.HasBrush;
        }
        PollHeldScans();
        PollPanelDisplays();
    }

    /// <summary>The scan's marks were drawn again: each panel takes their names afresh, to place for its own eye (VP-2).</summary>
    private void MarksToPanels()
    {
        foreach (ViewPanel panel in _viewPanels)
            if (!_panelScans.ContainsKey(panel)) panel.SetNames(_annotationLayer.LastEntries, _annotationLayer);
        // Another scan's names follow the window's Show names and unit too (VP-3).
        foreach (HeldScan held in _heldScans)
            if (held.IsReady && held.MarksKey != HeldMarksKey()) DrawHeldMarks(held);
    }

    /// <summary>
    /// A right-click or long press in a view panel (VP-2): on a feature (one
    /// of its marks, its line, inside its region) that feature's menu, as in
    /// the main view; on the feature being placed, nothing, as in the main
    /// view; anywhere else, the panel's own menu (P1-menu). On the bone, that
    /// menu is headed by This spot and Add here, acting in the panel (BN,
    /// D-227); as in the main view, not while something is being placed.
    /// </summary>
    private void PanelRightTap(ViewPanel panel, Vector2 at)
    {
        if (!_viewPanels.Contains(panel)) return;
        Vector2 inWindow = panel.ToWindow(at);
        if (HeldOf(panel) is { } held)
        {
            // Another scan (VP-3a): on its bone, the panel's menu headed by This spot, the spot found in the scan's own world.
            Vector3? spot = _subject != null && !PlacingSomething && HeldPick(held, panel, at, out Vector3 hit, out _) ? hit : null;
            OpenPanelMenu(panel, inWindow, spot, at);
            return;
        }
        // As in the main view: while something is being added point by point, the right button takes the last point back.
        if (TakeBackOnRightClick()) return;
        string id = panel.ShowsMarks && _subject != null ? InPanel(panel, () => FeatureAt(at)) : "";
        if (id == "draft") return;
        if (id.Length > 0)
        {
            _modelPanel.OpenMenu(id, inWindow);
            return;
        }
        Vector3? onBone = _subject != null && !PlacingSomething ? InPanel(panel, () => TryPick(at, out Vector3 spot, out _) ? spot : (Vector3?)null) : null;
        OpenPanelMenu(panel, inWindow, onBone, at);
    }

    /// <summary>Which scan is on show, for telling when another opens: its id, or the name of what else is on show; nothing while none is.</summary>
    private string PanelsKey() => _subject == null ? "" : _specimenOnShow?.Id ?? "@" + _subjectLabel.Split('\n')[0];

    /// <summary>Every panel draws again at the next frame: something drawn with the main view's materials has changed.</summary>
    private void PanelsDue()
    {
        foreach (ViewPanel panel in _viewPanels) panel.Due();
    }

    /// <summary>The line under the scan's name while panels are open: how many, and whether that is the most allowed (P1), or more than allowed now (the limit lowered with panels open, VP-5).</summary>
    private string ViewPanelLine()
    {
        int open = _viewPanels.Count;
        if (open == 0) return "";
        return "\n" + (open == 1 ? "1 view panel" : $"{open} view panels") + PanelsAgainstLimit(" · ");
    }

    /// <summary>The open panels against the limit, in words after a separator: the most allowed, more than the limit allows now, or nothing.</summary>
    private string PanelsAgainstLimit(string separator) =>
        _viewPanels.Count > _viewPanelLimit ? $"{separator}more than the {_viewPanelLimit} allowed now"
        : _viewPanels.Count == _viewPanelLimit ? $"{separator}the most allowed" : "";

    // ---- Making, placing and closing ---------------------------------------------------------

    /// <summary>
    /// A new view panel over the model view, looking from a place: turned,
    /// at a distance from a point. At the limit it is refused with a word
    /// (P1-many) and nothing is closed. Returns the panel, or null.
    /// </summary>
    private ViewPanel? NewViewPanel(string title, Quaternion orientation, float distance, Vector3 pivot, Rect2? place = null, bool? linked = null, Quaternion? relation = null) =>
        MakePanel(title, null, new PanelView(orientation, distance, pivot, relation), place, linked);

    /// <summary>
    /// A new view panel showing another scan held for it (VP-3), to compare
    /// with the scan on show: seen as <paramref name="wanted"/> says once the
    /// scan is there (null: its starting view), with a word meanwhile while
    /// it is being read. At the limit it is refused as any panel is.
    /// </summary>
    private ViewPanel? NewHeldPanel(string title, HeldScan held, PanelView? wanted, Rect2? place = null, bool? linked = null) =>
        MakePanel(title, held, wanted, place, linked);

    private ViewPanel? MakePanel(string title, HeldScan? held, PanelView? view, Rect2? place, bool? linked)
    {
        if (_subject == null) return null;
        if (_viewPanels.Count >= _viewPanelLimit)
        {
            ShowPanelLimit("");
            return null;
        }
        ViewPanel panel = new(title)
        {
            Name = $"ViewPanel{++_panelsMade}",
            Source = held == null ? () => _subject : () => held.Root,
            Marks = held == null ? () => _annotationLayer : () => held.Layer,
            MainOrientation = () => _rig.Orientation,
            MainParallel = () => _rig.Parallel,
            Background = () => _grid.Background,
            MainKeyLight = _keyLight,
            MainFillLight = _rig.Camera.GetNodeOrNull<DirectionalLight3D>("FillLight"),
            MainEnvironment = _environment,
            OwnRadius = held == null ? null : () => held.Radius,
            What = held == null ? "a view panel" : "another scan in a view panel, beside the scan on show, to compare the two",
        };
        panel.SetTitle(title, byPerson: false);
        // Its own display (VP-3c): as the main view as it opens.
        GiveDisplay(panel);
        panel.Activated += UsePanel;
        panel.MenuWanted += OpenPanelMenu;
        panel.CloseWanted += p => Later(() => ClosePanel(p));
        panel.RightTapped += PanelRightTap;
        if (held == null)
        {
            // Fully working (VP-2): what is done in it is read by the window's own handling, with its eye.
            panel.Tapped += (p, at) => InPanel(p, () => OnTap(at));
            panel.DoubleTapped += (p, at) => InPanel(p, () => OnDoubleTap(at));
            panel.Painted += (p, at, shift) => InPanel(p, () => OnBrush(at, shift));
            panel.PaintEnded += _ => _modelPanel.StrokeEnded();
            panel.BrushSized += (_, factor) => OnBrushSize(factor);
            panel.Labels.Chosen += id => _modelPanel.Select(id);
            panel.Labels.Moved += (id, place) => _modelPanel.SetLabel(id, place);
            panel.Labels.MenuWanted += (id, where) =>
            {
                UsePanel(panel);
                _modelPanel.OpenMenu(id, panel.ToWindow(where));
            };
            panel.Labels.EditWanted += id => { _rightDock.Collapsed = false; _modelPanel.BeginEdit(id); };
        }
        else
        {
            // Another scan's marks are shown, not placed or changed here (VP-3a; answer, D-229): its names take no clicks, a click on it places
            // nothing in the scan on show's set, and a drag turns it.
            panel.Labels.Fixed = true;
        }
        _viewPanelLayer.AddChild(panel);
        if (held == null)
        {
            panel.SetNames(_annotationLayer.LastEntries, _annotationLayer);
            panel.Frame(MeasureBounds());
            if (view is { } v) panel.GoTo(v.Turn, v.Distance, v.Pivot);
        }
        else
        {
            _panelScans[panel] = held;
            _panelsWaiting[panel] = view;
            if (held.IsReady) StartPanelOn(panel, held);
            else panel.SetWord(held.Problem.Length > 0 ? "This scan could not be read. " + held.Problem : ReadingWord);
        }
        panel.Place(place ?? NextPanelPlace());
        panel.SetLinked(linked ?? _newPanelsLinked);
        // A panel kept turning with the main view (VP-4) takes its kept relation to it, so that it keeps its side as the main view goes to a kept view
        // (one of another scan still being read takes it when the scan is there).
        if (view?.Relation is { } relation && (held == null || held.IsReady)) panel.LinkAs(relation);
        _viewPanels.Add(panel);
        // Its first drawings are not counted against the window's frame rate (VP-5).
        QuietPanelFrames();
        _panelsFor = PanelsKey();
        _panelLimitNote.Visible = false;
        UsePanel(panel);
        UpdateStatus();
        return panel;
    }

    /// <summary>Where a new panel goes when none is asked for: in the lower left of the view, each next one stepped up and to the right.</summary>
    private Rect2 NextPanelPlace()
    {
        Vector2 room = _viewPanelLayer.Size;
        Vector2 size = new(Mathf.Min(320f, Mathf.Max(room.X * 0.45f, ViewPanel.SmallestWidth)), Mathf.Min(280f, Mathf.Max(room.Y * 0.5f, ViewPanel.SmallestHeight)));
        int step = _viewPanels.Count % 8;
        return new Rect2(new Vector2(16f + 28f * step, room.Y - size.Y - 16f - 28f * step), size);
    }

    /// <summary>A name for a panel opened from the view as it is: View 1, View 2 …, not one open already.</summary>
    private string NextViewName()
    {
        for (int n = 1; ; n++)
            if (_viewPanels.All(p => p.Title != $"View {n}")) return $"View {n}";
    }

    /// <summary>The model's menu › View › New view panel: this view (Ctrl+Alt+N): the scan seen as the main view sees it now.</summary>
    private ViewPanel? NewPanelThisView() => _subject == null ? null : NewViewPanel(NextViewName(), _rig.Orientation, _rig.Distance, _rig.Pivot);

    /// <summary>
    /// One of the six sides, in the scan's own numbering of its views
    /// (anterior, posterior, superior, inferior, right, left): its way from
    /// the scan to the eye, the screen's upright and its name. A scan that
    /// is set up has them by anatomy; one that is not, by the screen, from
    /// the main view as it is (from behind, from the right).
    /// </summary>
    private (Vector3 From, Vector3 Up, string Name) PanelSide(int end, ViewPanel? panel = null)
    {
        if (HeldOf(panel) is { } held)
        {
            // Another scan's own sides (VP-3): by its anatomy once it is set up, else by the screen from the panel's own view as it is.
            if (held.Model?.Views is { Orientation: { } theirs } views)
            {
                BodyDirection direction = AnatomicalFrame.Directions[end];
                (double[] from, double[] up) = AnatomicalFrame.ViewOf(theirs, direction);
                return (V(from), V(up), views.Labels.Of(direction));
            }
            return ScreenSide(end, panel!.Rig.ViewBasis);
        }
        if (OrientationOnShow() is { } orientation && end < _viewButtons.Length && !_viewButtons[end].Disabled)
        {
            (double[] from, double[] up) = AnatomicalFrame.ViewOf(orientation, AnatomicalFrame.Directions[end]);
            return (V(from), V(up), _viewButtons[end].Text);
        }
        return ScreenSide(end, _rig.ViewBasis);
    }

    /// <summary>One of the six sides named by the screen, from a view as it is: the front is the side facing it.</summary>
    private static (Vector3 From, Vector3 Up, string Name) ScreenSide(int end, Basis seen)
    {
        return end switch
        {
            0 => (seen.Z, seen.Y, ScreenSideNames[0]),
            1 => (-seen.Z, seen.Y, ScreenSideNames[1]),
            2 => (seen.Y, -seen.Z, ScreenSideNames[2]),
            3 => (-seen.Y, seen.Z, ScreenSideNames[3]),
            4 => (seen.X, seen.Y, ScreenSideNames[4]),
            _ => (-seen.X, seen.Y, ScreenSideNames[5]),
        };
    }

    /// <summary>A side's name in a sentence: "from behind", or "from its anterior side".</summary>
    private static string SideWords(string name) =>
        name.StartsWith("From ") ? "f" + name[1..] : $"from its {name.ToLowerInvariant()} side";

    /// <summary>The turning of an eye that looks from a side, with the screen's upright as near the side's as can be.</summary>
    private static Quaternion LookingFrom(Vector3 from, Vector3 up)
    {
        Vector3 way = from.Normalized();
        if (Mathf.Abs(up.Normalized().Dot(way)) > 0.98f) up = Mathf.Abs(way.Y) < 0.9f ? Vector3.Up : Vector3.Back;
        return new Quaternion(Basis.LookingAt(-way, up)).Normalized();
    }

    /// <summary>The model's menu › View › New view panel from another side: a panel looking from one of the six sides, at the main view's zoom.</summary>
    private ViewPanel? NewPanelFromSide(int end)
    {
        if (_subject == null) return null;
        (Vector3 from, Vector3 up, string name) = PanelSide(end);
        return NewViewPanel(name, LookingFrom(from, up), _rig.Distance, _rig.Pivot);
    }

    /// <summary>All six, arranged: a panel from each side, as many as the limit allows, then all in a grid.</summary>
    private int OpenAllSix()
    {
        if (_subject == null) return 0;
        int opened = 0, refused = 0;
        foreach (int end in PanelSideOrder)
        {
            if (_viewPanels.Count >= _viewPanelLimit) { refused++; continue; }
            if (NewPanelFromSide(end) != null) opened++;
        }
        ArrangePanels(PanelArrangement.InAGrid);
        if (refused > 0) ShowPanelLimit($"{refused} of the six could not be opened. ");
        return opened;
    }

    /// <summary>The panel in use: teal edged and in front of the others.</summary>
    private void UsePanel(ViewPanel panel)
    {
        if (!_viewPanels.Contains(panel)) return;
        foreach (ViewPanel other in _viewPanels) other.InUse = other == panel;
        panel.MoveToFront();
        if (_panelLimitNote.Visible) _panelLimitNote.MoveToFront();
        _panelInUse = panel;
    }

    /// <summary>A panel's own menu, from ⋯ on its strip or a right-click off the bone: no spot, so no This spot or Add here.</summary>
    private void OpenPanelMenu(ViewPanel panel, Vector2 at) => OpenPanelMenu(panel, at, null, Vector2.Zero);

    /// <summary>
    /// A panel's own menu at a spot of the window. With a spot on the bone
    /// (in the world) and where it is in the panel's own view, This spot and
    /// Add here head the menu and act in this panel (D-227).
    /// </summary>
    private void OpenPanelMenu(ViewPanel panel, Vector2 at, Vector3? onBone, Vector2 inPanel)
    {
        if (!_viewPanels.Contains(panel)) return;
        _panelForMenu = panel;
        _spotPanel = onBone != null ? panel : null;
        if (onBone != null)
        {
            // The model's menu's spot, read in this panel: where on the bone, and where in the panel's view (Point and Distance pick it again there).
            _menuPoint = onBone;
            _modelMenuAt = inPanel;
        }
        _bar.OpenAt(_panelMenu, at);
    }

    /// <summary>Close one panel. The scan, its marks and the other panels are not touched.</summary>
    private void ClosePanel(ViewPanel panel)
    {
        if (!_viewPanels.Remove(panel)) return;
        panel.Visible = false;
        panel.QueueFree();
        if (_panelForMenu == panel) _panelForMenu = null;
        if (_spotPanel == panel) _spotPanel = null;
        // Another scan no panel shows any more goes back among the scans kept ready (VP-3); its display goes with it.
        _panelDisplays.Remove(panel);
        _panelsAtMainScale.Remove(panel);
        _panelsWaiting.Remove(panel);
        if (_panelScans.Remove(panel, out HeldScan? held) && !_panelScans.ContainsValue(held)) ReleaseHeld(held);
        if (_panelInUse == panel)
        {
            _panelInUse = _viewPanels.LastOrDefault();
            if (_panelInUse != null) UsePanel(_panelInUse);
        }
        _panelLimitNote.Visible = false;
        if (_viewPanels.Count == 0) _panelsFor = "";
        UpdateStatus();
    }

    /// <summary>The model's menu › View › Close every view panel; and every panel, when another scan opens in the main view.</summary>
    private void CloseEveryViewPanel()
    {
        foreach (ViewPanel panel in _viewPanels.ToList()) ClosePanel(panel);
        _panelsFor = "";
    }

    /// <summary>P1-many: the limit reached. A word over the view; nothing of the person's is closed.</summary>
    private void ShowPanelLimit(string before)
    {
        int open = _viewPanels.Count;
        ShowPanelLimitWords(before + $"{open} view panel{(open == 1 ? " is" : "s are")} open, " + (open > _viewPanelLimit ? $"more than the {_viewPanelLimit} Preferences allows now" : "the most Preferences allows") + ". Close one, or change the limit.");
    }

    /// <summary>The limit's word over the view, with its Preferences… button (P1-many): the limit reached, or lowered for a slow window (VP-5).</summary>
    private void ShowPanelLimitWords(string words)
    {
        _panelLimitWords.Text = words;
        _panelLimitNote.Visible = true;
        _panelLimitNote.ResetSize();
        _panelLimitNote.MoveToFront();
    }

    /// <summary>The model's menu › View › Arrange the view panels: along the bottom, down the right, in a grid, or cascading.</summary>
    private void ArrangePanels(PanelArrangement how)
    {
        int count = _viewPanels.Count;
        if (count == 0) return;
        LessonSaw("view panels arranged");
        Vector2 room = _viewPanelLayer.Size;
        const float gap = 12f;
        for (int i = 0; i < count; i++)
        {
            Rect2 place;
            switch (how)
            {
                case PanelArrangement.AlongTheBottom:
                {
                    float wide = Mathf.Min(320f, (room.X - gap * (count + 1)) / count);
                    float high = Mathf.Min(wide * 0.85f, room.Y * 0.45f);
                    place = new Rect2(gap + i * (wide + gap), room.Y - high - gap, wide, high);
                    break;
                }
                case PanelArrangement.DownTheRight:
                {
                    // Under the turning ball, so that it stays in reach.
                    float top = _ballsShown && _ballsRow.IsVisibleInTree() ? Mathf.Clamp(_ballsRow.GetGlobalRect().End.Y - _viewPanelLayer.GlobalPosition.Y, 0f, room.Y * 0.5f) : 0f;
                    float high = Mathf.Min(280f, (room.Y - top - gap * (count + 1)) / count);
                    float wide = Mathf.Min(high * 1.2f, room.X * 0.4f);
                    place = new Rect2(room.X - wide - gap, top + gap + i * (high + gap), wide, high);
                    break;
                }
                case PanelArrangement.InAGrid:
                {
                    int columns = Mathf.CeilToInt(Mathf.Sqrt(count)), rows = Mathf.CeilToInt(count / (float)columns);
                    float wide = (room.X - gap * (columns + 1)) / columns, high = (room.Y - gap * (rows + 1)) / rows;
                    place = new Rect2(gap + (i % columns) * (wide + gap), gap + (i / columns) * (high + gap), wide, high);
                    break;
                }
                default:
                {
                    float wide = Mathf.Min(360f, room.X * 0.5f), high = Mathf.Min(300f, room.Y * 0.55f);
                    float step = 28f * (i % 10);
                    place = new Rect2(gap + step, gap + step, wide, high);
                    break;
                }
            }
            _viewPanels[i].Place(place);
            _viewPanels[i].MoveToFront();
        }
        if (_panelInUse != null) UsePanel(_panelInUse);
    }

    /// <summary>A panel's menu › Look from: the panel turns to look from one of the six sides; a name the app gave it becomes the side's.</summary>
    private void PanelLookFrom(ViewPanel panel, int end)
    {
        (Vector3 from, Vector3 up, string name) = PanelSide(end, panel);
        Quaternion wanted = LookingFrom(from, up);
        panel.Rig.LookFrom(new Basis(wanted).Z, new Basis(wanted).Y);
        // A panel of another scan keeps the scan's name, which says what it shows (VP-3).
        if (!panel.NamedByPerson && HeldOf(panel) == null) panel.SetTitle(name, byPerson: false);
        panel.Due();
    }

    /// <summary>A panel's menu › Swap with the main view: the main view takes the panel's view, the panel the main view's. Not for a panel of another scan.</summary>
    private void SwapWithMain(ViewPanel panel)
    {
        if (HeldOf(panel) != null) return;
        LessonSaw("view panel swapped");
        Quaternion mainTurn = _rig.Orientation;
        float mainDistance = _rig.Distance;
        Vector3 mainPivot = _rig.Pivot;
        _rig.GoTo(panel.Rig.Orientation, panel.Rig.Distance, panel.Rig.Pivot, snap: true);
        panel.GoTo(mainTurn, mainDistance, mainPivot);
    }

    /// <summary>A panel's menu › Duplicate: a second panel looking from the same place, a step beside it.</summary>
    private ViewPanel? DuplicatePanel(ViewPanel panel)
    {
        Rect2 beside = new(panel.Position + new Vector2(28f, 28f), panel.Size);
        // A panel of another scan: a second panel of the same scan, held once for both (VP-3).
        ViewPanel? copy = HeldOf(panel) is { } held
            ? NewHeldPanel(panel.Title + " · copy", held, held.IsReady ? new PanelView(panel.Rig.Orientation, panel.Rig.Distance, panel.Rig.Pivot) : _panelsWaiting.GetValueOrDefault(panel), beside, panel.Linked)
            : NewViewPanel(panel.Title + " · copy", panel.Rig.Orientation, panel.Rig.Distance, panel.Rig.Pivot, beside, panel.Linked);
        if (copy != null)
        {
            copy.ShowsMarks = panel.ShowsMarks;
            GiveDisplay(copy, DisplayOf(panel));
        }
        return copy;
    }

    /// <summary>Ctrl+Alt+N: a new panel from the view as it is; Ctrl+W: close the panel in use. True when the key was one of them.</summary>
    private bool ViewPanelKey(InputEventKey key)
    {
        bool control = key.IsCommandOrControlPressed();
        if (control && key.AltPressed && !key.ShiftPressed && key.Keycode == Key.N)
        {
            if (_subject == null || _side != null) return false;
            NewPanelThisView();
            return true;
        }
        if (control && !key.AltPressed && !key.ShiftPressed && key.Keycode == Key.W && _panelInUse is { } panel && _viewPanels.Contains(panel))
        {
            ClosePanel(panel);
            return true;
        }
        return false;
    }

    // ---- The lines of the menus ----------------------------------------------------------------

    /// <summary>The model's menu › View: its first lines, the view panels (P1-menu).</summary>
    private List<BarLine> ViewPanelLines()
    {
        bool shown = _subject != null, side = _side != null;
        int open = _viewPanels.Count;
        const string none = "There is no scan on show";
        const string noPanel = "No view panel is open";
        return new List<BarLine>
        {
            BarLine.Heading("View panels"),
            BarLine.Item(BarNewPanel, "New view panel: this view", !shown ? none : side ? SideOnWords
                    : $"Open the scan again in a panel over the model view, seen as the main view sees it now: turn, slide and zoom it on its own, move it by its strip, resize it by its edges. At most {_viewPanelLimit} at once",
                key: "Ctrl+Alt+N", disabled: !shown || side, tag: "new"),
            BarLine.Sub(BarSubPanelSide, _panelSidesMenu, "New view panel from another side", !shown ? none : side ? SideOnWords
                : "A panel looking from one side of the scan: the front, behind, the right, the left, above or below; or all six, arranged", disabled: !shown || side),
            BarLine.Sub(BarSubArrange, _arrangeMenu, "Arrange the view panels", open > 0
                ? "Lay the open panels along the bottom, down the right, in a grid, or cascading" : noPanel, disabled: open == 0),
            BarLine.Item(BarClosePanels, "Close every view panel", open > 0
                ? "Close all the view panels; the scan and its marks are not touched" : noPanel, disabled: open == 0),
            // Comparing (page S6): the view split in two.
            BarLine.Heading("Compare"),
            BarLine.Item(BarSideBySide, "Side by side with…", shown && _specimenOnShow != null
                ? "Split the view in two: the scan on show on the left, with its tools, and another on the right, turning together at the same scale. A list of scans opens: the bone's other scans first"
                : shown ? "Side by side needs a scan of the collection or your model folders on show" : none, disabled: !shown || _specimenOnShow == null, tag: "new"),
            BarLine.Item(BarEndSideBySide, "End side by side", side ? "The view whole again, with the scan on show" : "Side by side is not open", disabled: !side, tag: "new"),
        };
    }

    /// <summary>The model's menu › View › New view panel from another side: the six sides, and all six arranged.</summary>
    private List<BarLine> PanelSideLines()
    {
        bool setUp = OrientationOnShow() != null && !_viewButtons.All(b => b.Disabled);
        string how = setUp ? "" : " This scan is not set up yet, so its sides are named by the screen, from the main view as it is now; a set-up scan's by anatomy (anterior, posterior …)";
        List<BarLine> lines = new() { BarLine.Heading("Open in a new panel") };
        foreach (int end in PanelSideOrder)
        {
            string name = PanelSide(end).Name;
            lines.Add(BarLine.Item(BarPanelSide + end, name, $"A new view panel looking at the scan {SideWords(name)}, at the main view's zoom.{how}", disabled: _subject == null));
        }
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Item(BarPanelSixAll, "All six, arranged", $"A panel from each of the six sides, as many as the limit allows ({_viewPanelLimit} at once), then every panel in a grid.{how}", disabled: _subject == null));
        return lines;
    }

    /// <summary>The model's menu › View › Arrange the view panels.</summary>
    private List<BarLine> ArrangeLines()
    {
        List<BarLine> lines = new() { BarLine.Heading("Arrange the view panels") };
        for (int i = 0; i < ArrangementNames.Length; i++)
            lines.Add(BarLine.Item(BarArrange + i, ArrangementNames[i], ArrangementTips[i] + ". Each can still be moved by its strip and resized by its edges", disabled: _viewPanels.Count == 0));
        return lines;
    }

    /// <summary>A panel's own menu (P1-menu): ⋯ on its strip, or a right-click in it.</summary>
    private List<BarLine> PanelLines()
    {
        ViewPanel? panel = _panelForMenu is { } chosen && _viewPanels.Contains(chosen) ? chosen : null;
        bool room = _viewPanels.Count < _viewPanelLimit;
        if (panel == null)
        {
            // Filled with no panel (the checks fill every menu): its lines, greyed.
            const string none = "No view panel is open: the model's menu › View › New view panel opens one";
            return new List<BarLine>
            {
                BarLine.Heading("View panel"),
                BarLine.Item(BarPanelRename, "Rename…", none, disabled: true),
                BarLine.Item(BarPanelFit, "Fit the scan in the panel", none, disabled: true),
                BarLine.Item(BarPanelSwap, "Swap with the main view", none, disabled: true),
                BarLine.Item(BarPanelClose, "Close", none, key: "Ctrl+W", disabled: true),
            };
        }
        HeldScan? held = HeldOf(panel);
        // Its bookmark and its picture (VP-4) need its scan there: another scan still being read has nothing to keep yet.
        bool drawn = held == null ? _subject != null : held.IsReady;
        string notDrawn = held is { Problem.Length: > 0 } ? "This panel's scan could not be read" : "This panel's scan is still being read: once it is there, this keeps it";
        List<BarLine> lines = new() { BarLine.Heading($"{panel.Title} · view panel") };
        // A right-click on the bone in this panel: what can be done at that spot and added there come first, acting in this panel (BN, D-227);
        // on another scan, its turning and zooming (VP-3a).
        if (_spotPanel == panel && _menuPoint != null && _subject != null && !PlacingSomething) AddSpotLines(lines, inPanel: true, otherScan: held != null);
        lines.AddRange(new List<BarLine>
        {
            BarLine.Item(BarPanelRename, "Rename…", "Give the panel a name of your own: its name on the strip becomes a box to type in (Enter keeps it). Double-clicking the name does the same"),
            BarLine.Sub(BarSubPanelLook, _panelLookMenu, "Look from", "Turn the panel to look from one side of the scan: the front, behind, the right, the left, above or below"),
            BarLine.Item(BarPanelFit, "Fit the scan in the panel", "Bring the whole scan into the panel, turned as it is"),
            BarLine.Tick(BarPanelLink, "Turn with the main view", panel.Linked,
                "Turn the main view and this panel turns too, keeping the side it looks from (a panel from behind stays behind). The link on its strip does the same"),
        });
        // Another scan's panel may be kept at the main view's scale (page S6, answer 1: both).
        if (held != null)
            lines.Add(BarLine.Tick(BarPanelScale, "Same scale as the main view", _panelsAtMainScale.Contains(panel),
                "Zoom this panel with the main view, so that a centimetre is as long in both and the two scans compare true in size; its strip says 1 : 1. Off, the panel frames its scan whole"));
        lines.AddRange(new List<BarLine>
        {
            BarLine.Tick(BarPanelMarks, "Show marks and measurements", panel.ShowsMarks, held == null
                ? "Points, notes, features and measurements drawn in this panel with their names, as in the main view: one set for the scan, placed, picked and edited in any view. Off, the panel shows the bone alone (what is placed in it still goes into the set)"
                : "This scan's points, notes, features and measurements drawn in this panel with their names, in its own units. They are shown here; they are placed and changed with the scan in the main view. Off, the panel shows the bone alone"),
            BarLine.Sub(BarPanelDisplay, _panelDisplayMenu, "Display", held == null
                ? "How this panel draws the scan: as the main view, or a surface, relief and colour map of its own, for this panel alone"
                : "How this panel draws the other scan: as the main view draws its scan, or a surface, relief and colour map of its own"),
            BarLine.Gap(),
            BarLine.Item(BarPanelSwap, "Swap with the main view", held == null ? "The main view takes this panel's view, and the panel the main view's"
                : "This panel shows another scan: swapping views is for a panel of the scan on show. Show it, on the scan's right-click in the bone list, opens this scan in the main view",
                disabled: held != null),
            BarLine.Item(BarPanelDuplicate, "Duplicate", room ? "A second panel looking from the same place, a step beside this one"
                : $"{_viewPanels.Count} view panel{(_viewPanels.Count == 1 ? " is" : "s are")} open,{PanelsAgainstLimit(" ")}: close one first", disabled: !room),
            BarLine.Item(BarPanelBookmark, "Bookmark this panel's view", drawn
                    ? $"Keep {(held == null ? "the scan" : "this panel's scan")} as this panel sees it (which way it is turned, the zoom, the spot in the middle and how it is drawn) as a bookmark, to come back to it in the main view"
                    : notDrawn, disabled: !drawn),
            BarLine.Item(BarPanelPicture, "Picture of this panel…", drawn
                    ? "A picture of the scan as this panel shows it, at a size of your choice, on the view's background, white, black or see-through, with a scale bar and a caption with the scan's credit line"
                    : notDrawn, disabled: !drawn),
            BarLine.Gap(),
            BarLine.Item(BarPanelFront, "Bring to the front", "Put this panel in front of the others"),
            BarLine.Item(BarPanelClose, "Close", "Close this panel; the scan and its marks are not touched", key: "Ctrl+W"),
        });
        return lines;
    }

    /// <summary>A panel's menu › Look from: the six sides.</summary>
    private List<BarLine> PanelLookLines()
    {
        List<BarLine> lines = new() { BarLine.Heading("Look from") };
        ViewPanel? panel = _panelForMenu is { } chosen && _viewPanels.Contains(chosen) ? chosen : null;
        foreach (int end in PanelSideOrder)
        {
            string name = PanelSide(end, panel).Name;
            lines.Add(BarLine.Item(BarPanelLook + end, name, $"Turn the panel to look at the scan {SideWords(name)}", disabled: panel == null));
        }
        return lines;
    }

    /// <summary>What the lines of the view panels' menus do.</summary>
    private void ViewPanelChosen(int id)
    {
        ViewPanel? panel = _panelForMenu is { } chosen && _viewPanels.Contains(chosen) ? chosen : null;
        switch (id)
        {
            case BarNewPanel: NewPanelThisView(); break;
            case >= BarPanelSide and < BarPanelSide + 6: NewPanelFromSide(id - BarPanelSide); break;
            case BarPanelSixAll: OpenAllSix(); break;
            case >= BarArrange and < BarArrange + 4: ArrangePanels((PanelArrangement)(id - BarArrange)); break;
            case BarClosePanels: CloseEveryViewPanel(); break;
            case BarPanelRename: panel?.BeginRename(); break;
            case >= BarPanelLook and < BarPanelLook + 6: if (panel != null) PanelLookFrom(panel, id - BarPanelLook); break;
            case BarPanelFit: panel?.Rig.Fit(); break;
            case BarPanelLink: panel?.SetLinked(!panel.Linked); break;
            case BarPanelScale: if (panel != null) SetPanelAtMainScale(panel, !_panelsAtMainScale.Contains(panel)); break;
            case BarPanelMarks: if (panel != null) panel.ShowsMarks = !panel.ShowsMarks; break;
            // Its own display (VP-3c).
            case BarPanelAsMain or (>= BarPanelSurface and < BarPanelSurface + 3) or (>= BarPanelRelief and < BarPanelRelief + 3) or (>= BarPanelMap and < BarPanelMap + 3):
                if (panel != null) PanelDisplayChosen(panel, id);
                break;
            case BarPanelSwap: if (panel != null) SwapWithMain(panel); break;
            case BarPanelDuplicate: if (panel != null) DuplicatePanel(panel); break;
            // Kept (VP-4).
            case BarPanelBookmark: if (panel != null) BookmarkPanelView(panel); break;
            case BarPanelPicture: if (panel != null) OpenPictureWindow(sheet: false, panel); break;
            case BarPanelFront: if (panel != null) UsePanel(panel); break;
            case BarPanelClose: if (panel != null) ClosePanel(panel); break;
        }
    }
}
