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
/// Self-test of the collection's generic models (D-300): BodyParts3D's model
/// of each bone and tooth, listed under its bone after the real scans, always
/// called generic, opened from the whole skeleton where a bone has no real
/// scan, left out of study and of the counts of scanned bones. The other
/// checks run on the collection's real scans alone.
/// </summary>
public partial class Main
{
    /// <summary>The self-test's older checks were written for a collection of real scans only: they run with the generic models hidden.</summary>
    private bool _genericHiddenForChecks;

    private async Task GenericModelsSelfTest(System.Action<string, bool> Check)
    {
        bool wasHidden = _genericHiddenForChecks;
        _genericHiddenForChecks = false;
        try
        {
            LoadPack();
            FillBoneListNow();
            await Frames(2);
            ContentPack pack = _pack!;
            List<Specimen> generic = pack.Specimens.Where(s => s.Generic).ToList();
            Check($"generic models: the collection carries BodyParts3D's model of each bone and tooth ({generic.Count}), none of them counted as a scanned bone ({pack.BonesScannedInPack()} scanned)",
                generic.Count >= 200 && pack.BonesScannedInPack() == pack.Bones.Count(b => pack.SpecimensOf(b.Id).Any(s => !s.Generic && !pack.IsOwn(s))));

            // The bone list: a bone with a real scan lists it first, then its generic model; one with only the generic model opens it from its own row.
            TreeItem? humerus = RowWith("humerus_l");
            List<string> under = new();
            for (TreeItem? child = humerus?.GetFirstChild(); child != null; child = child.GetNext()) under.Add(child.GetText(0));
            TreeItem? femur = RowWith("femur_r");
            Check($"generic models: in the bone list a bone's real scan comes first and its generic model after, called generic ({string.Join(" | ", under)})",
                under.Count == 2 && under[0].Contains("Andreas Kontny") && under[1].StartsWith("generic model, not bone") && under[1].Contains("BodyParts3D")
                && femur != null && femur.GetChildCount() == 0);

            // The whole skeleton as the way to every bone: a click opens the real scan where there is one, else the generic model.
            ShowWholeSkeleton("femur_r");
            await Frames(2);
            bool mapCard = _mapOnShow && _mapChosen == "femur_r";
            (int has, int none, int missing) = SkeletonMap.Counts(pack, s => _marks.IsIgnored(s.Id));
            OpenFromMap("femur_r");
            await ScanShown();
            await ViewSettled();
            bool femurOpened = _specimenOnShow?.Id == "femur_r_bp3d" && !_mapOnShow && _subject != null && _statusLabel.Text.Contains("generic model, not bone");
            await Snapshot("generic-1-femur-from-the-map");
            ShowWholeSkeleton("humerus_l");
            await Frames(2);
            OpenFromMap("humerus_l");
            await ScanShown();
            await Frames(2);
            bool humerusOpened = _specimenOnShow?.Id == "humerus_l_kontny";
            ShowWholeSkeleton("coccyx");
            await Frames(2);
            OpenFromMap("coccyx");
            await Frames(2);
            bool coccyxRow = _specimenOnShow == null || _specimenOnShow.Bone != "coccyx";
            Check($"generic models: from the whole skeleton a bone opens its real scan where it has one (the humerus), else its generic model (the femur), shown as generic; a bone with neither opens its row (the coccyx); the legend still counts real scans ({has} with a scan, {none} with none yet)",
                mapCard && femurOpened && humerusOpened && coccyxRow && has == pack.Bones.Count(b => pack.HasRealScan(b.Id)) && has + none + missing == pack.Bones.Count);

            // Startup: the whole skeleton, its row first in the list, with the generic models there.
            StartOnWholeSkeleton();
            await Frames(3);
            bool start = _mapOnShow && _tree.GetRoot()?.GetFirstChild()?.GetMetadata(0).AsString() == SkeletonEntry;
            await Snapshot("generic-2-start");
            Check("generic models: Bones still opens on the whole skeleton, its row first in the bone list", start);

            // Study and sources.
            OpenColourCodes();
            await Frames(2);
            string counted = _coloursWindow.CountListed("BodyParts3D"), real = _coloursWindow.CountListed("UNCG Imaging Lab");
            _coloursWindow.Hide();
            Check($"generic models: the Colour codes window counts a source's generic models by that name, not as scans (BodyParts3D: {counted}; UNCG Imaging Lab: {real})",
                counted == $"{generic.Count} generic models" && real == "2 scans");

            Check("generic models: study uses real scans only, never a generic model",
                StudyScanSources().All(s => !s.Specimen.Generic) && StudyScanSources().Count > 0);
            OpenSources();
            await Frames(2);
            bool credited = _sourcesWindow.HeadingOf("collection")?.Text.Contains($"({pack.Specimens.Count(s => !s.Generic && !pack.IsOwn(s))})") == true
                && _sourcesWindow.TextOf("skeleton").Contains($"({generic.Count})") && _sourcesWindow.TextOf("skeleton").Contains("not scans of real bone");
            _sourcesWindow.Hide();
            Check("generic models: Sources and licences lists the real scans apart, and credits the generic models with the whole skeleton (BodyParts3D, CC BY 4.0)", credited);
        }
        finally
        {
            _genericHiddenForChecks = wasHidden;
            LoadPack();
            FillBoneListNow();
            ShowTestShape();
        }
    }
}
