// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;

namespace Bones.Core.Study;

/// <summary>
/// How an answer counts for review spread over days (L-04, D-210). Worked
/// out from the answer, never asked of the person: wrong or skipped, again;
/// right after a hint, a second try, a spelling slip, slowly or unsure,
/// hard; right, good; right quickly (and sure, where how sure is asked),
/// easy.
/// </summary>
public enum Rating { Again = 1, Hard = 2, Good = 3, Easy = 4 }

public static class StudyRating
{
    /// <summary>The rating of an answer. <paramref name="sure"/>: what the person said of it, or null when how sure is not asked (L-14).</summary>
    public static Rating Of(bool right, bool hard = false, bool quick = false, bool? sure = null)
    {
        if (!right) return Rating.Again;
        if (hard || sure == false) return Rating.Hard;
        return quick ? Rating.Easy : Rating.Good;
    }

    /// <summary>
    /// The rating of an answer with how sure the person said they were (L-14):
    /// a right guess is hard; "think so" is good at best; easy needs both
    /// quick and sure. <paramref name="sure"/> is null when how sure is not asked.
    /// </summary>
    public static Rating Of(bool right, bool hard, bool quick, Sureness? sure)
    {
        if (!right) return Rating.Again;
        if (hard || sure == Sureness.Guess) return Rating.Hard;
        if (sure == null) return quick ? Rating.Easy : Rating.Good;
        return quick && sure == Sureness.Sure ? Rating.Easy : Rating.Good;
    }

    /// <summary>An answer this quick, in seconds, is quick (easy when right, and sure where how sure is asked): about what reading the question and answering at once takes.</summary>
    public static double QuickSeconds(AnswerMode mode) => mode switch
    {
        AnswerMode.Choices => 5,
        AnswerMode.Typed => 10,
        _ => 8,
    };

    /// <summary>An answer this slow, in seconds, is a long pause: right, it is rated hard (L-04).</summary>
    public static double SlowSeconds(AnswerMode mode) => mode switch
    {
        AnswerMode.Choices => 30,
        AnswerMode.EveryName => 40,
        _ => 45,
    };

    /// <summary>A typed answer's rating: refused is again, accepted with a spelling slip hard (D-210), otherwise as <see cref="Of(bool, bool, bool, bool?)"/>.</summary>
    public static Rating Of(AnswerResult typed, bool quick = false, bool? sure = null) =>
        Of(typed.Accepted, typed.Hard, quick, sure);
}

/// <summary>
/// FSRS, the scheduler for review spread over days (L-04): a port of the
/// reference library py-fsrs 6.3.4 (MIT) for whole days, with no learning
/// steps and no fuzz, checked against values the library gave
/// (core.tests FsrsReference). Each thing known has a stability (the days
/// until its chance of being remembered falls to 90 %), a difficulty from 1
/// to 10 and a day it is due again, chosen so that it is met when it is as
/// likely to be remembered as the person wants (90 % unless they choose
/// otherwise).
/// </summary>
public sealed class FsrsScheduler
{
    /// <summary>FSRS-6's default parameters, as py-fsrs 6.3.4 gives them.</summary>
    public static readonly double[] DefaultParameters =
    {
        0.212, 1.2931, 2.3065, 8.2956, 6.4133, 0.8334, 3.0194, 0.001, 1.8722, 0.1666, 0.796,
        1.4835, 0.0614, 0.2629, 1.6483, 0.6014, 1.8729, 0.5425, 0.0912, 0.0658, 0.1542,
    };

    public const double StabilityMin = 0.001, DifficultyMin = 1.0, DifficultyMax = 10.0;

    private readonly double[] _w;
    private readonly double _decay, _factor;

    public FsrsScheduler(double desiredRetention = 0.9, IReadOnlyList<double>? parameters = null, int maximumInterval = 36500)
    {
        _w = parameters is { Count: 21 } given ? new List<double>(given).ToArray() : (double[])DefaultParameters.Clone();
        DesiredRetention = Math.Clamp(desiredRetention, 0.7, 0.99);
        MaximumInterval = Math.Max(1, maximumInterval);
        _decay = -_w[20];
        _factor = Math.Pow(0.9, 1 / _decay) - 1;
    }

    /// <summary>How likely the person is to remember it, wanted when choosing when it is due: 0.9 unless chosen otherwise.</summary>
    public double DesiredRetention { get; }

    public int MaximumInterval { get; }

    /// <summary>The chance of remembering something of this stability so many days after it was last met.</summary>
    public double Retrievability(double stability, int elapsedDays) =>
        stability <= 0 ? 0 : Math.Pow(1 + _factor * Math.Max(0, elapsedDays) / stability, _decay);

    /// <summary>
    /// One review. <paramref name="stability"/> and <paramref name="difficulty"/>
    /// are null for something never met; <paramref name="elapsedDays"/> is
    /// the whole days since it was last met. Returns its memory after the
    /// review and the days until it is due again (one at least).
    /// </summary>
    public (double Stability, double Difficulty, int Interval) Review(double? stability, double? difficulty, int elapsedDays, Rating rating)
    {
        double s, d;
        if (stability is not double was || difficulty is not double hard || was <= 0)
        {
            s = ClampStability(_w[(int)rating - 1]);
            d = ClampDifficulty(InitialDifficulty(rating));
        }
        else if (elapsedDays < 1)
        {
            s = ShortTermStability(was, rating);
            d = NextDifficulty(hard, rating);
        }
        else
        {
            s = NextStability(hard, was, Retrievability(was, elapsedDays), rating);
            d = NextDifficulty(hard, rating);
        }
        return (s, d, NextInterval(s));
    }

    /// <summary>The days until something of this stability is due: when its chance of being remembered falls to the retention wanted.</summary>
    public int NextInterval(double stability)
    {
        double days = stability / _factor * (Math.Pow(DesiredRetention, 1 / _decay) - 1);
        return (int)Math.Clamp(Math.Round(days, MidpointRounding.ToEven), 1, MaximumInterval);
    }

    private static double E(double x) => Math.Pow(Math.E, x);

    private static double ClampStability(double s) => Math.Max(s, StabilityMin);

    private static double ClampDifficulty(double d) => Math.Min(Math.Max(d, DifficultyMin), DifficultyMax);

    private double InitialDifficulty(Rating rating) => _w[4] - E(_w[5] * ((int)rating - 1)) + 1;

    private double ShortTermStability(double s, Rating rating)
    {
        double increase = E(_w[17] * ((int)rating - 3 + _w[18])) * Math.Pow(s, -_w[19]);
        if (rating != Rating.Again) increase = Math.Max(increase, 1.0);
        return ClampStability(s * increase);
    }

    private double NextDifficulty(double d, Rating rating)
    {
        double delta = -(_w[6] * ((int)rating - 3));
        double damped = d + (10.0 - d) * delta / 9.0;
        return ClampDifficulty(_w[7] * InitialDifficulty(Rating.Easy) + (1 - _w[7]) * damped);
    }

    private double NextStability(double d, double s, double r, Rating rating)
    {
        if (rating == Rating.Again)
        {
            double longTerm = _w[11] * Math.Pow(d, -_w[12]) * (Math.Pow(s + 1, _w[13]) - 1) * E((1 - r) * _w[14]);
            double shortTerm = s / E(_w[17] * _w[18]);
            return ClampStability(Math.Min(longTerm, shortTerm));
        }
        double hardPenalty = rating == Rating.Hard ? _w[15] : 1, easyBonus = rating == Rating.Easy ? _w[16] : 1;
        return ClampStability(s * (1 + E(_w[8]) * (11 - d) * Math.Pow(s, -_w[9]) * (E((1 - r) * _w[10]) - 1) * hardPenalty * easyBonus));
    }
}
