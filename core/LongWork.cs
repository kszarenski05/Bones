// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bones.Core;

/// <summary>
/// The one scheduler for long work (R-40 of the rework plan): working out
/// a scan's surface, its maps, its sections and its figures. Every such job,
/// and the parallel loops inside it, run on a set of threads kept for them,
/// at below-normal priority, so that the window keeps its frame rate while
/// they run; at most a share of the computer's logical processors is used
/// (90 % by default: four of a laptop's four processors give three threads,
/// sixteen give fourteen; never fewer than one). A job the person is waiting
/// for is taken before work prepared in the background, and background work
/// can be held while the person turns the model or draws (Breathe).
/// </summary>
public static class LongWork
{
    /// <summary>The share of the processors used unless another is chosen.</summary>
    public const double DefaultShare = 0.9;

    private static readonly object Gate = new();
    private static LongWorkScheduler _scheduler = new(ThreadsFor(DefaultShare, Environment.ProcessorCount));
    private static volatile bool _holdBackground;

    /// <summary>How many threads a share of so many processors allows: the share's whole part, never fewer than one.</summary>
    public static int ThreadsFor(double share, int processors) =>
        Math.Max(1, (int)Math.Floor(Math.Clamp(share, 0, 1) * Math.Max(1, processors) + 1e-9));

    /// <summary>The share of the processors in use now.</summary>
    public static double Share { get; private set; } = DefaultShare;

    /// <summary>How many threads long work may use now.</summary>
    public static int Threads => _scheduler.Threads;

    /// <summary>The scheduler that long work runs on.</summary>
    public static TaskScheduler Scheduler => _scheduler;

    /// <summary>Use a share of this computer's processors from now on (jobs already running finish as they are).</summary>
    public static void UseShare(double share)
    {
        lock (Gate)
        {
            Share = Math.Clamp(share, 0.05, 1);
            Replace(ThreadsFor(Share, Environment.ProcessorCount));
        }
    }

    /// <summary>Use exactly so many threads (for tests, and for comparing with work done on one).</summary>
    public static void UseThreads(int threads)
    {
        lock (Gate) Replace(Math.Max(1, threads));
    }

    private static void Replace(int threads)
    {
        if (threads == _scheduler.Threads) return;
        LongWorkScheduler old = _scheduler;
        _scheduler = new LongWorkScheduler(threads);
        old.Retire();
    }

    /// <summary>For a parallel loop inside a long job: no more threads than the share, on the long-work threads.</summary>
    public static ParallelOptions Options(CancellationToken cancel = default) =>
        new() { CancellationToken = cancel, MaxDegreeOfParallelism = _scheduler.Threads, TaskScheduler = _scheduler };

    /// <summary>The range [0, count) done in runs shared out on the long-work threads (each run by one thread), for simple loops of a long job.</summary>
    public static void ForRuns(int count, CancellationToken cancel, Action<int, int> run) => ParallelSteps.Runs(count, Options(cancel), run);

    /// <summary>Start a job the person is waiting for: it goes before anything prepared in the background.</summary>
    public static Task<T> Start<T>(Func<T> job, CancellationToken cancel = default) => _scheduler.Start(job, background: false, cancel);

    /// <summary>Start work prepared in the background: taken only when nothing the person is waiting for is queued, and held while BackgroundHeld.</summary>
    public static Task<T> StartInBackground<T>(Func<T> job, CancellationToken cancel = default) => _scheduler.Start(job, background: true, cancel);

    /// <summary>
    /// True while the person is turning the model or drawing: background
    /// work then waits (at its next Breathe, and nothing more of it is
    /// started) so that every processor the window needs is free.
    /// </summary>
    public static bool BackgroundHeld
    {
        get => _holdBackground;
        set => _holdBackground = value;
    }

    /// <summary>Called now and then from inside long loops: background work waits here while it is held. Cheap when it is not.</summary>
    public static void Breathe(CancellationToken cancel = default)
    {
        if (!_holdBackground || !LongWorkScheduler.OnBackgroundWork) return;
        while (_holdBackground)
        {
            cancel.ThrowIfCancellationRequested();
            Thread.Sleep(15);
        }
    }

    /// <summary>The most long-work threads seen busy at once since the count was last cleared (for tests).</summary>
    public static int MostAtOnce => _scheduler.MostAtOnce;

    /// <summary>Clear the count of the most threads seen busy at once.</summary>
    public static void ClearMostAtOnce() => _scheduler.ClearMostAtOnce();

    /// <summary>True on one of the long-work threads.</summary>
    public static bool OnLongWorkThread => LongWorkScheduler.OnWorker;
}

/// <summary>
/// A fixed set of threads at below-normal priority, taking first the tasks
/// of jobs the person waits for and then those prepared in the background.
/// Tasks queued from inside a background job are background tasks too.
/// Tasks are run inline only on the scheduler's own threads, so no long
/// work runs on the window's thread or at its priority.
/// </summary>
internal sealed class LongWorkScheduler : TaskScheduler
{
    private readonly LinkedList<Task> _waited = new(), _background = new();
    private readonly object _gate = new();
    private readonly List<Thread> _threads = new();
    private bool _retired;
    private int _running, _mostAtOnce;

    [ThreadStatic] private static LongWorkScheduler? _ownerOfThisThread;
    [ThreadStatic] private static bool _onBackground;
    [ThreadStatic] private static bool _queueingBackground;

    public int Threads { get; }

    public static bool OnWorker => _ownerOfThisThread != null;
    public static bool OnBackgroundWork => _ownerOfThisThread != null && _onBackground;

    public int MostAtOnce => Volatile.Read(ref _mostAtOnce);
    public void ClearMostAtOnce() => Volatile.Write(ref _mostAtOnce, 0);

    public LongWorkScheduler(int threads)
    {
        Threads = Math.Max(1, threads);
        for (int i = 0; i < Threads; i++)
        {
            Thread thread = new(Work) { IsBackground = true, Name = $"Long work {i + 1}" };
            // Below normal, so that the window's own threads come first. Not every system lets this be set.
            try { thread.Priority = ThreadPriority.BelowNormal; } catch (Exception) { }
            _threads.Add(thread);
            thread.Start();
        }
    }

    public override int MaximumConcurrencyLevel => Threads;

    public Task<T> Start<T>(Func<T> job, bool background, CancellationToken cancel)
    {
        bool before = _queueingBackground;
        _queueingBackground = background;
        try
        {
            return Task.Factory.StartNew(job, cancel, TaskCreationOptions.DenyChildAttach, this);
        }
        finally
        {
            _queueingBackground = before;
        }
    }

    /// <summary>No more threads once the queues are empty: a newer scheduler has taken over.</summary>
    public void Retire()
    {
        lock (_gate)
        {
            _retired = true;
            Monitor.PulseAll(_gate);
        }
    }

    protected override void QueueTask(Task task)
    {
        // A task queued while starting background work, or from inside it (a parallel loop's parts), is background work too.
        bool background = _queueingBackground || (_ownerOfThisThread == this && _onBackground);
        lock (_gate)
        {
            (background ? _background : _waited).AddLast(task);
            Monitor.Pulse(_gate);
        }
    }

    protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued)
    {
        if (_ownerOfThisThread != this) return false;
        if (taskWasPreviouslyQueued && !TryDequeue(task)) return false;
        // On a thread already counted as busy.
        return TryExecuteTask(task);
    }

    protected override bool TryDequeue(Task task)
    {
        lock (_gate) return _waited.Remove(task) || _background.Remove(task);
    }

    protected override IEnumerable<Task> GetScheduledTasks()
    {
        lock (_gate)
        {
            List<Task> all = new(_waited);
            all.AddRange(_background);
            return all;
        }
    }

    private bool Run(Task task)
    {
        int now = Interlocked.Increment(ref _running);
        int most;
        while (now > (most = Volatile.Read(ref _mostAtOnce)) && Interlocked.CompareExchange(ref _mostAtOnce, now, most) != most) { }
        try
        {
            return TryExecuteTask(task);
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }

    private void Work()
    {
        _ownerOfThisThread = this;
        while (true)
        {
            Task? next = null;
            bool background = false;
            lock (_gate)
            {
                while (next == null)
                {
                    if (_waited.First is { } first)
                    {
                        next = first.Value;
                        _waited.RemoveFirst();
                    }
                    else if (_background.First is { } later && !LongWork.BackgroundHeld)
                    {
                        next = later.Value;
                        _background.RemoveFirst();
                        background = true;
                    }
                    else if (_retired && _waited.Count == 0 && _background.Count == 0)
                    {
                        return;
                    }
                    else
                    {
                        // Woken by a new task, or every so often to see whether held work may go on.
                        Monitor.Wait(_gate, 50);
                    }
                }
            }
            bool before = _onBackground;
            _onBackground = background;
            try
            {
                Run(next);
            }
            finally
            {
                _onBackground = before;
            }
        }
    }
}
