// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The small figures of the whole skeleton in the three more places it helps
/// (page G4-uses, answer 7, D-267): Assign to a bone…, Plan a
/// session's What to study, and Your results. They share the navigator's
/// meshes, read once on the long-work threads when the first of them (or the
/// navigator) is wanted; each is drawn only when what it shows changes.
/// </summary>
public partial class Main
{
    private SkeletonShapes? _skeletonShapes;
    /// <summary>A figure has been shown before the navigator: the whole skeleton is read for it.</summary>
    private bool _skeletonWanted;
    private readonly List<SkeletonFigure> _figures = new();

    /// <summary>Keep a figure in step: it gets the shared meshes once they are read, and the shared materials.</summary>
    private SkeletonFigure AddFigure(SkeletonFigure figure)
    {
        figure.MaterialOf = WholeMaterial;
        _figures.Add(figure);
        return figure;
    }

    /// <summary>Each frame: a figure on show with no meshes yet asks for them, and takes them once they are read.</summary>
    private void PollFigures()
    {
        if (_pack?.Skeleton == null) return;
        foreach (SkeletonFigure figure in _figures)
        {
            if (figure.HasShapes || !GodotObject.IsInstanceValid(figure) || !figure.IsVisibleInTree()) continue;
            if (_skeletonShapes != null) figure.Take(_skeletonShapes);
            else _skeletonWanted = true;
        }
    }
}
