// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Godot;

namespace Bones.View;

/// <summary>
/// Turns raw mouse, touch and keyboard events into view intents.
/// Nothing else in the app reads raw input for the 3D view: the camera rig and
/// the selection code only ever hear these intents, so every device behaves
/// the same way.
/// </summary>
public partial class ViewInput : Node
{
    /// <summary>Rotate the view. Value is a drag distance in screen pixels.</summary>
    public event Action<Vector2>? Orbit;

    /// <summary>Slide the view. Value is a drag distance in screen pixels.</summary>
    public event Action<Vector2>? Pan;

    /// <summary>Change distance. Below 1 moves closer, above 1 moves away.</summary>
    public event Action<float>? Zoom;

    /// <summary>Spin the view around the line of sight. Value is in radians.</summary>
    public event Action<float>? Roll;

    /// <summary>A click or tap that was not a drag. Value is the screen position.</summary>
    public event Action<Vector2>? Tap;

    /// <summary>A double-click or double-tap. Value is the screen position.</summary>
    public event Action<Vector2>? DoubleTap;
    /// <summary>The F key: bring the scan's middle back to the centre of the screen and turn about it.</summary>
    public event Action? CentreWanted;

    /// <summary>Return to the starting view.</summary>
    public event Action? ResetView;

    /// <summary>
    /// Whether the keys move the view: the arrows, + and −, Q and E, Home and
    /// F. True for the main view; a view panel's own input leaves the keys
    /// to the main view, so that one key never moves every view at once.
    /// </summary>
    public bool UsesKeys { get; set; } = true;
    /// <summary>The Left and Right arrows are taken for stepping (Learn this bone): they do not turn the model meanwhile.</summary>
    public bool SideArrowsStep { get; set; }

    private const float MouseTapSlop = 6f;
    private const float TouchTapSlop = 14f;
    private const float WheelStep = 1.12f;
    private const float KeyOrbitSpeed = 500f;   // pixels per second
    private const float KeyRollSpeed = 1.6f;    // radians per second
    private const float KeyZoomPerSecond = 2.2f;
    private const float CtrlRollPerPixel = 0.008f;

    /// <summary>
    /// While set, dragging with the left button or with one finger paints
    /// instead of turning the view: each position is reported through
    /// <see cref="Paint"/>. The middle button, or two fingers, then turn the view.
    /// </summary>
    public bool PaintMode { get; set; }
    /// <summary>
    /// While set together with <see cref="PaintMode"/>, a brush is in hand (the
    /// user, 2026-12-11): dragging with the right button takes paint off
    /// (reported through <see cref="Paint"/> with its flag set, as with Shift),
    /// and Ctrl with the wheel changes the brush's size (<see cref="BrushSize"/>).
    /// A right-click then opens no menu and a right-drag does not slide the view.
    /// </summary>
    public bool HasBrush { get; set; }
    /// <summary>Ctrl and the wheel, with a brush in hand: the brush is to be this many times its size (above 1 larger, below 1 smaller).</summary>
    public event Action<float>? BrushSize;
    /// <summary>How much one notch of the wheel changes the brush.</summary>
    public const float BrushStep = 1.15f;
    private bool _erasing;
    /// <summary>The brush is at this spot of the window; the flag says whether Shift is held.</summary>
    public event Action<Vector2, bool>? Paint;
    public event Action? PaintEnd;
    /// <summary>The right button was clicked without dragging.</summary>
    public event Action<Vector2>? RightTap;
    /// <summary>The pointer moved over the open view: where to with no button held, or null while one is held (a drag) or a finger is used.</summary>
    public event Action<Vector2?>? Hover;
    /// <summary>Move the light: a drag with Alt held. Value is a drag distance in screen pixels.</summary>
    public event Action<Vector2>? LightDrag;

    /// <summary>
    /// While set, a drag with the left button or with one finger draws a box
    /// on the view instead of turning it. The right and middle buttons, the
    /// wheel and two fingers still move the view. The mode is set and
    /// cleared from outside; Escape asks for it to be cleared.
    /// </summary>
    public bool BoxMode
    {
        get => _boxMode;
        set
        {
            if (_boxMode == value) return;
            _boxMode = value;
            if (!value) DropBox();
        }
    }
    /// <summary>The box as dragged so far, in the window's coordinates; null when none is being dragged.</summary>
    public event Action<Rect2?>? BoxChanged;
    /// <summary>A box was dragged and let go.</summary>
    public event Action<Rect2>? BoxDrawn;
    /// <summary>Escape was pressed while a box was wanted.</summary>
    public event Action? BoxCancelled;
    /// <summary>A box smaller than this either way is a slip of the hand, not a box.</summary>
    public const float SmallestBox = 8f;

    private bool _boxMode, _boxing;
    private Vector2 _boxFrom;

    private bool _painting, _rightDown;
    private float _rightTravel;
    private bool _leftDown;
    private float _mouseTravel;
    private bool _suppressMouseTap;

    private readonly Dictionary<int, Vector2> _touches = new();
    /// <summary>How long one still finger is held before it counts as a long press, which opens the menu a right-click opens (M13).</summary>
    public const ulong LongPressMs = 600;
    private ulong _touchDownMs;
    private bool _longPressArmed;
    private float _touchTravel;
    private bool _touchWasMulti;
    private bool _suppressTouchTap;
    /// <summary>A finger went down with the brush in hand; its first dab waits to see whether a second finger follows.</summary>
    private bool _touchPaintPending;
    private bool _touchPainting;
    private Vector2 _touchPaintAt;

    public override void _Input(InputEvent e)
    {
        if (!_boxMode) return;
        // Escape leaves the box before anything else hears it: a feature being placed at the same time stays as it is.
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            BoxCancelled?.Invoke();
            GetViewport().SetInputAsHandled();
            return;
        }
        // A box once begun is followed wherever the pointer goes: over the buttons, balls and names that lie on the
        // view too, which would otherwise keep the pointer's movement to themselves. (A box is begun only by a press
        // on the open view; a finger's box needs none of this, since nothing on the view takes a finger's drag.)
        if (!_boxing || e is not InputEventMouse mouse || mouse.Device == InputEvent.DeviceIdEmulation) return;
        switch (e)
        {
            case InputEventMouseMotion motion:
                if ((motion.ButtonMask & MouseButtonMask.Left) != 0) BoxChanged?.Invoke(BoxBetween(_boxFrom, motion.Position));
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } up:
                EndBox(up.Position);
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    private static Rect2 BoxBetween(Vector2 a, Vector2 b) => new Rect2(a, Vector2.Zero).Expand(b);

    private void DropBox()
    {
        if (!_boxing) return;
        _boxing = false;
        BoxChanged?.Invoke(null);
    }

    private void EndBox(Vector2 at)
    {
        if (!_boxing) return;
        Rect2 box = BoxBetween(_boxFrom, at);
        DropBox();
        if (box.Size.X >= SmallestBox && box.Size.Y >= SmallestBox) BoxDrawn?.Invoke(box);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // A press on the 3D view takes keyboard focus away from lists and buttons,
        // so the arrow keys go back to turning the view.
        if (e is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true })
            GetViewport().GuiReleaseFocus();

        switch (e)
        {
            case InputEventScreenTouch touch:
                OnTouch(touch);
                break;
            case InputEventScreenDrag drag:
                OnTouchDrag(drag);
                break;
            case InputEventMouse mouse when mouse.Device == InputEvent.DeviceIdEmulation:
                // Godot also sends a pretend mouse event for every touch so that
                // buttons work. The touch events above already cover the view.
                break;
            case InputEventMouseButton button:
                OnMouseButton(button);
                break;
            case InputEventMouseMotion motion:
                OnMouseMotion(motion);
                break;
            case InputEventMagnifyGesture magnify when magnify.Factor > 0f:
                Zoom?.Invoke(1f / magnify.Factor);
                break;
            case InputEventKey { Pressed: true, Echo: false } key when UsesKeys:
                OnKeyPressed(key);
                break;
        }
    }

    /// <summary>
    /// A long press: one finger held still on the view for LongPressMs
    /// opens what a right-click there opens (the model's menu, or a
    /// feature's own). The finger's lifting is then not a tap. Not while
    /// painting or drawing a box. True when it fired.
    /// </summary>
    public bool CheckLongPress(ulong nowMs)
    {
        if (!_longPressArmed || _touches.Count != 1 || _touchWasMulti || PaintMode || _boxing || _touchTravel > TouchTapSlop || nowMs - _touchDownMs < LongPressMs) return false;
        _longPressArmed = false;
        _suppressTouchTap = true;
        foreach (Vector2 at in _touches.Values) RightTap?.Invoke(at);
        return true;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        CheckLongPress(Time.GetTicksMsec());

        // While a list or other control has keyboard focus, the keys belong to it; a view panel leaves them to the main view.
        if (!UsesKeys || GetViewport().GuiGetFocusOwner() != null) return;

        Vector2 arrows = Vector2.Zero;
        // While the Left and Right arrows step through something (Learn this bone), they do not turn the model.
        if (!SideArrowsStep && Input.IsKeyPressed(Key.Left)) arrows.X -= 1f;
        if (!SideArrowsStep && Input.IsKeyPressed(Key.Right)) arrows.X += 1f;
        if (Input.IsKeyPressed(Key.Up)) arrows.Y -= 1f;
        if (Input.IsKeyPressed(Key.Down)) arrows.Y += 1f;
        if (arrows != Vector2.Zero)
        {
            Vector2 amount = arrows * KeyOrbitSpeed * dt;
            if (Input.IsKeyPressed(Key.Shift)) Pan?.Invoke(amount);
            else Orbit?.Invoke(amount);
        }

        bool closer = Input.IsKeyPressed(Key.Equal) || Input.IsKeyPressed(Key.Plus) || Input.IsKeyPressed(Key.KpAdd);
        bool farther = Input.IsKeyPressed(Key.Minus) || Input.IsKeyPressed(Key.KpSubtract);
        if (closer != farther)
        {
            float factor = Mathf.Pow(KeyZoomPerSecond, dt);
            Zoom?.Invoke(closer ? 1f / factor : factor);
        }

        float roll = 0f;
        if (Input.IsKeyPressed(Key.Q)) roll -= 1f;
        if (Input.IsKeyPressed(Key.E)) roll += 1f;
        if (roll != 0f) Roll?.Invoke(roll * KeyRollSpeed * dt);
    }

    // ---- Mouse -----------------------------------------------------------

    /// <summary>Says whether a control lies outside the model view: a section at the side, with its lists and buttons. Set by the main screen.</summary>
    public System.Func<Control, bool>? IsOutsideTheView { get; set; }

    /// <summary>
    /// True when the pointer is over the model view: over the model
    /// itself, or over something drawn on the view (the balls, a feature's
    /// name, the help). False over a section at the side.
    /// </summary>
    public bool PointerIsOverTheView() => GetViewport().GuiGetHoveredControl() is not { } over || IsOutsideTheView?.Invoke(over) != true;

    private void OnMouseButton(InputEventMouseButton button)
    {
        switch (button.ButtonIndex)
        {
            // The wheel zooms only while the pointer is over the model view itself. Over a section at the side
            // (a list with nothing left to scroll, say) a turn of the wheel reaches here too, and must do nothing.
            case MouseButton.WheelUp when button.Pressed:
                if (!PointerIsOverTheView()) break;
                if (PaintMode && HasBrush && button.CtrlPressed) BrushSize?.Invoke(BrushStep);
                else Zoom?.Invoke(1f / WheelStep);
                break;
            case MouseButton.WheelDown when button.Pressed:
                if (!PointerIsOverTheView()) break;
                if (PaintMode && HasBrush && button.CtrlPressed) BrushSize?.Invoke(1f / BrushStep);
                else Zoom?.Invoke(WheelStep);
                break;
            // With a brush in hand the right button takes paint off, as the left puts it on.
            case MouseButton.Right when button.Pressed && PaintMode && HasBrush && !_painting && !_boxing:
                _erasing = true;
                Paint?.Invoke(button.Position, true);
                break;
            case MouseButton.Right when _erasing:
                _erasing = false;
                PaintEnd?.Invoke();
                break;
            case MouseButton.Left when button.Pressed && BoxMode:
                _boxing = true;
                _boxFrom = button.Position;
                BoxChanged?.Invoke(new Rect2(_boxFrom, Vector2.Zero));
                break;
            case MouseButton.Left when _boxing:
                EndBox(button.Position);
                break;
            case MouseButton.Left when button.Pressed && PaintMode:
                _painting = true;
                Paint?.Invoke(button.Position, button.ShiftPressed);
                break;
            case MouseButton.Left when _painting:
                _painting = false;
                PaintEnd?.Invoke();
                break;
            case MouseButton.Right when button.Pressed:
                _rightDown = true;
                _rightTravel = 0f;
                break;
            case MouseButton.Right:
                if (_rightDown && _rightTravel <= MouseTapSlop) RightTap?.Invoke(button.Position);
                _rightDown = false;
                break;
            case MouseButton.Left when button.Pressed:
                _leftDown = true;
                _mouseTravel = 0f;
                _suppressMouseTap = button.DoubleClick;
                if (button.DoubleClick) DoubleTap?.Invoke(button.Position);
                break;
            case MouseButton.Left:
                if (_leftDown && !_suppressMouseTap && _mouseTravel <= MouseTapSlop)
                    Tap?.Invoke(button.Position);
                _leftDown = false;
                break;
        }
    }

    private void OnMouseMotion(InputEventMouseMotion motion)
    {
        MouseButtonMask held = motion.ButtonMask;
        Hover?.Invoke(held == 0 ? motion.Position : null);
        if ((held & MouseButtonMask.Right) != 0) _rightTravel += motion.Relative.Length();
        if (_boxing)
        {
            if ((held & MouseButtonMask.Left) != 0) BoxChanged?.Invoke(BoxBetween(_boxFrom, motion.Position));
            return;
        }
        if (_erasing)
        {
            if ((held & MouseButtonMask.Right) != 0) Paint?.Invoke(motion.Position, true);
            return;
        }
        if (_painting)
        {
            if ((held & MouseButtonMask.Left) != 0) Paint?.Invoke(motion.Position, motion.ShiftPressed);
            return;
        }
        if (PaintMode && (held & MouseButtonMask.Middle) != 0)
        {
            Orbit?.Invoke(motion.Relative);
            return;
        }
        if ((held & MouseButtonMask.Left) != 0)
        {
            _mouseTravel += motion.Relative.Length();
            if (motion.AltPressed) LightDrag?.Invoke(motion.Relative);
            else if (motion.CtrlPressed) Roll?.Invoke(motion.Relative.X * CtrlRollPerPixel);
            else Orbit?.Invoke(motion.Relative);
        }
        else if ((held & (MouseButtonMask.Right | MouseButtonMask.Middle)) != 0)
        {
            Pan?.Invoke(motion.Relative);
        }
    }

    // ---- Touch -----------------------------------------------------------

    private void OnTouch(InputEventScreenTouch touch)
    {
        // A finger has no pointer to follow.
        Hover?.Invoke(null);
        if (touch.Pressed)
        {
            _touches[touch.Index] = touch.Position;
            if (_touches.Count == 1)
            {
                _touchTravel = 0f;
                _touchWasMulti = false;
                _suppressTouchTap = touch.DoubleTap;
                _touchDownMs = Time.GetTicksMsec();
                _longPressArmed = !touch.DoubleTap;
                if (BoxMode)
                {
                    // One finger with a box wanted draws the box.
                    _touchPaintPending = false;
                    _boxing = true;
                    _boxFrom = touch.Position;
                    BoxChanged?.Invoke(new Rect2(_boxFrom, Vector2.Zero));
                    return;
                }
                _touchPaintPending = PaintMode;
                _touchPaintAt = touch.Position;
                if (touch.DoubleTap && !PaintMode) DoubleTap?.Invoke(touch.Position);
            }
            else
            {
                // A second finger: the two of them move the view, and any stroke or box is over.
                _touchWasMulti = true;
                _longPressArmed = false;
                _touchPaintPending = false;
                EndTouchStroke();
                DropBox();
            }
            return;
        }

        bool wasOnlyFinger = _touches.Count == 1 && _touches.ContainsKey(touch.Index);
        _touches.Remove(touch.Index);
        _longPressArmed = false;
        if (wasOnlyFinger && _boxing)
        {
            EndBox(touch.Position);
            return;
        }
        if (wasOnlyFinger && (_touchPaintPending || _touchPainting))
        {
            // A touch that never moved is a single dab of the brush.
            if (_touchPaintPending && PaintMode)
            {
                _touchPainting = true;
                Paint?.Invoke(touch.Position, false);
            }
            _touchPaintPending = false;
            EndTouchStroke();
            return;
        }
        _touchPaintPending = false;
        if (wasOnlyFinger && !PaintMode && !_touchWasMulti && !_suppressTouchTap && _touchTravel <= TouchTapSlop)
            Tap?.Invoke(touch.Position);
    }

    private void EndTouchStroke()
    {
        if (!_touchPainting) return;
        _touchPainting = false;
        PaintEnd?.Invoke();
    }

    private void OnTouchDrag(InputEventScreenDrag drag)
    {
        if (!_touches.TryGetValue(drag.Index, out Vector2 previous)) return;
        Vector2 current = drag.Position;

        if (_touches.Count == 1 && _boxing)
        {
            BoxChanged?.Invoke(BoxBetween(_boxFrom, current));
            _touches[drag.Index] = current;
            return;
        }
        if (_touches.Count == 1 && PaintMode && !_touchWasMulti && (_touchPaintPending || _touchPainting))
        {
            // One finger with the brush in hand paints.
            if (_touchPaintPending)
            {
                _touchPaintPending = false;
                _touchPainting = true;
                Paint?.Invoke(_touchPaintAt, false);
            }
            Paint?.Invoke(current, false);
        }
        else if (_touches.Count == 1)
        {
            _touchTravel += drag.Relative.Length();
            Orbit?.Invoke(drag.Relative);
        }
        else if (_touches.Count == 2)
        {
            Vector2 other = current;
            foreach (KeyValuePair<int, Vector2> entry in _touches)
            {
                if (entry.Key != drag.Index) other = entry.Value;
            }

            // Two fingers do three things at once: their midpoint slides the view,
            // their spread zooms, and their twist rolls.
            // With the brush in hand one finger paints, so two fingers moving together turn the view instead.
            Vector2 together = ((current + other) - (previous + other)) * 0.5f;
            if (PaintMode) Orbit?.Invoke(together);
            else Pan?.Invoke(together);

            float previousSpread = previous.DistanceTo(other);
            float currentSpread = current.DistanceTo(other);
            if (previousSpread > 1f && currentSpread > 1f)
            {
                Zoom?.Invoke(previousSpread / currentSpread);
                float twist = Mathf.Wrap((current - other).Angle() - (previous - other).Angle(), -Mathf.Pi, Mathf.Pi);
                Roll?.Invoke(-twist);
            }
        }

        _touches[drag.Index] = current;
    }

    // ---- Keyboard --------------------------------------------------------

    private void OnKeyPressed(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.Home:
                ResetView?.Invoke();
                break;
            case Key.F:
                CentreWanted?.Invoke();
                break;
        }
    }
}
