// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Bones.Publish;

namespace Bones.Core.Tests;

/// <summary>
/// What is published: the collection's scan files hold only what came with
/// them. Bones run from the Godot editor writes a block of the scan's details,
/// and any marks, into a scan's display.glb when it is shown; marks and renamed
/// view directions go into a model.json beside it. Before publishing,
/// tools/scans/clean-pack-scans.cmd --clean takes them out (tools/publish,
/// whose own code is checked here), and the Windows build is packed into the
/// two downloads.
/// </summary>
internal static class PublishTests
{
    internal static void Run(string repo, ContentPack pack)
    {
        List<PackScans.Held> found = PackScans.Look(repo, out int scans);
        foreach (PackScans.Held held in found.Take(20))
            Console.WriteLine($"  not as it came: {Path.GetRelativePath(repo, held.Folder).Replace('\\', '/')}/{held.Name} holds {string.Join(", ", held.What)}");
        if (found.Count > 0) Console.WriteLine("  to clean them: tools\\scans\\clean-pack-scans.cmd --clean");
        Program.Check($"publish: the collection's {scans} scan files hold only what came with them: no details block, no marks, no renamed view directions{(found.Count > 0 ? $" ({found.Count} do not)" : "")}",
            scans > 0 && found.Count == 0);

        Program.Check("publish: the check finds marks and renamed view directions in a model.json, and passes one with the default directions and a scale only",
            PackScans.SettingsProblems("{\"labels\":{\"right\":\"Medial\",\"left\":\"Lateral\"},\"annotations\":[{\"id\":\"a1\"}]}").Count == 2
            && PackScans.SettingsProblems("{\"notOnScan\":[\"x\"]}").Count == 1
            && PackScans.SettingsProblems("{\"labels\":{\"anterior\":\"Anterior\",\"right\":\"Right\"},\"annotations\":[],\"scale\":{\"units\":\"mm\"}}").Count == 0);
        Program.Check("publish: a number in a cleaned file is written in its shortest form, whole numbers as they stand",
            new[] { "12", "-0", "0.5", "1.0", "1E-05", "0.0001", "123456789012345680.0", "1000000000000000.0", "-0.10000000149011612", "2.5e-7", "0.0" }.Select(PackScans.Number)
                .SequenceEqual(new[] { "12", "0", "0.5", "1.0", "1e-05", "0.0001", "1.2345678901234568e+17", "1000000000000000.0", "-0.10000000149011612", "2.5e-07", "0.0" }));

        string folder = Path.Combine(Path.GetTempPath(), "bones-publish-" + Guid.NewGuid().ToString("N"));
        // What the two jobs say as they go is not a result of the tests.
        TextWriter console = Console.Out;
        bool cleaned = false, packed = false, packedAsItCame = false;
        int tried = 0;
        try
        {
            Console.SetOut(new StringWriter());
            cleaned = CleanedAsItCame(pack, Path.Combine(folder, "scans"), out tried);
            packed = PackedInTwo(repo, pack, Path.Combine(folder, "build"), Path.Combine(folder, "zips"), out packedAsItCame);
        }
        finally
        {
            Console.SetOut(console);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        Program.Check($"publish: marks, a hidden one and the scan's details written into each of the {tried} real scans are found and taken out again, each file is left as it came to the byte, its model.json is moved aside, and the files as they were are kept",
            cleaned && tried > 0);
        Program.Check("publish: the build is packed into two downloads: the program in a folder of its own with the licence and the readme, and the packs with the readme",
            packed);
        Program.Check("publish: a scan looked at from the editor before the build was made is packed as it came, to the byte, without its marks; the project's own file is left alone, and the licence and readme beside the program are the project's",
            packedAsItCame);

        string[] commands = Directory.GetFiles(Path.Combine(repo, "tools"), "*.cmd", SearchOption.AllDirectories);
        string[] otherEnds = commands.Where(f => File.ReadAllText(f).Replace("\r\n", "").Contains('\n')).Select(f => Path.GetFileName(f)).ToArray();
        Program.Check($"publish: every command file in tools has Windows line endings: with others Windows can lose its place in one{(otherEnds.Length > 0 ? $" (not {string.Join(", ", otherEnds)})" : "")}",
            commands.Length > 0 && otherEnds.Length == 0);

        IconChecks(repo);
    }

    /// <summary>
    /// The app's icon: app/icon.png for Godot, and app/icon.ico beside it for Windows (Bones.exe,
    /// the title bar, the taskbar), both drawn by tools/icon/make_icon.py, and both wired in.
    /// </summary>
    private static void IconChecks(string repo)
    {
        string app = Path.Combine(repo, "app");
        string png = Path.Combine(app, "icon.png"), ico = Path.Combine(app, "icon.ico");
        (int width, int height) = File.Exists(png) ? PngSize(File.ReadAllBytes(png)) : (0, 0);
        Program.Check($"publish: the app's icon app/icon.png is there, 256 by 256 ({width} by {height})", width == 256 && height == 256);

        int[] sizes = File.Exists(ico) ? IcoSizes(File.ReadAllBytes(ico)) : Array.Empty<int>();
        Program.Check($"publish: the Windows icon app/icon.ico is there with every usual size from 16 to 256 ({string.Join(", ", sizes)})",
            new[] { 16, 24, 32, 48, 64, 128, 256 }.All(sizes.Contains));

        string project = File.Exists(Path.Combine(app, "project.godot")) ? File.ReadAllText(Path.Combine(app, "project.godot")) : "";
        string presets = File.Exists(Path.Combine(app, "export_presets.cfg")) ? File.ReadAllText(Path.Combine(app, "export_presets.cfg")) : "";
        string include = presets.Split('\n').FirstOrDefault(l => l.StartsWith("include_filter=", StringComparison.Ordinal)) ?? "";
        Program.Check("publish: the icons are wired in: Godot's icon, the window's icon on Windows, and Bones.exe's icon in the Windows export (its .ico carried in the build)",
            project.Contains("config/icon=\"res://icon.png\"", StringComparison.Ordinal)
            && project.Contains("config/windows_native_icon=\"res://icon.ico\"", StringComparison.Ordinal)
            && presets.Contains("application/icon=\"res://icon.ico\"", StringComparison.Ordinal)
            && include.Contains("icon.ico", StringComparison.Ordinal));

        string drawer = Path.Combine(repo, "tools", "icon", "make_icon.py");
        Program.Check("publish: tools/icon/make_icon.py draws both icons",
            File.Exists(drawer) && File.ReadAllText(drawer).Contains("\".ico\"", StringComparison.Ordinal));
    }

    /// <summary>A PNG's width and height from its header, or (0, 0) if it is not a PNG.</summary>
    internal static (int Width, int Height) PngSize(byte[] bytes)
    {
        byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (bytes.Length < 24 || !bytes.Take(8).SequenceEqual(signature) || Encoding.ASCII.GetString(bytes, 12, 4) != "IHDR") return (0, 0);
        static int Big(byte[] b, int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];
        return (Big(bytes, 16), Big(bytes, 20));
    }

    /// <summary>The sizes held in a Windows .ico (a width of 0 in its directory means 256), or none if it is not one.</summary>
    internal static int[] IcoSizes(byte[] bytes)
    {
        if (bytes.Length < 6 || bytes[0] != 0 || bytes[1] != 0 || bytes[2] != 1 || bytes[3] != 0) return Array.Empty<int>();
        int count = bytes[4] | (bytes[5] << 8);
        if (bytes.Length < 6 + 16 * count) return Array.Empty<int>();
        return Enumerable.Range(0, count).Select(i => bytes[6 + 16 * i] == 0 ? 256 : bytes[6 + 16 * i]).OrderBy(s => s).ToArray();
    }

    /// <summary>Write into copies of the real scans what Bones writes run from the editor, clean them, and compare.</summary>
    private static bool CleanedAsItCame(ContentPack pack, string root, out int tried)
    {
        Dictionary<string, byte[]> asItCame = new();
        foreach (Specimen scan in pack.Specimens.Where(s => !s.Generic))
        {
            string from = Path.Combine(pack.Directory, "specimens", scan.Id, "display.glb"), folder = Path.Combine(root, "packs", "trial", "specimens", scan.Id);
            if (!File.Exists(from)) continue;
            string file = Path.Combine(folder, "display.glb");
            asItCame[file] = LookedAtFromTheEditor(pack, scan, from, file);
        }
        tried = asItCame.Count;
        bool found = PackScans.Look(root, out _).Count == 2 * tried && PackScans.Run(root, clean: false) == 1;
        bool clean = PackScans.Run(root, clean: true) == 0 && PackScans.Look(root, out _).Count == 0;
        string kept = Path.Combine(root, "build", "scan-clean-backup");
        return found && clean
            && asItCame.All(f => File.ReadAllBytes(f.Key).SequenceEqual(f.Value) && !File.Exists(Path.Combine(Path.GetDirectoryName(f.Key)!, "model.json")))
            && Directory.GetFiles(kept, "display.glb", SearchOption.AllDirectories).Length == tried && Directory.GetFiles(kept, "model.json", SearchOption.AllDirectories).Length == tried;
    }

    /// <summary>
    /// Copy a scan and write into the copy what Bones writes run from the editor: three marks, one of them
    /// hidden, the scan's details, and a model.json with a mark in it. The copy as it was before is returned.
    /// </summary>
    private static byte[] LookedAtFromTheEditor(ContentPack pack, Specimen scan, string from, string to)
    {
        List<Annotation> marks = new()
        {
            new Annotation { Id = "a1", Kind = AnnotationKind.Point, Name = "Point \u00e9", Note = "A note.", Start = new double[] { 1, 1, 0 }, Colour = "#ff5a5f" },
            new Annotation { Id = "a2", Kind = AnnotationKind.Distance, Name = "Width", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 3, 4, 0 } }, Shown = false },
            new Annotation { Id = "a3", Kind = AnnotationKind.Polygon, Name = "Facet", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 4, 0, 0 }, new double[] { 4, 3, 0 } } },
        };
        byte[] asItCame = PackScans.Cleaned(File.ReadAllBytes(from));
        string folder = Path.GetDirectoryName(to)!;
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(to, asItCame);
        GlbAnnotations.Write(to, marks, null, 100.0, model: ModelRecord.Of(pack, scan, new ModelSettings()));
        File.WriteAllText(Path.Combine(folder, "model.json"), "{\"annotations\":[{\"id\":\"a1\"}]}");
        return asItCame;
    }

    /// <summary>Pack a made-up build, one of its scans looked at from the editor, and look at what is in the two downloads.</summary>
    private static bool PackedInTwo(string repo, ContentPack pack, string build, string to, out bool asItCame)
    {
        asItCame = false;
        foreach (string file in new[] { "Bones.exe", "Bones.pck", "LICENSE.txt", "readme.txt", "old.zip", "data_Bones/Bones.dll", "packs/human-adult/pack.json", "packs/human-adult/specimens/a/display.glb" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(build, file))!);
            File.WriteAllText(Path.Combine(build, file), "trial");
        }
        (Specimen scan, string from) = pack.Specimens.Where(s => !s.Generic).Select(s => (Scan: s, File: Path.Combine(pack.Directory, "specimens", s.Id, "display.glb")))
            .Where(s => File.Exists(s.File)).OrderBy(s => new FileInfo(s.File).Length).First();
        string inside = $"packs/human-adult/specimens/{scan.Id}/display.glb", copy = Path.Combine(build, inside);
        byte[] project = File.ReadAllBytes(from), came = LookedAtFromTheEditor(pack, scan, from, copy);
        bool written = PackScans.Look(build, out _).Count == 2;
        if (WindowsZips.Run(repo, new[] { build, "--out", to }) != 0) return false;
        string[] zips = Directory.GetFiles(to).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        static string[] Names(string zip) { using ZipArchive read = ZipFile.OpenRead(zip); return read.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToArray(); }
        static byte[] Entry(string zip, string name) { using ZipArchive read = ZipFile.OpenRead(zip); using Stream from = read.GetEntry(name)!.Open(); using MemoryStream all = new(); from.CopyTo(all); return all.ToArray(); }
        asItCame = written && zips.Length == 2 && Entry(zips[0], inside).SequenceEqual(came) && File.ReadAllBytes(copy).SequenceEqual(came) && File.ReadAllBytes(from).SequenceEqual(project)
            && File.ReadAllBytes(Path.Combine(build, "LICENSE.txt")).SequenceEqual(File.ReadAllBytes(Path.Combine(repo, "LICENSE.txt")))
            && File.ReadAllBytes(Path.Combine(build, "readme.txt")).SequenceEqual(File.ReadAllBytes(WindowsZips.ReadmeOf(repo)));
        return zips.Length == 2
            && Path.GetFileName(zips[0]).EndsWith("-scans.zip", StringComparison.Ordinal) && Path.GetFileName(zips[1]).EndsWith("-windows.zip", StringComparison.Ordinal)
            && Names(zips[0]).SequenceEqual(new[] { "packs/human-adult/pack.json", "packs/human-adult/specimens/a/display.glb", inside, "readme.txt" }.OrderBy(n => n, StringComparer.Ordinal))
            && Names(zips[1]).SequenceEqual(new[] { "Bones/Bones.exe", "Bones/Bones.pck", "Bones/LICENSE.txt", "Bones/data_Bones/Bones.dll", "Bones/readme.txt" });
    }
}
