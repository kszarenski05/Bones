// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;
using Side = Bones.Core.Side;

namespace Bones.Model;

/// <summary>What the panel needs to know about the model on show.</summary>
public sealed class ModelContext
{
    public Specimen Specimen { get; init; } = null!;
    public Bone Bone { get; init; } = null!;
    public string BoneName { get; init; } = "";
    /// <summary>Settings that ship with the pack: orientation, names of the views, side, built-in annotations.</summary>
    public ModelSettings Product { get; init; } = new();
    /// <summary>The person's own annotations, kept on their computer. Unused when authoring.</summary>
    public ModelSettings Own { get; init; } = new();
    /// <summary>True when the person is building content: edits go into the pack.</summary>
    public bool Authoring { get; init; }
    /// <summary>True for one of the person's own scans, read from a model folder: theirs to set up, assign and remove.</summary>
    public bool IsOwn { get; init; }
    public string ProductPath { get; init; } = "";
    public string OwnPath { get; init; } = "";

    /// <summary>True when these settings carry views of their own: names for the six views, or which way the model sits.</summary>
    public static bool HasViews(ModelSettings settings) => settings.Orientation != null || settings.TermSet.Length > 0;
    /// <summary>True when the person has named or set the views of a scan of the collection for themselves.</summary>
    public bool OwnViews => !Authoring && HasViews(Own);
    /// <summary>
    /// The settings whose views are in force: the person's own for a scan
    /// of the collection once they have set any, otherwise the ones that
    /// ship with the scan.
    /// </summary>
    public ModelSettings Views => OwnViews ? Own : Product;
}

/// <summary>
/// The panel beside the 3D view for the model on show. "Features" lists the
/// model's annotations and adds new ones by picking on the surface. "Set
/// up" (only when building content) is the model configuration page: which
/// way the model sits, what its views are called, and its side of the body.
/// </summary>
public partial class ModelPanel : PanelContainer
{
    /// <summary>Something about the model changed and has been saved; the view should redraw.</summary>
    public event Action? Changed;

    /// <summary>
    /// The landmark checklist's "Mark next" (L-05): the landmark the next
    /// point, line, area or painted area added is named for. Cleared once it
    /// is used.
    /// </summary>
    public (string Id, string Name)? NextLandmark { get; set; }

    /// <summary>A feature was added named for <see cref="NextLandmark"/>: the landmark's id and the new feature.</summary>
    public event Action<string, Annotation>? LandmarkMarked;
    /// <summary>Bring this spot on the model to the middle of the view.</summary>
    /// <summary>Go to a feature: its place and its outward way (zero when it has none), in the model's own coordinates.</summary>
    public event Action<Vector3, Vector3>? Focus;
    /// <summary>Turn about a feature: the view centres on its place and turns about it until told otherwise.</summary>
    public event Action<Vector3>? TurnAbout;
    /// <summary>The model belongs on the other side of the body: file it under its bone's partner.</summary>
    public event Action<Side>? SideChange;
    /// <summary>The surface will be needed for a line or an area: prepare it.</summary>
    public event Action? SurfaceNeeded;
    /// <summary>The person has asked for this scan to be taken out of the pack, and confirmed it.</summary>
    public event Action? RemoveConfirmed;
    /// <summary>The person wants to say which bone the scan on show is.</summary>
    public event Action? AssignWanted;

    /// <summary>Gives the camera's "toward the viewer" and "up the screen" directions, in the model's coordinates.</summary>
    public Func<(Vector3 TowardViewer, Vector3 Up)>? CameraAxes { get; set; }
    /// <summary>Gives the model's surface, or null while it is still being prepared.</summary>
    public Func<SurfaceGraph?>? Surface { get; set; }

    /// <summary>The colours offered for a feature: the app's one list, which Preferences › Colours changes.</summary>
    public static (string Name, string Hex)[] Palette => Bones.Ui.ColourList.List;

    /// <summary>The person double-clicked a feature's colour in a list: which feature, and where in the window.</summary>
    public event Action<string, Vector2>? ColourWanted;

    /// <summary>Whether the person may change a feature (their own, or the collection's while building it).</summary>
    public bool MayEdit(string id) => Row(id) is { Editable: true };

    /// <summary>The part of the right edge a feature is listed in: Points and notes, or Measurements.</summary>
    public int PageOf(string id) => Row(id) is { } row && IsMark(row.Annotation.Kind) ? PageMarks : PageMeasures;

    /// <summary>A feature of the scan on show by its id; null when there is none.</summary>
    public Annotation? FeatureById(string id) => Row(id)?.Annotation;

    private const int FontSize = 16;

    private ModelContext? _model;
    private string _selectedId = "";
    private bool _filling;

    // Picking
    private AnnotationKind? _picking;
    private Vector3? _firstPick;
    private Vector3 _firstNormal;
    private (Vector3 Start, Vector3 Normal, Vector3 Stop)? _waitingForSurface;
    /// <summary>The points picked so far for a distance or a polygon.</summary>
    private readonly List<(Vector3 Point, Vector3 Normal)> _points = new();

    // Painting with the brush
    private string _paintingId = "";
    private readonly HashSet<int> _paint = new();
    private bool _paintLoaded, _paintIsNew, _paintDirty;
    /// <summary>How things stood before the stroke now being painted.</summary>
    private string _strokeBefore = "";
    /// <summary>How many steps could be taken back before a new painted area was added.</summary>
    private int _stepsBeforeNewPaint;

    // Taking changes back
    private readonly EditHistory _history = new();
    private Button _placeAgain = null!;
    /// <summary>The feature being placed again, while its new place is being picked.</summary>
    private string _replacingId = "";

    // Features tab
    private Label _prompt = null!, _empty = null!, _details = null!, _brushSize = null!;
    private PopupMenu _boardMenu = null!, _angleMenu = null!, _fitMenu = null!, _fitPaintMenu = null!, _paintFitMenu = null!, _heightMenu = null!;
    /// <summary>A height being picked: how its reference is given, the three points of a plane taken from another feature, and that feature's name.</summary>
    private string _heightWay = HeightMeasure.Plane;
    private List<double[]>? _heightPlane;
    private string _heightFrom = "";
    /// <summary>The painted area a shape is about to be fitted to, from its right-click or "+ Fit…".</summary>
    private string _fitPaintFor = "";
    /// <summary>A shape asked to be fitted to a painted area while the scan's surface was still being prepared: (painted area, shape).</summary>
    private (string Paint, string Shape)? _fitPaintWanted;
    /// <summary>The shape being fitted while its spots are picked.</summary>
    private string _fitShape = FitMeasure.Sphere;
    /// <summary>True while an angle between two lines (four points) is being picked, rather than one at a corner (three).</summary>
    private bool _angleLines;
    /// <summary>A board measurement asked for and waiting for the scan's surface: how its direction is chosen; "" when none is waiting.</summary>
    private string _boardWanted = "";
    /// <summary>The direction of the line picked for a board measured along a line.</summary>
    private double[] _boardLine = { 0, 0, 1 };
    /// <summary>A board being measured off the main thread (finding the farthest points of a large scan takes a moment), for the model it was asked on.</summary>
    private System.Threading.Tasks.Task<Annotation?>? _boardTask;
    private ModelContext? _boardFor;

    /// <summary>True while a board measurement asked for is still being worked out.</summary>
    public bool BoardPending => _boardWanted.Length > 0 || _boardTask != null;
    private Button _cancelPick = null!, _finishPick = null!, _undoPick = null!, _brushMode = null!, _infoToggle = null!;
    private GridContainer _pickRow = null!;
    private HBoxContainer _brushRow = null!;
    private string _menuFor = "";
    /// <summary>Where on the screen the last right-click menu was opened, for a menu of choices opened from one of its lines.</summary>
    private Vector2I _menuAt;
    private readonly List<Control> _explanations = new();
    private bool _showExplanations = true;
    private (string Id, string Text) _detailsFor = ("", "");
    private VBoxContainer _editor = null!;
    private LineEdit _name = null!;
    private TextEdit _note = null!;
    private bool _showNames = true;
    private readonly List<(Annotation Annotation, bool Editable)> _rows = new();

    // Set-up tab
    private Control? _setup;
    private Label _setupTitle = null!, _orientationState = null!, _sideNote = null!;
    private OptionButton _side = null!, _sideBasis = null!, _terms = null!, _facing = null!, _atTop = null!;
    private readonly LineEdit[] _labelEdits = new LineEdit[6];
    /// <summary>The parts of the right edge go in here, one under another, and scroll together (M12, B3).</summary>
    public VBoxContainer Parts { get; private set; } = null!;
    private ScrollContainer _scroll = null!;
    /// <summary>The measurements (and kept sections) with their tools: the right edge's Measurements part.</summary>
    public Control MeasuresPage { get; private set; } = null!;
    /// <summary>The points, lines, areas and painted areas with their tools: the right edge's Points and notes part.</summary>
    public Control MarksPage { get; private set; } = null!;
    /// <summary>The names of the views and the way the model sits and, for whoever may change the scan, its side and its bone: the Set up part.</summary>
    public Control SetupPage => _setup!;
    /// <summary>The Set up part's name and whether it is there at all changed; or the counts of the two lists.</summary>
    public event Action? PagesChanged;
    /// <summary>A part should come into view and open: <see cref="PageMeasures"/>, <see cref="PageSetup"/> or <see cref="PageMarks"/>.</summary>
    public event Action<int>? PageWanted;
    public const int PageMeasures = 0, PageSetup = 1, PageMarks = 2;
    private string _setupName = "Set up";
    private bool _setupThere;
    /// <summary>The Set up part's name: "Set up" for whoever may change the scan, otherwise "Views"; empty when it is not there.</summary>
    public string SetupName => _setupThere ? _setupName : "";
    /// <summary>How many are in each list: the measurements and kept sections, and the points, lines and areas.</summary>
    public int MeasuresCount { get; private set; }
    public int MarksCount { get; private set; }
    /// <summary>A point, a line, a round area or a painted area: listed under Points and notes; everything else under Measurements.</summary>
    /// <summary>Marks whose names are covered in the list (Cover the names, L-31): a click on one asks for its name to be shown.</summary>
    private IReadOnlySet<string>? _covered;
    /// <summary>A covered row was clicked: show its name.</summary>
    public event Action<string>? UncoverWanted;

    public void SetCovered(IReadOnlySet<string>? covered)
    {
        _covered = covered;
        FillList();
    }

    public static bool IsMark(AnnotationKind kind) => kind is AnnotationKind.Point or AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Brush;

    public bool IsPicking => _picking != null;
    /// <summary>What is being placed now, if anything is.</summary>
    public AnnotationKind? Placing => _picking;
    /// <summary>True while an existing feature's place is being picked again.</summary>
    public bool IsPlacingAgain => _replacingId.Length > 0 && _picking != null;
    /// <summary>The Undo button as it stands: its tooltip, and whether it can be pressed.</summary>
    /// <summary>The unit figures are shown in has changed: write every figure out again.</summary>
    public void RefreshFigures()
    {
        _detailsFor = ("", "");
        FillList();
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>What the panel is asking the person to do next, if anything.</summary>
    public string PromptText => _prompt.Text;
    /// <summary>What is being asked changed; the model view shows it too, since this section may be folded away.</summary>
    public event Action? PromptChanged;
    private string _promptTold = "";
    public bool CanUndo => _model != null && _history.CanUndo;
    public bool CanRedo => _model != null && _history.CanRedo;
    /// <summary>What Undo would take back, in a few words; empty when there is nothing.</summary>
    public string UndoWhat => _history.UndoWhat;
    public string RedoWhat => _history.RedoWhat;
    /// <summary>True while the brush is in hand: drags on the model paint instead of turning it.</summary>
    public bool IsPainting => _paintingId.Length > 0;
    /// <summary>True while a distance or polygon is being picked point by point.</summary>
    public bool IsPickingMany => _picking is AnnotationKind.Distance or AnnotationKind.Polygon or AnnotationKind.Angle or AnnotationKind.Board or AnnotationKind.Fit or AnnotationKind.Height;
    public int PointsPicked => _points.Count;
    /// <summary>How far the brush reaches from the pointer along the surface, in the model's units.</summary>
    public double BrushRadius { get; private set; } = 3.0;
    /// <summary>When set, the brush takes paint away instead of putting it on.</summary>
    public bool BrushErases { get; private set; }
    /// <summary>The size of the model on show; sets the brush's starting size.</summary>
    public float SubjectRadius { get; set; } = 60f;
    public string PaintingId => _paintingId;
    /// <summary>The paint as the brush has it now; null until the paint already on the area has been read, so that the area shows as kept meanwhile.</summary>
    public IReadOnlyCollection<int>? LivePaint => _paintLoaded ? _paint : null;
    /// <summary>The brush changed the paint of this feature.</summary>
    public event Action<Annotation>? PaintChanged;
    /// <summary>Whether the explanatory text in this section is shown.</summary>
    public bool ExplanationsShown
    {
        get => _showExplanations;
        set
        {
            _showExplanations = value;
            foreach (Control text in _explanations) text.Visible = value;
            if (_infoToggle != null)
            {
                _infoToggle.SetPressedNoSignal(!value);
                _infoToggle.Text = value ? "Hide explanations" : "Show explanations";
                Refresh();
            }
        }
    }
    public event Action? LayoutChanged;

    /// <summary>The distance or polygon being picked, as far as it has got, for drawing.</summary>
    public Annotation? Draft => !IsPickingMany || _points.Count == 0 ? null : new Annotation
    {
        Id = "draft",
        Kind = _picking!.Value,
        Name = _picking switch { AnnotationKind.Distance => "Distance", AnnotationKind.Angle => "Angle", AnnotationKind.Board => "Board", AnnotationKind.Fit => "Fit", AnnotationKind.Height => "Height", _ => "Area" },
        Fit = _picking == AnnotationKind.Fit ? _fitShape : null,
        Height = _picking == AnnotationKind.Height ? _heightWay : null,
        Colour = "#f4f4f4",
        Start = D(_points[0].Point),
        Stop = D(_points[^1].Point),
        Normal = D(_points[0].Normal),
        // An angle between two lines with only the second line's start: that point stands alone.
        Path = _picking == AnnotationKind.Angle && _angleLines && _points.Count == 3
            ? _points.Select(p => D(p.Point)).Append(D(_points[2].Point)).ToList()
            : _points.Select(p => D(p.Point)).ToList(),
    };
    public string SelectedId => _selectedId;
    public bool ShowNames => _showNames;
    public ModelContext? Model => _model;
    /// <summary>The name of one of the panel's parts: 0 is Measurements, 1 is Set up (for whoever may change the scan) or Views (for everyone else), 2 Points and notes; empty when it is not there.</summary>
    public string PageTitle(int page) => page switch { PageMeasures => "Measurements", PageSetup => SetupName, PageMarks => "Points and notes", _ => "" };
    /// <summary>True while the parts of the Set up page that change the scan itself (its side) are on show. Removing a scan is on its row in the Skeleton (D-185).</summary>
    public bool BuilderPartsShown => _setup != null && _sideSection.Visible;

    /// <summary>Every annotation to draw: the pack's, and the person's own.</summary>
    public IEnumerable<Annotation> AllAnnotations() =>
        _model == null ? Enumerable.Empty<Annotation>()
        : _model.Authoring ? _model.Product.Annotations
        : _model.Product.Annotations.Concat(_model.Own.Annotations);

    private List<Annotation> Editable => _model!.Authoring ? _model.Product.Annotations : _model.Own.Annotations;

    public override void _Ready()
    {
        // The section this sits in gives it its backing and its width.
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        // The parts scroll together when the window is too short for all of them, so that they never make the window taller than the screen.
        _scroll = new ScrollContainer { Name = "RightEdgeScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        AddChild(_scroll);
        Parts = new VBoxContainer { Name = "Parts", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        Parts.AddThemeConstantOverride("separation", 0);
        _scroll.AddChild(Parts);
        Control page = BuildFeatures();
        page.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        MeasuresPage = page;
        _setup = BuildSetup();
        ShowModel(null, authoring: false);
    }

    // ---- Which model ---------------------------------------------------------

    /// <summary>Show a model's features and settings, or nothing when no scan is on show.</summary>
    public void ShowModel(ModelContext? model, bool authoring)
    {
        StopPainting();
        CancelPicking();
        _detailsFor = ("", "");
        _model = model;
        SaveProblem = "";
        _selectedId = "";
        _history.Clear();
        // Everyone may name a model's views and say which way it sits. The rest of the
        // page (side of the body, assigning) is for whoever may change the scan itself.
        _setupName = authoring ? "Set up" : "Views";
        _setupThere = !(model == null && !authoring);
        FillList();
        FillSetup();
        Refresh();
        PagesChanged?.Invoke();
    }

    private void Save()
    {
        if (_model == null) return;
        if (_model.Authoring) ModelSettingsStore.Save(_model.ProductPath, _model.Product);
        else ModelSettingsStore.Save(_model.OwnPath, new ModelSettings
        {
            Annotations = _model.Own.Annotations, TermSet = _model.Own.TermSet, Labels = _model.Own.Labels, Orientation = _model.Own.Orientation,
            NotOnScan = _model.Own.NotOnScan,
        });
    }

    private void SaveAndRedraw()
    {
        SaveNow();
        Changed?.Invoke();
    }

    /// <summary>Why the last change could not be written, when it could not; empty while everything is on disk.</summary>
    public string SaveProblem { get; private set; } = "";

    /// <summary>Write the scan's marks and settings now. Returns false, with <see cref="SaveProblem"/> saying why, when they could not be written.</summary>
    public bool SaveNow()
    {
        try
        {
            Save();
            SaveProblem = "";
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            SaveProblem = e.Message;
            _prompt.Text = "This could not be saved: " + e.Message;
            return false;
        }
    }

    /// <summary>
    /// Settle or change the model's scale: the units its file is held to be
    /// in, and who confirmed them. Only for someone who may change the
    /// model's settings (the pack's builders, or the owner of their own
    /// scan). Saved with the model, and can be taken back like any change.
    /// </summary>
    public bool SetScale(ModelScale scale, string what)
    {
        if (_model == null || !_model.Authoring) return false;
        Remember(what);
        _history.EndRun();
        _model.Product.Scale = scale;
        _detailsFor = ("", "");
        SaveAndRedraw();
        return true;
    }

    // ---- Taking changes back -----------------------------------------------------

    /// <summary>What the person may change: the pack's settings when building content, otherwise their own notes.</summary>
    private ModelSettings EditableSettings => _model!.Authoring ? _model.Product : _model.Own;

    private string Snapshot() => ModelSettingsStore.ToText(EditableSettings);

    /// <summary>A change is about to be made and saved: keep how things stand, so it can be taken back.</summary>
    private void Remember(string what, string run = "")
    {
        if (_model != null) _history.Record(what, Snapshot(), run);
    }

    private static string Named(Annotation annotation) =>
        annotation.Name.Trim().Length > 0 ? annotation.Name.Trim() : "the " + KindWord(annotation.Kind);

    /// <summary>Take back the last change to this model's features or set-up. Returns false when there is nothing to take back.</summary>
    public bool Undo() => Step(back: true);

    /// <summary>Put back the change last taken back.</summary>
    public bool Redo() => Step(back: false);

    private bool Step(bool back)
    {
        if (_model == null || !(back ? _history.CanUndo : _history.CanRedo)) return false;
        // A stroke in mid-air is finished first, so that it is a step of its own.
        if (IsPainting && _paintDirty) StrokeEnded();
        CancelPicking();
        string? state = back ? _history.Undo(Snapshot()) : _history.Redo(Snapshot());
        if (state == null) return false;

        ModelSettingsStore.CopyInto(ModelSettingsStore.FromText(state), EditableSettings);
        _detailsFor = ("", "");
        FillList();
        if (_selectedId.Length > 0 && Row(_selectedId) == null) _selectedId = "";
        if (IsPainting)
        {
            _paint.Clear();
            _paintDirty = false;
            if (Row(_paintingId) is { Editable: true, Annotation.Kind: AnnotationKind.Brush } row)
            {
                // The brush stays in hand, on the paint as it now is.
                SurfaceGraph? graph = Surface?.Invoke();
                if (graph?.PaintOf(row.Annotation) is { } now) _paint.UnionWith(now);
                _paintLoaded = graph != null;
            }
            else
            {
                // The painted area itself was taken back: the brush goes down.
                _paintingId = "";
                _paintIsNew = false;
            }
        }
        FillList();
        FillSetup();
        Refresh();
        SaveAndRedraw();
        return true;
    }

    // ---- Features ------------------------------------------------------------

    private Control BuildFeatures()
    {
        VBoxContainer page = new() { Name = "FeaturesPage" };
        page.AddThemeConstantOverride("separation", 8);

        _infoToggle = new Button
        {
            Text = "Hide explanations",
            ToggleMode = true,
            Flat = true,
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            TooltipText = Bones.Ui.Tips.Text("Hide or show the explanatory text in this section"),
            // Shown and hidden from the View menu, with the other parts of the window; the switch itself is not on display.
            Visible = false,
        };
        Bones.Ui.Look.FontSize(_infoToggle, 13);
        _infoToggle.Toggled += pressed => { ExplanationsShown = !pressed; LayoutChanged?.Invoke(); };

        page.AddChild(_infoToggle);
        BuildLists(page);
        BuildPlacingBox();
        BuildEditor();

        _angleMenu = new PopupMenu();
        Bones.Ui.Look.FontSize(_angleMenu, FontSize);
        _angleMenu.IdPressed += id => WantAngle(lines: id == 1);
        AddChild(_angleMenu);
        _fitMenu = new PopupMenu();
        Bones.Ui.Look.FontSize(_fitMenu, FontSize);
        _fitMenu.IdPressed += id => { if (id >= 0 && id < FitMeasure.Shapes.Length) WantFit(FitMeasure.Shapes[id]); };
        AddChild(_fitMenu);
        // The shapes to fit to paint: once under "+ Fit…", and once on its own for a painted area's right-click.
        _fitPaintMenu = new PopupMenu { Name = "FitPaintMenu" };
        _paintFitMenu = new PopupMenu { Name = "PaintFitMenu" };
        foreach (PopupMenu shapes in new[] { _fitPaintMenu, _paintFitMenu })
        {
            Bones.Ui.Look.FontSize(shapes, FontSize);
            shapes.IdPressed += id => { if (id >= 0 && id < FitMeasure.Shapes.Length) FitToPaint(_fitPaintFor, FitMeasure.Shapes[id]); };
        }
        _fitMenu.AddChild(_fitPaintMenu);
        AddChild(_paintFitMenu);
        _heightMenu = new PopupMenu { Name = "HeightMenu" };
        Bones.Ui.Look.FontSize(_heightMenu, FontSize);
        _heightMenu.IdPressed += id => HeightChosen((int)id);
        AddChild(_heightMenu);
        _boardMenu = new PopupMenu();
        Bones.Ui.Look.FontSize(_boardMenu, FontSize);
        _boardMenu.IdPressed += id => { if (id >= 0 && id < BoardMeasure.Ways.Length) WantBoard(BoardMeasure.Ways[id]); };
        AddChild(_boardMenu);
        return page;
    }

    // ---- Angles -------------------------------------------------------------------------------

    /// <summary>The two kinds of angle, as the "+ Angle…" menu offers them: (words, tip).</summary>
    public static readonly (string Text, string Tip)[] AngleChoices =
    {
        ("At a corner (three points)", "Click a point on one arm, then the corner, then a point on the other arm"),
        ("Between two lines (four points)", "Click where the first line starts and ends, then where the second starts and ends. The lines need not meet; each runs from its first point to its second"),
    };

    /// <summary>Begin an angle: at a corner (three points) or between two lines (four).</summary>
    public void WantAngle(bool lines)
    {
        if (_model == null) return;
        StartPicking(AnnotationKind.Angle);
        _angleLines = lines;
        Refresh();
    }

    /// <summary>How many points the angle being picked takes.</summary>
    private int AnglePoints => _angleLines ? 4 : 3;

    // ---- Fitted shapes ---------------------------------------------------------------------------

    /// <summary>The shapes the "+ Fit…" menu offers, in the order of <see cref="FitMeasure.Shapes"/>: (words, tip).</summary>
    public static readonly (string Text, string Tip)[] FitChoices =
    {
        ("Sphere (four spots or more)", "Click spots spread over a rounded surface, such as the head of a femur or humerus; its diameter is given"),
        ("Circle (three spots or more)", "Click spots round a rim or an opening; its diameter is given"),
        ("Plane (three spots or more)", "Click spots over a flat surface; how flat it is is given"),
        ("Cylinder (six spots or more)", "Click spots round a shaft and along it, such as the middle of a femur's or humerus's shaft; its diameter and its axis are given"),
    };

    /// <summary>The words of the "+ Fit…" menu's last line, which fits a shape to a painted area.</summary>
    public const string FitPaintText = "To the painted area";

    /// <summary>
    /// The painted area "+ Fit…" would fit a shape to: the one chosen in the
    /// list, or the only one with paint. "" with the reason when there is none.
    /// </summary>
    public string PaintToFit(out string why)
    {
        why = "";
        List<Annotation> painted = _rows.Select(r => r.Annotation).Where(a => a.Kind == AnnotationKind.Brush && a.Painted.Count > 0).ToList();
        if (painted.FirstOrDefault(a => a.Id == _selectedId) is { } chosen) return chosen.Id;
        if (painted.Count == 1) return painted[0].Id;
        why = painted.Count == 0 ? "Paint an area with + Brush first: a shape can then be fitted to every point painted."
            : "Choose the painted area in the list first, or right-click its paint.";
        return "";
    }

    private void OpenFitMenu()
    {
        if (_model == null || !IsInsideTree()) return;
        _fitMenu.Clear();
        for (int i = 0; i < FitChoices.Length; i++)
        {
            _fitMenu.AddItem(FitChoices[i].Text, i);
            _fitMenu.SetItemTooltip(_fitMenu.GetItemIndex(i), Bones.Ui.Tips.Text(FitChoices[i].Tip));
        }
        // Last, after a line: fitting to an area painted with the brush, its shapes in a menu of their own.
        _fitMenu.AddSeparator();
        string paint = PaintToFit(out string why);
        FillFitPaintMenu(_fitPaintMenu, paint);
        _fitMenu.AddSubmenuNodeItem(FitPaintText + (Row(paint) is { } row ? $" ({row.Annotation.Name.Trim()})" : ""), _fitPaintMenu, FitPaintLine);
        int at = _fitMenu.GetItemIndex(FitPaintLine);
        _fitMenu.SetItemDisabled(at, paint.Length == 0);
        _fitMenu.SetItemTooltip(at, Bones.Ui.Tips.Text(paint.Length == 0 ? why
            : "Fit a sphere, circle, plane or cylinder to every point of this paint, in place of clicked spots: paint a joint's head, a facet or a stretch of shaft first. The paint is copied into the fit, so the painted area can be changed or deleted afterwards"));
        _fitMenu.Position = (Vector2I)GetScreenPosition();
        _fitMenu.ResetSize();
        _fitMenu.Popup();
    }

    /// <summary>The id of the "+ Fit…" menu's line for fitting to paint; the shapes use 0 to 3.</summary>
    public const int FitPaintLine = 100;

    /// <summary>Fill a menu of the shapes that can be fitted to a painted area.</summary>
    private void FillFitPaintMenu(PopupMenu menu, string paint)
    {
        _fitPaintFor = paint;
        menu.Clear();
        for (int i = 0; i < FitMeasure.Shapes.Length; i++)
        {
            menu.AddItem(FitMeasure.Title(FitMeasure.Shapes[i]), i);
            menu.SetItemTooltip(menu.GetItemIndex(i), Bones.Ui.Tips.Text(FitPaintChoices[i]));
        }
    }

    /// <summary>What fitting each shape to paint is for, in the order of <see cref="FitMeasure.Shapes"/>.</summary>
    public static readonly string[] FitPaintChoices =
    {
        "A sphere fitted to all of the paint: paint over a rounded surface such as a femoral or humeral head; its diameter is given",
        "A circle fitted to all of the paint, in the plane that fits it best: paint a narrow band round a rim; its diameter is given",
        "A plane fitted to all of the paint: paint over a flat facet; how flat it is is given",
        "A cylinder fitted to all of the paint: paint a band round a shaft and along it; its diameter and its axis are given",
    };

    /// <summary>Open the menu of shapes to fit to a painted area where its right-click menu was (that menu has closed by now).</summary>
    private void OpenFitPaintMenu(string paint)
    {
        if (Row(paint) is not { Annotation.Kind: AnnotationKind.Brush }) return;
        FillFitPaintMenu(_paintFitMenu, paint);
        if (!IsInsideTree()) return;
        _paintFitMenu.Position = _menuAt;
        _paintFitMenu.ResetSize();
        _paintFitMenu.Popup();
    }

    /// <summary>For tests: the menu of shapes a painted area's right-click opens, and whether it is open.</summary>
    public bool PaintFitMenuIsOpen => _paintFitMenu.Visible;
    public IReadOnlyList<string> PaintFitMenuItems => Enumerable.Range(0, _paintFitMenu.ItemCount).Select(_paintFitMenu.GetItemText).ToList();
    public void ClosePaintFitMenu() => _paintFitMenu.Hide();

    /// <summary>For tests: the "+ Fit…" menu's lines as they stand (opening it fills them), whether each can be chosen, and its tooltip.</summary>
    public List<(string Text, bool Available, string Tip)> FitMenuLines()
    {
        OpenFitMenu();
        _fitMenu.Hide();
        return Enumerable.Range(0, _fitMenu.ItemCount).Where(i => !_fitMenu.IsItemSeparator(i))
            .Select(i => (_fitMenu.GetItemText(i), !_fitMenu.IsItemDisabled(i), _fitMenu.GetItemTooltip(i))).ToList();
    }

    /// <summary>
    /// Fit a shape to every point of a painted area: a new measurement that
    /// keeps a copy of the paint, so that the painted area may be changed or
    /// deleted afterwards. Waits for the scan's surface if it is still being
    /// prepared. Returns false, with the reason shown, when the paint does
    /// not settle the shape.
    /// </summary>
    public bool FitToPaint(string paint, string shape)
    {
        if (_model == null || !FitMeasure.Shapes.Contains(shape) || Row(paint) is not { Annotation.Kind: AnnotationKind.Brush } row) return false;
        // The brush in hand is put down first, so that the paint is as it stands.
        if (IsPainting) StopPainting();
        CancelPicking();
        Annotation brush = row.Annotation;
        if (brush.Painted.Count == 0) return TellFitProblem("Nothing is painted there yet: paint the area first.");
        SurfaceGraph? graph = Surface?.Invoke();
        if (graph == null)
        {
            _fitPaintWanted = (paint, shape);
            SurfaceNeeded?.Invoke();
            Refresh();
            return false;   // Still being prepared; SurfaceReady() comes back here.
        }
        if (!graph.IsPaintedOn(brush)) return TellFitProblem("This paint was made on a different version of the scan: paint the area again.");
        Annotation fitted = new()
        {
            Kind = AnnotationKind.Fit,
            Fit = shape,
            Painted = brush.Painted.ToList(),
            PaintedOf = brush.PaintedOf,
            Start = brush.Start.ToArray(),
            Normal = brush.Normal.ToArray(),
            // A measurement is the person's working, not a named feature of the bone.
            Study = false,
        };
        if (FitMeasure.Of(fitted, graph, out string problem) == null) return TellFitProblem(PaintFitProblem(shape, problem));
        Add(fitted);
        return true;
    }

    private bool TellFitProblem(string text)
    {
        if (_prompt == null) return false;
        _prompt.Text = text;
        _promptTold = _prompt.Text;
        _prompt.Visible = true;
            PlacingBox.Visible = true;
        PromptChanged?.Invoke();
        return false;
    }

    /// <summary>Why paint does not settle a shape, in words.</summary>
    private static string PaintFitProblem(string shape, string problem) => problem switch
    {
        FitMeasure.OnOneLine => $"This paint lies along one line, so it does not settle a {FitMeasure.Title(shape).ToLowerInvariant()}: paint a wider area.",
        FitMeasure.InOnePlane when shape == FitMeasure.Cylinder => "This paint lies in one plane, so it does not settle a cylinder: paint further along the shaft as well as round it.",
        FitMeasure.InOnePlane => "This paint lies in one plane, so it does not settle a sphere: paint further over the curve.",
        FitMeasure.Unsettled => $"This paint does not settle a {FitMeasure.Title(shape).ToLowerInvariant()}: paint round the shaft and along it.",
        _ => $"There are too few painted points for a {FitMeasure.Title(shape).ToLowerInvariant()}: paint a wider area.",
    };

    /// <summary>Begin fitting a shape: its spots are picked one by one, then Finish.</summary>
    public void WantFit(string shape)
    {
        if (_model == null || !FitMeasure.Shapes.Contains(shape)) return;
        StartPicking(AnnotationKind.Fit);
        _fitShape = shape;
        Refresh();
    }

    /// <summary>The shape fitted to the spots picked so far, or none yet.</summary>
    private FitMeasure.Fitted? FitSoFar(out string problem) =>
        FitMeasure.Of(_fitShape, _points.Select(p => D(p.Point)).ToList(), out problem);

    /// <summary>A fit's figure for showing: the diameter of a sphere or a circle, how flat a plane is.</summary>
    public static string FitFigure(FitMeasure.Fitted fit) =>
        fit.Shape == FitMeasure.Plane ? "fits to " + Measure.Show(fit.Rms) : "\u00d8 " + Measure.Show(fit.Diameter);

    /// <summary>Why spots do not settle a shape, in words.</summary>
    private static string FitProblem(string shape, string problem) => problem switch
    {
        FitMeasure.OnOneLine => "These spots lie on one line: pick some off it.",
        FitMeasure.InOnePlane when shape == FitMeasure.Cylinder => "These spots lie in one plane, so they do not settle a cylinder: pick some further along the shaft as well as round it.",
        FitMeasure.InOnePlane => "These spots lie in one plane, so they do not settle a sphere: pick some further over the curve.",
        FitMeasure.Unsettled => $"These spots do not settle a {FitMeasure.Title(shape).ToLowerInvariant()}: pick more, round the shaft and along it.",
        _ => $"A {FitMeasure.Title(shape).ToLowerInvariant()} needs {FitMeasure.Fewest(shape)} spots or more.",
    };

    // ---- Heights from a plane or a line -------------------------------------------------------

    /// <summary>The ways a height can be measured that "+ Height…" offers first: (way, words, tip).</summary>
    public static readonly (string Way, string Text, string Tip)[] HeightChoices =
    {
        (HeightMeasure.Plane, "Above a plane through three points", "Click three points to lay a plane through (round the rim of a fossa, say), then the point to measure: its height above the plane, square to it"),
        (HeightMeasure.Line, "From a line: a subtense", "Click where the chord starts and where it ends, then the point to measure: its distance from the chord, square to it, and where along the chord that falls"),
    };

    /// <summary>The ids of "+ Height…" lines for planes taken from features start here.</summary>
    public const int HeightFromFeature = 100;

    /// <summary>
    /// The planes a height can be measured from, among the features: fitted
    /// planes, the planes of fitted circles (a rim), and kept sections that
    /// are one plane. Each with its words for a menu, and a middle and a
    /// normal on the plane.
    /// </summary>
    public List<(Annotation Feature, string Text, double[] Middle, double[] Normal)> PlanesToMeasureFrom()
    {
        SurfaceGraph? graph = Surface?.Invoke();
        List<(Annotation, string, double[], double[])> planes = new();
        foreach ((Annotation annotation, _) in _rows)
        {
            if (PlaneOf(annotation, graph) is not { } plane) continue;
            string name = Named(annotation);
            string text = annotation.Kind == AnnotationKind.Section ? $"Above {name} (a kept slice)"
                : annotation.Fit == FitMeasure.Circle ? $"Above the plane of {name} (a fitted circle)" : $"Above {name} (a fitted plane)";
            planes.Add((annotation, text, plane.Middle, plane.Normal));
        }
        return planes;
    }

    /// <summary>The plane a feature gives to measure a height from: a fitted plane's or circle's, or a kept section's when it is one plane.</summary>
    private static (double[] Middle, double[] Normal)? PlaneOf(Annotation annotation, SurfaceGraph? graph)
    {
        if (annotation.Kind == AnnotationKind.Fit && AnnotationLayer.FitOf(annotation, graph) is { Shape: FitMeasure.Plane or FitMeasure.Circle } fit)
            return (fit.Centre, fit.Normal);
        if (annotation.Kind == AnnotationKind.Section && SectionPlane.FromWord(annotation.Section) is { Thickness: 0 } plane)
        {
            // The middle of the outline when it was kept, brought onto the plane.
            double off = plane.Axis[0] * annotation.Start[0] + plane.Axis[1] * annotation.Start[1] + plane.Axis[2] * annotation.Start[2] - plane.At;
            return (new[] { annotation.Start[0] - plane.Axis[0] * off, annotation.Start[1] - plane.Axis[1] * off, annotation.Start[2] - plane.Axis[2] * off }, plane.Axis);
        }
        return null;
    }

    private void FillHeightMenu()
    {
        _heightMenu.Clear();
        for (int i = 0; i < HeightChoices.Length; i++)
        {
            _heightMenu.AddItem(HeightChoices[i].Text, i);
            _heightMenu.SetItemTooltip(_heightMenu.GetItemIndex(i), Bones.Ui.Tips.Text(HeightChoices[i].Tip));
        }
        // Then the planes the features give, after a line: a fitted plane or circle, or a kept section.
        _heightMenu.AddSeparator();
        List<(Annotation Feature, string Text, double[] Middle, double[] Normal)> planes = PlanesToMeasureFrom();
        for (int i = 0; i < planes.Count; i++)
        {
            _heightMenu.AddItem(planes[i].Text, HeightFromFeature + i);
            _heightMenu.SetItemTooltip(_heightMenu.GetItemIndex(HeightFromFeature + i), Bones.Ui.Tips.Text("Click the point to measure: its height above this plane, square to it. The plane is copied into the measurement, so later changes to the feature do not change it"));
        }
        if (planes.Count == 0)
        {
            _heightMenu.AddItem(HeightFromNoneText, HeightFromFeature - 1);
            int at = _heightMenu.GetItemIndex(HeightFromFeature - 1);
            _heightMenu.SetItemDisabled(at, true);
            _heightMenu.SetItemTooltip(at, Bones.Ui.Tips.Text("Fit a plane or a circle (+ Fit…), or keep a slice, first: a height can then be measured above its plane"));
        }
    }

    /// <summary>The "+ Height…" menu's greyed line while no feature gives a plane.</summary>
    public const string HeightFromNoneText = "Above a plane you have (none yet)";

    /// <summary>For tests: the "+ Height…" menu's lines as they stand, and whether each can be chosen.</summary>
    public List<(string Text, bool Available)> HeightMenuLines()
    {
        FillHeightMenu();
        return Enumerable.Range(0, _heightMenu.ItemCount).Where(i => !_heightMenu.IsItemSeparator(i))
            .Select(i => (_heightMenu.GetItemText(i), !_heightMenu.IsItemDisabled(i))).ToList();
    }

    private void HeightChosen(int id)
    {
        if (id >= 0 && id < HeightChoices.Length) WantHeight(HeightChoices[id].Way);
        else if (id >= HeightFromFeature && PlanesToMeasureFrom() is var planes && id - HeightFromFeature < planes.Count)
            WantHeightFrom(planes[id - HeightFromFeature].Feature.Id);
    }

    /// <summary>Begin a height above a plane through three points, or from a line (a subtense): all its points are picked.</summary>
    public void WantHeight(string way)
    {
        if (_model == null || way is not (HeightMeasure.Plane or HeightMeasure.Line)) return;
        StartPicking(AnnotationKind.Height);
        _heightWay = way;
        Refresh();
    }

    /// <summary>Begin a height above the plane of a feature (a fitted plane or circle, a kept section): only the point is picked.</summary>
    public void WantHeightFrom(string id)
    {
        if (_model == null || Row(id) is not { } row || PlaneOf(row.Annotation, Surface?.Invoke()) is not { } plane) return;
        StartPicking(AnnotationKind.Height);
        _heightWay = HeightMeasure.Taken;
        _heightPlane = HeightMeasure.PointsOn(plane.Middle, plane.Normal, Math.Max(SubjectRadius * 0.1, 1.0));
        _heightFrom = Named(row.Annotation);
        Refresh();
    }

    /// <summary>How many points the height being picked still takes in all, the reference's included.</summary>
    private int HeightPoints => _heightWay == HeightMeasure.Taken ? 1 : HeightMeasure.Points(_heightWay);

    // ---- Measuring with a board ---------------------------------------------------------------

    /// <summary>The ways a board measurement's direction can be chosen, as the "+ Board…" menu offers them: (way, words, whether it can be had here, tip).</summary>
    public List<(string Way, string Text, bool Available, string Tip)> BoardChoices()
    {
        bool views = _model?.Views.Orientation != null;
        const string needsViews = " Needs the scan's views set up (Set up page).";
        return new()
        {
            (BoardMeasure.Greatest, "Greatest length", true, "The longest the scan measures in any direction: the plates close along the line between its two points farthest apart"),
            (BoardMeasure.Breadth, "Greatest breadth (square to its length)", true, "The widest the scan measures square to its greatest length"),
            (BoardMeasure.Superior, "Top to bottom", views, "Along the scan's superior–inferior direction, from its set-up." + (views ? "" : needsViews)),
            (BoardMeasure.Right, "Side to side", views, "Along the scan's right–left direction, from its set-up." + (views ? "" : needsViews)),
            (BoardMeasure.Anterior, "Front to back", views, "Along the scan's anterior–posterior direction, from its set-up." + (views ? "" : needsViews)),
            (BoardMeasure.Line, "Along a line you pick…", true, "Click two spots: the plates close on the scan along the direction from the first to the second"),
        };
    }


    /// <summary>The board's choices of direction, at a place on the screen (under "+ Board…", or under the Measure menu's title in the heading of this panel).</summary>
    public void OpenBoardMenuAt(Vector2 onScreen)
    {
        if (_model == null || !IsInsideTree()) return;
        _boardMenu.Clear();
        List<(string Way, string Text, bool Available, string Tip)> choices = BoardChoices();
        for (int i = 0; i < choices.Count; i++)
        {
            if (choices[i].Way == BoardMeasure.Line) _boardMenu.AddSeparator();
            _boardMenu.AddItem(choices[i].Text, System.Array.IndexOf(BoardMeasure.Ways, choices[i].Way));
            int at = _boardMenu.GetItemIndex(System.Array.IndexOf(BoardMeasure.Ways, choices[i].Way));
            _boardMenu.SetItemDisabled(at, !choices[i].Available);
            _boardMenu.SetItemTooltip(at, Bones.Ui.Tips.Text(choices[i].Tip));
        }
        _boardMenu.Position = (Vector2I)onScreen;
        _boardMenu.ResetSize();
        _boardMenu.Popup();
    }

    public bool BoardMenuIsOpen => _boardMenu.Visible;
    public void CloseBoardMenu() => _boardMenu.Hide();

    /// <summary>Measure with a board, its direction chosen one of the ways of <see cref="BoardMeasure"/>. Along a line, the line is picked first.</summary>
    public void WantBoard(string way)
    {
        if (_model == null || !BoardMeasure.Ways.Contains(way)) return;
        if (BoardChoices().FirstOrDefault(c => c.Way == way) is { Available: false }) return;
        StopPainting();
        CancelPicking();
        if (way == BoardMeasure.Line)
        {
            StartPicking(AnnotationKind.Board);
            return;
        }
        _boardWanted = way;
        TryAddBoard();
    }

    /// <summary>A board measurement waiting for the scan's surface is made once it is there.</summary>
    private void TryAddBoard()
    {
        if (_boardWanted.Length == 0 || _model == null) return;
        SurfaceGraph? graph = Surface?.Invoke();
        if (graph == null)
        {
            SurfaceNeeded?.Invoke();
            Refresh();
            Changed?.Invoke();
            return;   // Still being prepared; SurfaceReady() comes back here.
        }
        string way = _boardWanted;
        _boardWanted = "";
        ModelOrientation? orientation = _model.Views.Orientation;
        double[] line = _boardLine;
        _boardFor = _model;
        _boardTask = LongWork.Start(() =>
        {
            double[]? axis = way switch
            {
                BoardMeasure.Greatest => BoardMeasure.GreatestLengthAxis(graph),
                BoardMeasure.Breadth => BoardMeasure.GreatestLengthAxis(graph) is { } length ? BoardMeasure.GreatestBreadthAxis(graph, length) : null,
                BoardMeasure.Superior => orientation?.Superior,
                BoardMeasure.Right => orientation?.Right,
                BoardMeasure.Anterior => orientation?.Anterior,
                _ => line,
            };
            return axis == null ? null : BoardMeasure.Measure(graph, way, axis);
        });
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (_boardTask is not { IsCompleted: true } task) return;
        _boardTask = null;
        // A board asked on a scan that has since gone is dropped.
        if (_boardFor != _model || _model == null)
        {
            _replacingId = "";
            Refresh();
            return;
        }
        if (!task.IsCompletedSuccessfully || task.Result is not { } board)
        {
            _replacingId = "";
            Refresh();
            _prompt.Text = "The scan cannot be measured that way.";
            _promptTold = _prompt.Text;
            _prompt.Visible = true;
            PlacingBox.Visible = true;
            PromptChanged?.Invoke();
            return;
        }
        Add(board);
    }

    /// <summary>For tests: wait for a board being measured, and add it now.</summary>
    public void FinishBoardNow()
    {
        if (_boardTask == null) return;
        _boardTask.Wait();
        _Process(0);
    }

    private static string KindWord(AnnotationKind kind) => AnnotationLayer.KindWord(kind);

    private static ImageTexture Swatch(Color colour, bool selected, int size = 22)
    {
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool edge = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                image.SetPixel(x, y, edge && selected ? Colors.White : colour);
            }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Choose an annotation in the list, and optionally bring it to the middle of the view.</summary>
    public void Select(string id, bool focus = false)
    {
        if (id != _selectedId) _history.EndRun();
        if (id != _selectedId) _renaming = _noting = false;
        _selectedId = id;
        int row = _rows.FindIndex(r => r.Annotation.Id == id);
        Refresh();
        if (focus && row >= 0)
        {
            double[] at = _rows[row].Annotation.Start, way = _rows[row].Annotation.Normal;
            Focus?.Invoke(new Vector3((float)at[0], (float)at[1], (float)at[2]), way is { Length: 3 } ? new Vector3((float)way[0], (float)way[1], (float)way[2]) : Vector3.Zero);
        }
        Changed?.Invoke();
    }

    /// <summary>Choose a feature and put the cursor in its name, ready for editing.</summary>
    public void BeginEdit(string id)
    {
        if (Row(id) is not { } row) return;
        PageWanted?.Invoke(IsMark(row.Annotation.Kind) ? PageMarks : PageMeasures);
        Select(id);
        if (Selected() is not { Editable: true }) return;
        _renaming = true;
        Refresh();
        if (IsInsideTree() && _name.IsVisibleInTree())
        {
            _name.GrabFocus();
            _name.SelectAll();
        }
    }

    private (Annotation Annotation, bool Editable)? Selected() => Row(_selectedId);

    private (Annotation Annotation, bool Editable)? Row(string id)
    {
        int row = _rows.FindIndex(r => r.Annotation.Id == id);
        return row >= 0 ? _rows[row] : null;
    }

    private void Edit(Action<Annotation> change, bool relist, string what, string run = "")
    {
        if (_filling || Selected() is not { Editable: true } selected) return;
        Remember($"{what} {Named(selected.Annotation)}", run.Length > 0 ? run + ":" + selected.Annotation.Id : "");
        change(selected.Annotation);
        if (relist) FillList();
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>Give the chosen annotation a name. Does nothing if it is not the person's to edit.</summary>
    public void Rename(string name) => Edit(a => a.Name = name, relist: true, "renaming", run: "name");
    public void Annotate(string note) => Edit(a => a.Note = note, relist: true, "changing the note on", run: "note");
    /// <summary>Give the chosen annotation a colour, as "#rrggbb".</summary>
    public void Recolour(string hex) => Edit(a => a.Colour = hex, relist: true, "recolouring");
    public void SetShown(bool shown) => Edit(a => a.Shown = shown, relist: true, shown ? "showing" : "hiding");
    public void SetStudy(bool study) => Edit(a => a.Study = study, relist: false, "changing whether study sessions ask about");

    /// <summary>
    /// Show or hide one feature, whichever is chosen. Showing and hiding is a
    /// matter of looking, so it works on every feature; only what the person
    /// may edit is saved.
    /// </summary>
    public void SetShownFor(string id, bool shown)
    {
        if (Row(id) is not { } row || row.Annotation.Shown == shown) return;
        if (row.Editable) Remember($"{(shown ? "showing" : "hiding")} {Named(row.Annotation)}");
        row.Annotation.Shown = shown;
        FillList();
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>
    /// Write a measurement's figures on the model and in the list, or leave
    /// them off. Like showing and hiding, it works on every feature; only
    /// what the person may edit is saved.
    /// </summary>
    public void SetFiguresFor(string id, bool figures)
    {
        if (Row(id) is not { } row || row.Annotation.Figures == figures || !AnnotationLayer.HasFigures(row.Annotation, Surface?.Invoke())) return;
        if (row.Editable) Remember($"{(figures ? "showing" : "hiding")} the figures of {Named(row.Annotation)}");
        row.Annotation.Figures = figures;
        _detailsFor = ("", "");
        FillList();
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>Move a feature's name to a place in the model's coordinates; it stays there as the model turns.</summary>
    public void SetLabel(string id, Vector3 place)
    {
        if (Row(id) is not { } row) return;
        if (row.Editable) Remember($"moving the name of {Named(row.Annotation)}");
        row.Annotation.Label = D(place);
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>Put a feature's name back where it hovers by default, just off the surface.</summary>
    public void ResetLabel(string id)
    {
        if (Row(id) is not { } row || row.Annotation.Label.Length == 0) return;
        if (row.Editable) Remember($"putting the name of {Named(row.Annotation)} back");
        row.Annotation.Label = Array.Empty<double>();
        Refresh();
        SaveAndRedraw();
    }

    public void DeleteSelected()
    {
        if (_model == null || Selected() is not { Editable: true } selected) return;
        if (_paintingId == selected.Annotation.Id) { _paintingId = ""; _paint.Clear(); }
        if (_replacingId == selected.Annotation.Id) CancelPicking();
        Remember($"deleting {Named(selected.Annotation)}");
        Editable.Remove(selected.Annotation);
        _selectedId = "";
        FillList();
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>Show or hide every feature (the Mark menu's "Show every feature" and "Hide every feature", and Show all and Hide all here).</summary>
    public void SetAllShown(bool shown)
    {
        if (_model == null) return;
        // Showing and hiding is a matter of looking, not of content: it applies to everything
        // on screen, but only what the person may edit is saved.
        if (_rows.Any(r => r.Editable && r.Annotation.Shown != shown)) Remember(shown ? "showing every feature" : "hiding every feature");
        foreach ((Annotation annotation, _) in _rows) annotation.Shown = shown;
        FillList();
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>Show each feature's name beside it on the model, or not (the tick here, and the Mark menu's "Show names").</summary>
    public void SetShowNames(bool shown)
    {
        if (_showNames == shown) return;
        _showNames = shown;
        Changed?.Invoke();
    }

    /// <summary>Whether the scan on show has a measurement whose figures can be written on the model.</summary>
    public bool HasFiguresToShow => _model != null && _rows.Any(r => AnnotationLayer.HasFigures(r.Annotation, Surface?.Invoke()));

    /// <summary>Whether every measurement's figures are written on the model (the Measure menu's "Figures on the view").</summary>
    public bool AllFiguresShown
    {
        get
        {
            SurfaceGraph? graph = Surface?.Invoke();
            List<Annotation> measured = _rows.Select(r => r.Annotation).Where(a => AnnotationLayer.HasFigures(a, graph)).ToList();
            return measured.Count > 0 && measured.All(a => a.Figures);
        }
    }

    /// <summary>Write every measurement's figures on the model, or leave them all off: one step to undo.</summary>
    public void SetAllFigures(bool figures)
    {
        if (_model == null) return;
        SurfaceGraph? graph = Surface?.Invoke();
        List<(Annotation Annotation, bool Editable)> measured = _rows.Where(r => AnnotationLayer.HasFigures(r.Annotation, graph) && r.Annotation.Figures != figures).ToList();
        if (measured.Count == 0) return;
        if (measured.Any(r => r.Editable)) Remember(figures ? "showing every measurement's figures" : "hiding every measurement's figures");
        foreach ((Annotation annotation, _) in measured) annotation.Figures = figures;
        _detailsFor = ("", "");
        FillList();
        Refresh();
        SaveAndRedraw();
    }

    // ---- The right-click menu ----------------------------------------------------

    public const int MenuEdit = 0, MenuShowHide = 1, MenuGoTo = 2, MenuLabelHome = 3, MenuPaint = 4, MenuDelete = 5, MenuPlaceAgain = 6, MenuFigures = 7, MenuLaySection = 8, MenuSaveOutline = 9, MenuFitPaint = 10, MenuHeightFrom = 11, MenuTable = 12, MenuTurnAbout = 13,
        MenuNotes = 14, MenuCopy = 15, MenuStudy = 16;
    /// <summary>The words of the right-click's lines that are checked in tests and named in the help.</summary>
    public const string MenuFiguresText = "Show its figures on the view", MenuRenameText = "Rename", MenuNotesText = "Notes…", MenuCopyText = "Copy its figures", MenuStudyText = "Ask about this in study sessions";

    public const string MenuFitPaintText = "Fit a shape to this paint…", MenuHeightFromText = "Measure a height above this plane", MenuTableText = "Table of measurements…";
    /// <summary>The table of every feature's figures is wanted (from a feature's right-click).</summary>
    public event Action? TableWanted;
    public const string MenuPlaceAgainText = "Place it again", MenuPaintText = "Paint or unpaint it", MenuLaySectionText = "Lay this slice again", MenuSaveOutlineText = "Save its outline…";

    // ---- Sections kept as features ----

    /// <summary>A kept section is wanted laid through the scan again, as it was when it was kept.</summary>
    public event Action<Annotation>? SectionWanted;
    /// <summary>A kept section's outline is to be saved to a file.</summary>
    public event Action<Annotation>? SectionOutlineWanted;
    /// <summary>Whether a kept section has an outline to save (a box has none).</summary>
    public Func<Annotation, bool>? SectionOutlineSavable { get; set; }
    /// <summary>The one figure a kept section carries beside its name, from the viewer, which has the scan's surface.</summary>
    public Func<Annotation, string>? SectionValue { get; set; }
    /// <summary>A kept section's figures in full, as lines of text, from the viewer.</summary>
    public Func<Annotation, string>? SectionDetails { get; set; }

    /// <summary>Can a feature be added just now: a scan is on show whose features may be changed, or a person's own notes kept beside it.</summary>
    public bool CanAddFeatures => _model != null;

    /// <summary>
    /// Keep a section as a feature of the scan: the plane as it lies, named,
    /// coloured, hidden and shown, taken back and saved like any other
    /// feature. Returns the new feature's id, or nothing when there is no
    /// scan to keep it with.
    /// </summary>
    public string AddSection(SectionPlane plane, double[] middle)
    {
        if (_model == null) return "";
        CancelPicking();
        Add(new Annotation
        {
            Kind = AnnotationKind.Section,
            Section = plane.ToWord(),
            Start = new[] { middle[0], middle[1], middle[2] },
            Normal = plane.FaceDirection,
            // A section is the person's working, like a measurement, not a named feature of the bone.
            Study = false,
        });
        return _selectedId;
    }

    /// <summary>The choices the right-click menu offers for a feature, as (id, text, available).</summary>
    public List<(int Id, string Text, bool Available)> MenuFor(string id)
    {
        List<(int, string, bool)> items = new();
        if (Row(id) is not { } row) return items;
        // As M12-chosen draws it: going to it first, then what it shows, its words, its place, its figures, and hiding and deleting last.
        items.Add((MenuGoTo, "Go to it", true));
        items.Add((MenuTurnAbout, "Turn about it", true));
        if (AnnotationLayer.HasFigures(row.Annotation, Surface?.Invoke())) items.Add((MenuFigures, MenuFiguresText, true));
        items.Add((MenuEdit, row.Editable ? MenuRenameText : "Show its details", true));
        if (row.Editable) items.Add((MenuNotes, MenuNotesText, true));
        items.Add((MenuLabelHome, "Put the name back beside it", row.Annotation.Label.Length == 3));
        // Changing where a feature is works as adding it did: its place is picked again, or its paint is brushed again.
        if (row.Annotation.Kind == AnnotationKind.Section)
        {
            items.Add((MenuLaySection, MenuLaySectionText, true));
            items.Add((MenuSaveOutline, MenuSaveOutlineText, SectionOutlineSavable?.Invoke(row.Annotation) ?? false));
        }
        else if (row.Annotation.Kind == AnnotationKind.Brush && row.Editable) items.Add((MenuPaint, MenuPaintText, true));
        // A shape fitted to paint keeps a copy of the paint: it has no place to pick. Fit again from the paint instead.
        else if (FitMeasure.FromPaint(row.Annotation)) { }
        else if (CanPlaceAgain(row)) items.Add((MenuPlaceAgain, MenuPlaceAgainText, true));
        // Any painted area, the pack's too, can have a shape fitted to it: the fit is the person's own measurement.
        if (row.Annotation.Kind == AnnotationKind.Brush) items.Add((MenuFitPaint, MenuFitPaintText, row.Annotation.Painted.Count > 0));
        // A fitted plane or circle, or a kept section, gives a plane to measure a height from.
        if (PlaneOf(row.Annotation, Surface?.Invoke()) != null) items.Add((MenuHeightFrom, MenuHeightFromText, true));
        items.Add((MenuCopy, MenuCopyText, true));
        // Every feature's figures together, this one among them.
        items.Add((MenuTable, MenuTableText, true));
        if (row.Editable && _model is { Authoring: true }) items.Add((MenuStudy, MenuStudyText, true));
        items.Add((MenuShowHide, row.Annotation.Shown ? "Hide it" : "Show it", true));
        if (row.Editable) items.Add((MenuDelete, "Delete", true));
        return items;
    }

    /// <summary>Whether a feature's place can be picked again: it is the person's to change, and it was placed by picking (a board only along a picked line).</summary>
    private static bool CanPlaceAgain((Annotation Annotation, bool Editable) row) =>
        row.Editable && row.Annotation.Kind is not (AnnotationKind.Brush or AnnotationKind.Section) && !FitMeasure.FromPaint(row.Annotation)
        && (row.Annotation.Kind != AnnotationKind.Board || BoardMeasure.FromWord(row.Annotation.Board) is { Way: BoardMeasure.Line });

    /// <summary>Whether a line of a feature's right-click carries a tick, and the tick is on.</summary>
    public bool MenuTicked(string id, int action) => Row(id) is { } row && action switch
    {
        MenuFigures => row.Annotation.Figures,
        MenuStudy => row.Annotation.Study,
        _ => false,
    };

    /// <summary>The key that does a line of a feature's right-click, as the line shows it.</summary>
    public static string MenuKey(int action) => action switch { MenuEdit => "F2", MenuCopy => "Ctrl+C", MenuDelete => "Del", _ => "" };

    /// <summary>The tooltip of a line of a feature's right-click menu.</summary>
    public string MenuTipFor(string id, int action) => Row(id) is { } row ? MenuTip(action, row) : "";

    /// <summary>The feature whose right-click menu was last opened.</summary>
    public string MenuForId => _menuFor;

    /// <summary>Opens the right-click menu of a feature at a spot in the window; set by the window, whose menus draw it.</summary>
    public Action<string, Vector2>? MenuOpener { get; set; }
    /// <summary>Whether that menu is open now.</summary>
    public Func<bool>? MenuShownNow { get; set; }
    /// <summary>Closes that menu.</summary>
    public Action? MenuCloser { get; set; }
    /// <summary>A feature's figures are wanted on the clipboard (Copy its figures, Ctrl+C).</summary>
    public event Action<Annotation>? CopyWanted;

    /// <summary>Give a feature one of the palette's colours (the right-click's row of colours).</summary>
    public void RecolourFor(string id, string hex)
    {
        if (Row(id) is not { Editable: true }) return;
        if (id != _selectedId) Select(id);
        Recolour(hex);
    }

    /// <summary>The tooltip of a line of a feature's right-click menu.</summary>
    private static string MenuTip(int id, (Annotation Annotation, bool Editable) row) => id switch
    {
        MenuEdit => row.Editable ? "Change the feature's name (F2)" : "See the feature's name, note and figures (it comes with the pack, so it cannot be changed here)",
        MenuNotes => "Write or change the feature's note: it shows under its name in the list, and when the pointer rests on its name on the model",
        MenuCopy => "Put this feature's figures on the clipboard, one to a row, in millimetres and degrees, ready to paste into a spreadsheet (Ctrl+C)",
        MenuStudy => "Whether study sessions may ask the student to find or name this feature",
        MenuShowHide => row.Annotation.Shown ? "Take it off the model for now; it stays in the list" : "Show it on the model again",
        MenuFigures => row.Annotation.Figures ? "Take its figures (lengths, areas, angles) off the model, keeping the feature" : "Show its figures on the model beside it",
        MenuGoTo => "Turn the model so that this feature faces you",
        MenuTurnAbout => "Turn the model about this feature from now on, until you centre the scan again (F)",
        MenuLabelHome => "Put its name back in its own place beside it, after it was dragged",
        MenuLaySection => "Lay this kept slice on the scan again, as the slice on show",
        MenuSaveOutline => "Save the slice's outline as a drawing file",
        MenuPaint => "Brush more of the surface into it, or out of it",
        MenuPlaceAgain => "Pick the feature's place on the bone again, as when it was added",
        MenuFitPaint => "Fit a sphere, circle, plane or cylinder to the painted surface",
        MenuHeightFrom => "Measure how high a point stands above this feature's plane",
        MenuTable => "Every feature and measurement of the scan in one table, to copy or save",
        MenuDelete => "Delete the feature (Ctrl+Z takes it back)",
        _ => "",
    };

    /// <summary>Open the right-click menu for a feature at a spot in the window.</summary>
    public void OpenMenu(string id, Vector2 windowPosition)
    {
        if (MenuFor(id).Count == 0) return;
        _menuFor = id;
        Select(id);
        if (!IsInsideTree()) return;
        Vector2 onScreen = GetScreenPosition() + (windowPosition - GlobalPosition);
        _menuAt = new Vector2I((int)onScreen.X, (int)onScreen.Y);
        // The menu is drawn by the window's menus (the bar's look, with its colours as one row): see MenuOpener.
        MenuOpener?.Invoke(id, windowPosition);
    }

    public bool MenuIsOpen => MenuShownNow?.Invoke() ?? false;
    public void CloseMenu() => MenuCloser?.Invoke();

    /// <summary>Carry out one of the right-click menu's choices.</summary>
    public void MenuAction(string id, int action)
    {
        if (Row(id) is not { } row) return;
        switch (action)
        {
            case MenuEdit: BeginEdit(id); break;
            case MenuNotes: BeginNotes(id); break;
            case MenuCopy: CopyWanted?.Invoke(row.Annotation); break;
            case MenuStudy:
                if (!row.Editable) break;
                Select(id);
                SetStudy(!row.Annotation.Study);
                break;
            case MenuLaySection: SectionWanted?.Invoke(row.Annotation); break;
            case MenuSaveOutline: SectionOutlineWanted?.Invoke(row.Annotation); break;
            case MenuShowHide: SetShownFor(id, !row.Annotation.Shown); break;
            case MenuFigures: SetFiguresFor(id, !row.Annotation.Figures); break;
            case MenuGoTo: Select(id, focus: true); break;
            case MenuTurnAbout:
                double[] place = row.Annotation.Start;
                TurnAbout?.Invoke(new Vector3((float)place[0], (float)place[1], (float)place[2]));
                break;
            case MenuLabelHome: ResetLabel(id); break;
            case MenuPaint: ResumePainting(id); break;
            case MenuPlaceAgain: PlaceAgain(id); break;
            case MenuFitPaint: OpenFitPaintMenu(id); break;
            case MenuHeightFrom: WantHeightFrom(id); break;
            case MenuTable: TableWanted?.Invoke(); break;
            case MenuDelete: Select(id); DeleteSelected(); break;
        }
    }

    // ---- Picking on the model --------------------------------------------------

    /// <summary>Begin adding a feature; the next picks on the model place it. A brush starts painting straight away.</summary>
    public void StartPicking(AnnotationKind kind)
    {
        if (_model == null) return;
        StopPainting();
        _replacingId = "";
        // A board still being measured is dropped: the clicks are for this feature now.
        _boardWanted = "";
        _boardTask = null;
        _fitPaintWanted = null;
        _angleLines = false;
        _fitShape = FitMeasure.Sphere;
        _heightWay = HeightMeasure.Plane;
        _heightPlane = null;
        _heightFrom = "";
        _picking = kind;
        _firstPick = null;
        _waitingForSurface = null;
        _points.Clear();
        if (kind is AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Brush) SurfaceNeeded?.Invoke();
        if (kind == AnnotationKind.Brush)
        {
            _picking = null;
            Annotation painted = new() { Kind = AnnotationKind.Brush };
            _stepsBeforeNewPaint = _history.Steps;
            Add(painted, focusName: false);
            BeginPainting(painted.Id, isNew: true);
            return;
        }
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>
    /// Pick an existing feature's place on the model again, as when it was
    /// first added. Its name, note and colour are kept, and its name moves
    /// with it. A painted area is repainted with the brush instead.
    /// </summary>
    public void PlaceAgain(string id)
    {
        if (_model == null || Row(id) is not { Editable: true } row) return;
        // A board's place is the scan's own unless it was measured along a picked line.
        if (row.Annotation.Kind == AnnotationKind.Board && BoardMeasure.FromWord(row.Annotation.Board) is not { Way: BoardMeasure.Line }) return;
        // A kept section is laid again instead ("Lay this section again"); it has no place to pick. Nor has a shape fitted to paint.
        if (row.Annotation.Kind == AnnotationKind.Section || FitMeasure.FromPaint(row.Annotation)) return;
        if (row.Annotation.Kind == AnnotationKind.Brush)
        {
            ResumePainting(id);
            return;
        }
        StopPainting();
        CancelPicking();
        Select(id);
        StartPicking(row.Annotation.Kind);
        // An angle is picked again in the form it has: at a corner, or between two lines.
        _angleLines = row.Annotation.Kind == AnnotationKind.Angle && row.Annotation.Path.Count == 4;
        if (row.Annotation.Kind == AnnotationKind.Fit && row.Annotation.Fit is { } shape) _fitShape = shape;
        // A height is picked again the way it was measured; above a plane taken from a feature, only its point, the plane kept.
        if (row.Annotation.Kind == AnnotationKind.Height && row.Annotation.Height is { } way && HeightMeasure.Ways.Contains(way))
        {
            _heightWay = way;
            if (way == HeightMeasure.Taken && row.Annotation.Path.Count == 4) _heightPlane = row.Annotation.Path.Take(3).Select(p => p.ToArray()).ToList();
        }
        _replacingId = id;
        Refresh();
    }

    public void CancelPicking()
    {
        bool hadDraft = _points.Count > 0;
        _replacingId = "";
        _boardWanted = "";
        _boardTask = null;
        _picking = null;
        _firstPick = null;
        _waitingForSurface = null;
        _points.Clear();
        if (_prompt != null) Refresh();
        if (hadDraft) Changed?.Invoke();
    }

    /// <summary>
    /// A spot on the model was picked while a feature is being added.
    /// Position and surface direction are in the model's coordinates.
    /// </summary>
    public void Picked(Vector3 point, Vector3 normal)
    {
        if (_model == null || _picking == null || _waitingForSurface != null) return;
        if (_picking == AnnotationKind.Point)
        {
            Add(new Annotation { Kind = AnnotationKind.Point, Start = D(point), Normal = D(normal) });
            return;
        }
        if (IsPickingMany)
        {
            // An angle's corner and ends must be three different spots, and a line (of a board, or of an angle between two lines) has two.
            float sameSpot = Mathf.Max(SubjectRadius, 1e-6f) * 1e-4f;
            bool refused = _picking == AnnotationKind.Board || (_picking == AnnotationKind.Angle && !_angleLines)
                ? _points.Any(p => p.Point.DistanceTo(point) <= sameSpot)
                : _picking == AnnotationKind.Angle ? _points.Count % 2 == 1 && _points[^1].Point.DistanceTo(point) <= sameSpot
                // A height's plane or line needs points apart; the point measured may lie anywhere.
                : _picking == AnnotationKind.Height && _points.Count < HeightPoints - 1 && _points.Any(p => p.Point.DistanceTo(point) <= sameSpot);
            if (refused)
            {
                _prompt.Text = "That spot is picked already: click another.";
                _promptTold = _prompt.Text;
                PromptChanged?.Invoke();
                return;
            }
            _points.Add((point, normal));
            // An angle is done at its third point.
            if (_picking == AnnotationKind.Angle && _points.Count == AnglePoints && FinishPicking()) return;
            if (_picking == AnnotationKind.Height)
            {
                // Three points on one line lay no plane: the third is taken back, and the view says why.
                if (_heightWay == HeightMeasure.Plane && _points.Count == 3
                    && SectionPlane.Through(D(_points[0].Point), D(_points[1].Point), D(_points[2].Point), null, out _) == null)
                {
                    _points.RemoveAt(2);
                    _prompt.Text = "Those three points lie on one line, so they lay no plane: click a third point off the line.";
                    _promptTold = _prompt.Text;
                    PromptChanged?.Invoke();
                    Changed?.Invoke();
                    return;
                }
                // A height is done at its last point.
                if (_points.Count == HeightPoints && FinishPicking()) return;
            }
            // A board's line is done at its second point: the board closes along its direction.
            if (_picking == AnnotationKind.Board && _points.Count == 2)
            {
                Vector3 along = (_points[1].Point - _points[0].Point).Normalized();
                _boardLine = new double[] { along.X, along.Y, along.Z };
                _points.Clear();
                _picking = null;
                _boardWanted = BoardMeasure.Line;
                TryAddBoard();
                Changed?.Invoke();
                return;
            }
            Refresh();
            Changed?.Invoke();
            return;
        }
        if (_firstPick == null)
        {
            _firstPick = point;
            _firstNormal = normal;
            Refresh();
            return;
        }
        _waitingForSurface = (_firstPick.Value, _firstNormal, point);
        Refresh();
        TryFinishOnSurface();
    }

    /// <summary>How many spots have been clicked for the feature being added and not yet taken back.</summary>
    public int SpotsPicked => _picking == null ? 0 : IsPickingMany ? _points.Count : _firstPick != null ? 1 : 0;

    /// <summary>
    /// While a feature is being added: take back the last spot clicked (a point
    /// of a measurement of several points; the first click of a line or a round
    /// area). Returns false when there is nothing to take back.
    /// </summary>
    public bool TakeBackLastPick()
    {
        if (_picking == null || _waitingForSurface != null) return false;
        if (IsPickingMany)
        {
            if (_points.Count == 0) return false;
            UndoPoint();
            return true;
        }
        if (_firstPick == null) return false;
        _firstPick = null;
        Refresh();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Take back the last point of a distance or polygon being picked.</summary>
    public void UndoPoint()
    {
        if (!IsPickingMany || _points.Count == 0) return;
        _points.RemoveAt(_points.Count - 1);
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>Finish a distance (two points or more) or a polygon (three or more). Returns false if there are too few points yet.</summary>
    public bool FinishPicking()
    {
        if (_model == null || !IsPickingMany) return false;
        int needed = _picking switch { AnnotationKind.Distance => 2, AnnotationKind.Angle => AnglePoints, AnnotationKind.Fit => FitMeasure.Fewest(_fitShape), AnnotationKind.Height => HeightPoints, _ => 3 };
        if (_points.Count < needed) return false;
        // A shape is kept only when its spots settle it; otherwise the picking goes on, and the reason is given.
        if (_picking == AnnotationKind.Fit && FitSoFar(out string problem) == null)
        {
            _prompt.Text = FitProblem(_fitShape, problem);
            _promptTold = _prompt.Text;
            PromptChanged?.Invoke();
            return false;
        }
        Annotation measured = new()
        {
            Kind = _picking!.Value,
            Start = D(_points[0].Point),
            Stop = D(_points[^1].Point),
            // An angle's name sits by its corner, so it takes the surface's direction there.
            Normal = D(_points[_picking == AnnotationKind.Angle && !_angleLines ? 1 : 0].Normal),
            Path = _points.Select(p => D(p.Point)).ToList(),
            Fit = _picking == AnnotationKind.Fit ? _fitShape : null,
            // A measurement is the person's working, not a named feature of the bone.
            Study = false,
        };
        if (_picking == AnnotationKind.Height)
        {
            // The plane taken from a feature comes first, as three points on it; the point measured is last, and the name sits by it.
            measured.Height = _heightWay;
            if (_heightWay == HeightMeasure.Taken && _heightPlane != null) measured.Path = _heightPlane.Select(p => p.ToArray()).Concat(measured.Path).ToList();
            measured.Start = measured.Path[^1].ToArray();
            measured.Normal = D(_points[^1].Normal);
            if (HeightMeasure.Of(measured) == null) return false;
        }
        string from = _heightFrom;
        _points.Clear();
        Add(measured, heightFrom: from);
        return true;
    }

    /// <summary>The surface has been prepared: finish a line or area that was waiting for it.</summary>
    public void SurfaceReady()
    {
        _detailsFor = ("", "");
        TryFinishOnSurface();
        TryAddBoard();
        if (_fitPaintWanted is { } wanted)
        {
            _fitPaintWanted = null;
            FitToPaint(wanted.Paint, wanted.Shape);
        }
        // A kept section's figure, and a shape fitted to paint, are worked out from the surface: the list can give them now.
        if (_measuresRows != null && _rows.Any(r => r.Annotation.Kind == AnnotationKind.Section || FitMeasure.FromPaint(r.Annotation))) FillList();
        if (_prompt != null) Refresh();
    }

    private void TryFinishOnSurface()
    {
        if (_model == null || _picking == null || _waitingForSurface is not { } waiting) return;
        SurfaceGraph? graph = Surface?.Invoke();
        if (graph == null)
        {
            SurfaceNeeded?.Invoke();
            return;   // Still being prepared; SurfaceReady() comes back here.
        }

        int from = graph.NearestPoint(waiting.Start.X, waiting.Start.Y, waiting.Start.Z);
        int to = graph.NearestPoint(waiting.Stop.X, waiting.Stop.Y, waiting.Stop.Z);
        List<double[]> path = graph.Way(from, to);
        _waitingForSurface = null;
        if (path.Count < 2)
        {
            // Keep the start; ask for another stop.
            _prompt.Text = "Those two spots are not joined by surface. Pick the second spot again, on the same piece of bone.";
            _promptTold = _prompt.Text;
            PromptChanged?.Invoke();
            return;
        }

        if (_picking == AnnotationKind.Line)
        {
            Add(new Annotation
            {
                Kind = AnnotationKind.Line,
                Start = path[0].ToArray(),
                Stop = path[^1].ToArray(),
                Normal = graph.NormalOf(graph.NearestPoint(path[path.Count / 2][0], path[path.Count / 2][1], path[path.Count / 2][2])),
                Path = path,
            });
        }
        else
        {
            Add(new Annotation
            {
                Kind = AnnotationKind.Area,
                Start = graph.PositionOf(from),
                Stop = graph.PositionOf(to),
                Normal = graph.NormalOf(from),
                Radius = Measure.Length(path),
            });
        }
    }

    private static double[] D(Vector3 v) => new double[] { v.X, v.Y, v.Z };

    private static string NameFor(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Brush => "Painted area",
        AnnotationKind.Polygon => "Polygon",
        _ => char.ToUpperInvariant(KindWord(kind)[0]) + KindWord(kind)[1..],
    };

    private void Add(Annotation annotation, bool focusName = true, string heightFrom = "")
    {
        if (_replacingId.Length > 0)
        {
            // An existing feature is being placed again: it takes the new place and keeps everything else.
            string replacing = _replacingId;
            _replacingId = "";
            if (Row(replacing) is { Editable: true } row && row.Annotation.Kind == annotation.Kind)
            {
                Annotation old = row.Annotation;
                Remember($"placing {Named(old)} again");
                if (old.Label.Length == 3)
                    for (int i = 0; i < 3; i++) old.Label[i] += annotation.Start[i] - old.Start[i];
                old.Start = annotation.Start;
                old.Stop = annotation.Stop;
                old.Normal = annotation.Normal;
                old.Path = annotation.Path;
                old.Radius = annotation.Radius;
                old.Board = annotation.Board;
                old.Fit = annotation.Fit;
                old.Height = annotation.Height;
                _picking = null;
                _firstPick = null;
                _selectedId = old.Id;
                _detailsFor = ("", "");
                FillList();
                Refresh();
                SaveAndRedraw();
                return;
            }
        }
        List<Annotation> list = Editable;
        Remember(annotation.Kind == AnnotationKind.Brush ? "adding a painted area" : $"adding a {KindWord(annotation.Kind)}");
        // Ids must not clash between the pack's annotations and the person's own.
        annotation.Id = ModelSettingsStore.NewAnnotationId(_model!.Product.Annotations.Concat(_model.Own.Annotations));
        if (!_model.Authoring) annotation.Id = "my-" + annotation.Id;
        int sameKind = list.Count(a => a.Kind == annotation.Kind) + 1;
        if (annotation.Kind == AnnotationKind.Board && BoardMeasure.FromWord(annotation.Board) is { } board)
        {
            // A board measurement is named for how it was measured, numbered only when that name is taken.
            string title = BoardMeasure.Title(board.Way), name = title;
            for (int n = 2; list.Any(a => a.Name == name); n++) name = $"{title} {n}";
            annotation.Name = name;
        }
        else if (annotation.Kind == AnnotationKind.Fit && annotation.Fit is { } shape)
            annotation.Name = $"{FitMeasure.Title(shape)} {list.Count(a => a.Kind == AnnotationKind.Fit && a.Fit == shape) + 1}";
        else if (annotation.Kind == AnnotationKind.Height && annotation.Height is { } way)
        {
            // A height is named for what it is measured from: a subtense from a line, "Height above Plane 1" from a feature's plane.
            string title = way == HeightMeasure.Line ? "Subtense" : way == HeightMeasure.Taken && heightFrom.Length > 0 ? $"Height above {heightFrom}" : "Height";
            string name = way == HeightMeasure.Taken && heightFrom.Length > 0 ? title : $"{title} 1";
            for (int n = 2; list.Any(a => a.Name == name); n++) name = $"{title} {n}";
            annotation.Name = name;
        }
        else annotation.Name = $"{NameFor(annotation.Kind)} {sameKind}";
        // Marked from the landmark checklist: named for its landmark, and not waiting for a name to be typed.
        string landmark = "";
        if (NextLandmark is { } next && Bones.Core.LandmarkChecklist.MarkingKinds.Contains(annotation.Kind))
        {
            annotation.Name = next.Name;
            landmark = next.Id;
            NextLandmark = null;
            focusName = false;
        }
        annotation.Colour = Palette[list.Count % Palette.Length].Hex;
        list.Add(annotation);

        _picking = null;
        _firstPick = null;
        _selectedId = annotation.Id;
        _detailsFor = ("", "");
        FillList();
        Refresh();
        SaveAndRedraw();
        // Ready for the name to be typed straight away.
        if (focusName && IsInsideTree() && _name.IsVisibleInTree())
        {
            _name.GrabFocus();
            _name.SelectAll();
        }
        if (landmark.Length > 0) LandmarkMarked?.Invoke(landmark, annotation);
    }

    // ---- The landmark checklist's "not on this scan" (L-05) ----------------------

    /// <summary>The landmarks recorded as not on this scan: the pack's, and the person's own as well when they are not building content.</summary>
    public IReadOnlyCollection<string> NotOnScan =>
        _model == null ? Array.Empty<string>()
        : (_model.Product.NotOnScan ?? new List<string>()).Concat(_model.Authoring ? Enumerable.Empty<string>() : _model.Own.NotOnScan ?? new List<string>()).Distinct().ToList();

    /// <summary>True when the person may take a landmark's "not on this scan" back: it is in what they may change.</summary>
    public bool CanPutBackOnScan(string landmarkId) => _model != null && (EditableSettings.NotOnScan?.Contains(landmarkId) ?? false);

    /// <summary>Record a landmark as not on this scan, or take that back; saved with what the person may change, and taken back like any change.</summary>
    public void SetNotOnScan(string landmarkId, string name, bool notOnScan)
    {
        if (_model == null) return;
        List<string> list = EditableSettings.NotOnScan ?? new List<string>();
        if (notOnScan == list.Contains(landmarkId)) return;
        Remember(notOnScan ? $"setting {name} as not on this scan" : $"putting {name} back to mark");
        _history.EndRun();
        if (notOnScan) list.Add(landmarkId);
        else list.Remove(landmarkId);
        EditableSettings.NotOnScan = list.Count > 0 ? list : null;
        SaveAndRedraw();
    }

    // ---- The brush ----------------------------------------------------------------

    private void BeginPainting(string id, bool isNew)
    {
        _paintingId = id;
        _paintIsNew = isNew;
        _paintLoaded = isNew;
        _paintDirty = false;
        _paint.Clear();
        BrushErases = false;
        // Start with a brush about a twentieth of the model across, never less than half a unit.
        if (isNew || BrushRadius <= 0) BrushRadius = Math.Max(0.5, Math.Round(SubjectRadius * 0.05, 1));
        // Picking the brush up again starts from the paint already there: read it now when the surface is ready, so that nothing is taken off the view.
        if (!isNew && Row(id) is { } kept && Surface?.Invoke()?.PaintOf(kept.Annotation) is { } there)
        {
            _paint.UnionWith(there);
            _paintLoaded = true;
        }
        SurfaceNeeded?.Invoke();
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>Pick the brush up again on a painted area the person may edit.</summary>
    public void ResumePainting(string id)
    {
        if (Row(id) is not { Editable: true, Annotation.Kind: AnnotationKind.Brush }) return;
        StopPainting();
        CancelPicking();
        Select(id);
        BeginPainting(id, isNew: false);
    }

    /// <summary>
    /// The brush is over this spot of the model: paint there, or unpaint.
    /// Returns false when nothing could be done (the surface is still being prepared).
    /// </summary>
    /// <param name="erase">True to unpaint, false to paint, null to do whichever the brush is set to.</param>
    public bool PaintAt(Vector3 point, Vector3 normal, bool? erase = null) => PaintAlong(new[] { (point, normal) }, erase);

    /// <summary>
    /// The brush passes over these spots of the model: paint there, or
    /// unpaint, and draw it once. Returns false when nothing could be done
    /// (the surface is still being prepared, or there is no spot).
    /// </summary>
    public bool PaintAlong(IReadOnlyList<(Vector3 Point, Vector3 Normal)> spots, bool? erase = null)
    {
        if (_model == null || spots.Count == 0 || !IsPainting || Row(_paintingId) is not { Editable: true } row) return false;
        SurfaceGraph? graph = Surface?.Invoke();
        if (graph == null)
        {
            SurfaceNeeded?.Invoke();
            return false;
        }
        Annotation painted = row.Annotation;
        if (!_paintLoaded)
        {
            // Carry on from the paint already there, unless the scan has changed underneath it.
            if (graph.PaintOf(painted) is { } there) _paint.UnionWith(there);
            _paintLoaded = true;
        }
        List<int> centres = spots.Select(s => graph.NearestPoint(s.Point.X, s.Point.Y, s.Point.Z)).Where(c => c >= 0).ToList();
        if (centres.Count == 0) return false;
        bool removing = erase ?? BrushErases;
        if (!_paintDirty) _strokeBefore = Snapshot();
        if (!removing && _paint.Count == 0)
        {
            // The first dab is where the name points.
            painted.Start = D(spots[0].Point);
            painted.Normal = D(spots[0].Normal);
        }
        foreach (int centre in centres)
        {
            List<int> reach = graph.Reach(centre, BrushRadius);
            if (removing) _paint.ExceptWith(reach);
            else _paint.UnionWith(reach);
        }
        painted.PaintedOf = graph.PointCount;
        _paintDirty = true;
        PaintChanged?.Invoke(painted);
        return true;
    }

    /// <summary>A stroke ended: write the paint into the feature and save it.</summary>
    public void StrokeEnded()
    {
        if (!IsPainting || !_paintDirty || Row(_paintingId) is not { } row) return;
        _history.Record($"a stroke of the brush on {Named(row.Annotation)}", _strokeBefore);
        row.Annotation.Painted = Measure.ToRuns(_paint);
        _paintDirty = false;
        _detailsFor = ("", "");
        Refresh();
        SaveAndRedraw();
    }

    /// <summary>Put the brush down. A new painted area with no paint on it is dropped.</summary>
    public void StopPainting()
    {
        if (!IsPainting) return;
        StrokeEnded();
        string id = _paintingId;
        bool empty = _paintLoaded && _paint.Count == 0;
        _paintingId = "";
        _paint.Clear();
        if (_paintIsNew && empty && _model != null && Row(id) is { Editable: true } row)
        {
            Editable.Remove(row.Annotation);
            if (_selectedId == id) _selectedId = "";
            // Adding it and dropping it again come to nothing: there is no step to take back.
            _history.TrimTo(_stepsBeforeNewPaint);
            FillList();
        }
        Refresh();
        SaveAndRedraw();
    }

    public void SetBrushRadius(double radius)
    {
        BrushRadius = Math.Clamp(radius, 0.1, Math.Max(1.0, SubjectRadius));
        Refresh();
    }

    public void SetBrushErases(bool erases)
    {
        BrushErases = erases;
        Refresh();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.IsCommandOrControlPressed() && key.Keycode is Key.Z or Key.Y)
        {
            // Ctrl+Z takes a change back; Ctrl+Y or Ctrl+Shift+Z puts it back.
            bool back = key.Keycode == Key.Z && !key.ShiftPressed;
            if (back ? Undo() : Redo()) GetViewport().SetInputAsHandled();
            return;
        }
        if (key.Keycode is Key.Enter or Key.KpEnter && IsPickingMany && FinishPicking()) GetViewport().SetInputAsHandled();
        else if (key.Keycode == Key.Backspace && IsPickingMany && !key.IsCommandOrControlPressed())
        {
            // Backspace takes back the last point, as the placing box and the Mark menu say.
            if (_points.Count > 0) UndoPoint();
            GetViewport().SetInputAsHandled();
        }
        else if (ChosenFeatureKey(key)) GetViewport().SetInputAsHandled();
        else if (key.Keycode == Key.Escape && (IsPicking || IsPainting))
        {
            if (IsPainting) StopPainting();
            else CancelPicking();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>What can be said in figures about a feature: lengths, areas, each step of a distance.</summary>
    public string DetailsOf(Annotation annotation)
    {
        SurfaceGraph? graph = Surface?.Invoke();
        switch (annotation.Kind)
        {
            case AnnotationKind.Line:
                return annotation.Path.Count >= 2 ? $"Length along the surface: {Measure.Show(Measure.Length(annotation.Path))}\nStraight from end to end: {Measure.Show(Measure.Distance(annotation.Path[0], annotation.Path[^1]))}" : "";
            case AnnotationKind.Area:
            {
                string reach = $"Reaches {Measure.Show(annotation.Radius)} from its centre, along the surface";
                if (graph == null) return reach;
                int centre = graph.NearestPoint(annotation.Start[0], annotation.Start[1], annotation.Start[2]);
                return reach + $"\nSurface covered: {Measure.ShowArea(graph.AreaCovered(graph.Reach(centre, annotation.Radius)))}";
            }
            case AnnotationKind.Brush:
            {
                if (graph == null) return "";
                if (annotation.Id == _paintingId && _paintLoaded) return $"Surface painted: {Measure.ShowArea(graph.AreaCovered(_paint))}";
                if (annotation.Painted.Count == 0) return "Nothing painted yet.";
                if (!graph.IsPaintedOn(annotation)) return "This paint was made on a different version of the scan, so it cannot be shown. Delete it and paint again.";
                return $"Surface painted: {Measure.ShowArea(graph.AreaPainted(annotation))}";
            }
            case AnnotationKind.Distance:
            {
                List<double> steps = Measure.Steps(annotation.Path);
                List<string> lines = new();
                if (steps.Count > 1)
                    for (int i = 0; i < steps.Count; i++) lines.Add($"Point {i + 1} to {i + 2}: {Measure.Show(steps[i])}");
                lines.Add($"Overall: {Measure.Show(steps.Sum())}");
                if (steps.Count > 1) lines.Add($"Straight from first to last: {Measure.Show(Measure.Distance(annotation.Path[0], annotation.Path[^1]))}");
                lines.Add("Measured in straight lines between the points, not along the surface.");
                return string.Join("\n", lines);
            }
            case AnnotationKind.Section:
                return SectionDetails?.Invoke(annotation) ?? "";
            case AnnotationKind.Board when BoardMeasure.FromWord(annotation.Board) is { } board && !double.IsNaN(BoardMeasure.LengthOf(annotation)):
            {
                string how = board.Way switch
                {
                    BoardMeasure.Greatest => "The scan's greatest length: the plates are closed along the line between its two points farthest apart, as a bone is turned on an osteometric board until the reading is longest.",
                    BoardMeasure.Breadth => "The scan's greatest breadth square to its greatest length: the widest it is between plates set square to its length.",
                    BoardMeasure.Superior => "Along the scan's superior–inferior direction, from its set-up.",
                    BoardMeasure.Right => "Along the scan's right–left direction, from its set-up.",
                    BoardMeasure.Anterior => "Along the scan's anterior–posterior direction, from its set-up.",
                    _ => "Along the direction of the line you picked; the plates close on the whole scan, so the line's own length does not count.",
                };
                return $"Between the plates: {Measure.Show(BoardMeasure.LengthOf(annotation))}\n{how}\n"
                     + "The plates touch the scan at the two marked points. Every part of the scan's file counts, loose pieces too.";
            }
            case AnnotationKind.Fit when FitMeasure.FromPaint(annotation) && AnnotationLayer.FitOf(annotation, graph) == null:
                return graph == null ? "Fitted to painted surface: its figures come once the scan's surface is prepared."
                    : !graph.IsPaintedOn(annotation) ? "Fitted to paint made on a different version of the scan, so it cannot be fitted again. Delete it, and fit a shape to fresh paint."
                    : "This paint does not settle the shape.";
            case AnnotationKind.Fit when AnnotationLayer.FitOf(annotation, graph) is { } fit:
            {
                List<string> lines = new();
                if (fit.Shape != FitMeasure.Plane) lines.Add($"Diameter: {Measure.Show(fit.Diameter)} (radius {Measure.Show(fit.Radius)})");
                if (fit.Shape == FitMeasure.Cylinder) lines.Add($"Length of the fit along its axis: {Measure.Show(fit.Length)}, as far as its spots reach");
                bool painted = FitMeasure.FromPaint(annotation);
                int paintedPoints = 0;
                if (painted && graph != null) FitMeasure.SpotsOf(annotation, graph, out paintedPoints);
                string spots = !painted ? $"The {fit.Spots} spots"
                    : fit.Spots < paintedPoints ? $"The painted surface ({fit.Spots:N0} of its {paintedPoints:N0} points, taken evenly)"
                    : $"The painted surface ({fit.Spots:N0} points)";
                lines.Add($"{spots} lie{(painted ? "s" : "")} {Measure.Show(fit.Rms)} from it on average, {Measure.Show(fit.Greatest)} at most.");
                string to = painted ? "the painted surface" : "the spots";
                lines.Add(fit.Shape switch
                {
                    FitMeasure.Sphere => $"A sphere fitted to {to} by least squares, drawn see-through: plainly not bone.",
                    FitMeasure.Circle => $"A circle fitted to {to} by least squares, in the plane that fits {(painted ? "it" : "them")} best.",
                    FitMeasure.Cylinder => $"A cylinder fitted to {to} by least squares, drawn see-through with its axis: plainly not bone.",
                    _ => $"A plane fitted to {to} by least squares: the figures say how flat the surface is there.",
                });
                if (painted) lines.Add("The paint was copied into the fit when it was made: changing or deleting the painted area does not change it.");
                else if (fit.Shape == FitMeasure.Cylinder && fit.Spots == FitMeasure.Fewest(fit.Shape)) lines.Add("Six spots only just settle a cylinder: pick more, round the shaft and along it, to judge how well the bone matches it.");
                else if (fit.Spots == FitMeasure.Fewest(fit.Shape)) lines.Add("With only as many spots as the shape needs, it fits them exactly: pick more to judge how well the bone matches it.");
                return string.Join("\n", lines);
            }
            case AnnotationKind.Height when HeightMeasure.Of(annotation) is { } height:
            {
                if (height.Way == HeightMeasure.Line)
                {
                    double fraction = height.Fraction;
                    string where = fraction is >= 0 and <= 1 ? $"{fraction * 100:0.#} % of the way along the chord from its first point"
                        : fraction < 0 ? $"beyond the chord's first point, {Measure.Show(-fraction * height.Chord)} past it" : $"beyond the chord's second point, {Measure.Show((fraction - 1) * height.Chord)} past it";
                    return $"Subtense: {Measure.Show(height.Height)}\nChord: {Measure.Show(height.Chord)}\nThe foot of the subtense falls {where}.\n"
                         + "The shortest distance from the point to the line through the chord's two points, square to it, in three dimensions.";
                }
                string plane = height.Way == HeightMeasure.Taken
                    ? "The plane was taken from another feature when this was measured: later changes to that feature do not change it."
                    : "The plane is laid through the three points picked first.";
                return $"Height above the plane: {Measure.Show(height.Height)}\n"
                     + "The shortest distance from the point to the plane, square to it; which side of the plane the point is on does not count.\n" + plane;
            }
            case AnnotationKind.Angle when annotation.Path.Count == 4:
                return $"Angle between the two lines: {Measure.ShowAngle(Measure.Angle(annotation.Path))}\n"
                     + $"Lines: {Measure.Show(Measure.Distance(annotation.Path[0], annotation.Path[1]))} and {Measure.Show(Measure.Distance(annotation.Path[2], annotation.Path[3]))}\n"
                     + "The angle between their directions in three dimensions, each line running from its first point to its second (picking one the other way round gives the rest of 180°). The lines need not meet; their lengths do not change it, and nor does the scan's scale.";
            case AnnotationKind.Angle when annotation.Path.Count == 3:
                return $"Angle at the corner: {Measure.ShowAngle(Measure.Angle(annotation.Path))}\n"
                     + $"Arms: {Measure.Show(Measure.Distance(annotation.Path[1], annotation.Path[0]))} and {Measure.Show(Measure.Distance(annotation.Path[1], annotation.Path[2]))}\n"
                     + "Measured in three dimensions between the points, not as seen on the screen; the arms' lengths do not change it. An angle does not depend on the scan's scale.";
            case AnnotationKind.Polygon:
            {
                List<double> sides = Measure.Steps(annotation.Path, closed: true);
                return $"Area of the outline: {Measure.ShowArea(Measure.PolygonArea(annotation.Path))}\n"
                     + $"Round the outline: {Measure.Show(sides.Sum())}\n"
                     + $"Sides: {string.Join(", ", sides.Select(Measure.Show))}\n"
                     + "The outline is flat-sided: straight lines between the points, seen square-on. It does not follow the curve of the surface.";
            }
            default:
                return "";
        }
    }

    // ---- Set up (the model configuration page) ---------------------------------

    private Control BuildSetup()
    {
        // A part of the right edge, which scrolls as a whole: the page has no scrolling of its own.
        VBoxContainer page = new() { Name = "SetUpPage", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 8);

        _setupTitle = NewLabel("");
        page.AddChild(_setupTitle);

        _sideSection = new VBoxContainer();
        _sideSection.AddThemeConstantOverride("separation", 8);
        page.AddChild(_sideSection);
        _sideSection.AddChild(Heading("Side of the body"));
        _side = NewOptions(new[] { "Left", "Right" });
        _side.TooltipText = Bones.Ui.Tips.Text("Which side of the body this bone is from. Changing it files the scan under the same bone on the other side");
        _side.ItemSelected += index =>
        {
            if (_filling || _model == null) return;
            Side wanted = index == 0 ? Side.Left : Side.Right;
            if (wanted != _model.Bone.Side) SideChange?.Invoke(wanted);
        };
        _sideSection.AddChild(_side);
        _sideNote = NewLabel("");
        _sideSection.AddChild(_sideNote);
        _explanations.Add(_sideNote);
        _sideBasis = NewOptions(new[] { "How the side was settled: not recorded" }.Concat(SideBasis.All.Select(b => char.ToUpperInvariant(b[0]) + b[1..])).ToArray());
        _sideBasis.ItemSelected += index =>
        {
            if (!_filling) SetSideBasis(index == 0 ? "" : SideBasis.All[index - 1]);
        };
        _sideBasis.TooltipText = Bones.Ui.Tips.Text("How the side is known: the source says so, it was read from the scan, or an anatomist confirmed it. Study sessions rely on the side only when it is stated or confirmed");
        _sideSection.AddChild(_sideBasis);

        page.AddChild(Heading("Names of the views"));
        _viewsWhose = NewLabel("");
        page.AddChild(_viewsWhose);
        _terms = NewOptions(AnatomicalFrame.TermSets.Select(t => t.Title).ToArray());
        _terms.ItemSelected += index =>
        {
            if (!_filling) ChooseTerms(AnatomicalFrame.TermSets[index].Id);
        };
        _terms.TooltipText = Bones.Ui.Tips.Text("The family of anatomical names used for this model's six views. Each name can be changed below");
        page.AddChild(_terms);
        GridContainer grid = new() { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        page.AddChild(grid);
        for (int i = 0; i < 6; i++)
        {
            BodyDirection direction = AnatomicalFrame.Directions[i];
            LineEdit edit = new()
            {
                CustomMinimumSize = new Vector2(0f, 40f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TooltipText = Bones.Ui.Tips.Text($"The name of this model's {direction.ToString().ToLowerInvariant()} view, as shown on the view buttons and the gyro ball"),
            };
            Bones.Ui.Look.FontSize(edit, FontSize);
            edit.TextChanged += text =>
            {
                if (_filling || _model == null || text.Trim().Length == 0) return;
                Remember($"renaming the {direction.ToString().ToLowerInvariant()} view", "view:" + direction);
                ViewsToChange().Labels.Set(direction, text.Trim());
                FillDirectionChoices();
                SaveAndRedraw();
            };
            _labelEdits[i] = edit;
            grid.AddChild(edit);
        }

        page.AddChild(Heading("Which way the model sits"));
        _orientationState = NewLabel("");
        page.AddChild(_orientationState);
        Label how = NewLabel("Turn the model until you are looking straight at one of its sides. Then say which side faces you and which is at the top of the screen, and press Set.");
        page.AddChild(how);
        _explanations.Add(how);
        _facing = NewOptions(Array.Empty<string>());
        _atTop = NewOptions(Array.Empty<string>());
        GridContainer view = new() { Columns = 2 };
        view.AddThemeConstantOverride("h_separation", 8);
        view.AddThemeConstantOverride("v_separation", 6);
        page.AddChild(view);
        view.AddChild(NewLabel("Facing me", wrap: false));
        _facing.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        view.AddChild(_facing);
        view.AddChild(NewLabel("At the top", wrap: false));
        _atTop.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        view.AddChild(_atTop);
        _facing.TooltipText = Bones.Ui.Tips.Text("The side of the bone that is facing you right now");
        _atTop.TooltipText = Bones.Ui.Tips.Text("The side of the bone that is at the top of the screen right now");
        _facing.ItemSelected += _ => Refresh();
        _atTop.ItemSelected += _ => Refresh();
        Button setFrom = NewButton("Set from this view", () => SetFromView(AnatomicalFrame.Directions[_facing.Selected], AnatomicalFrame.Directions[_atTop.Selected]),
            "Record the way the model sits from how it is turned now. The six view buttons and the gyro ball then use this model's names");
        setFrom.Name = "SetFromView";
        page.AddChild(setFrom);
        _ownViewsReset = NewButton("Use the collection's views again", () => UseTheCollectionsViews(),
            "Put away the names and the orientation you set for this scan, and go back to the ones it came with. Undo brings yours back");
        page.AddChild(_ownViewsReset);
        _assignSection = new VBoxContainer();
        _assignSection.AddThemeConstantOverride("separation", 6);
        page.AddChild(_assignSection);
        _assignSection.AddChild(Heading("Which bone this is"));
        _assignNote = NewLabel("");
        _assignSection.AddChild(_assignNote);
        _assignSection.AddChild(NewButton("Assign to a bone…", () => AssignWanted?.Invoke(), "Choose which bone this scan is. It is then listed with that bone"));
        _removeSection = new VBoxContainer();
        _removeSection.AddThemeConstantOverride("separation", 8);
        page.AddChild(_removeSection);
        _removeSection.AddChild(Heading("Remove this scan"));
        _removeNote = NewLabel(PackRemoveNote);
        _removeSection.AddChild(_removeNote);
        _explanations.Add(_removeNote);
        _removeButton = NewButton("Remove this scan from the pack…", AskToRemove, PackRemoveTip);
        _removeSection.AddChild(_removeButton);
        _removeDialog = new ConfirmationDialog { Unresizable = false, Title = "Remove this scan", OkButtonText = "Remove it", CancelButtonText = "Keep it", DialogAutowrap = true, MinSize = new Vector2I(520, 0) };
        _removeDialog.Confirmed += () => RemoveConfirmed?.Invoke();
        AddChild(_removeDialog);
        foreach (Control text in _explanations) text.Visible = _showExplanations;
        // Removing a scan from the pack is on its row in the Skeleton, with the rest of the pack's management (D-185):
        // the part keeps no button for it. The question itself stays, asked by AskToRemove.
        _removeSection.Visible = false;
        return page;
    }

    private ConfirmationDialog? _removeDialog;
    private VBoxContainer _assignSection = null!, _sideSection = null!, _removeSection = null!;
    private Label _assignNote = null!, _removeNote = null!, _viewsWhose = null!;
    private Button _ownViewsReset = null!;

    /// <summary>
    /// The settings a change to the views goes into. For a scan of the
    /// collection looked at by someone who is not building it, that is
    /// their own file: it starts as a copy of the views the scan came with.
    /// Call after <see cref="Remember"/>, so that undo takes the copy back too.
    /// </summary>
    private ModelSettings ViewsToChange()
    {
        ModelContext model = _model!;
        if (model.Authoring) return model.Product;
        if (!ModelContext.HasViews(model.Own))
        {
            ModelSettings copy = ModelSettingsStore.FromText(ModelSettingsStore.ToText(model.Product));
            model.Own.TermSet = copy.TermSet;
            model.Own.Labels = copy.Labels;
            model.Own.Orientation = copy.Orientation;
        }
        return model.Own;
    }

    /// <summary>Put away the person's own views of a scan of the collection: the ones it came with are in force again.</summary>
    public bool UseTheCollectionsViews()
    {
        if (_model is not { OwnViews: true }) return false;
        Remember("going back to the collection's views");
        _model.Own.TermSet = "";
        _model.Own.Labels = new DirectionLabels();
        _model.Own.Orientation = null;
        FillSetup();
        Refresh();
        SaveAndRedraw();
        return true;
    }
    private Button _removeButton = null!;
    private const string PackRemoveNote = "Takes the scan out of the pack: its display file, its set-up and its features are deleted. The original download under downloads is kept, so it can be imported again.";
    private const string PackRemoveTip = "Take this scan out of the pack, after asking once more. Use it for a scan that should not be here, such as one that turned out not to be of a real bone";
    private const string OwnRemoveNote = "Takes your scan out of the app: the copy made for display, its set-up and its features are deleted. Your original file stays where it is, untouched, and is not read in again unless you ask for that under Model folders.";
    private const string OwnRemoveTip = "Take this scan of yours out of the app, after asking once more. Your original file is not touched";

    /// <summary>What the person is asked before a scan is removed.</summary>
    public string RemoveQuestion()
    {
        if (_model == null) return "";
        int features = _model.Product.Annotations.Count;
        if (_model.IsOwn)
            return $"Remove your scan \"{_model.Specimen.Provenance.Source}\" ({_model.BoneName}) from the app?\n\n"
                 + $"The copy made for display, its set-up and {(features == 1 ? "its 1 feature" : features > 0 ? $"its {features} features" : "any features")} are deleted. "
                 + "Your original file stays where it is, untouched. This cannot be taken back with Undo.";
        string goes = features == 0 ? "Its display file and its set-up" : features == 1 ? "Its display file, its set-up and its 1 feature" : $"Its display file, its set-up and its {features} features";
        return $"Remove the scan \"{_model.Specimen.Id}\" ({_model.BoneName}) from the pack?\n\n{goes} are deleted. "
             + "The original download under downloads is kept, so it can be imported again. This cannot be taken back with Undo.";
    }

    /// <summary>Ask whether the scan on show should really be removed from the pack. Only when building content.</summary>
    public void AskToRemove()
    {
        if (_model == null || !_model.Authoring || _removeDialog == null) return;
        _removeDialog.DialogText = RemoveQuestion();
        if (IsInsideTree()) _removeDialog.PopupCentered();
    }

    public bool RemoveQuestionIsOpen => _removeDialog is { Visible: true };

    /// <summary>Answer the question as the person would: true presses "Remove it", false "Keep it".</summary>
    public void AnswerRemoveQuestion(bool remove)
    {
        if (_removeDialog == null) return;
        _removeDialog.Hide();
        if (remove && _model is { Authoring: true }) RemoveConfirmed?.Invoke();
    }

    /// <summary>Record how the model's side of the body was settled.</summary>
    public void SetSideBasis(string basis)
    {
        if (_model == null || !_model.Authoring) return;
        Remember("changing how the side was settled");
        _model.Product.SideBasis = basis;
        FillSetup();
        SaveAndRedraw();
    }

    /// <summary>Take the names of the six views from a family of terms.</summary>
    public void ChooseTerms(string termSetId)
    {
        if (_model == null) return;
        Remember("changing the names of the views");
        ModelSettings views = ViewsToChange();
        views.TermSet = AnatomicalFrame.TermSetById(termSetId).Id;
        views.Labels = AnatomicalFrame.LabelsFor(views.TermSet, _model.Bone.Side);
        FillSetup();
        SaveAndRedraw();
    }

    /// <summary>Bring one of the panel's parts into view, open: 0 is Measurements, 1 is Set up, 2 Points and notes.</summary>
    public void ShowTab(int page)
    {
        if (page == PageSetup && !_setupThere) return;
        if (page is PageMeasures or PageSetup or PageMarks) PageWanted?.Invoke(page);
    }

    private void FillDirectionChoices()
    {
        if (_model == null || _setup == null) return;
        int facing = Math.Max(_facing.Selected, 0), atTop = _atTop.Selected < 0 ? 2 : _atTop.Selected;
        _facing.Clear();
        _atTop.Clear();
        foreach (BodyDirection direction in AnatomicalFrame.Directions)
        {
            _facing.AddItem(_model.Views.Labels.Of(direction));
            _atTop.AddItem(_model.Views.Labels.Of(direction));
        }
        _facing.Selected = facing;
        _atTop.Selected = atTop;
    }

    private void FillSetup()
    {
        if (_setup == null) return;
        _filling = true;
        if (_model != null)
        {
            ModelSettings settings = _model.Product, views = _model.Views;
            _setupTitle.Text = _model.BoneName;
            _sideSection.Visible = _model.Authoring;
            _viewsWhose.Visible = !_model.Authoring;
            _viewsWhose.Text = _model.OwnViews
                ? "These are your own names and orientation for this scan, kept on this computer. The ones the scan came with are not changed."
                : "What you set here is yours, kept on this computer; the scan's own names and orientation are not changed.";
            _ownViewsReset.Visible = _model.OwnViews;
            _assignSection.Visible = _model.IsOwn;
            _assignNote.Text = _model.Bone.Id == ContentPack.UnknownBoneId
                ? "The app could not tell which bone this scan is from its name. Assign it, and it is listed with that bone."
                : $"Filed as: {_model.BoneName}. Assign it again if that is not right.";
            _removeNote.Text = _model.IsOwn ? OwnRemoveNote : PackRemoveNote;
            _removeButton.Text = _model.IsOwn ? "Remove this scan of mine…" : "Remove this scan from the pack…";
            _removeButton.TooltipText = Bones.Ui.Tips.Text(_model.IsOwn ? OwnRemoveTip : PackRemoveTip);
            bool sided = _model.Bone.Side != Side.Midline;
            _side.Visible = sided;
            _sideBasis.Visible = sided;
            if (sided) _side.Selected = _model.Bone.Side == Side.Left ? 0 : 1;
            _sideNote.Text = sided
                ? "Changing the side files this scan under the same bone on the other side."
                : "This bone lies on the midline: it has no left or right.";
            int basis = Array.IndexOf(SideBasis.All, settings.SideBasis);
            _sideBasis.Selected = basis + 1;
            _terms.Selected = Math.Max(Array.FindIndex(AnatomicalFrame.TermSets, t => t.Id == views.TermSet), 0);
            for (int i = 0; i < 6; i++)
            {
                string text = views.Labels.Of(AnatomicalFrame.Directions[i]);
                if (_labelEdits[i].Text != text) _labelEdits[i].Text = text;
            }
            FillDirectionChoices();
        }
        _filling = false;
    }

    /// <summary>
    /// Fix which way the model sits from the view on screen now: "facing" is
    /// the side of the bone toward the viewer, "atTop" the direction up the screen.
    /// </summary>
    public bool SetFromView(BodyDirection facing, BodyDirection atTop)
    {
        if (_model == null || CameraAxes == null || AnatomicalFrame.SameAxis(facing, atTop)) return false;
        (Vector3 toward, Vector3 up) = CameraAxes();
        Remember("setting which way the model sits");
        ViewsToChange().Orientation = AnatomicalFrame.FromView(facing, atTop, D(toward), D(up));
        FillSetup();
        Refresh();
        SaveAndRedraw();
        return true;
    }

    // ---- Keeping the panel in step ---------------------------------------------

    private void Refresh()
    {
        PlaceEditor();
        bool has = _model != null;
        RefreshEmpty(has);

        _prompt.Text = (_picking, _firstPick, _waitingForSurface) switch
        {
            (null, _, _) when IsPainting && Surface?.Invoke() == null => "Preparing the surface for painting…",
            (null, _, _) when IsPainting => (BrushErases ? "Drag over the paint to take it off, with the mouse or one finger." : "Drag over the model to paint, with the mouse or one finger. The right mouse button takes paint off (so does Shift, or switching to Unpainting); Ctrl and the wheel change the brush's size.")
                + " Turn the model with the middle mouse button, two fingers, the gyro ball or the arrow keys. Press Done when finished.",
            (null, _, _) when _boardWanted.Length > 0 => "Preparing the surface for the board…",
            (null, _, _) when _boardTask != null => "Closing the board on the scan…",
            (null, _, _) when _fitPaintWanted != null => "Preparing the surface for fitting…",
            (null, _, _) => "",
            (_, _, not null) => "Preparing the surface…",
            (AnnotationKind.Point, _, _) => "Click the spot on the model.",
            (AnnotationKind.Line, null, _) => "Click where the line starts.",
            (AnnotationKind.Line, _, _) => "Now click where it stops. The line will follow the surface between the two. A right-click takes the first click back.",
            (AnnotationKind.Area, null, _) => "Click the centre of the area.",
            (AnnotationKind.Distance, _, _) => _points.Count == 0 ? "Click the first point to measure from."
                : _points.Count == 1 ? "Click the next point. Add as many as you like; a right-click takes the last one back."
                : $"{_points.Count} points, {Measure.Show(Measure.Length(_points.Select(p => D(p.Point)).ToList()))} overall. Click another, or press Finish.",
            (AnnotationKind.Fit, _, _) => _points.Count < FitMeasure.Fewest(_fitShape)
                ? (_fitShape switch
                {
                    FitMeasure.Sphere => "Click spots spread over the rounded surface",
                    FitMeasure.Circle => "Click spots round the rim",
                    FitMeasure.Cylinder => "Click spots round the shaft and along it",
                    _ => "Click spots over the flat surface",
                }) + $": {FitMeasure.Fewest(_fitShape)} or more, the more the truer. Spot {_points.Count + 1}."
                : FitSoFar(out string why) is { } fitted
                    ? $"{_points.Count} spots: {FitFigure(fitted)}, the spots {Measure.Show(fitted.Rms)} from it on average. Click more, or press Finish."
                    : FitProblem(_fitShape, why),
            (AnnotationKind.Height, _, _) when _heightWay == HeightMeasure.Taken => $"Click the point to measure: its height above {(_heightFrom.Length > 0 ? _heightFrom : "the plane")}, square to it.",
            (AnnotationKind.Height, _, _) when _heightWay == HeightMeasure.Line => _points.Count switch
            {
                0 => "Click where the chord starts.",
                1 => "Now click where the chord ends.",
                _ => "Now click the point to measure: its distance from the chord (the subtense).",
            },
            (AnnotationKind.Height, _, _) => _points.Count switch
            {
                0 => "Click the first of three points to lay the plane through (round a rim, say).",
                1 => "Click the second point of the plane.",
                2 => "Click the third point of the plane, off the line of the first two.",
                _ => "Now click the point to measure: its height above the plane, square to it.",
            },
            (AnnotationKind.Board, _, _) => _points.Count == 0 ? "Click where the line starts: the board will close on the scan along its direction."
                : "Now click where it ends.",
            (AnnotationKind.Angle, _, _) when _angleLines => _points.Count switch
            {
                0 => "Click where the first line starts.",
                1 => "Now click where the first line ends.",
                2 => "Click where the second line starts.",
                _ => "Now click where the second line ends.",
            },
            (AnnotationKind.Angle, _, _) => _points.Count switch
            {
                0 => "Click a point on the first arm of the angle.",
                1 => "Now click the corner: the point the angle is measured at.",
                _ => "Now click a point on the other arm.",
            },
            (AnnotationKind.Polygon, _, _) => _points.Count < 3 ? $"Click round the outline: point {_points.Count + 1}. Three or more are needed."
                : $"{_points.Count} points, {Measure.ShowArea(Measure.PolygonArea(_points.Select(p => D(p.Point)).ToList()))}. Click another, or press Finish.",
            _ => "Now click a spot on its edge. The area reaches that far in every direction along the surface. A right-click takes the centre back.",
        };
        if (IsPlacingAgain && _prompt.Text.Length > 0 && Row(_replacingId) is { } again)
            _prompt.Text = $"Placing {Named(again.Annotation)} again. " + _prompt.Text + " Cancel leaves it where it is.";
        _prompt.Visible = _prompt.Text.Length > 0;
        if (_prompt.Text != _promptTold)
        {
            _promptTold = _prompt.Text;
            PromptChanged?.Invoke();
        }
        _pickRow.Visible = _picking != null;
        // An angle finishes by itself at its third point.
        _finishPick.Visible = IsPickingMany && _picking is not (AnnotationKind.Angle or AnnotationKind.Board or AnnotationKind.Height);
        _undoPick.Visible = IsPickingMany;
        _finishPick.Disabled = _points.Count < _picking switch { AnnotationKind.Distance => 2, AnnotationKind.Fit => FitMeasure.Fewest(_fitShape), _ => 3 };
        _undoPick.Disabled = _points.Count == 0;
        _brushRow.Visible = IsPainting;
        _brushMode.Text = BrushErases ? "Unpainting" : "Painting";
        _brushSize.Text = $"{Measure.Show(BrushRadius)}";

        RefreshPlacing();
        RefreshChosen();

        if (_setup != null && has)
        {
            _orientationState.Text = _model!.Views.IsOriented
                ? "Set. The view buttons and the gyro ball now carry this model's names."
                : "Not set yet. Until it is, this model has no named views.";
            _orientationState.AddThemeColorOverride("font_color", _model.Views.IsOriented ? Bones.Ui.Look.Good : Bones.Ui.Look.Warning);
        }
    }

    // ---- Small builders ---------------------------------------------------------

    private static Label NewLabel(string text, bool wrap = true)
    {
        Label label = new() { Text = text, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        Bones.Ui.Look.FontSize(label, FontSize);
        return label;
    }

    private static Label Heading(string text)
    {
        Label label = NewLabel(text);
        Bones.Ui.Look.FontSize(label, 18);
        label.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.MakeStrong(label);
        return label;
    }

    private static Button NewButton(string text, Action onPressed, string tip = "")
    {
        Button button = new() { Text = text, CustomMinimumSize = new Vector2(0f, 46f), FocusMode = FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
        Bones.Ui.Look.FontSize(button, FontSize);
        button.Pressed += onPressed;
        return button;
    }

    private static CheckBox NewCheckBox(string text)
    {
        CheckBox box = new() { Text = text, CustomMinimumSize = new Vector2(0f, 38f), FocusMode = FocusModeEnum.None };
        Bones.Ui.Look.FontSize(box, FontSize);
        return box;
    }

    private static OptionButton NewOptions(string[] choices)
    {
        OptionButton options = new() { CustomMinimumSize = new Vector2(0f, 42f), FocusMode = FocusModeEnum.None, FitToLongestItem = false, ClipText = true };
        Bones.Ui.Look.FontSize(options, FontSize);
        Bones.Ui.Look.FontSize(options.GetPopup(), FontSize);
        options.GetPopup().AddThemeConstantOverride("v_separation", 12);
        foreach (string choice in choices) options.AddItem(choice);
        return options;
    }
}
