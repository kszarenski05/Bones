// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// A person's own data (layout, bookmarks and their pictures, notes, own
/// scans) was first kept in the engine's default folder for the project.
/// It now has a folder of the app's own. The first time the app starts
/// with the new folder, what is in the old one is moved across.
/// </summary>
public static class UserDataMove
{
    /// <summary>The files and folders that are the person's data. Anything else in the old folder (logs, caches) is the engine's and is left.</summary>
    public static readonly string[] Items = { "layout.cfg", "bookmarks.json", "bookmarks-pictures", "notes", "my-scans", "scan-marks.json" };

    /// <summary>
    /// Move the person's data from the old folder into the new one. Done
    /// only when the new folder holds none of it yet, so data already in
    /// the new folder is never overwritten or mixed. Each item is moved
    /// whole; one that cannot be moved is copied instead, and if that
    /// fails too it stays where it was and is named in the result.
    /// Returns what was moved and what could not be.
    /// </summary>
    public static (List<string> Moved, List<string> Problems) Run(string oldFolder, string newFolder)
    {
        List<string> moved = new(), problems = new();
        try
        {
            if (oldFolder.Length == 0 || newFolder.Length == 0 || !Directory.Exists(oldFolder)) return (moved, problems);
            if (string.Equals(Path.GetFullPath(oldFolder).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(newFolder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                return (moved, problems);
            if (Items.Any(item => Exists(Path.Combine(newFolder, item)))) return (moved, problems);
            Directory.CreateDirectory(newFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            problems.Add(e.Message);
            return (moved, problems);
        }

        foreach (string item in Items)
        {
            string from = Path.Combine(oldFolder, item), to = Path.Combine(newFolder, item);
            if (!Exists(from)) continue;
            try
            {
                if (Directory.Exists(from)) Directory.Move(from, to);
                else File.Move(from, to);
                moved.Add(item);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Across drives, or held by another program: copy, and leave the original.
                try
                {
                    if (Directory.Exists(from)) CopyFolder(from, to);
                    else File.Copy(from, to, overwrite: false);
                    moved.Add(item);
                }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{item}: {again.Message}");
                }
            }
        }
        return (moved, problems);
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: false);
        foreach (string folder in Directory.GetDirectories(from)) CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
    }
}
