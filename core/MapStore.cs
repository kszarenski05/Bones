// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.IO;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// Colour maps kept on the computer, so that a map worked out once for a
/// scan is there at once the next time, in this sitting or a later one
/// (the viewer plan's "kept on the computer"). One small file for each
/// scan, map and level of detail, in the person's own data folder, never in
/// the pack: a value for each point of the scan's surface. A file is used
/// only when it was made by the same way of working out the map (its
/// version) for a surface of the same number of points and triangles;
/// otherwise it is worked out again and written afresh. The folder can be
/// emptied at any time: nothing else is kept there.
/// </summary>
public static class MapStore
{
    /// <summary>Raised whenever the way a map is worked out changes, so that older files are not used.</summary>
    public const int Version = 1;

    private const string Mark = "BONESMAP";

    /// <summary>The file's name for a scan, a map ("curvature-medium", "thickness") and its surface's size. Letters, digits, - and _ only.</summary>
    public static string FileName(string scanId, string map, int points, int triangles)
    {
        static string Safe(string text) => new(text.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
        return $"{Safe(scanId)}.{Safe(map)}.{points}.{triangles}.v{Version}.map";
    }

    /// <summary>A file the folder keeps: a map, a scan's surface (SurfaceStore, beside the maps), or one being written. Nothing else is counted or cleared.</summary>
    private static bool IsKept(string file) =>
        file.EndsWith(".map", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".surface", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".part", StringComparison.OrdinalIgnoreCase);

    /// <summary>How many bytes the maps and surfaces kept in a folder take (Preferences › Performance); 0 when there is no folder.</summary>
    public static long SizeOf(string folder)
    {
        if (folder.Length == 0 || !Directory.Exists(folder)) return 0;
        long bytes = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder).Where(IsKept))
            {
                try { bytes += new FileInfo(file).Length; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return bytes;
    }

    /// <summary>
    /// Clear the maps and surfaces kept in a folder (Preferences ›
    /// Performance › Clear them…): they are worked out again when they are
    /// next wanted. Only those files go; one that cannot be deleted (being
    /// written or read just then) is left. Returns how many went.
    /// </summary>
    public static int Clear(string folder)
    {
        if (folder.Length == 0 || !Directory.Exists(folder)) return 0;
        int gone = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder).Where(IsKept).ToList())
            {
                try
                {
                    File.Delete(file);
                    gone++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return gone;
    }

    /// <summary>A number of bytes as a person reads it: "412 MB", "3.5 MB", "640 KB", "nothing".</summary>
    public static string SizeWords(long bytes)
    {
        if (bytes <= 0) return "nothing";
        double megabytes = bytes / (1024.0 * 1024.0);
        if (megabytes >= 10) return $"{Math.Round(megabytes):0} MB";
        if (megabytes >= 1) return $"{megabytes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} MB";
        return $"{Math.Max(1, Math.Round(bytes / 1024.0)):0} KB";
    }

    /// <summary>Keep a map's values. Says false (and keeps nothing) when the folder cannot be written.</summary>
    public static bool Save(string folder, string name, float[] values)
    {
        if (folder.Length == 0) return false;
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name), partial = path + ".part";
            using (FileStream file = File.Create(partial))
            using (BinaryWriter writer = new(file))
            {
                writer.Write(Mark.ToCharArray());
                writer.Write(Version);
                writer.Write(values.Length);
                byte[] bytes = new byte[values.Length * 4];
                Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
                writer.Write(bytes);
            }
            File.Move(partial, path, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>A kept map's values, or null when there is none, or it is of another version or another number of points, or damaged.</summary>
    public static float[]? Load(string folder, string name, int points)
    {
        if (folder.Length == 0) return null;
        string path = Path.Combine(folder, name);
        try
        {
            if (!File.Exists(path)) return null;
            using FileStream file = File.OpenRead(path);
            using BinaryReader reader = new(file);
            if (new string(reader.ReadChars(Mark.Length)) != Mark || reader.ReadInt32() != Version) return null;
            int count = reader.ReadInt32();
            if (count != points || file.Length != Mark.Length + 8 + (long)count * 4) return null;
            byte[] bytes = reader.ReadBytes(count * 4);
            float[] values = new float[count];
            Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
            return values;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
