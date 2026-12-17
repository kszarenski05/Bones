// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Plan a session › 1 · What to study, picked on the map (page G4-uses,
/// answer 7, D-267): beside the skeleton's outline, a figure of the
/// whole skeleton showing what a session covers. A click on a bone ticks it
/// (both its sides, as its row in the outline does) or unticks it; the
/// outline ticks with it, and the other way round. A line under them says
/// what is ticked, how many bones and how many of them have a scan. The
/// figure is a map, not bone. While Make a paper… borrows the page, it shows
/// what the paper's stations are drawn from.
/// </summary>
public partial class Main
{
    private SkeletonFigure? _planFigure;
    private Control? _planMapColumn;
    private Label? _planMapLine, _planMapName;
    private HashSet<string> _planMapTicked = new(), _planMapScanned = new();
    /// <summary>How much of the last column's share column 1 takes while the map stands beside the outline (shares 1, 1.1, 1 and 1.25 as built; a paper's list 1.45).</summary>
    private const float PlanMapWidening = 0.15f;

    /// <summary>The outline's card with the figure at its left, for column 1.</summary>
    private Control BuildPlanMap(PanelContainer outlineCard)
    {
        HBoxContainer row = new() { Name = "OutlineAndMap" };
        row.AddThemeConstantOverride("separation", 8);
        VBoxContainer column = new() { Name = "PlanMap", CustomMinimumSize = new Vector2(Look.Px(100), 0f) };
        column.AddThemeConstantOverride("separation", 2);
        _planMapColumn = column;
        _planFigure = AddFigure(new SkeletonFigure
        {
            Name = "PlanFigure",
            CustomMinimumSize = new Vector2(Look.Px(100), Look.Px(330)),
            TooltipText = Bones.Ui.Tips.Text("What a session covers, on the whole skeleton (a map, not bone): what is ticked is lit. Click a bone to tick it, both its sides, or to untick it; the outline beside it ticks with it, and the other way round. The wheel zooms about the pointer, a drag turns it"),
        });
        _planFigure.ColourOf = PlanMapColour;
        _planFigure.Clicked += PlanMapClicked;
        _planFigure.Pointed += bone =>
        {
            if (_planMapName == null) return;
            _planMapName.Text = bone.Length > 0 && _pack?.BoneById(bone) is { } pointed ? MapBoneName(pointed) : "";
        };
        column.AddChild(_planFigure);
        _planMapName = new Label { Name = "PlanMapName", AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center };
        Look.FontSize(_planMapName, 12);
        _planMapName.AddThemeColorOverride("font_color", Look.Quiet);
        column.AddChild(_planMapName);
        row.AddChild(column);
        outlineCard.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(outlineCard);
        return row;
    }

    /// <summary>The line under the outline and the map: what is ticked, how many bones, how many with a scan.</summary>
    private Label BuildPlanMapLine()
    {
        _planMapLine = new Label { Name = "PlanMapLine", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Look.FontSize(_planMapLine, 13);
        _planMapLine.AddThemeColorOverride("font_color", Look.Quiet);
        return _planMapLine;
    }

    /// <summary>Show the map as the choices stand: what is ticked lit; the line under it.</summary>
    private void ShowPlanMap()
    {
        if (_pack is not { } pack || _planFigure == null) return;
        bool map = pack.Skeleton != null;
        if (_planMapColumn != null)
        {
            _planMapColumn.Visible = map;
            // Column 1 a little wider while the map stands beside the outline, so that the outline's names still fit;
            // the width comes from the last column (This session, or the paper's list), which has room to spare, so the
            // choices of the middle columns keep theirs.
            for (Node? up = _planMapColumn; up != null; up = up.GetParent())
                if (up is ScrollContainer scroll && scroll.Name == "What")
                {
                    scroll.SizeFlagsStretchRatio = map ? 1f + PlanMapWidening : 1f;
                    if (scroll.GetParent()?.GetNodeOrNull<Control>("Session") is { } session) session.SizeFlagsStretchRatio = map ? 1.25f - PlanMapWidening : 1.25f;
                    if (scroll.GetParent()?.GetNodeOrNull<Control>("MakeList") is { } list) list.SizeFlagsStretchRatio = map ? 1.45f - PlanMapWidening : 1.45f;
                    break;
                }
        }
        _planMapTicked = pack.Bones.Where(PlanBoneTicked).Select(b => b.Id).ToHashSet();
        _planMapScanned = PlanScans().Select(s => s.Bone.Id).ToHashSet();
        if (map) _planFigure.Recolour();
        if (_planMapLine == null) return;
        int ticked = _planMapTicked.Count, scanned = _planMapTicked.Count(_planMapScanned.Contains);
        _planMapLine.Text = $"{PlanMapWhat(pack)} · {ticked} {(ticked == 1 ? "bone" : "bones")} · {(scanned == 0 ? "none" : scanned.ToString(CultureInfo.InvariantCulture))} with a scan";
    }

    /// <summary>What the outline's ticks cover, in words: "Everything", or the regions and bones ticked ("Upper limb"), saying when some are left out inside them.</summary>
    private string PlanMapWhat(ContentPack pack)
    {
        StudyOptions options = _planOptions;
        if (options.Regions.Count == 0) return options.LeftOut.Count == 0 ? "Everything" : "Nothing ticked";
        List<string> names = options.Regions.Select(id => pack.GroupById(id) != null ? pack.GroupName(id)
            : pack.Bones.FirstOrDefault(b => b.Id == id || StudyKeys.BoneOf(b) == id) is { } bone ? pack.BoneName(bone) : id).ToList();
        string what = names.Count <= 3 ? string.Join(", ", names) : string.Join(", ", names.Take(3)) + $" and {names.Count - 3} more";
        return options.LeftOut.Count > 0 ? what + ", some left out" : what;
    }

    /// <summary>A bone's colour on the planner's map: ticked lit; the one pointed at faintly; else lighter with a scan to ask about than without.</summary>
    private Color PlanMapColour(string bone)
    {
        bool ticked = _planMapTicked.Contains(bone);
        if (_planFigure != null && bone == _planFigure.Hover) return ticked ? SkeletonLook.Teal.Lightened(0.3f) : SkeletonLook.HoverTint;
        if (ticked) return SkeletonLook.Teal;
        return _planMapScanned.Contains(bone) ? SkeletonLook.Ivory : SkeletonLook.Grey;
    }

    /// <summary>A click on the planner's map: the bone ticked (both its sides) or unticked, as its row in the outline does.</summary>
    private void PlanMapClicked(string boneId)
    {
        if (_pack?.BoneById(boneId) is not { } bone) return;
        TickPlanOutline(StudyKeys.BoneOf(bone), isGroup: false, !PlanBoneTicked(bone));
    }
}
