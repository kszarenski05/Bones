// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones;

/// <summary>
/// Moving about the Skeleton panel's bone list (the request of
/// 2026-12-02, D-214). A right-click on any row offers, beside what it
/// offered before, opening or closing that group, everything in it, the
/// other groups or every group, and finding the scan on show; a click on a
/// heading's name opens or closes it, and Alt+click or Shift+click does the
/// same to everything in it; the keys walk the list (Right opens a group or
/// goes into it, Left closes it or goes up to the group it is in, Shift
/// with either does everything in it, + and − on the number pad open and
/// close, * opens everything in it, Enter or Space opens or closes a
/// heading, Home and End); and which groups stand open is kept with the
/// layout between runs.
/// </summary>
public partial class Main
{
    private const int ListOpenRow = 124, ListCloseRow = 125, ListOpenWithin = 126, ListCloseWithin = 127, ListCloseOthers = 128, ListShowOnShow = 129, ListCloseParent = 130, ListRowHeader = 198;

    /// <summary>The row of the bone list the menu now open was opened on, by its id; empty for the list as a whole (⋯, or a right-click below the rows).</summary>
    private string _menuRow = "";
    /// <summary>The list is being filled: the rows' opening and closing is the list's own, not the person's.</summary>
    private bool _fillingList;
    /// <summary>Several rows are being opened or closed at once: they are remembered together at the end.</summary>
    private int _listBatch;
    private bool _listSavePending;

    /// <summary>The list filled, with its rows' opening and closing not taken for the person's.</summary>
    private void FillBoneList()
    {
        _fillingList = true;
        try { FillBoneListNow(); }
        finally { _fillingList = false; }
    }

    /// <summary>A heading of the list: a region or group, the scans to verify under one, or the unknown bones.</summary>
    private static bool IsHeadingRow(string id) => id.StartsWith(GroupPrefix) || id.StartsWith(VerifyPrefix) || id == UnknownEntry;

    private static bool HasRows(TreeItem row) => row.GetFirstChild() != null;

    /// <summary>A row's words for a menu's heading: a group's name without its counts.</summary>
    private static string RowTitle(TreeItem row)
    {
        string text = row.GetText(0);
        int counts = text.IndexOf("  (", System.StringComparison.Ordinal);
        return counts > 0 ? text[..counts] : text;
    }

    /// <summary>The row the menu was opened on, if it is still in the list.</summary>
    private TreeItem? MenuRow() => _menuRow.Length > 0 ? RowWith(_menuRow) : null;

    /// <summary>One row opened or closed by the person (its arrow, a click, a key): remembered, and kept with the layout.</summary>
    private void OnListRowCollapsed(TreeItem row)
    {
        if (_fillingList || _listBatch > 0 || _lastFillNarrowed) return;
        string id = row.GetMetadata(0).AsString();
        if (id.Length > 0) _listOpen[id] = !row.Collapsed;
        SaveListOpenSoon();
    }

    /// <summary>Open or close several rows at once, then remember them all and keep them with the layout once.</summary>
    private void InListBatch(System.Action change)
    {
        _listBatch++;
        try { change(); }
        finally { _listBatch--; }
        if (_listBatch > 0) return;
        if (!_lastFillNarrowed) RememberOpenRows();
        SaveListOpenSoon();
    }

    private void SaveListOpenSoon()
    {
        if (_listSavePending) return;
        _listSavePending = true;
        Later(() =>
        {
            _listSavePending = false;
            SaveLayout();
        });
    }

    /// <summary>Every row of the list that holds rows, from the top.</summary>
    private List<TreeItem> RowsWithRows()
    {
        List<TreeItem> rows = new();
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (!HasRows(item)) continue;
                rows.Add(item);
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        return rows;
    }

    /// <summary>Open or close one row.</summary>
    private void SetRowOpen(TreeItem row, bool open)
    {
        if (HasRows(row)) row.Collapsed = !open;
    }

    /// <summary>Open a row and every group in it; or close every group in it, the row itself left open.</summary>
    private void SetOpenWithin(TreeItem row, bool open)
    {
        if (!HasRows(row)) return;
        InListBatch(() =>
        {
            row.SetCollapsedRecursive(!open);
            if (!open) row.Collapsed = false;
        });
    }

    /// <summary>Close every group but those the row is in (and the row itself, when it is a heading), so that only its way down stands open.</summary>
    private void CloseOtherRows(TreeItem keep)
    {
        HashSet<TreeItem> wayDown = new();
        for (TreeItem? above = keep.GetParent(); above != null; above = above.GetParent()) wayDown.Add(above);
        bool keepOpen = IsHeadingRow(keep.GetMetadata(0).AsString());
        InListBatch(() =>
        {
            foreach (TreeItem row in RowsWithRows())
            {
                if (row == keep) { if (keepOpen) row.Collapsed = false; continue; }
                row.Collapsed = !wayDown.Contains(row);
            }
        });
        _tree.ScrollToItem(keep);
    }

    /// <summary>Open or close every group of the list (⋯ and the right-click's lines).</summary>
    private void SetEveryGroupOpenKept(bool open) => InListBatch(() => SetEveryGroupOpen(open));

    /// <summary>Choose a row from the keys: as the arrow keys up and down do, a bone's row shows its scan, a heading only takes the place.</summary>
    private void ChooseRow(TreeItem row)
    {
        row.Select(0);
        _tree.ScrollToItem(row);
    }

    /// <summary>The first row shown, and the last (inside every open group).</summary>
    private TreeItem? FirstShownRow() => _tree.GetRoot()?.GetFirstChild();

    private TreeItem? LastShownRow()
    {
        TreeItem? last = _tree.GetRoot()?.GetFirstChild();
        if (last == null) return null;
        while (last.GetNext() != null) last = last.GetNext();
        while (HasRows(last) && !last.Collapsed)
        {
            TreeItem child = last.GetFirstChild();
            while (child.GetNext() != null) child = child.GetNext();
            last = child;
        }
        return last;
    }

    /// <summary>The bone list's own keys (with the list in use). True when the key was one of them.</summary>
    private bool ListKey(InputEventKey key)
    {
        if (key.IsCommandOrControlPressed() || key.AltPressed) return false;
        TreeItem? row = _tree.GetSelected();
        string id = row?.GetMetadata(0).AsString() ?? "";
        switch (key.Keycode)
        {
            case Key.Right when row != null:
                if (key.ShiftPressed) SetOpenWithin(row, open: true);
                else if (HasRows(row) && row.Collapsed) row.Collapsed = false;
                else if (HasRows(row)) ChooseRow(row.GetFirstChild());
                return true;
            case Key.Left when row != null:
                if (key.ShiftPressed && HasRows(row))
                {
                    SetOpenWithin(row, open: false);
                    row.Collapsed = true;
                }
                else if (HasRows(row) && !row.Collapsed) row.Collapsed = true;
                else if (row.GetParent() is { } up && up != _tree.GetRoot()) ChooseRow(up);
                return true;
            case Key.KpMultiply when row != null:
                SetOpenWithin(row, open: true);
                return true;
            case Key.KpAdd when row != null:
                SetRowOpen(row, true);
                return true;
            case Key.KpSubtract when row != null:
                SetRowOpen(row, false);
                return true;
            case Key.Enter or Key.KpEnter or Key.Space when row != null && IsHeadingRow(id):
                SetRowOpen(row, row.Collapsed);
                return true;
            case Key.Home when FirstShownRow() is { } first:
                ChooseRow(first);
                return true;
            case Key.End when LastShownRow() is { } last:
                ChooseRow(last);
                return true;
        }
        return false;
    }

    /// <summary>
    /// A press on a heading's name opens or closes it (its arrow already
    /// does, by itself); with Alt or Shift, everything in it. The second
    /// press of a double-click does nothing more, so a double-click opens or
    /// closes it once.
    /// </summary>
    private void ListHeadingPressed(TreeItem row, InputEventMouseButton press)
    {
        if (press.DoubleClick) return;
        bool wasClosed = row.Collapsed, within = press.AltPressed || press.ShiftPressed;
        Later(() =>
        {
            if (!IsInstanceValid(row) || row.GetTree() != _tree) return;
            if (within)
            {
                // The arrow with Shift may already have done it; Alt+click and Shift+click on the name do it here.
                if (wasClosed) SetOpenWithin(row, open: true);
                else
                {
                    SetOpenWithin(row, open: false);
                    row.Collapsed = true;
                }
            }
            else if (row.Collapsed == wasClosed) row.Collapsed = !wasClosed;
        });
    }

    /// <summary>The right-click's lines for moving about the list, under what it offers for a scan: for the row it was opened on, then for the whole list.</summary>
    private void AddListLines(PopupMenu menu)
    {
        TreeItem? row = MenuRow();
        string id = row?.GetMetadata(0).AsString() ?? "";
        if (row != null && IsHeadingRow(id))
        {
            bool open = !row.Collapsed;
            menu.AddItem(open ? "Close this group" : "Open this group", open ? ListCloseRow : ListOpenRow);
            Bones.Ui.Tips.Line(menu, open ? ListCloseRow : ListOpenRow, open ? $"Close {RowTitle(row)} to its heading (a click on its name, or Left, does the same)" : $"Open {RowTitle(row)} (a click on its name, or Right, does the same)");
            menu.AddItem("Open everything in it", ListOpenWithin);
            Bones.Ui.Tips.Line(menu, ListOpenWithin, $"Open {RowTitle(row)} and every group in it, down to each bone and scan (Alt+click on its name, Shift+Right, or * on the number pad)");
            menu.SetItemDisabled(menu.GetItemIndex(ListOpenWithin), !RowsWithin(row).Any(r => r.Collapsed) && !row.Collapsed);
            menu.AddItem("Close everything in it", ListCloseWithin);
            Bones.Ui.Tips.Line(menu, ListCloseWithin, $"Close every group in {RowTitle(row)}, leaving it open with what it holds as headings");
            menu.SetItemDisabled(menu.GetItemIndex(ListCloseWithin), !RowsWithin(row).Any(r => !r.Collapsed));
            menu.AddItem("Close the other groups", ListCloseOthers);
            Bones.Ui.Tips.Line(menu, ListCloseOthers, $"Close every group but {RowTitle(row)} and those it is in, so that only it stands open");
        }
        else if (row != null)
        {
            if (HasRows(row))
            {
                bool open = !row.Collapsed;
                menu.AddItem(open ? "Close its scans" : "Open its scans", open ? ListCloseRow : ListOpenRow);
                Bones.Ui.Tips.Line(menu, open ? ListCloseRow : ListOpenRow, open ? "Close the list of this bone's scans" : "List this bone's scans underneath it, one to a row");
            }
            if (row.GetParent() is { } group && group != _tree.GetRoot())
            {
                menu.AddItem("Close its group", ListCloseParent);
                Bones.Ui.Tips.Line(menu, ListCloseParent, $"Close {RowTitle(group)}, the group this row is in, and choose its heading (Left on a row does the same)");
            }
            menu.AddItem("Close the other groups", ListCloseOthers);
            Bones.Ui.Tips.Line(menu, ListCloseOthers, "Close every group but those this row is in, so that only its way down stands open");
        }
        menu.AddItem("Open every group", ListOpenAll);
        Bones.Ui.Tips.Line(menu, ListOpenAll, "Open every group of the bone list");
        menu.AddItem("Close every group", ListCloseAll);
        Bones.Ui.Tips.Line(menu, ListCloseAll, "Close every group of the bone list to its region's heading");
        menu.AddItem("Find the scan on show", ListShowOnShow);
        Bones.Ui.Tips.Line(menu, ListShowOnShow, "Open the groups the scan on show is in and choose its row, leaving its view as it is");
        menu.SetItemDisabled(menu.GetItemIndex(ListShowOnShow), _specimenOnShow == null);
    }

    /// <summary>Open the groups the scan on show is in and choose its row, without showing it again (its view stays as it is).</summary>
    private void RevealScanOnShow()
    {
        if (_specimenOnShow == null) return;
        TreeItem? row = RowWith(SpecimenPrefix + _specimenOnShow.Id) ?? RowWith(_specimenOnShow.Bone);
        if (row == null) return;
        InListBatch(() =>
        {
            for (TreeItem? above = row.GetParent(); above != null; above = above.GetParent()) above.Collapsed = false;
        });
        _selectingInList = true;
        try { row.Select(0); }
        finally { _selectingInList = false; }
        _tree.ScrollToItem(row);
    }

    /// <summary>The rows inside a row that hold rows themselves, at any depth.</summary>
    private static IEnumerable<TreeItem> RowsWithin(TreeItem row)
    {
        for (TreeItem? child = row.GetFirstChild(); child != null; child = child.GetNext())
        {
            if (!HasRows(child)) continue;
            yield return child;
            foreach (TreeItem deeper in RowsWithin(child)) yield return deeper;
        }
    }

    /// <summary>One of the list's own lines chosen. True when it was one.</summary>
    private bool ListLineChosen(int id)
    {
        TreeItem? row = MenuRow();
        switch (id)
        {
            case ListOpenAll: SetEveryGroupOpenKept(true); return true;
            case ListCloseAll: SetEveryGroupOpenKept(false); return true;
            case ListShowOnShow:
                RevealScanOnShow();
                return true;
            case ListOpenRow when row != null: SetRowOpen(row, true); return true;
            case ListCloseRow when row != null: SetRowOpen(row, false); return true;
            case ListOpenWithin when row != null: SetOpenWithin(row, open: true); return true;
            case ListCloseWithin when row != null: SetOpenWithin(row, open: false); return true;
            case ListCloseOthers when row != null: CloseOtherRows(row); return true;
            case ListCloseParent when row?.GetParent() is { } group && group != _tree.GetRoot():
                group.Collapsed = true;
                ChooseRow(group);
                return true;
            case ListOpenRow or ListCloseRow or ListOpenWithin or ListCloseWithin or ListCloseOthers or ListCloseParent:
                return true;
        }
        return false;
    }

    // ---- Kept with the layout ---------------------------------------------------------------

    private void SaveListOpen(ConfigFile file)
    {
        file.SetValue("bones", "open_rows", string.Join(",", _listOpen.Where(p => p.Value).Select(p => p.Key).OrderBy(k => k, System.StringComparer.Ordinal)));
        file.SetValue("bones", "closed_rows", string.Join(",", _listOpen.Where(p => !p.Value).Select(p => p.Key).OrderBy(k => k, System.StringComparer.Ordinal)));
    }

    /// <summary>Which groups stand open, as the layout keeps them; the list as it stands is brought in step (unless it is narrowed, when they are kept for after).</summary>
    private void LoadListOpen(ConfigFile file)
    {
        if (!file.HasSectionKey("bones", "open_rows") && !file.HasSectionKey("bones", "closed_rows")) return;
        _listOpen.Clear();
        foreach (string id in file.GetValue("bones", "open_rows", "").AsString().Split(',', System.StringSplitOptions.RemoveEmptyEntries)) _listOpen[id] = true;
        foreach (string id in file.GetValue("bones", "closed_rows", "").AsString().Split(',', System.StringSplitOptions.RemoveEmptyEntries)) _listOpen[id] = false;
        if (_tree == null || _lastFillNarrowed) return;
        _listBatch++;
        try
        {
            foreach (TreeItem row in RowsWithRows())
                if (_listOpen.TryGetValue(row.GetMetadata(0).AsString(), out bool open)) row.Collapsed = !open;
        }
        finally { _listBatch--; }
    }
}
