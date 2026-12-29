// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>The whole skeleton in the main view (page G4, D-266, D-267): its self-test, on the collection as it is.</summary>
public partial class Main
{
    private async Task MapSelfTest(System.Action<string, bool> Check)
    {
        if (_pack?.Skeleton is not { } skeleton)
        {
            Check("map: the collection has a whole skeleton", false);
            return;
        }
        async Task Frames(int count)
        {
            for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        bool headless = DisplayServer.GetName() == "headless";
        Specimen? humerus = _pack.Specimens.FirstOrDefault(s => s.Id == "humerus_l_kontny");

        Check("map: Scans has The whole skeleton first, Ctrl+0, and This scan has Show it on the whole skeleton",
            ScansLines().First().Id == BarWholeSkeleton && ScansLines().First().Key == "Ctrl+0" && ThisScanLines().Any(l => l.Id == BarShowOnMap));

        await NavigatorSelfTest(Check, Frames);
        bool shown = ShowWholeSkeleton();
        await Frames(3);
        StandardMaterial3D? MaterialOf(string bone) => _mapMeshes.TryGetValue(bone, out MeshInstance3D? mesh) ? mesh.MaterialOverride as StandardMaterial3D : null;
        Check($"map: the whole skeleton is shown in the view in place of a scan, every one of its {_mapMeshes.Count} bones its own part; no scan on show",
            shown && _mapOnShow && _mapMeshes.Count == 228 && _specimenOnShow == null && _subject != null);
        Check("map: its title says what it is: The whole skeleton, A map, not bone; the model's menu is not offered on it; Colour ▾ is",
            _titleLabel.Text == "The whole skeleton" && _mapTag!.Visible && !_modelMenuButton!.Visible && _mapColourButton!.Visible && _statusLabel.Text.Contains("reference model"));
        Check("map: coloured by what the collection has: a bone with a scan light, one with none darker; the legend counts them",
            MaterialOf("humerus_l")?.AlbedoColor == MapIvory && MaterialOf("femur_r")?.AlbedoColor == MapGrey
            && _wholeLegend!.Visible && _wholeLegendText!.Text.Contains("Real scan   4") && _wholeLegendText.Text.Contains("Not in the map   10") && _rightDock.Collapsed);
        Check("map: it faces the viewer in anatomical position: the camera looks from its front (+Z)", _rig.Camera.GlobalTransform.Basis.Z.Z > 0.95f);
        // Shown while a scan was chosen in the list, the list's own row for it is chosen, so that the scan's row can be pressed to go back.
        if (humerus != null)
        {
            SelectInList(humerus.Id);
            await Frames(3);
            string scansRow = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "";
            ShowWholeSkeleton();
            await Frames(3);
            string chosenRow = _tree.GetSelected()?.GetMetadata(0).AsString() ?? "";
            Check($"map: shown over a scan, the bone list's row for the whole skeleton is chosen, not the scan's (\"{scansRow}\", then \"{chosenRow}\")",
                scansRow.Length > 0 && scansRow != SkeletonEntry && _mapOnShow && chosenRow == SkeletonEntry);
        }
        // Its file is in metres: what is drawn over the view to be read off must say its true size, that of a grown man.
        bool rulersWere = _rulerSettings.Rulers;
        _rulerSettings.Rulers = true;
        await Frames(3);
        double tall = _mapMeshes.Values.Select(m => m.GlobalTransform * m.GetAabb()).Aggregate((a, b) => a.Merge(b)).Size.Y * Measure.ModelScale;
        double fromRulers = _rulers.WorkOutScale(out _) ? _rulers.ShownStep / _rulers.Step : 0;
        _rulerSettings.Rulers = rulersWere;
        Check($"map: its rulers, grid and scale bar go by its own units (metres): the skeleton is {tall:0} mm tall by them, with no warning",
            tall is > 1500 and < 2000 && System.Math.Abs(fromRulers * Measure.MillimetresPer(Measure.Unit) - Measure.ModelScale) < 1e-6 && !Measure.ScaleUnconfirmed && !_rulers.Unconfirmed);
        await Snapshot("map-01-whole");

        // Choosing a bone: lit, its card with its real scans.
        Vector2 HumerusOnScreen() => _rig.Camera.UnprojectPosition(_mapMeshes["humerus_l"].GlobalTransform * _mapMeshes["humerus_l"].GetAabb().GetCenter());
        if (!headless)
        {
            Check("map: pointing at a bone lights it", MapBoneAt(HumerusOnScreen()) == "humerus_l");
            MapHover(HumerusOnScreen());
            Check("map: the bone pointed at is lit", _mapHover == "humerus_l" && MaterialOf("humerus_l")?.AlbedoColor == MapHoverTint);
            MapTap(HumerusOnScreen());
        }
        else ChooseOnMap("humerus_l");
        await Frames(3);
        Check("map: a click chooses a bone: lit, its card lists its scans (the collection's), with Open; its row chosen in the list",
            _mapChosen == "humerus_l" && MaterialOf("humerus_l")?.AlbedoColor == MapTeal && _mapCard!.Visible
            && _mapCardRows!.FindChildren("*", "Button", true, false).OfType<Button>().Any(b => b.Text == "Open")
            && _tree.GetSelected()?.GetMetadata(0).AsString() == "humerus_l");
        Check("map: the card names the bone with its side, and the other side, with its scans",
            _mapCardRows!.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text == "Humerus (left)")
            && _mapCardRows.FindChildren("*", "Button", true, false).OfType<Button>().Any(b => b.Text == "Humerus (right)"));
        await Snapshot("map-02-humerus-chosen");

        // A bone the map lacks: ringed, and its card says so.
        ChooseOnMap("malleus_l");
        await Frames(3);
        Check("map: a bone the map lacks has its card: not in the map, and why; none of its scans yet",
            _mapCard!.Visible && _mapCardRows.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text == "Not in the map")
            && _mapCardRows.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text.Contains("ear ossicles")));
        if (!headless && skeleton.EntryOf("malleus_l") is { } malleus && MapScreenPoint(malleus.At) is { } ring)
        {
            _rig.ZoomTo(_subject!.GlobalTransform * new Vector3((float)malleus.At[0], (float)malleus.At[1], (float)malleus.At[2]), 0.2f);
            await Frames(30);
            Vector2? near = MapScreenPoint(malleus.At);
            Check("map: its ring is where it would sit, and a click on the ring chooses it", near is { } at && MissingRingAt(at + new Vector2(3f, 2f)).StartsWith("malleus_l") || near is { } at2 && MissingRingAt(at2).Length > 0);
            await Snapshot("map-03-missing-ringed");
            _rig.ResetView(snap: true);
        }

        // The sacrum and coccyx, two pieces; the coccyx's landmarks placed on the map.
        ChooseOnMap("coccyx");
        await Frames(3);
        Check("map: the coccyx is its own piece, chosen alone; its landmarks placed on the map are four points (base, two horns, apex)",
            _mapChosen == "coccyx" && MaterialOf("coccyx")?.AlbedoColor == MapTeal && MaterialOf("sacrum")?.AlbedoColor != MapTeal
            && skeleton.FeaturesOf("coccyx").Count() == 4);
        await Snapshot("map-04-coccyx-chosen");

        // Colour ▾.
        MapHover(null);
        SetMapColouring(MapColouring.OneColour);
        Check("map: Colour ▾ One colour: a bone with a scan and one without look alike", MaterialOf("humerus_l")?.AlbedoColor == MaterialOf("femur_r")?.AlbedoColor);
        SetMapColouring(MapColouring.HasScan);

        // A right-click: what can be done with the bone; no model's menu.
        if (!headless)
        {
            MapRightTap(HumerusOnScreen());
            await Frames(3);
            Check("map: a right-click on a bone offers Open its scan, Show in the list, Find more scans…; not the model's menu",
                _mapMenu!.Visible && _mapMenu.ItemCount == 3 && _mapMenu.GetItemText(0) == "Open its scan" && !_mapMenu.IsItemDisabled(0));
            _mapMenu.Hide();
        }

        // Opening a scan from the map, then coming back, both ways.
        OpenFromMap("humerus_l");
        await ScanShown();
        await Frames(3);
        Check("map: opening a bone's scan from the map shows it in place of the map; the map's bits go; the model's menu is back",
            _specimenOnShow?.Id == "humerus_l_kontny" && !_mapOnShow && !_mapTag!.Visible && !_wholeLegend!.Visible && !_mapCard.Visible && _modelMenuButton!.Visible && !_rightDock.Collapsed);
        BarChosen(BarShowOnMap);
        await Frames(3);
        Check("map: This scan › Show it on the whole skeleton shows the map with the scan's bone chosen, and ⤡ Back to the scan",
            _mapOnShow && _mapChosen == "humerus_l" && _mapBackButton!.Visible && humerus != null && _mapBackButton.Text.Contains(ScanTitle(humerus)));
        _mapBackButton!.EmitSignal(BaseButton.SignalName.Pressed);
        await ScanShown();
        await Frames(3);
        Check("map: ⤡ Back to … shows that scan again", _specimenOnShow?.Id == "humerus_l_kontny" && !_mapOnShow);
        InputEventKey control0 = new() { Keycode = Key.Key0, CtrlPressed = true, Pressed = true };
        bool keyed = BarKey(control0);
        await Frames(3);
        Check("map: Ctrl+0 shows the whole skeleton from anywhere", keyed && _mapOnShow);
        ChooseOnMap("femur_r");
        OpenFromMap("femur_r");
        await Frames(3);
        Check("map: opening a bone with no scan opens its row in the list, and the map stays", _mapOnShow && _tree.GetSelected()?.GetMetadata(0).AsString() == "femur_r");
        if (humerus != null) SelectInList(humerus.Id);
        await ScanShown();
        Check("map: a scan opened from the list leaves the map", !_mapOnShow && _specimenOnShow?.Id == "humerus_l_kontny");

        // The rest of G4: Find on a bone with no scan, and the three more uses (G4-where, G4-uses).
        await MapUsesSelfTest(Check, Frames);
    }

    /// <summary>The navigator at the top of the Skeleton panel (G4-nav, G4-nav-hand; answers 1, 5 and 6, D-267).</summary>
    private async Task NavigatorSelfTest(System.Action<string, bool> Check, System.Func<int, Task> Frames)
    {
        if (_leftDock.Collapsed) { _leftDock.Collapsed = false; await Frames(2); }
        if (_leftPage != LeftSkeleton) { _leftPage = LeftSkeleton; ApplyLeftPage(); await Frames(2); }
        NavigatorState kept = NavigatorState.Read(_nav.Write());
        _nav = new NavigatorState();
        ApplyNavigatorShape();
        Specimen? humerus = _pack!.Specimens.FirstOrDefault(s => s.Id == "humerus_l_kontny");
        if (humerus != null) SelectInList(humerus.Id);
        await ScanShown();
        for (int i = 0; i < 600 && _navRoot == null; i++) await Frames(1);
        await Frames(3);
        Check($"navigator: at the top of the Skeleton panel, the whole skeleton is read once and drawn, every one of its {_navMeshes.Count} bones its own part, each with points to point at",
            _navRoot != null && _navMeshes.Count == 228 && _navPoints.Values.All(p => p.Length > 0) && _navBox!.IsVisibleInTree() && _navBody!.Visible
            && _navBox.GetIndex() < _boneFind.GetIndex());
        int draws = _navDraws;
        await Frames(10);
        Check($"navigator: it is drawn only when what it shows changes, not every frame ({_navDraws - draws} draws in 10 frames)", _navDraws == draws);
        Check("navigator: the bone of the scan on show is lit; one with a scan light, one with none darker",
            (_navMeshes["humerus_l"].MaterialOverride as StandardMaterial3D)?.AlbedoColor == MapTeal
            && (_navMeshes["hip_bone_r"].MaterialOverride as StandardMaterial3D)?.AlbedoColor == MapIvory
            && (_navMeshes["femur_r"].MaterialOverride as StandardMaterial3D)?.AlbedoColor == MapGrey);
        // A bone's point nearest the eye: on its surface facing the viewer, where nothing else lies in front of it.
        Vector2 Front(string bone)
        {
            List<(Vector2 at, float depth)> others = _navPoints.Where(kv => kv.Key != bone).SelectMany(kv => kv.Value).Select(NavigatorScreen).ToList();
            // Of its points, the one furthest on the screen from any other bone's point lying nearer the eye than it.
            return _navPoints[bone].Select(NavigatorScreen)
                .OrderByDescending(p => others.Where(o => o.depth < p.depth).Select(o => o.at.DistanceTo(p.at)).DefaultIfEmpty(1e6f).Min()).First().at;
        }
        Vector2 Middle(string bone) => NavigatorScreen(_navMeshes[bone].GlobalTransform * _navMeshes[bone].GetAabb().GetCenter()).at;
        Check("navigator: one figure from the front: the body's left humerus on the right of the figure, its right femur on the left",
            Middle("humerus_l").X > _navPort!.Size.X * 0.5f && Middle("femur_r").X < _navPort.Size.X * 0.5f && _navCamera!.GlobalTransform.Basis.Z.Z > 0.95f);
        Check("navigator: pointing finds the bone under the pointer (the femur's middle, the skull's)", NavigatorBoneAt(Middle("femur_r")) == "femur_r" && NavigatorBoneAt(Middle("frontal")) == "frontal");
        SetNavigatorHover("femur_r");
        await Frames(2);
        Check("navigator: the bone pointed at is lit and named under the figure, with its scans",
            _navHoverLabel!.Text == "Femur (right) · no scan or model yet" && (_navMeshes["femur_r"].MaterialOverride as StandardMaterial3D)?.AlbedoColor == MapHoverTint);
        await Snapshot("map-00-navigator");
        NavigatorClick(Middle("femur_r"));
        await Frames(2);
        Check("navigator: a click on a bone with no scan opens its row in the list; the scan on show stays",
            _tree.GetSelected()?.GetMetadata(0).AsString() == "femur_r" && _specimenOnShow?.Id == "humerus_l_kontny");
        SetNavigatorHover("");
        _navSides!.On = 1;
        _nav.Back = true;
        await Frames(3);
        Check("navigator: Back shows it from behind: the left humerus now on the figure's left", Middle("humerus_l").X < _navPort.Size.X * 0.5f && _navCamera!.GlobalTransform.Basis.Z.Z < -0.95f);
        _nav.Back = false;
        SetNavigatorRegion(MapRegion.Hands);
        await Frames(3);
        Check($"navigator: Hands zooms to the hand of the scan's side (the left: {_nav.RegionSide}, {_navCamera!.Size:0.000} m high); the scaphoid is found there ({NavigatorBoneAt(Front("scaphoid_l"))})",
            _nav.RegionSide == Bones.Core.Side.Left && _navCamera.Size < 0.4f && NavigatorBoneAt(Front("scaphoid_l")) == "scaphoid_l");
        await Snapshot("map-00-navigator-hand");
        _nav.Zoom = 2f;
        _nav.Turn = 30f;
        string line = _nav.Write();
        SaveLayout();
        Check("navigator: its state is kept with the layout", line.Contains("hands") && line.Contains(";30;2"));
        SetNavigatorRegion(MapRegion.Whole);
        _nav.Folded = true;
        ApplyNavigatorShape();
        Check("navigator: ⌃ folds it to its heading", !_navBody!.Visible && !_navTools!.Visible);
        _nav.Folded = false;
        ShowWholeSkeleton("humerus_l");
        await Frames(3);
        Check("navigator: while the whole skeleton fills the view it is folded to \"In the view · ⤡ Back to …\"",
            !_navBody.Visible && _navInView!.Visible && _navBack!.Visible && _navBack.Text.StartsWith("⤡ Back to "));
        _navBack!.EmitSignal(BaseButton.SignalName.Pressed);
        await ScanShown();
        await Frames(3);
        Check("navigator: back to the scan, it is open again", _navBody.Visible && !_navInView!.Visible && _specimenOnShow?.Id == "humerus_l_kontny");
        _nav = kept;
        ApplyNavigatorShape();
    }
}
