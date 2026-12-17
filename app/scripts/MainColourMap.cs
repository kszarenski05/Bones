// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Colour maps (stage 4 of the viewer plan): the bone tinted by a figure
/// worked out at every point of its surface, with a key at the left edge
/// of the view. Curvature (V-04): red where the surface bulges (crests,
/// tubercles, condyles), blue where it is hollow (fossae, grooves,
/// notches), grey where it is flat. Thickness (V-14): pale where the bone
/// is thin, dark blue where it is thick, straight through it. The figures
/// are worked out off the main thread from the scan's surface and kept on
/// the computer (core MapStore), so a map seen once is there at once
/// afterwards; they are drawn by a part laid over the scan that shares its
/// mesh, like the other aids: the scan itself is never changed, and the map
/// is cut with it by a section. The value under the pointer shows in the key.
/// </summary>
public partial class Main
{
    /// <summary>Which figure tints the bone.</summary>
    public enum ColourMap { None, Curvature, Thickness }

    private const int DisplaySubColourMap = 10080, DisplayMapNone = 10081, DisplayMapCurvature = 10082, DisplayMapThickness = 10083,
        DisplayMapFine = 10085, DisplayMapMedium = 10086, DisplayMapBroad = 10087;
    // The look of a map (R-30): only on the key's own right-click menu, and a small window from it.
    private const int DisplayMapStandard = 10088, DisplayMapColourBlind = 10089, DisplayMapOneHue = 10090, DisplayMapGrey = 10091, DisplayMapOwn = 10092,
        DisplayMapReverse = 10093, DisplayMapRange = 10094, DisplayMapLookBack = 10095;
    private const string ColourMapName = "Bones_colour_map";
    /// <summary>The figures go to the graphics card as a picture this many values wide, one value for each vertex.</summary>
    private const int MapWidth = 4096;
    /// <summary>How many worked-out maps are kept in memory in a sitting (scans kept ready, maps and levels of detail tried).</summary>
    private const int MapsKept = 6;
    /// <summary>What a vertex with no thickness is sent as: below anything a thickness can be.</summary>
    private const float NoThickness = -1f;

    /// <summary>The thickness map's colours: pale for thin, dark for thick, and a plain grey where there is no value.</summary>
    private static readonly Color ThinColour = Color.FromHtml("#dbe9fb"), ThickColour = Color.FromHtml("#123f8c"), NoValueColour = Color.FromHtml("#8c8c8c");

    private ColourMap _colourMap = ColourMap.None;
    /// <summary>How each kind of map looks (R-30): its colours, strength, tint and range. Kept with the layout; "Put the display back" restores them.</summary>
    private MapLook _curvatureLook = new(), _thicknessLook = new();
    /// <summary>The look the map on show was drawn with, so that a change of look draws it again.</summary>
    private string _mapLookDrawn = "";
    private Shader? _mapShaderSeeThrough;
    /// <summary>The map's shaders without the section's cut: for another scan in a view panel (VP-3c).</summary>
    private Shader? _mapShaderWhole, _mapShaderSeeThroughWhole;
    private SurfaceCurvature.Detail _mapDetail = SurfaceCurvature.Detail.Medium;
    private ColourMapLegend _mapLegend = null!;
    private PopupMenu? _mapLegendMenu;
    private Shader? _mapShader;
    /// <summary>Where maps are kept on the computer: set by the self-test; else the person's data folder, or nowhere in a test run.</summary>
    private string? _mapStoreOverride;
    private string MapStoreFolder() => _mapStoreOverride ?? (LayoutIsKept ? Path.Combine(OS.GetUserDataDir(), "maps") : "");

    /// <summary>A map worked out for one surface: its value at every point, and what is sent to the graphics card for each part of the scan.</summary>
    private sealed class MapFigures
    {
        public SurfaceGraph Surface = null!;
        public ColourMap Kind;
        public SurfaceCurvature.Detail Detail;
        public float[] Values = System.Array.Empty<float>();
        public double Range, Radius;
        public List<(int Mesh, int Part, int Rows, byte[] Bytes)> Parts = new();
        public List<ImageTexture>? Textures;
        public double Seconds;
        /// <summary>True when the values came from the map kept on the computer.</summary>
        public bool FromStore;
    }

    private readonly List<MapFigures> _maps = new();
    private Task<MapFigures>? _mapTask;
    private SurfaceGraph? _mapTaskSurface;
    private ColourMap _mapTaskKind;
    private SurfaceCurvature.Detail _mapTaskDetail;
    private CancellationTokenSource? _mapCancel;
    /// <summary>The map drawn on the scan on show, or null.</summary>
    private MapFigures? _mapDrawn;
    private Node3D? _mapDrawnOn;
    private string _mapProblem = "";
    private string _mapLegendKey = "";

    private Control BuildColourMapLegend()
    {
        _mapLegend = new ColourMapLegend { Name = "ColourMapLegend", Visible = false };
        _mapLegend.MenuWanted += OpenColourMapLegendMenu;
        // The key is shown under the colour map's row in the right edge (B3); this one on the view stands in while that one cannot be seen.
        MarginContainer holder = new() { Name = "ColourMapLegendHolder", MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.AddChild(_mapLegend);
        _mapLegendHolder = holder;
        return holder;
    }

    private void OpenColourMapLegendMenu(Vector2 at)
    {
        if (_mapLegendMenu == null)
        {
            _mapLegendMenu = NewMenu(this, "ColourMapLegendMenu");
            _mapLegendMenu.HideOnCheckableItemSelection = false;
        }
        FillColourMapMenu(_mapLegendMenu, forKey: true);
        _mapLegendMenu.Position = new Vector2I((int)at.X, (int)at.Y);
        _mapLegendMenu.ResetSize();
        _mapLegendMenu.Popup();
    }

    /// <summary>
    /// The choices of colour map and the curvature's level of detail, as in
    /// Display > Colour map and on the key's right-click. The key's own menu
    /// also has the map's look (R-30): its colours, which way they run, the
    /// range, strength and tint, and putting them back.
    /// </summary>
    private void FillColourMapMenu(PopupMenu menu, bool forKey = false)
    {
        menu.Clear(false);
        void OneOf(string text, int id, bool chosen, string tip)
        {
            menu.AddRadioCheckItem(text, id);
            int at = menu.GetItemIndex(id);
            menu.SetItemChecked(at, chosen);
            menu.SetItemTooltip(at, Bones.Ui.Tips.Text(tip));
        }
        OneOf("None", DisplayMapNone, _colourMap == ColourMap.None, "The bone as it is drawn without a map");
        OneOf("Curvature: convex and concave", DisplayMapCurvature, _colourMap == ColourMap.Curvature,
            "Red where the surface bulges (crests, tubercles, condyles), blue where it is hollow (fossae, grooves, notches), grey where it is flat. Worked out the first time for each scan, which can take a few seconds");
        OneOf("Thickness: how thick the bone is", DisplayMapThickness, _colourMap == ColourMap.Thickness,
            "Pale where the bone is thin, dark blue where it is thick: from each point straight in to the bone's next surface. On a scan of the outside only, that is its other side: through the whole bone (a plate's thickness, a shaft's breadth). On a CT scan that also has the inner surface of the cortex, it is the cortex's thickness");
        menu.AddSeparator();
        OneOf("Fine detail", DisplayMapFine, _mapDetail == SurfaceCurvature.Detail.Fine, "Curvature over a small patch round each point (a hundredth of the scan's size): pitting, ridges, the edges of facets");
        OneOf("Medium detail", DisplayMapMedium, _mapDetail == SurfaceCurvature.Detail.Medium, "Curvature over a patch of two and a half hundredths of the scan's size round each point. How the app starts");
        OneOf("Broad detail", DisplayMapBroad, _mapDetail == SurfaceCurvature.Detail.Broad, "Curvature over a large patch round each point (six hundredths of the scan's size): the broad shape of fossae, condyles and shafts");
        // The levels of detail are the curvature's: the thickness has none.
        foreach (int id in new[] { DisplayMapFine, DisplayMapMedium, DisplayMapBroad }) menu.SetItemDisabled(menu.GetItemIndex(id), _colourMap == ColourMap.Thickness);
        if (!forKey || _colourMap == ColourMap.None) return;

        bool thickness = _colourMap == ColourMap.Thickness;
        MapLook look = LookOf(_colourMap);
        string word = MapWord(_colourMap);
        menu.AddSeparator();
        int[] setIds = { DisplayMapStandard, DisplayMapColourBlind, DisplayMapOneHue, DisplayMapGrey };
        for (int k = 0; k < MapLook.Sets.Count; k++)
            OneOf(MapLook.Sets[k].Name, setIds[k], look.Set == MapLook.Sets[k].Id, $"The {word} map in these colours. {MapLook.Sets[k].Tip}");
        OneOf("Your own colours", DisplayMapOwn, look.Set == MapLook.Own,
            thickness ? "The thickness map in two colours of your own, for thin and thick, chosen in the window under Range…" : "The curvature map in three colours of your own, for hollows, flat and bulges, chosen in the window under Range…");
        menu.AddCheckItem("Reverse the colours", DisplayMapReverse);
        menu.SetItemChecked(menu.GetItemIndex(DisplayMapReverse), look.Reverse);
        menu.SetItemTooltip(menu.GetItemIndex(DisplayMapReverse), Bones.Ui.Tips.Text(thickness
            ? "Run the colours the other way: thin takes the colour of thick, and thick of thin"
            : "Run the colours the other way: bulges take the colour of hollows, and hollows of bulges"));
        menu.AddSeparator();
        menu.AddItem("Range, strength and own colours…", DisplayMapRange);
        menu.SetItemTooltip(menu.GetItemIndex(DisplayMapRange), Bones.Ui.Tips.Text(thickness
            ? "A small window: type the thickness drawn palest and the one drawn darkest (or set them from the scan), how strongly the colours show, how much of the bone shows through, and colours of your own"
            : "A small window: type the radius at which bulges and hollows reach full colour (or set them from the scan), how strongly the colours show, how much of the bone shows through, and colours of your own"));
        menu.AddItem("Put the map's colours back", DisplayMapLookBack);
        menu.SetItemTooltip(menu.GetItemIndex(DisplayMapLookBack), Bones.Ui.Tips.Text($"The {word} map as the app starts: red and blue{(thickness ? " (pale to dark blue)" : "")}, as the values run, the bone hidden under the colours, the range from the scan. Colours of your own are kept for next time"));
        menu.SetItemDisabled(menu.GetItemIndex(DisplayMapLookBack), look.IsAsStarted);
    }

    private MapLook LookOf(ColourMap kind) => kind == ColourMap.Thickness ? _thicknessLook : _curvatureLook;

    /// <summary>What the map on show is drawn with: its look, and the scale of the model, which turns a typed range into the model's units.</summary>
    private string LookKey() => _colourMap == ColourMap.None ? "" : LookOf(_colourMap).ToText() + "|" + Measure.ModelScale.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The map's look changed: keep it, and draw the map and its key again.</summary>
    private void MapLookChanged()
    {
        _mapLegendKey = "";
        SaveLayout();
        RefreshDisplayMenus();
        FillMapRangeWindow();
    }

    /// <summary>One of the key's lines for the map's look.</summary>
    private void MapLookChosen(int id)
    {
        if (_colourMap == ColourMap.None) return;
        MapLook look = LookOf(_colourMap);
        bool thickness = _colourMap == ColourMap.Thickness;
        switch (id)
        {
            case DisplayMapStandard: look.Set = MapLook.Standard; break;
            case DisplayMapColourBlind: look.Set = MapLook.ColourBlind; break;
            case DisplayMapOneHue: look.Set = MapLook.OneHue; break;
            case DisplayMapGrey: look.Set = MapLook.Grey; break;
            case DisplayMapOwn:
                if (!look.HasOwn(thickness))
                {
                    // Nothing of their own yet: start from the colours on show, and open the window to choose.
                    string[] now = look.Colours(thickness);
                    if (look.Reverse) System.Array.Reverse(now);
                    (look.OwnLow, look.OwnMiddle, look.OwnHigh) = (now[0], thickness ? "" : now[1], now[2]);
                    look.Set = MapLook.Own;
                    MapLookChanged();
                    OpenMapRangeWindow();
                    return;
                }
                look.Set = MapLook.Own;
                break;
            case DisplayMapReverse: look.Reverse = !look.Reverse; break;
            case DisplayMapRange: OpenMapRangeWindow(); return;
            case DisplayMapLookBack: look.PutBack(); break;
            default: return;
        }
        MapLookChanged();
    }

    private static string MapWord(ColourMap map) => map == ColourMap.Thickness ? "thickness" : "curvature";

    private void SetColourMap(ColourMap map)
    {
        _colourMap = map;
        RefreshDisplayMenus();
    }

    private void SetMapDetail(SurfaceCurvature.Detail detail)
    {
        if (_mapDetail != detail)
        {
            _mapDetail = detail;
            SaveLayout();
        }
        RefreshDisplayMenus();
    }

    /// <summary>Is this map the one wanted now?</summary>
    private bool IsWanted(MapFigures map, SurfaceGraph surface) =>
        map.Surface == surface && map.Kind == _colourMap && (map.Kind != ColourMap.Curvature || map.Detail == _mapDetail);

    /// <summary>Each frame: get the map wanted ready for the scan on show, draw it, and say what is under the pointer.</summary>
    private void PollColourMap()
    {
        if (_mapLegend == null) return;
        if (_colourMap == ColourMap.None || _subject == null || _meshes.Count == 0)
        {
            if (_mapDrawn != null || _mapDrawnOn != null) RemoveColourMap();
            _mapLegend.Visible = false;
            return;
        }
        _mapLegend.Visible = true;
        if (_surfaceFor != _subject || _surface == null)
        {
            EnsureSurface();
            ShowLegendWaiting("Preparing the scan's surface…");
            return;
        }
        SurfaceGraph surface = _surface;
        if (_mapTask is { IsCompleted: true } done)
        {
            _mapTask = null;
            if (done.IsCompletedSuccessfully)
            {
                MapFigures made = done.Result;
                _maps.RemoveAll(m => m.Surface == made.Surface && m.Kind == made.Kind && m.Detail == made.Detail);
                _maps.Add(made);
                while (_maps.Count > MapsKept) _maps.RemoveAt(0);
            }
            else if (!done.IsCanceled) _mapProblem = done.Exception?.GetBaseException().Message ?? "it could not be worked out";
        }
        MapFigures? ready = _maps.FirstOrDefault(m => IsWanted(m, surface));
        // One a view panel has worked out for itself is the same map: taken in rather than worked out again (VP-3c).
        if (ready == null && _panelMaps.FirstOrDefault(m => IsWanted(m, surface)) is { } fromPanel)
        {
            _maps.Add(fromPanel);
            while (_maps.Count > MapsKept) _maps.RemoveAt(0);
            ready = fromPanel;
        }
        if (ready == null)
        {
            if (_mapDrawn != null) RemoveColourMap();
            bool sameTask = _mapTaskSurface == surface && _mapTaskKind == _colourMap && (_colourMap != ColourMap.Curvature || _mapTaskDetail == _mapDetail);
            if (_mapProblem.Length > 0 && sameTask)
            {
                ShowLegendWaiting("Cannot be drawn on this scan: " + _mapProblem);
                return;
            }
            if (_mapTask == null || !sameTask) StartMap(surface, _colourMap, _mapDetail);
            ShowLegendWaiting($"Working out the {MapWord(_colourMap)}…");
            return;
        }
        if (_mapDrawn != ready || _mapDrawnOn != _subject || _mapLookDrawn != LookKey()) DrawColourMap(ready);
        RefreshLegend(ready);
    }

    /// <summary>
    /// Get a map's values off the main thread: from the map kept on the
    /// computer when there is one for this scan and surface, else worked out
    /// and then kept; with what goes to the graphics card for each part.
    /// </summary>
    private void StartMap(SurfaceGraph surface, ColourMap kind, SurfaceCurvature.Detail detail)
    {
        _mapCancel?.Cancel();
        _mapCancel = new CancellationTokenSource();
        CancellationToken cancel = _mapCancel.Token;
        _mapProblem = "";
        _mapTaskSurface = surface;
        _mapTaskKind = kind;
        _mapTaskDetail = detail;
        // A map being prepared in the background that is the one now wanted is waited for rather than started again; any other gives way.
        if (_prepTask != null && _prepWhat is { } what && what.Surface == surface && what.Kind == kind && (kind != ColourMap.Curvature || what.Detail == detail))
        {
            _mapTask = _prepTask;
            _mapCancel = _prepCancel;
            _prepTask = null;
            _prepCancel = null;
            _prepWhat = null;
            return;
        }
        StopPreparingMaps();
        List<(int Mesh, int Part, int First, int Count)> parts = MapParts();
        string folder = MapStoreFolder();
        string scanId = _specimenOnShow?.Id ?? "";
        _mapTask = LongWork.Start(() => MakeMap(surface, kind, detail, parts, folder, scanId, cancel), cancel);
    }

    /// <summary>The parts of the scan in the order its surface was made from them: each part's vertices follow on from the last.</summary>
    private List<(int Mesh, int Part, int First, int Count)> MapParts() => MapPartsOf(_meshes);

    /// <summary>The parts of a scan's meshes in the order its surface was made from them (another scan's too, in a view panel: VP-3c).</summary>
    private static List<(int Mesh, int Part, int First, int Count)> MapPartsOf(IReadOnlyList<MeshInstance3D> meshes)
    {
        List<(int Mesh, int Part, int First, int Count)> parts = new();
        int first = 0;
        for (int m = 0; m < meshes.Count; m++)
        {
            Mesh? mesh = meshes[m].Mesh;
            for (int part = 0; part < (mesh?.GetSurfaceCount() ?? 0); part++)
            {
                int count = mesh is ArrayMesh array ? array.SurfaceGetArrayLen(part) : mesh!.SurfaceGetArrays(part)[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
                parts.Add((m, part, first, count));
                first += count;
            }
        }
        return parts;
    }

    /// <summary>The name a map is kept and logged under: "thickness", or "curvature-" and its level of detail.</summary>
    private static string MapName(ColourMap kind, SurfaceCurvature.Detail detail) =>
        kind == ColourMap.Thickness ? "thickness" : "curvature-" + detail.ToString().ToLowerInvariant();

    /// <summary>
    /// A map's values and what goes to the graphics card for each part, on
    /// the long-work threads: read back from the computer when kept, else
    /// worked out and kept. Its time goes into the timing log.
    /// </summary>
    private static MapFigures MakeMap(SurfaceGraph surface, ColourMap kind, SurfaceCurvature.Detail detail,
        List<(int Mesh, int Part, int First, int Count)> parts, string folder, string scanId, CancellationToken cancel)
    {
        int vertices = parts.Sum(p => p.Count);
        if (vertices != surface.VertexCount) throw new System.InvalidOperationException("its parts do not match its surface");
        string mapName = MapName(kind, detail);
        string storeName = scanId.Length > 0 ? MapStore.FileName(scanId, mapName, surface.PointCount, surface.TriangleCount) : "";
        TimingLog.Step step = TimingLog.Begin("map " + mapName, scanId, surface.PointCount, surface.TriangleCount);
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        float[]? values = storeName.Length > 0 ? MapStore.Load(folder, storeName, surface.PointCount) : null;
        bool fromStore = values != null;
        double radius = kind == ColourMap.Curvature ? SurfaceCurvature.RadiusFor(surface, detail) : 0;
        if (values == null)
        {
            values = kind == ColourMap.Thickness ? SurfaceThickness.Of(surface, cancel) : SurfaceCurvature.MeanCurvature(surface, radius, cancel);
            if (storeName.Length > 0) MapStore.Save(folder, storeName, values);
        }
        MapFigures figures = new()
        {
            Surface = surface, Kind = kind, Detail = detail, Values = values, Radius = radius, FromStore = fromStore,
            Range = kind == ColourMap.Thickness ? SurfaceThickness.RangeOf(values) : SurfaceCurvature.RangeOf(values),
        };
        // A point with no curvature is drawn as flat; one with no thickness in its own grey. The key says which under the pointer.
        float none = kind == ColourMap.Thickness ? NoThickness : 0f;
        float[] atPoints = values;
        foreach ((int mesh, int part, int from, int count) in parts)
        {
            cancel.ThrowIfCancellationRequested();
            int rows = System.Math.Max(1, (count + MapWidth - 1) / MapWidth);
            float[] laid = new float[rows * MapWidth];
            LongWork.ForRuns(count, cancel, (start, end) =>
            {
                for (int k = start; k < end; k++)
                {
                    int vertex = from + k;
                    float value = vertex < surface.VertexCount ? atPoints[surface.PointOfVertex(vertex)] : float.NaN;
                    laid[k] = float.IsFinite(value) ? value : none;
                }
            });
            byte[] bytes = new byte[laid.Length * 4];
            System.Buffer.BlockCopy(laid, 0, bytes, 0, bytes.Length);
            figures.Parts.Add((mesh, part, rows, bytes));
        }
        figures.Seconds = clock.Elapsed.TotalSeconds;
        step.End(fromStore ? "read from the computer" : "worked out");
        return figures;
    }

    private void ShowLegendWaiting(string what)
    {
        string key = "waiting|" + _colourMap + "|" + what;
        if (key == _mapLegendKey) return;
        _mapLegendKey = key;
        _mapLegend.Title = _colourMap == ColourMap.Thickness ? "Thickness" : "Curvature";
        _mapLegend.Waiting = what;
        _mapLegend.Here = "";
        _mapLegend.HereAt = null;
        _mapLegend.Refresh();
    }

    /// <summary>Lay the map over each part of the scan on show: a part that shares the part's mesh, drawn a hair nearer the eye, with its figures.</summary>
    private void DrawColourMap(MapFigures figures)
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        RemoveColourMap();
        if (_subject == null) return;
        EnsureMapTextures(figures, _specimenOnShow?.Id ?? "");
        for (int k = 0; k < figures.Parts.Count; k++)
        {
            (int meshAt, int part, _, _) = figures.Parts[k];
            if (meshAt >= _meshes.Count || !IsInstanceValid(_meshes[meshAt])) continue;
            MeshInstance3D mesh = _meshes[meshAt];
            MeshInstance3D? aid = mesh.GetNodeOrNull<MeshInstance3D>(ColourMapName);
            if (aid == null)
            {
                aid = new MeshInstance3D { Name = ColourMapName, Mesh = mesh.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                aid.SetMeta(DrawnAidMark, true);
                mesh.AddChild(aid);
            }
            aid.SetSurfaceOverrideMaterial(part, MapPartMaterial(figures, k, _subjectRadius, Measure.ModelScale, cut: true));
        }
        _mapDrawn = figures;
        _mapDrawnOn = _subject;
        _mapLookDrawn = LookKey();
        _mapLegendKey = "";
    }

    private static Vector3 Rgb(Color colour) => new(colour.R, colour.G, colour.B);

    /// <summary>A map's figures sent to the graphics card, once: a picture for each part of the scan, one value for each vertex.</summary>
    private static void EnsureMapTextures(MapFigures figures, string scanId)
    {
        if (figures.Textures != null) return;
        TimingLog.Step upload = TimingLog.Begin("map upload " + MapName(figures.Kind, figures.Detail), scanId, figures.Surface.PointCount, figures.Surface.TriangleCount);
        figures.Textures = figures.Parts.Select(p => ImageTexture.CreateFromImage(Image.CreateFromData(MapWidth, p.Rows, false, Image.Format.Rf, p.Bytes))).ToList();
        upload.End($"{figures.Parts.Count} part(s), on the main thread");
    }

    /// <summary>
    /// The material that draws one part of a map, in the map's look: lifted a
    /// hair towards the eye by the scan's size, its range in the scan's own
    /// units, and cut by a section on the scan on show (not for another scan
    /// in a view panel). The main view's map and a view panel's own are
    /// drawn with it (VP-3c).
    /// </summary>
    private ShaderMaterial MapPartMaterial(MapFigures figures, int k, float radius, double scale, bool cut)
    {
        float lift = Mathf.Max(radius, 0.0001f) * 0.0003f;
        bool thickness = figures.Kind == ColourMap.Thickness;
        MapLook look = LookOf(figures.Kind);
        (double low, double high) = look.Scale(thickness, System.Math.Max(figures.Range, 1e-12), scale);
        string[] colours = look.Colours(thickness);
        // A tint that lets the bone show through needs a shader that blends; full colour keeps the plain one.
        ShaderMaterial material = new() { Shader = MapShader(seeThrough: look.Tint < 0.999, cut) };
        material.SetShaderParameter("values", figures.Textures![k]);
        material.SetShaderParameter("width", MapWidth);
        material.SetShaderParameter("lift", lift);
        material.SetShaderParameter("low", (float)low);
        material.SetShaderParameter("high", (float)high);
        material.SetShaderParameter("curvature", !thickness);
        material.SetShaderParameter("strength", (float)look.Strength);
        material.SetShaderParameter("tint", (float)look.Tint);
        material.SetShaderParameter("none_below", thickness ? NoThickness * 0.5f : -1e30f);
        material.SetShaderParameter("low_colour", Rgb(Color.FromHtml(colours[0])));
        material.SetShaderParameter("middle_colour", Rgb(Color.FromHtml(colours[1])));
        material.SetShaderParameter("high_colour", Rgb(Color.FromHtml(colours[2])));
        material.SetShaderParameter("none_colour", Rgb(Color.FromHtml(look.NoValueColour)));
        return material;
    }

    /// <summary>Take the map off the scan on show.</summary>
    private void RemoveColourMap()
    {
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            SetAid(mesh, ColourMapName, false, () => null!);
        }
        _mapDrawn = null;
        _mapDrawnOn = null;
        _mapLookDrawn = "";
        _mapLegendKey = "";
    }

    /// <summary>
    /// The map's shader: each vertex reads its figure from the picture by its
    /// number, and the surface between takes the colour of the figure there
    /// on a scale of three colours from low to high (blue, grey, red for
    /// curvature; pale to dark blue for thickness), lit as the bone is lit.
    /// </summary>
    private Shader MapShader(bool seeThrough = false, bool cut = true)
    {
        if (!cut)
        {
            if (seeThrough) return _mapShaderSeeThroughWhole ??= new Shader { Code = MapShaderCode(seeThrough: true, cut: false) };
            return _mapShaderWhole ??= new Shader { Code = MapShaderCode(seeThrough: false, cut: false) };
        }
        EnsureCutUniforms();
        if (seeThrough) return _mapShaderSeeThrough ??= new Shader { Code = MapShaderCode(seeThrough: true) };
        return _mapShader ??= new Shader { Code = MapShaderCode(seeThrough: false) };
    }

    /// <summary>
    /// The map shader's code. The strength bends the scale as core
    /// MapLook.Position does (out from flat for curvature, which keeps flat
    /// at the middle colour whatever the range; up from the foot for
    /// thickness). Seen through, the colours are laid over the bone by the
    /// tint; otherwise they stand alone.
    /// </summary>
    private string MapShaderCode(bool seeThrough, bool cut = true) =>
            @"shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx" + (seeThrough ? ", blend_mix, depth_draw_never" : "") + @";
uniform sampler2D values : filter_nearest, repeat_disable;
uniform int width = 4096;
uniform float lift = 0.01;
uniform float low = -1.0;
uniform float high = 1.0;
uniform float none_below = -1e30;
uniform bool curvature = true;
uniform float strength = 1.0;
uniform float tint = 1.0;
uniform vec3 low_colour = vec3(0.145, 0.49, 0.878);
uniform vec3 middle_colour = vec3(0.863, 0.863, 0.863);
uniform vec3 high_colour = vec3(0.925, 0.275, 0.278);
uniform vec3 none_colour = vec3(0.55, 0.55, 0.55);
varying float figure;" + (cut ? CutInShader : "") + @"
void vertex() {
	figure = texelFetch(values, ivec2(VERTEX_ID % width, VERTEX_ID / width), 0).r;
	vec4 seen = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	if (PROJECTION_MATRIX[3][3] == 0.0) { seen.xyz *= 0.9996; } else { seen.z += lift; }
	POSITION = PROJECTION_MATRIX * seen;
}
void fragment() {" + (cut ? CutAwayHere : "") + @"
	vec3 colour = none_colour;
	if (figure >= none_below) {
		float power = 1.0 / clamp(strength, 0.25, 4.0);
		float t;
		if (curvature) {
			float x = figure >= 0.0 ? figure / max(high, 1e-12) : figure / max(-low, 1e-12);
			x = clamp(x, -1.0, 1.0);
			x = sign(x) * pow(abs(x), power);
			t = x * 0.5 + 0.5;
		} else {
			t = pow(clamp((figure - low) / max(high - low, 1e-12), 0.0, 1.0), power);
		}
		colour = t < 0.5 ? mix(low_colour, middle_colour, t * 2.0) : mix(middle_colour, high_colour, t * 2.0 - 1.0);
	}
	ALBEDO = pow(colour, vec3(2.2));
	ROUGHNESS = 0.75;
	SPECULAR = 0.3;" + (seeThrough ? @"
	ALPHA = tint;" : "") + @"
}";

    /// <summary>The key's words for the map drawn, and the value under the pointer.</summary>
    private void RefreshLegend(MapFigures figures)
    {
        Vector2? pointer = _loupeHeldAt ?? _pointerOnView;
        (string here, float? hereAt) = pointer is { } at ? MapValueAt(at) : ("", null);
        bool thickness = figures.Kind == ColourMap.Thickness;
        MapLook look = LookOf(figures.Kind);
        (double low, double high) = look.Scale(thickness, System.Math.Max(figures.Range, 1e-12), Measure.ModelScale);
        string edge = thickness ? Measure.Show(high) : Measure.Show(1.0 / System.Math.Max(high, 1e-12));
        string key = string.Join("|", "map", figures.Kind, figures.Detail, Measure.Show(figures.Radius), edge, here, hereAt?.ToString("0.000") ?? "", LookKey());
        if (key == _mapLegendKey) return;
        _mapLegendKey = key;
        _mapLegend.Waiting = "";
        _mapLegend.Here = here;
        _mapLegend.HereAt = hereAt;
        string[] colours = look.Colours(thickness);
        _mapLegend.BottomColour = Color.FromHtml(colours[0]);
        _mapLegend.MiddleColour = Color.FromHtml(colours[1]);
        _mapLegend.TopColour = Color.FromHtml(colours[2]);
        _mapLegend.Strength = (float)look.Strength;
        _mapLegend.Tint = (float)look.Tint;
        _mapLegend.FromMiddle = !thickness;
        // A range typed by the person is said so on the key, so that two scans drawn to one scale can be told from each drawn to its own.
        string typed = look.RangeTyped ? " (your range)" : "";
        if (thickness)
        {
            _mapLegend.Title = "Thickness";
            _mapLegend.Under = "from each point straight in to the bone's next surface";
            _mapLegend.TopName = "Thick";
            _mapLegend.TopNote = $"{edge} or more{typed}";
            _mapLegend.MiddleName = Measure.Show((low + high) * 0.5);
            _mapLegend.BottomName = "Thin";
            _mapLegend.BottomNote = low > 0 ? $"{Measure.Show(low)} or less{typed}" : "";
            _mapLegend.TooltipText = Bones.Ui.Tips.Text("The thickness map's key. Pale where the bone is thin, dark blue where it is thick, measured from each point straight in to the next surface of the bone. "
                + "On a scan of a bone's outside only, that is its other side, so the thickness is through the whole bone: a plate's (the skull's vault, the scapula's blade, the iliac fossa) or a shaft's breadth. "
                + "On a CT scan that also has the inner surface of the cortex, it is the cortex's thickness. "
                + "Grey where there is no value: the line from there met no other side (an open scan) or left by an opening. The colour is darkest at the thickness given and more. Right-click for the other maps, or to take the map off");
        }
        else
        {
            _mapLegend.Title = "Curvature";
            _mapLegend.Under = $"over {Measure.Show(figures.Radius)} round each point";
            _mapLegend.TopName = "Convex";
            _mapLegend.TopNote = $"r {edge} or less{typed}";
            _mapLegend.MiddleName = "Flat";
            _mapLegend.BottomName = "Concave";
            _mapLegend.BottomNote = $"r {Measure.Show(1.0 / System.Math.Max(-low, 1e-12))} or less{typed}";
            _mapLegend.TooltipText = Bones.Ui.Tips.Text("The curvature map's key. Red where the surface bulges (crests, tubercles, condyles), blue where it is hollow (fossae, grooves, notches), grey where it is flat "
                + "or curved as much one way as the other. r is the radius of a ball as curved as the surface; the colour is full at the r given and anything more sharply curved. "
                + "The value under the pointer shows at the foot. Right-click for the level of detail, the other maps, or to take the map off; the right edge's Display part has the same");
        }
        _mapLegend.Refresh();
    }

    /// <summary>The map's value at a spot of the window, in words, and where it lies on the key's bar (-1 at the foot to 1 at the top); nothing off the bone.</summary>
    private (string Text, float? At) MapValueAt(Vector2 spot)
    {
        if (_mapDrawn is not { } figures || _surface != figures.Surface || !TryPickSurface(spot, out Vector3 point, out _)) return ("", null);
        int nearest = figures.Surface.NearestPoint(point.X, point.Y, point.Z);
        if (nearest < 0 || nearest >= figures.Values.Length) return ("", null);
        float value = figures.Values[nearest];
        bool thickness = figures.Kind == ColourMap.Thickness;
        (double low, double high) = LookOf(figures.Kind).Scale(thickness, System.Math.Max(figures.Range, 1e-12), Measure.ModelScale);
        if (thickness)
        {
            if (!float.IsFinite(value)) return ("Here: no value (no other side met)", null);
            return ($"Here: {Measure.Show(value)} thick", (float)System.Math.Clamp((value - low) / System.Math.Max(high - low, 1e-12) * 2 - 1, -1, 1));
        }
        if (!float.IsFinite(value)) return ("Here: no value (too few points)", 0f);
        // On the key's bar bulges run from flat to its top and hollows to its foot, each to its own end of the range.
        float at = (float)System.Math.Clamp(value >= 0 ? value / System.Math.Max(high, 1e-12) : value / System.Math.Max(-low, 1e-12), -1, 1);
        if (System.Math.Abs(at) < 0.02f) return ("Here: about flat", at);
        return ($"Here: {(value > 0 ? "convex" : "concave")}, r {Measure.Show(1.0 / System.Math.Abs(value))}", at);
    }

    /// <summary>The map's figure at the surface point nearest a spot of the model, for tests: NaN when there is none.</summary>
    private float MapFigureNear(Vector3 inModel)
    {
        if (_mapDrawn is not { } figures) return float.NaN;
        int nearest = figures.Surface.NearestPoint(inModel.X, inModel.Y, inModel.Z);
        return nearest >= 0 ? figures.Values[nearest] : float.NaN;
    }
}
