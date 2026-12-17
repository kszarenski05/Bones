// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Bones.Core.Study;
using Godot;

namespace Bones;

/// <summary>
/// Rock (L-40; page S4, D-255): a slow turn a little to each side and back,
/// about the screen's upright, so that the bone's depth shows on a flat
/// screen. Off until it is chosen: by hand at any time from the model's
/// menu › View, beside Spin; or by itself while learning (and after an
/// answer), as Study settings say. It starts when the view has been still
/// for two seconds and stops the moment the view is touched. Never while a
/// question is open, a view is held, or a bone is being put in position;
/// nor while something is being placed or painted on the bone.
/// </summary>
public partial class Main
{
    /// <summary>Rock chosen by hand (the model's menu › View). Off as Bones starts, and not kept between runs.</summary>
    private bool _rockOn;
    private readonly Rocking _rocking = new();
    /// <summary>The view as Rock last left it: any other change is the person's, or another tool's.</summary>
    private (Quaternion Turn, float Distance, Vector3 Centre)? _rockSeen;
    /// <summary>For tests: the pointer counts as held on the view.</summary>
    private bool _rockHeldOverride;

    /// <summary>True while the bone is rocking.</summary>
    private bool Rocking => _rocking.Going;

    /// <summary>Rock by hand, on or off. Rock and Spin are two ways of turning the bone by itself: one at a time.</summary>
    private void SetRock(bool on)
    {
        if (_rockOn == on) return;
        _rockOn = on;
        if (on)
        {
            if (_spinButton.ButtonPressed) _spinButton.ButtonPressed = false;
            // Chosen by hand it begins at once; after a touch it waits for the view to be still.
            _rocking.StartNow();
        }
        RefreshStateLine();
    }

    /// <summary>Learn this bone or a tour is on: when Study settings' "While I learn" rocks the bone, and a name is said by itself at each step.</summary>
    private bool LearningNow => LearnOn || TourOn;

    /// <summary>Rock by itself, as Study settings say: while learning, and (if chosen) while an answer is shown.</summary>
    private bool RockByItself => _studyFile.Settings.Rock switch
    {
        RockWhen.Learning => LearningNow,
        RockWhen.LearningAndAnswers => LearningNow || _session is { IsOver: false, Answered: true, MarksAsItGoes: true },
        _ => false,
    };

    /// <summary>
    /// When the bone must not rock: no scan; Spin; a question open, a view
    /// held, a bone being put in position (before and after its answer: it
    /// is turned to its place); something being placed, painted or dragged.
    /// </summary>
    private bool RockBarred =>
        _subject == null || _spinButton.ButtonPressed
        || (_session != null && (StudyHidesScan || _sessionWaitsForScan || _session.Current is { Kind: QuestionKind.OrientBone }))
        || _sessionBuilding != null
        || _modelPanel.IsPicking || _modelPanel.IsPainting || PickingThreePoints || _zoomBoxWanted || _labels.IsDragging;

    private bool RockWanted => !RockBarred && (_rockOn || RockByItself);

    /// <summary>A button held on the view: the person has hold of the bone.</summary>
    private bool ViewHeld()
    {
        if (_rockHeldOverride) return true;
        if (!Input.IsMouseButtonPressed(MouseButton.Left) && !Input.IsMouseButtonPressed(MouseButton.Middle) && !Input.IsMouseButtonPressed(MouseButton.Right)) return false;
        return _viewArea.GetGlobalRect().HasPoint(GetViewport().GetMousePosition());
    }

    /// <summary>Each frame: rock the bone a little when it is wanted and the view is left alone.</summary>
    private void PollRock(double delta)
    {
        // Spin started while Rock is on takes its place.
        if (_rockOn && _spinButton.ButtonPressed) SetRock(false);
        (Quaternion, float, Vector3) now = (_rig.Orientation, _rig.Distance, _rig.ViewCentre);
        bool touched = (_rockSeen is { } last && !last.Equals(now)) || _rig.IsMoving || ViewHeld();
        double turn = _rocking.Step(delta, RockWanted, touched, _studyFile.Settings.RockDegrees);
        if (turn != 0.0) _rig.SpinAcross(Vector2.Right, Mathf.DegToRad((float)turn));
        _rockSeen = (_rig.Orientation, _rig.Distance, _rig.ViewCentre);
    }

    /// <summary>Put the view back where the rock began, at once: before the view is kept (on the way out, in a bookmark or a picture).</summary>
    private void RockPutBack()
    {
        double back = _rocking.PutBack();
        if (back != 0.0) _rig.SpinAcross(Vector2.Right, Mathf.DegToRad((float)back));
        _rockSeen = (_rig.Orientation, _rig.Distance, _rig.ViewCentre);
    }
}
