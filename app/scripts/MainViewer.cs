// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// How the model is drawn, and the ways to change it: the Display menu (on
/// the right-click on the view), the line that says what is not as it
/// started, and the hint that says what a tool in use is waiting for.
/// Nothing here changes a scan; it changes only how one is looked at.
/// </summary>
public partial class Main
{
    /// <summary>How the surface of the model is drawn.</summary>
    public enum SurfaceMode { AsScanned, PlainBone, SeeThrough }

    /// <summary>What is behind the model.</summary>
    public enum Backdrop { Dark, Mid, White, Black }

    /// <summary>How strongly hollows and creases are darkened.</summary>
    public enum Relief { Off, Soft, Strong }

    private SurfaceMode _surfaceMode = SurfaceMode.AsScanned;
    private Backdrop _backdrop = Backdrop.Dark;
    private Relief _relief = Relief.Soft;
    private bool _triangles, _insideTint, _edgeShading, _scaleBarShown, _directionMarksShown;
    /// <summary>True while a box is wanted from the person: the next drag on the view says what to see closer.</summary>
    private bool _zoomBoxWanted;
    private Bones.View.ZoomBand _zoomBand = null!;
    private Bones.View.DirectionMarks _directionMarks = null!;
    private Bones.View.TurningPointMark _turningMark = null!;
    /// <summary>Whether the line at the foot of the view last said the model turns about a chosen point.</summary>
    private bool _turningShownChosen;

    /// <summary>Each frame: the mark at a chosen turning point, and the line at the foot when that changes.</summary>
    private void PollTurningPoint()
    {
        if (_turningMark == null) return;
        bool chosen = _subject != null && !_rig.TurnsAboutTheMiddle;
        bool shown = chosen && !_rig.Camera.IsPositionBehind(_rig.Pivot);
        if (shown)
        {
            _turningMark.At = _rig.Camera.UnprojectPosition(_rig.Pivot);
            _turningMark.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
            _turningMark.QueueRedraw();
        }
        _turningMark.Visible = shown;
        if (chosen != _turningShownChosen)
        {
            _turningShownChosen = chosen;
            RefreshStateLine();
        }
    }
    private bool _fullScreen, _leftWasFolded, _rightWasFolded;
    private Window.ModeEnum _windowModeBefore = Window.ModeEnum.Windowed;

    private const int DisplayPerspective = 10000, DisplayParallel = 10001, DisplayAsScanned = 10005, DisplayPlain = 10006, DisplaySeeThrough = 10007,
        DisplayLightStart = 10010, DisplayHeadlight = 10011, DisplayRaking = 10012, DisplayDark = 10015, DisplayMid = 10016, DisplayWhite = 10017, DisplayBlack = 10018,
        DisplayFullScreen = 10020, DisplayFit = 10021, DisplayReset = 10022,
        DisplayTriangles = 10023, DisplayInside = 10024, DisplayScaleBar = 10025, DisplayReliefOff = 10026, DisplayReliefSoft = 10027, DisplayReliefStrong = 10028, DisplayEdges = 10029,
        DisplayZoomBox = 10035, DisplayDirections = 10036,
        DisplaySubProjection = 10030, DisplaySubSurface = 10031, DisplaySubLight = 10032, DisplaySubBackground = 10033, DisplaySubRelief = 10034,
        TurnAboutPoint = 10045, TurnAboutMiddle = 10046,
        ViewSubDisplay = 10044;
    // Well clear of the numbers a scan's colour codes take, which run on upward from 200.
    private const int DisplayFirst = 10000, DisplayLast = 10099;

    private static readonly Vector3 HeadLight = new(0f, 0f, 1f);
    /// <summary>Low across the surface from the upper left: the light surface texture is photographed in.</summary>
    private static readonly Vector3 RakingLight = new Vector3(-0.95f, 0.26f, 0.17f).Normalized();

    /// <summary>The Display menu with its sub-menus: how the model is drawn, on the right-click on the view (the bar's Display is the window's).</summary>
    private sealed class DisplayMenus
    {
        public PopupMenu Menu = null!, Projection = null!, Surface = null!, Relief = null!, Light = null!, Background = null!, Section = null!, SectionMove = null!, ColourMap = null!;
    }

    private readonly List<DisplayMenus> _displayMenus = new();
    private PanelContainer _toolHint = null!;
    private Label _toolHintText = null!;
    private ShaderMaterial? _seeThrough, _triangleLines, _insideFaces, _edgeMaterial;
    /// <summary>The see-through shell without the section's cut: for another scan in a view panel, which a section of the scan on show does not cut (VP-3c).</summary>
    private ShaderMaterial? _seeThroughWhole;
    private MeshInstance3D? _edgeQuad;
    private Bones.View.ScaleBar _scaleBar = null!;
    /// <summary>The spot on the bone a right-click landed on, while the menu it opened is up.</summary>
    private Vector3? _menuPoint;

    /// <summary>Marks a part that Bones draws with a scan to help read it, which is not part of the scan.</summary>
    private const string DrawnAidMark = "bones_drawn_aid";
    private const string TrianglesName = "Bones_triangles", InsideName = "Bones_inside";

    private const string AsScannedMark = "bones_as_scanned";

    // ---- Building ------------------------------------------------------------------

    private DisplayMenus NewDisplayMenus(Node parent, string name)
    {
        DisplayMenus set = new() { Menu = NewMenu(parent, name) };
        set.Projection = NewMenu(set.Menu);
        set.Surface = NewMenu(set.Menu);
        set.Relief = NewMenu(set.Menu);
        set.Light = NewMenu(set.Menu);
        set.Background = NewMenu(set.Menu);
        set.Section = NewMenu(set.Menu);
        set.SectionMove = NewMenu(set.Section);
        set.ColourMap = NewMenu(set.Menu);
        set.Section.HideOnCheckableItemSelection = false;
        // A choice of one is ticked and the menu stays, so that the result can be seen and another tried.
        foreach (PopupMenu menu in new[] { set.Projection, set.Surface, set.Relief, set.Light, set.Background, set.ColourMap }) menu.HideOnCheckableItemSelection = false;
        // The ticked lines of the menu itself (triangles, inside faces, scale bar) behave the same way.
        set.Menu.HideOnCheckableItemSelection = false;
        set.Menu.AboutToPopup += () => FillDisplayMenu(set);
        _displayMenus.Add(set);
        FillDisplayMenu(set);
        return set;
    }

    /// <summary>The older Display menus: kept for the right edge's Section row, which opens their section menu under it. The model's menu does not hold them (M13).</summary>
    private void BuildViewerMenus()
    {
        NewDisplayMenus(this, "DisplayMenus");
    }

    /// <summary>
    /// The top left of the model view: the hint of a tool in use, shown only
    /// while there is something to say (the menus are on the bar).
    /// </summary>
    private Control BuildViewTopLeft()
    {
        VBoxContainer column = new() { Name = "ViewTopLeft", MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        column.AddChild(row);

        _toolHint = new PanelContainer { Name = "ToolHint", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _toolHint.AddThemeStyleboxOverride("panel", Backing(Bones.Ui.Look.OverViewStrong, 10));
        _toolHintText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_toolHintText, 16);
        _toolHintText.AddThemeColorOverride("font_color", Bones.Ui.Look.Hint);
        _toolHint.AddChild(_toolHintText);
        row.AddChild(_toolHint);

        // The open middle; at its left edge, only while a section is on, its slider and its figures; at its foot the scale bar.
        // What is not as it started is said in the right edge's On now (B3), not at the foot of the view.
        column.AddChild(BuildSectionControls());
        _scaleBar = new Bones.View.ScaleBar { Name = "ScaleBar", Visible = false, Source = _rulers };
        column.AddChild(_scaleBar);
        return column;
    }

    // ---- The Display menu ------------------------------------------------------------

    private void FillDisplayMenu(DisplayMenus set)
    {
        void OneOf(PopupMenu menu, string text, int id, bool chosen, string tip)
        {
            menu.AddRadioCheckItem(text, id);
            int at = menu.GetItemIndex(id);
            menu.SetItemChecked(at, chosen);
            menu.SetItemTooltip(at, Bones.Ui.Tips.Text(tip));
        }

        set.Projection.Clear(false);
        OneOf(set.Projection, "Perspective", DisplayPerspective, !_rig.Parallel, "As the eye sees: nearer parts look larger. The rulers are true at the centre of the view only");
        OneOf(set.Projection, "Parallel  (O)", DisplayParallel, _rig.Parallel, "Nothing gets smaller with distance: shapes and sizes compare honestly, and the rulers, grid and scale are true over the whole view");

        set.Surface.Clear(false);
        OneOf(set.Surface, "As scanned", DisplayAsScanned, _surfaceMode == SurfaceMode.AsScanned, "The scan's own colour, where it has one");
        OneOf(set.Surface, "Plain bone", DisplayPlain, _surfaceMode == SurfaceMode.PlainBone, "One plain tone with the scan's colour left off, so that only the shape shows");
        OneOf(set.Surface, "See-through", DisplaySeeThrough, _surfaceMode == SurfaceMode.SeeThrough, "The bone as a faint shell, to see canals, openings and hollows through it. Features stay solid");

        set.Relief.Clear(false);
        OneOf(set.Relief, "Off", DisplayReliefOff, _relief == Relief.Off, "No darkening of hollows: the light alone shapes the bone");
        OneOf(set.Relief, "Soft", DisplayReliefSoft, _relief == Relief.Soft, "Hollows and creases a little darker. How the app starts");
        OneOf(set.Relief, "Strong", DisplayReliefStrong, _relief == Relief.Strong, "Hollows, pits and creases much darker, to bring out muscle markings, sutures and pitting");
        set.Relief.AddSeparator();
        set.Relief.AddCheckItem("Edge shading", DisplayEdges);
        set.Relief.SetItemChecked(set.Relief.GetItemIndex(DisplayEdges), _edgeShading);
        set.Relief.SetItemTooltip(set.Relief.GetItemIndex(DisplayEdges), Bones.Ui.Tips.Text("A dark line behind every edge and step in the surface, worked out from depth alone, so it shows on scans with no colour and under any light"));

        set.Light.Clear(false);
        OneOf(set.Light, "As the app starts", DisplayLightStart, _lightDirection.DistanceTo(DefaultLight) < 1e-3f, "From above and to one side");
        OneOf(set.Light, "Headlight", DisplayHeadlight, _lightDirection.DistanceTo(HeadLight) < 1e-3f, "From where you look: the side facing you is never in shadow");
        OneOf(set.Light, "Raking", DisplayRaking, _lightDirection.DistanceTo(RakingLight) < 1e-3f, "Low across the surface: brings out texture, ridges and pitting");

        set.Background.Clear(false);
        OneOf(set.Background, "Dark", DisplayDark, _backdrop == Backdrop.Dark, "The background the app starts with");
        OneOf(set.Background, "Mid grey", DisplayMid, _backdrop == Backdrop.Mid, "A neutral grey");
        OneOf(set.Background, "White", DisplayWhite, _backdrop == Backdrop.White, "White, for pictures that go on paper");
        OneOf(set.Background, "Black", DisplayBlack, _backdrop == Backdrop.Black, "Black, for pictures that go on a screen");

        FillSectionMenu(set);

        PopupMenu display = set.Menu;
        display.Clear(false);
        void Tick(string text, int id, bool on, string tip)
        {
            display.AddCheckItem(text, id);
            int at = display.GetItemIndex(id);
            display.SetItemChecked(at, on);
            display.SetItemTooltip(at, Bones.Ui.Tips.Text(tip));
        }
        display.AddSubmenuNodeItem("Projection", set.Projection, DisplaySubProjection);
        Bones.Ui.Tips.Line(display, DisplaySubProjection, "Perspective, as the eye sees, or the parallel view, in which nothing gets smaller with distance (O goes between them)");
        display.AddSubmenuNodeItem("Surface", set.Surface, DisplaySubSurface);
        Bones.Ui.Tips.Line(display, DisplaySubSurface, "How the scan's surface is drawn: as scanned, in its own colour; plain bone, the shape alone; or see-through");
        Tick("Triangles  (W)", DisplayTriangles, _triangles, "Draw the edges of the scan's triangles over it: how fine the scan really is, so that detail which is not there is not read into it");
        Tick("Inside faces tinted", DisplayInside, _insideTint, "Where a scan is open (one side of a bone, a broken edge, a hole), show its inside in a flat violet that no bone has, so that an opening is not mistaken for bone");
        display.AddSubmenuNodeItem("Relief", set.Relief, DisplaySubRelief);
        Bones.Ui.Tips.Line(display, DisplaySubRelief, "How much hollows and creases are darkened (off, soft as the app starts, or strong), and edge shading");
        display.AddSubmenuNodeItem("Light", set.Light, DisplaySubLight);
        Bones.Ui.Tips.Line(display, DisplaySubLight, "Where the main light comes from: as the app starts, from where you look, or low across the surface. The light ball beside the gyro ball moves it anywhere");
        display.AddSubmenuNodeItem("Background", set.Background, DisplaySubBackground);
        Bones.Ui.Tips.Line(display, DisplaySubBackground, "The colour behind the scan: dark as the app starts, mid grey, white or black");
        Tick("Scale bar", DisplayScaleBar, _scaleBarShown, "A bar of a round length at the foot of the view, for judging size and for pictures. In perspective it is true at the centre of the view; in the parallel view, everywhere");
        // On a scan with no set-up there is nothing to mark, and the line says why nothing shows.
        bool nothingToMark = _subject != null && _directionMarks != null && _directionMarks.Count == 0;
        Tick(nothingToMark ? "Direction marks  (this scan's views are not set up)" : "Direction marks", DisplayDirections, _directionMarksShown, "Three short arrows at the centre of the view that name this scan's directions: anterior, superior and lateral, or the names its views were given. "
            + "They show once the scan's views have been set up");
        Tick("Magnifier while placing points  (M)", DisplayLoupe, _loupeOn, $"While a feature, a measurement or the spots of a slice are being placed, a round window beside the pointer shows the spot under it {Bones.View.Loupe.Strength:0} times closer, "
            + "with a cross on the spot, for placing a point exactly without zooming in and out");
        display.AddSubmenuNodeItem(_section == null ? "Slice" : "Slice  (on)", set.Section, DisplaySubSection);
        display.SetItemTooltip(display.GetItemIndex(DisplaySubSection), Bones.Ui.Tips.Text("Look inside: a plane through the scan with the part on one side of it left undrawn, the cut filled, and the figures of its outline"));
        display.SetItemDisabled(display.GetItemIndex(DisplaySubSection), _subject == null);
        FillColourMapMenu(set.ColourMap);
        display.AddSubmenuNodeItem(_colourMap == ColourMap.None ? "Colour map" : $"Colour map  ({MapWord(_colourMap)})", set.ColourMap, DisplaySubColourMap);
        display.SetItemTooltip(display.GetItemIndex(DisplaySubColourMap), Bones.Ui.Tips.Text("Tint the bone by a figure worked out at every point of its surface, with a key at the left of the view: curvature (red where it bulges, blue where it is hollow) or thickness (pale where thin, dark where thick)"));
        display.SetItemDisabled(display.GetItemIndex(DisplaySubColourMap), _subject == null);
        display.AddSeparator();
        display.AddItem("Fit the scan in the view", DisplayFit);
        display.SetItemTooltip(display.GetItemIndex(DisplayFit), Bones.Ui.Tips.Text("Bring the whole model into view, turned as it is"));
        display.AddItem(_zoomBoxWanted ? "Zoom to a box: drag one now  (Z)" : "Zoom to a box  (Z)", DisplayZoomBox);
        display.SetItemTooltip(display.GetItemIndex(DisplayZoomBox), Bones.Ui.Tips.Text("Then drag a box round a part of the model: the view closes in until that part fills it. Escape, or Z again, leaves without zooming"));
        display.SetItemDisabled(display.GetItemIndex(DisplayZoomBox), _subject == null);
        display.AddCheckItem("Full screen  (F11)", DisplayFullScreen);
        display.SetItemChecked(display.GetItemIndex(DisplayFullScreen), _fullScreen);
        display.SetItemTooltip(display.GetItemIndex(DisplayFullScreen), Bones.Ui.Tips.Text("The model view alone, over the whole screen, with both side sections folded away. F11 or Escape comes back"));
        display.AddSeparator();
        display.AddItem("Put the display back as it started", DisplayReset);
        Bones.Ui.Tips.Line(display, DisplayReset, "Perspective, as scanned, a dark background and soft relief; triangles, the tint, edge shading, the scale bar and the direction marks off; the magnifier on; no colour map; any slice removed");
        display.SetItemDisabled(display.GetItemIndex(DisplayReset), DisplayIsAsStarted);
    }

    /// <summary>Bring the ticks of every open copy of the Display menu in step with what is on show.</summary>
    private void RefreshDisplayMenus()
    {
        foreach (DisplayMenus set in _displayMenus) FillDisplayMenu(set);
        RefreshStateLine();
        RefreshRightEdge();
    }

    private void DisplayChosen(int id)
    {
        // A choice made while a key waits to be given away takes the key instead of acting (MainKeys.cs).
        if (GiveArmedKeyTo("display:" + id)) return;
        switch (id)
        {
            case DisplayPerspective: SetParallel(false); break;
            case DisplayParallel: SetParallel(true); break;
            case DisplayAsScanned: SetSurfaceMode(SurfaceMode.AsScanned); break;
            case DisplayPlain: SetSurfaceMode(SurfaceMode.PlainBone); break;
            case DisplaySeeThrough: SetSurfaceMode(SurfaceMode.SeeThrough); break;
            case DisplayLightStart: SetLight(DefaultLight); RefreshDisplayMenus(); break;
            case DisplayHeadlight: SetLight(HeadLight); RefreshDisplayMenus(); break;
            case DisplayRaking: SetLight(RakingLight); RefreshDisplayMenus(); break;
            case DisplayDark: SetBackdrop(Backdrop.Dark); break;
            case DisplayMid: SetBackdrop(Backdrop.Mid); break;
            case DisplayWhite: SetBackdrop(Backdrop.White); break;
            case DisplayBlack: SetBackdrop(Backdrop.Black); break;
            case DisplayFullScreen: SetFullScreen(!_fullScreen); break;
            case DisplayFit: _rig.Fit(); break;
            case DisplayZoomBox: SetZoomBox(!_zoomBoxWanted); break;
            case DisplayDirections: SetDirectionMarks(!_directionMarksShown); break;
            case DisplayLoupe: SetLoupe(!_loupeOn); break;
            case DisplayMapNone: SetColourMap(ColourMap.None); break;
            case DisplayMapCurvature: SetColourMap(ColourMap.Curvature); break;
            case DisplayMapThickness: SetColourMap(ColourMap.Thickness); break;
            case DisplayMapFine: SetMapDetail(SurfaceCurvature.Detail.Fine); break;
            case DisplayMapMedium: SetMapDetail(SurfaceCurvature.Detail.Medium); break;
            case DisplayMapBroad: SetMapDetail(SurfaceCurvature.Detail.Broad); break;
            case DisplayMapStandard or DisplayMapColourBlind or DisplayMapOneHue or DisplayMapGrey or DisplayMapOwn or DisplayMapReverse or DisplayMapRange or DisplayMapLookBack:
                MapLookChosen(id);
                break;
            case DisplayTriangles: SetTriangles(!_triangles); break;
            case DisplayInside: SetInsideTint(!_insideTint); break;
            case DisplayScaleBar: SetScaleBar(!_scaleBarShown); break;
            case DisplayReliefOff: SetRelief(Relief.Off); break;
            case DisplayReliefSoft: SetRelief(Relief.Soft); break;
            case DisplayReliefStrong: SetRelief(Relief.Strong); break;
            case DisplayEdges: SetEdgeShading(!_edgeShading); break;
            case TurnAboutPoint when _menuPoint is { } spot: _rig.SetPivot(spot); break;
            case TurnAboutMiddle: _rig.TurnAboutTheMiddle(); break;
            case DisplayReset: ResetDisplay(); break;
            default: SectionChosen(id); break;
        }
    }

    // ---- What the choices do ---------------------------------------------------------

    private bool DisplayIsAsStarted => !_rig.Parallel && _surfaceMode == SurfaceMode.AsScanned && _backdrop == Backdrop.Dark
        && !_triangles && !_insideTint && !_edgeShading && !_scaleBarShown && !_directionMarksShown && _relief == Relief.Soft && _section == null && _loupeOn && _colourMap == ColourMap.None
        && _curvatureLook.IsAsStarted && _thicknessLook.IsAsStarted;

    /// <summary>Perspective or parallel. The framing is kept: what is at the centre of the view stays the same size.</summary>
    private void SetParallel(bool parallel)
    {
        if (_rig.Parallel != parallel)
        {
            _rig.Parallel = parallel;
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetSurfaceMode(SurfaceMode mode)
    {
        if (_surfaceMode != mode)
        {
            _surfaceMode = mode;
            ApplySurfaceMode();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetBackdrop(Backdrop backdrop)
    {
        if (_backdrop != backdrop)
        {
            _backdrop = backdrop;
            ApplyBackdrop();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetTriangles(bool on)
    {
        if (_triangles != on)
        {
            _triangles = on;
            ApplyDrawnAids();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetInsideTint(bool on)
    {
        if (_insideTint != on)
        {
            _insideTint = on;
            ApplyDrawnAids();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetScaleBar(bool on)
    {
        if (_scaleBarShown != on)
        {
            _scaleBarShown = on;
            ApplyScaleBar();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetDirectionMarks(bool on)
    {
        if (_directionMarksShown != on)
        {
            _directionMarksShown = on;
            ApplyDirectionMarks();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetRelief(Relief relief)
    {
        if (_relief != relief)
        {
            _relief = relief;
            ApplyRelief();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    private void SetEdgeShading(bool on)
    {
        if (_edgeShading != on)
        {
            _edgeShading = on;
            ApplyRelief();
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    /// <summary>The surface mode as a bookmark keeps it, and back. An empty or unknown word gives none.</summary>
    private static string SurfaceWord(SurfaceMode mode) => mode switch
    {
        SurfaceMode.PlainBone => BookmarkSurface.PlainBone,
        SurfaceMode.SeeThrough => BookmarkSurface.SeeThrough,
        _ => BookmarkSurface.AsScanned,
    };

    private static SurfaceMode? SurfaceOfWord(string word) => word switch
    {
        BookmarkSurface.AsScanned => SurfaceMode.AsScanned,
        BookmarkSurface.PlainBone => SurfaceMode.PlainBone,
        BookmarkSurface.SeeThrough => SurfaceMode.SeeThrough,
        _ => null,
    };

    private static Color ColourOf(Backdrop backdrop) => backdrop switch
    {
        Backdrop.Mid => new Color(0.42f, 0.43f, 0.45f),
        Backdrop.White => new Color(1f, 1f, 1f),
        Backdrop.Black => new Color(0f, 0f, 0f),
        _ => Bones.Ui.Look.ViewDark,
    };

    private void ApplyBackdrop()
    {
        _grid.Background = ColourOf(_backdrop);
        _grid.QueueRedraw();
        // The see-through shell is light on a dark background and dark on a light one.
        if (_surfaceMode == SurfaceMode.SeeThrough) ApplySurfaceMode();
        else ApplyDrawnAids();
        if (_scaleBar != null) _scaleBar.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
        if (_directionMarks != null) _directionMarks.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
        if (_sectionHandle != null) _sectionHandle.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
    }

    /// <summary>
    /// Draw the model on show in the surface mode chosen. What each part of
    /// a scan looked like as scanned is kept with the part itself, so a scan
    /// kept ready and shown again later still goes back to it.
    /// </summary>
    private void ApplySurfaceMode()
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            if (!mesh.HasMeta(AsScannedMark))
                mesh.SetMeta(AsScannedMark, mesh.MaterialOverride is { } scanned ? Variant.From(scanned) : Variant.From(false));
            mesh.MaterialOverride = MaterialOfMode(mesh);
            // A shell casts no shadow on itself.
            mesh.CastShadow = _surfaceMode == SurfaceMode.SeeThrough ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        }
        // With a section on, each part is drawn by a copy of its material that leaves the cut-away part undrawn.
        ClipSurfaces();
        ApplyDrawnAids();
    }

    // ---- Aids drawn with the scan: its triangles' edges, and its inside faces in a tint --------

    /// <summary>
    /// The aids are separate parts that share the scan's own surface data
    /// and are drawn over it. They are added when wanted and taken away
    /// again, and always before a scan is put away, so the scan itself is
    /// never changed and nothing else in the app meets them.
    /// </summary>
    private void ApplyDrawnAids()
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            float lift = Mathf.Max(_subjectRadius, 0.0001f) * 0.0012f;
            SetAid(mesh, TrianglesName, _triangles, () => TriangleLines(lift));
            // A shell shows both faces already. With a section on, the faces that look away are also where the cut face shows.
            if (_section != null && (_sectionFill || _sessionCut || (_insideTint && _surfaceMode != SurfaceMode.SeeThrough))) SetAid(mesh, InsideName, true, () => SectionFill(lift * 0.5f));
            else SetAid(mesh, InsideName, _insideTint && _surfaceMode != SurfaceMode.SeeThrough, () => InsideFaces(lift * 0.5f));
        }
        if (_triangleLines != null)
        {
            bool lightInk = _surfaceMode == SurfaceMode.SeeThrough && _backdrop is Backdrop.Dark or Backdrop.Black;
            _triangleLines.SetShaderParameter("ink", lightInk ? new Color(0.86f, 0.93f, 1f, 0.32f) : new Color(0.03f, 0.05f, 0.08f, 0.45f));
            _triangleLines.SetShaderParameter("lift", Mathf.Max(_subjectRadius, 0.0001f) * 0.0012f);
        }
        _insideFaces?.SetShaderParameter("lift", Mathf.Max(_subjectRadius, 0.0001f) * 0.0006f);
    }

    private static void SetAid(MeshInstance3D mesh, string name, bool wanted, System.Func<Material> material)
    {
        MeshInstance3D? aid = mesh.GetNodeOrNull<MeshInstance3D>(name);
        if (!wanted)
        {
            if (aid == null) return;
            mesh.RemoveChild(aid);
            aid.QueueFree();
            return;
        }
        if (aid == null)
        {
            aid = new MeshInstance3D { Name = name, Mesh = mesh.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            aid.SetMeta(DrawnAidMark, true);
            mesh.AddChild(aid);
        }
        aid.MaterialOverride = material();
    }

    /// <summary>Take the aids off the scan on show: it is leaving, and goes away as it came.</summary>
    private void RemoveDrawnAids()
    {
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            SetAid(mesh, TrianglesName, false, () => null!);
            SetAid(mesh, InsideName, false, () => null!);
            SetAid(mesh, ColourMapName, false, () => null!);
        }
        _mapDrawn = null;
        _mapDrawnOn = null;
    }

    /// <summary>How many of the scan's parts have an aid of this name drawn with them, for tests.</summary>
    private int AidsDrawn(string name) => _meshes.Count(m => IsInstanceValid(m) && m.GetNodeOrNull<MeshInstance3D>(name) is { Visible: true });

    // Lifted a hair toward the eye so that the lines are not lost in the surface they lie on.
    private const string LiftTowardTheEye = @"
uniform float lift = 0.01;
void vertex() {
	vec4 seen = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	if (PROJECTION_MATRIX[3][3] == 0.0) { seen.xyz *= 0.9992; } else { seen.z += lift; }
	POSITION = PROJECTION_MATRIX * seen;
}";

    private ShaderMaterial TriangleLines(float lift)
    {
        EnsureCutUniforms();
        _triangleLines ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode wireframe, unshaded, shadows_disabled, depth_draw_never, cull_back;
uniform vec4 ink : source_color = vec4(0.03, 0.05, 0.08, 0.45);" + CutInShader + LiftTowardTheEye + @"
void fragment() {" + CutAwayHere + @"
	ALBEDO = ink.rgb;
	ALPHA = ink.a;
}",
            },
        };
        _triangleLines.SetShaderParameter("lift", lift);
        return _triangleLines;
    }

    /// <summary>The faces that look away from the viewer, in one flat tint that no bone has, a little darker where they turn edge-on so that their shape still reads.</summary>
    private ShaderMaterial InsideFaces(float lift)
    {
        EnsureCutUniforms();
        _insideFaces ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode cull_front, unshaded, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.46, 0.2, 0.56, 1.0);" + CutInShader + LiftTowardTheEye + @"
void fragment() {" + CutAwayHere + @"
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	ALBEDO = tint.rgb * (0.5 + 0.5 * facing);
}",
            },
        };
        _insideFaces.SetShaderParameter("lift", lift);
        return _insideFaces;
    }

    // ---- Relief: darker hollows, and a line behind every edge -----------------------------------

    /// <summary>How far round a spot the hollows' shading looks, as a share of the scan's size: wider for strong relief. And the distance at which the engine lets it fade.</summary>
    private void ApplyReliefReach()
    {
        _environment.SsaoRadius = _subjectRadius * (_relief == Relief.Strong ? 0.14f : 0.10f);
        // The engine fades this shading out with distance from the eye, from 50 to 300 units as it comes: a scan in
        // millimetres is further off than that at most zooms, and relief then did nothing at all (found 2026-12-10).
        // The fade is put well beyond the furthest the eye goes from the scan on show.
        RenderingServer.EnvironmentSetSsaoQuality(RenderingServer.EnvironmentSsaoQuality.Medium, true, 0.5f, 2, _subjectRadius * 60f, _subjectRadius * 180f);
    }

    private void ApplyRelief()
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        // One place says what each relief is: the view panels' own relief reads the same figures (ReliefLook).
        (bool reliefOn, float intensity, float power, float lightAffect) = ReliefLook(_relief);
        _environment.SsaoEnabled = reliefOn;
        _environment.SsaoIntensity = intensity;
        _environment.SsaoPower = power;
        // Soft darkens hollows a little under the main light; strong darkens them fully.
        _environment.SsaoLightAffect = lightAffect;
        ApplyReliefReach();

        if (_edgeShading && _edgeQuad == null)
        {
            _edgeMaterial = new ShaderMaterial
            {
                RenderPriority = -20,
                Shader = new Shader
                {
                    Code = @"shader_type spatial;
render_mode unshaded, shadows_disabled, depth_test_disabled, depth_draw_never, cull_disabled, blend_mix, fog_disabled;
uniform sampler2D depth_seen : hint_depth_texture, filter_nearest, repeat_disable;
uniform float reach = 1.0;
uniform float strength = 1.0;
void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}
float how_far(vec2 uv, float raw, mat4 back) {
	vec4 seen = back * vec4(uv * 2.0 - 1.0, raw, 1.0);
	return -seen.z / seen.w;
}
void fragment() {
	float raw = texture(depth_seen, SCREEN_UV).r;
	// Nothing is laid over the background: only the model is shaded.
	if (raw <= 0.0) {
		discard;
	}
	float shade = 1.0;
	{
		float here = how_far(SCREEN_UV, raw, INV_PROJECTION_MATRIX);
		vec2 step_by = 1.6 / VIEWPORT_SIZE;
		float behind = 0.0;
		for (int i = 0; i < 8; i++) {
			float turn = float(i) * 0.7853982;
			vec2 at = SCREEN_UV + vec2(cos(turn), sin(turn)) * step_by;
			float raw_there = texture(depth_seen, at).r;
			if (raw_there > 0.0) {
				behind += max(0.0, here - how_far(at, raw_there, INV_PROJECTION_MATRIX));
			}
		}
		shade = exp(-strength * behind / (8.0 * reach));
	}
	// A darkening laid over what is drawn, never a colour of its own.
	ALBEDO = vec3(0.0);
	ALPHA = 1.0 - shade;
}",
                },
            };
            _edgeQuad = new MeshInstance3D
            {
                Name = "EdgeShading",
                Mesh = new QuadMesh { Size = new Vector2(2f, 2f) },
                MaterialOverride = _edgeMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                ExtraCullMargin = 16384f,
                Position = new Vector3(0f, 0f, -1f),
            };
            _rig.Camera.AddChild(_edgeQuad);
        }
        if (_edgeQuad != null) _edgeQuad.Visible = _edgeShading;
        // A step in depth of a fiftieth of the scan's size is a dark line.
        _edgeMaterial?.SetShaderParameter("reach", Mathf.Max(_subjectRadius, 0.0001f) * 0.02f);
    }

    private void ApplyScaleBar()
    {
        if (_scaleBar == null) return;
        _scaleBar.Visible = _scaleBarShown;
        _scaleBar.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
    }

    // ---- Direction marks: three named arrows at the centre of the view ------------------------

    /// <summary>The parts drawn on the view only while wanted: the box being dragged, and the direction marks. Built with the rulers, under every section.</summary>
    private void BuildViewMarks(Node layer)
    {
        _directionMarks = new Bones.View.DirectionMarks { Name = "DirectionMarks", Visible = false };
        _directionMarks.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _directionMarks.View = () => _subject == null ? null : (_rig.Camera, _rig.Pivot);
        layer.AddChild(_directionMarks);
        _turningMark = new Bones.View.TurningPointMark { Name = "TurningPointMark", Visible = false };
        _turningMark.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_turningMark);
        BuildSectionHandle(layer);
        _zoomBand = new Bones.View.ZoomBand { Name = "ZoomBand" };
        _zoomBand.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_zoomBand);
    }

    private void ApplyDirectionMarks()
    {
        if (_directionMarks == null) return;
        // A bone being put in position (a study question): off until it is answered, whatever is chosen; then on until the question is left. A bone that is asked, or its side: only the marks the session itself puts on it.
        _directionMarks.Visible = !StudyHidesViews && (_sessionMarksOn || (_directionMarksShown && !StudyHidesDirections));
        _directionMarks.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
    }

    /// <summary>
    /// Give the direction marks the scan's own directions and names: toward
    /// the front, toward the top, and away from the midline (to the body's
    /// right for a bone of the midline). None for a scan whose views have
    /// not been set up: nothing is guessed.
    /// </summary>
    private void UseDirectionsOf(ModelSettings? settings, Bones.Core.Side side)
    {
        // The named section planes come from the same set-up.
        _sectionOrientation = settings?.Orientation;
        if (_directionMarks == null) return;
        if (settings?.Orientation is not { } orientation)
        {
            _directionMarks.Clear();
            return;
        }
        BodyDirection[] marked = { BodyDirection.Anterior, BodyDirection.Superior, side == Bones.Core.Side.Left ? BodyDirection.Left : BodyDirection.Right };
        _directionMarks.SetMarks(
            marked.Select(d => V(AnatomicalFrame.DirectionOf(orientation, d))).ToArray(),
            marked.Select(settings.Labels.Of).ToArray(),
            new[] { 0, 1, 2 });
    }

    // ---- Zoom to a box ---------------------------------------------------------------------------

    /// <summary>Ask for a box (the next drag on the view draws one), or stop asking.</summary>
    private void SetZoomBox(bool wanted)
    {
        wanted &= _subject != null;
        if (_zoomBoxWanted == wanted) return;
        if (wanted) CancelThreePoints();
        _zoomBoxWanted = wanted;
        _input.BoxMode = wanted;
        if (!wanted) _zoomBand.Box = null;
        Input.SetDefaultCursorShape(wanted ? Input.CursorShape.Cross : Input.CursorShape.Arrow);
        RefreshToolHint();
        RefreshDisplayMenus();
    }

    /// <summary>
    /// Close in on what a box drawn on the view holds. The view goes to the
    /// bone under the box's middle (or, if that is bare background, to the
    /// bone in the box nearest its middle, or failing any to the depth of
    /// the centre of the view), and closes in by the share of the view the
    /// box took, so that what was in the box fills the view.
    /// </summary>
    private bool ZoomToBox(Rect2 box)
    {
        if (_subject == null || box.Size.X < 1f || box.Size.Y < 1f) return false;
        Vector2 view = _viewArea.Size.X > 1f && _viewArea.Size.Y > 1f ? _viewArea.Size : GetViewport().GetVisibleRect().Size;
        float share = Mathf.Clamp(Mathf.Max(box.Size.X / view.X, box.Size.Y / view.Y), 0.001f, 1f);
        Vector2 middle = box.GetCenter();
        if (!TryPick(middle, out Vector3 spot, out _))
        {
            float nearest = float.MaxValue;
            const int across = 9;
            for (int row = 0; row < across; row++)
            {
                for (int column = 0; column < across; column++)
                {
                    Vector2 at = box.Position + box.Size * new Vector2((column + 0.5f) / across, (row + 0.5f) / across);
                    if (at.DistanceSquaredTo(middle) >= nearest || !TryPick(at, out Vector3 found, out _)) continue;
                    nearest = at.DistanceSquaredTo(middle);
                    spot = found;
                }
            }
            if (nearest == float.MaxValue)
            {
                Camera3D camera = _rig.Camera;
                Vector3 from = camera.ProjectRayOrigin(middle), way = camera.ProjectRayNormal(middle), ahead = -camera.GlobalBasis.Z;
                float slope = way.Dot(ahead);
                if (Mathf.Abs(slope) < 1e-6f) return false;
                spot = from + way * ((_rig.Pivot - from).Dot(ahead) / slope);
            }
        }
        _rig.ZoomTo(spot, share);
        return true;
    }

    /// <summary>
    /// The bone as a faint shell: nearly clear where the surface faces the
    /// viewer and stronger where it turns away, with every layer drawn, so
    /// that walls, canals and hollows inside show through.
    /// </summary>
    private ShaderMaterial SeeThroughMaterial(bool cut = true)
    {
        ShaderMaterial made = cut ? _seeThrough ??= NewSeeThrough(cut: true) : _seeThroughWhole ??= NewSeeThrough(cut: false);
        bool onLight = _backdrop is Backdrop.White or Backdrop.Mid;
        made.SetShaderParameter("tint", onLight ? new Color(0.1f, 0.14f, 0.2f) : new Color(0.82f, 0.9f, 1f));
        made.SetShaderParameter("strong", onLight ? 0.7f : 0.6f);
        return made;
    }

    /// <summary>The see-through shell's material: with the section's cut for the scan on show, or whole for another scan in a view panel.</summary>
    private ShaderMaterial NewSeeThrough(bool cut)
    {
        if (cut) EnsureCutUniforms();
        Shader shader = new()
        {
            Code = @"shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.82, 0.9, 1.0, 1.0);
uniform float faint = 0.05;
uniform float strong = 0.6;" + (cut ? CutInShader : "") + @"
void fragment() {" + (cut ? CutAwayHere : "") + @"
	float edge = 1.0 - abs(dot(normalize(NORMAL), normalize(VIEW)));
	ALBEDO = tint.rgb;
	ALPHA = clamp(faint + pow(edge, 1.7) * strong, 0.0, 1.0);
}",
        };
        return new ShaderMaterial { Shader = shader };
    }

    /// <summary>The model view alone over the whole screen, and back.</summary>
    private void SetFullScreen(bool full)
    {
        if (_fullScreen == full) return;
        _fullScreen = full;
        bool layoutWasLoading = _layoutLoading;
        // Folding the sections for a full screen is not how the person left them: it is not saved.
        _layoutLoading = true;
        if (full)
        {
            _leftWasFolded = _leftDock.Collapsed;
            _rightWasFolded = _rightDock.Collapsed;
            _leftDock.Collapsed = true;
            _rightDock.Collapsed = true;
            _windowModeBefore = GetWindow().Mode;
            GetWindow().Mode = Window.ModeEnum.Fullscreen;
        }
        else
        {
            _leftDock.Collapsed = _leftWasFolded;
            _rightDock.Collapsed = _rightWasFolded;
            GetWindow().Mode = _windowModeBefore == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Windowed : _windowModeBefore;
        }
        _layoutLoading = layoutWasLoading;
        RefreshDisplayMenus();
    }

    /// <summary>Projection, surface and background as the app starts with them. The light has its own reset.</summary>
    private void ResetDisplay()
    {
        _rig.Parallel = false;
        _surfaceMode = SurfaceMode.AsScanned;
        _backdrop = Backdrop.Dark;
        _triangles = _insideTint = _edgeShading = _scaleBarShown = _directionMarksShown = false;
        _relief = Relief.Soft;
        _loupeOn = true;
        _colourMap = ColourMap.None;
        _mapDetail = SurfaceCurvature.Detail.Medium;
        PutMapLooksBack();
        _sectionFill = _sectionOutlineShown = true;
        CancelThreePoints();
        if (_section != null) SetSection(null);
        ApplySurfaceMode();
        ApplyBackdrop();
        ApplyRelief();
        ApplyScaleBar();
        ApplyDirectionMarks();
        SaveLayout();
        RefreshDisplayMenus();
    }

    /// <summary>Keys for the display, when no list or box has the keys. Returns true when the key was one of them.</summary>
    private bool DisplayKey(InputEventKey key)
    {
        if (key.IsCommandOrControlPressed() || key.AltPressed || key.ShiftPressed) return false;
        // The spots of a section being picked come first: Escape stops that, and nothing else.
        if (ThreePointsKey(key)) return true;
        switch (key.Keycode)
        {
            case Key.O: SetParallel(!_rig.Parallel); return true;
            case Key.W: SetTriangles(!_triangles); return true;
            case Key.M: SetLoupe(!_loupeOn); return true;
            case Key.Z when _subject != null: SetZoomBox(!_zoomBoxWanted); return true;
            case Key.F11: SetFullScreen(!_fullScreen); return true;
            case Key.Escape when _fullScreen && !_modelPanel.IsPicking && !_modelPanel.IsPainting: SetFullScreen(false); return true;
            // A tool goes away with Escape, once nothing else is waiting on that key.
            case Key.Escape when _section != null && !_modelPanel.IsPicking && !_modelPanel.IsPainting && !_zoomBoxWanted: SetSection(null); return true;
        }
        return false;
    }

    // ---- The line that says what is not as it started ------------------------------------

    /// <summary>What the state line says now, for tests: one entry for each thing that is not as the app starts with it.</summary>
    private List<string> StateLineNow()
    {
        List<string> parts = new();
        if (_rig.Parallel) parts.Add("Parallel view");
        if (_surfaceMode == SurfaceMode.PlainBone) parts.Add("Plain bone");
        if (_surfaceMode == SurfaceMode.SeeThrough) parts.Add("See-through");
        if (_triangles) parts.Add("Triangles");
        if (_insideTint) parts.Add("Inside faces tinted");
        if (_relief == Relief.Off) parts.Add("Relief off");
        if (_relief == Relief.Strong) parts.Add("Strong relief");
        if (_edgeShading) parts.Add("Edge shading");
        if (_section is { } section) parts.Add("Slice: " + SectionName(section));
        if (_subject != null && !_rig.TurnsAboutTheMiddle) parts.Add("Turning about a chosen point");
        if (_subject != null && _spinButton.ButtonPressed) parts.Add($"Spinning {SpinWords()}");
        if (_subject != null && _rockOn) parts.Add("Rocking");
        if (_cover.On) parts.Add("Names covered");
        if (_attachmentsOn) parts.Add("Attachments");
        if (_colourMap == ColourMap.Curvature) parts.Add("Curvature map");
        if (_colourMap == ColourMap.Thickness) parts.Add("Thickness map");
        if (_backdrop != Backdrop.Dark) parts.Add(_backdrop switch { Backdrop.Mid => "Grey background", Backdrop.White => "White background", _ => "Black background" });
        return parts;
    }

    /// <summary>Say what is not as it started: the right edge's On now (B3; it was a line at the foot of the view).</summary>
    private void RefreshStateLine() => FillOnNow();

    private void PutBack(string part)
    {
        if (part == PreparingWords) StopPreparingForThisScan();
        else if (part.StartsWith("Slice")) SetSection(null);
        else if (part is "Curvature map" or "Thickness map") SetColourMap(ColourMap.None);
        else if (part == "Turning about a chosen point") _rig.CentreTheScan();
        else if (part.StartsWith("Spinning")) _spinButton.ButtonPressed = false;
        else if (part == "Rocking") SetRock(false);
        else if (part == "Names covered") SetCover(false);
        else if (part == "Attachments") SetAttachments(false);
        else if (part == "Parallel view") SetParallel(false);
        else if (part == "Triangles") SetTriangles(false);
        else if (part == "Inside faces tinted") SetInsideTint(false);
        else if (part.EndsWith("relief") || part == "Relief off") SetRelief(Relief.Soft);
        else if (part == "Edge shading") SetEdgeShading(false);
        else if (part.EndsWith("background")) SetBackdrop(Backdrop.Dark);
        else SetSurfaceMode(SurfaceMode.AsScanned);
    }

    // ---- The hint of a tool in use --------------------------------------------------------

    /// <summary>
    /// What the features section is asking for is said on the model view as
    /// well, since that section may be folded away while a feature is being
    /// placed from a right-click on the model.
    /// </summary>
    private void RefreshToolHint()
    {
        if (_toolHint == null) return;
        string text = _modelPanel.PromptText;
        if (text.Length > 0 && _modelPanel.IsPicking) text += " Escape cancels.";
        // A box asked for comes first: it takes the next drag, whatever else is going on.
        if (text.Length == 0 && _sectionWanted != null && _cutter == null) text = "Reading the scan's surface for the slice…";
        if (_zoomBoxWanted) text = "Drag a box round the part to see closer. Escape leaves without zooming.";
        if (PickingThreePoints) text = ThreePointsHint();
        _toolHintText.Text = text;
        _toolHint.Visible = text.Length > 0;
    }

    /// <summary>
    /// "-- --display=parallel,plain,triangles" with "--show": start with the
    /// display set that way, for pictures. The words: parallel, plain,
    /// seethrough, triangles, inside, flat, strong, edges, scalebar,
    /// directions, white.
    /// </summary>
    private void UseDisplayFromCommandLine() =>
        UseDisplayWords(OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--display=")).SelectMany(a => a["--display=".Length..].Split(',')));

    /// <summary>Set the display by words, as "--display=" and the help's picture recipes give them; applied to the scan shown next.</summary>
    private void UseDisplayWords(IEnumerable<string> words)
    {
        foreach (string word in words)
        {
            switch (word.Trim())
            {
                case "parallel": _rig.Parallel = true; break;
                case "plain": _surfaceMode = SurfaceMode.PlainBone; break;
                case "seethrough": _surfaceMode = SurfaceMode.SeeThrough; break;
                case "triangles": _triangles = true; break;
                case "inside": _insideTint = true; break;
                case "flat": _relief = Relief.Off; break;
                case "soft": _relief = Relief.Soft; break;
                case "strong": _relief = Relief.Strong; break;
                case "edges": _edgeShading = true; break;
                case "scalebar": _scaleBarShown = true; break;
                case "directions": _directionMarksShown = true; break;
                case "white": _backdrop = Backdrop.White; break;
                case "grey": _backdrop = Backdrop.Mid; break;
                case "black": _backdrop = Backdrop.Black; break;
                case "raking": SetLight(RakingLight); break;
                case "headlight": SetLight(HeadLight); break;
                case "rulers": SetRulersOrGrid(true, true); break;
                case "grid": SetRulersOrGrid(false, true); break;
                case "section": _sectionFromCommandLine = SectionKind.AcrossLength; break;
                case "sectionview": _sectionFromCommandLine = SectionKind.FacingView; break;
                case "slab": _sectionShapeFromCommandLine = "slab"; break;
                case "box": _sectionShapeFromCommandLine = "box"; break;
                case "magnifier": _loupeFromCommandLine = true; break;
                case "curvature": _colourMap = ColourMap.Curvature; break;
                case "thickness": _colourMap = ColourMap.Thickness; break;
                case "finedetail": _mapDetail = SurfaceCurvature.Detail.Fine; break;
                case "broaddetail": _mapDetail = SurfaceCurvature.Detail.Broad; break;
            }
        }
        ApplyBackdrop();
        ApplySurfaceMode();
        ApplyRelief();
        ApplyScaleBar();
        ApplyDirectionMarks();
        RefreshDisplayMenus();
    }

    // ---- Kept between runs ----------------------------------------------------------------

    private void LoadDisplay(ConfigFile file)
    {
        _rig.Parallel = file.GetValue("display", "parallel", false).AsBool();
        _surfaceMode = (SurfaceMode)Mathf.Clamp(file.GetValue("display", "surface", 0).AsInt32(), 0, 2);
        _backdrop = (Backdrop)Mathf.Clamp(file.GetValue("display", "background", 0).AsInt32(), 0, 3);
        _triangles = file.GetValue("display", "triangles", false).AsBool();
        _insideTint = file.GetValue("display", "inside", false).AsBool();
        _edgeShading = file.GetValue("display", "edges", false).AsBool();
        _scaleBarShown = file.GetValue("display", "scale_bar", false).AsBool();
        _relief = (Relief)Mathf.Clamp(file.GetValue("display", "relief", (int)Relief.Soft).AsInt32(), 0, 2);
        _directionMarksShown = file.GetValue("display", "directions", false).AsBool();
        _sectionFill = file.GetValue("display", "section_fill", true).AsBool();
        _sectionOutlineShown = file.GetValue("display", "section_outline", true).AsBool();
        _loupeOn = file.GetValue("display", "magnifier", true).AsBool();
        _mapDetail = (SurfaceCurvature.Detail)Mathf.Clamp(file.GetValue("display", "map_detail", (int)SurfaceCurvature.Detail.Medium).AsInt32(), 0, 2);
        LoadMapLooks(file);
        ApplyBackdrop();
        ApplySurfaceMode();
        ApplyRelief();
        ApplyScaleBar();
        ApplyDirectionMarks();
    }

    private void SaveDisplay(ConfigFile file)
    {
        file.SetValue("display", "parallel", _rig.Parallel);
        // During a study session the surface is the session's: the person's own is what is kept.
        file.SetValue("display", "surface", (int)(_sessionSurfaceBefore ?? _surfaceMode));
        file.SetValue("display", "background", (int)_backdrop);
        file.SetValue("display", "triangles", _triangles);
        file.SetValue("display", "inside", _insideTint);
        file.SetValue("display", "edges", _edgeShading);
        file.SetValue("display", "scale_bar", _scaleBarShown);
        file.SetValue("display", "relief", (int)_relief);
        file.SetValue("display", "directions", _directionMarksShown);
        file.SetValue("display", "section_fill", _sectionFill);
        file.SetValue("display", "section_outline", _sectionOutlineShown);
        file.SetValue("display", "magnifier", _loupeOn);
        file.SetValue("display", "map_detail", (int)_mapDetail);
        SaveMapLooks(file);
    }
}
