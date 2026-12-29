// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The rest of G4 (page G4-where, G4-uses; answer 7, D-267): Find
/// on a bone with no scan, and the whole skeleton where a bone is chosen or
/// counted: Assign to a bone…, Plan a session's What to study, Your results
/// and the map's Colour ▾. Run at the end of the map part, on the collection
/// as it is; the results it colours are made up in memory and never kept.
/// </summary>
public partial class Main
{
    private async Task MapUsesSelfTest(System.Action<string, bool> Check, System.Func<int, Task> Frames)
    {
        if (_pack?.Skeleton == null) return;
        Specimen? humerus = _pack.Specimens.FirstOrDefault(s => s.Id == "humerus_l_kontny");
        if (humerus == null) return;
        async Task Shapes(SkeletonFigure figure)
        {
            for (int i = 0; i < 900 && !figure.HasShapes; i++) await Frames(1);
            await Frames(3);
        }

        // ---- Find (Ctrl+F) on a bone with no scan: the map with it chosen (G4-where).
        SelectInList(humerus.Id);
        await ScanShown();
        _bar.FocusFind();
        _bar.FindField.Text = "femur";
        _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, "femur");
        await Frames(2);
        int femurAt = _found.FindIndex(f => f.Kind == FoundKind.Bone && f.Id == "femur_r");
        bool tipSays = femurAt >= 0 && _bar.FoundButton(femurAt).TooltipText.Contains("whole skeleton");
        _bar.PickFound(femurAt);
        await Frames(3);
        Check($"find: a bone with no scan, found, opens the whole skeleton with it chosen and its card beside it; its row chosen; the line found says so (tip {tipSays})",
            femurAt >= 0 && tipSays && _mapOnShow && _mapChosen == "femur_r" && _mapCard is { Visible: true } && _tree.GetSelected()?.GetMetadata(0).AsString() == "femur_r");
        await Snapshot("map-10-find-femur");
        _bar.FindField.Text = "humerus";
        _bar.FindField.EmitSignal(LineEdit.SignalName.TextChanged, "humerus");
        await Frames(2);
        int humerusAt = _found.FindIndex(f => f.Kind == FoundKind.Bone && f.Id == "humerus_l");
        _bar.PickFound(humerusAt);
        await ScanShown();
        await Frames(3);
        Check("find: a bone with a scan opens its scan, as before (the map leaves the view)", humerusAt >= 0 && _specimenOnShow?.Id == humerus.Id && !_mapOnShow);
        _bar.FindField.Text = "";

        // ---- Assign to a bone… on the map: the side from where one clicks (G4-uses).
        _assignWindow.Open(_pack, humerus, "", "odd thing.ply");
        await Frames(2);
        await Shapes(_assignWindow.Figure);
        Check("assign on the map: the window shows the whole skeleton beside the list, read once and shared with the navigator; nothing chosen yet",
            _assignWindow.Visible && _assignWindow.MapShown && _assignWindow.Figure.HasShapes && _assignWindow.Chosen.Length == 0
            && _assignWindow.Figure.ColourNow("humerus_l") == SkeletonLook.Ivory && _assignWindow.Figure.ColourNow("femur_r") == SkeletonLook.Grey);
        Vector2? femur = _assignWindow.Figure.FrontOf("femur_r");
        string clicked = femur is { } at ? _assignWindow.Figure.ClickAt(at) : "";
        await Frames(3);
        Check($"assign on the map: a click on the right femur chooses it, lit, its side from the map: right ({clicked}; {_assignWindow.SideLine})",
            clicked == "femur_r" && _assignWindow.Chosen == "femur_r" && _assignWindow.ChosenOnMap && _assignWindow.SideLine == "side from the map: right"
            && _assignWindow.Figure.ColourNow("femur_r") == SkeletonLook.Teal);
        Vector2? leftHand = _assignWindow.Figure.FrontOf("scaphoid_l");
        if (leftHand is { } hand)
        {
            _assignWindow.Figure.ZoomAbout(hand, 6f);
            await Frames(3);
            Vector2? closer = _assignWindow.Figure.FrontOf("scaphoid_l");
            string small = closer is { } near ? _assignWindow.Figure.ClickAt(near) : "";
            Check($"assign on the map: zoomed about the pointer at the left hand, its scaphoid can be clicked ({small}; {_assignWindow.SideLine})",
                small == "scaphoid_l" && _assignWindow.Chosen == "scaphoid_l" && _assignWindow.SideLine == "side from the map: left");
            await Snapshot("map-11-assign-hand");
            _assignWindow.Figure.Reset();
        }
        _assignWindow.Search = "humerus";
        _assignWindow.Choose("humerus_l", onMap: false);
        await Frames(3);
        Check("assign on the map: chosen in the list instead, it is lit on the map too, its side from the list",
            _assignWindow.Chosen == "humerus_l" && !_assignWindow.ChosenOnMap && _assignWindow.SideLine == "side from the list: left"
            && _assignWindow.Figure.ColourNow("humerus_l") == SkeletonLook.Teal && _assignWindow.Figure.ColourNow("femur_r") == SkeletonLook.Grey);
        _assignWindow.Choose("femur_r", onMap: true);
        await Frames(3);
        await Snapshot("map-12-assign");
        _assignWindow.Hide();
        Check("assign on the map: the collection's scan was not filed anywhere by any of this", humerus.Bone == "humerus_l");

        // ---- Plan a session › What to study, picked on the map; and Your results on the map.
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-mapuses-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        (string? folderWas, string? dayWas) = (_studyFolderOverride, _studyDayOverride);
        StudyOptions? planWas = null;
        try
        {
            _studyFolderOverride = folder;
            _studyDayOverride = "2026-12-08";
            _studyLoaded = false;
            LoadStudyFiles();
            OpenPlan();
            await Frames(3);
            planWas = _planOptions.Copy();
            _planOptions = new StudyOptions();
            _planOptions.Regions.Add("upper_limb");
            PlanChanged();
            SkeletonFigure plan = _planFigure!;
            await Shapes(plan);
            Check($"plan on the map: beside the outline, the whole skeleton lights what is ticked; the line under it counts it ({_planMapLine?.Text})",
                plan.HasShapes && plan.IsVisibleInTree() && plan.ColourNow("humerus_l") == SkeletonLook.Teal && plan.ColourNow("humerus_r") == SkeletonLook.Teal
                && plan.ColourNow("femur_r") == SkeletonLook.Grey && plan.ColourNow("hip_bone_r") == SkeletonLook.Ivory
                && _planMapLine!.Text.StartsWith("Upper limb · 64 bones · 1 with a model"));
            Vector2? femurOnPlan = plan.FrontOf("femur_r");
            string ticked = femurOnPlan is { } f ? plan.ClickAt(f) : "";
            await Frames(3);
            Check($"plan on the map: a click on a bone ticks it, both its sides, and the outline ticks with it ({ticked}; {_planMapLine!.Text})",
                ticked == "femur_r" && _planOptions.Regions.Contains("femur") && plan.ColourNow("femur_l") == SkeletonLook.Teal && PlanBoneTicked(_pack.BoneById("femur_r")!)
                && _planMapLine.Text.Contains("66 bones"));
            await Snapshot("map-13-plan");
            if (plan.FrontOf("femur_r") is { } again) plan.ClickAt(again);
            await Frames(2);
            Check("plan on the map: a second click unticks it", !_planOptions.Regions.Contains("femur") && plan.ColourNow("femur_l") != SkeletonLook.Teal);
            TickPlanOutline("lower_limb", isGroup: true, on: true);
            await Frames(2);
            Check("plan on the map: and the other way round: the lower limb ticked in the outline is lit on the map",
                plan.ColourNow("femur_r") == SkeletonLook.Teal && plan.ColourNow("hip_bone_r") == SkeletonLook.Teal && plan.ColourNow("frontal") == SkeletonLook.Grey);
            int draws = plan.Draws;
            await Frames(10);
            Check($"plan on the map: it is drawn only when what it shows changes ({plan.Draws - draws} draws in 10 frames)", plan.Draws == draws);
            ClosePlan();
            await Frames(2);

            // Your results: made-up results, in memory only.
            static StudyRecord Thing(int asked, int right, double stability, int lapses = 0) =>
                new() { Asked = asked, Right = right, Stability = stability, Lapses = lapses, Last = "2026-12-07", Due = "2026-12-20", Name = "" };
            _studyProgress.Items["bone:humerus"] = Thing(6, 6, 30);
            _studyProgress.Items["landmark:humerus.head:name"] = Thing(3, 3, 24);
            _studyProgress.Items["bone:hip_bone"] = Thing(4, 3, 6);
            _studyProgress.Items["bone:zygomatic"] = Thing(5, 2, 1.1, lapses: 2);
            _studyProgress.Items["bone:clavicle"] = Thing(3, 3, 25);
            OpenStudyResults();
            await Frames(2);
            SkeletonFigure results = _resultsFigure!;
            await Shapes(results);
            Check("results on the map: Your results shows the whole skeleton coloured by how well each bone is known: known well, shaky, weak, not studied yet",
                results.HasShapes && results.ColourNow("humerus_l") == SkeletonLook.KnownWell && results.ColourNow("humerus_r") == SkeletonLook.KnownWell
                && results.ColourNow("hip_bone_r") == SkeletonLook.Shaky && results.ColourNow("zygomatic_l") == SkeletonLook.Weak
                && results.ColourNow("femur_r") == SkeletonLook.NotStudied && _resultsLegend!.Text.Contains("Known well   4") && _resultsLegend.Text.Contains("Weak   2"));
            string chosen = results.FrontOf("humerus_l") is { } h ? results.ClickAt(h) : "";
            await Frames(2);
            int rows = _resultsTree!.GetRoot()?.GetChildCount() ?? 0;
            Check($"results on the map: a click on a bone shows its questions' history alone, with Study it now ({chosen}; {rows} rows; {_resultsBoneWords?.Text})",
                chosen == "humerus_l" && rows == 2 && _resultsBoneRow!.Visible && _resultsStudyNow!.Visible && !_resultsStudyNow.Disabled
                && _resultsBoneWords!.Text.StartsWith("Humerus, left and right · Known well · 2 things asked") && results.ColourNow("humerus_l") == SkeletonLook.Teal);
            await Snapshot("map-14-results");
            _resultsShowAll!.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            Check("results on the map: Show all puts every row back", !_resultsBoneRow!.Visible && (_resultsTree.GetRoot()?.GetChildCount() ?? 0) == 5);
            ChooseResultsBone("femur_r");
            Check("results on the map: a bone with no scan in the collection has nothing to study now", _resultsStudyNow!.Disabled);
            ChooseResultsBone("");
            _resultsWindow!.Hide();

            // The map's Colour ▾ › Your results.
            ShowWholeSkeleton();
            await Frames(3);
            SetMapColouring(MapColouring.Results);
            await Frames(2);
            Color MapMaterial(string bone) => _mapMeshes.TryGetValue(bone, out MeshInstance3D? mesh) && mesh.MaterialOverride is StandardMaterial3D m ? m.AlbedoColor : Colors.Transparent;
            Check($"results on the map: the map in the view's Colour ▾ › Your results colours it the same, with its legend ({_mapColourButton?.Text})",
                MapMaterial("humerus_r") == SkeletonLook.KnownWell && MapMaterial("zygomatic_r") == SkeletonLook.Weak && MapMaterial("femur_l") == SkeletonLook.NotStudied
                && _mapColourButton!.Text == "Colour: Your results ▾" && _wholeLegendText!.Text.Contains("Known well") && _wholeLegendText.Text.Contains("Not in the map   10"));
            await Snapshot("map-15-colour-results");
            SetMapColouring(MapColouring.HasScan);
            Check("results on the map: Scans and models puts the map's colours and legend back", MapMaterial("humerus_l") == SkeletonLook.Ivory && _wholeLegendText!.Text.Contains("Real scan"));
        }
        finally
        {
            _resultsWindow?.Hide();
            _resultsBone = "";
            _resultsBoneKeys = null;
            if (planWas != null) _planOptions = planWas;
            ClosePlan();
            _studyFolderOverride = folderWas;
            _studyDayOverride = dayWas;
            _studyLoaded = false;
            _studyStale = true;
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
        if (_pack.Specimens.FirstOrDefault(s => s.Id == "humerus_l_kontny") is { } back) SelectInList(back.Id);
        await ScanShown();
    }
}
