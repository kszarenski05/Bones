// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Godot;

namespace Bones.View;

/// <summary>
/// The key to a colour map, at the left edge of the model view while the
/// map is on: what it shows, over how large a patch, a bar of its colours
/// with what each end and the middle mean, and the value under the
/// pointer. A right-click on it opens the map's options.
/// </summary>
public partial class ColourMapLegend : Control
{
    /// <summary>The colours of the map, as the bone is drawn with them: convex, flat, concave.</summary>
    public static readonly Color Convex = Color.FromHtml("#ec4647"), Flat = Color.FromHtml("#dcdcdc"), Concave = Color.FromHtml("#257de0");

    public string Title { get; set; } = "";
    public string Under { get; set; } = "";
    /// <summary>While there is no map yet: what is being done ("Working it out…"). Empty once the map is on show.</summary>
    public string Waiting { get; set; } = "";
    public string TopName { get; set; } = "";
    public string TopNote { get; set; } = "";
    public string MiddleName { get; set; } = "";
    public string BottomName { get; set; } = "";
    public string BottomNote { get; set; } = "";
    /// <summary>What is under the pointer, in words, or empty.</summary>
    public string Here { get; set; } = "";
    /// <summary>Where the value under the pointer lies on the bar, from -1 (the bottom) to 1 (the top), or null.</summary>
    public float? HereAt { get; set; }

    /// <summary>The bar's colours at its top, middle and foot (the map's high, middle and low values).</summary>
    public Color TopColour { get; set; } = Convex;
    public Color MiddleColour { get; set; } = Flat;
    public Color BottomColour { get; set; } = Concave;

    /// <summary>How quickly the colours reach full colour (the map's strength, R-30): 1 as the values run, more sooner, less later.</summary>
    public float Strength { get; set; } = 1f;
    /// <summary>True for a scale that runs out both ways from its middle (curvature); false for one that runs from its foot (thickness).</summary>
    public bool FromMiddle { get; set; } = true;
    /// <summary>How strongly the colours are laid over the bone (1 the colours alone): the bar shows them over a bone-coloured ground the same way.</summary>
    public float Tint { get; set; } = 1f;
    /// <summary>The ground the bar's colours are laid over when the tint lets the bone show through: a plain bone colour.</summary>
    public static readonly Color BoneGround = Color.FromHtml("#d8cdb8");

    /// <summary>A right-click on the key: its options, at this place on the screen.</summary>
    public event Action<Vector2>? MenuWanted;

    private const float Width = 220f, BarWidth = 16f, BarHeight = 150f, Pad = 10f;
    private const int TitleSize = 15, TextSize = 13;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
    }

    public override Vector2 _GetMinimumSize()
    {
        Font font = GetThemeDefaultFont();
        int lines = Lines(font, Waiting.Length > 0 ? Waiting : Under).Count;
        float text = Pad + font.GetHeight(TitleSize) + 2f + lines * font.GetHeight(TextSize);
        return new Vector2(Width, Waiting.Length > 0 ? text + Pad : text + 12f + BarHeight + 8f + font.GetHeight(TextSize) + Pad);
    }

    /// <summary>A line of the key's small text broken into lines that fit its width.</summary>
    private static System.Collections.Generic.List<string> Lines(Font font, string text)
    {
        System.Collections.Generic.List<string> lines = new();
        string line = "";
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string longer = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && font.GetStringSize(longer, HorizontalAlignment.Left, -1, TextSize).X > Width - Pad * 2)
            {
                lines.Add(line);
                line = word;
            }
            else line = longer;
        }
        if (line.Length > 0 || lines.Count == 0) lines.Add(line);
        return lines;
    }

    /// <summary>Say again what to show: the words or the state have changed.</summary>
    public void Refresh()
    {
        UpdateMinimumSize();
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            MenuWanted?.Invoke(GetScreenPosition() + GetLocalMousePosition());
            AcceptEvent();
        }
    }

    /// <summary>The colour of the map at a place on its bar, from -1 (the foot) to 1 (the top), as the bone is drawn with it.</summary>
    public Color ColourAt(float t)
    {
        t = Mathf.Clamp(t, -1f, 1f);
        // The same sum as the map's shader (core MapLook.Position): the strength bends the scale, out from the middle or up from the foot.
        float power = 1f / Mathf.Clamp(Strength, 0.25f, 4f);
        float u = FromMiddle ? Mathf.Sign(t) * Mathf.Pow(Mathf.Abs(t), power) : Mathf.Pow((t + 1f) * 0.5f, power) * 2f - 1f;
        Color colour = u >= 0f ? MiddleColour.Lerp(TopColour, u) : MiddleColour.Lerp(BottomColour, -u);
        return Tint >= 0.999f ? colour : BoneGround.Lerp(colour, Mathf.Clamp(Tint, 0f, 1f));
    }

    public override void _Draw()
    {
        Font font = GetThemeDefaultFont();
        Color ink = new(0.92f, 0.93f, 0.95f), quiet = new(0.72f, 0.75f, 0.8f);
        DrawStyleBox(new StyleBoxFlat { BgColor = new Color(0.075f, 0.082f, 0.095f, 0.86f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 },
            new Rect2(Vector2.Zero, Size));
        float y = Pad + font.GetAscent(TitleSize);
        DrawString(font, new Vector2(Pad, y), Title, HorizontalAlignment.Left, Size.X - Pad * 2, TitleSize, ink);
        foreach (string part in Lines(font, Waiting.Length > 0 ? Waiting : Under))
        {
            y += font.GetHeight(TextSize);
            DrawString(font, new Vector2(Pad, y), part, HorizontalAlignment.Left, Size.X - Pad * 2, TextSize, quiet);
        }
        if (Waiting.Length > 0) return;

        // The bar: the map's high values at the top, its low ones at the foot, in the colours the bone is drawn with.
        float top = y + font.GetDescent(TextSize) + 12f;
        Rect2 bar = new(Pad, top, BarWidth, BarHeight);
        const int steps = 60;
        for (int i = 0; i < steps; i++)
        {
            float t = 1f - 2f * (i + 0.5f) / steps;
            DrawRect(new Rect2(bar.Position.X, bar.Position.Y + BarHeight * i / steps, BarWidth, BarHeight / steps + 0.5f), ColourAt(t));
        }
        DrawRect(bar, new Color(0f, 0f, 0f, 0.6f), filled: false, width: 1f);

        float labelX = bar.End.X + 10f, labelWidth = Size.X - labelX - Pad;
        float line = font.GetHeight(TextSize);
        DrawString(font, new Vector2(labelX, top + font.GetAscent(TextSize)), TopName, HorizontalAlignment.Left, labelWidth, TextSize, ink);
        DrawString(font, new Vector2(labelX, top + font.GetAscent(TextSize) + line), TopNote, HorizontalAlignment.Left, labelWidth, TextSize, quiet);
        DrawString(font, new Vector2(labelX, top + BarHeight * 0.5f + font.GetAscent(TextSize) * 0.5f - 2f), MiddleName, HorizontalAlignment.Left, labelWidth, TextSize, ink);
        DrawString(font, new Vector2(labelX, bar.End.Y - line - 2f), BottomName, HorizontalAlignment.Left, labelWidth, TextSize, ink);
        DrawString(font, new Vector2(labelX, bar.End.Y - 2f), BottomNote, HorizontalAlignment.Left, labelWidth, TextSize, quiet);

        // The value under the pointer: a mark beside the bar, and in words below it.
        if (HereAt is { } at)
        {
            float markY = bar.Position.Y + BarHeight * (1f - (Mathf.Clamp(at, -1f, 1f) + 1f) * 0.5f);
            Vector2[] mark = { new(bar.End.X + 1f, markY), new(bar.End.X + 8f, markY - 5f), new(bar.End.X + 8f, markY + 5f) };
            DrawColoredPolygon(mark, ink);
            DrawLine(new Vector2(bar.Position.X - 2f, markY), new Vector2(bar.End.X, markY), new Color(0f, 0f, 0f, 0.8f), 2f);
        }
        DrawString(font, new Vector2(Pad, bar.End.Y + 8f + font.GetAscent(TextSize)), Here, HorizontalAlignment.Left, Size.X - Pad * 2, TextSize, ink);
    }
}
