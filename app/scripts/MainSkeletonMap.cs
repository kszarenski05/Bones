// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Data;
using Godot;
using Side = Bones.Core.Side;

namespace Bones;

/// <summary>
/// The whole skeleton in the main view (page G4, D-266, D-267): the pack's
/// generic skeleton shown in place of a scan, as a map of the body. It is
/// a reference model, not bone (hard rule 2, D-144): the title line says so,
/// the model's menu and the tools for scans are not offered on it, and
/// nothing on it is measured, marked or studied. Each bone is coloured by
/// what the collection has of it; pointing at a bone names it; a click
/// chooses it and lists its real scans in a card beside the view (
/// answer 2); a double-click opens its scan; the bones the map lacks
/// are ringed where they would sit and listed (answer 3); a chosen bone's
/// landmarks placed on the map are named on it. Opening a scan leaves the
/// map; "⤡ Back to …" on its title line and Scans › The whole skeleton
/// (Ctrl+0) come and go between them.
/// </summary>
public partial class Main
{
    private const int MapColourHasScan = 1, MapColourOne = 2, MapColourCodes = 3, MapColourResults = 4;
    private static readonly Color MapIvory = Bones.View.SkeletonLook.Ivory, MapGrey = Bones.View.SkeletonLook.Grey, MapTeal = Bones.View.SkeletonLook.Teal, MapHoverTint = Bones.View.SkeletonLook.HoverTint;

    /// <summary>The whole skeleton is on show in the main view.</summary>
    private bool _mapOnShow;
    private string _mapChosen = "", _mapHover = "";
    private MapColouring _mapColouring = MapColouring.HasScan;
    /// <summary>How well each bone is known, while the map is coloured by Your results (G4-uses).</summary>
    private Dictionary<string, Bones.Core.Study.BoneStanding> _mapStandings = new();
    /// <summary>The scan on show before the map was, to go back to (⤡ Back to …).</summary>
    private string _mapBackTo = "";
    /// <summary>Each bone's last opened scan: a click on the map opens that one again (answer 5, D-267).</summary>
    private readonly Dictionary<string, string> _lastScanOfBone = new();
    private readonly Dictionary<string, MeshInstance3D> _mapMeshes = new();
    private readonly Dictionary<Color, StandardMaterial3D> _mapMaterials = new();
    private Vector2? _mapPointer;

    private Bones.View.MapMarks? _mapMarks;
    private PanelContainer? _wholeLegend, _mapCard;
    private RichTextLabel? _wholeLegendText;
    /// <summary>The right edge was open when the map came: it is folded while the map is on show (no scan tools on it) and opened again after.</summary>
    private bool _mapFoldedRight;
    private VBoxContainer? _mapCardRows;
    private Label? _mapTag;
    private MenuButton? _mapColourButton;
    private Button? _mapBackButton;
    private PopupMenu? _mapMenu;

    /// <summary>The bits of the title line the map has (its tag, Colour ▾, ⤡ Back to …), hidden until it is on show.</summary>
    private void BuildMapTitleBits(HBoxContainer topRow)
    {
        _mapTag = new Label
        {
            Name = "MapTag",
            Text = "A map, not bone",
            Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("The whole skeleton is a reference model (BodyParts3D, CC BY 4.0), not bone: a map of the body, to find a bone and open its scans and its generic model. The map itself is never listed, studied or measured as a scan"),
        };
        _mapTag.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
        Bones.Ui.Look.FontSize(_mapTag, 14);
        topRow.AddChild(_mapTag);
        topRow.MoveChild(_mapTag, _titleLabel.GetIndex() + 1);

        _mapColourButton = new MenuButton
        {
            Name = "MapColour",
            Text = "Colour: Scans and models ▾",
            Visible = false,
            Flat = false,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("What the whole skeleton is coloured by: what there is of each bone (a real scan, a generic model), one colour, your colour codes, or your results"),
        };
        Bones.Ui.Look.FontSize(_mapColourButton, 14);
        PopupMenu colours = _mapColourButton.GetPopup();
        colours.AddRadioCheckItem("Scans and models", MapColourHasScan);
        colours.AddRadioCheckItem("One colour", MapColourOne);
        colours.AddRadioCheckItem("Your colour codes", MapColourCodes);
        colours.AddRadioCheckItem("Your results", MapColourResults);
        Bones.Ui.Tips.Line(colours, MapColourHasScan, "A bone with a real scan lightest, one with a generic model next, one with neither dark; the bones the map lacks ringed");
        Bones.Ui.Tips.Line(colours, MapColourOne, "Every bone in one colour");
        Bones.Ui.Tips.Line(colours, MapColourCodes, "Each bone in the colour code of its first scan; bones with no code grey");
        Bones.Ui.Tips.Line(colours, MapColourResults, "How well you know each bone, from your answers so far and the schedule: known well, shaky, weak, not studied yet (as in Your results)");
        colours.IdPressed += id => SetMapColouring(id switch { MapColourOne => MapColouring.OneColour, MapColourCodes => MapColouring.ColourCodes, MapColourResults => MapColouring.Results, _ => MapColouring.HasScan });
        topRow.AddChild(_mapColourButton);
        topRow.MoveChild(_mapColourButton, _modelMenuButton!.GetIndex());

        _mapBackButton = new Button
        {
            Name = "MapBack",
            Visible = false,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("Leave the whole skeleton and show again the scan that was on show before it"),
        };
        Bones.Ui.Look.FontSize(_mapBackButton, 14);
        _mapBackButton.Pressed += () => { if (_mapBackTo.Length > 0) SelectInList(_mapBackTo); };
        topRow.AddChild(_mapBackButton);
        topRow.MoveChild(_mapBackButton, _modelMenuButton.GetIndex());
    }

    /// <summary>The marks, the legend and the card over the view, made once.</summary>
    private void BuildMapOverlay()
    {
        if (_mapMarks != null) return;
        _mapMarks = new Bones.View.MapMarks { Name = "MapMarks", Visible = false, Drawer = DrawMapMarks };
        AddChild(_mapMarks);

        _wholeLegend = new PanelContainer { Name = "MapLegend", TopLevel = true, Visible = false, MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("What the colours of the whole skeleton say: the bones and teeth with a real scan in the collection, those with a generic model alone, those with neither yet, and those the map lacks") };
        _wholeLegend.AddThemeStyleboxOverride("panel", Backing(Bones.Ui.Look.OverViewStrong, 8));
        _wholeLegendText = new RichTextLabel { BbcodeEnabled = true, FitContent = true, AutowrapMode = TextServer.AutowrapMode.Off, ScrollActive = false,
            CustomMinimumSize = new Vector2(170f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_wholeLegendText, 14, "normal_font_size");
        _wholeLegend.AddChild(_wholeLegendText);
        AddChild(_wholeLegend);

        _mapCard = new PanelContainer { Name = "MapCard", TopLevel = true, Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        StyleBoxFlat cardLook = new()
        {
            BgColor = Bones.Ui.Look.Panel,
            BorderColor = Bones.Ui.Look.FieldLine,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
        };
        cardLook.SetBorderWidthAll(1);
        cardLook.SetCornerRadiusAll(8);
        _mapCard.AddThemeStyleboxOverride("panel", cardLook);
        _mapCardRows = new VBoxContainer();
        _mapCardRows.AddThemeConstantOverride("separation", 6);
        _mapCard.AddChild(_mapCardRows);
        AddChild(_mapCard);

        _mapMenu = new PopupMenu { Name = "MapMenu" };
        _mapMenu.IdPressed += MapMenuChosen;
        AddChild(_mapMenu);
    }

    /// <summary>
    /// Show the whole skeleton in the main view, with a bone chosen if one is
    /// named. Returns false when the collection has none.
    /// </summary>
    private bool ShowWholeSkeleton(string chosen = "")
    {
        if (_pack?.Skeleton is not { } skeleton)
        {
            Notice("The collection has no whole skeleton.");
            return false;
        }
        BuildMapOverlay();
        if (!_mapOnShow) _mapBackTo = _specimenOnShow?.Id ?? _mapBackTo;
        if (_viewPanels.Count > 0) CloseEveryViewPanel();
        if (_side != null) EndSideBySide(refit: false);
        ClosePlan();
        ClearSubject();
        string path = skeleton.ModelPath;
        ReadyScan ready = _scanCache.Take(path) ?? ScanLoader.Read(path);
        if (ready.Root == null)
        {
            ShowNothing($"The whole skeleton\nIt could not be read. {ready.Problem}");
            return false;
        }
        (int has, int generic, int none, int missing) = SkeletonMap.Counts(_pack, s => _marks.IsIgnored(s.Id));
        ShowSubject(ready.Root, $"The whole skeleton\nA reference model (BodyParts3D, CC BY 4.0), standing in anatomical position · {has + generic + none} of the {has + generic + none + missing} bones and teeth");
        _subjectScan = ready;
        _mapOnShow = true;
        // Its file is in metres, a scan's in millimetres: the rulers, the grid, the scale bar and a saved picture go by this.
        Measure.ModelScale = Bones.Core.Import.ImportRules.MillimetresPer(skeleton.Units) is > 0 and var worth ? worth : 1.0;
        _mapMeshes.Clear();
        foreach (MeshInstance3D mesh in _meshes)
        {
            string bone = SkeletonMap.BoneOfNode(skeleton, mesh.Name);
            if (bone.Length == 0 && mesh.GetParent() is Node3D parent) bone = SkeletonMap.BoneOfNode(skeleton, parent.Name);
            if (bone.Length > 0) _mapMeshes[bone] = mesh;
        }
        _mapHover = "";
        _mapChosen = "";
        // Your results change with every session: read again when the map comes coloured by them.
        if (_mapColouring == MapColouring.Results) ReadMapStandings();
        ColourWholeSkeleton();
        // Anatomical position, facing the viewer: the model's front is +Z (its axes, D-265), so Anterior looks from +Z.
        _rig.SetHome(new Vector3(0f, 0f, 1f), Vector3.Up, goThere: true);
        _mapHover = "";
        _mapChosen = "";
        FillWholeLegend();
        if (!_rightDock.Collapsed)
        {
            _rightDock.Collapsed = true;
            _mapFoldedRight = true;
        }
        ChooseOnMap(chosen);
        if (chosen.Length == 0)
        {
            // The bone list follows: left on the scan that was on show, its row would do nothing when pressed to go back to it.
            if (RowWith(SkeletonEntry) is { } row) SelectListRowQuietly(row, keepChoice: true);
            else _tree.DeselectAll();
        }
        ShowMapBits(true);
        UpdateStatus();
        return true;
    }

    /// <summary>The map is leaving the view (a scan or anything else is shown): its bits go with it.</summary>
    private void LeaveMap()
    {
        if (!_mapOnShow) return;
        _mapOnShow = false;
        Measure.ModelScale = 1.0;
        _mapMeshes.Clear();
        _mapChosen = _mapHover = "";
        ShowMapBits(false);
        if (_mapFoldedRight) _rightDock.Collapsed = false;
        _mapFoldedRight = false;
    }

    /// <summary>
    /// Whether the person has the right edge folded, asked by a session or a
    /// paper as it folds it for itself. Folded by the map it counts as open,
    /// and it is no longer opened when the map goes: a session started from
    /// the whole skeleton would otherwise show the bone's landmarks, and so
    /// its name, beside the first question (D-315).
    /// </summary>
    private bool TakeRightFold()
    {
        bool folded = _rightDock.Collapsed && !_mapFoldedRight;
        _mapFoldedRight = false;
        return folded;
    }

    /// <summary>Put the right edge back as the person had it; with the whole skeleton on show it stays folded, to open when the map goes.</summary>
    private void PutRightBack(bool folded)
    {
        _mapFoldedRight = _mapOnShow && !folded;
        _rightDock.Collapsed = folded || _mapFoldedRight;
    }

    private void ShowMapBits(bool on)
    {
        if (_mapTag != null) _mapTag.Visible = on;
        if (_mapColourButton != null) _mapColourButton.Visible = on;
        if (_mapBackButton != null)
        {
            Specimen? back = on && _mapBackTo.Length > 0 ? _pack?.Specimens.FirstOrDefault(s => s.Id == _mapBackTo) : null;
            _mapBackButton.Visible = back != null;
            if (back != null) _mapBackButton.Text = "⤡ Back to " + ScanTitle(back);
        }
        if (_mapMarks != null) _mapMarks.Visible = on;
        if (_wholeLegend != null) _wholeLegend.Visible = on;
        if (_mapCard != null && !on) _mapCard.Visible = false;
    }

    /// <summary>Each frame while the map is on show: its bits follow the view's open middle, and the marks are drawn again.</summary>
    private void FollowMap()
    {
        if (!_mapOnShow || _mapMarks == null) return;
        Rect2 view = _viewArea.GetGlobalRect();
        _mapMarks.Position = view.Position;
        _mapMarks.Size = view.Size;
        _mapMarks.QueueRedraw();
        if (_wholeLegend != null) _wholeLegend.Position = view.Position + new Vector2(12f, 12f);
        if (_mapCard is { Visible: true })
        {
            _mapCard.ResetSize();
            // Under the legend, at the view's left: clear of the turning ball and the light at its top right.
            float top = view.Position.Y + 12f + (_wholeLegend is { Visible: true } legend ? legend.Size.Y + 10f : 0f);
            _mapCard.Position = new Vector2(view.Position.X + 12f, top);
        }
    }

    // ---- Colours ------------------------------------------------------------

    private StandardMaterial3D WholeMaterial(Color colour)
    {
        if (_mapMaterials.TryGetValue(colour, out StandardMaterial3D? kept)) return kept;
        StandardMaterial3D made = new() { AlbedoColor = colour, Roughness = 0.75f, MetallicSpecular = 0.3f };
        _mapMaterials[colour] = made;
        return made;
    }

    private void SetMapColouring(MapColouring colouring)
    {
        _mapColouring = colouring;
        if (_mapColourButton != null)
        {
            PopupMenu popup = _mapColourButton.GetPopup();
            popup.SetItemChecked(popup.GetItemIndex(MapColourHasScan), colouring == MapColouring.HasScan);
            popup.SetItemChecked(popup.GetItemIndex(MapColourOne), colouring == MapColouring.OneColour);
            popup.SetItemChecked(popup.GetItemIndex(MapColourCodes), colouring == MapColouring.ColourCodes);
            popup.SetItemChecked(popup.GetItemIndex(MapColourResults), colouring == MapColouring.Results);
            _mapColourButton.Text = "Colour: " + colouring switch
            {
                MapColouring.OneColour => "One colour", MapColouring.ColourCodes => "Your colour codes", MapColouring.Results => "Your results", _ => "Scans and models",
            } + " ▾";
        }
        if (colouring == MapColouring.Results) ReadMapStandings();
        ColourWholeSkeleton();
        FillWholeLegend();
    }

    /// <summary>How well each bone is known, read again from the results as they stand (Your results on the map, G4-uses).</summary>
    private void ReadMapStandings()
    {
        if (_pack == null) return;
        LoadStudyFiles();
        _mapStandings = Bones.Core.Study.BoneResults.Standings(_pack, _studyProgress);
    }

    /// <summary>The map's legend: what the colouring chosen says, with counts; the bones the map lacks ringed.</summary>
    private void FillWholeLegend()
    {
        if (_wholeLegendText == null || _pack == null) return;
        (int has, int generic, int none, int missing) = SkeletonMap.Counts(_pack, s => _marks.IsIgnored(s.Id));
        if (_mapColouring == MapColouring.Results)
        {
            Dictionary<string, Bones.Core.Study.BoneStanding> inMap = _mapStandings.Where(kv => SkeletonMap.LookOf(_pack, kv.Key) != MapBoneLook.NotInMap).ToDictionary(kv => kv.Key, kv => kv.Value);
            _wholeLegendText.Text = ResultsLegendText(inMap, withMissing: true, missing);
            return;
        }
        _wholeLegendText.Text = $"[color=#{MapIvory.ToHtml(false)}]■[/color] Real scan   {has}"
            + (generic > 0 ? $"\n[color=#{Bones.View.SkeletonLook.Bone.ToHtml(false)}]■[/color] Generic model   {generic}" : "")
            + (none > 0 ? $"\n[color=#{MapGrey.ToHtml(false)}]■[/color] Neither yet   {none}" : "")
            + $"\n[color=#{Bones.Ui.Look.Hint.ToHtml(false)}]◌[/color] Not in the map   {missing}";
    }

    /// <summary>A bone's colour on the map, as the colouring chosen says; chosen and pointed-at bones lit over it.</summary>
    private Color MapColourOf(string bone)
    {
        if (bone == _mapChosen) return MapTeal;
        if (bone == _mapHover) return MapHoverTint;
        if (_pack == null) return MapGrey;
        switch (_mapColouring)
        {
            case MapColouring.OneColour:
                return MapIvory.Darkened(0.15f);
            case MapColouring.Results:
                return Bones.View.SkeletonLook.Of(_mapStandings.GetValueOrDefault(bone));
            case MapColouring.ColourCodes:
                Specimen? first = SkeletonMap.ScansOf(_pack, bone, s => _marks.IsIgnored(s.Id), ToVerify).FirstOrDefault();
                string code = first != null ? _marks.CodesOn(first.Id).FirstOrDefault()?.Colour ?? "" : "";
                return code.Length > 0 ? new Color(code) : MapGrey;
            default:
                return Bones.View.SkeletonLook.Of(SkeletonMap.LookOf(_pack, bone, s => _marks.IsIgnored(s.Id)));
        }
    }

    private void ColourWholeSkeleton()
    {
        foreach ((string bone, MeshInstance3D mesh) in _mapMeshes)
            if (GodotObject.IsInstanceValid(mesh)) mesh.MaterialOverride = WholeMaterial(MapColourOf(bone));
    }

    private void RecolourOnMap(string bone)
    {
        if (bone.Length > 0 && _mapMeshes.TryGetValue(bone, out MeshInstance3D? mesh) && GodotObject.IsInstanceValid(mesh))
            mesh.MaterialOverride = WholeMaterial(MapColourOf(bone));
    }

    // ---- Pointing, choosing, opening ----------------------------------------

    /// <summary>The bone under a point of the view: a bone of the map, or a ring of one it lacks.</summary>
    private string MapBoneAt(Vector2 screenPosition)
    {
        string ringed = MissingRingAt(screenPosition);
        if (ringed.Length > 0) return ringed;
        if (!TryPick(screenPosition, out _, out MeshInstance3D? mesh) || mesh == null) return "";
        return _mapMeshes.FirstOrDefault(m => m.Value == mesh).Key ?? "";
    }

    private const float RingRadius = 13f;

    /// <summary>A ring's radius on screen: about a centimetre of the model, between 4 and 13 pixels, so that close up it is seen and from afar it does not cover the face.</summary>
    private float RingRadiusAt(double[] at)
    {
        if (MapScreenPoint(at) is not { } centre || _subject == null) return RingRadius;
        Vector3 world = _subject.GlobalTransform * new Vector3((float)at[0], (float)at[1], (float)at[2]);
        Vector2 aside = _rig.Camera.UnprojectPosition(world + _rig.Camera.GlobalTransform.Basis.X * 0.006f);
        return Mathf.Clamp(aside.DistanceTo(centre), 4f, RingRadius);
    }

    /// <summary>The missing bone whose ring is under a point, if any (the nearest).</summary>
    private string MissingRingAt(Vector2 screenPosition)
    {
        if (_pack?.Skeleton is not { } skeleton) return "";
        string best = "";
        float nearest = float.MaxValue;
        foreach (SkeletonBone missing in skeleton.MissingBones)
        {
            if (MapScreenPoint(missing.At) is not { } at) continue;
            float d = at.DistanceTo(screenPosition);
            if (d < Mathf.Max(RingRadiusAt(missing.At) + 4f, 8f) && d < nearest) { nearest = d; best = missing.Bone; }
        }
        return best;
    }

    /// <summary>A point of the map's model on the screen, or null when it is behind the camera.</summary>
    private Vector2? MapScreenPoint(double[] at)
    {
        if (at is not { Length: 3 } || _subject == null) return null;
        Vector3 world = _subject.GlobalTransform * new Vector3((float)at[0], (float)at[1], (float)at[2]);
        Camera3D camera = _rig.Camera;
        if (camera.IsPositionBehind(world)) return null;
        return camera.UnprojectPosition(world);
    }

    /// <summary>The pointer moved over the view: the bone under it is lit and named.</summary>
    private void MapHover(Vector2? at)
    {
        if (!_mapOnShow) return;
        _mapPointer = at;
        string bone = at is { } point ? MapBoneAt(point) : "";
        if (bone == _mapHover) return;
        string was = _mapHover;
        _mapHover = bone;
        RecolourOnMap(was);
        RecolourOnMap(bone);
    }

    /// <summary>A click on the map chooses the bone under it (or none). True when the map took the click.</summary>
    private bool MapTap(Vector2 screenPosition)
    {
        if (!_mapOnShow) return false;
        ChooseOnMap(MapBoneAt(screenPosition));
        return true;
    }

    /// <summary>A double-click on a bone opens its scan (the one last opened of it, else its card's first).</summary>
    private bool MapDoubleTap(Vector2 screenPosition)
    {
        if (!_mapOnShow) return false;
        string bone = MapBoneAt(screenPosition);
        if (bone.Length > 0) OpenFromMap(bone);
        return true;
    }

    /// <summary>A right-click on the map: what can be done with the bone under it; the model's menu is not offered on the map.</summary>
    private bool MapRightTap(Vector2 screenPosition)
    {
        if (!_mapOnShow) return false;
        string bone = MapBoneAt(screenPosition);
        if (bone.Length == 0 || _pack == null || _mapMenu == null) return true;
        ChooseOnMap(bone);
        _mapMenu.Clear();
        Specimen? opens = MapScanToOpen(bone);
        _mapMenu.AddItem(OpenItsWords(opens), 1);
        _mapMenu.SetItemDisabled(_mapMenu.GetItemIndex(1), opens == null);
        _mapMenu.AddItem("Show in the list", 2);
        _mapMenu.AddItem("Find more scans…", 3);
        Bones.Ui.Tips.Line(_mapMenu, 1, opens != null ? $"Show this bone's {ModelWords.One(opens)} in the view, in place of the map" : "The collection has no scan or model of this bone yet");
        Bones.Ui.Tips.Line(_mapMenu, 2, "Open the Skeleton list's groups down to this bone, and choose it there");
        Bones.Ui.Tips.Line(_mapMenu, 3, "Sources and licences: the sites where scans of real bone can be found");
        _mapMenu.Position = (Vector2I)(screenPosition + GetWindow().Position);
        _mapMenu.Popup();
        return true;
    }

    private void MapMenuChosen(long id)
    {
        switch (id)
        {
            case 1: OpenFromMap(_mapChosen); break;
            case 2: ShowBoneInList(_mapChosen); break;
            case 3: OpenSources(); break;
        }
    }

    private List<Specimen> MapScans(string bone) =>
        _pack == null ? new List<Specimen>() : SkeletonMap.ScansOf(_pack, bone, s => _marks.IsIgnored(s.Id), ToVerify);

    /// <summary>What there is of a bone, in words: its scans of real bone and its generic model, each by its own name.</summary>
    private string ScanCountWords(string bone) => MapScans(bone) is { Count: > 0 } there ? ModelWords.Of(there) : "no scan or model yet";

    /// <summary>What a bone opens from the map: its last opened, else the first its card lists; null when it has neither a scan nor a model.</summary>
    private Specimen? MapScanToOpen(string bone) =>
        _pack == null || bone.Length == 0 ? null : SkeletonMap.ScanToOpen(_pack, bone, _lastScanOfBone.GetValueOrDefault(bone, ""), s => _marks.IsIgnored(s.Id), ToVerify);

    /// <summary>The menu's line that opens it, by its own name: "Open its scan", "Open its generic model".</summary>
    private static string OpenItsWords(Specimen? opens) => $"Open its {(opens == null ? "scan" : ModelWords.One(opens))}";

    /// <summary>Open a bone's scan, or its generic model, from the map (<see cref="MapScanToOpen"/>).</summary>
    private void OpenFromMap(string bone)
    {
        if (_pack == null || bone.Length == 0) return;
        if (MapScanToOpen(bone) is { } scan) SelectInList(scan.Id);
        else ShowBoneInList(bone);
    }

    /// <summary>A bone's row in the Skeleton list: its groups opened down to it, and chosen, with nothing else shown.</summary>
    private void ShowBoneInList(string bone)
    {
        if (RowWith(bone) is not { } row) return;
        for (TreeItem? parent = row.GetParent(); parent != null; parent = parent.GetParent()) parent.Collapsed = false;
        _selectingInList = true;
        try { row.Select(0); }
        finally { _selectingInList = false; }
        _tree.ScrollToItem(row);
    }

    /// <summary>A scan was put on show: remembered as its bone's last opened, for the map's click.</summary>
    private void RememberScanOfBone(Specimen specimen) => _lastScanOfBone[specimen.Bone] = specimen.Id;

    /// <summary>Choose a bone on the map: lit, its card shown with its real scans (answer 2), its landmarks named. Empty chooses none.</summary>
    private void ChooseOnMap(string bone)
    {
        string was = _mapChosen;
        _mapChosen = bone;
        RecolourOnMap(was);
        RecolourOnMap(bone);
        FillMapCard();
        if (bone.Length > 0) ShowBoneInList(bone);
    }

    private void FillMapCard()
    {
        if (_mapCard == null || _mapCardRows == null) return;
        foreach (Node child in _mapCardRows.GetChildren()) child.QueueFree();
        if (_pack == null || _mapChosen.Length == 0 || _pack.BoneById(_mapChosen) is not { } bone)
        {
            _mapCard.Visible = false;
            return;
        }
        Label Words(string text, int size, Color colour, bool strong = false)
        {
            Label label = new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(380f, 0f) };
            Bones.Ui.Look.FontSize(label, size);
            label.AddThemeColorOverride("font_color", colour);
            if (strong) Bones.Ui.Look.MakeStrong(label);
            _mapCardRows.AddChild(label);
            return label;
        }
        Button Link(string text, string tip, System.Action act)
        {
            Button button = new() { Text = text, Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left, TooltipText = Bones.Ui.Tips.Text(tip) };
            button.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
            Bones.Ui.Look.FontSize(button, 14);
            button.Pressed += act;
            return button;
        }

        HBoxContainer head = new();
        _mapCardRows.AddChild(head);
        Label name = new() { Text = MapBoneName(bone), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Bones.Ui.Look.FontSize(name, 16);
        Bones.Ui.Look.MakeStrong(name);
        head.AddChild(name);
        Button close = new() { Text = "×", Flat = true, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text("Close the card: no bone chosen") };
        close.Pressed += () => ChooseOnMap("");
        head.AddChild(close);
        if (bone.Latin.Length > 0) Words(bone.Latin, 13, Bones.Ui.Look.Quiet);

        SkeletonBone? entry = _pack.Skeleton?.EntryOf(bone.Id);
        if (entry is { Status: GenericSkeleton.Missing })
        {
            Words("Not in the map", 13, Bones.Ui.Look.Hint, strong: true);
            Words(entry.Why + " The ring marks where it would sit: a drawn aid, not bone.", 14, Bones.Ui.Look.Text);
        }
        else if (entry?.Note is { Length: > 0 } note && bone.Id is "coccyx" or "sacrum")
        {
            Words("On the map: " + note.TrimEnd('.') + ".", 13, Bones.Ui.Look.Quiet);
        }

        List<Specimen> scans = MapScans(bone.Id);
        Words($"OF THIS BONE · {(scans.Count == 0 ? "none yet" : ModelWords.Of(scans))}", 12, Bones.Ui.Look.Dim, strong: true);
        foreach (Specimen scan in scans)
        {
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 10);
            VBoxContainer words = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            string kind = DescribeKind(scan);
            Label title = new() { Text = scan.Generic ? char.ToUpperInvariant(kind[0]) + kind[1..] : ScanTitle(scan), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(280f, 0f) };
            Bones.Ui.Look.FontSize(title, 14);
            words.AddChild(title);
            string where = _pack.IsOwn(scan) ? "your own" : ToVerify(scan) ? "to verify" : "the collection";
            string licence = scan.Provenance.Licence.Length > 0 ? " · " + scan.Provenance.Licence : "";
            int stars = _marks.RatingOf(scan.Id);
            // The title says what a generic model is: where it is from is enough here. A long line wraps within the card.
            string how = scan.Generic ? SourceOf(scan) : scan.Provenance.Method;
            Label more = new() { Text = $"{how}{(how.Length > 0 ? " · " : "")}{where}{licence}{(stars > 0 ? " · " + new string('★', stars) : "")}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(280f, 0f) };
            Bones.Ui.Look.FontSize(more, 12);
            more.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
            words.AddChild(more);
            row.AddChild(words);
            Button open = new() { Text = "Open", FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TooltipText = Bones.Ui.Tips.Text("Show this scan in the view, in place of the map: Scans › The whole skeleton comes back to it") };
            string id = scan.Id;
            open.Pressed += () => SelectInList(id);
            row.AddChild(open);
            _mapCardRows.AddChild(row);
        }
        if (scans.Count == 0 && entry is not { Status: GenericSkeleton.Missing })
            Words("A real scan of it lists here once one is added or read from your model folders.", 13, Bones.Ui.Look.Quiet);

        HBoxContainer links = new();
        links.AddChild(Link("Show in the list", "Open the Skeleton list's groups down to this bone, and choose it there", () => ShowBoneInList(_mapChosen)));
        links.AddChild(Link("Find more scans…", "Sources and licences: the sites where scans of real bone can be found", OpenSources));
        _mapCardRows.AddChild(links);
        if (OtherSide(bone) is { } other)
        {
            HBoxContainer side = new();
            Label words = new() { Text = "The other side:" };
            Bones.Ui.Look.FontSize(words, 13);
            words.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
            side.AddChild(words);
            string otherId = other.Id;
            side.AddChild(Link(MapBoneName(other), "Choose the same bone of the other side on the map", () => ChooseOnMap(otherId)));
            Label scansWords = new() { Text = "· " + ScanCountWords(other.Id) };
            Bones.Ui.Look.FontSize(scansWords, 13);
            scansWords.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
            side.AddChild(scansWords);
            _mapCardRows.AddChild(side);
        }
        _mapCard.Visible = true;
        _mapCard.ResetSize();
    }

    /// <summary>A bone's name as the list shows it to this person, side included ("Humerus (left)").</summary>
    private string MapBoneName(Bone bone) => _pack == null ? bone.Id : _edits.Show(EditSubject.Bone, bone.Id, PersonalEdits.Name, _pack.StandardDisplayName(bone));

    /// <summary>The same bone of the other side, for a bone of a pair.</summary>
    private Bone? OtherSide(Bone bone)
    {
        if (_pack == null || bone.Side == Side.Midline) return null;
        string other = bone.Id.EndsWith("_l") ? bone.Id[..^2] + "_r" : bone.Id.EndsWith("_r") ? bone.Id[..^2] + "_l" : "";
        if (bone.Kind == BoneKind.Tooth && bone.Id.StartsWith("tooth_") && bone.Id.Length == 8)
        {
            // FDI: 1 and 2 are the upper right and left, 3 and 4 the lower left and right.
            char quadrant = bone.Id[6];
            char mirrored = quadrant switch { '1' => '2', '2' => '1', '3' => '4', '4' => '3', _ => quadrant };
            other = "tooth_" + mirrored + bone.Id[7];
        }
        return other.Length > 0 ? _pack.BoneById(other) : null;
    }

    // ---- The drawn aids ------------------------------------------------------

    private void DrawMapMarks(Bones.View.MapMarks marks)
    {
        if (!_mapOnShow || _pack?.Skeleton is not { } skeleton) return;
        Vector2 origin = marks.GlobalPosition;
        // The bones the map lacks, ringed where they would sit (answer 3).
        foreach (SkeletonBone missing in skeleton.MissingBones)
        {
            if (MapScreenPoint(missing.At) is not { } at) continue;
            bool lit = missing.Bone == _mapChosen || missing.Bone == _mapHover;
            float radius = RingRadiusAt(missing.At);
            marks.DashedRing(at - origin, radius, lit ? MapTeal : Bones.Ui.Look.Hint, radius < 8f ? 1.5f : lit ? 2.5f : 2f);
        }
        // The chosen bone's landmarks placed on the map, named on it; the other bone's of the joint in grey.
        if (_mapChosen.Length > 0)
        {
            List<Rect2> taken = new();
            foreach (SkeletonFeature feature in skeleton.Features.Where(f => f.Bone == _mapChosen))
            {
                if (MapScreenPoint(feature.At) is not { } at) continue;
                string name = _pack.LandmarkById(feature.Landmark)?.En is { Length: > 0 } en ? en : feature.Landmark;
                marks.Dot(at - origin, MapTeal);
                bool right = (feature.Side == "left") == (_rig.Camera.GlobalTransform.Basis.Z.Z >= 0f);
                Vector2 label = at - origin + new Vector2(right ? 14f : -14f, -10f);
                Vector2 extent = marks.GetThemeDefaultFont().GetStringSize(name, HorizontalAlignment.Left, -1, 14) + new Vector2(12f, 6f);
                if (!right) label.X -= extent.X;
                // A name that would lie over one already drawn moves down until it is clear, with a line back to its dot.
                Rect2 box = new(label, extent);
                for (int tries = 0; tries < 12 && taken.Any(t => t.Intersects(box)); tries++) box.Position += new Vector2(0f, extent.Y + 2f);
                taken.Add(box);
                if (box.Position != label) marks.DrawLine(at - origin, box.Position + new Vector2(right ? 0f : extent.X, extent.Y * 0.5f), Bones.Ui.Look.Quiet, 1f, true);
                marks.Words(box.Position, name, Bones.Ui.Look.Text);
            }
        }
        // The bone pointed at, named beside the pointer.
        if (_mapHover.Length > 0 && _mapPointer is { } pointer && _pack.BoneById(_mapHover) is { } bone)
        {
            string words = MapBoneName(bone) + (SkeletonMap.LookOf(_pack, bone.Id, s => _marks.IsIgnored(s.Id)) switch
            {
                MapBoneLook.NotInMap => " · not in the map",
                _ => " · " + ScanCountWords(bone.Id),
            });
            marks.Words(pointer - origin + new Vector2(16f, 12f), words, Bones.Ui.Look.Text);
        }
    }
}
