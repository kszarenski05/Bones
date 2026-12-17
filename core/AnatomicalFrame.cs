// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core;

/// <summary>One family of names for a model's views.</summary>
public sealed record TermSet(string Id, string Title, string Anterior, string Posterior, string Superior, string Inferior);

/// <summary>
/// The directions of the body, and how a model is tied to them.
///
/// A model's orientation is three directions of the body (right, anterior,
/// superior) written as vectors in the model's own coordinates. It is set
/// once, on the model configuration page, by turning the model to a known
/// view. Everything else (the six views, the gyro ball's labels) follows.
/// </summary>
public static class AnatomicalFrame
{
    public static readonly BodyDirection[] Directions =
    {
        BodyDirection.Anterior, BodyDirection.Posterior, BodyDirection.Superior, BodyDirection.Inferior, BodyDirection.Right, BodyDirection.Left,
    };

    public static readonly TermSet[] TermSets =
    {
        new("general", "General (anterior, posterior, superior, inferior)", "Anterior", "Posterior", "Superior", "Inferior"),
        new("limb", "Limb bone (anterior, posterior, proximal, distal)", "Anterior", "Posterior", "Proximal", "Distal"),
        new("hand", "Hand (palmar, dorsal, proximal, distal)", "Palmar", "Dorsal", "Proximal", "Distal"),
        new("foot", "Foot (dorsal, plantar, proximal, distal)", "Distal", "Proximal", "Dorsal", "Plantar"),
        new("tooth", "Tooth (facial, lingual, occlusal, apical)", "Facial", "Lingual", "Occlusal", "Apical"),
    };

    public static TermSet TermSetById(string id) => TermSets.FirstOrDefault(t => t.Id == id) ?? TermSets[0];

    /// <summary>The names for a model's six directions, from a family of terms and the bone's side of the body.</summary>
    public static DirectionLabels LabelsFor(string termSetId, Side side)
    {
        TermSet terms = TermSetById(termSetId);
        DirectionLabels labels = new() { Anterior = terms.Anterior, Posterior = terms.Posterior, Superior = terms.Superior, Inferior = terms.Inferior };
        // Toward the midline is medial (mesial for a tooth); away from it is lateral (distal).
        (string toward, string away) = terms.Id == "tooth" ? ("Mesial", "Distal") : ("Medial", "Lateral");
        switch (side)
        {
            case Side.Left: labels.Left = away; labels.Right = toward; break;
            case Side.Right: labels.Right = away; labels.Left = toward; break;
            default: labels.Right = "Right"; labels.Left = "Left"; break;
        }
        return labels;
    }

    /// <summary>The family of terms a bone starts with, from where it sits in the skeleton.</summary>
    public static string DefaultTermSet(ContentPack pack, Bone bone)
    {
        if (bone.Kind == BoneKind.Tooth) return "tooth";
        HashSet<string> groups = new();
        foreach (string start in bone.Groups)
        {
            string? id = start;
            for (int guard = 0; id != null && guard < 32 && groups.Add(id); guard++)
                id = pack.Groups.FirstOrDefault(g => g.Id == id)?.Parent;
        }
        if (groups.Contains("hand")) return "hand";
        if (groups.Contains("foot")) return "foot";
        if (groups.Contains("arm") || groups.Contains("leg")) return "limb";
        return "general";
    }

    public static BodyDirection Opposite(BodyDirection direction) => direction switch
    {
        BodyDirection.Anterior => BodyDirection.Posterior,
        BodyDirection.Posterior => BodyDirection.Anterior,
        BodyDirection.Superior => BodyDirection.Inferior,
        BodyDirection.Inferior => BodyDirection.Superior,
        BodyDirection.Right => BodyDirection.Left,
        _ => BodyDirection.Right,
    };

    /// <summary>True when two directions lie along the same line (the same, or opposite).</summary>
    public static bool SameAxis(BodyDirection a, BodyDirection b) => a == b || a == Opposite(b);

    /// <summary>A direction as a vector in body coordinates: x to the right, y to the front, z up.</summary>
    private static double[] InBody(BodyDirection direction) => direction switch
    {
        BodyDirection.Right => new double[] { 1, 0, 0 },
        BodyDirection.Left => new double[] { -1, 0, 0 },
        BodyDirection.Anterior => new double[] { 0, 1, 0 },
        BodyDirection.Posterior => new double[] { 0, -1, 0 },
        BodyDirection.Superior => new double[] { 0, 0, 1 },
        _ => new double[] { 0, 0, -1 },
    };

    public static double[] Cross(double[] a, double[] b) => new[]
    {
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    };

    private static double[] Unit(double[] v)
    {
        double length = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        return length > 0 ? new[] { v[0] / length, v[1] / length, v[2] / length } : new double[] { 0, 0, 1 };
    }

    /// <summary>
    /// Work out a model's orientation from one view of it: the person says
    /// which side of the bone faces them and which direction is at the top of
    /// the screen. "towardViewer" and "screenUp" are those two screen
    /// directions as vectors in the model's coordinates.
    /// </summary>
    public static ModelOrientation FromView(BodyDirection facing, BodyDirection atTop, double[] towardViewer, double[] screenUp)
    {
        if (SameAxis(facing, atTop)) throw new ArgumentException("The side facing you and the direction at the top must be different axes.");
        double[] z = Unit(towardViewer);
        // Make the up direction exactly square to the line of sight.
        double along = screenUp[0] * z[0] + screenUp[1] * z[1] + screenUp[2] * z[2];
        double[] y = Unit(new[] { screenUp[0] - along * z[0], screenUp[1] - along * z[1], screenUp[2] - along * z[2] });
        double[] x = Cross(z, y);                       // the third screen direction, matching d1 x d2 below

        double[] d1 = InBody(facing), d2 = InBody(atTop), d3 = Cross(d1, d2);
        // The rotation that carries body direction d1 to z, d2 to y and d3 to x.
        double[] Carry(double[] body) => new[]
        {
            z[0] * Dot(d1, body) + y[0] * Dot(d2, body) + x[0] * Dot(d3, body),
            z[1] * Dot(d1, body) + y[1] * Dot(d2, body) + x[1] * Dot(d3, body),
            z[2] * Dot(d1, body) + y[2] * Dot(d2, body) + x[2] * Dot(d3, body),
        };
        return new ModelOrientation
        {
            Right = Unit(Carry(InBody(BodyDirection.Right))),
            Anterior = Unit(Carry(InBody(BodyDirection.Anterior))),
            Superior = Unit(Carry(InBody(BodyDirection.Superior))),
        };
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    /// <summary>A direction of the body as a vector in the model's coordinates.</summary>
    public static double[] DirectionOf(ModelOrientation orientation, BodyDirection direction) => direction switch
    {
        BodyDirection.Right => orientation.Right,
        BodyDirection.Left => Negate(orientation.Right),
        BodyDirection.Anterior => orientation.Anterior,
        BodyDirection.Posterior => Negate(orientation.Anterior),
        BodyDirection.Superior => orientation.Superior,
        _ => Negate(orientation.Superior),
    };

    private static double[] Negate(double[] v) => new[] { -v[0], -v[1], -v[2] };

    /// <summary>
    /// How to look at one side of a model: where the viewer stands (a
    /// direction from the bone) and which direction is at the top of the
    /// screen. Views from the side keep superior at the top; views from above
    /// and below keep anterior at the top.
    /// </summary>
    public static (double[] From, double[] Up) ViewOf(ModelOrientation orientation, BodyDirection side)
    {
        BodyDirection top = side is BodyDirection.Superior or BodyDirection.Inferior ? BodyDirection.Anterior : BodyDirection.Superior;
        return (DirectionOf(orientation, side), DirectionOf(orientation, top));
    }
}
