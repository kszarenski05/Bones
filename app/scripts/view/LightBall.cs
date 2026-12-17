// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.View;

/// <summary>
/// Shows where the light comes from, and moves it. Directions are as the
/// viewer sees them: x to the right, y up, z toward the viewer.
///
/// In the globe's and the view cube's look a small ball is drawn lit exactly
/// as the model is, with a sun mark at the spot the light shines from, and a
/// slim slider under it for how bright the light is. Dragging on the ball
/// moves the light: the middle of the ball is light from where the viewer
/// stands, the rim is light from the side. Dragging on past the rim carries
/// the light round behind the model; the mark then comes back in from the
/// rim, drawn hollow.
///
/// In the clean rings' look it is a dial in lines: a ring for where the
/// light comes from round the model as the viewer sees it, an arc beside it
/// for how high it stands off the view (from the side at 0 degrees to where
/// the viewer stands at 90; below the arc's line it is behind the model, the
/// marks then hollow), and the same in words.
/// </summary>
public partial class LightBall : Control
{
    /// <summary>The person moved the light: where it now comes from.</summary>
    public event Action<Vector3>? Moved;
    /// <summary>The person asked for the light to be put back where it starts.</summary>
    public event Action? ResetWanted;
    /// <summary>The person turned the wheel over the ball: +1 for brighter, -1 for dimmer.</summary>
    public event Action<int>? LevelStep;
    /// <summary>The person slid the brightness: the level wanted, 1 being as the light starts.</summary>
    public event Action<float>? LevelWanted;

    private const float Radius = 38f;
    private const int TextureSize = 96;
    private const float Margin = 8f;
    /// <summary>The slider under the lit ball: how far under the ball its line lies, how far under it its words, and how far along it the light as it starts sits.</summary>
    private const float SliderUnder = 16f, WordsUnder = 38f, SliderAsStarted = 0.65f;
    /// <summary>The dial: the room between its ring and its arc, and how far under the ring its words lie.</summary>
    private const float ArcGap = 30f, DialWordsUnder = 24f;
    /// <summary>The size of its words.</summary>
    private const int WordsSize = 11;

    // The colours of page P1's drawings.
    private static readonly Color Sun = new("#F0C674"), Ink = new("#101215"), Line = new("#454C55"), Track = new("#2B3037"), Knob = new("#E7E4DD"),
        Quiet = new("#A2A8B0"), Lit = new("#F2EFE6"), Unlit = new("#25282D");

    private BallLook _look = BallLook.Globe;
    private Vector3 _direction = new Vector3(0.5f, 0.5f, 0.7f).Normalized();
    /// <summary>Where round the model the light was last, kept while it shines straight from the viewer or from straight behind, where there is no telling.</summary>
    private float _heading = Mathf.Pi * 0.25f;
    private ImageTexture? _ball;
    private StyleBoxFlat? _plate;

    private enum Held { Nothing, Ball, Slider, Heading, Height }
    private Held _held = Held.Nothing;

    /// <summary>Which of the three looks it is drawn in.</summary>
    public BallLook Look
    {
        get => _look;
        set
        {
            if (_look == value) return;
            _look = value;
            _held = Held.Nothing;
            ShowLook();
        }
    }

    /// <summary>The brightest the slider goes, 1 being as the light starts.</summary>
    public float LevelMost { get; set; } = 3f;

    /// <summary>Where the light comes from, as a unit vector in the viewer's directions.</summary>
    public Vector3 Direction
    {
        get => _direction;
        set
        {
            if (value.LengthSquared() < 1e-8f) return;
            _direction = value.Normalized();
            if (new Vector2(_direction.X, _direction.Y).LengthSquared() > 1e-6f) _heading = Mathf.Atan2(_direction.Y, _direction.X);
            _ball = null;
            QueueRedraw();
        }
    }

    private float _level = 1f;

    /// <summary>How bright the light is, 1 being as it starts. The ball is shaded to match.</summary>
    public float Level
    {
        get => _level;
        set
        {
            _level = Mathf.Max(0f, value);
            _ball = null;
            QueueRedraw();
        }
    }

    /// <summary>True when the light is behind the model, shining toward the viewer.</summary>
    public bool IsBehind => _direction.Z < 0f;
    /// <summary>The middle of the lit ball; in the clean rings' look, of the dial's ring.</summary>
    public Vector2 BallCentre => _look == BallLook.CleanRings
        ? new Vector2((Size.X - DialWidth) * 0.5f + Margin + Radius, Margin + Radius)
        : new Vector2(Size.X * 0.5f, Margin + Radius);
    public float BallRadius => Radius;

    private const float DialWidth = Margin * 2f + Radius * 3f + ArcGap;
    /// <summary>The longest the dial's words get: the control is made wide enough for them.</summary>
    private const string WidestWords = "lower right · 87° behind · 300 %";

    public LightBall()
    {
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ShowLook();
    }

    /// <summary>Its size and its tooltip, for the look it is drawn in.</summary>
    private void ShowLook()
    {
        CustomMinimumSize = _look == BallLook.CleanRings
            ? new Vector2(Mathf.Max(DialWidth, Mathf.Ceil(Bones.Ui.Look.Regular.GetStringSize(WidestWords, HorizontalAlignment.Left, -1, WordsSize).X) + 16f), Margin + Radius * 2f + DialWordsUnder + 10f)
            : new Vector2(Radius * 2f + Margin * 2f, Margin + Radius * 2f + WordsUnder + 10f);
        TooltipText = Bones.Ui.Tips.Text(_look == BallLook.CleanRings
            ? "Where the light comes from. Drag round the ring to carry the light round the model as you see it. Drag on the arc beside it to set how high the light stands off the view: "
                + "from the side at 0°, from where you look at 90°, and below the arc's line it is behind the model (the marks are then hollow). "
                + "Double-click to put it back. Holding Alt and dragging on the model moves it too. The wheel, or − and + below, make the light dimmer or brighter."
            : "Where the light comes from. Drag the sun mark to move the light: the middle is light from where you look, "
                + "the rim is light from the side, and dragging on past the rim carries it round behind the model (the mark is then hollow). "
                + "Double-click to put it back. Holding Alt and dragging on the model does the same. The slider below, or the wheel, makes the light dimmer or brighter.");
        _ball = null;
        UpdateMinimumSize();
        QueueRedraw();
    }

    // ---- The lit ball: a spot on it and the light's direction ---------------------------------

    /// <summary>
    /// The light direction for a spot on the widget, given as an offset from
    /// the ball's centre measured in ball radii (y down, as on screen).
    /// </summary>
    public static Vector3 DirectionAt(Vector2 offsetInRadii)
    {
        float distance = offsetInRadii.Length();
        if (distance < 1e-6f) return Vector3.Back;
        Vector2 along = offsetInRadii / distance;
        if (distance <= 1f)
            return new Vector3(offsetInRadii.X, -offsetInRadii.Y, Mathf.Sqrt(Mathf.Max(0f, 1f - distance * distance)));
        // Past the rim: the same way round, onto the far side of the ball.
        float back = Mathf.Max(0f, 2f - distance);
        return new Vector3(along.X * back, -along.Y * back, -Mathf.Sqrt(Mathf.Max(0f, 1f - back * back))).Normalized();
    }

    /// <summary>Where the sun mark sits for a light direction, as an offset from the ball's centre in ball radii.</summary>
    public static Vector2 SpotOf(Vector3 direction) => new(direction.X, -direction.Y);

    /// <summary>The widget position (in its own coordinates) that sets a given light direction on the lit ball.</summary>
    public Vector2 PositionFor(Vector3 direction)
    {
        direction = direction.Normalized();
        Vector2 spot = SpotOf(direction);
        if (direction.Z >= 0f) return BallCentre + spot * Radius;
        float inward = spot.Length();
        Vector2 along = inward > 1e-6f ? spot / inward : Vector2.Right;
        return BallCentre + along * (2f - inward) * Radius;
    }

    /// <summary>Move the light as a press or drag at this spot of the lit ball would.</summary>
    public void DragTo(Vector2 position)
    {
        Direction = DirectionAt((position - BallCentre) / Radius);
        Moved?.Invoke(_direction);
    }

    // ---- The slider: how bright ----------------------------------------------------------------

    /// <summary>
    /// The level at a place along the slider, 0 at its left end and 1 at its
    /// right: the light as it starts sits where page P1 draws it, about two
    /// thirds along, so the usual range has the most room; past it the line
    /// runs on to the brightest.
    /// </summary>
    public float LevelAt(float along)
    {
        along = Mathf.Clamp(along, 0f, 1f);
        return along <= SliderAsStarted ? along / SliderAsStarted : 1f + (along - SliderAsStarted) / (1f - SliderAsStarted) * (LevelMost - 1f);
    }

    /// <summary>How far along the slider a level sits, from 0 to 1.</summary>
    public float AlongOf(float level)
    {
        level = Mathf.Clamp(level, 0f, LevelMost);
        return level <= 1f || LevelMost <= 1f ? level * SliderAsStarted : SliderAsStarted + (level - 1f) / (LevelMost - 1f) * (1f - SliderAsStarted);
    }

    private float SliderY => BallCentre.Y + Radius + SliderUnder;

    /// <summary>Where on the widget the slider's knob sits for a level.</summary>
    public Vector2 SliderSpot(float level) => new(BallCentre.X - Radius + AlongOf(level) * Radius * 2f, SliderY);

    /// <summary>Slide the brightness as a press or drag at this spot of the slider would: to the nearest twentieth.</summary>
    public void SlideTo(Vector2 position)
    {
        float level = Mathf.Round(LevelAt((position.X - (BallCentre.X - Radius)) / (Radius * 2f)) * 20f) / 20f;
        if (!Mathf.IsEqualApprox(level, _level)) LevelWanted?.Invoke(level);
    }

    // ---- The dial: where round the model, and how high ----------------------------------------

    /// <summary>How high the light stands off the view, in radians: 0 from the side, a quarter turn from where the viewer stands, below 0 behind the model.</summary>
    public float Height => Mathf.Asin(Mathf.Clamp(_direction.Z, -1f, 1f));

    /// <summary>Where round the model the light comes from as the viewer sees it, in radians: 0 from the right, a quarter turn from above.</summary>
    public float Heading => _heading;

    private static Vector3 FromDial(float heading, float height) =>
        new(Mathf.Cos(height) * Mathf.Cos(heading), Mathf.Cos(height) * Mathf.Sin(heading), Mathf.Sin(height));

    private Vector2 ArcCentre => BallCentre + new Vector2(Radius + ArcGap, 0f);

    /// <summary>Where on the dial's ring a heading sits.</summary>
    public Vector2 HeadingSpot(float heading) => BallCentre + new Vector2(Mathf.Cos(heading), -Mathf.Sin(heading)) * Radius;

    /// <summary>Where on the dial's arc a height sits; a light behind the model sits where the same height in front would.</summary>
    public Vector2 HeightSpot(float height) => ArcCentre + new Vector2(Mathf.Cos(height), -Mathf.Sin(Mathf.Abs(height))) * Radius;

    /// <summary>Carry the light round the model, keeping how high it stands: a press or drag at this spot of the dial's ring.</summary>
    public void HeadingTo(Vector2 position)
    {
        Vector2 from = position - BallCentre;
        if (from.LengthSquared() < 1f) return;
        float height = Height;
        _heading = Mathf.Atan2(-from.Y, from.X);
        Direction = FromDial(_heading, height);
        Moved?.Invoke(_direction);
    }

    /// <summary>Set how high the light stands, keeping where round the model it is: a press or drag at this spot beside the dial's arc. Below the arc's line the light is behind the model.</summary>
    public void HeightTo(Vector2 position)
    {
        Vector2 from = position - ArcCentre;
        float height = from.X <= 0f ? (from.Y <= 0f ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f) : Mathf.Atan2(-from.Y, from.X);
        float heading = _heading;
        Direction = FromDial(heading, Mathf.Clamp(height, -Mathf.Pi * 0.5f, Mathf.Pi * 0.5f));
        _heading = heading;
        Moved?.Invoke(_direction);
    }

    private static readonly string[] Headings = { "right", "upper right", "above", "upper left", "left", "lower left", "below", "lower right" };

    /// <summary>Where the light comes from and how bright it is, in words, as the dial says it: "upper left · 40° up · 100 %".</summary>
    public string Words
    {
        get
        {
            int degrees = Mathf.RoundToInt(Mathf.RadToDeg(Height));
            string where = degrees >= 88 ? "from where you look"
                : degrees <= -88 ? "from straight behind"
                : $"{Headings[Mathf.PosMod(Mathf.RoundToInt(_heading / (Mathf.Pi * 0.25f)), 8)]} · {Mathf.Abs(degrees)}° {(degrees < 0 ? "behind" : "up")}";
            return $"{where} · {LevelWords}";
        }
    }

    /// <summary>How bright the light is, in words: "100 %".</summary>
    public string LevelWords => $"{Mathf.RoundToInt(_level * 100f)} %";

    // ---- The pointer ---------------------------------------------------------------------------

    /// <summary>What a press at a spot takes hold of, in the look it is drawn in.</summary>
    private Held HeldAt(Vector2 position)
    {
        if (_look == BallLook.CleanRings)
        {
            if (position.DistanceTo(BallCentre) <= Radius + Margin) return Held.Heading;
            Vector2 from = position - ArcCentre;
            return from.X >= -Margin && from.X <= Radius + Margin && from.Y >= -Radius - Margin && from.Y <= Radius * 0.7f ? Held.Height : Held.Nothing;
        }
        return Mathf.Abs(position.Y - SliderY) <= 10f && position.Y > BallCentre.Y + Radius + 4f ? Held.Slider : Held.Ball;
    }

    private void HoldAt(Vector2 position)
    {
        switch (_held)
        {
            case Held.Ball: DragTo(position); break;
            case Held.Slider: SlideTo(position); break;
            case Held.Heading: HeadingTo(position); break;
            case Held.Height: HeightTo(position); break;
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                if (press.DoubleClick)
                {
                    _held = Held.Nothing;
                    ResetWanted?.Invoke();
                }
                else
                {
                    _held = HeldAt(press.Position);
                    HoldAt(press.Position);
                }
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                LevelStep?.Invoke(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                _held = Held.Nothing;
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _held != Held.Nothing:
                HoldAt(motion.Position);
                AcceptEvent();
                break;
        }
    }

    // ---- Drawing -------------------------------------------------------------------------------

    /// <summary>The ball as the light falls on it: lit where the model's main light would light it, dark where it would not.</summary>
    private ImageTexture Shade()
    {
        Image image = Image.CreateEmpty(TextureSize, TextureSize, false, Image.Format.Rgba8);
        float half = TextureSize * 0.5f;
        for (int y = 0; y < TextureSize; y++)
            for (int x = 0; x < TextureSize; x++)
            {
                float u = (x + 0.5f - half) / half, v = (y + 0.5f - half) / half;
                float d2 = u * u + v * v;
                if (d2 > 1f)
                {
                    image.SetPixel(x, y, Colors.Transparent);
                    continue;
                }
                Vector3 normal = new(u, -v, Mathf.Sqrt(1f - d2));
                Color colour = Unlit.Lerp(Lit, Mathf.Min(1f, _level * Mathf.Max(0f, normal.Dot(_direction))));
                // A soft edge, so the ball is round and not stepped.
                colour.A = Mathf.Clamp((1f - Mathf.Sqrt(d2)) * half, 0f, 1f);
                image.SetPixel(x, y, colour);
            }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>A dark plate behind words and thin lines, which lie over the model view: they read whatever the backdrop.</summary>
    private void DrawPlate(Rect2 where)
    {
        if (_plate == null)
        {
            _plate = new StyleBoxFlat { BgColor = new Color(Bones.Ui.Look.ViewDark, 0.72f) };
            _plate.SetCornerRadiusAll(6);
        }
        DrawStyleBox(_plate, where);
    }

    /// <summary>Words set with their middle at a spot.</summary>
    private void DrawWords(Vector2 middle, string words)
    {
        Font font = Bones.Ui.Look.Regular;
        float width = font.GetStringSize(words, HorizontalAlignment.Left, -1, WordsSize).X;
        DrawString(font, middle + new Vector2(-width * 0.5f, (font.GetAscent(WordsSize) - font.GetDescent(WordsSize)) * 0.5f), words, HorizontalAlignment.Left, -1, WordsSize, Quiet);
    }

    /// <summary>The sun mark: filled where the light is in front, hollow where it has gone behind.</summary>
    private void DrawSun(Vector2 spot, float radius, bool rays)
    {
        for (int ray = 0; rays && ray < 8; ray++)
        {
            Vector2 way = Vector2.Right.Rotated(ray * Mathf.Tau / 8f);
            DrawLine(spot + way * (radius + 3f), spot + way * (radius + 6.5f), new Color(Ink, 0.6f), 3.2f, true);
            DrawLine(spot + way * (radius + 3f), spot + way * (radius + 6.5f), Sun, 1.4f, true);
        }
        if (IsBehind)
        {
            DrawArc(spot, radius - 1.5f, 0f, Mathf.Tau, 24, Ink, 4.5f, true);
            DrawArc(spot, radius - 1.5f, 0f, Mathf.Tau, 24, Sun, 2f, true);
        }
        else
        {
            DrawCircle(spot, radius, Sun);
            DrawArc(spot, radius, 0f, Mathf.Tau, 24, Ink, 1.5f, true);
        }
    }

    public override void _Draw()
    {
        if (_look == BallLook.CleanRings) DrawDial();
        else DrawLitBall();
    }

    /// <summary>The globe's and the view cube's look: the lit ball with the sun on it, and the slim slider.</summary>
    private void DrawLitBall()
    {
        _ball ??= Shade();
        Vector2 centre = BallCentre;
        DrawTextureRect(_ball, new Rect2(centre - new Vector2(Radius, Radius), new Vector2(Radius * 2f, Radius * 2f)), false);
        DrawArc(centre, Radius, 0f, Mathf.Tau, 64, Line, 1f, true);

        // The sun, and a dashed line to it from the middle.
        Vector2 spot = centre + SpotOf(_direction) * Radius;
        if (spot.DistanceTo(centre) > 9f) DrawDashedLine(centre, spot, new Color(Sun, IsBehind ? 0.55f : 1f), 1.2f, 3f, true, true);
        DrawSun(spot, 7f, rays: true);

        // The slider: its line, filled as far as the knob, and how bright in words.
        float y = SliderY, left = centre.X - Radius, right = centre.X + Radius, knob = SliderSpot(_level).X;
        DrawPlate(new Rect2(left - 8f, y - 10f, Radius * 2f + 16f, WordsUnder - SliderUnder + 20f));
        DrawLine(new Vector2(left, y), new Vector2(right, y), Track, 4f, true);
        if (knob > left + 0.5f) DrawLine(new Vector2(left, y), new Vector2(knob, y), Sun, 4f, true);
        DrawCircle(new Vector2(knob, y), 6f, Knob);
        DrawArc(new Vector2(knob, y), 6f, 0f, Mathf.Tau, 24, Ink, 1.2f, true);
        DrawWords(new Vector2(centre.X, centre.Y + Radius + WordsUnder - 4f), LevelWords);
    }

    /// <summary>The clean rings' look: a ring for where the light comes from, an arc for how high, and the same in words.</summary>
    private void DrawDial()
    {
        Vector2 centre = BallCentre, arc = ArcCentre;
        DrawPlate(new Rect2(Vector2.Zero, Size));

        // The ring, ticked every twelfth of a turn, with the sun on it where the light comes from.
        DrawArc(centre, Radius, 0f, Mathf.Tau, 64, Line, 2f, true);
        for (int i = 0; i < 12; i++)
        {
            Vector2 way = Vector2.Right.Rotated(Mathf.Tau * i / 12f);
            bool longer = i % 6 == 0;
            DrawLine(centre + way * (Radius - (longer ? 7f : 4f)), centre + way * Radius, Line, longer ? 1.6f : 1f, true);
        }
        // The line stops at the edge of a hollow mark.
        Vector2 sun = HeadingSpot(_heading);
        DrawLine(centre, IsBehind ? sun - (sun - centre).Normalized() * 7f : sun, Sun, 1.4f, true);
        DrawSun(sun, 7f, rays: false);

        // The arc: how high the light stands off the view, from the side at its foot to where the viewer stands at its top.
        DrawArc(arc, Radius, -Mathf.Pi * 0.5f, 0f, 24, Line, 2f, true);
        DrawLine(arc, arc + new Vector2(Radius, 0f), Line, 1f, true);
        DrawSun(HeightSpot(Height), 5f, rays: false);

        DrawWords(new Vector2(centre.X - Radius + (Radius * 3f + ArcGap) * 0.5f, centre.Y + Radius + DialWordsUnder - 4f), Words);
    }
}
