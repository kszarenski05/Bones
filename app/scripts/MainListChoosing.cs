// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Library;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Several scans chosen at once in the Skeleton panel's bone list (D-105,
/// agreed 2026-11-29; built after Stage 10 as agreed, D-281). A
/// plain click still shows a scan and chooses it alone. Ctrl+click adds a
/// scan's row (or a bone's row that has a scan) to what is chosen, or takes
/// it out, without showing anything; Shift+click chooses every such row from
/// the last one clicked to this one, as the list shows them (Ctrl+Shift adds
/// them to what is chosen); Escape lets several go. The rows chosen beside
/// the list's own chosen row are tinted as it is. A right-click on a row
/// among those chosen opens the menu for all of them (rating, colour codes,
/// ignoring, removing); on any other row, the menu for that row alone, as
/// before. Keys 1 to 5 and 0 rate them all, Delete removes them (asked
/// once). Show it, Assign, Units and scale and the rest stay for one scan.
/// </summary>
public partial class Main
{
    /// <summary>The rows chosen together, by the list's ids, in the order shown; empty while one row (the list's own) is chosen in the plain way.</summary>
    private readonly List<string> _listChosen = new();
    /// <summary>The last row clicked: where Shift+click's range starts.</summary>
    private string _listAnchor = "";
    /// <summary>The list's own chosen row is being moved by the list's drawing or by choosing several, not by the person choosing one: those chosen together stay.</summary>
    private bool _keepListChoice;
    /// <summary>The scans the menu now open is for, when it was opened on several chosen together (and <see cref="_menuScan"/> is empty).</summary>
    private List<string> _menuScans = new();

    /// <summary>A row of the list that can be chosen with others: one that stands for a scan (a scan's row, or a bone's row with a scan listed); not the whole skeleton, a heading or a bone with no scan.</summary>
    private bool ChoosableRow(string rowId) => rowId.Length > 0 && rowId != SkeletonEntry && ScanOfRow(rowId) != null;

    /// <summary>The list's own chosen row, by its id; empty when none.</summary>
    private string ListSelectedRow() => _tree?.GetSelected()?.GetMetadata(0).AsString() ?? "";

    /// <summary>The rows chosen now: those chosen together, or the list's own chosen row when it stands for a scan.</summary>
    private List<string> ListChosenRows()
    {
        if (_listChosen.Count > 0) return _listChosen.ToList();
        string selected = ListSelectedRow();
        return ChoosableRow(selected) ? new List<string> { selected } : new List<string>();
    }

    /// <summary>The scans chosen now, each once, in the order of the list.</summary>
    private List<string> ListChosenScans() => ListChosenRows().Select(r => ScanOfRow(r)?.Id ?? "").Where(id => id.Length > 0).Distinct().ToList();

    /// <summary>Several scans are chosen together.</summary>
    private bool SeveralChosen => ListChosenScans().Count > 1;

    /// <summary>Every row of the list in its order, inside closed groups too.</summary>
    private List<string> RowsInListOrder()
    {
        List<string> rows = new();
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                rows.Add(item.GetMetadata(0).AsString());
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        return rows;
    }

    /// <summary>The rows the list shows now, from the top: those inside a closed group are not shown.</summary>
    private List<string> ShownRowsInOrder()
    {
        List<string> rows = new();
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                rows.Add(item.GetMetadata(0).AsString());
                if (!item.Collapsed) Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
        return rows;
    }

    /// <summary>Let several chosen together go: the list's own chosen row stays as it is.</summary>
    private void ChooseAloneInList()
    {
        if (_listChosen.Count == 0) return;
        _listChosen.Clear();
        PaintListChoice();
    }

    /// <summary>Tint the rows chosen together that are not the list's own chosen row (which the list draws itself), and clear the tint from every other row.</summary>
    private void PaintListChoice()
    {
        if (_tree == null) return;
        TreeItem? selected = _tree.GetSelected();
        HashSet<string> chosen = new(_listChosen);
        void Walk(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                bool tinted = item != selected && chosen.Contains(item.GetMetadata(0).AsString());
                for (int column = 0; column < 2; column++)
                {
                    if (tinted) item.SetCustomBgColor(column, Bones.Ui.Look.Selected);
                    else item.ClearCustomBgColor(column);
                }
                Walk(item.GetFirstChild());
            }
        }
        Walk(_tree.GetRoot()?.GetFirstChild());
    }

    /// <summary>The list was drawn again: those chosen together keep their rows, in the list's order; those gone (removed, set aside) drop out.</summary>
    private void KeepListChoice(List<string> chosenBefore)
    {
        _listChosen.Clear();
        _listChosen.AddRange(chosenBefore);
        if (_listChosen.Count > 0)
        {
            List<string> kept = ScanChoosing.StillThere(_listChosen, RowsInListOrder(), ChoosableRow);
            _listChosen.Clear();
            _listChosen.AddRange(kept);
        }
        PaintListChoice();
    }

    /// <summary>The list's own chosen row has moved (a click, a key, the app following a bookmark).</summary>
    private void ListSelectionMoved(string rowId, bool byThePerson)
    {
        // Onto a scan or a bone, chosen alone; onto a heading (to open or close it, or walking with the keys), those chosen together stay chosen.
        if (!_keepListChoice && (byThePerson ? ChoosableRow(rowId) || rowId == SkeletonEntry : rowId.Length > 0))
        {
            _listChosen.Clear();
            if (byThePerson) _listAnchor = rowId;
        }
        PaintListChoice();
    }

    /// <summary>Choose the list's own row quietly: nothing is shown for it.</summary>
    private void SelectListRowQuietly(TreeItem row, bool keepChoice = false)
    {
        _selectingInList = true;
        _keepListChoice = keepChoice;
        try { row.Select(0); }
        finally
        {
            _selectingInList = false;
            _keepListChoice = false;
        }
    }

    /// <summary>
    /// A click with Ctrl or Shift on a row that is no heading: Ctrl adds the
    /// row to what is chosen or takes it out; Shift chooses the rows from the
    /// last one clicked to this one (with Ctrl as well, adds them). Nothing is
    /// shown. Returns whether anything changed.
    /// </summary>
    private bool ChooseInList(string rowId, bool control, bool shift)
    {
        if (_tree == null || RowWith(rowId) is not { } row) return false;
        string selected = ListSelectedRow();
        List<string> before = ListChosenRows();
        List<string> after;
        if (shift)
        {
            string from = _listAnchor.Length > 0 && RowWith(_listAnchor) != null ? _listAnchor : selected;
            List<string> range = ScanChoosing.Range(ShownRowsInOrder(), from, rowId, ChoosableRow);
            after = control ? before.Concat(range).Distinct().ToList() : range;
            if (_listAnchor.Length == 0 || RowWith(_listAnchor) == null) _listAnchor = from.Length > 0 ? from : rowId;
        }
        else
        {
            if (!ChoosableRow(rowId)) return false;
            after = ScanChoosing.Toggled(before, rowId);
            _listAnchor = rowId;
        }
        after = ScanChoosing.StillThere(after, RowsInListOrder(), ChoosableRow);
        _listChosen.Clear();
        _listChosen.AddRange(after);
        // The list's own chosen row no longer among them is let go (the scan on show stays on show); with none of its own, the row clicked takes its place when chosen.
        _keepListChoice = true;
        try
        {
            if (selected.Length > 0 && ChoosableRow(selected) && !_listChosen.Contains(selected)) _tree.GetSelected()?.Deselect(0);
        }
        finally { _keepListChoice = false; }
        if (_tree.GetSelected() == null && _listChosen.Contains(rowId)) SelectListRowQuietly(row, keepChoice: true);
        PaintListChoice();
        return !before.SequenceEqual(ListChosenRows());
    }

    /// <summary>A right-click on a row of the list: the menu for every scan chosen when the row is among them, for that row alone otherwise.</summary>
    private void OpenListMenu(string rowId, Vector2 onScreen)
    {
        if (rowId == SkeletonEntry)
        {
            OpenScanMenu(SkeletonEntry, onScreen, forList: true, rowId: rowId);
            return;
        }
        string clicked = ScanOfRow(rowId)?.Id ?? "";
        List<string> actsOn = ScanChoosing.MenuActsOn(ListChosenScans(), clicked);
        if (actsOn.Count > 1) OpenSeveralMenu(actsOn, onScreen, rowId);
        else OpenScanMenu(clicked, onScreen, forList: true, rowId: rowId);
    }

    // ---- The menu for several scans -------------------------------------------------------

    private const int SeveralIgnore = 131, SeveralStopIgnoring = 132;

    /// <summary>What the menu for several scans offers: each line's number, its words, and whether it can be picked (the rating's and codes' own lines are their sub-menus').</summary>
    private List<(int Id, string Text, bool Available)> SeveralMenuNow(IReadOnlyList<string> scanIds)
    {
        List<(int, string, bool)> items = new();
        List<Specimen> scans = scanIds.Select(ScanById).OfType<Specimen>().ToList();
        if (_pack == null || scans.Count < 2) return items;
        List<string> ids = scans.Select(s => s.Id).ToList();
        int shared = _marks.RatingOfAll(ids), ignored = _marks.HowManyIgnored(ids);
        items.Add((ScanRating, shared > 0 ? $"Rating  ({shared} of 5, all)" : shared < 0 ? "Rating  (they differ)" : "Rating", true));
        items.Add((ScanCodes, "Colour codes", true));
        if (ignored < ids.Count) items.Add((SeveralIgnore, ignored == 0 ? $"Ignore them  ({ids.Count})" : $"Ignore them  ({ids.Count - ignored} more)", true));
        if (ignored > 0) items.Add((SeveralStopIgnoring, ignored == ids.Count ? $"Stop ignoring them  ({ids.Count})" : $"Stop ignoring them  ({ignored} of {ids.Count})", true));
        bool mayAll = scans.All(MayRemove);
        items.Add((ScanRemove, mayAll ? $"Remove {ScanChoosing.HowMany(ids.Count)}…" : $"Remove {ScanChoosing.HowMany(ids.Count)}…  (your own scans only)", mayAll));
        return items;
    }

    private string SeveralMenuTip(int id, IReadOnlyList<string> scanIds)
    {
        List<Specimen> scans = scanIds.Select(ScanById).OfType<Specimen>().ToList();
        int own = scans.Count(s => _pack != null && _pack.IsOwn(s));
        return id switch
        {
            ScanHeader => "The scans chosen in the bone list (Ctrl+click adds or takes out one, Shift+click chooses the rows between): this menu acts on all of them. "
                + "Show it, Assign, Units and scale and the rest are for one scan: a plain click chooses one alone. Escape lets them go",
            ScanRating => "Rate all of them alike, from 1 to 5 stars, or take their ratings away. With them chosen, keys 1 to 5 and 0 do the same",
            ScanCodes => "Put one of your colour codes on all of them, or take it off: a code that every one carries is taken off them all, otherwise it is put on those that lack it",
            SeveralIgnore => "Set them aside: off the list, nothing deleted. Show ignored scans lists them again",
            SeveralStopIgnoring => "Put them back in the list",
            ScanRemove => scans.All(MayRemove)
                ? $"Remove them from the app; you are asked once, with how many{(own > 0 ? ", and whether to delete your original files too" : "")}"
                : "Only your own scans can be removed (any scan, while building content): some of those chosen are the collection's",
            _ => "",
        };
    }

    private void FillSeveralMenu(PopupMenu menu, PopupMenu rating, PopupMenu codes, IReadOnlyList<string> scanIds)
    {
        menu.Clear(false);
        List<string> ids = scanIds.Where(id => ScanById(id) != null).ToList();
        menu.AddItem($"{ScanChoosing.HowMany(ids.Count)} chosen", ScanHeader);
        menu.SetItemDisabled(0, true);
        Bones.Ui.Tips.Line(menu, ScanHeader, SeveralMenuTip(ScanHeader, ids));
        menu.AddSeparator();
        foreach ((int id, string text, bool available) in SeveralMenuNow(ids))
        {
            if (id is SeveralIgnore || (id is SeveralStopIgnoring && menu.GetItemIndex(SeveralIgnore) < 0)) menu.AddSeparator();
            switch (id)
            {
                case ScanRating:
                    rating.Clear(false);
                    int shared = _marks.RatingOfAll(ids);
                    rating.AddRadioCheckItem("No rating", ScanRate);
                    rating.SetItemChecked(0, shared == 0);
                    Bones.Ui.Tips.Line(rating, ScanRate, "Take the rating away from all of them (0, with them chosen in the list)");
                    for (int stars = 1; stars <= ScanMarks.MostStars; stars++)
                    {
                        rating.AddIconRadioCheckItem(Swatches.Stars(stars, withEmpty: true)!, stars == 1 ? "1 star" : $"{stars} stars", ScanRate + stars);
                        rating.SetItemChecked(stars, shared == stars);
                        Bones.Ui.Tips.Line(rating, ScanRate + stars, $"Rate all of them {stars} of 5 ({stars}, with them chosen in the list)");
                    }
                    menu.AddSubmenuNodeItem(text, rating, id);
                    break;
                case ScanCodes:
                    codes.Clear(false);
                    _menuCodes.Clear();
                    foreach (ColourCode code in _marks.Codes)
                    {
                        int have = _marks.HowManyHave(ids, code.Id);
                        codes.AddIconCheckItem(Swatches.Square(code.Colour), have > 0 && have < ids.Count ? $"{code.Name}  ({have} of {ids.Count})" : code.Name, ScanCode + _menuCodes.Count);
                        codes.SetItemChecked(_menuCodes.Count, have == ids.Count);
                        Bones.Ui.Tips.Line(codes, ScanCode + _menuCodes.Count, have == ids.Count
                            ? $"Take your colour code \"{code.Name}\" off all of them"
                            : $"Put your colour code \"{code.Name}\" on all of them{(have > 0 ? $" ({have} of {ids.Count} have it)" : "")}");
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
            Bones.Ui.Tips.Line(menu, id, SeveralMenuTip(id, ids));
        }
        // Moving about the list, as on any row's right-click (D-214).
        menu.AddSeparator();
        AddListLines(menu);
        menu.AddSeparator();
        menu.AddCheckItem("Show ignored scans", ListShowIgnored);
        menu.SetItemChecked(menu.GetItemIndex(ListShowIgnored), _showIgnored);
        Bones.Ui.Tips.Line(menu, ListShowIgnored, "List the scans you set aside with Ignore it, greyed, so that they can be put back");
    }

    /// <summary>Open the menu for several scans chosen together, at a place on the screen, with the list's lines for the row it was opened on.</summary>
    private void OpenSeveralMenu(List<string> scanIds, Vector2 onScreen, string rowId)
    {
        _menuScan = "";
        _menuScans = scanIds.ToList();
        _menuRow = rowId;
        FillSeveralMenu(_scanMenu, _scanRating, _scanCodes, _menuScans);
        if (!IsInsideTree() || _scanMenu.ItemCount == 0) return;
        _scanMenu.Position = new Vector2I((int)onScreen.X, (int)onScreen.Y);
        _scanMenu.ResetSize();
        _scanMenu.Popup();
    }

    /// <summary>A line of the menu for several scans chosen. True when it was one of its own.</summary>
    private bool SeveralMenuChosen(int id)
    {
        List<string> ids = _menuScans.Where(s => ScanById(s) != null).ToList();
        if (ids.Count < 2) return false;
        switch (id)
        {
            case >= ScanRate and <= ScanRate + ScanMarks.MostStars:
                RateScans(ids, id - ScanRate);
                return true;
            case >= ScanCode when id - ScanCode < _menuCodes.Count:
                string code = _menuCodes[id - ScanCode];
                if (_marks.AssignAll(ids, code, _marks.PutOnAll(ids, code)) > 0) MarksChanged();
                return true;
            case SeveralIgnore:
                if (_marks.IgnoreAll(ids, true) > 0) MarksChanged();
                return true;
            case SeveralStopIgnoring:
                if (_marks.IgnoreAll(ids, false) > 0) MarksChanged();
                return true;
            case ScanRemove:
                AskToRemoveScans(ids);
                return true;
        }
        return false;
    }

    /// <summary>Rate several scans alike, or take their ratings away with 0.</summary>
    private bool RateScans(IReadOnlyList<string> scanIds, int stars)
    {
        if (_marks.RateAll(scanIds.Where(id => ScanById(id) != null), stars) == 0) return false;
        MarksChanged();
        return true;
    }

    // ---- Removing several -------------------------------------------------------------------

    /// <summary>The scans a removal of several is being asked about; empty when one (or none) is.</summary>
    private List<string> _removingMany = new();

    /// <summary>What the person is asked before several scans are removed.</summary>
    private string RemoveScansQuestion(IReadOnlyList<Specimen> scans)
    {
        ContentPack pack = _pack!;
        int own = scans.Count(pack.IsOwn), shown = System.Math.Min(scans.Count, 8);
        string Line(Specimen scan)
        {
            string bone = pack.BoneById(scan.Bone) is { } known ? pack.BoneDisplayName(known) : "Unknown bone";
            return pack.IsOwn(scan) ? $"  •  your scan \"{OwnFile(scan)}\" ({bone})" : $"  •  \"{scan.Id}\" ({bone}), of the pack";
        }
        string list = string.Join("\n", scans.Take(shown).Select(Line)) + (scans.Count > shown ? $"\n  …and {scans.Count - shown} more" : "");
        string what = own == scans.Count
            ? "For each, the copy made for display, its set-up, its features and what you marked on it are deleted. Your original files stay where they are, untouched, and are not read in again, unless you tick the box below."
            : own == 0
            ? "For each, its display file, its set-up and its features are deleted. The original downloads under downloads are kept, so they can be imported again."
            : "For each, the copy made for display, its set-up, its features and what was marked on it are deleted. Your original files stay where they are unless you tick the box below; the pack's scans keep their downloads under downloads.";
        return $"Remove these {ScanChoosing.HowMany(scans.Count)}?\n\n{list}\n\n{what}";
    }

    /// <summary>Ask once whether to remove several scans, saying how many; for the person's own, with the choice of deleting their original files for good.</summary>
    private void AskToRemoveScans(IReadOnlyList<string> scanIds)
    {
        if (_pack == null) return;
        List<Specimen> scans = scanIds.Select(ScanById).OfType<Specimen>().Distinct().ToList();
        if (scans.Count == 0 || !scans.All(MayRemove)) return;
        if (scans.Count == 1)
        {
            AskToRemoveScan(scans[0].Id);
            return;
        }
        _removing = scans[0].Id;
        _removingMany = scans.Select(s => s.Id).ToList();
        List<string> originals = OriginalsOf(_removingMany);
        _removeScanDialog.Title = $"Remove {ScanChoosing.HowMany(scans.Count)}";
        _removeScanDialog.DialogText = RemoveScansQuestion(scans);
        _removeOriginal.Visible = originals.Count > 0;
        _removeOriginal.SetPressedNoSignal(false);
        _removeOriginal.Text = originals.Count == 0 ? ""
            : originals.Count == 1 ? "Also delete my original file from this computer, for good:\n" + originals[0]
            : $"Also delete my {originals.Count} original files from this computer, for good";
        _removeOriginal.TooltipText = Bones.Ui.Tips.Text(originals.Count > 0
            ? "Deletes " + string.Join(", ", originals) + ". You are asked once more, with the files named, before they go"
            : "Also delete the scans' original files from this computer (only for your own scans that have one). You are asked once more before they go");
        _removeScanDialog.OkButtonText = $"Remove {ScanChoosing.HowMany(scans.Count)}";
        if (!_embedAutomatically) return;   // Test runs answer the question themselves and do not need the window.
        _removeScanDialog.ResetSize();
        _removeScanDialog.PopupCentered();
    }

    /// <summary>The original files of the person's own scans among these that have one, as they would be deleted.</summary>
    private List<string> OriginalsOf(IEnumerable<string> scanIds) =>
        scanIds.Where(id => _pack != null && ScanById(id) is { } scan && _pack.IsOwn(scan))
            .Select(id => ModelLibrary.OriginalOf(_library, id)).Where(f => f.Length > 0).ToList();

    /// <summary>The scans a removal of several is being asked about, and how many original files it offers to delete.</summary>
    private (int Scans, int Originals) RemoveManyQuestionNow => (_removingMany.Count, _removeOriginal.Visible ? OriginalsOf(_removingMany).Count : 0);

    /// <summary>
    /// Take several scans out at once: each as <see cref="RemoveScan"/> takes
    /// one, the pack read again once at the end. Returns how many went.
    /// </summary>
    private int RemoveScans(IReadOnlyList<string> scanIds, bool deleteOriginal)
    {
        if (_pack == null) return 0;
        List<Specimen> scans = scanIds.Select(ScanById).OfType<Specimen>().Distinct().ToList();
        if (scans.Count == 0 || !scans.All(MayRemove)) return 0;
        if (_reading != null)
        {
            Notice("The model folders are being read. Remove the scans once that has finished.");
            return 0;
        }
        bool onShowGoes = _specimenOnShow != null && scans.Any(s => s.Id == _specimenOnShow.Id);
        int removed = 0, deleted = 0, notDeleted = 0, own = 0;
        List<string> problems = new();
        foreach (Specimen scan in scans)
        {
            bool isOwn = _pack.IsOwn(scan);
            if (!RemoveOneScan(scan, deleteOriginal, out string deletedFile, out string problem)) continue;
            removed++;
            if (isOwn) own++;
            if (isOwn && deleteOriginal)
            {
                if (deletedFile.Length > 0) deleted++;
                else if (problem.Length > 0)
                {
                    notDeleted++;
                    problems.Add(problem);
                }
            }
        }
        _removingMany = new List<string>();
        LoadPack(_packDirectory);

        string said = removed == 0 ? "The scans could not be removed."
            : $"{ScanChoosing.HowMany(removed)} {(removed == 1 ? "was" : "were")} removed"
              + (removed < scans.Count ? $" ({scans.Count - removed} could not be)" : "") + "."
              + (own == 0 ? ""
                : deleted > 0 ? $" {(deleted == 1 ? "1 original file was" : $"{deleted} original files were")} deleted for good." + (notDeleted > 0 ? $" {notDeleted} could not be: " + string.Join("; ", problems) : "")
                : deleteOriginal && notDeleted > 0 ? " Your original files were not deleted: " + string.Join("; ", problems)
                : " Your original files were not touched.");
        _lastRemoval = said;
        if (onShowGoes) ShowNothing(said);
        else if (_specimenOnShow != null && RowWith(SpecimenPrefix + _specimenOnShow.Id) == null && RowWith(_specimenOnShow.Bone) is { } row)
            SelectListRowQuietly(row);
        if (removed < scans.Count || (deleteOriginal && notDeleted > 0)) Notice(said);
        return removed;
    }
}
