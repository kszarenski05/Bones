// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones.View;

/// <summary>The colours of the whole skeleton (page G4): a bone with a real scan, one with a generic model (D-315), one with neither, one chosen, one pointed at; and Your results' (G4-uses).</summary>
public static class SkeletonLook
{
    public static readonly Color Ivory = new("#F2E8CF"), Bone = new("#B9B1A0"), Grey = new("#5F5D59"), Teal = new("#6FD3C7"), HoverTint = new("#B4CFCB");
    public static readonly Color KnownWell = new("#5B9BD5"), Shaky = new("#E0A84A"), Weak = new("#E0704A"), NotStudied = new("#5E5D5A");

    /// <summary>What there is of a bone, as a colour: a real scan lightest, a generic model next, neither dark.</summary>
    public static Color Of(Bones.Core.MapBoneLook look) => look switch
    {
        Bones.Core.MapBoneLook.HasScan => Ivory,
        Bones.Core.MapBoneLook.GenericModel => Bone,
        _ => Grey,
    };

    /// <summary>How well a bone is known, as a colour (Your results on the map).</summary>
    public static Color Of(Bones.Core.Study.BoneStanding standing) => standing switch
    {
        Bones.Core.Study.BoneStanding.KnownWell => KnownWell,
        Bones.Core.Study.BoneStanding.Shaky => Shaky,
        Bones.Core.Study.BoneStanding.Weak => Weak,
        _ => NotStudied,
    };
}

/// <summary>
/// The whole skeleton's shapes, read once (for the navigator) and shared by
/// every small figure of it: each bone's mesh and where it stands, and a few
/// hundred of its points to point at it with.
/// </summary>
public sealed class SkeletonShapes
{
    public SkeletonShapes(IReadOnlyDictionary<string, (Mesh Mesh, Transform3D At)> meshes, IReadOnlyDictionary<string, Vector3[]> points)
    {
        Meshes = meshes;
        Points = points;
    }

    public IReadOnlyDictionary<string, (Mesh Mesh, Transform3D At)> Meshes { get; }
    public IReadOnlyDictionary<string, Vector3[]> Points { get; }
}

/// <summary>
/// A small figure of the whole skeleton, for the places it helps besides the
/// navigator and the map in the view (page G4-uses, answer 7,
/// D-267): choosing a bone to assign a scan to, picking what a session
/// studies, and colouring one's results. It is a map, not bone: nothing on it
/// is measured or studied. It shares the navigator's meshes (read once), has a
/// world of its own, and is drawn only when what it shows changes (hard rule
/// 9). A drag turns it about the upright, so it never ends upside down; the
/// wheel zooms it about the pointer, so a hand's small bones can be reached.
/// Its owner says each bone's colour and what a click does.
/// </summary>
public partial class SkeletonFigure : SubViewportContainer
{
    /// <summary>How near the pointer a bone's point must lie to be the one pointed at; zoomed in close, the nearest within four times that.</summary>
    public const float PickPixels = 7f;
    public const float MostZoom = 8f;

    /// <summary>A bone was clicked (not dragged): its id.</summary>
    public event Action<string>? Clicked;
    /// <summary>The bone under the pointer changed: its id, or empty.</summary>
    public event Action<string>? Pointed;

    /// <summary>Each bone's colour, as the owner says; called again for every bone by <see cref="Recolour"/>.</summary>
    public Func<string, Color> ColourOf { get; set; } = _ => SkeletonLook.Grey;
    /// <summary>The material for a colour: the owner's, so that materials are shared.</summary>
    public Func<Color, Material>? MaterialOf { get; set; }
    /// <summary>The bones it is framed on; none: the whole figure.</summary>
    public IReadOnlyCollection<string> FramedOn { get; set; } = Array.Empty<string>();
    /// <summary>Seen from behind rather than from the front.</summary>
    public bool Back { get; set; }
    /// <summary>Turned about the upright, in degrees.</summary>
    public float Turn { get; private set; }
    /// <summary>Zoomed in by the wheel: 1 shows it whole, up to <see cref="MostZoom"/>.</summary>
    public float Zoom { get; private set; } = 1f;
    /// <summary>The bone under the pointer, or empty.</summary>
    public string Hover { get; private set; } = "";
    /// <summary>It has its meshes.</summary>
    public bool HasShapes => _meshes.Count > 0;
    /// <summary>How many times it has been asked to draw: for the self-tests, that it is not every frame.</summary>
    public int Draws { get; private set; }

    private readonly SubViewport _port;
    private readonly Camera3D _camera;
    private readonly Node3D _bones;
    private readonly Dictionary<string, MeshInstance3D> _meshes = new();
    private SkeletonShapes? _shapes;
    private Vector2 _shift, _pressAt, _drawnAt = new(-1f, -1f);
    private bool _pressed, _dragging, _drawDue;

    public SkeletonFigure()
    {
        Stretch = true;
        MouseFilter = MouseFilterEnum.Stop;
        _port = new SubViewport
        {
            Name = "FigurePort", OwnWorld3D = true, TransparentBg = true, HandleInputLocally = false, Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_port);
        _camera = new Camera3D { Name = "FigureCamera", Projection = Camera3D.ProjectionType.Orthogonal, Size = 2f, Near = 0.01f, Far = 20f, Current = true };
        _camera.AddChild(new DirectionalLight3D { Name = "FigureKey", LightEnergy = 1.2f, RotationDegrees = new Vector3(-25f, -30f, 0f) });
        _port.AddChild(_camera);
        _port.AddChild(new WorldEnvironment
        {
            Name = "FigureWorld",
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.8f, 0.85f, 1f),
                AmbientLightEnergy = 0.45f,
            },
        });
        _bones = new Node3D { Name = "Bones" };
        _port.AddChild(_bones);
        GuiInput += OnInput;
        MouseExited += () => SetHover("");
    }

    /// <summary>Its meshes, shared with the navigator's: each bone a part of its own, standing as the skeleton stands.</summary>
    public void Take(SkeletonShapes shapes)
    {
        if (ReferenceEquals(_shapes, shapes)) return;
        foreach (MeshInstance3D old in _meshes.Values)
        {
            _bones.RemoveChild(old);
            old.QueueFree();
        }
        _meshes.Clear();
        _shapes = shapes;
        foreach ((string bone, (Mesh mesh, Transform3D at)) in shapes.Meshes)
        {
            MeshInstance3D part = new() { Name = bone, Mesh = mesh, Transform = at };
            _bones.AddChild(part);
            _meshes[bone] = part;
        }
        Recolour();
    }

    /// <summary>Colour every bone again as the owner says, and draw it again.</summary>
    public void Recolour()
    {
        foreach (string bone in _meshes.Keys) Paint(bone);
        Redraw();
    }

    /// <summary>Colour some bones again (the one chosen before and the one chosen now), and draw it again.</summary>
    public void Recolour(params string[] bones)
    {
        foreach (string bone in bones) Paint(bone);
        Redraw();
    }

    /// <summary>A bone's material as it is now: for the self-tests.</summary>
    public Color ColourNow(string bone) =>
        _meshes.TryGetValue(bone, out MeshInstance3D? mesh) && mesh.MaterialOverride is StandardMaterial3D material ? material.AlbedoColor : Colors.Transparent;

    private void Paint(string bone)
    {
        if (bone.Length == 0 || !_meshes.TryGetValue(bone, out MeshInstance3D? mesh)) return;
        Color colour = ColourOf(bone);
        mesh.MaterialOverride = MaterialOf?.Invoke(colour) ?? new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.75f };
    }

    /// <summary>Back to its start: whole, unturned, unzoomed.</summary>
    public void Reset()
    {
        Turn = 0f;
        Zoom = 1f;
        _shift = Vector2.Zero;
        Redraw();
    }

    /// <summary>Draw it again at the next frame it is visible (never every frame).</summary>
    public void Redraw() => _drawDue = true;

    public override void _Process(double delta)
    {
        if (_meshes.Count == 0 || !IsVisibleInTree()) return;
        Vector2 size = _port.Size;
        if (!_drawDue && size == _drawnAt) return;
        _drawDue = false;
        _drawnAt = size;
        FrameCamera();
        _port.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        Draws++;
    }

    /// <summary>Turn and frame the camera: from the front (+Z) or behind, plus the turn about the upright, zoomed about where the wheel was.</summary>
    private void FrameCamera()
    {
        if (_meshes.Count == 0) return;
        List<MeshInstance3D> framed = FramedOn.Count > 0 ? FramedOn.Where(_meshes.ContainsKey).Select(b => _meshes[b]).ToList() : new List<MeshInstance3D>();
        if (framed.Count == 0) framed = _meshes.Values.ToList();
        Aabb box = framed.Select(m => m.Transform * m.GetAabb()).Aggregate((a, b) => a.Merge(b));
        float facing = Mathf.DegToRad((Back ? 180f : 0f) + Turn);
        Vector3 from = new(Mathf.Sin(facing), 0f, Mathf.Cos(facing));
        Vector3 centre = box.GetCenter();
        Vector3 right = new(Mathf.Cos(facing), 0f, -Mathf.Sin(facing));
        Vector3 aim = centre + right * _shift.X + Vector3.Up * _shift.Y;
        _camera.Position = aim + from * 5f;
        _camera.LookAt(aim, Vector3.Up);
        Vector2 size = _port.Size;
        float aspect = size.Y > 0 ? size.X / size.Y : 1f;
        float across = Mathf.Max(box.Size.X, box.Size.Z);
        _camera.Size = Mathf.Max(box.Size.Y, across / Mathf.Max(aspect, 0.1f)) * 1.06f / Mathf.Max(Zoom, 1f);
    }

    /// <summary>A point of its world on the figure, in the figure's own pixels; and how far it lies from the camera.</summary>
    public (Vector2 At, float Depth) Screen(Vector3 world)
    {
        Transform3D eye = _camera.GlobalTransform;
        Vector3 d = world - eye.Origin;
        Vector2 size = _port.Size;
        float pixelsPerUnit = size.Y / Mathf.Max(_camera.Size, 1e-4f);
        return (size * 0.5f + new Vector2(d.Dot(eye.Basis.X), -d.Dot(eye.Basis.Y)) * pixelsPerUnit, -d.Dot(eye.Basis.Z));
    }

    /// <summary>The bone under a point of the figure (its pixels): of the bones with a point near it, the nearest the eye.</summary>
    public string BoneAt(Vector2 at)
    {
        if (_shapes == null || _meshes.Count == 0) return "";
        FrameCamera();
        string best = "", closest = "";
        float nearest = float.MaxValue, nearestAcross = PickPixels * 4f;
        foreach ((string bone, Vector3[] points) in _shapes.Points)
        {
            foreach (Vector3 point in points)
            {
                (Vector2 seen, float depth) = Screen(point);
                float across = seen.DistanceTo(at);
                if (across < nearestAcross) { nearestAcross = across; closest = bone; }
                if (across > PickPixels || depth >= nearest) continue;
                nearest = depth;
                best = bone;
            }
        }
        return best.Length > 0 ? best : closest;
    }

    /// <summary>
    /// A point of a bone that a click finds it by (for the self-tests): of its
    /// points, the one furthest on the figure from any other bone's point lying
    /// nearer the eye than it.
    /// </summary>
    public Vector2? FrontOf(string bone)
    {
        if (_shapes == null || !_shapes.Points.TryGetValue(bone, out Vector3[]? own)) return null;
        FrameCamera();
        List<(Vector2 At, float Depth)> others = _shapes.Points.Where(kv => kv.Key != bone).SelectMany(kv => kv.Value).Select(Screen).ToList();
        return own.Select(Screen)
            .OrderByDescending(p => others.Where(o => o.Depth < p.Depth).Select(o => o.At.DistanceTo(p.At)).DefaultIfEmpty(1e6f).Min())
            .First().At;
    }

    /// <summary>What a click at a point of the figure does: the bone there is clicked. For the self-tests too.</summary>
    public string ClickAt(Vector2 at)
    {
        string bone = BoneAt(at);
        if (bone.Length > 0) Clicked?.Invoke(bone);
        return bone;
    }

    /// <summary>Light the bone pointed at: its colour and the one before it painted again.</summary>
    public void SetHover(string bone)
    {
        if (bone == Hover) return;
        string was = Hover;
        Hover = bone;
        Recolour(was, bone);
        Pointed?.Invoke(bone);
    }

    /// <summary>Zoom by the wheel's steps about a point of the figure, keeping what lies under it where it is.</summary>
    public void ZoomAbout(Vector2 at, float factor)
    {
        float before = Zoom;
        Zoom = Mathf.Clamp(Zoom * factor, 1f, MostZoom);
        if (Zoom <= 1.0001f)
        {
            _shift = Vector2.Zero;
            Redraw();
            return;
        }
        Vector2 size = _port.Size;
        if (size.Y <= 0) return;
        FrameCamera();
        // The camera's height in the world before and after; what lies under the pointer stays there.
        float heightAfter = _camera.Size, heightBefore = heightAfter * Zoom / Mathf.Max(before, 1f);
        Vector2 offset = at - size * 0.5f;
        _shift += new Vector2(offset.X, -offset.Y) * (heightBefore - heightAfter) / size.Y;
        Redraw();
    }

    private void OnInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _pressed = true;
                _dragging = false;
                _pressAt = press.Position;
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release:
                if (_pressed && !_dragging) ClickAt(release.Position);
                _pressed = _dragging = false;
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                ZoomAbout(wheel.Position, wheel.ButtonIndex == MouseButton.WheelUp ? 1.15f : 1f / 1.15f);
                AcceptEvent();
                break;
            case InputEventMouseMotion motion:
                if (_pressed && (_dragging || motion.Position.DistanceTo(_pressAt) > 4f))
                {
                    // Turned about the upright only, so that it never ends upside down.
                    _dragging = true;
                    Turn = Wrap(Turn + motion.Relative.X * 0.6f);
                    Redraw();
                }
                else SetHover(BoneAt(motion.Position));
                break;
        }
    }

    private static float Wrap(float degrees)
    {
        float d = degrees % 360f;
        if (d > 180f) d -= 360f;
        if (d <= -180f) d += 360f;
        return d;
    }
}
