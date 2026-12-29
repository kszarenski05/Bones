// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The magnifier while placing points (V-28 of the viewer plan): while a
/// feature, a measurement or the spots of a section are being placed, a
/// round window beside the pointer shows the spot under it four times
/// closer, with a cross on it. It is a second, small view of the same scene
/// from the same eye, narrowed to the patch round the pointer, so it shows
/// exactly what the view shows there, features and drafts included, only
/// larger. It is drawn only when something it shows has moved (the pointer,
/// the view, a point placed), and at half rate when the window is running
/// slowly, so that it never takes the view below 30 frames a second.
/// Nothing here changes a scan.
/// </summary>
public partial class Main
{
    private const int DisplayLoupe = 10047;

    /// <summary>With nothing moving, the magnifier is still drawn again this often, for changes made from a menu or a key.</summary>
    private const ulong LoupeIdleMsec = 500;

    /// <summary>Whether the magnifier is wanted at all: on as the app starts, switched in the Display menu or with M.</summary>
    private bool _loupeOn = true;
    private Loupe _loupe = null!;
    private SubViewport? _loupeView;
    private Camera3D? _loupeCamera;
    private Godot.Environment? _loupeEnvironment;

    /// <summary>Where the pointer last moved over the open view with no button held, or null; and where it was on the screen then.</summary>
    private Vector2? _pointerOnView;
    private Vector2I _pointerOnScreen;
    /// <summary>Frames in a row in which the real pointer has not been where it was last seen on the view.</summary>
    private int _pointerAwayFrames;

    /// <summary>Set by the self-test: the pointer is taken to be here, whatever the real one does.</summary>
    private Vector2? _loupeHeldAt;

    /// <summary>What the magnifier was last drawn for, so that it is drawn again only when something has moved.</summary>
    private Vector2 _loupeDrawnAt = new(float.NaN, float.NaN);
    private Transform3D _loupeDrawnFrom;
    private float _loupeDrawnZoom;
    private ulong _loupeDrawnMsec;
    private bool _loupeDue, _loupeDrewLastFrame;
    /// <summary>How many times the magnifier has been drawn, for the self-test.</summary>
    private int _loupeDraws;

    /// <summary>"--display=magnifier" on the command line: pictures of a scan taken with a point being placed.</summary>
    private bool _loupeFromCommandLine;

    /// <summary>For pictures: start placing a point and hold the pointer on the bone, on the first spot that meets it going out from a little off the middle of the view.</summary>
    private void HoldLoupeOnBone()
    {
        if (!_modelPanel.IsPicking) _modelPanel.StartPicking(Bones.Core.AnnotationKind.Point);
        Vector2 middle = _viewArea.GlobalPosition + _viewArea.Size * 0.5f;
        for (int ring = 0; ring < 12; ring++)
        {
            for (int step = 0; step < 8; step++)
            {
                float turn = Mathf.Tau * step / 8f + 0.4f;
                Vector2 spot = middle + new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * (20f + ring * 20f);
                if (CastAtModel(spot).Count == 0) continue;
                _loupeHeldAt = spot;
                return;
            }
        }
    }

    /// <summary>True while a spot on the bone is waiting to be clicked: a feature being placed, or the spots of a section through three points.</summary>
    private bool PlacingPoints => _subject != null && (_modelPanel.IsPicking || PickingThreePoints) && !_zoomBoxWanted;

    private void BuildLoupe(Node layer)
    {
        _loupe = new Loupe { Name = "MagnifierLens", Visible = false };
        layer.AddChild(_loupe);
    }

    /// <summary>The pointer moved over the open view: where to, or null while a button is held or a finger is used.</summary>
    private void PointerOverView(Vector2? at)
    {
        _pointerOnView = at;
        MapHover(at);
        _pointerOnScreen = DisplayServer.MouseGetPosition();
        _pointerAwayFrames = 0;
    }

    private void SetLoupe(bool on)
    {
        if (_loupeOn != on)
        {
            _loupeOn = on;
            if (!on) HideLoupe();
            SaveLayout();
        }
        RefreshDisplayMenus();
        // The placing box's Magnifier button follows, whichever way it was turned (M, the box, the Mark or Measure menu).
        if (_modelPanel?.PlacingBox != null) _modelPanel.RefreshPlacingBox();
    }

    /// <summary>Something the magnifier shows has changed (a point placed, a draft drawn): draw it again at the next frame.</summary>
    private void LoupeNeedsDrawing() => _loupeDue = true;

    /// <summary>Each frame: where the pointer is, and whether the magnifier is to be shown and drawn.</summary>
    private void PollLoupe(double delta)
    {
        Vector2? pointer = _loupeHeldAt ?? _pointerOnView;
        // The pointer's moves reach the view only over the open view: over a button, a section at the side or another
        // window they go elsewhere, and the place last seen goes stale. That shows as the real pointer being somewhere else
        // for more than a moment (a moment's difference is the pointer moving on before its move has been heard).
        if (_loupeHeldAt == null && pointer != null)
        {
            Vector2I now = DisplayServer.MouseGetPosition();
            _pointerAwayFrames = (now - _pointerOnScreen).LengthSquared() > 36 ? _pointerAwayFrames + 1 : 0;
            if (_pointerAwayFrames >= 3) pointer = _pointerOnView = null;
        }
        ShowLoupeAt(pointer, slow: delta > 1.0 / 40.0);
    }

    /// <summary>
    /// Show the magnifier for a pointer at a spot of the window, or hide it:
    /// it shows while a spot on the bone is waiting to be clicked, the pointer
    /// is over the open view and the line of sight under it meets the bone.
    /// When the window is running slowly it is drawn every other frame only.
    /// </summary>
    private void ShowLoupeAt(Vector2? pointer, bool slow = false)
    {
        if (!_loupeOn || !PlacingPoints || pointer is not { } at || !_viewArea.GetGlobalRect().HasPoint(at))
        {
            HideLoupe();
            return;
        }
        Camera3D eye = _rig.Camera;
        float zoom = eye.Projection == Camera3D.ProjectionType.Orthogonal ? eye.Size : eye.Near;
        bool moved = at.DistanceSquaredTo(_loupeDrawnAt) > 0.04f || !eye.GlobalTransform.IsEqualApprox(_loupeDrawnFrom) || !Mathf.IsEqualApprox(zoom, _loupeDrawnZoom);
        // Even with nothing moving it is drawn again now and then, for changes made from a menu or a key (the surface, the light, a section).
        bool stale = Time.GetTicksMsec() - _loupeDrawnMsec > LoupeIdleMsec;
        if (_loupe.Visible && !moved && !_loupeDue && !stale)
        {
            if (_loupeView != null) _loupeView.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            _loupeDrewLastFrame = false;
            return;
        }
        // Off the bone there is nothing to place a point on: it goes at once, slow or not.
        if (CastAtModel(at).Count == 0)
        {
            HideLoupe();
            return;
        }
        if (slow && _loupeDrewLastFrame)
        {
            if (_loupeView != null) _loupeView.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            _loupeDrewLastFrame = false;
            return;
        }

        EnsureLoupeView();
        // Drawn at the window's own pixels, however the window is scaled.
        float pixels = Mathf.Clamp(GetWindow().Size.Y / Mathf.Max(GetViewport().GetVisibleRect().Size.Y, 1f), 0.5f, 4f);
        int side = Mathf.Max(32, Mathf.RoundToInt(Loupe.Radius * 2f * pixels));
        if (_loupeView!.Size.X != side) _loupeView.Size = new Vector2I(side, side);
        AimLoupe(eye, at);
        _loupeEnvironment!.BackgroundColor = ColourOf(_backdrop);
        _loupeEnvironment.SsaoEnabled = _environment.SsaoEnabled;
        _loupeEnvironment.SsaoRadius = _environment.SsaoRadius;
        _loupeEnvironment.SsaoIntensity = _environment.SsaoIntensity;
        _loupeEnvironment.SsaoPower = _environment.SsaoPower;
        _loupeEnvironment.SsaoLightAffect = _environment.SsaoLightAffect;
        _loupeView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;

        _loupe.Picture = _loupeView.GetTexture();
        _loupe.Position = Loupe.CentreFor(at, _viewArea.GetGlobalRect()) - new Vector2(Loupe.Radius, Loupe.Radius);
        _loupe.Visible = true;
        _loupe.QueueRedraw();
        _loupeDrawnAt = at;
        _loupeDrawnFrom = eye.GlobalTransform;
        _loupeDrawnZoom = zoom;
        _loupeDrawnMsec = Time.GetTicksMsec();
        _loupeDue = false;
        _loupeDrewLastFrame = true;
        _loupeDraws++;
    }

    private void HideLoupe()
    {
        if (_loupe == null) return;
        _loupe.Visible = false;
        if (_loupeView != null) _loupeView.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _loupeDrawnAt = new Vector2(float.NaN, float.NaN);
        _loupeDrewLastFrame = false;
    }

    private void EnsureLoupeView()
    {
        if (_loupeView != null) return;
        _loupeView = new SubViewport
        {
            Name = "MagnifierView",
            Size = new Vector2I(176, 176),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = Viewport.Msaa.Msaa4X,
            GuiDisableInput = true,
        };
        // The window's backdrop is a layer of its own, which this small view does not have: a plain backdrop of the same tone stands in.
        _loupeEnvironment = (Godot.Environment)_environment.Duplicate();
        _loupeEnvironment.BackgroundMode = Godot.Environment.BGMode.Color;
        _loupeCamera = new Camera3D { Name = "Camera", Environment = _loupeEnvironment, Current = true };
        _loupeView.AddChild(_loupeCamera);
        AddChild(_loupeView);
    }

    /// <summary>
    /// Point the magnifier's eye at the patch of the view round a spot of the
    /// window: the same eye as the view's, narrowed to that patch, so that the
    /// spot is at its middle and everything round it is where the view has
    /// it, Strength times larger. In perspective the narrowing is a frustum
    /// off the middle of the eye's own; in the parallel view, a smaller
    /// window moved sideways to the spot.
    /// </summary>
    private void AimLoupe(Camera3D eye, Vector2 at)
    {
        // How much of the view, in the window's units, lies between the magnifier's middle and its rim.
        float reach = Loupe.Radius / Loupe.Strength;
        Transform3D from = eye.GlobalTransform;
        Camera3D loupe = _loupeCamera!;
        if (eye.Projection == Camera3D.ProjectionType.Orthogonal)
        {
            Vector3 onPlane = from.AffineInverse() * eye.ProjectRayOrigin(at);
            float tall = eye.ProjectRayOrigin(at + new Vector2(0f, reach)).DistanceTo(eye.ProjectRayOrigin(at - new Vector2(0f, reach)));
            loupe.Projection = Camera3D.ProjectionType.Orthogonal;
            loupe.GlobalTransform = new Transform3D(from.Basis, from * new Vector3(onPlane.X, onPlane.Y, 0f));
            loupe.Size = Mathf.Max(tall, 1e-6f);
            loupe.Near = eye.Near;
            loupe.Far = eye.Far;
            return;
        }
        Basis back = from.Basis.Inverse();
        // Where the line of sight through a spot of the window crosses the eye's near plane, in the eye's own axes.
        Vector2 OnNear(Vector2 spot)
        {
            Vector3 way = back * eye.ProjectRayNormal(spot);
            return new Vector2(way.X, way.Y) * (eye.Near / Mathf.Max(-way.Z, 1e-6f));
        }
        Vector2 middle = OnNear(at);
        float high = OnNear(at + new Vector2(0f, reach)).DistanceTo(OnNear(at - new Vector2(0f, reach)));
        loupe.GlobalTransform = from;
        loupe.SetFrustum(Mathf.Max(high, 1e-9f), middle, eye.Near, eye.Far);
    }
}
