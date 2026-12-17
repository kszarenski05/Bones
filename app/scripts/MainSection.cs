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
/// Sections: a plane through the scan on show, with the part on one side of
/// it left undrawn so that the inside can be seen. The cut is filled in a
/// flat hatched tone that is plainly not bone, the line the plane cuts from
/// the surface is worked out exactly, and its figures are given. A section
/// is a way of looking: nothing here changes a scan, and nothing drawn for
/// it is ever written into one.
/// </summary>
public partial class Main
{
    private SectionPlane? _section;
    private bool _sectionFill = true, _sectionOutlineShown = true;
    private ModelOrientation? _sectionOrientation;

    /// <summary>The scan's surface as the section cutter holds it, worked out once in the background.</summary>
    private SectionCutter? _cutter;
    private Node3D? _cutterFor;
    private Task<SectionCutter>? _cutterTask;
    /// <summary>A plane asked for by its kind while the scan's surface is still being read: placed as soon as that is done.</summary>
    private (string Kind, Vector3? Through)? _sectionWanted;
    /// <summary>The view panel's eye a wanted section was asked from (Section through here on its menu, D-227): it faces that eye when laid. Null: the main view's.</summary>
    private Camera3D? _sectionWantedEye;

    private SectionOutline? _outline;
    private bool _outlineDue;
    /// <summary>The closed loops of the outline as x y pairs in the plane, for telling whether a spot of the plane is in bone.</summary>
    private readonly List<double[]> _outlineFlat = new();
    private double[] _outlineU = { 1, 0, 0 }, _outlineV = { 0, 1, 0 };
    private (double Low, double High) _sectionExtent;
    /// <summary>The middle of the outline last worked out (in the model's coordinates) and how far its lines reach from there; no reach while there is none.</summary>
    private double[] _outlineMiddle = { 0, 0, 0 };
    private double _outlineReach;
    private MeshInstance3D? _outlineNode;
    private ShaderMaterial? _outlineInk, _sectionFillMaterial;

    private Bones.View.SectionHandle _sectionHandle = null!;
    private Control _sectionBox = null!;
    private VSlider _sectionSlider = null!;
    private Button _sectionPlace = null!;
    private LineEdit _sectionType = null!;
    private Label _sectionFigures = null!;
    private PanelContainer _sectionFiguresBacking = null!;
    private PopupMenu _sectionPopup = null!, _sectionPopupMove = null!;
    /// <summary>A scratch menu the section planes through a spot are written into, read as the model's menu › Section through here; never shown.</summary>
    private PopupMenu? _sectionHere;
    private bool _sectionControlsUpdating;
    /// <summary>A section asked for on the command line with "--display=", for pictures: laid once the scan is on show.</summary>
    private string _sectionFromCommandLine = "";

    private const int SectionTransverse = 10050, SectionSagittal = 10051, SectionCoronal = 10052, SectionAcross = 10053, SectionFacing = 10054,
        SectionFlip = 10055, SectionFillTick = 10056, SectionOutlineTick = 10057, SectionRemove = 10058, SectionCopy = 10059,
        SectionHereTransverse = 10060, SectionHereSagittal = 10061, SectionHereCoronal = 10062, SectionHereAcross = 10063, SectionHereFacing = 10064,
        SectionMove20 = 10065, SectionMove35 = 10066, SectionMove50 = 10067, SectionMove65 = 10068, SectionMove80 = 10069, SectionTypePlace = 10070,
        DisplaySubSection = 10071, ViewSubSectionHere = 10072, SectionSubMove = 10073, SectionNeedsViews = 10074, SectionSquare = 10075;

    private const string OutlineName = "Bones_section_outline", ClippedMark = "bones_section_surfaces";

    /// <summary>The cut face: a flat slate blue no bone has, with lighter hatching, as a cut is shown in a drawing.</summary>
    private static readonly Color CutFill = new(0.13f, 0.34f, 0.43f), CutHatch = new(0.55f, 0.8f, 0.88f), SectionAccent = new(0.45f, 0.9f, 1f);

    // ---- What the shaders are told ---------------------------------------------------------

    private static bool _cutUniformsReady;

    /// <summary>
    /// Every surface the app draws for a scan asks the same two values where
    /// the cut is, so one change moves the cut for all of them. They are
    /// added to the engine once, before the first shader that reads them.
    /// </summary>
    private static void EnsureCutUniforms()
    {
        if (_cutUniformsReady) return;
        _cutUniformsReady = true;
        RenderingServer.GlobalShaderParameterAdd("bones_cut", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 0f, 1f, 0f));
        RenderingServer.GlobalShaderParameterAdd("bones_cut_use", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 0f, 0f, 0f));
        // A box's two other directions: the way each looks and how far along it the box ends, with the box's width that way in bones_cut_use.z and w.
        RenderingServer.GlobalShaderParameterAdd("bones_cut_b", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(1f, 0f, 0f, 0f));
        RenderingServer.GlobalShaderParameterAdd("bones_cut_c", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 1f, 0f, 0f));
    }

    /// <summary>Shader text: where the cut is, and whether a place in the world lies in the part left undrawn.</summary>
    private const string CutInShader = @"
global uniform vec4 bones_cut;
global uniform vec4 bones_cut_use;
global uniform vec4 bones_cut_b;
global uniform vec4 bones_cut_c;
bool bones_cut_away(vec3 at) {
	if (bones_cut_use.x < 0.5) {
		return false;
	}
	bool away = false;
	float beyond = dot(at, bones_cut.xyz) - bones_cut.w;
	if (beyond > 0.0 || (bones_cut_use.y > 0.0 && beyond < -bones_cut_use.y)) {
		away = true;
	}
	if (!away && bones_cut_use.z > 0.0) {
		float across = dot(at, bones_cut_b.xyz) - bones_cut_b.w;
		if (across > 0.0 || across < -bones_cut_use.z) {
			away = true;
		}
	}
	if (!away && bones_cut_use.w > 0.0) {
		float up = dot(at, bones_cut_c.xyz) - bones_cut_c.w;
		if (up > 0.0 || up < -bones_cut_use.w) {
			away = true;
		}
	}
	// Kept outside its two ends (bones_cut_use.x is 2): what lies between them is the part left undrawn.
	if (bones_cut_use.x > 1.5) {
		return !away;
	}
	return away;
}
";

    /// <summary>Shader text for the start of a fragment function: draw nothing in the part cut away.</summary>
    private const string CutAwayHere = @"
	if (bones_cut_away((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz)) {
		discard;
	}
";

    /// <summary>The cut as the world sees it: the way its face looks, how far along that the plane is, and the thickness kept (0 for everything behind it).</summary>
    private (Vector3 Face, float At, float Thickness) CutInWorld(SectionPlane plane)
    {
        Transform3D toWorld = _subject?.GlobalTransform ?? Transform3D.Identity;
        double[] face = plane.FaceDirection;
        Vector3 inModel = new((float)face[0], (float)face[1], (float)face[2]);
        float at = (float)(plane.KeepBeyond ? -plane.At : plane.At);
        Vector3 onPlane = toWorld * (inModel * at);
        Vector3 inWorld = (toWorld.Basis.Inverse().Transposed() * inModel).Normalized();
        float scale = (toWorld.Basis * inModel).Length();
        return (inWorld, inWorld.Dot(onPlane), (float)plane.Thickness * scale);
    }

    /// <summary>A plane given in the model's coordinates (the way it looks, and how far along that it is) as the world sees it, with the world's length of one of the model's units along it.</summary>
    private (Vector3 Face, float At, float Scale) WorldPlane(double[] direction, double at)
    {
        Transform3D toWorld = _subject?.GlobalTransform ?? Transform3D.Identity;
        Vector3 inModel = new((float)direction[0], (float)direction[1], (float)direction[2]);
        Vector3 onPlane = toWorld * (inModel * (float)at);
        Vector3 inWorld = (toWorld.Basis.Inverse().Transposed() * inModel).Normalized();
        return (inWorld, inWorld.Dot(onPlane), (toWorld.Basis * inModel).Length());
    }

    /// <summary>What the shaders were last told of the cut's use: on (1, or 2 when what is outside its two ends is kept), its thickness, a box's two widths. For tests.</summary>
    private Vector4 _cutUseTold;

    private void PushCutToShaders()
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        EnsureCutUniforms();
        if (_section is not { } plane || _subject == null)
        {
            RenderingServer.GlobalShaderParameterSet("bones_cut_use", new Vector4(0f, 0f, 0f, 0f));
            _cutUseTold = Vector4.Zero;
            return;
        }
        (Vector3 face, float at, float thickness) = CutInWorld(plane);
        RenderingServer.GlobalShaderParameterSet("bones_cut", new Vector4(face.X, face.Y, face.Z, at));
        float acrossWidth = 0f, upWidth = 0f;
        if (plane.IsBox)
        {
            (Vector3 b, float bAt, float bScale) = WorldPlane(plane.Across!, plane.AcrossHigh);
            (Vector3 c, float cAt, float cScale) = WorldPlane(plane.Up, plane.UpHigh);
            RenderingServer.GlobalShaderParameterSet("bones_cut_b", new Vector4(b.X, b.Y, b.Z, bAt));
            RenderingServer.GlobalShaderParameterSet("bones_cut_c", new Vector4(c.X, c.Y, c.Z, cAt));
            acrossWidth = (float)(plane.AcrossHigh - plane.AcrossLow) * bScale;
            upWidth = (float)(plane.UpHigh - plane.UpLow) * cScale;
        }
        _cutUseTold = new Vector4(plane.KeepsOutside ? 2f : 1f, thickness, acrossWidth, upWidth);
        RenderingServer.GlobalShaderParameterSet("bones_cut_use", _cutUseTold);
    }

    // ---- The scan's own surfaces, drawn with the cut ----------------------------------------

    private readonly Dictionary<Material, Material> _clippedCopies = new();
    private readonly Dictionary<string, Shader> _clippedShaders = new();

    private static Vector4 ChannelOf(BaseMaterial3D.TextureChannel channel) => channel switch
    {
        BaseMaterial3D.TextureChannel.Red => new Vector4(1f, 0f, 0f, 0f),
        BaseMaterial3D.TextureChannel.Green => new Vector4(0f, 1f, 0f, 0f),
        BaseMaterial3D.TextureChannel.Blue => new Vector4(0f, 0f, 1f, 0f),
        BaseMaterial3D.TextureChannel.Alpha => new Vector4(0f, 0f, 0f, 1f),
        _ => new Vector4(1f / 3f, 1f / 3f, 1f / 3f, 0f),
    };

    /// <summary>
    /// A material that draws as the given one does, except that it draws
    /// nothing in the part cut away. The scan's own material is left as it
    /// is: the copy is put in its place only while a section is on. The
    /// copy takes over what scans' materials carry: colour and its picture,
    /// colour stored at each point, roughness, metal, a normal picture,
    /// shading in hollows, glow, and see-through.
    /// </summary>
    private Material ClippedCopy(Material original)
    {
        if (original is not BaseMaterial3D m) return original;
        if (_clippedCopies.TryGetValue(original, out Material? made)) return made;
        EnsureCutUniforms();

        bool unshaded = m.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded;
        bool scissor = m.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor;
        bool alpha = m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && !scissor;
        bool picture = m.AlbedoTexture != null, pointColour = m.VertexColorUseAsAlbedo;
        bool metalPicture = !unshaded && m.MetallicTexture != null, roughPicture = !unshaded && m.RoughnessTexture != null;
        bool normalPicture = !unshaded && m.NormalEnabled && m.NormalTexture != null;
        bool hollows = !unshaded && m.AOEnabled && m.AOTexture != null;
        bool glow = m.EmissionEnabled, glowPicture = glow && m.EmissionTexture != null;

        string filter = m.TextureFilter switch
        {
            BaseMaterial3D.TextureFilterEnum.Nearest => "filter_nearest",
            BaseMaterial3D.TextureFilterEnum.Linear => "filter_linear",
            BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps => "filter_nearest_mipmap",
            BaseMaterial3D.TextureFilterEnum.NearestWithMipmapsAnisotropic => "filter_nearest_mipmap_anisotropic",
            BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic => "filter_linear_mipmap_anisotropic",
            _ => "filter_linear_mipmap",
        } + (m.TextureRepeat ? ", repeat_enable" : ", repeat_disable");
        string cull = m.CullMode switch { BaseMaterial3D.CullModeEnum.Disabled => "cull_disabled", BaseMaterial3D.CullModeEnum.Front => "cull_front", _ => "cull_back" };
        string depth = m.DepthDrawMode switch { BaseMaterial3D.DepthDrawModeEnum.Always => "depth_draw_always", BaseMaterial3D.DepthDrawModeEnum.Disabled => "depth_draw_never", _ => "depth_draw_opaque" };

        System.Text.StringBuilder code = new();
        code.Append("shader_type spatial;\nrender_mode blend_mix, ").Append(depth).Append(", ").Append(cull);
        code.Append(unshaded ? ", unshaded" : ", diffuse_burley, specular_schlick_ggx");
        if (m.NoDepthTest) code.Append(", depth_test_disabled");
        code.Append(";\nuniform vec4 albedo : source_color;\nuniform vec3 uv1_scale;\nuniform vec3 uv1_offset;\n");
        if (picture) code.Append("uniform sampler2D texture_albedo : source_color, ").Append(filter).Append(";\n");
        if (!unshaded) code.Append("uniform float roughness : hint_range(0.0, 1.0);\nuniform float metallic : hint_range(0.0, 1.0);\nuniform float specular : hint_range(0.0, 1.0);\n");
        if (metalPicture) code.Append("uniform sampler2D texture_metallic : hint_default_white, ").Append(filter).Append(";\nuniform vec4 metallic_texture_channel;\n");
        if (roughPicture) code.Append("uniform sampler2D texture_roughness : hint_roughness_g, ").Append(filter).Append(";\nuniform vec4 roughness_texture_channel;\n");
        if (normalPicture) code.Append("uniform sampler2D texture_normal : hint_roughness_normal, ").Append(filter).Append(";\nuniform float normal_scale;\n");
        if (hollows) code.Append("uniform sampler2D texture_ambient_occlusion : hint_default_white, ").Append(filter).Append(";\nuniform vec4 ao_texture_channel;\nuniform float ao_light_affect;\n");
        if (glow) code.Append("uniform vec4 emission : source_color;\nuniform float emission_energy;\n");
        if (glowPicture) code.Append("uniform sampler2D texture_emission : source_color, hint_default_black, ").Append(filter).Append(";\n");
        if (scissor) code.Append("uniform float alpha_scissor_threshold;\n");
        code.Append(CutInShader);
        code.Append("void vertex() {\n\tUV = UV * uv1_scale.xy + uv1_offset.xy;\n");
        if (pointColour && m.VertexColorIsSrgb)
            code.Append("\tCOLOR.rgb = mix(pow((COLOR.rgb + vec3(0.055)) * (1.0 / 1.055), vec3(2.4)), COLOR.rgb * (1.0 / 12.92), lessThan(COLOR.rgb, vec3(0.04045)));\n");
        code.Append("}\nvoid fragment() {").Append(CutAwayHere);
        code.Append(picture ? "\tvec4 albedo_tex = texture(texture_albedo, UV);\n" : "\tvec4 albedo_tex = vec4(1.0);\n");
        if (pointColour) code.Append("\talbedo_tex *= COLOR;\n");
        code.Append("\tALBEDO = albedo.rgb * albedo_tex.rgb;\n");
        if (!unshaded)
        {
            code.Append(metalPicture ? "\tMETALLIC = dot(texture(texture_metallic, UV), metallic_texture_channel) * metallic;\n" : "\tMETALLIC = metallic;\n");
            code.Append(roughPicture ? "\tROUGHNESS = dot(texture(texture_roughness, UV), roughness_texture_channel) * roughness;\n" : "\tROUGHNESS = roughness;\n");
            code.Append("\tSPECULAR = specular;\n");
        }
        if (normalPicture) code.Append("\tNORMAL_MAP = texture(texture_normal, UV).rgb;\n\tNORMAL_MAP_DEPTH = normal_scale;\n");
        if (hollows) code.Append("\tAO = dot(texture(texture_ambient_occlusion, UV), ao_texture_channel);\n\tAO_LIGHT_AFFECT = ao_light_affect;\n");
        if (glow) code.Append(glowPicture ? "\tEMISSION = (emission.rgb + texture(texture_emission, UV).rgb) * emission_energy;\n" : "\tEMISSION = emission.rgb * emission_energy;\n");
        if (alpha || scissor) code.Append("\tALPHA = albedo.a * albedo_tex.a;\n");
        if (scissor) code.Append("\tALPHA_SCISSOR_THRESHOLD = alpha_scissor_threshold;\n");
        code.Append("}\n");

        string text = code.ToString();
        if (!_clippedShaders.TryGetValue(text, out Shader? shader))
        {
            shader = new Shader { Code = text };
            _clippedShaders[text] = shader;
        }
        ShaderMaterial copy = new() { Shader = shader, RenderPriority = m.RenderPriority };
        copy.SetShaderParameter("albedo", m.AlbedoColor);
        copy.SetShaderParameter("uv1_scale", m.Uv1Scale);
        copy.SetShaderParameter("uv1_offset", m.Uv1Offset);
        if (picture) copy.SetShaderParameter("texture_albedo", m.AlbedoTexture!);
        if (!unshaded)
        {
            copy.SetShaderParameter("roughness", m.Roughness);
            copy.SetShaderParameter("metallic", m.Metallic);
            copy.SetShaderParameter("specular", m.MetallicSpecular);
        }
        if (metalPicture)
        {
            copy.SetShaderParameter("texture_metallic", m.MetallicTexture!);
            copy.SetShaderParameter("metallic_texture_channel", ChannelOf(m.MetallicTextureChannel));
        }
        if (roughPicture)
        {
            copy.SetShaderParameter("texture_roughness", m.RoughnessTexture!);
            copy.SetShaderParameter("roughness_texture_channel", ChannelOf(m.RoughnessTextureChannel));
        }
        if (normalPicture)
        {
            copy.SetShaderParameter("texture_normal", m.NormalTexture!);
            copy.SetShaderParameter("normal_scale", m.NormalScale);
        }
        if (hollows)
        {
            copy.SetShaderParameter("texture_ambient_occlusion", m.AOTexture!);
            copy.SetShaderParameter("ao_texture_channel", ChannelOf(m.AOTextureChannel));
            copy.SetShaderParameter("ao_light_affect", m.AOLightAffect);
        }
        if (glow)
        {
            copy.SetShaderParameter("emission", m.Emission);
            copy.SetShaderParameter("emission_energy", m.EmissionEnergyMultiplier);
        }
        if (glowPicture) copy.SetShaderParameter("texture_emission", m.EmissionTexture!);
        if (scissor) copy.SetShaderParameter("alpha_scissor_threshold", m.AlphaScissorThreshold);
        _clippedCopies[original] = copy;
        return copy;
    }

    /// <summary>The material a part of the scan is drawn with in the surface mode chosen, with no section.</summary>
    private Material? MaterialOfMode(MeshInstance3D mesh)
    {
        Variant kept = mesh.GetMeta(AsScannedMark);
        return _surfaceMode switch
        {
            SurfaceMode.PlainBone => NeutralMaterial(),
            SurfaceMode.SeeThrough => SeeThroughMaterial(),
            _ => kept.VariantType == Variant.Type.Object ? kept.As<Material>() : null,
        };
    }

    /// <summary>With a section on, put each part's material aside for a copy that leaves the cut-away part undrawn.</summary>
    private void ClipSurfaces()
    {
        if (_section == null) return;
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            if (mesh.MaterialOverride is BaseMaterial3D whole)
            {
                mesh.MaterialOverride = ClippedCopy(whole);
            }
            else if (mesh.MaterialOverride == null && mesh.Mesh != null)
            {
                // The scan draws with the materials of its own file: each gets its copy, laid over it for now.
                int count = mesh.Mesh.GetSurfaceCount();
                for (int surface = 0; surface < count; surface++)
                    if (mesh.Mesh.SurfaceGetMaterial(surface) is BaseMaterial3D own) mesh.SetSurfaceOverrideMaterial(surface, ClippedCopy(own));
                mesh.SetMeta(ClippedMark, true);
            }
            if (mesh.MaterialOverlay is BaseMaterial3D over) mesh.MaterialOverlay = ClippedCopy(over);
        }
    }

    /// <summary>Take the copies off again: every part is drawn with its own material, as before the section.</summary>
    private void UnclipSurfaces()
    {
        foreach (MeshInstance3D mesh in _meshes)
        {
            if (!IsInstanceValid(mesh)) continue;
            if (mesh.HasMeta(ClippedMark))
            {
                int count = mesh.Mesh?.GetSurfaceCount() ?? 0;
                for (int surface = 0; surface < count; surface++) mesh.SetSurfaceOverrideMaterial(surface, null);
                mesh.RemoveMeta(ClippedMark);
            }
            if (mesh.HasMeta(AsScannedMark)) mesh.MaterialOverride = MaterialOfMode(mesh);
            if (mesh.MaterialOverlay != null && mesh.MaterialOverlay != _highlight) mesh.MaterialOverlay = mesh == _selected ? _highlight : null;
        }
    }

    /// <summary>True when every part of the scan on show is drawn by a material that leaves the cut-away part undrawn, for tests.</summary>
    private bool SurfacesAreClipped => _meshes.Count > 0 && _meshes.All(m => m.MaterialOverride is ShaderMaterial
        || (m.HasMeta(ClippedMark) && Enumerable.Range(0, m.Mesh.GetSurfaceCount()).All(s => m.GetSurfaceOverrideMaterial(s) is ShaderMaterial)));

    /// <summary>
    /// The faces that look away from the viewer, where a section shows them:
    /// seen through the cut they are the cut face, drawn flat and hatched as
    /// if on the plane itself; seen any other way they are the inside of an
    /// open scan, tinted or left out as the Display menu says.
    /// </summary>
    private ShaderMaterial SectionFill(float lift)
    {
        EnsureCutUniforms();
        _sectionFillMaterial ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode cull_front, unshaded, shadows_disabled;
uniform vec4 fill : source_color = vec4(0.13, 0.34, 0.43, 1.0);
uniform vec4 hatch : source_color = vec4(0.55, 0.8, 0.88, 1.0);
uniform vec4 tint : source_color = vec4(0.46, 0.2, 0.56, 1.0);
uniform float pitch = 1.0;
uniform bool fill_cut = true;
uniform bool tint_inside = false;" + CutInShader + LiftTowardTheEye + @"
void fragment() {
	vec3 at = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (bones_cut_away(at)) {
		discard;
	}
	bool through_cut = false;
	vec3 on_cut = at;
	if (bones_cut_use.x > 0.5 && fill_cut) {
		bool perspective = PROJECTION_MATRIX[3][3] == 0.0;
		vec3 way = perspective ? normalize(at - CAMERA_POSITION_WORLD) : CAMERA_DIRECTION_WORLD;
		float slope = dot(way, bones_cut.xyz);
		float beyond = dot(at, bones_cut.xyz) - bones_cut.w;
		float back = -1.0;
		vec3 square_to = bones_cut.xyz;
		if (slope < -0.000001) {
			// Looking in through the cut: where the line of sight crossed the plane.
			back = beyond / slope;
		} else if (slope > 0.000001 && bones_cut_use.y > 0.0) {
			// A slab seen from behind: its far face.
			back = (beyond + bones_cut_use.y) / slope;
		}
		if (back >= 0.0 && (!perspective || back < distance(at, CAMERA_POSITION_WORLD))) {
			through_cut = true;
			on_cut = at - way * back;
		}
		if (through_cut) {
			vec3 other = abs(square_to.x) < 0.9 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
			vec3 u = normalize(cross(square_to, other));
			vec3 v = cross(square_to, u);
			float stripe = (dot(on_cut, u) + dot(on_cut, v)) / pitch;
			float off_line = abs(fract(stripe) - 0.5);
			float soft = fwidth(stripe);
			float line = 1.0 - smoothstep(0.045, 0.045 + soft, off_line);
			ALBEDO = mix(fill.rgb, hatch.rgb, line * hatch.a);
		}
	}
	if (!through_cut) {
		if (!tint_inside) {
			discard;
		}
		float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
		ALBEDO = tint.rgb * (0.5 + 0.5 * facing);
	}
}",
            },
        };
        _sectionFillMaterial.SetShaderParameter("lift", lift);
        _sectionFillMaterial.SetShaderParameter("fill", CutFill);
        _sectionFillMaterial.SetShaderParameter("hatch", CutHatch);
        _sectionFillMaterial.SetShaderParameter("pitch", Mathf.Max(_subjectRadius, 0.0001f) * 0.045f);
        _sectionFillMaterial.SetShaderParameter("fill_cut", FillsThroughTheCut);
        _sectionFillMaterial.SetShaderParameter("tint_inside", _insideTint && _surfaceMode != SurfaceMode.SeeThrough);
        return _sectionFillMaterial;
    }

    /// <summary>True when the cut is filled by the faces seen through it: a plane alone. A slab's and a box's faces are closed by caps of their own.</summary>
    private bool FillsThroughTheCut => (_sectionFill || _sessionCut) && _section is not { IsSlab: true };

    // ---- Building: the handle on the view, the slider and the figures ---------------------------

    /// <summary>The handle of the section plane, drawn on the view with the other marks, under every section of the window.</summary>
    private void BuildSectionHandle(Node layer)
    {
        _sectionHandle = new Bones.View.SectionHandle { Name = "SectionHandle", Visible = false };
        _sectionHandle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _sectionHandle.Camera = () => _subject == null ? null : _rig.Camera;
        _sectionHandle.Moved += by => MoveSectionBy(by);
        _sectionHandle.Tilted += face => TiltSectionTo(face);
        _sectionHandle.DepthDragged += depth => SetSectionThickness(depth / ModelToWorld);
        _sectionHandle.SideDragged += (side, by) => MoveBoxSide(side, by);
        // Caps are worked out coarser while a handle is dragged: finer again once it is let go.
        _sectionHandle.DragEnded += () => { PlaceSectionHandle(keepItsTurn: true); _outlineDue = _section != null; RefreshSectionControls(); RefreshStateLine(); };
        _sectionHandle.MenuWanted += at => OpenSectionPopup(at);
        layer.AddChild(_sectionHandle);
    }

    /// <summary>
    /// What a section shows of itself while it is on, at the left edge of
    /// the model view: a slider for where the plane is, that place as a
    /// figure that can be typed, and the figures of the outline. None of it
    /// is there without a section.
    /// </summary>
    private Control BuildSectionControls()
    {
        MarginContainer room = new() { Name = "SectionRoom", SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        room.AddThemeConstantOverride("margin_top", 8);
        room.AddThemeConstantOverride("margin_bottom", 8);
        // The left edge holds the section's controls while a section is on, and beside them the key of a colour map while one is on.
        HBoxContainer edge = new() { Name = "ViewLeftEdge", MouseFilter = Control.MouseFilterEnum.Ignore };
        edge.AddThemeConstantOverride("separation", 8);
        room.AddChild(edge);
        HBoxContainer box = new() { Name = "SectionControls", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 8);
        edge.AddChild(box);
        edge.AddChild(BuildColourMapLegend());
        _sectionBox = box;

        _sectionSlider = new VSlider
        {
            Name = "SectionSlider",
            MinValue = 0, MaxValue = 100, Step = 0.1,
            CustomMinimumSize = new Vector2(30f, 160f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Where the slice is along the scan, from one end (0 %) to the other (100 %). Drag to move it"),
        };
        _sectionSlider.ValueChanged += value =>
        {
            if (!_sectionControlsUpdating) MoveSectionToShare(value / 100.0);
        };
        _sectionSlider.DragEnded += _ => RefreshStateLine();
        box.AddChild(_sectionSlider);

        VBoxContainer column = new() { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkEnd };
        column.AddThemeConstantOverride("separation", 4);
        box.AddChild(column);

        _sectionPlace = new Button
        {
            Name = "SectionPlace",
            FocusMode = Control.FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("Where the slice is: its share of the scan's length, and how far from the end. Click to type a place: 50 % or a distance"),
        };
        Bones.Ui.Look.FontSize(_sectionPlace, 15);
        _sectionPlace.Pressed += () => Later(StartTypingSectionPlace);
        column.AddChild(_sectionPlace);

        _sectionType = new LineEdit
        {
            Name = "SectionType",
            Visible = false,
            CustomMinimumSize = new Vector2(150f, 0f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            PlaceholderText = "50 % or a distance",
            TooltipText = Bones.Ui.Tips.Text("Type a share of the length (50 %) or a distance from the end, then Enter. Escape leaves it as it was"),
        };
        _sectionType.TextSubmitted += text => Later(() => FinishTypingSectionPlace(text));
        _sectionType.FocusExited += () => Later(() => FinishTypingSectionPlace(null));
        _sectionType.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                _sectionType.AcceptEvent();
                Later(() => FinishTypingSectionPlace(null));
            }
        };
        column.AddChild(_sectionType);
        BuildSectionSizeControls(column);

        _sectionFiguresBacking = new PanelContainer { Name = "SectionFigures", MouseFilter = Control.MouseFilterEnum.Stop, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("The figures of the line this slice cuts from the scan's surface. Right-click for the slice's menu") };
        _sectionFiguresBacking.AddThemeStyleboxOverride("panel", Backing(Bones.Ui.Look.OverViewStrong, 10));
        _sectionFiguresBacking.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) Later(() => OpenSectionPopup(DisplayServer.MouseGetPosition()));
        };
        _sectionFigures = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_sectionFigures, 13);
        _sectionFiguresBacking.AddChild(_sectionFigures);
        column.AddChild(_sectionFiguresBacking);

        _sectionPopup = NewMenu(this, "SectionMenu");
        _sectionPopup.HideOnCheckableItemSelection = false;
        _sectionPopupMove = NewMenu(_sectionPopup);
        return room;
    }

    // ---- The menus ---------------------------------------------------------------------------

    private bool ViewsAreSetUp => _sectionOrientation != null;

    private static readonly (int Id, int Here, string Kind, string Text, string Tip)[] SectionChoices =
    {
        (SectionTransverse, SectionHereTransverse, SectionKind.Transverse, "Transverse", "Across the body: a level between top and bottom, as a slice of a long bone's shaft"),
        (SectionSagittal, SectionHereSagittal, SectionKind.Sagittal, "Sagittal", "Front to back and top to bottom: it parts left from right"),
        (SectionCoronal, SectionHereCoronal, SectionKind.Coronal, "Coronal", "Side to side and top to bottom: it parts front from back"),
        (SectionAcross, SectionHereAcross, SectionKind.AcrossLength, "Across the scan's length", "Square to the direction the scan is longest in, worked out from its shape. Needs no set-up"),
        (SectionFacing, SectionHereFacing, SectionKind.FacingView, "Facing the view", "Flat to the screen as the model is turned now, cutting away what is nearest you"),
    };

    private static string SectionTitle(string kind) => kind switch
    {
        SectionKind.Transverse => "transverse",
        SectionKind.Sagittal => "sagittal",
        SectionKind.Coronal => "coronal",
        SectionKind.AcrossLength => "across the length",
        SectionKind.FacingView => "facing the view",
        SectionKind.ThreePoints => "by three points",
        _ => "free plane",
    };

    /// <summary>The planes a section can be laid on, for the Display menu (through the middle) or a right-click on the bone (through that spot).</summary>
    private void FillSectionPlanes(PopupMenu menu, bool here)
    {
        foreach ((int id, int hereId, string kind, string text, string tip) in SectionChoices)
        {
            bool named = kind is SectionKind.Transverse or SectionKind.Sagittal or SectionKind.Coronal;
            int use = here ? hereId : id;
            if (here) menu.AddItem(text, use);
            else
            {
                menu.AddRadioCheckItem(text, use);
                menu.SetItemChecked(menu.GetItemIndex(use), _section?.Kind == kind);
            }
            int at = menu.GetItemIndex(use);
            menu.SetItemTooltip(at, Bones.Ui.Tips.Text(tip + (here ? ". Through the spot clicked" : ". Through the middle of the scan")));
            menu.SetItemDisabled(at, _subject == null || (named && !ViewsAreSetUp));
            if (kind == SectionKind.Coronal && !ViewsAreSetUp)
            {
                menu.AddItem("(named planes need this scan's views set up)", SectionNeedsViews);
                menu.SetItemDisabled(menu.GetItemIndex(SectionNeedsViews), true);
                Bones.Ui.Tips.Line(menu, SectionNeedsViews, "The coronal, sagittal and transverse planes follow the bone's own directions, which come from setting up its views (the Set up page)");
            }
        }
        AddThreePointsItem(menu, here);
    }

    /// <summary>What can be done with the section that is on: on the Display menu's Section line, and on a right-click on the plane or its figures.</summary>
    private void FillSectionActions(PopupMenu menu, PopupMenu move)
    {
        bool on = _section != null, slab = _section is { IsSlab: true }, box = _section is { IsBox: true };
        menu.AddItem(slab ? "Flip: look from its other face" : "Flip: keep the other side", SectionFlip);
        menu.SetItemTooltip(menu.GetItemIndex(SectionFlip), Bones.Ui.Tips.Text(slab
            ? "Keep the same " + (box ? "box" : "two ends") + ", with the other end as the cut face: the arrow goes there, and the figures are of that face"
            : "Show the part that is cut away now, and cut away the part that shows"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionFlip), !on);

        menu.AddCheckItem(TwoEndsText, SectionSlabTick);
        menu.SetItemChecked(menu.GetItemIndex(SectionSlabTick), slab);
        menu.SetItemTooltip(menu.GetItemIndex(SectionSlabTick), Bones.Ui.Tips.Text("Give the slice a second end, behind the cut face and as far back as you choose: drag the far frame on the view, or type the distance between the ends. Then keep what lies between the two ends, or what lies outside them. Untick for one end alone"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionSlabTick), !on || _cutter == null);
        bool outside = _section is { KeepsOutside: true };
        menu.AddRadioCheckItem(KeepInsideText, SectionKeepInside);
        menu.SetItemChecked(menu.GetItemIndex(SectionKeepInside), slab && !outside);
        menu.SetItemTooltip(menu.GetItemIndex(SectionKeepInside), Bones.Ui.Tips.Text(slab ? "Show only what lies between the slice's two ends" + (box ? " and inside the box's sides" : "") + ": the rest of the scan is left undrawn" : "A slice with one end has no between: tick " + TwoEndsText + " first"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionKeepInside), !slab);
        menu.AddRadioCheckItem(KeepOutsideText, SectionKeepOutside);
        menu.SetItemChecked(menu.GetItemIndex(SectionKeepOutside), outside);
        menu.SetItemTooltip(menu.GetItemIndex(SectionKeepOutside), Bones.Ui.Tips.Text(slab ? "Show everything but what lies between the slice's two ends" + (box ? " and inside the box's sides" : "") + ": the stretch between them is left undrawn, and the scan is seen on both sides of the gap" : "A slice with one end has no outside: tick " + TwoEndsText + " first"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionKeepOutside), !slab);
        menu.AddCheckItem("Make it a box", SectionBoxTick);
        menu.SetItemChecked(menu.GetItemIndex(SectionBoxTick), box);
        menu.SetItemTooltip(menu.GetItemIndex(SectionBoxTick), Bones.Ui.Tips.Text("Close the two ends at their four sides too, making a box: drag an edge of the frame to move that side, or type its size. Untick to open the sides again"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionBoxTick), !on || _cutter == null);
        menu.AddItem(box ? "Type its size…" : "Type the distance between the ends…", SectionTypeSize);
        menu.SetItemTooltip(menu.GetItemIndex(SectionTypeSize), Bones.Ui.Tips.Text(box ? "Type the box's size across × up × deep (30 x 20 x 10 mm)" : "Type how far apart the slice's two ends are (5 mm, or a share of the scan's reach: 4 %)"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionTypeSize), !slab);

        move.Clear(false);
        foreach ((int id, int share) in new[] { (SectionMove20, 20), (SectionMove35, 35), (SectionMove50, 50), (SectionMove65, 65), (SectionMove80, 80) })
        {
            move.AddItem($"{share} % of the length", id);
            move.SetItemTooltip(move.GetItemIndex(id), Bones.Ui.Tips.Text($"Put the slice {share} % of the way along the scan, measured along the slice's own direction"));
        }
        move.AddSeparator();
        move.AddItem("Type a place…", SectionTypePlace);
        move.SetItemTooltip(move.GetItemIndex(SectionTypePlace), Bones.Ui.Tips.Text("Type a share of the length (50 %) or a distance from the end"));
        menu.AddSubmenuNodeItem("Move to", move, SectionSubMove);
        Bones.Ui.Tips.Line(menu, SectionSubMove, "Put the slice at a share of the scan's length, or type a place");
        menu.SetItemDisabled(menu.GetItemIndex(SectionSubMove), !on || _cutter == null);

        menu.AddCheckItem("Fill the cut", SectionFillTick);
        menu.SetItemChecked(menu.GetItemIndex(SectionFillTick), _sectionFill);
        menu.SetItemTooltip(menu.GetItemIndex(SectionFillTick), Bones.Ui.Tips.Text("Close the cut with a flat hatched tone that is plainly not bone, so that it reads as a cut and not as a hollow shell. It is drawn on the view only"));
        menu.AddCheckItem("Show the outline", SectionOutlineTick);
        menu.SetItemChecked(menu.GetItemIndex(SectionOutlineTick), _sectionOutlineShown);
        menu.SetItemTooltip(menu.GetItemIndex(SectionOutlineTick), Bones.Ui.Tips.Text("Draw the line the plane cuts from the scan's surface, worked out exactly from its triangles"));
        menu.AddItem("Copy the figures", SectionCopy);
        menu.SetItemTooltip(menu.GetItemIndex(SectionCopy), Bones.Ui.Tips.Text("Put the slice's figures on the clipboard as text"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionCopy), !on || _outline == null);
        menu.AddItem("Save the outline…", SectionSaveOutline);
        menu.SetItemTooltip(menu.GetItemIndex(SectionSaveOutline), Bones.Ui.Tips.Text(box
            ? "A box draws no outline: untick \"Make it a box\" to save its cut face's"
            : "Save the line this slice cuts from the scan: as a drawing at true size (SVG: printed at 100 %, a millimetre of bone is a millimetre on paper) or as its points in millimetres (CSV)"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionSaveOutline), !CanSaveOutline);
        menu.AddItem("Keep as a feature", SectionKeep);
        menu.SetItemTooltip(menu.GetItemIndex(SectionKeep), Bones.Ui.Tips.Text(CanKeepSection
            ? "Keep this slice with the scan as a feature: named, coloured, shown and hidden like the others, and laid again from its line in the features list. Its outline is drawn on the scan; its figures are in its details"
            : "A slice can be kept as a feature of a scan from the bone list; the whole skeleton is a map and has no features"));
        menu.SetItemDisabled(menu.GetItemIndex(SectionKeep), !on || !CanKeepSection);
        menu.AddSeparator();
        menu.AddItem("Remove the slice  (Esc)", SectionRemove);
        Bones.Ui.Tips.Line(menu, SectionRemove, "Take the slice away: the whole scan shows again. A slice kept as a feature stays in the features list");
        menu.SetItemDisabled(menu.GetItemIndex(SectionRemove), !on);
    }

    private void FillSectionMenu(DisplayMenus set)
    {
        set.Section.Clear(false);
        FillSectionPlanes(set.Section, here: false);
        set.Section.AddSeparator();
        FillSectionActions(set.Section, set.SectionMove);
    }

    /// <summary>The section's own menu, from a right-click on its plane, its arrow or its figures.</summary>
    private void OpenSectionPopup(Vector2 onScreen)
    {
        if (!IsInsideTree() || _section == null) return;
        _sectionPopup.Clear(false);
        FillSectionActions(_sectionPopup, _sectionPopupMove);
        _sectionPopup.Position = new Vector2I((int)onScreen.X, (int)onScreen.Y);
        _sectionPopup.ResetSize();
        _sectionPopup.Popup();
    }

    private bool SectionChosen(int id)
    {
        if (ThreePointsChosen(id)) return true;
        foreach ((int plain, int here, string kind, _, _) in SectionChoices)
        {
            if (id == plain) { WantSection(kind, null); return true; }
            if (id == here) { WantSection(kind, _menuPoint is { } spot && _subject != null ? _subject.GlobalTransform.AffineInverse() * spot : null); return true; }
        }
        switch (id)
        {
            case SectionFlip: if (_section != null) SetSection(_section.Flipped()); return true;
            case SectionFillTick: SetSectionFill(!_sectionFill); return true;
            case SectionOutlineTick: SetSectionOutlineShown(!_sectionOutlineShown); return true;
            case SectionRemove: SetSection(null); return true;
            case SectionCopy: if (_section != null && _outline != null) DisplayServer.ClipboardSet(SectionFiguresText(forClipboard: true)); return true;
            case SectionKeep: KeepSectionAsFeature(); return true;
            case SectionSlabTick: SetSlab(_section is not { IsSlab: true }); return true;
            case SectionKeepInside: SetKeepOutside(false); return true;
            case SectionKeepOutside: SetKeepOutside(true); return true;
            case SectionBoxTick: SetBox(_section is not { IsBox: true }); return true;
            case SectionTypeSize: Later(StartTypingSectionSize); return true;
            case SectionSaveOutline: Later(AskWhereToSaveOutline); return true;
            case SectionMove20: MoveSectionToShare(0.20); RefreshStateLine(); return true;
            case SectionMove35: MoveSectionToShare(0.35); RefreshStateLine(); return true;
            case SectionMove50: MoveSectionToShare(0.50); RefreshStateLine(); return true;
            case SectionMove65: MoveSectionToShare(0.65); RefreshStateLine(); return true;
            case SectionMove80: MoveSectionToShare(0.80); RefreshStateLine(); return true;
            case SectionTypePlace: Later(StartTypingSectionPlace); return true;
        }
        return false;
    }

    // ---- Laying, moving and removing the plane -------------------------------------------------

    /// <summary>The direction from the model toward the viewer, in the model's coordinates: the main view's eye, a view panel's while its click or menu is read (D-227), or the eye given.</summary>
    private Vector3 TowardViewerInModel(Camera3D? eye = null)
    {
        Basis toModel = (_subject?.GlobalTransform.Basis ?? Basis.Identity).Inverse();
        Camera3D seen = eye != null && IsInstanceValid(eye) ? eye : Eye;
        return (toModel * seen.GlobalBasis.Z).Normalized();
    }

    /// <summary>Ask for a section of a kind, through the middle of the scan or through a spot on it (in the model's coordinates). It is laid as soon as the scan's surface has been read.</summary>
    private void WantSection(string kind, Vector3? through)
    {
        if (_subject == null) return;
        _sectionWanted = (kind, through);
        // Asked from a view panel's menu: laid facing that panel's eye, even when the scan's surface is still being read.
        _sectionWantedEye = _panelEye;
        EnsureCutter();
        if (_cutter != null) PlaceWantedSection();
        else RefreshToolHint();
    }

    private void PlaceWantedSection()
    {
        if (_sectionWanted is not { } wanted || _cutter == null || _subject == null) return;
        _sectionWanted = null;
        Vector3 viewer = TowardViewerInModel(_sectionWantedEye);
        _sectionWantedEye = null;
        double[]? axis = wanted.Kind switch
        {
            SectionKind.Transverse => _sectionOrientation?.Superior,
            SectionKind.Sagittal => _sectionOrientation?.Right,
            SectionKind.Coronal => _sectionOrientation?.Anterior,
            SectionKind.AcrossLength => _cutter.LongAxis(),
            _ => new double[] { viewer.X, viewer.Y, viewer.Z },
        };
        RefreshToolHint();
        if (axis == null || SectionPlane.Of(wanted.Kind, axis, 0) is not { } unplaced) return;
        (double low, double high) = _cutter.Extent(unplaced.Axis);
        double at = (low + high) / 2;
        if (wanted.Through is { } spot) at = unplaced.Axis[0] * spot.X + unplaced.Axis[1] * spot.Y + unplaced.Axis[2] * spot.Z;
        else if (wanted.Kind == SectionKind.FacingView)
        {
            // Through the point the view turns about, where that lies within the scan.
            Vector3 pivot = _subject.GlobalTransform.AffineInverse() * _rig.Pivot;
            double there = unplaced.Axis[0] * pivot.X + unplaced.Axis[1] * pivot.Y + unplaced.Axis[2] * pivot.Z;
            if (there > low && there < high) at = there;
        }
        at = System.Math.Clamp(at, low, high);
        // The cut face is turned toward the viewer, so that it is seen straight away.
        bool keepBeyond = unplaced.Axis[0] * viewer.X + unplaced.Axis[1] * viewer.Y + unplaced.Axis[2] * viewer.Z < 0;
        SetSection(unplaced with { At = at, KeepBeyond = keepBeyond });
    }

    /// <summary>Put a section on, change it, or (with null) take it away.</summary>
    private void SetSection(SectionPlane? plane)
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        if (_subject == null) plane = null;
        bool was = _section != null;
        _section = plane;
        if (plane == null) _sectionWanted = null;
        else EnsureCutter();
        if (was && plane == null) UnclipSurfaces();
        PushCutToShaders();
        ApplySurfaceMode();
        if (was != (plane != null)) DrawAnnotations();
        if (plane != null && _cutter != null) _sectionExtent = _cutter.Extent(plane.Axis);
        _sectionFillMaterial?.SetShaderParameter("fill_cut", FillsThroughTheCut);
        _outlineDue = plane != null;
        if (plane == null) ClearOutline();
        else UpdateOutlineNow();
        PlaceSectionHandle(keepItsTurn: false);
        RefreshSectionControls();
        RefreshToolHint();
        RefreshDisplayMenus();
    }

    private void SetSectionFill(bool on)
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        if (_sectionFill != on)
        {
            _sectionFill = on;
            ApplyDrawnAids();
            _sectionFillMaterial?.SetShaderParameter("fill_cut", FillsThroughTheCut);
            foreach (CapFace cap in _caps)
                if (cap.Node != null && IsInstanceValid(cap.Node)) cap.Node.Visible = on && cap.Node.Mesh != null;
            SaveLayout();
        }
        RefreshDisplayMenus();
        RefreshSectionPopupTicks();
    }

    private void SetSectionOutlineShown(bool on)
    {
        if (_sectionOutlineShown != on)
        {
            _sectionOutlineShown = on;
            if (_outlineNode != null && IsInstanceValid(_outlineNode)) _outlineNode.Visible = on;
            SaveLayout();
        }
        RefreshDisplayMenus();
        RefreshSectionPopupTicks();
    }

    private void RefreshSectionPopupTicks()
    {
        if (_sectionPopup == null || !_sectionPopup.Visible) return;
        if (_sectionPopup.GetItemIndex(SectionFillTick) is >= 0 and var fill) _sectionPopup.SetItemChecked(fill, _sectionFill);
        if (_sectionPopup.GetItemIndex(SectionOutlineTick) is >= 0 and var outline) _sectionPopup.SetItemChecked(outline, _sectionOutlineShown);
    }

    /// <summary>Move the plane along its own direction to a place given in the model's units, kept within the scan.</summary>
    private void MoveSectionTo(double at)
    {
        if (_section is not { } plane) return;
        if (_cutter != null) at = System.Math.Clamp(at, _sectionExtent.Low, _sectionExtent.High);
        if (at == plane.At) return;
        _section = plane.MovedTo(at);
        PushCutToShaders();
        _outlineDue = true;
        PlaceSectionHandle(keepItsTurn: true);
        RefreshSectionControls();
    }

    /// <summary>Move the plane to a share of the scan's reach along the plane's direction: 0 at one end, 1 at the other.</summary>
    private void MoveSectionToShare(double share)
    {
        if (_section == null || _cutter == null) return;
        MoveSectionTo(_sectionExtent.Low + (_sectionExtent.High - _sectionExtent.Low) * System.Math.Clamp(share, 0, 1));
    }

    /// <summary>The handle was dragged: move the plane by a distance in the world along the way its face looks.</summary>
    private void MoveSectionBy(float byInWorld)
    {
        if (_section is not { } plane || _subject == null) return;
        float scale = (_subject.GlobalTransform.Basis * Vector3.Right).Length();
        double by = byInWorld / Mathf.Max(scale, 1e-9f);
        MoveSectionTo(plane.At + (plane.KeepBeyond ? -by : by));
    }

    /// <summary>An edge of the plane was dragged: turn the plane, about its middle, to face a new way (a direction in the world).</summary>
    private void TiltSectionTo(Vector3 faceInWorld)
    {
        if (_section is not { } plane || _subject == null) return;
        Transform3D toModel = _subject.GlobalTransform.AffineInverse();
        Vector3 face = (toModel.Basis * faceInWorld).Normalized();
        Vector3 middle = toModel * _sectionHandle.Centre;
        double[] axis = plane.KeepBeyond ? new double[] { -face.X, -face.Y, -face.Z } : new double[] { face.X, face.Y, face.Z };
        double at = axis[0] * middle.X + axis[1] * middle.Y + axis[2] * middle.Z;
        // A plane tilted by hand is no longer the named plane it began as.
        if (SectionPlane.Of(SectionKind.Free, axis, at, plane.KeepBeyond, plane.Thickness)?.KeepingOutside(plane.KeepOutside) is not { } tilted) return;
        _section = tilted;
        if (_cutter != null) _sectionExtent = _cutter.Extent(tilted.Axis);
        PushCutToShaders();
        _outlineDue = true;
        PlaceSectionHandle(keepItsTurn: true);
        RefreshSectionControls();
    }

    /// <summary>Tell the handle where the plane is in the world: its middle (the point of the plane nearest the middle of the scan), the way its face looks, and its size.</summary>
    private void PlaceSectionHandle(bool keepItsTurn)
    {
        if (_sectionHandle == null) return;
        // A study question's cut is the question's: it has no handle to move it by.
        if (_section is not { } plane || _subject == null || _sessionCut)
        {
            _sectionHandle.Visible = false;
            return;
        }
        if (PlaceBoxHandle())
        {
            _sectionHandle.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
            _sectionHandle.Visible = true;
            return;
        }
        Transform3D toWorld = _subject.GlobalTransform;
        (Vector3 face, float at, float depth) = CutInWorld(plane);
        // The frame sits round the outline last worked out, carried along to where the plane is now;
        // before there is one, round the middle of the scan.
        Vector3 middle = MeasureBounds().GetCenter();
        float half = _subjectRadius * 0.5f;
        if (_outlineReach > 0)
        {
            middle = toWorld * new Vector3((float)_outlineMiddle[0], (float)_outlineMiddle[1], (float)_outlineMiddle[2]);
            half = Mathf.Max((float)_outlineReach * (toWorld.Basis * Vector3.Right).Length() * 1.2f, _subjectRadius * 0.06f);
        }
        middle -= face * (middle.Dot(face) - at);
        _sectionHandle.Place(middle, face, half, keepItsTurn, depth);
        _sectionHandle.OnLight = _backdrop is Backdrop.White or Backdrop.Mid;
        _sectionHandle.Visible = true;
    }

    // ---- The scan's surface, for cutting ----------------------------------------------------------

    private void EnsureCutter()
    {
        if (_subject == null || _meshes.Count == 0) return;
        if (_cutterFor == _subject && (_cutter != null || _cutterTask != null)) return;
        List<float> positions = new();
        List<int> indices = new();
        Transform3D toSubjectFromWorld = _subject.GlobalTransform.AffineInverse();
        foreach (MeshInstance3D instance in _meshes)
        {
            if (!IsInstanceValid(instance) || instance.Mesh == null) continue;
            Transform3D toSubject = toSubjectFromWorld * instance.GlobalTransform;
            for (int surface = 0; surface < instance.Mesh.GetSurfaceCount(); surface++)
            {
                Godot.Collections.Array arrays = instance.Mesh.SurfaceGetArrays(surface);
                Vector3[] points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int[] triangles = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                int first = positions.Count / 3;
                foreach (Vector3 point in points)
                {
                    Vector3 p = toSubject * point;
                    positions.Add(p.X); positions.Add(p.Y); positions.Add(p.Z);
                }
                if (triangles.Length > 0) indices.AddRange(triangles.Select(i => i + first));
                else indices.AddRange(Enumerable.Range(first, points.Length));
            }
        }
        float[] p3 = positions.ToArray();
        int[] i3 = indices.ToArray();
        _cutter = null;
        _cutterFor = _subject;
        _cutterTask = LongWork.Start(() => new SectionCutter(p3, i3));
    }

    /// <summary>Each frame: take the scan's surface when it has been read, and bring the outline up to date after the plane has moved.</summary>
    private void PollSection()
    {
        if (_cutterTask is { IsCompleted: true } task)
        {
            _cutterTask = null;
            if (task.IsCompletedSuccessfully && _cutterFor == _subject)
            {
                _cutter = task.Result;
                if (_sectionWanted != null) PlaceWantedSection();
                else if (_section is { } plane)
                {
                    _sectionExtent = _cutter.Extent(plane.Axis);
                    _outlineDue = true;
                    RefreshSectionControls();
                }
            }
            RefreshToolHint();
        }
        if (_outlineDue) UpdateOutlineNow();
        PollSaveOutline();
        if (_sectionHandle != null && _sectionHandle.Visible)
            _sectionHandle.Interactive = !_modelPanel.IsPicking && !_modelPanel.IsPainting && !_zoomBoxWanted && !PickingThreePoints;
    }

    // ---- The outline and its figures --------------------------------------------------------------

    private void ClearOutline()
    {
        ClearCaps();
        _outline = null;
        _outlineDue = false;
        _outlineReach = 0;
        _outlineFlat.Clear();
        if (_outlineNode != null && IsInstanceValid(_outlineNode))
        {
            _outlineNode.GetParent()?.RemoveChild(_outlineNode);
            _outlineNode.QueueFree();
        }
        _outlineNode = null;
    }

    private void UpdateOutlineNow()
    {
        // The view panels draw the scan with the same materials: they draw again (P1).
        PanelsDue();
        if (_section is not { } plane || _cutter == null || _subject == null) return;
        _outlineDue = false;
        _outline = _cutter.Cut(plane);
        (_outlineU, _outlineV) = SectionCutter.InPlane(plane.Axis);
        _outlineFlat.Clear();
        List<Vector3> ends = new();
        List<Color> inks = new();
        Color closed = new(1f, 0.97f, 0.82f), open = new(1f, 0.62f, 0.2f);
        foreach (SectionLoop loop in _outline.Loops)
        {
            int count = loop.PointCount;
            if (loop.Closed)
            {
                double[] xy = new double[count * 2];
                for (int i = 0; i < count; i++)
                {
                    double x = loop.Points[i * 3], y = loop.Points[i * 3 + 1], z = loop.Points[i * 3 + 2];
                    xy[i * 2] = x * _outlineU[0] + y * _outlineU[1] + z * _outlineU[2];
                    xy[i * 2 + 1] = x * _outlineV[0] + y * _outlineV[1] + z * _outlineV[2];
                }
                _outlineFlat.Add(xy);
            }
            int steps = loop.Closed ? count : count - 1;
            for (int i = 0; i < steps; i++)
            {
                int j = (i + 1) % count;
                ends.Add(new Vector3((float)loop.Points[i * 3], (float)loop.Points[i * 3 + 1], (float)loop.Points[i * 3 + 2]));
                ends.Add(new Vector3((float)loop.Points[j * 3], (float)loop.Points[j * 3 + 1], (float)loop.Points[j * 3 + 2]));
                inks.Add(loop.Closed ? closed : open);
                inks.Add(loop.Closed ? closed : open);
            }
        }

        if (_outlineNode == null || !IsInstanceValid(_outlineNode))
        {
            _outlineNode = new MeshInstance3D { Name = OutlineName, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _outlineNode.SetMeta(DrawnAidMark, true);
            _subject.AddChild(_outlineNode);
        }
        if (ends.Count == 0) _outlineNode.Mesh = null;
        else
        {
            Godot.Collections.Array arrays = new();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = ends.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = inks.ToArray();
            ArrayMesh lines = new();
            lines.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
            _outlineNode.Mesh = lines;
        }
        _outlineInk ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode unshaded, shadows_disabled, depth_draw_never, cull_disabled;" + LiftTowardTheEye + @"
void fragment() {
	ALBEDO = COLOR.rgb;
}",
            },
        };
        _outlineInk.SetShaderParameter("lift", Mathf.Max(_subjectRadius, 0.0001f) * 0.002f);
        _outlineNode.MaterialOverride = _outlineInk;
        // A box's outline would run on past its sides: its caps show where it cuts bone.
        _outlineNode.Visible = _sectionOutlineShown && !plane.IsBox;

        // Where the outline's middle is, and how far it reaches, for the frame drawn round it.
        if (_outline.Empty) _outlineReach = 0;
        else
        {
            double[] middle = _outline.Closed && _outline.Area > 0 ? _outline.Centroid : new double[3];
            if (!(_outline.Closed && _outline.Area > 0))
            {
                int all = _outline.Loops.Sum(l => l.PointCount);
                foreach (SectionLoop loop in _outline.Loops)
                    for (int i = 0; i < loop.Points.Length; i++) middle[i % 3] += loop.Points[i] / all;
            }
            double reach = 0;
            foreach (SectionLoop loop in _outline.Loops)
            {
                for (int i = 0; i < loop.Points.Length; i += 3)
                {
                    double dx = loop.Points[i] - middle[0], dy = loop.Points[i + 1] - middle[1], dz = loop.Points[i + 2] - middle[2];
                    reach = System.Math.Max(reach, dx * dx + dy * dy + dz * dz);
                }
            }
            _outlineMiddle = middle;
            _outlineReach = System.Math.Sqrt(reach);
        }
        if (_sectionHandle != null && !_sectionHandle.IsDragging) PlaceSectionHandle(keepItsTurn: true);
        RebuildCaps();
        RefreshSectionFigures();
    }

    /// <summary>True when a place on the plane (in the world) lies in bone: inside an odd number of the outline's closed loops. The cut face is there, and it is not bone to click on.</summary>
    private bool OnCutFace(Vector3 inWorld)
    {
        if (_subject == null || _outlineFlat.Count == 0 || _outlineDue) return false;
        Vector3 p = _subject.GlobalTransform.AffineInverse() * inWorld;
        double x = p.X * _outlineU[0] + p.Y * _outlineU[1] + p.Z * _outlineU[2], y = p.X * _outlineV[0] + p.Y * _outlineV[1] + p.Z * _outlineV[2];
        bool inside = false;
        foreach (double[] xy in _outlineFlat)
        {
            int count = xy.Length / 2;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                double xi = xy[i * 2], yi = xy[i * 2 + 1], xj = xy[j * 2], yj = xy[j * 2 + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
        }
        return inside;
    }

    /// <summary>
    /// The line of sight through a spot of the window, tried against the
    /// scan as it is drawn: with a section on, the part cut away is not
    /// there to be clicked, and neither is the cut face, which is not bone.
    /// </summary>
    private Godot.Collections.Dictionary CastAtModel(Vector2 screenPosition)
    {
        // The eye the spot is seen with: the main view's, or a view panel's while its click is read (VP-2).
        Camera3D camera = Eye;
        Vector3 from = camera.ProjectRayOrigin(screenPosition), way = camera.ProjectRayNormal(screenPosition);
        Vector3 to = from + way * (camera.Far * 2f);
        if (_section is { } plane && _subject != null)
        {
            // Where the line of sight is inside the part kept: from where it enters the last side it meets going in, to where it leaves the first it meets going out.
            List<(Vector3 Out, float At)> sides = SidesInWorld(plane);
            float enter = 0f, leave = float.MaxValue;
            int enteredBy = -1;
            for (int i = 0; i < sides.Count; i++)
            {
                (Vector3 side, float at) = sides[i];
                float beyond = from.Dot(side) - at, slope = way.Dot(side);
                if (Mathf.Abs(slope) < 1e-9f)
                {
                    if (beyond > 0f) return new Godot.Collections.Dictionary();
                    continue;
                }
                float crosses = -beyond / slope;
                if (slope < 0f)
                {
                    if (crosses > enter) { enter = crosses; enteredBy = i; }
                }
                else leave = Mathf.Min(leave, crosses);
            }
            if (enter > leave) return new Godot.Collections.Dictionary();
            if (enteredBy >= 0)
            {
                // Starting outside it: the model is met only from that side onward, and where that side lies in bone it is the cut, not bone.
                Vector3 onCut = from + way * enter;
                if (plane.IsSlab ? OnCapFace(enteredBy, onCut) : OnCutFace(onCut)) return new Godot.Collections.Dictionary();
                from = onCut;
            }
        }
        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to));
        if (hit.Count > 0 && _section is { } cut && _subject != null)
        {
            Vector3 p = _subject.GlobalTransform.AffineInverse() * hit["position"].AsVector3();
            // A hair's allowance, so that the surface right at the cut can still be clicked.
            double allow = _subjectRadius * 1e-4;
            if (cut.Outside(p.X, p.Y, p.Z) > allow) return new Godot.Collections.Dictionary();
        }
        return hit;
    }

    /// <summary>The plane's place as a share of the scan's reach along the plane's direction (0 to 1), or -1 while that is not known.</summary>
    private double SectionShare => _section is { } plane && _cutter != null && _sectionExtent.High > _sectionExtent.Low
        ? (plane.At - _sectionExtent.Low) / (_sectionExtent.High - _sectionExtent.Low) : -1;

    private string SectionPlaceText()
    {
        if (_section is not { } plane) return "";
        double share = SectionShare;
        if (share < 0) return "Reading the scan…";
        return $"{share * 100:0.0} % · {Measure.Show(plane.At - _sectionExtent.Low)}";
    }

    /// <summary>The section's figures as lines of text: what the tape and the calliper would give at this level.</summary>
    private string SectionFiguresText(bool forClipboard = false)
    {
        if (_section is not { } plane) return "";
        List<string> lines = new() { "Slice: " + SectionName(plane) };
        if (forClipboard) lines.Add("Place: " + SectionPlaceText());
        if (plane.IsBox)
        {
            lines.Add(SectionSizeText() + " (across × up × deep)");
            lines.Add("The figures are of a plane: untick \"Make it a box\" for those of its cut face.");
            return string.Join("\n", lines);
        }
        if (plane.IsSlab)
        {
            lines.Add(SectionSizeText());
            lines.Add("Figures of its cut face, where the arrow is:");
        }
        if (_outline is not { } outline) lines.Add("Working out the outline…");
        else lines.AddRange(SectionFigures.Lines(outline));
        return string.Join("\n", lines);
    }

    private void RefreshSectionFigures()
    {
        if (_sectionFigures == null) return;
        _sectionFigures.Text = SectionFiguresText();
    }

    private void RefreshSectionControls()
    {
        if (_sectionBox == null) return;
        // A study question's cut has no slider and no figures: it is the question's, not a measurement.
        _sectionBox.Visible = _section != null && !_sessionCut;
        if (_section == null)
        {
            if (_sectionType.Visible) FinishTypingSectionPlace(null);
            return;
        }
        _sectionControlsUpdating = true;
        double share = SectionShare;
        _sectionSlider.Editable = share >= 0;
        if (share >= 0) _sectionSlider.Value = share * 100;
        _sectionControlsUpdating = false;
        _sectionPlace.Text = SectionPlaceText();
        RefreshSectionSize();
        RefreshSectionFigures();
    }

    private void StartTypingSectionPlace()
    {
        if (_section == null || _cutter == null || !IsInsideTree()) return;
        _sectionPlace.Visible = false;
        _sectionType.Text = $"{SectionShare * 100:0.0} %";
        _sectionType.Visible = true;
        _sectionType.GrabFocus();
        _sectionType.SelectAll();
    }

    /// <summary>Take what was typed as the plane's place (null leaves the plane where it was). "50 %" is a share of the length; a bare figure or one with a unit is a distance from the end.</summary>
    private void FinishTypingSectionPlace(string? typed)
    {
        if (!_sectionType.Visible) return;
        _sectionType.Visible = false;
        _sectionPlace.Visible = true;
        if (typed != null && TypedSectionPlace(typed) is { } at)
        {
            MoveSectionTo(at);
            RefreshStateLine();
        }
    }

    /// <summary>Where along the plane's direction a typed place is, in the model's units; null for text that is not a place.</summary>
    private double? TypedSectionPlace(string typed)
    {
        if (_section == null || _cutter == null) return null;
        string text = typed.Trim().ToLowerInvariant().Replace(',', '.');
        bool share = text.EndsWith('%');
        LengthUnit unit = Measure.Unit;
        if (text.EndsWith("mm")) { unit = LengthUnit.Millimetres; text = text[..^2]; }
        else if (text.EndsWith("in")) { unit = LengthUnit.Inches; text = text[..^2]; }
        else if (text.EndsWith('"')) { unit = LengthUnit.Inches; text = text[..^1]; }
        else if (share) text = text[..^1];
        if (!double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) || double.IsNaN(value) || double.IsInfinity(value)) return null;
        if (share) return _sectionExtent.Low + (_sectionExtent.High - _sectionExtent.Low) * System.Math.Clamp(value / 100.0, 0, 1);
        return _sectionExtent.Low + value * Measure.MillimetresPer(unit) / System.Math.Max(Measure.ModelScale, 1e-12);
    }

    /// <summary>The scan on show is leaving: its section goes with it, and the scan is left exactly as it came.</summary>
    private void LeaveSection()
    {
        if (_section != null)
        {
            _section = null;
            UnclipSurfaces();
            PushCutToShaders();
        }
        _sectionWanted = null;
        // Spots picked for a section were on the scan that is leaving.
        if (_threePoints != null)
        {
            _threePoints = null;
            _threePointsTold = "";
            RefreshToolHint();
        }
        ClearOutline();
        _clippedCopies.Clear();
        _cutter = null;
        _cutterFor = null;
        _cutterTask = null;
        if (_sectionHandle != null) _sectionHandle.Visible = false;
        RefreshSectionControls();
    }

    /// <summary>Features drawn on the model are cut with it, so that none hangs in the air where the bone it lies on is not drawn.</summary>
    private void ClipFeatures()
    {
        if (_section == null || _annotationLayer == null) return;
        void Clip(Node node)
        {
            // Measurements run straight through the bone and are drawn over it: they stay whole.
            if (node is MeshInstance3D { MaterialOverride: BaseMaterial3D { NoDepthTest: false } drawn } mesh) mesh.MaterialOverride = ClippedCopy(drawn);
            foreach (Node child in node.GetChildren()) Clip(child);
        }
        Clip(_annotationLayer);
    }

    // ---- A section kept as a feature of the scan --------------------------------------------------

    private const int SectionKeep = 10076;

    /// <summary>A section can be kept with a scan that has features of its own; the whole skeleton and the self-test's test shape have none.</summary>
    private bool CanKeepSection => _section != null && _modelPanel.CanAddFeatures;

    /// <summary>Keep the section on show as a feature of the scan. Returns the feature's id, or nothing when it cannot be kept.</summary>
    private string KeepSectionAsFeature()
    {
        if (_section is not { } plane || !CanKeepSection) return "";
        // The name hovers at the middle of the outline; before the outline is known, at the plane's own middle.
        double[] middle = _outline is { Empty: false } outline ? outline.Middle() : new[] { plane.Axis[0] * plane.At, plane.Axis[1] * plane.At, plane.Axis[2] * plane.At };
        string id = _modelPanel.AddSection(plane, middle);
        // The feature shows the outline from now on; the cut itself stays until it is removed.
        if (id.Length > 0 && _rightDock.Collapsed) _rightDock.Collapsed = false;
        return id;
    }

    /// <summary>Lay a kept section through the scan again, as it was when it was kept.</summary>
    private void LayKeptSection(Annotation kept)
    {
        if (_subject == null || SectionPlane.FromWord(kept.Section) is not { } plane) return;
        _sectionWanted = null;
        SetSection(plane);
        RefreshStateLine();
    }

    /// <summary>A kept section's outline was asked to be saved: the section is laid again, and once its outline is worked out, the person is asked where to save it.</summary>
    private void SaveKeptSectionOutline(Annotation kept)
    {
        if (SectionPlane.FromWord(kept.Section) is not { IsBox: false }) return;
        LayKeptSection(kept);
        _saveOutlineWhenLaid = _section != null;
        PollSaveOutline();
    }

    /// <summary>True while a kept section's outline is waiting to be worked out before the person is asked where to save it.</summary>
    private bool _saveOutlineWhenLaid;

    private void PollSaveOutline()
    {
        if (!_saveOutlineWhenLaid) return;
        if (_section == null) { _saveOutlineWhenLaid = false; return; }
        if (_cutter == null || _outlineDue) return;
        _saveOutlineWhenLaid = false;
        if (CanSaveOutline) Later(AskWhereToSaveOutline);
        else Notice("This slice does not meet the scan, so it has no outline to save.");
    }

    /// <summary>A kept section's figures for the features section: which plane, where, and what the tape and the calliper give there.</summary>
    private string KeptSectionDetails(Annotation kept)
    {
        if (SectionPlane.FromWord(kept.Section) is not { } plane) return "This slice's plane cannot be read.";
        List<string> lines = new() { "Slice: " + SectionName(plane) };
        if (plane.IsSlab) lines.Add("Kept as a " + (plane.IsBox ? "box" : "slab") + "; the figures are of its cut face's plane.");
        if (_surface == null) lines.Add("Working out the outline…");
        else if (_annotationLayer.OutlineOf(kept, _surface) is { } outline) lines.AddRange(SectionFigures.Lines(outline));
        else lines.Add("The plane does not meet the scan here");
        lines.Add("Worked out from the scan each time it is shown. \"" + Bones.Model.ModelPanel.MenuLaySectionText + "\" on its right-click cuts the scan there; \""
            + Bones.Model.ModelPanel.MenuSaveOutlineText + "\" saves its outline to a file.");
        return string.Join("\n", lines);
    }

    /// <summary>The section as a bookmark keeps it: the plane's word, or nothing when no section is on.</summary>
    private string SectionWord() => _section?.ToWord() ?? "";
}
