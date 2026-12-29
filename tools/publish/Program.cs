// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.IO;
using System.Linq;

namespace Bones.Publish;

/// <summary>
/// The jobs done before Bones is given away. They need only .NET, as the
/// build does:
/// <code>
/// dotnet run --project tools/publish -- scans            list what Bones has written into the collection's scans
/// dotnet run --project tools/publish -- scans --clean    take it out
/// dotnet run --project tools/publish -- zips [build folder] [--out folder]
///                                                        pack the Windows build into its two downloads
/// </code>
/// tools\scans\clean-pack-scans.cmd and tools\export\export-windows.cmd run them.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            string root = ProjectFolder();
            string[] rest = args.Skip(1).ToArray();
            switch (args.FirstOrDefault())
            {
                case "scans" when rest.All(a => a == "--clean"):
                    return PackScans.Run(root, clean: rest.Length > 0);
                case "zips":
                    return WindowsZips.Run(root, rest);
                default:
                    Console.WriteLine("Usage:");
                    Console.WriteLine("  dotnet run --project tools/publish -- scans [--clean]");
                    Console.WriteLine("  dotnet run --project tools/publish -- zips [build folder] [--out folder]");
                    return 2;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.Error.WriteLine("Stopped: " + e.Message);
            return 1;
        }
    }

    /// <summary>The project's folder: the first one above this program that holds app/project.godot and packs.</summary>
    private static string ProjectFolder()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at != null; at = at.Parent)
            if (File.Exists(Path.Combine(at.FullName, "app", "project.godot")) && Directory.Exists(Path.Combine(at.FullName, "packs")))
                return at.FullName;
        throw new InvalidDataException("the project's folder (the one with app and packs in it) was not found above " + AppContext.BaseDirectory);
    }
}
