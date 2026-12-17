// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones.Ui;

/// <summary>A word of the rail: a small drawing with the word under it, lit while its panel is open.</summary>
public partial class RailButton : Button
{
    public string Word { get; }
    private readonly RailIcon _icon;
    private bool _on;

    public RailButton() : this("", RailIcon.List) { }

    public RailButton(string word, RailIcon icon)
    {
        Word = word;
        _icon = icon;
        Name = word.Length > 0 ? word : "RailButton";
        FocusMode = FocusModeEnum.None;
        Text = "";
        Look.FontSize(this, 13);
        AddThemeStyleboxOverride("normal", Look.Nothing());
        AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 6));
        AddThemeStyleboxOverride("pressed", Look.Box(Look.Selected, 6));
        AddThemeStyleboxOverride("focus", Look.Nothing());
    }

    /// <summary>Lit: its panel is the one open.</summary>
    public bool On
    {
        get => _on;
        set
        {
            _on = value;
            AddThemeStyleboxOverride("normal", value ? Look.Box(Look.Selected, 6) : Look.Nothing());
            AddThemeStyleboxOverride("hover", Look.Box(value ? Look.Selected : Look.Hover, 6));
            QueueRedraw();
        }
    }

    private Font WordFont => GetThemeFont("font");
    private int WordSize => GetThemeFontSize("font_size");

    // A Button works out its own least size, so the word's room is given as its custom least size, measured again when the type or its size changes.
    private void Measure()
    {
        float wide = WordFont.GetStringSize(Word, HorizontalAlignment.Left, -1, WordSize).X;
        CustomMinimumSize = new Vector2(Mathf.Max(56f, wide + 10f), 8f + 20f + 4f + WordFont.GetHeight(WordSize) + 6f);
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationThemeChanged or (int)NotificationEnterTree) Measure();
    }

    public override void _Draw()
    {
        Color ink = _on ? Look.Text : Look.Quiet;
        // The drawing: 20 by 20 at the top middle, in lines, as on the mock-ups (nothing shaped like a bone).
        Vector2 at = new((Size.X - 20f) / 2f, 8f);
        Vector2 P(float x, float y) => at + new Vector2(x, y) * (20f / 24f);
        switch (_icon)
        {
            case RailIcon.List:
                DrawLine(P(4, 5), P(20, 5), ink, 1.6f, true);
                DrawLine(P(8, 10), P(20, 10), ink, 1.6f, true);
                DrawLine(P(8, 15), P(20, 15), ink, 1.6f, true);
                DrawPolyline(new[] { P(4, 5), P(4, 15), P(8, 15) }, ink, 1.6f, true);
                DrawLine(P(4, 10), P(8, 10), ink, 1.6f, true);
                break;
            case RailIcon.Ribbon:
                DrawPolyline(new[] { P(7, 3), P(17, 3), P(17, 21), P(12, 17), P(7, 21), P(7, 3) }, ink, 1.6f, true);
                break;
            case RailIcon.Question:
                // A ring with a question mark in it (S1): its hook, its stem and its dot.
                DrawArc(P(12, 12), 9f * (20f / 24f), 0f, Mathf.Tau, 40, ink, 1.6f, true);
                DrawPolyline(new[] { P(9.5f, 9.6f), P(9.9f, 8.3f), P(11f, 7.4f), P(12.4f, 7.3f), P(13.7f, 8f), P(14.3f, 9.3f), P(13.9f, 10.7f), P(12.6f, 11.8f), P(12f, 13f), P(12f, 14f) }, ink, 1.6f, true);
                DrawLine(P(12, 16.6f), P(12, 17.6f), ink, 1.8f, true);
                break;
        }
        float wide = WordFont.GetStringSize(Word, HorizontalAlignment.Left, -1, WordSize).X;
        DrawString(WordFont, new Vector2((Size.X - wide) / 2f, 8f + 20f + 4f + WordFont.GetAscent(WordSize)), Word, HorizontalAlignment.Left, -1, WordSize, ink);
    }
}
