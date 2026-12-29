// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Bones.Core;

/// <summary>
/// A log of how long each step of long work took (R-40: measure first), so
/// that work goes where the time really is on the person's own computer:
/// reading a scan, building its surface, the box tree, each map, and
/// sending a map to the graphics card. One line per step, with the time it
/// took, the processor time the whole program used meanwhile, and that as
/// a share of all the computer's processors. Written to "timing.log" in the
/// person's data folder ("logs"); when that passes a megabyte it becomes
/// "timing.old.log" and a new one starts. Nothing is written when no folder
/// is set (tests). The last lines are also kept in memory.
/// </summary>
public static class TimingLog
{
    /// <summary>The log's own name, and the one the last full log is kept under.</summary>
    public const string FileName = "timing.log", OldFileName = "timing.old.log";

    /// <summary>When the log passes this size it is set aside and a new one started.</summary>
    public const long MostBytes = 1024 * 1024;

    /// <summary>The words at the head of a new log: what each column holds.</summary>
    public const string Heading = "when\tstep\tscan\tpoints\ttriangles\tseconds\tprocessor seconds\tprocessor use %\tthreads\tnote";

    private static readonly object Gate = new();
    private static readonly List<string> Kept = new();
    private const int MostKept = 200;

    /// <summary>The folder the log is written to; empty for none.</summary>
    public static string Folder { get; set; } = "";

    /// <summary>The last lines written (newest last), whether or not a folder is set.</summary>
    public static IReadOnlyList<string> Recent
    {
        get { lock (Gate) return Kept.ToArray(); }
    }

    /// <summary>Start timing a step. Dispose (or End) it when the step is done; Cancel if it did not finish.</summary>
    public static Step Begin(string step, string scan = "", int points = 0, int triangles = 0) => new(step, scan, points, triangles);

    /// <summary>Write one step's line.</summary>
    public static string Write(string step, string scan, int points, int triangles, double seconds, double processorSeconds, string note = "")
    {
        int processors = Math.Max(1, Environment.ProcessorCount);
        double use = seconds > 0 ? 100 * processorSeconds / (seconds * processors) : 0;
        static string Clean(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        string line = string.Join("\t",
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), Clean(step), Clean(scan),
            points.ToString(CultureInfo.InvariantCulture), triangles.ToString(CultureInfo.InvariantCulture),
            seconds.ToString("0.000", CultureInfo.InvariantCulture), processorSeconds.ToString("0.000", CultureInfo.InvariantCulture),
            use.ToString("0", CultureInfo.InvariantCulture), LongWork.Threads.ToString(CultureInfo.InvariantCulture), Clean(note));
        lock (Gate)
        {
            Kept.Add(line);
            if (Kept.Count > MostKept) Kept.RemoveRange(0, Kept.Count - MostKept);
            string folder = Folder;
            if (folder.Length == 0) return line;
            try
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, FileName);
                FileInfo info = new(path);
                if (info.Exists && info.Length > MostBytes) File.Move(path, Path.Combine(folder, OldFileName), overwrite: true);
                bool fresh = !File.Exists(path);
                using StreamWriter writer = new(path, append: true);
                if (fresh) writer.WriteLine(Heading);
                writer.WriteLine(line);
            }
            catch (Exception)
            {
                // A log that cannot be written is not worth stopping for.
            }
        }
        return line;
    }

    /// <summary>One step being timed.</summary>
    public sealed class Step : IDisposable
    {
        private readonly string _step, _scan;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly TimeSpan _processorAtStart = ProcessorTime();
        private bool _done;

        /// <summary>Said at the end of the line, for what the step found (read from the computer, say).</summary>
        public string Note { get; set; } = "";
        public int Points { get; set; }
        public int Triangles { get; set; }

        internal Step(string step, string scan, int points, int triangles)
        {
            _step = step;
            _scan = scan;
            Points = points;
            Triangles = triangles;
        }

        public double Seconds => _clock.Elapsed.TotalSeconds;

        /// <summary>The step is done: write its line (once).</summary>
        public void End(string? note = null)
        {
            if (_done) return;
            _done = true;
            Write(_step, _scan, Points, Triangles, _clock.Elapsed.TotalSeconds, (ProcessorTime() - _processorAtStart).TotalSeconds, note ?? Note);
        }

        /// <summary>The step did not finish: write nothing.</summary>
        public void Cancel() => _done = true;

        public void Dispose() => End();
    }

    private static TimeSpan ProcessorTime()
    {
        try
        {
            using Process self = Process.GetCurrentProcess();
            return self.TotalProcessorTime;
        }
        catch (Exception)
        {
            return TimeSpan.Zero;
        }
    }
}
