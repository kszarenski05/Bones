// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Linq;
using Godot;

namespace Bones.View;

/// <summary>
/// How the turning ball and the light are drawn: the three looks of page P1,
/// chosen in Preferences, Window. They work the same in each; the view cube
/// adds its edges and corners.
/// </summary>
public enum BallLook
{
    /// <summary>A shaded sphere, its three circles turning with the scan, the ends as caps, a ticked ring.</summary>
    Globe,
    /// <summary>Lines only: the three lines through the middle, each end a labelled pill, a thin ticked ring.</summary>
    CleanRings,
    /// <summary>The scan's named sides as a cube, in a ring to roll it.</summary>
    ViewCube,
}

/// <summary>
/// The gyro ball: a small ball in the corner of the 3D view that shows which
/// way the model is facing and turns it.
///
/// Drag the ball to turn the model freely. Drag the ring around it to roll
/// the view; click the ring, or pull it across the ball, to flip the model
/// over. Press one of the six labelled ends to look straight at that side.
/// The ends carry the model's anatomical names once it has been set up;
/// until then they show the model's own x, y and z.
///
/// It is drawn in one of three looks (<see cref="BallLook"/>): a globe,
/// clean rings, or a view cube, whose faces are the six ends and whose
/// edges and corners look at the model from between them.
/// </summary>
public partial class ViewGizmo : Control
{
    /// <summary>Turn the view; the value is a drag in pixels, as for a drag on the model itself.</summary>
    public event Action<Vector2>? Orbit;
    /// <summary>Roll the view about the line of sight, in radians.</summary>
    public event Action<float>? Roll;
    /// <summary>Look straight at one of the six ends (its number, 0 to 5).</summary>
    public event Action<int>? Snap;
    /// <summary>A click on the ring: turn the model half a turn, over the way given on the screen (right and down positive).</summary>
    public event Action<Vector2>? Flip;
    /// <summary>
    /// A click on an edge or a corner of the view cube: look at the model
    /// from between its named sides. The first is the way from the model to
    /// the eye, the second the way that is to be up, both in the model's own
    /// directions.
    /// </summary>
    public event Action<Vector3, Vector3>? LookFrom;

    public const float Extent = 188f;
    private const float BallRadius = 62f;
    private const float RingRadius = 84f;
    private const float DragGain = 2.6f;
    /// <summary>Pulling the ring right across the ball (twice its radius) turns the model half a turn at the usual turning speed.</summary>
    private const float FlipGain = Mathf.Pi / (2f * BallRadius * 0.0065f);
    /// <summary>A press that travels no further than this is a click.</summary>
    private const float ClickTravel = 5f;
    /// <summary>Half the side of the view cube, in pixels.</summary>
    private const float CubeHalf = 34f;
    /// <summary>Where the strips of a cube's edges and corners begin, a face reaching from -1 to 1 across.</summary>
    private const float CubeStrip = 0.56f;

    /// <summary>The colour of each of the three lines through the model: front to back, top to bottom, side to side.</summary>
    public static readonly Color[] AxisColours =
    {
        new(0.93f, 0.45f, 0.47f),   // front and back
        new(0.42f, 0.70f, 0.96f),   // top and bottom
        new(0.56f, 0.80f, 0.47f),   // the two sides
    };

    // The colours of page P1's drawings.
    private static readonly Color Bezel = new("#2B3037"), BezelTick = new("#5A6068"), ThinRing = new("#3A4048"), ThinTick = new("#454C55"),
        Grip = new("#5BC0B5"), Ink = new("#101215"), PillFill = new("#1C1F24"), Disc = new("#16181C"),
        ThirdCircle = new("#8A929C"), FaceFront = new("#2E3A40"), FaceTop = new("#3A4A50"), FaceSide = new("#232A30"), FaceUnder = new("#1B2126");

    private BallLook _look = BallLook.Globe;
    private Basis _camera = Basis.Identity;
    private readonly Vector3[] _directions = { Vector3.Back, Vector3.Forward, Vector3.Up, Vector3.Down, Vector3.Right, Vector3.Left };
    private readonly string[] _labels = { "z", "-z", "y", "-y", "x", "-x" };
    private readonly string[] _names = { "z", "-z", "y", "-y", "x", "-x" };
    private bool _named;

    private enum Drag { None, Ball, Ring }
    private Drag _drag = Drag.None;
    private int _pressedEnd = -1;
    /// <summary>The edge or corner of the view cube pressed: the sum of the directions of the faces that meet there.</summary>
    private Vector3? _pressedPart;
    private float _travel;
    private Vector2 _last, _pressedAt;
    /// <summary>A press on the ring has turned the model: it is a drag, no longer a click.</summary>
    private bool _ringTurned;

    private enum Over { Nothing, End, Part, Ring }
    private Over _over = Over.Nothing;
    private int _overEnd = -1;
    private Vector3 _overPart;
    /// <summary>Where on the ring the pointer is, or where it is held: the ring lights there.</summary>
    private float _overAngle = -Mathf.Pi * 0.5f;

    /// <summary>The ball of the globe, shaded once.</summary>
    private ImageTexture? _globe;

    /// <summary>Which of the three looks it is drawn in.</summary>
    public BallLook Look
    {
        get => _look;
        set
        {
            if (_look == value) return;
            _look = value;
            _over = Over.Nothing;
            _drag = Drag.None;
            _pressedEnd = -1;
            _pressedPart = null;
            TooltipText = Bones.Ui.Tips.Text(WordsFor(value));
            QueueRedraw();
        }
    }

    /// <summary>What the control does, in the look it is drawn in.</summary>
    private static string WordsFor(BallLook look) => look == BallLook.ViewCube
        ? "Drag the cube to turn the model. Click a face to look at that side, or an edge or a corner to look from between them. Drag round the ring to roll the model; click the ring, or pull it across the cube, to flip the model over."
        : "Drag the ball to turn the model. Drag round the ring to roll it; click the ring, or pull it across the ball, to flip the model over. Press an end to look at that side.";

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Extent, Extent);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        TooltipText = Bones.Ui.Tips.Text(WordsFor(_look));
    }

    public override void _Notification(int what)
    {
        if (what != NotificationMouseExit || _over == Over.Nothing || _drag != Drag.None) return;
        _over = Over.Nothing;
        QueueRedraw();
    }

    /// <summary>
    /// Give the six ends their directions (in the model's coordinates) and
    /// names, in the order: front, back, top, bottom, and the two sides.
    /// </summary>
    public void SetEnds(Vector3[] directions, string[] labels, bool named)
    {
        for (int i = 0; i < 6; i++)
        {
            _directions[i] = directions[i];
            _labels[i] = Shorten(labels[i]);
            _names[i] = labels[i].Trim();
        }
        _named = named;
        QueueRedraw();
    }

    /// <summary>Tell the ball how the camera is turned, so it can show the same.</summary>
    public void SetCamera(Basis camera)
    {
        if (camera.IsEqualApprox(_camera)) return;
        _camera = camera;
        QueueRedraw();
    }

    /// <summary>A name short enough to fit on an end: "Ant" for Anterior, "Prox" for Proximal.</summary>
    public static string Shorten(string label)
    {
        label = label.Trim();
        return label.ToLowerInvariant() switch
        {
            "anterior" => "Ant", "posterior" => "Post", "superior" => "Sup", "inferior" => "Inf",
            "medial" => "Med", "lateral" => "Lat", "proximal" => "Prox", "distal" => "Dist",
            "palmar" => "Palm", "dorsal" => "Dors", "plantar" => "Plan", "facial" => "Fac",
            "lingual" => "Ling", "occlusal" => "Occ", "apical" => "Apic", "mesial" => "Mes",
            "right" => "R", "left" => "L",
            _ => label.Length <= 4 ? label : label[..4],
        };
    }

    // ---- Where things are ----------------------------------------------------------------

    private Vector2 Centre => Size * 0.5f;

    /// <summary>A way in the model as the eye sees it: x to the right, y up, z toward the viewer.</summary>
    private Vector3 InView(Vector3 direction) => _camera.Inverse() * direction;

    /// <summary>A way in the model as a step across the control, a pixel long for each unit that lies across the view.</summary>
    private Vector2 OnScreen(Vector3 direction)
    {
        Vector3 inView = InView(direction);
        return new Vector2(inView.X, -inView.Y);
    }

    /// <summary>How far from the middle an end is drawn when it lies across the view.</summary>
    private float EndReach => _look switch
    {
        BallLook.Globe => BallRadius * 0.95f,
        BallLook.CleanRings => BallRadius - 13f,
        _ => CubeHalf,
    };

    /// <summary>Where an end sits on the control, and how far toward the viewer it is (-1 to 1).</summary>
    private (Vector2 At, float Depth) Place(int end)
    {
        Vector3 inView = InView(_directions[end]);
        return (Centre + new Vector2(inView.X, -inView.Y) * EndReach, inView.Z);
    }

    /// <summary>Where one of the six ends is drawn on the control just now: its cap, its pill, or the middle of its face.</summary>
    public Vector2 PositionOfEnd(int end) => Place(end).At;

    /// <summary>The way one of the six ends points, in the model's directions.</summary>
    public Vector3 DirectionOfEnd(int end) => _directions[end];

    /// <summary>The middle of the ball, and a spot on its ring at a given angle.</summary>
    public Vector2 BallCentre => Centre;
    public Vector2 OnRing(float angle) => Centre + Vector2.Right.Rotated(angle) * RingRadius;

    /// <summary>True while the ring is lit: the pointer is on it, or it is held.</summary>
    public bool RingIsLit => _drag == Drag.Ring || (_drag == Drag.None && _over == Over.Ring);

    /// <summary>How far an end faces the viewer: 1 in front and on the rim, 0 once it is well behind the ball, with a short glide between so nothing jumps as it turns past the rim.</summary>
    private static float Facing(float depth) => Mathf.SmoothStep(-0.30f, -0.04f, depth);

    /// <summary>True for an end right behind the one opposite it, which covers it: it is left out, so its edge does not show round the near one.</summary>
    private bool Covered(int end) => Place(end).Depth < 0f && Place(end).At.DistanceTo(Place(end ^ 1).At) < 6f;

    /// <summary>The radius of a cap of the globe: larger the more it faces the viewer.</summary>
    private static float CapRadius(float depth) => Mathf.Lerp(12f, 15f, Facing(depth)) + 3f * Mathf.Max(0f, depth);

    /// <summary>The pill of an end in the clean rings' look.</summary>
    private Rect2 PillOf(int end)
    {
        float width = Mathf.Max(21f, 14f + Bones.Ui.Look.Strong.GetStringSize(_labels[end], HorizontalAlignment.Left, -1, 11).X);
        return new Rect2(Place(end).At - new Vector2(width * 0.5f, 10f), new Vector2(width, 20f));
    }

    /// <summary>The end under a position, nearest the viewer first, or -1. On the view cube, the face whose middle is under it.</summary>
    public int EndAt(Vector2 position)
    {
        if (_look == BallLook.ViewCube)
        {
            if (CubePartAt(position) is not { } part) return -1;
            for (int i = 0; i < 6; i++)
                if (part.DistanceTo(_directions[i]) < 0.01f) return i;
            return -1;
        }
        int best = -1;
        float bestDepth = float.MinValue;
        for (int i = 0; i < 6; i++)
        {
            (Vector2 at, float depth) = Place(i);
            bool under = _look == BallLook.CleanRings ? PillOf(i).Grow(3f).HasPoint(position) : at.DistanceTo(position) <= CapRadius(depth) + 3f;
            if (under && depth > bestDepth)
            {
                best = i;
                bestDepth = depth;
            }
        }
        return best;
    }

    /// <summary>A face of the view cube as it is read: the way to its right and the way that is up on it, in the model's directions.</summary>
    private (Vector3 Right, Vector3 Up) FaceAxes(int face)
    {
        // The four faces round the cube stand with the top up; the top and the bottom are read from the front.
        Vector3 up = face == 2 ? _directions[1] : face == 3 ? _directions[0] : _directions[2];
        return (up.Cross(_directions[face]).Normalized(), up);
    }

    /// <summary>A face of the view cube on the control: its middle, and half its width and half its height as steps across the control. False while it is turned away.</summary>
    private bool FaceOnScreen(int face, out Vector2 middle, out Vector2 right, out Vector2 up)
    {
        (Vector3 r, Vector3 u) = FaceAxes(face);
        middle = Centre + OnScreen(_directions[face]) * CubeHalf;
        right = OnScreen(r) * CubeHalf;
        up = OnScreen(u) * CubeHalf;
        return InView(_directions[face]).Z > 0.02f && Mathf.Abs(right.Cross(up)) > 1e-3f;
    }

    /// <summary>
    /// The place on the view cube under a position: a face, an edge or a
    /// corner, given as the sum of the directions of the faces that meet
    /// there (one for a face, two for an edge, three for a corner); null
    /// where the cube is not, or in another look.
    /// </summary>
    public Vector3? CubePartAt(Vector2 position)
    {
        if (_look != BallLook.ViewCube) return null;
        for (int face = 0; face < 6; face++)
        {
            if (!FaceOnScreen(face, out Vector2 middle, out Vector2 right, out Vector2 up)) continue;
            float area = right.Cross(up);
            Vector2 from = position - middle;
            float across = from.Cross(up) / area, along = right.Cross(from) / area;
            if (Mathf.Abs(across) > 1f || Mathf.Abs(along) > 1f) continue;
            (Vector3 r, Vector3 u) = FaceAxes(face);
            Vector3 part = _directions[face];
            if (Mathf.Abs(across) > CubeStrip) part += r * Mathf.Sign(across);
            if (Mathf.Abs(along) > CubeStrip) part += u * Mathf.Sign(along);
            return part;
        }
        return null;
    }

    /// <summary>The ends whose faces meet at a place on the view cube, the one most toward the viewer first.</summary>
    private int[] EndsOf(Vector3 part) =>
        Enumerable.Range(0, 6).Where(i => part.Dot(_directions[i]) > 0.5f).OrderByDescending(i => InView(_directions[i]).Z).ToArray();

    /// <summary>What a click on a place of the view cube does, in words.</summary>
    private string WordsFor(Vector3 part)
    {
        string[] sides = EndsOf(part).Select(i => _names[i].ToLowerInvariant()).ToArray();
        return sides.Length switch
        {
            0 => "",
            1 => $"Click to look at the {sides[0]} side",
            2 => $"Click to look from between the {sides[0]} and {sides[1]} sides",
            _ => $"Click to look from between the {sides[0]}, {sides[1]} and {sides[2]} sides",
        };
    }

    /// <summary>On the view cube the tooltip says which view a click there gives.</summary>
    public override string _GetTooltip(Vector2 atPosition)
    {
        if (CubePartAt(atPosition) is { } part && WordsFor(part) is { Length: > 0 } words)
            return Bones.Ui.Tips.Text(words + ". Drag the cube to turn the model");
        return TooltipText;
    }

    // ---- Drawing ---------------------------------------------------------------------------

    /// <summary>
    /// The colour an end is drawn in: that of its line through the model
    /// (front and back, top and bottom, the two sides), whether the ends
    /// carry the scan's anatomical names or, before it is set up, its own
    /// x, y and z.
    /// </summary>
    public Color ColourOfEnd(int end) => AxisColours[end / 2];

    /// <summary>True once the ends carry the scan's anatomical names; false while they show its own x, y and z.</summary>
    public bool EndsAreNamed => _named;

    private Color ColourOf(int end) => ColourOfEnd(end);

    public override void _Draw()
    {
        switch (_look)
        {
            case BallLook.CleanRings: DrawCleanRings(); break;
            case BallLook.ViewCube: DrawViewCube(); break;
            default: DrawGlobe(); break;
        }
    }

    /// <summary>The ticks of a ring, drawn inward from a radius: every sixth longer.</summary>
    private void DrawTicks(float radius, int count, Color colour)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 way = Vector2.Right.Rotated(Mathf.Tau * i / count);
            bool longer = i % 6 == 0;
            DrawLine(Centre + way * (radius - (longer ? 7f : 4f)), Centre + way * radius, colour, longer ? 1.6f : 1f, true);
        }
    }

    /// <summary>The thick ticked ring of the globe and the view cube; it lights where the pointer is on it, and where it is held.</summary>
    private void DrawBezel()
    {
        DrawArc(Centre, RingRadius, 0f, Mathf.Tau, 96, Bezel, 8f, true);
        DrawTicks(RingRadius + 4f, 24, BezelTick);
        if (!RingIsLit) return;
        float from = _overAngle - Mathf.Pi * 0.25f, to = _overAngle + Mathf.Pi * 0.25f;
        DrawArc(Centre, RingRadius, from, to, 24, Grip, 7f, true);
        DrawCircle(Centre + Vector2.Right.Rotated(from) * RingRadius, 3.5f, Grip);
        DrawCircle(Centre + Vector2.Right.Rotated(to) * RingRadius, 3.5f, Grip);
    }

    /// <summary>A label set with its middle at a spot.</summary>
    private void DrawWord(Font font, Vector2 middle, string word, int fontSize, Color colour)
    {
        float width = font.GetStringSize(word, HorizontalAlignment.Left, -1, fontSize).X;
        DrawString(font, middle + new Vector2(-width * 0.5f, (font.GetAscent(fontSize) - font.GetDescent(fontSize)) * 0.5f), word, HorizontalAlignment.Left, -1, fontSize, colour);
    }

    // ---- A. The globe

    private void DrawGlobe()
    {
        DrawBezel();
        _globe ??= ShadeGlobe();
        DrawTextureRect(_globe, new Rect2(Centre - new Vector2(BallRadius, BallRadius), new Vector2(BallRadius * 2f, BallRadius * 2f)), false);
        DrawArc(Centre, BallRadius, 0f, Mathf.Tau, 96, ThinTick, 1f, true);

        // Its three circles turn with the scan: one through the front and the sides, one through the front and the top,
        // each in the colour of the ends it passes; the third through the top and the sides. The half behind is fainter.
        (int First, int Second, int Colour)[] circles = { (2, 4, -1), (0, 4, 2), (0, 2, 1) };
        const int steps = 72;
        Vector2[] round = new Vector2[steps + 1];
        float[] depths = new float[steps + 1];
        foreach ((int first, int second, int colourOf) in circles)
        {
            Color colour = colourOf < 0 ? ThirdCircle : AxisColours[colourOf];
            for (int i = 0; i <= steps; i++)
            {
                float angle = Mathf.Tau * i / steps;
                Vector3 inView = InView(_directions[first] * Mathf.Cos(angle) + _directions[second] * Mathf.Sin(angle));
                round[i] = Centre + new Vector2(inView.X, -inView.Y) * BallRadius;
                depths[i] = inView.Z;
            }
            // Drawn in runs, each a line of its own: the run in front, and the run behind.
            int from = 0;
            for (int i = 1; i <= steps; i++)
            {
                bool inFront = depths[i - 1] + depths[i] >= 0f;
                if (i < steps && depths[i] + depths[i + 1] >= 0f == inFront) continue;
                DrawPolyline(round[from..(i + 1)], new Color(colour, inFront ? 0.6f : 0.24f), 1.4f, true);
                from = i;
            }
        }

        // The caps: those facing the viewer solid, those behind faint and smaller; far ones first, so near ones are drawn over them.
        Font font = Bones.Ui.Look.Strong;
        foreach (int end in Enumerable.Range(0, 6).Where(i => !Covered(i)).OrderBy(i => Place(i).Depth))
        {
            (Vector2 at, float depth) = Place(end);
            float facing = Facing(depth), radius = CapRadius(depth), opacity = Mathf.Lerp(0.38f, 1f, facing);
            DrawCircle(at, radius, new Color(ColourOf(end), opacity));
            DrawArc(at, radius, 0f, Mathf.Tau, 40, new Color(Ink, opacity), 1.5f, true);
            if (end == _pressedEnd) DrawArc(at, radius + 2.5f, 0f, Mathf.Tau, 40, Colors.White, 2f, true);
            else if (_drag == Drag.None && _over == Over.End && _overEnd == end) DrawArc(at, radius + 2f, 0f, Mathf.Tau, 40, new Color(1f, 1f, 1f, 0.6f), 1.5f, true);
            DrawWord(font, at, _labels[end], facing > 0.5f ? 11 : 9, new Color(Ink, opacity));
        }
    }

    /// <summary>The globe's ball: dark, lighter up and to the left, with a soft glint there.</summary>
    private static ImageTexture ShadeGlobe()
    {
        // Twice the size it is drawn at, so that its edge is smooth.
        const int size = 248;
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        Color inner = new("#4A525C"), middle = new("#262A31"), outer = new("#14161A");
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Across the ball, from -1 to 1.
                float u = (x + 0.5f - half) / half, v = (y + 0.5f - half) / half;
                float fromMiddle = Mathf.Sqrt(u * u + v * v);
                if (fromMiddle > 1f)
                {
                    image.SetPixel(x, y, Colors.Transparent);
                    continue;
                }
                float shade = new Vector2(u + 0.24f, v + 0.36f).Length() / 1.4f;
                Color colour = shade < 0.55f ? inner.Lerp(middle, shade / 0.55f) : middle.Lerp(outer, Mathf.Min(1f, (shade - 0.55f) / 0.45f));
                Vector2 glint = (new Vector2(u, v) - new Vector2(-0.55f, -0.58f)).Rotated(Mathf.DegToRad(35f));
                float inGlint = glint.X * glint.X / (0.28f * 0.28f) + glint.Y * glint.Y / (0.14f * 0.14f);
                if (inGlint < 1f) colour = colour.Lerp(Colors.White, 0.10f * Mathf.Clamp((1f - inGlint) * 3f, 0f, 1f));
                colour.A = Mathf.Clamp((1f - fromMiddle) * half, 0f, 1f);
                image.SetPixel(x, y, colour);
            }
        return ImageTexture.CreateFromImage(image);
    }

    // ---- B. Clean rings

    private void DrawCleanRings()
    {
        DrawArc(Centre, RingRadius, 0f, Mathf.Tau, 96, ThinRing, 2f, true);
        DrawTicks(RingRadius, 24, ThinTick);
        if (RingIsLit) DrawArc(Centre, RingRadius, 0f, Mathf.Tau, 96, Grip, 3f, true);
        DrawCircle(Centre, BallRadius, new Color(Disc, 0.6f));
        DrawArc(Centre, BallRadius, 0f, Mathf.Tau, 96, Bezel, 1f, true);

        // The three lines through the middle, each from one end to the other.
        for (int line = 0; line < 3; line++)
            DrawLine(Place(line * 2).At, Place(line * 2 + 1).At, new Color(ColourOf(line * 2), 0.7f), 1.4f, true);

        // Each end a labelled pill in its colour; far ones first and fainter.
        Font font = Bones.Ui.Look.Strong;
        foreach (int end in Enumerable.Range(0, 6).Where(i => !Covered(i)).OrderBy(i => Place(i).Depth))
        {
            float opacity = Mathf.Lerp(0.45f, 1f, Facing(Place(end).Depth));
            Rect2 box = PillOf(end);
            Vector2[] outline = PillOutline(box);
            bool pressed = end == _pressedEnd, under = _drag == Drag.None && _over == Over.End && _overEnd == end;
            DrawColoredPolygon(outline[..^1], new Color(under || pressed ? Bezel : PillFill, opacity));
            DrawPolyline(outline, pressed ? Colors.White : new Color(ColourOf(end), opacity), pressed ? 2f : 1.6f, true);
            DrawWord(font, box.GetCenter(), _labels[end], 11, new Color(ColourOf(end), opacity));
        }
    }

    /// <summary>The outline of a pill, closed: a box with round ends.</summary>
    private static Vector2[] PillOutline(Rect2 box)
    {
        const int steps = 10;
        float radius = box.Size.Y * 0.5f;
        Vector2 left = new(box.Position.X + radius, box.Position.Y + radius), right = new(box.End.X - radius, box.Position.Y + radius);
        Vector2[] points = new Vector2[2 * (steps + 1) + 1];
        for (int i = 0; i <= steps; i++)
        {
            points[i] = right + Vector2.Right.Rotated(-Mathf.Pi * 0.5f + Mathf.Pi * i / steps) * radius;
            points[steps + 1 + i] = left + Vector2.Right.Rotated(Mathf.Pi * 0.5f + Mathf.Pi * i / steps) * radius;
        }
        points[^1] = points[0];
        return points;
    }

    // ---- C. The view cube

    /// <summary>The place of the view cube that is lit: the one pressed, or the one under the pointer.</summary>
    private Vector3? LitPart =>
        _pressedEnd >= 0 ? _directions[_pressedEnd]
        : _pressedPart is { } pressed ? pressed
        : _drag != Drag.None ? null
        : _over == Over.End && _overEnd >= 0 ? _directions[_overEnd]
        : _over == Over.Part ? _overPart
        : null;

    private void DrawViewCube()
    {
        DrawBezel();
        Font font = Bones.Ui.Look.Strong;
        Vector3? lit = LitPart;
        Vector2[] noPicture = new Vector2[4];
        for (int face = 0; face < 6; face++)
        {
            if (!FaceOnScreen(face, out Vector2 middle, out Vector2 right, out Vector2 up)) continue;
            Vector3 normal = InView(_directions[face]);
            // Lit from above: the face toward the top of the screen is the lightest, the ones to the sides the darkest.
            Color shade = FaceFront * (normal.Z * normal.Z) + (normal.Y >= 0f ? FaceTop : FaceUnder) * (normal.Y * normal.Y) + FaceSide * (normal.X * normal.X);
            shade.A = 1f;
            bool whole = lit is { } all && all.DistanceTo(_directions[face]) < 0.01f;
            if (whole) shade = shade.Lerp(Grip, 0.14f);
            Vector2[] corners = { middle - right + up, middle + right + up, middle + right - up, middle - right - up };
            DrawPrimitive(corners, new[] { shade, shade, shade, shade }, noPicture);

            // An edge or a corner lit: its strip on this face.
            if (!whole && lit is { } part && part.Dot(_directions[face]) > 0.5f)
            {
                (Vector3 r, Vector3 u) = FaceAxes(face);
                (float fromAcross, float toAcross) = StripOf(Mathf.RoundToInt(part.Dot(r)));
                (float fromAlong, float toAlong) = StripOf(Mathf.RoundToInt(part.Dot(u)));
                Vector2[] strip =
                {
                    middle + right * fromAcross + up * toAlong, middle + right * toAcross + up * toAlong,
                    middle + right * toAcross + up * fromAlong, middle + right * fromAcross + up * fromAlong,
                };
                Color tint = new(Grip, 0.5f);
                DrawPrimitive(strip, new[] { tint, tint, tint, tint }, noPicture);
            }
            DrawPolyline(new[] { corners[0], corners[1], corners[2], corners[3], corners[0] }, whole ? Grip : BezelTick, whole ? 2f : 1.2f, true);

            // Its name, lying on the face; left out while the face is seen too nearly edge-on to read.
            float flat = Mathf.Abs(right.Cross(up)) / (CubeHalf * CubeHalf);
            if (flat <= 0.3f) continue;
            DrawSetTransformMatrix(new Transform2D(right / CubeHalf, -up / CubeHalf, middle));
            DrawWord(font, Vector2.Zero, _labels[face].ToUpperInvariant(), 14, new Color(ColourOf(face), Mathf.Clamp((flat - 0.3f) * 4f, 0f, 1f)));
            DrawSetTransformMatrix(Transform2D.Identity);
        }
    }

    /// <summary>Where a strip lies across a face: at its near edge, its far edge, or between them.</summary>
    private static (float From, float To) StripOf(int side) => side > 0 ? (CubeStrip, 1f) : side < 0 ? (-1f, -CubeStrip) : (-CubeStrip, CubeStrip);

    // ---- The pointer -----------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed) Press(button.Position);
                else Release(button.Position);
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _drag != Drag.None:
                Move(motion.Position);
                AcceptEvent();
                break;
            case InputEventMouseMotion motion:
                Hover(motion.Position);
                break;
        }
    }

    /// <summary>The pointer at a position with nothing pressed: what it is over lights (the ring, an end, a place on the cube).</summary>
    public void Hover(Vector2 position)
    {
        Over over = Over.Nothing;
        Vector3 part = default;
        float angle = _overAngle, fromCentre = position.DistanceTo(Centre);
        int end = EndAt(position);
        if (end >= 0) over = Over.End;
        else if (CubePartAt(position) is { } found)
        {
            over = Over.Part;
            part = found;
        }
        else if (fromCentre > BallRadius + 6f && fromCentre <= RingRadius + 10f)
        {
            over = Over.Ring;
            angle = (position - Centre).Angle();
        }
        if (over == _over && end == _overEnd && part.IsEqualApprox(_overPart) && Mathf.IsEqualApprox(angle, _overAngle)) return;
        _over = over;
        _overEnd = end;
        _overPart = part;
        _overAngle = angle;
        QueueRedraw();
    }

    /// <summary>A press at a position on the control.</summary>
    public void Press(Vector2 position)
    {
        _last = position;
        _pressedAt = position;
        _travel = 0f;
        _ringTurned = false;
        _pressedEnd = EndAt(position);
        _pressedPart = _pressedEnd < 0 ? CubePartAt(position) : null;
        float fromCentre = position.DistanceTo(Centre);
        _drag = _pressedEnd >= 0 || _pressedPart != null || fromCentre <= BallRadius + 6f ? Drag.Ball
            : fromCentre <= RingRadius + 10f ? Drag.Ring : Drag.None;
        if (_drag == Drag.Ring) _overAngle = (position - Centre).Angle();
        QueueRedraw();
    }

    /// <summary>The pointer moving while pressed.</summary>
    public void Move(Vector2 position)
    {
        Vector2 step = position - _last;
        if (_drag == Drag.Ring)
        {
            // A click on the ring flips the model: nothing turns until the pointer has left the spot it was pressed at.
            if (!_ringTurned && position.DistanceTo(_pressedAt) <= ClickTravel) return;
            _ringTurned = true;
            if (position.DistanceTo(Centre) < BallRadius)
            {
                // The ring has been pulled across the ball: that flips the model over the way it is pulled.
                // Pulling it right across, from one side of the ring to the other, is half a turn.
                Orbit?.Invoke(step * FlipGain);
            }
            else
            {
                // The view follows the finger round the ring.
                float before = (_last - Centre).Angle(), after = (position - Centre).Angle();
                Roll?.Invoke(Mathf.Wrap(after - before, -Mathf.Pi, Mathf.Pi));
                _overAngle = after;
                QueueRedraw();
            }
            _last = position;
            return;
        }
        _travel += step.Length();
        if (_travel > ClickTravel && (_pressedEnd >= 0 || _pressedPart != null))
        {
            // It became a drag, not a press on an end or on a place of the cube.
            _pressedEnd = -1;
            _pressedPart = null;
            QueueRedraw();
        }
        if (_drag == Drag.Ball && _pressedEnd < 0 && _pressedPart == null) Orbit?.Invoke(step * DragGain);
        _last = position;
    }

    /// <summary>The press ending.</summary>
    public void Release(Vector2 position)
    {
        int end = _pressedEnd;
        Vector3? part = _pressedPart;
        bool onRing = _drag == Drag.Ring && !_ringTurned;
        bool still = _travel <= ClickTravel;
        _drag = Drag.None;
        _pressedEnd = -1;
        _pressedPart = null;
        Hover(position);
        QueueRedraw();
        if (end >= 0 && still) Snap?.Invoke(end);
        else if (part is { } from && still) LookFrom?.Invoke(from.Normalized(), _directions[2]);
        else if (onRing) Flip?.Invoke(Centre - _pressedAt);
    }
}
