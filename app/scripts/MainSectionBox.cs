// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// Slabs and boxes: a section that keeps only a slice of the scan behind its
/// cut face, as thick as is chosen, or that slice closed at its four sides
/// too. Each face where the slab or the box passes through bone is closed by
/// a flat hatched cap, worked out from the exact line that face cuts from
/// the scan, so that solid bone reads as solid from every side. Caps are
/// drawn on the view only, like everything a section draws.
/// </summary>
public partial class Main
{
    private const int SectionSlabTick = 10077, SectionBoxTick = 10078, SectionTypeSize = 10079, SectionSaveOutline = 10037, SectionKeepInside = 10096, SectionKeepOutside = 10097;
    /// <summary>The lines of the slice's menu for its second end (2026-12-10): two ends, and which side of them is kept.</summary>
    private const string TwoEndsText = "Two ends", KeepInsideText = "Keep between the ends", KeepOutsideText = "Keep outside the ends";
    private const string CapName = "Bones_section_cap";

    /// <summary>"slab" or "box", asked for on the command line with "--display=", for pictures: made once the section is laid.</summary>
    private string _sectionShapeFromCommandLine = "";

    private Button _sectionSize = null!;
    private LineEdit _sectionSizeType = null!;

    /// <summary>One face of a slab or a box, the line its plane cuts from the scan, and the cap drawn on it.</summary>
    private sealed class CapFace
    {
        public SectionFace Face = null!;
        /// <summary>The closed lines on the face's plane, as x y pairs along the face's two directions.</summary>
        public List<double[]> Flat = new();
        public MeshInstance3D? Node;
        public ShaderMaterial? Ink;
        public ImageTexture? Mask;
    }

    private readonly List<CapFace> _caps = new();
    private Shader? _capShader;

    /// <summary>The words a section is named by on the state line and above its figures: its plane, and whether it is a slab or a box.</summary>
    private static string SectionName(SectionPlane plane) => SectionTitle(plane.Kind) + (plane.IsBox ? ", box" : plane.IsSlab ? ", two ends" : "") + (plane.KeepsOutside ? ", outside kept" : "");

    /// <summary>The scan's world size for one of its own units (scans are scaled evenly).</summary>
    private float ModelToWorld => _subject == null ? 1f : Mathf.Max((_subject.GlobalTransform.Basis * Vector3.Right).Length(), 1e-9f);

    /// <summary>How far the scan reaches along the section's direction, in its own units.</summary>
    private double SectionReach => System.Math.Max(_sectionExtent.High - _sectionExtent.Low, 1e-9);

    /// <summary>The least a slab can be thick, or a box's side wide: a hair of the scan's size.</summary>
    private double LeastSlab => System.Math.Max(SectionReach * 0.002, 1e-6);

    // ---- Making a slab or a box -------------------------------------------------------------------

    /// <summary>Make the section a slab (a twentieth of the scan's reach thick, to start), or take it back to the plane alone.</summary>
    private void SetSlab(bool on)
    {
        if (_section is not { } plane || _cutter == null) return;
        if (on == plane.IsSlab) return;
        SetSection(on ? plane.AsSlab(System.Math.Max(SectionReach * 0.05, LeastSlab)) : plane.AsPlane());
        RefreshStateLine();
    }

    /// <summary>
    /// Close the slab at its sides, keeping a box: the middle half of the
    /// scan's breadth each way across the plane, turned as the frame on the
    /// view is turned; a quarter of the reach deep if it was not a slab yet.
    /// Unticked, the box is the slab it was made from.
    /// </summary>
    private void SetBox(bool on)
    {
        if (_section is not { } plane || _cutter == null || _subject == null) return;
        if (on == plane.IsBox) return;
        if (!on)
        {
            SetSection(plane.AsSlab(plane.Thickness));
            RefreshStateLine();
            return;
        }
        SectionPlane slab = plane.IsSlab ? plane : plane.AsSlab(System.Math.Max(SectionReach * 0.25, LeastSlab));
        double[] across;
        if (_sectionHandle != null && _sectionHandle.Visible)
        {
            Vector3 u = (_subject.GlobalTransform.Basis.Inverse() * _sectionHandle.U).Normalized();
            across = new double[] { u.X, u.Y, u.Z };
        }
        else across = SectionCutter.InPlane(plane.Axis).U;
        if (slab.AsBox(across, 0, 1, 0, 1) is not { IsBox: true } turned) return;
        (double aLow, double aHigh) = _cutter.Extent(turned.Across!);
        (double uLow, double uHigh) = _cutter.Extent(turned.Up);
        double aMiddle = (aLow + aHigh) / 2, uMiddle = (uLow + uHigh) / 2;
        double aHalf = System.Math.Max((aHigh - aLow) / 4, LeastSlab), uHalf = System.Math.Max((uHigh - uLow) / 4, LeastSlab);
        if (slab.AsBox(turned.Across!, aMiddle - aHalf, aMiddle + aHalf, uMiddle - uHalf, uMiddle + uHalf) is { IsBox: true } box)
        {
            SetSection(box);
            RefreshStateLine();
        }
    }

    /// <summary>With two ends: keep what lies between them, or what lies outside them (the stretch between left undrawn).</summary>
    private void SetKeepOutside(bool outside)
    {
        if (_section is not { IsSlab: true } plane || plane.KeepsOutside == outside) return;
        _section = plane.KeepingOutside(outside);
        SectionShapeChanged();
        RefreshStateLine();
        SaveLayout();
    }

    /// <summary>Change how thick the slab or the box is, in the scan's units; its cut face stays where it is.</summary>
    private void SetSectionThickness(double thickness)
    {
        if (_section is not { IsSlab: true } plane) return;
        thickness = System.Math.Max(thickness, LeastSlab);
        if (thickness == plane.Thickness) return;
        _section = plane.WithThickness(thickness);
        SectionShapeChanged();
    }

    /// <summary>A side of the box was dragged (1 to 4: across high, across low, up high, up low): move it out by a distance in the world.</summary>
    private void MoveBoxSide(int side, float byInWorld)
    {
        if (_section is not { IsBox: true } plane) return;
        double by = byInWorld / ModelToWorld, least = LeastSlab;
        SectionPlane moved = side switch
        {
            1 => plane with { AcrossHigh = System.Math.Max(plane.AcrossHigh + by, plane.AcrossLow + least) },
            2 => plane with { AcrossLow = System.Math.Min(plane.AcrossLow - by, plane.AcrossHigh - least) },
            3 => plane with { UpHigh = System.Math.Max(plane.UpHigh + by, plane.UpLow + least) },
            _ => plane with { UpLow = System.Math.Min(plane.UpLow - by, plane.UpHigh - least) },
        };
        if (moved.Equals(plane)) return;
        _section = moved;
        SectionShapeChanged();
    }

    /// <summary>Give the box this breadth (across), height (up) and depth, in the scan's units, keeping its middle across the plane and its cut face.</summary>
    private void SetBoxSize(double across, double up, double depth)
    {
        if (_section is not { IsBox: true } plane) return;
        double least = LeastSlab;
        across = System.Math.Max(across, least);
        up = System.Math.Max(up, least);
        double aMiddle = (plane.AcrossLow + plane.AcrossHigh) / 2, uMiddle = (plane.UpLow + plane.UpHigh) / 2;
        _section = plane.WithThickness(System.Math.Max(depth, least)) with
        {
            AcrossLow = aMiddle - across / 2, AcrossHigh = aMiddle + across / 2, UpLow = uMiddle - up / 2, UpHigh = uMiddle + up / 2,
        };
        SectionShapeChanged();
    }

    private void SectionShapeChanged()
    {
        PushCutToShaders();
        _outlineDue = true;
        PlaceSectionHandle(keepItsTurn: true);
        RefreshSectionControls();
    }

    // ---- Its size, shown and typed ----------------------------------------------------------------

    private void BuildSectionSizeControls(VBoxContainer column)
    {
        _sectionSize = new Button
        {
            Name = "SectionSize",
            Visible = false,
            FocusMode = Control.FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("How far apart the slice's two ends are (or how big the box is: across × up × deep). Click to type it; or drag the far frame, or a side of the box, on the view"),
        };
        Bones.Ui.Look.FontSize(_sectionSize, 13);
        _sectionSize.Pressed += () => Later(StartTypingSectionSize);
        column.AddChild(_sectionSize);

        _sectionSizeType = new LineEdit
        {
            Name = "SectionSizeType",
            Visible = false,
            CustomMinimumSize = new Vector2(190f, 0f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("Two ends: how far apart they are (5 mm, or 4 % of the scan's reach). A box: across × up × deep (30 x 20 x 10 mm), or one figure for its depth. Enter takes it; Escape leaves it as it was"),
        };
        _sectionSizeType.TextSubmitted += text => Later(() => FinishTypingSectionSize(text));
        _sectionSizeType.FocusExited += () => Later(() => FinishTypingSectionSize(null));
        _sectionSizeType.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                _sectionSizeType.AcceptEvent();
                Later(() => FinishTypingSectionSize(null));
            }
        };
        column.AddChild(_sectionSizeType);
    }

    private string SectionSizeText()
    {
        if (_section is not { IsSlab: true } plane) return "";
        if (plane.IsBox)
            return "Box " + Measure.Show(plane.AcrossHigh - plane.AcrossLow) + " × " + Measure.Show(plane.UpHigh - plane.UpLow) + " × " + Measure.Show(plane.Thickness);
        return "Ends " + Measure.Show(plane.Thickness) + " apart";
    }

    private void RefreshSectionSize()
    {
        if (_sectionSize == null) return;
        bool slab = _section is { IsSlab: true };
        if (!slab && _sectionSizeType.Visible) FinishTypingSectionSize(null);
        _sectionSize.Visible = slab && !_sectionSizeType.Visible;
        _sectionSize.Text = SectionSizeText();
    }

    private void StartTypingSectionSize()
    {
        if (_section is not { IsSlab: true } plane || !IsInsideTree()) return;
        _sectionSize.Visible = false;
        string Plain(double length) => Measure.Show(length).Replace(" (?)", "");
        _sectionSizeType.Text = plane.IsBox
            ? $"{Plain(plane.AcrossHigh - plane.AcrossLow)} x {Plain(plane.UpHigh - plane.UpLow)} x {Plain(plane.Thickness)}"
            : Plain(plane.Thickness);
        _sectionSizeType.Visible = true;
        _sectionSizeType.GrabFocus();
        _sectionSizeType.SelectAll();
    }

    /// <summary>Take what was typed as the slab's thickness or the box's size; null leaves it as it was.</summary>
    private void FinishTypingSectionSize(string? typed)
    {
        if (!_sectionSizeType.Visible) return;
        _sectionSizeType.Visible = false;
        if (typed != null) TakeTypedSectionSize(typed);
        RefreshSectionSize();
    }

    /// <summary>Use a typed size. True when it could be read.</summary>
    private bool TakeTypedSectionSize(string typed)
    {
        if (_section is not { IsSlab: true } plane) return false;
        string[] parts = typed.ToLowerInvariant().Replace('×', 'x').Replace('*', 'x').Split('x', System.StringSplitOptions.TrimEntries | System.StringSplitOptions.RemoveEmptyEntries);
        // A unit written once, at the end, is the unit of every figure.
        string unit = "";
        string last = parts.Length > 0 ? parts[^1] : "";
        foreach (string mark in new[] { "mm", "in", "\"" })
            if (last.EndsWith(mark)) unit = mark;
        double?[] lengths = parts.Select(part => TypedLength(part.EndsWith("mm") || part.EndsWith("in") || part.EndsWith('"') || part.EndsWith('%') ? part : part + unit, SectionReach)).ToArray();
        if (lengths.Length == 0 || lengths.Any(l => l is not > 0)) return false;
        if (lengths.Length == 1)
        {
            SetSectionThickness(lengths[0]!.Value);
            return true;
        }
        if (lengths.Length == 3 && plane.IsBox)
        {
            SetBoxSize(lengths[0]!.Value, lengths[1]!.Value, lengths[2]!.Value);
            return true;
        }
        return false;
    }

    /// <summary>A typed length in the scan's units: a figure in the unit shown, or with mm, in or " after it; a share of <paramref name="whole"/> with %. Null for text that is not a length.</summary>
    private static double? TypedLength(string typed, double whole)
    {
        string text = typed.Trim().ToLowerInvariant().Replace(',', '.');
        LengthUnit unit = Measure.Unit;
        bool share = false;
        if (text.EndsWith("mm")) { unit = LengthUnit.Millimetres; text = text[..^2]; }
        else if (text.EndsWith("in")) { unit = LengthUnit.Inches; text = text[..^2]; }
        else if (text.EndsWith('"')) { unit = LengthUnit.Inches; text = text[..^1]; }
        else if (text.EndsWith('%')) { share = true; text = text[..^1]; }
        if (!double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) || double.IsNaN(value) || double.IsInfinity(value)) return null;
        if (share) return whole * value / 100.0;
        return value * Measure.MillimetresPer(unit) / System.Math.Max(Measure.ModelScale, 1e-12);
    }

    // ---- The handle, for a slab or a box ------------------------------------------------------------

    /// <summary>Put the handle on a box's cut face, its edges on the box's sides. False for anything but a box.</summary>
    private bool PlaceBoxHandle()
    {
        if (_section is not { IsBox: true } plane || _subject == null) return false;
        SectionFace cut = SectionFace.Of(plane)[0];
        double uMiddle = (cut.ULow + cut.UHigh) / 2, vMiddle = (cut.VLow + cut.VHigh) / 2;
        Vector3 Dir(double[] d) => new((float)d[0], (float)d[1], (float)d[2]);
        Vector3 middle = Dir(cut.Normal) * (float)cut.At + Dir(cut.U) * (float)uMiddle + Dir(cut.V) * (float)vMiddle;
        Transform3D toWorld = _subject.GlobalTransform;
        float scale = ModelToWorld;
        (Vector3 face, _, _) = CutInWorld(plane);
        _sectionHandle.PlaceBox(toWorld * middle, face, (toWorld.Basis * Dir(cut.U)).Normalized(), (toWorld.Basis * Dir(cut.V)).Normalized(),
            (float)(cut.UHigh - cut.ULow) / 2 * scale, (float)(cut.VHigh - cut.VLow) / 2 * scale, (float)plane.Thickness * scale);
        return true;
    }

    // ---- Caps: the faces of a slab or a box, closed where they pass through bone ----------------------

    /// <summary>The sides of the part kept, in the world, as (out of it, how far along that): the plane's cut face alone, or the faces of a slab or a box in the order of <see cref="SectionFace.Of"/>.</summary>
    private List<(Vector3 Out, float At)> SidesInWorld(SectionPlane plane)
    {
        List<(Vector3, float)> sides = new();
        if (!plane.IsSlab)
        {
            (Vector3 face, float at, _) = CutInWorld(plane);
            sides.Add((face, at));
            return sides;
        }
        foreach (SectionFace face in SectionFace.Of(plane))
        {
            (Vector3 n, float at, _) = WorldPlane(face.Normal, face.At);
            sides.Add((n, at));
        }
        return sides;
    }

    /// <summary>True when a place on a face of a slab or a box (in the world) lies in bone, where its cap is.</summary>
    private bool OnCapFace(int index, Vector3 inWorld)
    {
        if (_subject == null || index < 0 || index >= _caps.Count || _outlineDue) return false;
        CapFace cap = _caps[index];
        Vector3 p = _subject.GlobalTransform.AffineInverse() * inWorld;
        double x = p.X * cap.Face.U[0] + p.Y * cap.Face.U[1] + p.Z * cap.Face.U[2], y = p.X * cap.Face.V[0] + p.Y * cap.Face.V[1] + p.Z * cap.Face.V[2];
        return SectionMask.Inside(cap.Flat, x, y);
    }

    private void ClearCaps()
    {
        foreach (CapFace cap in _caps)
        {
            if (cap.Node != null && IsInstanceValid(cap.Node))
            {
                cap.Node.GetParent()?.RemoveChild(cap.Node);
                cap.Node.QueueFree();
            }
        }
        _caps.Clear();
    }

    /// <summary>The number of caps drawn now, for tests.</summary>
    private int CapsShown => _caps.Count(c => c.Node != null && IsInstanceValid(c.Node) && c.Node.Visible && c.Node.Mesh != null);

    private Shader CapShader => _capShader ??= new Shader
    {
        Code = @"shader_type spatial;
render_mode unshaded, shadows_disabled, cull_disabled;
uniform sampler2D mask : filter_linear, repeat_disable;
uniform vec4 fill : source_color = vec4(0.13, 0.34, 0.43, 1.0);
uniform vec4 hatch : source_color = vec4(0.55, 0.8, 0.88, 1.0);
uniform vec2 extent = vec2(1.0, 1.0);
uniform float pitch = 1.0;
void fragment() {
	if (texture(mask, UV).r < 0.5) {
		discard;
	}
	float stripe = (UV.x * extent.x + UV.y * extent.y) / pitch;
	float off_line = abs(fract(stripe) - 0.5);
	float soft = fwidth(stripe);
	float line = 1.0 - smoothstep(0.045, 0.045 + soft, off_line);
	ALBEDO = mix(fill.rgb, hatch.rgb, line);
}",
    };

    /// <summary>
    /// Work out the caps again for the slab or the box on show: for each
    /// face, the exact line its plane cuts from the scan, filled into a
    /// picture over the face (finer when still, coarser while a handle is
    /// dragged), on a flat piece lying on the face. The cut face's line is
    /// the outline already worked out.
    /// </summary>
    private void RebuildCaps()
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        if (_section is not { IsSlab: true } plane || _cutter == null || _subject == null)
        {
            ClearCaps();
            return;
        }
        List<SectionFace> faces = SectionFace.Of(plane);
        while (_caps.Count > faces.Count)
        {
            CapFace gone = _caps[^1];
            if (gone.Node != null && IsInstanceValid(gone.Node))
            {
                gone.Node.GetParent()?.RemoveChild(gone.Node);
                gone.Node.QueueFree();
            }
            _caps.RemoveAt(_caps.Count - 1);
        }
        while (_caps.Count < faces.Count) _caps.Add(new CapFace());
        int finest = _sectionHandle != null && _sectionHandle.IsDragging ? 256 : 768;
        double pitch = Mathf.Max(_subjectRadius, 0.0001f) * 0.045 / ModelToWorld;

        for (int i = 0; i < faces.Count; i++)
        {
            CapFace cap = _caps[i];
            SectionFace face = faces[i];
            cap.Face = face;
            SectionOutline outline = i == 0 && _outline != null ? _outline : _cutter.Cut(face.Normal, face.At);
            cap.Flat = SectionMask.Flat(outline, face.U, face.V);
            double uLow = face.ULow, uHigh = face.UHigh, vLow = face.VLow, vHigh = face.VHigh;
            if (!face.Bounded)
            {
                (uLow, uHigh, vLow, vHigh) = SectionMask.Reach(cap.Flat);
                double margin = System.Math.Max(uHigh - uLow, vHigh - vLow) * 0.02 + LeastSlab;
                uLow -= margin; uHigh += margin; vLow -= margin; vHigh += margin;
            }
            if (cap.Node == null || !IsInstanceValid(cap.Node))
            {
                cap.Node = new MeshInstance3D { Name = CapName + i, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                cap.Node.SetMeta(DrawnAidMark, true);
                _subject.AddChild(cap.Node);
            }
            if (cap.Flat.Count == 0 || double.IsNaN(uLow) || !(uHigh > uLow) || !(vHigh > vLow))
            {
                cap.Node.Mesh = null;
                cap.Node.Visible = false;
                continue;
            }
            double cell = System.Math.Max(uHigh - uLow, vHigh - vLow) / finest;
            int width = System.Math.Clamp((int)System.Math.Ceiling((uHigh - uLow) / cell), 1, finest), height = System.Math.Clamp((int)System.Math.Ceiling((vHigh - vLow) / cell), 1, finest);
            byte[] cells = SectionMask.Fill(cap.Flat, uLow, uHigh, vLow, vHigh, width, height);
            Image picture = Image.CreateFromData(width, height, false, Image.Format.R8, cells);
            if (cap.Mask != null && cap.Mask.GetWidth() == width && cap.Mask.GetHeight() == height) cap.Mask.Update(picture);
            else cap.Mask = ImageTexture.CreateFromImage(picture);

            Vector3 Dir(double[] d) => new((float)d[0], (float)d[1], (float)d[2]);
            Vector3 n = Dir(face.Normal) * (float)face.At, u = Dir(face.U), v = Dir(face.V);
            Vector3 Corner(double s, double t) => n + u * (float)s + v * (float)t;
            Vector3[] corners = { Corner(uLow, vLow), Corner(uHigh, vLow), Corner(uHigh, vHigh), Corner(uLow, vHigh) };
            Vector2[] uvs = { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) };
            Godot.Collections.Array arrays = new();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = corners;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
            ArrayMesh piece = new();
            piece.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            cap.Node.Mesh = piece;
            cap.Ink ??= new ShaderMaterial { Shader = CapShader };
            cap.Ink.SetShaderParameter("mask", cap.Mask);
            cap.Ink.SetShaderParameter("fill", CutFill);
            cap.Ink.SetShaderParameter("hatch", CutHatch);
            cap.Ink.SetShaderParameter("extent", new Vector2((float)(uHigh - uLow), (float)(vHigh - vLow)));
            cap.Ink.SetShaderParameter("pitch", (float)pitch);
            cap.Node.MaterialOverride = cap.Ink;
            cap.Node.Visible = _sectionFill;
        }
    }

    // ---- Saving the outline to a file -----------------------------------------------------------------

    private FileDialog? _outlineDialog;

    /// <summary>True when the section on show has an outline that can be saved: a plane or a slab that meets the scan. A box draws none.</summary>
    private bool CanSaveOutline => _section is { IsBox: false } && _outline is { Empty: false };

    private void AskWhereToSaveOutline()
    {
        if (!CanSaveOutline || !IsInsideTree()) return;
        if (_outlineDialog == null)
        {
            _outlineDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Title = "Save the slice's outline",
                Filters = new[] { "*.svg ; Drawing at true size (SVG)", "*.dxf ; Drawing for CAD programs, in millimetres (DXF)", "*.csv ; Points, in millimetres (CSV)" },
                Size = new Vector2I(900, 600),
            };
            _outlineDialog.FileSelected += path => SaveSectionOutline(path);
            AddChild(_outlineDialog);
        }
        string scan = _specimenOnShow?.Id is { Length: > 0 } id ? id : "scan";
        _outlineDialog.CurrentFile = $"{scan}-section-{_section!.Kind}.svg";
        _outlineDialog.PopupCentered();
    }

    private FileDialog? _landmarksDialog;

    /// <summary>Ask where to save the scan's points as landmarks (This scan › Save the points as landmarks…).</summary>
    private void AskWhereToSaveLandmarks()
    {
        if (_specimenOnShow == null || !IsInsideTree() || LandmarkExport.PointsOf(_modelPanel.AllAnnotations()).Count == 0) return;
        if (_landmarksDialog == null)
        {
            _landmarksDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Title = "Save the points as landmarks",
                Filters = new[] { "*.fcsv ; Markups for 3D Slicer and SlicerMorph (FCSV)", "*.csv ; A table, in millimetres (CSV)" },
                Size = new Vector2I(900, 600),
            };
            _landmarksDialog.FileSelected += path => SaveLandmarks(path);
            AddChild(_landmarksDialog);
        }
        _landmarksDialog.CurrentFile = $"{_specimenOnShow.Id}-landmarks.fcsv";
        _landmarksDialog.PopupCentered();
    }

    /// <summary>
    /// Write the scan's points as landmarks: a table for a name ending .csv,
    /// a Slicer markups file otherwise (".fcsv" added when the name has no
    /// ending). Returns false when there are none or the file could not be
    /// written; either way the person is told.
    /// </summary>
    private bool SaveLandmarks(string path)
    {
        List<Annotation> points = LandmarkExport.PointsOf(_modelPanel.AllAnnotations());
        if (points.Count == 0) return false;
        bool table = path.EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase);
        if (!table && !path.EndsWith(".fcsv", System.StringComparison.OrdinalIgnoreCase)) path += ".fcsv";
        try
        {
            System.IO.File.WriteAllText(path, table ? LandmarkExport.Csv(points, Measure.ModelScale) : LandmarkExport.Fcsv(points, Measure.ModelScale), new System.Text.UTF8Encoding(false));
        }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            Notice("The landmarks could not be saved. " + e.Message);
            return false;
        }
        Notice($"Saved {System.IO.Path.GetFileName(path)}: {points.Count} landmark{(points.Count == 1 ? "" : "s")}, in millimetres, in the scan's own coordinates."
            + (Measure.ScaleUnconfirmed ? "\n\nThis scan's scale is not confirmed, so the places in the file may be wrong." : ""));
        return true;
    }

    /// <summary>The lines written under the drawing: the scan, the section, its figures, where the scan came from, and how to read the size.</summary>
    private List<string> OutlineCaption(SectionPlane plane, SectionOutline outline)
    {
        List<string> lines = new();
        string name = _subjectLabel.Split('\n')[0].Trim();
        if (name.Length > 0) lines.Add(name);
        lines.Add("Slice: " + SectionName(plane) + " · " + SectionPlaceText());
        if (plane.IsSlab) lines.Add("The cut face of a slice with two ends (" + SectionSizeText().ToLowerInvariant() + ")");
        lines.AddRange(SectionFigures.Lines(outline));
        if (_specimenOnShow is { } specimen)
        {
            string who = specimen.Provenance.Attribution.Length > 0 ? specimen.Provenance.Attribution : specimen.Provenance.Source;
            if (who.Length > 0) lines.Add("Scan: " + who + (specimen.Provenance.Licence.Length > 0 ? " · Licence: " + specimen.Provenance.Licence : ""));
        }
        if (Measure.ScaleUnconfirmed) lines.Add("This scan's scale is not confirmed: its sizes may be wrong.");
        lines.Add("Printed at 100 %, 1 mm on paper is 1 mm of bone. Seen from the side the cut face looks toward.");
        return lines;
    }

    /// <summary>
    /// Write the section's outline to a file: a drawing at true size for a
    /// name ending .svg (or with no ending), a CAD drawing for one ending
    /// .dxf, its points for one ending .csv.
    /// Returns false when there is no outline to save or the file could not
    /// be written; either way the person is told.
    /// </summary>
    private bool SaveSectionOutline(string path)
    {
        if (_section is not { } plane || _outline is not { Empty: false } outline || plane.IsBox) return false;
        bool points = path.EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase), cad = path.EndsWith(".dxf", System.StringComparison.OrdinalIgnoreCase);
        if (!points && !cad && !path.EndsWith(".svg", System.StringComparison.OrdinalIgnoreCase)) path += ".svg";
        double millimetres = Measure.ModelScale;
        try
        {
            string text = points ? SectionExport.Csv(outline, plane, millimetres)
                : cad ? SectionExport.Dxf(outline, plane, millimetres, OutlineCaption(plane, outline))
                : SectionExport.Svg(outline, plane, millimetres, OutlineCaption(plane, outline));
            System.IO.File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
        }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            Notice("The outline could not be saved. " + e.Message);
            return false;
        }
        int lines = outline.Loops.Count, count = outline.Loops.Sum(l => l.PointCount);
        Notice($"Saved {System.IO.Path.GetFileName(path)}: {lines} line{(lines == 1 ? "" : "s")}, {count} points"
            + (points ? ", in millimetres." : cad ? ", drawn at true size in millimetres, for CAD programs." : ", drawn at true size: printed at 100 %, a millimetre of bone is a millimetre on paper.")
            + (Measure.ScaleUnconfirmed ? "\n\nThis scan's scale is not confirmed, so the sizes in the file may be wrong." : ""));
        return true;
    }
}
