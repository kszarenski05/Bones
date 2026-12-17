// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;

namespace Bones.Core.Import;

/// <summary>
/// The only changes the importer is allowed to make to a scan: a change of
/// units, working out surface normals from the scan's own triangles, and
/// dropping points when a very dense scan is reduced for display.
/// Nothing here moves a point relative to its neighbours.
/// </summary>
public static class MeshOps
{
    /// <summary>Multiply every coordinate by one number (a change of units).</summary>
    public static void Scale(ScanMesh mesh, double factor)
    {
        if (factor == 1.0) return;
        for (int i = 0; i < mesh.Positions.Length; i++)
            mesh.Positions[i] = (float)(mesh.Positions[i] * factor);
    }

    /// <summary>
    /// Give every vertex a normal: the average of the triangles around that
    /// point in space, weighted by triangle area. Vertices that share a
    /// position share a normal, so texture seams do not show as creases.
    /// </summary>
    public static void ComputeNormals(ScanMesh mesh)
    {
        int vertexCount = mesh.VertexCount;
        float[] p = mesh.Positions;

        // Group vertices that sit at exactly the same point.
        int[] group = new int[vertexCount];
        Dictionary<(float, float, float), int> seen = new(vertexCount);
        int groups = 0;
        for (int i = 0; i < vertexCount; i++)
        {
            (float, float, float) key = (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);
            if (!seen.TryGetValue(key, out int g))
            {
                g = groups++;
                seen[key] = g;
            }
            group[i] = g;
        }

        double[] sum = new double[groups * 3];
        int[] idx = mesh.Indices;
        for (int t = 0; t < idx.Length; t += 3)
        {
            int a = idx[t], b = idx[t + 1], c = idx[t + 2];
            double ux = p[b * 3] - p[a * 3], uy = p[b * 3 + 1] - p[a * 3 + 1], uz = p[b * 3 + 2] - p[a * 3 + 2];
            double vx = p[c * 3] - p[a * 3], vy = p[c * 3 + 1] - p[a * 3 + 1], vz = p[c * 3 + 2] - p[a * 3 + 2];
            // The cross product's length is twice the triangle's area, which is the weighting wanted.
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            foreach (int corner in new[] { a, b, c })
            {
                int g = group[corner] * 3;
                sum[g] += nx;
                sum[g + 1] += ny;
                sum[g + 2] += nz;
            }
        }

        float[] normals = new float[vertexCount * 3];
        for (int i = 0; i < vertexCount; i++)
        {
            int g = group[i] * 3;
            double length = Math.Sqrt(sum[g] * sum[g] + sum[g + 1] * sum[g + 1] + sum[g + 2] * sum[g + 2]);
            if (length > 0)
            {
                normals[i * 3] = (float)(sum[g] / length);
                normals[i * 3 + 1] = (float)(sum[g + 1] / length);
                normals[i * 3 + 2] = (float)(sum[g + 2] / length);
            }
            else
            {
                normals[i * 3 + 1] = 1f;
            }
        }
        mesh.Normals = normals;
    }

    /// <summary>
    /// Keep only the vertices that a new, shorter triangle list still uses.
    /// Used after reducing a very dense scan for display: surviving points
    /// stay exactly where the scanner put them.
    /// </summary>
    public static ScanMesh WithTriangles(ScanMesh mesh, int[] indices)
    {
        int[] remap = new int[mesh.VertexCount];
        Array.Fill(remap, -1);
        int kept = 0;
        int[] newIndices = new int[indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            int old = indices[i];
            if (remap[old] < 0) remap[old] = kept++;
            newIndices[i] = remap[old];
        }

        ScanMesh result = new()
        {
            Positions = new float[kept * 3],
            Normals = mesh.Normals != null ? new float[kept * 3] : null,
            Uvs = mesh.Uvs != null ? new float[kept * 2] : null,
            Colors = mesh.Colors != null ? new byte[kept * 4] : null,
            Indices = newIndices,
            TexturePath = mesh.TexturePath,
        };
        for (int old = 0; old < remap.Length; old++)
        {
            int now = remap[old];
            if (now < 0) continue;
            Array.Copy(mesh.Positions, old * 3, result.Positions, now * 3, 3);
            if (result.Normals != null) Array.Copy(mesh.Normals!, old * 3, result.Normals, now * 3, 3);
            if (result.Uvs != null) Array.Copy(mesh.Uvs!, old * 2, result.Uvs, now * 2, 2);
            if (result.Colors != null) Array.Copy(mesh.Colors!, old * 4, result.Colors, now * 4, 4);
        }
        return result;
    }

    /// <summary>
    /// How far a reduced surface sits from the scan it was made from: the
    /// largest and the typical (median) distance from a sample of the original
    /// points to the nearest point on the reduced surface, and the share of
    /// those points that are further away than a tolerance. Same units as the mesh.
    /// </summary>
    public static (double Largest, double Median, int Checked, double ShareBeyondTolerance) MeasureDeviation(
        ScanMesh original, ScanMesh reduced, int maxSamples = 200_000, double tolerance = 0.1)
    {
        if (original.VertexCount == 0 || reduced.TriangleCount == 0) return (0, 0, 0, 0);

        float[] rp = reduced.Positions;
        int[] ri = reduced.Indices;
        (float[] min, float[] max) = reduced.Bounds();

        // A grid of boxes over the reduced surface, each listing the triangles that touch it.
        double extent = Math.Max(max[0] - min[0], Math.Max(max[1] - min[1], max[2] - min[2]));
        if (extent <= 0) return (0, 0, 0, 0);
        int perSide = (int)Math.Clamp(Math.Sqrt(reduced.TriangleCount / 2.0), 4, 512);
        double cell = extent / perSide;
        Dictionary<long, List<int>> grid = new();
        long Key(int x, int y, int z) => ((long)(x + 1024) << 42) | ((long)(y + 1024) << 21) | (long)(z + 1024);
        int CellOf(double value, int axis) => (int)Math.Floor((value - min[axis]) / cell);

        for (int t = 0; t < ri.Length; t += 3)
        {
            int a = ri[t] * 3, b = ri[t + 1] * 3, c = ri[t + 2] * 3;
            int[] lo = new int[3], hi = new int[3];
            for (int axis = 0; axis < 3; axis++)
            {
                lo[axis] = CellOf(Math.Min(rp[a + axis], Math.Min(rp[b + axis], rp[c + axis])), axis);
                hi[axis] = CellOf(Math.Max(rp[a + axis], Math.Max(rp[b + axis], rp[c + axis])), axis);
            }
            for (int x = lo[0]; x <= hi[0]; x++)
            for (int y = lo[1]; y <= hi[1]; y++)
            for (int z = lo[2]; z <= hi[2]; z++)
            {
                long key = Key(x, y, z);
                if (!grid.TryGetValue(key, out List<int>? list)) grid[key] = list = new List<int>(4);
                list.Add(t);
            }
        }

        int step = Math.Max(1, original.VertexCount / maxSamples);
        List<double> distances = new(original.VertexCount / step + 1);
        float[] op = original.Positions;
        int reach = perSide + 2;
        for (int i = 0; i < original.VertexCount; i += step)
        {
            double px = op[i * 3], py = op[i * 3 + 1], pz = op[i * 3 + 2];
            int cx = Math.Clamp(CellOf(px, 0), -1, perSide), cy = Math.Clamp(CellOf(py, 1), -1, perSide), cz = Math.Clamp(CellOf(pz, 2), -1, perSide);
            double best = double.MaxValue;
            // Search outward one layer of boxes at a time; stop once nothing further out could be closer.
            for (int ring = 0; ring <= reach; ring++)
            {
                for (int x = cx - ring; x <= cx + ring; x++)
                for (int y = cy - ring; y <= cy + ring; y++)
                for (int z = cz - ring; z <= cz + ring; z++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Max(Math.Abs(y - cy), Math.Abs(z - cz))) != ring) continue;
                    if (!grid.TryGetValue(Key(x, y, z), out List<int>? list)) continue;
                    foreach (int t in list)
                    {
                        double d = PointToTriangleSquared(px, py, pz, rp, ri[t] * 3, ri[t + 1] * 3, ri[t + 2] * 3);
                        if (d < best) best = d;
                    }
                }
                if (best < double.MaxValue && Math.Sqrt(best) <= ring * cell) break;
            }
            if (best < double.MaxValue) distances.Add(Math.Sqrt(best));
        }

        if (distances.Count == 0) return (0, 0, 0, 0);
        distances.Sort();
        int beyond = distances.Count - distances.FindIndex(d => d > tolerance);
        if (beyond > distances.Count) beyond = 0;   // FindIndex gave -1: nothing is beyond the tolerance.
        return (distances[^1], distances[distances.Count / 2], distances.Count, (double)beyond / distances.Count);
    }

    /// <summary>Squared distance from a point to the nearest point of a triangle.</summary>
    private static double PointToTriangleSquared(double px, double py, double pz, float[] v, int a, int b, int c)
    {
        double ax = v[a], ay = v[a + 1], az = v[a + 2];
        double abx = v[b] - ax, aby = v[b + 1] - ay, abz = v[b + 2] - az;
        double acx = v[c] - ax, acy = v[c + 1] - ay, acz = v[c + 2] - az;
        double apx = px - ax, apy = py - ay, apz = pz - az;

        double d1 = abx * apx + aby * apy + abz * apz;
        double d2 = acx * apx + acy * apy + acz * apz;
        double s, t;
        if (d1 <= 0 && d2 <= 0) { s = 0; t = 0; }
        else
        {
            double bpx = apx - abx, bpy = apy - aby, bpz = apz - abz;
            double d3 = abx * bpx + aby * bpy + abz * bpz;
            double d4 = acx * bpx + acy * bpy + acz * bpz;
            if (d3 >= 0 && d4 <= d3) { s = 1; t = 0; }
            else
            {
                double vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0) { s = d1 / (d1 - d3); t = 0; }
                else
                {
                    double cpx = apx - acx, cpy = apy - acy, cpz = apz - acz;
                    double d5 = abx * cpx + aby * cpy + abz * cpz;
                    double d6 = acx * cpx + acy * cpy + acz * cpz;
                    if (d6 >= 0 && d5 <= d6) { s = 0; t = 1; }
                    else
                    {
                        double vb = d5 * d2 - d1 * d6;
                        if (vb <= 0 && d2 >= 0 && d6 <= 0) { s = 0; t = d2 / (d2 - d6); }
                        else
                        {
                            double va = d3 * d6 - d5 * d4;
                            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0)
                            {
                                double w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                                s = 1 - w; t = w;
                            }
                            else
                            {
                                double sum = va + vb + vc;
                                if (sum == 0) { s = 0; t = 0; }
                                else { s = vb / sum; t = vc / sum; }
                            }
                        }
                    }
                }
            }
        }
        double qx = ax + abx * s + acx * t - px, qy = ay + aby * s + acy * t - py, qz = az + abz * s + acz * t - pz;
        return qx * qx + qy * qy + qz * qz;
    }
}
