// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Globalization;
using Bones.Core;
using Godot;

namespace Bones.View;

/// <summary>
/// A bar of a round length at the foot of the model view, for judging size
/// at a glance and for pictures. It takes its scale from the rulers, so it
/// follows the units shown and a scan's corrected scale, and like them it
/// is true at the centre of a perspective view and everywhere in a parallel
/// one.
/// </summary>
public partial class ScaleBar : Control
{
    public Rulers? Source { get; set; }

    /// <summary>True when the background behind the model is light, so that the bar is drawn dark.</summary>
    public bool OnLight { get; set; }

    /// <summary>The bar's length in the unit shown.</summary>
    public double ShownLength { get; private set; }

    /// <summary>The bar's length in the model's own units.</summary>
    public double Length { get; private set; }

    /// <summary>The bar's length on the screen.</summary>
    public float Pixels { get; private set; }

    /// <summary>What is written over the bar.</summary>
    public string Words { get; private set; } = "";

    private const float Longest = 200f, Left = 10f, BarTop = 26f, BarHeight = 7f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Longest + 2f * Left + 90f, 42f);
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
    }

    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    /// <summary>Work out the bar without drawing it: the longest round length that fits. False when there is nothing to measure against.</summary>
    public bool WorkOut()
    {
        if (Source == null || !Source.WorkOutScale(out _) || !(Source.ShownStep > 0)) return false;
        // How many of the model's own units make one of the unit shown, as the rulers have it.
        double perUnit = Source.Step / Source.ShownStep;
        double shownPerPixel = Source.UnitsPerPixel / perUnit;
        double most = Longest * shownPerPixel;
        double power = Math.Pow(10, Math.Floor(Math.Log10(most) + 1e-9));
        double lead = most / power;
        ShownLength = (lead >= 5 ? 5 : lead >= 2 ? 2 : 1) * power;
        Length = ShownLength * perUnit;
        Pixels = (float)(ShownLength / shownPerPixel);
        string number = ShownLength.ToString(ShownLength >= 1 ? "0.##" : "0.#####", CultureInfo.InvariantCulture);
        Words = $"{number} {Source.UnitName}{(Source.Unconfirmed ? "?" : "")}{(Source.TrueEverywhere ? "" : "   at the centre of the view")}";
        return true;
    }

    public override void _Draw()
    {
        if (!WorkOut()) return;
        Font font = GetThemeDefaultFont();
        const int fontSize = 14;
        Color ink = Source!.Unconfirmed ? Rulers.WarningInk : OnLight ? new Color(0.08f, 0.09f, 0.11f) : new Color(0.93f, 0.94f, 0.96f);
        Color other = OnLight ? new Color(1f, 1f, 1f) : new Color(0.06f, 0.07f, 0.085f);
        Color paper = OnLight ? new Color(1f, 1f, 1f, 0.8f) : new Color(0.06f, 0.07f, 0.085f, 0.78f);
        float wordsWide = font.GetStringSize(Words, HorizontalAlignment.Left, -1, fontSize).X;
        DrawRect(new Rect2(0f, 0f, Mathf.Max(Pixels, wordsWide) + 2f * Left, BarTop + BarHeight + 8f), paper);
        DrawString(font, new Vector2(Left, 18f), Words, HorizontalAlignment.Left, -1, fontSize, ink);
        // Four parts, filled turn about, as on a map.
        for (int part = 0; part < 4; part++)
            DrawRect(new Rect2(Left + Pixels * part / 4f, BarTop, Pixels / 4f, BarHeight), part % 2 == 0 ? ink : other);
        DrawRect(new Rect2(Left, BarTop, Pixels, BarHeight), ink, filled: false, width: 1f);
    }
}
