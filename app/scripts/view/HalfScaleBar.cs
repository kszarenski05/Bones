// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Globalization;
using Godot;

namespace Bones.View;

/// <summary>
/// A bar of a round length in millimetres for one half of side by side
/// (page S6): from how many millimetres one pixel covers there, so that a
/// bar of one length is as long in each half while they are at one scale.
/// True at the turning point of a perspective view, everywhere in a parallel one.
/// </summary>
public partial class HalfScaleBar : Control
{
    /// <summary>How many millimetres one pixel covers at the middle of the half; 0 or less when there is nothing to measure against.</summary>
    public Func<double>? MillimetresPerPixel { get; set; }

    /// <summary>The bar's length in millimetres, and on the screen, as last worked out.</summary>
    public double Millimetres { get; private set; }
    public float Pixels { get; private set; }

    private const float Longest = 180f, BarHeight = 6f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Longest + 20f, 34f);
        Size = CustomMinimumSize;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        double before = Millimetres;
        float pixels = Pixels;
        WorkOut();
        if (before != Millimetres || pixels != Pixels) QueueRedraw();
    }

    /// <summary>The longest round length (1, 2 or 5 times a power of ten millimetres) that fits.</summary>
    public bool WorkOut()
    {
        double perPixel = MillimetresPerPixel?.Invoke() ?? 0;
        if (!(perPixel > 0) || double.IsInfinity(perPixel))
        {
            Millimetres = 0;
            Pixels = 0;
            return false;
        }
        double most = Longest * perPixel;
        double power = Math.Pow(10, Math.Floor(Math.Log10(most) + 1e-9));
        double lead = most / power;
        Millimetres = (lead >= 5 ? 5 : lead >= 2 ? 2 : 1) * power;
        Pixels = (float)(Millimetres / perPixel);
        return true;
    }

    public string Words => Millimetres <= 0 ? "" : Millimetres >= 1 ? Millimetres.ToString("0.##", CultureInfo.InvariantCulture) + " mm" : Millimetres.ToString("0.###", CultureInfo.InvariantCulture) + " mm";

    public override void _Draw()
    {
        if (Pixels <= 0) return;
        float left = (Size.X - Pixels) * 0.5f, top = 20f;
        Color ink = new(0.92f, 0.89f, 0.83f, 0.9f), shade = new(0f, 0f, 0f, 0.45f);
        DrawRect(new Rect2(left - 1f, top - 1f, Pixels + 2f, BarHeight + 2f), shade);
        DrawRect(new Rect2(left, top, Pixels * 0.5f, BarHeight), ink);
        DrawRect(new Rect2(left + Pixels * 0.5f, top, Pixels * 0.5f, BarHeight), ink, false, 1f);
        Font font = GetThemeDefaultFont();
        int size = 12;
        string words = Words;
        Vector2 measure = font.GetStringSize(words, HorizontalAlignment.Left, -1, size);
        Vector2 at = new((Size.X - measure.X) * 0.5f, top - 5f);
        DrawString(font, at + new Vector2(1f, 1f), words, HorizontalAlignment.Left, -1, size, shade);
        DrawString(font, at, words, HorizontalAlignment.Left, -1, size, ink);
    }
}
