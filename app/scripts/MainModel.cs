// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Library;
using Bones.Core.Import;
using Bones.Model;
using Bones.View;
using Godot;
using Side = Bones.Core.Side;

namespace Bones;

/// <summary>
/// The part of the main screen that deals with the model on show as a
/// model: its named views and gyro ball, its settings, and its annotations.
/// </summary>
public partial class Main
{
    private ModelPanel _modelPanel = null!;
    private ViewGizmo _gizmo = null!;
    private AnnotationLayer _annotationLayer = null!;
    private readonly Button[] _viewButtons = new Button[6];
    private Button _spinButton = null!;
    private Bones.Model.FeatureLabels _labels = null!;
    private Rulers _rulers = null!;
    private ViewGrid _grid = null!;
    private readonly RulerSettings _rulerSettings = new();
    private Button _gridButton = null!;
    /// <summary>The window of choices for how the rulers and the grid look. It stays open while the model is worked with, so a colour can be tried against the scan.</summary>
    private Window _rulerOptions = null!;
    /// <summary>The button in the row of rulers and units that opens that window.</summary>
    private Button _rulerOptionsButton = null!;
    private OptionButton _stepChoice = null!, _divisionChoice = null!, _gridColourChoice = null!, _rulerColourChoice = null!, _textSizeChoice = null!;
    private HSlider _gridStrength = null!;
    /// <summary>The grid's two colours, each chosen freely: the heavier lines at the numbered marks, and the small lines.</summary>
    private ColorPickerButton _gridHeavyPick = null!, _gridSmallPick = null!;
    private bool _fillingRulerOptions;
    private Button _rulersButton = null!;
    /// <summary>How long the turntable takes over one turn.</summary>
    private float _spinTurnSeconds = 20f;
    private const float FastestSpin = 2f, SlowestSpin = 120f;
    private bool _layoutLoading;
    private Specimen? _specimenOnShow;
    private SurfaceGraph? _surface;
    /// <summary>The surface the scan's marks are laid on (paint, round areas, lines): the scan's own, or a finer one where its triangles are too large for them.</summary>
    private SurfaceGraph? MarkSurface => _surface?.ForMarks;
    private Task<SurfaceGraph>? _surfaceTask;
    private CancellationTokenSource? _surfaceCancel;
    private Node3D? _surfaceFor;

    /// <summary>For the self-test: act as a student (false) or as someone building content (true), whatever the build.</summary>
    private bool? _authoringOverride;
    /// <summary>For the self-test: where a student's own notes are kept.</summary>
    private string? _notesFolderOverride;

    private bool IsAuthoring() => _authoringOverride ?? AuthoringEnabled();

    /// <summary>The six ends of the gyro ball for a model that has not been set up: its own x, y and z.</summary>
    private static readonly Vector3[] PlainEnds = { Vector3.Back, Vector3.Forward, Vector3.Up, Vector3.Down, Vector3.Right, Vector3.Left };
    private static readonly string[] PlainNames = { "z", "-z", "y", "-y", "x", "-x" };

    private static Vector3 V(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);

    // ---- Building the controls --------------------------------------------------

    /// <summary>
    /// The corner of the 3D view: the gyro ball, which is always on show,
    /// and the light ball, which collapses to its heading.
    /// </summary>
    private Control BuildViewCorner()
    {
        VBoxContainer corner = new() { Name = "ViewCorner", MouseFilter = Control.MouseFilterEnum.Ignore };
        corner.AddThemeConstantOverride("separation", 6);

        HBoxContainer balls = new() { Name = "Balls", MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        balls.AddThemeConstantOverride("separation", 4);
        // Small until pointed at: the row sits in a holder that takes only the room it is drawn in (MainBallsShrink.cs).
        corner.AddChild(HoldBalls(balls));
        _ballsRow = balls;

        VBoxContainer lightColumn = new() { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        lightColumn.AddThemeConstantOverride("separation", 0);
        _lightFold = new Bones.Ui.Foldable("Light", lightColumn, atRight: true) { Name = "LightArea", SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        _lightFold.Toggled += AreaToggled;
        balls.AddChild(_lightFold);
        _lightBall = new LightBall { Name = "LightBall", Direction = _lightDirection, LevelMost = LightLevelMost };
        _lightBall.Moved += direction => SetLight(direction);
        _lightBall.ResetWanted += () => { SetLight(DefaultLight); SetLightLevel(1f); };
        _lightBall.LevelStep += step => SetLightLevel(_lightLevel + step * LightLevelStep);
        // The slim slider of the globe's and the view cube's look (P1-ball).
        _lightBall.LevelWanted += SetLightLevel;
        lightColumn.AddChild(_lightBall);
        // − and +: the clean rings' look keeps them under its dial; the other two looks have the slider (SetBallLook).
        HBoxContainer lightRow = new() { Name = "LightRow", MouseFilter = Control.MouseFilterEnum.Ignore };
        lightRow.AddThemeConstantOverride("separation", 2);
        lightColumn.AddChild(lightRow);
        _lightRow = lightRow;
        _lightDimmer = SmallButton("−", () => SetLightLevel(_lightLevel - LightLevelStep));
        _lightDimmer.TooltipText = Bones.Ui.Tips.Text("Make the light dimmer");
        _lightBrighter = SmallButton("+", () => SetLightLevel(_lightLevel + LightLevelStep));
        _lightBrighter.TooltipText = Bones.Ui.Tips.Text("Make the light brighter");
        foreach (Button button in new[] { _lightDimmer, _lightBrighter }) button.CustomMinimumSize = new Vector2(24f, 24f);
        _lightCaption = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("How bright the main light is. 100% is how it starts"),
        };
        Bones.Ui.Look.FontSize(_lightCaption, 12);
        _lightCaption.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        // The light draws how bright it is itself, in each look; the caption is kept in step, out of sight.
        _lightCaption.Visible = false;
        lightRow.AddChild(_lightDimmer);
        lightRow.AddChild(_lightCaption);
        lightRow.AddChild(new Control { Name = "Between", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        lightRow.AddChild(_lightBrighter);
        SetLightLevel(_lightLevel);

        _gizmo = new ViewGizmo { Name = "GyroBall" };
        _gizmo.Orbit += _rig.OrbitBy;
        _gizmo.Roll += _rig.RollBy;
        _gizmo.Snap += LookAtEnd;
        // A click on the ring flips the model over from that side; an edge or a corner of the view cube looks from between the named sides (P1-ball).
        _gizmo.Flip += _rig.FlipAcross;
        _gizmo.LookFrom += (from, up) => _rig.LookFrom(from, up);
        balls.AddChild(_gizmo);
        SetBallLook(_ballLook);

        // The turn buttons and Spin are in the right edge's Turning part; the rulers, grid and units in its Display part (B3).

        BuildRulerOptions(corner);
        corner.AddChild(BuildScaleWarning());
        SetUnits(Measure.Unit);
        return corner;
    }

    // ---- Rulers and grid: how they look ---------------------------------------------

    private void BuildRulerOptions(Control parent)
    {
        // A window of its own, with a title and a close button, not a panel that goes away at the next click:
        // it stays while a colour is chosen and while the model is turned to see the grid behind it.
        _rulerOptions = new Window
        {
            Name = "RulerOptions",
            Title = "Rulers and grid",
            Visible = false,
            Transient = true,
            Exclusive = false,
            Unresizable = true,
            WrapControls = true,
        };
        _rulerOptions.CloseRequested += () => _rulerOptions.Hide();
        _rulerOptions.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _rulerOptions.Hide();
        };
        parent.AddChild(_rulerOptions);
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _rulerOptions.AddChild(backing);
        MarginContainer margin = new();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) margin.AddThemeConstantOverride(side, 14);
        _rulerOptions.AddChild(margin);
        GridContainer grid = new() { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 8);
        margin.AddChild(grid);

        OptionButton Choice(string label, string tip, System.Action<int> chosen)
        {
            Label name = new() { Text = label, TooltipText = Bones.Ui.Tips.Text(tip), MouseFilter = Control.MouseFilterEnum.Stop };
            grid.AddChild(name);
            OptionButton choice = new() { CustomMinimumSize = new Vector2(190f, 36f), TooltipText = Bones.Ui.Tips.Text(tip), FocusMode = Control.FocusModeEnum.None };
            choice.ItemSelected += index => { if (!_fillingRulerOptions) { chosen((int)index); SaveLayout(); } };
            grid.AddChild(choice);
            return choice;
        }

        _stepChoice = Choice("Numbered marks every", "How far apart the numbered marks of the rulers and the heavier lines of the grid are. Automatic follows the zoom. "
            + "A spacing that would crowd the marks together at the present zoom is set aside until you zoom in",
            index => _rulerSettings.MajorStep = RulerSettings.StepChoices(Measure.Unit)[index]);
        _divisionChoice = Choice("Small steps to each", "How many small steps make up one numbered step",
            index => _rulerSettings.Divisions = RulerSettings.DivisionChoices[index]);
        _gridColourChoice = Choice("Grid colour", "The colour of the grid's lines: one of the named colours for all of them, or your own colours, chosen in the two lines below",
            index => { _rulerSettings.GridColour = index; FillRulerOptions(); });
        ColorPickerButton Pick(string label, string tip, bool heavy)
        {
            Label name = new() { Text = label, TooltipText = Bones.Ui.Tips.Text(tip), MouseFilter = Control.MouseFilterEnum.Stop };
            grid.AddChild(name);
            ColorPickerButton pick = new() { CustomMinimumSize = new Vector2(190f, 36f), TooltipText = Bones.Ui.Tips.Text(tip), FocusMode = Control.FocusModeEnum.None, EditAlpha = false };
            pick.ColorChanged += colour => { if (!_fillingRulerOptions) SetOwnGridColour(heavy, colour); };
            pick.PopupClosed += SaveLayout;
            grid.AddChild(pick);
            return pick;
        }
        _gridHeavyPick = Pick("Grid: heavier lines", "The colour of the grid's heavier lines, at the numbered marks. Press to choose any colour; the grid colour above then reads \"Your own colours\". "
            + "How strongly the lines are drawn is set by the grid strength", heavy: true);
        _gridSmallPick = Pick("Grid: small lines", "The colour of the grid's small lines, between the numbered marks. Press to choose any colour; the grid colour above then reads \"Your own colours\"", heavy: false);
        Label strengthName = new() { Text = "Grid strength", TooltipText = Bones.Ui.Tips.Text("How strongly the grid is drawn. The numbered lines are always heavier than the small ones"), MouseFilter = Control.MouseFilterEnum.Stop };
        grid.AddChild(strengthName);
        _gridStrength = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(190f, 30f), TooltipText = Bones.Ui.Tips.Text(strengthName.TooltipText), FocusMode = Control.FocusModeEnum.None };
        _gridStrength.ValueChanged += value => { if (!_fillingRulerOptions) { _rulerSettings.GridStrength = (float)value; SaveLayout(); } };
        grid.AddChild(_gridStrength);
        _rulerColourChoice = Choice("Ruler colour", "The colour of the rulers' marks and numbers", index => _rulerSettings.RulerColour = index);
        _textSizeChoice = Choice("Ruler numbers", "The size of the numbers on the rulers", index => _rulerSettings.TextSize = index);

        foreach ((string name, _) in RulerSettings.Colours)
        {
            _gridColourChoice.AddItem(name);
            _rulerColourChoice.AddItem(name);
        }
        _gridColourChoice.AddItem(RulerSettings.OwnColoursName);
        foreach (string size in RulerSettings.TextSizes) _textSizeChoice.AddItem(size);
        foreach (int parts in RulerSettings.DivisionChoices) _divisionChoice.AddItem(parts == 0 ? "Automatic" : parts == 1 ? "None" : parts.ToString());

        grid.AddChild(new Label { Text = "Scale of this scan" });
        _scaleOpen = new Button
        {
            Text = "Units and scale…",
            TooltipText = Bones.Ui.Tips.Text("See whether this scan's units are confirmed, confirm or change them, and choose whether the warning shows"),
            CustomMinimumSize = new Vector2(190f, 36f),
            FocusMode = Control.FocusModeEnum.None,
        };
        _scaleOpen.Pressed += () => { _rulerOptions.Hide(); OpenScaleWindow(); };
        grid.AddChild(_scaleOpen);

        grid.AddChild(new Control());
        Button defaults = new() { Text = "Put back the defaults", TooltipText = Bones.Ui.Tips.Text("Automatic spacing, light grey, medium strength, small numbers"), CustomMinimumSize = new Vector2(190f, 36f), FocusMode = Control.FocusModeEnum.None };
        defaults.Pressed += () => { _rulerSettings.Reset(); FillRulerOptions(); SaveLayout(); };
        grid.AddChild(defaults);
        FillRulerOptions();
    }

    /// <summary>Make the options show the settings as they stand, in the unit now shown.</summary>
    private void FillRulerOptions()
    {
        if (_stepChoice == null) return;
        _fillingRulerOptions = true;
        double[] steps = RulerSettings.StepChoices(Measure.Unit);
        _stepChoice.Clear();
        foreach (double step in steps)
            _stepChoice.AddItem(step == 0 ? "Automatic" : $"{step.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} {Measure.NameOf(Measure.Unit)}");
        int chosen = System.Array.FindIndex(steps, s => System.Math.Abs(s - _rulerSettings.MajorStep) < 1e-9);
        if (chosen < 0) { chosen = 0; _rulerSettings.MajorStep = 0; }
        _stepChoice.Select(chosen);
        _divisionChoice.Select(System.Math.Max(0, System.Array.IndexOf(RulerSettings.DivisionChoices, _rulerSettings.Divisions)));
        _gridColourChoice.Select(System.Math.Clamp(_rulerSettings.GridColour, 0, RulerSettings.OwnColours));
        _gridHeavyPick.Color = _rulerSettings.GridHeavyInk;
        _gridSmallPick.Color = _rulerSettings.GridSmallInk;
        _rulerColourChoice.Select(System.Math.Clamp(_rulerSettings.RulerColour, 0, RulerSettings.Colours.Length - 1));
        _textSizeChoice.Select(System.Math.Clamp(_rulerSettings.TextSize, 0, RulerSettings.TextSizes.Length - 1));
        _gridStrength.Value = _rulerSettings.GridStrength;
        if (_rulersButton != null) _rulersButton.SetPressedNoSignal(_rulerSettings.Rulers);
        if (_gridButton != null) _gridButton.SetPressedNoSignal(_rulerSettings.Grid);
        _fillingRulerOptions = false;
    }

    /// <summary>Take a colour of the person's own for the grid's heavier or small lines, as the two colour buttons do.</summary>
    private void SetOwnGridColour(bool heavy, Color colour)
    {
        _rulerSettings.SetOwnGridColour(heavy, colour);
        FillRulerOptions();
        // While the colour window is open the file is written when it closes; a colour set any other way is written now.
        if (!(heavy ? _gridHeavyPick : _gridSmallPick).GetPopup().Visible) SaveLayout();
    }

    /// <summary>
    /// Open the window of choices for the rulers and the grid, under its
    /// button, or at the top right of the model view while that row is
    /// collapsed. Always wholly inside the app's window.
    /// </summary>
    private void OpenRulerOptions()
    {
        FillRulerOptions();
        if (!IsInsideTree()) return;
        if (_rulerOptions.Visible)
        {
            _rulerOptions.GrabFocus();
            return;
        }
        _rulerOptions.ResetSize();
        // First to the middle of the app's window, which is right however the windows are drawn; then moved from there
        // by a step measured inside the app's window, so that nothing depends on where the app's window is on the screen.
        _rulerOptions.PopupCentered();
        Vector2 room = GetViewport().GetVisibleRect().Size, size = _rulerOptions.Size;
        Control beside = _rulerOptionsButton;
        Vector2 wanted = beside.IsVisibleInTree()
            ? beside.GlobalPosition + new Vector2(beside.Size.X - size.X, beside.Size.Y + 40f)
            : _viewArea.GlobalPosition + new Vector2(_viewArea.Size.X - size.X - 16f, 76f);
        // The top edge leaves room for the window's own title.
        wanted = new Vector2(Mathf.Clamp(wanted.X, 8f, Mathf.Max(8f, room.X - size.X - 8f)), Mathf.Clamp(wanted.Y, 40f, Mathf.Max(40f, room.Y - size.Y - 8f)));
        Vector2 middle = (room - size) * 0.5f;
        _rulerOptions.Position += new Vector2I(Mathf.RoundToInt(wanted.X - middle.X), Mathf.RoundToInt(wanted.Y - middle.Y));
    }

    // ---- The light ---------------------------------------------------------------

    private LightBall _lightBall = null!;
    /// <summary>Where the main light comes from to begin with: above, to the right, and in front, so that it rakes across the surface.</summary>
    private static readonly Vector3 DefaultLight = Basis.FromEuler(new Vector3(Mathf.DegToRad(-28f), Mathf.DegToRad(38f), 0f)).Z.Normalized();
    /// <summary>Where the main light comes from, as the viewer sees it: x right, y up, z toward the viewer.</summary>
    private Vector3 _lightDirection = DefaultLight;
    private const float LightTurnPerPixel = 0.008f;
    private Button _lightDimmer = null!, _lightBrighter = null!;
    private Label _lightCaption = null!;
    /// <summary>− and + under the light: on show in the clean rings' look only.</summary>
    private HBoxContainer _lightRow = null!;
    /// <summary>How bright the main light is: 1 is how it starts.</summary>
    private float _lightLevel = 1f;
    private const float LightLevelStep = 0.1f, LightLevelMost = 3f, KeyLightEnergy = 0.85f;

    /// <summary>Make the main light brighter or dimmer. The faint second light and the general glow stay as they are.</summary>
    private void SetLightLevel(float level)
    {
        _lightLevel = Mathf.Round(Mathf.Clamp(level, 0f, LightLevelMost) * 100f) / 100f;
        _keyLight.LightEnergy = KeyLightEnergy * _lightLevel;
        _lightBall.Level = _lightLevel;
        _lightCaption.Text = $"{Mathf.RoundToInt(_lightLevel * 100f)}%";
        _lightDimmer.Disabled = _lightLevel <= 0f;
        _lightBrighter.Disabled = _lightLevel >= LightLevelMost;
        SaveLayout();
    }

    /// <summary>
    /// Put the main light where it shines from this direction. The light
    /// keeps its place as the viewer sees it, so it stays put while the
    /// model is turned under it.
    /// </summary>
    private void SetLight(Vector3 from)
    {
        if (from.LengthSquared() < 1e-8f) return;
        _lightDirection = from.Normalized();
        Vector3 up = Mathf.Abs(_lightDirection.Y) > 0.99f ? Vector3.Back : Vector3.Up;
        _keyLight.Basis = Basis.LookingAt(-_lightDirection, up);
        if (_lightBall != null && _lightBall.Direction.DistanceTo(_lightDirection) > 1e-5f) _lightBall.Direction = _lightDirection;
        RefreshLightRow();
        SaveLayout();
    }

    /// <summary>A drag on the model with Alt held: the light goes the way the pointer goes.</summary>
    private void OnLightDrag(Vector2 pixels)
    {
        Vector3 moved = _lightDirection.Rotated(Vector3.Up, pixels.X * LightTurnPerPixel);
        // Up and down stop at straight above and straight below, so the light cannot tumble over.
        Vector3 sideways = Vector3.Up.Cross(moved);
        if (sideways.LengthSquared() > 1e-6f)
        {
            float height = Mathf.Asin(Mathf.Clamp(moved.Y, -1f, 1f));
            float wanted = Mathf.Clamp(height - pixels.Y * LightTurnPerPixel, -Mathf.Pi * 0.5f + 0.01f, Mathf.Pi * 0.5f - 0.01f);
            Vector3 level = new Vector3(moved.X, 0f, moved.Z).Normalized();
            moved = level * Mathf.Cos(wanted) + Vector3.Up * Mathf.Sin(wanted);
        }
        SetLight(moved);
    }

    // ---- Bookmarks ---------------------------------------------------------------

    private Bones.Ui.BookmarksPanel _bookmarksPanel = null!;
    private BookmarkList _bookmarks = new();
    /// <summary>For the self-test: where bookmarks are kept, in place of the person's own.</summary>
    private string? _bookmarksFileOverride;
    /// <summary>The bookmark last gone to: where "next" and "previous" start from.</summary>
    private string _bookmarkAt = "";
    private readonly Dictionary<string, (ImageTexture Picture, System.DateTime Written)> _bookmarkPictures = new();
    /// <summary>A bookmark with no picture yet that has just been gone to: its picture is taken once the view is still.</summary>
    private string _pictureDue = "";
    private int _pictureWait;

    /// <summary>Bookmarks are the person's own, kept on this computer. Test runs do not touch them.</summary>
    private string BookmarksFile() => _bookmarksFileOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), "bookmarks.json") : "");

    private Control BuildBookmarks()
    {
        _bookmarksPanel = new Bones.Ui.BookmarksPanel { Name = "Bookmarks" };
        _bookmarksPanel.ScanName = scan => _pack?.Specimens.FirstOrDefault(s => s.Id == scan) is { } specimen && _pack.BoneById(specimen.Bone) is { } bone ? _pack.BoneDisplayName(bone) : null;
        // A bookmark keeps the view on show with the view panels open over it (VP-4).
        _bookmarksPanel.ViewOnShow = () => ViewOnShow() is { } view ? view with { Panels = KeepPanels() } : null;
        _bookmarksPanel.PictureOf = BookmarkPicture;
        _bookmarksPanel.Chosen += id => GoToBookmark(id);
        // Open into existing view (D-221, VP-3): the bookmark's scan in a view panel over the scan on show, seen as the bookmark keeps it.
        _bookmarksPanel.OpenInViewWanted += id =>
        {
            if (_bookmarks.Find(id) is not { } bookmark) return;
            if (ScanById(bookmark.Scan) == null) Notice($"{bookmark.Name}: this bookmark's scan is no longer here.");
            else OpenIntoExistingView(bookmark.Scan, bookmark);
        };
        _bookmarksPanel.ListChanged += SaveBookmarks;
        _bookmarksPanel.TourWanted += folder => StartTour(folder);
        _bookmarksPanel.PictureWanted += id => TakeBookmarkPicture(id);
        _bookmarksPanel.LayoutChanged += SaveLayout;
        // Under the person's bookmarks, the groups the app keeps by itself; a scan in one is shown at a click and managed with a right-click.
        _bookmarksPanel.AutoGroups = AutoGroupsNow;
        _bookmarksPanel.ScanChosen += scan => SelectInList(scan);
        _bookmarksPanel.ScanMenuWanted += (scan, at) => OpenScanMenu(scan, at, forList: false);
        _bookmarksPanel.GroupMenuWanted += (_, at) => OpenScanMenu("", at, forList: true);
        // The Bookmarks panel of the left edge: shown in place of the Skeleton, one panel at a time (D-188).
        _bookmarksPanel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _bookmarksPanel.ListChanged += ApplyLeftPage;
        return _bookmarksPanel;
    }

    private void SaveBookmarks()
    {
        try
        {
            _bookmarks.Save(BookmarksFile());
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("The bookmarks could not be saved: " + e.Message);
        }
    }

    private void LoadBookmarks()
    {
        _bookmarks = BookmarkList.Load(BookmarksFile(), out string problem);
        if (problem.Length > 0) GD.PrintErr(problem);
        _bookmarkPictures.Clear();
        _bookmarkAt = "";
        _pictureDue = "";
        // Pictures of bookmarks deleted in an earlier sitting are cleared away now (not at the time, so that Undo still finds them).
        BookmarkPictures.Prune(BookmarksFile(), _bookmarks);
        _bookmarksPanel.Show(_bookmarks);
        _bookmarksPanel.CanAdd = _specimenOnShow != null;
        _bookmarksPanel.CanOpenInView = _specimenOnShow != null;
    }

    /// <summary>The scan on show and the way it is being looked at, as a bookmark keeps it; null when no scan is on show.</summary>
    /// <summary>
    /// Turn the model so that a feature faces the eye: from its own outward
    /// way where it has one, else from the scan's middle out through it. The
    /// turning point and the zoom stay as they are.
    /// </summary>
    private void FaceFeature(Vector3 point, Vector3 way)
    {
        if (_subject == null) return;
        Transform3D toWorld = _subject.GlobalTransform;
        Vector3 from = way.LengthSquared() > 1e-12f ? (toWorld.Basis * way) : toWorld * point - _rig.Pivot;
        _rig.FaceFrom(from);
    }

    // ---- R-50: a scan opens as it was last left, or at its starting view ----------------------

    /// <summary>Open each scan as it was last left (D-180: "scan as you last saw it"); off, each opens at its starting view. Kept in the layout; off in test runs.</summary>
    private bool _openAsLeft = LayoutIsKept;
    /// <summary>The view each scan was last left at on this computer: turn, zoom, where it sat, surface and section. Never in the pack or a model file (hard rule 11).</summary>
    private readonly Dictionary<string, Bones.Ui.BookmarkView> _lastViews = new();
    private static string LastViewsFile => "user://last-views.json";
    /// <summary>Each scan's last view is kept without view panels: they close when another scan opens (answer 2, D-221), and come back only between runs, with the layout (VP-4).</summary>
    private static readonly System.Text.Json.JsonSerializerOptions LastViewsJson = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Remember how the scan on show is being looked at, as it is left (and as the app closes).</summary>
    private void RememberViewOnShow()
    {
        // A study question's view (a close view, a cut, a plain surface) is the question's, not how the person left the scan.
        if (_session != null || _sessionEndOn) return;
        if (_specimenOnShow == null || ViewOnShow() is not { } view) return;
        _lastViews[_specimenOnShow.Id] = view;
        if (!LayoutIsKept) return;
        try
        {
            File.WriteAllText(ProjectSettings.GlobalizePath(LastViewsFile), LastViewsText());
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr($"The scans' last views could not be kept: {e.Message}");
        }
    }

    private string LastViewsText() => System.Text.Json.JsonSerializer.Serialize(_lastViews, LastViewsJson);

    /// <summary>Read the scans' last views back (at start); anything unreadable is left out.</summary>
    private void ReadLastViews(string text)
    {
        _lastViews.Clear();
        try
        {
            if (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Bones.Ui.BookmarkView>>(text, LastViewsJson) is { } read)
                foreach ((string id, Bones.Ui.BookmarkView view) in read)
                    if (view is { Orientation.Length: 4, Centre.Length: 3 } && view.Distance > 0) _lastViews[id] = view;
        }
        catch (System.Text.Json.JsonException)
        {
        }
    }

    private void LoadLastViews()
    {
        if (!LayoutIsKept) return;
        string path = ProjectSettings.GlobalizePath(LastViewsFile);
        if (File.Exists(path)) ReadLastViews(File.ReadAllText(path));
    }

    /// <summary>A scan just shown: with the switch on, put it as it was last left, if it has been seen before.</summary>
    private void OpenAsLeft(Specimen specimen)
    {
        if (!_openAsLeft || !_lastViews.TryGetValue(specimen.Id, out Bones.Ui.BookmarkView? view)) return;
        LookFrom(view, snap: true);
    }

    /// <summary>Look at the scan on show as a kept view has it: its surface and section, then its turn, zoom and centre.</summary>
    private void LookFrom(Bones.Ui.BookmarkView view, bool snap)
    {
        if (SurfaceOfWord(view.Surface) is { } surface) SetSurfaceMode(surface);
        if (SectionPlane.FromWord(view.Section) is { } section) SetSection(section);
        else if (view.Surface.Length > 0 && _section != null) SetSection(null);
        _rig.GoTo(new Quaternion((float)view.Orientation[0], (float)view.Orientation[1], (float)view.Orientation[2], (float)view.Orientation[3]),
            (float)view.Distance, new Vector3((float)view.Centre[0], (float)view.Centre[1], (float)view.Centre[2]), snap);
    }

    private Bones.Ui.BookmarkView? ViewOnShow()
    {
        if (_pack == null || _subject == null || _specimenOnShow is not { } specimen || _pack.BoneById(specimen.Bone) is not { } bone) return null;
        Quaternion q = _rig.Orientation;
        // The point in the centre of the screen, so that a view slid off centre is kept as it was seen.
        Vector3 centre = _rig.ViewCentre;
        return new Bones.Ui.BookmarkView(specimen.Id, _pack.BoneDisplayName(bone), new double[] { q.X, q.Y, q.Z, q.W }, _rig.Distance, new double[] { centre.X, centre.Y, centre.Z },
            SurfaceWord(_surfaceMode), SectionWord());
    }

    /// <summary>Keep the scan on show and the way it is being looked at. Returns the new bookmark, or null if no scan is on show.</summary>
    private Bookmark? AddBookmark() => _bookmarksPanel.AddCurrent();

    /// <summary>
    /// Show a bookmark's scan and go to its view: gliding there when the
    /// scan is already on show, otherwise as soon as the scan is. Returns
    /// false if the scan is no longer there.
    /// </summary>
    private bool GoToBookmark(string id)
    {
        if (_bookmarks.Find(id) is not { } bookmark || _pack == null) return false;
        _bookmarkAt = id;
        LessonSaw("bookmark gone to");
        if (_pack.Specimens.All(s => s.Id != bookmark.Scan))
        {
            ShowNothing($"{bookmark.Name}\nThis bookmark's scan is no longer here.");
            _bookmarksPanel.Select(id);
            return false;
        }

        void LookFromIt(bool snap)
        {
            // The bookmark as it is now: it may have been changed or deleted while its scan was being read.
            if (_bookmarks.Find(id) is not { } now) return;
            // The surface is drawn as it was when the view was kept. A bookmark from before that was kept leaves it as it is.
            if (SurfaceOfWord(now.Surface) is { } surface) SetSurfaceMode(surface);
            // A section kept with the view is laid again. A view kept with none takes away any that is on; a bookmark
            // from before either was kept (it has no surface) leaves things as they are.
            if (SectionPlane.FromWord(now.Section) is { } section) SetSection(section);
            else if (now.Surface.Length > 0 && _section != null) SetSection(null);
            _rig.GoTo(new Quaternion((float)now.Orientation[0], (float)now.Orientation[1], (float)now.Orientation[2], (float)now.Orientation[3]),
                (float)now.Distance, new Vector3((float)now.Centre[0], (float)now.Centre[1], (float)now.Centre[2]), snap);
            // Its view panels (VP-4): a bookmark that keeps panels opens them in place of those open (one turning with the main view keeps
            // its side as the main view glides to the bookmark's view); one that keeps none leaves the panels open as they are.
            if (now.Panels.Count > 0) OpenBookmarkPanels(now);
            // A bookmark with no picture yet (made before pictures were kept, or brought in from a file) gets one now.
            string picture = BookmarkPictures.FileFor(BookmarksFile(), id);
            if (picture.Length > 0 && !File.Exists(picture))
            {
                _pictureDue = id;
                _pictureWait = 0;
            }
        }

        bool onShow = _subject != null && _specimenOnShow?.Id == bookmark.Scan;
        if (onShow) LookFromIt(snap: false);
        else SelectInList(bookmark.Scan, () => LookFromIt(snap: true));
        _bookmarksPanel.Select(id);
        if (_bookmarks.Touch(id)) SaveBookmarks();
        return true;
    }

    /// <summary>Go to the bookmark after (or before) the one last gone to, in the order the list shows them.</summary>
    private bool GoToNeighbourBookmark(bool forward) =>
        _bookmarks.Neighbour(_bookmarkAt, forward) is { } next && GoToBookmark(next.Id);

    /// <summary>
    /// Keys for bookmarks, when no list or box has the keys: Ctrl+D keeps
    /// the view on show; Ctrl+1 to Ctrl+9 go to the bookmark given that
    /// number; Page Down and Page Up go to the next and the previous one.
    /// </summary>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key || _bookmarksPanel == null) return;
        bool control = key.IsCommandOrControlPressed(), handled = false;
        if (LearnKey(key) || TourKey(key) || StudyKey(key) || DisplayKey(key) || BarKey(key) || ViewPanelKey(key)) handled = true;
        else if (control && !key.ShiftPressed && !key.AltPressed && key.Keycode == Key.D) handled = AddBookmark() != null;
        else if (control && !key.ShiftPressed && !key.AltPressed && key.Keycode is >= Key.Key1 and <= Key.Key9)
            handled = _bookmarks.ByKey((int)(key.Keycode - Key.Key0)) is { } wanted && GoToBookmark(wanted.Id);
        else if (!control && !key.ShiftPressed && !key.AltPressed && key.Keycode is Key.Pagedown or Key.Pageup)
            handled = GoToNeighbourBookmark(forward: key.Keycode == Key.Pagedown);
        if (handled) GetViewport().SetInputAsHandled();
    }

    // The pictures: a small view of what each bookmark shows, kept beside the list.

    private const int BookmarkPictureWidth = 320, BookmarkPictureHeight = 240;

    private Texture2D? BookmarkPicture(string id)
    {
        string file = BookmarkPictures.FileFor(BookmarksFile(), id);
        if (file.Length == 0 || !File.Exists(file))
        {
            _bookmarkPictures.Remove(id);
            return null;
        }
        System.DateTime written = File.GetLastWriteTimeUtc(file);
        if (_bookmarkPictures.TryGetValue(id, out (ImageTexture Picture, System.DateTime Written) kept) && kept.Written == written) return kept.Picture;
        Image image = new();
        if (image.Load(file) != Error.Ok || image.IsEmpty()) return null;
        ImageTexture picture = ImageTexture.CreateFromImage(image);
        _bookmarkPictures[id] = (picture, written);
        return picture;
    }

    private SubViewport? _pictureView;
    private Camera3D? _pictureCamera;
    private Godot.Environment? _pictureEnvironment;
    /// <summary>Pictures being drawn for bookmarks: by the small view of the window's own scene, or by one laid in a view panel's world for a bookmark of its view (VP-4).</summary>
    private readonly List<(string Id, string File, int Frames, SubViewport View)> _picturesBeingTaken = new();

    /// <summary>
    /// Take a small picture of the model as it is being looked at now, to
    /// keep as a bookmark's picture. It is drawn by a second, small view
    /// of the same scene from the same place, so it shows the model and
    /// its features without the window's buttons and sections. The file
    /// is written a frame or two later. Returns false when there is
    /// nothing to take a picture of (a run with no window, say).
    /// </summary>
    private bool TakeBookmarkPicture(string id)
    {
        string file = BookmarkPictures.FileFor(BookmarksFile(), id);
        if (file.Length == 0 || _subject == null || DisplayServer.GetName() == "headless") return false;
        if (_pictureView == null)
        {
            // Drawn at twice the size kept, then scaled down, for clean edges.
            _pictureView = new SubViewport
            {
                Name = "BookmarkPicture",
                Size = new Vector2I(BookmarkPictureWidth * 2, BookmarkPictureHeight * 2),
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
                Msaa3D = Viewport.Msaa.Msaa4X,
                GuiDisableInput = true,
            };
            // The window's backdrop is a layer of its own that this small view does not have: a plain backdrop of the same tone stands in.
            _pictureEnvironment = (Godot.Environment)_environment.Duplicate();
            _pictureEnvironment.BackgroundMode = Godot.Environment.BGMode.Color;
            _pictureEnvironment.BackgroundColor = Bones.Ui.Look.ViewDark;
            _pictureCamera = new Camera3D { Name = "Camera", Environment = _pictureEnvironment, Current = true };
            _pictureView.AddChild(_pictureCamera);
            AddChild(_pictureView);
        }
        Camera3D eye = _rig.Camera;
        _pictureCamera!.GlobalTransform = eye.GlobalTransform;
        _pictureCamera.Projection = eye.Projection;
        _pictureCamera.Size = eye.Size;
        _pictureCamera.Fov = eye.Fov;
        _pictureCamera.Near = eye.Near;
        _pictureCamera.Far = eye.Far;
        _pictureEnvironment!.SsaoRadius = _environment.SsaoRadius;
        _pictureEnvironment.SsaoEnabled = _environment.SsaoEnabled;
        _pictureEnvironment.SsaoIntensity = _environment.SsaoIntensity;
        _pictureEnvironment.SsaoPower = _environment.SsaoPower;
        _pictureEnvironment.SsaoLightAffect = _environment.SsaoLightAffect;
        _pictureView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _picturesBeingTaken.RemoveAll(p => p.Id == id);
        _picturesBeingTaken.Add((id, file, 0, _pictureView));
        return true;
    }

    /// <summary>
    /// A bookmark of a view panel's view (VP-4) takes its picture from the
    /// panel: a small view laid in the panel's own world, its eye where the
    /// panel's is, so that it shows what the panel shows (its scan, its marks
    /// and its own display). The view goes once the picture is written.
    /// </summary>
    private bool TakeBookmarkPicture(string id, ViewPanel from)
    {
        string file = BookmarkPictures.FileFor(BookmarksFile(), id);
        if (file.Length == 0 || !_viewPanels.Contains(from) || DisplayServer.GetName() == "headless") return false;
        SubViewport view = new()
        {
            Name = "BookmarkPicture",
            Size = new Vector2I(BookmarkPictureWidth * 2, BookmarkPictureHeight * 2),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = Viewport.Msaa.Msaa4X,
            GuiDisableInput = true,
        };
        Godot.Environment environment = (Godot.Environment)from.OwnEnvironment.Duplicate();
        environment.BackgroundMode = Godot.Environment.BGMode.Color;
        environment.BackgroundColor = Bones.Ui.Look.ViewDark;
        Camera3D eye = from.Rig.Camera;
        Camera3D camera = new() { Name = "Camera", Environment = environment, Projection = eye.Projection, Size = eye.Size, Fov = eye.Fov, Near = eye.Near, Far = eye.Far, Current = true };
        view.AddChild(camera);
        // Under the panel's own view: it draws the panel's world.
        from.View.AddChild(view);
        camera.GlobalTransform = eye.GlobalTransform;
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _picturesBeingTaken.RemoveAll(p => p.Id == id);
        _picturesBeingTaken.Add((id, file, 0, view));
        return true;
    }

    /// <summary>Pictures asked for a frame or two ago have been drawn: write them to their files and show them in the list.</summary>
    private void PollPicturesBeingTaken()
    {
        if (_picturesBeingTaken.Count == 0) return;
        for (int i = _picturesBeingTaken.Count - 1; i >= 0; i--)
        {
            (string id, string file, int frames, SubViewport view) = _picturesBeingTaken[i];
            // A panel closed meanwhile took its picture's view with it.
            if (!IsInstanceValid(view))
            {
                _picturesBeingTaken.RemoveAt(i);
                continue;
            }
            if (frames < 2)
            {
                _picturesBeingTaken[i] = (id, file, frames + 1, view);
                continue;
            }
            _picturesBeingTaken.RemoveAt(i);
            // One laid in a panel's world for this picture alone goes once it has been read.
            bool own = view != _pictureView;
            if (_bookmarks.Find(id) == null)
            {
                if (own) view.QueueFree();
                continue;
            }
            try
            {
                Image? picture = view.GetTexture()?.GetImage();
                if (own) view.QueueFree();
                if (picture == null || picture.IsEmpty()) continue;
                picture.Resize(BookmarkPictureWidth, BookmarkPictureHeight, Image.Interpolation.Lanczos);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (picture.SavePng(file) != Error.Ok) continue;
                _bookmarkPictures.Remove(id);
                _bookmarksPanel.RefreshPicture(id);
            }
            catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
            {
                GD.PrintErr("A bookmark's picture could not be kept: " + e.Message);
            }
        }
    }

    /// <summary>A bookmark gone to that has no picture gets one, once its scan is on show and the view has come to rest on it.</summary>
    private void PollBookmarkPicture()
    {
        PollPicturesBeingTaken();
        if (_pictureDue.Length == 0) return;
        if (_bookmarks.Find(_pictureDue) is not { } bookmark)
        {
            _pictureDue = "";
            return;
        }
        if (ScanIsLoading || _rig.IsMoving)
        {
            _pictureWait = 0;
            return;
        }
        // A few frames more, so that what is on screen is the view at rest.
        if (++_pictureWait < 4) return;
        string id = _pictureDue;
        _pictureDue = "";
        // Only if the view is still the bookmark's own: the person may have turned the model meanwhile.
        if (ViewOnShow() is not { } view) return;
        Bookmark now = new() { Scan = view.Scan, Orientation = view.Orientation, Distance = view.Distance, Centre = view.Centre };
        if (!BookmarkList.SameView(bookmark, now)) return;
        TakeBookmarkPicture(id);
    }

    // ---- Scale: are this scan's units confirmed? ---------------------------------------

    /// <summary>The scan last shown, to open on next time.</summary>
    private string _lastScan = "";
    /// <summary>Scans whose scale warning the person has put away, on this computer.</summary>
    private readonly HashSet<string> _scaleWarningHidden = new();
    /// <summary>Off in test runs except where the warning itself is being tested, so that figures elsewhere read as they always did.</summary>
    private bool _scaleWarnings = true;
    private Button _scaleBadge = null!, _scaleOpen = null!;
    private AcceptDialog? _scaleWindow;
    private Label _scaleStatus = null!, _scaleWho = null!;
    private OptionButton _scaleUnits = null!;
    private Button _scaleConfirm = null!, _scaleUnconfirm = null!, _scaleReset = null!;
    private CheckBox _scaleHide = null!;
    private static readonly (string Unit, string Label)[] ScaleUnitChoices = { ("mm", "Millimetres"), ("cm", "Centimetres"), ("m", "Metres"), ("in", "Inches") };

    /// <summary>What is known of the scale of the scan on show; null when no scan is.</summary>
    private ModelScale? ScaleOnShow() => _specimenOnShow != null ? _modelPanel.Model?.Product.Scale : null;

    /// <summary>May the person at the keys settle this scan's units? The pack's builders may, and anyone may for a scan of their own.</summary>
    private bool MaySettleScale() => _modelPanel.Model is { Authoring: true };

    /// <summary>
    /// Put a model's scale in force for everything that shows a size: the
    /// figures, the rulers and the grid. While the scale is not confirmed
    /// (and the warning has not been put away for this scan) the rulers
    /// take the warning colour, every figure is marked, and a button under
    /// the rulers' switches says why. Returns true if anything changed.
    /// </summary>
    private bool UseScale(ModelScale? scale, string scanId)
    {
        double factor = scale?.Factor ?? 1.0;
        bool warn = _scaleWarnings && scale is { Confirmed: false } && !_scaleWarningHidden.Contains(scanId);
        bool changed = System.Math.Abs(Measure.ModelScale - factor) > 1e-12 || Measure.ScaleUnconfirmed != warn;
        Measure.ModelScale = factor;
        Measure.ScaleUnconfirmed = warn;
        if (_rulers != null) _rulers.Unconfirmed = warn;
        if (_scaleBadge != null)
        {
            _scaleBadge.Visible = warn;
            if (scale != null) _scaleBadge.TooltipText = Bones.Ui.Tips.Text(ScaleWarningWords(scale) + " Press to confirm or change the units, or to put this warning away.");
        }
        if (_scaleOpen != null) _scaleOpen.Disabled = scale == null;
        return changed;
    }

    private static string ScaleWarningWords(ModelScale scale) =>
        $"This scan's units cannot be confirmed, so its sizes cannot be relied on. Lengths and areas are shown as if its file were in {UnitsInFile.Word(scale.Units)}, and are marked{Measure.UnconfirmedMark}."
        + (scale.Note.Length > 0 ? " " + scale.Note : "");

    private Control BuildScaleWarning()
    {
        _scaleBadge = new Button
        {
            Name = "ScaleWarning",
            Text = "Scale not confirmed",
            Visible = false,
            CustomMinimumSize = new Vector2(0f, 34f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            FocusMode = Control.FocusModeEnum.None,
        };
        Bones.Ui.Look.FontSize(_scaleBadge, 14);
        foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            _scaleBadge.AddThemeColorOverride(state, Rulers.WarningInk);
        _scaleBadge.Pressed += OpenScaleWindow;
        return _scaleBadge;
    }

    /// <summary>The longest side of the scan on show, in its stored units.</summary>
    private double LongestSideOnShow()
    {
        if (_subject == null || _meshes.Count == 0) return 0;
        Vector3 size = MeasureBounds().Size;
        return System.Math.Max(size.X, System.Math.Max(size.Y, size.Z));
    }

    private void OpenScaleWindow()
    {
        if (ScaleOnShow() == null) return;
        if (_scaleWindow == null)
        {
            _scaleWindow = new AcceptDialog { Name = "UnitsAndScale", Unresizable = false, Title = "Units and scale", OkButtonText = "Close", Size = new Vector2I(620, 430) };
            VBoxContainer box = new();
            box.AddThemeConstantOverride("separation", 10);
            _scaleWindow.AddChild(box);
            _scaleStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(580f, 0f) };
            box.AddChild(_scaleStatus);
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 8);
            box.AddChild(row);
            row.AddChild(new Label { Text = "The file is in" });
            _scaleUnits = new OptionButton
            {
                CustomMinimumSize = new Vector2(330f, 36f),
                TooltipText = Bones.Ui.Tips.Text("The units the scan's file was written in. Each choice says how long the scan's longest side would then be: pick the one that gives the bone its real size"),
            };
            row.AddChild(_scaleUnits);
            _scaleConfirm = new Button
            {
                Text = "Confirm",
                CustomMinimumSize = new Vector2(110f, 36f),
                TooltipText = Bones.Ui.Tips.Text("Record that you have checked these units and that they give the scan its real size. Every size shown for this scan follows from them. The scan itself is not changed, and Undo takes this back"),
            };
            _scaleConfirm.Pressed += ConfirmScaleFromWindow;
            row.AddChild(_scaleConfirm);
            HBoxContainer back = new() { Name = "TakeBack" };
            back.AddThemeConstantOverride("separation", 8);
            box.AddChild(back);
            _scaleUnconfirm = new Button
            {
                Name = "Unconfirm", Text = "Unconfirm the units", CustomMinimumSize = new Vector2(190f, 36f), FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text("Take the confirmation back, keeping the units as they are: the scan counts as unconfirmed again, the rulers take the warning colour and every figure is marked until the units are confirmed anew. Undo takes this back"),
            };
            _scaleUnconfirm.Pressed += () => UnconfirmScale(resetUnits: false);
            back.AddChild(_scaleUnconfirm);
            _scaleReset = new Button
            {
                Name = "ResetUnits", Text = "Reset the units", CustomMinimumSize = new Vector2(160f, 36f), FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text("Put the units back to those the scan was brought in with, unconfirmed: every size goes back to what it was before anyone changed the units. Undo takes this back"),
            };
            _scaleReset.Pressed += () => UnconfirmScale(resetUnits: true);
            back.AddChild(_scaleReset);
            _scaleWho = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(580f, 0f) };
            _scaleWho.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
            box.AddChild(_scaleWho);
            _scaleHide = new CheckBox
            {
                Text = "Do not warn about this scan on this computer",
                TooltipText = Bones.Ui.Tips.Text("Put the warning away for this scan: the rulers go back to their own colour and figures lose their mark. The scan stays unconfirmed, and this window still says so"),
            };
            _scaleHide.Toggled += hidden => HideScaleWarning(_specimenOnShow?.Id ?? "", hidden);
            box.AddChild(_scaleHide);
            AddChild(_scaleWindow);
        }
        FillScaleWindow();
        _scaleWindow.PopupCentered();
    }

    private void FillScaleWindow()
    {
        if (_scaleWindow == null || ScaleOnShow() is not { } scale || _specimenOnShow is not { } specimen) return;
        string name = _pack?.BoneById(specimen.Bone) is { } bone ? _pack.BoneDisplayName(bone) : specimen.Id;
        string state = scale.ConfirmedBy == ModelScale.ByFile ? "Confirmed by the scan's file."
            : scale.ConfirmedBy == ModelScale.ByPerson ? "Confirmed by a person."
            : "Not confirmed.";
        _scaleStatus.Text = $"{name}\n{state} {scale.Note}".Trim();
        double longest = LongestSideOnShow(), importedAs = ImportRules.MillimetresPer(scale.ImportedAs);
        _scaleUnits.Clear();
        foreach ((string unit, string label) in ScaleUnitChoices)
        {
            // Sizes here are plain figures, without the mark: the window is where the mark is explained.
            double millimetres = importedAs > 0 ? longest * ImportRules.MillimetresPer(unit) / importedAs : longest;
            _scaleUnits.AddItem(longest > 0 ? $"{label}: longest side {Measure.Show(millimetres, Measure.Unit)}" : label);
        }
        _scaleUnits.Select(System.Math.Max(0, System.Array.FindIndex(ScaleUnitChoices, c => c.Unit == UnitsInFile.ShortName(scale.Units))));
        bool may = MaySettleScale();
        _scaleUnits.Disabled = !may;
        _scaleConfirm.Disabled = !may;
        _scaleUnconfirm.Disabled = !may || !scale.Confirmed;
        _scaleReset.Disabled = !may || (!scale.Confirmed && UnitsInFile.ShortName(scale.Units) == UnitsInFile.ShortName(scale.ImportedAs));
        _scaleWho.Text = may
            ? "Check the longest side against the real bone or the source's own figures, choose the units that match, and press Confirm."
            : "Only the people who prepare the collection can confirm this scan's units. You can put the warning away for yourself.";
        _scaleHide.SetPressedNoSignal(_scaleWarningHidden.Contains(specimen.Id));
        _scaleHide.Disabled = scale.Confirmed;
    }

    private void ConfirmScaleFromWindow() => ConfirmScale(ScaleUnitChoices[System.Math.Clamp(_scaleUnits.Selected, 0, ScaleUnitChoices.Length - 1)].Unit);

    /// <summary>Record that a person has checked the units of the scan on show. Returns false if they may not, or no scan is on show.</summary>
    private bool ConfirmScale(string units)
    {
        if (ScaleOnShow() is not { } scale || !MaySettleScale() || ImportRules.MillimetresPer(units) <= 0) return false;
        ModelScale settled = scale.Copy();
        settled.Units = UnitsInFile.ShortName(units);
        settled.ConfirmedBy = ModelScale.ByPerson;
        settled.Note = $"Units ({UnitsInFile.Word(units)}) confirmed by a person on {System.DateTime.Now:yyyy-MM-dd}."
            + (settled.Units != UnitsInFile.ShortName(settled.ImportedAs) ? $" The scan was brought in as {UnitsInFile.Word(settled.ImportedAs)}; sizes are corrected when shown." : "");
        bool done = _modelPanel.SetScale(settled, "confirm the scan's units");
        FillScaleWindow();
        return done;
    }

    /// <summary>
    /// Take the confirmation of the units of the scan on show back: it counts as
    /// unconfirmed again. With <paramref name="resetUnits"/> the units also go back
    /// to those the scan was brought in with. Returns false if the person may not,
    /// no scan is on show, or there is nothing to take back.
    /// </summary>
    private bool UnconfirmScale(bool resetUnits)
    {
        if (ScaleOnShow() is not { } scale || !MaySettleScale()) return false;
        string broughtIn = UnitsInFile.ShortName(scale.ImportedAs);
        if (!scale.Confirmed && (!resetUnits || UnitsInFile.ShortName(scale.Units) == broughtIn)) return false;
        ModelScale settled = scale.Copy();
        settled.ConfirmedBy = "";
        if (resetUnits) settled.Units = broughtIn;
        settled.Note = resetUnits
            ? $"Units put back to {UnitsInFile.Word(settled.ImportedAs)}, as the scan was brought in, on {System.DateTime.Now:yyyy-MM-dd}; not confirmed."
            : $"Units ({UnitsInFile.Word(settled.Units)}) not confirmed: the confirmation was taken back on {System.DateTime.Now:yyyy-MM-dd}.";
        bool done = _modelPanel.SetScale(settled, resetUnits ? "reset the scan's units" : "take the units' confirmation back");
        // The warning shows again for this scan: it was put away, if at all, for a scale that has now changed.
        if (done && _specimenOnShow is { } specimen) HideScaleWarning(specimen.Id, false);
        FillScaleWindow();
        return done;
    }

    /// <summary>Put the scale warning away for a scan on this computer, or bring it back.</summary>
    private void HideScaleWarning(string scanId, bool hidden)
    {
        if (scanId.Length == 0 || !(hidden ? _scaleWarningHidden.Add(scanId) : _scaleWarningHidden.Remove(scanId))) return;
        if (!_layoutLoading && LayoutIsKept) SaveLayout();
        if (_specimenOnShow?.Id == scanId && ScaleOnShow() is { } scale && UseScale(scale, scanId)) _modelPanel.RefreshFigures();
    }

    // ---- Units -------------------------------------------------------------------

    /// <summary>Show every length and area in millimetres or in inches. Nothing stored changes: scans and features stay in millimetres.</summary>
    private void SetUnits(LengthUnit unit)
    {
        // A spacing chosen in the other unit means nothing in this one: the zoom decides again.
        if (unit != Measure.Unit && !_layoutLoading) _rulerSettings.MajorStep = 0;
        Measure.Unit = unit;
        if (_unitsChoice != null) _unitsChoice.On = unit == LengthUnit.Inches ? 1 : 0;
        FillRulerOptions();
        // The colour map's typed range is shown in the unit on show.
        if (_mapRangeWindow != null) FillMapRangeWindow();
        if (_modelPanel != null)
        {
            _modelPanel.RefreshFigures();
            SaveLayout();
        }
    }

    /// <summary>The turn buttons under the gyro ball; they fold away together.</summary>
    private Control BuildTurnButtons()
    {
        // Named for the help's picture of them (spin.md).
        VBoxContainer box = new() { Name = "TurnButtons", MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 6);

        // Quarter turns, for stepping round a model exactly.
        GridContainer turns = new() { Columns = 3, MouseFilter = Control.MouseFilterEnum.Ignore };
        turns.AddThemeConstantOverride("h_separation", 4);
        turns.AddThemeConstantOverride("v_separation", 4);
        box.AddChild(turns);
        const float quarter = Mathf.Pi * 0.5f;
        AddTurn(turns, "Turn left", "Turn the model a quarter turn to the left", () => _rig.TurnBy(quarter, 0f, 0f));
        AddTurn(turns, "Tip up", "Tip the model a quarter turn upward", () => _rig.TurnBy(0f, quarter, 0f));
        AddTurn(turns, "Turn right", "Turn the model a quarter turn to the right", () => _rig.TurnBy(-quarter, 0f, 0f));
        AddTurn(turns, "Roll left", "Roll the view a quarter turn anticlockwise", () => _rig.TurnBy(0f, 0f, -quarter));
        AddTurn(turns, "Tip down", "Tip the model a quarter turn downward", () => _rig.TurnBy(0f, -quarter, 0f));
        AddTurn(turns, "Roll right", "Roll the view a quarter turn clockwise", () => _rig.TurnBy(0f, 0f, quarter));

        // Half turns: to see the other side of the model at once.
        HBoxContainer flips = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        flips.AddThemeConstantOverride("separation", 4);
        box.AddChild(flips);
        AddTurn(flips, "Flip sideways", "Turn the model half a turn about its upright: see its other side", () => _rig.TurnBy(Mathf.Pi, 0f, 0f), wide: true);
        AddTurn(flips, "Flip over", "Turn the model half a turn top over bottom", () => _rig.TurnBy(0f, Mathf.Pi, 0f), wide: true);

        Button reset = new()
        {
            Text = "Reset orientation",
            TooltipText = Bones.Ui.Tips.Text("Turn the model back to the view it starts in, keeping the zoom. (Reset, below, puts the zoom and centre back as well.)"),
            CustomMinimumSize = new Vector2(0f, 40f),
            FocusMode = Control.FocusModeEnum.None,
        };
        Bones.Ui.Look.FontSize(reset, 14);
        reset.Pressed += () => _rig.ResetOrientation();
        box.AddChild(reset);

        HBoxContainer spin = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        spin.AddThemeConstantOverride("separation", 4);
        box.AddChild(spin);
        Button slower = SmallButton("−", () => SetSpinSeconds(_spinTurnSeconds * 1.5f));
        _spinButton = new Button
        {
            Text = "Spin",
            ToggleMode = true,
            CustomMinimumSize = new Vector2(0f, 40f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.None,
        };
        Bones.Ui.Look.FontSize(_spinButton, 14);
        // Its right-click chooses the direction (R-02).
        _spinButton.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } click)
            {
                OpenSpinMenu(_spinButton.GetScreenPosition() + click.Position);
                _spinButton.AcceptEvent();
            }
        };
        Button faster = SmallButton("+", () => SetSpinSeconds(_spinTurnSeconds / 1.5f));
        slower.SetMeta("role", "slower");
        faster.SetMeta("role", "faster");
        spin.AddChild(slower);
        spin.AddChild(_spinButton);
        spin.AddChild(faster);
        _spinSlower = slower;
        _spinFaster = faster;
        // Its four ways across the screen as buttons under it, and the rest of its directions (D-212).
        box.AddChild(BuildSpinWays());
        SetSpinSeconds(_spinTurnSeconds);
        return box;
    }

    private Button _spinSlower = null!, _spinFaster = null!;

    private static Button SmallButton(string text, System.Action onPressed)
    {
        Button button = new() { Text = text, CustomMinimumSize = new Vector2(40f, 40f), FocusMode = Control.FocusModeEnum.None };
        Bones.Ui.Look.FontSize(button, 18);
        button.Pressed += onPressed;
        return button;
    }

    /// <summary>Set how long the turntable takes over one turn; shorter is faster.</summary>
    private void SetSpinSeconds(float seconds)
    {
        _spinTurnSeconds = Mathf.Clamp(seconds, FastestSpin, SlowestSpin);
        string pace = $"one turn in {_spinTurnSeconds:0.#} seconds";
        RefreshSpinTips();
        _spinSlower.TooltipText = Bones.Ui.Tips.Text($"Spin more slowly (now {pace})");
        _spinFaster.TooltipText = Bones.Ui.Tips.Text($"Spin faster (now {pace})");
        _spinSlower.Disabled = _spinTurnSeconds >= SlowestSpin;
        _spinFaster.Disabled = _spinTurnSeconds <= FastestSpin;
        SaveLayout();
    }

    private static void AddTurn(Container parent, string text, string tip, System.Action onPressed, bool wide = false)
    {
        Button button = new()
        {
            Text = text,
            TooltipText = Bones.Ui.Tips.Text(tip),
            CustomMinimumSize = new Vector2(62f, 34f),
            // In the Turning part they share its width.
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.None,
        };
        Bones.Ui.Look.FontSize(button, 13);
        button.Pressed += onPressed;
        parent.AddChild(button);
    }

    /// <summary>The scan's six named views, three to a row, in the right edge's Turning part.</summary>
    private void BuildViewButtons(Container buttons)
    {
        for (int i = 0; i < 6; i++)
        {
            int end = i;
            Button button = new()
            {
                CustomMinimumSize = new Vector2(0f, 34f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                ClipText = true,
                FocusMode = Control.FocusModeEnum.None,
            };
            Bones.Ui.Look.FontSize(button, 14);
            button.Pressed += () => LookAtEnd(end);
            buttons.AddChild(button);
            _viewButtons[i] = button;
        }
    }

    private void BuildModelPanel(Container row)
    {
        _modelPanel = new ModelPanel { Name = "ModelPanel" };
        _rightDock = new Bones.Ui.SidePanel("View and measurements", onLeft: false, _modelPanel, 400f) { Name = "FeaturesSection" };
        _rightDock.LayoutChanged += SaveLayout;
        // A right-click on the panel opens the window's menu; the scan's own lines are on the model's menu (M13: the panel's heading holds its title and » only).
        _rightDock.MenuWanted += _ => OpenWindowMenu(GetViewport().GetMousePosition());
        row.AddChild(_rightDock);
        // Its parts: On now, Display, Turning, Measurements, Points and notes, About this scan, Set up (B3).
        BuildRightEdge();
        _rightDock.CollapsedChanged += PollPanelKey;
        _modelPanel.LayoutChanged += SaveLayout;
        _modelPanel.PaintChanged += painted =>
        {
            _annotationLayer.LivePaintId = _modelPanel.PaintingId;
            _annotationLayer.LivePaint = _modelPanel.LivePaint;
            _annotationLayer.UpdatePaint(painted, MarkSurface, painted.Id == _modelPanel.SelectedId);
        };
        _modelPanel.CameraAxes = () => (_rig.ViewBasis.Z, _rig.ViewBasis.Y);
        _modelPanel.Surface = () => MarkSurface;
        _modelPanel.Changed += OnModelChanged;
        WireColours();
        WireKeys();
        WireHelp();
        _modelPanel.Changed += OnChecklistModelChanged;
        _modelPanel.LandmarkMarked += OnLandmarkMarked;
        _modelPanel.PromptChanged += RefreshToolHint;
        // Going to a feature turns the model so the feature faces the eye; the scan stays where it is and turns about the same point (D-169).
        _modelPanel.Focus += (point, way) => FaceFeature(point, way);
        _modelPanel.TurnAbout += point => { if (_subject != null) _rig.SetPivot(_subject.GlobalTransform * point); };
        _modelPanel.SideChange += OnSideChange;
        _modelPanel.RemoveConfirmed += OnRemoveConfirmed;
        _modelPanel.AssignWanted += OpenAssign;
        _modelPanel.SurfaceNeeded += EnsureSurface;
        _modelPanel.TableWanted += OpenMeasurementTable;
        // A feature's right-click is one of the window's menus, so that it has their look and its colours as one row (M12-chosen).
        _modelPanel.MenuOpener = (_, at) => _bar.OpenAt(_featureMenu, at);
        _modelPanel.MenuShownNow = () => _featureMenu >= 0 && _bar.OpenMenu == _featureMenu;
        _modelPanel.MenuCloser = () => { if (_featureMenu >= 0 && _bar.OpenMenu == _featureMenu) _bar.Close(); };
        _modelPanel.MagnifierOn = () => _loupeOn;
        _modelPanel.MagnifierWanted += () => SetLoupe(!_loupeOn);
        _modelPanel.CopyWanted += feature => CopyFigures(new[] { feature });
        _modelPanel.SectionWanted += LayKeptSection;
        _modelPanel.SectionOutlineWanted += SaveKeptSectionOutline;
        _modelPanel.SectionOutlineSavable = kept => SectionPlane.FromWord(kept.Section) is { IsBox: false };
        _modelPanel.SectionValue = kept => _annotationLayer.SectionValueOf(kept, _surface);
        _modelPanel.SectionDetails = KeptSectionDetails;

        _annotationLayer = new AnnotationLayer { Name = "Annotations", Labels = _labels };
        AddChild(_annotationLayer);
        // With the names covered, a click on a covered name shows it and chooses nothing.
        _labels.Chosen += id => { if (!CoverShow(id)) _modelPanel.Select(id); };
        _labels.Moved += (id, place) => _modelPanel.SetLabel(id, place);
        _labels.MenuWanted += (id, where) => _modelPanel.OpenMenu(id, where);
        _labels.EditWanted += id => { if (CoverShow(id)) return; _rightDock.Collapsed = false; _modelPanel.BeginEdit(id); };
    }

    // ---- The model on show ------------------------------------------------------

    private string NotesFolder() =>
        _notesFolderOverride ?? Path.Combine(OS.GetUserDataDir(), "notes", _pack?.Info.Id is { Length: > 0 } id ? id : "pack");

    /// <summary>Load the settings and annotations for the scan on show, or clear them when there is none.</summary>
    private void ShowModelFor(Specimen? specimen)
    {
        // Features still waiting to be written into the model file of the scan being left went in as it left (ClearSubject).
        _embedAt = -1;
        _exportWaiting = "";
        _specimenOnShow = specimen;
        if (_bookmarksPanel != null) _bookmarksPanel.CanAdd = _bookmarksPanel.CanOpenInView = specimen != null;
        _modelPanel.SubjectRadius = _subjectRadius;
        _surface = null;
        _surfaceCancel?.Cancel();
        _surfaceTask = null;
        _surfaceFor = null;
        // A scan kept ready comes back with the surface worked out for it last time.
        if (specimen != null && _subject != null && _subjectScan is { Surface: { } keptSurface } && _subjectScan.Root == _subject)
        {
            _surface = keptSurface;
            _surfaceFor = _subject;
        }

        if (specimen == null || _pack?.BoneById(specimen.Bone) is not { } bone)
        {
            UseScale(null, "");
            _modelPanel.ShowModel(null, IsAuthoring());
            ChecklistForScan();
            RefreshViews(goHome: false);
            DrawAnnotations();
            return;
        }

        string productPath = ModelSettingsStore.PathFor(_pack.DirectoryOf(specimen), specimen);
        ModelSettings product = ModelSettingsStore.Load(productPath, out string problem);
        if (problem.Length > 0) GD.PrintErr($"Model settings for '{specimen.Id}': {problem}");
        if (product.TermSet.Length == 0)
        {
            // Nothing chosen yet: start from the names that fit where this bone sits.
            product.TermSet = AnatomicalFrame.DefaultTermSet(_pack, bone);
            product.Labels = AnatomicalFrame.LabelsFor(product.TermSet, bone.Side);
        }

        // A person's own scan is theirs to set up and mark, whoever they are.
        bool isOwn = _pack.IsOwn(specimen);
        bool authoring = IsAuthoring() || isOwn;
        string ownPath = Path.Combine(NotesFolder(), specimen.Id + ".json");
        ModelSettings own = authoring ? new ModelSettings() : ModelSettingsStore.Load(ownPath, out _);

        // Figures are written as the model is shown, so its scale is in force first.
        UseScale(product.Scale, specimen.Id);
        _lastScan = specimen.Id;
        if (!_layoutLoading && LayoutIsKept) SaveLayout();
        _modelPanel.ShowModel(new ModelContext
        {
            Specimen = specimen,
            Bone = bone,
            BoneName = _pack.BoneDisplayName(bone),
            Product = product,
            Own = own,
            Authoring = authoring,
            IsOwn = isOwn,
            ProductPath = productPath,
            OwnPath = ownPath,
        }, authoring);
        ChecklistForScan();

        RefreshViews(goHome: true);
        OpenAsLeft(specimen);
        if (_modelPanel.AllAnnotations().Any(a => a.Kind != AnnotationKind.Point)) EnsureSurface();
        DrawAnnotations();
        // A model file whose features are missing or out of date is brought up to date.
        if (authoring) ScheduleEmbed();
    }

    private ModelOrientation? OrientationOnShow() => _modelPanel.Model?.Views.Orientation;

    /// <summary>Give the view buttons and the gyro ball this model's names, or plain axes if it has none yet.</summary>
    private void RefreshViews(bool goHome)
    {
        ModelSettings? settings = _modelPanel.Model?.Views;
        // A bone being put in position (a study question): until it is answered, the way it sits is kept from the ball, the named views and the direction marks. A bone that is asked, or its side: so are their names, which would tell it.
        bool hidden = StudyHidesViews || StudyHidesDirections;
        UseDirectionsOf(hidden ? null : settings, _modelPanel.Model?.Bone.Side ?? Side.Midline);
        if (!hidden && settings?.Orientation is { } orientation)
        {
            Vector3[] ends = AnatomicalFrame.Directions.Select(d => V(AnatomicalFrame.DirectionOf(orientation, d))).ToArray();
            string[] names = AnatomicalFrame.Directions.Select(settings.Labels.Of).ToArray();
            _gizmo.SetEnds(ends, names, named: true);
            for (int i = 0; i < 6; i++)
            {
                _viewButtons[i].Text = names[i];
                _viewButtons[i].Disabled = false;
                _viewButtons[i].TooltipText = Bones.Ui.Tips.Text($"Look at the {names[i].ToLowerInvariant()} side");
            }
        }
        else
        {
            _gizmo.SetEnds(PlainEnds, PlainNames, named: false);
            string[] waiting = settings == null || hidden
                ? new[] { "", "", "", "", "", "" }
                : AnatomicalFrame.Directions.Select(settings.Labels.Of).ToArray();
            for (int i = 0; i < 6; i++)
            {
                _viewButtons[i].Text = waiting[i].Length > 0 ? waiting[i] : "-";
                _viewButtons[i].Disabled = true;
                _viewButtons[i].TooltipText = Bones.Ui.Tips.Text(settings == null ? "One of the scan's six named views: there is no scan on show"
                    : hidden ? "One of the scan's six named views: its name comes back once the question is answered" : "One of the scan's six named views. This scan's views have not been set up yet: the Set up page names them");
            }
        }
        // The view it starts from is its own from the front, whether or not the names are kept back; a bone being put in position starts turned away instead.
        if (!StudyHidesViews && settings?.Orientation is { } sits)
        {
            (double[] from, double[] up) = AnatomicalFrame.ViewOf(sits, BodyDirection.Anterior);
            _rig.SetHome(V(from), V(up), goThere: goHome);
        }
    }

    /// <summary>Look straight at one of the six ends of the gyro ball.</summary>
    private void LookAtEnd(int end) => LookAtEnd(end, plain: StudyHidesViews || StudyHidesDirections);

    /// <summary>The same; plain, one of the ball's plain axes, whatever the scan's set-up says.</summary>
    private void LookAtEnd(int end, bool plain)
    {
        if (!plain && OrientationOnShow() is { } orientation)
        {
            (double[] from, double[] up) = AnatomicalFrame.ViewOf(orientation, AnatomicalFrame.Directions[end]);
            _rig.LookFrom(V(from), V(up));
            return;
        }
        Vector3 direction = PlainEnds[end];
        _rig.LookFrom(direction, Mathf.Abs(direction.Y) > 0.5f ? Vector3.Back : Vector3.Up);
    }

    private void OnModelChanged()
    {
        // A feature being placed or painted takes the clicks on the model: the spots of a section are not picked meanwhile.
        if (PickingThreePoints && (_modelPanel.IsPicking || _modelPanel.IsPainting)) CancelThreePoints();
        // The scale may have been confirmed, changed or put back: figures are written again if so.
        if (_specimenOnShow != null && _modelPanel.Model is { } shown && UseScale(shown.Product.Scale, _specimenOnShow.Id))
        {
            _modelPanel.RefreshFigures();
            // The model file says what is known of the scale.
            ScheduleEmbed();
            return;
        }
        RefreshViews(goHome: false);
        DrawAnnotations();
        UpdateStatus();
        ScheduleEmbed();
    }

    // ---- Features written into the model file ------------------------------------------

    /// <summary>When the features on show are next written into their model file, in seconds on the app's clock; below zero when nothing is waiting.</summary>
    private double _embedAt = -1;
    /// <summary>Off in test runs, which write only when they ask to.</summary>
    private bool _embedAutomatically = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--selftest") < 0;
    private string _exportWaiting = "";
    private FileDialog? _exportDialog;
    private AcceptDialog? _notice;

    private static double Now => Time.GetTicksMsec() / 1000.0;

    /// <summary>The model file of the scan on show.</summary>
    private string ModelFileOnShow() =>
        _pack != null && _specimenOnShow is { } specimen ? Path.Combine(_pack.DirectoryOf(specimen), specimen.Meshes.Display.Length > 0 ? specimen.Meshes.Display : specimen.Meshes.Inspect) : "";

    /// <summary>
    /// The features someone may edit in place are also kept in the model
    /// file itself, for other programs. After a change they are written
    /// again, once things have been still for a moment.
    /// </summary>
    private void ScheduleEmbed()
    {
        if (_modelPanel.Model is not { Authoring: true } model || _specimenOnShow == null) return;
        _embedAt = Now + 2.0;
    }

    private void PollEmbed()
    {
        if (_embedAt < 0 || !_embedAutomatically || Now < _embedAt) return;
        if (_modelPanel.IsPainting || _modelPanel.IsPicking)
        {
            _embedAt = Now + 1.0;
            return;
        }
        EmbedFeaturesNow();
    }

    /// <summary>Write the features of the scan on show into its model file now. Returns false if there was nothing to do or it could not be done yet.</summary>
    private bool EmbedFeaturesNow(bool leaving = false)
    {
        _embedAt = -1;
        string file = ModelFileOnShow();
        if (_modelPanel.Model is not { Authoring: true } model || file.Length == 0 || !File.Exists(file)) return false;
        List<Annotation> features = model.Product.Annotations;
        // What Bones knows about the scan goes in with the features; a person's own marks and notes never go into this file (D-090).
        ModelRecord? record = RecordOnShow(personal: false);
        try
        {
            string stamp = GlbAnnotations.StampOf(features, record);
            if (GlbAnnotations.StampIn(file) == stamp) return false;
            if (features.Any(a => a.Kind is AnnotationKind.Area or AnnotationKind.Brush || FitMeasure.FromPaint(a)) && _surface == null)
            {
                // The scan is leaving the view and its surface was never worked out: nothing can be drawn from it now.
                // The features are written the next time the scan is on show.
                if (leaving) return false;
                // Areas are drawn from the scan's surface: prepare it and come back.
                EnsureSurface();
                _embedAt = Now + 0.5;
                return false;
            }
            GlbAnnotations.Write(file, features, MarkSurface, _subjectRadius, model: record);
            _embedProblem = "";
            // The scan itself is as it was: only the features part of its file changed. It stays ready.
            if (_subjectScan != null && _subjectScan.Path == file) _subjectScan.Stamp = Bones.Data.ScanStamp.Of(file);
            else _scanCache.Restamp(file);
            return true;
        }
        catch (System.Exception e) when (e is IOException or InvalidDataException or System.UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            GD.PrintErr($"Writing the features into {file}: {e.Message}");
            _embedProblem = e.Message;
            return false;
        }
    }

    private void AskWhereToExport()
    {
        if (_specimenOnShow is not { } specimen) return;
        if (_exportDialog == null)
        {
            _exportDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Title = "Save a copy with features",
                Filters = new[] { "*.glb ; 3D model with features (GLB)" },
                Size = new Vector2I(900, 600),
            };
            _exportDialog.FileSelected += path => ExportWithFeatures(path.EndsWith(".glb", System.StringComparison.OrdinalIgnoreCase) ? path : path + ".glb");
            AddChild(_exportDialog);
        }
        _exportDialog.CurrentFile = specimen.Id + "-with-features.glb";
        _exportDialog.PopupCentered();
    }

    /// <summary>
    /// What Bones knows about the scan on show, for its model file (D-090):
    /// the collection's record, with the views in force. With
    /// <paramref name="personal"/>, the person's own rating, colour codes,
    /// notes and facts about the bone too, for a copy they save; never for
    /// the file Bones keeps.
    /// </summary>
    private ModelRecord? RecordOnShow(bool personal)
    {
        if (_pack == null || _specimenOnShow is not { } specimen || _modelPanel.Model is not { } model) return null;
        PersonalRecord? own = personal ? PersonalRecord.Of(specimen.Id, specimen.Bone, _marks, _edits, _pack.BoneById(specimen.Bone) is { } bone ? OwnFactsOf(bone) : null) : null;
        return ModelRecord.Of(_pack, specimen, model.Product, model.Views, model.OwnViews, own);
    }

    /// <summary>
    /// Save a copy of the scan on show with every feature written into it,
    /// hidden ones too (marked hidden): the pack's and the person's own
    /// (marked as theirs). It carries what Bones knows about the scan, as
    /// the model file does, and the person's own rating, colour codes and
    /// notes on it, and their own facts about its bone (D-090, Stage 10).
    /// The pack's file is not changed. Returns false
    /// if it has to wait for the surface.
    /// </summary>
    private bool ExportWithFeatures(string outputPath)
    {
        string file = ModelFileOnShow();
        if (_modelPanel.Model is not { } model || file.Length == 0 || !File.Exists(file)) return false;
        List<Annotation> features = _modelPanel.AllAnnotations().ToList();
        if (features.Any(a => a.Kind is AnnotationKind.Area or AnnotationKind.Brush || FitMeasure.FromPaint(a)) && _surface == null)
        {
            _exportWaiting = outputPath;
            EnsureSurface();
            return false;
        }
        _exportWaiting = "";
        try
        {
            if (Path.GetFullPath(outputPath) == Path.GetFullPath(file)) throw new IOException("Choose another name: that is the app's own file for this model.");
            ModelRecord? record = RecordOnShow(personal: true);
            GlbAnnotations.Write(file, features, MarkSurface, _subjectRadius, outputPath, record, model.Authoring ? null : model.Own.Annotations);
            int hidden = features.Count(a => !a.Shown);
            string count = $"{features.Count} feature{(features.Count == 1 ? "" : "s")}" + (hidden > 0 ? $" ({hidden} of them hidden)" : "");
            string yours = record?.Personal is not { } mine ? "" : mine.Facts.Count > 0 ? ", and your own rating, colour codes, notes and facts about the bone" : ", and your own rating, colour codes and notes on it";
            Notice($"Saved {Path.GetFileName(outputPath)} with {count}, and what Bones knows about the scan: its bone and side, where it came from with its credit line and licence, its views and its units{yours}."
                + $"\n\nIn another 3D program each feature is a named part of the model, under \"{GlbAnnotations.RootName}\"; hidden ones stay hidden in programs that can hide a part. The rest is in the file's own data.");
            return true;
        }
        catch (System.Exception e) when (e is IOException or InvalidDataException or System.UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Notice("The copy could not be saved. " + e.Message);
            return false;
        }
    }

    private string _lastNotice = "";

    private void Notice(string text)
    {
        _lastNotice = text;
        if (!_embedAutomatically) return;   // Test runs read the text and do not need the window.
        if (_notice == null)
        {
            _notice = new AcceptDialog { Unresizable = false, Title = "Bones", DialogAutowrap = true, MinSize = new Vector2I(480, 0) };
            AddChild(_notice);
        }
        _notice.DialogText = text;
        _notice.PopupCentered();
    }

    private void DrawAnnotations()
    {
        // While the brush is in hand, a drag on the model paints instead of turning it.
        // So does a study question painted on the bone, or traced in one drag.
        if (_input != null) _input.PaintMode = _modelPanel.IsPainting || StudyPainting || StudyDrawing;
        if (_input != null) _input.HasBrush = _modelPanel.IsPainting || StudyPainting;
        // The brush put down in the middle of a stroke ends it.
        if (_input is { PaintMode: false }) _brushDown = false;
        _annotationLayer.LivePaintId = _modelPanel.PaintingId;
        _annotationLayer.LivePaint = _modelPanel.IsPainting ? _modelPanel.LivePaint : null;
        if (StudyPainting)
        {
            _annotationLayer.LivePaintId = SessionPaintId;
            _annotationLayer.LivePaint = _sessionPaint;
        }
        IEnumerable<Annotation> all = _modelPanel.AllAnnotations();
        // A distance or polygon still being picked is drawn as far as it has got.
        if (_modelPanel.Draft is { } draft) all = all.Append(draft);
        // So are the spots of a section through three points.
        if (ThreePointsDraft is { } spots) all = all.Append(spots);
        // A kept section's outline is cut from the scan's surface, and a shape fitted to paint is fitted to it: have it prepared when there is one to draw.
        if (_surface == null && _subject != null && _modelPanel.AllAnnotations().Any(a => (a.Kind == AnnotationKind.Section || FitMeasure.FromPaint(a)) && a.Shown)) EnsureSurface();
        // During a study question the scan's marks are hidden, but for the one asked about.
        bool names = _modelPanel.ShowNames;
        if (_session != null || _sessionEndOn) (all, names) = StudyMarks(all);
        // During Learn this bone: the step's landmark, named, and the ones already seen.
        string chosen = _modelPanel.SelectedId;
        bool learning = LearnOn && _session == null && !_sessionEndOn;
        if (learning)
        {
            (all, chosen) = LearnMarks(all);
            names = true;
        }
        // Names on the bone during a session, at its end and during a walk are shown only: a click on one goes to the bone under it.
        _labels.Fixed = _session != null || _sessionEndOn || learning;
        _annotationLayer.Show(all, MarkSurface, _subjectRadius, names, chosen);
        // With a section on, features are cut with the bone they lie on.
        ClipFeatures();
        // The view panels draw them again, and place the names for their own eyes (VP-2).
        MarksToPanels();
        LoupeNeedsDrawing();
    }

    /// <summary>What the status line says about the side of the body, or nothing for a midline bone.</summary>
    private void OnBrush(Vector2 screenPosition, bool shift)
    {
        // During a study session the brush is the question's (paint it; a line traced in one drag).
        if (StudyBrush(screenPosition, shift)) return;
        if (!_modelPanel.IsPainting) return;
        _modelPanel.PaintAlong(BrushSpots(screenPosition, _modelPanel.BrushRadius), shift ? true : null);
    }

    /// <summary>The button was let go, or the finger lifted: the stroke in hand is over, the app's brush or a study question's.</summary>
    private void EndStroke()
    {
        _brushDown = false;
        StudyStrokeEnded();
        _modelPanel.StrokeEnded();
    }

    /// <summary>A stroke is in hand: where the brush was last told of in the view, and the last spot of the bone it touched (in the scan's own coordinates), if it was on the bone then.</summary>
    private bool _brushDown;
    private Vector2 _brushWas;
    private Vector3? _brushOnBone;

    /// <summary>
    /// The spots of the bone the brush passes over on its way here, the last
    /// where it is now: half its size apart, in the view and on the bone, so
    /// that a stroke is one band. The pointer is only told of once a frame, and
    /// a slower computer (or a quick hand) leaves the places it is told of far
    /// apart; and a side of the bone seen nearly edge-on is crossed in a pixel.
    /// Where the way leaves the bone or comes onto it, as far as the bone reaches.
    /// </summary>
    private List<(Vector3 Point, Vector3 Normal)> BrushSpots(Vector2 screenPosition, double radius)
    {
        List<(Vector3, Vector3)> spots = new();
        bool onBone = TryPickSurface(screenPosition, out Vector3 point, out Vector3 normal);
        if (_brushDown && _subject != null)
        {
            // How large the brush is in the view, at the bone's own distance.
            Vector3 at = onBone ? _subject.GlobalTransform * point : _brushOnBone is { } last ? _subject.GlobalTransform * last : _rig.Pivot;
            float across = Eye.UnprojectPosition(at).DistanceTo(Eye.UnprojectPosition(at + Eye.GlobalBasis.X.Normalized() * (float)radius * _subject.GlobalBasis.Scale.X));
            int steps = Mathf.Clamp(Mathf.CeilToInt(_brushWas.DistanceTo(screenPosition) / Mathf.Max(across * 0.5f, 1f)), 1, 200);
            Vector2 before = _brushWas;
            Vector3? beforeOnBone = _brushOnBone;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 there = _brushWas.Lerp(screenPosition, (float)i / steps);
                (Vector3 Point, Vector3 Normal)? spot = i == steps ? (onBone ? (point, normal) : null) : TryPickSurface(there, out Vector3 between, out Vector3 way) ? (between, way) : null;
                if (beforeOnBone is { } from && spot is { } to) Fill(spots, before, from, there, to.Point, 6);
                else if (spot is { } comes) spots.AddRange(Enumerable.Reverse(ToTheEdge(there, comes.Point, before)));
                else if (beforeOnBone is { } leaves) spots.AddRange(ToTheEdge(before, leaves, there));
                if (spot is { } on && i < steps) spots.Add(on);
                before = there;
                beforeOnBone = spot?.Point;
            }
        }

        if (onBone) spots.Add((point, normal));
        _brushDown = true;
        _brushOnBone = onBone ? point : null;
        _brushWas = screenPosition;
        return spots;

        // Two spots that are near in the view and far apart on the bone: the ones between them, in order, as far as there are any (over an edge there are none).
        void Fill(List<(Vector3, Vector3)> into, Vector2 a, Vector3 onA, Vector2 b, Vector3 onB, int deep)
        {
            if (deep == 0 || onA.DistanceTo(onB) <= radius * 0.6) return;
            Vector2 middle = (a + b) * 0.5f;
            if (!TryPickSurface(middle, out Vector3 between, out Vector3 way)) return;
            Fill(into, a, onA, middle, between, deep - 1);
            into.Add((between, way));
            Fill(into, middle, between, b, onB, deep - 1);
        }

        // From a spot on the bone toward a place beside it: the spots after it, in order, as far as the bone reaches in the view.
        List<(Vector3, Vector3)> ToTheEdge(Vector2 on, Vector3 onBone, Vector2 beside)
        {
            List<(Vector3, Vector3)> way = new();
            Vector2 edge = on;
            (Vector3 Point, Vector3 Normal)? last = null;
            for (int halving = 0; halving < 6; halving++)
            {
                Vector2 middle = (edge + beside) * 0.5f;
                if (TryPickSurface(middle, out Vector3 there, out Vector3 facing)) (edge, last) = (middle, (there, facing));
                else beside = middle;
            }
            if (last is not { } farthest) return way;
            Fill(way, on, onBone, edge, farthest.Point, 6);
            way.Add(farthest);
            return way;
        }
    }

    /// <summary>
    /// The left button adds, the right button takes back (2026-12-11):
    /// while a feature is being added point by point (a line, a round area, a
    /// measurement of several points, the three spots of a slice, a line traced
    /// in a study session), a right-click takes back the last point clicked, and
    /// no menu opens. With nothing to take back it is a right-click like any
    /// other. (With a brush in hand the right button unpaints: the view's own
    /// input sees to that, and no right-click reaches here.)
    /// </summary>
    private bool TakeBackOnRightClick()
    {
        if (_session != null && StudyDrawing)
        {
            SessionLineBack();
            return true;
        }
        if (_threePoints is { Count: > 0 })
        {
            UndoThreePoint();
            return true;
        }
        return _modelPanel.IsPicking && _modelPanel.TakeBackLastPick();
    }

    /// <summary>Ctrl and the wheel with a brush in hand: the brush that is in hand, the session's or the painted area's, grows or shrinks.</summary>
    private void OnBrushSize(float factor)
    {
        if (StudyPainting) SessionBrushBy(factor);
        else if (_modelPanel.IsPainting) _modelPanel.SetBrushRadius(_modelPanel.BrushRadius * factor);
    }

    /// <summary>
    /// A right-click on a feature in the view opens its menu: on or beside
    /// one of its marks, on its line, or anywhere inside the region it covers.
    /// </summary>
    private void OnRightTap(Vector2 screenPosition)
    {
        // On the whole skeleton the model's menu is not offered: what can be done with the bone under the click (G4).
        if (MapRightTap(screenPosition)) return;
        // While something is being added point by point, the right button takes the last point back (2026-12-11).
        if (TakeBackOnRightClick()) return;
        string id = FeatureAt(screenPosition);
        if (id.Length > 0 && id != "draft") _modelPanel.OpenMenu(id, screenPosition);
        // Anywhere else on the model view: the model's menu (M13), and when the click is on the bone, what can be done at that spot.
        else if (id.Length == 0)
        {
            Vector3? onBone = !PlacingSomething && TryPick(screenPosition, out Vector3 spot, out _) ? spot : null;
            OpenModelMenu(screenPosition, onBone);
        }
    }

    /// <summary>
    /// The feature a spot in the view belongs to, or "": the one whose mark or
    /// line is beside the spot, else the one whose region the spot is inside
    /// (the surface an area or paint covers, or the inside of a polygon).
    /// </summary>
    private string FeatureAt(Vector2 screenPosition)
    {
        string id = _annotationLayer.FeatureNear(screenPosition, Eye);
        // While something is being placed or painted, a click inside a region is part of that work.
        if (id.Length > 0 || _modelPanel.IsPicking || _modelPanel.IsPainting || PickingThreePoints) return id;
        int surfacePoint = -1;
        if (MarkSurface is { } surface && TryPickSurface(screenPosition, out Vector3 point, out _))
            surfacePoint = surface.NearestPoint(point.X, point.Y, point.Z);
        return _annotationLayer.FeatureUnder(screenPosition, Eye, surfacePoint, _modelPanel.SelectedId);
    }

    // ---- The window's layout, kept between runs ------------------------------------

    private static string LayoutFile => "user://layout.cfg";

    /// <summary>A test run always starts from the same layout, and leaves the person's own alone.</summary>
    private static bool LayoutIsKept =>
        System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--selftest") < 0 && !OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--screenshots=") || a.StartsWith("--helppictures="));

    private void LoadLayout()
    {
        if (!LayoutIsKept) return;
        ConfigFile file = new();
        if (file.Load(LayoutFile) != Error.Ok)
        {
            // The first start on this computer: on a narrow window the Skeleton starts folded to its rail (D-185, D-188).
            StartLeftAsStarted();
            return;
        }
        ReadLayout(file);
        // Preferences' own choices (VP-5), then the view panels kept with it, which open once their scan is on show (VP-4).
        ReadPreferences(file);
        ReadKeptPanels(file);
    }

    /// <summary>Lay the window out as a layout file says.</summary>
    private void ReadLayout(ConfigFile file)
    {
        _layoutLoading = true;
        _leftDock.Width = (float)file.GetValue("bones", "width", 380f).AsDouble();
        _leftDock.Collapsed = file.GetValue("bones", "folded", false).AsBool();
        _rightDock.Width = (float)file.GetValue("features", "width", 400f).AsDouble();
        _rightDock.Collapsed = file.GetValue("features", "folded", false).AsBool();
        _tableAsWindow = file.GetValue("table", "as_window", false).AsBool();
        _tableGrouped = file.GetValue("table", "grouped", false).AsBool();
        _tableColumnsOff.Clear();
        foreach (string column in file.GetValue("table", "columns_off", "").AsString().Split(',', System.StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(column, out int c) && c > 0 && c < TableColumns.Length) _tableColumnsOff.Add(c);
        if (_tableWindow != null) SetTableColumns();
        _helpFold.Folded = file.GetValue("view", "help_folded", false).AsBool();
        _openAsLeft = file.GetValue("view", "open_as_left", true).AsBool();
        LoadRightParts(file);
        LoadListOpen(file);
        SetDetailsShown(!file.GetValue("view", "details_hidden", false).AsBool());
        _modelPanel.ExplanationsShown = !file.GetValue("features", "explanations_hidden", false).AsBool();
        _rulerSettings.Rulers = file.GetValue("view", "rulers", false).AsBool();
        _rulerSettings.Grid = file.GetValue("view", "grid", false).AsBool();
        _rulerSettings.MajorStep = file.GetValue("view", "ruler_step", 0.0).AsDouble();
        _rulerSettings.Divisions = file.GetValue("view", "ruler_divisions", 0).AsInt32();
        _rulerSettings.GridStrength = (float)file.GetValue("view", "grid_strength", 0.5).AsDouble();
        _rulerSettings.GridColour = System.Math.Clamp(file.GetValue("view", "grid_colour", 0).AsInt32(), 0, RulerSettings.OwnColours);
        string ownHeavy = file.GetValue("view", "grid_own_heavy", "").AsString(), ownSmall = file.GetValue("view", "grid_own_small", "").AsString();
        if (Color.HtmlIsValid(ownHeavy)) _rulerSettings.GridOwnHeavy = new Color(ownHeavy);
        if (Color.HtmlIsValid(ownSmall)) _rulerSettings.GridOwnSmall = new Color(ownSmall);
        _rulerSettings.RulerColour = file.GetValue("view", "ruler_colour", 0).AsInt32();
        _rulerSettings.TextSize = file.GetValue("view", "ruler_text", 0).AsInt32();
        SetSpinSeconds((float)file.GetValue("view", "spin_seconds", 20f).AsDouble());
        LoadSpin(file);
        SetUnits(file.GetValue("view", "units", "mm").AsString() == "in" ? LengthUnit.Inches : LengthUnit.Millimetres);
        Vector3 light = new((float)file.GetValue("view", "light_x", DefaultLight.X).AsDouble(), (float)file.GetValue("view", "light_y", DefaultLight.Y).AsDouble(),
            (float)file.GetValue("view", "light_z", DefaultLight.Z).AsDouble());
        SetLight(light.LengthSquared() > 1e-6f ? light : DefaultLight);
        SetLightLevel((float)file.GetValue("view", "light_level", 1.0).AsDouble());
        FillRulerOptions();
        _lightFold.Folded = file.GetValue("view", "light_folded", false).AsBool();
        _leftPage = file.GetValue("left", "page", "skeleton").AsString() switch { "bookmarks" => LeftBookmarks, "study" => LeftStudy, _ => LeftSkeleton };
        _boneFilters.On = file.GetValue("left", "filter", BoneFilterAll).AsInt32();
        ReadNavigator(file.GetValue("left", "navigator", "").AsString());
        ApplyLeftPage();
        FillBoneList();
        _bookmarksPanel.ShowPictures = file.GetValue("left", "bookmark_pictures", true).AsBool();
        _bookmarksPanel.ShowAutoGroups = file.GetValue("left", "auto_groups", true).AsBool();
        _bookmarksPanel.OpenAutoGroups = file.GetValue("left", "auto_groups_open", "").AsString();
        _showIgnored = file.GetValue("left", "show_ignored", false).AsBool();
        _lastScan = file.GetValue("view", "last_scan", "").AsString();
        SetBallsShown(!file.GetValue("view", "balls_hidden", false).AsBool());
        Bones.Ui.Look.SetStep(GetTree().Root, file.GetValue("window", "text_size", Bones.Core.TextSize.AsStarted).AsInt32());
        LoadDisplay(file);
        _scaleWarningHidden.Clear();
        foreach (string id in file.GetValue("view", "scale_warning_hidden", "").AsString().Split('|', System.StringSplitOptions.RemoveEmptyEntries)) _scaleWarningHidden.Add(id);
        _layoutLoading = false;
    }

    /// <summary>
    /// True once the window is built. Until then nothing is saved: controls
    /// built early (the turn buttons) would otherwise write a layout from a
    /// window half made, over the one kept, and fail on the parts not made yet.
    /// </summary>
    private bool _interfaceBuilt;

    private void SaveLayout()
    {
        if (!_interfaceBuilt || _layoutLoading || !LayoutIsKept || _rightDock == null || _onNowPart == null) return;
        LayoutNow().Save(LayoutFile);
    }

    /// <summary>The window's layout as it stands, as it is written to the layout file.</summary>
    private ConfigFile LayoutNow()
    {
        ConfigFile file = new();
        file.SetValue("bones", "width", _leftDock.Width);
        // While the table widens the right edge, the layout kept is the one it goes back to.
        file.SetValue("bones", "folded", _tableInPanel ? !_leftOpenBeforeTable && _leftDock.Collapsed : _leftDock.Collapsed);
        file.SetValue("features", "width", _tableInPanel ? _rightWidthBeforeTable : _rightDock.Width);
        file.SetValue("table", "as_window", _tableAsWindow);
        file.SetValue("table", "grouped", _tableGrouped);
        file.SetValue("table", "columns_off", string.Join(",", _tableColumnsOff.OrderBy(c => c)));
        file.SetValue("features", "folded", _rightDock.Collapsed);
        file.SetValue("features", "explanations_hidden", !_modelPanel.ExplanationsShown);
        file.SetValue("view", "help_folded", _helpFold.Folded);
        file.SetValue("view", "open_as_left", _openAsLeft);
        SaveRightParts(file);
        SaveListOpen(file);
        file.SetValue("view", "details_hidden", !_detailsShown);
        file.SetValue("view", "rulers", _rulerSettings.Rulers);
        file.SetValue("view", "grid", _rulerSettings.Grid);
        file.SetValue("view", "ruler_step", _rulerSettings.MajorStep);
        file.SetValue("view", "ruler_divisions", _rulerSettings.Divisions);
        file.SetValue("view", "grid_strength", _rulerSettings.GridStrength);
        file.SetValue("view", "grid_colour", _rulerSettings.GridColour);
        file.SetValue("view", "grid_own_heavy", _rulerSettings.GridOwnHeavy.ToHtml(false));
        file.SetValue("view", "grid_own_small", _rulerSettings.GridOwnSmall.ToHtml(false));
        file.SetValue("view", "ruler_colour", _rulerSettings.RulerColour);
        file.SetValue("view", "ruler_text", _rulerSettings.TextSize);
        file.SetValue("view", "spin_seconds", _spinTurnSeconds);
        SaveSpin(file);
        file.SetValue("view", "units", Measure.NameOf(Measure.Unit));
        file.SetValue("view", "light_x", _lightDirection.X);
        file.SetValue("view", "light_y", _lightDirection.Y);
        file.SetValue("view", "light_z", _lightDirection.Z);
        file.SetValue("view", "light_level", _lightLevel);
        file.SetValue("view", "light_folded", _lightFold.Folded);
        file.SetValue("left", "page", _leftPage == LeftBookmarks ? "bookmarks" : _leftPage == LeftStudy ? "study" : "skeleton");
        file.SetValue("left", "filter", _boneFilters.On);
        file.SetValue("left", "navigator", _nav.Write());
        file.SetValue("left", "bookmark_pictures", _bookmarksPanel.ShowPictures);
        file.SetValue("left", "auto_groups", _bookmarksPanel.ShowAutoGroups);
        file.SetValue("left", "auto_groups_open", _bookmarksPanel.OpenAutoGroups);
        file.SetValue("left", "show_ignored", _showIgnored);
        file.SetValue("view", "last_scan", _lastScan);
        file.SetValue("view", "balls_hidden", !_ballsShown);
        // Kept with the layout, which is this computer's own.
        file.SetValue("window", "text_size", Bones.Ui.Look.Step);
        SaveDisplay(file);
        file.SetValue("view", "scale_warning_hidden", string.Join("|", _scaleWarningHidden.OrderBy(id => id)));
        // The view panels open over the scan on show, for the next start (VP-4).
        SaveKeptPanels(file);
        // Preferences' choices not kept above (VP-5).
        SavePreferences(file);
        return file;
    }

    private string DescribeSide()
    {
        if (_modelPanel.Model is not { } model || model.Bone.Side == Side.Midline) return "";
        string side = model.Bone.Side == Side.Left ? "left" : "right";
        string basis = model.Product.SideBasis.Length > 0 ? model.Product.SideBasis : "how it was settled is not recorded";
        return $"\nSide of the body: {side} ({basis}).";
    }

    /// <summary>File the scan on show under the same bone on the other side of the body.</summary>
    private void OnSideChange(Side wanted)
    {
        if (_pack == null || _modelPanel.Model is not { } model || model.Bone.Side == wanted) return;
        if (_pack.MirrorOf(model.Bone) is not { } partner || partner.Side != wanted) return;

        string specimenId = model.Specimen.Id;
        if (!SpecimenStore.SetBone(_pack.DirectoryOf(model.Specimen), specimenId, partner.Id)) return;
        // Medial and lateral swap with the side; the other names stay as they were.
        DirectionLabels flipped = AnatomicalFrame.LabelsFor(model.Product.TermSet, wanted);
        model.Product.Labels.Right = flipped.Right;
        model.Product.Labels.Left = flipped.Left;
        ModelSettingsStore.Save(model.ProductPath, model.Product);

        LoadPack(_packDirectory);
        SelectInList(specimenId);
    }

    /// <summary>Take the scan on show out of the pack, once the person has confirmed it on its set-up page. The original file is left alone.</summary>
    private void OnRemoveConfirmed()
    {
        if (_modelPanel.Model is { } model) RemoveScan(model.Specimen.Id, deleteOriginal: false);
    }

    // ---- The surface, for lines and areas -----------------------------------------

    /// <summary>
    /// Prepare the model's surface for features that follow it, and for
    /// maps. This takes a moment for a dense scan, so it runs on the
    /// long-work threads: only the engine's own arrays are taken here, on
    /// the main thread. A surface built once for a scan is kept on the
    /// computer (core SurfaceStore, beside the maps) and read back the next
    /// time.
    /// </summary>
    private void EnsureSurface()
    {
        if (_subject == null || _meshes.Count == 0) return;
        if (_surfaceFor == _subject && (_surface != null || _surfaceTask != null)) return;

        List<(Transform3D ToSubject, Vector3[] Points, int[] Triangles, Vector3[] Directions)> parts = new();
        foreach (MeshInstance3D instance in _meshes)
        {
            Transform3D toSubject = _subject.GlobalTransform.AffineInverse() * instance.GlobalTransform;
            for (int surface = 0; surface < instance.Mesh.GetSurfaceCount(); surface++)
            {
                Godot.Collections.Array arrays = instance.Mesh.SurfaceGetArrays(surface);
                Vector3[] points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int[] triangles = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                Vector3[] directions = arrays[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array
                    ? arrays[(int)Mesh.ArrayType.Normal].AsVector3Array() : System.Array.Empty<Vector3>();
                parts.Add((toSubject, points, triangles, directions));
            }
        }
        string scanId = _specimenOnShow?.Id ?? "";
        string folder = MapStoreFolder();
        _surfaceCancel?.Cancel();
        _surfaceCancel = new CancellationTokenSource();
        CancellationToken cancel = _surfaceCancel.Token;
        _surface = null;
        _surfaceFor = _subject;
        _surfaceTask = LongWork.Start(() => BuildSurface(parts, scanId, folder, cancel), cancel);
    }

    /// <summary>The surface from the scan's parts, in the scan's own coordinates: read back from the computer when it was kept, else built and kept.</summary>
    private static SurfaceGraph BuildSurface(List<(Transform3D ToSubject, Vector3[] Points, int[] Triangles, Vector3[] Directions)> parts, string scanId, string folder, CancellationToken cancel)
    {
        TimingLog.Step step = TimingLog.Begin("surface", scanId);
        int vertices = parts.Sum(p => p.Points.Length), corners = parts.Sum(p => p.Triangles.Length > 0 ? p.Triangles.Length : p.Points.Length);
        float[] p3 = new float[vertices * 3];
        float[] normals = new float[vertices * 3];
        int[] i3 = new int[corners];
        bool everyNormal = true;
        int first = 0, corner = 0;
        foreach ((Transform3D toSubject, Vector3[] points, int[] triangles, Vector3[] directions) in parts)
        {
            int start = first;
            LongWork.ForRuns(points.Length, cancel, (from, to) =>
            {
                for (int k = from; k < to; k++)
                {
                    Vector3 p = toSubject * points[k];
                    p3[(start + k) * 3] = p.X; p3[(start + k) * 3 + 1] = p.Y; p3[(start + k) * 3 + 2] = p.Z;
                }
            });
            if (directions.Length == points.Length)
            {
                LongWork.ForRuns(directions.Length, cancel, (from, to) =>
                {
                    for (int k = from; k < to; k++)
                    {
                        Vector3 n = toSubject.Basis * directions[k];
                        normals[(start + k) * 3] = n.X; normals[(start + k) * 3 + 1] = n.Y; normals[(start + k) * 3 + 2] = n.Z;
                    }
                });
            }
            else
            {
                everyNormal = false;
            }
            if (triangles.Length > 0)
                for (int k = 0; k < triangles.Length; k++) i3[corner++] = triangles[k] + first;
            else
                for (int k = 0; k < points.Length; k++) i3[corner++] = first + k;
            first += points.Length;
        }
        float[]? n3 = everyNormal ? normals : null;
        if (n3 == null)
        {
            // The engine stores triangles clockwise; turn them so that worked-out normals point outward.
            for (int t = 0; t + 2 < i3.Length; t += 3) (i3[t + 1], i3[t + 2]) = (i3[t + 2], i3[t + 1]);
        }
        SurfaceGraph graph = SurfaceStore.Get(folder, scanId, p3, i3, n3, out bool fromStore, cancel);
        // Where its triangles are too large to lay marks on, the finer surface for them is worked out here too. It is quick, and is not kept on the computer.
        graph.PrepareForMarks(cancel);
        step.Points = graph.PointCount;
        step.Triangles = graph.TriangleCount;
        step.End(fromStore ? "read from the computer" : "worked out");
        return graph;
    }

    private void PollSurface()
    {
        if (_surfaceTask is not { IsCompleted: true } task) return;
        _surfaceTask = null;
        if (!task.IsCompletedSuccessfully || _surfaceFor != _subject) return;
        _surface = task.Result;
        _modelPanel.SurfaceReady();
        DrawAnnotations();
        if (_exportWaiting.Length > 0) ExportWithFeatures(_exportWaiting);
    }

    /// <summary>Like TryPick, but also gives the surface direction at the spot, both in the model's coordinates.</summary>
    private bool TryPickSurface(Vector2 screenPosition, out Vector3 point, out Vector3 normal)
    {
        point = Vector3.Zero;
        normal = Vector3.Up;
        if (_subject == null) return false;
        Godot.Collections.Dictionary hit = CastAtModel(screenPosition);
        if (hit.Count == 0) return false;
        Transform3D toSubject = _subject.GlobalTransform.AffineInverse();
        point = toSubject * hit["position"].AsVector3();
        normal = (toSubject.Basis * hit["normal"].AsVector3()).Normalized();
        return true;
    }
}
