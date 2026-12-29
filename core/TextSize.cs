// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;

namespace Bones.Core;

/// <summary>
/// The window's text size (Display › Text: A−, A, A+), kept per computer.
/// Sizes in the app are written as they are at A+; A, how the app starts,
/// is the size of the approved look (body text at 14 pixels); A− is a step
/// smaller. Nothing is drawn smaller than 9 pixels.
/// </summary>
public static class TextSize
{
    public const int Smaller = -1, AsStarted = 0, Larger = 1;

    /// <summary>The three steps, in the order the menu shows them, with their words and tooltips.</summary>
    public static readonly (int Step, string Text, string Tip)[] Steps =
    {
        (Smaller, "A−", "Smaller text in the window, for more on a small screen"),
        (AsStarted, "A", "Text the size the app starts with"),
        (Larger, "A+", "Larger text in the window, for reading from further away"),
    };

    /// <summary>A step kept in a file, brought within the three there are.</summary>
    public static int Valid(int step) => Math.Clamp(step, Smaller, Larger);

    /// <summary>How much a size written in the app is multiplied by at a step.</summary>
    public static double Factor(int step) => Valid(step) switch
    {
        Smaller => 0.8125,
        Larger => 1.0,
        _ => 0.875,
    };

    /// <summary>A size written in the app, in pixels, at a step: rounded, and never under 9.</summary>
    public static int Scaled(int pixels, int step) => Math.Max(9, (int)Math.Round(pixels * Factor(step), MidpointRounding.AwayFromZero));
}
