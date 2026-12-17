// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones.Data;

/// <summary>What tells one state of a scan's file from another: its size and when it was last written.</summary>
public readonly record struct ScanStamp(long Length, DateTime Written)
{
    public static ScanStamp Of(string path)
    {
        try
        {
            FileInfo file = new(path);
            return file.Exists ? new ScanStamp(file.Length, file.LastWriteTimeUtc) : default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return default;
        }
    }

    public bool Exists => Length > 0;
}

/// <summary>A scan read from its file and made ready to show: its meshes, and a surface to click on.</summary>
public sealed class ReadyScan
{
    public string Path = "";
    public ScanStamp Stamp;
    public Node3D? Root;
    public string Problem = "";
    /// <summary>The surface worked out for lines and areas, when it has been; kept with the scan so it is not worked out twice.</summary>
    public SurfaceGraph? Surface;
    /// <summary>Pieces of the surface that clicks land on, still to be built. A few are built each frame while the scan is on show.</summary>
    public readonly Queue<MeshLoader.SurfacePiece> Pieces = new();

    /// <summary>Build pieces of the click surface for a few thousandths of a second. Returns true while there are more to come.</summary>
    public bool BuildSomePieces(double milliseconds = 4.0)
    {
        if (Pieces.Count == 0) return false;
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        do MeshLoader.AddPiece(Pieces.Dequeue());
        while (Pieces.Count > 0 && watch.Elapsed.TotalMilliseconds < milliseconds);
        return Pieces.Count > 0;
    }
}

/// <summary>
/// Reads scans without holding up the window. Reading a large scan and
/// preparing its surface for clicking takes from a fraction of a second
/// to a few seconds; done here, on another thread, the window stays live
/// meanwhile.
/// </summary>
public static class ScanLoader
{
    /// <summary>Read a scan and make it ready, on the long-work threads (the person is waiting for it).</summary>
    public static Task<ReadyScan> Start(string path) => LongWork.Start(() => Read(path, inBackground: true));

    /// <summary>Read a scan and make it ready, here and now.</summary>
    public static ReadyScan Read(string path, bool inBackground = false)
    {
        ReadyScan ready = new() { Path = path, Stamp = ScanStamp.Of(path) };
        TimingLog.Step step = TimingLog.Begin("read", System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? "") + "/" + System.IO.Path.GetFileName(path));
        try
        {
            ready.Root = MeshLoader.LoadGlb(path, out ready.Problem);
            if (ready.Root == null) return ready;
            step.Note = $"{ready.Stamp.Length / 1048576.0:0.0} MB, {(inBackground ? "in the background" : "on the main thread")}";
            // The surface that clicks land on is the slowest part, and the engine builds it on the
            // main thread whoever asks. Read on the spot, it is built whole, now. Read in the
            // background, it is cut into pieces here and built a piece at a time once on show.
            if (inBackground) MeshLoader.CutSurfacesToClick(ready.Root, ready.Pieces);
            else MeshLoader.AddSurfacesToClick(ready.Root);
        }
        catch (Exception e)
        {
            ready.Root = null;
            ready.Problem = $"Could not read {path} ({e.Message}).";
        }
        finally
        {
            if (ready.Root != null) step.End();
            else step.Cancel();
        }
        return ready;
    }
}

/// <summary>
/// The scans looked at most recently, kept ready so that going back to
/// one (from a bookmark, or the bone list) is immediate. Holds a handful:
/// the total is limited by the size of their files, since a scan takes
/// several times its file's size in memory.
/// </summary>
public sealed class ScanCache
{
    /// <summary>The most scans kept ready, besides the one on show.</summary>
    public int MostScans { get; set; } = 6;
    /// <summary>The most kept ready by the size of their files added together.</summary>
    public long MostBytes { get; set; } = 80L * 1024 * 1024;

    // The most recently used is last.
    private readonly List<ReadyScan> _kept = new();

    public int Count => _kept.Count;
    public bool Holds(string path) => _kept.Any(k => Same(k.Path, path));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Take a scan out to show it, if it is here and its file has not changed since it was read.</summary>
    public ReadyScan? Take(string path)
    {
        int at = _kept.FindIndex(k => Same(k.Path, path));
        if (at < 0) return null;
        ReadyScan ready = _kept[at];
        _kept.RemoveAt(at);
        if (ready.Root != null && GodotObject.IsInstanceValid(ready.Root) && ready.Stamp.Exists && ready.Stamp == ScanStamp.Of(path)) return ready;
        Free(ready);
        return null;
    }

    /// <summary>Put a scan away, ready for next time. The ones unused longest make room for it.</summary>
    public void Put(ReadyScan ready)
    {
        if (ready.Root == null || !GodotObject.IsInstanceValid(ready.Root)) return;
        Drop(ready.Path);
        // A scan whose file has gone (removed from the pack, say) is not kept.
        for (int i = _kept.Count - 1; i >= 0; i--)
        {
            if (File.Exists(_kept[i].Path)) continue;
            Free(_kept[i]);
            _kept.RemoveAt(i);
        }
        if (!ready.Stamp.Exists || ready.Stamp.Length > MostBytes) { Free(ready); return; }
        _kept.Add(ready);
        while (_kept.Count > MostScans || _kept.Sum(k => k.Stamp.Length) > MostBytes)
        {
            Free(_kept[0]);
            _kept.RemoveAt(0);
        }
    }

    /// <summary>Forget a scan: its file is about to change or go.</summary>
    public void Drop(string path)
    {
        for (int i = _kept.Count - 1; i >= 0; i--)
        {
            if (!Same(_kept[i].Path, path)) continue;
            Free(_kept[i]);
            _kept.RemoveAt(i);
        }
    }

    /// <summary>The app itself rewrote a scan's file without changing the scan (features written into it): what is kept is still good.</summary>
    public void Restamp(string path)
    {
        if (_kept.FirstOrDefault(k => Same(k.Path, path)) is { } ready) ready.Stamp = ScanStamp.Of(path);
    }

    public void Clear()
    {
        foreach (ReadyScan ready in _kept) Free(ready);
        _kept.Clear();
    }

    private static void Free(ReadyScan ready)
    {
        if (ready.Root != null && GodotObject.IsInstanceValid(ready.Root))
        {
            if (ready.Root.IsInsideTree()) ready.Root.QueueFree();
            else ready.Root.Free();
        }
        ready.Root = null;
        ready.Surface = null;
        ready.Pieces.Clear();
    }
}
