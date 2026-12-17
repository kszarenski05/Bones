// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bones.Core.Tests;

/// <summary>
/// A list of words that must never appear in what Bones ships or writes:
/// its code, data, help and tools, file and folder names, and the bytes of
/// any other file (a picture, a model, a font). One word to a line, at least
/// six letters long so that a binary file does not match one by chance; a
/// line "allow: …" is a phrase that holds a word without being one of them;
/// lines starting with # are notes.
/// </summary>
internal sealed class WordList
{
    private readonly List<string> _words = new(), _allowed = new();

    /// <summary>The list kept by the maintainers beside these tests, banned-words.txt; empty when this copy has none (the checks then pass with a note).</summary>
    internal static WordList Banned { get; } = Read(Path.Combine(TestsFolder(), "banned-words.txt"));

    internal int Count => _words.Count;
    internal IReadOnlyList<string> Words => _words;

    internal static WordList From(IEnumerable<string> lines)
    {
        WordList list = new();
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("allow:", StringComparison.OrdinalIgnoreCase)) list._allowed.Add(line["allow:".Length..].Trim());
            else list._words.Add(line);
        }
        return list;
    }

    internal static WordList Read(string file) => File.Exists(file) ? From(File.ReadAllLines(file)) : new WordList();

    /// <summary>Whether a text holds one of the words (case aside), once the allowed phrases are taken out.</summary>
    internal bool In(string text)
    {
        foreach (string phrase in _allowed.Where(p => p.Length > 0))
            for (int at = text.IndexOf(phrase, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(phrase, StringComparison.OrdinalIgnoreCase))
                text = text.Remove(at, phrase.Length);
        return _words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a file's bytes, read one byte to a character (Latin-1), hold one of the words.</summary>
    internal bool InBytes(byte[] bytes) => In(System.Text.Encoding.Latin1.GetString(bytes));

    internal bool InFile(string path) => InBytes(File.ReadAllBytes(path));

    /// <summary>This folder (core.tests), found by walking up from where the tests run.</summary>
    private static string TestsFolder()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string here = Path.Combine(dir.FullName, "core.tests");
            if (File.Exists(Path.Combine(here, "Bones.Core.Tests.csproj"))) return here;
            if (File.Exists(Path.Combine(dir.FullName, "Bones.Core.Tests.csproj"))) return dir.FullName;
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "core.tests");
    }
}
