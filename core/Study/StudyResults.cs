// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core.Study;

/// <summary>One finished session, as the results keep it.</summary>
public sealed class SessionRecord
{
    /// <summary>The day, as yyyy-mm-dd.</summary>
    public string Day { get; set; } = "";
    /// <summary>The time it ended, as HH:mm on the person's clock.</summary>
    public string At { get; set; } = "";
    /// <summary>The saved session's name, or empty for one planned and not saved.</summary>
    public string Name { get; set; } = "";
    public int Asked { get; set; }
    public int Right { get; set; }
    /// <summary>Of the answers, how many were marked close (counted right or not).</summary>
    public int Close { get; set; }
    public double Minutes { get; set; }
    /// <summary>A Review session (what is due, then new).</summary>
    public bool Review { get; set; }
    /// <summary>Answers at the end (an exam).</summary>
    public bool Exam { get; set; }
    /// <summary>An exam paper sat (L-13): its name is the paper's.</summary>
    public bool Paper { get; set; }
}

/// <summary>One line of "See them all…": a thing known and how it has gone.</summary>
public sealed record ResultRow(string Key, string What, string Skill, int Asked, int Right, string Last, string Due, double Remembered);

/// <summary>
/// The results in words, for the Study panel's "Your results" (S1) and
/// "See them all…": the last session, what is most often missed, what has
/// not been met, what is coming up, and every thing known, weakest first.
/// </summary>
public static class StudyResults
{
    /// <summary>A day as the panel says it: today, yesterday, 3 days ago (up to a week), else "Mon 30 Nov" (with the year when it is not this year's).</summary>
    public static string When(string day, string today)
    {
        if (StudyProgress.Days(day) is not int on) return "";
        if (StudyProgress.Days(today) is not int now) return day;
        int ago = now - on;
        if (ago == 0) return "today";
        if (ago == 1) return "yesterday";
        if (ago is > 1 and < 7) return $"{ago} days ago";
        DateOnly date = DateOnly.FromDayNumber(on);
        return date.ToString(date.Year == DateOnly.FromDayNumber(now).Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>"9 of 12 · today", or empty before the first session counted.</summary>
    public static string LastSession(StudyProgress progress, string today) =>
        progress.Sessions is { Count: > 0 } sessions && sessions[^1] is { } last
            ? $"{last.Right} of {last.Asked} · {When(last.Day, today)}"
            : "";

    /// <summary>The last exam paper sat and counted: "15 of 22 · Week 6 practical"; empty before the first.</summary>
    public static string LastPaper(StudyProgress progress) =>
        progress.Sessions.LastOrDefault(s => s.Paper) is { } last ? $"{last.Right} of {last.Asked} · {last.Name}" : "";

    /// <summary>What is missed most often (most misses; then the lower share right; then the latest), or null when nothing has been missed.</summary>
    public static (string Key, string What)? MostMissed(StudyProgress progress)
    {
        var worst = progress.Items
            .Where(p => p.Value.Asked > p.Value.Right)
            .OrderByDescending(p => p.Value.Asked - p.Value.Right)
            .ThenBy(p => (double)p.Value.Right / p.Value.Asked)
            .ThenByDescending(p => StudyProgress.Days(p.Value.Last) ?? 0)
            .ThenBy(p => p.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        return worst.Value == null ? null : (worst.Key, What(worst.Key, worst.Value));
    }

    /// <summary>How many of these things (a session's every question, say) have never been met.</summary>
    public static int NotMet(StudyProgress progress, IEnumerable<string> keys) =>
        keys.Distinct().Count(key => !progress.Met(key));

    /// <summary>What is due tomorrow, and within the next seven days (tomorrow included), with an exam date's bringing forward.</summary>
    public static (int Tomorrow, int Week) ComingUp(StudyProgress progress, string today, string exam = "")
    {
        if (StudyProgress.Days(today) is not int now) return (0, 0);
        int tomorrow = 0, week = 0;
        foreach (string key in progress.Items.Keys)
        {
            if (StudyProgress.Days(progress.DueOn(key, exam)) is not int due || due <= now) continue;
            if (due == now + 1) tomorrow++;
            if (due <= now + 7) week++;
        }
        return (tomorrow, week);
    }

    /// <summary>What a thing is, in words: its name as last asked, else made from its key ("own:zygomatic:frontal_process:name" → "Frontal process").</summary>
    public static string What(string key, StudyRecord record)
    {
        if (record.Name.Trim().Length > 0) return record.Name.Trim();
        string[] parts = key.Split(':');
        string word = parts[0] switch
        {
            "own" when parts.Length >= 3 => parts[2],
            "landmark" when parts.Length >= 2 => parts[1].Contains('.') ? parts[1][(parts[1].IndexOf('.') + 1)..] : parts[1],
            _ when parts.Length >= 2 => parts[1],
            _ => key,
        };
        word = word.Replace('_', ' ').Trim();
        string what = word.Length > 0 ? char.ToUpperInvariant(word[0]) + word[1..] : key;
        return parts[0] == "side" ? what + ": its side" : what;
    }

    /// <summary>The skill a key is about, as the results name it.</summary>
    public static string SkillOf(string key)
    {
        string[] parts = key.Split(':');
        return parts[0] switch
        {
            "bone" => "which bone",
            "side" => "which side",
            "part" => "part of a bone",
            "section" => "a slice",
            "piece" => "a piece",
            "orient" => "which way up",
            "mystery" => "mystery bone",
            "label" => "label the bone",
            "landmark" or "own" or "fact" => parts[^1] switch
            {
                StudyKeys.SkillName => "name it",
                StudyKeys.SkillFind => "find it",
                StudyKeys.SkillTrace => "trace it",
                StudyKeys.SkillPaint => "paint it",
                StudyKeys.SkillLabel => "label it",
                string other when parts[0] == "fact" && StudyKinds.ById(other) is { } kind => StudyPlanner.ShortName(kind.Kind),
                string other => other,
            },
            _ => "",
        };
    }

    /// <summary>
    /// Every thing known, for "See them all…", weakest first: what is due
    /// (most overdue first), then the least likely to be remembered, then the
    /// lowest share right. <see cref="ResultRow.Remembered"/> is FSRS's chance
    /// of remembering it today (0 when never reviewed by day).
    /// </summary>
    public static List<ResultRow> Table(StudyProgress progress, string today, FsrsScheduler scheduler, string exam = "")
    {
        return progress.Items
            .Where(p => p.Value.Asked > 0)
            .Select(p => new ResultRow(p.Key, What(p.Key, p.Value), SkillOf(p.Key), p.Value.Asked, p.Value.Right, p.Value.Last, progress.DueOn(p.Key, exam),
                Math.Round(progress.Retrievability(p.Key, today, scheduler), 3)))
            .OrderBy(r => today.Length > 0 && progress.IsDue(r.Key, today, exam) ? 0 : 1)
            .ThenBy(r => StudyProgress.Days(r.Due) ?? int.MaxValue)
            .ThenBy(r => r.Remembered > 0 ? r.Remembered : 2)
            .ThenBy(r => (double)r.Right / r.Asked)
            .ThenBy(r => r.Key, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>
/// The scans a study session can draw on, from what the app holds about each
/// (the collection's records, the person's ratings and colour codes, each
/// scan's settings and features): every scan of a known bone that is not
/// ignored, in the collection's order.
/// </summary>
public static class StudyScans
{
    /// <param name="settings">A scan's settings in force (its side basis, whether it is set up), or null.</param>
    /// <param name="features">Every feature on a scan: those that ship with it, then the person's own.</param>
    public static List<StudyScan> From(ContentPack pack, ScanMarks? marks, Func<Specimen, ModelSettings?> settings, Func<Specimen, IReadOnlyList<Annotation>> features)
    {
        List<StudyScan> scans = new();
        foreach (Specimen specimen in pack.Specimens)
        {
            if (pack.BoneById(specimen.Bone) is not { } bone) continue;
            if (marks != null && marks.Ignored.Contains(specimen.Id)) continue;
            // A generic model is for finding and looking at a bone, not for study (D-300).
            if (specimen.Generic) continue;
            ModelSettings? set = settings(specimen);
            scans.Add(new StudyScan
            {
                Specimen = specimen,
                Bone = bone,
                SideBasis = set?.SideBasis ?? "",
                Features = features(specimen),
                Own = pack.IsOwn(specimen),
                Rating = marks?.RatingOf(specimen.Id) ?? 0,
                Codes = marks?.CodesOn(specimen.Id).Select(c => c.Id).ToList() ?? new List<string>(),
                SetUp = set?.IsOriented == true,
            });
        }
        return scans;
    }
}
