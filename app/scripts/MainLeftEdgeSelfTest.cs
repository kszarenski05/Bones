// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of M12's stage B2 (D-188): the rail and one panel at a time
/// on the left edge, the Skeleton panel's heading, its find box, its filters
/// and its ⋯, the Bookmarks panel's ⋯, what is kept with the layout, and the
/// narrow window. Run in the model part, after the bar's; it leaves the
/// left edge as it found it.
/// </summary>
public partial class Main
{
    /// <summary>The ids of the bone rows in the bone list as it stands, open or not.</summary>
    /// <summary>A point on a row of the bone list, in the window: on its name, well past its arrow. The row is scrolled into view first.</summary>
    private Vector2 OnListRow(TreeItem row)
    {
        _tree.ScrollToItem(row);
        Rect2 area = _tree.GetItemAreaRect(row, 0);
        Vector2 local = area.Position + new Vector2(Mathf.Min(area.Size.X * 0.5f, 170f), area.Size.Y * 0.5f);
        if (_tree.GetItemAtPosition(local) != row) local -= _tree.GetScroll();
        return _tree.GlobalPosition + local;
    }

    private void ListKeyPressed(Key key, bool shift = false)
    {
        GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, ShiftPressed = shift }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false, ShiftPressed = shift }, inLocalCoords: true);
    }

    /// <summary>
    /// Moving about the bone list (D-214), by real right-clicks, clicks and
    /// keys: a heading's right-click and each of its lines; a click on a
    /// heading's name, a double-click, Alt+click; the keys; the other groups
    /// closed and the scan on show found; which groups stand open kept with
    /// the layout. It leaves the list as the app starts it.
    /// </summary>
    private async Task SkeletonNavigationSelfTest(System.Action<string, bool> Check)
    {
        StartLeftAsStarted();
        _leftDock.Collapsed = false;
        _listOpen.Clear();
        ListAsStarted();
        await Frames(3);
        string shownBefore = _specimenOnShow?.Id ?? "";
        TreeItem root = _tree.GetRoot();
        TreeItem? region = RowsWithRows().FirstOrDefault(r => r.GetParent() == root && r.GetMetadata(0).AsString().StartsWith(GroupPrefix) && RowsWithin(r).Any(c => c.GetMetadata(0).AsString().StartsWith(GroupPrefix)));
        TreeItem? inner = region == null ? null : RowsWithin(region).FirstOrDefault(c => c.GetParent() == region && c.GetMetadata(0).AsString().StartsWith(GroupPrefix));
        if (region == null || inner == null)
        {
            Check("skeleton navigation: the list has a region with groups in it to try", false);
            return;
        }
        bool headingChosen = region.IsSelectable(0);

        // ---- A real right-click on a region's heading: its own lines, headed by its name; the scan on show not changed.
        async Task RightClickRow(TreeItem row)
        {
            Vector2 at = OnListRow(row);
            await Frames(2);
            at = OnListRow(row);
            RightClickAt(at);
            await Frames(3);
        }
        await RightClickRow(region);
        string regionId = region.GetMetadata(0).AsString();
        bool menuFor = _scanMenu.Visible && _menuRow == regionId && _scanMenu.GetItemText(0) == RowTitle(region) && _scanMenu.IsItemDisabled(0)
            && new[] { ListCloseRow, ListOpenWithin, ListCloseWithin, ListCloseOthers, ListOpenAll, ListCloseAll, ListShowOnShow, ListShowIgnored }.All(id => _scanMenu.GetItemIndex(id) >= 0)
            && _scanMenu.GetItemIndex(ListOpenRow) < 0 && (_specimenOnShow?.Id ?? "") == shownBefore;
        await Snapshot("skeleton-1-heading-menu");
        _scanMenu.Hide();
        MenuChosen(ListCloseRow);
        await Frames(2);
        bool closed = region.Collapsed;
        await RightClickRow(region);
        bool offersOpen = _scanMenu.GetItemIndex(ListOpenRow) >= 0 && _scanMenu.GetItemIndex(ListCloseRow) < 0;
        _scanMenu.Hide();
        MenuChosen(ListOpenWithin);
        await Frames(2);
        bool allOpen = !region.Collapsed && RowsWithin(region).All(r => !r.Collapsed);
        MenuChosen(ListCloseWithin);
        await Frames(2);
        bool insideClosed = !region.Collapsed && RowsWithin(region).All(r => r.Collapsed);
        Check($"skeleton navigation: a right-click on a region's heading opens its own menu, headed by its name, without changing the scan; Close this group, Open this group, Open everything in it and Close everything in it each do so (menu {menuFor}, closed {closed}, then offers Open {offersOpen}, all open {allOpen}, inside closed {insideClosed}; the heading can be chosen {headingChosen})",
            menuFor && closed && offersOpen && allOpen && insideClosed && headingChosen);

        // ---- A click on a heading's name opens or closes it; a double-click does so once; Alt+click does everything in it.
        PressAt(OnListRow(inner));
        await Frames(3);
        bool clickOpens = !inner.Collapsed;
        PressAt(OnListRow(inner));
        await Frames(3);
        bool clickCloses = inner.Collapsed;
        Vector2 onInner = OnListRow(inner);
        GetViewport().PushInput(new InputEventMouseMotion { Position = onInner, GlobalPosition = onInner }, inLocalCoords: true);
        foreach (bool second in new[] { false, true })
        {
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = second, Position = onInner, GlobalPosition = onInner, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = onInner, GlobalPosition = onInner }, inLocalCoords: true);
        }
        await Frames(3);
        bool doubleOnce = !inner.Collapsed;
        inner.Collapsed = true;
        await Frames(2);
        Vector2 altAt = OnListRow(inner);
        GetViewport().PushInput(new InputEventMouseMotion { Position = altAt, GlobalPosition = altAt }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, AltPressed = true, Position = altAt, GlobalPosition = altAt, ButtonMask = MouseButtonMask.Left }, inLocalCoords: true);
        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, AltPressed = true, Position = altAt, GlobalPosition = altAt }, inLocalCoords: true);
        await Frames(3);
        bool altOpensAll = !inner.Collapsed && RowsWithin(inner).All(r => !r.Collapsed);
        Check($"skeleton navigation: a real click on a group's name opens it and another closes it; a double-click opens it once; Alt+click opens it and everything in it (open {clickOpens}, closed {clickCloses}, double {doubleOnce}, Alt {altOpensAll}); the scan on show is not changed",
            clickOpens && clickCloses && doubleOnce && altOpensAll && (_specimenOnShow?.Id ?? "") == shownBefore);

        // ---- The keys, with the list in use. Choosing rows here shows nothing, so that the scan on show stays.
        _selectingInList = true;
        try
        {
            _tree.GrabFocus();
            inner.Collapsed = true;
            region.Select(0);
            await Frames(1);
            ListKeyPressed(Key.Left);
            bool leftCloses = region.Collapsed;
            ListKeyPressed(Key.Right);
            bool rightOpens = !region.Collapsed;
            ListKeyPressed(Key.Right);
            bool rightGoesIn = _tree.GetSelected() == region.GetFirstChild();
            TreeItem? child = _tree.GetSelected();
            if (child != null && HasRows(child)) child.Collapsed = true;
            ListKeyPressed(Key.Left);
            bool leftGoesUp = _tree.GetSelected() == region;
            ListKeyPressed(Key.Right, shift: true);
            bool shiftOpens = !region.Collapsed && RowsWithin(region).All(r => !r.Collapsed);
            ListKeyPressed(Key.Left, shift: true);
            bool shiftCloses = region.Collapsed && RowsWithin(region).All(r => r.Collapsed);
            ListKeyPressed(Key.KpAdd);
            bool plusOpens = !region.Collapsed;
            ListKeyPressed(Key.Space);
            bool spaceToggles = region.Collapsed;
            SetEveryGroupOpenKept(false);
            ListKeyPressed(Key.End);
            bool endLast = _tree.GetSelected() == LastShownRow() && _tree.GetSelected()?.GetNext() == null;
            ListKeyPressed(Key.Home);
            bool homeFirst = _tree.GetSelected() == root.GetFirstChild();
            await Frames(2);
            Check($"skeleton navigation: keys: Left closes a group, Right opens it and then goes into it, Left goes up to its group; Shift+Right and Shift+Left do everything in it; + on the number pad opens, Space opens or closes a heading; End and Home go to the last and first rows (Left {leftCloses}, Right {rightOpens}, in {rightGoesIn}, up {leftGoesUp}, Shift {shiftOpens}/{shiftCloses}, + {plusOpens}, Space {spaceToggles}, End {endLast}, Home {homeFirst})",
                leftCloses && rightOpens && rightGoesIn && leftGoesUp && shiftOpens && shiftCloses && plusOpens && spaceToggles && endLast && homeFirst);
        }
        finally { _selectingInList = false; }

        // ---- Close the other groups, Close its group and Find the scan on show, from a bone's row.
        if (_specimenOnShow != null && RowWith(_specimenOnShow.Bone) is { } boneRow)
        {
            SetEveryGroupOpenKept(true);
            await Frames(2);
            await RightClickRow(boneRow);
            bool boneMenu = _scanMenu.Visible && _menuRow == boneRow.GetMetadata(0).AsString() && _scanMenu.GetItemIndex(ListCloseOthers) >= 0 && _scanMenu.GetItemIndex(ListCloseParent) >= 0 && _scanMenu.GetItemIndex(ScanShow) >= 0;
            _scanMenu.Hide();
            MenuChosen(ListCloseOthers);
            await Frames(2);
            HashSet<TreeItem> wayDown = new();
            for (TreeItem? above = boneRow.GetParent(); above != null && above != root; above = above.GetParent()) wayDown.Add(above);
            bool othersClosed = RowsWithRows().Where(r => r != boneRow).All(r => r.Collapsed == !wayDown.Contains(r)) && wayDown.Count > 0;
            TreeItem group = boneRow.GetParent();
            _selectingInList = true;
            try { MenuChosen(ListCloseParent); }
            finally { _selectingInList = false; }
            await Frames(2);
            bool parentClosed = group.Collapsed && _tree.GetSelected() == group;
            SetEveryGroupOpenKept(false);
            _menuRow = "";
            MenuChosen(ListShowOnShow);
            await Frames(3);
            TreeItem? found = RowWith(SpecimenPrefix + _specimenOnShow.Id) ?? RowWith(_specimenOnShow.Bone);
            bool showsIt = found != null && _tree.GetSelected() == found && AncestorsOpen(found);
            Check($"skeleton navigation: a bone's right-click keeps its scan's lines and adds Close its group and Close the other groups; the others leave only its way down open; Close its group closes it and chooses its heading; Find the scan on show opens the way to it and chooses it (menu {boneMenu}, others {othersClosed}, group {parentClosed}, found {showsIt})",
                boneMenu && othersClosed && parentClosed && showsIt);
        }

        // ---- Which groups stand open is kept with the layout, and read back (reading the layout fills the list again: rows are found anew).
        SetEveryGroupOpenKept(true);
        if (RowWith(regionId) is { } closing) closing.Collapsed = true;
        await Frames(2);
        ConfigFile kept = LayoutNow();
        string closedKept = kept.GetValue("bones", "closed_rows", "").AsString();
        if (RowWith(regionId) is { } opening) opening.Collapsed = false;
        ReadLayout(kept);
        await Frames(2);
        bool readBack = RowWith(regionId) is { } regionBack && regionBack.Collapsed && RowsWithin(regionBack).All(r => !r.Collapsed);
        _listOpen.Clear();
        ListAsStarted();
        await Frames(2);
        Check($"skeleton navigation: which groups stand open is kept with the layout and read back ({closedKept}); put back, the list is as the app starts it (read {readBack})",
            closedKept.Split(',').Contains(regionId) && readBack && !kept.GetValue("bones", "open_rows", "").AsString().Split(',').Contains(regionId)
            && (_specimenOnShow?.Id ?? "") == shownBefore);
    }

    private static bool AncestorsOpen(TreeItem row)
    {
        for (TreeItem? above = row.GetParent(); above != null && above.GetParent() != null; above = above.GetParent())
            if (above.Collapsed) return false;
        return true;
    }

    private List<string> BoneRowsListed()
    {
        List<string> bones = new();
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                string id = item.GetMetadata(0).AsString();
                if (_pack?.BoneById(id) != null) bones.Add(id);
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        return bones;
    }

    /// <summary>True when every group row on the way to every bone row stands open.</summary>
    private bool EveryGroupOpen()
    {
        bool open = true;
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetChildCount() > 0 && item.GetMetadata(0).AsString().StartsWith(GroupPrefix) && item.Collapsed) open = false;
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        return open;
    }

    private async Task LeftEdgeSelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null) return;
        ContentPack pack = _pack;
        SetLeftShown(LeftSkeleton, true);
        await Frames(2);

        // ---- The rail and the heading.
        Rect2 rail = _leftRail.GetGlobalRect(), panel = _leftDock.GetGlobalRect();
        Button more = _leftDock.MoreButton!;
        Rect2 moreAt = more.GetGlobalRect(), foldAt = _leftDock.FoldButton.GetGlobalRect(), subtitleAt = _leftDock.Subtitle.GetGlobalRect();
        Check($"left edge: the rail at the left with Skeleton, Bookmarks and Study, the Skeleton panel beside it ({rail.Size.X:0} px rail, panel from {panel.Position.X:0})",
            _leftRail.Count == 3 && _leftRail.ButtonAt(LeftSkeleton).Word == "Skeleton" && _leftRail.ButtonAt(LeftBookmarks).Word == "Bookmarks" && _leftRail.ButtonAt(LeftStudy).Word == "Study"
            && rail.Size.X is > 50f and < 90f && rail.End.X <= panel.Position.X + 1f && rail.Position.X < 40f && _leftRail.ButtonAt(LeftSkeleton).On && !_leftRail.ButtonAt(LeftBookmarks).On);
        Check($"left edge: the panel's heading reads Skeleton, then how many bones there is something to look at of ({_leftDock.Subtitle.Text}), then ⋯ and « at its right end; no strip at the edge",
            _leftDock.Title == "Skeleton" && _leftDock.Subtitle.Text.StartsWith($"{pack.BonesWithModel()} of {pack.Bones.Count} bones")
            && _leftDock.Subtitle.TooltipText.Contains(pack.Info.Title) && subtitleAt.End.X <= moreAt.Position.X + 1f && moreAt.End.X <= foldAt.Position.X + 1f
            && foldAt.End.X > panel.End.X - 40f && !_leftDock.EdgeStrip.Visible && more.Text == "⋯" && _leftDock.FoldButton.Text == "«");
        Check("left edge: the Skeleton panel has the find box and the row of filters over the bone list",
            _boneFind.IsVisibleInTree() && _boneFind.PlaceholderText == "Find a bone" && _boneFilters.IsVisibleInTree() && _boneFilters.Count == 4
            && Enumerable.Range(0, 4).Select(i => _boneFilters.ButtonAt(i).Text.Split("  ")[0]).SequenceEqual(new[] { "All", "With a model", "My scans", "To verify" })
            && _boneFilters.On == BoneFilterAll && _boneFind.GetGlobalRect().End.Y <= _boneFilters.GetGlobalRect().Position.Y + 1f && _boneFilters.GetGlobalRect().End.Y <= _tree.GetGlobalRect().Position.Y + 1f);

        // ---- One panel at a time, with real clicks on the rail.
        PressAt(Middle(_leftRail.ButtonAt(LeftBookmarks)));
        await Frames(2);
        bool marksOpen = BookmarksShown && _bookmarksPanel.IsVisibleInTree() && !_tree.IsVisibleInTree() && _leftDock.Title == "Bookmarks"
            && _leftRail.ButtonAt(LeftBookmarks).On && !_leftRail.ButtonAt(LeftSkeleton).On && LayoutNow().GetValue("left", "page", "").AsString() == "bookmarks";
        await Snapshot("left-1-bookmarks");
        PressAt(Middle(_leftRail.ButtonAt(LeftBookmarks)));
        await Frames(2);
        bool foldedToRail = _leftDock.Collapsed && !_bookmarksPanel.IsVisibleInTree() && _leftRail.IsVisibleInTree() && !_leftRail.ButtonAt(LeftBookmarks).On && !_leftRail.ButtonAt(LeftSkeleton).On
            && _leftDock.Size.X < 30f && _viewArea.GetGlobalRect().Position.X < rail.End.X + 60f;
        await Snapshot("left-2-folded-to-rail");
        PressAt(Middle(_leftRail.ButtonAt(LeftSkeleton)));
        await Frames(2);
        bool skeletonBack = SkeletonShown && _tree.IsVisibleInTree() && !_bookmarksPanel.IsVisibleInTree() && _leftRail.ButtonAt(LeftSkeleton).On;
        PressAt(Middle(_leftDock.FoldButton));
        await Frames(2);
        bool foldArrow = _leftDock.Collapsed;
        PressAt(Middle(_leftRail.ButtonAt(LeftSkeleton)));
        await Frames(2);
        Check($"left edge: a word of the rail opens its panel in place of the other; the word of the panel open, or «, folds it to the rail, which stays (bookmarks {marksOpen}, to the rail {foldedToRail}, skeleton {skeletonBack}, « {foldArrow})",
            marksOpen && foldedToRail && skeletonBack && foldArrow && SkeletonShown);

        // ---- The find box.
        TreeItem? firstGroup = _tree.GetRoot()?.GetFirstChild();
        while (firstGroup != null && !firstGroup.GetMetadata(0).AsString().StartsWith(GroupPrefix)) firstGroup = firstGroup.GetNext();
        string groupId = firstGroup?.GetMetadata(0).AsString() ?? "";
        TreeItem? closedGroup = firstGroup?.GetFirstChild();
        while (closedGroup != null && !closedGroup.GetMetadata(0).AsString().StartsWith(GroupPrefix)) closedGroup = closedGroup.GetNext();
        string closedId = closedGroup?.GetMetadata(0).AsString() ?? "";
        bool closedBefore = closedGroup?.Collapsed ?? false;
        int everyBone = BoneRowsListed().Count;
        _boneFind.Text = "collar bone";
        _boneFind.EmitSignal(LineEdit.SignalName.TextChanged, "collar bone");
        await Frames(2);
        List<string> collar = BoneRowsListed();
        bool clavicles = collar.Count == 2 && collar.All(b => b.StartsWith("clavicle")) && EveryGroupOpen();
        await Snapshot("left-3-find-a-bone");
        _boneFind.Text = "zzzz";
        _boneFind.EmitSignal(LineEdit.SignalName.TextChanged, "zzzz");
        await Frames(1);
        bool noneFound = BoneRowsListed().Count == 0 && _tree.GetRoot()?.GetFirstChild()?.GetText(0).StartsWith("No bone matches") == true;
        _boneFind.GrabFocus();
        _boneFind.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Escape, Pressed = true });
        await Frames(2);
        bool cleared = _boneFind.Text == "" && BoneRowsListed().Count == everyBone && (closedId.Length == 0 || RowWith(closedId)?.Collapsed == closedBefore);
        _boneFind.ReleaseFocus();
        Check($"left edge: the find box keeps only the bones that match, everyday names too, their groups open (collar bone: {string.Join(", ", collar)}); nothing found says so; Escape empties it and the list is as it was, its groups as they were ({everyBone} bones; {groupId})",
            clavicles && noneFound && cleared && everyBone > 200);

        // ---- The filters.
        int scannedBones = pack.Bones.Count(b => b.Id != ContentPack.UnknownBoneId && pack.SpecimensOf(b.Id).Any(Listed));
        int ownBones = pack.Bones.Count(b => b.Id != ContentPack.UnknownBoneId && pack.SpecimensOf(b.Id).Where(Listed).Any(pack.IsOwn));
        int unsettled = pack.SpecimensOf(ContentPack.UnknownBoneId).Count(Listed);
        _boneFilters.ButtonAt(BoneFilterScanned).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        int scannedListed = BoneRowsListed().Distinct().Count();
        bool scannedKept = LayoutNow().GetValue("left", "filter", -1).AsInt32() == BoneFilterScanned;
        await Snapshot("left-4-scanned");
        _boneFilters.ButtonAt(BoneFilterMine).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        int mineListed = BoneRowsListed().Distinct().Count();
        _boneFilters.ButtonAt(BoneFilterToVerify).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool verifyOnly = BoneRowsListed().Count == 0 && _tree.GetRoot()?.GetFirstChild() != null;
        bool countShown = unsettled == 0 ? _boneFilters.ButtonAt(BoneFilterToVerify).Text == "To verify" : _boneFilters.ButtonAt(BoneFilterToVerify).Text == $"To verify  {unsettled}";
        _boneFilters.ButtonAt(BoneFilterAll).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Check($"left edge: Scanned lists the bones with a scan ({scannedListed} of {scannedBones}), My scans those with one of your own ({mineListed} of {ownBones}), To verify only the scans whose bone is unsettled ({unsettled}, counted beside it), All every bone; the filter is kept with the layout",
            scannedListed == scannedBones && scannedBones > 0 && mineListed == ownBones && verifyOnly && countShown && scannedKept && BoneRowsListed().Count == everyBone
            && (_pack?.Skeleton != null) == (_tree.GetRoot()?.GetFirstChild()?.GetMetadata(0).AsString() == SkeletonEntry));

        // ---- ⋯ in the heading: the menu of the page open.
        PressAt(Middle(more));
        await Frames(2);
        bool listMenu = _scanMenu.Visible && _scanMenu.GetItemIndex(ListOpenAll) >= 0 && _scanMenu.GetItemIndex(ListCloseAll) >= 0 && _scanMenu.GetItemIndex(ListShowIgnored) >= 0;
        _scanMenu.Hide();
        SetLeftShown(LeftBookmarks, true);
        await Frames(2);
        PressAt(Middle(_leftDock.MoreButton!));
        await Frames(2);
        bool marksMenu = _bookmarksPanel.MoreMenuOpen && _leftDock.MoreButton!.TooltipText.Contains("Bookmarks panel");
        _bookmarksPanel.CloseMoreMenu();
        SetLeftShown(LeftSkeleton, true);
        await Frames(2);
        Check($"left edge: ⋯ in the heading opens the Skeleton's own lines (open or close every group, show ignored scans) and, on Bookmarks, their menu (skeleton {listMenu}, bookmarks {marksMenu})",
            listMenu && marksMenu);

        await SkeletonNavigationSelfTest(Check);

        // ---- What is kept, and the window put back.
        SetLeftShown(LeftBookmarks, true);
        _boneFilters.On = BoneFilterScanned;
        ConfigFile leftKept = LayoutNow();
        StartLeftAsStarted();
        await Frames(2);
        bool started = SkeletonShown && _boneFilters.On == BoneFilterAll && BoneRowsListed().Count == everyBone;
        ReadLayout(leftKept);
        await Frames(2);
        bool readBack = BookmarksShown && _boneFilters.On == BoneFilterScanned;
        StartLeftAsStarted();
        await Frames(2);
        Check($"left edge: the panel open and the filter are kept with the layout and read back; the window as it started is the Skeleton, every bone (started {started}, read {readBack})",
            started && readBack && SkeletonShown && _boneFilters.On == BoneFilterAll);

        // ---- On a window under 1500 pixels wide the Skeleton starts folded to its rail (D-185).
        Vector2I size = GetWindow().Size;
        GetWindow().Size = new Vector2I(1366, 768);
        await Frames(3);
        bool resized = DisplayServer.GetName() != "headless" && GetWindow().Size.X == 1366;
        StartLeftAsStarted();
        bool narrowFolded = _leftDock.Collapsed && _leftRail.IsVisibleInTree();
        GetWindow().Size = size;
        await Frames(3);
        StartLeftAsStarted();
        await Frames(2);
        Check($"left edge: on a 1366-wide window the Skeleton starts folded to its rail, on a 1600-wide one open (the window could {(resized ? "" : "not ")}be resized here)",
            (!resized || narrowFolded) && SkeletonShown && NarrowWindowWidth == 1500 && GetWindow().Size == size);
    }
}
