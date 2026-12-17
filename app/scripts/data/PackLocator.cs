// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.IO;
using Godot;

namespace Bones.Data;

/// <summary>
/// Finds the folder that holds content packs.
///
/// Packs are plain folders on disk, read when the app starts. They are not
/// baked into the app, which is what lets new specimens be added later
/// without rebuilding it.
/// </summary>
public static class PackLocator
{
    public static string PacksDirectory()
    {
        // While developing, packs sit beside the Godot project (D:\Bones\packs).
        // In a shipped build they sit beside the program.
        string start = OS.HasFeature("editor")
            ? Path.Combine(ProjectSettings.GlobalizePath("res://"), "..")
            : OS.GetExecutablePath().GetBaseDir();
        return Path.GetFullPath(Path.Combine(start, "packs"));
    }
}
