// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Bones.Core.Import;

/// <summary>The units a scan file says its measurements are in, when it says: mm, cm, m or in; empty when it does not.</summary>
public sealed record StatedUnits(string Units, string Where)
{
    public static readonly StatedUnits None = new("", "");
    public bool Known => Units.Length > 0;
}

/// <summary>
/// Looks in a scan file for a statement of its units. Most scan files do
/// not say. Those that can: glTF, whose standard fixes the unit as the
/// metre; and OBJ, PLY and STL files whose writer left a note in the
/// comments or the header ("# Units: mm", "comment units millimeters",
/// "UNITS=mm"). A statement found here is still only what the file claims:
/// whoever uses it checks that it gives a believable size.
/// </summary>
public static class UnitsInFile
{
    // "units: mm", "Units = millimeters", "unit mm", "UNITS=MM", "in millimetres"
    private static readonly Regex Statement = new(
        @"\bunits?\b\s*(?:of\s+measure(?:ment)?\s*)?[:=]?\s*(?:(?:are|is)\s+)?(?:in\s+)?\(?(millimet(?:er|re)s?|centimet(?:er|re)s?|met(?:er|re)s?|inch(?:es)?|mm|cm|m|in)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The short name the rest of the app uses for a unit however it is spelt, or empty if it is not one the app knows.</summary>
    public static string ShortName(string units)
    {
        string u = units.Trim().ToLowerInvariant();
        if (u is "mm" or "millimetre" or "millimetres" or "millimeter" or "millimeters") return "mm";
        if (u is "cm" or "centimetre" or "centimetres" or "centimeter" or "centimeters") return "cm";
        if (u is "m" or "metre" or "metres" or "meter" or "meters") return "m";
        if (u is "in" or "inch" or "inches") return "in";
        return "";
    }

    /// <summary>The full word for a unit: "millimetres" for "mm".</summary>
    public static string Word(string units) => ShortName(units) switch
    {
        "mm" => "millimetres",
        "cm" => "centimetres",
        "m" => "metres",
        "in" => "inches",
        _ => units.Trim(),
    };

    /// <summary>What a line of text says about units, if anything.</summary>
    public static string InText(string text)
    {
        Match match = Statement.Match(text);
        return match.Success ? ShortName(match.Groups[1].Value) : "";
    }

    /// <summary>Look in a scan file for a statement of its units. Never throws: a file that cannot be read states nothing.</summary>
    public static StatedUnits Find(string path)
    {
        try
        {
            if (!File.Exists(path)) return StatedUnits.None;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".glb":
                case ".gltf":
                    return new StatedUnits("m", "glTF files are in metres by their standard");
                case ".obj":
                    return InComments(path, line => line.StartsWith('#'), 400, "a comment in the file says");
                case ".ply":
                    return InPlyHeader(path);
                case ".stl":
                    return InStlHeader(path);
                default:
                    return StatedUnits.None;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return StatedUnits.None;
        }
    }

    private static StatedUnits InComments(string path, Func<string, bool> isComment, int lines, string where)
    {
        using StreamReader reader = new(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16);
        for (int i = 0; i < lines; i++)
        {
            string? line = reader.ReadLine();
            if (line == null) break;
            // A line too long to be a comment someone wrote is not read as one.
            if (line.Length > 400) continue;
            string trimmed = line.TrimStart();
            if (!isComment(trimmed)) continue;
            string units = InText(trimmed);
            if (units.Length > 0) return new StatedUnits(units, $"{where} {Word(units)}");
        }
        return StatedUnits.None;
    }

    private static StatedUnits InPlyHeader(string path)
    {
        // The header is text even in a binary PLY, and ends at "end_header".
        using FileStream stream = File.OpenRead(path);
        byte[] buffer = new byte[(int)Math.Min(stream.Length, 64 * 1024)];
        int read = stream.Read(buffer, 0, buffer.Length);
        string head = Encoding.ASCII.GetString(buffer, 0, read);
        int end = head.IndexOf("end_header", StringComparison.Ordinal);
        if (end >= 0) head = head[..end];
        foreach (string raw in head.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("comment", StringComparison.OrdinalIgnoreCase) && !line.StartsWith("obj_info", StringComparison.OrdinalIgnoreCase)) continue;
            string units = InText(line);
            if (units.Length > 0) return new StatedUnits(units, $"a comment in the file's header says {Word(units)}");
        }
        return StatedUnits.None;
    }

    private static StatedUnits InStlHeader(string path)
    {
        // A binary STL starts with 80 bytes its writer may fill with anything; a text STL with "solid" and a name.
        using FileStream stream = File.OpenRead(path);
        byte[] buffer = new byte[(int)Math.Min(stream.Length, 256)];
        int read = stream.Read(buffer, 0, buffer.Length);
        StringBuilder text = new();
        for (int i = 0; i < Math.Min(read, 80); i++) text.Append(buffer[i] is >= 32 and < 127 ? (char)buffer[i] : ' ');
        string head = text.ToString();
        if (head.TrimStart().StartsWith("solid", StringComparison.OrdinalIgnoreCase))
        {
            // The first line of a text STL, to its end.
            string all = Encoding.ASCII.GetString(buffer, 0, read);
            int lineEnd = all.IndexOf('\n');
            head = lineEnd >= 0 ? all[..lineEnd] : all;
        }
        string units = InText(head);
        return units.Length > 0 ? new StatedUnits(units, $"the file's header says {Word(units)}") : StatedUnits.None;
    }
}
