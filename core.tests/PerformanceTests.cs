// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Import;
using static Bones.Core.Tests.Program;
using Old = Bones.Core.Tests.OneCore;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for long work (R-40): the scheduler, the timing log, the surface
/// kept on the computer, and that every step now shared out among
/// processors gives exactly what it gave worked out one step at a time.
/// </summary>
public static class PerformanceTests
{
    public static void Run(string packs)
    {
        int threadsBefore = LongWork.Threads;
        try
        {
            Scheduler();
            Selection();
            SameAsOneCore(packs);
            KeptSurfaces();
            Timing();
        }
        finally
        {
            LongWork.UseThreads(threadsBefore);
            LongWork.BackgroundHeld = false;
            TimingLog.Folder = "";
        }
    }

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;

    private static bool SameBits(float[] a, float[] b) =>
        a.Length == b.Length && a.Select(BitConverter.SingleToInt32Bits).SequenceEqual(b.Select(BitConverter.SingleToInt32Bits));

    private static void Scheduler()
    {
        Check("long work: 90 % of the processors: 3 threads of 4, 7 of 8, 14 of 16, 1 of 2, 1 of 1; never none",
            LongWork.ThreadsFor(0.9, 4) == 3 && LongWork.ThreadsFor(0.9, 8) == 7 && LongWork.ThreadsFor(0.9, 16) == 14 && LongWork.ThreadsFor(0.9, 2) == 1
            && LongWork.ThreadsFor(0.9, 1) == 1 && LongWork.ThreadsFor(0, 8) == 1 && LongWork.ThreadsFor(1, 12) == 12 && LongWork.DefaultShare == 0.9);
        Check($"long work: by default it may use 90 % of this computer's {Environment.ProcessorCount} processors ({LongWork.ThreadsFor(LongWork.DefaultShare, Environment.ProcessorCount)} threads)",
            LongWork.ThreadsFor(LongWork.DefaultShare, Environment.ProcessorCount) == Math.Max(1, (int)Math.Floor(0.9 * Environment.ProcessorCount + 1e-9)));

        LongWork.UseThreads(3);
        LongWork.ClearMostAtOnce();
        int now = 0, most = 0;
        bool allOnLongWork = true;
        LongWork.Start(() =>
        {
            Parallel.For(0, 120, LongWork.Options(), _ =>
            {
                int here = Interlocked.Increment(ref now);
                int seen;
                while (here > (seen = Volatile.Read(ref most)) && Interlocked.CompareExchange(ref most, here, seen) != seen) { }
                if (!LongWork.OnLongWorkThread) allOnLongWork = false;
                Thread.Sleep(2);
                Interlocked.Decrement(ref now);
            });
            return 0;
        }).Wait();
        Check($"long work: a parallel loop never runs on more threads than allowed (3 allowed; {most} parts at most at once, {LongWork.MostAtOnce} threads busy)",
            most <= 3 && most >= 2 && LongWork.MostAtOnce <= 3);
        Check("long work: every part of it runs on the long-work threads, none on the thread that asked", allOnLongWork);

        // A job waited for goes before background work queued earlier; background work waits while held.
        LongWork.UseThreads(1);
        List<string> order = new();
        ManualResetEventSlim gate = new(false);
        Task<int> blocker = LongWork.Start(() => { gate.Wait(5000); return 0; });
        Task<int> later = LongWork.StartInBackground(() => { lock (order) order.Add("background"); return 0; });
        Task<int> waited = LongWork.Start(() => { lock (order) order.Add("waited"); return 0; });
        gate.Set();
        Task.WaitAll(new Task[] { blocker, later, waited }, 10000);
        Check("long work: a job the person waits for is taken before background work queued earlier", order.SequenceEqual(new[] { "waited", "background" }));

        LongWork.BackgroundHeld = true;
        int ran = 0;
        Task<int> held = LongWork.StartInBackground(() => Interlocked.Increment(ref ran));
        Thread.Sleep(300);
        bool heldBack = Volatile.Read(ref ran) == 0 && !held.IsCompleted;
        Task<int> meanwhile = LongWork.Start(() => 7);
        bool waitedRan = meanwhile.Wait(5000) && meanwhile.Result == 7;
        LongWork.BackgroundHeld = false;
        bool wentOn = held.Wait(5000) && ran == 1;
        Check("long work: background work waits while the person turns the model or draws, work waited for does not, and it goes on when let go", heldBack && waitedRan && wentOn);

        // Inside a background loop, Breathe holds it part-way.
        LongWork.UseThreads(2);
        int done = 0;
        ManualResetEventSlim started = new(false);
        Task<int> breathing = LongWork.StartInBackground(() =>
        {
            for (int i = 0; i < 200; i++)
            {
                if (i == 10) started.Set();
                LongWork.Breathe();
                Interlocked.Increment(ref done);
                Thread.Sleep(1);
            }
            return 0;
        });
        started.Wait(5000);
        LongWork.BackgroundHeld = true;
        Thread.Sleep(150);
        int atHold = Volatile.Read(ref done);
        Thread.Sleep(200);
        bool stood = Volatile.Read(ref done) <= atHold + 1;
        LongWork.BackgroundHeld = false;
        bool finished = breathing.Wait(10000) && done == 200;
        Check("long work: a background job already running stands still at its next breath while held, then finishes", stood && finished);

        CancellationTokenSource stop = new();
        stop.Cancel();
        bool cancelled = false;
        try { LongWork.Start(() => 1, stop.Token).Wait(); } catch (AggregateException e) when (e.InnerException is TaskCanceledException) { cancelled = true; }
        Check("long work: a job stopped before it starts does not run", cancelled);
    }

    private static void Selection()
    {
        Random random = new(5);
        bool same = true;
        foreach (int size in new[] { 1, 2, 3, 7, 100, 1001, 20000 })
            foreach (int kinds in new[] { 2, 50, 1000000 })
            {
                float[] values = Enumerable.Range(0, size).Select(_ => (float)random.Next(kinds) * 0.37f).ToArray();
                float[] sorted = values.OrderBy(v => v).ToArray();
                foreach (int k in new[] { 0, size / 2, Math.Min(size - 1, (int)(size * 0.95)), size - 1 })
                {
                    float[] copy = (float[])values.Clone();
                    if (ParallelSteps.Nth(copy, copy.Length, k) != sorted[k]) same = false;
                    double[] asDouble = values.Select(v => (double)v).ToArray();
                    if (ParallelSteps.Nth(asDouble, asDouble.Length, k) != sorted[k]) same = false;
                }
            }
        Check("selection: the value at any place in order, found without sorting, is the one a full sort puts there (many sizes, many repeats)", same);

        float[] spread = Enumerable.Range(0, 300001).Select(i => (float)Math.Sin(i * 0.013) * (i % 7) + (i % 11 == 0 ? float.NaN : 0)).ToArray();
        bool rangesSame = true;
        foreach (int threads in new[] { 1, 3 })
        {
            LongWork.UseThreads(threads);
            rangesSame &= SurfaceCurvature.RangeOf(spread) == Old.SurfaceCurvature.RangeOf(spread)
                && SurfaceThickness.RangeOf(spread) == Old.SurfaceThickness.RangeOf(spread)
                && SurfaceCurvature.RangeOf(new float[] { 0, 0, 0 }) == Old.SurfaceCurvature.RangeOf(new float[] { 0, 0, 0 });
        }
        Check("maps: the 95-in-a-hundred value for the colour scale, by selection on 1 or 3 threads, is what sorting gave (curvature and thickness, NaN left out)", rangesSame);
    }

    /// <summary>The shapes the comparisons are made on: a ball, a box made of separate faces (corners at one place), and a sheet with odd triangles.</summary>
    private static List<(string Name, float[] Positions, int[] Indices, float[]? Normals)> Shapes(string packs)
    {
        List<(string, float[], int[], float[]?)> shapes = new();
        // A ball of radius 30, with normals.
        {
            List<float> p = new(), n = new();
            List<int> t = new();
            int across = 90, along = 45;
            for (int j = 0; j <= along; j++)
                for (int i = 0; i < across; i++)
                {
                    double u = 2 * Math.PI * i / across, v = Math.PI * j / along;
                    double x = Math.Sin(v) * Math.Cos(u), y = Math.Sin(v) * Math.Sin(u), z = Math.Cos(v);
                    p.AddRange(new[] { (float)(30 * x), (float)(30 * y), (float)(30 * z) });
                    n.AddRange(new[] { (float)x, (float)y, (float)z });
                }
            for (int j = 0; j < along; j++)
                for (int i = 0; i < across; i++)
                {
                    int a = j * across + i, b = j * across + (i + 1) % across, c = (j + 1) * across + (i + 1) % across, d = (j + 1) * across + i;
                    t.AddRange(new[] { a, c, b, a, d, c });
                }
            shapes.Add(("ball", p.ToArray(), t.ToArray(), n.ToArray()));
        }
        // A box of six separate faces: every edge and corner has vertices at one place, to be made one.
        {
            List<float> p = new();
            List<int> t = new();
            int steps = 12;
            for (int face = 0; face < 6; face++)
            {
                int axis = face / 2;
                float side = face % 2 == 0 ? -6 : 6;
                int first = p.Count / 3;
                for (int j = 0; j <= steps; j++)
                    for (int i = 0; i <= steps; i++)
                    {
                        float[] at = new float[3];
                        at[axis] = side;
                        at[(axis + 1) % 3] = -6 + 12f * i / steps;
                        at[(axis + 2) % 3] = -4 + 8f * j / steps;
                        p.AddRange(at);
                    }
                for (int j = 0; j < steps; j++)
                    for (int i = 0; i < steps; i++)
                    {
                        int a = first + j * (steps + 1) + i, b = a + 1, c = a + steps + 2, d = a + steps + 1;
                        if (face % 2 == 0) t.AddRange(new[] { a, c, b, a, d, c });
                        else t.AddRange(new[] { a, b, c, a, c, d });
                    }
            }
            shapes.Add(("box of separate faces", p.ToArray(), t.ToArray(), null));
        }
        // A sheet with triangles that repeat a corner, a corner given twice over, 0 and -0, and a point standing on its own.
        {
            List<float> p = new();
            List<int> t = new();
            int side = 15;
            for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++) p.AddRange(new[] { i == 0 ? -0f : i, (float)j, (float)Math.Sin(i * 0.4) * 2 });
            for (int j = 0; j < side - 1; j++)
                for (int i = 0; i < side - 1; i++)
                {
                    int a = j * side + i;
                    t.AddRange(new[] { a, a + 1, a + side, a + 1, a + side + 1, a + side });
                }
            t.AddRange(new[] { 3, 3, 20, 7, 8, 7, 40, 40, 40 });
            p.AddRange(new[] { 2f, 2f, (float)Math.Sin(0.8) * 2, 0f, 0f, 0f, 100f, 100f, 100f });
            t.AddRange(new[] { side * side, 1, side + 1, side * side + 1, 1, side });
            shapes.Add(("sheet with odd triangles", p.ToArray(), t.ToArray(), null));
        }
        // A real scan of the pack: the humerus.
        string humerus = Path.Combine(packs, "human-adult", "specimens", "humerus_l_kontny", "display.glb");
        if (File.Exists(humerus))
        {
            // Read from a copy: reading a scan with a picture in it writes the picture out beside the file, and the pack is not to be touched.
            string copyFolder = Path.Combine(Path.GetTempPath(), "bones-humerus-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(copyFolder);
                string copy = Path.Combine(copyFolder, "display.glb");
                File.Copy(humerus, copy);
                ScanMesh mesh = ScanReader.Read(copy);
                shapes.Add(("humerus scan", mesh.Positions, mesh.Indices, mesh.Normals));
            }
            finally
            {
                try { Directory.Delete(copyFolder, true); } catch (Exception) { }
            }
        }
        return shapes;
    }

    private static bool SameSurface(SurfaceGraph made, Old.SurfaceGraph before)
    {
        bool same = made.PointCount == before.PointCount && made.VertexCount == before.VertexCount
            && SameBits(made.Positions, before.Positions) && SameBits(made.Normals, before.Normals)
            && made.TrianglesForCutting.SequenceEqual(before.TrianglesForCutting)
            && made.EdgeStart.SequenceEqual(before.EdgeStart) && made.EdgeTo.SequenceEqual(before.EdgeTo)
            && made.Weld.SequenceEqual(Field<int[]>(before, "_weld"))
            && SameBits(Field<float[]>(made, "_edgeLength"), Field<float[]>(before, "_edgeLength"));
        if (!same) return false;
        Random random = new(11);
        for (int k = 0; k < 400 && made.PointCount > 0; k++)
        {
            double[] at = made.PositionOf(random.Next(made.PointCount));
            double x = at[0] + random.NextDouble() - 0.5, y = at[1] + random.NextDouble() - 0.5, z = at[2] + random.NextDouble() - 0.5;
            if (made.NearestPoint(x, y, z) != before.NearestPoint(x, y, z)) return false;
        }
        return true;
    }

    private static void SameAsOneCore(string packs)
    {
        List<(string Name, float[] Positions, int[] Indices, float[]? Normals)> shapes = Shapes(packs);
        string packFolder = Path.Combine(packs, "human-adult", "specimens", "humerus_l_kontny");
        Check($"shared-out work: compared on {shapes.Count} shapes, the humerus scan among them, read from a copy so the pack's folder is left as it was",
            shapes.Count == 4 && !Directory.Exists(Path.Combine(packFolder, "display")));
        foreach ((string name, float[] positions, int[] indices, float[]? normals) in shapes)
        {
            Old.SurfaceGraph before = new(positions, indices, normals);
            bool surfaces = true, curvature = true, thickness = true, trees = true, vertices = true;
            bool scan = name == "humerus scan";
            SurfaceCurvature.Detail[] details = scan ? new[] { SurfaceCurvature.Detail.Broad } : Enum.GetValues<SurfaceCurvature.Detail>();
            // Worked out once as before, then compared with each number of threads.
            Dictionary<SurfaceCurvature.Detail, (double Radius, float[] Values)> curvatureBefore = details.ToDictionary(d => d, d =>
            {
                double r = Old.SurfaceCurvature.RadiusFor(before, (Old.SurfaceCurvature.Detail)(int)d);
                return (r, Old.SurfaceCurvature.MeanCurvature(before, r));
            });
            Old.SurfaceThickness.TriangleTree treeBefore = new(before.Positions, before.TrianglesForCutting);
            float[] throughBefore = Old.SurfaceThickness.Of(before);
            foreach (int threads in new[] { 1, 2, 4 })
            {
                LongWork.UseThreads(threads);
                SurfaceGraph made = new(positions, indices, normals);
                surfaces &= SameSurface(made, before);
                // Without its own normals too, worked out from the triangles.
                if (normals != null && threads == 2) surfaces &= SameSurface(new SurfaceGraph(positions, indices), new Old.SurfaceGraph(positions, indices));

                if (!scan || threads != 1)
                {
                    foreach (SurfaceCurvature.Detail detail in details)
                    {
                        double radius = SurfaceCurvature.RadiusFor(made, detail);
                        (double radiusBefore, float[] then) = curvatureBefore[detail];
                        float[] now = SurfaceCurvature.MeanCurvature(made, radius);
                        curvature &= radius == radiusBefore && SameBits(now, then) && SurfaceCurvature.RangeOf(now) == Old.SurfaceCurvature.RangeOf(then)
                            && SurfaceCurvature.UsualEdge(made) == Old.SurfaceCurvature.UsualEdge(before);
                    }
                    TriangleTree tree = new(made.Positions, made.TrianglesForCutting);
                    trees &= Field<int[]>(tree, "_order").SequenceEqual(Field<int[]>(treeBefore, "_order"))
                        && Field<int[]>(tree, "_nodes").SequenceEqual(Field<int[]>(treeBefore, "_nodes"))
                        && SameBits(Field<float[]>(tree, "_boxes"), Field<float[]>(treeBefore, "_boxes"));
                    float[] through = SurfaceThickness.Of(made);
                    thickness &= SameBits(through, throughBefore) && SurfaceThickness.RangeOf(through) == Old.SurfaceThickness.RangeOf(throughBefore);
                }

                float[] numbered = Enumerable.Range(0, made.PointCount).Select(i => (float)i * 0.5f).ToArray();
                vertices &= SameBits(SurfaceCurvature.ForVertices(made, numbered, 0, made.VertexCount + 3), Old.SurfaceCurvature.ForVertices(before, numbered, 0, before.VertexCount + 3));
            }
            Check($"shared-out work, {name} ({before.PointCount} points): the surface on 1, 2 and 4 threads is the one built one step at a time: points, welding, normals (given and worked out), triangles, every point's neighbours in order, edge lengths, nearest points", surfaces);
            Check($"shared-out work, {name}: curvature at {(name == "humerus scan" ? "broad detail" : "each level of detail")}, its radius and its colour scale, exactly as before", curvature);
            Check($"shared-out work, {name}: the thickness's box tree, built in parts at once, is the same node for node; the thickness and its scale exactly as before", trees && thickness);
            Check($"shared-out work, {name}: a map's values for the model's vertices, laid out in parallel, are the same", vertices);
        }
    }

    private static void KeptSurfaces()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-surface-store-" + Guid.NewGuid().ToString("N"));
        try
        {
            LongWork.UseThreads(2);
            List<float> p = new();
            List<int> t = new();
            for (int j = 0; j < 30; j++)
                for (int i = 0; i < 30; i++) p.AddRange(new[] { (float)i, (float)j, (float)(Math.Sin(i * 0.3) + Math.Cos(j * 0.2)) });
            for (int j = 0; j < 29; j++)
                for (int i = 0; i < 29; i++) t.AddRange(new[] { j * 30 + i, j * 30 + i + 1, (j + 1) * 30 + i, j * 30 + i + 1, (j + 1) * 30 + i + 1, (j + 1) * 30 + i });
            float[] positions = p.ToArray();
            int[] indices = t.ToArray();

            SurfaceGraph first = SurfaceStore.Get(folder, "sheet_l", positions, indices, null, out bool firstFromStore);
            string name = SurfaceStore.FileName("sheet_l", positions.Length / 3, indices.Length);
            SurfaceGraph second = SurfaceStore.Get(folder, "sheet_l", positions, indices, null, out bool secondFromStore);
            bool same = !firstFromStore && secondFromStore && File.Exists(Path.Combine(folder, name)) && !File.Exists(Path.Combine(folder, name + ".part"))
                && SameBits(first.Positions, second.Positions) && SameBits(first.Normals, second.Normals) && first.Weld.SequenceEqual(second.Weld)
                && first.TrianglesForCutting.SequenceEqual(second.TrianglesForCutting) && first.EdgeStart.SequenceEqual(second.EdgeStart) && first.EdgeTo.SequenceEqual(second.EdgeTo)
                && SameBits(Field<float[]>(first, "_edgeLength"), Field<float[]>(second, "_edgeLength"))
                && first.NearestPoint(12.2, 7.9, 1) == second.NearestPoint(12.2, 7.9, 1) && first.ShortestPath(0, 899).SequenceEqual(second.ShortestPath(0, 899));
            Check($"kept surfaces: built once and kept ({name}); read back the next time, every part the same", same && name == $"sheet_l.surface.900.{indices.Length}.v{SurfaceStore.Version}.surface");

            // Other points with the same counts: the fingerprint differs, so it is built again.
            float[] moved = (float[])positions.Clone();
            moved[5] += 0.25f;
            SurfaceStore.Get(folder, "sheet_l", moved, indices, null, out bool movedFromStore);
            SurfaceStore.Get(folder, "sheet_l", positions, indices, null, out bool afterMoved);
            Check("kept surfaces: a scan whose points changed (same counts) is built again, not read back", !movedFromStore && !afterMoved);

            // Damaged: one byte changed in the middle, or cut short.
            SurfaceStore.Get(folder, "sheet_l", positions, indices, null, out _);
            string path = Path.Combine(folder, name);
            byte[] bytes = File.ReadAllBytes(path);
            bytes[bytes.Length / 2] ^= 0x5a;
            File.WriteAllBytes(path, bytes);
            bool damagedRefused = SurfaceStore.Load(folder, name, SurfaceStore.Fingerprint(positions, indices, null)) == null;
            File.WriteAllBytes(path, bytes.Take(bytes.Length - 9).ToArray());
            bool shortRefused = SurfaceStore.Load(folder, name, SurfaceStore.Fingerprint(positions, indices, null)) == null;
            SurfaceGraph again = SurfaceStore.Get(folder, "sheet_l", positions, indices, null, out bool againFromStore);
            Check("kept surfaces: a damaged or short file is not used; the surface is built again and kept afresh",
                damagedRefused && shortRefused && !againFromStore && again.EdgeTo.SequenceEqual(first.EdgeTo) && SurfaceStore.Load(folder, name, SurfaceStore.Fingerprint(positions, indices, null)) != null);
            Check("kept surfaces: with normals or without is a different fingerprint; none kept with no folder or no scan",
                SurfaceStore.Fingerprint(positions, indices, null) != SurfaceStore.Fingerprint(positions, indices, new float[positions.Length])
                && SurfaceStore.Get("", "sheet_l", positions, indices, null, out bool noFolder).PointCount == 900 && !noFolder
                && SurfaceStore.Get(folder, "", positions, indices, null, out bool noScan).PointCount == 900 && !noScan && !SurfaceStore.Save("", name, first, 1));

            // Preferences › Performance (VP-5, M8): how much the maps and surfaces kept take, and clearing them (only them).
            MapStore.Save(folder, MapStore.FileName("sheet_l", "thickness", 900, indices.Length), new float[900]);
            File.WriteAllText(Path.Combine(folder, "a note.txt"), "not a map");
            long kept = MapStore.SizeOf(folder);
            long expected = Directory.EnumerateFiles(folder).Where(f => !f.EndsWith(".txt")).Sum(f => new FileInfo(f).Length);
            int cleared = MapStore.Clear(folder);
            Check("kept maps and surfaces: what they take is counted, and clearing them takes them all and nothing else; no folder takes nothing",
                kept == expected && kept > 900 * 4 && cleared == 2 && MapStore.SizeOf(folder) == 0 && File.Exists(Path.Combine(folder, "a note.txt"))
                && MapStore.SizeOf("") == 0 && MapStore.Clear(Path.Combine(folder, "none")) == 0);
            Check("kept maps and surfaces: their size in words",
                MapStore.SizeWords(0) == "nothing" && MapStore.SizeWords(640 * 1024) == "640 KB" && MapStore.SizeWords((long)(3.5 * 1024 * 1024)) == "3.5 MB" && MapStore.SizeWords(412L * 1024 * 1024) == "412 MB");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }

    private static void Timing()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-timing-" + Guid.NewGuid().ToString("N"));
        try
        {
            TimingLog.Folder = "";
            using (TimingLog.Step quiet = TimingLog.Begin("surface", "rib_2", 54991, 109974)) quiet.Note = "worked out";
            string kept = TimingLog.Recent.LastOrDefault() ?? "";
            Check($"timing log: with no folder nothing is written, but the line is kept in memory ({kept.Replace('\t', '|')})",
                kept.Split('\t') is { Length: 10 } parts && parts[1] == "surface" && parts[2] == "rib_2" && parts[3] == "54991" && parts[4] == "109974" && parts[9] == "worked out" && !Directory.Exists(folder));

            TimingLog.Folder = folder;
            TimingLog.Step step = TimingLog.Begin("map curvature-medium", "hip_bone_r", 239994, 480012);
            Thread.Sleep(30);
            step.End("worked out");
            step.End("twice");
            TimingLog.Begin("map thickness", "hip_bone_r").Cancel();
            string[] lines = File.ReadAllLines(Path.Combine(folder, TimingLog.FileName));
            string[] cells = lines.Length == 2 ? lines[1].Split('\t') : Array.Empty<string>();
            Check($"timing log: written to the logs folder with a heading, one line per step (its time {(cells.Length > 5 ? cells[5] : "?")} s, processor time, use and threads); a step stopped part-way writes nothing",
                lines.Length == 2 && lines[0] == TimingLog.Heading && cells.Length == 10 && cells[1] == "map curvature-medium" && double.Parse(cells[5], System.Globalization.CultureInfo.InvariantCulture) >= 0.025
                && cells[8] == LongWork.Threads.ToString() && cells[9] == "worked out");

            File.WriteAllText(Path.Combine(folder, TimingLog.FileName), TimingLog.Heading + "\n" + new string('x', (int)TimingLog.MostBytes + 10));
            TimingLog.Write("read", "zygomatic", 1, 2, 0.5, 0.4, "a note\twith\na tab");
            string[] fresh = File.ReadAllLines(Path.Combine(folder, TimingLog.FileName));
            Check("timing log: past a megabyte it is set aside as timing.old.log and a new one begun; tabs and new lines in a note are made spaces",
                File.Exists(Path.Combine(folder, TimingLog.OldFileName)) && fresh.Length == 2 && fresh[1].EndsWith("a note with a tab"));
        }
        finally
        {
            TimingLog.Folder = "";
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }
}
