// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core;

/// <summary>The words a section plane is known by: how it was first laid through the model.</summary>
public static class SectionKind
{
    public const string Transverse = "transverse", Sagittal = "sagittal", Coronal = "coronal", AcrossLength = "length", FacingView = "view", Free = "free",
        ThreePoints = "points";

    public static bool IsKnown(string kind) => kind is Transverse or Sagittal or Coronal or AcrossLength or FacingView or Free or ThreePoints;
}

/// <summary>
/// A plane through a model, in the model's own coordinates, for looking
/// inside it. The plane lies square to <see cref="Axis"/>, <see cref="At"/>
/// along it. The part of the model on the near side of the plane (less far
/// along the axis) is kept on show and the rest is left undrawn, or the
/// other way round with <see cref="KeepBeyond"/>. With a
/// <see cref="Thickness"/>, only a slab that thick is kept, lying behind the
/// plane (the plane is its face toward the viewer, the "cut face"). With
/// <see cref="Across"/> as well, the slab is closed on its four sides too and
/// only a box is kept: from <see cref="AcrossLow"/> to <see cref="AcrossHigh"/>
/// along <see cref="Across"/>, and from <see cref="UpLow"/> to
/// <see cref="UpHigh"/> along <see cref="Up"/>. Nothing here changes a model:
/// a section is a way of looking.
/// </summary>
public sealed record SectionPlane(string Kind, double[] Axis, double At, bool KeepBeyond = false, double Thickness = 0,
    double[]? Across = null, double AcrossLow = 0, double AcrossHigh = 0, double UpLow = 0, double UpHigh = 0)
{
    /// <summary>
    /// With two ends (a slab or a box): keep what lies outside them instead,
    /// leaving the stretch between the two ends undrawn (2026-12-10).
    /// It means nothing for a plane alone, which has one end.
    /// </summary>
    public bool KeepOutside { get; init; }

    /// <summary>True when what lies outside the two ends is kept: a slab or a box turned inside out.</summary>
    public bool KeepsOutside => KeepOutside && Thickness > 0;

    /// <summary>The same two ends, keeping what is between them (false) or what is outside them (true).</summary>
    public SectionPlane KeepingOutside(bool outside) => this with { KeepOutside = outside && Thickness > 0 };

    /// <summary>True when only a slab is kept (a box is a slab too).</summary>
    public bool IsSlab => Thickness > 0;
    /// <summary>True when only a box is kept.</summary>
    public bool IsBox => Thickness > 0 && Across != null;

    /// <summary>The third direction of a box: square to <see cref="Axis"/> and <see cref="Across"/>. Nothing for a plane or a slab.</summary>
    public double[] Up => Across == null ? new double[3] : new[]
    {
        Axis[1] * Across[2] - Axis[2] * Across[1], Axis[2] * Across[0] - Axis[0] * Across[2], Axis[0] * Across[1] - Axis[1] * Across[0],
    };

    /// <summary>How far along the axis a point is, less the plane's place: negative on the near side.</summary>
    public double Beyond(double x, double y, double z) => Axis[0] * x + Axis[1] * y + Axis[2] * z - At;

    /// <summary>The stretch along the axis that is kept: the far end is open (infinite) without a thickness.</summary>
    public (double Low, double High) AlongAxis => KeepBeyond
        ? (At, Thickness > 0 ? At + Thickness : double.PositiveInfinity)
        : (Thickness > 0 ? At - Thickness : double.NegativeInfinity, At);

    /// <summary>How far outside the part kept a point lies: 0 or less inside it, more than 0 in the part left undrawn.</summary>
    public double Outside(double x, double y, double z)
    {
        double d = KeepBeyond ? -Beyond(x, y, z) : Beyond(x, y, z);
        double outside = d;
        if (Thickness > 0) outside = Math.Max(outside, -Thickness - d);
        if (Across != null && Thickness > 0)
        {
            double a = Across[0] * x + Across[1] * y + Across[2] * z;
            double[] up = Up;
            double u = up[0] * x + up[1] * y + up[2] * z;
            outside = Math.Max(outside, Math.Max(Math.Max(a - AcrossHigh, AcrossLow - a), Math.Max(u - UpHigh, UpLow - u)));
        }
        // Kept outside its two ends: what was the part kept is the part left undrawn.
        return KeepsOutside ? -outside : outside;
    }

    /// <summary>True for a point that is left undrawn.</summary>
    public bool CutsAway(double x, double y, double z) => Outside(x, y, z) > 0;

    /// <summary>The direction out of the kept part, through the cut: the way the cut face looks.</summary>
    public double[] FaceDirection => KeepBeyond ? new[] { -Axis[0], -Axis[1], -Axis[2] } : new[] { Axis[0], Axis[1], Axis[2] };

    /// <summary>
    /// The same plane, keeping the other side. A slab or a box keeps the same
    /// part of the model: its other face becomes the cut face.
    /// </summary>
    public SectionPlane Flipped() => Thickness > 0
        ? this with { KeepBeyond = !KeepBeyond, At = KeepBeyond ? At + Thickness : At - Thickness }
        : this with { KeepBeyond = !KeepBeyond };

    public SectionPlane MovedTo(double at) => this with { At = at };

    /// <summary>The plane alone: no slab, no box.</summary>
    public SectionPlane AsPlane() => this with { Thickness = 0, Across = null, AcrossLow = 0, AcrossHigh = 0, UpLow = 0, UpHigh = 0, KeepOutside = false };

    /// <summary>A slab of this thickness behind the cut face; a box keeps its sides. A thickness of nothing gives the plane alone.</summary>
    public SectionPlane WithThickness(double thickness) => thickness > 0 && !double.IsInfinity(thickness)
        ? this with { Thickness = thickness }
        : AsPlane();

    /// <summary>A slab, its sides open: what a box is without its sides.</summary>
    public SectionPlane AsSlab(double thickness) => AsPlane().WithThickness(thickness).KeepingOutside(KeepOutside);

    /// <summary>A box: this slab, closed on its sides. A slab with no thickness, or sides with no width, gives none.</summary>
    public SectionPlane? AsBox(double[] across, double acrossLow, double acrossHigh, double upLow, double upHigh) =>
        Thickness > 0 ? Of(Kind, Axis, At, KeepBeyond, Thickness, across, acrossLow, acrossHigh, upLow, upHigh)?.KeepingOutside(KeepOutside) : null;

    /// <summary>
    /// The plane with its axis made one long. A plane with no direction has
    /// none. A box's direction across is turned square to the axis; a box
    /// with no direction across, no width or no thickness is a slab.
    /// </summary>
    public static SectionPlane? Of(string kind, double[] axis, double at, bool keepBeyond = false, double thickness = 0,
        double[]? across = null, double acrossLow = 0, double acrossHigh = 0, double upLow = 0, double upHigh = 0)
    {
        if (axis.Length != 3 || axis.Any(a => double.IsNaN(a) || double.IsInfinity(a)) || double.IsNaN(at) || double.IsInfinity(at)) return null;
        double length = Math.Sqrt(axis[0] * axis[0] + axis[1] * axis[1] + axis[2] * axis[2]);
        if (length < 1e-9) return null;
        double[] unit = { axis[0] / length, axis[1] / length, axis[2] / length };
        thickness = double.IsNaN(thickness) || double.IsInfinity(thickness) || thickness < 0 ? 0 : thickness;
        SectionPlane plane = new(SectionKind.IsKnown(kind) ? kind : SectionKind.Free, unit, at, keepBeyond, thickness);
        if (across == null || thickness <= 0 || across.Length != 3) return plane;
        double[] numbers = { across[0], across[1], across[2], acrossLow, acrossHigh, upLow, upHigh };
        if (numbers.Any(n => double.IsNaN(n) || double.IsInfinity(n))) return plane;
        double along = unit[0] * across[0] + unit[1] * across[1] + unit[2] * across[2];
        double[] square = { across[0] - unit[0] * along, across[1] - unit[1] * along, across[2] - unit[2] * along };
        double squareLength = Math.Sqrt(square[0] * square[0] + square[1] * square[1] + square[2] * square[2]);
        if (squareLength < 1e-9) return plane;
        if (acrossHigh < acrossLow) (acrossLow, acrossHigh) = (acrossHigh, acrossLow);
        if (upHigh < upLow) (upLow, upHigh) = (upHigh, upLow);
        if (acrossHigh - acrossLow <= 0 || upHigh - upLow <= 0) return plane;
        return plane with
        {
            Across = new[] { square[0] / squareLength, square[1] / squareLength, square[2] / squareLength },
            AcrossLow = acrossLow, AcrossHigh = acrossHigh, UpLow = upLow, UpHigh = upHigh,
        };
    }

    /// <summary>Why three points did not settle a plane: two of them are the same spot, or all three lie (almost) on one line.</summary>
    public const string SameSpot = "same spot", OnOneLine = "on one line";

    /// <summary>
    /// How flat three points may lie before they are taken as being on one
    /// line: the triangle's height over its longest side, as a share of that
    /// side. Below this, a small slip in picking one of them would turn the
    /// plane a long way about that line.
    /// </summary>
    public const double LeastSpread = 0.005;

    /// <summary>
    /// The plane through three points (in the model's coordinates), of the
    /// kind <see cref="SectionKind.ThreePoints"/>. With
    /// <paramref name="facing"/> (the way toward the viewer) the part kept
    /// is chosen so that the cut face looks that way. None when two points
    /// are the same spot or the three lie on one line, with
    /// <paramref name="problem"/> saying which.
    /// </summary>
    public static SectionPlane? Through(double[] a, double[] b, double[] c, double[]? facing, out string problem)
    {
        problem = "";
        if (a.Length != 3 || b.Length != 3 || c.Length != 3 || a.Concat(b).Concat(c).Any(n => double.IsNaN(n) || double.IsInfinity(n)))
        {
            problem = SameSpot;
            return null;
        }
        double[] ab = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, ac = { c[0] - a[0], c[1] - a[1], c[2] - a[2] }, bc = { c[0] - b[0], c[1] - b[1], c[2] - b[2] };
        static double Length(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        double longest = Math.Max(Length(ab), Math.Max(Length(ac), Length(bc))), shortest = Math.Min(Length(ab), Math.Min(Length(ac), Length(bc)));
        if (longest <= 0 || shortest <= longest * 1e-6)
        {
            problem = SameSpot;
            return null;
        }
        double[] normal = { ab[1] * ac[2] - ab[2] * ac[1], ab[2] * ac[0] - ab[0] * ac[2], ab[0] * ac[1] - ab[1] * ac[0] };
        // Twice the triangle's area over its longest side is its height onto that side.
        double height = Length(normal) / longest;
        if (height < LeastSpread * longest)
        {
            problem = OnOneLine;
            return null;
        }
        double length = Length(normal);
        double[] axis = { normal[0] / length, normal[1] / length, normal[2] / length };
        double at = (axis[0] * (a[0] + b[0] + c[0]) + axis[1] * (a[1] + b[1] + c[1]) + axis[2] * (a[2] + b[2] + c[2])) / 3;
        bool keepBeyond = facing is { Length: 3 } && axis[0] * facing[0] + axis[1] * facing[1] + axis[2] * facing[2] < 0;
        return Of(SectionKind.ThreePoints, axis, at, keepBeyond);
    }

    /// <summary>The plane as one word, for a bookmark: "transverse;0;0;1;12.5;near;0", with ";box;" and the box's direction and sides after it for a box.</summary>
    public string ToWord()
    {
        List<string> parts = new() { Kind, Number(Axis[0]), Number(Axis[1]), Number(Axis[2]), Number(At), KeepBeyond ? "beyond" : "near", Number(Thickness) };
        if (IsBox)
            parts.AddRange(new[] { "box", Number(Across![0]), Number(Across[1]), Number(Across[2]), Number(AcrossLow), Number(AcrossHigh), Number(UpLow), Number(UpHigh) });
        // Last, and only when it is so: what is outside the two ends is kept.
        if (KeepsOutside) parts.Add("outside");
        return string.Join(";", parts);
    }

    /// <summary>Read a plane back from its word. Anything that is not a sound plane gives none; a box that cannot be read is read as its slab.</summary>
    public static SectionPlane? FromWord(string? word)
    {
        if (string.IsNullOrWhiteSpace(word)) return null;
        string[] parts = word.Split(';');
        if (parts.Length < 6) return null;
        double[] numbers = new double[5];
        int[] where = { 1, 2, 3, 4, 6 };
        for (int i = 0; i < 5; i++)
        {
            if (where[i] >= parts.Length) { numbers[i] = 0; continue; }
            if (!double.TryParse(parts[where[i]], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i])) return null;
        }
        if (parts[5] != "beyond" && parts[5] != "near") return null;
        double[]? box = null;
        if (parts.Length >= 15 && parts[7] == "box")
        {
            box = new double[7];
            for (int i = 0; i < 7 && box != null; i++)
                if (!double.TryParse(parts[8 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out box[i])) box = null;
        }
        bool outside = parts[^1] == "outside";
        SectionPlane? read = box == null
            ? Of(parts[0], new[] { numbers[0], numbers[1], numbers[2] }, numbers[3], parts[5] == "beyond", numbers[4])
            : Of(parts[0], new[] { numbers[0], numbers[1], numbers[2] }, numbers[3], parts[5] == "beyond", numbers[4], new[] { box[0], box[1], box[2] }, box[3], box[4], box[5], box[6]);
        return read?.KeepingOutside(outside);
    }

    /// <summary>The word of a plane as a bookmark keeps it: a sound word made regular, anything else empty.</summary>
    public static string Kept(string? word) => FromWord(word)?.ToWord() ?? "";

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    public bool Equals(SectionPlane? other) => other != null && Kind == other.Kind && KeepBeyond == other.KeepBeyond && At == other.At && Thickness == other.Thickness && KeepsOutside == other.KeepsOutside
        && Axis[0] == other.Axis[0] && Axis[1] == other.Axis[1] && Axis[2] == other.Axis[2]
        && (Across == null) == (other.Across == null)
        && (Across == null || (Across[0] == other.Across![0] && Across[1] == other.Across[1] && Across[2] == other.Across[2]
            && AcrossLow == other.AcrossLow && AcrossHigh == other.AcrossHigh && UpLow == other.UpLow && UpHigh == other.UpHigh));

    public override int GetHashCode() => HashCode.Combine(HashCode.Combine(Kind, KeepBeyond, At, Thickness, Axis[0], Axis[1], Axis[2]), KeepsOutside,
        Across == null ? 0 : HashCode.Combine(Across[0], Across[1], Across[2], AcrossLow, AcrossHigh, UpLow, UpHigh));
}

/// <summary>
/// One face of a slab or a box where it cuts the model: a plane, square to
/// <see cref="Normal"/> (out of the part kept) at <see cref="At"/> along it,
/// and the stretch of it that bounds the part kept, from low to high along
/// two directions in it. An open side (a slab's) is marked by no bounds.
/// </summary>
public sealed class SectionFace
{
    public double[] Normal = { 0, 0, 1 };
    public double At;
    public double[] U = { 1, 0, 0 }, V = { 0, 1, 0 };
    /// <summary>Where the face's stretch begins and ends along U and V; all four are NaN while it is open (a slab's faces), to be fitted round the outline.</summary>
    public double ULow = double.NaN, UHigh = double.NaN, VLow = double.NaN, VHigh = double.NaN;
    public bool Bounded => !double.IsNaN(ULow);

    /// <summary>
    /// The faces a section cuts the model with: none for a plane alone (its
    /// cut is filled in another way); the cut face and the far face of a
    /// slab; and those and the four sides of a box. The cut face is first.
    /// </summary>
    public static List<SectionFace> Of(SectionPlane plane)
    {
        List<SectionFace> faces = new();
        if (!plane.IsSlab) return faces;
        (double low, double high) = plane.AlongAxis;
        double[] a = plane.Axis, f = plane.FaceDirection;
        double[] back = { -f[0], -f[1], -f[2] };
        // The cut face is where the plane is; the far face is the thickness behind it.
        double cutAt = plane.KeepBeyond ? -low : high, farAt = plane.KeepBeyond ? high : -low;
        if (plane.IsBox)
        {
            double[] w = plane.Across!, up = plane.Up;
            faces.Add(new SectionFace { Normal = f, At = cutAt, U = w, V = up, ULow = plane.AcrossLow, UHigh = plane.AcrossHigh, VLow = plane.UpLow, VHigh = plane.UpHigh });
            faces.Add(new SectionFace { Normal = back, At = farAt, U = w, V = up, ULow = plane.AcrossLow, UHigh = plane.AcrossHigh, VLow = plane.UpLow, VHigh = plane.UpHigh });
            faces.Add(new SectionFace { Normal = w, At = plane.AcrossHigh, U = a, V = up, ULow = low, UHigh = high, VLow = plane.UpLow, VHigh = plane.UpHigh });
            faces.Add(new SectionFace { Normal = new[] { -w[0], -w[1], -w[2] }, At = -plane.AcrossLow, U = a, V = up, ULow = low, UHigh = high, VLow = plane.UpLow, VHigh = plane.UpHigh });
            faces.Add(new SectionFace { Normal = up, At = plane.UpHigh, U = a, V = w, ULow = low, UHigh = high, VLow = plane.AcrossLow, VHigh = plane.AcrossHigh });
            faces.Add(new SectionFace { Normal = new[] { -up[0], -up[1], -up[2] }, At = -plane.UpLow, U = a, V = w, ULow = low, UHigh = high, VLow = plane.AcrossLow, VHigh = plane.AcrossHigh });
            return faces;
        }
        (double[] u, double[] v) = SectionCutter.InPlane(a);
        faces.Add(new SectionFace { Normal = f, At = cutAt, U = u, V = v });
        faces.Add(new SectionFace { Normal = back, At = farAt, U = u, V = v });
        return faces;
    }
}

/// <summary>
/// A picture of where a face of a slab or a box lies in bone: the closed
/// lines its plane cuts from the model, filled the way a drawing fills a
/// section (inside an odd number of lines is bone), on a grid of cells over
/// a stretch of the plane. Open runs, where the scan does not close, cannot
/// be filled and are left out.
/// </summary>
public static class SectionMask
{
    /// <summary>The closed loops of an outline as x y pairs along two directions of its plane.</summary>
    public static List<double[]> Flat(SectionOutline outline, double[] u, double[] v)
    {
        List<double[]> flat = new();
        foreach (SectionLoop loop in outline.Loops)
        {
            if (!loop.Closed || loop.PointCount < 3) continue;
            double[] xy = new double[loop.PointCount * 2];
            for (int i = 0; i < loop.PointCount; i++)
            {
                double x = loop.Points[i * 3], y = loop.Points[i * 3 + 1], z = loop.Points[i * 3 + 2];
                xy[i * 2] = x * u[0] + y * u[1] + z * u[2];
                xy[i * 2 + 1] = x * v[0] + y * v[1] + z * v[2];
            }
            flat.Add(xy);
        }
        return flat;
    }

    /// <summary>True when a spot lies inside an odd number of the loops: in bone.</summary>
    public static bool Inside(IEnumerable<double[]> flat, double x, double y)
    {
        bool inside = false;
        foreach (double[] xy in flat)
        {
            int count = xy.Length / 2;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                double xi = xy[i * 2], yi = xy[i * 2 + 1], xj = xy[j * 2], yj = xy[j * 2 + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>The stretch the loops cover, as (low x, high x, low y, high y); all NaN with none.</summary>
    public static (double XLow, double XHigh, double YLow, double YHigh) Reach(IEnumerable<double[]> flat)
    {
        double xl = double.PositiveInfinity, xh = double.NegativeInfinity, yl = double.PositiveInfinity, yh = double.NegativeInfinity;
        foreach (double[] xy in flat)
            for (int i = 0; i < xy.Length; i += 2)
            {
                xl = Math.Min(xl, xy[i]); xh = Math.Max(xh, xy[i]);
                yl = Math.Min(yl, xy[i + 1]); yh = Math.Max(yh, xy[i + 1]);
            }
        return xl > xh ? (double.NaN, double.NaN, double.NaN, double.NaN) : (xl, xh, yl, yh);
    }

    /// <summary>
    /// Fill the cells of a grid <paramref name="width"/> by
    /// <paramref name="height"/> over x from xLow to xHigh and y from yLow to
    /// yHigh: 255 where the middle of a cell is in bone, 0 elsewhere. Row 0 is
    /// at yLow.
    /// </summary>
    public static byte[] Fill(IReadOnlyList<double[]> flat, double xLow, double xHigh, double yLow, double yHigh, int width, int height)
    {
        byte[] cells = new byte[Math.Max(width, 0) * Math.Max(height, 0)];
        if (width <= 0 || height <= 0 || !(xHigh > xLow) || !(yHigh > yLow)) return cells;
        double cellX = (xHigh - xLow) / width, cellY = (yHigh - yLow) / height;
        // The places where each row's middle crosses a line, found edge by edge.
        List<double>[] crossings = new List<double>[height];
        foreach (double[] xy in flat)
        {
            int count = xy.Length / 2;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                double x0 = (xy[j * 2] - xLow) / cellX, y0 = (xy[j * 2 + 1] - yLow) / cellY;
                double x1 = (xy[i * 2] - xLow) / cellX, y1 = (xy[i * 2 + 1] - yLow) / cellY;
                if (y0 == y1) continue;
                double top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
                int first = Math.Max(0, (int)Math.Ceiling(top - 0.5)), last = Math.Min(height - 1, (int)Math.Ceiling(bottom - 0.5) - 1);
                for (int row = first; row <= last; row++)
                {
                    double middle = row + 0.5;
                    (crossings[row] ??= new List<double>()).Add(x0 + (x1 - x0) * (middle - y0) / (y1 - y0));
                }
            }
        }
        for (int row = 0; row < height; row++)
        {
            List<double>? xs = crossings[row];
            if (xs == null || xs.Count < 2) continue;
            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                int from = Math.Max(0, (int)Math.Ceiling(xs[k] - 0.5)), to = Math.Min(width - 1, (int)Math.Ceiling(xs[k + 1] - 0.5) - 1);
                for (int column = from; column <= to; column++) cells[row * width + column] = 255;
            }
        }
        return cells;
    }
}

/// <summary>One line of a section's outline: a closed loop round a piece of bone or round a hollow in it, or an open run where the scan's surface does not close.</summary>
public sealed class SectionLoop
{
    /// <summary>The points in order, x y z each, in the model's coordinates. A closed loop does not repeat its first point.</summary>
    public double[] Points = Array.Empty<double>();
    public bool Closed;
    /// <summary>The length of the line; for a closed loop, all the way round.</summary>
    public double Length;
    /// <summary>The area a closed loop encloses, hollows inside it not taken off. Nothing for an open run.</summary>
    public double Area;
    /// <summary>How many other loops this one lies inside: 0 is the outside of a piece of bone, 1 a hollow in it, 2 bone again inside the hollow.</summary>
    public int Depth;
    public int PointCount => Points.Length / 3;
}

/// <summary>
/// The outline a plane cuts from a model's surface, worked out exactly from
/// its triangles, with the figures a tape and a calliper would give at that
/// level. Lengths and areas are in the model's units.
/// </summary>
public sealed class SectionOutline
{
    public IReadOnlyList<SectionLoop> Loops = Array.Empty<SectionLoop>();
    /// <summary>True when the plane meets the surface and every line it cuts closes on itself: the figures can then be trusted. A scan that is open where the plane passes gives open runs; see <see cref="PartlyClosed"/>.</summary>
    public bool Closed;
    /// <summary>Separate pieces of bone the plane passes through.</summary>
    public int Pieces;
    /// <summary>Hollows: loops that lie inside bone.</summary>
    public int Hollows;
    /// <summary>The length round the outside of every piece (the tape's figure).</summary>
    public double Perimeter;
    /// <summary>The length round every hollow.</summary>
    public double InnerPerimeter;
    /// <summary>The area inside the outer outlines, hollows included.</summary>
    public double TotalArea;
    /// <summary>The area of bone: the total less the hollows.</summary>
    public double Area;
    /// <summary>The area of the hollows.</summary>
    public double HollowArea;
    /// <summary>The greatest and least breadth of the largest piece, as between the jaws of a calliper.</summary>
    public double GreatestBreadth, LeastBreadth;
    /// <summary>The middle of the bone's area, in the model's coordinates.</summary>
    public double[] Centroid = { 0, 0, 0 };
    /// <summary>The greatest and least second moments of the bone's area about axes through its middle (length to the fourth power): how the section resists bending.</summary>
    public double GreatestMoment, LeastMoment;
    /// <summary>The direction, in the plane, of the axis about which the section resists bending most.</summary>
    public double[] GreatestMomentAxis = { 0, 0, 0 };
    /// <summary>The length of every line cut, open runs included.</summary>
    public double LineLength;
    /// <summary>The middle of the outline for a name to hover at: the middle of the bone's area where a line closes, otherwise the mean of the line's points.</summary>
    public double[] Middle()
    {
        if (Pieces > 0 && Area > 0) return new[] { Centroid[0], Centroid[1], Centroid[2] };
        double[] middle = new double[3];
        int all = Loops.Sum(l => l.PointCount);
        if (all == 0) return middle;
        foreach (SectionLoop loop in Loops)
            for (int i = 0; i < loop.Points.Length; i++) middle[i % 3] += loop.Points[i] / all;
        return middle;
    }
    /// <summary>Lines that do not close on themselves: the scan's surface is open where the plane passes.</summary>
    public int OpenRuns;
    /// <summary>The length of the open runs together.</summary>
    public double OpenLength;
    /// <summary>
    /// True when some of the lines cut close and some do not. The figures
    /// are then of the closed outlines only. Bone and hollow are told apart
    /// by counting the closed loops a loop lies inside, so where the line
    /// round a piece is open, a hollow in it is counted as bone.
    /// </summary>
    public bool PartlyClosed => OpenRuns > 0 && Pieces > 0;
    public bool Empty => Loops.Count == 0;
}

/// <summary>A section's figures as lines of text: what a tape and a calliper would give at that level, in the unit shown.</summary>
public static class SectionFigures
{
    /// <summary>
    /// The lines for an outline. Where every line closes, the full figures.
    /// Where some close and some do not, the figures of those that close,
    /// under a warning that says so. Where none closes, the length of line
    /// cut and no area: none is made up.
    /// </summary>
    public static List<string> Lines(SectionOutline outline)
    {
        List<string> lines = new();
        if (outline.Empty)
        {
            lines.Add("The plane does not meet the scan here");
            return lines;
        }
        if (!outline.Closed && !outline.PartlyClosed)
        {
            lines.Add("The scan's surface is open here:");
            lines.Add("the outline does not close, so no area");
            lines.Add("Line cut: " + Measure.Show(outline.LineLength));
            return lines;
        }
        if (outline.PartlyClosed)
        {
            lines.Add(outline.OpenRuns == 1 ? "1 line does not close: the scan's surface" : $"{outline.OpenRuns} lines do not close: the scan's surface");
            lines.Add("is open there. The figures are of the");
            lines.Add("closed outlines only; where a line is");
            lines.Add("open, a hollow can be counted as bone.");
            lines.Add("Open lines: " + Measure.Show(outline.OpenLength) + " of " + Measure.Show(outline.LineLength) + " cut");
        }
        if (outline.Pieces > 1) lines.Add($"{outline.Pieces} pieces, measured together");
        lines.Add("Round the outside: " + Measure.Show(outline.Perimeter));
        lines.Add("Area of bone: " + Measure.ShowArea(outline.Area));
        lines.Add("Greatest breadth: " + Measure.Show(outline.GreatestBreadth));
        lines.Add("Least breadth: " + Measure.Show(outline.LeastBreadth) + (outline.Pieces > 1 ? "  (largest piece)" : ""));
        if (outline.Hollows == 0) lines.Add("Outer outline only: no hollow is cut here");
        else
        {
            lines.Add($"Hollow{(outline.Hollows > 1 ? $"s ({outline.Hollows})" : "")}: " + Measure.ShowArea(outline.HollowArea) + ", round " + Measure.Show(outline.InnerPerimeter));
            lines.Add("Whole area: " + Measure.ShowArea(outline.TotalArea));
            lines.Add("Second moments: " + Fourth(outline.GreatestMoment) + " and " + Fourth(outline.LeastMoment));
        }
        return lines;
    }

    /// <summary>A second moment of area (a length to the fourth power, in the model's units) in the unit shown.</summary>
    public static string Fourth(double value)
    {
        double scale = Measure.ModelScale;
        double mm4 = value * scale * scale * scale * scale;
        string mark = Measure.ScaleUnconfirmed ? Measure.UnconfirmedMark : "";
        if (Measure.Unit == LengthUnit.Inches) return (mm4 / Math.Pow(Measure.MillimetresPerInch, 4)).ToString("0.####", CultureInfo.InvariantCulture) + " in⁴" + mark;
        return mm4.ToString(mm4 >= 1000 ? "#,0" : "0.##", CultureInfo.InvariantCulture) + " mm⁴" + mark;
    }
}

/// <summary>
/// Cuts a model's surface with planes. Made once for a model (points at the
/// same place are made one, as in <see cref="SurfaceGraph"/>), then asked
/// for as many planes as wanted: one cut of half a million triangles takes
/// a few thousandths of a second.
/// </summary>
public sealed class SectionCutter
{
    private readonly double[] _points;     // welded, x y z
    private readonly int[] _triangles;     // welded point numbers
    private readonly double[] _beyond;     // scratch: each point's place along the axis
    private readonly double[] _mean = new double[3];

    public int PointCount => _points.Length / 3;
    public int TriangleCount => _triangles.Length / 3;

    public SectionCutter(float[] positions, int[] indices)
    {
        int vertexCount = positions.Length / 3;
        int[] weld = new int[vertexCount];
        Dictionary<(float, float, float), int> seen = new(vertexCount);
        List<double> points = new(positions.Length);
        for (int i = 0; i < vertexCount; i++)
        {
            (float, float, float) key = (positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
            if (!seen.TryGetValue(key, out int point))
            {
                point = points.Count / 3;
                seen[key] = point;
                points.Add(key.Item1); points.Add(key.Item2); points.Add(key.Item3);
            }
            weld[i] = point;
        }
        _points = points.ToArray();
        List<int> triangles = new(indices.Length);
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            int a = weld[indices[t]], b = weld[indices[t + 1]], c = weld[indices[t + 2]];
            // A triangle with two corners at one place has no area and cuts nothing.
            if (a == b || b == c || a == c) continue;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
        _triangles = triangles.ToArray();
        _beyond = new double[PointCount];
        int count = PointCount;
        for (int i = 0; i < count; i++)
            for (int axis = 0; axis < 3; axis++) _mean[axis] += _points[i * 3 + axis] / Math.Max(count, 1);
    }

    /// <summary>A cutter for a surface already prepared for marking features: the same scan, in the same coordinates.</summary>
    public static SectionCutter Of(SurfaceGraph surface) => new(surface.PointsForCutting, surface.TrianglesForCutting);

    /// <summary>The middle of the model's points.</summary>
    public double[] Middle => new[] { _mean[0], _mean[1], _mean[2] };

    /// <summary>How far the model reaches along a direction: the least and the greatest place of any of its points.</summary>
    public (double Low, double High) Extent(double[] axis)
    {
        if (PointCount == 0) return (0, 0);
        double low = double.MaxValue, high = double.MinValue;
        for (int i = 0; i < _points.Length; i += 3)
        {
            double d = axis[0] * _points[i] + axis[1] * _points[i + 1] + axis[2] * _points[i + 2];
            if (d < low) low = d;
            if (d > high) high = d;
        }
        return (low, high);
    }

    /// <summary>
    /// The direction the model is longest in: the line through its points
    /// that they lie closest to. For a long bone this is the line of the
    /// shaft. Which way along it is "forward" has no meaning; it is made to
    /// point toward the greater of x, y or z it mostly follows, so that it
    /// is the same every time.
    /// </summary>
    public double[] LongAxis()
    {
        int count = PointCount;
        if (count == 0) return new double[] { 0, 0, 1 };
        double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        for (int i = 0; i < _points.Length; i += 3)
        {
            double x = _points[i] - _mean[0], y = _points[i + 1] - _mean[1], z = _points[i + 2] - _mean[2];
            xx += x * x; xy += x * y; xz += x * z; yy += y * y; yz += y * z; zz += z * z;
        }
        // Repeated multiplying brings any starting direction round to the longest one.
        double[] v = { 1, 1, 1 };
        if (xx >= yy && xx >= zz) v = new double[] { 1, 0.01, 0.01 };
        else if (yy >= zz) v = new double[] { 0.01, 1, 0.01 };
        else v = new double[] { 0.01, 0.01, 1 };
        for (int step = 0; step < 200; step++)
        {
            double[] next =
            {
                xx * v[0] + xy * v[1] + xz * v[2],
                xy * v[0] + yy * v[1] + yz * v[2],
                xz * v[0] + yz * v[1] + zz * v[2],
            };
            double length = Math.Sqrt(next[0] * next[0] + next[1] * next[1] + next[2] * next[2]);
            if (length < 1e-300) break;
            next[0] /= length; next[1] /= length; next[2] /= length;
            double moved = Math.Abs(next[0] - v[0]) + Math.Abs(next[1] - v[1]) + Math.Abs(next[2] - v[2]);
            v = next;
            if (moved < 1e-13) break;
        }
        int main = Math.Abs(v[0]) >= Math.Abs(v[1]) && Math.Abs(v[0]) >= Math.Abs(v[2]) ? 0 : Math.Abs(v[1]) >= Math.Abs(v[2]) ? 1 : 2;
        if (v[main] < 0) v = new[] { -v[0], -v[1], -v[2] };
        double norm = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        return norm > 0 ? new[] { v[0] / norm, v[1] / norm, v[2] / norm } : new double[] { 0, 0, 1 };
    }

    /// <summary>Two directions in a plane, square to its axis and to each other.</summary>
    public static (double[] U, double[] V) InPlane(double[] axis)
    {
        double[] other = Math.Abs(axis[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 };
        double[] u = AnatomicalFrame.Cross(axis, other);
        double length = Math.Sqrt(u[0] * u[0] + u[1] * u[1] + u[2] * u[2]);
        u = new[] { u[0] / length, u[1] / length, u[2] / length };
        return (u, AnatomicalFrame.Cross(axis, u));
    }

    /// <summary>The outline the plane cuts, and its figures. The side kept and any thickness make no difference: the outline is where the plane itself meets the surface.</summary>
    public SectionOutline Cut(SectionPlane plane) => Cut(plane.Axis, plane.At);

    /// <summary>The outline cut by the plane square to <paramref name="axis"/> (one long) at <paramref name="at"/> along it.</summary>
    public SectionOutline Cut(double[] axis, double at)
    {
        int count = PointCount;
        for (int i = 0; i < count; i++)
            _beyond[i] = axis[0] * _points[i * 3] + axis[1] * _points[i * 3 + 1] + axis[2] * _points[i * 3 + 2] - at;

        // Every triangle with corners on both sides gives one short line, from one of its edges to another.
        // A point exactly on the plane counts as beyond it, so each edge is either crossed or not, with no third case,
        // and the lines of neighbouring triangles meet end to end at the edge they share.
        Dictionary<long, int> nodeOf = new();
        List<double> nodeAt = new();
        List<int> segments = new();
        int Node(int a, int b)
        {
            long key = a < b ? (long)a * count + b : (long)b * count + a;
            if (nodeOf.TryGetValue(key, out int node)) return node;
            node = nodeAt.Count / 3;
            nodeOf[key] = node;
            double da = _beyond[a], db = _beyond[b];
            double t = da / (da - db);
            for (int k = 0; k < 3; k++) nodeAt.Add(_points[a * 3 + k] + (_points[b * 3 + k] - _points[a * 3 + k]) * t);
            return node;
        }
        for (int t = 0; t < _triangles.Length; t += 3)
        {
            int a = _triangles[t], b = _triangles[t + 1], c = _triangles[t + 2];
            bool ua = _beyond[a] >= 0, ub = _beyond[b] >= 0, uc = _beyond[c] >= 0;
            if (ua == ub && ub == uc) continue;
            // The corner on its own side: the line runs between the two edges that meet at it.
            int alone = ua != ub && ua != uc ? a : ub != ua && ub != uc ? b : c;
            int first = alone == a ? b : alone == b ? c : a, second = alone == a ? c : alone == b ? a : b;
            segments.Add(Node(alone, first));
            segments.Add(Node(alone, second));
        }

        SectionOutline outline = new();
        int nodes = nodeAt.Count / 3, lines = segments.Count / 2;
        if (lines == 0) return outline;

        // Join the lines end to end. On a sound surface every end meets exactly one other.
        List<int>[] at_ = new List<int>[nodes];
        for (int s = 0; s < lines; s++)
        {
            (at_[segments[s * 2]] ??= new List<int>(2)).Add(s);
            (at_[segments[s * 2 + 1]] ??= new List<int>(2)).Add(s);
        }
        bool[] used = new bool[lines];
        List<SectionLoop> loops = new();

        List<int> Walk(int startNode, int firstLine)
        {
            List<int> run = new() { startNode };
            int node = startNode, line = firstLine;
            while (true)
            {
                used[line] = true;
                node = segments[line * 2] == node ? segments[line * 2 + 1] : segments[line * 2];
                run.Add(node);
                if (node == startNode) break;
                // Carry on only where the way is plain: one line in, one line out.
                if (at_[node].Count != 2) break;
                int next = at_[node][0] == line ? at_[node][1] : at_[node][0];
                if (used[next]) break;
                line = next;
            }
            return run;
        }

        // Open runs first, from every end that meets no other line (or more than one).
        for (int n = 0; n < nodes; n++)
        {
            if (at_[n].Count == 2) continue;
            foreach (int line in at_[n])
            {
                if (used[line]) continue;
                loops.Add(LoopOf(Walk(n, line), nodeAt));
            }
        }
        for (int s = 0; s < lines; s++)
        {
            if (used[s]) continue;
            loops.Add(LoopOf(Walk(segments[s * 2], s), nodeAt));
        }

        Measure(outline, loops, axis);
        return outline;
    }

    /// <summary>
    /// The outline and figures of loops already found on the plane square to
    /// <paramref name="axis"/> (one long): how deep each lies inside the
    /// others, the bone's area and the rest, as <see cref="Cut(double[], double)"/>
    /// gives them. The loops are kept as given and their own figures filled
    /// in; the outline lists them in its own order. For the faces of pieces
    /// cut for practice (Pieces), whose loops are found from their own
    /// triangles.
    /// </summary>
    internal static SectionOutline OutlineOf(List<SectionLoop> loops, double[] axis)
    {
        SectionOutline outline = new();
        if (loops.Count > 0) Measure(outline, new List<SectionLoop>(loops), axis);
        return outline;
    }

    private static SectionLoop LoopOf(List<int> run, List<double> nodeAt)
    {
        bool closed = run.Count > 3 && run[0] == run[^1];
        int take = closed ? run.Count - 1 : run.Count;
        double[] points = new double[take * 3];
        for (int i = 0; i < take; i++)
            for (int k = 0; k < 3; k++) points[i * 3 + k] = nodeAt[run[i] * 3 + k];
        return new SectionLoop { Points = points, Closed = closed };
    }

    private static void Measure(SectionOutline outline, List<SectionLoop> loops, double[] axis)
    {
        (double[] u, double[] v) = InPlane(axis);
        int n = loops.Count;
        double[][] flat = new double[n][];
        double[] signed = new double[n];
        double[,] box = new double[n, 4];
        for (int l = 0; l < n; l++)
        {
            SectionLoop loop = loops[l];
            int count = loop.PointCount;
            double[] xy = new double[count * 2];
            double lowX = double.MaxValue, lowY = double.MaxValue, highX = double.MinValue, highY = double.MinValue;
            for (int i = 0; i < count; i++)
            {
                double px = loop.Points[i * 3], py = loop.Points[i * 3 + 1], pz = loop.Points[i * 3 + 2];
                double x = px * u[0] + py * u[1] + pz * u[2], y = px * v[0] + py * v[1] + pz * v[2];
                xy[i * 2] = x; xy[i * 2 + 1] = y;
                lowX = Math.Min(lowX, x); lowY = Math.Min(lowY, y); highX = Math.Max(highX, x); highY = Math.Max(highY, y);
            }
            flat[l] = xy;
            box[l, 0] = lowX; box[l, 1] = lowY; box[l, 2] = highX; box[l, 3] = highY;
            double length = 0, twice = 0;
            int steps = loop.Closed ? count : count - 1;
            for (int i = 0; i < steps; i++)
            {
                int j = (i + 1) % count;
                double dx = loop.Points[j * 3] - loop.Points[i * 3], dy = loop.Points[j * 3 + 1] - loop.Points[i * 3 + 1], dz = loop.Points[j * 3 + 2] - loop.Points[i * 3 + 2];
                length += Math.Sqrt(dx * dx + dy * dy + dz * dz);
                twice += xy[i * 2] * xy[j * 2 + 1] - xy[j * 2] * xy[i * 2 + 1];
            }
            loop.Length = length;
            signed[l] = loop.Closed ? twice / 2 : 0;
            loop.Area = Math.Abs(signed[l]);
            outline.LineLength += length;
            if (!loop.Closed) { outline.OpenRuns++; outline.OpenLength += length; }
        }

        // How deep each closed loop lies inside others: its first point is tried against every loop whose box holds it.
        for (int l = 0; l < n; l++)
        {
            if (!loops[l].Closed) continue;
            double x = flat[l][0], y = flat[l][1];
            int depth = 0;
            for (int m = 0; m < n; m++)
            {
                if (m == l || !loops[m].Closed || loops[m].Area <= loops[l].Area) continue;
                if (x < box[m, 0] || x > box[m, 2] || y < box[m, 1] || y > box[m, 3]) continue;
                if (Inside(flat[m], x, y)) depth++;
            }
            loops[l].Depth = depth;
        }

        outline.Loops = loops.OrderByDescending(l => l.Closed).ThenBy(l => l.Depth).ThenByDescending(l => l.Area).ToList();
        outline.Closed = n > 0 && loops.All(l => l.Closed);

        double area = 0, sx = 0, sy = 0, ixx = 0, iyy = 0, ixy = 0;
        int largest = -1;
        for (int l = 0; l < n; l++)
        {
            SectionLoop loop = loops[l];
            if (!loop.Closed) continue;
            bool bone = loop.Depth % 2 == 0;
            if (loop.Depth == 0)
            {
                outline.Pieces++;
                outline.TotalArea += loop.Area;
                if (largest < 0 || loop.Area > loops[largest].Area) largest = l;
            }
            if (bone) { outline.Perimeter += loop.Length; outline.Area += loop.Area; }
            else { outline.Hollows++; outline.InnerPerimeter += loop.Length; outline.Area -= loop.Area; }

            // Sums over the loop taken counter-clockwise, added for bone and taken off for a hollow.
            double sign = (signed[l] >= 0 ? 1 : -1) * (bone ? 1 : -1);
            double[] xy = flat[l];
            int count = loop.PointCount;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                double x0 = xy[i * 2], y0 = xy[i * 2 + 1], x1 = xy[j * 2], y1 = xy[j * 2 + 1];
                double cross = (x0 * y1 - x1 * y0) * sign;
                area += cross / 2;
                sx += (x0 + x1) * cross / 6;
                sy += (y0 + y1) * cross / 6;
                ixx += (y0 * y0 + y0 * y1 + y1 * y1) * cross / 12;
                iyy += (x0 * x0 + x0 * x1 + x1 * x1) * cross / 12;
                ixy += (x0 * y1 + 2 * x0 * y0 + 2 * x1 * y1 + x1 * y0) * cross / 24;
            }
        }
        outline.HollowArea = outline.TotalArea - outline.Area;

        if (area > 0)
        {
            double cx = sx / area, cy = sy / area;
            double at = 0;
            if (n > 0 && loops[0].PointCount > 0) at = loops[0].Points[0] * axis[0] + loops[0].Points[1] * axis[1] + loops[0].Points[2] * axis[2];
            outline.Centroid = new[]
            {
                cx * u[0] + cy * v[0] + at * axis[0],
                cx * u[1] + cy * v[1] + at * axis[1],
                cx * u[2] + cy * v[2] + at * axis[2],
            };
            // About axes through the middle of the area.
            double jx = ixx - area * cy * cy, jy = iyy - area * cx * cx, jxy = ixy - area * cx * cy;
            double half = (jx + jy) / 2, spread = Math.Sqrt((jx - jy) * (jx - jy) / 4 + jxy * jxy);
            outline.GreatestMoment = half + spread;
            outline.LeastMoment = Math.Max(0, half - spread);
            // The axis of the greatest moment: the direction in the plane the area lies least along.
            double angle = 0.5 * Math.Atan2(-2 * jxy, jx - jy);
            double ax = Math.Cos(angle), ay = Math.Sin(angle);
            outline.GreatestMomentAxis = new[] { ax * u[0] + ay * v[0], ax * u[1] + ay * v[1], ax * u[2] + ay * v[2] };
        }

        if (largest >= 0) (outline.GreatestBreadth, outline.LeastBreadth) = Breadths(flat[largest]);
    }

    /// <summary>True when the point lies inside the closed line (x y pairs).</summary>
    private static bool Inside(double[] xy, double x, double y)
    {
        bool inside = false;
        int count = xy.Length / 2;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            double xi = xy[i * 2], yi = xy[i * 2 + 1], xj = xy[j * 2], yj = xy[j * 2 + 1];
            if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }

    /// <summary>
    /// The greatest and least breadth of a closed line, as a calliper gives
    /// them: the greatest distance between two of its points, and the least
    /// gap between two parallel jaws that hold it.
    /// </summary>
    public static (double Greatest, double Least) Breadths(double[] xy)
    {
        int count = xy.Length / 2;
        if (count < 2) return (0, 0);
        int[] order = Enumerable.Range(0, count).OrderBy(i => xy[i * 2]).ThenBy(i => xy[i * 2 + 1]).ToArray();
        double Turn(int o, int a, int b) => (xy[a * 2] - xy[o * 2]) * (xy[b * 2 + 1] - xy[o * 2 + 1]) - (xy[a * 2 + 1] - xy[o * 2 + 1]) * (xy[b * 2] - xy[o * 2]);
        List<int> hull = new();
        foreach (int i in order)
        {
            while (hull.Count >= 2 && Turn(hull[^2], hull[^1], i) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(i);
        }
        int lower = hull.Count + 1;
        for (int k = count - 2; k >= 0; k--)
        {
            int i = order[k];
            while (hull.Count >= lower && Turn(hull[^2], hull[^1], i) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(i);
        }
        hull.RemoveAt(hull.Count - 1);
        int h = hull.Count;
        if (h < 2) return (0, 0);

        double greatest = 0;
        for (int i = 0; i < h; i++)
        {
            for (int j = i + 1; j < h; j++)
            {
                double dx = xy[hull[i] * 2] - xy[hull[j] * 2], dy = xy[hull[i] * 2 + 1] - xy[hull[j] * 2 + 1];
                greatest = Math.Max(greatest, dx * dx + dy * dy);
            }
        }
        greatest = Math.Sqrt(greatest);
        if (h < 3) return (greatest, 0);

        // The least gap between parallel jaws always has one jaw flat against an edge of the hull.
        double least = double.MaxValue;
        for (int i = 0; i < h; i++)
        {
            int a = hull[i], b = hull[(i + 1) % h];
            double ex = xy[b * 2] - xy[a * 2], ey = xy[b * 2 + 1] - xy[a * 2 + 1];
            double edge = Math.Sqrt(ex * ex + ey * ey);
            if (edge < 1e-300) continue;
            double furthest = 0;
            for (int j = 0; j < h; j++)
            {
                double d = Math.Abs(ex * (xy[hull[j] * 2 + 1] - xy[a * 2 + 1]) - ey * (xy[hull[j] * 2] - xy[a * 2])) / edge;
                if (d > furthest) furthest = d;
            }
            if (furthest < least) least = furthest;
        }
        return (greatest, least == double.MaxValue ? 0 : least);
    }
}
