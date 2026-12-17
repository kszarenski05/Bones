// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Model;
using Godot;

namespace Bones;

/// <summary>
/// Cover the names (L-31; page S4's board S4-cover, D-255): a check while
/// browsing, not a session. The marks stay on the bone and their names are
/// covered ("?"); a click on a mark or its tag shows its name. While it is
/// on: a strip on the view (how many are shown, Show all, Cover again, ×),
/// a line under On now, and the names in Points and notes covered too. A
/// scan opened next starts covered again. Nothing is typed, marked or kept.
/// Switched on from the model's menu › Mark, under Show names.
/// </summary>
public partial class Main
{
    private readonly CoveredNames _cover = new();
    private PanelContainer? _coverStrip;
    private Label _coverCount = null!;
    private Button _coverShowAll = null!, _coverAgain = null!, _coverStop = null!;
    private string _coverKey = "";
    /// <summary>The strip is short of room (both edges open): its count is said in brief, and what a click does is left to its tooltip.</summary>
    private bool _coverBrief;
    private int _coverShownCount, _coverAllCount;

    /// <summary>The names are covered now: Cover the names is on and no study session has the bone.</summary>
    private bool CoverActive => _cover.On && !StudySessionOn && !_sessionEndOn && !LearnOn;

    /// <summary>The marks whose names can be covered: the scan's points, lines, areas and paint that are shown and have a name.</summary>
    private List<string> CoverMarks() =>
        _specimenOnShow == null ? new List<string>()
        : _modelPanel.AllAnnotations().Where(a => ModelPanel.IsMark(a.Kind) && a.Shown && a.Name.Trim().Length > 0).Select(a => a.Id).ToList();

    private void SetCover(bool on)
    {
        if (_cover.On == on) return;
        _cover.Scan(_specimenOnShow?.Id ?? "");
        _cover.Set(on);
        // Covered names are names on the bone: Show names comes on with it.
        if (on && !_modelPanel.ShowNames) _modelPanel.SetShowNames(true);
        RefreshStateLine();
        CoverChanged();
    }

    /// <summary>Show one mark's name. Returns true when it was covered (the click is then used up).</summary>
    private bool CoverShow(string markId)
    {
        if (!CoverActive || !CoverMarks().Contains(markId) || !_cover.Show(markId)) return false;
        CoverChanged();
        return true;
    }

    private void CoverShowAll()
    {
        _cover.ShowAll(CoverMarks());
        CoverChanged();
    }

    private void CoverAgain()
    {
        _cover.CoverAgain();
        CoverChanged();
    }

    /// <summary>What is covered changed: the names on the bone, the list on the right edge and the strip follow.</summary>
    private void CoverChanged()
    {
        HashSet<string>? covered = CoverActive ? CoverMarks().Where(_cover.Covers).ToHashSet() : null;
        _annotationLayer.Covered = covered;
        _modelPanel.SetCovered(covered);
        // A covered mark is not left chosen: its part of the list would show its name.
        if (covered != null && covered.Contains(_modelPanel.SelectedId)) _modelPanel.Select("");
        DrawAnnotations();
        RefreshRightPages();
        ShowCoverStrip();
    }

    /// <summary>Each frame: a scan opened next starts covered again; marks added, hidden or renamed, and a session starting or ending, are followed.</summary>
    private void PollCover()
    {
        if (!_cover.On && _coverKey.Length == 0) return;
        _cover.Scan(_specimenOnShow?.Id ?? "");
        List<string> marks = CoverMarks();
        string key = !_cover.On ? "" : $"{CoverActive}|{_specimenOnShow?.Id}|{_modelPanel.ShowNames}|{string.Join(",", marks.Select(m => (_cover.Covers(m) ? "?" : "") + m))}";
        if (key != _coverKey)
        {
            _coverKey = key;
            // Show names switched off takes the cover with it: there is nothing left to cover.
            if (_cover.On && !_modelPanel.ShowNames && !StudySessionOn && !_sessionEndOn)
            {
                SetCover(false);
                _coverKey = "";
                return;
            }
            CoverChanged();
        }
        PlaceCoverStrip();
    }

    private void EnsureCoverStrip()
    {
        if (_coverStrip != null) return;
        _coverStrip = new PanelContainer { Name = "CoverStrip", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _coverStrip.AddThemeStyleboxOverride("panel", Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 6, 8, Bones.Ui.Look.Accent));
        _coverStrip.TooltipText = Bones.Ui.Tips.Text("Cover the names is on: the marks stay on the bone and their names are covered. Say a name to yourself, click its mark, and see if you were right. Nothing is marked or kept");
        // Its words and buttons flow onto a second line where the view's middle is narrow (both edges open).
        HFlowContainer row = new() { Name = "CoverRow", MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("h_separation", 10);
        row.AddThemeConstantOverride("v_separation", 6);
        Label title = new() { Name = "CoverTitle", Text = "Names covered", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(title, 13);
        Bones.Ui.Look.MakeStrong(title);
        row.AddChild(title);
        _coverCount = new Label { Name = "CoverCount", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _coverCount.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_coverCount, 13);
        row.AddChild(_coverCount);
        _coverShowAll = BannerButton("CoverShowAll", "Show all", "Show every covered name on this scan", CoverShowAll);
        row.AddChild(_coverShowAll);
        _coverAgain = BannerButton("CoverAgain", "Cover again", "Cover every name on this scan again, to go round once more", CoverAgain);
        row.AddChild(_coverAgain);
        _coverStop = BannerButton("CoverStop", "×", "Stop covering the names: every name shows as before (also the model's menu › Mark › Cover the names)", () => SetCover(false));
        row.AddChild(_coverStop);
        _coverStrip.AddChild(row);
        // Over the view, not laid out with it (as the checklist's banner is).
        _coverStrip.TopLevel = true;
        _coverStrip.ZIndex = 5;
        _viewArea.AddChild(_coverStrip);
    }

    private void ShowCoverStrip()
    {
        if (!CoverActive || _specimenOnShow == null)
        {
            if (_coverStrip != null) _coverStrip.Visible = false;
            return;
        }
        EnsureCoverStrip();
        List<string> marks = CoverMarks();
        int shown = _cover.ShownOf(marks);
        _coverShownCount = shown;
        _coverAllCount = marks.Count;
        _coverCount.Text = CoveredNames.Words(shown, marks.Count, _coverBrief);
        _coverShowAll.Disabled = shown >= marks.Count;
        _coverAgain.Disabled = shown == 0;
        _coverStrip!.Visible = true;
        PlaceCoverStrip();
    }

    /// <summary>Keep the strip at the top left of the view's open middle, as small as its words allow; under a tour's strip when one plays.</summary>
    private void PlaceCoverStrip()
    {
        if (_coverStrip is not { Visible: true } strip || _viewArea == null) return;
        Rect2 view = _viewArea.GetGlobalRect();
        // Where its one line does not fit left of the light and the turning ball, the count is said in brief, so that it breaks onto two lines and not three.
        Control row = strip.GetChild<Control>(0);
        Font font = _coverCount.GetThemeFont("font");
        int fontSize = _coverCount.GetThemeFontSize("font_size");
        float full = StripOneLine(row) - font.GetStringSize(_coverCount.Text, fontSize: fontSize).X + font.GetStringSize(CoveredNames.Words(_coverShownCount, _coverAllCount), fontSize: fontSize).X;
        bool brief = full > StripRoom(view);
        if (brief != _coverBrief)
        {
            _coverBrief = brief;
            _coverCount.Text = CoveredNames.Words(_coverShownCount, _coverAllCount, brief);
        }
        float width = StripWidth(row, view);
        // Its height follows from its width: its line breaks where that runs out.
        Vector2 size = new(width, strip.GetCombinedMinimumSize().Y);
        if (strip.Size != size) strip.Size = size;
        Vector2 at = new(view.Position.X + 24f, view.Position.Y + 14f + StripsAbove(strip));
        if (strip.GlobalPosition != at) strip.GlobalPosition = at;
    }

    /// <summary>
    /// How wide a strip at the top left of the view is: as wide as its one
    /// line needs, but no wider than the room left of the light and the
    /// turning ball at the view's top right (its line then breaks).
    /// </summary>
    private float StripWidth(Control row, Rect2 view)
    {
        List<Control> parts = row.GetChildren().OfType<Control>().Where(c => c.Visible).ToList();
        float least = parts.Count == 0 ? 0f : parts.Max(c => c.GetCombinedMinimumSize().X) + 18f;
        return Mathf.Max(least, Mathf.Min(StripOneLine(row), StripRoom(view)));
    }

    /// <summary>How wide a strip's row is with everything on one line.</summary>
    private static float StripOneLine(Control row)
    {
        List<Control> parts = row.GetChildren().OfType<Control>().Where(c => c.Visible).ToList();
        return parts.Sum(c => c.GetCombinedMinimumSize().X) + 10f * System.Math.Max(0, parts.Count - 1) + 18f;
    }

    /// <summary>The room a strip has at the top left of the view: up to the light and the turning ball at its top right.</summary>
    private float StripRoom(Rect2 view)
    {
        float right = view.End.X;
        foreach (Control corner in new Control[] { _gizmo, _lightBall })
            if (corner.IsVisibleInTree() && corner.GetGlobalRect().Position.Y < view.Position.Y + 14f + 80f) right = Mathf.Min(right, corner.GetGlobalRect().Position.X);
        return right - view.Position.X - 24f - 16f;
    }

    /// <summary>The height taken above a strip by the strips that stand before it at the top left of the view (a tour's, then the covered names', then the attachments').</summary>
    private float StripsAbove(Control strip)
    {
        float above = 0f;
        foreach (Control? other in new Control?[] { _tourStrip, _coverStrip, _attachStrip })
        {
            if (other == strip) break;
            if (other is { Visible: true }) above += other.Size.Y + 8f;
        }
        return above;
    }
}
