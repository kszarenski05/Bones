// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bones.Core;

/// <summary>
/// How a bone looks on the whole skeleton: one with a real scan, one with a
/// generic model (D-315: there to open and to study, as a scan is), one with
/// neither yet, one the map lacks.
/// </summary>
public enum MapBoneLook { HasScan, GenericModel, NoScan, NotInMap }

/// <summary>What the whole skeleton is coloured by (Colour ▾ on its title line; D-266, D-267).</summary>
public enum MapColouring { HasScan, OneColour, ColourCodes, Results }

/// <summary>The navigator's zoom: the whole figure, or a region where bones are small (D-267).</summary>
public enum MapRegion { Whole, Skull, Teeth, Hands, Feet }

/// <summary>
/// The whole skeleton as a map and a navigator (page G4, D-266, D-267): what
/// each bone looks like on it, a bone's real scans in the order its card lists
/// them, the counts its legend gives, the bones of a region the navigator
/// zooms to, and the navigator's own state kept with the layout. Engine-free:
/// the window draws what this says. The map is never a scan (hard rule 2,
/// D-144): nothing here measures or studies it.
/// </summary>
public static class SkeletonMap
{
    /// <summary>A bone of the pack on the map: has it a real scan, a generic model, neither yet, or does the map lack it.</summary>
    public static MapBoneLook LookOf(ContentPack pack, string boneId, Func<Specimen, bool>? ignored = null)
    {
        if (pack.Skeleton?.EntryOf(boneId) is { Status: GenericSkeleton.Missing }) return MapBoneLook.NotInMap;
        List<Specimen> there = pack.SpecimensOf(boneId).Where(s => ignored == null || !ignored(s)).ToList();
        return there.Any(s => !s.Generic) ? MapBoneLook.HasScan : there.Count > 0 ? MapBoneLook.GenericModel : MapBoneLook.NoScan;
    }

    /// <summary>Whether there is something to open and to study of a bone that looks so: a real scan or a generic model.</summary>
    public static bool HasModel(MapBoneLook look) => look is MapBoneLook.HasScan or MapBoneLook.GenericModel;

    /// <summary>
    /// A bone's scans in the order its card lists them (D-266, G4-pick):
    /// the collection's real scans first, then the person's own, then generic
    /// models (D-300), then those still to be verified; each part in the order
    /// the pack keeps them. Ignored scans are left out.
    /// </summary>
    public static List<Specimen> ScansOf(ContentPack pack, string boneId, Func<Specimen, bool>? ignored = null, Func<Specimen, bool>? toVerify = null)
    {
        List<Specimen> scans = pack.SpecimensOf(boneId).Where(s => ignored == null || !ignored(s)).ToList();
        bool Verify(Specimen s) => toVerify != null && toVerify(s);
        return scans.Where(s => !pack.IsOwn(s) && !Verify(s) && !s.Generic)
            .Concat(scans.Where(s => pack.IsOwn(s) && !Verify(s) && !s.Generic))
            .Concat(scans.Where(s => s.Generic && !Verify(s)))
            .Concat(scans.Where(Verify))
            .ToList();
    }

    /// <summary>
    /// The scan a click on a bone opens (answer 5, D-267): the one of
    /// that bone last opened, if it is still there; else the first its card lists.
    /// Null for a bone with no scan.
    /// </summary>
    public static Specimen? ScanToOpen(ContentPack pack, string boneId, string lastOpened, Func<Specimen, bool>? ignored = null, Func<Specimen, bool>? toVerify = null)
    {
        List<Specimen> scans = ScansOf(pack, boneId, ignored, toVerify);
        return scans.FirstOrDefault(s => s.Id == lastOpened) ?? scans.FirstOrDefault();
    }

    /// <summary>The legend's counts: bones and teeth with a real scan, with a generic model, with neither yet, and those the map lacks.</summary>
    public static (int hasScan, int generic, int none, int notInMap) Counts(ContentPack pack, Func<Specimen, bool>? ignored = null)
    {
        int has = 0, generic = 0, none = 0, missing = 0;
        foreach (Bone bone in pack.Bones)
        {
            switch (LookOf(pack, bone.Id, ignored))
            {
                case MapBoneLook.HasScan: has++; break;
                case MapBoneLook.GenericModel: generic++; break;
                case MapBoneLook.NoScan: none++; break;
                default: missing++; break;
            }
        }
        return (has, generic, none, missing);
    }

    /// <summary>The pack's bone drawn by a node of the map, if any.</summary>
    public static string BoneOfNode(GenericSkeleton skeleton, string node) =>
        skeleton.Bones.FirstOrDefault(b => b.Status == GenericSkeleton.Present && b.Node == node)?.Bone ?? "";

    /// <summary>
    /// The bones a region of the navigator zooms to (D-267, G4-nav-hand): the
    /// skull with its teeth, ear ossicles and hyoid; the teeth alone; a hand or
    /// a foot of one side (the carpals, metacarpals and phalanges; the tarsals,
    /// metatarsals and phalanges). Whole is every bone.
    /// </summary>
    public static List<string> BonesOf(ContentPack pack, MapRegion region, Side side)
    {
        static bool Any(Bone b, params string[] groups) => b.Groups.Any(groups.Contains);
        bool OfSide(Bone b) => b.Side == side;
        IEnumerable<Bone> bones = region switch
        {
            MapRegion.Skull => pack.Bones.Where(b => Any(b, "neurocranium", "viscerocranium", "ossicles", "upper_teeth", "lower_teeth", "hyoid")),
            MapRegion.Teeth => pack.Bones.Where(b => b.Kind == BoneKind.Tooth),
            MapRegion.Hands => pack.Bones.Where(b => Any(b, "carpals", "metacarpals", "hand_phalanges") && OfSide(b)),
            MapRegion.Feet => pack.Bones.Where(b => Any(b, "tarsals", "metatarsals", "foot_phalanges") && OfSide(b)),
            _ => pack.Bones,
        };
        return bones.Select(b => b.Id).ToList();
    }

    /// <summary>
    /// The side a hand or a foot is zoomed to (the reading of D-267): the side of
    /// the scan on show, else the side last chosen, else the left.
    /// </summary>
    public static Side SideFor(Side scanOnShow, Side lastChosen) =>
        scanOnShow is Side.Left or Side.Right ? scanOnShow : lastChosen is Side.Left or Side.Right ? lastChosen : Side.Left;
}

/// <summary>
/// The navigator at the top of the Skeleton panel, as the person left it
/// (the reading of D-267): folded or not, Front or Back, its region and side,
/// how far it is turned about the upright and zoomed. Kept with the layout as
/// one short line of words.
/// </summary>
public sealed class NavigatorState
{
    public bool Folded { get; set; }
    public bool Back { get; set; }
    public MapRegion Region { get; set; } = MapRegion.Whole;
    public Side RegionSide { get; set; } = Side.Left;
    /// <summary>Turned about the upright only, in degrees (-180 to 180), so that it never ends upside down.</summary>
    public float Turn { get; set; }
    /// <summary>Zoomed in by the wheel: 1 shows the region whole, up to 8.</summary>
    public float Zoom { get; set; } = 1f;

    public const float MostZoom = 8f;

    /// <summary>A turn kept within -180 to 180 degrees.</summary>
    public static float Wrap(float degrees)
    {
        float d = degrees % 360f;
        if (d > 180f) d -= 360f;
        if (d <= -180f) d += 360f;
        return d;
    }

    /// <summary>The view faced, as the figure's Front/Back says, plus the turn: 0 from the front, 180 from behind.</summary>
    public float Facing => Wrap((Back ? 180f : 0f) + Turn);

    public string Write() => string.Join(";",
        Folded ? "folded" : "open",
        Back ? "back" : "front",
        Region.ToString().ToLowerInvariant(),
        RegionSide == Side.Right ? "right" : "left",
        Turn.ToString("0.#", CultureInfo.InvariantCulture),
        Zoom.ToString("0.##", CultureInfo.InvariantCulture));

    /// <summary>What <see cref="Write"/> gave; anything not understood is left as it starts.</summary>
    public static NavigatorState Read(string text)
    {
        NavigatorState state = new();
        string[] parts = (text ?? "").Split(';');
        if (parts.Length > 0) state.Folded = parts[0] == "folded";
        if (parts.Length > 1) state.Back = parts[1] == "back";
        if (parts.Length > 2 && Enum.TryParse(parts[2], true, out MapRegion region)) state.Region = region;
        if (parts.Length > 3) state.RegionSide = parts[3] == "right" ? Side.Right : Side.Left;
        if (parts.Length > 4 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float turn)) state.Turn = Wrap(turn);
        if (parts.Length > 5 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float zoom)) state.Zoom = Math.Clamp(zoom, 1f, MostZoom);
        return state;
    }
}
