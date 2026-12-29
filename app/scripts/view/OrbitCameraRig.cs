// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.View;

/// <summary>
/// A camera that circles a pivot point with free "trackball" rotation.
/// Rotation is always applied around the camera's own axes, so there is no
/// pole to get stuck on and every angle of the subject is reachable.
/// </summary>
public partial class OrbitCameraRig : Node3D
{
    /// <summary>Radians of rotation per pixel of drag.</summary>
    public float OrbitSpeed { get; set; } = 0.0065f;

    /// <summary>How quickly the view settles after a change. Higher is snappier.</summary>
    public float Smoothing { get; set; } = 14f;

    public Camera3D Camera { get; private set; } = null!;

    public Vector3 Pivot => _pivot;
    public float Distance => _distance;

    /// <summary>
    /// A parallel (orthographic) view: nothing gets smaller with distance, so
    /// shapes and sizes compare honestly across the whole picture. Switching
    /// keeps the framing: what is at the centre of the view stays the same size.
    /// </summary>
    public bool Parallel
    {
        get => _parallel;
        set
        {
            _parallel = value;
            if (Camera != null) Apply();
        }
    }
    private bool _parallel;

    /// <summary>How much of the model, in its own units, one pixel covers at the centre of the view.</summary>
    public float UnitsPerPixel(float viewportHeight) =>
        2f * _distance * Mathf.Tan(Mathf.DegToRad(Camera.Fov * 0.5f)) / Mathf.Max(viewportHeight, 1f);

    /// <summary>
    /// Where the open part of the view sits in the window, for a view whose
    /// scan is seen in part of the window only (the left half of side by
    /// side, Stage 9): the turning point is drawn in that part's middle
    /// rather than the window's, and the scan is framed to fit that part.
    /// Its middle's offset from the window's middle, in heights of the
    /// window (right and down positive), and how much narrower it is than
    /// the window is high (1 when it is not).
    /// </summary>
    public void SetArea(Vector2 middleOffset, float fitFactor)
    {
        _area = new Vector2(-middleOffset.X, middleOffset.Y);
        _areaFit = Mathf.Max(fitFactor, 1f);
        _homeDistance = _homeDistanceWhole * _areaFit;
        Apply();
    }

    /// <summary>The whole window is the view's again.</summary>
    public void ClearArea() => SetArea(Vector2.Zero, 1f);

    /// <summary>The open part's offset, as <see cref="SetArea"/> was given it (zero for the whole window).</summary>
    public Vector2 AreaOffset => new(-_area.X, _area.Y);

    /// <summary>How far back the eye stands to frame the scan in the whole window: the home distance before any area narrows it.</summary>
    public float HomeDistanceWhole => _homeDistanceWhole;

    /// <summary>Put the eye at a distance at once (a view kept at another's scale follows it frame by frame).</summary>
    public void SetDistance(float distance)
    {
        _distance = Mathf.Clamp(distance, _minDistance, _maxDistance);
        _distanceGoal = _distance;
        if (Camera != null) Apply();
    }

    /// <summary>Bring the whole model into view, turned as it is.</summary>
    public void Fit()
    {
        _pivotGoal = _homePivot;
        _offsetGoal = Vector2.Zero;
        _distanceGoal = _homeDistance;
    }

    private Quaternion _orientation = Quaternion.Identity;
    private Quaternion _orientationGoal = Quaternion.Identity;
    private bool _easingOrientation;

    private Vector3 _pivot;
    private Vector3 _pivotGoal;
    /// <summary>
    /// Where the turning point sits on the screen, away from its centre: the
    /// eye's sideways and upward offset from it, in heights of the view at the
    /// turning point's distance, so that zooming does not move the bone on
    /// the screen. Sliding the view changes only this; turning never does,
    /// so the bone turns in place wherever it sits (D-169).
    /// </summary>
    private Vector2 _offset;
    private Vector2 _offsetGoal;
    private float _distance = 3f;
    private float _distanceGoal = 3f;

    private float _minDistance = 0.05f;
    private float _maxDistance = 100f;
    private float _subjectRadius = 1f;

    private Quaternion _homeOrientation = Quaternion.Identity;
    private Vector3 _homePivot;
    private float _homeDistance = 3f, _homeDistanceWhole = 3f;
    /// <summary>The open part of the view: its middle's offset from the window's, in heights of the window (the eye's way: left and up positive); and how much farther back the eye stands to fit it.</summary>
    private Vector2 _area;
    private float _areaFit = 1f;

    public override void _Ready()
    {
        Camera = new Camera3D { Name = "Camera", Fov = 35f, Current = true };
        AddChild(Camera);
        Apply();
    }

    /// <summary>Fit the subject in view and remember this as the home view.</summary>
    public void Frame(Aabb bounds)
    {
        _subjectRadius = Mathf.Max(bounds.Size.Length() * 0.5f, 0.0001f);
        _homePivot = bounds.GetCenter();
        _homeDistanceWhole = _subjectRadius / Mathf.Sin(Mathf.DegToRad(Camera.Fov * 0.5f)) * 1.1f;
        _homeDistance = _homeDistanceWhole * _areaFit;
        _homeOrientation = Quaternion.Identity;
        _minDistance = _subjectRadius * 0.02f;
        _maxDistance = _subjectRadius * 25f;
        ResetView(snap: true);
    }

    /// <summary>The view is as it started, or on its way there: its turning, its zoom and the middle of the scan at the middle of the view.</summary>
    public bool IsAtHome => IsCentred && TurnsAboutTheMiddle && Mathf.Abs(_distanceGoal / Mathf.Max(_homeDistance, 1e-6f) - 1f) < 0.01f
        && Mathf.Abs(OrientationGoal.Normalized().Dot(_homeOrientation.Normalized())) > 0.99996f;

    public void ResetView(bool snap = false)
    {
        _pivotGoal = _homePivot;
        _offsetGoal = Vector2.Zero;
        _distanceGoal = _homeDistance;
        _orientationGoal = _homeOrientation;
        _easingOrientation = true;
        if (snap)
        {
            _pivot = _pivotGoal;
            _offset = _offsetGoal;
            _distance = _distanceGoal;
            _orientation = _orientationGoal;
            _easingOrientation = false;
            Apply();
        }
    }

    public void OrbitBy(Vector2 pixels)
    {
        _easingOrientation = false;
        Quaternion yaw = new(Vector3.Up, -pixels.X * OrbitSpeed);
        Quaternion pitch = new(Vector3.Right, -pixels.Y * OrbitSpeed);
        _orientation = (_orientation * yaw * pitch).Normalized();
    }

    /// <summary>
    /// Turn the model as a steady drag across the screen would: its front
    /// moving the way given (right and down positive), about the turning
    /// point, by an angle. Spin uses it for any direction (R-02).
    /// </summary>
    public void SpinAcross(Vector2 way, float radians)
    {
        if (way.LengthSquared() < 1e-12f) return;
        _easingOrientation = false;
        Vector2 unit = way.Normalized();
        Vector3 axis = (Vector3.Up * -unit.X + Vector3.Right * -unit.Y).Normalized();
        _orientation = (_orientation * new Quaternion(axis, radians)).Normalized();
    }

    /// <summary>Turn the model about a line through the turning point along a way in the world (one of the scan's own axes), by an angle.</summary>
    public void TurnAboutWorldAxis(Vector3 axis, float radians)
    {
        if (axis.LengthSquared() < 1e-12f) return;
        _easingOrientation = false;
        _orientation = (new Quaternion(axis.Normalized(), -radians) * _orientation).Normalized();
    }

    public void RollBy(float radians)
    {
        _easingOrientation = false;
        _orientation = (_orientation * new Quaternion(Vector3.Back, radians)).Normalized();
    }

    /// <summary>Slide the view: the bone moves on the screen with the pointer. The turning point stays on the bone, so it goes on turning in place where it now sits.</summary>
    public void PanBy(Vector2 pixels)
    {
        float viewportHeight = Mathf.Max(GetViewport().GetVisibleRect().Size.Y, 1f);
        Vector2 shift = new Vector2(-pixels.X, pixels.Y) / viewportHeight;
        _offsetGoal += shift;
        _offset += shift;
    }

    /// <summary>True while the turning point sits in the centre of the screen (the view has not been slid).</summary>
    public bool IsCentred => _offsetGoal.LengthSquared() < 1e-10f;

    /// <summary>The height of the view, in the world, at the turning point's distance.</summary>
    private float ViewHeight(float distance) => 2f * distance * Mathf.Tan(Mathf.DegToRad(Camera.Fov * 0.5f));

    /// <summary>The point in the centre of the screen, at the turning point's depth: where the eye looks.</summary>
    public Vector3 ViewCentre => _pivot + new Basis(_orientation) * new Vector3(_offset.X, _offset.Y, 0f) * ViewHeight(_distance);

    /// <summary>
    /// Centre the scan (the F key): its middle comes back to the centre of
    /// the screen and is the turning point again, the zoom and the way it is
    /// turned kept.
    /// </summary>
    public void CentreTheScan()
    {
        _pivotGoal = _homePivot;
        _offsetGoal = Vector2.Zero;
    }

    public void ZoomBy(float factor)
    {
        _distanceGoal = Mathf.Clamp(_distanceGoal * factor, _minDistance, _maxDistance);
    }

    /// <summary>
    /// Close in on a spot until a part of the view fills it: the spot comes
    /// to the middle, and what lay at its depth across <paramref name="share"/>
    /// of the view (0 to 1) then lies across all of it. The view turns about
    /// the spot from then on.
    /// </summary>
    public void ZoomTo(Vector3 spot, float share)
    {
        // In perspective, sizes on the screen go by how far the spot is from the eye along the line of sight, not by how far the old centre was.
        float depth = _parallel ? _distance : _distance + (_pivot - spot).Dot(new Basis(_orientation).Z);
        _pivotGoal = spot;
        _offsetGoal = Vector2.Zero;
        _distanceGoal = Mathf.Clamp(Mathf.Max(depth, _minDistance) * Mathf.Clamp(share, 0.001f, 1f), _minDistance, _maxDistance);
    }

    /// <summary>The nearest the eye may come to the centre of the view.</summary>
    public float NearestDistance => _minDistance;

    /// <summary>True while the view turns about the middle of the model, as it starts, and not about a spot chosen on it.</summary>
    public bool TurnsAboutTheMiddle => _pivotGoal.DistanceTo(_homePivot) <= _subjectRadius * 0.001f;

    /// <summary>Turn about the middle of the model again, in the centre of the screen, keeping the zoom and the way it is turned.</summary>
    public void TurnAboutTheMiddle() => CentreTheScan();

    /// <summary>Turn back to the starting view, keeping the zoom and the point the view is centred on.</summary>
    public void ResetOrientation()
    {
        _orientationGoal = _homeOrientation;
        _easingOrientation = true;
    }

    /// <summary>The view the model starts in.</summary>
    public Basis HomeBasis => new(_homeOrientation);

    /// <summary>Glide the pivot to a point in the world, usually a spot on the surface: the view centres on it and turns about it until told otherwise.</summary>
    public void SetPivot(Vector3 worldPoint)
    {
        _pivotGoal = worldPoint;
        _offsetGoal = Vector2.Zero;
    }

    /// <summary>
    /// Turn the view, gliding, so that the model is seen from a given side
    /// ("from" points from the model to the eye), keeping the screen's
    /// upright as near as it can and the turning point where it is.
    /// </summary>
    public void FaceFrom(Vector3 from)
    {
        if (from.LengthSquared() < 1e-12f) return;
        Vector3 way = from.Normalized();
        Vector3 up = new Basis(_easingOrientation ? _orientationGoal : _orientation).Y;
        if (Mathf.Abs(up.Dot(way)) > 0.98f) up = new Basis(_easingOrientation ? _orientationGoal : _orientation).Z;
        _orientationGoal = new Quaternion(Basis.LookingAt(-way, up)).Normalized();
        _easingOrientation = true;
    }

    /// <summary>The view's orientation, for keeping and coming back to.</summary>
    public Quaternion Orientation => _orientation;

    /// <summary>
    /// Turn the view to an orientation at once, with no gliding: a view
    /// panel that turns with the main view follows it frame by frame
    /// (P1, D-221). The eye is placed straight away.
    /// </summary>
    public void TurnTo(Quaternion orientation)
    {
        _orientation = orientation.Normalized();
        _orientationGoal = _orientation;
        _easingOrientation = false;
        if (Camera != null) Apply();
    }

    /// <summary>Go to a view kept earlier: which way the model is turned, how far the eye is, and the point in the middle.</summary>
    public void GoTo(Quaternion orientation, float distance, Vector3 pivot, bool snap = false)
    {
        _orientationGoal = orientation.Normalized();
        _distanceGoal = Mathf.Clamp(distance, _minDistance, _maxDistance);
        _pivotGoal = pivot;
        _offsetGoal = Vector2.Zero;
        _easingOrientation = true;
        if (!snap) return;
        _offset = _offsetGoal;
        _orientation = _orientationGoal;
        _distance = _distanceGoal;
        _pivot = _pivotGoal;
        _easingOrientation = false;
        Apply();
    }

    /// <summary>True while the view is still gliding toward where it was last sent.</summary>
    public bool IsMoving =>
        _easingOrientation
        || _pivot.DistanceTo(_pivotGoal) > _subjectRadius * 0.0005f
        || _offset.DistanceTo(_offsetGoal) > 0.0001f
        || Mathf.Abs(_distance - _distanceGoal) > _distanceGoal * 0.0005f;

    /// <summary>The camera's current axes: x to the right of the screen, y up it, z toward the viewer.</summary>
    public Basis ViewBasis => new(_orientation);

    /// <summary>
    /// Turn the view by set angles, gliding there: yaw about the screen's
    /// upright, pitch about its horizontal, roll about the line of sight.
    /// </summary>
    public void TurnBy(float yaw, float pitch, float roll)
    {
        Quaternion start = _easingOrientation ? _orientationGoal : _orientation;
        Quaternion turn = new Quaternion(Vector3.Up, yaw) * new Quaternion(Vector3.Right, pitch) * new Quaternion(Vector3.Back, roll);
        _orientationGoal = (start * turn).Normalized();
        _easingOrientation = true;
    }

    /// <summary>
    /// Turn the model half a turn, gliding, over a way given on the screen
    /// (right and down positive), as pulling it right across would: from a
    /// side it turns sideways, from the top or the bottom it turns over.
    /// </summary>
    public void FlipAcross(Vector2 way)
    {
        if (way.LengthSquared() < 1e-12f) return;
        Vector2 unit = way.Normalized();
        Vector3 axis = (Vector3.Up * -unit.X + Vector3.Right * -unit.Y).Normalized();
        Quaternion start = _easingOrientation ? _orientationGoal : _orientation;
        _orientationGoal = (start * new Quaternion(axis, Mathf.Pi)).Normalized();
        _easingOrientation = true;
    }

    /// <summary>Make a given side the view that Reset returns to. "from" points from the pivot to the camera.</summary>
    public void SetHome(Vector3 from, Vector3 up, bool goThere)
    {
        _homeOrientation = new Quaternion(Basis.LookingAt(-from, up));
        if (goThere) ResetView(snap: true);
    }

    /// <summary>Look at the pivot from a given side. "from" points from the pivot to the camera.</summary>
    public void LookFrom(Vector3 from, Vector3 up)
    {
        _orientationGoal = new Quaternion(Basis.LookingAt(-from, up));
        _easingOrientation = true;
    }

    /// <summary>Roll the view it is gliding to (or the view as it is) about the line of sight.</summary>
    public void RollGoalBy(float radians)
    {
        Quaternion start = _easingOrientation ? _orientationGoal : _orientation;
        _orientationGoal = (start * new Quaternion(Vector3.Back, radians)).Normalized();
        _easingOrientation = true;
    }

    /// <summary>Where the view is going (or is, once it has settled): how it is turned, how far the eye is, and the point it turns about.</summary>
    public Quaternion OrientationGoal => _easingOrientation ? _orientationGoal : _orientation;
    public float DistanceGoal => _distanceGoal;
    public Vector3 PivotGoal => _pivotGoal;
    /// <summary>Half the diagonal of the model's bounds, as framed.</summary>
    public float SubjectRadius => _subjectRadius;

    /// <summary>
    /// Look at a spot from a side ("from" points from the spot to the eye),
    /// with so much of the model, in the world's units, across the height
    /// of the view; the view turns about the spot.
    /// </summary>
    public void ShowSpot(Vector3 spot, Vector3 from, Vector3 up, float across, bool snap)
    {
        float distance = across / (2f * Mathf.Tan(Mathf.DegToRad(Camera.Fov * 0.5f)));
        GoTo(new Quaternion(Basis.LookingAt(-from, up)), distance, spot, snap);
    }

    /// <summary>
    /// Keep the view on a spot and no further off than a distance, whatever
    /// asked otherwise (a close view that must stay close): the spot stays
    /// in the middle; turning and coming closer are left alone.
    /// </summary>
    public void KeepWithin(Vector3 spot, float farthest)
    {
        _pivotGoal = _pivot = spot;
        _offsetGoal = _offset = Vector2.Zero;
        if (_distanceGoal > farthest) _distanceGoal = farthest;
        if (_distance > farthest) _distance = farthest;
    }

    public override void _Process(double delta)
    {
        float blend = 1f - Mathf.Exp(-(float)delta * Smoothing);
        _pivot = _pivot.Lerp(_pivotGoal, blend);
        _offset = _offset.Lerp(_offsetGoal, blend);
        _distance = Mathf.Lerp(_distance, _distanceGoal, blend);
        if (_easingOrientation)
        {
            _orientation = _orientation.Slerp(_orientationGoal, blend).Normalized();
            if (_orientation.AngleTo(_orientationGoal) < 0.0005f)
            {
                _orientation = _orientationGoal;
                _easingOrientation = false;
            }
        }
        Apply();
    }

    private void Apply()
    {
        Basis basis = new(_orientation);
        if (_parallel)
        {
            // The eye stands well back, so that zooming in never cuts into the model; the zoom is the height of what is seen.
            float back = Mathf.Max(_distance, _subjectRadius * 3f);
            Camera.Projection = Camera3D.ProjectionType.Orthogonal;
            Camera.Size = 2f * _distance * Mathf.Tan(Mathf.DegToRad(Camera.Fov * 0.5f));
            Camera.Transform = new Transform3D(basis, _pivot + basis * new Vector3((_offset.X + _area.X) * Camera.Size, (_offset.Y + _area.Y) * Camera.Size, back));
            Camera.Near = Mathf.Max(_subjectRadius * 0.01f, 0.0001f);
            Camera.Far = back + _subjectRadius * 6f;
            return;
        }
        if (Camera.Projection != Camera3D.ProjectionType.Perspective) Camera.Projection = Camera3D.ProjectionType.Perspective;
        float high = ViewHeight(_distance);
        Camera.Transform = new Transform3D(basis, _pivot + basis * new Vector3((_offset.X + _area.X) * high, (_offset.Y + _area.Y) * high, _distance));
        // Keep the near plane close enough that the surface never clips at close zoom.
        Camera.Near = Mathf.Max(_distance * 0.02f, _subjectRadius * 0.0002f);
        Camera.Far = _distance + _subjectRadius * 6f;
    }
}
