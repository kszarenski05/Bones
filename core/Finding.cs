// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Bones.Core;

/// <summary>What a line found by the bar's find box is.</summary>
public enum FoundKind { Bone, Scan, Bookmark, Menu }

/// <summary>One thing the find box can find: its kind, its id, the name it shows, and other words it may be found by.</summary>
public sealed record FindEntry(FoundKind Kind, string Id, string Name, string Also = "");

/// <summary>A thing found, with how well it matched (0 is best).</summary>
public sealed record Found(FoundKind Kind, string Id, string Name, int Rank);

/// <summary>
/// The find box on the bar ("Find a bone, scan, bookmark or menu option", Ctrl+F): every
/// word typed must begin a word of the thing's name or of its other words,
/// in any order, with case and accents ignored. A name that begins with
/// what was typed comes first, then names holding every word, then things
/// found only by their other words (an everyday name, a scan's source).
/// </summary>
public static class Finding
{
    /// <summary>Lower case, accents taken off, everything but letters and digits made into single spaces.</summary>
    public static string Plain(string text)
    {
        StringBuilder plain = new();
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) plain.Append(char.ToLowerInvariant(c));
            else if (plain.Length > 0 && plain[^1] != ' ') plain.Append(' ');
        }
        return plain.ToString().Trim();
    }

    private static string[] Words(string text) => Plain(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether every word typed begins one of the words given.</summary>
    private static bool EveryWordBegins(string[] typed, string[] words) =>
        typed.All(t => words.Any(w => w.StartsWith(t, StringComparison.Ordinal)));

    /// <summary>The things that match what was typed, best first, at most <paramref name="most"/>. Nothing typed finds nothing.</summary>
    public static List<Found> Search(string typed, IEnumerable<FindEntry> entries, int most = 12)
    {
        string[] words = Words(typed);
        if (words.Length == 0 || most <= 0) return new List<Found>();
        string whole = string.Join(' ', words);
        List<Found> found = new();
        foreach (FindEntry entry in entries)
        {
            string name = Plain(entry.Name);
            string[] nameWords = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int rank;
            if (name.StartsWith(whole, StringComparison.Ordinal)) rank = 0;
            else if (EveryWordBegins(words, nameWords)) rank = 1;
            else if (EveryWordBegins(words, nameWords.Concat(Words(entry.Also)).ToArray())) rank = 2;
            else continue;
            found.Add(new Found(entry.Kind, entry.Id, entry.Name, rank));
        }
        return found.OrderBy(f => f.Rank).ThenBy(f => f.Kind).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Take(most).ToList();
    }

    /// <summary>Whether a name matches what was typed: every word typed begins a word of the name or of its other names. Nothing typed matches everything (the Skeleton panel's find box, D-188).</summary>
    public static bool Matches(string typed, string name, string also = "")
    {
        string[] words = Words(typed);
        return words.Length == 0 || EveryWordBegins(words, Words(name).Concat(Words(also)).ToArray());
    }

    /// <summary>The word shown beside a thing found, saying what it is.</summary>
    public static string KindWord(FoundKind kind) => kind switch
    {
        FoundKind.Bone => "bone",
        FoundKind.Scan => "scan",
        FoundKind.Menu => "menu",
        _ => "bookmark",
    };
}
