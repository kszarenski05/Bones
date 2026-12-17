// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

// The study mode's Stage 7 (S4; D-254, D-255): Rock, and Cover the names.
// Engine-free: the app says each frame whether the bone may rock and whether
// the view was touched, and is told how far to turn it.

/// <summary>
/// Rock (L-40): a slow turn a little to each side and back, about the
/// screen's upright, so that the bone's depth shows on a flat screen. It
/// starts when the view has been still for a while and stops the moment the
/// view is touched; switched off, it glides back to where it started.
/// </summary>
public sealed class Rocking
{
    /// <summary>How long the view must have been still before the bone rocks, in seconds.</summary>
    public const double StillSeconds = 2.0;
    /// <summary>One rock to each side and back, in seconds.</summary>
    public const double Period = 8.0;
    /// <summary>How fast it glides back once it is no longer wanted, in degrees a second.</summary>
    public const double BackDegreesPerSecond = 30.0;

    private double _still, _time;

    /// <summary>How far the view is turned from where the rock began, in degrees: to the right positive.</summary>
    public double Offset { get; private set; }
    /// <summary>True while the bone is rocking (not while it waits, nor while it glides back).</summary>
    public bool Going { get; private set; }

    /// <summary>Where a rock stands after a time, in degrees: a sine, out to each side by turns.</summary>
    public static double At(double seconds, double degrees) => degrees * Math.Sin(2.0 * Math.PI * seconds / Period);

    /// <summary>Rock as soon as it is wanted, without waiting for the view to have been still: it was just switched on by hand.</summary>
    public void StartNow() => _still = StillSeconds;

    /// <summary>
    /// One frame. <paramref name="wanted"/>: the bone may rock now.
    /// <paramref name="touched"/>: the view was moved by something else
    /// since the last frame, or is held. Returns how far to turn the view
    /// this frame, in degrees.
    /// </summary>
    public double Step(double seconds, bool wanted, bool touched, double degrees)
    {
        seconds = Math.Max(0.0, seconds);
        if (touched)
        {
            // The person has the view: it stays as they find it, and the wait starts again.
            Going = false;
            Offset = 0.0;
            _still = 0.0;
            return 0.0;
        }
        if (!wanted)
        {
            Going = false;
            _still = 0.0;
            if (Offset == 0.0) return 0.0;
            double back = Math.Min(Math.Abs(Offset), BackDegreesPerSecond * seconds) * -Math.Sign(Offset);
            Offset += back;
            if (Math.Abs(Offset) < 1e-9) Offset = 0.0;
            return back;
        }
        if (!Going)
        {
            // A rock stopped part way is finished first, so that it always starts from its middle.
            if (Offset != 0.0)
            {
                double back = Math.Min(Math.Abs(Offset), BackDegreesPerSecond * seconds) * -Math.Sign(Offset);
                Offset += back;
                if (Math.Abs(Offset) < 1e-9) Offset = 0.0;
                return back;
            }
            _still += seconds;
            if (_still < StillSeconds) return 0.0;
            Going = true;
            _time = 0.0;
            return 0.0;
        }
        _time += seconds;
        double to = At(_time, degrees);
        double turn = to - Offset;
        Offset = to;
        return turn;
    }

    /// <summary>Stop at once: returns how far to turn the view to put it back where the rock began, in degrees.</summary>
    public double PutBack()
    {
        double back = -Offset;
        Offset = 0.0;
        Going = false;
        _still = 0.0;
        return back;
    }
}

/// <summary>
/// Cover the names (L-31): which of a scan's marks have their names
/// covered. Every mark starts covered; a click shows one; a scan opened
/// next starts covered again. Nothing is kept.
/// </summary>
public sealed class CoveredNames
{
    private readonly HashSet<string> _shown = new(StringComparer.Ordinal);
    private string _scan = "";

    /// <summary>True while the names are covered.</summary>
    public bool On { get; private set; }

    public void Set(bool on)
    {
        On = on;
        _shown.Clear();
    }

    /// <summary>The scan on show: another scan starts covered again.</summary>
    public void Scan(string scanId)
    {
        if (scanId == _scan) return;
        _scan = scanId;
        _shown.Clear();
    }

    /// <summary>True when this mark's name is covered now.</summary>
    public bool Covers(string markId) => On && !_shown.Contains(markId);

    /// <summary>Show one mark's name. Returns true when it was covered.</summary>
    public bool Show(string markId) => On && _shown.Add(markId);

    public void ShowAll(IEnumerable<string> markIds)
    {
        foreach (string id in markIds) _shown.Add(id);
    }

    public void CoverAgain() => _shown.Clear();

    /// <summary>How many of these marks have their names shown.</summary>
    public int ShownOf(IEnumerable<string> markIds) => markIds.Count(id => _shown.Contains(id));

    /// <summary>The strip's words: "2 of 8 shown · click a mark to show its name"; in brief (where the strip is short of room), "2 of 8 shown".</summary>
    public static string Words(int shown, int all, bool brief = false) =>
        all == 0 ? "no marks on this scan" : shown >= all ? $"all {all} shown" : brief ? $"{shown} of {all} shown" : $"{shown} of {all} shown · click a mark to show its name";
}

/// <summary>
/// The voice names are said with (L-71): which of the computer's voices,
/// how fast, and a name tidied for speaking. What to say for a bone or a
/// landmark is <see cref="SpokenName"/>'s. Nothing is recorded: the voice is
/// the system's.
/// </summary>
public static class SpokenVoice
{
    /// <summary>How fast the voice speaks, as a share of its usual pace.</summary>
    public static float Rate(VoicePace pace) => pace switch { VoicePace.Slower => 0.75f, VoicePace.Faster => 1.3f, _ => 1f };

    /// <summary>
    /// Which of the computer's voices speaks: the one chosen while it is
    /// still there; otherwise the first that speaks English; otherwise the
    /// first; none when the computer has no voice.
    /// </summary>
    public static string VoiceFor(string chosen, IReadOnlyList<(string Id, string Language)> voices)
    {
        if (voices.Count == 0) return "";
        if (chosen.Length > 0 && voices.Any(v => v.Id == chosen)) return chosen;
        foreach ((string id, string language) in voices)
            if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return id;
        return voices[0].Id;
    }

    /// <summary>
    /// Words as shown, tidied for a voice: a bracket as a pause ("Atlas
    /// (C1)" as "Atlas, C1"), a slash as a gap, and anything after " · " (a
    /// source, a count) left off.
    /// </summary>
    public static string Plain(string? shown)
    {
        string text = (shown ?? "").Trim();
        int dot = text.IndexOf(" · ", StringComparison.Ordinal);
        if (dot > 0) text = text[..dot];
        text = text.Replace(" (", ", ").Replace("(", "").Replace(")", "").Replace("/", " ").Replace("’", "'");
        text = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return text.Trim(' ', ',', ':', '.');
    }
}
