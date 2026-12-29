// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// The whole skeleton as a map and a navigator (page G4, D-266, D-267): how
/// each bone looks on it, a bone's scans in its card's order, the scan a
/// click opens, the legend's counts, a region's bones, the navigator's state.
/// </summary>
public static class SkeletonMapTests
{
    public static void Run(ContentPack pack)
    {
        Check("map: a bone with a real scan, one with a generic model alone, one with neither, one the map lacks",
            SkeletonMap.LookOf(pack, "humerus_l") == MapBoneLook.HasScan && SkeletonMap.LookOf(pack, "humerus_r") == MapBoneLook.GenericModel
            && SkeletonMap.LookOf(pack, "coccyx") == MapBoneLook.NoScan
            && SkeletonMap.LookOf(pack, "malleus_l") == MapBoneLook.NotInMap && SkeletonMap.LookOf(pack, "tooth_28") == MapBoneLook.NotInMap);
        Check("map: an ignored scan does not count: its bone has its generic model alone on the map, and nothing when that is ignored too",
            SkeletonMap.LookOf(pack, "humerus_l", s => s.Id == "humerus_l_kontny") == MapBoneLook.GenericModel
            && SkeletonMap.LookOf(pack, "humerus_l", s => s.Bone == "humerus_l") == MapBoneLook.NoScan);
        (int has, int with, int none, int missing) = SkeletonMap.Counts(pack);
        Check($"map: the legend's counts are the collection's: {has} with a real scan, {with} with a generic model alone, {none} with neither yet, {missing} not in the map",
            has == pack.Bones.Count(b => pack.HasRealScan(b.Id)) && has + with == pack.BonesWithModel() && missing == 10 && has + with + none + missing == pack.Bones.Count);
        Check("map: a bone with a real scan or a generic model has a model; one with neither, or not in the map, has none",
            SkeletonMap.HasModel(MapBoneLook.HasScan) && SkeletonMap.HasModel(MapBoneLook.GenericModel) && !SkeletonMap.HasModel(MapBoneLook.NoScan) && !SkeletonMap.HasModel(MapBoneLook.NotInMap));
        Check("words: scans and generic models are each counted by their own name, at length and in short",
            ModelWords.Of(0, 0) == "none" && ModelWords.Of(1, 0) == "1 scan" && ModelWords.Of(4, 0) == "4 scans" && ModelWords.Of(0, 1) == "1 generic model"
            && ModelWords.Of(0, 6) == "6 generic models" && ModelWords.Of(1, 2) == "1 scan and 2 generic models"
            && ModelWords.Short(0, 0) == "none" && ModelWords.Short(4, 0) == "4 scans" && ModelWords.Short(0, 2) == "2 generic" && ModelWords.Short(1, 2) == "1 scan, 2 generic"
            && ModelWords.Of(pack.SpecimensOf("humerus_l")) == "1 scan and 1 generic model" && ModelWords.Short(pack.SpecimensOf("femur_r")) == "1 generic"
            && ModelWords.One(pack.SpecimensOf("humerus_l")[0]) == "scan" && ModelWords.One(pack.SpecimensOf("femur_r")[0]) == "generic model");

        Specimen own = new() { Id = "my_humerus", Bone = "humerus_l", Meshes = new SpecimenMeshes { Display = "my_humerus.ply" } };
        Specimen verify = new() { Id = "upper_arm_2", Bone = "humerus_l", Meshes = new SpecimenMeshes { Display = "upper arm 2.obj" } };
        ContentPack withOwn = pack.WithOwnScans(System.IO.Path.GetTempPath(), new[] { verify, own });
        List<Specimen> order = SkeletonMap.ScansOf(withOwn, "humerus_l", null, s => s.Id == "upper_arm_2");
        Check("map: a bone's card lists the collection's real scans first, then the person's own, then the generic model, then those to verify",
            order.Select(s => s.Id).SequenceEqual(new[] { "humerus_l_kontny", "my_humerus", "humerus_l_bp3d", "upper_arm_2" }));
        Check("map: a click opens the scan of that bone last opened, else the card's first: a real scan before the generic model; the generic model where there is no real scan; nothing for a bone with neither",
            SkeletonMap.ScanToOpen(withOwn, "humerus_l", "my_humerus")?.Id == "my_humerus"
            && SkeletonMap.ScanToOpen(withOwn, "humerus_l", "zygomatic_l_edelmers")?.Id == "humerus_l_kontny"
            && SkeletonMap.ScanToOpen(withOwn, "femur_r", "")?.Id == "femur_r_bp3d"
            && SkeletonMap.ScanToOpen(withOwn, "malleus_l", "") == null);
        List<Specimen> generic = pack.Specimens.Where(s => s.Generic).ToList();
        Check($"generic models: the collection's {generic.Count} are each said to be generic, not bone, from BodyParts3D under CC BY 4.0 with its credit; one bone or tooth each, every one of the map's",
            generic.Count >= 200 && generic.All(s => s.Provenance.Source.StartsWith("BodyParts3D (generic): ") && s.Provenance.Method.StartsWith("Generic model, not a scan of a real bone")
                && s.Provenance.Licence == "CC BY 4.0" && s.Provenance.Attribution.Contains("BodyParts3D") && pack.BoneById(s.Bone) != null && s.Review.Length == 0)
            // The coccyx is on the map, cut from BodyParts3D's sacrum, which holds it: it has no model of its own.
            && pack.Bones.Where(b => b.Id != "coccyx" && pack.Skeleton?.EntryOf(b.Id) is { Status: GenericSkeleton.Present }).All(b => pack.SpecimensOf(b.Id).Any(s => s.Generic)));
        Check("generic models: a generic model comes into the collection without the confirmation that it is real bone; anything else still needs it",
            !Bones.Core.Import.ImportRules.Problems(new Bones.Core.Import.ImportRequest { Generic = true, BoneId = "femur_l" }, pack).Any(p => p.Contains("real bone"))
            && Bones.Core.Import.ImportRules.Problems(new Bones.Core.Import.ImportRequest { BoneId = "femur_l" }, pack).Any(p => p.Contains("real bone")));
        Check("map: a bone with only the generic model is shown to have one; the pack lists it after the real scans",
            SkeletonMap.LookOf(pack, "femur_r") == MapBoneLook.GenericModel && pack.SpecimensOf("femur_r").All(s => s.Generic) && !pack.HasRealScan("femur_r")
            && pack.SpecimensOf("humerus_l").Select(s => s.Generic).SequenceEqual(new[] { false, true }) && pack.ReferenceSpecimen("humerus_l")?.Id == "humerus_l_kontny");
        Check("map: a node of the map is its bone; a node it lacks is none",
            pack.Skeleton is { } skeleton && SkeletonMap.BoneOfNode(skeleton, "coccyx") == "coccyx" && SkeletonMap.BoneOfNode(skeleton, "malleus_l") == "");

        List<string> hand = SkeletonMap.BonesOf(pack, MapRegion.Hands, Side.Left);
        List<string> foot = SkeletonMap.BonesOf(pack, MapRegion.Feet, Side.Right);
        List<string> skull = SkeletonMap.BonesOf(pack, MapRegion.Skull, Side.Left);
        Check($"map: a region's bones: the left hand's {hand.Count} (8 carpals, 5 metacarpals, 14 phalanges), the right foot's {foot.Count}, the skull with its teeth and ossicles ({skull.Count}), every tooth",
            hand.Count == 27 && hand.Contains("scaphoid_l") && !hand.Contains("scaphoid_r") && foot.Count == 26 && foot.All(b => b.EndsWith("_r"))
            && skull.Contains("malleus_r") && skull.Contains("tooth_48") && skull.Contains("mandible") && !skull.Contains("atlas")
            && SkeletonMap.BonesOf(pack, MapRegion.Teeth, Side.Left).Count == 32 && SkeletonMap.BonesOf(pack, MapRegion.Whole, Side.Left).Count == pack.Bones.Count);
        Check("map: a hand or a foot is zoomed to the scan's side, else the side last chosen, else the left",
            SkeletonMap.SideFor(Side.Right, Side.Left) == Side.Right && SkeletonMap.SideFor(Side.Midline, Side.Right) == Side.Right && SkeletonMap.SideFor(Side.Midline, Side.Midline) == Side.Left);

        NavigatorState state = new() { Folded = true, Back = true, Region = MapRegion.Hands, RegionSide = Side.Right, Turn = 30f, Zoom = 2.5f };
        NavigatorState again = NavigatorState.Read(state.Write());
        Check($"map: the navigator's state is kept as a line and read back ({state.Write()})",
            again.Folded && again.Back && again.Region == MapRegion.Hands && again.RegionSide == Side.Right && again.Turn == 30f && again.Zoom == 2.5f);
        NavigatorState odd = NavigatorState.Read("open;front;nowhere;left;500;40");
        Check("map: the navigator's turn wraps within half a turn each way; its zoom stays within 1 to 8; what is not understood starts as new",
            odd.Region == MapRegion.Whole && odd.Turn == 140f && odd.Zoom == NavigatorState.MostZoom && NavigatorState.Read("").Zoom == 1f
            && new NavigatorState { Back = true, Turn = 30f }.Facing == -150f && NavigatorState.Wrap(-190f) == 170f);
    }
}
