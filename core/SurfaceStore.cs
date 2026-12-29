// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

/// <summary>
/// A scan's surface (SurfaceGraph) kept on the computer, the way MapStore
/// keeps maps (R-40): built once, it is read back the next time in a
/// fraction of the time. One file per scan, beside the maps in the person's
/// own data folder, never in the pack. A file is used only when it was made
/// by the same way of building (its version) from the very same points,
/// triangles and normals (a fingerprint of them is kept in it), and when
/// its contents are whole (a checksum of them is kept too); otherwise the
/// surface is built again and the file written afresh, through a ".part"
/// file and a rename. The folder can be emptied at any time.
/// </summary>
public static class SurfaceStore
{
    /// <summary>Raised whenever the way a surface is built changes, so that older files are not used.</summary>
    public const int Version = 1;

    private const string Mark = "BONESSRF";
    private const int HeadBytes = 8 + 4 + 8 + 8 + 4 * 4;

    /// <summary>The file's name for a scan, from the number of its vertices and corners as given. Letters, digits, - and _ only, as for maps.</summary>
    public static string FileName(string scanId, int vertices, int corners)
    {
        static string Safe(string text) => new(text.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
        return $"{Safe(scanId)}.surface.{vertices}.{corners}.v{Version}.surface";
    }

    /// <summary>A fingerprint of what a surface is built from: its points, corners and normals (or that it has none).</summary>
    public static ulong Fingerprint(float[] positions, int[] indices, float[]? normals)
    {
        ulong hash = Combine(14695981039346656037UL, Checksum(positions));
        hash = Combine(hash, Checksum(indices));
        hash = Combine(hash, normals == null ? 0x6e6f6e65UL : Checksum(normals));
        return hash;
    }

    /// <summary>Get the surface for a scan: read back when it is kept and good, else built and then kept. fromStore says which.</summary>
    public static SurfaceGraph Get(string folder, string scanId, float[] positions, int[] indices, float[]? normals, out bool fromStore, CancellationToken cancel = default)
    {
        fromStore = false;
        if (folder.Length == 0 || scanId.Length == 0) return new SurfaceGraph(positions, indices, normals, cancel);
        ulong fingerprint = Fingerprint(positions, indices, normals);
        string name = FileName(scanId, positions.Length / 3, indices.Length);
        if (Load(folder, name, fingerprint, cancel) is { } kept)
        {
            fromStore = true;
            return kept;
        }
        SurfaceGraph built = new(positions, indices, normals, cancel);
        Save(folder, name, built, fingerprint);
        return built;
    }

    /// <summary>Keep a surface. Says false (and keeps nothing) when the folder cannot be written.</summary>
    public static bool Save(string folder, string name, SurfaceGraph surface, ulong fingerprint)
    {
        if (folder.Length == 0) return false;
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name), partial = path + ".part";
            float[] positions = surface.Positions, normals = surface.Normals;
            int[] weld = surface.Weld, triangles = surface.TrianglesForCutting, edgeStart = surface.EdgeStart, edgeTo = surface.EdgeTo;
            ulong sum = Combine(Combine(Combine(Combine(Combine(Combine(14695981039346656037UL,
                Checksum(positions)), Checksum(weld)), Checksum(normals)), Checksum(triangles)), Checksum(edgeStart)), Checksum(edgeTo));
            using (FileStream file = File.Create(partial))
            using (BinaryWriter writer = new(file))
            {
                writer.Write(Mark.ToCharArray());
                writer.Write(Version);
                writer.Write(fingerprint);
                writer.Write(sum);
                writer.Write(weld.Length);
                writer.Write(positions.Length / 3);
                writer.Write(triangles.Length);
                writer.Write(edgeTo.Length);
                writer.Write(MemoryMarshal.AsBytes(positions.AsSpan()));
                writer.Write(MemoryMarshal.AsBytes(weld.AsSpan()));
                writer.Write(MemoryMarshal.AsBytes(normals.AsSpan()));
                writer.Write(MemoryMarshal.AsBytes(triangles.AsSpan()));
                writer.Write(MemoryMarshal.AsBytes(edgeStart.AsSpan()));
                writer.Write(MemoryMarshal.AsBytes(edgeTo.AsSpan()));
            }
            File.Move(partial, path, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>A kept surface, or null when there is none, or it is of another version or other points, or damaged.</summary>
    public static SurfaceGraph? Load(string folder, string name, ulong fingerprint, CancellationToken cancel = default)
    {
        if (folder.Length == 0) return null;
        string path = Path.Combine(folder, name);
        try
        {
            if (!File.Exists(path)) return null;
            using FileStream file = File.OpenRead(path);
            using BinaryReader reader = new(file);
            if (file.Length < HeadBytes || new string(reader.ReadChars(Mark.Length)) != Mark || reader.ReadInt32() != Version) return null;
            if (reader.ReadUInt64() != fingerprint) return null;
            ulong sum = reader.ReadUInt64();
            int vertices = reader.ReadInt32(), points = reader.ReadInt32(), corners = reader.ReadInt32(), edges = reader.ReadInt32();
            if (vertices < 0 || points < 0 || corners < 0 || edges < 0) return null;
            long expected = HeadBytes + 4L * (points * 3L + vertices + points * 3L + corners + points + 1L + edges);
            if (file.Length != expected) return null;
            float[] positions = new float[points * 3], normals = new float[points * 3];
            int[] weld = new int[vertices], triangles = new int[corners], edgeStart = new int[points + 1], edgeTo = new int[edges];
            ReadInto(reader, MemoryMarshal.AsBytes(positions.AsSpan()));
            ReadInto(reader, MemoryMarshal.AsBytes(weld.AsSpan()));
            ReadInto(reader, MemoryMarshal.AsBytes(normals.AsSpan()));
            ReadInto(reader, MemoryMarshal.AsBytes(triangles.AsSpan()));
            ReadInto(reader, MemoryMarshal.AsBytes(edgeStart.AsSpan()));
            ReadInto(reader, MemoryMarshal.AsBytes(edgeTo.AsSpan()));
            ulong found = Combine(Combine(Combine(Combine(Combine(Combine(14695981039346656037UL,
                Checksum(positions)), Checksum(weld)), Checksum(normals)), Checksum(triangles)), Checksum(edgeStart)), Checksum(edgeTo));
            if (found != sum) return null;
            // Whole, but still sound? Every number must point inside what it numbers.
            if (edgeStart[0] != 0 || edgeStart[points] != edges) return null;
            for (int i = 0; i < points; i++) if (edgeStart[i + 1] < edgeStart[i]) return null;
            if (weld.Any(p => p < 0 || p >= points) || triangles.Any(p => p < 0 || p >= points) || edgeTo.Any(p => p < 0 || p >= points)) return null;
            cancel.ThrowIfCancellationRequested();
            return new SurfaceGraph(positions, weld, normals, triangles, edgeStart, edgeTo, cancel);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void ReadInto(BinaryReader reader, Span<byte> into)
    {
        while (into.Length > 0)
        {
            int read = reader.Read(into);
            if (read <= 0) throw new EndOfStreamException();
            into = into[read..];
        }
    }

    /// <summary>A checksum of an array's bytes, worked out a megabyte at a time in parallel and the parts combined in order.</summary>
    private static ulong Checksum<T>(T[] values) where T : struct
    {
        int bytes = MemoryMarshal.AsBytes(values.AsSpan()).Length;
        const int Piece = 1 << 20;
        int pieces = Math.Max(1, (bytes + Piece - 1) / Piece);
        ulong[] parts = new ulong[pieces];
        Parallel.For(0, pieces, LongWork.Options(), k =>
        {
            ReadOnlySpan<byte> all = MemoryMarshal.AsBytes(values.AsSpan());
            ReadOnlySpan<byte> part = all.Slice(k * Piece, Math.Min(Piece, all.Length - k * Piece));
            ulong hash = 14695981039346656037UL;
            foreach (byte b in part) hash = (hash ^ b) * 1099511628211UL;
            parts[k] = hash;
        });
        ulong total = (ulong)bytes;
        foreach (ulong part in parts) total = Combine(total, part);
        return total;
    }

    private static ulong Combine(ulong hash, ulong part) => (hash ^ part) * 1099511628211UL + 0x9E3779B97F4A7C15UL;
}
