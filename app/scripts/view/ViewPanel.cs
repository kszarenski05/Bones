// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones.View;

/// <summary>
/// A view panel (P1, approved 2026-12-02, D-220, D-221): the scan on show
/// again, in a small window of its own over the model view, seen from its
/// own place. "The same as opening the same model many times": it is
/// turned, slid and zoomed as the main view is (drag, wheel, two fingers),
/// on its own, or turning with the main view when its link is on (a panel
/// from behind stays behind as the main view turns).
///
/// It draws the scan's own meshes again (the same mesh and materials, no
/// copy of the geometry) in a world of its own, with lights that ride with
/// its own eye as the main view's ride with the main eye, so a panel from
/// behind is lit from its own side. What the main view's materials show
/// (the surface, relief, a colour map, a section) shows here too. It draws
/// only when something in it changes, so that the window keeps its 30
/// frames a second.
///
/// Its strip: its name (double-click or Rename… to change it), the link,
/// ⋯ its menu and × to close it; dragged, it moves the panel. Its edges and
/// lower corners resize it. A press anywhere on it makes it the panel in
/// use: teal edged, in front. The window keeps it inside the model view.
///
/// Fully working (VP-2): it draws the scan's marks and measurements again
/// too (the window's drawing of them, shared as the meshes are), with the
/// features' names placed for its own eye, and hands its clicks, taps,
/// paint strokes and right-clicks to the window, which reads them with the
/// panel's eye: one set of features for the scan, whichever view it is
/// marked in.
///
/// Another scan (VP-3): it may draw another scan instead, held by the
/// window in a world of its own, to compare two specimens; its shadows and
/// contact shading are then scaled to that scan, and a word over it says
/// while the scan is being read.
///
/// Its own display (VP-3c): the window may give it a look of its own for
/// the scan's meshes (their materials, a colour map laid over them) and its
/// own relief, in place of the main view's.
///
/// Kept (VP-4): the window keeps it with a bookmark and between runs, a
/// linked panel with its turning relative to the main view's, which it
/// takes again when it is opened again (<see cref="LinkAs"/>).
/// </summary>
public partial class ViewPanel : Control
{
    /// <summary>The person pressed on the panel: it becomes the one in use.</summary>
    public event Action<ViewPanel>? Activated;
    /// <summary>Its menu is wanted (⋯ on its strip, a right-click on it, a long press), at this place in the window.</summary>
    public event Action<ViewPanel, Vector2>? MenuWanted;
    /// <summary>× on its strip.</summary>
    public event Action<ViewPanel>? CloseWanted;
    /// <summary>The link on its strip was pressed: it now turns with the main view, or on its own.</summary>
    public event Action<ViewPanel>? LinkToggled;
    /// <summary>The person moved or resized it, and let go.</summary>
    public event Action<ViewPanel>? PlaceChanged;
    /// <summary>The person gave it a name of their own.</summary>
    public new event Action<ViewPanel>? Renamed;
    /// <summary>A click or tap on its view, at this spot of its view (VP-2): the window reads it with the panel's eye.</summary>
    public event Action<ViewPanel, Vector2>? Tapped;
    /// <summary>A double-click or double tap on its view, at this spot of its view.</summary>
    public event Action<ViewPanel, Vector2>? DoubleTapped;
    /// <summary>A right-click or long press on its view, at this spot of its view: a feature's menu there, or the panel's own.</summary>
    public event Action<ViewPanel, Vector2>? RightTapped;
    /// <summary>With the brush in hand, a dab or a stroke's step at this spot of its view (Shift: taking paint away).</summary>
    public event Action<ViewPanel, Vector2, bool>? Painted;
    /// <summary>A paint stroke in its view ended.</summary>
    public event Action<ViewPanel>? PaintEnded;
    /// <summary>Ctrl and the wheel in this panel with a brush in hand: the brush is to be this many times its size.</summary>
    public event Action<ViewPanel, float>? BrushSized;

    /// <summary>The smallest a panel is made by hand, in the window's pixels.</summary>
    public const float SmallestWidth = 200f, SmallestHeight = 160f;
    /// <summary>Drawn again after this long still, in case something drawn with the main view's materials changed in a way the panel cannot see (the catch-all).</summary>
    public const ulong IdleMsec = 2000;
    /// <summary>How wide the edges that resize it are, and the corners.</summary>
    public const float EdgeWidth = 6f, CornerSize = 16f;

    public string Title => _title;
    /// <summary>True once the person has named it: a side chosen for it no longer renames it.</summary>
    public bool NamedByPerson { get; private set; }
    /// <summary>It turns with the main view (its link is on).</summary>
    public bool Linked => _linked;
    /// <summary>The panel in use: teal edged and in front.</summary>
    public bool InUse
    {
        get => _inUse;
        set
        {
            if (_inUse == value) return;
            _inUse = value;
            QueueRedraw();
        }
    }
    /// <summary>How many times it has drawn the scan, for checking that it draws only when something changes.</summary>
    public int Draws { get; private set; }
    /// <summary>How many of the main view's meshes it draws again.</summary>
    public int MirrorCount => _mirrors.Count;
    /// <summary>The meshes it draws again, for checking.</summary>
    public IEnumerable<MeshInstance3D> Mirrors => _mirrors.Values;
    public OrbitCameraRig Rig { get; }
    public ViewInput Input { get; }
    public SubViewport View { get; }
    public SubViewportContainer Body { get; }
    public Control Strip => _strip;
    public ViewPanelLink LinkButton => _link;
    public Button MenuButton => _menu;
    public Button CloseButton => _close;
    public LineEdit NameBox => _nameEdit;
    public Label TitleLabel => _titleLabel;

    // ---- What the panel draws again and how: set by the window before the panel is added.

    /// <summary>The scan as the main view shows it: every mesh under it is drawn again here.</summary>
    public Func<Node3D?>? Source { get; set; }
    /// <summary>The scan's marks and measurements as the main view draws them: drawn again here too while the panel shows them (VP-2).</summary>
    public Func<Node3D?>? Marks { get; set; }

    /// <summary>
    /// The panel's menu › Show marks and measurements: its marks, measurements
    /// and their names drawn, picked and right-clicked in it (on as a panel
    /// opens, as P1-menu draws it).
    /// </summary>
    public bool ShowsMarks
    {
        get => _showsMarks;
        set
        {
            if (_showsMarks == value) return;
            _showsMarks = value;
            Labels.Visible = value;
            Due();
        }
    }
    /// <summary>The features' names over this panel's view, placed for its own eye.</summary>
    public FeatureLabels Labels { get; } = new() { Name = "FeatureNames" };
    /// <summary>The main view's turning, for following it while linked.</summary>
    public Func<Quaternion>? MainOrientation { get; set; }
    /// <summary>Whether the main view is parallel (no perspective): the panel draws the same way.</summary>
    public Func<bool>? MainParallel { get; set; }
    /// <summary>The colour behind the model in the main view.</summary>
    public Func<Color>? Background { get; set; }
    /// <summary>The main view's two lights, riding with its eye: the panel's ride with its own eye the same way.</summary>
    public DirectionalLight3D? MainKeyLight { get; set; }
    public DirectionalLight3D? MainFillLight { get; set; }
    /// <summary>The main view's surroundings (ambient light, contact shading), copied for the panel's own.</summary>
    public Godot.Environment? MainEnvironment { get; set; }
    /// <summary>
    /// The size (half the diagonal) of another scan the panel shows (VP-3):
    /// its shadows reach and its contact shading spreads by that scan's size,
    /// not the main view's. Null: the panel shows the scan on show.
    /// </summary>
    public Func<float>? OwnRadius { get; set; }
    /// <summary>What the panel is, in its name's tooltip: "a view panel", or what another scan in it is there for.</summary>
    public string What { get; set; } = "a view panel";

    /// <summary>
    /// Held in place filling its holder rather than floating over the view
    /// (the right half of side by side, Stage 9): no strip, no edges to drag,
    /// no frame of its own; its view is the whole of it.
    /// </summary>
    public bool Docked
    {
        get => _docked;
        set
        {
            _docked = value;
            LayOut();
            QueueRedraw();
        }
    }
    private bool _docked;

    /// <summary>While set, a drag in it turns this instead of its own eye (and the wheel, and a roll): the main view, which it then follows.</summary>
    public Action<Vector2>? TurnHandedOn { get; set; }
    public Action<float>? ZoomHandedOn { get; set; }
    public Action<float>? RollHandedOn { get; set; }

    /// <summary>
    /// The scale it is kept at, against the main view's (Same scale as the
    /// main view, Stage 9): its eye's distance worked out each frame so that
    /// a millimetre is as long in it as in the main view. Null: its own zoom.
    /// </summary>
    public Func<float?>? ScaledDistance { get; set; }

    /// <summary>A turning it follows frame by frame (the right half of side by side, linked: the main view's, carried to its scan by the body). Null: its own.</summary>
    public Func<Quaternion?>? FollowedTurn { get; set; }

    /// <summary>A short word on its strip after its name: "1 : 1" while it is kept at the main view's scale.</summary>
    public void SetScaleWord(string word)
    {
        if (_scaleWord.Text == word) return;
        _scaleWord.Text = word;
        _scaleWord.Visible = word.Length > 0;
    }

    public string ScaleWord => _scaleWord.Visible ? _scaleWord.Text : "";

    /// <summary>
    /// How a mesh of the scan is drawn in this panel when it has a display of
    /// its own (VP-3c): <paramref name="Skip"/> leaves it out (the main
    /// view's colour map, when the panel has its own); else drawn with
    /// <paramref name="Material"/> in place of the main view's, and
    /// <paramref name="Parts"/> on its surfaces (the scan's own materials,
    /// cut by a section), casting <paramref name="Shadows"/>.
    /// </summary>
    public readonly record struct MeshLook(bool Skip, Material? Material, Material?[]? Parts, GeometryInstance3D.ShadowCastingSetting Shadows);

    /// <summary>The panel's own look of each mesh of the scan (not of its marks), or null to draw it as the main view does (VP-3c).</summary>
    public Func<MeshInstance3D, MeshLook?>? OwnLook { get; set; }
    /// <summary>The panel's own colour map over a mesh of the scan: a material for each of its surfaces, or null for none (VP-3c).</summary>
    public Func<MeshInstance3D, Material?[]?>? OwnOverlay { get; set; }
    /// <summary>The panel's own relief, or null for the main view's (VP-3c): contact shading on, its strength, power and how much the main light darkens it.</summary>
    public Func<(bool On, float Intensity, float Power, float LightAffect)?>? OwnRelief { get; set; }

    private string _title;
    private bool _linked, _inUse, _due = true, _showsMarks = true;
    /// <summary>A linked panel's turning, relative to the main view's: the panel's is the main view's times this.</summary>
    private Quaternion _relation = Quaternion.Identity;
    /// <summary>The turning the link last gave the panel: a turning other than this was made by hand, and changes the relation.</summary>
    private Quaternion _setByLink = Quaternion.Identity;

    private readonly PanelContainer _strip = new() { Name = "Strip", MouseFilter = MouseFilterEnum.Stop };
    private readonly Label _titleLabel = new() { Name = "Title", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Pass };
    private readonly LineEdit _nameEdit = new() { Name = "NameBox", Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly ViewPanelLink _link = new() { Name = "Link" };
    private readonly Label _scaleWord = new() { Name = "ScaleWord", Visible = false, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Stop };
    private readonly Button _menu = new() { Name = "PanelMenu", Text = "⋯", Flat = true, FocusMode = FocusModeEnum.None };
    private readonly Button _close = new() { Name = "ClosePanel", Text = "×", Flat = true, FocusMode = FocusModeEnum.None };
    private readonly List<ViewPanelEdge> _edges = new();
    /// <summary>A word over its view while it has nothing to draw: its scan being read, or why it could not be.</summary>
    private readonly Label _word = new()
    {
        Name = "Word", Visible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore,
    };
    private readonly Node3D _scene = new() { Name = "Scan" };
    private DirectionalLight3D _key = null!, _fill = null!;
    private Godot.Environment _environment = new();

    // Moving by the strip.
    private bool _moving;
    private Vector2 _grab;

    // The scan's meshes drawn again, by the instance of the main view's mesh they copy.
    private readonly Dictionary<ulong, MeshInstance3D> _mirrors = new();
    private readonly HashSet<ulong> _seen = new();
    /// <summary>The panel's own colour map, laid over the scan's meshes: one for each mesh it covers (VP-3c).</summary>
    private readonly Dictionary<ulong, MeshInstance3D> _overlays = new();
    private readonly HashSet<ulong> _overlaysSeen = new();
    private bool _mirrorsChanged;

    // What the last drawing was of.
    private Transform3D _drawnEye;
    private Camera3D.ProjectionType _drawnProjection;
    private float _drawnSize, _drawnFov;
    private Vector2I _drawnPixels;
    private ulong _drawnAt;

    public ViewPanel() : this("View") { }

    public ViewPanel(string title)
    {
        _title = title;
        Name = "ViewPanel";
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = false;
        // After every eye has moved for the frame (the main view's and its own): it follows the main view and decides whether to draw.
        ProcessPriority = 10;

        StyleBoxFlat stripLook = Look.Box(Look.Panel, 0, 0);
        stripLook.BorderColor = Look.Line;
        stripLook.BorderWidthBottom = 1;
        stripLook.CornerRadiusTopLeft = 5;
        stripLook.CornerRadiusTopRight = 5;
        stripLook.ContentMarginLeft = 10;
        stripLook.ContentMarginRight = 4;
        _strip.AddThemeStyleboxOverride("panel", stripLook);
        _strip.TooltipText = Bones.Ui.Tips.Text("Drag the strip to move the panel; double-click its name to rename it. A right-click opens the panel's menu");
        _strip.MouseDefaultCursorShape = CursorShape.Move;
        _strip.GuiInput += OnStripInput;
        AddChild(_strip);
        HBoxContainer row = new() { Name = "Row", MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 4);
        _strip.AddChild(row);
        Look.FontSize(_titleLabel, 13);
        Look.MakeStrong(_titleLabel);
        _titleLabel.Text = title;
        row.AddChild(_titleLabel);
        Look.FontSize(_nameEdit, 13);
        _nameEdit.TooltipText = Bones.Ui.Tips.Text("The panel's name: Enter keeps it, Escape leaves the name as it was");
        _nameEdit.TextSubmitted += _ => EndRename(keep: true);
        _nameEdit.FocusExited += () => EndRename(keep: true);
        _nameEdit.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                EndRename(keep: false);
                _nameEdit.AcceptEvent();
            }
        };
        row.AddChild(_nameEdit);
        Look.FontSize(_scaleWord, 12);
        _scaleWord.AddThemeColorOverride("font_color", Look.Accent);
        _scaleWord.TooltipText = Bones.Ui.Tips.Text("Kept at the main view's scale: a centimetre is as long here as in the main view, so the two compare true in size. The panel's ⋯ menu › Same scale as the main view turns it off");
        row.AddChild(_scaleWord);
        foreach (Button button in new Button[] { _link, _menu, _close })
        {
            button.CustomMinimumSize = new Vector2(24f, 24f);
            button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            Look.FontSize(button, 13);
            button.AddThemeColorOverride("font_color", Look.Quiet);
            row.AddChild(button);
        }
        _link.Pressed += () =>
        {
            Activate();
            SetLinked(!_linked);
            LinkToggled?.Invoke(this);
        };
        _menu.TooltipText = Bones.Ui.Tips.Text("This panel's menu: its name, the side it looks from, fitting the scan in it, turning with the main view, its marks and measurements, its display, swapping it with the main view, a bookmark or a picture of its view, and closing it");
        _menu.Pressed += () =>
        {
            Activate();
            Rect2 at = _menu.GetGlobalRect();
            MenuWanted?.Invoke(this, new Vector2(at.Position.X, at.End.Y + 2f));
        };
        _close.TooltipText = Bones.Ui.Tips.Text("Close this panel (Ctrl+W while it is the panel in use). The scan and its marks are not touched");
        _close.Pressed += () => CloseWanted?.Invoke(this);
        RefreshLink();

        // The panel's own view: a world of its own holding the scan's meshes again, its own eye and its own lights.
        Body = new SubViewportContainer { Name = "Body", Stretch = true, MouseFilter = MouseFilterEnum.Stop };
        Body.GuiInput += e =>
        {
            // The wheel goes up through every control to whatever takes it, and on to the main view if none does:
            // the panel hands it to its own view itself and keeps it, so that only the panel zooms.
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight })
            {
                View!.PushInput(e, inLocalCoords: true);
                Body.AcceptEvent();
                return;
            }
            if (e is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true }) Activate();
        };
        AddChild(Body);
        View = new SubViewport
        {
            Name = "PanelView",
            OwnWorld3D = true,
            HandleInputLocally = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = Viewport.Msaa.Msaa4X,
            PhysicsObjectPicking = false,
        };
        Body.AddChild(View);
        View.AddChild(_scene);
        Rig = new OrbitCameraRig { Name = "CameraRig" };
        View.AddChild(Rig);
        Input = new ViewInput { Name = "ViewInput", UsesKeys = false };
        View.AddChild(Input);
        // A drag turns its own eye, unless it is handed on (the right half of side by side, linked, turns the main view and follows it).
        Input.Orbit += pixels => { if (TurnHandedOn != null) TurnHandedOn(pixels); else Rig.OrbitBy(pixels); };
        Input.Pan += Rig.PanBy;
        Input.Zoom += factor => { if (ZoomHandedOn != null) ZoomHandedOn(factor); else Rig.ZoomBy(factor); };
        Input.Roll += radians => { if (RollHandedOn != null) RollHandedOn(radians); else Rig.RollBy(radians); };
        Input.Tap += at =>
        {
            Activate();
            Tapped?.Invoke(this, at);
        };
        Input.DoubleTap += at => DoubleTapped?.Invoke(this, at);
        Input.RightTap += at =>
        {
            Activate();
            if (RightTapped != null) RightTapped.Invoke(this, at);
            else MenuWanted?.Invoke(this, ToWindow(at));
        };
        Input.Paint += (at, shift) =>
        {
            Activate();
            Painted?.Invoke(this, at, shift);
        };
        Input.PaintEnd += () => PaintEnded?.Invoke(this);
        Input.BrushSize += factor =>
        {
            Activate();
            BrushSized?.Invoke(this, factor);
        };
        // The features' names lie over its view, in its own viewport, so that they are placed for its eye and take their own clicks.
        View.AddChild(Labels);
        Look.FontSize(_word, 13);
        _word.AddThemeColorOverride("font_color", Look.Quiet);
        AddChild(_word);

        // The edges and the two lower corners resize it; the strip is its top.
        foreach ((ViewPanelEdge.Side sides, CursorShape cursor) in new[]
        {
            (ViewPanelEdge.Side.Left, CursorShape.Hsize), (ViewPanelEdge.Side.Right, CursorShape.Hsize), (ViewPanelEdge.Side.Bottom, CursorShape.Vsize),
            (ViewPanelEdge.Side.Left | ViewPanelEdge.Side.Bottom, CursorShape.Bdiagsize), (ViewPanelEdge.Side.Right | ViewPanelEdge.Side.Bottom, CursorShape.Fdiagsize),
        })
        {
            ViewPanelEdge edge = new(this, sides) { MouseDefaultCursorShape = cursor };
            _edges.Add(edge);
            AddChild(edge);
        }
        Resized += LayOut;
    }

    public override void _Ready()
    {
        // The lights ride with the panel's eye, as the main view's ride with the main eye.
        _key = new DirectionalLight3D { Name = "KeyLight", RotationDegrees = new Vector3(-28f, 38f, 0f), LightEnergy = 0.85f, ShadowEnabled = true };
        _fill = new DirectionalLight3D { Name = "FillLight", RotationDegrees = new Vector3(15f, -50f, 0f), LightEnergy = 0.15f, LightColor = new Color(0.75f, 0.85f, 1f) };
        Rig.Camera.AddChild(_key);
        Rig.Camera.AddChild(_fill);
        // The main view's backdrop is a layer of the window, which the panel does not have: a plain backdrop of the same colour stands in.
        _environment = MainEnvironment?.Duplicate() as Godot.Environment ?? new Godot.Environment();
        _environment.BackgroundMode = Godot.Environment.BGMode.Color;
        _environment.BackgroundColor = Background?.Invoke() ?? Look.ViewDark;
        Rig.Camera.Environment = _environment;
        LayOut();
        Due();
    }

    /// <summary>Draw it again at the next frame: something it shows has changed.</summary>
    public void Due() => _due = true;

    /// <summary>Fit the scan in the panel's eye as the main view frames it, and take this as its starting view.</summary>
    public void Frame(Aabb bounds)
    {
        Rig.Frame(bounds);
        Due();
    }

    /// <summary>Look from a place at once: the eye turned, at a distance from a point in the middle of the panel.</summary>
    public void GoTo(Quaternion orientation, float distance, Vector3 pivot)
    {
        Rig.GoTo(orientation, distance, pivot, snap: true);
        if (_linked) Relink();
        Due();
    }

    /// <summary>Turn with the main view (the link on), or on its own.</summary>
    public void SetLinked(bool on)
    {
        _linked = on;
        if (on) Relink();
        RefreshLink();
    }

    /// <summary>A linked panel's turning relative to the main view's, as it is now (the panel's is the main view's times this); no turning for a panel on its own. Kept with a bookmark and the window's layout (VP-4).</summary>
    public Quaternion Relation => _linked && MainOrientation != null ? (MainOrientation().Inverse() * Rig.Orientation).Normalized() : Quaternion.Identity;

    /// <summary>
    /// Turn with the main view keeping a relation kept earlier (VP-4): the
    /// panel turns at once to the main view's turning times it, and follows
    /// the main view from there, so that it keeps the side it looked from
    /// while the main view goes to a kept view.
    /// </summary>
    public void LinkAs(Quaternion relation)
    {
        _linked = true;
        _relation = relation.Normalized();
        Quaternion main = MainOrientation?.Invoke() ?? Quaternion.Identity;
        Rig.TurnTo((main * _relation).Normalized());
        _setByLink = Rig.Orientation;
        RefreshLink();
        Due();
    }

    /// <summary>Its relation to the main view is taken afresh from how the two are turned now.</summary>
    private void Relink()
    {
        Quaternion main = MainOrientation?.Invoke() ?? Quaternion.Identity;
        _relation = (main.Inverse() * Rig.Orientation).Normalized();
        _setByLink = Rig.Orientation;
    }

    private void RefreshLink()
    {
        _link.On = _linked;
        _link.TooltipText = Bones.Ui.Tips.Text(_linked
            ? "Turns with the main view: turn the main view and this panel turns too, keeping its side (a panel from behind stays behind). Press to turn it on its own"
            : "Turns on its own. Press to turn it with the main view, keeping the side it looks from now");
        _link.QueueRedraw();
    }

    /// <summary>Give the panel a name: of the person's own, or one the app gives (the side it looks from).</summary>
    public void SetTitle(string title, bool byPerson)
    {
        if (title.Trim().Length == 0) return;
        _title = title.Trim();
        _titleLabel.Text = _title;
        if (byPerson) NamedByPerson = true;
        _titleLabel.TooltipText = Bones.Ui.Tips.Text($"{_title}: {What}. Drag the strip to move it; double-click the name to rename it");
    }

    /// <summary>A word over the panel's view, while it has nothing to draw (its scan being read, or why it could not be); empty takes it away.</summary>
    public void SetWord(string text)
    {
        _word.Text = text;
        _word.Visible = text.Length > 0;
        Due();
    }

    /// <summary>The word over its view, if any.</summary>
    public string Word => _word.Visible ? _word.Text : "";

    /// <summary>Rename it in place: the name on the strip becomes a box to type in.</summary>
    public void BeginRename()
    {
        _nameEdit.Text = _title;
        _titleLabel.Visible = false;
        _nameEdit.Visible = true;
        _nameEdit.GrabFocus();
        _nameEdit.SelectAll();
    }

    private void EndRename(bool keep)
    {
        if (!_nameEdit.Visible) return;
        _nameEdit.Visible = false;
        _titleLabel.Visible = true;
        string typed = _nameEdit.Text.Trim();
        if (!keep || typed.Length == 0 || typed == _title) return;
        SetTitle(typed, byPerson: true);
        Renamed?.Invoke(this);
    }

    private void Activate() => Activated?.Invoke(this);

    /// <summary>A spot of the panel's view, as the window counts it (where its menus open).</summary>
    public Vector2 ToWindow(Vector2 inView) => Body.GetGlobalRect().Position + inView * Body.StretchShrink;

    /// <summary>A spot of the window, as the panel's view counts it (for its eye).</summary>
    public Vector2 FromWindow(Vector2 inWindow) => (inWindow - Body.GetGlobalRect().Position) / Mathf.Max(Body.StretchShrink, 1);

    /// <summary>The features' names as the window last drew them, placed again here for the panel's eye.</summary>
    public void SetNames(IReadOnlyList<FeatureLabels.Entry> entries, Node3D space)
    {
        List<FeatureLabels.Entry> copies = new(entries.Count);
        foreach (FeatureLabels.Entry entry in entries) copies.Add(entry.Copy());
        Labels.SetEntries(copies, space);
        Due();
    }

    // ---- Its place: moved by the strip, resized by its edges, kept inside the view -----------

    private void OnStripInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                Activate();
                if (press.DoubleClick)
                {
                    _moving = false;
                    BeginRename();
                    _strip.AcceptEvent();
                    return;
                }
                _moving = true;
                _grab = press.GlobalPosition - GlobalPosition;
                _strip.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                if (!_moving) return;
                _moving = false;
                PlaceChanged?.Invoke(this);
                _strip.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right:
                Activate();
                MenuWanted?.Invoke(this, right.GlobalPosition);
                _strip.AcceptEvent();
                break;
            case InputEventMouseMotion motion when _moving && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                MoveTo(motion.GlobalPosition - _grab - (GetParentControl()?.GlobalPosition ?? Vector2.Zero));
                _strip.AcceptEvent();
                break;
        }
    }

    /// <summary>Put the panel's top left corner here, in its holder's coordinates, kept inside the holder.</summary>
    public void MoveTo(Vector2 at)
    {
        Position = at;
        KeepInside();
    }

    /// <summary>Its place and size, kept inside its holder (the model view) and no smaller than a panel can usefully be.</summary>
    public void Place(Rect2 rect)
    {
        Position = rect.Position;
        Size = new Vector2(Mathf.Max(rect.Size.X, 1f), Mathf.Max(rect.Size.Y, 1f));
        KeepInside();
    }

    /// <summary>Keep the panel inside its holder: a panel larger than the view shrinks to it; one off its edge comes back.</summary>
    public void KeepInside()
    {
        if (GetParentControl() is not { } holder || holder.Size.X < 1f || holder.Size.Y < 1f) return;
        Vector2 room = holder.Size;
        Vector2 size = new(Mathf.Min(Size.X, room.X), Mathf.Min(Size.Y, room.Y));
        if (size != Size) Size = size;
        Position = new Vector2(Mathf.Clamp(Position.X, 0f, room.X - size.X), Mathf.Clamp(Position.Y, 0f, room.Y - size.Y));
    }

    /// <summary>Called by an edge being dragged: the panel's new rectangle, from the one it had when the drag began.</summary>
    internal void ResizeFrom(Rect2 start, Vector2 moved, ViewPanelEdge.Side sides)
    {
        Vector2 room = GetParentControl()?.Size ?? new Vector2(float.MaxValue, float.MaxValue);
        float left = start.Position.X, right = start.End.X, bottom = start.End.Y;
        float smallW = Mathf.Min(SmallestWidth, room.X), smallH = Mathf.Min(SmallestHeight, room.Y);
        if ((sides & ViewPanelEdge.Side.Left) != 0) left = Mathf.Clamp(left + moved.X, 0f, right - smallW);
        if ((sides & ViewPanelEdge.Side.Right) != 0) right = Mathf.Clamp(right + moved.X, left + smallW, room.X);
        if ((sides & ViewPanelEdge.Side.Bottom) != 0) bottom = Mathf.Clamp(bottom + moved.Y, start.Position.Y + smallH, room.Y);
        Position = new Vector2(left, start.Position.Y);
        Size = new Vector2(right - left, bottom - start.Position.Y);
    }

    internal void EdgeLetGo() => PlaceChanged?.Invoke(this);
    internal void EdgePressed() => Activate();

    private void LayOut()
    {
        if (_docked)
        {
            _strip.Visible = false;
            foreach (ViewPanelEdge each in _edges) each.Visible = false;
            Body.Position = Vector2.Zero;
            Body.Size = new Vector2(Mathf.Max(Size.X, 1f), Mathf.Max(Size.Y, 1f));
            _word.Position = new Vector2(12f, 0f);
            _word.Size = new Vector2(Mathf.Max(Size.X - 24f, 1f), Size.Y);
            Due();
            return;
        }
        _strip.Visible = true;
        foreach (ViewPanelEdge each in _edges) each.Visible = true;
        float strip = Look.Px(28);
        Vector2 size = Size;
        _strip.Position = new Vector2(1f, 1f);
        _strip.Size = new Vector2(Mathf.Max(size.X - 2f, 0f), strip);
        Body.Position = new Vector2(1f, 1f + strip);
        Body.Size = new Vector2(Mathf.Max(size.X - 2f, 1f), Mathf.Max(size.Y - 2f - strip, 1f));
        _word.Position = Body.Position + new Vector2(12f, 0f);
        _word.Size = new Vector2(Mathf.Max(Body.Size.X - 24f, 1f), Body.Size.Y);
        foreach (ViewPanelEdge edge in _edges)
        {
            bool left = (edge.Sides & ViewPanelEdge.Side.Left) != 0, right = (edge.Sides & ViewPanelEdge.Side.Right) != 0, bottom = (edge.Sides & ViewPanelEdge.Side.Bottom) != 0;
            Rect2 at = (left || right) && bottom
                ? new Rect2(left ? 0f : size.X - CornerSize, size.Y - CornerSize, CornerSize, CornerSize)
                : bottom ? new Rect2(CornerSize, size.Y - EdgeWidth, Mathf.Max(size.X - 2f * CornerSize, 0f), EdgeWidth)
                : new Rect2(left ? 0f : size.X - EdgeWidth, strip, EdgeWidth, Mathf.Max(size.Y - strip - CornerSize, 0f));
            edge.Position = at.Position;
            edge.Size = at.Size;
        }
        Due();
    }

    public override void _Draw()
    {
        if (_docked) return;
        StyleBoxFlat look = Look.Box(new Color("#16181C"), 6, 0, _inUse ? Look.Accent : new Color("#454C55"), _inUse ? 2 : 1);
        look.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        look.ShadowSize = 14;
        look.ShadowOffset = new Vector2(0f, 6f);
        DrawStyleBox(look, new Rect2(Vector2.Zero, Size));
    }

    // ---- Each frame: follow the main view, draw the scan again, draw when something changed ----

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        FollowMain();
        if (FollowedTurn?.Invoke() is Quaternion turn && !turn.IsEqualApprox(Rig.Orientation)) Rig.TurnTo(turn);
        // Kept at the main view's scale: its eye stands where a millimetre is as long as in the main view.
        if (ScaledDistance?.Invoke() is float distance && !Mathf.IsEqualApprox(distance, Rig.Distance, Rig.Distance * 1e-5f)) Rig.SetDistance(distance);
        bool changed = SyncMirrors();
        changed |= SyncLights();
        changed |= SyncLook();
        // A name being dragged in it follows the pointer.
        if (Labels.IsDragging) _due = true;
        DrawIfDue(changed);
    }

    /// <summary>
    /// While linked, the panel turns as the main view turns, keeping its
    /// relation to it; a turn by hand changes the relation. A turn by hand is
    /// any change to the panel's turning since the link last set it: its eye
    /// changes its turning only when turned, so they are compared exactly (an
    /// angle between a turning and itself can come out as much as a
    /// thousandth of a radian, which read as a turn by hand stopped the panel
    /// following the main view).
    /// </summary>
    private void FollowMain()
    {
        if (!_linked || MainOrientation == null) return;
        Quaternion main = MainOrientation();
        Quaternion now = Rig.Orientation;
        if (now != _setByLink) _relation = (main.Inverse() * now).Normalized();
        else
        {
            Quaternion wanted = (main * _relation).Normalized();
            if (!wanted.IsEqualApprox(now)) Rig.TurnTo(wanted);
        }
        _setByLink = Rig.Orientation;
    }

    /// <summary>The main view's meshes of the scan, drawn again here: the same mesh and materials, where they are, shown or hidden as they are. True when anything changed.</summary>
    private bool SyncMirrors()
    {
        _mirrorsChanged = false;
        _seen.Clear();
        _overlaysSeen.Clear();
        if (Source?.Invoke() is { } root && root.IsInsideTree()) Walk(root, scan: true);
        if (_showsMarks && Marks?.Invoke() is { } marks && marks.IsInsideTree()) Walk(marks, scan: false);
        Prune(_mirrors, _seen);
        Prune(_overlays, _overlaysSeen);
        return _mirrorsChanged;
    }

    /// <summary>Copies of what is no longer there go.</summary>
    private void Prune(Dictionary<ulong, MeshInstance3D> copies, HashSet<ulong> seen)
    {
        if (seen.Count == copies.Count) return;
        List<ulong> gone = new();
        foreach (ulong id in copies.Keys) if (!seen.Contains(id)) gone.Add(id);
        foreach (ulong id in gone)
        {
            if (IsInstanceValid(copies[id])) copies[id].QueueFree();
            copies.Remove(id);
        }
        _mirrorsChanged = true;
    }

    private void Walk(Node node, bool scan)
    {
        if (node is MeshInstance3D { Mesh: not null } mesh)
        {
            // The scan's meshes may be drawn the panel's own way (VP-3c); its marks always as the main view draws them.
            MeshLook? look = scan ? OwnLook?.Invoke(mesh) : null;
            if (look is not { Skip: true })
            {
                Mirror(mesh, look);
                if (scan && OwnOverlay?.Invoke(mesh) is { } overlay) Overlay(mesh, overlay);
            }
        }
        foreach (Node child in node.GetChildren())
        {
            // Collision shapes are for clicking, not for drawing.
            if (child is not StaticBody3D) Walk(child, scan);
        }
    }

    /// <summary>The panel's own colour map over one of the scan's meshes: a copy sharing its mesh, drawn by the map's materials (which lift it a hair towards the eye).</summary>
    private void Overlay(MeshInstance3D source, Material?[] parts)
    {
        ulong id = source.GetInstanceId();
        _overlaysSeen.Add(id);
        if (!_overlays.TryGetValue(id, out MeshInstance3D? copy) || !IsInstanceValid(copy))
        {
            copy = new MeshInstance3D { Name = "OwnMap", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _scene.AddChild(copy);
            _overlays[id] = copy;
            _mirrorsChanged = true;
        }
        if (copy.Mesh != source.Mesh) { copy.Mesh = source.Mesh; _mirrorsChanged = true; }
        int surfaces = copy.GetSurfaceOverrideMaterialCount();
        for (int surface = 0; surface < surfaces; surface++)
        {
            Material? wanted = surface < parts.Length ? parts[surface] : null;
            if (copy.GetSurfaceOverrideMaterial(surface) != wanted) { copy.SetSurfaceOverrideMaterial(surface, wanted); _mirrorsChanged = true; }
        }
        Transform3D at = source.GlobalTransform;
        if (!copy.Transform.IsEqualApprox(at)) { copy.Transform = at; _mirrorsChanged = true; }
        bool shown = source.IsVisibleInTree();
        if (copy.Visible != shown) { copy.Visible = shown; _mirrorsChanged = true; }
    }

    /// <summary>The panel's own colour map's copies, for checks.</summary>
    public IEnumerable<MeshInstance3D> OwnMapCopies => _overlays.Values;
    /// <summary>The panel's copy of a mesh it draws again, or null, for checks.</summary>
    public MeshInstance3D? MirrorOf(Node source) => _mirrors.TryGetValue(source.GetInstanceId(), out MeshInstance3D? copy) && IsInstanceValid(copy) ? copy : null;
    /// <summary>The panel's own surroundings (its contact shading), for checks.</summary>
    public Godot.Environment OwnEnvironment => _environment;

    private void Mirror(MeshInstance3D source, MeshLook? look)
    {
        ulong id = source.GetInstanceId();
        _seen.Add(id);
        if (!_mirrors.TryGetValue(id, out MeshInstance3D? copy) || !IsInstanceValid(copy))
        {
            copy = new MeshInstance3D { Name = "Copy" };
            _scene.AddChild(copy);
            _mirrors[id] = copy;
            _mirrorsChanged = true;
        }
        if (copy.Mesh != source.Mesh) { copy.Mesh = source.Mesh; _mirrorsChanged = true; }
        Material? material = look is { } own ? own.Material : source.MaterialOverride;
        if (copy.MaterialOverride != material) { copy.MaterialOverride = material; _mirrorsChanged = true; }
        if (copy.MaterialOverlay != source.MaterialOverlay) { copy.MaterialOverlay = source.MaterialOverlay; _mirrorsChanged = true; }
        int surfaces = Mathf.Min(source.GetSurfaceOverrideMaterialCount(), copy.GetSurfaceOverrideMaterialCount());
        for (int surface = 0; surface < surfaces; surface++)
        {
            Material? wanted = look is { } ownLook ? (ownLook.Parts is { } parts && surface < parts.Length ? parts[surface] : null) : source.GetSurfaceOverrideMaterial(surface);
            if (copy.GetSurfaceOverrideMaterial(surface) != wanted) { copy.SetSurfaceOverrideMaterial(surface, wanted); _mirrorsChanged = true; }
        }
        Transform3D at = source.GlobalTransform;
        if (!copy.Transform.IsEqualApprox(at)) { copy.Transform = at; _mirrorsChanged = true; }
        bool shown = source.IsVisibleInTree();
        if (copy.Visible != shown) { copy.Visible = shown; _mirrorsChanged = true; }
        GeometryInstance3D.ShadowCastingSetting shadows = look?.Shadows ?? source.CastShadow;
        if (copy.CastShadow != shadows) { copy.CastShadow = shadows; _mirrorsChanged = true; }
        if (!Mathf.IsEqualApprox(copy.Transparency, source.Transparency)) { copy.Transparency = source.Transparency; _mirrorsChanged = true; }
    }

    /// <summary>The lights as the main view's are, each relative to its own eye. True when anything changed.</summary>
    private bool SyncLights()
    {
        // Another scan's shadows reach as far as the main view's do for its own scan: eight times its size (VP-3).
        float? reach = OwnRadius != null ? OwnRadius() * 8f : null;
        return (MainKeyLight != null && CopyLight(MainKeyLight, _key, reach)) | (MainFillLight != null && CopyLight(MainFillLight, _fill, reach));
    }

    private static bool CopyLight(DirectionalLight3D from, DirectionalLight3D to, float? shadowReach)
    {
        bool changed = false;
        if (!to.Transform.IsEqualApprox(from.Transform)) { to.Transform = from.Transform; changed = true; }
        if (!Mathf.IsEqualApprox(to.LightEnergy, from.LightEnergy)) { to.LightEnergy = from.LightEnergy; changed = true; }
        if (to.LightColor != from.LightColor) { to.LightColor = from.LightColor; changed = true; }
        if (to.ShadowEnabled != from.ShadowEnabled) { to.ShadowEnabled = from.ShadowEnabled; changed = true; }
        float reach = shadowReach ?? from.DirectionalShadowMaxDistance;
        if (!Mathf.IsEqualApprox(to.DirectionalShadowMaxDistance, reach)) { to.DirectionalShadowMaxDistance = reach; changed = true; }
        if (to.Visible != from.Visible) { to.Visible = from.Visible; changed = true; }
        return changed;
    }

    /// <summary>The backdrop, the contact shading and the projection as the main view's. True when anything changed.</summary>
    private bool SyncLook()
    {
        bool changed = false;
        Color behind = Background?.Invoke() ?? Look.ViewDark;
        if (_environment.BackgroundColor != behind) { _environment.BackgroundColor = behind; changed = true; }
        if (MainEnvironment is { } main)
        {
            // The panel's own relief (VP-3c), or the main view's: hollows darkened or not, how strongly, and by the main light too.
            (bool on, float intensity, float power, float lightAffect) = OwnRelief?.Invoke() ?? (main.SsaoEnabled, main.SsaoIntensity, main.SsaoPower, main.SsaoLightAffect);
            if (_environment.SsaoEnabled != on) { _environment.SsaoEnabled = on; changed = true; }
            // Another scan's contact shading spreads by its own size, as the main view's does by the scan on show's (VP-3).
            float spread = OwnRadius != null ? OwnRadius() * 0.10f : main.SsaoRadius;
            if (!Mathf.IsEqualApprox(_environment.SsaoRadius, spread)) { _environment.SsaoRadius = spread; changed = true; }
            if (!Mathf.IsEqualApprox(_environment.SsaoIntensity, intensity)) { _environment.SsaoIntensity = intensity; changed = true; }
            if (!Mathf.IsEqualApprox(_environment.SsaoPower, power)) { _environment.SsaoPower = power; changed = true; }
            if (!Mathf.IsEqualApprox(_environment.SsaoLightAffect, lightAffect)) { _environment.SsaoLightAffect = lightAffect; changed = true; }
            if (!Mathf.IsEqualApprox(_environment.AmbientLightEnergy, main.AmbientLightEnergy)) { _environment.AmbientLightEnergy = main.AmbientLightEnergy; changed = true; }
            if (_environment.AmbientLightColor != main.AmbientLightColor) { _environment.AmbientLightColor = main.AmbientLightColor; changed = true; }
        }
        bool parallel = MainParallel?.Invoke() ?? false;
        if (Rig.Parallel != parallel) { Rig.Parallel = parallel; changed = true; }
        return changed;
    }

    /// <summary>Draw once, at the end of this frame, when the eye moved, the panel changed size, anything drawn changed, it was asked to, or it has been still a while.</summary>
    private void DrawIfDue(bool changed)
    {
        Camera3D eye = Rig.Camera;
        Transform3D at = eye.GlobalTransform;
        bool moved = !at.IsEqualApprox(_drawnEye) || eye.Projection != _drawnProjection || !Mathf.IsEqualApprox(eye.Size, _drawnSize)
            || !Mathf.IsEqualApprox(eye.Fov, _drawnFov) || View.Size != _drawnPixels;
        ulong now = Time.GetTicksMsec();
        if (!changed && !moved && !_due && now - _drawnAt < IdleMsec) return;
        View.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        Draws++;
        _due = false;
        _drawnEye = at;
        _drawnProjection = eye.Projection;
        _drawnSize = eye.Size;
        _drawnFov = eye.Fov;
        _drawnPixels = View.Size;
        _drawnAt = now;
    }
}

/// <summary>An edge or a lower corner of a view panel: dragged, it resizes the panel.</summary>
public partial class ViewPanelEdge : Control
{
    [Flags]
    public enum Side { None = 0, Left = 1, Right = 2, Bottom = 4 }

    public Side Sides { get; }
    private readonly ViewPanel? _panel;
    private bool _dragging;
    private Vector2 _from;
    private Rect2 _start;

    public ViewPanelEdge() : this(null, Side.None) { }

    public ViewPanelEdge(ViewPanel? panel, Side sides)
    {
        _panel = panel;
        Sides = sides;
        Name = "Edge" + sides.ToString().Replace(", ", "");
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = Bones.Ui.Tips.Text((sides & Side.Bottom) != 0 && (sides & (Side.Left | Side.Right)) != 0
            ? "Drag the corner to resize the panel"
            : "Drag the edge to resize the panel");
    }

    public override void _GuiInput(InputEvent e)
    {
        if (_panel == null) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _dragging = true;
                _from = press.GlobalPosition;
                _start = new Rect2(_panel.Position, _panel.Size);
                _panel.EdgePressed();
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _dragging:
                _dragging = false;
                _panel.EdgeLetGo();
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _dragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                _panel.ResizeFrom(_start, motion.GlobalPosition - _from, Sides);
                AcceptEvent();
                break;
        }
    }

    public override void _Draw()
    {
        // The lower right corner carries the grip's two strokes, as on P1.
        if (Sides != (Side.Right | Side.Bottom)) return;
        Color ink = Look.Dim;
        Vector2 s = Size;
        DrawLine(new Vector2(s.X - 3f, s.Y - 11f), new Vector2(s.X - 11f, s.Y - 3f), ink, 1.4f, true);
        DrawLine(new Vector2(s.X - 3f, s.Y - 7f), new Vector2(s.X - 7f, s.Y - 3f), ink, 1.4f, true);
    }
}

/// <summary>The link on a view panel's strip: two links of a chain, teal while the panel turns with the main view.</summary>
public partial class ViewPanelLink : Button
{
    /// <summary>Lit: the panel turns with the main view.</summary>
    public bool On { get; set; }

    public ViewPanelLink()
    {
        Flat = true;
        FocusMode = FocusModeEnum.None;
    }

    public override void _Draw()
    {
        Color ink = On ? Look.Accent : Look.Quiet;
        Vector2 middle = Size * 0.5f;
        Vector2 way = new Vector2(1f, -1f).Normalized();
        // Two rounded links, overlapping along a diagonal.
        Capsule(middle - way * 2.6f, way, 3.0f, 2.6f, ink);
        Capsule(middle + way * 2.6f, way, 3.0f, 2.6f, ink);
    }

    private void Capsule(Vector2 centre, Vector2 way, float halfLength, float radius, Color ink)
    {
        Vector2 across = new(-way.Y, way.X);
        Vector2 a = centre - way * halfLength, b = centre + way * halfLength;
        DrawLine(a + across * radius, b + across * radius, ink, 1.6f, true);
        DrawLine(a - across * radius, b - across * radius, ink, 1.6f, true);
        float angle = across.Angle();
        DrawArc(b, radius, angle - Mathf.Pi, angle, 10, ink, 1.6f, true);
        DrawArc(a, radius, angle, angle + Mathf.Pi, 10, ink, 1.6f, true);
    }
}
