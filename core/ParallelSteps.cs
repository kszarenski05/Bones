// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

/// <summary>
/// Small building blocks for doing a long step on several processors with
/// exactly the result of doing it on one: runs of a range shared out,
/// items grouped by a small key keeping their order, items numbered in
/// order, and the k-th smallest value found without sorting everything.
/// </summary>
internal static class ParallelSteps
{
    /// <summary>The range [0, count) in runs, each run done by one thread; the runs are shared out on the long-work threads.</summary>
    public static void Runs(int count, ParallelOptions options, Action<int, int> run, int smallest = 2048)
    {
        if (count <= 0) return;
        int threads = Math.Max(1, options.MaxDegreeOfParallelism);
        int size = Math.Max(smallest, (count + threads * 8 - 1) / (threads * 8));
        if (size >= count)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            run(0, count);
            return;
        }
        Parallel.ForEach(Partitioner.Create(0, count, size), options, range =>
        {
            LongWork.Breathe(options.CancellationToken);
            run(range.Item1, range.Item2);
        });
    }

    /// <summary>
    /// Items 0 .. n-1 grouped by a key from 0 to groups-1: for group g,
    /// items[start[g] .. start[g + 1]) in increasing order. Worked out in runs
    /// whose counts are added in order, so the result is the same however
    /// many threads do it.
    /// </summary>
    public static (int[] Start, int[] Items) Group(int[] keyOf, int groups, ParallelOptions options)
    {
        int n = keyOf.Length;
        int threads = Math.Max(1, options.MaxDegreeOfParallelism);
        int runs = Math.Max(1, Math.Min(threads * 4, (n + 4095) / 4096));
        int runSize = (n + runs - 1) / Math.Max(1, runs);
        int[] counts = new int[runs * groups];
        Parallel.For(0, runs, options, r =>
        {
            int from = r * runSize, to = Math.Min(n, from + runSize);
            for (int i = from; i < to; i++) counts[r * groups + keyOf[i]]++;
        });
        // Where each run's share of each group begins: groups in order, and within a group the runs in order.
        int[] start = new int[groups + 1];
        int[] at = new int[runs * groups];
        int total = 0;
        for (int g = 0; g < groups; g++)
        {
            start[g] = total;
            for (int r = 0; r < runs; r++)
            {
                at[r * groups + g] = total;
                total += counts[r * groups + g];
            }
        }
        start[groups] = total;
        int[] items = new int[n];
        Parallel.For(0, runs, options, r =>
        {
            int from = r * runSize, to = Math.Min(n, from + runSize);
            for (int i = from; i < to; i++) items[at[r * groups + keyOf[i]]++] = i;
        });
        return (start, items);
    }

    /// <summary>For each i with chosen[i], its number among the chosen ones counted in order (-1 for the others); and how many were chosen.</summary>
    public static (int[] Number, int Count) NumberInOrder(bool[] chosen, ParallelOptions options)
    {
        int n = chosen.Length;
        int threads = Math.Max(1, options.MaxDegreeOfParallelism);
        int runs = Math.Max(1, Math.Min(threads * 4, (n + 4095) / 4096));
        int runSize = (n + runs - 1) / Math.Max(1, runs);
        int[] counts = new int[runs];
        Parallel.For(0, runs, options, r =>
        {
            int from = r * runSize, to = Math.Min(n, from + runSize), c = 0;
            for (int i = from; i < to; i++) if (chosen[i]) c++;
            counts[r] = c;
        });
        int[] first = new int[runs];
        int total = 0;
        for (int r = 0; r < runs; r++)
        {
            first[r] = total;
            total += counts[r];
        }
        int[] number = new int[n];
        Parallel.For(0, runs, options, r =>
        {
            int from = r * runSize, to = Math.Min(n, from + runSize), next = first[r];
            for (int i = from; i < to; i++) number[i] = chosen[i] ? next++ : -1;
        });
        return (number, total);
    }

    /// <summary>
    /// The value a full sort would put at place k (0 the smallest), found by
    /// selection: the values are reordered, not sorted. NaN is not expected.
    /// </summary>
    public static float Nth(float[] values, int count, int k)
    {
        int low = 0, high = count - 1;
        while (low < high)
        {
            // The middle of three as the pivot.
            int middle = low + (high - low) / 2;
            float a = values[low], b = values[middle], c = values[high];
            float pivot = a < b ? (b < c ? b : (a < c ? c : a)) : (a < c ? a : (b < c ? c : b));
            int i = low, j = high;
            while (i <= j)
            {
                while (values[i] < pivot) i++;
                while (values[j] > pivot) j--;
                if (i <= j)
                {
                    (values[i], values[j]) = (values[j], values[i]);
                    i++;
                    j--;
                }
            }
            if (k <= j) high = j;
            else if (k >= i) low = i;
            else return values[k];
        }
        return values[k];
    }

    /// <summary>As Nth, for numbers held more precisely.</summary>
    public static double Nth(double[] values, int count, int k)
    {
        int low = 0, high = count - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            double a = values[low], b = values[middle], c = values[high];
            double pivot = a < b ? (b < c ? b : (a < c ? c : a)) : (a < c ? a : (b < c ? c : b));
            int i = low, j = high;
            while (i <= j)
            {
                while (values[i] < pivot) i++;
                while (values[j] > pivot) j--;
                if (i <= j)
                {
                    (values[i], values[j]) = (values[j], values[i]);
                    i++;
                    j--;
                }
            }
            if (k <= j) high = j;
            else if (k >= i) low = i;
            else return values[k];
        }
        return values[k];
    }

    /// <summary>The values at a sample of places (every step-th) that pass a test, gathered in parallel, in their order.</summary>
    public static float[] Sample(float[] values, int step, Func<float, bool> keep, Func<float, float> map, ParallelOptions options)
    {
        int places = (values.Length + step - 1) / step;
        int threads = Math.Max(1, options.MaxDegreeOfParallelism);
        int runs = Math.Max(1, Math.Min(threads * 4, (places + 8191) / 8192));
        int runSize = (places + runs - 1) / Math.Max(1, runs);
        float[][] found = new float[runs][];
        Parallel.For(0, runs, options, r =>
        {
            int from = r * runSize, to = Math.Min(places, from + runSize);
            List<float> mine = new(Math.Max(0, to - from));
            for (int p = from; p < to; p++)
            {
                float v = values[p * step];
                if (keep(v)) mine.Add(map(v));
            }
            found[r] = mine.ToArray();
        });
        int total = 0;
        foreach (float[] part in found) total += part?.Length ?? 0;
        float[] all = new float[total];
        int at = 0;
        foreach (float[] part in found)
        {
            if (part == null) continue;
            Array.Copy(part, 0, all, at, part.Length);
            at += part.Length;
        }
        return all;
    }
}
