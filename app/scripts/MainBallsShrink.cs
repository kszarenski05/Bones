// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Linq;
using Godot;

namespace Bones;

/// <summary>
/// The gyro ball and the light, small until pointed at (
/// 2026-12-10): in the view's corner they are drawn at a fraction of their
/// size, so that they take little of the model's room, and grow to their full
/// size while the pointer is over the corner, or while one of them is being
/// dragged. Nothing about them changes but their size: every part of them
/// answers as before, wherever it is drawn. Preferences › Window has the
/// switch (on as Bones starts).
/// </summary>
public partial class Main
{
    /// <summary>How small the two are drawn while the pointer is elsewhere: this share of their full size.</summary>
    private const float BallsSmall = 0.4f;
    /// <summary>How long the pointer is away before they shrink again, in seconds; and how fast they grow and shrink (shares of full size a second).</summary>
    private const double BallsLinger = 0.35;
    private const float BallsSpeed = 6f;

    /// <summary>Small until pointed at (as Bones starts), or always at full size.</summary>
    private bool _ballsShrink = true;
    /// <summary>A test run and a picture run keep them at full size, unless a test asks for the shrinking itself.</summary>
    private bool _ballsShrinkHere = LayoutIsKept && !OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--picture=") || a.StartsWith("--sheet="));
    private Control _ballsHolder = null!;
    private float _ballsScale = 1f;
    private double _ballsAwayFor;
    private bool _ballsHeld, _ballsPassing, _ballsPressedBefore;
    /// <summary>Where the pointer is taken to be, for tests; null in the app.</summary>
    private Vector2? _ballsPointerOverride;

    /// <summary>Put the row of the two balls in a holder that takes only the room they are drawn in.</summary>
    private Control HoldBalls(Control balls)
    {
        _ballsHolder = new Control { Name = "BallsHolder", MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        _ballsHolder.AddChild(balls);
        return _ballsHolder;
    }

    private void SetBallsShrink(bool shrink)
    {
        _ballsShrink = shrink;
        if (!_layoutLoading) SaveLayout();
    }

    /// <summary>Each frame: whether the pointer is over the corner, and the two balls' size brought toward what that asks.</summary>
    private void PollBalls(double delta)
    {
        if (_ballsHolder == null || _ballsRow == null) return;
        _ballsHolder.Visible = _ballsRow.Visible;
        if (!_ballsRow.Visible) return;
        bool shrinking = _ballsShrink && _ballsShrinkHere;
        float want = 1f;
        if (shrinking)
        {
            Vector2 pointer = _ballsPointerOverride ?? GetViewport().GetMousePosition();
            bool pressed = _ballsPointerOverride == null && (Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right));
            bool large = _ballsScale > BallsSmall + 0.01f;
            // Over the balls; and, once they are large, over anything else in the corner, so that nothing moves away from under the pointer.
            bool over = _ballsHolder.GetGlobalRect().Grow(8f).HasPoint(pointer)
                || (large && _ballsHolder.GetParent() is Control corner && corner.GetGlobalRect().Grow(8f).HasPoint(pointer));
            if (!pressed) _ballsHeld = _ballsPassing = false;
            else if (!_ballsPressedBefore)
            {
                // A drag begun on them keeps them large wherever the pointer goes; one begun elsewhere (turning the model) does not grow them as it passes.
                _ballsHeld = over;
                _ballsPassing = !over;
            }
            _ballsPressedBefore = pressed;
            bool wanted = _ballsHeld || (over && !_ballsPassing);
            if (wanted) _ballsAwayFor = 0;
            else _ballsAwayFor += delta;
            want = wanted || (large && _ballsAwayFor < BallsLinger) ? 1f : BallsSmall;
        }
        float scale = Mathf.MoveToward(_ballsScale, want, (float)delta * BallsSpeed);
        Vector2 full = _ballsRow.GetCombinedMinimumSize();
        Vector2 room = (full * scale).Ceil();
        if (scale == _ballsScale && _ballsHolder.CustomMinimumSize == room && _ballsRow.Size == full && _ballsRow.Scale.X == scale) return;
        _ballsScale = scale;
        _ballsHolder.CustomMinimumSize = room;
        _ballsRow.Position = Vector2.Zero;
        _ballsRow.Size = full;
        _ballsRow.Scale = new Vector2(scale, scale);
    }
}
