// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Bones.Core.Study;

namespace Bones.Core.Pieces;

/// <summary>
/// How a Refit puzzle went: the time the window kept, the pieces moved and
/// turned, the hints asked for, and the cuts (seed and draw) so the same
/// pieces can be made again.
/// </summary>
public sealed class RefitScore
{
    public double Seconds { get; set; }
    public int Moves { get; set; }
    public int Turns { get; set; }
    public int Hints { get; set; }
    public int Seed { get; set; }
    public int Draw { get; set; }
    public DateTimeOffset When { get; set; }

    /// <summary>
    /// Is <paramref name="a"/> better than <paramref name="b"/>? Fewer hints
    /// first, then less time (the plan's order: hints, then time), then
    /// fewer moves, then fewer turns; a tie is not better.
    /// </summary>
    public static bool Better(RefitScore a, RefitScore b)
    {
        if (a.Hints != b.Hints) return a.Hints < b.Hints;
        if (a.Seconds != b.Seconds) return a.Seconds < b.Seconds;
        if (a.Moves != b.Moves) return a.Moves < b.Moves;
        return a.Turns < b.Turns;
    }

    public RefitScore Copy() => (RefitScore)MemberwiseClone();
}

/// <summary>A puzzle as it ended (or stands): which scan, the way it was cut, the pieces asked for, the rules, the score, and whether every piece was joined.</summary>
public sealed record RefitResult(string Scan, string Way, int Pieces, bool Turned, Nearness Near, RefitScore Score, bool Finished);

/// <summary>The best result kept for one puzzle (a scan, a way, a number of pieces, turned or only moved, a "near enough"), and how many times it was finished.</summary>
public sealed class RefitKept
{
    public string Scan { get; set; } = "";
    public string Way { get; set; } = "";
    public int Pieces { get; set; }
    public bool Turned { get; set; }
    /// <summary>close, normal or loose.</summary>
    public string Near { get; set; } = "normal";
    public int Finished { get; set; }
    public RefitScore Best { get; set; } = new();

    public bool Is(string scan, string way, int pieces, bool turned, Nearness near) =>
        Scan == scan && Way == way && Pieces == pieces && Turned == turned && RefitRules.FromWord(Near) == near;
}

/// <summary>
/// The best Refit results on this computer, kept in the person's own data
/// folder (%APPDATA%\Bones\refit.json; nothing in the pack): for each
/// puzzle the best result and how many times it was finished. Only a
/// finished puzzle is kept.
/// </summary>
public sealed class RefitBest
{
    public const string FileName = "refit.json";

    public List<RefitKept> Puzzles { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The file in a person's data folder.</summary>
    public static string PathIn(string userDataFolder) => Path.Combine(userDataFolder, FileName);

    /// <summary>Read the best results. A missing file is none. A damaged one is none and a reason, with the damaged file copied aside first.</summary>
    public static RefitBest Load(string path, out string problem)
    {
        problem = "";
        if (path.Length == 0 || !File.Exists(path)) return new RefitBest();
        try
        {
            RefitBest best = JsonSerializer.Deserialize<RefitBest>(File.ReadAllText(path), Options) ?? new RefitBest();
            best.Puzzles = (best.Puzzles ?? new()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Scan) && !string.IsNullOrWhiteSpace(p.Way) && p.Pieces >= 1 && p.Best != null).ToList();
            foreach (RefitKept kept in best.Puzzles)
            {
                kept.Near = RefitRules.Word(RefitRules.FromWord(kept.Near));
                kept.Finished = Math.Max(1, kept.Finished);
                kept.Best.Seconds = double.IsFinite(kept.Best.Seconds) ? Math.Max(0, kept.Best.Seconds) : 0;
                kept.Best.Moves = Math.Max(0, kept.Best.Moves);
                kept.Best.Turns = Math.Max(0, kept.Best.Turns);
                kept.Best.Hints = Math.Max(0, kept.Best.Hints);
            }
            // One entry for each puzzle: should a file hold two, the better is kept and their counts added.
            best.Puzzles = best.Puzzles
                .GroupBy(p => (p.Scan, p.Way, p.Pieces, p.Turned, p.Near))
                .Select(g =>
                {
                    RefitKept first = g.Aggregate((a, b) => RefitScore.Better(b.Best, a.Best) ? b : a);
                    first.Finished = g.Sum(p => p.Finished);
                    return first;
                })
                .ToList();
            return best;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = "The best Refit results could not be read: " + e.Message;
            try
            {
                File.Copy(path, path + ".damaged", overwrite: true);
            }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return new RefitBest();
        }
    }

    public void Save(string path)
    {
        if (path.Length == 0) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".writing";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Options).Replace("\r\n", "\n") + "\n");
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The best kept for a puzzle, or null when it has not been finished on this computer.</summary>
    public RefitKept? Of(string scan, string way, int pieces, bool turned, Nearness near) =>
        Puzzles.FirstOrDefault(p => p.Is(scan, way, pieces, turned, near));

    /// <summary>Every puzzle finished on a scan, fewest pieces first.</summary>
    public IReadOnlyList<RefitKept> OfScan(string scan) =>
        Puzzles.Where(p => p.Scan == scan).OrderBy(p => p.Way, StringComparer.Ordinal).ThenBy(p => p.Pieces).ThenBy(p => p.Turned).ThenBy(p => RefitRules.FromWord(p.Near)).ToList();

    /// <summary>
    /// Keep a result: a finished puzzle is counted, and becomes the best
    /// when there was none or it is better (<see cref="RefitScore.Better"/>).
    /// True when it is the new best. An unfinished one is not kept.
    /// </summary>
    public bool Record(RefitResult result)
    {
        if (!result.Finished || string.IsNullOrWhiteSpace(result.Scan)) return false;
        RefitKept? kept = Of(result.Scan, result.Way, result.Pieces, result.Turned, result.Near);
        if (kept == null)
        {
            Puzzles.Add(new RefitKept
            {
                Scan = result.Scan, Way = result.Way, Pieces = result.Pieces, Turned = result.Turned,
                Near = RefitRules.Word(result.Near), Finished = 1, Best = result.Score.Copy(),
            });
            return true;
        }
        kept.Finished++;
        if (!RefitScore.Better(result.Score, kept.Best)) return false;
        kept.Best = result.Score.Copy();
        return true;
    }
}
