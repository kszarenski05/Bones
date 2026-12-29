// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Library;
using Bones.Library;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The part of the main screen for managing many scans: the marks a
/// person puts on them (colour codes, ratings, setting aside), the bone
/// list with its colours and its "Verify" groups, the right-click menu
/// on a scan, removing a scan (with the choice of deleting its original
/// file for good), the groups the app keeps by itself in the bookmarks,
/// and the View menu of the right-click on the view.
/// </summary>
public partial class Main
{
    // ---- Marks: colours, ratings, scans set aside -----------------------------------

    private ScanMarks _marks = new();
    /// <summary>For the self-test: where marks are kept, in place of the person's own.</summary>
    private string? _marksFileOverride;
    /// <summary>Whether scans the person set aside are listed all the same.</summary>
    private bool _showIgnored;
    /// <summary>What each scan of unknown bone may be, worked out once for each reading of the pack.</summary>
    private readonly Dictionary<string, BoneGuess> _guesses = new();
    private ColourCodesWindow _coloursWindow = null!;

    /// <summary>Marks are the person's own, kept on this computer. Test runs do not touch them.</summary>
    private string MarksFile() => _marksFileOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), "scan-marks.json") : "");

    private void LoadMarks()
    {
        _marks = ScanMarks.Load(MarksFile(), out string problem);
        if (problem.Length > 0) GD.PrintErr("Colour codes and ratings: " + problem);
    }

    private void SaveMarks()
    {
        try
        {
            _marks.Save(MarksFile());
            StudyScansChanged();
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            GD.PrintErr("Colour codes and ratings could not be saved: " + e.Message);
        }
    }

    /// <summary>A mark was changed: keep it, and draw the lists that show marks again.</summary>
    private void MarksChanged()
    {
        SaveMarks();
        RefreshLists();
    }

    /// <summary>Draw the bone list and the bookmarks again, keeping what is chosen and which groups stand open.</summary>
    private void RefreshLists()
    {
        FillBoneList();
        _bookmarksPanel?.Refresh();
    }

    /// <summary>Is this scan listed? One set aside is not, unless ignored scans are on show.</summary>
    private bool Listed(Specimen scan) => _showIgnored || !_marks.IsIgnored(scan.Id);

    /// <summary>
    /// A short name for where a scan is from. A scan of the collection
    /// names its source in its record. One of the person's own is from
    /// the folder it sits in under its model folder, where scans are kept
    /// by author.
    /// </summary>
    private string SourceOf(Specimen scan)
    {
        if (_pack == null || !_pack.IsOwn(scan)) return ScanGroups.SourceName(scan.Provenance.Source) is { Length: > 0 } stated ? stated : ScanGroups.OwnSource;
        return ModelLibrary.SourceFolderOf(_library, scan.Id) is { Length: > 0 } folder ? folder : ScanGroups.OwnSource;
    }

    private BoneGuess GuessOf(Specimen scan)
    {
        if (_guesses.TryGetValue(scan.Id, out BoneGuess? known)) return known;
        return _guesses[scan.Id] = _pack != null && _pack.IsOwn(scan) ? ModelLibrary.GuessFor(_pack, _library, scan) : new BoneGuess();
    }

    /// <summary>A scan of unknown bone that is known to be one of a few bones: its side, or its number, is still to be settled.</summary>
    private bool ToVerify(Specimen scan) =>
        _pack != null && scan.Bone == ContentPack.UnknownBoneId && GuessOf(scan).Candidates.Count > 0 && _pack.NearestGroup(GuessOf(scan).Candidates).Length > 0;

    private static string OwnFile(Specimen scan) =>
        scan.Provenance.Source.StartsWith("Your own scan: ") ? scan.Provenance.Source["Your own scan: ".Length..] : scan.Provenance.Source;

    /// <summary>A scan's name where it stands alone, as in the bookmarks: its bone, and its file or its source.</summary>
    private string ScanListName(Specimen scan)
    {
        if (_pack == null) return scan.Id;
        Bone? bone = _pack.BoneById(scan.Bone);
        string boneName = bone == null || bone.Id == ContentPack.UnknownBoneId ? "" : _pack.BoneDisplayName(bone);
        string from = _pack.IsOwn(scan) ? OwnFile(scan) : SourceOf(scan);
        return boneName.Length > 0 ? $"{boneName}  ·  {from}" : from;
    }

    private Specimen? ScanById(string scanId) => scanId.Length == 0 ? null : _pack?.Specimens.FirstOrDefault(s => s.Id == scanId);

    /// <summary>The colours shown beside a scan: where it is from, then the person's codes on it.</summary>
    private List<ColourMark> MarksOf(Specimen scan) => _marks.MarksOf(scan.Id, SourceOf(scan));

    private string MarksTip(Specimen scan)
    {
        List<string> lines = MarksOf(scan).Select(m => m.Name).ToList();
        int stars = _marks.RatingOf(scan.Id);
        if (stars > 0) lines.Add($"You rated it {stars} of 5");
        if (_marks.IsIgnored(scan.Id)) lines.Add("Ignored by you");
        return string.Join("\n", lines);
    }

    // ---- The bone list ---------------------------------------------------------------

    private const string GroupPrefix = "group:", VerifyPrefix = "verify:", UnknownEntry = "@unknown";
    /// <summary>Which groups of the bone list stand open, as the person left them; a group not listed here stands as it does at the start.</summary>
    private readonly Dictionary<string, bool> _listOpen = new();
    /// <summary>The bone list was last filled narrowed by the find box or a filter (D-188).</summary>
    private bool _lastFillNarrowed;

    private void RememberOpenRows()
    {
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetFirstChild() == null) continue;
                string id = item.GetMetadata(0).AsString();
                if (id.Length > 0) _listOpen[id] = !item.Collapsed;
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
    }

    private bool OpenAtStart(string id, bool otherwise) => _listOpen.TryGetValue(id, out bool open) ? open : otherwise;

    private static void Heading(TreeItem row)
    {
        // A heading can be chosen, so that the keys can open and close it and walk from it (D-214); choosing it shows nothing.
        row.SetSelectable(1, false);
    }

    /// <summary>
    /// Draw the bone list from the pack and the marks: every bone by
    /// region; under each region the scans still to be verified as one of
    /// its bones; at the top the scans whose bone is not known at all.
    /// What is chosen stays chosen and the groups stay open or closed as
    /// they were.
    /// </summary>
    private void FillBoneListNow()
    {
        if (_tree == null) return;
        // While the list is narrowed its groups open by themselves: how the person left them is kept from before.
        if (!_lastFillNarrowed) RememberOpenRows();
        bool narrowed = ListNarrowed;
        _lastFillNarrowed = narrowed;
        string chosen = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "";
        List<string> chosenTogether = _listChosen.ToList();
        _tree.Clear();
        TreeItem root = _tree.CreateItem();
        if (_pack == null) return;
        ContentPack pack = _pack;

        // First, the whole skeleton: a map of every bone, to come back to at any time (not listed while the list is narrowed).
        if (pack.Skeleton != null && !narrowed)
        {
            TreeItem whole = _tree.CreateItem(root);
            whole.SetText(0, SkeletonRowName);
            whole.SetMetadata(0, SkeletonEntry);
            whole.SetSelectable(1, false);
            whole.SetTooltipText(0, Bones.Ui.Tips.Text(SkeletonRowTip));
        }

        // Scans whose bone could not be told from their names wait at the top to be assigned;
        // those known to be one of a few bones wait under the region those bones are in.
        List<Specimen> unknown = pack.SpecimensOf(ContentPack.UnknownBoneId).Where(Listed).ToList();
        ShowToVerifyCount(unknown.Count);
        unknown = unknown.Where(UnsettledWanted).ToList();
        Dictionary<string, List<Specimen>> verify = new();
        List<Specimen> lost = new();
        foreach (Specimen scan in unknown)
        {
            string group = ToVerify(scan) ? pack.NearestGroup(GuessOf(scan).Candidates) : "";
            if (group.Length == 0) lost.Add(scan);
            else if (verify.TryGetValue(group, out List<Specimen>? waiting)) waiting.Add(scan);
            else verify[group] = new List<Specimen> { scan };
        }
        if (lost.Count > 0)
        {
            TreeItem section = _tree.CreateItem(root);
            section.SetText(0, $"Unknown bones  ({lost.Count})");
            section.SetMetadata(0, UnknownEntry);
            Heading(section);
            section.SetTooltipText(0, Bones.Ui.Tips.Text("Scans of yours that the app could not match to a bone. Right-click one and choose \"Assign to a bone…\""));
            section.Collapsed = !narrowed && !OpenAtStart(UnknownEntry, true);
            foreach (Specimen scan in lost) AddScanRow(section, scan, "yours  ·  " + OwnFile(scan), scan.Review.Length > 0 ? scan.Review : scan.Provenance.Source);
        }

        foreach (BoneGroup group in pack.RootGroups()) AddGroupRow(root, group, expanded: true, verify, narrowed);

        if (narrowed && root.GetChildCount() == 0)
        {
            // Nothing left: say so, in place of an empty list.
            TreeItem none = _tree.CreateItem(root);
            none.SetText(0, _boneFind.Text.Trim().Length > 0 ? $"No bone matches \"{_boneFind.Text.Trim()}\"" : "Nothing here with this filter");
            none.SetMetadata(0, "");
            none.SetSelectable(0, false);
            none.SetSelectable(1, false);
            none.SetCustomColor(0, Bones.Ui.Look.Quiet);
            none.SetTooltipText(0, Bones.Ui.Tips.Text("Change what is typed in the box above, or choose All"));
        }

        if (chosen.Length > 0 && RowWith(chosen) is { } row) SelectListRowQuietly(row, keepChoice: true);
        // Several scans chosen together keep their rows (D-105); those gone drop out.
        KeepListChoice(chosenTogether);
        // The scan on show's row carries its landmark count again (the landmark checklist).
        ReapplyChecklistCount();
    }

    private TreeItem? RowWith(string wanted)
    {
        TreeItem? Find(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetMetadata(0).AsString() == wanted) return item;
                if (Find(item.GetFirstChild()) is { } below) return below;
            }
            return null;
        }
        return Find(_tree.GetRoot()?.GetFirstChild());
    }

    /// <summary>Add a group of the bone list with what is in it; while the list is narrowed, a group with nothing left in it is not added. Returns whether it was.</summary>
    private bool AddGroupRow(TreeItem parent, BoneGroup group, bool expanded, Dictionary<string, List<Specimen>> verify, bool narrowed)
    {
        ContentPack pack = _pack!;
        IReadOnlyList<Bone> all = pack.BonesInGroup(group.Id);
        // Counted: bones with a real scan; a generic model alone does not count (D-300).
        int scanned = all.Count(b => pack.SpecimensOf(b.Id).Any(s => s.Kind == SpecimenKind.Reference && !s.Generic));

        TreeItem row = _tree.CreateItem(parent);
        row.SetText(0, $"{pack.GroupName(group.Id)}  ({scanned}/{all.Count})");
        row.SetMetadata(0, GroupPrefix + group.Id);
        Heading(row);
        row.Collapsed = !narrowed && !OpenAtStart(GroupPrefix + group.Id, expanded);

        if (verify.TryGetValue(group.Id, out List<Specimen>? waiting))
        {
            // Known to be one of this region's bones, but not which: the side, or the number, is for a person to settle.
            TreeItem section = _tree.CreateItem(row);
            section.SetText(0, $"Verify  ({waiting.Count})");
            section.SetMetadata(0, VerifyPrefix + group.Id);
            Heading(section);
            section.SetCustomColor(0, Bones.Ui.Look.Warning);
            section.SetTooltipText(0, Bones.Ui.Tips.Text($"Scans known to be one of the {pack.GroupName(group.Id).ToLowerInvariant()}, but not which. Look at each, then right-click it and choose \"Assign to a bone…\""));
            section.Collapsed = !narrowed && !OpenAtStart(VerifyPrefix + group.Id, true);
            foreach (Specimen scan in waiting) AddScanRow(section, scan, "yours  ·  " + OwnFile(scan), GuessOf(scan).Note);
            // Whoever opens the region sees there is something to verify in it.
            if (!_listOpen.ContainsKey(GroupPrefix + group.Id)) row.Collapsed = false;
        }

        foreach (BoneGroup child in pack.ChildGroups(group.Id)) AddGroupRow(row, child, expanded: false, verify, narrowed);

        foreach (Bone bone in pack.BonesDirectlyIn(group.Id))
        {
            if (narrowed && !BoneWanted(bone, pack.SpecimensOf(bone.Id).Where(Listed).ToList())) continue;
            TreeItem leaf = _tree.CreateItem(row);
            leaf.SetText(0, pack.BoneDisplayName(bone));
            leaf.SetMetadata(0, bone.Id);
            leaf.SetSelectable(1, false);
            string tip = bone.Latin;
            IReadOnlyList<Specimen> every = pack.SpecimensOf(bone.Id);
            List<Specimen> scans = every.Where(Listed).ToList();
            if (scans.Count == 0)
            {
                // Bones still waiting for a scan are shown dimmed.
                leaf.SetCustomColor(0, Bones.Ui.Look.SetAside);
                if (every.Count > 0) tip += (tip.Length > 0 ? "\n" : "") + (every.Count == 1 ? "Its scan is ignored." : $"Its {every.Count} scans are ignored.") + " Show ignored scans, on a right-click in the list, lists them again";
            }
            else
            {
                if (scans.All(pack.IsOwn)) leaf.SetText(0, pack.BoneDisplayName(bone) + "  ·  yours");
                List<string> colours = scans.SelectMany(s => MarksOf(s).Select(m => m.Colour)).Distinct().ToList();
                if (Swatches.Bars(colours) is { } bars) leaf.SetIcon(0, bars);
                if (scans.Count == 1)
                {
                    if (Swatches.Stars(_marks.RatingOf(scans[0].Id)) is { } stars) leaf.SetIcon(1, stars);
                    if (_marks.IsIgnored(scans[0].Id)) leaf.SetCustomColor(0, Bones.Ui.Look.SetAside);
                    tip += (tip.Length > 0 ? "\n" : "") + MarksTip(scans[0]);
                }
                else tip += (tip.Length > 0 ? "\n" : "") + $"{scans.Count} scans";
                tip += "\nRight-click to manage its scan";
            }
            leaf.SetTooltipText(0, Bones.Ui.Tips.Text(tip));

            // A bone with more than one scan lists each of them underneath.
            if (scans.Count > 1)
            {
                leaf.Collapsed = !narrowed && !OpenAtStart(bone.Id, false);
                foreach (Specimen scan in scans)
                    AddScanRow(leaf, scan, pack.IsOwn(scan) ? "yours  ·  " + OwnFile(scan) : $"{DescribeKind(scan)}  ·  {SourceOf(scan)}", scan.Provenance.Source);
            }
        }

        // Narrowed to nothing, the group itself goes.
        if (narrowed && row.GetChildCount() == 0)
        {
            parent.RemoveChild(row);
            row.Free();
            return false;
        }
        return true;
    }

    private void AddScanRow(TreeItem parent, Specimen scan, string name, string tip)
    {
        TreeItem row = _tree.CreateItem(parent);
        bool ignored = _marks.IsIgnored(scan.Id);
        row.SetText(0, ignored ? name + "  (ignored)" : name);
        row.SetMetadata(0, SpecimenPrefix + scan.Id);
        row.SetSelectable(1, false);
        if (Swatches.Bars(MarksOf(scan).Select(m => m.Colour).ToList()) is { } bars) row.SetIcon(0, bars);
        if (Swatches.Stars(_marks.RatingOf(scan.Id)) is { } stars) row.SetIcon(1, stars);
        if (ignored) row.SetCustomColor(0, Bones.Ui.Look.SetAside);
        row.SetTooltipText(0, Bones.Ui.Tips.Text($"{tip}\n{MarksTip(scan)}\nRight-click to manage it"));
    }

    /// <summary>The scan a row of the bone list stands for: its own for a scan's row; for a bone's row, the scan choosing the bone shows.</summary>
    private Specimen? ScanOfRow(string rowId)
    {
        if (_pack == null || rowId.Length == 0 || rowId.StartsWith("@") || rowId.StartsWith(GroupPrefix) || rowId.StartsWith(VerifyPrefix)) return null;
        if (rowId.StartsWith(SpecimenPrefix)) return ScanById(rowId[SpecimenPrefix.Length..]);
        return ScanShownFor(rowId);
    }

    /// <summary>The scan shown when a bone is chosen: its reference scan, or its first, leaving out those set aside.</summary>
    private Specimen? ScanShownFor(string boneId)
    {
        if (_pack == null) return null;
        Specimen? reference = _pack.ReferenceSpecimen(boneId);
        return reference != null && Listed(reference) ? reference : _pack.SpecimensOf(boneId).FirstOrDefault(Listed);
    }

    /// <summary>Open or close every group of the bone list.</summary>
    private void SetEveryGroupOpen(bool open)
    {
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetFirstChild() == null) continue;
                item.Collapsed = !open;
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
    }

    /// <summary>Every scan the bone list can show, in the order of its rows.</summary>
    private List<string> ScansInListOrder()
    {
        List<string> scans = new();
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (ScanOfRow(item.GetMetadata(0).AsString()) is { } scan && !scans.Contains(scan.Id)) scans.Add(scan.Id);
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        return scans;
    }

    /// <summary>Show the scan after or before the one on show, in the order of the bone list.</summary>
    private bool GoToNeighbourScan(bool forward)
    {
        List<string> scans = ScansInListOrder();
        if (scans.Count == 0) return false;
        int at = scans.IndexOf(_specimenOnShow?.Id ?? "");
        int next = at < 0 ? (forward ? 0 : scans.Count - 1) : (at + (forward ? 1 : scans.Count - 1)) % scans.Count;
        SelectInList(scans[next]);
        return true;
    }

    private void OnBoneListInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } click:
                // The row under the pointer is managed without being chosen, so that nothing has to be read to rate or sort scans.
                string row = _tree.GetItemAtPosition(click.Position)?.GetMetadata(0).AsString() ?? "";
                _tree.AcceptEvent();
                // With the lines for moving about the list for the row it was opened on (D-214); on a row among several chosen together, for all of them (D-105).
                Later(() => OpenListMenu(row, DisplayServer.MouseGetPosition()));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press when _tree.GetItemAtPosition(press.Position) is { } pressed && IsHeadingRow(pressed.GetMetadata(0).AsString()):
                // A click on a heading's name opens or closes it; the tree still chooses it.
                ListHeadingPressed(pressed, press);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: false } several
                when (several.IsCommandOrControlPressed() || several.ShiftPressed) && !several.AltPressed && _tree.GetItemAtPosition(several.Position) is { } severalRow:
                // Ctrl+click and Shift+click choose several scans together; nothing is shown (D-105).
                string severalId = severalRow.GetMetadata(0).AsString();
                bool control = several.IsCommandOrControlPressed(), shift = several.ShiftPressed;
                _tree.AcceptEvent();
                Later(() => ChooseInList(severalId, control, shift));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } plain when _tree.GetItemAtPosition(plain.Position) is { } plainRow:
                // A plain click chooses its row alone (the tree shows it, as before), and Shift+click's range starts there.
                ChooseAloneInList();
                _listAnchor = plainRow.GetMetadata(0).AsString();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _listChosen.Count > 0:
                // Escape lets several chosen together go.
                _tree.AcceptEvent();
                Later(ChooseAloneInList);
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Delete } when (_tree.GetSelected()?.GetMetadata(0).AsString() ?? "") == SkeletonEntry:
                // The whole skeleton is part of the app: there is nothing of it to remove.
                _tree.AcceptEvent();
                break;
            case InputEventKey { Pressed: true } walking when ListKey(walking):
                // The list's own keys for moving about it (D-214).
                _tree.AcceptEvent();
                break;
            case InputEventKey { Pressed: true, Echo: false } keyForSeveral when !keyForSeveral.IsCommandOrControlPressed() && !keyForSeveral.AltPressed && SeveralChosen
                && (keyForSeveral.Keycode is >= Key.Key0 and <= Key.Key5 || keyForSeveral.Keycode == Key.Delete):
                // Several scans chosen together: the number keys rate them all, Delete asks once to remove them (D-105).
                List<string> chosenScans = ListChosenScans();
                _tree.AcceptEvent();
                if (keyForSeveral.Keycode == Key.Delete) Later(() => AskToRemoveScans(chosenScans));
                else
                {
                    int starsForAll = (int)(keyForSeveral.Keycode - Key.Key0);
                    Later(() => RateScans(chosenScans, starsForAll));
                }
                break;
            case InputEventKey { Pressed: true, Echo: false } key when !key.IsCommandOrControlPressed() && !key.AltPressed:
                if (ScanOfRow(_tree.GetSelected()?.GetMetadata(0).AsString() ?? "") is not { } scan) break;
                if (key.Keycode is >= Key.Key0 and <= Key.Key5)
                {
                    int stars = (int)(key.Keycode - Key.Key0);
                    _tree.AcceptEvent();
                    Later(() => RateScan(scan.Id, stars));
                }
                else if (key.Keycode == Key.Delete && MayRemove(scan))
                {
                    _tree.AcceptEvent();
                    Later(() => AskToRemoveScan(scan.Id));
                }
                break;
        }
    }

    private void Later(System.Action action) => Callable.From(action).CallDeferred();

    // ---- Managing one scan: the right-click menu ---------------------------------------

    private const int ScanShow = 100, ScanBookmark = 101, ScanRating = 102, ScanCodes = 103, ScanManageCodes = 104, ScanAssign = 105, ScanScale = 106, ScanSources = 107,
        ScanFile = 108, ScanIgnore = 109, ScanRate = 110, ScanAbout = 116, ScanTable = 117, ScanOpenInView = 118, ScanSideBySide = 119, ScanRemove = 120, ListShowIgnored = 121, ListOpenAll = 122, ListCloseAll = 123, ScanHeader = 199, ScanCode = 200;

    private PopupMenu _scanMenu = null!, _scanRating = null!, _scanCodes = null!;
    /// <summary>The scan the menu now open is for.</summary>
    private string _menuScan = "";
    private readonly List<string> _menuCodes = new();

    private PopupMenu NewMenu(Node parent, string name = "")
    {
        PopupMenu menu = new();
        if (name.Length > 0) menu.Name = name;
        Bones.Ui.Look.FontSize(menu, 15);
        menu.IdPressed += id => Later(() => MenuChosen((int)id));
        parent.AddChild(menu);
        return menu;
    }

    private bool MayRemove(Specimen scan) => _pack != null && (_pack.IsOwn(scan) || IsAuthoring());

    private const string SkeletonRowName = "The whole skeleton";
    private const string SkeletonRowTip = "A map of every bone and tooth: a reference model, not bone. Click it to show the whole skeleton; click a bone on it to see that bone's real scans. Bones opens on it";

    /// <summary>What the menu for a scan offers: each line's number, its words, and whether it can be picked. Empty when there is no such scan.</summary>
    private List<(int Id, string Text, bool Available)> ScanMenuNow(string scanId)
    {
        List<(int, string, bool)> items = new();
        if (scanId == SkeletonEntry)
        {
            // The whole skeleton comes with the app: it can be shown, and there is nothing of it to rate, set aside or remove.
            items.Add((ScanShow, "Show it", !_mapOnShow || _mapChosen.Length > 0));
            return items;
        }
        if (_pack == null || ScanById(scanId) is not { } scan) return items;
        bool own = _pack.IsOwn(scan), ignored = _marks.IsIgnored(scan.Id);
        items.Add((ScanShow, "Show it", _specimenOnShow?.Id != scan.Id));
        // Open into existing view (agreed, D-221): in a view panel over the scan on show, to compare the two (VP-3).
        items.Add((ScanOpenInView, "Open into existing view", _specimenOnShow != null && _subject != null && _side == null));
        // Side by side (page S6): the view split in two, this scan on the right of the scan on show.
        items.Add((ScanSideBySide, "Side by side with the scan on show", _specimenOnShow != null && _subject != null && _specimenOnShow.Id != scan.Id));
        items.Add((ScanBookmark, "Bookmark it", true));
        items.Add((ScanRating, "Rating", true));
        items.Add((ScanCodes, "Colour codes", true));
        items.Add((ScanAssign, own ? "Assign to a bone…" : "Assign to a bone…  (your own scans only)", own));
        items.Add((ScanScale, "Units and scale…", true));
        // Its whole figures: size, area, volume, pieces, fineness. A scan not on show is shown first.
        items.Add((ScanAbout, AboutText, true));
        // Every feature of the scan in one table, with copy and a CSV file.
        items.Add((ScanTable, TableText, true));
        items.Add((ScanSources, "Sources and licences…", true));
        if (own) items.Add((ScanFile, "Show its file in its folder", ModelLibrary.OriginalOf(_library, scan.Id).Length > 0));
        items.Add((ScanIgnore, ignored ? "Stop ignoring it" : "Ignore it", true));
        items.Add((ScanRemove, own ? "Remove…" : "Remove from the pack…", MayRemove(scan)));
        return items;
    }

    /// <summary>The tooltip of a line of a scan's menu.</summary>
    private string ScanMenuTip(int id, string scanId)
    {
        Specimen? scan = ScanById(scanId);
        bool own = scan != null && _pack != null && _pack.IsOwn(scan), whole = scanId == SkeletonEntry;
        return id switch
        {
            ScanHeader => "The scan this menu is for",
            ScanShow => whole ? "Show the whole skeleton in the model view, with no bone chosen on it" : "Show this scan in the model view",
            ScanOpenInView => _side != null ? SideOnWords : _specimenOnShow == null || _subject == null
                ? "Open this scan in a view panel over the scan on show, to compare the two. There is no scan on show now: Show it opens it in the model view"
                : _specimenOnShow.Id == scanId
                ? "Open this scan again in a view panel over the model view, seen as the main view sees it now (as View › New view panel: this view)"
                : $"Open this scan in a view panel over the scan on show, to compare the two: turned, zoomed and lit on its own, with its marks and measurements. At most {_viewPanelLimit} panels at once; they close when another scan opens in the model view",
            ScanSideBySide => _specimenOnShow == null || _subject == null
                ? "Show this scan beside the scan on show, the view split in two. There is no scan on show now: Show it opens it in the model view"
                : _specimenOnShow.Id == scanId ? "This is the scan on show: side by side compares it with another scan"
                : "Split the view in two: the scan on show on the left, with its tools, and this scan on the right, turning together at the same scale",
            ScanBookmark => "Show this scan and keep a bookmark of it, to come back to it from the bookmarks",
            ScanRating => "Rate the scan from 1 to 5 stars, for your own use: the bookmarks' groups gather scans by rating. With the scan chosen in the list, keys 1 to 5 rate it and 0 takes the rating away",
            ScanCodes => "Mark the scan with your own colour codes: a bar of each code's colour shows beside it in the list, and the bookmarks' groups gather scans by code",
            ScanAssign => own ? "Say which bone this scan of yours is, when the app could not tell from its file's name" : "Only your own scans, read from your model folders, can be assigned to a bone here",
            ScanScale => "Which units the scan's file was taken to be in, who settled them, and whether its size has been confirmed",
            ScanAbout => "The scan's whole figures: its size along each direction, its surface area and volume, its pieces and how fine it is",
            ScanTable => "Every feature and measurement of the scan in one table, to copy or save as a file a spreadsheet opens",
            ScanSources => "Where the scans come from, their licences and credit lines, and sites to find more",
            ScanFile => "Open the folder that holds this scan's own file",
            ScanIgnore => _marks.IsIgnored(scanId) ? "Put it back in the list" : "Set it aside: off the list, nothing deleted. Show ignored scans lists it again",
            ScanRemove => own ? "Remove this scan of yours from the app; you are asked whether to delete its file too" : "Take this scan out of the pack, while building content; you are asked first",
            _ => "",
        };
    }

    private void FillScanMenu(PopupMenu menu, PopupMenu rating, PopupMenu codes, string scanId, bool forList)
    {
        menu.Clear(false);
        Specimen? scan = ScanById(scanId);
        if (scan != null)
        {
            menu.AddItem(ScanListName(scan), ScanHeader);
            menu.SetItemDisabled(0, true);
            Bones.Ui.Tips.Line(menu, ScanHeader, ScanMenuTip(ScanHeader, scanId));
            menu.AddSeparator();
        }
        else if (scanId == SkeletonEntry)
        {
            menu.AddItem(SkeletonRowName, ScanHeader);
            menu.SetItemDisabled(0, true);
            Bones.Ui.Tips.Line(menu, ScanHeader, "A map of every bone and tooth: a reference model, not bone");
            menu.AddSeparator();
        }
        else if (forList && MenuRow() is { } heading)
        {
            // A heading's or a bone's own row with no scan: its name heads the menu.
            menu.AddItem(RowTitle(heading), ListRowHeader);
            menu.SetItemDisabled(0, true);
            Bones.Ui.Tips.Line(menu, ListRowHeader, IsHeadingRow(_menuRow) ? "The group this menu is for: its lines open and close it, what is in it, or the others" : "The bone this menu is for: it has no scan listed");
            menu.AddSeparator();
        }
        foreach ((int id, string text, bool available) in ScanMenuNow(scanId))
        {
            if (id is ScanIgnore) menu.AddSeparator();
            switch (id)
            {
                case ScanRating:
                    rating.Clear(false);
                    int has = _marks.RatingOf(scanId);
                    rating.AddRadioCheckItem("No rating", ScanRate);
                    rating.SetItemChecked(0, has == 0);
                    Bones.Ui.Tips.Line(rating, ScanRate, "Take the rating away (0, with the scan chosen in the list)");
                    for (int stars = 1; stars <= ScanMarks.MostStars; stars++)
                    {
                        rating.AddIconRadioCheckItem(Swatches.Stars(stars, withEmpty: true)!, stars == 1 ? "1 star" : $"{stars} stars", ScanRate + stars);
                        rating.SetItemChecked(stars, has == stars);
                        Bones.Ui.Tips.Line(rating, ScanRate + stars, $"Rate it {stars} of 5 ({stars}, with the scan chosen in the list)");
                    }
                    menu.AddSubmenuNodeItem(has > 0 ? $"Rating  ({has} of 5)" : text, rating, id);
                    break;
                case ScanCodes:
                    codes.Clear(false);
                    _menuCodes.Clear();
                    foreach (ColourCode code in _marks.Codes)
                    {
                        codes.AddIconCheckItem(Swatches.Square(code.Colour), code.Name, ScanCode + _menuCodes.Count);
                        codes.SetItemChecked(_menuCodes.Count, _marks.Has(scanId, code.Id));
                        Bones.Ui.Tips.Line(codes, ScanCode + _menuCodes.Count, $"Mark the scan with your colour code \"{code.Name}\", or take it off");
                        _menuCodes.Add(code.Id);
                    }
                    if (_marks.Codes.Count > 0) codes.AddSeparator();
                    codes.AddItem(_marks.Codes.Count > 0 ? "Manage colour codes…" : "Make a colour code…", ScanManageCodes);
                    Bones.Ui.Tips.Line(codes, ScanManageCodes, "Make, rename, recolour or remove the colour codes you mark scans with");
                    menu.AddSubmenuNodeItem(text, codes, id);
                    break;
                default:
                    menu.AddItem(text, id);
                    break;
            }
            menu.SetItemDisabled(menu.GetItemIndex(id), !available);
            Bones.Ui.Tips.Line(menu, id, ScanMenuTip(id, scanId));
        }
        if (!forList) return;
        if (scan != null || scanId == SkeletonEntry) menu.AddSeparator();
        // Moving about the list: the row's group, what is in it, the others, every group (D-214).
        AddListLines(menu);
        menu.AddSeparator();
        menu.AddCheckItem("Show ignored scans", ListShowIgnored);
        menu.SetItemChecked(menu.GetItemIndex(ListShowIgnored), _showIgnored);
        Bones.Ui.Tips.Line(menu, ListShowIgnored, "List the scans you set aside with Ignore it, greyed, so that they can be put back");
        if (scan == null)
        {
            menu.AddItem("Colour codes…", ScanManageCodes);
            Bones.Ui.Tips.Line(menu, ScanManageCodes, "Make, rename, recolour or remove the colour codes you mark scans with");
        }
    }

    /// <summary>Open the menu for a scan (or, with no scan, the menu of the list itself) at a place on the screen; for the list, with the lines for the row it was opened on (its id), if any.</summary>
    private void OpenScanMenu(string scanId, Vector2 onScreen, bool forList, string rowId = "")
    {
        _menuScan = scanId;
        _menuScans = new List<string>();
        _menuRow = forList ? rowId : "";
        FillScanMenu(_scanMenu, _scanRating, _scanCodes, scanId, forList);
        if (!IsInsideTree() || _scanMenu.ItemCount == 0) return;
        _scanMenu.Position = new Vector2I((int)onScreen.X, (int)onScreen.Y);
        _scanMenu.ResetSize();
        _scanMenu.Popup();
    }

    /// <summary>Carry out one of the menus' choices. A choice about a scan is about the scan the menu was opened for.</summary>
    private void MenuChosen(int id)
    {
        Specimen? scan = ScanById(_menuScan);
        switch (id)
        {
            case >= ViewFirst and < ViewFirst + 40:
                ViewChosen(id);
                return;
            case >= DisplayFirst and <= DisplayLast:
                DisplayChosen(id);
                return;
            case >= BarFirst and <= BarLast:
                BarChosen(id);
                return;
            case GoNextBookmark: GoToNeighbourBookmark(forward: true); return;
            case GoPreviousBookmark: GoToNeighbourBookmark(forward: false); return;
            case GoNextScan: GoToNeighbourScan(forward: true); return;
            case GoPreviousScan: GoToNeighbourScan(forward: false); return;
            case GoFind:
                if (_specimenOnShow != null) SelectInList(_specimenOnShow.Id);
                return;
            case ListOpenAll or ListCloseAll or ListOpenRow or ListCloseRow or ListOpenWithin or ListCloseWithin or ListCloseOthers or ListShowOnShow or ListCloseParent:
                ListLineChosen(id);
                return;
            case ListShowIgnored: SetShowIgnored(!_showIgnored); return;
            case ScansImport: OpenImportWizard(); return;
            case ScansFolders: OpenModelFolders(); return;
            case ScansSources: OpenSources(); return;
            case ScanManageCodes: OpenColourCodes(); return;
        }
        // The menu for several scans chosen together (D-105).
        if (_menuScan.Length == 0 && _menuScans.Count > 1)
        {
            SeveralMenuChosen(id);
            return;
        }
        if (_menuScan == SkeletonEntry)
        {
            if (id == ScanShow)
            {
                ChooseAloneInList();
                if (RowWith(SkeletonEntry) is { } row) SelectListRowQuietly(row);
                ShowWholeSkeletonFromList();
            }
            return;
        }
        if (scan == null) return;
        switch (id)
        {
            case ScanShow: SelectInList(scan.Id); break;
            case ScanOpenInView: OpenIntoExistingView(scan.Id); break;
            case ScanSideBySide: OpenSideBySide(scan.Id); break;
            case ScanBookmark: SelectInList(scan.Id, () => AddBookmark()); break;
            case >= ScanRate and <= ScanRate + ScanMarks.MostStars: RateScan(scan.Id, id - ScanRate); break;
            case >= ScanCode when id - ScanCode < _menuCodes.Count:
                string code = _menuCodes[id - ScanCode];
                if (_marks.Assign(scan.Id, code, !_marks.Has(scan.Id, code))) MarksChanged();
                break;
            case ScanAssign: OpenAssignFor(scan); break;
            case ScanScale: SelectInList(scan.Id, OpenScaleWindow); break;
            case ScanAbout:
                if (_specimenOnShow?.Id == scan.Id) OpenAboutScan();
                else SelectInList(scan.Id, OpenAboutScan);
                break;
            case ScanTable:
                if (_specimenOnShow?.Id == scan.Id) OpenMeasurementTable();
                else SelectInList(scan.Id, OpenMeasurementTable);
                break;
            case ScanSources: OpenSources(); break;
            case ScanFile:
                if (ModelLibrary.OriginalOf(_library, scan.Id) is { Length: > 0 } file) OS.ShellShowInFileManager(file);
                break;
            case ScanIgnore: SetIgnored(scan.Id, !_marks.IsIgnored(scan.Id)); break;
            case ScanRemove: AskToRemoveScan(scan.Id); break;
        }
    }

    /// <summary>Rate a scan one to five stars, or take its rating away with 0.</summary>
    private bool RateScan(string scanId, int stars)
    {
        if (ScanById(scanId) == null || !_marks.Rate(scanId, stars)) return false;
        MarksChanged();
        return true;
    }

    /// <summary>Set a scan aside, or bring it back. One set aside leaves the lists unless ignored scans are on show; nothing of it is deleted.</summary>
    private bool SetIgnored(string scanId, bool ignored)
    {
        if (ScanById(scanId) == null || !_marks.Ignore(scanId, ignored)) return false;
        MarksChanged();
        return true;
    }

    private void SetShowIgnored(bool shown)
    {
        if (_showIgnored == shown) return;
        _showIgnored = shown;
        RefreshLists();
        SaveLayout();
    }

    private void OpenColourCodes()
    {
        if (_pack == null) return;
        List<(string, string)> sources = _pack.Specimens.GroupBy(SourceOf).OrderBy(g => g.Key, System.StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, SourceCountWords(g.ToList()))).ToList();
        _coloursWindow.Open(_marks, sources, _specimenOnShow?.Id ?? "", _specimenOnShow != null ? ScanListName(_specimenOnShow) : "");
    }

    /// <summary>What a source gave, counted: its scans, and its generic models by their own name, never among the scans.</summary>
    private static string SourceCountWords(IReadOnlyCollection<Specimen> from)
    {
        int generic = from.Count(s => s.Generic), scans = from.Count - generic;
        string scanWords = scans == 1 ? "1 scan" : $"{scans} scans", genericWords = generic == 1 ? "1 generic model" : $"{generic} generic models";
        return generic == 0 ? scanWords : scans == 0 ? genericWords : $"{scanWords}, {genericWords}";
    }

    // ---- Removing a scan, and deleting its original file for good ---------------------

    private ConfirmationDialog _removeScanDialog = null!, _deleteForGood = null!;
    private CheckBox _removeOriginal = null!;
    private string _removing = "";

    private void BuildManageWindows()
    {
        _scanMenu = NewMenu(this, "ScanMenu");
        _scanRating = NewMenu(_scanMenu);
        _scanCodes = NewMenu(_scanMenu);
        BuildViewerMenus();

        _coloursWindow = new ColourCodesWindow { Name = "ColourCodes" };
        AddChild(_coloursWindow);
        _coloursWindow.Changed += MarksChanged;

        _removeScanDialog = new ConfirmationDialog
        {
            Name = "RemoveScan", Unresizable = false, Title = "Remove this scan", OkButtonText = "Remove it", CancelButtonText = "Keep it",
            DialogAutowrap = true, MinSize = new Vector2I(560, 0),
        };
        _removeOriginal = new CheckBox
        {
            Text = "Also delete my original file from this computer, for good",
            TooltipText = Bones.Ui.Tips.Text("Also delete the scan's original file from this computer (only for your own scans that have one). You are asked once more before it goes"),
            FocusMode = Control.FocusModeEnum.None,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _removeOriginal.Toggled += also => _removeScanDialog.OkButtonText = also ? "Remove it and delete the file…" : "Remove it";
        _removeScanDialog.AddChild(_removeOriginal);
        _removeScanDialog.Confirmed += () =>
        {
            string id = _removing;
            List<string> many = _removingMany.ToList();
            if (!_removeOriginal.ButtonPressed || !_removeOriginal.Visible)
            {
                if (many.Count > 1) RemoveScans(many, deleteOriginal: false);
                else RemoveScan(id, deleteOriginal: false);
                return;
            }
            // Deleting a file for good is asked about once more, on its own, with the file named.
            List<string> files = many.Count > 1 ? OriginalsOf(many) : new List<string> { ModelLibrary.OriginalOf(_library, id) };
            _deleteForGood.DialogText = (files.Count == 1 ? "Delete this file for good?\n\n" : $"Delete these {files.Count} files for good?\n\n") + string.Join("\n", files)
                + (files.Count == 1 ? "\n\nIt does not go to the Recycle Bin and cannot be brought back. Nothing else in its folder is touched."
                    : "\n\nThey do not go to the Recycle Bin and cannot be brought back. Nothing else in their folders is touched.");
            _deleteForGood.PopupCentered();
        };
        AddChild(_removeScanDialog);

        _deleteForGood = new ConfirmationDialog
        {
            Name = "DeleteForGood", Unresizable = false, Title = "Delete the original file", OkButtonText = "Delete it for good", CancelButtonText = "Keep everything",
            DialogAutowrap = true, MinSize = new Vector2I(560, 0),
        };
        _deleteForGood.Confirmed += () =>
        {
            if (_removingMany.Count > 1) RemoveScans(_removingMany.ToList(), deleteOriginal: true);
            else RemoveScan(_removing, deleteOriginal: true);
        };
        AddChild(_deleteForGood);
    }

    /// <summary>What the person is asked before a scan is removed.</summary>
    private string RemoveScanQuestion(Specimen scan)
    {
        ContentPack pack = _pack!;
        string bone = pack.BoneById(scan.Bone) is { } known ? pack.BoneDisplayName(known) : "Unknown bone";
        if (pack.IsOwn(scan))
            return $"Remove your scan \"{OwnFile(scan)}\" ({bone}) from the app?\n\n"
                + "The copy made for display, its set-up, its features and what you marked on it are deleted. "
                + "Your original file stays where it is, untouched, and is not read in again, unless you tick the box below.";
        return $"Remove the scan \"{scan.Id}\" ({bone}) from the pack?\n\n"
            + "Its display file, its set-up and its features are deleted. The original download under downloads is kept, so it can be imported again.";
    }

    /// <summary>Ask whether to remove a scan; for one of the person's own, with the choice of deleting its original file for good.</summary>
    private void AskToRemoveScan(string scanId)
    {
        if (_pack == null || ScanById(scanId) is not { } scan || !MayRemove(scan)) return;
        _removing = scanId;
        _removingMany = new List<string>();
        _removeScanDialog.Title = "Remove this scan";
        string original = _pack.IsOwn(scan) ? ModelLibrary.OriginalOf(_library, scanId) : "";
        _removeScanDialog.DialogText = RemoveScanQuestion(scan);
        _removeOriginal.Visible = original.Length > 0;
        _removeOriginal.SetPressedNoSignal(false);
        _removeOriginal.TooltipText = Bones.Ui.Tips.Text(original.Length > 0 ? "Deletes " + original + ". You are asked once more before it goes" : "Also delete the scan's original file from this computer (only for your own scans that have one). You are asked once more before it goes");
        _removeOriginal.Text = original.Length > 0 ? "Also delete my original file from this computer, for good:\n" + original : "";
        _removeScanDialog.OkButtonText = "Remove it";
        if (!_embedAutomatically) return;   // Test runs answer the question themselves and do not need the window.
        _removeScanDialog.ResetSize();
        _removeScanDialog.PopupCentered();
    }

    /// <summary>The scan a removal is being asked about, and whether deleting its original file is offered.</summary>
    private (string Scan, bool OriginalOffered) RemoveQuestionNow => (_removing, _removeOriginal.Visible);

    /// <summary>
    /// Take a scan out of the app (one of the person's own) or out of the
    /// collection (when building it). Its display copy, set-up, features
    /// and marks go. The original file is left alone unless
    /// <paramref name="deleteOriginal"/> is set, which deletes it for good;
    /// that is only ever done for a file read from one of the person's
    /// model folders.
    /// </summary>
    private bool RemoveScan(string scanId, bool deleteOriginal)
    {
        if (_pack == null || ScanById(scanId) is not { } scan || !MayRemove(scan)) return false;
        if (_reading != null)
        {
            Notice("The model folders are being read. Remove the scan once that has finished.");
            return false;
        }
        bool own = _pack.IsOwn(scan), onShow = _specimenOnShow?.Id == scanId;
        string name = _pack.BoneById(scan.Bone) is { } bone ? _pack.BoneDisplayName(bone) : "Unknown bone";
        bool removed = RemoveOneScan(scan, deleteOriginal, out string deleted, out string problem);
        LoadPack(_packDirectory);

        string said = !removed ? "The scan could not be removed."
            : !own ? "The scan was removed from the pack."
            : deleted.Length > 0 ? "Your scan was removed from the app, and its original file was deleted for good."
            : deleteOriginal ? "Your scan was removed from the app. Its original file was not deleted: " + problem
            : "Your scan was removed from the app. Your original file was not touched.";
        _lastRemoval = said;
        if (onShow) ShowNothing($"{name}\n{said}");
        else if (_specimenOnShow != null && RowWith(SpecimenPrefix + _specimenOnShow.Id) == null && RowWith(_specimenOnShow.Bone) is { } row)
        {
            // The list was drawn again: the scan still on show stays chosen in it.
            _selectingInList = true;
            try { row.Select(0); }
            finally { _selectingInList = false; }
        }
        if (!removed || (deleteOriginal && deleted.Length == 0)) Notice(said);
        return removed;
    }

    /// <summary>
    /// Take one scan out (as <see cref="RemoveScan"/> does) without reading the
    /// pack again afterwards, so that several can be removed and the pack read
    /// once. The scan on show is put away first when it is this one.
    /// </summary>
    private bool RemoveOneScan(Specimen scan, bool deleteOriginal, out string deleted, out string problem)
    {
        ContentPack pack = _pack!;
        string scanId = scan.Id;
        bool own = pack.IsOwn(scan), onShow = _specimenOnShow?.Id == scanId;
        string name = pack.BoneById(scan.Bone) is { } bone ? pack.BoneDisplayName(bone) : "Unknown bone", directory = pack.DirectoryOf(scan);
        // The scan is put away first, so that none of its files is still in use when they are deleted.
        string scanFile = ScanFileOf(pack, scan);
        if (onShow) ShowNothing(name);
        _scanCache.Drop(scanFile);
        bool removed;
        try
        {
            removed = SpecimenStore.Remove(directory, scanId);
        }
        catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
        {
            // The record has gone but a file could not be deleted: say so, and show the pack as it now is.
            GD.PrintErr($"Removing '{scanId}': {e.Message}");
            removed = true;
        }

        deleted = "";
        problem = "";
        if (removed)
        {
            if (own && deleteOriginal)
            {
                deleted = ModelLibrary.DeleteOriginal(_library, scanId, out problem);
                // A file that could not be deleted is at least not read straight back in.
                if (deleted.Length == 0) ModelLibrary.MarkRemoved(_library, scanId);
                SaveLibrary();
            }
            // A scan that came from a model folder is remembered as removed, so that its file is not read straight back in.
            else if (ModelLibrary.MarkRemoved(_library, scanId)) SaveLibrary();
            if (_marks.Forget(scanId)) SaveMarks();
            _scaleWarningHidden.Remove(scanId);
        }
        return removed;
    }

    /// <summary>What was said after the last removal.</summary>
    private string _lastRemoval = "";

    // ---- Groups the app keeps by itself, in the bookmarks ---------------------------------

    private IReadOnlyList<AutoGroup> AutoGroupsNow()
    {
        if (_pack == null) return System.Array.Empty<AutoGroup>();
        ContentPack pack = _pack;
        AutoRow Row(string scanId)
        {
            Specimen scan = pack.Specimens.First(s => s.Id == scanId);
            string tip = ScanListName(scan) + "\n" + scan.Provenance.Source + (MarksTip(scan) is { Length: > 0 } marks ? "\n" + marks : "");
            return new AutoRow(scanId, ScanListName(scan), tip, MarksOf(scan).Select(m => m.Colour).ToList(), _marks.RatingOf(scanId), _marks.IsIgnored(scanId));
        }
        return ScanGroups.Of(pack, _marks, SourceOf, ToVerify, _showIgnored)
            .Select(g => new AutoGroup(g.Id, g.Name, g.Colour, g.Tip, g.Scans.Select(Row).ToList(),
                g.Id.StartsWith(ScanGroups.StarsPrefix) ? Swatches.Stars(int.Parse(g.Id[ScanGroups.StarsPrefix.Length..])) : null))
            .ToList();
    }

    // ---- The parts of the window that can be shown or hidden (the bar's Display, the layout kept) --

    private const int ViewFirst = 1, ViewCamera = 30, ViewDefaults = 31, ViewRulerOptions = 32;
    private const int GoNextBookmark = 50, GoPreviousBookmark = 51, GoNextScan = 52, GoPreviousScan = 53, GoFind = 54;
    private const int ScansImport = 70, ScansFolders = 71, ScansSources = 72;


    /// <summary>One part of the window that can be shown or hidden, or collapsed and expanded: kept with the layout and put back with the window.</summary>
    private sealed record ViewPart(string Name, string Tip, System.Func<bool> Shown, System.Action<bool> Set, bool StartsShown = true, bool Divides = false);

    private List<ViewPart> _viewParts = new();

    private void BuildViewParts()
    {
        _viewParts = new List<ViewPart>
        {
            new("Skeleton", "The Skeleton panel on the left edge: every bone and tooth by region. One panel at a time: showing it puts the bookmarks away. The rail at the left edge and Alt+1 do the same",
                () => SkeletonShown, shown => SetLeftShown(LeftSkeleton, shown)),
            new("View and measurements", "The panel on the right edge: what is on now, how the scan is drawn, turning, its measurements, points and notes, about the scan and its set-up. Alt+3 does the same",
                () => !_rightDock.Collapsed, shown => _rightDock.Collapsed = !shown),
            new("Bookmarks", "The Bookmarks panel on the left edge, in place of the Skeleton: the views you kept, and the groups made for you. The rail at the left edge and Alt+2 do the same",
                () => BookmarksShown, shown => SetLeftShown(LeftBookmarks, shown), StartsShown: false),
            new("Study", "The Study panel on the left edge, in place of the Skeleton: questions on the scans, your saved sessions and your results. The rail at the left edge and Alt+4 do the same",
                () => StudyShown, shown => SetLeftShown(LeftStudy, shown), StartsShown: false),
            new("Groups made for you", "The groups the app keeps by itself under your bookmarks: scans by source, by rating, by colour code, and those whose bone is still to be settled",
                () => _bookmarksPanel.ShowAutoGroups, shown => _bookmarksPanel.ShowAutoGroups = shown),
            new("Bookmark pictures", "The small picture beside each bookmark", () => _bookmarksPanel.ShowPictures, shown => _bookmarksPanel.ShowPictures = shown),
            new("Ignored scans", "List the scans you set aside as ignored, dimmed, so that they can be looked at or brought back",
                () => _showIgnored, SetShowIgnored, StartsShown: false),
            new("Details under the scan's name", "Kind of specimen, source, side and anything awaiting review, under the name of the scan on show",
                () => _detailsShown, SetDetailsShown, Divides: true),
            new("Light", "The light ball beside the gyro ball, with what makes the light brighter and dimmer under it. The light stays as it is set while they are collapsed",
                () => !_lightFold.Folded, shown => _lightFold.Folded = !shown),
            new("Help", "The lines of help under the model view", () => !_helpFold.Folded, shown => _helpFold.Folded = !shown),
            new("Explanations", "The explanatory text in the right edge's parts", () => _modelPanel.ExplanationsShown, shown => _modelPanel.ExplanationsShown = shown),
            new("Rulers", "Rulers along the top and left of the model view", () => _rulerSettings.Rulers, shown => { _rulerSettings.Rulers = shown; FillRulerOptions(); },
                StartsShown: false, Divides: true),
            new("Grid", "A grid behind the model, at the rulers' marks", () => _rulerSettings.Grid, shown => { _rulerSettings.Grid = shown; FillRulerOptions(); }, StartsShown: false),
        };
    }

    /// <summary>Fill the menus once the whole window is built; each is filled again whenever it is opened.</summary>
    private void FillMenus()
    {
        _bar.FillAll();
    }

    private void ViewChosen(int id)
    {
        if (id == ViewCamera) _rig.ResetView();
        else if (id == ViewDefaults) ResetViewToDefaults();
        else if (id == ViewRulerOptions) OpenRulerOptions();
        else if (id - ViewFirst < _viewParts.Count) SetViewPart(id - ViewFirst, !_viewParts[id - ViewFirst].Shown());
        RefreshViewTicks();
    }

    /// <summary>Bring the ticks of an open menu in step with the window (a panel shown or hidden by a key or the rail while it is open).</summary>
    private void RefreshViewTicks()
    {
        if (_bar != null && _bar.IsOpen) _bar.Refill();
    }

    /// <summary>Show or hide one part of the window, as its line in the View menu does.</summary>
    private void SetViewPart(int part, bool shown)
    {
        if (_viewParts[part].Shown() == shown) return;
        _viewParts[part].Set(shown);
        SaveLayout();
    }

    private int ViewPartNamed(string name) => _viewParts.FindIndex(p => p.Name == name);

    /// <summary>
    /// Put the window back as it is at the very start: every part shown
    /// or hidden as it starts, the sections at their first widths, the
    /// rulers' settings, the light and the camera. What the person has
    /// made (scans, bookmarks, colours, ratings) is not touched; neither
    /// is the unit of length they chose.
    /// </summary>
    private void ResetViewToDefaults()
    {
        // The table gives the right edge back first, so that its width and the left panel are put back from where they were.
        if (_tableWindow != null) CloseTable();
        _layoutLoading = true;
        _leftDock.Width = DefaultLeftWidth;
        _rightDock.Width = DefaultRightWidth;
        _rulerSettings.Reset();
        _bookmarksPanel.OpenAutoGroups = "";
        _listOpen.Clear();
        foreach (ViewPart part in _viewParts)
            if (part.Shown() != part.StartsShown) part.Set(part.StartsShown);
        StartLeftAsStarted();
        PutRightPartsBack();
        SetLight(DefaultLight);
        SetLightLevel(1f);
        ResetDisplay();
        SetBallsShown(true);
        _layoutLoading = false;
        FillRulerOptions();
        ListAsStarted();
        _rig.ResetView();
        SaveLayout();
    }

    /// <summary>The groups of the list go back to how they stand at the start: the list is drawn afresh, with the scan on show chosen in it.</summary>
    private void ListAsStarted()
    {
        _tree.Clear();
        RefreshLists();
        if (_specimenOnShow != null && (RowWith(SpecimenPrefix + _specimenOnShow.Id) ?? RowWith(_specimenOnShow.Bone)) is { } row)
        {
            for (TreeItem? parent = row.GetParent(); parent != null; parent = parent.GetParent()) parent.Collapsed = false;
            _selectingInList = true;
            try { row.Select(0); }
            finally { _selectingInList = false; }
        }
    }

    private const float DefaultLeftWidth = 380f, DefaultRightWidth = 400f;
}
