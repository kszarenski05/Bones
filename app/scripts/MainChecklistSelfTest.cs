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
/// Self-test of the landmark checklist (L-05, Stage 5): the part and its
/// look, its lines against the core's, the filters, Mark next going from
/// one landmark to the next (Skip, a mark made, Not on this scan, Cancel, a
/// cancel from the Mark menu), the rows' menu (Put it back to mark, Give a
/// mark its name), the ⋯ menu, the Mark menu's line, the Skeleton panel's
/// count, and taking a change back. Run in the model part on the made-up
/// ball filed as the sternum; what it adds is taken away at the end.
/// </summary>
public partial class Main
{
    private async Task ChecklistSelfTest(System.Action<string, bool> Check)
    {
        if (_subject == null || _pack == null || _modelPanel.Model is not { } model) return;
        _rightDock.Collapsed = false;
        _checklistPart.Open = true;
        ScrollContainer partsScroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        RefreshChecklist();
        await Frames(2);
        partsScroll.EnsureControlVisible(_checklistPart);
        await Frames(2);
        List<string> annotationsBefore = _modelPanel.AllAnnotations().Select(a => a.Id).ToList();

        // ---- The part (S2-checklist).
        List<string> order = RightPartsInOrder();
        Check($"checklist: a part of the right edge after Measurements, open as the app first starts, NEW beside its name, its counts after it and its menu (⋯) at the end ({string.Join(",", order)}; \"{_checklistPart.Quiet}\")",
            order.IndexOf("checklist") == order.IndexOf("measurements") + 1 && RightPartsOpenAtStart.Contains("checklist") && _checklistPart.Title == "Landmark checklist"
            && _checklistPart.Heading.GetParent().FindChild("New", false, false) is Label { Text: "NEW" } tag && tag.GetIndex() == _checklistPart.Heading.GetIndex() + 1
            && _checklistMenuButton.Text == "⋯" && _checklistMenuButton.TooltipText.Length > 0 && _checklistPart.Quiet == LandmarkChecklist.Summary(_checklistLines)
            && _checklistMenuButton.GetIndex() == _checklistMenuButton.GetParent().GetChildCount() - 1);
        List<ChecklistLine> expected = LandmarkChecklist.Lines(_pack, model.Bone, _modelPanel.AllAnnotations(), _modelPanel.NotOnScan);
        List<Control> rows = _checklistRows.GetChildren().OfType<Control>().Where(c => !c.IsQueuedForDeletion()).ToList();
        ChecklistLine? first = LandmarkChecklist.NextToDo(expected);
        Check($"checklist: its lines are the bone's listed landmarks in order, as the core works them out ({expected.Count} for the {_pack.BoneName(model.Bone).ToLowerInvariant()}), one row each, Mark next on the first still to do; a bar of how many are marked; the counts at its foot (\"{_checklistFooter.Text}\")",
            expected.Count > 0 && _checklistLines.Select(l => (l.Landmark.Id, l.State)).SequenceEqual(expected.Select(l => (l.Landmark.Id, l.State)))
            && rows.Count == expected.Count && rows.All(r => r.TooltipText.Length > 0)
            && first != null && rows.FirstOrDefault(r => r.Name == RowNameOf(first.Landmark.Id))?.FindChild("MarkNext", true, false) is Button { Text: "Mark next" } nextButton && nextButton.TooltipText.Length > 0
            && rows.Count(r => r.FindChild("MarkNext", true, false) != null) == 1
            && _checklistFooter.Text.StartsWith($"{_pack.BoneName(model.Bone)}, every scan: ") && _checklistFooter.Text.Contains(" · " + _pack.GroupName(_checklistRegion) + ": ")
            && Mathf.IsEqualApprox((float)_checklistBar.Value, expected.Count(l => l.State == LandmarkState.Marked) / (float)expected.Count));
        await Snapshot("checklist-1-part");

        // ---- Mark next: a painted area skipped, an area marked, one not on this scan, then Cancel.
        Button? markNext = _checklistRows.FindChild("MarkNext", true, false) as Button;
        markNext?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        Landmark firstLandmark = first!.Landmark;
        Rect2 viewRect = _viewArea.GetGlobalRect();
        bool bannerUp = _markingBanner is { Visible: true, TopLevel: true } && _markingName.Text == "Marking: " + firstLandmark.En && _markingHow.Text.Contains("the magnifier is on") && _loupeOn
            && (DisplayServer.GetName() == "headless" || viewRect.Encloses(_markingBanner.GetGlobalRect()) && _markingBanner.GetGlobalRect().Position.X - viewRect.Position.X < 40f
                && viewRect.End.Y - _markingBanner.GetGlobalRect().End.Y < 40f && _markingBanner.Size.X < viewRect.Size.X * 0.9f && !_rightDock.Collapsed && _rightDock.IsVisibleInTree());
        bool startedRightKind = firstLandmark.Mark switch
        {
            "brush" => _modelPanel.IsPainting && _modelPanel.AllAnnotations().Any(a => a.Kind == AnnotationKind.Brush && a.Name == firstLandmark.En),
            "point" => _modelPanel.IsPicking,
            _ => _modelPanel.IsPicking,
        };
        await Snapshot("checklist-2-marking");
        Check($"checklist: Mark next starts the first still to do ({firstLandmark.En}, {firstLandmark.Mark}): the right kind of mark, its name chosen, the magnifier on, and a banner at the bottom left of the view, over it and not laid out with it, saying what is being marked (\"{_markingName.Text}\" {_markingHow.Text})",
            bannerUp && startedRightKind && _checklistMarking == firstLandmark.Id && _checklistFlow);

        // Skip: the mark started is given up (a painted area with nothing painted goes), and the next still to do starts.
        ChecklistLine? second = LandmarkChecklist.NextToDo(_checklistLines, firstLandmark.Id);
        (_markingBanner!.FindChild("MarkingSkip", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool skipped = second != null && _checklistMarking == second.Landmark.Id && _markingName.Text == "Marking: " + second.Landmark.En
            && !_modelPanel.AllAnnotations().Any(a => a.Name == firstLandmark.En) && _checklistPassed.Contains(firstLandmark.Id)
            && _checklistLines.Single(l => l.Landmark.Id == firstLandmark.Id).State == LandmarkState.ToDo;
        Check($"checklist: Skip leaves it still to do, keeps nothing of its mark, and starts the next ({second?.Landmark.En})", skipped);

        // The next is marked on the bone: it is named for the landmark, the line is marked, and the one after starts.
        string markedId = second?.Landmark.Id ?? "";
        ChecklistLine? third = second == null ? null : LandmarkChecklist.NextToDo(_checklistLines, second.Landmark.Id, _checklistPassed);
        if (second != null)
        {
            if (second.Landmark.Mark == "brush")
            {
                // A painted area is marked as its painting stops with something painted: here, by the core's word, a mark made as the brush does.
                _modelPanel.StopPainting();
            }
            _modelPanel.Picked(new Vector3(0f, 0f, 30f), Vector3.Back);
            _modelPanel.Picked(new Vector3(6f, 0f, 29.4f), Vector3.Back);
            for (int i = 0; i < 600 && !_modelPanel.AllAnnotations().Any(a => a.Name == second.Landmark.En); i++) await Frames(1);
            await Frames(2);
        }
        Annotation? made = second == null ? null : _modelPanel.AllAnnotations().FirstOrDefault(a => a.Name == second.Landmark.En);
        Check($"checklist: the mark made is named for its landmark, its line is marked, and the next still to do starts at once ({second?.Landmark.En} marked; now {(_checklistMarking.Length > 0 ? _pack.LandmarkById(_checklistMarking)?.En : "nothing")})",
            made != null && _checklistLines.Single(l => l.Landmark.Id == markedId) is { State: LandmarkState.Marked } markedLine && markedLine.MarkId == made.Id
            && third != null && _checklistMarking == third.Landmark.Id && _markingBanner.Visible);

        // Not on this scan: set so with what the person may change, and the next starts.
        string absentId = _checklistMarking;
        ChecklistLine? fourth = absentId.Length == 0 ? null : LandmarkChecklist.NextToDo(_checklistLines, absentId, _checklistPassed);
        (_markingBanner.FindChild("MarkingNotOnScan", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        Check("checklist: Not on this scan sets it so on the checklist (kept with the scan's settings that the person may change) and goes on to the next",
            absentId.Length > 0 && _modelPanel.NotOnScan.Contains(absentId) && _modelPanel.CanPutBackOnScan(absentId)
            && _checklistLines.Single(l => l.Landmark.Id == absentId).State == LandmarkState.NotOnScan
            && (fourth == null ? _checklistMarking.Length == 0 : _checklistMarking == fourth.Landmark.Id)
            && _checklistPart.Quiet.Contains(" · 1 not on this scan"));

        // Cancel: the marking stops, keeping nothing of the mark started.
        (_markingBanner.FindChild("MarkingCancel", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        Check("checklist: Cancel stops marking from the checklist: the banner goes, nothing is waiting to be named, nothing is being placed",
            !_markingBanner.Visible && _checklistMarking.Length == 0 && _modelPanel.NextLandmark == null && !_modelPanel.IsPicking && !_modelPanel.IsPainting);

        // Given up another way (the Mark menu's Cancel, Esc): the marking ends by itself.
        MarkLandmark(firstLandmark.Id, flow: true);
        await Frames(2);
        bool wasMarking = _markingBanner.Visible;
        BarChosen(BarCancel);
        await Frames(3);
        Check("checklist: a mark from the checklist given up another way (the Mark menu's Cancel) ends the marking too",
            wasMarking && !_markingBanner.Visible && _checklistMarking.Length == 0 && _modelPanel.NextLandmark == null);

        // ---- The rows' menu: Put it back to mark; Give a mark its name.
        OpenChecklistRowMenu(absentId, new Vector2(900f, 300f));
        await Frames(1);
        PopupMenu? rowMenu = _checklistMenu != null && IsInstanceValid(_checklistMenu) ? _checklistMenu : null;
        List<string> absentLines = rowMenu == null ? new List<string>() : Enumerable.Range(0, rowMenu.ItemCount).Select(rowMenu.GetItemText).ToList();
        bool tips = rowMenu != null && Enumerable.Range(0, rowMenu.ItemCount).All(i => rowMenu.GetItemTooltip(i).Length > 0);
        rowMenu?.EmitSignal(PopupMenu.SignalName.IdPressed, ChecklistRowBack);
        rowMenu?.Hide();
        await Frames(2);
        Check($"checklist: a row's right-click menu (one not on this scan: {string.Join(", ", absentLines)}) puts it back to mark",
            absentLines.SequenceEqual(new[] { "Mark it", "Put it back to mark", "Give a mark its name" }) && tips
            && _checklistLines.Single(l => l.Landmark.Id == absentId).State == LandmarkState.ToDo && !_modelPanel.NotOnScan.Contains(absentId));

        _modelPanel.StartPicking(AnnotationKind.Point);
        _modelPanel.Picked(new Vector3(0f, 6f, 29.4f), Vector3.Back);
        await Frames(2);
        Annotation? own = _modelPanel.AllAnnotations().LastOrDefault();
        string ownName = own?.Name ?? "";
        ChecklistLine? toName = _checklistLines.LastOrDefault(l => l.State == LandmarkState.ToDo);
        bool offered = false;
        if (toName != null && own != null)
        {
            OpenChecklistRowMenu(toName.Landmark.Id, new Vector2(900f, 300f));
            await Frames(1);
            if (_checklistMenu != null && IsInstanceValid(_checklistMenu) && _checklistMenu.FindChild("ChecklistMarks", true, false) is PopupMenu marks)
            {
                int at = Enumerable.Range(0, marks.ItemCount).FirstOrDefault(i => marks.GetItemText(i) == ownName, -1);
                offered = at >= 0 && marks.GetItemTooltip(at).Length > 0;
                if (at >= 0) marks.EmitSignal(PopupMenu.SignalName.IdPressed, marks.GetItemId(at));
            }
            if (_checklistMenu != null && IsInstanceValid(_checklistMenu)) _checklistMenu.Hide();
            await Frames(2);
        }
        bool named = own != null && toName != null && own.Name == toName.Landmark.En && _checklistLines.Single(l => l.Landmark.Id == toName.Landmark.Id).State == LandmarkState.Marked;
        Check($"checklist: Give a mark its name offers the scan's marks named for no landmark (\"{ownName}\") and renames the one chosen, which then marks the landmark ({toName?.Landmark.En})", offered && named);

        // Taken back like any change.
        _modelPanel.Undo();
        await Frames(2);
        Check("checklist: taking the renaming back puts the line back to do",
            own != null && toName != null && _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == own.Id)?.Name == ownName
            && _checklistLines.Single(l => l.Landmark.Id == toName.Landmark.Id).State == LandmarkState.ToDo);

        // ---- The filters.
        int toDo = _checklistLines.Count(l => l.State == LandmarkState.ToDo), marked = _checklistLines.Count(l => l.State == LandmarkState.Marked);
        _checklistFilter.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        int toDoRows = _checklistRows.GetChildren().OfType<Control>().Count(c => !c.IsQueuedForDeletion());
        _checklistFilter.ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        int markedRows = _checklistRows.GetChildren().OfType<Control>().Count(c => !c.IsQueuedForDeletion());
        _checklistFilter.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Check($"checklist: All, To do and Marked show every line, those still to do ({toDoRows} of {toDo}) and those marked ({markedRows} of {marked})",
            toDoRows == toDo && markedRows == marked && _checklistRows.GetChildren().OfType<Control>().Count(c => !c.IsQueuedForDeletion()) == _checklistLines.Count && _checklistFilter.On == 0);

        // ---- The ⋯ menu, the Mark menu's line, and the Skeleton panel's count.
        OpenChecklistMenu(_checklistMenuButton);
        await Frames(1);
        PopupMenu? dots = _checklistMenu != null && IsInstanceValid(_checklistMenu) ? _checklistMenu : null;
        List<string> menuLines = dots == null ? new List<string>() : Enumerable.Range(0, dots.ItemCount).Select(dots.GetItemText).ToList();
        dots?.Hide();
        string copied = ChecklistText();
        Check($"checklist: its ⋯ menu has Mark next and Copy the checklist; the copy is the bone, the scan, the count and each landmark where it stands ({copied.Split('\n').Length} lines)",
            menuLines.SequenceEqual(new[] { "Mark next", "Copy the checklist" }) && copied.StartsWith(_pack.BoneDisplayName(model.Bone) + ", " + model.Specimen.Id + ": landmarks ")
            && copied.Split('\n').Length == _checklistLines.Count + 2 && copied.Contains("[ ] "));
        _bar.FillAll();
        Bones.Ui.BarLine? line = _bar.LinesOf(MenuMark).FirstOrDefault(l => l.Text == "Landmark checklist");
        _checklistPart.Open = false;
        _rightDock.Collapsed = true;
        BarChosen(BarChecklist);
        await Frames(3);
        Check("checklist: the Mark menu has a line, Landmark checklist, that opens the right edge and the part",
            line != null && line.Tip.Length > 0 && !_rightDock.Collapsed && _checklistPart.Open);
        string rowId = RowWith(SpecimenPrefix + model.Specimen.Id) != null ? SpecimenPrefix + model.Specimen.Id : model.Specimen.Bone;
        string count = RowWith(rowId)?.GetText(1) ?? "";
        FillBoneList();
        await Frames(2);
        string countAfter = RowWith(rowId)?.GetText(1) ?? "";
        Check($"checklist: the scan's row of the Skeleton panel shows how many of its landmarks are marked (\"{count}\"), and again once the list is filled anew",
            count == $"{_checklistLines.Count(l => l.State == LandmarkState.Marked)} of {_checklistLines.Count}" && countAfter == count && (RowWith(rowId)?.GetTooltipText(1).Length ?? 0) > 0);

        // ---- Put things back: the marks added go; nothing is left not on this scan or waiting.
        EndMarking();
        foreach (Annotation added in _modelPanel.AllAnnotations().Where(a => !annotationsBefore.Contains(a.Id)).ToList())
        {
            _modelPanel.Select(added.Id);
            _modelPanel.DeleteSelected();
        }
        foreach (string id in _modelPanel.NotOnScan.ToList()) _modelPanel.SetNotOnScan(id, id, false);
        _checklistPassed.Clear();
        await Frames(2);
        Check("checklist: the test's marks are taken away again",
            _modelPanel.AllAnnotations().Select(a => a.Id).SequenceEqual(annotationsBefore) && _modelPanel.NotOnScan.Count == 0 && _checklistMarking.Length == 0);
    }
}
