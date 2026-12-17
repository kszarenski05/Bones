// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Model;
using Godot;

namespace Bones;

/// <summary>
/// Self-test for attachments on the bone (Stage 10, piece 10d; S7-attach),
/// run inside the Facts part's checks, with the collection's facts in memory
/// only and one's own in memory (never the pack's facts file, never a file of
/// one's own): the model's menu › Mark › Show attachments and Facts…, the
/// hatched areas on the landmark's mark in their roles' colours, the names
/// beside the bone, the strip over the view and On now, hidden during Learn
/// this bone, nothing saved into the scan, the strip's words with nothing to
/// draw, and × taking them away; Facts' list of them (10d-2) and Show them
/// on the bone.
/// </summary>
public partial class Main
{
    private async Task AttachmentsSelfTest(System.Action<string, bool> Check, Landmark landmark, Annotation mark)
    {
        if (_pack == null || _modelPanel.Model is not { } model || _specimenOnShow == null) return;
        string stem = ContentPack.StemOf(model.Bone);
        mark.Name = landmark.En;
        IReadOnlyList<Fact> packBefore = _pack.Facts;
        Fact origin = new() { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Attaches, What = "Sternocleidomastoid", Role = FactRoles.Origin, Source = "Test source", Drawn = FactDrawing.OnLandmark };
        Fact listed = new() { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Attaches, What = "Listed muscle", Role = FactRoles.Insertion, Source = "Test source", Drawn = FactDrawing.None };
        FactsFile made = new();
        made.Add(origin);
        made.Add(listed);
        _pack.Facts = made.Facts.ToList();
        Fact mine = _ownFacts.Add(new Fact { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Attaches, What = "Example muscle", Role = FactRoles.Insertion, Drawn = FactDrawing.OnLandmark, Own = true, Ask = true });
        int marksBefore = _modelPanel.AllAnnotations().Count();
        string marksSaid = string.Join("|", _modelPanel.AllAnnotations().Select(a => $"{a.Id}:{a.Name}:{a.Kind}:{a.Painted.Count}"));
        int leftPageBefore = _leftPage;
        bool leftFoldedBefore = _leftDock.Collapsed;
        // The view is turned to face the mark: put back afterwards, since later checks find things by where they are on the screen.
        (Quaternion Orientation, float Distance, Vector3 Pivot) viewBefore = (_rig.Orientation, _rig.Distance, _rig.Pivot);
        try
        {
            // ---- The model's menu › Mark: Facts… after Landmark checklist, Show attachments after Cover the names, both NEW.
            List<Bones.Ui.BarLine> lines = MarkLines();
            int checklistAt = lines.FindIndex(l => l.Id == BarChecklist), factsAt = lines.FindIndex(l => l.Id == BarFactsPart);
            int coverAt = lines.FindIndex(l => l.Id == BarCover), showAt = lines.FindIndex(l => l.Id == BarAttachments);
            Check($"attachments: the model's menu › Mark has Facts… after Landmark checklist and Show attachments (a tick, off) after Cover the names, both NEW, with their tips ({string.Join(", ", lines.Select(l => l.Text))})",
                factsAt == checklistAt + 1 && lines[factsAt] is { Text: "Facts…", Tag: "new" } && lines[factsAt].Tip.Length > 0
                && showAt == coverAt + 1 && lines[showAt] is { Text: "Show attachments", On: false, Tag: "new" } && lines[showAt].Tip.Length > 0 && !_attachmentsOn);

            // ---- Facts… with no mark chosen: the right edge and Facts open on the bone.
            _modelPanel.Select("");
            _rightDock.Collapsed = true;
            _factsPart.Open = false;
            WindowChanged();
            await Frames(2);
            BarChosen(BarFactsPart);
            await Frames(3);
            Check($"attachments: Mark › Facts… opens the right edge and Facts on the bone with no mark chosen (\"{(_factsBody.FindChild("FactsTitle", true, false) as Label)?.Text}\")",
                !_rightDock.Collapsed && _factsPart.Open && (_factsBody.FindChild("FactsTitle", true, false) as Label)?.Text == FactLookup.BoneNameOfStem(_pack, stem));

            // ---- Show attachments: the landmark's mark, hatched in its roles' colours, named beside the bone.
            BarChosen(BarAttachments);
            for (int i = 0; i < 60 * 120 && _attachmentLayer.Areas.Count == 0; i++) await Frames(1);
            await Frames(2);
            FaceFeature(new Vector3((float)mark.Start[0], (float)mark.Start[1], (float)mark.Start[2]), mark.Normal.Length == 3 ? new Vector3((float)mark.Normal[0], (float)mark.Normal[1], (float)mark.Normal[2]) : Vector3.Zero);
            await ViewSettled();
            await Frames(3);
            List<AttachmentLayer.Drawn> areas = _attachmentLayer.Areas.ToList();
            List<MeshInstance3D> meshes = _attachmentLayer.GetChildren().OfType<MeshInstance3D>().ToList();
            Check($"attachments: on, they are drawn on the landmark's mark, one hatched area for each role, red for the origin and blue for the insertion ({string.Join("; ", areas.Select(a => $"{a.MarkId}/{a.Role}: {a.Triangles} triangles, {string.Join(", ", a.Attachments.Select(x => x.Name))}"))})",
                _attachmentsOn && areas.Count == 2 && areas.All(a => a.MarkId == mark.Id && a.Triangles > 0)
                && areas[0].Role == FactRoles.Origin && areas[0].Attachments.Single().Name == "Sternocleidomastoid" && areas[1].Role == FactRoles.Insertion && areas[1].Attachments.Single().Name == "Example muscle"
                && meshes.Count == 2 && meshes.All(m => m.MaterialOverride is ShaderMaterial { Shader: not null } s && s.Shader.Code.Contains("FRAGCOORD"))
                && (Color)((ShaderMaterial)meshes[0].MaterialOverride).GetShaderParameter("tint") == AttachmentLayer.OriginTint
                && (Color)((ShaderMaterial)meshes[1].MaterialOverride).GetShaderParameter("tint") == AttachmentLayer.InsertionTint
                && _attachmentLayer.GetParent() == this && _attachmentLayer.GetParent() != _annotationLayer);
            List<AttachmentNames.Entry> names = _attachmentNames.Entries.ToList();
            Rect2 room = _viewArea.GetGlobalRect();
            Check($"attachments: named beside the bone, \"<muscle> · origin\" and \"· insertion\", the area facing the view, inside the view ({string.Join(", ", names.Select(n => $"{n.Name} · {n.RoleWord} {(n.OnScreen ? "shown" : "away")}"))})",
                names.Count == 2 && names[0] is { Name: "Sternocleidomastoid", RoleWord: "origin" } && names[1] is { Name: "Example muscle", RoleWord: "insertion" }
                && names.All(n => n.OnScreen && room.Grow(2f).Encloses(n.Box) && n.Box.Size.X > 40f) && !names[0].Box.Intersects(names[1].Box));
            List<string> counts = _attachCounts.GetChildren().OfType<Control>().Select(c => (c.FindChild("Words", false, false) as Label)?.Text ?? "").ToList();
            Check($"attachments: a strip over the view: \"Attachments\", where they come from, each count with its colour, \"· drawn, not bone\" and ×; On now says Attachments; the menu's tick is on (\"{_attachFrom.Text}\", {string.Join(", ", counts)})",
                _attachStrip is { Visible: true } strip && room.Encloses(strip.GetGlobalRect()) && _attachFrom.Text == "from the collection and yours"
                && counts.SequenceEqual(new[] { "1 origin", "1 insertion" }) && _attachDrawn.Visible && _attachDrawn.Text == "· drawn, not bone" && !_attachWhy.Visible
                && strip.FindChild("AttachmentsStop", true, false) is Button { Text: "×" } && StateLineNow().Contains("Attachments")
                && MarkLines().Single(l => l.Id == BarAttachments).On);
            await Snapshot("facts-10-attachments");
            Check("attachments: nothing is saved into the scan: its marks are as they were, none added, none changed",
                _modelPanel.AllAnnotations().Count() == marksBefore && string.Join("|", _modelPanel.AllAnnotations().Select(a => $"{a.Id}:{a.Name}:{a.Kind}:{a.Painted.Count}")) == marksSaid);

            // ---- Facts lists them with no mark chosen (10d-2, S7-attach).
            await AttachmentsListSelfTest(Check, landmark, mark, stem);

            // ---- Learn this bone has the bone: they go, and come back after.
            StartLearn();
            await Frames(4);
            bool goneWhileLearning = LearnOn && _attachmentLayer.Areas.Count == 0 && _attachmentNames.Entries.Count == 0 && _attachStrip is { Visible: false };
            LeaveLearn();
            await Frames(4);
            Check("attachments: hidden while Learn this bone has the bone, back once it is left",
                goneWhileLearning && !LearnOn && _attachmentLayer.Areas.Count == 2 && _attachStrip is { Visible: true });

            // ---- Nothing to draw: the strip says why.
            _pack.Facts = new List<Fact>();
            _ownFacts.Remove(mine.Id);
            await Frames(3);
            Check($"attachments: with no attachments for the bone, nothing is drawn and the strip says why (\"{_attachWhy.Text}\"); Facts' list says why too",
                _attachmentLayer.Areas.Count == 0 && _attachmentNames.Entries.Count == 0 && _attachStrip is { Visible: true } && _attachFrom.Text == "none drawn on this scan"
                && _attachWhy.Visible && _attachWhy.Text.StartsWith("The collection has no attachments for the") && !_attachCounts.Visible && !_attachDrawn.Visible
                && (_factsBody.FindChild("AttachNone", true, false) as Label)?.Text == _attachWhy.Text && _factsBody.FindChild("AttachRow0", true, false) == null);

            // ---- × takes them away.
            if (_attachStrip?.FindChild("AttachmentsStop", true, false) is Button stop) stop.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            Check("attachments: × takes them off: the tick off, nothing drawn, no names, no strip, On now without Attachments",
                !_attachmentsOn && _attachmentLayer.Areas.Count == 0 && _attachmentNames.Entries.Count == 0 && _attachStrip is { Visible: false }
                && !StateLineNow().Contains("Attachments") && !MarkLines().Single(l => l.Id == BarAttachments).On);
        }
        finally
        {
            if (LearnOn) LeaveLearn();
            SetAttachments(false);
            _attachmentShow = AttachmentShow.Both;
            SetAttachmentNames(true);
            _rig.GoTo(viewBefore.Orientation, viewBefore.Distance, viewBefore.Pivot, snap: true);
            _pack.Facts = packBefore;
            _ownFacts.Remove(mine.Id);
            _leftPage = leftPageBefore;
            _leftDock.Collapsed = leftFoldedBefore;
            ApplyLeftPage();
            _rightDock.Collapsed = false;
            _factsPart.Open = true;
            _modelPanel.Select("");
            WindowChanged();
            RefreshFacts();
            await Frames(2);
        }
        Check("attachments: the view is back as it was before these checks", _rig.Orientation.IsEqualApprox(viewBefore.Orientation) && Mathf.Abs(_rig.Distance - viewBefore.Distance) < 0.01f);
    }

    /// <summary>
    /// Facts' list of the attachments (10d-2; board S7-attach), with the
    /// attachments on, the view facing the mark and no mark chosen: the
    /// title, Both · Origins · Insertions and Names ✓, a row for each facing
    /// the view by role, those not drawn with why, the note and the sources;
    /// Origins and Insertions; a click on a row for that muscle alone and
    /// again for all; Names off and on; the bone turned away (the far side in
    /// words); a mark chosen (its facts, as before); and Show them on the bone
    /// from the bone's facts and a landmark's. Leaves them on, Both, Names on,
    /// the view facing the mark, no mark chosen.
    /// </summary>
    private async Task AttachmentsListSelfTest(System.Action<string, bool> Check, Landmark landmark, Annotation mark, string stem)
    {
        T? In<T>(string name) where T : class => _factsBody.FindChild(name, true, false) as T;
        string Said(string name) => In<Label>(name)?.Text ?? "";
        List<string> Rows() => Enumerable.Range(0, 8).Select(i => In<Control>("AttachRow" + i)).Where(r => r != null)
            .Select(r => ((r!.FindChild("Name", true, false) as Label)?.Text ?? "") + ((r.FindChild("Aside", true, false) as Label)?.Text ?? "")).ToList();
        async Task Choose(int index)
        {
            if (In<Bones.Ui.ChoiceRow>("AttachmentsShow") is { } row) row.ButtonAt(index).EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
        }
        async Task ClickRow(int index)
        {
            In<Control>("AttachRow" + index)?.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(20f, 8f) });
            await Frames(3);
        }
        List<string> Counts() => _attachCounts.GetChildren().OfType<Control>().Select(c => (c.FindChild("Words", false, false) as Label)?.Text ?? "").ToList();
        (Quaternion Orientation, float Distance, Vector3 Pivot) facing = (_rig.Orientation, _rig.Distance, _rig.Pivot);
        string boneName = FactLookup.BoneNameOfStem(_pack!, stem);
        _modelPanel.Select("");
        await Frames(3);

        Bones.Ui.ChoiceRow? show = In<Bones.Ui.ChoiceRow>("AttachmentsShow");
        Button? names = In<Button>("AttachmentsNames");
        Check($"attachments, Facts' list: with them on and no mark chosen, Facts lists them: \"{Said("FactsTitle")} {Said("AttachmentsOnTheBone")}\", Both · Origins · Insertions (Both lit) and Names ✓ (on), the bone's facts and YOURS out of the way",
            Said("FactsTitle") == boneName && Said("AttachmentsOnTheBone") == "· attachments on the bone"
            && show is { Count: 3, On: 0 } && show.ButtonAt(0).Text == "Both" && show.ButtonAt(1).Text == "Origins" && show.ButtonAt(2).Text == "Insertions"
            && names is { Text: "Names ✓", ButtonPressed: true } && In<Control>("Yours") == null && In<Control>("FromTheCollection") == null && _factsPart.Quiet == "attachments");
        Control? originRow = In<Control>("AttachRow0");
        Check($"attachments, Facts' list: a heading for each role facing the view with its count, each a row with its key, one's own marked yours (\"{Said("AttachOrigins")}\", \"{Said("AttachInsertions")}\"; {string.Join(", ", Rows())})",
            Said("AttachOrigins").StartsWith("ORIGINS · 1 SEEN FROM") && Said("AttachInsertions").StartsWith("INSERTIONS · 1 SEEN FROM")
            && Rows().SequenceEqual(new[] { "Sternocleidomastoid", "Example muscle · yours" })
            && originRow?.FindChild("Key", true, false) is ColorRect { Color: var key } && key == OriginColour && In<Control>("AttachAway") == null);
        Check($"attachments, Facts' list: those not drawn on this scan with why, the note on clicking a row, and the sources' line (\"{Said("AttachListed")}\": \"{Said("AttachListed0")}\"; \"{Said("AttachClickNote")}\")",
            Said("AttachListed") == "NOT DRAWN ON THIS SCAN · 1" && Said("AttachListed0") == "Listed muscle · insertion: it is listed only, not drawn."
            && Said("AttachClickNote") == "A click on a row: that muscle alone, lit; again: all." && Said("SourcesWords").Contains("Test source") && In<Button>("SourcesButton") != null);
        await Snapshot("facts-11-attachments-list");

        // ---- Origins, Insertions, Both.
        await Choose(1);
        bool originsOnly = _attachmentShow == AttachmentShow.Origins && _attachmentLayer.Areas.Count == 1 && _attachmentLayer.Areas[0].Role == FactRoles.Origin
            && Counts().SequenceEqual(new[] { "1 origin" }) && Rows().SequenceEqual(new[] { "Sternocleidomastoid" }) && In<Control>("AttachInsertions") == null
            && In<Control>("AttachListed") == null && In<Bones.Ui.ChoiceRow>("AttachmentsShow")?.On == 1;
        await Choose(2);
        bool insertionsOnly = _attachmentShow == AttachmentShow.Insertions && _attachmentLayer.Areas.Count == 1 && _attachmentLayer.Areas[0].Role == FactRoles.Insertion
            && Counts().SequenceEqual(new[] { "1 insertion" }) && Rows().SequenceEqual(new[] { "Example muscle · yours" }) && Said("AttachListed") == "NOT DRAWN ON THIS SCAN · 1";
        await Choose(0);
        Check($"attachments, Facts' list: Origins draws and lists the origins alone, Insertions the insertions, Both both again, the strip's counts following ({originsOnly}, {insertionsOnly}; {string.Join(", ", Counts())})",
            originsOnly && insertionsOnly && _attachmentShow == AttachmentShow.Both && _attachmentLayer.Areas.Count == 2 && Counts().SequenceEqual(new[] { "1 origin", "1 insertion" }));

        // ---- A click on a row: that muscle alone, lit; again: all.
        await ClickRow(1);
        Control? lit = In<Control>("AttachRow1");
        bool alone = _attachmentAlone == "Example muscle" && _attachmentLayer.Areas.Count == 1 && _attachmentLayer.Areas[0].Attachments.Single().Name == "Example muscle"
            && _attachmentNames.Entries.Count == 1 && Counts().SequenceEqual(new[] { "1 insertion" }) && Rows().Count == 2
            && lit?.GetThemeStylebox("panel") is StyleBoxFlat { BgColor: var litColour } && litColour == Bones.Ui.Look.Chosen
            && In<Control>("AttachRow0")?.GetThemeStylebox("panel") is StyleBoxFlat { BgColor: var plain } && plain.A < 0.01f;
        await ClickRow(1);
        Check($"attachments, Facts' list: a click on a row shows that muscle alone, its row lit, both rows still listed; a click again shows them all ({alone})",
            alone && _attachmentAlone == "" && _attachmentLayer.Areas.Count == 2 && _attachmentNames.Entries.Count == 2);
        await ClickRow(0);
        await Choose(2);
        Check("attachments, Facts' list: choosing Origins, Insertions or Both lets the muscle alone go",
            _attachmentAlone == "" && _attachmentLayer.Areas.Count == 1);
        await Choose(0);

        // ---- Names ✓ off and on.
        if (In<Button>("AttachmentsNames") is { } namesOff) namesOff.ButtonPressed = false;
        await Frames(3);
        bool namesGone = !_attachmentNamesOn && !_attachmentNames.ShowNames && _attachmentNames.Entries.Count == 2 && In<Button>("AttachmentsNames") is { Text: "Names", ButtonPressed: false };
        if (In<Button>("AttachmentsNames") is { } namesOn) namesOn.ButtonPressed = true;
        await Frames(3);
        Check($"attachments, Facts' list: Names takes the names beside the bone off (the areas stay), and back ({namesGone})",
            namesGone && _attachmentNamesOn && _attachmentNames.ShowNames && _attachmentLayer.Areas.Count == 2 && In<Button>("AttachmentsNames") is { Text: "Names ✓", ButtonPressed: true });

        // ---- The bone turned away: the far side, in words.
        _rig.GoTo(facing.Orientation * new Quaternion(Vector3.Up, Mathf.Pi), facing.Distance, facing.Pivot, snap: true);
        await ViewSettled();
        await Frames(4);
        Check($"attachments, Facts' list: with the bone turned away, no row: the far side counted, its names in words (\"{Said("AttachAway")}\": \"{Said("AttachAwayWords")}\")",
            In<Control>("AttachRow0") == null && In<Control>("AttachOrigins") == null && (Said("AttachAway") is var away && (away == "ON THE FAR SIDE · 2" || away == "SEEN FROM BEHIND · 2" || away == "SEEN FROM THE FRONT · 2"))
            && Said("AttachAwayWords") == "Sternocleidomastoid (origin); example muscle (insertion)" && _attachmentNames.Entries.All(e => !e.OnScreen));
        _rig.GoTo(facing.Orientation, facing.Distance, facing.Pivot, snap: true);
        await ViewSettled();
        await Frames(4);
        Check("attachments, Facts' list: turned back, the rows are back", Rows().Count == 2 && In<Control>("AttachAway") == null);

        // ---- A mark chosen: its facts, as before; none chosen: the list again.
        _modelPanel.Select(mark.Id);
        await Frames(3);
        bool markFacts = Said("FactsTitle") == landmark.En && In<Control>("AttachmentsShow") == null && In<Control>("ShowAttachmentsHere") == null && _attachmentLayer.Areas.Count == 2;
        _modelPanel.Select("");
        await Frames(3);
        Check($"attachments, Facts' list: a mark chosen shows its facts as before (no Show them on the bone while they are on); none chosen, the list again ({markFacts})",
            markFacts && In<Control>("AttachmentsShow") != null);

        // ---- Off: the bone's facts with "· Show them on the bone" after ON THIS BONE's count, and a landmark's under ATTACHES HERE.
        SetAttachments(false);
        await Frames(3);
        Button? onBone = In<Button>("ShowAttachments");
        Label? countWords = onBone?.GetParent()?.FindChild("Words", false, false) as Label;
        string countSaid = countWords?.Text ?? "";
        bool boneLink = onBone is { Text: "Show them on the bone" } && countSaid.StartsWith("2 attachments") && countSaid.EndsWith(" ·")
            && In<Control>("AttachmentsShow") == null && In<Control>("Yours") != null;
        onBone?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(4);
        bool fromBone = _attachmentsOn && _attachmentLayer.Areas.Count == 2 && In<Control>("AttachmentsShow") != null;
        SetAttachments(false);
        _modelPanel.Select(mark.Id);
        await Frames(3);
        Button? here = In<Button>("ShowAttachmentsHere");
        bool hereLink = here is { Text: "Show them on the bone" } && Said("FactsTitle") == landmark.En;
        here?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(4);
        bool fromHere = _attachmentsOn && _attachmentLayer.Areas.Count == 2 && Said("FactsTitle") == landmark.En && In<Control>("ShowAttachmentsHere") == null;
        Check($"attachments: Show them on the bone, after ON THIS BONE's count of the bone's facts (\"{countSaid}\") and under a landmark's ATTACHES HERE, turns them on ({boneLink}, {fromBone}, {hereLink}, {fromHere})",
            boneLink && fromBone && hereLink && fromHere);
        _modelPanel.Select("");
        await Frames(3);
    }
}
