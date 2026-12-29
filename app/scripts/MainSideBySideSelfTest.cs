// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Checks for side by side and Same scale as the main view (the study
/// mode's Stage 9, page S6 with the answers, D-272): the View menu's
/// Compare lines and the pick list; the view split in two, the scan on show
/// framed in the left half and another on the right; turning together by
/// the body at one scale (a millimetre as long in each, the scale bars
/// alike); a drag and the wheel in the right half turning and zooming both;
/// unlinked each on its own, linked again the right taking the left's turn
/// and scale; the bar dragged; view panels closed and New view panel greyed
/// meanwhile; × and another scan in the view ending it; the bone list's
/// right-click line; and a view panel of another scan kept at the main
/// view's scale, 1 : 1 on its strip. Run in the view panels' part.
/// </summary>
public partial class Main
{
    private async Task SideBySideSelfTest(System.Action<string, bool> Check)
    {
        CloseEveryViewPanel();
        EndSideBySide(refit: false);
        await Frames(2);
        if (_pack == null || _specimenOnShow == null || _subject == null)
        {
            Check("side by side: a scan is on show", false);
            return;
        }
        Specimen main = _specimenOnShow;
        Specimen? other = _pack.Specimens.FirstOrDefault(s => s.Id != main.Id && !_pack.IsOwn(s) && File.Exists(ScanFileOf(_pack, s)) && !_marks.IsIgnored(s.Id));
        if (other == null)
        {
            Check("side by side: the pack holds another scan to show beside the one on show", false);
            return;
        }
        async Task Settled()
        {
            for (int i = 0; i < 300 && (_rig.IsMoving || (_side?.Right?.Rig.IsMoving ?? false)); i++) await Frames(1);
            await Frames(3);
        }
        bool Near(double a, double b, double share) => System.Math.Abs(a - b) <= System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)) * share;

        // ---- The View menu's Compare lines, and a view panel open beforehand.
        _rig.ResetView(snap: true);
        NewPanelThisView();
        await Frames(2);
        List<BarLine> lines = ViewPanelLines();
        int compareAt = lines.FindIndex(l => l.Kind == LineKind.Heading && l.Text == "Compare");
        Check("side by side: ⋯ Model › View has a Compare group after the view panels: Side by side with… ready, End side by side greyed while it is not open; each with its tooltip",
            compareAt > 0 && lines[compareAt + 1] is { Id: BarSideBySide, Text: "Side by side with…", Disabled: false } && lines[compareAt + 2] is { Id: BarEndSideBySide, Text: "End side by side", Disabled: true }
            && lines.Skip(compareAt + 1).All(l => l.Tip.Length > 0) && _viewPanels.Count == 1);

        // ---- The pick list: the bone's other scans first, then any other; a typed name finds one.
        BarChosen(BarSideBySide);
        await Frames(3);
        string firstHeading = _sidePickRows?.GetChild(0) is Label h ? h.Text : "";
        List<string> listed = _sidePickRows?.GetChildren().OfType<PanelContainer>().Select(p => p.Name.ToString()).ToList() ?? new List<string>();
        Check($"side by side: Side by side with… opens a list titled for the scan on show ('{_sidePickTitle?.Text}'): its bone's other scans first ('{firstHeading}'), then every other scan ({listed.Count}), each with its Side by side button",
            _sidePick is { Visible: true } && _sidePickTitle!.Text.StartsWith("Side by side with the ") && firstHeading.StartsWith("OTHER SCANS OF THE ")
            && listed.Contains("Scan_" + other.Id) && !listed.Contains("Scan_" + main.Id)
            && _sidePickRows!.FindChildren("SideBySide", "Button", true, false).OfType<Button>().All(b => b.TooltipText.Length > 0));
        string otherWord = _pack.BoneById(other.Bone) is { } otherBone ? _pack.BoneDisplayName(otherBone).Split(' ')[0] : other.Id;
        _sidePickFind!.Text = otherWord;
        FillSidePick();
        List<string> found = _sidePickRows!.GetChildren().OfType<PanelContainer>().Select(p => p.Name.ToString()).ToList();
        _sidePickFind.Text = "zzzz no such scan";
        FillSidePick();
        bool none = _sidePickRows.GetChildren().OfType<PanelContainer>().Count() == 0;
        Check($"side by side: a typed name keeps the scans that match ('{otherWord}': {found.Count}); one that matches none says so", found.Contains("Scan_" + other.Id) && none);
        _sidePickFind.Text = "";
        FillSidePick();
        if (_sidePickRows.FindChild("Scan_" + other.Id, true, false)?.FindChild("SideBySide", true, false) is Button pick) pick.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        for (int i = 0; i < 60 * 120 && _side?.Held is { IsReady: false, Problem.Length: 0 }; i++) await Frames(1);
        await Settled();
        await Frames(3);
        await Settled();
        if (_side is not { Right: { } right, Held: { IsReady: true } held } side)
        {
            Check("side by side: the scan chosen opens on the right and is read", false);
            return;
        }

        // ---- The view split in two.
        Rect2 area = _viewArea.GetGlobalRect();
        Rect2 rightAt = right.GetGlobalRect();
        float split = area.Position.X + area.Size.X * side.Share;
        Rect2 leftHalf = new(area.Position, new Vector2(split - 3f - area.Position.X, area.Size.Y));
        Check($"side by side: the view splits in two at its middle: the other scan on the right ({rightAt.Size.X:0} × {rightAt.Size.Y:0} px), shown only, held as a view panel's other scan; the list closes; view panels closed",
            _sidePick?.Visible == false && right.Docked && !right.Strip.Visible && Mathf.Abs(rightAt.Position.X - (split + 3f)) < 2f && Mathf.Abs(rightAt.End.X - area.End.X) < 2f
            && Mathf.Abs(rightAt.Size.Y - area.Size.Y) < 2f && right.MirrorCount > 0 && held.Specimen.Id == other.Id && HeldOf(right) == held && right.Labels.Fixed
            && _viewPanels.Count == 0 && _specimenOnShow?.Id == main.Id);
        Vector2 pivotAt = _rig.Camera.UnprojectPosition(_rig.Pivot);
        Check($"side by side: the scan on show stays in the main view, its turning point drawn in the middle of the left half ({pivotAt.DistanceTo(leftHalf.GetCenter()):0.0} px off), framed to fit it",
            pivotAt.DistanceTo(leftHalf.GetCenter()) < 3f && _rig.AreaOffset.X < 0f);
        Check("side by side: the strips say which is which: the scan on show with its tools on the left, the other shown only with ⋯ and × on the right",
            _sideLeftWords!.Text.StartsWith(PanelTitleOf(main)) && _sideLeftWords.Text.EndsWith("with its tools") && _sideRightWords!.Text.StartsWith(PanelTitleOf(other))
            && _sideRightWords.Text.EndsWith("shown only") && _sideMenuButton!.IsVisibleInTree() && _sideClose!.IsVisibleInTree() && _sideLink!.Text == "⛓"
            && _sideLink.TooltipText.StartsWith("Linked: turning together at the same scale"));
        lines = ViewPanelLines();
        Check("side by side: while it is open, New view panel and New view panel from another side are greyed, saying why; End side by side is ready; the bone list's Open into existing view is greyed",
            lines.Single(l => l.Id == BarNewPanel) is { Disabled: true } np && np.Tip == SideOnWords && lines.Single(l => l.Id == BarSubPanelSide).Disabled
            && lines.Single(l => l.Id == BarEndSideBySide) is { Disabled: false } && ScanMenuNow(other.Id).Single(l => l.Id == ScanOpenInView) is { Available: false });

        // ---- Turning together at one scale.
        double leftScale = LeftMillimetresPerPixel(), rightScale = RightMillimetresPerPixel();
        bool together = right.Rig.Orientation.IsEqualApprox(SideTurn() ?? Quaternion.Identity);
        Check($"side by side: linked, the two are at the same scale ({leftScale:0.0000} and {rightScale:0.0000} mm a pixel), turned together by the body (or alike as their files sit); the scale bars are of one length ({_sideLeftScale!.Words}, {_sideLeftScale.Pixels:0} and {_sideRightScale!.Pixels:0} px)",
            Near(leftScale, rightScale, 0.005) && together && _sideLeftScale.Millimetres == _sideRightScale.Millimetres && Mathf.Abs(_sideLeftScale.Pixels - _sideRightScale.Pixels) < 2f
            && _sideLeftScale.Pixels > 20f);
        Quaternion before = _rig.Orientation;
        right.TurnHandedOn?.Invoke(new Vector2(160f, 40f));
        await Settled();
        bool dragTurnsBoth = !_rig.Orientation.IsEqualApprox(before) && right.Rig.Orientation.IsEqualApprox(SideTurn() ?? Quaternion.Identity);
        float mainBefore = _rig.Distance;
        right.ZoomHandedOn?.Invoke(0.8f);
        await Settled();
        Check($"side by side: a drag in the right half turns both, and the wheel there zooms both, keeping the one scale ({LeftMillimetresPerPixel():0.0000} and {RightMillimetresPerPixel():0.0000} mm a pixel)",
            dragTurnsBoth && _rig.Distance < mainBefore * 0.9f && Near(LeftMillimetresPerPixel(), RightMillimetresPerPixel(), 0.005));
        await Snapshot("viewpanels-11-side-by-side");

        // ---- Unlinked: each on its own; linked again, the right takes the left's turn and scale.
        _sideLink!.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Quaternion rightBefore = right.Rig.Orientation;
        _rig.OrbitBy(new Vector2(-200f, 0f));
        right.Rig.ZoomBy(0.6f);
        await Settled();
        bool apart = !side.Linked && right.Rig.Orientation.IsEqualApprox(rightBefore) && right.TurnHandedOn == null && _sideLink.Text == "⇹"
            && _sideLink.TooltipText.StartsWith("Unlinked") && !Near(LeftMillimetresPerPixel(), RightMillimetresPerPixel(), 0.05);
        _sideLink.EmitSignal(BaseButton.SignalName.Pressed);
        await Settled();
        Check("side by side: ⛓ unlinks them: each turns and zooms on its own; pressed again they are linked, the right taking the left's turn and scale",
            apart && side.Linked && right.Rig.Orientation.IsEqualApprox(SideTurn() ?? Quaternion.Identity) && Near(LeftMillimetresPerPixel(), RightMillimetresPerPixel(), 0.005));

        // ---- The bar dragged: the left half wider, the scan on show in its middle still.
        side.Share = 0.62f;
        await Frames(3);
        await Settled();
        area = _viewArea.GetGlobalRect();
        split = area.Position.X + Mathf.Round(area.Size.X * 0.62f);
        leftHalf = new Rect2(area.Position, new Vector2(split - 3f - area.Position.X, area.Size.Y));
        Check($"side by side: the bar between them gives one half more room: the right half narrower ({right.Size.X:0} px), the scan on show in the middle of the wider left one",
            Mathf.Abs(right.GetGlobalRect().Position.X - (split + 3f)) < 2f && _rig.Camera.UnprojectPosition(_rig.Pivot).DistanceTo(leftHalf.GetCenter()) < 3f
            && _sideBar!.MouseDefaultCursorShape == Control.CursorShape.Hsize && _sideBar.TooltipText.Length > 0);

        // ---- Its menu, and × ending it.
        OpenSideMenu(_sideMenuButton!.GetGlobalRect().End);
        await Frames(2);
        List<string> menu = Enumerable.Range(0, _sideMenu!.ItemCount).Where(i => !_sideMenu.IsItemSeparator(i)).Select(i => _sideMenu.GetItemText(i)).ToList();
        bool menuTips = Enumerable.Range(0, _sideMenu.ItemCount).Where(i => !_sideMenu.IsItemSeparator(i)).All(i => _sideMenu.GetItemTooltip(i).Length > 0);
        _sideMenu.Hide();
        Check($"side by side: the right half's ⋯ (and its right-click) offers {string.Join(", ", menu)}, each with its tooltip",
            menu.SequenceEqual(new[] { "Fit both in their halves", "Turn together at the same scale", "Show its marks and measurements", "End side by side" }) && menuTips);
        _sideClose!.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        await Settled();
        Check("side by side: × on the right's strip ends it: the view whole again with the scan on show framed in it, the other scan back among those kept ready",
            _side == null && !_sideLayer!.Visible && _rig.AreaOffset == Vector2.Zero && _specimenOnShow?.Id == main.Id && !_heldScans.Contains(held)
            && _scanCache.Holds(ScanFileOf(_pack, other)) && _rig.Camera.UnprojectPosition(_rig.Pivot).DistanceTo(GetViewport().GetVisibleRect().Size * 0.5f) < 3f
            && !ViewPanelLines().Single(l => l.Id == BarNewPanel).Disabled);

        // ---- The bone list's right-click, and another scan opening in the view.
        List<(int Id, string Text, bool Available)> scanLines = ScanMenuNow(other.Id);
        int openAt = scanLines.FindIndex(l => l.Id == ScanOpenInView);
        Check("side by side: a scan's right-click in the bone list offers Side by side with the scan on show after Open into existing view, with its tooltip; greyed on the scan on show itself",
            openAt >= 0 && scanLines[openAt + 1] is { Id: ScanSideBySide, Text: "Side by side with the scan on show", Available: true } && ScanMenuTip(ScanSideBySide, other.Id).Contains("same scale")
            && ScanMenuNow(main.Id).Single(l => l.Id == ScanSideBySide) is { Available: false });
        _menuScan = other.Id;
        MenuChosen(ScanSideBySide);
        for (int i = 0; i < 600 && _side?.Held is { IsReady: false, Problem.Length: 0 }; i++) await Frames(1);
        await Settled();
        bool fromList = _side?.Specimen?.Id == other.Id;
        SelectInList(other.Id);
        await ScanShown();
        await Frames(3);
        Check("side by side: opened from the bone list; another scan opening in the view ends it", fromList && _side == null && _specimenOnShow?.Id == other.Id && _rig.AreaOffset == Vector2.Zero);
        SelectInList(main.Id);
        await ScanShown();
        await Frames(2);

        // ---- Same scale as the main view, on a view panel of another scan (answer 1: both).
        ViewPanel? panel = OpenIntoExistingView(other.Id);
        for (int i = 0; i < 600 && HeldOf(panel) is { IsReady: false, Problem.Length: 0 }; i++) await Frames(1);
        await Frames(3);
        if (panel == null || HeldOf(panel) is not { IsReady: true } panelHeld)
        {
            Check("side by side: a view panel of another scan opens, for Same scale as the main view", false);
            return;
        }
        double PanelScale() => panel.Rig.UnitsPerPixel(panel.View.Size.Y) * HeldMillimetresPerUnit(panelHeld);
        bool notYet = !Near(PanelScale(), LeftMillimetresPerPixel(), 0.01) && panel.ScaleWord == "";
        _panelForMenu = panel;
        ViewPanelChosen(BarPanelScale);
        await Frames(3);
        bool ticked = PanelLines().Single(l => l.Id == BarPanelScale) is { Kind: LineKind.Tick, On: true };
        bool same = Near(PanelScale(), LeftMillimetresPerPixel(), 0.005) && panel.ScaleWord == "1 : 1";
        _rig.ZoomBy(0.7f);
        await Settled();
        await Frames(2);
        bool follows = Near(PanelScale(), LeftMillimetresPerPixel(), 0.005);
        Check($"side by side: a view panel of another scan, ticked Same scale as the main view, zooms with it, a millimetre as long in both ({PanelScale():0.0000} and {LeftMillimetresPerPixel():0.0000} mm a pixel), its strip saying 1 : 1",
            notYet && ticked && same && follows);
        await Snapshot("viewpanels-12-same-scale");
        ViewPanelChosen(BarPanelScale);
        await Frames(3);
        await Settled();
        Check("side by side: unticked, the panel frames its scan whole again, and its strip says nothing of the scale",
            panel.ScaleWord == "" && panel.ScaledDistance == null && panel.ZoomHandedOn == null && Mathf.IsEqualApprox(panel.Rig.DistanceGoal, panel.Rig.HomeDistanceWhole, panel.Rig.HomeDistanceWhole * 0.01f));
        CloseEveryViewPanel();
        _rig.ResetView(snap: true);
        await Frames(2);
    }
}
