// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;

namespace Bones.Core;

/// <summary>
/// The three ways a cloud of points spreads most, middling and least (its
/// principal axes): for a long bone, its length, its breadth and its depth.
/// Spin can turn a scan about any of them (R-02). Worked out from the
/// spread of the points about their middle (their covariance), whose
/// directions are found by Jacobi rotations.
/// </summary>
public static class PrincipalAxes
{
    /// <summary>
    /// The middle of the points and their three axes, the most spread first,
    /// each a unit vector, with how far the points spread along each (the
    /// root mean square). Points come as x, y, z in a row; every step-th is
    /// taken, so a large scan is quick.
    /// </summary>
    public static (double[] Middle, double[][] Axes, double[] Spread) Of(float[] xyz, int step = 1)
    {
        step = Math.Max(1, step);
        int count = 0;
        double mx = 0, my = 0, mz = 0;
        for (int i = 0; i + 2 < xyz.Length; i += 3 * step)
        {
            mx += xyz[i]; my += xyz[i + 1]; mz += xyz[i + 2];
            count++;
        }
        double[][] unit = { new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 } };
        if (count == 0) return (new double[3], unit, new double[3]);
        mx /= count; my /= count; mz /= count;
        double[,] c = new double[3, 3];
        for (int i = 0; i + 2 < xyz.Length; i += 3 * step)
        {
            double[] d = { xyz[i] - mx, xyz[i + 1] - my, xyz[i + 2] - mz };
            for (int r = 0; r < 3; r++)
                for (int k = 0; k < 3; k++) c[r, k] += d[r] * d[k];
        }
        for (int r = 0; r < 3; r++)
            for (int k = 0; k < 3; k++) c[r, k] /= count;

        // Jacobi rotations until what lies off the diagonal is gone.
        double[,] v = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 50; sweep++)
        {
            double off = Math.Abs(c[0, 1]) + Math.Abs(c[0, 2]) + Math.Abs(c[1, 2]);
            if (off < 1e-15 * (Math.Abs(c[0, 0]) + Math.Abs(c[1, 1]) + Math.Abs(c[2, 2]) + 1e-300)) break;
            foreach ((int p, int q) in new[] { (0, 1), (0, 2), (1, 2) })
            {
                if (Math.Abs(c[p, q]) < 1e-300) continue;
                double theta = (c[q, q] - c[p, p]) / (2 * c[p, q]);
                double t = Math.Sign(theta == 0 ? 1 : theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                double cos = 1 / Math.Sqrt(t * t + 1), sin = t * cos;
                for (int k = 0; k < 3; k++)
                {
                    double ckp = c[k, p], ckq = c[k, q];
                    c[k, p] = cos * ckp - sin * ckq;
                    c[k, q] = sin * ckp + cos * ckq;
                }
                for (int k = 0; k < 3; k++)
                {
                    double cpk = c[p, k], cqk = c[q, k];
                    c[p, k] = cos * cpk - sin * cqk;
                    c[q, k] = sin * cpk + cos * cqk;
                }
                for (int k = 0; k < 3; k++)
                {
                    double vkp = v[k, p], vkq = v[k, q];
                    v[k, p] = cos * vkp - sin * vkq;
                    v[k, q] = sin * vkp + cos * vkq;
                }
            }
        }
        int[] order = { 0, 1, 2 };
        Array.Sort(order, (a, b) => c[b, b].CompareTo(c[a, a]));
        double[][] axes = new double[3][];
        double[] spread = new double[3];
        for (int k = 0; k < 3; k++)
        {
            int col = order[k];
            double[] axis = { v[0, col], v[1, col], v[2, col] };
            // The largest part positive, so the same scan always gives the same way round.
            int big = 0;
            for (int a = 1; a < 3; a++) if (Math.Abs(axis[a]) > Math.Abs(axis[big])) big = a;
            if (axis[big] < 0) for (int a = 0; a < 3; a++) axis[a] = -axis[a];
            axes[k] = axis;
            spread[k] = Math.Sqrt(Math.Max(c[col, col], 0));
        }
        return (new[] { mx, my, mz }, axes, spread);
    }
}
