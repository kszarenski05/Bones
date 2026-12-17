// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// View panels, step three, part three (VP-3c; answer of
/// 2026-12-03, "Every panel", D-229): a view panel's own Display. The
/// panel's menu › Display holds As the main view (on as a panel opens),
/// then the right edge's Surface (As scanned, Plain bone, See-through),
/// Relief (Off, Soft, Strong) and Colour map (None, Curvature, Thickness),
/// for that panel alone, in any panel.
///
/// As the main view, a panel of the scan on show draws its meshes with the
/// main view's own materials, as it always has; another scan's panel draws
/// that scan in the main view's surface and works out the main view's map
/// for it. With a look of its own, a panel draws the scan's meshes with
/// the materials of its surface (cut by a section of the scan on show, as
/// the main view's are; another scan is never cut), leaves out the main
/// view's colour map unless it is the one it wants, lays its own map over
/// the scan (worked out on the long-work threads, or read back from the
/// computer, at the main view's level of detail and in the main view's map
/// look), and darkens hollows by its own relief.
/// </summary>
public partial class Main
{
    private const int BarPanelAsMain = 20292, BarPanelSurface = 20264, BarPanelRelief = 20267, BarPanelMap = 20286;
    private int _panelDisplayMenu = -1;

    /// <summary>A view panel's display: as the main view, or its own surface, relief and colour map, and the map it draws itself.</summary>
    private sealed class PanelDisplay
    {
        public bool AsMain = true;
        public SurfaceMode Surface = SurfaceMode.AsScanned;
        public Relief Relief = Relief.Soft;
        public ColourMap Map = ColourMap.None;
        /// <summary>The colour map the panel draws itself (not the main view's), what it was drawn with, and its materials for each mesh of the scan.</summary>
        public MapFigures? MapDrawn;
        public string MapKey = "";
        public readonly Dictionary<ulong, Material?[]> MapParts = new();
    }

    private readonly Dictionary<ViewPanel, PanelDisplay> _panelDisplays = new();
    /// <summary>Maps worked out for the panels' own colour maps, kept while a panel draws them.</summary>
    private readonly List<MapFigures> _panelMaps = new();
    private readonly List<(SurfaceGraph Surface, ColourMap Kind, SurfaceCurvature.Detail Detail, Task<MapFigures> Task, CancellationTokenSource Cancel)> _panelMapWork = new();
    /// <summary>Maps that could not be worked out for a panel: not tried again for that surface.</summary>
    private readonly List<(SurfaceGraph Surface, ColourMap Kind, SurfaceCurvature.Detail Detail)> _panelMapFailed = new();
    /// <summary>The plain bone tone, one material for every panel (a new one each frame would draw them each frame).</summary>
    private StandardMaterial3D? _panelPlain;

    /// <summary>A new panel's display: as the main view, with the panel asking the window how to draw the scan's meshes, its own map and its relief.</summary>
    private void GiveDisplay(ViewPanel panel, PanelDisplay? like = null)
    {
        PanelDisplay display = new();
        if (like != null)
        {
            display.AsMain = like.AsMain;
            display.Surface = like.Surface;
            display.Relief = like.Relief;
            display.Map = like.Map;
        }
        _panelDisplays[panel] = display;
        panel.OwnLook = mesh => PanelMeshLook(panel, mesh);
        panel.OwnOverlay = mesh => _panelDisplays.TryGetValue(panel, out PanelDisplay? d) && d.MapParts.TryGetValue(mesh.GetInstanceId(), out Material?[]? parts) ? parts : null;
        panel.OwnRelief = () => _panelDisplays.TryGetValue(panel, out PanelDisplay? d) && !d.AsMain ? ReliefLook(d.Relief) : null;
    }

    private PanelDisplay DisplayOf(ViewPanel panel)
    {
        if (!_panelDisplays.TryGetValue(panel, out PanelDisplay? display)) _panelDisplays[panel] = display = new PanelDisplay();
        return display;
    }

    /// <summary>What a panel draws now: the main view's surface, relief and map, or its own.</summary>
    private (SurfaceMode Surface, Relief Relief, ColourMap Map) PanelLook(PanelDisplay display) =>
        display.AsMain ? (_surfaceMode, _relief, _colourMap) : (display.Surface, display.Relief, display.Map);

    /// <summary>Contact shading for a relief, as the main view sets it (ApplyRelief).</summary>
    private static (bool On, float Intensity, float Power, float LightAffect) ReliefLook(Relief relief) => relief switch
    {
        // Soft now darkens hollows under the main light too, a little: on the even light alone (18 % of the light) it could not be seen (found 2026-12-10).
        Relief.Off => (false, 8f, 1.5f, 0f),
        Relief.Strong => (true, 24f, 2f, 1f),
        _ => (true, 8f, 1.5f, 0.6f),
    };

    private StandardMaterial3D PlainForPanels() => _panelPlain ??= NeutralMaterial();

    private static GeometryInstance3D.ShadowCastingSetting ShadowsOf(SurfaceMode mode) =>
        mode == SurfaceMode.SeeThrough ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;

    /// <summary>
    /// How a panel draws a mesh of its scan: null as the main view draws it.
    /// Another scan's meshes are drawn as scanned, in the surface the panel
    /// shows (the main view's, as the main view), never cut. With a look of
    /// its own, a panel of the scan on show draws the scan's meshes in its
    /// surface (cut by a section, as the main view's), leaves out the main
    /// view's colour map unless it is the one it wants, and draws the main
    /// view's other aids (the triangles, the inside faces) as they are.
    /// </summary>
    private ViewPanel.MeshLook? PanelMeshLook(ViewPanel panel, MeshInstance3D mesh)
    {
        if (!_panelDisplays.TryGetValue(panel, out PanelDisplay? display)) return null;
        if (HeldOf(panel) != null)
        {
            SurfaceMode mode = display.AsMain ? _surfaceMode : display.Surface;
            if (mode == SurfaceMode.AsScanned) return null;
            return new ViewPanel.MeshLook(false, mode == SurfaceMode.PlainBone ? PlainForPanels() : SeeThroughMaterial(cut: false), null, ShadowsOf(mode));
        }
        if (display.AsMain) return null;
        if (mesh.HasMeta(DrawnAidMark))
            return mesh.Name == ColourMapName && display.Map != _colourMap ? new ViewPanel.MeshLook(true, null, null, GeometryInstance3D.ShadowCastingSetting.Off) : null;
        if (display.Surface == _surfaceMode) return null;
        Material? material = display.Surface switch
        {
            SurfaceMode.PlainBone => PlainForPanels(),
            SurfaceMode.SeeThrough => SeeThroughMaterial(),
            _ => AsScannedOf(mesh),
        };
        Material?[]? parts = null;
        if (_section != null)
        {
            // A section is the scan's: it cuts the scan in every view, the panel's own surface too.
            if (material is BaseMaterial3D whole) material = ClippedCopy(whole);
            else if (material == null && mesh.Mesh != null)
                parts = Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Select(s => mesh.Mesh.SurfaceGetMaterial(s) is BaseMaterial3D own ? ClippedCopy(own) : null).ToArray();
        }
        return new ViewPanel.MeshLook(false, material, parts, ShadowsOf(display.Surface));
    }

    /// <summary>What a mesh of the scan on show was drawn with as scanned: kept with it when the surface was first chosen, else what it is drawn with now.</summary>
    private static Material? AsScannedOf(MeshInstance3D mesh)
    {
        if (!mesh.HasMeta(AsScannedMark)) return mesh.MaterialOverride;
        Variant kept = mesh.GetMeta(AsScannedMark);
        return kept.VariantType == Variant.Type.Object ? kept.As<Material>() : null;
    }

    /// <summary>The colour map a panel draws itself: another scan's is always its own; the scan on show's only when the panel wants another map than the main view's.</summary>
    private ColourMap OwnMapOf(PanelDisplay display, bool otherScan)
    {
        if (otherScan) return display.AsMain ? _colourMap : display.Map;
        return display.AsMain || display.Map == _colourMap ? ColourMap.None : display.Map;
    }

    /// <summary>
    /// Each frame: each panel's own colour map got ready and laid over its
    /// scan (the scan's surface first, then the map, read back from the
    /// computer when kept, else worked out on the long-work threads); maps
    /// finished are taken in; work no panel wants any more is stopped.
    /// </summary>
    private void PollPanelDisplays()
    {
        for (int i = _panelMapWork.Count - 1; i >= 0; i--)
        {
            var work = _panelMapWork[i];
            if (!work.Task.IsCompleted) continue;
            _panelMapWork.RemoveAt(i);
            if (work.Task.IsCompletedSuccessfully) _panelMaps.Add(work.Task.Result);
            else if (!work.Task.IsCanceled)
            {
                _panelMapFailed.Add((work.Surface, work.Kind, work.Detail));
                GD.PrintErr("A view panel's colour map could not be worked out: " + (work.Task.Exception?.GetBaseException().Message ?? ""));
            }
        }
        List<(SurfaceGraph Surface, ColourMap Kind, SurfaceCurvature.Detail Detail)> wanted = new();
        foreach (ViewPanel panel in _viewPanels)
        {
            if (!_panelDisplays.TryGetValue(panel, out PanelDisplay? display)) continue;
            HeldScan? held = HeldOf(panel);
            ColourMap kind = OwnMapOf(display, held != null);
            SurfaceGraph? surface = null;
            if (kind != ColourMap.None)
            {
                if (held != null)
                {
                    if (held.IsReady && held.Surface == null) EnsureHeldSurface(held);
                    surface = held.IsReady ? held.Surface : null;
                }
                else if (_subject != null && _meshes.Count > 0)
                {
                    if (_surfaceFor != _subject || _surface == null) EnsureSurface();
                    else surface = _surface;
                }
            }
            if (surface == null)
            {
                ForgetPanelMap(panel, display);
                continue;
            }
            SurfaceCurvature.Detail detail = _mapDetail;
            wanted.Add((surface, kind, detail));
            MapFigures? figures = PanelMapFigures(surface, kind, detail, held);
            if (figures == null)
            {
                // The map wanted is being worked out: none is drawn meanwhile (an old one would be another map).
                if (display.MapDrawn is { } drawn && !(drawn.Surface == surface && drawn.Kind == kind)) ForgetPanelMap(panel, display);
                continue;
            }
            double scale = held != null ? held.Model?.Product.Scale?.Factor ?? 1.0 : Measure.ModelScale;
            float radius = held?.Radius ?? _subjectRadius;
            string key = LookOf(kind).ToText() + "|" + scale.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + radius.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (display.MapDrawn == figures && display.MapKey == key) continue;
            DrawPanelMap(panel, display, figures, held, scale, radius, key);
        }
        // Work no panel wants any more stops; maps no panel draws any more go.
        for (int i = _panelMapWork.Count - 1; i >= 0; i--)
        {
            var work = _panelMapWork[i];
            if (wanted.Any(w => SameMap(w.Surface, w.Kind, w.Detail, work.Surface, work.Kind, work.Detail))) continue;
            work.Cancel.Cancel();
            _panelMapWork.RemoveAt(i);
        }
        // A map no panel draws any more joins the maps kept in a sitting, for the main view or a panel to take up again.
        foreach (MapFigures done in _panelMaps.Where(m => !_panelDisplays.Values.Any(d => d.MapDrawn == m)).ToList())
        {
            _panelMaps.Remove(done);
            if (_maps.Contains(done)) continue;
            _maps.Add(done);
            while (_maps.Count > MapsKept) _maps.RemoveAt(0);
        }
    }

    private static bool SameMap(SurfaceGraph surfaceA, ColourMap kindA, SurfaceCurvature.Detail detailA, SurfaceGraph surfaceB, ColourMap kindB, SurfaceCurvature.Detail detailB) =>
        surfaceA == surfaceB && kindA == kindB && (kindA != ColourMap.Curvature || detailA == detailB);

    /// <summary>A map for a panel: the main view's when it has it, one worked out for a panel already, or null while it is worked out (started here).</summary>
    private MapFigures? PanelMapFigures(SurfaceGraph surface, ColourMap kind, SurfaceCurvature.Detail detail, HeldScan? held)
    {
        if (_maps.FirstOrDefault(m => SameMap(m.Surface, m.Kind, m.Detail, surface, kind, detail)) is { } kept) return kept;
        if (_panelMaps.FirstOrDefault(m => SameMap(m.Surface, m.Kind, m.Detail, surface, kind, detail)) is { } made) return made;
        if (_panelMapFailed.Any(f => SameMap(f.Surface, f.Kind, f.Detail, surface, kind, detail))) return null;
        if (_panelMapWork.Any(w => SameMap(w.Surface, w.Kind, w.Detail, surface, kind, detail))) return null;
        List<(int Mesh, int Part, int First, int Count)> parts = MapPartsOf(held != null ? held.Meshes : _meshes);
        string folder = MapStoreFolder(), scanId = held?.Specimen.Id ?? _specimenOnShow?.Id ?? "";
        CancellationTokenSource cancel = new();
        CancellationToken token = cancel.Token;
        _panelMapWork.Add((surface, kind, detail, LongWork.Start(() => MakeMap(surface, kind, detail, parts, folder, scanId, token), token), cancel));
        return null;
    }

    /// <summary>Lay a map over a panel's scan: a material for each part, in the map's look and the scan's own units and size; cut by a section only on the scan on show.</summary>
    private void DrawPanelMap(ViewPanel panel, PanelDisplay display, MapFigures figures, HeldScan? held, double scale, float radius, string key)
    {
        display.MapParts.Clear();
        EnsureMapTextures(figures, held?.Specimen.Id ?? _specimenOnShow?.Id ?? "");
        List<MeshInstance3D> meshes = held != null ? held.Meshes : _meshes;
        for (int k = 0; k < figures.Parts.Count; k++)
        {
            (int meshAt, int part, _, _) = figures.Parts[k];
            if (meshAt >= meshes.Count || !IsInstanceValid(meshes[meshAt]) || meshes[meshAt].Mesh is not { } mesh) continue;
            ulong id = meshes[meshAt].GetInstanceId();
            if (!display.MapParts.TryGetValue(id, out Material?[]? parts)) display.MapParts[id] = parts = new Material?[mesh.GetSurfaceCount()];
            if (part < parts.Length) parts[part] = MapPartMaterial(figures, k, radius, scale, cut: held == null);
        }
        display.MapDrawn = figures;
        display.MapKey = key;
        panel.Due();
    }

    private static void ForgetPanelMap(ViewPanel panel, PanelDisplay display)
    {
        if (display.MapDrawn == null && display.MapParts.Count == 0) return;
        display.MapParts.Clear();
        display.MapDrawn = null;
        display.MapKey = "";
        panel.Due();
    }

    /// <summary>The panel's menu › Display's lines: As the main view, then its surface, relief and colour map (what the panel draws now ticked).</summary>
    private List<BarLine> PanelDisplayLines()
    {
        ViewPanel? panel = _panelForMenu is { } chosen && _viewPanels.Contains(chosen) ? chosen : null;
        PanelDisplay display = panel != null ? DisplayOf(panel) : new PanelDisplay();
        (SurfaceMode surface, Relief relief, ColourMap map) = PanelLook(display);
        bool none = panel == null, other = panel != null && HeldOf(panel) != null;
        string scan = other ? "the other scan" : "the scan";
        return new List<BarLine>
        {
            BarLine.Tick(BarPanelAsMain, "As the main view", display.AsMain,
                $"Draw {scan} in this panel as the main view draws its scan: the same surface, relief and colour map, following it as it changes. Choosing any line below gives the panel a look of its own", disabled: none),
            BarLine.Heading("Surface"),
            BarLine.OneOf(BarPanelSurface + (int)SurfaceMode.AsScanned, "As scanned", surface == SurfaceMode.AsScanned, "In this panel: the scan's own colour, where it has one", disabled: none),
            BarLine.OneOf(BarPanelSurface + (int)SurfaceMode.PlainBone, "Plain bone", surface == SurfaceMode.PlainBone, "In this panel: one plain tone with the scan's colour left off, so that only the shape shows", disabled: none),
            BarLine.OneOf(BarPanelSurface + (int)SurfaceMode.SeeThrough, "See-through", surface == SurfaceMode.SeeThrough,
                "In this panel: the bone as a faint shell, to see canals, openings and hollows through it. Features stay solid", disabled: none),
            BarLine.Heading("Relief"),
            BarLine.OneOf(BarPanelRelief + (int)Relief.Off, "Off", relief == Relief.Off, "In this panel: no darkening of hollows, the light alone shapes the bone", disabled: none),
            BarLine.OneOf(BarPanelRelief + (int)Relief.Soft, "Soft", relief == Relief.Soft, "In this panel: hollows and creases a little darker", disabled: none),
            BarLine.OneOf(BarPanelRelief + (int)Relief.Strong, "Strong", relief == Relief.Strong, "In this panel: hollows, pits and creases much darker, to bring out muscle markings, sutures and pitting", disabled: none),
            BarLine.Heading("Colour map"),
            BarLine.OneOf(BarPanelMap + (int)ColourMap.None, "None", map == ColourMap.None, "In this panel: no colour map, the bone as its surface draws it", disabled: none),
            BarLine.OneOf(BarPanelMap + (int)ColourMap.Curvature, "Curvature", map == ColourMap.Curvature,
                $"In this panel: {scan} tinted by how it curves at each point, red where it bulges, blue where it is hollow, at the main view's level of detail and in its map's colours. Its key is on the right edge while the main view shows a curvature map", disabled: none),
            BarLine.OneOf(BarPanelMap + (int)ColourMap.Thickness, "Thickness", map == ColourMap.Thickness,
                $"In this panel: {scan} tinted by how thick it is at each point, pale where thin, dark where thick, in the main view's map colours. Its key is on the right edge while the main view shows a thickness map", disabled: none),
        };
    }

    /// <summary>A line of a panel's Display chosen: As the main view switched, or the panel's own surface, relief or colour map (starting from the main view's look when it had none of its own).</summary>
    private void PanelDisplayChosen(ViewPanel panel, int id)
    {
        PanelDisplay display = DisplayOf(panel);
        if (id == BarPanelAsMain)
        {
            if (!display.AsMain)
            {
                display.AsMain = true;
            }
            else
            {
                // Its own look from now on, starting as the main view's is.
                (display.Surface, display.Relief, display.Map) = (_surfaceMode, _relief, _colourMap);
                display.AsMain = false;
            }
        }
        else
        {
            if (display.AsMain) (display.Surface, display.Relief, display.Map) = (_surfaceMode, _relief, _colourMap);
            display.AsMain = false;
            if (id >= BarPanelSurface && id < BarPanelSurface + 3) display.Surface = (SurfaceMode)(id - BarPanelSurface);
            else if (id >= BarPanelRelief && id < BarPanelRelief + 3) display.Relief = (Relief)(id - BarPanelRelief);
            else if (id >= BarPanelMap && id < BarPanelMap + 3) display.Map = (ColourMap)(id - BarPanelMap);
        }
        panel.Due();
    }
}
