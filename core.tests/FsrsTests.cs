// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for review spread over days (L-04, D-215): the C# port of FSRS
/// against values from the reference library (py-fsrs 6.3.4, MIT), the
/// rating worked out from an answer, and a person's results keeping each
/// thing's memory and the day it is due.
/// </summary>
public static class FsrsTests
{
    public static void Run()
    {
        AgainstTheReference();
        Ratings();
        KeptWithResults();
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1.0, Math.Abs(b));

    private static void AgainstTheReference()
    {
        List<string> wrong = new();
        int reviews = 0;
        for (int c = 0; c < FsrsReference.Cards.Length; c++)
        {
            (double retention, var rows) = FsrsReference.Cards[c];
            FsrsScheduler scheduler = new(retention);
            double? stability = null, difficulty = null;
            int lastDay = 0;
            foreach ((int rating, int day, double s, double d, int due) in rows)
            {
                (double gotS, double gotD, int interval) = scheduler.Review(stability, difficulty, day - lastDay, (Rating)rating);
                reviews++;
                if (!Near(gotS, s) || !Near(gotD, d) || day + interval != due)
                    wrong.Add($"card {c} day {day}: S {gotS} for {s}, D {gotD} for {d}, due {day + interval} for {due}");
                (stability, difficulty, lastDay) = (gotS, gotD, day);
            }
        }
        Check($"FSRS: {FsrsReference.Cards.Length} cards and {reviews} reviews give the reference library's stability, difficulty and due day (retention 90 % and 85 %; again, hard, good and easy; the same day twice; long gaps){(wrong.Count > 0 ? ": " + string.Join("; ", wrong.Take(4)) : "")}",
            wrong.Count == 0 && reviews >= 40);
        FsrsScheduler plain = new();
        (double good, _, _) = plain.Review(null, null, 0, Rating.Good);
        Check("FSRS: the chance of remembering falls with the days as the reference library gives it, 90 % at the stability",
            FsrsReference.Retrievability.All(r => Near(plain.Retrievability(good, r.Days), r.Retrievability)) && Near(plain.Retrievability(10, 10), 0.9));
        Check("FSRS: asking to remember more brings things back sooner; never under a day",
            new FsrsScheduler(0.95).NextInterval(10) < new FsrsScheduler(0.9).NextInterval(10) && new FsrsScheduler(0.9).NextInterval(10) < new FsrsScheduler(0.8).NextInterval(10)
            && plain.NextInterval(0.001) == 1);
    }

    private static void Ratings()
    {
        List<NameEntry> names = new() { new("clavicle", "Clavicle", "Collar bone"), new("humerus", "Humerus") };
        Check("FSRS rating: wrong or skipped is again; right after a hint, a second try, slowly or unsure is hard; right is good; right quickly (and sure, if asked) is easy",
            StudyRating.Of(false) == Rating.Again && StudyRating.Of(false, quick: true, sure: true) == Rating.Again
            && StudyRating.Of(true, hard: true) == Rating.Hard && StudyRating.Of(true, sure: false) == Rating.Hard && StudyRating.Of(true, quick: true, sure: false) == Rating.Hard
            && StudyRating.Of(true) == Rating.Good && StudyRating.Of(true, quick: true) == Rating.Easy && StudyRating.Of(true, quick: true, sure: true) == Rating.Easy);
        Check("FSRS rating: a typed answer refused is again; accepted with a spelling slip, hard; spelt right, good",
            StudyRating.Of(AnswerMatcher.Judge("femur", "clavicle", names, Spelling.Close)) == Rating.Again
            && StudyRating.Of(AnswerMatcher.Judge("clavical", "clavicle", names, Spelling.Close)) == Rating.Hard
            && StudyRating.Of(AnswerMatcher.Judge("collar bone", "clavicle", names, Spelling.Close)) == Rating.Good
            && StudyRating.Of(AnswerMatcher.Judge("clavical", "clavicle", names, Spelling.Exact)) == Rating.Again);
    }

    private static void KeptWithResults()
    {
        FsrsScheduler scheduler = new();
        StudyProgress progress = new();
        progress.Review("bone:clavicle", Rating.Good, "2026-12-01", "c1", scheduler);
        StudyRecord first = progress.Items["bone:clavicle"];
        bool afterFirst = Near(first.Stability, 2.3065) && first.Due == "2026-12-03" && first.Asked == 1 && first.Right == 1 && first.Scans.SequenceEqual(new[] { "c1" });
        bool dueCounted = !progress.IsDue("bone:clavicle", "2026-12-02") && progress.IsDue("bone:clavicle", "2026-12-03") && progress.DueCount("2026-12-04") == 1
            && progress.DueCount("2026-12-02") == 0 && !progress.IsDue("never", "2026-12-04");
        progress.Review("bone:clavicle", Rating.Good, "2026-12-04", "c2", scheduler);
        // As the reference library: good on day 0, good three days later.
        (double s2, double d2, int i2) = scheduler.Review(2.3065, 2.118103970459016, 3, Rating.Good);
        StudyRecord second = progress.Items["bone:clavicle"];
        bool afterSecond = Near(second.Stability, s2) && Near(second.Difficulty, d2) && second.Due == StudyProgress.DayText(StudyProgress.Days("2026-12-04")!.Value + i2) && second.Lapses == 0;
        progress.Review("bone:clavicle", Rating.Again, "2026-12-30", "c1", scheduler);
        bool lapse = progress.Items["bone:clavicle"].Lapses == 1 && progress.Items["bone:clavicle"].Right == 2 && progress.Items["bone:clavicle"].Asked == 3;
        Check($"FSRS kept: each answer moves the thing's memory on and sets the day it is due; it is counted due from that day; forgetting it once known counts a lapse (first {afterFirst}, due {dueCounted}, second {afterSecond}, lapse {lapse})",
            afterFirst && dueCounted && afterSecond && lapse);

        string folder = Path.Combine(Path.GetTempPath(), "bones-fsrs-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string file = Path.Combine(folder, "study.json");
            progress.Save(file);
            StudyProgress back = StudyProgress.Load(file, out string problem);
            StudyRecord kept = back.Items["bone:clavicle"];
            Check("FSRS kept: the memory and the due day are saved with the results and read back",
                problem.Length == 0 && Near(kept.Stability, progress.Items["bone:clavicle"].Stability) && Near(kept.Difficulty, progress.Items["bone:clavicle"].Difficulty)
                && kept.Due == progress.Items["bone:clavicle"].Due && kept.Lapses == 1);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }

        Question question = new() { Kind = QuestionKind.NameBone, Key = "bone:humerus", SpecimenId = "h1", Choices = new[] { "Humerus", "Femur" }, Correct = 0 };
        StudyProgress fromSession = new();
        StudySession session = new(new[] { question, question }, fromSession, "2026-12-02");
        session.AnswerRated(true, Rating.Hard);
        bool hardKept = Near(fromSession.Items["bone:humerus"].Stability, FsrsScheduler.DefaultParameters[1]);
        Check("FSRS kept: a session with a day rates each answer into the person's results (a slip as hard)", hardKept && fromSession.Items["bone:humerus"].Due == "2026-12-03");
    }
}
