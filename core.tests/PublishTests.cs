// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace Bones.Core.Tests;

/// <summary>
/// What is published: the collection's scan files hold only what came with
/// them. Bones run from the Godot editor writes a block of the scan's details,
/// and any marks, into a scan's display.glb when it is shown; marks and renamed
/// view directions go into a model.json beside it. Before publishing,
/// tools/scans/clean_pack_scans.py --clean takes them out.
/// </summary>
internal static class PublishTests
{
    private static readonly string[] Markers = { "bones_annotations", "bones_feature", "KHR_node_visibility" };
    private static readonly Dictionary<string, string> DefaultLabels = new()
    {
        ["anterior"] = "Anterior", ["posterior"] = "Posterior", ["superior"] = "Superior", ["inferior"] = "Inferior", ["right"] = "Right", ["left"] = "Left",
    };

    internal static void Run(string repo)
    {
        List<string> found = new();
        int glbs = 0;
        foreach (string folder in Directory.Exists(Path.Combine(repo, "packs")) ? Directory.GetDirectories(Path.Combine(repo, "packs")) : Array.Empty<string>())
        {
            string specimens = Path.Combine(folder, "specimens");
            if (!Directory.Exists(specimens)) continue;
            foreach (string scan in Directory.GetDirectories(specimens).OrderBy(d => d, StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(repo, scan).Replace('\\', '/');
                string glb = Path.Combine(scan, "display.glb"), settings = Path.Combine(scan, "model.json");
                if (File.Exists(glb))
                {
                    glbs++;
                    string json = GlbJson(glb);
                    string[] held = Markers.Where(m => json.Contains(m, StringComparison.Ordinal)).ToArray();
                    if (held.Length > 0) found.Add($"{relative}/display.glb holds {string.Join(", ", held)}");
                }
                if (File.Exists(settings) && SettingsProblems(File.ReadAllText(settings)) is { Count: > 0 } problems)
                    found.Add($"{relative}/model.json holds {string.Join(", ", problems)}");
            }
        }
        foreach (string line in found.Take(20)) Console.WriteLine("  not as it came: " + line);
        if (found.Count > 0) Console.WriteLine("  to clean them: python tools/scans/clean_pack_scans.py --clean");
        Program.Check($"publish: the collection's {glbs} scan files hold only what came with them: no details block, no marks, no renamed view directions{(found.Count > 0 ? $" ({found.Count} do not)" : "")}",
            glbs > 0 && found.Count == 0);

        Program.Check("publish: the check finds marks and renamed view directions in a model.json, and passes one with the default directions and a scale only",
            SettingsProblems("{\"labels\":{\"right\":\"Medial\",\"left\":\"Lateral\"},\"annotations\":[{\"id\":\"a1\"}]}").Count == 2
            && SettingsProblems("{\"notOnScan\":[\"x\"]}").Count == 1
            && SettingsProblems("{\"labels\":{\"anterior\":\"Anterior\",\"right\":\"Right\"},\"annotations\":[],\"scale\":{\"units\":\"mm\"}}").Count == 0);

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

    /// <summary>The JSON part of a binary glTF file, or "" if the file is not one.</summary>
    internal static string GlbJson(string path)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] head = new byte[20];
        if (stream.Read(head, 0, 20) < 20 || Encoding.ASCII.GetString(head, 0, 4) != "glTF") return "";
        int length = BitConverter.ToInt32(head, 12);
        byte[] json = new byte[length];
        int read = 0;
        while (read < length && stream.Read(json, read, length - read) is var n && n > 0) read += n;
        return Encoding.UTF8.GetString(json, 0, read);
    }

    /// <summary>What a scan's model.json holds that did not come with the scan: marks, "not on this scan", renamed view directions.</summary>
    internal static List<string> SettingsProblems(string text)
    {
        List<string> problems = new();
        if (JsonNode.Parse(text) is not JsonObject root) return problems;
        if (root["annotations"] is JsonArray { Count: > 0 } marks) problems.Add($"{marks.Count} marks");
        if (root["notOnScan"] is JsonArray { Count: > 0 }) problems.Add("a \"not on this scan\" list");
        if (root["labels"] is JsonObject labels && DefaultLabels.Any(d => labels[d.Key] is JsonValue v && v.GetValue<string>() != d.Value)) problems.Add("renamed view directions");
        return problems;
    }
}
