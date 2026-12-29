// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Publish;

/// <summary>
/// Packs the Windows build into the two downloads given away (D-302):
///
///   Bones-(version)-windows.zip  the program: a folder "Bones" holding Bones.exe,
///                                its files, LICENSE.txt and readme.txt
///   Bones-(version)-scans.zip    the collection: the folder "packs", to be put
///                                beside Bones.exe, and readme.txt (its credits)
///
/// Two downloads keep each one under 100 MB. The build folder is build/windows
/// unless named; the zips go to build/ unless --out names another folder. The
/// version is project.godot's config/version.
///
/// The build folder is made fit to give away first, so that it holds the same as
/// the two downloads: its own copy of the scans is cleaned of what Bones writes
/// into a scan looked at from the Godot editor (PackScans; the project's files are
/// left as they are), and LICENSE.txt and readme.txt are put beside the program.
/// </summary>
internal static class WindowsZips
{
    private const long Limit = 100L * 1024 * 1024;

    /// <summary>The readme that goes with the downloads, as readme.txt: the project's own, or, in a copy of the project from GitHub, the README.md that is its front page there.</summary>
    internal static string ReadmeOf(string root) => Path.Combine(root, File.Exists(Path.Combine(root, "readme.txt")) ? "readme.txt" : "README.md");

    internal static int Run(string root, string[] args)
    {
        string build = Path.Combine(root, "build", "windows"), to = Path.Combine(root, "build");
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) to = Path.GetFullPath(args[++i]);
            else build = Path.GetFullPath(args[i]);
        }
        if (!File.Exists(Path.Combine(build, "Bones.exe"))) throw new InvalidDataException($"no Bones.exe in {build}. Make the build first: tools\\export\\export-windows.cmd");
        if (!Directory.Exists(Path.Combine(build, "packs", "human-adult"))) throw new InvalidDataException($"no packs\\human-adult in {build}");
        Directory.CreateDirectory(to);

        Match version = Regex.Match(File.ReadAllText(Path.Combine(root, "app", "project.godot")), "^config/version=\"([^\"]+)\"", RegexOptions.Multiline);
        if (!version.Success) throw new InvalidDataException("config/version was not found in app/project.godot");
        string program = Path.Combine(to, $"Bones-{version.Groups[1].Value}-windows.zip"), scans = Path.Combine(to, $"Bones-{version.Groups[1].Value}-scans.zip");

        List<PackScans.Held> cleaned = PackScans.CleanCopy(build);
        foreach (PackScans.Held held in cleaned)
            Console.WriteLine($"  {Path.GetRelativePath(build, held.Folder).Replace('\\', '/')}/{held.Name}: what Bones wrote into it from the editor is left out of the build");
        if (cleaned.Count > 0) Console.WriteLine("  (the project's own files are as they were: tools\\scans\\clean-pack-scans.cmd --clean before git or Perforce)");
        string readme = ReadmeOf(root);
        File.WriteAllBytes(Path.Combine(build, "LICENSE.txt"), File.ReadAllBytes(Path.Combine(root, "LICENSE.txt")));
        File.WriteAllBytes(Path.Combine(build, "readme.txt"), File.ReadAllBytes(readme));

        Console.WriteLine("Packing the program into " + program);
        Pack(program, zip =>
        {
            foreach (string path in Directory.GetFileSystemEntries(build).OrderBy(p => p, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(path);
                if (name.ToLowerInvariant() is "packs" or "license.txt" or "readme.txt" || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                if (Directory.Exists(path)) AddFolder(zip, path, "Bones/" + name);
                else Add(zip, path, "Bones/" + name);
            }
            Add(zip, Path.Combine(root, "LICENSE.txt"), "Bones/LICENSE.txt");
            Add(zip, readme, "Bones/readme.txt");
        });
        Console.WriteLine("Packing the scans into " + scans);
        Pack(scans, zip =>
        {
            AddFolder(zip, Path.Combine(build, "packs"), "packs");
            Add(zip, readme, "readme.txt");
        });

        long[] sizes = new[] { program, scans }.Select(p => new FileInfo(p).Length).ToArray();
        Console.WriteLine($"  {Path.GetFileName(program)}  {Megabytes(sizes[0])}");
        Console.WriteLine($"  {Path.GetFileName(scans)}  {Megabytes(sizes[1])}");
        if (sizes.Any(s => s >= Limit)) Console.WriteLine("Note: a zip is 100 MB or more. GitHub's Releases take files up to 2 GB, so it can still be given away there.");
        return 0;
    }

    private static string Megabytes(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

    /// <summary>Write a zip under another name first, so that one half written never stands for a whole one.</summary>
    private static void Pack(string path, Action<ZipArchive> fill)
    {
        string writing = path + ".writing";
        File.Delete(writing);
        using (ZipArchive zip = ZipFile.Open(writing, ZipArchiveMode.Create)) fill(zip);
        File.Move(writing, path, overwrite: true);
    }

    private static void AddFolder(ZipArchive zip, string folder, string inside)
    {
        foreach (string file in Directory.GetFiles(folder).OrderBy(f => f, StringComparer.Ordinal)) Add(zip, file, inside + "/" + Path.GetFileName(file));
        foreach (string sub in Directory.GetDirectories(folder).OrderBy(d => d, StringComparer.Ordinal)) AddFolder(zip, sub, inside + "/" + Path.GetFileName(sub));
    }

    private static void Add(ZipArchive zip, string file, string name) => zip.CreateEntryFromFile(file, name, CompressionLevel.SmallestSize);
}
