// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// A section laid through three spots picked on the bone, such as three
/// landmarks: the plane through them, the cut face turned toward the viewer.
/// The spots are picked as the points of a polygon are, one click each; a
/// click on a point feature's mark takes the feature's exact place. Once
/// laid, the plane is a section like any other: it can be moved, tilted,
/// flipped, made a slab or a box, kept as a feature and saved as an outline.
/// The spots themselves are not kept: the outline passes through them.
/// </summary>
public partial class Main
{
    private const int SectionThreePoints = 10038, SectionHereThreePoints = 10039;

    /// <summary>The spots picked so far for a plane through three points, in the model's coordinates; none while no such plane is being picked.</summary>
    private List<Vector3>? _threePoints;
    /// <summary>Why the last spot clicked was not taken: said on the view until the next click.</summary>
    private string _threePointsTold = "";

    private bool PickingThreePoints => _threePoints != null;

    /// <summary>How near a point feature's mark a click must be to take the feature's place, in pixels.</summary>
    private const float ThreePointsMarkReach = 12f;

    /// <summary>Begin picking the three spots. A spot already chosen (from a right-click on the bone, in the model's coordinates) is the first.</summary>
    private void StartThreePoints(Vector3? first = null)
    {
        if (_subject == null) return;
        // One thing at a time takes the clicks on the model.
        if (_modelPanel.IsPicking) _modelPanel.CancelPicking();
        if (_modelPanel.IsPainting) _modelPanel.StopPainting();
        if (_zoomBoxWanted) SetZoomBox(false);
        _threePoints = new List<Vector3>();
        _threePointsTold = "";
        if (first is { } spot) _threePoints.Add(spot);
        // The cut is worked out from the scan's surface: have it read while the spots are picked.
        EnsureCutter();
        ThreePointsChanged();
    }

    /// <summary>Stop picking without laying a plane. Any section already on is left as it was.</summary>
    private void CancelThreePoints()
    {
        if (_threePoints == null) return;
        _threePoints = null;
        _threePointsTold = "";
        ThreePointsChanged();
    }

    /// <summary>Take back the last spot picked; with none left, picking goes on from the first.</summary>
    private void UndoThreePoint()
    {
        if (_threePoints is not { Count: > 0 } points) return;
        points.RemoveAt(points.Count - 1);
        _threePointsTold = "";
        ThreePointsChanged();
    }

    private void ThreePointsChanged()
    {
        DrawAnnotations();
        RefreshToolHint();
        RefreshDisplayMenus();
    }

    /// <summary>A click (or tap) on the view while the spots are being picked.</summary>
    private void ThreePointsTap(Vector2 screenPosition)
    {
        if (_threePoints == null) return;
        Vector3? spot = PointMarkAt(screenPosition);
        if (spot == null && TryPickSurface(screenPosition, out Vector3 onBone, out _)) spot = onBone;
        if (spot is { } picked) AddThreePoint(picked);
    }

    /// <summary>The place of a point feature whose mark is under a spot of the view (in the model's coordinates), or none.</summary>
    private Vector3? PointMarkAt(Vector2 screenPosition)
    {
        string id = _annotationLayer.FeatureNear(screenPosition, Eye, ThreePointsMarkReach);
        if (id.Length == 0 || id == "draft") return null;
        Annotation? feature = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == id);
        if (feature is not { Kind: AnnotationKind.Point, Shown: true } || feature.Start.Length != 3) return null;
        // A mark in the part a section leaves undrawn is not on show.
        if (_section != null && _section.CutsAway(feature.Start[0], feature.Start[1], feature.Start[2])) return null;
        return new Vector3((float)feature.Start[0], (float)feature.Start[1], (float)feature.Start[2]);
    }

    /// <summary>
    /// Take a spot (in the model's coordinates). The third lays the plane
    /// through all three; a spot that would not settle a plane is refused,
    /// and the view says why.
    /// </summary>
    private void AddThreePoint(Vector3 spot)
    {
        if (_threePoints == null || _subject == null) return;
        // The scan's size in its own units: a hair of it is the same spot.
        float size = Mathf.Max(_subjectRadius / ModelToWorld, 1e-9f);
        if (_threePoints.Any(p => p.DistanceTo(spot) <= size * 1e-4f))
        {
            _threePointsTold = "That spot is picked already: pick another.";
            RefreshToolHint();
            return;
        }
        if (_threePoints.Count < 2)
        {
            _threePoints.Add(spot);
            _threePointsTold = "";
            ThreePointsChanged();
            return;
        }
        Vector3 viewer = TowardViewerInModel();
        SectionPlane? plane = SectionPlane.Through(Numbers(_threePoints[0]), Numbers(_threePoints[1]), Numbers(spot),
            new double[] { viewer.X, viewer.Y, viewer.Z }, out string problem);
        if (plane == null)
        {
            _threePointsTold = problem == SectionPlane.OnOneLine
                ? "Those three spots lie almost on one line, so they do not settle a plane: pick the third further from the line through the first two."
                : "That spot is picked already: pick another.";
            RefreshToolHint();
            return;
        }
        _threePoints = null;
        _threePointsTold = "";
        SetSection(plane);
        DrawAnnotations();
        RefreshToolHint();
    }

    private static double[] Numbers(Vector3 v) => new double[] { v.X, v.Y, v.Z };

    /// <summary>The spots picked so far, drawn as a distance is while it is picked (marks joined by a line), with no figures.</summary>
    private Annotation? ThreePointsDraft => _threePoints is not { Count: > 0 } points ? null : new Annotation
    {
        Id = "draft",
        Kind = AnnotationKind.Distance,
        Colour = "#ffe066",
        Figures = false,
        Start = Numbers(points[0]),
        Stop = Numbers(points[^1]),
        Path = points.Select(Numbers).ToList(),
    };

    /// <summary>What the view says while the spots are picked.</summary>
    private string ThreePointsHint()
    {
        if (_threePoints is not { } points) return "";
        string ask = points.Count switch
        {
            0 => "Slice through three points: click the first of three spots on the bone. A click on a point feature's mark takes its exact place.",
            1 => "Slice through three points: click the second spot.",
            _ => "Slice through three points: click the third spot, and the plane is laid through all three.",
        };
        string told = _threePointsTold.Length > 0 ? _threePointsTold + " " : "";
        return told + ask + (points.Count > 0 ? " Backspace takes back a spot;" : "") + " Escape cancels.";
    }

    /// <summary>The line for it on the Display menu's Section part (through the middle) or under "Section through here" on the model's menu, on the bone (starting at that spot).</summary>
    private void AddThreePointsItem(PopupMenu menu, bool here)
    {
        int id = here ? SectionHereThreePoints : SectionThreePoints;
        if (here) menu.AddItem("Through three points, starting here", id);
        else
        {
            menu.AddRadioCheckItem("Through three points…", id);
            menu.SetItemChecked(menu.GetItemIndex(id), _section?.Kind == SectionKind.ThreePoints);
        }
        int at = menu.GetItemIndex(id);
        menu.SetItemTooltip(at, Bones.Ui.Tips.Text(here
            ? "This spot is the first of three; click the other two on the bone, and the plane is laid through all three"
            : "Lay the plane through three spots you click on the bone, such as three landmarks: a click on a point feature's mark takes its exact place. The cut face is turned toward you"));
        menu.SetItemDisabled(at, _subject == null);
    }

    private bool ThreePointsChosen(int id)
    {
        switch (id)
        {
            case SectionThreePoints:
                StartThreePoints();
                return true;
            case SectionHereThreePoints:
                StartThreePoints(_menuPoint is { } spot && _subject != null ? _subject.GlobalTransform.AffineInverse() * spot : null);
                return true;
        }
        return false;
    }

    /// <summary>Keys while the spots are picked: Escape stops, Backspace takes back the last spot. True when the key was one of these.</summary>
    private bool ThreePointsKey(InputEventKey key)
    {
        if (_threePoints == null) return false;
        switch (key.Keycode)
        {
            case Key.Escape: CancelThreePoints(); return true;
            case Key.Backspace: UndoThreePoint(); return true;
        }
        return false;
    }
}
