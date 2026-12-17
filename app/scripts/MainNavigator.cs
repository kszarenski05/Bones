// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Data;
using Godot;
using Side = Bones.Core.Side;

namespace Bones;

/// <summary>
/// The whole skeleton as a navigator (page G4, answers 1, 5 and 6,
/// D-267): at the top of the Skeleton panel, one figure of the generic
/// skeleton, Front or Back, a drag turning it about the upright and the wheel
/// zooming it; Whole, Skull, Teeth, Hands and Feet zoom it to where bones are
/// small. The bone of the scan on show is lit, the others coloured by what
/// the collection has. Pointing at a bone names it under the figure; a click
/// opens its scan (the one last opened of it, else the first its card lists),
/// or opens its row in the list when it has none; a double-click, or ⤢, shows
/// the whole skeleton in the view with the bone chosen; a right-click offers
/// the same. ⌃ folds it to its heading; while the whole skeleton fills the
/// view it is folded to "In the view · ⤡ Back to …". It is a map, not bone:
/// nothing on it is measured or studied. Its state is kept with the layout.
/// </summary>
public partial class Main
{
    private const float NavigatorHeight = 340f, NavPickPixels = 7f;
    private const int NavMostPoints = 400;

    private NavigatorState _nav = new();
    private VBoxContainer? _navBox;
    private Control? _navBody, _navTools;
    private HBoxContainer? _navInView;
    private Button? _navFold, _navBack;
    private Bones.Ui.ChoiceRow? _navRegions, _navSides;
    private SubViewportContainer? _navContainer;
    private SubViewport? _navPort;
    private Camera3D? _navCamera;
    private Node3D? _navRoot;
    private System.Threading.Tasks.Task<Node3D?>? _navLoad;
    private readonly Dictionary<string, MeshInstance3D> _navMeshes = new();
    private readonly Dictionary<string, Vector3[]> _navPoints = new();
    private string _navHover = "", _navLook = "";
    private Label? _navHoverLabel;
    private Vector2 _navPressAt;
    private bool _navPressed, _navDragging;
    private PopupMenu? _navMenu;
    private string _navMenuBone = "";
    /// <summary>How many times the navigator has been asked to draw: for the self-test, that it is not every frame.</summary>
    private int _navDraws;

    /// <summary>The navigator, made once, for the top of the Skeleton panel.</summary>
    private Control BuildNavigator()
    {
        _navBox = new VBoxContainer { Name = "Navigator" };
        _navBox.AddThemeConstantOverride("separation", 4);

        HBoxContainer head = new();
        Label title = new() { Text = "THE WHOLE SKELETON", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Bones.Ui.Look.FontSize(title, 12);
        title.AddThemeColorOverride("font_color", Bones.Ui.Look.Dim);
        Bones.Ui.Look.MakeStrong(title);
        head.AddChild(title);
        Button open = new() { Name = "NavigatorOpen", Text = "⤢", Flat = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Show the whole skeleton in the view, with the bone on show chosen (Ctrl+0)") };
        open.Pressed += () => ShowWholeSkeleton(_specimenOnShow?.Bone ?? "");
        head.AddChild(open);
        _navFold = new Button { Name = "NavigatorFold", Text = "⌃", Flat = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Fold the whole skeleton to this heading, or unfold it; the list keeps the rest of the panel") };
        _navFold.Pressed += () => { _nav.Folded = !_nav.Folded; ApplyNavigatorShape(); SaveLayout(); };
        head.AddChild(_navFold);
        _navBox.AddChild(head);

        _navInView = new HBoxContainer { Name = "NavigatorInView", Visible = false };
        Label inView = new() { Text = "In the view", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Bones.Ui.Look.FontSize(inView, 14);
        Bones.Ui.Look.MakeStrong(inView);
        _navInView.AddChild(inView);
        _navBack = new Button { Name = "NavigatorBack", Flat = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Leave the whole skeleton and show again the scan that was on show before it") };
        _navBack.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
        _navBack.Pressed += () => { if (_mapBackTo.Length > 0) SelectInList(_mapBackTo); };
        _navInView.AddChild(_navBack);
        _navBox.AddChild(_navInView);

        VBoxContainer tools = new() { Name = "NavigatorTools" };
        _navTools = tools;
        _navRegions = new Bones.Ui.ChoiceRow { Name = "NavigatorRegions" };
        _navRegions.Make(new[]
        {
            ("Whole", "The whole figure"),
            ("Skull", "Zoom to the skull, with its teeth and the rings of the ear ossicles the map lacks"),
            ("Teeth", "Zoom to the teeth"),
            ("Hands", "Zoom to a hand: the side of the scan on show, else the one last chosen"),
            ("Feet", "Zoom to a foot: the side of the scan on show, else the one last chosen"),
        }, 0);
        _navRegions.Chosen += index => SetNavigatorRegion((MapRegion)index);
        tools.AddChild(_navRegions);
        _navSides = new Bones.Ui.ChoiceRow { Name = "NavigatorSides" };
        _navSides.Make(new[] { ("Front", "The figure seen from the front"), ("Back", "The figure seen from behind") }, 0);
        _navSides.Chosen += index => { _nav.Back = index == 1; _nav.Turn = 0f; SaveLayout(); };
        tools.AddChild(_navSides);
        _navBox.AddChild(tools);

        VBoxContainer body = new() { Name = "NavigatorBody" };
        _navBody = body;
        _navContainer = new SubViewportContainer
        {
            Name = "NavigatorFigure",
            Stretch = true,
            CustomMinimumSize = new Vector2(0f, NavigatorHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("The whole skeleton, a map and not bone. Point at a bone to name it; click to open its scan (a bone with none: its row in the list); double-click for the whole skeleton in the view with it chosen; right-click for more. Drag to turn it, the wheel to zoom"),
        };
        // Drawn only when what it shows changes, never every frame (hard rule 9: the window draws on change).
        _navPort = new SubViewport { Name = "NavigatorPort", OwnWorld3D = true, TransparentBg = true, HandleInputLocally = false, Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        _navContainer.AddChild(_navPort);
        _navCamera = new Camera3D { Name = "NavigatorCamera", Projection = Camera3D.ProjectionType.Orthogonal, Size = 2f, Near = 0.01f, Far = 20f, Current = true };
        _navCamera.AddChild(new DirectionalLight3D { Name = "NavigatorKey", LightEnergy = 1.2f, RotationDegrees = new Vector3(-25f, -30f, 0f) });
        _navPort.AddChild(_navCamera);
        _navPort.AddChild(new WorldEnvironment
        {
            Name = "NavigatorWorld",
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.8f, 0.85f, 1f),
                AmbientLightEnergy = 0.45f,
            },
        });
        _navContainer.GuiInput += NavigatorInput;
        _navContainer.MouseExited += () => SetNavigatorHover("");
        body.AddChild(_navContainer);
        _navHoverLabel = new Label { Name = "NavigatorName", AutowrapMode = TextServer.AutowrapMode.WordSmart, Text = NavigatorHint };
        Bones.Ui.Look.FontSize(_navHoverLabel, 13);
        _navHoverLabel.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        body.AddChild(_navHoverLabel);
        _navBox.AddChild(body);

        _navMenu = new PopupMenu { Name = "NavigatorMenu" };
        _navMenu.IdPressed += id =>
        {
            switch (id)
            {
                case 1: OpenFromMap(_navMenuBone); break;
                case 2: ShowWholeSkeleton(_navMenuBone); break;
                case 3: ShowBoneInList(_navMenuBone); break;
                case 4: OpenSources(); break;
            }
        };
        _navBox.AddChild(_navMenu);
        return _navBox;
    }

    private const string NavigatorHint = "Point at a bone to name it; click to open its scan.";

    /// <summary>What the navigator shows: folded to its heading, folded to "In the view" while the map fills the view, or open.</summary>
    private void ApplyNavigatorShape()
    {
        if (_navBox == null) return;
        _navBox.Visible = _pack?.Skeleton != null;
        bool inView = _mapOnShow;
        bool open = !_nav.Folded && !inView;
        _navTools!.Visible = open;
        _navBody!.Visible = open;
        _navInView!.Visible = inView;
        _navFold!.Text = _nav.Folded ? "⌄" : "⌃";
        _navFold.Visible = !inView;
        Specimen? back = inView && _mapBackTo.Length > 0 ? _pack?.Specimens.FirstOrDefault(s => s.Id == _mapBackTo) : null;
        _navBack!.Visible = back != null;
        if (back != null) _navBack.Text = "⤡ Back to " + ScanTitle(back);
        if (_navRegions!.On != (int)_nav.Region) _navRegions.On = (int)_nav.Region;
        if (_navSides!.On != (_nav.Back ? 1 : 0)) _navSides.On = _nav.Back ? 1 : 0;
    }

    private void SetNavigatorRegion(MapRegion region)
    {
        _nav.Region = region;
        _nav.RegionSide = SkeletonMap.SideFor(_specimenOnShow != null && _pack?.BoneById(_specimenOnShow.Bone) is { } bone ? bone.Side : Side.Midline, _nav.RegionSide);
        _nav.Zoom = 1f;
        _nav.Turn = 0f;
        SaveLayout();
    }

    /// <summary>The navigator's state from the layout.</summary>
    private void ReadNavigator(string text)
    {
        _nav = NavigatorState.Read(text);
        ApplyNavigatorShape();
    }

    // ---- Each frame -------------------------------------------------------------

    /// <summary>Read the map for the navigator when it is first wanted; then keep its colours, its shape and its view as things change.</summary>
    private void PollNavigator()
    {
        if (_navBox == null || _pack?.Skeleton is not { } skeleton) return;
        if (_navRoot == null)
        {
            // Read when the navigator first shows, or when a figure of it elsewhere is first wanted (G4-uses).
            if (_navLoad == null && (_navBox.IsVisibleInTree() || _skeletonWanted))
            {
                string path = skeleton.ModelPath;
                _navLoad = LongWork.Start(() => MeshLoader.LoadGlb(path, out _));
            }
            if (_navLoad is not { IsCompleted: true } done) return;
            _navLoad = null;
            if (!done.IsCompletedSuccessfully || done.Result is not { } root) return;
            _navRoot = root;
            _navPort!.AddChild(root);
            TakeNavigatorMeshes(skeleton, root);
            // The same meshes and points, shared by the small figures of the three more uses (G4-uses).
            _skeletonShapes = new Bones.View.SkeletonShapes(
                _navMeshes.ToDictionary(kv => kv.Key, kv => (kv.Value.Mesh, kv.Value.GlobalTransform)),
                _navPoints.ToDictionary(kv => kv.Key, kv => kv.Value));
            _navLook = "";
        }
        ApplyNavigatorShape();
        string onShow = NavigatorOnShow();
        string look = $"{onShow}|{_navHover}|{_mapColouring}|{_nav.Write()}|{_pack.Specimens.Count}|{_marks.Ignored.Count}|{_navPort!.Size}";
        if (look == _navLook) return;
        _navLook = look;
        foreach ((string bone, MeshInstance3D mesh) in _navMeshes)
        {
            Color colour = bone == onShow ? MapTeal : bone == _navHover ? MapHoverTint
                : SkeletonMap.LookOf(_pack, bone, s => _marks.IsIgnored(s.Id)) == MapBoneLook.HasScan ? MapIvory : MapGrey;
            mesh.MaterialOverride = WholeMaterial(colour);
        }
        FrameNavigator();
        _navPort.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _navDraws++;
    }

    /// <summary>The bone the navigator lights: the scan on show's, or the bone chosen on the map.</summary>
    private string NavigatorOnShow() => _mapOnShow ? _mapChosen : _specimenOnShow?.Bone ?? "";

    private void TakeNavigatorMeshes(GenericSkeleton skeleton, Node node)
    {
        if (node is MeshInstance3D mesh && mesh.Mesh != null)
        {
            string bone = SkeletonMap.BoneOfNode(skeleton, mesh.Name);
            if (bone.Length == 0 && mesh.GetParent() is Node3D parent) bone = SkeletonMap.BoneOfNode(skeleton, parent.Name);
            if (bone.Length > 0)
            {
                _navMeshes[bone] = mesh;
                // A few hundred of its points, for pointing at it: enough to tell bones apart, few enough to look through as the pointer moves.
                Vector3[] all = mesh.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int step = System.Math.Max(1, all.Length / NavMostPoints);
                Transform3D toWorld = mesh.GlobalTransform;
                _navPoints[bone] = Enumerable.Range(0, (all.Length + step - 1) / step).Select(i => toWorld * all[i * step]).ToArray();
            }
        }
        foreach (Node child in node.GetChildren()) TakeNavigatorMeshes(skeleton, child);
    }

    /// <summary>The bones the navigator shows now: its region's, the whole figure for Whole.</summary>
    private List<string> NavigatorBones() =>
        _pack == null ? new List<string>() : SkeletonMap.BonesOf(_pack, _nav.Region, _nav.RegionSide).Where(_navMeshes.ContainsKey).ToList();

    /// <summary>Turn and frame the navigator's camera on its region: from the front (+Z) or behind, plus the turn about the upright, zoomed.</summary>
    private void FrameNavigator()
    {
        if (_navCamera == null || _navMeshes.Count == 0) return;
        List<string> bones = NavigatorBones();
        if (bones.Count == 0) bones = _navMeshes.Keys.ToList();
        Aabb box = bones.Select(b => _navMeshes[b].GlobalTransform * _navMeshes[b].GetAabb()).Aggregate((a, b) => a.Merge(b));
        // Every bone stays drawn, so that a hand is seen where it is; the camera closes in on the region.
        float facing = Mathf.DegToRad(_nav.Facing);
        Vector3 from = new(Mathf.Sin(facing), 0f, Mathf.Cos(facing));
        Vector3 centre = box.GetCenter();
        _navCamera.Position = centre + from * 5f;
        _navCamera.LookAt(centre, Vector3.Up);
        Vector2 size = _navPort!.Size;
        float aspect = size.Y > 0 ? size.X / size.Y : 1f;
        float across = Mathf.Max(box.Size.X, box.Size.Z);
        _navCamera.Size = Mathf.Max(box.Size.Y, across / Mathf.Max(aspect, 0.1f)) * 1.06f / Mathf.Max(_nav.Zoom, 1f);
    }

    // ---- Pointing and clicking ---------------------------------------------------

    /// <summary>A point of the navigator's world on its figure, in the figure's own pixels; and how far it lies from the camera.</summary>
    private (Vector2 at, float depth) NavigatorScreen(Vector3 world)
    {
        Transform3D eye = _navCamera!.GlobalTransform;
        Vector3 d = world - eye.Origin;
        Vector2 size = _navPort!.Size;
        float pixelsPerUnit = size.Y / Mathf.Max(_navCamera.Size, 1e-4f);
        return (size * 0.5f + new Vector2(d.Dot(eye.Basis.X), -d.Dot(eye.Basis.Y)) * pixelsPerUnit, -d.Dot(eye.Basis.Z));
    }

    /// <summary>The bone under a point of the figure (its pixels): of the bones with a point near it, the nearest the eye.</summary>
    private string NavigatorBoneAt(Vector2 at)
    {
        if (_navCamera == null || _navMeshes.Count == 0) return "";
        // Of the points near the pointer, the nearest the eye; zoomed in close, where a bone's points lie further apart than that,
        // the bone with the point nearest the pointer, within a wider reach.
        string best = "", closest = "";
        float nearest = float.MaxValue, nearestAcross = NavPickPixels * 4f;
        foreach ((string bone, Vector3[] points) in _navPoints)
        {
            foreach (Vector3 point in points)
            {
                (Vector2 seen, float depth) = NavigatorScreen(point);
                float across = seen.DistanceTo(at);
                if (across < nearestAcross) { nearestAcross = across; closest = bone; }
                if (across > NavPickPixels || depth >= nearest) continue;
                nearest = depth;
                best = bone;
            }
        }
        return best.Length > 0 ? best : closest;
    }

    private void SetNavigatorHover(string bone)
    {
        _navHover = bone;
        if (_navHoverLabel == null || _pack == null) return;
        if (bone.Length == 0 || _pack.BoneById(bone) is not { } found)
        {
            _navHoverLabel.Text = NavigatorHint;
            return;
        }
        int scans = MapScans(bone).Count;
        _navHoverLabel.Text = MapBoneName(found) + (scans == 0 ? " · no scan yet" : scans == 1 ? " · 1 scan" : $" · {scans} scans");
    }

    private void NavigatorInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true } twice:
                _navPressed = false;
                if (NavigatorBoneAt(twice.Position) is { Length: > 0 } chosen) ShowWholeSkeleton(chosen);
                _navContainer!.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _navPressed = true;
                _navDragging = false;
                _navPressAt = press.Position;
                _navContainer!.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release:
                if (_navPressed && !_navDragging) NavigatorClick(release.Position);
                _navPressed = _navDragging = false;
                _navContainer!.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right:
                NavigatorMenu(right.Position);
                _navContainer!.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                _nav.Zoom = Mathf.Clamp(_nav.Zoom * (wheel.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1f / 1.15f), 1f, NavigatorState.MostZoom);
                _navContainer!.AcceptEvent();
                break;
            case InputEventMouseMotion motion:
                if (_navPressed && (_navDragging || motion.Position.DistanceTo(_navPressAt) > 4f))
                {
                    // Turned about the upright only, so that it never ends upside down.
                    _navDragging = true;
                    _nav.Turn = NavigatorState.Wrap(_nav.Turn + motion.Relative.X * 0.6f);
                }
                else SetNavigatorHover(NavigatorBoneAt(motion.Position));
                break;
        }
    }

    /// <summary>A click on the navigator (answer 5): the bone's scan opens; a bone with none opens its row in the list.</summary>
    private void NavigatorClick(Vector2 at)
    {
        string bone = NavigatorBoneAt(at);
        if (bone.Length == 0) return;
        if (_mapOnShow) ChooseOnMap(bone);
        else OpenFromMap(bone);
    }

    private void NavigatorMenu(Vector2 at)
    {
        _navMenuBone = NavigatorBoneAt(at);
        if (_navMenuBone.Length == 0 || _navMenu == null) return;
        bool hasScan = MapScans(_navMenuBone).Count > 0;
        _navMenu.Clear();
        _navMenu.AddItem("Open its scan", 1);
        _navMenu.SetItemDisabled(_navMenu.GetItemIndex(1), !hasScan);
        _navMenu.AddItem("Show on the whole skeleton", 2);
        _navMenu.AddItem("Show in the list", 3);
        _navMenu.AddItem("Find more scans…", 4);
        Bones.Ui.Tips.Line(_navMenu, 1, hasScan ? "Show this bone's scan in the view" : "The collection has no scan of this bone yet");
        Bones.Ui.Tips.Line(_navMenu, 2, "Show the whole skeleton in the view with this bone chosen, its scans listed beside it");
        Bones.Ui.Tips.Line(_navMenu, 3, "Open the Skeleton list's groups down to this bone, and choose it there");
        Bones.Ui.Tips.Line(_navMenu, 4, "Sources and licences: the sites where scans of real bone can be found");
        _navMenu.Position = (Vector2I)(_navContainer!.GetGlobalRect().Position + at + GetWindow().Position);
        _navMenu.Popup();
    }
}
