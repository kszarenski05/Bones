// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones.Ui;

/// <summary>
/// The colours offered wherever a colour is chosen for a feature, a painted
/// area or a bookmark (2026-12-10): one list for the whole app,
/// which starts as nine and which the person changes in Preferences ›
/// Colours; kept on this computer. Beside the list, every such place also
/// offers "Other…", which opens the colour palette for any colour at all.
/// </summary>
public static class ColourList
{
    /// <summary>The list as Bones starts.</summary>
    public static readonly (string Name, string Hex)[] AtStart =
    {
        ("Yellow", "#ffd23f"), ("Orange", "#ff9f1c"), ("Red", "#ff5a5f"), ("Pink", "#ff8fd0"),
        ("Violet", "#c77dff"), ("Blue", "#5b8def"), ("Cyan", "#2ec4f1"), ("Green", "#3ddc97"), ("White", "#f4f4f4"),
    };

    /// <summary>The most colours the list holds: as many as a menu's row shows well.</summary>
    public const int Most = 16;

    private static (string Name, string Hex)[] _list = AtStart;

    /// <summary>The colours offered now, in the person's order.</summary>
    public static (string Name, string Hex)[] List => _list;

    /// <summary>The list changed: whatever shows it fills again.</summary>
    public static event Action? Changed;

    /// <summary>Opens the colour palette for any colour: where it starts, and what to do with the colour chosen (as "#rrggbb"). Set by the window.</summary>
    public static Action<Color, Action<string>>? AskOther { get; set; }

    /// <summary>A colour as the files keep it: "#rrggbb".</summary>
    public static string Hex(Color colour) => "#" + colour.ToHtml(false).ToLowerInvariant();

    /// <summary>Take a new list: colours that cannot be read are dropped, one colour is kept once, at most <see cref="Most"/>; an empty list is the starting one.</summary>
    public static void Set(IEnumerable<(string Name, string Hex)> colours)
    {
        List<(string Name, string Hex)> kept = new();
        foreach ((string name, string hex) in colours)
        {
            if (kept.Count >= Most || hex.Length == 0 || !Color.HtmlIsValid(hex)) continue;
            string tidy = Hex(new Color(hex));
            if (kept.Any(k => k.Hex == tidy)) continue;
            string named = name.Trim();
            kept.Add((named.Length > 0 ? named : NameFor(tidy), tidy));
        }
        _list = kept.Count > 0 ? kept.ToArray() : AtStart;
        Changed?.Invoke();
    }

    /// <summary>A name for a colour that has none: the starting list's name for it, or its number.</summary>
    public static string NameFor(string hex)
    {
        foreach ((string name, string known) in AtStart)
            if (string.Equals(known, hex, StringComparison.OrdinalIgnoreCase)) return name;
        return hex.ToUpperInvariant();
    }

    /// <summary>The list as one line of a file: "Yellow=#ffd23f;Orange=#ff9f1c".</summary>
    public static string Kept() => string.Join(";", _list.Select(c => $"{c.Name.Replace(";", " ").Replace("=", " ")}={c.Hex}"));

    /// <summary>Read the list back from a file's line; anything unreadable gives the starting list.</summary>
    public static void Read(string kept)
    {
        List<(string, string)> read = new();
        foreach (string part in kept.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int at = part.LastIndexOf('=');
            if (at >= 0) read.Add((part[..at], part[(at + 1)..]));
        }
        Set(read);
    }
}
