// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Data;
using Bones.Model;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// View panels, step three, part one (VP-3a, to the approved P1 page; 
/// answers 1 and 2 of 2026-12-02, D-221): another scan in a view
/// panel, to compare two specimens. Open into existing view, on a scan's
/// right-click (the bone list, the bookmarks' own groups) and on a
/// bookmark's, opens that scan in a new panel over the scan on show.
///
/// The scan is read as the main view reads one (a scan looked at lately at
/// once, a large one in the background, with a word in the panel meanwhile)
/// and held by the window in a world of its own that no view draws; each
/// panel that shows it draws its meshes again, as panels draw the scan on
/// show. It is framed and lit for its own size, and seen from the side the
/// main view looks at its scan from when both are set up in anatomical
/// position (else from its own starting view), or as a bookmark keeps it.
/// Its marks and measurements are drawn with their names, in its own units;
/// they are shown, not placed or changed from the panel (
/// answer, D-229: they are placed with it in the main view). A
/// right-click on its bone offers This spot's turning and zooming, in that
/// panel. The panels close when another scan opens in the main view (answer
/// 2), and the scan goes back among those kept ready, so that showing it
/// next is immediate.
/// </summary>
public partial class Main
{
    /// <summary>Another scan held for view panels: read, prepared and drawn again by them, in a world of its own; never in the main view.</summary>
    private sealed class HeldScan
    {
        public Specimen Specimen = null!;
        public string Path = "";
        /// <summary>The world it is held in: a viewport that is never drawn, whose world clicks are cast into.</summary>
        public SubViewport Holder = null!;
        public ReadyScan? Ready;
        /// <summary>While it is being read in the background.</summary>
        public Task<ReadyScan>? Reading;
        public string Problem = "";
        public readonly List<MeshInstance3D> Meshes = new();
        public Aabb Bounds;
        public float Radius = 1f;
        /// <summary>Its settings and features, read from the pack and the person's notes as for the main view; never written from here.</summary>
        public ModelContext? Model;
        /// <summary>Its marks and measurements, drawn in its own world.</summary>
        public AnnotationLayer Layer = null!;
        /// <summary>What its names were last written with (shown or not, the unit): written again when either changes.</summary>
        public string MarksKey = "";
        public SurfaceGraph? Surface;
        public Task<SurfaceGraph>? SurfaceTask;
        public CancellationTokenSource? SurfaceCancel;

        public Node3D? Root => Ready?.Root;
        public bool IsReady => Ready?.Root != null && Meshes.Count > 0;
        /// <summary>Every piece of its click surface is built (a scan read in the background has them built a little each frame).</summary>
        public bool Clickable => IsReady && Ready!.Pieces.Count == 0;
    }

    /// <summary>How a panel is to look at its scan: turned, at a distance from a point; and, for one kept turning with the main view, its turning relative to the main view's (VP-4).</summary>
    private readonly record struct PanelView(Quaternion Turn, float Distance, Vector3 Pivot, Quaternion? Relation = null);

    private readonly List<HeldScan> _heldScans = new();
    /// <summary>The panels that show another scan, and which.</summary>
    private readonly Dictionary<ViewPanel, HeldScan> _panelScans = new();
    /// <summary>Panels whose scan is still being read, with how they are to look at it once it is there (null: its starting view).</summary>
    private readonly Dictionary<ViewPanel, PanelView?> _panelsWaiting = new();
    private Node? _heldScansNode;

    private const string ReadingWord = "Reading the scan…";

    /// <summary>The other scan a panel shows, or null for one showing the scan on show.</summary>
    private HeldScan? HeldOf(ViewPanel? panel) => panel != null && _panelScans.TryGetValue(panel, out HeldScan? held) ? held : null;

    /// <summary>A scan's name on a panel's strip: its bone and where it is from.</summary>
    private string PanelTitleOf(Specimen specimen) => ScanListName(specimen).Replace("  ·  ", " · ");

    /// <summary>
    /// Open into existing view (agreed, D-221): a scan, or a
    /// bookmark's scan seen as the bookmark keeps it, in a new view panel
    /// over the scan on show, to compare the two. The scan on show itself
    /// opens again in a panel, as New view panel does. At the limit it is
    /// refused with P1-many's word, before anything is read. Returns the
    /// panel, or null.
    /// </summary>
    private ViewPanel? OpenIntoExistingView(string scanId, Bookmark? view = null)
    {
        if (_subject == null || _specimenOnShow == null || _pack == null || ScanById(scanId) is not { } specimen) return null;
        if (_viewPanels.Count >= _viewPanelLimit)
        {
            ShowPanelLimit("");
            return null;
        }
        PanelView? kept = view == null ? null : new PanelView(
            new Quaternion((float)view.Orientation[0], (float)view.Orientation[1], (float)view.Orientation[2], (float)view.Orientation[3]).Normalized(),
            (float)view.Distance, V(view.Centre));
        string title = view?.Name is { Length: > 0 } named ? named : PanelTitleOf(specimen);
        if (scanId == _specimenOnShow.Id)
            return kept is { } k ? NewViewPanel(title, k.Turn, k.Distance, k.Pivot) : NewPanelThisView();
        if (!File.Exists(ScanFileOf(_pack, specimen)))
        {
            Notice($"{title}: its scan's file is not there, so it cannot be opened.");
            return null;
        }
        HeldScan held = HoldScan(specimen);
        ViewPanel? panel = NewHeldPanel(title, held, kept);
        if (panel == null && !_panelScans.ContainsValue(held)) ReleaseHeld(held);
        return panel;
    }

    /// <summary>
    /// Hold another scan for view panels: shared with any panel that shows
    /// it already; else taken from the scans kept ready, or read (a large
    /// one in the background, or taking over a reading already under way).
    /// </summary>
    private HeldScan HoldScan(Specimen specimen)
    {
        string path = ScanFileOf(_pack!, specimen);
        if (_heldScans.FirstOrDefault(h => string.Equals(h.Path, path, System.StringComparison.OrdinalIgnoreCase)) is { } already) return already;
        if (_heldScansNode == null || !IsInstanceValid(_heldScansNode))
        {
            _heldScansNode = new Node { Name = "HeldScans" };
            AddChild(_heldScansNode);
        }
        HeldScan held = new()
        {
            Specimen = specimen,
            Path = path,
            // A world of its own that is never drawn: the panels draw the scan again, and clicks are cast into its world.
            Holder = new SubViewport
            {
                Name = "Held_" + specimen.Id,
                OwnWorld3D = true,
                Size = new Vector2I(2, 2),
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
                RenderTargetClearMode = SubViewport.ClearMode.Never,
                PhysicsObjectPicking = false,
                GuiDisableInput = true,
            },
        };
        held.Layer = new AnnotationLayer { Name = "Annotations" };
        held.Holder.AddChild(held.Layer);
        _heldScansNode.AddChild(held.Holder);
        _heldScans.Add(held);

        if (_scanCache.Take(path) is { } kept)
        {
            HeldScanRead(held, kept);
            return held;
        }
        // A reading already under way and no longer wanted by the main view (one it moved on from) is taken over.
        if (_scanLoads.FirstOrDefault(l => l.Path == path && !l.Wanted) is { } under)
        {
            _scanLoads.Remove(under);
            held.Reading = under.Task;
            return held;
        }
        ScanStamp stamp = ScanStamp.Of(path);
        if (stamp.Exists && stamp.Length >= _backgroundLoadFrom) held.Reading = ScanLoader.Start(path);
        else HeldScanRead(held, ScanLoader.Read(path));
        return held;
    }

    /// <summary>The scan has been read (or could not be): put in its world, prepared as the main view prepares a scan, its marks drawn, and its panels started on it.</summary>
    private void HeldScanRead(HeldScan held, ReadyScan ready)
    {
        if (!_heldScans.Contains(held))
        {
            // Every panel showing it closed while it was being read: it is kept ready for later.
            _scanCache.Put(ready);
            return;
        }
        if (ready.Root == null || !IsInstanceValid(ready.Root))
        {
            held.Problem = ready.Problem.Length > 0 ? ready.Problem : "The scan could not be read.";
            GD.PrintErr(held.Problem);
            foreach (ViewPanel panel in _panelScans.Where(p => p.Value == held).Select(p => p.Key)) panel.SetWord("This scan could not be read. " + held.Problem);
            return;
        }
        held.Ready = ready;
        held.Holder.AddChild(ready.Root);
        PrepareHeldMeshes(held, ready.Root, ready.Root.HasMeta(MeshLoader.NoColourMark));
        bool any = false;
        Aabb total = new();
        foreach (MeshInstance3D mesh in held.Meshes)
        {
            Aabb box = mesh.GlobalTransform * mesh.GetAabb();
            total = any ? total.Merge(box) : box;
            any = true;
        }
        held.Bounds = any ? total : new Aabb(new Vector3(-1f, -1f, -1f), new Vector3(2f, 2f, 2f));
        held.Radius = Mathf.Max(held.Bounds.Size.Length() * 0.5f, 0.0001f);
        // A scan kept ready comes with the surface worked out for it last time.
        held.Surface = ready.Surface;
        held.Model = HeldModelOf(held.Specimen);
        DrawHeldMarks(held);
        // Lines, areas and paint are drawn along the scan's surface: have it worked out when there are any.
        if (held.Model != null && HeldFeatures(held.Model).Any(a => a.Kind != AnnotationKind.Point)) EnsureHeldSurface(held);
        foreach (ViewPanel panel in _panelsWaiting.Keys.Where(p => HeldOf(p) == held).ToList()) StartPanelOn(panel, held);
    }

    /// <summary>
    /// The scan's parts drawn as scanned, as the main view first draws a scan
    /// (its own colours, or a plain bone tone when it has none), whatever
    /// surface it was last shown with in the main view; and clickable.
    /// </summary>
    private void PrepareHeldMeshes(HeldScan held, Node node, bool noColour)
    {
        if (node is MeshInstance3D mesh && mesh.Mesh != null)
        {
            held.Meshes.Add(mesh);
            if (mesh.HasMeta(AsScannedMark))
            {
                Variant scanned = mesh.GetMeta(AsScannedMark);
                mesh.MaterialOverride = scanned.VariantType == Variant.Type.Object ? scanned.As<Material>() : null;
            }
            if (mesh.MaterialOverride == null && mesh.Mesh.GetSurfaceCount() > 0 && (noColour || mesh.GetActiveMaterial(0) == null))
                mesh.MaterialOverride = NeutralMaterial();
            mesh.MaterialOverlay = null;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            if (mesh.Mesh is ArrayMesh array)
            {
                for (int surface = 0; surface < array.GetSurfaceCount(); surface++)
                {
                    bool hasColours = (array.SurfaceGetFormat(surface) & Mesh.ArrayFormat.FormatColor) != 0;
                    if (hasColours && array.SurfaceGetMaterial(surface) is BaseMaterial3D { AlbedoTexture: null } material)
                        material.VertexColorUseAsAlbedo = true;
                }
            }
            if (!MeshLoader.HasSurfaceToClick(mesh)) mesh.CreateTrimeshCollision();
        }
        foreach (Node child in node.GetChildren())
        {
            if (child is not StaticBody3D) PrepareHeldMeshes(held, child, noColour);
        }
    }

    /// <summary>Another scan's settings and features, read as the main view reads them for the scan on show (the pack's, with the person's own notes on it).</summary>
    private ModelContext? HeldModelOf(Specimen specimen)
    {
        if (_pack?.BoneById(specimen.Bone) is not { } bone) return null;
        string productPath = ModelSettingsStore.PathFor(_pack.DirectoryOf(specimen), specimen);
        ModelSettings product = ModelSettingsStore.Load(productPath, out string problem);
        if (problem.Length > 0) GD.PrintErr($"Model settings for '{specimen.Id}': {problem}");
        if (product.TermSet.Length == 0)
        {
            product.TermSet = AnatomicalFrame.DefaultTermSet(_pack, bone);
            product.Labels = AnatomicalFrame.LabelsFor(product.TermSet, bone.Side);
        }
        bool isOwn = _pack.IsOwn(specimen);
        bool authoring = IsAuthoring() || isOwn;
        string ownPath = Path.Combine(NotesFolder(), specimen.Id + ".json");
        ModelSettings own = authoring ? new ModelSettings() : ModelSettingsStore.Load(ownPath, out _);
        return new ModelContext
        {
            Specimen = specimen,
            Bone = bone,
            BoneName = _pack.BoneDisplayName(bone),
            Product = product,
            Own = own,
            Authoring = authoring,
            IsOwn = isOwn,
            ProductPath = productPath,
            OwnPath = ownPath,
        };
    }

    /// <summary>Every feature of another scan, as the main view lists them for the scan on show.</summary>
    private static IEnumerable<Annotation> HeldFeatures(ModelContext model) =>
        model.Authoring ? model.Product.Annotations : model.Product.Annotations.Concat(model.Own.Annotations);

    /// <summary>What another scan's names are written with: the window's Show names, and the unit.</summary>
    private string HeldMarksKey() => $"{_modelPanel.ShowNames}|{Measure.Unit}";

    /// <summary>Another scan's scale is not confirmed, and its warning not put away: its figures (and a picture's scale bar) are marked so.</summary>
    private bool HeldScaleUnconfirmed(HeldScan held) => _scaleWarnings && held.Model?.Product.Scale is { Confirmed: false } && !_scaleWarningHidden.Contains(held.Specimen.Id);

    /// <summary>
    /// Draw another scan's marks and measurements in its own world, with
    /// their names, and give each panel showing it the names to place for its
    /// own eye. Its figures are in its own units: the scale in force is the
    /// scan on show's, so it is set to this scan's while its names are
    /// written, and put back.
    /// </summary>
    private void DrawHeldMarks(HeldScan held)
    {
        if (!held.IsReady || held.Model is not { } model) return;
        held.MarksKey = HeldMarksKey();
        double scaleBefore = Measure.ModelScale;
        bool warnedBefore = Measure.ScaleUnconfirmed;
        try
        {
            Measure.ModelScale = model.Product.Scale?.Factor ?? 1.0;
            Measure.ScaleUnconfirmed = HeldScaleUnconfirmed(held);
            held.Layer.Show(HeldFeatures(model), held.Surface?.ForMarks, held.Radius, _modelPanel.ShowNames, "");
        }
        finally
        {
            Measure.ModelScale = scaleBefore;
            Measure.ScaleUnconfirmed = warnedBefore;
        }
        foreach (ViewPanel panel in _panelScans.Where(p => p.Value == held).Select(p => p.Key)) panel.SetNames(held.Layer.LastEntries, held.Layer);
    }

    /// <summary>Another scan's surface, for its lines, areas and paint: worked out on the long-work threads (or read back from the computer), as for the scan on show.</summary>
    private void EnsureHeldSurface(HeldScan held)
    {
        if (!held.IsReady || held.Surface != null || held.SurfaceTask != null) return;
        Transform3D toScan = held.Root!.GlobalTransform.AffineInverse();
        List<(Transform3D ToSubject, Vector3[] Points, int[] Triangles, Vector3[] Directions)> parts = new();
        foreach (MeshInstance3D instance in held.Meshes)
        {
            Transform3D toSubject = toScan * instance.GlobalTransform;
            for (int surface = 0; surface < instance.Mesh.GetSurfaceCount(); surface++)
            {
                Godot.Collections.Array arrays = instance.Mesh.SurfaceGetArrays(surface);
                Vector3[] points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int[] triangles = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                Vector3[] directions = arrays[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array
                    ? arrays[(int)Mesh.ArrayType.Normal].AsVector3Array() : System.Array.Empty<Vector3>();
                parts.Add((toSubject, points, triangles, directions));
            }
        }
        string scanId = held.Specimen.Id, folder = MapStoreFolder();
        held.SurfaceCancel = new CancellationTokenSource();
        CancellationToken cancel = held.SurfaceCancel.Token;
        held.SurfaceTask = LongWork.Start(() => BuildSurface(parts, scanId, folder, cancel), cancel);
    }

    /// <summary>Each frame: other scans finished reading are put in their worlds; their click surfaces built a little at a time (after the scan on show's); their surfaces taken in when worked out.</summary>
    private void PollHeldScans()
    {
        foreach (HeldScan held in _heldScans.ToList())
        {
            if (held.Reading is { IsCompleted: true } reading)
            {
                held.Reading = null;
                HeldScanRead(held, reading.IsCompletedSuccessfully ? reading.Result : new ReadyScan { Path = held.Path, Problem = $"Could not read {held.Path}." });
            }
            if (held.Ready is { Pieces.Count: > 0 } ready && held.IsReady && (_subjectScan == null || _subjectScan.Pieces.Count == 0)) ready.BuildSomePieces(2.0);
            if (held.SurfaceTask is { IsCompleted: true } task)
            {
                held.SurfaceTask = null;
                if (task.IsCompletedSuccessfully)
                {
                    held.Surface = task.Result;
                    DrawHeldMarks(held);
                }
            }
        }
    }

    /// <summary>
    /// No panel shows the scan any more: it leaves its world and goes back
    /// among the scans kept ready, with its surface if that was worked out,
    /// so that showing it next (in the main view or a panel) is immediate. One
    /// still being read is kept ready once it has been.
    /// </summary>
    private void ReleaseHeld(HeldScan held)
    {
        if (!_heldScans.Remove(held)) return;
        held.SurfaceCancel?.Cancel();
        held.SurfaceTask = null;
        if (held.Reading != null)
        {
            // The window's own reading list keeps it ready once it is read, or shows it if the main view asks for it meanwhile.
            _scanLoads.Add(new ScanLoad { Path = held.Path, Task = held.Reading });
            held.Reading = null;
        }
        if (held.Ready is { Root: { } root } ready && IsInstanceValid(root))
        {
            if (root.GetParent() == held.Holder) held.Holder.RemoveChild(root);
            if (held.Surface != null) ready.Surface = held.Surface;
            _scanCache.Put(ready);
        }
        held.Ready = null;
        held.Meshes.Clear();
        if (IsInstanceValid(held.Holder)) held.Holder.QueueFree();
    }

    /// <summary>A panel's scan is there: framed whole in it, then seen as it was to be (a bookmark's view, or the scan's starting view), with its marks' names.</summary>
    private void StartPanelOn(ViewPanel panel, HeldScan held)
    {
        _panelsWaiting.Remove(panel, out PanelView? wanted);
        panel.SetWord("");
        panel.Frame(held.Bounds);
        PanelView view = wanted ?? new PanelView(HeldStartingTurn(held), panel.Rig.Distance, panel.Rig.Pivot);
        panel.GoTo(view.Turn, view.Distance, view.Pivot);
        // One kept turning with the main view turns with it again, keeping the side it looked from (VP-4).
        if (view.Relation is { } relation) panel.LinkAs(relation);
        panel.SetNames(held.Layer.LastEntries, held.Layer);
    }

    /// <summary>
    /// How a panel first turns another scan: from the side the main view
    /// looks at its scan from, when both are set up in anatomical position,
    /// so that the two are compared from the same side (the main view's
    /// turning carried from one scan's body directions to the other's);
    /// else from the scan's own front once it is set up; else as its file
    /// sits, as the main view first shows a scan that is not set up.
    /// </summary>
    private Quaternion HeldStartingTurn(HeldScan held)
    {
        ModelOrientation? theirs = held.Model?.Views.Orientation;
        if (theirs == null) return Quaternion.Identity;
        if (OrientationOnShow() is { } ours) return TurnCarried(_rig.Orientation, ours, theirs);
        (double[] from, double[] up) = AnatomicalFrame.ViewOf(theirs, BodyDirection.Anterior);
        return LookingFrom(V(from), V(up));
    }

    /// <summary>
    /// An eye's turning on one scan carried to another, both set up in
    /// anatomical position: the eye stays on the same side of the body,
    /// with the same direction of the body at the top of the screen.
    /// </summary>
    private static Quaternion TurnCarried(Quaternion turn, ModelOrientation from, ModelOrientation to)
    {
        Basis seen = BodyFrame(to) * BodyFrame(from).Inverse() * new Basis(turn);
        return seen.Orthonormalized().GetRotationQuaternion().Normalized();
    }

    /// <summary>A scan's body directions as a turning: the body's right, front and top, in the scan's own coordinates.</summary>
    private static Basis BodyFrame(ModelOrientation orientation) => new(V(orientation.Right), V(orientation.Anterior), V(orientation.Superior));

    /// <summary>The spot of another scan's bone under a spot of a panel's view, seen with that panel's eye, cast into the scan's own world.</summary>
    private static bool HeldPick(HeldScan held, ViewPanel panel, Vector2 at, out Vector3 point, out Vector3 normal)
    {
        point = Vector3.Zero;
        normal = Vector3.Up;
        if (!held.IsReady || !IsInstanceValid(held.Holder) || held.Holder.FindWorld3D() is not { } world) return false;
        Camera3D eye = panel.Rig.Camera;
        Vector3 from = eye.ProjectRayOrigin(at), way = eye.ProjectRayNormal(at);
        Godot.Collections.Dictionary hit = world.DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, from + way * (eye.Far * 2f)));
        if (hit.Count == 0) return false;
        point = hit["position"].AsVector3();
        normal = hit["normal"].AsVector3();
        return true;
    }
}
